using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Tests.TestSupport;
using Component = DemaConsulting.CanvasNet.Tests.TestSupport.JpegTestEncoder.Component;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Tests that <see cref="PdfDocument"/> draws <c>DCTDecode</c> images that are CMYK, YCCK or stored as RGB components:
///     the JPEG's own color transform, <c>/DecodeParms /ColorTransform</c>, <c>/Decode</c> and the color space decide the
///     painted color. The JPEGs come from the test-only <see cref="JpegTestEncoder"/>.
/// </summary>
public class PdfDocumentJpegColorModelTests
{
    private const int Size = 8;

    private static readonly PdfRenderOptions Transparent = new() { BackgroundColor = new(0, 0, 0, 0) };

    private static byte[] Cmyk(int c, int m, int y, int k, bool progressive = false, params byte[][] segments) =>
        JpegTestEncoder.Encode(
            Size, Size, [Component.Solid(1, c), Component.Solid(2, m), Component.Solid(3, y), Component.Solid(4, k)], progressive, segments);

    private static byte[] Three(int a, int b, int c, int idA = 1, int idB = 2, int idC = 3, params byte[][] segments) =>
        JpegTestEncoder.Encode(Size, Size, [Component.Solid(idA, a), Component.Solid(idB, b), Component.Solid(idC, c)], false, segments);

    private static (int Y, int Cb, int Cr) YCbCr(int r, int g, int b) =>
    (
        (int)Math.Round((0.299 * r) + (0.587 * g) + (0.114 * b)),
        (int)Math.Round(128 + (-0.168736 * r) - (0.331264 * g) + (0.5 * b)),
        (int)Math.Round(128 + (0.5 * r) - (0.418688 * g) - (0.081312 * b)));

    private static byte[] Image(string entries, byte[] jpeg) =>
        PdfImageFixture.Image($"/Width {Size} /Height {Size} /BitsPerComponent 8 /Filter /DCTDecode {entries}", jpeg);

    private static Surface Render(byte[] image, params byte[][] extraObjects)
    {
        using var stream = new MemoryStream(PdfImageFixture.ImagePdf(image, extraObjects));
        using var document = PdfDocument.Open(stream);
        return document.Render(0, 100, 100, Transparent);
    }

    private static void AssertCenter(Surface surface, int r, int g, int b, int tolerance = 1)
    {
        var pixel = surface[50, 50];
        Assert.True(
            Math.Abs(pixel.R - r) <= tolerance && Math.Abs(pixel.G - g) <= tolerance && Math.Abs(pixel.B - b) <= tolerance && pixel.A == 255,
            $"center was ({pixel.R},{pixel.G},{pixel.B},{pixel.A}); expected ({r},{g},{b},255) +/- {tolerance}");
    }

    /// <summary>Proves that a CMYK JPEG in DeviceCMYK is drawn as stored ink amounts.</summary>
    [Fact]
    public void PdfDocument_Images_CmykJpegDeviceCmyk_PaintsConvertedColor()
    {
        // Arrange / Act: full magenta ink
        using var surface = Render(Image("/ColorSpace /DeviceCMYK", Cmyk(0, 255, 0, 0)));

        // Assert
        AssertCenter(surface, 255, 0, 255);
    }

    /// <summary>Proves that an Adobe CMYK JPEG (stored inverted) with <c>/Decode [1 0 ...]</c> paints the intended color.</summary>
    [Fact]
    public void PdfDocument_Images_AdobeCmykJpegWithDecodeInversion_PaintsIntendedColor()
    {
        // Arrange: cyan, stored inverted
        var jpeg = Cmyk(0, 255, 255, 255, false, JpegTestEncoder.AdobeSegment(0));

        // Act
        using var surface = Render(Image("/ColorSpace /DeviceCMYK /Decode [1 0 1 0 1 0 1 0]", jpeg));

        // Assert
        AssertCenter(surface, 0, 255, 255);
    }

    /// <summary>Proves that the <c>/Decode</c> inversion is what turns stored samples into ink: without it the same file paints differently.</summary>
    [Fact]
    public void PdfDocument_Images_AdobeCmykJpegWithoutDecode_PaintsStoredSamples()
    {
        // Arrange
        var jpeg = Cmyk(0, 255, 255, 255, false, JpegTestEncoder.AdobeSegment(0));

        // Act
        using var surface = Render(Image("/ColorSpace /DeviceCMYK", jpeg));

        // Assert: stored (0, 255, 255, 255) as ink is black
        AssertCenter(surface, 0, 0, 0);
    }

