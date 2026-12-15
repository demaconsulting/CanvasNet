using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Tests.TestSupport;
using Component = DemaConsulting.CanvasNet.Tests.TestSupport.JpegTestEncoder.Component;

namespace DemaConsulting.CanvasNet.Tests.Codecs;

/// <summary>
///     Tests for the color models of <see cref="JpegCodec"/> beyond grayscale and YCbCr: four-component CMYK and
///     YCCK (Adobe-inverted or not), and three-component data stored as RGB, in baseline and progressive files.
/// </summary>
/// <remarks>
///     The files come from the test-only <see cref="JpegTestEncoder"/>, which writes each component exactly as given
///     (flat 8x8 blocks, so the decoded samples are exact), and from two real-encoder (Pillow/libjpeg) fixtures; see
///     <c>JpegFixtures\README.md</c>.
/// </remarks>
public class JpegCodecColorModelTests
{
    private const int Size = 16;

    private static Surface Load(byte[] jpeg)
    {
        using var stream = new MemoryStream(jpeg);
        return JpegCodec.Load(stream);
    }

    private static byte[] FixtureBytes(string name) =>
        File.ReadAllBytes(Path.Join(AppContext.BaseDirectory, "JpegFixtures", name));

    private static void AssertPixel(Surface surface, int x, int y, int r, int g, int b, int tolerance = 1)
    {
        var pixel = surface[x, y];
        Assert.InRange(pixel.R, Math.Max(0, r - tolerance), Math.Min(255, r + tolerance));
        Assert.InRange(pixel.G, Math.Max(0, g - tolerance), Math.Min(255, g + tolerance));
        Assert.InRange(pixel.B, Math.Max(0, b - tolerance), Math.Min(255, b + tolerance));
        Assert.Equal(255, pixel.A);
    }

    private static byte[] Cmyk(int c, int m, int y, int k, bool progressive = false, params byte[][] segments) =>
        JpegTestEncoder.Encode(
            Size,
            Size,
            [Component.Solid(1, c), Component.Solid(2, m), Component.Solid(3, y), Component.Solid(4, k)],
            progressive,
            segments);

    private const int PlainIds = 0x010203;

    private static byte[] Rgb(int r, int g, int b, int ids = PlainIds, bool progressive = false, params byte[][] segments) =>
        JpegTestEncoder.Encode(
            Size,
            Size,
            [Component.Solid(ids >> 16, r), Component.Solid((ids >> 8) & 0xFF, g), Component.Solid(ids & 0xFF, b)],
            progressive,
            segments);

    /// <summary>The identifiers 'R', 'G', 'B' packed for <see cref="Rgb"/>.</summary>
    private const int RgbIds = ('R' << 16) | ('G' << 8) | 'B';

    /// <summary>The BT.601 full-range RGB to YCbCr transform a JPEG encoder applies.</summary>
    private static (int Y, int Cb, int Cr) ToYCbCr(int r, int g, int b) =>
    (
        (int)Math.Round((0.299 * r) + (0.587 * g) + (0.114 * b)),
        (int)Math.Round(128 + (-0.168736 * r) - (0.331264 * g) + (0.5 * b)),
        (int)Math.Round(128 + (0.5 * r) - (0.418688 * g) - (0.081312 * b)));

    // ------------------------------------------------------------------------------------------
    // CMYK
    // ------------------------------------------------------------------------------------------

    /// <summary>Verifies that four components without an Adobe segment are plain CMYK (ink amounts, not inverted).</summary>
    [Theory]
    [InlineData(255, 0, 0, 0, 0, 255, 255)]
    [InlineData(0, 255, 0, 0, 255, 0, 255)]
    [InlineData(0, 0, 255, 0, 255, 255, 0)]
    [InlineData(0, 0, 0, 255, 0, 0, 0)]
    [InlineData(0, 0, 0, 0, 255, 255, 255)]
    [InlineData(128, 64, 32, 100, 77, 116, 136)]
    public void JpegCodec_Load_CmykWithoutAdobeSegment_ConvertsInkAmountsToRgb(int c, int m, int y, int k, int r, int g, int b)
    {
        // Arrange / Act
        using var surface = Load(Cmyk(c, m, y, k));

        // Assert
        AssertPixel(surface, 3, 5, r, g, b);
        AssertPixel(surface, 12, 12, r, g, b);
    }

