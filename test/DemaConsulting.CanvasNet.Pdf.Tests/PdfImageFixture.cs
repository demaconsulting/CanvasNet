using System.IO.Compression;
using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using Kit = DemaConsulting.PdfKit;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Builds small synthetic PDFs that hold one image, lists the image with PdfKit and decodes it with
///     <see cref="PdfImageDecoder"/>, so the decoder tests can state each case as the image dictionary and its data.
/// </summary>
internal static class PdfImageFixture
{
    /// <summary>The default page content: the image <c>/Im0</c> over the whole 100 x 100 page.</summary>
    internal const string DrawIm0 = "q 100 0 0 100 0 0 cm /Im0 Do Q";

    /// <summary>The default page resources: <c>/Im0</c> is object 5.</summary>
    internal const string Im0Resources = "<< /XObject << /Im0 5 0 R >> >>";

    /// <summary>Builds a stream object body with the given dictionary entries and data.</summary>
    internal static byte[] Stream(string entries, byte[] data)
    {
        var header = Encoding.ASCII.GetBytes($"<< {entries} /Length {data.Length} >>\nstream\n");
        return [.. header, .. data, .. "\nendstream"u8.ToArray()];
    }

    /// <summary>Builds an image XObject body.</summary>
    internal static byte[] Image(string entries, byte[] data) =>
        Stream($"/Type /XObject /Subtype /Image {entries}", data);

    /// <summary>Builds a one-component 8-bit DeviceGray image XObject of the given size and samples.</summary>
    internal static byte[] GrayImage(int width, int height, byte[] samples, string extra = "") =>
        Image($"/Width {width} /Height {height} /ColorSpace /DeviceGray /BitsPerComponent 8 {extra}", samples);

    /// <summary>Builds an 8-bit DeviceRGB image XObject of the given size and samples.</summary>
    internal static byte[] RgbImage(int width, int height, byte[] samples, string extra = "") =>
        Image($"/Width {width} /Height {height} /ColorSpace /DeviceRGB /BitsPerComponent 8 {extra}", samples);

