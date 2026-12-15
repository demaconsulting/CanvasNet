using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Tests.TestSupport;
using Component = DemaConsulting.CanvasNet.Tests.TestSupport.JpegTestEncoder.Component;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     CMYK, YCCK and RGB-component JPEG data (<c>DCTDecode</c>) in <see cref="PdfImageDecoder"/>: these are decoded to a
///     PNG, never passed through, honoring the JPEG's own color transform, <c>/DecodeParms /ColorTransform</c>,
///     <c>/Decode</c> and the image's color space. The JPEGs come from the test-only <see cref="JpegTestEncoder"/>.
/// </summary>
public partial class PdfImageDecoderTests
{
    private const int JpegSize = 8;

    private static readonly string FourComponentDecode = "/Decode [1 0 1 0 1 0 1 0]";

    private static byte[] CmykJpeg(int c, int m, int y, int k, bool progressive = false, params byte[][] segments) =>
        JpegTestEncoder.Encode(
            JpegSize,
            JpegSize,
            [Component.Solid(1, c), Component.Solid(2, m), Component.Solid(3, y), Component.Solid(4, k)],
            progressive,
            segments);

    private static byte[] ThreeComponentJpeg(int a, int b, int c, int idA = 1, int idB = 2, int idC = 3, params byte[][] segments) =>
        JpegTestEncoder.Encode(
            JpegSize, JpegSize, [Component.Solid(idA, a), Component.Solid(idB, b), Component.Solid(idC, c)], false, segments);

    /// <summary>The BT.601 full-range RGB to YCbCr transform a JPEG encoder applies.</summary>
    private static (int Y, int Cb, int Cr) JpegYCbCr(int r, int g, int b) =>
    (
        (int)Math.Round((0.299 * r) + (0.587 * g) + (0.114 * b)),
        (int)Math.Round(128 + (-0.168736 * r) - (0.331264 * g) + (0.5 * b)),
        (int)Math.Round(128 + (0.5 * r) - (0.418688 * g) - (0.081312 * b)));

    private static (PdfImageDecodeResult Result, Surface Png) DecodeJpegColors(
        byte[] jpeg,
        string colorSpace,
        string extraEntries = "",
        byte[]? extraObject = null,
        PdfImageDecodeOptions? options = null)
    {
        var result = PdfImageFixture.DecodeXObject(
            DctImage(JpegSize, JpegSize, $"/ColorSpace {colorSpace} {extraEntries}", jpeg), options, extraObject is null ? [] : [extraObject]);
        return (result, PdfImageFixture.LoadPng(result));
    }

    /// <summary>Proves that a CMYK JPEG with no marker and no <c>/Decode</c> is decoded (never passed through) as stored ink amounts.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CmykJpegDeviceCmyk_DecodesToPngAndReportsConversion()
    {
        // Arrange / Act: full cyan ink as stored
        var (result, png) = DecodeJpegColors(CmykJpeg(255, 0, 0, 0), "/DeviceCMYK");

        // Assert
        using (png)
        {
            Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
            Assert.Equal(JpegSize, result.Width);
            PdfImageFixture.AssertPixel(png, 3, 3, 0, 255, 255, tolerance: 1);
            PdfImageFixture.AssertConversion(result, "cmyk-to-rgb");
        }
    }