    /// <summary>Verifies that Adobe-written CMYK (transform 0) is stored inverted and is un-inverted on load.</summary>
    [Theory]
    [InlineData(0, 255, 255, 255, 0, 255, 255)]
    [InlineData(255, 0, 255, 255, 255, 0, 255)]
    [InlineData(255, 255, 0, 255, 255, 255, 0)]
    [InlineData(255, 255, 255, 0, 0, 0, 0)]
    [InlineData(255, 255, 255, 255, 255, 255, 255)]
    public void JpegCodec_Load_AdobeCmyk_UndoesInvertedStorage(int c, int m, int y, int k, int r, int g, int b)
    {
        // Arrange / Act: the stored values are 255 minus the ink amounts
        using var surface = Load(Cmyk(c, m, y, k, false, JpegTestEncoder.AdobeSegment(0)));

        // Assert
        AssertPixel(surface, 8, 8, r, g, b);
    }

    /// <summary>Verifies that the CMYK conversion is the shared naive formula, the one the PDF DeviceCMYK path uses.</summary>
    [Fact]
    public void JpegCodec_Load_Cmyk_MatchesTheSharedCmykToRgbFormula()
    {
        // Arrange
        const int c = 200, m = 90, y = 20, k = 60;
        CmykConversion.ToRgb(c / 255.0, m / 255.0, y / 255.0, k / 255.0, out var r, out var g, out var b);

        // Act
        using var surface = Load(Cmyk(c, m, y, k));

        // Assert: exact, because the surface conversion reads a table built from the same formula
        Assert.Equal(new Rgba32(r, g, b, 255), surface[4, 4]);
    }

    /// <summary>Verifies that Adobe YCCK (transform 2) is converted from YCbCr to CMYK, then un-inverted.</summary>
    [Fact]
    public void JpegCodec_Load_AdobeYcck_ConvertsToCmykThenToRgb()
    {
        // Arrange: true ink amounts (200, 100, 50, 0); the file stores YCbCr of (200, 100, 50) and an inverted K of 255
        var (yy, cb, cr) = ToYCbCr(200, 100, 50);
        var jpeg = JpegTestEncoder.Encode(
            Size,
            Size,
            [Component.Solid(1, yy), Component.Solid(2, cb), Component.Solid(3, cr), Component.Solid(4, 255)],
            false,
            JpegTestEncoder.AdobeSegment(2));

        // Act
        using var surface = Load(jpeg);

        // Assert: R = 255 * (1 - 200/255), and so on
        AssertPixel(surface, 5, 9, 55, 155, 205, tolerance: 3);
    }

    /// <summary>Verifies that YCCK with a 2x2 luma and black and 1x1 chroma (the usual layout) decodes.</summary>
    [Fact]
    public void JpegCodec_Load_AdobeYcckWithSubsampledChroma_Decodes()
    {
        // Arrange
        var (yy, cb, cr) = ToYCbCr(40, 220, 130);
        var jpeg = JpegTestEncoder.Encode(
            Size,
            Size,
            [Component.Solid(1, yy, 2, 2), Component.Solid(2, cb), Component.Solid(3, cr), Component.Solid(4, 255, 2, 2)],
            false,
            JpegTestEncoder.AdobeSegment(2));

        // Act
        using var surface = Load(jpeg);

        // Assert
        AssertPixel(surface, 0, 0, 215, 35, 125, tolerance: 3);
        AssertPixel(surface, 15, 15, 215, 35, 125, tolerance: 3);
    }