    /// <summary>Compresses data with zlib (the <c>FlateDecode</c> format).</summary>
    internal static byte[] Flate(byte[] data)
    {
        using var buffer = new MemoryStream();
        using (var zlib = new ZLibStream(buffer, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return buffer.ToArray();
    }

    /// <summary>
    ///     Builds a one-page 100 x 100 PDF: objects 1 to 4 are the catalog, page tree, page and content stream; the extra
    ///     object bodies are objects 5 and up.
    /// </summary>
    internal static byte[] Pdf(string content, string resources, params byte[][] extraObjects)
    {
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            Encoding.ASCII.GetBytes($"<< /Type /Page /Parent 2 0 R /Contents 4 0 R /Resources {resources} >>"),
            Stream(string.Empty, Encoding.ASCII.GetBytes(content)),
        };
        bodies.AddRange(extraObjects);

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

        buffer.AddRange(Encoding.ASCII.GetBytes(
            $"trailer\n<< /Size {bodies.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n"));
        return [.. buffer];
    }

    /// <summary>Builds a PDF that draws object 5 as <c>/Im0</c> over the whole page, with extra objects from object 6.</summary>
    internal static byte[] ImagePdf(byte[] image, params byte[][] extraObjects) =>
        Pdf(DrawIm0, Im0Resources, [image, .. extraObjects]);

    /// <summary>Lists the images of the first page of a PDF with PdfKit.</summary>
    internal static IReadOnlyList<Kit.PdfPageImage> ListImages(Kit.PdfDocument document) =>
        Kit.PdfImageExtractor.Extract(document.Pages[0]);

    /// <summary>
    ///     Opens a PDF with PdfKit, lists its first page's images and decodes the first one.
    /// </summary>
    /// <param name="pdf">The PDF bytes.</param>
    /// <param name="options">The decode options, or <see langword="null"/> for the defaults.</param>
    /// <param name="index">The index of the image to decode.</param>
    internal static PdfImageDecodeResult DecodeImage(byte[] pdf, PdfImageDecodeOptions? options = null, int index = 0)
    {
        using var document = Kit.PdfDocument.Open(pdf);
        var images = ListImages(document);
        return PdfImageDecoder.Decode(document, images[index], options, TestContext.Current.CancellationToken);
    }

    /// <summary>Decodes the one image of <see cref="ImagePdf"/> built from <paramref name="image"/>.</summary>
    internal static PdfImageDecodeResult DecodeXObject(byte[] image, PdfImageDecodeOptions? options = null, params byte[][] extraObjects) =>
        DecodeImage(ImagePdf(image, extraObjects), options);

    /// <summary>Decodes an inline image written in the page content.</summary>
    internal static PdfImageDecodeResult DecodeInline(string content, string resources = "<< >>", PdfImageDecodeOptions? options = null) =>
        DecodeImage(Pdf(content, resources), options);

    /// <summary>Loads the PNG of a decoded result.</summary>
    internal static Surface LoadPng(PdfImageDecodeResult result)
    {
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
        Assert.Equal("image/png", result.MediaType);
        Assert.NotNull(result.Data);
        using var stream = new MemoryStream(result.Data);
        return PngCodec.Load(stream);
    }

    /// <summary>Asserts every channel of a pixel is within <paramref name="tolerance"/> of the expected color.</summary>
    internal static void AssertPixel(Surface surface, int x, int y, byte r, byte g, byte b, byte a = 255, int tolerance = 0)
    {
        var pixel = surface[x, y];
        Assert.True(
            Math.Abs(pixel.R - r) <= tolerance && Math.Abs(pixel.G - g) <= tolerance
            && Math.Abs(pixel.B - b) <= tolerance && Math.Abs(pixel.A - a) <= tolerance,
            $"pixel ({x},{y}) was ({pixel.R},{pixel.G},{pixel.B},{pixel.A}); expected ({r},{g},{b},{a}) +/- {tolerance}");
    }

    /// <summary>Asserts the result carries a conversion with the given code.</summary>
    internal static void AssertConversion(PdfImageDecodeResult result, string code) =>
        Assert.Contains(result.Conversions, c => c.Code == code && !string.IsNullOrWhiteSpace(c.Text));

    /// <summary>Asserts a result is a failure with the given status and reason code, no data and a reason text.</summary>
    internal static void AssertFailure(PdfImageDecodeResult result, PdfImageDecodeStatus status, string reasonCode)
    {
        Assert.Equal(status, result.Status);
        Assert.Equal(reasonCode, result.ReasonCode);
        Assert.False(string.IsNullOrWhiteSpace(result.Reason));
        Assert.Null(result.Data);
        Assert.Null(result.MediaType);
        Assert.Equal(0, result.Width);
        Assert.Equal(0, result.Height);
    }

    /// <summary>Encodes a surface as a baseline JPEG file (three components, YCbCr).</summary>
    internal static byte[] Jpeg(Surface surface)
    {
        using var buffer = new MemoryStream();
        JpegCodec.Save(surface, buffer, 95);
        return buffer.ToArray();
    }

    /// <summary>Builds a solid-color JPEG of the given size.</summary>
    internal static byte[] SolidJpeg(int width, int height, Rgba32 color)
    {
        using var surface = new Surface(width, height);
        surface.Clear(color);
        return Jpeg(surface);
    }

    /// <summary>Reads the grayscale baseline JPEG fixture shared with the core test project.</summary>
    internal static byte[] GrayJpeg() =>
        File.ReadAllBytes(Path.Join(AppContext.BaseDirectory, "JpegFixtures", "grayscale_baseline.jpg"));

    /// <summary>Inserts a marker segment right after the start-of-image marker of a JPEG.</summary>
    internal static byte[] InsertSegment(byte[] jpeg, byte marker, byte[] payload)
    {
        var length = payload.Length + 2;
        return
        [
            .. jpeg[..2],
            0xFF, marker, (byte)(length >> 8), (byte)length,
            .. payload,
            .. jpeg[2..],
        ];
    }

    /// <summary>Inserts an Adobe <c>APP14</c> marker with the given color transform after the start of a JPEG.</summary>
    internal static byte[] WithAdobeTransform(byte[] jpeg, byte transform) =>
        InsertSegment(jpeg, 0xEE, [.. "Adobe"u8.ToArray(), 0x00, 0x64, 0x00, 0x00, 0x00, 0x00, transform]);

    /// <summary>Rewrites the frame marker of a baseline JPEG (for example to <c>0xC1</c>, extended sequential DCT).</summary>
    internal static byte[] WithFrameMarker(byte[] jpeg, byte marker)
    {
        var copy = (byte[])jpeg.Clone();
        for (var i = 2; i < copy.Length - 1; i++)
        {
            if (copy[i] == 0xFF && copy[i + 1] == 0xC0)
            {
                copy[i + 1] = marker;
                return copy;
            }
        }

        throw new InvalidOperationException("The JPEG has no baseline frame header.");
    }

    /// <summary>Rewrites the component count in the frame header of a JPEG (leaving the rest unchanged).</summary>
    internal static byte[] WithComponentCount(byte[] jpeg, byte components)
    {
        var copy = (byte[])jpeg.Clone();
        for (var i = 2; i < copy.Length - 10; i++)
        {
            if (copy[i] == 0xFF && copy[i + 1] is 0xC0 or 0xC2)
            {
                copy[i + 9] = components;
                return copy;
            }
        }

        throw new InvalidOperationException("The JPEG has no frame header.");
    }

    /// <summary>Hex-encodes bytes as the body of an <c>ASCIIHexDecode</c> stream or hex string (without delimiters).</summary>
    internal static string Hex(params byte[] data) => Convert.ToHexString(data);
}