    /// <summary>Proves that an Adobe CMYK JPEG (stored inverted) with the usual <c>/Decode [1 0 ...]</c> comes out as the intended color.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_AdobeCmykJpegWithDecodeInversion_UndoesInvertedStorage()
    {
        // Arrange: cyan is stored as (0, 255, 255, 255)
        var jpeg = CmykJpeg(0, 255, 255, 255, false, JpegTestEncoder.AdobeSegment(0));

        // Act
        var (result, png) = DecodeJpegColors(jpeg, "/DeviceCMYK", FourComponentDecode);

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 4, 4, 0, 255, 255, tolerance: 1);
            PdfImageFixture.AssertConversion(result, "cmyk-to-rgb");
        }
    }

    /// <summary>Proves that without <c>/Decode</c> the stored (Adobe-inverted) samples are used as they are: the PDF does not invert on its own.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_AdobeCmykJpegWithoutDecode_UsesStoredSamples()
    {
        // Arrange: stored (0, 255, 255, 255) read as ink amounts is black
        var jpeg = CmykJpeg(0, 255, 255, 255, false, JpegTestEncoder.AdobeSegment(0));

        // Act
        var (_, png) = DecodeJpegColors(jpeg, "/DeviceCMYK");

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 4, 4, 0, 0, 0, tolerance: 1);
        }
    }

    /// <summary>Proves that a progressive CMYK JPEG decodes like a baseline one.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_ProgressiveCmykJpeg_Decodes()
    {
        // Arrange / Act
        var (_, png) = DecodeJpegColors(CmykJpeg(0, 255, 0, 0, true), "/DeviceCMYK");

        // Assert: magenta
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 2, 2, 255, 0, 255, tolerance: 1);
        }
    }

    /// <summary>Proves that Adobe YCCK (transform 2) is converted to CMYK, and that <c>/Decode</c> then inverts it.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_AdobeYcckJpegWithDecodeInversion_ConvertsThroughCmyk()
    {
        // Arrange: the stored YCbCr is that of (200, 100, 50); the file stores C = 255 - R, so with /Decode the ink is
        // (200, 100, 50, 0) and the RGB result is (55, 155, 205)
        var (yy, cb, cr) = JpegYCbCr(200, 100, 50);
        var jpeg = JpegTestEncoder.Encode(
            JpegSize,
            JpegSize,
            [Component.Solid(1, yy), Component.Solid(2, cb), Component.Solid(3, cr), Component.Solid(4, 255)],
            false,
            JpegTestEncoder.AdobeSegment(2));

        // Act
        var (result, png) = DecodeJpegColors(jpeg, "/DeviceCMYK", FourComponentDecode);

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 4, 4, 55, 155, 205, tolerance: 3);
            PdfImageFixture.AssertConversion(result, "cmyk-to-rgb");
        }
    }

    /// <summary>Proves that <c>/DecodeParms /ColorTransform 1</c> makes four components YCCK even without an Adobe marker.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_FourComponentsWithColorTransformOne_ConvertsYcckToCmyk()
    {
        // Arrange: no marker; stored YCbCr of (55, 155, 205) so that C = 255 - R = 200 and so on
        var (yy, cb, cr) = JpegYCbCr(55, 155, 205);
        var jpeg = CmykJpeg(yy, cb, cr, 0);

        // Act
        var (_, png) = DecodeJpegColors(jpeg, "/DeviceCMYK", "/DecodeParms << /ColorTransform 1 >>");

        // Assert: ink (200, 100, 50, 0)
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 4, 4, 55, 155, 205, tolerance: 3);
        }
    }

    /// <summary>Proves that <c>/DecodeParms /ColorTransform 0</c> overrides an Adobe YCCK marker: the components are plain CMYK.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_AdobeYcckWithColorTransformZero_TreatsComponentsAsCmyk()
    {
        // Arrange: marker says YCCK, but the stored values are ink amounts of full cyan
        var jpeg = CmykJpeg(255, 0, 0, 0, false, JpegTestEncoder.AdobeSegment(2));

        // Act
        var (_, png) = DecodeJpegColors(jpeg, "/DeviceCMYK", "/DecodeParms << /ColorTransform 0 >>");

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 4, 4, 0, 255, 255, tolerance: 1);
        }
    }

    /// <summary>Proves that an <c>ICCBased</c> color space with four components converts a CMYK JPEG as CMYK.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CmykJpegIccBased_DecodesAsCmykAndReportsIt()
    {
        // Arrange: object 6 is the (here empty) profile stream
        var profile = PdfImageFixture.Stream("/N 4", [0, 0, 0, 0]);

        // Act
        var (result, png) = DecodeJpegColors(CmykJpeg(0, 0, 255, 0), "[/ICCBased 6 0 R]", extraObject: profile);

        // Assert: yellow
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 1, 1, 255, 255, 0, tolerance: 1);
            PdfImageFixture.AssertConversion(result, "icc-profile-not-applied");
            PdfImageFixture.AssertConversion(result, "cmyk-to-rgb");
        }
    }

    /// <summary>Proves that a four-colorant <c>DeviceN</c> color space converts a CMYK JPEG through its tint transform.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CmykJpegDeviceNFourColorants_AppliesTintTransform()
    {
        // Arrange: the identity function maps the four colorants straight to the DeviceCMYK alternate
        var function = PdfImageFixture.Stream(
            "/FunctionType 4 /Domain [0 1 0 1 0 1 0 1] /Range [0 1 0 1 0 1 0 1]", Encoding.ASCII.GetBytes("{ }"));

        // Act
        var (result, png) = DecodeJpegColors(
            CmykJpeg(255, 0, 0, 0), "[/DeviceN [/C /M /Y /K] /DeviceCMYK 6 0 R]", extraObject: function);

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 4, 4, 0, 255, 255, tolerance: 1);
            PdfImageFixture.AssertConversion(result, "tint-transform-to-rgb");
        }
    }

    /// <summary>Proves that a CMYK JPEG whose <c>/ColorSpace</c> has another component count is read as DeviceCMYK and reported.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CmykJpegWithRgbColorSpace_ReadsAsCmykAndReportsIt()
    {
        // Arrange / Act
        var (result, png) = DecodeJpegColors(CmykJpeg(0, 255, 0, 0), "/DeviceRGB");

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 4, 4, 255, 0, 255, tolerance: 1);
            PdfImageFixture.AssertConversion(result, "jpeg-colorspace-ignored");
            PdfImageFixture.AssertConversion(result, "cmyk-to-rgb");
        }
    }

    /// <summary>Proves that a <c>/Mask</c> color key applies to CMYK JPEG samples as decoded.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CmykJpegWithColorKeyMask_MakesMatchingPixelsTransparent()
    {
        // Arrange: every sample is within the key ranges
        var (_, png) = DecodeJpegColors(CmykJpeg(255, 0, 0, 0), "/DeviceCMYK", "/Mask [250 255 0 5 0 5 0 5]");

        // Assert
        using (png)
        {
            Assert.Equal(0, png[4, 4].A);
        }
    }

    /// <summary>Proves that a CMYK JPEG over the pixel limit is reported as too large before it is decoded.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CmykJpegOverMaxPixels_ReportsTooLarge()
    {
        // Arrange / Act
        var result = PdfImageFixture.DecodeXObject(
            DctImage(JpegSize, JpegSize, "/ColorSpace /DeviceCMYK", CmykJpeg(0, 0, 0, 0)),
            new PdfImageDecodeOptions { MaxPixels = 10 });

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.TooLarge, "image-too-large");
    }

    /// <summary>Proves that a CMYK JPEG cut off inside its scan is reported as invalid, not thrown.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_TruncatedCmykJpeg_ReportsInvalid()
    {
        // Arrange
        var jpeg = CmykJpeg(1, 2, 3, 4);

        // Act
        var result = DecodeDct(jpeg[..(jpeg.Length - 4)], "/ColorSpace /DeviceCMYK");

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Invalid, "invalid-image-data");
    }

    /// <summary>Proves that a 12-bit JPEG stays unsupported, whatever its component count.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PdfImageDecoder_Decode_TwelveBitCmykJpeg_ReportsUnsupportedJpeg(bool allowPassthrough)
    {
        // Arrange: patch the precision byte of the frame header to 12
        var jpeg = CmykJpeg(1, 2, 3, 4);
        var frame = Array.FindIndex(jpeg, 2, i => i == 0xC0) - 1;
        jpeg[frame + 4] = 12;

        // Act
        var result = DecodeDct(jpeg, "/ColorSpace /DeviceCMYK", new PdfImageDecodeOptions { AllowJpegPassthrough = allowPassthrough });

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Unsupported, "unsupported-jpeg");
    }

    /// <summary>Proves that three components stored as RGB (Adobe transform 0) decode as RGB when the file is not passed through.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_AdobeRgbJpegWithoutPassthrough_DecodesAsRgb()
    {
        // Arrange
        var jpeg = ThreeComponentJpeg(200, 100, 50, segments: JpegTestEncoder.AdobeSegment(0));

        // Act
        var (_, png) = DecodeJpegColors(jpeg, "/DeviceRGB", options: new PdfImageDecodeOptions { AllowJpegPassthrough = false });

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 4, 4, 200, 100, 50, tolerance: 1);
        }
    }

    /// <summary>Proves that <c>/DecodeParms /ColorTransform 0</c> on three components decodes them as RGB (and is not passed through).</summary>
    [Fact]
    public void PdfImageDecoder_Decode_ThreeComponentsWithColorTransformZero_DecodesAsRgb()
    {
        // Arrange: no marker and ordinary identifiers, which would be YCbCr
        var jpeg = ThreeComponentJpeg(200, 100, 50);

        // Act
        var (result, png) = DecodeJpegColors(jpeg, "/DeviceRGB", "/DecodeParms << /ColorTransform 0 >>");

        // Assert
        using (png)
        {
            Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
            PdfImageFixture.AssertPixel(png, 4, 4, 200, 100, 50, tolerance: 1);
        }
    }

    /// <summary>Proves that the component identifiers 'R', 'G', 'B' mean RGB for a decoded (not passed through) JPEG.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_RgbComponentIdsWithoutPassthrough_DecodesAsRgb()
    {
        // Arrange
        var jpeg = ThreeComponentJpeg(30, 160, 220, 'R', 'G', 'B');

        // Act
        var (_, png) = DecodeJpegColors(jpeg, "/DeviceRGB", options: new PdfImageDecodeOptions { AllowJpegPassthrough = false });

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 0, 0, 30, 160, 220, tolerance: 1);
        }
    }

    /// <summary>Proves that <c>/DecodeParms /ColorTransform 1</c> makes three components YCbCr even when the JPEG says RGB.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_AdobeRgbWithColorTransformOne_DecodesAsYCbCr()
    {
        // Arrange
        var (yy, cb, cr) = JpegYCbCr(90, 180, 20);
        var jpeg = ThreeComponentJpeg(yy, cb, cr, segments: JpegTestEncoder.AdobeSegment(0));

        // Act
        var (_, png) = DecodeJpegColors(jpeg, "/DeviceRGB", "/DecodeParms << /ColorTransform 1 >>");

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 4, 4, 90, 180, 20, tolerance: 3);
        }
    }
}