    /// <summary>Verifies that a progressive CMYK file decodes like the baseline one.</summary>
    [Fact]
    public void JpegCodec_Load_ProgressiveCmyk_MatchesBaseline()
    {
        // Arrange
        using var baseline = Load(Cmyk(0, 255, 255, 255, false, JpegTestEncoder.AdobeSegment(0)));

        // Act
        using var progressive = Load(Cmyk(0, 255, 255, 255, true, JpegTestEncoder.AdobeSegment(0)));

        // Assert
        AssertPixel(progressive, 8, 8, 0, 255, 255);
        Assert.Equal(baseline[8, 8], progressive[8, 8]);
    }

    /// <summary>Verifies that progressive YCCK decodes.</summary>
    [Fact]
    public void JpegCodec_Load_ProgressiveYcck_Decodes()
    {
        // Arrange
        var (yy, cb, cr) = ToYCbCr(10, 240, 100);
        var jpeg = JpegTestEncoder.Encode(
            Size,
            Size,
            [Component.Solid(1, yy), Component.Solid(2, cb), Component.Solid(3, cr), Component.Solid(4, 200)],
            true,
            JpegTestEncoder.AdobeSegment(2));

        // Act
        using var surface = Load(jpeg);

        // Assert: true K is 255 - 200 = 55, so each channel is the ink-free value scaled by (1 - 55/255)
        var scale = 1 - (55 / 255.0);
        AssertPixel(
            surface, 7, 7, (int)Math.Round((255 - 10) * scale), (int)Math.Round((255 - 240) * scale), (int)Math.Round((255 - 100) * scale), tolerance: 4);
    }

    /// <summary>Verifies the real-encoder (Pillow) baseline and progressive Adobe CMYK fixtures: four flat quadrants.</summary>
    [Theory]
    [InlineData("cmyk_baseline.jpg")]
    [InlineData("cmyk_progressive.jpg")]
    public void JpegCodec_Load_CmykFixture_ReturnsTheQuadrantColors(string name)
    {
        // Arrange / Act
        using var surface = Load(FixtureBytes(name));

        // Assert: cyan, magenta, yellow and black ink in the four quadrants
        Assert.Equal(16, surface.Width);
        Assert.Equal(16, surface.Height);
        AssertPixel(surface, 4, 4, 0, 255, 255, tolerance: 4);
        AssertPixel(surface, 12, 4, 255, 0, 255, tolerance: 4);
        AssertPixel(surface, 4, 12, 255, 255, 0, tolerance: 4);
        AssertPixel(surface, 12, 12, 0, 0, 0, tolerance: 4);
    }

    // ------------------------------------------------------------------------------------------
    // RGB components
    // ------------------------------------------------------------------------------------------

    /// <summary>Verifies that Adobe transform 0 on three components means RGB, not YCbCr.</summary>
    [Fact]
    public void JpegCodec_Load_AdobeTransformZeroThreeComponents_IsRgb()
    {
        // Arrange / Act
        using var surface = Load(Rgb(200, 100, 50, PlainIds, false, JpegTestEncoder.AdobeSegment(0)));

        // Assert
        AssertPixel(surface, 6, 6, 200, 100, 50);
    }

    /// <summary>Verifies that Adobe transform 1 on three components is YCbCr.</summary>
    [Fact]
    public void JpegCodec_Load_AdobeTransformOneThreeComponents_IsYCbCr()
    {
        // Arrange
        var (yy, cb, cr) = ToYCbCr(200, 100, 50);

        // Act
        using var surface = Load(Rgb(yy, cb, cr, PlainIds, false, JpegTestEncoder.AdobeSegment(1)));

        // Assert
        AssertPixel(surface, 6, 6, 200, 100, 50, tolerance: 3);
    }

    /// <summary>Verifies that the component identifiers 'R', 'G', 'B' mean RGB when there is no Adobe segment.</summary>
    [Fact]
    public void JpegCodec_Load_RgbComponentIdsWithoutAdobeSegment_IsRgb()
    {
        // Arrange / Act
        using var surface = Load(Rgb(30, 160, 220, RgbIds));

        // Assert
        AssertPixel(surface, 2, 13, 30, 160, 220);
    }

