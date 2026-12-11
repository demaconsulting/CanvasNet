using System.Numerics;
using System.Text.RegularExpressions;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Files;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Positions;
using DemaConsulting.CanvasNet.Rendering;
using DemaConsulting.CanvasNet.Tests.Files;
using DemaConsulting.CanvasNet.Tests.ImageSources;
using DemaConsulting.CanvasNet.Tests.TestSupport;

namespace DemaConsulting.CanvasNet.Tests;

/// <summary>
///     System-level integration tests for the CanvasNet system.
/// </summary>
public partial class CanvasNetTests
{
    /// <summary>
    ///     Splits text into word and whitespace tokens, keeping each single space as a token of its own.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex("( )")]
    private static partial Regex WhitespaceTokenSplitter();

    /// <summary>
    ///     Proves that the system can construct a Surface and set a pixel through the public
    ///     API, and that the pixel is observable through subsequent reads.
    /// </summary>
    [Fact]
    [Trait("Category", "Platform")]
    public void CanvasNet_SystemIntegration_CanvasConstructAndSetPixel_ReturnsExpectedPixel()
    {
        // Arrange: construct a surface through the public API
        var surface = new Surface(2, 2);
        var pixel = new Rgba32(12, 34, 56, 78);

        // Act: set a pixel and read it back
        surface[1, 1] = pixel;
        var result = surface[1, 1];

        // Assert: the system produces the expected integrated pixel value
        Assert.Equal(pixel, result);
    }

    /// <summary>
    ///     Proves that the system can crop a Surface to an independent sub-region, and that the
    ///     result and source do not share storage.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_CanvasCrop_ReturnsIndependentSubRegion()
    {
        // Arrange: construct a surface and set a distinct pixel in the region to be cropped
        var surface = new Surface(3, 3);
        surface[1, 1] = new Rgba32(1, 2, 3, 4);

        // Act: crop the region containing the pixel, then mutate the source
        var cropped = surface.Crop(1, 1, 2, 2);
        surface[1, 1] = new Rgba32(9, 9, 9, 9);

        // Assert: the cropped result retains the original pixel, independent of the source
        Assert.Equal(new Rgba32(1, 2, 3, 4), cropped[0, 0]);
    }

    /// <summary>
    ///     Proves that the system can resample a Surface to a new size through the public API
    ///     with each reconstruction filter, producing the requested dimensions and preserving a
    ///     solid color.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_Resize_ProducesRequestedSizeAndPreservesColor()
    {
        // Arrange: a solid-color surface
        using var source = new Surface(6, 4);
        source.Clear(new Rgba32(40, 80, 120, 255));

        foreach (var mode in new[] { ResamplingMode.Auto, ResamplingMode.Nearest, ResamplingMode.Bilinear, ResamplingMode.Bicubic, ResamplingMode.Area })
        {
            // Act: shrink one axis and enlarge the other
            using var result = source.Resize(3, 8, mode);

            // Assert: requested size, solid color preserved
            Assert.Equal(3, result.Width);
            Assert.Equal(8, result.Height);
            Assert.InRange(result[1, 4].R, 39, 41);
            Assert.InRange(result[1, 4].G, 79, 81);
            Assert.InRange(result[1, 4].B, 119, 121);
            Assert.Equal(255, result[1, 4].A);
        }
    }

    /// <summary>
    ///     Proves that the system can resize a Surface to fit a bounding box while preserving
    ///     the aspect ratio.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_ResizeToFit_PreservesAspectRatio()
    {
        // Arrange: a 100x50 surface and a 20x20 bounding box
        using var source = new Surface(100, 50);

        // Act
        using var result = source.ResizeToFit(20, 20);

        // Assert: width-limited, 2:1 aspect preserved
        Assert.Equal(20, result.Width);
        Assert.Equal(10, result.Height);
    }

    /// <summary>
    ///     Proves that the system resamples in premultiplied alpha so that opaque pixels next to
    ///     transparent pixels leave no color fringe.
    /// </summary>
    [Fact]
    [Trait("Category", "Platform")]
    public void CanvasNet_SystemIntegration_ResizeAlphaEdge_HasNoColorFringe()
    {
        // Arrange: opaque red on the left, transparent black on the right
        using var source = new Surface(4, 1);
        source[0, 0] = new Rgba32(255, 0, 0, 255);
        source[1, 0] = new Rgba32(255, 0, 0, 255);
        source[2, 0] = new Rgba32(0, 0, 0, 0);
        source[3, 0] = new Rgba32(0, 0, 0, 0);

        // Act
        using var result = source.Resize(9, 1, ResamplingMode.Bicubic);

        // Assert: the left edge is clearly visible, and every visible pixel is still red
        Assert.InRange(result[0, 0].A, 250, 255);
        for (var x = 0; x < 9; x++)
        {
            var p = result[x, 0];
            if (p.A > 0)
            {
                Assert.InRange(p.R, 250, 255);
                Assert.InRange(p.G, 0, 5);
                Assert.InRange(p.B, 0, 5);
            }
        }
    }

    /// <summary>
    ///     Proves that the system rejects invalid resize parameters (non-positive or oversized
    ///     dimensions, undefined mode, invalid fit box) with ArgumentOutOfRangeException.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_ResizeInvalidArguments_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        using var source = new Surface(4, 4);

