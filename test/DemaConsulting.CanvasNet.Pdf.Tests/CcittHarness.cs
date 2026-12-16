using System.Text;
using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>How a decoded CCITT pixel is expected to look.</summary>
internal enum CcittLook
{
    /// <summary>Black pixels are black, white pixels are white (the default polarity).</summary>
    Normal,

    /// <summary>The polarity is inverted (by <c>/BlackIs1 true</c> or by <c>/Decode [1 0]</c>).</summary>
    Inverted,

    /// <summary>An image mask: black pixels paint black, white pixels stay transparent.</summary>
    Stencil,
}

/// <summary>
///     Test images and helpers for the CCITT tests: deterministic black-and-white patterns, a PDF holding one
///     <c>CCITTFaxDecode</c> image, and the pixel assertions both the renderer and the decoder tests share.
/// </summary>
internal static class CcittHarness
{
    /// <summary>Builds a pattern by name: <c>white</c>, <c>black</c>, <c>alternating</c>, <c>text</c> or <c>stripes</c>.</summary>
    internal static bool[,] Pattern(string name, int width, int height) => name switch
    {
        "white" => new bool[width, height],
        "black" => Fill(width, height, (_, _) => true),
        "alternating" => Fill(width, height, (x, y) => (x + y) % 2 == 0),
        "text" => TextLike(width, height, 11),
        "stripes" => Fill(width, height, (x, y) => (x / 70) % 2 == (y % 2)),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown pattern"),
    };

    /// <summary>Builds a black-and-white image from a per-pixel function (<see langword="true"/> = black).</summary>
    internal static bool[,] Fill(int width, int height, Func<int, int, bool> black)
    {
        var pixels = new bool[width, height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                pixels[x, y] = black(x, y);
            }
        }