    /// <summary>Verifies that the same values under the usual identifiers 1, 2, 3 are YCbCr (so the 'R', 'G', 'B' rule is what decides).</summary>
    [Fact]
    public void JpegCodec_Load_ThreeComponentsWithoutMarkerOrRgbIds_IsYCbCr()
    {
        // Arrange / Act
        using var surface = Load(Rgb(30, 160, 220));

        // Assert: Y = 30, Cb = 160, Cr = 220 as YCbCr is (159, 0, 87), not the RGB value (30, 160, 220)
        AssertPixel(surface, 2, 13, 159, 0, 87, tolerance: 2);
    }

    /// <summary>Verifies that an Adobe segment wins over the 'R', 'G', 'B' identifiers.</summary>
    [Fact]
    public void JpegCodec_Load_AdobeYCbCrWithRgbIds_IsYCbCr()
    {
        // Arrange
        var (yy, cb, cr) = ToYCbCr(90, 180, 20);

        // Act
        using var surface = Load(Rgb(yy, cb, cr, RgbIds, false, JpegTestEncoder.AdobeSegment(1)));

        // Assert
        AssertPixel(surface, 1, 1, 90, 180, 20, tolerance: 3);
    }

    /// <summary>Verifies that a progressive RGB-component file decodes as RGB.</summary>
    [Fact]
    public void JpegCodec_Load_ProgressiveRgbComponents_IsRgb()
    {
        // Arrange / Act
        using var surface = Load(Rgb(200, 100, 50, PlainIds, true, JpegTestEncoder.AdobeSegment(0)));

        // Assert
        AssertPixel(surface, 9, 3, 200, 100, 50);
    }

    // ------------------------------------------------------------------------------------------
    // Raw components (internal API used by the PDF project)
    // ------------------------------------------------------------------------------------------

    /// <summary>Verifies that the raw decode returns the stored CMYK samples (not inverted) and says an Adobe segment is present.</summary>
    [Fact]
    public void JpegCodec_DecodeComponents_AdobeCmyk_ReturnsStoredSamples()
    {
        // Arrange
        var jpeg = Cmyk(10, 20, 30, 40, false, JpegTestEncoder.AdobeSegment(0));

        // Act
        var image = JpegCodec.DecodeComponents(jpeg);

        // Assert: four bytes per pixel
        Assert.Equal(Size, image.Width);
        Assert.Equal(Size, image.Height);
        Assert.Equal(4, image.ComponentCount);
        Assert.Equal(Size * Size * 4, image.Samples.Length);
        Assert.True(image.HasAdobeMarker);
        Assert.False(image.TransformApplied);
        Assert.Equal([10, 20, 30, 40], image.Samples[..4]);
        Assert.Equal([10, 20, 30, 40], image.Samples[^4..]);
    }

    /// <summary>Verifies that a caller's color transform of 1 turns four components without an Adobe segment into YCCK.</summary>
    [Fact]
    public void JpegCodec_DecodeComponents_TransformRequestOnFourComponentsWithoutAdobe_AppliesYcck()
    {
        // Arrange: stored YCbCr of (200, 100, 50), no Adobe segment (which would be plain CMYK)
        var (yy, cb, cr) = ToYCbCr(200, 100, 50);
        var jpeg = Cmyk(yy, cb, cr, 77);

        // Act
        var image = JpegCodec.DecodeComponents(jpeg, colorTransform: 1);

        // Assert: C = 255 - R and so on, K unchanged
        Assert.True(image.TransformApplied);
        Assert.InRange(image.Samples[0], 54, 56);
        Assert.InRange(image.Samples[1], 154, 156);
        Assert.InRange(image.Samples[2], 204, 206);
        Assert.Equal(77, image.Samples[3]);
    }