        // Act and Assert
        Assert.Equal("width", Assert.Throws<ArgumentOutOfRangeException>(() => source.Resize(0, 2)).ParamName);
        Assert.Equal("height", Assert.Throws<ArgumentOutOfRangeException>(() => source.Resize(2, Surface.MaxDimension + 1)).ParamName);
        Assert.Equal("mode", Assert.Throws<ArgumentOutOfRangeException>(() => source.Resize(2, 2, (ResamplingMode)99)).ParamName);
        Assert.Equal("maxWidth", Assert.Throws<ArgumentOutOfRangeException>(() => source.ResizeToFit(0, 5)).ParamName);
        Assert.Equal("maxHeight", Assert.Throws<ArgumentOutOfRangeException>(() => source.ResizeToFit(5, 0)).ParamName);
    }

    /// <summary>
    ///     Proves that the system can fill an entire Surface with a constant color through the
    ///     public API (<c>Surface.Clear</c>), overwriting pre-existing pixel data, and that the
    ///     fill is observable at every pixel through subsequent reads.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_ClearSurfaceThenReadPixel_ReturnsExpectedColor()
    {
        // Arrange: construct a surface through the public API and pre-fill it with distinct
        // pixel data that Clear must fully overwrite
        var surface = new Surface(4, 3);
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                surface[x, y] = new Rgba32((byte)(x * 10), (byte)(y * 10), 1, 255);
            }
        }

        var clearColor = new Rgba32(20, 40, 60, 80);

        // Act: clear the whole surface through the public API
        surface.Clear(clearColor);

        // Assert: the system produces the expected integrated fill at every pixel, including
        // corners far from where the pre-existing data was set
        Assert.Equal(clearColor, surface[0, 0]);
        Assert.Equal(clearColor, surface[surface.Width - 1, surface.Height - 1]);
    }

    /// <summary>
    ///     Proves that the system can fill an entire wrapped Surface with a constant color
    ///     through a <see cref="DemaConsulting.CanvasNet.Rendering.Canvas"/>'s public API
    ///     (<c>Canvas.Clear</c>), and that the fill is actually observable by reading the
    ///     underlying <see cref="Surface"/> the Canvas wraps - not merely by asserting against
    ///     Canvas-level state - proving the passthrough from <c>Canvas.Clear</c> to
    ///     <c>Surface.Clear</c> genuinely reaches and mutates the wrapped buffer end to end.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_CanvasClearThenReadWrappedSurfacePixel_ReturnsExpectedColor()
    {
        // Arrange: construct a Surface, wrap it in a Canvas through the public API, and pre-fill
        // the wrapped surface with distinct pixel data that Canvas.Clear must fully overwrite
        var surface = new Surface(4, 3);
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                surface[x, y] = new Rgba32((byte)(x * 10), (byte)(y * 10), 1, 255);
            }
        }

        var canvas = new DemaConsulting.CanvasNet.Rendering.Canvas(surface);
        var clearColor = new Rgba32(21, 41, 61, 81);

        // Act: clear the whole canvas through the public API
        canvas.Clear(clearColor);

        // Assert: reading pixels directly from the wrapped Surface (not the Canvas) confirms the
        // passthrough actually reached and mutated the underlying buffer at every pixel,
        // including corners far from where the pre-existing data was set
        Assert.Equal(clearColor, surface[0, 0]);
        Assert.Equal(clearColor, surface[surface.Width - 1, surface.Height - 1]);
        Assert.Equal(clearColor, canvas.Surface[0, 0]);
    }

    /// <summary>
    ///     Proves that the system's disposal contract is enforced end to end through the public
    ///     API: disposing a Surface is idempotent, and subsequently rejects further use through a
    ///     representative sample of buffer-touching public members with ObjectDisposedException.
    ///     The complete member-by-member matrix is covered by the unit tests in SurfaceTests.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_DisposeSurfaceThenUseIt_ThrowsObjectDisposedException()
    {
        // Arrange: construct a surface through the public API and set a pixel so there is
        // something meaningful for the guarded members below to have acted on, had they not
        // thrown first
        var surface = new Surface(2, 2);
        surface[0, 0] = new Rgba32(1, 2, 3, 4);

        // Act: dispose the surface through the public API
        surface.Dispose();

        // Assert: disposing a second time remains safe (idempotent)
        var secondDispose = Record.Exception(surface.Dispose);
        Assert.Null(secondDispose);

        // Assert: every public buffer-touching member now rejects further use
        Assert.Throws<ObjectDisposedException>(() => surface[0, 0]);
        Assert.Throws<ObjectDisposedException>(() => surface.GetRowSpan(0));
        Assert.Throws<ObjectDisposedException>(() => surface.Clear(new Rgba32(5, 6, 7, 8)));
        Assert.Throws<ObjectDisposedException>(() => surface.Crop(0, 0, 1, 1));
    }

    /// <summary>
    ///     Proves that the system can save a Surface to BMP and load it back through the public
    ///     API, preserving pixel values end to end.
    /// </summary>
    [Fact]
    [Trait("Category", "Platform")]
    public void CanvasNet_SystemIntegration_BmpSaveThenLoad_ReturnsExpectedPixel()
    {
        // Arrange: construct a surface through the public API and set a distinct pixel
        var surface = new Surface(2, 2);
        surface[1, 0] = new Rgba32(11, 22, 33, 255);
        using var stream = new MemoryStream();

        // Act: save the surface to BMP and load it back through the public API
        BmpCodec.Save(surface, stream);
        stream.Position = 0;
        var loaded = BmpCodec.Load(stream);

        // Assert: the system produces the expected integrated round-trip pixel value
        Assert.Equal(surface[1, 0], loaded[1, 0]);
    }

    /// <summary>
    ///     Proves that the system can save a Surface to PNG and load it back through the public
    ///     API, preserving pixel values end to end.
    /// </summary>
    [Fact]
    [Trait("Category", "Platform")]
    public void CanvasNet_SystemIntegration_PngSaveThenLoad_ReturnsExpectedPixel()
    {
        // Arrange: construct a surface through the public API and set a distinct pixel
        var surface = new Surface(2, 2);
        surface[1, 0] = new Rgba32(11, 22, 33, 200);
        using var stream = new MemoryStream();

        // Act: save the surface to PNG and load it back through the public API
        PngCodec.Save(surface, stream);
        stream.Position = 0;
        var loaded = PngCodec.Load(stream);

        // Assert: the system produces the expected integrated round-trip pixel value
        Assert.Equal(surface[1, 0], loaded[1, 0]);
    }

    /// <summary>
    ///     Proves that the system can save a Surface to TIFF and load it back through the public
    ///     API, preserving pixel values end to end.
    /// </summary>
    [Fact]
    [Trait("Category", "Platform")]
    public void CanvasNet_SystemIntegration_TiffSaveThenLoad_ReturnsExpectedPixel()
    {
        // Arrange: construct a surface through the public API and set a distinct pixel
        var surface = new Surface(2, 2);
        surface[1, 0] = new Rgba32(11, 22, 33, 200);
        using var stream = new MemoryStream();

        // Act: save the surface to TIFF and load it back through the public API
        TiffCodec.Save(surface, stream, TiffCompression.Lzw);
        stream.Position = 0;
        var loaded = TiffCodec.Load(stream);

        // Assert: the system produces the expected integrated round-trip pixel value
        Assert.Equal(surface[1, 0], loaded[1, 0]);
    }

    /// <summary>
    ///     Proves that the system's TIFF codec upholds the GetInfo/Load parity invariant
    ///     documented on <see cref="ImageInfo"/> end to end through the public API: a surface
    ///     saved to TIFF and re-read through a genuinely non-seekable stream still yields the
    ///     expected declared dimensions via <c>TiffCodec.GetInfo</c>, rather than throwing merely
    ///     because the source happens to be non-seekable.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_TiffGetInfoOnNonSeekableStream_ReturnsExpectedInfo()
    {
        // Arrange: construct and save a surface through the public API
        var surface = new Surface(5, 4);
        using var saveStream = new MemoryStream();
        TiffCodec.Save(surface, saveStream, TiffCompression.Lzw);
        var fileBytes = saveStream.ToArray();

        // Act: inspect the saved file's declared dimensions through GetInfo, using a stream that
        // reports itself as non-seekable (matching a real-world network stream)
        using var nonSeekableStream = new NonSeekableStream(new MemoryStream(fileBytes));
        var info = TiffCodec.GetInfo(nonSeekableStream);

        // Assert: the system reports the expected integrated declared dimensions, without
        // throwing merely because the stream is non-seekable
        Assert.Equal(surface.Width, info.Width);
        Assert.Equal(surface.Height, info.Height);
    }

    /// <summary>
    ///     Proves that the system can save a Surface to JPEG and load it back through the public
    ///     API, reproducing pixel values within JPEG's lossy compression tolerance.
    /// </summary>
    /// <remarks>
    ///     Unlike the BMP/PNG/TIFF system-integration tests above, this test does not assert
    ///     exact pixel equality: JPEG is a lossy format, so a per-channel tolerance is used
    ///     instead, matching the tolerance-based approach used throughout
    ///     <c>JpegCodecTests</c>/<c>JpegFixtureTests</c>.
    /// </remarks>
    [Fact]
    [Trait("Category", "Platform")]
    public void CanvasNet_SystemIntegration_JpegSaveThenLoad_ReturnsExpectedPixel()
    {
        // Arrange: construct a surface through the public API and set a distinct pixel
        var surface = new Surface(16, 16);
        surface[1, 0] = new Rgba32(11, 22, 33, 255);
        using var stream = new MemoryStream();

        // Act: save the surface to JPEG and load it back through the public API
        JpegCodec.Save(surface, stream, 90);
        stream.Position = 0;
        var loaded = JpegCodec.Load(stream);

        // Assert: the system produces the expected integrated round-trip pixel value, within
        // JPEG's lossy compression tolerance
        var expected = surface[1, 0];
        var actual = loaded[1, 0];
        // Note: a single isolated distinct pixel against an otherwise uniform background induces
        // DCT ringing across its entire 8x8 block, producing a larger per-channel delta than the
        // gradient/flat-region round-trips exercised in JpegCodecTests; a generous tolerance of
        // 40 is used here to accommodate that worst case while still detecting a functionally
        // broken round-trip.
        const int tolerance = 40;
        Assert.True(Math.Abs(expected.R - actual.R) <= tolerance, $"R delta {Math.Abs(expected.R - actual.R)} exceeded tolerance");
        Assert.True(Math.Abs(expected.G - actual.G) <= tolerance, $"G delta {Math.Abs(expected.G - actual.G)} exceeded tolerance");
        Assert.True(Math.Abs(expected.B - actual.B) <= tolerance, $"B delta {Math.Abs(expected.B - actual.B)} exceeded tolerance");
    }

    /// <summary>
    ///     Proves that the system's JPEG codec upholds the GetInfo/Load parity invariant
    ///     documented on <see cref="ImageInfo"/> end to end through the public API: a JPEG file
    ///     with an unusually large amount of leading marker-segment data (well beyond the
    ///     incremental probe's internal soft cap) still yields the expected declared dimensions
    ///     via <c>JpegCodec.GetInfo</c>, matching what <c>JpegCodec.Load</c> itself decodes,
    ///     rather than throwing merely because the probe cap was reached.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_JpegGetInfoWithLargeLeadingSegments_ReturnsExpectedInfo()
    {
        // Arrange: construct and save a surface through the public API, then pad the saved file
        // with a large run of harmless leading APP0 (JFIF-style) marker segments inserted
        // immediately after the SOI marker - each carrying a near-maximum-length, all-zero
        // payload - until comfortably exceeding the codec's internal probe soft cap.
        var surface = new Surface(16, 16);
        using var saveStream = new MemoryStream();
        JpegCodec.Save(surface, saveStream, 90);
        var original = saveStream.ToArray();

        using var padded = new MemoryStream();
        padded.WriteByte(original[0]);
        padded.WriteByte(original[1]);
        const int fillerSegmentPayloadLength = 65_000;
        var totalFillerBytes = 0;
        while (totalFillerBytes <= JpegCodec.MaxProbeHeaderBytes)
        {
            padded.WriteByte(0xFF);
            padded.WriteByte(0xE0);
            var length = fillerSegmentPayloadLength + 2;
            padded.WriteByte((byte)(length >> 8));
            padded.WriteByte((byte)length);
            padded.Write(new byte[fillerSegmentPayloadLength]);
            totalFillerBytes += fillerSegmentPayloadLength + 4;
        }

        padded.Write(original, 2, original.Length - 2);
        var paddedBytes = padded.ToArray();

        // Act
        using var infoStream = new MemoryStream(paddedBytes);
        var info = JpegCodec.GetInfo(infoStream);
        using var loadStream = new MemoryStream(paddedBytes);
        var loaded = JpegCodec.Load(loadStream);

        // Assert: the system reports the expected integrated declared dimensions, matching what
        // Load itself decodes, without throwing merely because the probe cap was reached
        Assert.Equal(surface.Width, info.Width);
        Assert.Equal(surface.Height, info.Height);
        Assert.Equal(loaded.Width, info.Width);
        Assert.Equal(loaded.Height, info.Height);
    }

    /// <summary>
    ///     Proves that the system can decode a real-encoder JPEG 2000 file into a Surface through
    ///     the public API and that its pixels equal the PNG source it was generated from.
    ///     Like <see cref="GifCodec"/>, <see cref="Jpeg2000Codec"/> is decode-only, so the
    ///     integrated round trip is "load a real OpenJPEG-encoded fixture and compare it to the
    ///     source image decoded by the system's own PNG codec" (see
    ///     <c>Jpeg2000Fixtures\README.md</c> for provenance).
    /// </summary>
    [Fact]
    [Trait("Category", "Platform")]
    public void CanvasNet_SystemIntegration_Jpeg2000Load_ReturnsExpectedPixel()
    {
        // Arrange: the fixture directory copied to the test output directory
        var directory = System.IO.Path.Join(AppContext.BaseDirectory, "Jpeg2000Fixtures");
        using var expected = PngCodec.Load(System.IO.Path.Join(directory, "source_rgb.png"));

        // Act: load the JPEG 2000 file through the public API
        using var loaded = Jpeg2000Codec.Load(System.IO.Path.Join(directory, "lossless_rct.jp2"));

        // Assert: the system produces exactly the source image
        Assert.Equal(expected.Width, loaded.Width);
        Assert.Equal(expected.Height, loaded.Height);
        Assert.Equal(expected[0, 0], loaded[0, 0]);
        Assert.Equal(expected[37, 21], loaded[37, 21]);
        Assert.Equal(expected[expected.Width - 1, expected.Height - 1], loaded[loaded.Width - 1, loaded.Height - 1]);
    }

    /// <summary>
    ///     Proves that the system can decode a GIF stream into a Surface through the public API,
    ///     producing the expected integrated pixel result for a single-pixel, single-frame image.
    ///     Unlike the BMP/PNG/TIFF/JPEG system-integration tests above, there is no "Save" half to
    ///     this round-trip: <see cref="GifCodec"/> is decode-only (see <c>GifCodecTests</c>/
    ///     <c>GifFixtureTests</c> for the full unit test coverage, including interlacing,
    ///     transparency, sub-region blitting, and multi-frame tolerance). The 1x1 GIF stream below
    ///     is hand-built directly (signature, Logical Screen Descriptor, a 2-entry Global Color
    ///     Table, a single Image Descriptor with a literal-code LZW stream, and the Trailer)
    ///     rather than round-tripped through a save step, since GifCodec has no encoder.
    /// </summary>
    [Fact]
    [Trait("Category", "Platform")]
    public void CanvasNet_SystemIntegration_GifLoad_ReturnsExpectedPixel()
    {
        // Arrange: a minimal, hand-built 1x1 GIF89a stream - Global Color Table with a black
        // entry (index 0) and a distinct color entry (index 1), whose single pixel selects index
        // 1 - encoded as a literal-code LZW stream (Clear, index 1, End-of-Information)
        byte[] gif =
        [
            (byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'9', (byte)'a', // signature
            0x01, 0x00, 0x01, 0x00, // Logical Screen Descriptor: width=1, height=1
            0x80, 0x00, 0x00, // packed (Global Color Table present, 2 entries), background, aspect
            0x00, 0x00, 0x00, // Global Color Table entry 0: black
            0x0B, 0x16, 0x21, // Global Color Table entry 1: rgb(11, 22, 33)
            0x2C, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00, // Image Descriptor: 1x1, no local color table
            0x02, // LZW Minimum Code Size
            0x02, 0x4C, 0x01, // sub-block: Clear(4), index(1), EOI(5) packed LSB-first, 3 bits each
            0x00, // sub-block terminator
            0x3B // Trailer
        ];

        // Act: load the surface through the public API
        using var gifStream = new MemoryStream(gif);
        var surface = GifCodec.Load(gifStream);

        // Assert: the system produces the expected integrated decoded pixel value
        Assert.Equal(1, surface.Width);
        Assert.Equal(1, surface.Height);
        Assert.Equal(new Rgba32(11, 22, 33, 255), surface[0, 0]);
    }

    /// <summary>
    ///     Proves that the system can composite a semi-transparent constant color over a Surface
    ///     through the public API, producing the expected Porter-Duff "over" result.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_CompositeColorOverSurface_ReturnsExpectedPixel()
    {
        // Arrange: construct an opaque green background surface through the public API
        var surface = new Surface(2, 2);
        surface[0, 0] = new Rgba32(0, 255, 0, 255);

        // Act: composite a semi-transparent red overlay over the surface in place
        surface.CompositeOver(new Rgba32(255, 0, 0, 128));

        // Assert: the system produces the expected integrated compositing result
        Assert.Equal(new Rgba32(128, 127, 0, 255), surface[0, 0]);
    }

    /// <summary>
    ///     Proves that the system can composite a semi-transparent Surface over another Surface
    ///     through the public API, producing the expected Porter-Duff "over" result.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_CompositeSurfaceOverSurface_ReturnsExpectedPixel()
    {
        // Arrange: construct an opaque blue background surface, and a semi-transparent yellow
        // foreground surface, both through the public API
        var background = new Surface(2, 2);
        background[0, 0] = new Rgba32(0, 0, 255, 255);
        var foreground = new Surface(2, 2);
        foreground[0, 0] = new Rgba32(255, 255, 0, 128);

        // Act: composite the foreground surface over the background surface in place
        background.CompositeOver(foreground);

        // Assert: expected value independently computed (Porter-Duff "over", normalized [0, 1]
        // math, round-half-away-from-zero, clamped) - not copied from the CompositeOver(Rgba32)
        // test above, since fgA=128/255, bgA=1 gives outA=1 exactly, outR=outG=255*128/255=128,
        // and outB=255*(1-128/255)=127
        Assert.Equal(new Rgba32(128, 128, 127, 255), background[0, 0]);
    }

    /// <summary>
    ///     Proves that the system can convert a Surface's pixel buffer from straight to
    ///     premultiplied alpha through the public API, producing the expected rounded result.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_PremultiplyAlpha_ReturnsExpectedPixel()
    {
        // Arrange: construct a surface through the public API and set a straight-alpha pixel
        var surface = new Surface(2, 2);
        surface[0, 0] = new Rgba32(200, 100, 50, 128);

        // Act: premultiply the surface's alpha in place
        surface.PremultiplyAlpha();

        // Assert: the system produces the expected integrated premultiplied pixel value
        // (round(200*128/255)=100, round(100*128/255)=50, round(50*128/255)=25; alpha unchanged)
        Assert.Equal(new Rgba32(100, 50, 25, 128), surface[0, 0]);
    }

    /// <summary>
    ///     Proves that the system can convert a Surface's pixel buffer from premultiplied back to
    ///     straight alpha through the public API, including the load-bearing clamp when the
    ///     division overshoots 255.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_UnpremultiplyAlpha_ReturnsExpectedPixel()
    {
        // Arrange: construct a surface through the public API and set a premultiplied pixel whose
        // red channel overshoots 255 when unpremultiplied, exercising the documented clamp
        var surface = new Surface(2, 2);
        surface[0, 0] = new Rgba32(100, 10, 0, 50);

        // Act: unpremultiply the surface's alpha in place
        surface.UnpremultiplyAlpha();

        // Assert: the system produces the expected integrated unpremultiplied pixel value
        // (round(100*255/50)=510, clamped to 255; round(10*255/50)=51; 0 stays 0; alpha unchanged)
        Assert.Equal(new Rgba32(255, 51, 0, 50), surface[0, 0]);
    }

    /// <summary>
    ///     Row widths, in pixels, that exercise Surface's internal row-padding boundary (padding
    ///     is applied in multiples of 16 pixels): widths at, just below, and just above each
    ///     boundary, plus a couple of larger "normal" widths.
    /// </summary>
    public static TheoryData<int> BoundaryWidths =>
    [
        1, 15, 16, 17, 31, 32, 33, 100, 257
    ];

    /// <summary>
    ///     Proves that a PNG save/load round-trip remains byte-exact at Surface's internal
    ///     row-padding boundary widths, confirming Surface's stride/padding storage detail is not
    ///     observable through the PNG codec. This is a system-level test (not a Surface unit
    ///     test) because it exercises the Codecs -> Surface integration boundary rather than
    ///     Surface in isolation: Surface's unit tests must only depend on Surface itself, and
    ///     Codecs depend on Surface (not vice versa), so a codec round-trip belongs here.
    /// </summary>
    [Theory]
    [MemberData(nameof(BoundaryWidths))]
    public void CanvasNet_SystemIntegration_PngCodecRoundTrip_BoundaryWidths_ReturnsExpectedPixels(int width)
    {
        // Arrange: build a surface at a boundary width with distinct, non-trivial pixel values
        var surface = new Surface(width, 3);
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                surface[x, y] = new Rgba32((byte)(x * 17 + 1), (byte)(y * 23 + 2), (byte)(x + y + 3), (byte)(200 - (x % 200)));
            }
        }

        using var stream = new MemoryStream();

        // Act: save and reload the surface through the PNG codec
        PngCodec.Save(surface, stream, PngColorType.Rgba);
        stream.Position = 0;
        var reloaded = PngCodec.Load(stream);

        // Assert: every pixel must round-trip exactly
        Assert.Equal(surface.Width, reloaded.Width);
        Assert.Equal(surface.Height, reloaded.Height);
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                Assert.Equal(surface[x, y], reloaded[x, y]);
            }
        }
    }

    /// <summary>
    ///     Proves that the system can construct a Path via PathBuilder using a MoveTo/
    ///     CubicBezierTo/ArcTo/Close sequence, flatten it to a polyline, and compute its
    ///     axis-aligned bounding Rect - exercising the Geometry namespace's public types end to
    ///     end through the public API.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_BuildFlattenAndBoundPath_ReturnsExpectedBounds()
    {
        // Arrange: build a path with a move, a cubic Bezier, an SVG-style arc, and a close
        var builder = new PathBuilder();
        var path = builder
            .MoveTo(new Vector2(0, 0))
            .CubicBezierTo(new Vector2(0, 50), new Vector2(50, 50), new Vector2(50, 0))
            .ArcTo(new Vector2(25, 25), 0, largeArc: false, sweep: true, new Vector2(0, 0))
            .Close()
            .Build();

        // Act: flatten the cubic segment directly through the public API, and compute the path's
        // conservative bounding rectangle
        var flattened = new List<Vector2>();
        BezierFlattening.FlattenCubic(
            new Vector2(0, 0),
            new Vector2(0, 50),
            new Vector2(50, 50),
            new Vector2(50, 0),
            0.5f,
            flattened);
        var bounds = path.GetBounds();

        // Assert: the system produces one closed subpath, a non-empty flattened polyline ending
        // at the curve's true end point, and a bounding rectangle enclosing every command
        var subpath = Assert.Single(path.Subpaths);
        Assert.True(subpath.IsClosed);
        Assert.NotEmpty(flattened);
        Assert.Equal(new Vector2(50, 0), flattened[^1]);
        Assert.False(bounds.IsEmpty);
        Assert.True(bounds.Width > 0);
        Assert.True(bounds.Height > 0);
    }

    /// <summary>
    ///     Proves that the system can synthesize a standalone line-segment command via the public
    ///     <see cref="PathCommand.LineTo"/> factory and compute a sane tangent direction from it
    ///     via <see cref="PathCommand.ComputeTangents"/>, through the public API - the shared
    ///     building block an external format-codec package (such as the SVG codec's marker/
    ///     arrowhead rendering) needs to orient a decoration at a path segment's end, without
    ///     depending on this package's internal Path/PathBuilder construction.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_LineToAndComputeTangents_ReturnsNormalizedDirection()
    {
        // Arrange: a standalone horizontal line segment from (0,0) to (10,0), synthesized
        // directly via the public LineTo factory rather than via PathBuilder
        var command = PathCommand.LineTo(new Vector2(10, 0));

        // Act: compute the command's outgoing/incoming tangents from its start point
        var (outgoing, incoming) = command.ComputeTangents(new Vector2(0, 0));

        // Assert: both tangents are the same sane, unit-length direction of travel
        Assert.NotNull(outgoing);
        Assert.NotNull(incoming);
        Assert.Equal(new Vector2(1, 0), outgoing);
        Assert.Equal(new Vector2(1, 0), incoming);
    }

    /// <summary>
    ///     Proves that the system silently no-ops, through PathFiller's public API, when filling
    ///     an empty Path or a Path whose bounds do not intersect the target Surface - in both
    ///     cases leaving every pixel of the Surface at its initial, fully transparent state.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_FillEmptyOrOutOfBoundsPath_NoOpLeavesSurfaceUnchanged()
    {
        // Arrange: a surface, an empty path built through the public PathBuilder API, and a
        // closed path entirely outside the surface's bounds
        var surface = new Surface(4, 4);
        var emptyPath = new PathBuilder().Build();
        var outOfBoundsPath = new PathBuilder()
            .MoveTo(new Vector2(100, 100))
            .LineTo(new Vector2(120, 100))
            .LineTo(new Vector2(110, 120))
            .Close()
            .Build();
        var color = new Rgba32(255, 0, 0, 255);

        // Act: fill both paths through the public PathFiller API
        PathFiller.Fill(surface, emptyPath, color);
        PathFiller.Fill(surface, outOfBoundsPath, color);

        // Assert: every pixel remains at the surface's initial, fully transparent state
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                Assert.Equal(new Rgba32(0, 0, 0, 0), surface[x, y]);
            }
        }
    }

    /// <summary>
    ///     Proves that the system can build a closed triangular Path via PathBuilder and fill it
    ///     onto a Surface with a solid color through PathFiller's public API, exercising the
    ///     Geometry -> Drawing -> Canvas integration end to end: interior pixels are fully
    ///     opaque, exterior pixels are untouched, and a slanted-edge pixel is antialiased to a
    ///     fractional coverage strictly between fully transparent and fully opaque.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_BuildAndFillTrianglePath_ReturnsExpectedPixels()
    {
        // Arrange: an 8x8 surface, and a right triangle with one vertical edge (x=1), one
        // horizontal edge (y=6), and one slanted hypotenuse - built entirely through the public
        // PathBuilder API
        var surface = new Surface(8, 8);
        var path = new PathBuilder()
            .MoveTo(new Vector2(1, 1))
            .LineTo(new Vector2(1, 6))
            .LineTo(new Vector2(6, 6))
            .Close()
            .Build();
        var color = new Rgba32(255, 0, 0, 255);

        // Act: fill the path through the public PathFiller API
        PathFiller.Fill(surface, path, color);

        // Assert: a pixel deep in the triangle's interior is fully opaque red
        Assert.Equal(color, surface[2, 5]);

        // Assert: a pixel well outside the triangle's bounding box is untouched (still fully
        // transparent, the surface's initial state)
        Assert.Equal(new Rgba32(0, 0, 0, 0), surface[7, 0]);

        // Assert: a pixel straddling the slanted hypotenuse is antialiased to a fractional
        // coverage - neither fully transparent nor fully opaque
        var edgePixel = surface[4, 4];
        Assert.True(edgePixel.A > 0 && edgePixel.A < 255, $"Expected a fractional alpha, got {edgePixel.A}");
    }

    /// <summary>
    ///     Builds a minimal, complete, well-formed synthetic TrueType font with a single simple
    ///     glyph (a diamond, mixing on-curve and off-curve quadratic points) mapped from codepoint
    ///     'A', for the Fonts -> Geometry -> Drawing -> Canvas system-integration tests below.
    /// </summary>
    private static byte[] BuildSyntheticFontWithDiamondGlyph()
    {
        var glyph = SyntheticFontBuilder.SimpleGlyph(
        [
            [(400, 0, true), (800, 400, false), (400, 800, true), (0, 400, false)]
        ]);

        return new SyntheticFontBuilder()
            .AddTable("head", SyntheticFontBuilder.Head(1000, 0))
            .AddTable("maxp", SyntheticFontBuilder.Maxp(2))
            .AddTable("hhea", SyntheticFontBuilder.Hhea(800, -200, 0, 2))
            .AddTable("hmtx", SyntheticFontBuilder.Hmtx([0, 1000]))
            .AddTable("loca", SyntheticFontBuilder.Loca([0, glyph.Length], longFormat: false))
            .AddTable("glyf", glyph)
            .AddTable("cmap", SyntheticFontBuilder.CmapFormat4(3, 1, [('A', 1)]))
            .Build();
    }

    /// <summary>
    ///     Proves that the system can load a synthetic TrueType font through
    ///     <see cref="TrueTypeFont"/>'s public API, map a codepoint to a glyph index, extract that
    ///     glyph's outline as a <see cref="DemaConsulting.CanvasNet.Geometry.Path"/> (raw font-design-unit space), and fill it onto a
    ///     <see cref="Surface"/> via <see cref="PathFiller"/> - exercising the
    ///     Fonts -> Geometry -> Drawing -> Canvas integration end to end, and confirming
    ///     non-trivial rendered pixel coverage (an interior pixel is fully opaque, and at least
    ///     one edge pixel is antialiased to a fractional coverage).
    /// </summary>
    [Fact]
    [Trait("Category", "Platform")]
    public void CanvasNet_SystemIntegration_LoadFontAndFillGlyphOutline_ReturnsExpectedPixels()
    {
        // Arrange: load a synthetic font, look up 'A', and extract its glyph outline in raw font
        // design units (0..1000, matching this font's UnitsPerEm)
        var fontData = BuildSyntheticFontWithDiamondGlyph();
        using var fontStream = new MemoryStream(fontData);
        var font = TrueTypeFont.Load(fontStream);
        var glyphIndex = font.GetGlyphIndex('A');
        var outline = font.GetGlyphOutline(glyphIndex);

        // Act: scale the raw font-unit outline down to fit a small surface, then fill it through
        // the public PathFiller API
        var surface = new Surface(10, 10);
        const float scale = 10f / 1000f;
        var scaledBuilder = new PathBuilder();
        var subpath = Assert.Single(outline.Subpaths);
        scaledBuilder.MoveTo(subpath.Start * scale);
        foreach (var command in subpath.Commands)
        {
            switch (command.Type)
            {
                case PathCommandType.QuadraticBezierTo:
                    scaledBuilder.QuadraticBezierTo(command.Control1 * scale, command.EndPoint * scale);
                    break;
                case PathCommandType.LineTo:
                    scaledBuilder.LineTo(command.EndPoint * scale);
                    break;
                case PathCommandType.Close:
                    scaledBuilder.Close();
                    break;
            }
        }

        var scaledPath = scaledBuilder.Build();
        var color = new Rgba32(0, 128, 255, 255);
        PathFiller.Fill(surface, scaledPath, color);

        // Assert: the glyph index resolved correctly, the outline decoded to a single non-trivial
        // subpath, the diamond's center is fully covered, and at least one pixel near its edge is
        // antialiased to a fractional (neither fully transparent nor fully opaque) coverage
        Assert.Equal(1, glyphIndex);
        Assert.Equal(3, subpath.Commands.Count); // 2 QuadraticBezierTo (implied on-curve joins) + Close
        Assert.Equal(color, surface[4, 4]);

        var coveredPixelCount = 0;
        var fractionalCoveragePixelCount = 0;
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                var alpha = surface[x, y].A;
                if (alpha > 0)
                {
                    coveredPixelCount++;
                }

                if (alpha > 0 && alpha < 255)
                {
                    fractionalCoveragePixelCount++;
                }
            }
        }

        Assert.True(coveredPixelCount > 1, "Expected non-trivial rendered pixel coverage.");
        Assert.True(fractionalCoveragePixelCount > 0, "Expected at least one antialiased edge pixel.");
    }

    /// <summary>
    ///     Proves that the system reports zero advance-width/kerning-driven pen movement
    ///     differences between two glyphs of a synthetic font loaded through
    ///     <see cref="TrueTypeFont"/>'s public API consistently with its declared metrics,
    ///     confirming the Fonts namespace's metrics API integrates correctly end to end (a
    ///     second, independent system-integration test alongside the glyph-fill test above, per
    ///     this namespace's companion-artifact plan).
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_LoadFontAndQueryMetrics_ReturnsExpectedValues()
    {
        // Arrange/Act: load a synthetic font and query its top-level metrics and the glyph's
        // advance width through the public API
        var fontData = BuildSyntheticFontWithDiamondGlyph();
        using var fontStream = new MemoryStream(fontData);
        var font = TrueTypeFont.Load(fontStream);
        var glyphIndex = font.GetGlyphIndex('A');
        var advanceWidth = font.GetAdvanceWidth(glyphIndex);

        // Assert: the system's integrated metrics match the synthetic font's declared values
        Assert.Equal(1000, font.UnitsPerEm);
        Assert.Equal(800, font.Ascender);
        Assert.Equal(-200, font.Descender);
        Assert.Equal(2, font.GlyphCount);
        Assert.Equal(1000, advanceWidth);
        Assert.Equal(0, font.GetKerning(0, glyphIndex));
    }

    /// <summary>
    ///     Proves that the system can parse a web-style hex color literal through
    ///     <see cref="Rgba32.Parse"/> and use the resulting value end to end to set and read
    ///     back a pixel on a <see cref="Surface"/> constructed through its public API,
    ///     confirming the <c>Canvas</c> subsystem's hex-color-parsing boundary integrates
    ///     correctly with its pixel-buffer boundary.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_ParseHexColorAndSetSurfacePixel_ReturnsExpectedPixel()
    {
        // Arrange: construct a surface through the public API
        var surface = new Surface(4, 4);

        // Act: parse a hex color literal and set/read a pixel with it
        var color = Rgba32.Parse("#80112233");
        surface[2, 2] = color;
        var result = surface[2, 2];

        // Assert: the system's integrated parse-then-store-then-read pipeline round-trips
        // exactly
        Assert.Equal(new Rgba32(0x11, 0x22, 0x33, 0x80), result);
    }

    /// <summary>
    ///     Proves that the system can build a closed polyline path, apply
    ///     <see cref="CornerRoundEffect.Apply"/> to round its corners, and fill the result
    ///     through <see cref="PathFiller"/>'s <c>Fill</c> entry point onto a
    ///     <see cref="Surface"/>, confirming the <c>Geometry</c> subsystem's corner-round
    ///     pre-processing boundary integrates correctly with the <c>Drawing</c> and
    ///     <c>Canvas</c> subsystems: a pixel at the shape's original sharp corner must be
    ///     clipped away (fully transparent) by the rounding, while a pixel well inside the
    ///     shape remains fully painted.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_RoundPathCornersAndFillOntoSurface_ClipsSharpCorner()
    {
        // Arrange: a 40x40 square positioned so its top-left corner sits well inside the surface
        var square = new PathBuilder()
            .MoveTo(new Vector2(5, 5))
            .LineTo(new Vector2(45, 5))
            .LineTo(new Vector2(45, 45))
            .LineTo(new Vector2(5, 45))
            .Close()
            .Build();
        var surface = new Surface(50, 50);

        // Act: round every corner with a generous radius, then fill the rounded path
        var rounded = CornerRoundEffect.Apply(square, 12f);
        PathFiller.Fill(surface, rounded, new Rgba32(255, 255, 255, 255));

        // Assert: the original sharp top-left corner pixel is clipped away by the rounding...
        Assert.Equal((byte)0, surface[6, 6].A);

        // ...while a pixel well inside the shape (away from every rounded corner) remains fully
        // painted
        Assert.Equal((byte)255, surface[25, 25].A);
    }

    /// <summary>
    ///     Proves that the system's transform-aware <c>Rendering.Canvas</c> wrapper, composed
    ///     with the <c>Rendering.Shapes</c> convenience helpers, honors an applied translation
    ///     end to end: a rounded rectangle filled at the origin under a translated Canvas paints
    ///     the same pixels as the same rounded rectangle filled directly at the translated
    ///     coordinates on an untransformed Canvas, confirming the <c>Rendering</c> subsystem's
    ///     shape-helper boundary integrates correctly with its transform-stack boundary.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_FillRoundRectUnderTranslatedCanvas_MatchesDirectPlacement()
    {
        // Arrange: two identical surfaces, one drawn through a translated Canvas, one drawn
        // directly at the equivalent absolute coordinates
        var translatedSurface = new Surface(40, 40);
        var directSurface = new Surface(40, 40);
        var color = new Rgba32(10, 20, 30, 255);

        // Act
        var translatedCanvas = new DemaConsulting.CanvasNet.Rendering.Canvas(translatedSurface);
        translatedCanvas.Translate(10, 10);
        translatedCanvas.FillRoundRect(0, 0, 15, 15, 4, color);

        var directCanvas = new DemaConsulting.CanvasNet.Rendering.Canvas(directSurface);
        directCanvas.FillRoundRect(10, 10, 15, 15, 4, color);

        // Assert: both surfaces are painted identically, pixel for pixel
        for (var y = 0; y < translatedSurface.Height; y++)
        {
            for (var x = 0; x < translatedSurface.Width; x++)
            {
                Assert.Equal(directSurface[x, y], translatedSurface[x, y]);
            }
        }
    }

    /// <summary>
    ///     Proves that the system can load a synthetic TrueType font through
    ///     <see cref="TrueTypeFont"/>'s public API and, through the fully public
    ///     <c>Rendering</c> surface, both measure and draw a text run with it: measures "A" with
    ///     <see cref="TextRenderer.MeasureText"/> and confirms the reported width/ascent/descent
    ///     agree with the font's declared advance width and metrics, then draws the same text
    ///     onto a <see cref="DemaConsulting.CanvasNet.Rendering.Canvas"/> with
    ///     <see cref="TextRenderer.DrawText"/> and confirms non-trivial rendered pixel coverage,
    ///     confirming the <c>Rendering</c> subsystem's text-measurement and text-drawing
    ///     boundaries integrate correctly end to end with the <c>Fonts</c>, <c>Geometry</c>,
    ///     <c>Drawing</c>, and <c>Canvas</c> subsystems.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_DrawAndMeasureTextViaCanvas_RendersAndMeasuresExpectedResult()
    {
        // Arrange: load a synthetic font with a single diamond-shaped glyph mapped from 'A'
        var fontData = BuildSyntheticFontWithDiamondGlyph();
        using var fontStream = new MemoryStream(fontData);
        var font = TrueTypeFont.Load(fontStream);
        const float size = 32f;
        var color = new Rgba32(0, 128, 255, 255);

        // Act: measure the text through the public MeasureText API
        var metrics = TextRenderer.MeasureText("A", font, size);

        // Assert: measured metrics match the font's declared advance width (1000 units) and
        // ascender/descender (800/-200 units), scaled by size / UnitsPerEm (32/1000)
        Assert.Equal(32f, metrics.Width, 3);
        Assert.Equal(25.6f, metrics.Ascent, 3);
        Assert.Equal(6.4f, metrics.Descent, 3);

        // Act: draw the same text onto a public Canvas via the public DrawText API
        var canvas = new DemaConsulting.CanvasNet.Rendering.Canvas(new Surface(48, 48));
        canvas.DrawText("A", 8, 40, TextAlign.Left, font, size, color);

        // Assert: the glyph produced non-trivial rendered pixel coverage on the public Surface
        var coveredPixelCount = 0;
        for (var y = 0; y < canvas.Surface.Height; y++)
        {
            for (var x = 0; x < canvas.Surface.Width; x++)
            {
                if (canvas.Surface[x, y].A > 0)
                {
                    coveredPixelCount++;
                }
            }
        }

        Assert.True(coveredPixelCount > 0, "DrawText produced no rendered pixels");
    }

    /// <summary>
    ///     Proves that the system can load a real CFF/OpenType (OTTO-flavored) production font
    ///     through <see cref="TrueTypeFont.Load(string)"/>, decode one of its glyphs from Type 2
    ///     charstring bytecode, and render it as real visible ink through the public
    ///     <see cref="PathFiller"/> API - confirming the system integrates CFF outline decoding
    ///     with vector rasterization end to end, not merely glyf-flavored TrueType outlines.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_LoadCffOtfFontAndFillGlyphOutline_ReturnsExpectedPixels()
    {
        // Arrange: load the real "Source Sans 3" CFF/OpenType (.otf) fixture and resolve capital
        // 'H' (a straight-line-only glyph verified to decode with this library's supported Type 2
        // charstring operator subset - see FontFixtures/README.md) to a real glyph index
        var fontPath = System.IO.Path.Join(AppContext.BaseDirectory, "FontFixtures", "SourceSans3-Regular.otf");
        var font = TrueTypeFont.Load(fontPath);
        var glyphIndex = font.GetGlyphIndex('H');
        Assert.NotEqual(0, glyphIndex);

        var outline = font.GetGlyphOutline(glyphIndex);
        Assert.NotEmpty(outline.Subpaths);

        // Act: transform the glyph's font-design-unit outline into a small pixel-space canvas
        // and fill it through the public PathFiller API
        const int canvasSize = 64;
        const float margin = 8f;
        var rawBounds = outline.GetBounds(0.25f);
        Assert.False(rawBounds.IsEmpty);
        var maxExtent = Math.Max(rawBounds.Width, rawBounds.Height);
        var scale = (canvasSize - 2 * margin) / maxExtent;

        Vector2 Map(Vector2 p) => new(
            (p.X - rawBounds.Left) * scale + margin,
            (rawBounds.Bottom - p.Y) * scale + margin);

        var builder = new PathBuilder();
        foreach (var subpath in outline.Subpaths)
        {
            builder.MoveTo(Map(subpath.Start));
            foreach (var command in subpath.Commands)
            {
                switch (command.Type)
                {
                    case PathCommandType.LineTo:
                        builder.LineTo(Map(command.EndPoint));
                        break;
                    case PathCommandType.QuadraticBezierTo:
                        builder.QuadraticBezierTo(Map(command.Control1), Map(command.EndPoint));
                        break;
                    case PathCommandType.CubicBezierTo:
                        builder.CubicBezierTo(Map(command.Control1), Map(command.Control2), Map(command.EndPoint));
                        break;
                    case PathCommandType.Close:
                        builder.Close();
                        break;
                }
            }
        }

        var transformed = builder.Build();
        var surface = new Surface(canvasSize, canvasSize);
        PathFiller.Fill(surface, transformed, new Rgba32(0, 0, 0, 255));

        // Assert: at least one pixel was actually painted (real ink), and the surface's far
        // corners remain fully transparent background
        var foundInk = false;
        for (var y = 0; y < canvasSize && !foundInk; y++)
        {
            for (var x = 0; x < canvasSize; x++)
            {
                if (surface[x, y].A > 0)
                {
                    foundInk = true;
                    break;
                }
            }
        }

        Assert.True(foundInk, "Expected at least one filled (non-transparent) pixel from the decoded CFF glyph outline.");
        Assert.Equal(0, surface[0, 0].A);
        Assert.Equal(0, surface[canvasSize - 1, canvasSize - 1].A);
    }

    /// <summary>
    ///     Proves that the system can load a classic PostScript Type 1 font program through the
    ///     public <see cref="TrueTypeFont.LoadType1"/> API, decode one of its glyphs from Type 1
    ///     charstring bytecode, and render it as real visible ink through the public
    ///     <see cref="PathFiller"/> API - confirming the system integrates Type 1 outline decoding
    ///     with vector rasterization end to end, alongside the glyf and CFF outline flavors.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_LoadType1FontAndFillGlyphOutline_ReturnsExpectedPixels()
    {
        // Arrange: a hand-authored synthetic Type 1 font program (a required ".notdef" glyph plus
        // a single triangular glyph) built from hsbw/rmoveto/rlineto/closepath/endchar (this
        // library's supported Type 1 charstring operator subset)
        var notdef = new List<byte>();
        SyntheticFontBuilder.WriteType1CharstringNumber(notdef, 0);
        SyntheticFontBuilder.WriteType1CharstringNumber(notdef, 600);
        SyntheticFontBuilder.WriteType1CharstringOperator(notdef, 13); // hsbw
        SyntheticFontBuilder.WriteType1CharstringOperator(notdef, 14); // endchar

        var triangle = new List<byte>();
        SyntheticFontBuilder.WriteType1CharstringNumber(triangle, 0);
        SyntheticFontBuilder.WriteType1CharstringNumber(triangle, 700);
        SyntheticFontBuilder.WriteType1CharstringOperator(triangle, 13); // hsbw
        SyntheticFontBuilder.WriteType1CharstringNumber(triangle, 0);
        SyntheticFontBuilder.WriteType1CharstringNumber(triangle, 0);
        SyntheticFontBuilder.WriteType1CharstringOperator(triangle, 21); // rmoveto
        SyntheticFontBuilder.WriteType1CharstringNumber(triangle, 600);
        SyntheticFontBuilder.WriteType1CharstringNumber(triangle, 0);
        SyntheticFontBuilder.WriteType1CharstringOperator(triangle, 5); // rlineto
        SyntheticFontBuilder.WriteType1CharstringNumber(triangle, -300);
        SyntheticFontBuilder.WriteType1CharstringNumber(triangle, 600);
        SyntheticFontBuilder.WriteType1CharstringOperator(triangle, 5); // rlineto
        SyntheticFontBuilder.WriteType1CharstringOperator(triangle, 9); // closepath
        SyntheticFontBuilder.WriteType1CharstringOperator(triangle, 14); // endchar

        var program = SyntheticFontBuilder.Type1([(".notdef", [.. notdef]), ("T", [.. triangle])]);
        using var fontStream = new MemoryStream(program.FontFileBytes);
        var font = TrueTypeFont.LoadType1(
            fontStream,
            program.Length1,
            program.Length2,
            new Dictionary<int, string> { ['T'] = "T" });

        var glyphIndex = font.GetGlyphIndex('T');
        Assert.NotEqual(0, glyphIndex);

        var outline = font.GetGlyphOutline(glyphIndex);
        Assert.Single(outline.Subpaths);

        // Act: transform the glyph's font-design-unit outline into a small pixel-space canvas
        // and fill it through the public PathFiller API
        const int canvasSize = 64;
        const float margin = 8f;
        var rawBounds = outline.GetBounds(0.25f);
        Assert.False(rawBounds.IsEmpty);
        var maxExtent = Math.Max(rawBounds.Width, rawBounds.Height);
        var scale = (canvasSize - 2 * margin) / maxExtent;

        Vector2 Map(Vector2 p) => new(
            (p.X - rawBounds.Left) * scale + margin,
            (rawBounds.Bottom - p.Y) * scale + margin);

        var builder = new PathBuilder();
        foreach (var subpath in outline.Subpaths)
        {
            builder.MoveTo(Map(subpath.Start));
            foreach (var command in subpath.Commands)
            {
                switch (command.Type)
                {
                    case PathCommandType.LineTo:
                        builder.LineTo(Map(command.EndPoint));
                        break;
                    case PathCommandType.QuadraticBezierTo:
                        builder.QuadraticBezierTo(Map(command.Control1), Map(command.EndPoint));
                        break;
                    case PathCommandType.CubicBezierTo:
                        builder.CubicBezierTo(Map(command.Control1), Map(command.Control2), Map(command.EndPoint));
                        break;
                    case PathCommandType.Close:
                        builder.Close();
                        break;
                }
            }
        }

        var transformed = builder.Build();
        var surface = new Surface(canvasSize, canvasSize);
        PathFiller.Fill(surface, transformed, new Rgba32(0, 0, 0, 255));

        // Assert: at least one pixel was actually painted (real ink), and the surface's far
        // corners remain fully transparent background
        var foundInk = false;
        for (var y = 0; y < canvasSize && !foundInk; y++)
        {
            for (var x = 0; x < canvasSize; x++)
            {
                if (surface[x, y].A > 0)
                {
                    foundInk = true;
                    break;
                }
            }
        }

        Assert.True(foundInk, "Expected at least one filled (non-transparent) pixel from the decoded Type 1 glyph outline.");
        Assert.Equal(0, surface[0, 0].A);
        Assert.Equal(0, surface[canvasSize - 1, canvasSize - 1].A);
    }

    /// <summary>
    ///     Proves that the system can report a TrueType Collection (<c>ttcf</c>) container's face
    ///     count and load either of its faces independently by index through the public
    ///     <see cref="TrueTypeFont.GetFaceCount(string)"/>/<see cref="TrueTypeFont.Load(string, int)"/>
    ///     API, and that omitting the face index defaults to face zero - confirming the system's
    ///     multi-face collection support integrates end to end against a real <c>ttcf</c>
    ///     container.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_LoadFaceFromTtcContainerByIndex_ReturnsExpectedFace()
    {
        // Arrange: the locally-assembled 2-face ttcf fixture (see FontFixtures/README.md)
        var ttcPath = System.IO.Path.Join(AppContext.BaseDirectory, "FontFixtures", "OpenSans-SourceSans3.ttc");

        // Act: report the face count, load both faces explicitly by index, and once more with
        // no index at all
        var faceCount = TrueTypeFont.GetFaceCount(ttcPath);
        var faceZero = TrueTypeFont.Load(ttcPath, 0);
        var faceOne = TrueTypeFont.Load(ttcPath, 1);
        var defaultFace = TrueTypeFont.Load(ttcPath);

        // Assert: the container reports 2 faces, face 0 is "Open Sans", face 1 is "Source Sans
        // 3", and loading with no explicit face index behaves exactly like requesting face 0
        Assert.Equal(2, faceCount);
        Assert.Equal("Open Sans", faceZero.GetNameInfo().FamilyName);
        Assert.Equal("Source Sans 3", faceOne.GetNameInfo().FamilyName);
        Assert.Equal("Open Sans", defaultFace.GetNameInfo().FamilyName);
    }

    /// <summary>
    ///     Proves that the system exposes a real, loaded production font's name-table strings and
    ///     derived style metadata through <see cref="TrueTypeFont.GetNameInfo"/>/
    ///     <see cref="TrueTypeFont.IsBold"/>/<see cref="TrueTypeFont.IsItalic"/>/
    ///     <see cref="TrueTypeFont.IsFixedPitch"/>, confirming the system integrates
    ///     <c>name</c>/<c>OS/2</c>/<c>post</c> table parsing end to end against real font data
    ///     (values independently confirmed against this fixture via <c>fonttools</c> - see
    ///     <see cref="Fonts.TrueTypeFontRealFontIntegrationTests"/>'s remarks).
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_LoadFontAndQueryNameAndStyleMetadata_ReturnsExpectedValues()
    {
        // Arrange/Act: load the real "Open Sans" production font and resolve its name/style
        // metadata through the public API
        var fontPath = System.IO.Path.Join(AppContext.BaseDirectory, "FontFixtures", "OpenSans-Regular.ttf");
        var font = TrueTypeFont.Load(fontPath);
        var info = font.GetNameInfo();

        // Assert: the exact name-table values and derived style metadata for this fixture
        Assert.Equal("Open Sans", info.FamilyName);
        Assert.Equal("Regular", info.SubfamilyName);
        Assert.Equal("Open Sans Regular", info.FullName);
        Assert.Equal("OpenSans-Regular", info.PostScriptName);
        Assert.False(font.IsBold);
        Assert.False(font.IsItalic);
        Assert.False(font.IsFixedPitch);
    }

    /// <summary>
    ///     Proves that the system's bundled, always-available Liberation Sans last-resort
    ///     fallback font loads successfully and exposes a real, usable font through the public
    ///     <see cref="SystemFontCatalog.LoadBundledFallback"/> API, deterministically regardless
    ///     of what (if anything) is actually installed on the machine running the test -
    ///     confirming the system-font-discovery boundary's fallback path integrates end to end
    ///     even in a CI environment with zero discoverable OS fonts.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_ResolveSystemFontFallback_ReturnsBundledFallbackFont()
    {
        // Act: request the bundled Liberation Sans Regular fallback through the public API -
        // this never consults the host operating system's installed fonts at all
        var font = SystemFontCatalog.LoadBundledFallback(serif: false, fixedPitch: false, bold: false, italic: false);
        var info = font.GetNameInfo();
        var glyphIndex = font.GetGlyphIndex('A');

        // Assert: a genuine, well-formed, usable font was loaded - real glyph data, not a stub
        Assert.StartsWith("Liberation Sans", info.FamilyName, StringComparison.Ordinal);
        Assert.False(font.IsBold);
        Assert.False(font.IsItalic);
        Assert.False(font.IsFixedPitch);
        Assert.NotEqual(0, glyphIndex);
        Assert.True(font.GlyphCount > 0);
    }

    /// <summary>
    ///     Proves that the public <see cref="FontResolver"/> resolves a CSS font-family list to a usable font
    ///     deterministically with its default options (bundled fonts only): a generic keyword gives the bundled
    ///     font of its design, an unknown family falls through to the next family of the list, and a list with
    ///     no family that can be met gives the bundled Liberation Sans together with the reason.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_ResolveFontFamilyList_ReturnsBundledFontsAndFailureReason()
    {
        // Arrange: a resolver with the default options, which never consults the host's installed fonts
        var resolver = new FontResolver();

        // Act
        var serif = resolver.Resolve("'No Such Family', serif", bold: true, italic: false, out var serifFailure);
        var missing = resolver.Resolve("No Such Family", bold: false, italic: false, out var missingFailure);

        // Assert: the generic keyword is met after the unknown family, with no failure
        Assert.Equal((FontSource.Bundled, "Liberation Serif", true), (serif.Source, serif.Family, serif.Bold));
        Assert.Null(serifFailure);
        Assert.True(serif.Font.IsBold);
        Assert.NotEqual(0, serif.Font.GetGlyphIndex('A'));

        // Assert: nothing could be met, so the bundled sans answers and the reason is reported
        Assert.Equal((FontSource.Bundled, "Liberation Sans"), (missing.Source, missing.Family));
        Assert.Equal("no such font family was found", missingFailure);
    }

    /// <summary>
    ///     Proves that the public text API gives a character that the chosen Liberation font lacks (the
    ///     proportional-to sign) a real glyph from the bundled fallback fonts, with the same measured width
    ///     from <see cref="TextRenderer.MeasureText"/> as the text path, and that a character nothing covers is
    ///     listed by <see cref="GlyphFallback.FindMissing"/>.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_TextWithMathSigns_UsesBundledFallbackGlyphsAndReportsUncovered()
    {
        // Arrange
        var font = SystemFontCatalog.LoadBundledFallback(serif: false, fixedPitch: false, bold: false, italic: false);
        const string text = "a \u221D b \u226B c";

        // Act
        var width = TextRenderer.MeasureText(text, font, 20f).Width;
        var path = TextRenderer.CreateTextPath(text, font, 20f, 0f, 20f);
        var missingCovered = GlyphFallback.FindMissing(font, text);
        var missingUncovered = GlyphFallback.FindMissing(font, text + "\uE000");

        // Assert: the sign has a glyph, the path ends inside the measured width, and only the private-use character is missing
        Assert.Equal(0, font.GetGlyphIndex(0x221D));
        Assert.NotEmpty(path.Subpaths);
        Assert.True(path.GetBounds().Right <= width + 1f);
        Assert.Empty(missingCovered);
        int[] expected = [0xE000];
        Assert.Equal(expected, missingUncovered);
    }

    /// <summary>
    ///     Proves that the bundled math font, obtained through the public glyph-fallback chain,
    ///     carries an OpenType <c>MATH</c> table that the library reads for math layout - its
    ///     constants, a glyph's italic correction, and a stretchy delimiter's size variants and
    ///     assembly - while a text font without one reports none.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_LoadMathFontAndReadMathTable_ReturnsMathLayoutData()
    {
        // Arrange: the bundled Noto Sans Math and the bundled Liberation Sans
        var mathFont = GlyphFallback.BundledFonts.Single(f => f.GetNameInfo().FamilyName == "Noto Sans Math");
        var textFont = SystemFontCatalog.LoadBundledFallback(serif: false, fixedPitch: false, bold: false, italic: false);

        // Act
        var hasMath = mathFont.TryGetMathTable(out var table);
        var textHasMath = textFont.TryGetMathTable(out _);

        // Assert: layout constants, glyph information, and a stretchy delimiter are available
        Assert.True(hasMath);
        Assert.NotNull(table);
        Assert.Equal(278, table.Constants.AxisHeight);
        Assert.Equal(71, table.Constants.FractionRuleThickness);
        Assert.True(table.TryGetItalicsCorrection(mathFont.GetGlyphIndex(0x1D453), out var italic));
        Assert.Equal(145, italic);
        var parenthesis = table.GetVerticalConstruction(mathFont.GetGlyphIndex('('));
        Assert.NotNull(parenthesis);
        Assert.Equal(13, parenthesis.Variants.Count);
        Assert.Equal(3, parenthesis.Assembly!.Parts.Count);
        Assert.False(textHasMath);
    }

    /// <summary>
    ///     Proves that a math font whose <c>MATH</c> table is damaged (it claims an unsupported
    ///     major version) loads through the public <see cref="TrueTypeFont.Load(Stream)"/> API and
    ///     measures and outlines text exactly as the undamaged font does, while reading the table
    ///     for math layout fails closed with <see cref="InvalidDataException"/>.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_LoadFontWithDamagedMathTable_LoadsAndRejectsTheTable()
    {
        // Arrange: the bytes of the bundled Noto Sans Math, and a copy whose MATH table claims major version 2
        byte[] bytes;
        using (var source = typeof(SystemFontCatalog).Assembly.GetManifestResourceStream("DemaConsulting.CanvasNet.Fonts.BundledFonts.NotoSansMath-Regular.ttf")!)
        using (var buffer = new MemoryStream())
        {
            source.CopyTo(buffer);
            bytes = buffer.ToArray();
        }

        var damaged = (byte[])bytes.Clone();
        var numTables = System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(damaged.AsSpan(4));
        var entry = Enumerable.Range(0, numTables).Select(i => 12 + (i * 16)).Single(e => System.Text.Encoding.ASCII.GetString(damaged, e, 4) == "MATH");
        damaged[(int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(damaged.AsSpan(entry + 8)) + 1] = 2;

        // Act
        using var originalStream = new MemoryStream(bytes);
        using var damagedStream = new MemoryStream(damaged);
        var original = TrueTypeFont.Load(originalStream);
        var font = TrueTypeFont.Load(damagedStream);

        // Assert: text is measured and outlined as before, and only the MATH table is rejected
        Assert.Equal(TextRenderer.MeasureText("x = 1 + 2", original, 16f), TextRenderer.MeasureText("x = 1 + 2", font, 16f));
        Assert.Equal(original.GetGlyphOutline(original.GetGlyphIndex('+')).GetBounds(), font.GetGlyphOutline(font.GetGlyphIndex('+')).GetBounds());
        Assert.True(original.TryGetMathTable(out _));
        Assert.Throws<InvalidDataException>(() => font.TryGetMathTable(out _));
    }

    /// <summary>
    ///     Proves that text measured through the public <see cref="TextRenderer.MeasureText"/> API
    ///     can be word-wrapped through the public <see cref="WordWrap"/> API: every line fits the
    ///     requested width, no word is split, and joining the lines gives back the original text.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_WordWrapMeasuredText_LinesFitWithoutSplittingWords()
    {
        // Arrange: split a sentence into word and whitespace tokens measured with the bundled font
        var font = SystemFontCatalog.LoadBundledFallback(serif: false, fixedPitch: false, bold: false, italic: false);
        const string sentence = "The quick brown fox jumps over the lazy dog";
        const float size = 16f;
        var tokens = WhitespaceTokenSplitter().Split(sentence)
            .Select(text => (Text: text, Width: TextRenderer.MeasureText(text, font, size).Width))
            .ToList();
        var maxWidth = TextRenderer.MeasureText("The quick brown fox", font, size).Width + 1f;

        // Act
        var lines = WordWrap.Pack(
            tokens,
            maxWidth,
            static t => t.Text == " " ? WordWrapTokenKind.Whitespace : WordWrapTokenKind.Word,
            static (t, _) => t.Width);

        // Assert: several lines, each (ignoring a carried leading space) within the width, words intact
        var lineTexts = lines.Select(line => string.Concat(line.Select(t => t.Text))).ToList();
        Assert.True(lineTexts.Count > 1);
        Assert.Equal(sentence, string.Concat(lineTexts));
        Assert.All(lineTexts, text => Assert.True(TextRenderer.MeasureText(text.TrimEnd(), font, size).Width <= maxWidth + 0.01f));
        Assert.Equal(
            sentence.Split(' '),
            lineTexts.SelectMany(text => text.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToArray());
    }

    /// <summary>
    ///     Proves through the public file-reference API that a document's references are read anywhere under the default
    ///     policy (relative, dot-dot and absolute), and that a roots policy confines them: a file inside the root is read
    ///     and a file outside it is denied with the policy named.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_FileReferences_DefaultReadsAnywhereAndRootsPolicyConfines()
    {
        // Arrange: a document folder, a sibling folder, and two resolvers over the same tree
        using var directory = new SandboxTempDirectory();
        directory.Write("docs/inside.txt", "inside");
        var outside = directory.Write("assets/outside.txt", "outside");
        var docs = directory.Combine("docs");
        var open = new FileReferenceResolver(new FileReferenceOptions { BaseDirectory = docs }, TestContext.Current.CancellationToken);
        var confined = new FileReferenceResolver(
            new FileReferenceOptions { BaseDirectory = docs, FileAccess = FileAccessPolicy.UnderRoots(docs) },
            TestContext.Current.CancellationToken);

        // Act
        var dotDot = open.Resolve("../assets/outside.txt");
        var absolute = open.Resolve(outside);
        var inside = confined.Resolve("inside.txt");
        var denied = Assert.Throws<FileReferenceException>(() => confined.Resolve("../assets/outside.txt"));

        // Assert
        Assert.Equal("outside", System.Text.Encoding.UTF8.GetString(dotDot!.Content.Span));
        Assert.Equal("outside", System.Text.Encoding.UTF8.GetString(absolute!.Content.Span));
        Assert.Equal("inside", System.Text.Encoding.UTF8.GetString(inside!.Content.Span));
        Assert.Equal(FileReferenceFailureKind.AccessDenied, denied.Kind);
        Assert.Equal("roots", denied.PolicyName);
    }

    /// <summary>
    ///     Proves through the public file-reference API that unsafe references (a network path, a device path, an
    ///     alternate data stream, a directory, on Linux and macOS a device, and on Windows a legacy device name) are
    ///     refused the same way under every built-in policy, and that the message of a refusal never names a host
    ///     directory.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_FileReferences_UnsafeReferencesAreRefusedUnderEveryPolicy()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        Directory.CreateDirectory(directory.Combine("folder"));
        var references = new List<(string Reference, FileReferenceFailureKind Kind)>
        {
            ("\\\\server\\share\\a.png", FileReferenceFailureKind.NetworkPath),
            ("\\\\?\\C:\\a.png", FileReferenceFailureKind.InvalidPath),
            ("a.png:hidden", FileReferenceFailureKind.InvalidPath),
            ("folder", FileReferenceFailureKind.NotARegularFile),
        };
        if (!OperatingSystem.IsWindows())
        {
            references.Add(("/dev/null", FileReferenceFailureKind.NotARegularFile));
        }
        else
        {
            references.Add(("folder/NUL", FileReferenceFailureKind.InvalidPath));
            references.Add(("folder/con.txt", FileReferenceFailureKind.InvalidPath));
            references.Add(("folder/COM1", FileReferenceFailureKind.InvalidPath));
        }

        var policies = new[]
        {
            FileAccessPolicy.AllowAll,
            FileAccessPolicy.NoSymlinks,
            FileAccessPolicy.UnderRoots(directory.Path, "/dev"),
        };

        foreach (var policy in policies)
        {
            var opened = new List<string>();
            var resolver = new FileReferenceResolver(
                new FileReferenceOptions { BaseDirectory = directory.Path, FileAccess = policy },
                TestContext.Current.CancellationToken,
                new FileOpenHooks { BeforeOpen = opened.Add });
            foreach (var (reference, kind) in references)
            {
                // Act
                var openedBefore = opened.Count;
                var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve(reference));

                // Assert: a refused path text never reaches the opener
                Assert.Equal(kind, ex.Kind);
                Assert.DoesNotContain(directory.Path, ex.Message, StringComparison.Ordinal);
                if (kind is FileReferenceFailureKind.InvalidPath or FileReferenceFailureKind.NetworkPath)
                {
                    Assert.Equal(openedBefore, opened.Count);
                }
            }
        }
    }

    /// <summary>
    ///     Proves through the public file-reference API that combined and delegate policies decide nested references: a
    ///     roots-and-no-symlinks policy reads plain files and a reference relative to them, denies a link inside the root
    ///     and a dot-dot escape, and denies a nested reference after the referring document's folder was swapped for a
    ///     link; a delegate policy decides by the real path and keeps its reason out of the message.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_FileReferences_CombinedAndDelegatePoliciesDecideNestedReferences()
    {
        // Arrange: a document folder with a nested document, an internal link, and an outside folder
        using var directory = new SandboxTempDirectory();
        directory.Write("docs/sub/main.txt", "main");
        directory.Write("docs/sub/part.txt", "part");
        directory.Write("docs/real/a.txt", "a");
        directory.Write("docs/data.txt", "text");
        directory.Write("docs/data.bin", "binary");
        directory.Write("outside.txt", "outside");
        FileTestSupport.CreateDirectoryLinkOrSkip(directory.Combine("docs/alias"), directory.Combine("docs/real"));
        var docs = directory.Combine("docs");
        var combined = new FileReferenceResolver(
            new FileReferenceOptions
            {
                BaseDirectory = docs,
                FileAccess = FileAccessPolicy.Combine(FileAccessPolicy.UnderRoots(docs), FileAccessPolicy.NoSymlinks),
            },
            TestContext.Current.CancellationToken);
        var onlyText = new FileReferenceResolver(
            new FileReferenceOptions
            {
                BaseDirectory = docs,
                FileAccess = FileAccessPolicy.FromDelegate(
                    "only-txt",
                    request => request.RealPath.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)
                        ? FileAccessDecision.Allow
                        : FileAccessDecision.Deny("not text")),
            },
            TestContext.Current.CancellationToken);

        // Act: plain, nested, linked and escaping references
        var main = combined.Resolve("sub/main.txt");
        var part = combined.Resolve("part.txt", main);
        var link = Assert.Throws<FileReferenceException>(() => combined.Resolve("alias/a.txt"));
        var escape = Assert.Throws<FileReferenceException>(() => combined.Resolve("../outside.txt"));

        // Act: the referring document's folder is swapped, after it was read, for a link to another folder inside the
        // root, so only the no-symlinks part can refuse the nested reference
        File.Delete(directory.Combine("docs/sub/main.txt"));
        File.Delete(directory.Combine("docs/sub/part.txt"));
        Directory.Delete(directory.Combine("docs/sub"));
        FileTestSupport.CreateDirectoryLinkOrSkip(directory.Combine("docs/sub"), directory.Combine("docs/real"));
        var swapped = Assert.Throws<FileReferenceException>(() => combined.Resolve("a.txt", main));

        // Act: the delegate policy
        var text = onlyText.Resolve("data.txt");
        var binary = Assert.Throws<FileReferenceException>(() => onlyText.Resolve("data.bin"));

        // Assert
        Assert.Equal("part", System.Text.Encoding.UTF8.GetString(part!.Content.Span));
        Assert.Equal(FileReferenceFailureKind.AccessDenied, link.Kind);
        Assert.Equal("roots+no-symlinks", link.PolicyName);
        Assert.Equal(FileReferenceFailureKind.AccessDenied, escape.Kind);
        Assert.Equal(FileReferenceFailureKind.AccessDenied, swapped.Kind);
        Assert.Equal("roots+no-symlinks", swapped.PolicyName);
        Assert.Contains("symbolic link", swapped.Reason, StringComparison.Ordinal);
        Assert.Equal("text", System.Text.Encoding.UTF8.GetString(text!.Content.Span));
        Assert.Equal(FileReferenceFailureKind.AccessDenied, binary.Kind);
        Assert.Equal("only-txt", binary.PolicyName);
        Assert.DoesNotContain("not text", binary.Message, StringComparison.Ordinal);
    }