        return pixels;
    }

    /// <summary>
    ///     A text-like image: short runs of both colors, many rows that nearly repeat the row above (so the
    ///     two-dimensional modes pass, vertical and horizontal all occur), from a fixed seed.
    /// </summary>
    internal static bool[,] TextLike(int width, int height, uint seed)
    {
        var pixels = new bool[width, height];
        var state = seed;
        int Next(int limit)
        {
            state = unchecked((state * 1664525u) + 1013904223u);
            return (int)((state >> 16) % (uint)limit);
        }

        for (var y = 0; y < height; y++)
        {
            if (y > 0 && Next(3) != 0)
            {
                for (var x = 0; x < width; x++)
                {
                    pixels[x, y] = pixels[x, y - 1];
                }

                for (var flips = Next(3); flips > 0; flips--)
                {
                    var x = Next(width);
                    pixels[x, y] = !pixels[x, y];
                }

                continue;
            }

            var column = 0;
            var black = Next(2) == 0;
            while (column < width)
            {
                var end = Math.Min(width, column + 1 + Next(9));
                for (; column < end; column++)
                {
                    pixels[column, y] = black;
                }

                black = !black;
            }
        }

        return pixels;
    }

    /// <summary>Returns a copy of <paramref name="pixels"/> whose row <paramref name="row"/> repeats the row above it (all white for the first row).</summary>
    internal static bool[,] WithRowRepeated(bool[,] pixels, int row)
    {
        var copy = (bool[,])pixels.Clone();
        for (var x = 0; x < copy.GetLength(0); x++)
        {
            copy[x, row] = row > 0 && copy[x, row - 1];
        }

        return copy;
    }

    /// <summary>Returns the first <paramref name="rows"/> rows of <paramref name="pixels"/>.</summary>
    internal static bool[,] FirstRows(bool[,] pixels, int rows) =>
        Fill(pixels.GetLength(0), rows, (x, y) => pixels[x, y]);

    /// <summary>Formats a <c>/DecodeParms</c> body.</summary>
    internal static string Parms(
        int columns, int? rows, int k, bool endOfLine = false, bool byteAlign = false, bool endOfBlock = true, string extra = "")
    {
        var text = new StringBuilder($"/K {k} /Columns {columns}");
        text.Append(rows is { } r ? $" /Rows {r}" : string.Empty);
        text.Append(endOfLine ? " /EndOfLine true" : string.Empty);
        text.Append(byteAlign ? " /EncodedByteAlign true" : string.Empty);
        text.Append(endOfBlock ? string.Empty : " /EndOfBlock false");
        text.Append(' ').Append(extra);
        return text.ToString();
    }

    /// <summary>Formats the entries of a <c>CCITTFaxDecode</c> image (a gray image, or an image mask).</summary>
    internal static string ImageEntries(int width, int height, string decodeParms, string extra = "", bool imageMask = false) =>
        $"/Width {width} /Height {height} "
        + (imageMask ? "/ImageMask true" : "/ColorSpace /DeviceGray /BitsPerComponent 1")
        + $" {extra} /Filter /CCITTFaxDecode /DecodeParms << {decodeParms} >>";

    /// <summary>
    ///     Builds a one-page PDF of <paramref name="pageWidth"/> x <paramref name="pageHeight"/> points that draws the
    ///     image over the whole page, so a rendered pixel is exactly a decoded pixel.
    /// </summary>
    internal static byte[] Pdf(int pageWidth, int pageHeight, string imageEntries, byte[] data, string paint = "", byte[][]? extraObjects = null)
    {
        var content = Encoding.ASCII.GetBytes($"{paint} {pageWidth} 0 0 {pageHeight} 0 0 cm /Im0 Do");
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            Encoding.ASCII.GetBytes($"<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 {pageWidth} {pageHeight}] >>"),
            "<< /Type /Page /Parent 2 0 R /Contents 4 0 R /Resources << /XObject << /Im0 5 0 R >> >> >>"u8.ToArray(),
            PdfImageFixture.Stream(string.Empty, content),
            PdfImageFixture.Image(imageEntries, data),
        };
        bodies.AddRange(extraObjects ?? []);

        var buffer = new List<byte>(Encoding.ASCII.GetBytes("%PDF-1.7\n"));
        var offsets = new List<int>();
        for (var i = 0; i < bodies.Count; i++)
        {
            offsets.Add(buffer.Count);
            buffer.AddRange(Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange(Encoding.ASCII.GetBytes("\nendobj\n"));
        }

        var xref = buffer.Count;
        buffer.AddRange(Encoding.ASCII.GetBytes($"xref\n0 {bodies.Count + 1}\n0000000000 65535 f \n"));
        foreach (var offset in offsets)
        {
            buffer.AddRange(Encoding.ASCII.GetBytes($"{offset:D10} 00000 n \n"));
        }

        buffer.AddRange(Encoding.ASCII.GetBytes($"trailer\n<< /Size {bodies.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n"));
        return [.. buffer];
    }

    /// <summary>Builds the PDF of an image whose declared size is the size of <paramref name="expected"/> (the page is the same size).</summary>
    internal static byte[] PdfFor(bool[,] expected, string decodeParms, byte[] data, string extra = "", bool imageMask = false)
    {
        var width = expected.GetLength(0);
        var height = expected.GetLength(1);
        return Pdf(width, height, ImageEntries(width, height, decodeParms, extra, imageMask), data);
    }

    /// <summary>Renders the page of <paramref name="pdf"/> at the size of <paramref name="expected"/>.</summary>
    internal static PdfRenderOutcome Render(byte[] pdf, bool[,] expected) =>
        PdfRenderOutcome.Render(pdf, expected.GetLength(0), expected.GetLength(1));

    /// <summary>Gets the color the image's pixel is expected to have.</summary>
    internal static Rgba32 Expected(bool black, CcittLook look) => look switch
    {
        CcittLook.Normal => black ? new Rgba32(0, 0, 0, 255) : new Rgba32(255, 255, 255, 255),
        CcittLook.Inverted => black ? new Rgba32(255, 255, 255, 255) : new Rgba32(0, 0, 0, 255),
        _ => black ? new Rgba32(0, 0, 0, 255) : default,
    };

    /// <summary>Asserts every pixel of <paramref name="surface"/> is the one <paramref name="expected"/> says.</summary>
    internal static void AssertPixels(Surface surface, bool[,] expected, CcittLook look = CcittLook.Normal)
    {
        Assert.Equal(expected.GetLength(0), surface.Width);
        Assert.Equal(expected.GetLength(1), surface.Height);
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                var want = Expected(expected[x, y], look);
                Assert.True(surface[x, y] == want, $"pixel ({x},{y}) was {surface[x, y]}; expected {want}");
            }
        }
    }

    /// <summary>Renders <paramref name="pdf"/> and asserts the page shows <paramref name="expected"/>, with no render notes.</summary>
    internal static void AssertRenders(byte[] pdf, bool[,] expected, CcittLook look = CcittLook.Normal)
    {
        using var outcome = Render(pdf, expected);
        Assert.Empty(outcome.Notes);
        AssertPixels(outcome.Surface, expected, look);
    }

    /// <summary>Decodes the image of <paramref name="pdf"/> with <see cref="PdfImageDecoder"/> and asserts it is <paramref name="expected"/>.</summary>
    /// <returns>The decode result, for further assertions.</returns>
    internal static PdfImageDecodeResult AssertDecodes(byte[] pdf, bool[,] expected, CcittLook look = CcittLook.Normal)
    {
        var result = PdfImageFixture.DecodeImage(pdf);
        using var png = PdfImageFixture.LoadPng(result);
        AssertPixels(png, expected, look);
        Assert.Equal(expected.GetLength(0), result.Width);
        Assert.Equal(expected.GetLength(1), result.Height);
        return result;
    }

    /// <summary>Asserts the renderer skips the image (a blank page) with a malformed-data note.</summary>
    internal static void AssertRenderSkipped(byte[] pdf, int width, int height)
    {
        using var outcome = PdfRenderOutcome.Render(pdf, width, height);
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
    }

    /// <summary>Asserts the decoder reports the image as invalid data.</summary>
    internal static void AssertDecodeInvalid(byte[] pdf) =>
        PdfImageFixture.AssertFailure(PdfImageFixture.DecodeImage(pdf), PdfImageDecodeStatus.Invalid, "invalid-image-data");
}