    /// <summary>Proves that a progressive CMYK JPEG is drawn.</summary>
    [Fact]
    public void PdfDocument_Images_ProgressiveCmykJpeg_PaintsConvertedColor()
    {
        // Arrange / Act
        using var surface = Render(Image("/ColorSpace /DeviceCMYK", Cmyk(0, 0, 255, 0, true)));

        // Assert: yellow
        AssertCenter(surface, 255, 255, 0);
    }

    /// <summary>Proves that a CMYK JPEG in an <c>ICCBased</c> color space with four components is drawn as CMYK.</summary>
    [Fact]
    public void PdfDocument_Images_CmykJpegIccBasedFourComponents_PaintsConvertedColor()
    {
        // Arrange: object 6 is the (here empty) profile stream
        var profile = PdfImageFixture.Stream("/N 4", [0, 0, 0, 0]);

        // Act
        using var surface = Render(Image("/ColorSpace [/ICCBased 6 0 R]", Cmyk(255, 0, 0, 0)), profile);

        // Assert
        AssertCenter(surface, 0, 255, 255);
    }

    /// <summary>Proves that a CMYK JPEG in a four-colorant <c>DeviceN</c> space is converted through its tint transform.</summary>
    [Fact]
    public void PdfDocument_Images_CmykJpegDeviceNFourColorants_PaintsThroughTintTransform()
    {
        // Arrange: the identity function maps the four colorants to the DeviceCMYK alternate
        var function = PdfImageFixture.Stream(
            "/FunctionType 4 /Domain [0 1 0 1 0 1 0 1] /Range [0 1 0 1 0 1 0 1]", Encoding.ASCII.GetBytes("{ }"));

        // Act
        using var surface = Render(Image("/ColorSpace [/DeviceN [/C /M /Y /K] /DeviceCMYK 6 0 R]", Cmyk(0, 255, 0, 0)), function);

        // Assert
        AssertCenter(surface, 255, 0, 255);
    }

    /// <summary>Proves that Adobe YCCK is converted to CMYK and, with <c>/Decode</c>, to the intended color.</summary>
    [Fact]
    public void PdfDocument_Images_AdobeYcckJpegWithDecodeInversion_PaintsIntendedColor()
    {
        // Arrange: stored YCbCr of (200, 100, 50) and an inverted K of 255 give the ink (200, 100, 50, 0)
        var (yy, cb, cr) = YCbCr(200, 100, 50);
        var jpeg = JpegTestEncoder.Encode(
            Size,
            Size,
            [Component.Solid(1, yy), Component.Solid(2, cb), Component.Solid(3, cr), Component.Solid(4, 255)],
            false,
            JpegTestEncoder.AdobeSegment(2));

        // Act
        using var surface = Render(Image("/ColorSpace /DeviceCMYK /Decode [1 0 1 0 1 0 1 0]", jpeg));

        // Assert
        AssertCenter(surface, 55, 155, 205, tolerance: 3);
    }

    /// <summary>Proves that <c>/DecodeParms /ColorTransform 1</c> makes four components YCCK when the JPEG has no marker.</summary>
    [Fact]
    public void PdfDocument_Images_FourComponentsWithColorTransformOne_ConvertsYcck()
    {
        // Arrange: stored YCbCr of (55, 155, 205), so C = 255 - R = 200, M = 100, Y = 50
        var (yy, cb, cr) = YCbCr(55, 155, 205);

        // Act
        using var surface = Render(Image("/ColorSpace /DeviceCMYK /DecodeParms << /ColorTransform 1 >>", Cmyk(yy, cb, cr, 0)));

        // Assert
        AssertCenter(surface, 55, 155, 205, tolerance: 3);
    }

    /// <summary>Proves that an Adobe YCCK marker wins over <c>/DecodeParms /ColorTransform 0</c>, which is ignored.</summary>
    [Fact]
    public void PdfDocument_Images_AdobeYcckWithColorTransformZero_AdobeMarkerWins()
    {
        // Arrange: the marker says YCCK; stored YCbCr of (55, 155, 205) gives the ink (200, 100, 50, 0)
        var (yy, cb, cr) = YCbCr(55, 155, 205);
        var jpeg = Cmyk(yy, cb, cr, 0, false, JpegTestEncoder.AdobeSegment(2));

        // Act
        using var surface = Render(Image("/ColorSpace /DeviceCMYK /DecodeParms << /ColorTransform 0 >>", jpeg));

        // Assert
        AssertCenter(surface, 55, 155, 205, tolerance: 3);
    }