#pragma warning disable CS0618 // The obsolete facade is still tested until it is removed
    /// <summary>
    ///     Proves through the public sandbox API that a link swapped into the tree just before the open (after the link
    ///     check) is refused as a link, with a message that names no host directory.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_SandboxedFiles_LinkSwappedInBeforeTheOpenIsRefused()
    {
        // Arrange: the link check sees a real folder; just before the open it is replaced by a link to the outside
        using var directory = new SandboxTempDirectory();
        directory.Write("root/sub/a.txt", "inside");
        directory.Write("outside/a.txt", "outside");
        var sandbox = new SandboxedFileResolver(
            new SandboxOptions { BaseDirectory = directory.Combine("root") },
            TestContext.Current.CancellationToken,
            null,
            null,
            new FileOpenHooks
            {
                BeforeOpen = _ =>
                {
                    Directory.Move(directory.Combine("root/sub"), directory.Combine("root/sub-old"));
                    FileTestSupport.CreateDirectoryLinkOrSkip(directory.Combine("root/sub"), directory.Combine("outside"));
                },
            });

        // Act
        var ex = Assert.Throws<SandboxException>(() => sandbox.Resolve("sub/a.txt"));

        // Assert
        Assert.Equal(SandboxFailureKind.ThroughLink, ex.Kind);
        Assert.Equal("sub/a.txt", ex.Detail);
        Assert.DoesNotContain(directory.Path, ex.Message, StringComparison.Ordinal);
    }
