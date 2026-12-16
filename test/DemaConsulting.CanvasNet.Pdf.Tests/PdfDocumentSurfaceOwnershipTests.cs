using System.Reflection;
using System.Text;
using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Regression tests for the <see cref="Surface"/> ownership paths in <see cref="PdfDocument"/>:
///     the page output surface allocated by <c>Render</c>, each image surface decoded by
///     <c>Do</c>, and the surfaces allocated by the raw/JPX/CCITT conversion helpers.
/// </summary>
/// <remarks>
///     <see cref="Surface"/> exposes no public disposal indicator, and no allocation-tracking
///     hook exists, so the <c>Dispose</c> calls themselves are verified by code review. These
///     tests pin the observable contract of the same paths: a failure after allocation still
///     surfaces the original exception type (the dispose-and-rethrow handlers must not wrap or
///     swallow it), a failed render leaves the document usable, and the happy path - where the
///     decoded image is now disposed after compositing - still paints correctly, including when
///     the same image is drawn repeatedly.
/// </remarks>
public class PdfDocumentSurfaceOwnershipTests
{
    /// <summary>Builds a one-page, 100 x 100 point PDF with the given content stream, resources and extra objects (from object 5).</summary>
    private static byte[] BuildPdf(string content, string resources, params byte[][] extraBodies)
    {
        var contentBytes = Encoding.ASCII.GetBytes(content);
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"u8.ToArray(),
            Encoding.ASCII.GetBytes(
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Contents 4 0 R /Resources << {resources} >> >>"),
            Stream($"<< /Length {contentBytes.Length} >>", contentBytes),
        };
        bodies.AddRange(extraBodies);

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        var offsets = new List<int>();
        for (var i = 0; i < bodies.Count; i++)
        {
            offsets.Add(buffer.Count);
            buffer.AddRange(Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        var xrefOffset = buffer.Count;
        buffer.AddRange(Encoding.ASCII.GetBytes($"xref\n0 {bodies.Count + 1}\n0000000000 65535 f \n"));
        foreach (var offset in offsets)
        {
            buffer.AddRange(Encoding.ASCII.GetBytes($"{offset:D10} 00000 n \n"));
        }

        buffer.AddRange(Encoding.ASCII.GetBytes(
            $"trailer\n<< /Size {bodies.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n"));
        return [.. buffer];
    }

    /// <summary>Builds a stream object body from a dictionary and its raw data.</summary>
    private static byte[] Stream(string dictionary, byte[] data)
    {
        var buffer = new List<byte>();
        buffer.AddRange(Encoding.ASCII.GetBytes(dictionary + "\nstream\n"));
        buffer.AddRange(data);
        buffer.AddRange("\nendstream"u8.ToArray());
        return [.. buffer];
    }

    /// <summary>Builds an unfiltered 8-bit image XObject body.</summary>
    private static byte[] RawImage(int width, int height, string colorSpace, byte[] samples) =>
        Stream(
            $"<< /Type /XObject /Subtype /Image /Width {width} /Height {height} /ColorSpace {colorSpace} " +
            $"/BitsPerComponent 8 /Length {samples.Length} >>",
            samples);

    /// <summary>Opens <paramref name="pdf"/> and renders page 0 at 100 x 100 pixels.</summary>
    private static Surface Render(byte[] pdf)
    {
        using var stream = new MemoryStream(pdf);
        using var document = PdfDocument.Open(stream);
        return document.Render(0, 100, 100);
    }

    /// <summary>Proves a render that fails after the output surface was allocated (graphics states nested beyond the limit) still throws <see cref="InvalidDataException"/>.</summary>
    [Fact]
    public void PdfDocument_Render_FailureAfterAllocation_ThrowsInvalidDataException()
    {
        // Arrange
        var pdf = BuildPdf(FailingContent, string.Empty);

        // Act & Assert
        Assert.Throws<InvalidDataException>(() => Render(pdf));
    }

    /// <summary>Proves the document keeps no reference to a per-render surface after a render, whether it succeeded (the caller owns the result) or failed (the surface was released).</summary>
    [Fact]
    public void PdfDocument_Render_AfterSuccessOrFailure_KeepsNoReferenceToTheSurface()
    {
        // Arrange: one document that renders and one whose content stream fails after allocation
        var field = typeof(PdfDocument).GetField("_surface", BindingFlags.Instance | BindingFlags.NonPublic)!;
        using var goodStream = new MemoryStream(BuildPdf("0 0 1 rg 10 10 50 50 re f", string.Empty));
        using var good = PdfDocument.Open(goodStream);
        using var badStream = new MemoryStream(BuildPdf(FailingContent, string.Empty));
        using var bad = PdfDocument.Open(badStream);

        // Act
        using var surface = good.Render(0, 100, 100);
        Assert.Throws<InvalidDataException>(() => bad.Render(0, 100, 100));

        // Assert
        Assert.Null(field.GetValue(good));
        Assert.Null(field.GetValue(bad));
    }

    /// <summary>Proves a render that failed after allocating its surface leaves the document usable: a retry repeats the original failure rather than an invalid-state error.</summary>
    [Fact]
    public void PdfDocument_Render_AfterFailedRender_RepeatsOriginalFailure()
    {
        // Arrange: a document whose content stream fails after the output surface is allocated
        var failing = BuildPdf(FailingContent, string.Empty);
        using var stream = new MemoryStream(failing);
        using var document = PdfDocument.Open(stream);
        Assert.Throws<InvalidDataException>(() => document.Render(0, 100, 100));

        // Act: render again at a different size
        var ex = Assert.Throws<InvalidDataException>(() => document.Render(0, 50, 50));

        // Assert: the document is not left in a broken state - the failure is repeatable, not an
        // ObjectDisposedException or invalid-state error
        Assert.Contains("StateDepthExceeded", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Content whose graphics states nest beyond the interpreter's limit: it fails after the output surface exists.</summary>
    private static readonly string FailingContent = string.Concat(Enumerable.Repeat("q ", 300));

    /// <summary>Proves an image that is drawn repeatedly (each decode disposed after compositing) paints the expected color every time.</summary>
    [Fact]
    public void PdfDocument_Render_ImageDrawnTwice_PaintsBothPlacements()
    {
        // Arrange: a 1 x 1 opaque red image drawn into two disjoint 40 x 40 squares
        var image = RawImage(1, 1, "/DeviceRGB", [255, 0, 0]);
        var pdf = BuildPdf(
            "q 40 0 0 40 5 5 cm /Im0 Do Q q 40 0 0 40 55 55 cm /Im0 Do Q",
            "/XObject << /Im0 5 0 R >>",
            image);

        // Act
        using var surface = Render(pdf);

        // Assert
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[25, 75]);
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[75, 25]);
    }

    /// <summary>Proves an image whose sample data is truncated is skipped (and its decode buffers released) through <c>Render</c>: the page still renders, the image area stays background, and the image is noted as malformed.</summary>
    [Fact]
    public void PdfDocument_Render_TruncatedImageSamples_SkipsImageAndNotesMalformedData()
    {
        // Arrange: a 4 x 4 RGB image needs 48 sample bytes but supplies 3
        var image = RawImage(4, 4, "/DeviceRGB", [1, 2, 3]);
        var pdf = BuildPdf("q 40 0 0 40 5 5 cm /Im0 Do Q", "/XObject << /Im0 5 0 R >>", image);

        // Act
        using var outcome = PdfRenderOutcome.Render(pdf);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
    }

    /// <summary>Builds a 40 x 40 DeviceRGB image whose samples (pseudo-random, so they hardly compress) are Flate-compressed; <paramref name="samples"/> receives them.</summary>
    private static byte[] FlateImage(Func<byte[], byte[]> damage, out byte[] samples)
    {
        samples = new byte[40 * 40 * 3];
        new Random(7).NextBytes(samples);
        using var compressed = new MemoryStream();
        using (var zlib = new System.IO.Compression.ZLibStream(compressed, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(samples, 0, samples.Length);
        }

        var data = damage(compressed.ToArray());
        return Stream(
            "<< /Type /XObject /Subtype /Image /Width 40 /Height 40 /ColorSpace /DeviceRGB /BitsPerComponent 8 " +
            $"/Filter /FlateDecode /Length {data.Length} >>",
            data);
    }

    /// <summary>
    ///     Proves an image whose Flate stream is truncated is skipped and noted as malformed, not painted from the
    ///     part that decoded (PdfKit's PNG export refuses such a stream; the renderer does not export the
    ///     stream, it detects the missing samples).
    /// </summary>
    [Fact]
    public void PdfDocument_Render_TruncatedFlateImage_SkipsImageAndNotesMalformedData()
    {
        // Arrange: the zlib stream is cut in half, so far fewer than the 4,800 samples decode
        var image = FlateImage(zlib => zlib[..(zlib.Length / 2)], out _);
        var pdf = BuildPdf("q 40 0 0 40 5 5 cm /Im0 Do Q", "/XObject << /Im0 5 0 R >>", image);

        // Act
        using var outcome = PdfRenderOutcome.Render(pdf);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
    }

    /// <summary>Proves an image whose Flate stream is complete but fails its Adler-32 checksum is still drawn: the policy is lenient, every sample decoded.</summary>
    [Fact]
    public void PdfDocument_Render_FlateImageWithBadChecksum_StillPaintsAllSamples()
    {
        // Arrange: flip the last byte of the checksum
        var image = FlateImage(
            zlib =>
            {
                zlib[^1] ^= 0xFF;
                return zlib;
            },
            out var samples);

        // The 40 x 40 image is placed 1:1 with its lower-left corner at page (5, 5): device columns 5..44, rows 55..94
        var pdf = BuildPdf("q 40 0 0 40 5 5 cm /Im0 Do Q", "/XObject << /Im0 5 0 R >>", image);

        // Act
        using var outcome = PdfRenderOutcome.Render(pdf);

        // Assert: every pixel of the placement is its sample (so a partial decode fails), and nothing else is painted
        Assert.Empty(outcome.Notes);
        for (var y = 0; y < 100; y++)
        {
            for (var x = 0; x < 100; x++)
            {
                var inside = x is >= 5 and < 45 && y is >= 55 and < 95;
                var offset = (((y - 55) * 40) + (x - 5)) * 3;
                var expected = inside ? new Rgba32(samples[offset], samples[offset + 1], samples[offset + 2], 255) : default;
                Assert.Equal(expected, outcome.Surface[x, y]);
            }
        }
    }

    /// <summary>Proves the one-component sample conversion rethrows <see cref="InvalidDataException"/> (unwrapped) for truncated samples.</summary>
    [Fact]
    public void PdfDocument_ConvertSamplesToRaster_TruncatedGraySamples_ThrowsInvalidDataException()
    {
        // Arrange
        var samples = new byte[1];

        // Act & Assert: a 4 x 1 gray image needs 4 samples
        Assert.Throws<InvalidDataException>(() =>
            InvokeConvertSamplesToRaster(PdfDocument.PdfColorSpace.DeviceGray, samples, 4, 1, 1));
    }

    /// <summary>Proves the multi-component DeviceN conversion rethrows <see cref="InvalidDataException"/> (unwrapped) for truncated samples.</summary>
    [Fact]
    public void PdfDocument_ConvertSamplesToRaster_TruncatedDeviceNSamples_ThrowsInvalidDataException()
    {
        // Arrange: a two-colorant DeviceN space whose tint transform discards both inputs
        var function = new PdfDocument.PostScriptFunction(
            "{ 0 }"u8.ToArray(),
            [0.0, 1.0, 0.0, 1.0],
            [0, 1, 0, 1, 0, 1]);
        var space = PdfDocument.PdfColorSpace.Tint(
            PdfDocument.PdfColorSpace.Family.DeviceN,
            ["C0", "C1"],
            PdfDocument.PdfColorSpace.DeviceRGB,
            function);
        var samples = new byte[2];

        // Act & Assert: a 2 x 1 image needs 4 samples
        Assert.Throws<InvalidDataException>(() => InvokeConvertSamplesToRaster(space, samples, 2, 1, 2));
    }

    /// <summary>Proves the conversion helper still produces the converted surface when the samples are complete.</summary>
    [Fact]
    public void PdfDocument_ConvertSamplesToRaster_CompleteGraySamples_ReturnsConvertedSurface()
    {
        // Arrange
        byte[] samples = [0, 255];

        // Act
        using var surface = InvokeConvertSamplesToRaster(PdfDocument.PdfColorSpace.DeviceGray, samples, 2, 1, 1);

        // Assert
        Assert.Equal(new Rgba32(0, 0, 0, 255), surface[0, 0]);
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[1, 0]);
    }

    /// <summary>
    ///     Invokes the private static <c>PdfDocument.ConvertSamplesToRaster</c> via reflection,
    ///     unwrapping <see cref="TargetInvocationException"/> so the original exception type is observable.
    /// </summary>
    private static Surface InvokeConvertSamplesToRaster(
        PdfDocument.PdfColorSpace colorSpace,
        byte[] samples,
        int width,
        int height,
        int componentCount)
    {
        var method = typeof(PdfDocument).GetMethod("ConvertSamplesToRaster", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new MissingMethodException(nameof(PdfDocument), "ConvertSamplesToRaster");
        try
        {
            return ((ImageRaster)method.Invoke(null, [colorSpace, samples, width, height, componentCount, false])!).Surface;
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }
}