    /// <summary>Verifies that an Adobe segment's transform wins over a caller's request, for four and three components.</summary>
    [Fact]
    public void JpegCodec_DecodeComponents_AdobeSegmentWinsOverTransformRequest()
    {
        // Arrange: Adobe says none for CMYK and for RGB; the requests say transform
        var cmyk = Cmyk(10, 20, 30, 40, false, JpegTestEncoder.AdobeSegment(0));
        var rgb = Rgb(200, 100, 50, PlainIds, false, JpegTestEncoder.AdobeSegment(0));

        // Act
        var cmykImage = JpegCodec.DecodeComponents(cmyk, colorTransform: 1);
        var rgbImage = JpegCodec.DecodeComponents(rgb, colorTransform: 1);

        // Assert: both as stored
        Assert.False(cmykImage.TransformApplied);
        Assert.Equal([10, 20, 30, 40], cmykImage.Samples[..4]);
        Assert.False(rgbImage.TransformApplied);
        Assert.Equal([200, 100, 50], rgbImage.Samples[..3]);
    }

    /// <summary>Verifies that, without an Adobe segment, a caller's request wins over the 'R', 'G', 'B' identifiers.</summary>
    [Fact]
    public void JpegCodec_DecodeComponents_TransformRequestWinsOverRgbIds()
    {
        // Arrange
        var (yy, cb, cr) = ToYCbCr(90, 180, 20);

        // Act
        var image = JpegCodec.DecodeComponents(Rgb(yy, cb, cr, RgbIds), colorTransform: 1);

        // Assert
        Assert.True(image.TransformApplied);
        Assert.InRange(image.Samples[0], 87, 93);
    }

    /// <summary>Verifies that a caller's color transform of 0 keeps three YCbCr-default components as stored.</summary>
    [Fact]
    public void JpegCodec_DecodeComponents_TransformZeroOnThreeComponents_ReturnsStoredSamples()
    {
        // Arrange: no Adobe segment and ordinary identifiers, which would be YCbCr
        var jpeg = Rgb(200, 100, 50);

        // Act
        var image = JpegCodec.DecodeComponents(jpeg, colorTransform: 0);

        // Assert
        Assert.False(image.TransformApplied);
        Assert.False(image.HasAdobeMarker);
        Assert.Equal([200, 100, 50], image.Samples[..3]);
    }

    /// <summary>Verifies that a grayscale file's raw decode is one sample per pixel.</summary>
    [Fact]
    public void JpegCodec_DecodeComponents_Grayscale_OneSamplePerPixel()
    {
        // Arrange
        var jpeg = JpegTestEncoder.Encode(Size, Size, [Component.Solid(1, 99)]);

        // Act
        var image = JpegCodec.DecodeComponents(jpeg);

        // Assert
        Assert.Equal(1, image.ComponentCount);
        Assert.Equal(Size * Size, image.Samples.Length);
        Assert.All(image.Samples, s => Assert.Equal(99, s));
    }

    // ------------------------------------------------------------------------------------------
    // GetInfo and limits
    // ------------------------------------------------------------------------------------------

    /// <summary>Verifies that GetInfo reports the true component count of a CMYK or YCCK file and that it can be decoded.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void JpegCodec_GetInfo_FourComponents_ReportsFourChannelsAndCanDecode(bool progressive)
    {
        // Arrange
        var jpeg = Cmyk(1, 2, 3, 4, progressive, JpegTestEncoder.AdobeSegment(2));

        // Act
        using var stream = new MemoryStream(jpeg);
        var info = JpegCodec.GetInfo(stream);

        // Assert
        Assert.Equal(Size, info.Width);
        Assert.Equal(Size, info.Height);
        Assert.Equal(4, info.Channels);
        Assert.False(info.HasAlpha);
        Assert.True(info.CanDecode);
    }