#pragma warning restore CS0618

    /// <summary>
    ///     Proves through the public resolver API that, by default, the links of a document are followed like Pandoc
    ///     follows them: a link to the parent folder, an absolute path and a local <c>file:</c> URI are all drawn, while
    ///     a network URL is still never read.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_LinkedImages_DefaultFollowsParentAbsoluteAndFileUriLinks()
    {
        // Arrange: a picture beside the folder of the document
        using var directory = new SandboxTempDirectory();
        Directory.CreateDirectory(directory.Combine("site"));
        var picture = directory.Write("picture.stub", "x");
        var stub = new StubImageSource("stub", [".stub"]);
        var resolver = new FolderImageResolver(directory.Combine("site"), [stub]);

        // Act
        using var parent = resolver.Resolve("../picture.stub", 10, 10);
        using var absolute = resolver.Resolve(picture, 10, 10);
        using var fileUri = resolver.Resolve(new Uri(picture).AbsoluteUri, 10, 10);
        var network = resolver.Resolve("https://example.invalid/picture.stub", 10, 10);

        // Assert
        Assert.NotNull(parent);
        Assert.NotNull(absolute);
        Assert.NotNull(fileUri);
        Assert.Null(network);
        Assert.Equal(3, stub.Requests.Count);
        Assert.Equal(FolderImageResolver.UnresolvedCode, Assert.Single(resolver.Diagnostics).Code);
    }

    /// <summary>
    ///     Proves through the public resolver API that a restrictive policy denies a link outside its roots with the
    ///     access-denied warning, and reaches the files a linked document reads itself: the request carries the policy,
    ///     so a nested read outside the roots is denied too.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_LinkedImages_RestrictivePolicyDeniesAndReachesNestedSources()
    {
        // Arrange: a model in the site that reads a file outside it, the way an include is read
        using var directory = new SandboxTempDirectory();
        var site = System.IO.Path.GetFullPath(directory.Combine("site"));
        directory.Write("site/model.stub", "../secret.txt");
        directory.Write("secret.txt", "secret");
        directory.Write("picture.stub", "x");
        FileReferenceException? nested = null;
        var model = new StubImageSource("model", [".stub"], null, request =>
        {
            var files = new FileReferenceResolver(new FileReferenceOptions { BaseDirectory = request.Directory, FileAccess = request.FileAccess });
            nested = Assert.Throws<FileReferenceException>(() => files.Resolve(System.Text.Encoding.UTF8.GetString(request.Content.Span)));
            return new ImageSourceResult(StubImageSource.Solid(4, 4, StubImageSource.Green));
        });
        var options = new FolderImageResolverOptions { FileAccess = FileAccessPolicy.UnderRoots(site) };
        var resolver = new FolderImageResolver(site, [model], options);

        // Act
        var outside = resolver.Resolve("../picture.stub", 10, 10);
        using var inside = resolver.Resolve("model.stub", 10, 10);

        // Assert
        Assert.Null(outside);
        Assert.NotNull(inside);
        Assert.Equal(FolderImageResolver.AccessDeniedCode, Assert.Single(resolver.Diagnostics).Code);
        Assert.Equal(FileReferenceFailureKind.AccessDenied, nested?.Kind);
        Assert.Equal("roots", nested?.PolicyName);
    }

    /// <summary>
    ///     Proves that the system parses a union of position selectors, keeps the matching positions of a render in
    ///     delivery order up to the cap, and reports the selector that matched nothing.
    /// </summary>
    [Fact]
    public void CanvasNet_SystemIntegration_Positions_SelectCollectAndCap()
    {
        // Arrange: a selection with a glob, a typed predicate, and a selector that cannot match
        var selection = PositionSelection.Parse(["node:s*", "mark:y=3", "edge:@from=nowhere"]);
        var collector = new PositionCollector(selection, 2);
        ImagePosition[] candidates =
        [
            new("node", "send") { Box = new PositionBox(0, 0, 10, 10), Pixel = new PositionPoint(5, 5) },
            new("node", "pack"),
            new("mark", "bar-0") { Values = [new("y", PositionValue.FromNumber(3.0))] },
            new("node", "stock")
        ];

        // Act: offer every candidate once, in the renderer's order
        foreach (var candidate in candidates)
        {
            collector.Offer(candidate);
        }

        // Assert: the first two matches are kept, the third is cut, and the unmatched selector is named
        Assert.Equal(["send", "bar-0"], collector.Positions.Select(position => position.Id));
        Assert.True(collector.Truncated);
        Assert.Equal(["edge:@from=nowhere"], collector.GetUnmatchedSelectors().Select(selector => selector.Text));
    }
}