    /// <summary>Proves that an Adobe RGB marker wins over <c>/ColorTransform 1</c>, and that without a marker the parameter beats the 'R', 'G', 'B' identifiers.</summary>
    [Fact]
    public void PdfDocument_Images_ColorTransformOne_AppliesOnlyWithoutAdobeMarker()
    {
        // Arrange
        var (yy, cb, cr) = YCbCr(90, 180, 20);

        // Act
        using var adobe = Render(Image(
            "/ColorSpace /DeviceRGB /DecodeParms << /ColorTransform 1 >>", Three(200, 100, 50, segments: JpegTestEncoder.AdobeSegment(0))));
        using var ids = Render(Image("/ColorSpace /DeviceRGB /DecodeParms << /ColorTransform 1 >>", Three(yy, cb, cr, 'R', 'G', 'B')));

        // Assert
        AssertCenter(adobe, 200, 100, 50);
        AssertCenter(ids, 90, 180, 20, tolerance: 3);
    }

    /// <summary>Proves that a three-component JPEG stored as RGB (Adobe transform 0) is drawn without a YCbCr conversion.</summary>
    [Fact]
    public void PdfDocument_Images_AdobeRgbJpeg_PaintsRgbComponents()
    {
        // Arrange / Act
        using var surface = Render(Image("/ColorSpace /DeviceRGB", Three(200, 100, 50, segments: JpegTestEncoder.AdobeSegment(0))));

        // Assert
        AssertCenter(surface, 200, 100, 50);
    }

    /// <summary>Proves that <c>/DecodeParms /ColorTransform 0</c> makes three components RGB.</summary>
    [Fact]
    public void PdfDocument_Images_ThreeComponentsWithColorTransformZero_PaintsRgbComponents()
    {
        // Arrange / Act: no marker and ordinary identifiers, which would be YCbCr
        using var surface = Render(Image("/ColorSpace /DeviceRGB /DecodeParms << /ColorTransform 0 >>", Three(200, 100, 50)));

        // Assert
        AssertCenter(surface, 200, 100, 50);
    }

    /// <summary>Proves that the component identifiers 'R', 'G', 'B' mean RGB.</summary>
    [Fact]
    public void PdfDocument_Images_RgbComponentIds_PaintRgbComponents()
    {
        // Arrange / Act
        using var surface = Render(Image("/ColorSpace /DeviceRGB", Three(30, 160, 220, 'R', 'G', 'B')));

        // Assert
        AssertCenter(surface, 30, 160, 220);
    }

    /// <summary>Proves that <c>/Decode</c> applies to RGB-component data as it does to any three-component JPEG.</summary>
    [Fact]
    public void PdfDocument_Images_AdobeRgbJpegWithDecode_InvertsComponents()
    {
        // Arrange / Act
        var jpeg = Three(200, 100, 50, segments: JpegTestEncoder.AdobeSegment(0));
        using var surface = Render(Image("/ColorSpace /DeviceRGB /Decode [1 0 1 0 1 0]", jpeg));

        // Assert
        AssertCenter(surface, 55, 155, 205);
    }

    /// <summary>Proves that a CMYK JPEG cut off inside its scan is skipped and noted, and the page still renders.</summary>
    [Fact]
    public void PdfDocument_Images_TruncatedCmykJpeg_SkipsImageAndNotesMalformedData()
    {
        // Arrange
        var jpeg = Cmyk(1, 2, 3, 4);

        // Act
        using var outcome = PdfRenderOutcome.Render(PdfImageFixture.ImagePdf(Image("/ColorSpace /DeviceCMYK", jpeg[..(jpeg.Length - 4)])));

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
    }

    /// <summary>Proves that a JPEG with an undefined Adobe transform (3) is skipped and noted by the renderer, like the decoder reports it invalid.</summary>
    [Fact]
    public void PdfDocument_Images_AdobeTransformThree_SkipsImage()
    {
        // Arrange / Act
        using var outcome = PdfRenderOutcome.Render(PdfImageFixture.ImagePdf(
            Image("/ColorSpace /DeviceRGB", Three(200, 100, 50, segments: JpegTestEncoder.AdobeSegment(3)))));

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.NotEmpty(outcome.Notes);
    }

    /// <summary>Proves that a 12-bit JPEG is still skipped and noted, never drawn.</summary>
    [Fact]
    public void PdfDocument_Images_TwelveBitCmykJpeg_SkipsImage()
    {
        // Arrange: patch the frame header's precision to 12
        var jpeg = Cmyk(1, 2, 3, 4);
        jpeg[Array.FindIndex(jpeg, 2, i => i == 0xC0) + 3] = 12;

        // Act
        using var outcome = PdfRenderOutcome.Render(PdfImageFixture.ImagePdf(Image("/ColorSpace /DeviceCMYK", jpeg)));

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.NotEmpty(outcome.Notes);
    }
}