    /// <summary>Verifies that a four-component frame wider than <see cref="Surface.MaxDimension"/> is rejected by Load, while GetInfo still reports it.</summary>
    [Fact]
    public void JpegCodec_Load_FourComponentsWiderThanMaxDimension_ThrowsBeforeAllocatingPlanes()
    {
        // Arrange: 8193 x 1 with four components (a 4-byte-per-pixel plane set) is small to write but over the limit
        var jpeg = JpegTestEncoder.Encode(
            Surface.MaxDimension + 1,
            1,
            [Component.Solid(1, 0), Component.Solid(2, 0), Component.Solid(3, 0), Component.Solid(4, 0)]);

        // Act / Assert
        using var loadStream = new MemoryStream(jpeg);
        Assert.Throws<InvalidDataException>(() => JpegCodec.Load(loadStream));
        Assert.Throws<InvalidDataException>(() => JpegCodec.DecodeComponents(jpeg));
        using var infoStream = new MemoryStream(jpeg);
        var info = JpegCodec.GetInfo(infoStream);
        Assert.Equal(Surface.MaxDimension + 1, info.Width);
        Assert.Equal(4, info.Channels);
    }

    /// <summary>Verifies that a frame at the largest size decodes to exactly four bytes per pixel of component samples.</summary>
    [Fact]
    public void JpegCodec_DecodeComponents_FourComponentsAtMaxDimensionWidth_SizesSamplesAtFourBytesPerPixel()
    {
        // Arrange
        var jpeg = JpegTestEncoder.Encode(
            Surface.MaxDimension,
            1,
            [Component.Solid(1, 5), Component.Solid(2, 6), Component.Solid(3, 7), Component.Solid(4, 8)]);

        // Act
        var image = JpegCodec.DecodeComponents(jpeg);

        // Assert
        Assert.Equal(Surface.MaxDimension * 4, image.Samples.Length);
    }

    // ------------------------------------------------------------------------------------------
    // Adobe APP14 handling
    // ------------------------------------------------------------------------------------------

    /// <summary>Verifies that an Adobe transform byte other than 0, 1 or 2 is rejected, by Load and the raw decode.</summary>
    [Fact]
    public void JpegCodec_Load_AdobeTransformThree_ThrowsInvalidDataException()
    {
        // Arrange
        var jpeg = Cmyk(0, 0, 0, 0, false, JpegTestEncoder.AdobeSegment(3));

        // Act / Assert
        using var stream = new MemoryStream(jpeg);
        Assert.Throws<InvalidDataException>(() => JpegCodec.Load(stream));
        Assert.Throws<InvalidDataException>(() => JpegCodec.DecodeComponents(jpeg));
    }

    /// <summary>Verifies that an APP14 segment too short to hold the transform byte is ignored (the file is then plain CMYK).</summary>
    [Fact]
    public void JpegCodec_Load_TruncatedApp14Segment_IsIgnored()
    {
        // Arrange: "Adobe" and a version only, 9 bytes long
        byte[] shortSegment = [0xFF, 0xEE, 0x00, 0x09, .. "Adobe"u8.ToArray(), 0x00, 0x64];
        var jpeg = Cmyk(255, 0, 0, 0, false, shortSegment);

        // Act
        using var surface = Load(jpeg);

        // Assert: not inverted
        AssertPixel(surface, 8, 8, 0, 255, 255);
    }

    /// <summary>Verifies that an APP14 segment that is not Adobe's is ignored.</summary>
    [Fact]
    public void JpegCodec_Load_ForeignApp14Segment_IsIgnored()
    {
        // Arrange: fourteen bytes, but not the Adobe identifier
        byte[] foreign = [0xFF, 0xEE, 0x00, 0x0E, .. "Photo"u8.ToArray(), 0x00, 0x64, 0x00, 0x00, 0x00, 0x00, 0x02];
        var jpeg = Cmyk(255, 0, 0, 0, false, foreign);

        // Act
        using var surface = Load(jpeg);

        // Assert: not inverted, not YCCK
        AssertPixel(surface, 8, 8, 0, 255, 255);
    }

    /// <summary>Verifies that the first Adobe segment wins over a later one.</summary>
    [Fact]
    public void JpegCodec_Load_TwoAdobeSegments_FirstWins()
    {
        // Arrange: transform 0 (inverted CMYK) first, then transform 2
        var jpeg = Cmyk(0, 255, 255, 255, false, JpegTestEncoder.AdobeSegment(0), JpegTestEncoder.AdobeSegment(2));

        // Act
        using var surface = Load(jpeg);

        // Assert
        AssertPixel(surface, 8, 8, 0, 255, 255);
    }

    /// <summary>Verifies that an APP14 segment whose length runs past the end of the file is rejected.</summary>
    [Fact]
    public void JpegCodec_Load_App14LengthPastEndOfFile_ThrowsInvalidDataException()
    {
        // Arrange: the segment claims 0x7FFF bytes
        byte[] overlong = [0xFF, 0xD8, 0xFF, 0xEE, 0x7F, 0xFF, .. "Adobe"u8.ToArray(), 0x00, 0x64, 0x00, 0x00, 0x00, 0x00, 0x00];

        // Act / Assert
        using var stream = new MemoryStream(overlong);
        Assert.Throws<InvalidDataException>(() => JpegCodec.Load(stream));
    }

    /// <summary>Verifies that GetInfo rejects an Adobe transform byte above 2, like Load, rather than reporting the file as decodable.</summary>
    [Fact]
    public void JpegCodec_GetInfo_AdobeTransformThree_ThrowsInvalidDataException()
    {
        // Arrange
        var jpeg = Cmyk(0, 0, 0, 0, false, JpegTestEncoder.AdobeSegment(3));

        // Act / Assert
        using var stream = new MemoryStream(jpeg);
        Assert.Throws<InvalidDataException>(() => JpegCodec.GetInfo(stream));
    }

    /// <summary>Verifies that GetInfo ignores a truncated or foreign APP14 segment, as Load does.</summary>
    [Fact]
    public void JpegCodec_GetInfo_TruncatedAndForeignApp14Segments_AreIgnored()
    {
        // Arrange: a 9-byte Adobe segment (too short for the transform) and a 14-byte non-Adobe one
        byte[] shortSegment = [0xFF, 0xEE, 0x00, 0x09, .. "Adobe"u8.ToArray(), 0x00, 0x64];
        byte[] foreign = [0xFF, 0xEE, 0x00, 0x0E, .. "Photo"u8.ToArray(), 0x00, 0x64, 0x00, 0x00, 0x00, 0x00, 0x09];

        // Act
        using var stream = new MemoryStream(Cmyk(1, 2, 3, 4, false, shortSegment, foreign));
        var info = JpegCodec.GetInfo(stream);

        // Assert
        Assert.Equal(4, info.Channels);
    }

    /// <summary>Verifies that a frame with two components is still rejected.</summary>
    [Fact]
    public void JpegCodec_Load_TwoComponents_ThrowsInvalidDataException()
    {
        // Arrange
        var jpeg = JpegTestEncoder.Encode(Size, Size, [Component.Solid(1, 10), Component.Solid(2, 20)]);

        // Act / Assert
        using var stream = new MemoryStream(jpeg);
        Assert.Throws<InvalidDataException>(() => JpegCodec.Load(stream));
        using var infoStream = new MemoryStream(jpeg);
        Assert.Throws<InvalidDataException>(() => JpegCodec.GetInfo(infoStream));
    }

    /// <summary>Verifies that the shared CMYK formula clamps out-of-range inputs and matches the documented corner values.</summary>
    [Theory]
    [InlineData(0.0, 0.0, 0.0, 0.0, 255, 255, 255)]
    [InlineData(1.0, 0.0, 0.0, 0.0, 0, 255, 255)]
    [InlineData(0.0, 0.0, 0.0, 1.0, 0, 0, 0)]
    [InlineData(0.5, 0.5, 0.5, 0.5, 64, 64, 64)]
    [InlineData(-1.0, 2.0, 0.0, 0.0, 255, 0, 255)]
    public void CmykConversion_ToRgb_FollowsTheNaiveFormula(double c, double m, double y, double k, int r, int g, int b)
    {
        // Act
        CmykConversion.ToRgb(c, m, y, k, out var red, out var green, out var blue);

        // Assert
        Assert.Equal((r, g, b), (red, green, blue));
    }
}
