using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Tests.Codecs;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>Masks (stencil, soft, explicit, color key, JPEG 2000 opacity) of <see cref="PdfImageDecoder"/>.</summary>
public partial class PdfImageDecoderTests
{
    /// <summary>Proves that an image mask paints black where its samples are 0 and is transparent elsewhere.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_ImageMask_IsBlackOnTransparent()
    {
        // Arrange: no /ColorSpace and no /BitsPerComponent; samples 1 0 1 0 1 0 1 0
        var image = PdfImageFixture.Image("/Width 8 /Height 1 /ImageMask true", [0xAA]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        for (var x = 0; x < 8; x++)
        {
            if (x % 2 == 0)
            {
                PdfImageFixture.AssertPixel(png, x, 0, 0, 0, 0, 0);
            }
            else
            {
                PdfImageFixture.AssertPixel(png, x, 0, 0, 0, 0, 255);
            }
        }

        PdfImageFixture.AssertConversion(result, "stencil-drawn-black");
    }

    /// <summary>Proves that <c>/Decode [1 0]</c> inverts which samples of an image mask paint.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_ImageMaskWithInvertedDecode_PaintsTheOtherSamples()
    {
        // Arrange
        var image = PdfImageFixture.Image("/Width 8 /Height 1 /ImageMask true /Decode [1 0]", [0xAA]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 0, 0, 0, 255);
        PdfImageFixture.AssertPixel(png, 1, 0, 0, 0, 0, 0);
    }

    /// <summary>Proves that a CCITT-compressed image mask decodes to a stencil (black ink on transparent).</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CcittImageMask_IsBlackOnTransparent()
    {
        // Arrange: row 0 white, row 1 black; a black CCITT pixel is sample 0, which paints
        var image = PdfImageFixture.Image(
            "/Width 8 /Height 2 /ImageMask true /Filter /CCITTFaxDecode /DecodeParms << /K -1 /Columns 8 /Rows 2 >>",
            [0x93, 0x51, 0x40]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 2, 0, 0, 0, 0, 0);
        PdfImageFixture.AssertPixel(png, 2, 1, 0, 0, 0, 255);
    }

    /// <summary>Proves that an image mask stays a stencil even when masks are not applied.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_ImageMaskWithoutApplyMasks_StaysAStencil()
    {
        // Arrange
        var image = PdfImageFixture.Image("/Width 8 /Height 1 /ImageMask true", [0xAA]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image, new PdfImageDecodeOptions { ApplyMasks = false });

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 1, 0, 0, 0, 0, 255);
    }

    /// <summary>Proves that an <c>/SMask</c> becomes the alpha channel.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_SoftMask_BecomesAlpha()
    {
        // Arrange
        var image = PdfImageFixture.RgbImage(2, 1, [200, 100, 50, 10, 20, 30], "/SMask 6 0 R");
        var mask = PdfImageFixture.GrayImage(2, 1, [255, 64]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image, null, mask);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 200, 100, 50, 255);
        PdfImageFixture.AssertPixel(png, 1, 0, 10, 20, 30, 64);
        using var info = new MemoryStream(result.Data!);
        Assert.True(PngCodec.GetInfo(info).HasAlpha);
    }

    /// <summary>Proves that <c>ApplyMasks = false</c> delivers the image opaque.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_SoftMaskWithoutApplyMasks_IsOpaque()
    {
        // Arrange
        var image = PdfImageFixture.RgbImage(1, 1, [200, 100, 50], "/SMask 6 0 R");
        var mask = PdfImageFixture.GrayImage(1, 1, [0]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image, new PdfImageDecodeOptions { ApplyMasks = false }, mask);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 200, 100, 50, 255);
    }

    /// <summary>Proves that a soft mask with its own <c>/Decode [1 0]</c> inverts the alpha.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_SoftMaskWithDecodeArray_InvertsAlpha()
    {
        // Arrange
        var image = PdfImageFixture.RgbImage(2, 1, [1, 2, 3, 4, 5, 6], "/SMask 6 0 R");
        var mask = PdfImageFixture.GrayImage(2, 1, [255, 0], "/Decode [1 0]");

        // Act
        var result = PdfImageFixture.DecodeXObject(image, null, mask);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 1, 2, 3, 0);
        PdfImageFixture.AssertPixel(png, 1, 0, 4, 5, 6, 255);
    }

    /// <summary>Proves that a soft mask smaller or larger than the image is scaled to the image's grid.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void PdfImageDecoder_Decode_SoftMaskOfDifferentSize_IsScaledToImageGrid(int maskSize)
    {
        // Arrange: a 2 x 2 image with a uniform mask of 128 at another size
        var image = PdfImageFixture.RgbImage(2, 2, new byte[12], "/SMask 6 0 R");
        var mask = PdfImageFixture.GrayImage(maskSize, maskSize, Enumerable.Repeat((byte)128, maskSize * maskSize).ToArray());

        // Act
        var result = PdfImageFixture.DecodeXObject(image, null, mask);

        // Assert
        Assert.Equal(2, result.Width);
        Assert.Equal(2, result.Height);
        using var png = PdfImageFixture.LoadPng(result);
        for (var y = 0; y < 2; y++)
        {
            for (var x = 0; x < 2; x++)
            {
                PdfImageFixture.AssertPixel(png, x, y, 0, 0, 0, 128);
            }
        }

        PdfImageFixture.AssertConversion(result, "mask-scaled");
    }

    /// <summary>Proves that <c>/Matte</c> is removed from a premultiplied image (black matte).</summary>
    [Fact]
    public void PdfImageDecoder_Decode_SoftMaskWithMatte_UnpremultipliesColors()
    {
        // Arrange: stored colors are the true colors times alpha 128/255 over a black matte
        var image = PdfImageFixture.RgbImage(1, 1, [100, 50, 25], "/SMask 6 0 R");
        var mask = PdfImageFixture.GrayImage(1, 1, [128], "/Matte [0 0 0]");

        // Act
        var result = PdfImageFixture.DecodeXObject(image, null, mask);

        // Assert: 100 * 255 / 128 = 199.2, 50 * 255 / 128 = 99.6, 25 * 255 / 128 = 49.8
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 199, 100, 50, 128, tolerance: 1);
        PdfImageFixture.AssertConversion(result, "matte-removed");
    }

    /// <summary>Proves that a non-black matte is subtracted and re-added around the un-premultiplication.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_SoftMaskWithWhiteMatte_UnpremultipliesAgainstMatte()
    {
        // Arrange: true color 0 over a white matte with alpha 128 is stored as 255 + (0 - 255) * 128/255 = 127
        var image = PdfImageFixture.GrayImage(1, 1, [127], "/SMask 6 0 R");
        var mask = PdfImageFixture.GrayImage(1, 1, [128], "/Matte [1]");

        // Act
        var result = PdfImageFixture.DecodeXObject(image, null, mask);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 0, 0, 0, 128, tolerance: 2);
    }

    /// <summary>Proves that a non-black RGB matte is removed per component, around the matte color.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_SoftMaskWithRgbMatte_UnpremultipliesEachComponent()
    {
        // Arrange: true color (0, 200, 100) over a red matte at alpha 128 is stored as (127, 100, 50)
        var image = PdfImageFixture.RgbImage(1, 1, [127, 100, 50], "/SMask 6 0 R");
        var mask = PdfImageFixture.GrayImage(1, 1, [128], "/Matte [1 0 0]");

        // Act
        var result = PdfImageFixture.DecodeXObject(image, null, mask);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 0, 199, 99, 128, tolerance: 2);
        PdfImageFixture.AssertConversion(result, "matte-removed");
    }

    /// <summary>Proves that a soft mask that is not an image is left out and the omission is reported.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_UnreadableSoftMask_IsIgnoredAndReported()
    {
        // Arrange: the soft mask is a color image, which is invalid as a mask
        var image = PdfImageFixture.RgbImage(1, 1, [9, 8, 7], "/SMask 6 0 R");
        var mask = PdfImageFixture.RgbImage(1, 1, [1, 2, 3]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image, null, mask);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 9, 8, 7, 255);
        PdfImageFixture.AssertConversion(result, "soft-mask-ignored");
    }

    /// <summary>Proves that an explicit <c>/Mask</c> stencil stream makes the masked samples transparent.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_ExplicitStencilMask_BecomesAlpha()
    {
        // Arrange: mask samples (0 paints) row 0 = 0 1, row 1 = 1 0
        var image = PdfImageFixture.RgbImage(2, 2, [1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 4, 4], "/Mask 6 0 R");
        var mask = PdfImageFixture.Image("/Width 2 /Height 2 /ImageMask true /BitsPerComponent 1", [0x40, 0x80]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image, null, mask);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 1, 1, 1, 255);
        PdfImageFixture.AssertPixel(png, 1, 0, 2, 2, 2, 0);
        PdfImageFixture.AssertPixel(png, 0, 1, 3, 3, 3, 0);
        PdfImageFixture.AssertPixel(png, 1, 1, 4, 4, 4, 255);
    }

    /// <summary>Proves that an explicit stencil mask of another size is scaled (nearest neighbor) to the image's grid.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_ExplicitStencilMaskOfDifferentSize_IsScaledToImageGrid()
    {
        // Arrange: a 4 x 4 mask over a 2 x 2 image samples the mask at (1,1), (3,1), (1,3) and (3,3)
        var image = PdfImageFixture.RgbImage(2, 2, new byte[12], "/Mask 6 0 R");
        var mask = PdfImageFixture.Image(
            "/Width 4 /Height 4 /ImageMask true /BitsPerComponent 1", [0x00, 0xB0, 0xF0, 0x40]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image, null, mask);

        // Assert: (1,1) paints, (3,1) is masked, (1,3) is masked, (3,3) paints
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 0, 0, 0, 255);
        PdfImageFixture.AssertPixel(png, 1, 0, 0, 0, 0, 0);
        PdfImageFixture.AssertPixel(png, 0, 1, 0, 0, 0, 0);
        PdfImageFixture.AssertPixel(png, 1, 1, 0, 0, 0, 255);
        PdfImageFixture.AssertConversion(result, "mask-scaled");
    }

    /// <summary>Proves that a <c>/Mask</c> color-key array makes the pixels in range transparent.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_ColorKeyMask_MakesMatchingPixelsTransparent()
    {
        // Arrange: pixel 0 (red) is inside the key, pixel 1 (green) is not
        var image = PdfImageFixture.RgbImage(2, 1, [255, 0, 0, 0, 255, 0], "/Mask [250 255 0 5 0 5]");

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 255, 0, 0, 0);
        PdfImageFixture.AssertPixel(png, 1, 0, 0, 255, 0, 255);
    }

    /// <summary>Proves that a color key on an Indexed image compares palette indices.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_ColorKeyMaskOnIndexed_ComparesIndices()
    {
        // Arrange
        var image = PdfImageFixture.Image(
            "/Width 3 /Height 1 /ColorSpace [/Indexed /DeviceGray 2 <00 80 FF>] /BitsPerComponent 8 /Mask [1 1]", [0, 1, 2]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 0, 0, 0, 255);
        PdfImageFixture.AssertPixel(png, 1, 0, 128, 128, 128, 0);
        PdfImageFixture.AssertPixel(png, 2, 0, 255, 255, 255, 255);
    }

    /// <summary>Proves that a color key is not applied when masks are turned off.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_ColorKeyMaskWithoutApplyMasks_IsOpaque()
    {
        // Arrange
        var image = PdfImageFixture.RgbImage(1, 1, [255, 0, 0], "/Mask [250 255 0 5 0 5]");

        // Act
        var result = PdfImageFixture.DecodeXObject(image, new PdfImageDecodeOptions { ApplyMasks = false });

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 255, 0, 0, 255);
    }

    /// <summary>Proves that an explicit <c>/SMask</c> takes precedence over a color-key <c>/Mask</c>.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_SoftMaskAndColorKey_SoftMaskWins()
    {
        // Arrange: the color key would hide the pixel, the opaque soft mask keeps it
        var image = PdfImageFixture.RgbImage(1, 1, [255, 0, 0], "/Mask [250 255 0 5 0 5] /SMask 6 0 R");
        var mask = PdfImageFixture.GrayImage(1, 1, [255]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image, null, mask);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 255, 0, 0, 255);
    }

    /// <summary>Proves that a malformed explicit mask is left out and reported.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_UnreadableExplicitMask_IsIgnoredAndReported()
    {
        // Arrange: the mask has no /Width
        var image = PdfImageFixture.RgbImage(1, 1, [5, 6, 7], "/Mask 6 0 R");
        var mask = PdfImageFixture.Image("/Height 1 /ImageMask true", [0]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image, null, mask);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 5, 6, 7, 255);
        PdfImageFixture.AssertConversion(result, "mask-ignored");
    }

    /// <summary>Proves that a <c>/Mask</c> that is neither a stream nor a color-key array is reported as an ignored mask.</summary>
    [Theory]
    [InlineData("/Mask 5")]
    [InlineData("/Mask /Foo")]
    [InlineData("/Mask << /A 1 >>")]
    [InlineData("/Mask [1 2]")]
    public void PdfImageDecoder_Decode_UnusableMaskEntry_IsDeliveredAndReportedAsIgnored(string maskEntry)
    {
        // Arrange: an RGB image whose /Mask is a scalar, a name, a plain dictionary or a color key of the wrong length
        var image = PdfImageFixture.RgbImage(1, 1, [5, 6, 7], maskEntry);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 5, 6, 7, 255);
        PdfImageFixture.AssertConversion(result, "mask-ignored");
    }

    /// <summary>Proves that the page renderer notes an unusable <c>/Mask</c> and still paints the image.</summary>
    [Theory]
    [InlineData("/Mask 5")]
    [InlineData("/Mask /Foo")]
    public void PdfDocument_Render_UnusableMaskEntry_IsNotedAndImageIsPainted(string maskEntry)
    {
        // Arrange
        var pdf = PdfImageFixture.ImagePdf(PdfImageFixture.RgbImage(1, 1, [5, 6, 7], maskEntry));

        // Act
        using var outcome = PdfRenderOutcome.Render(pdf);

        // Assert
        Assert.Equal("pdf-image-mask-malformed", outcome.FirstCode);
        Assert.Equal(new Rgba32(5, 6, 7, 255), outcome.Surface[50, 50]);
    }

    private static J2kImage FlatJ2k(int width, int height, params int[] values)
    {
        var image = Jpeg2000TestEncoder.MakeImage(width, height, values.Length);
        for (var c = 0; c < values.Length; c++)
        {
            Array.Fill(image.Components[c].Samples, values[c]);
        }

        return image;
    }

    private static byte[] Jp2(J2kImage image, J2kJp2Options? options = null) =>
        Jpeg2000TestEncoder.WrapJp2(
            image, Jpeg2000TestEncoder.Encode(image, new J2kOptions { Levels = 1 }), options ?? new J2kJp2Options());

    private static byte[] JpxImage(string entries, byte[] jpx) =>
        PdfImageFixture.Image($"/Width 8 /Height 8 /BitsPerComponent 8 /Filter /JPXDecode {entries}", jpx);

    private static byte[] AlphaJp2(int r, int g, int b, int a, int type) =>
        Jp2(FlatJ2k(8, 8, r, g, b, a), new J2kJp2Options { Cdef = [(0, 0, 1), (1, 0, 2), (2, 0, 3), (3, type, 0)] });

    /// <summary>Proves that JPEG 2000 data is always delivered as a PNG, even though it is a compressed image file.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_Jpx_DeliversPng()
    {
        // Arrange
        var jpx = Jp2(FlatJ2k(8, 8, 200, 100, 50), new J2kJp2Options { EnumCs = 16 });

        // Act
        var result = PdfImageFixture.DecodeXObject(JpxImage("/ColorSpace /DeviceRGB", jpx));

        // Assert
        Assert.Equal(8, result.Width);
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 4, 4, 200, 100, 50);
    }

    /// <summary>Proves that JPEG 2000 data without a PDF color space uses its own.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpxWithoutColorSpace_UsesOwnColorSpace()
    {
        // Arrange
        var jpx = Jp2(FlatJ2k(8, 8, 90), new J2kJp2Options { EnumCs = 17 });

        // Act
        var result = PdfImageFixture.DecodeXObject(JpxImage(string.Empty, jpx));

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 90, 90, 90);
    }

    /// <summary>Proves that <c>/SMaskInData 1</c> uses the opacity channel as alpha.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpxSMaskInDataOne_AppliesOpacityChannel()
    {
        // Arrange
        var jpx = AlphaJp2(200, 50, 10, 128, type: 1);

        // Act
        var result = PdfImageFixture.DecodeXObject(JpxImage("/ColorSpace /DeviceRGB /SMaskInData 1", jpx));

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 3, 3, 200, 50, 10, 128);
    }

    /// <summary>Proves that <c>/SMaskInData 2</c> un-premultiplies the color samples.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpxSMaskInDataTwo_UnpremultipliesColors()
    {
        // Arrange: stored colors are the true colors times 128/255
        var jpx = AlphaJp2(100, 25, 5, 128, type: 2);

        // Act
        var result = PdfImageFixture.DecodeXObject(JpxImage("/ColorSpace /DeviceRGB /SMaskInData 2", jpx));

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 3, 3, 199, 50, 10, 128, tolerance: 1);
    }

    /// <summary>Proves that <c>/SMaskInData 0</c> ignores the opacity channel.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpxSMaskInDataZero_IgnoresOpacityChannel()
    {
        // Arrange
        var jpx = AlphaJp2(200, 50, 10, 128, type: 1);

        // Act
        var result = PdfImageFixture.DecodeXObject(JpxImage("/ColorSpace /DeviceRGB /SMaskInData 0", jpx));

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 3, 3, 200, 50, 10, 255);
    }

    /// <summary>Proves that masks off also ignores the JPEG 2000 opacity channel.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpxSMaskInDataWithoutApplyMasks_IsOpaque()
    {
        // Arrange
        var jpx = AlphaJp2(200, 50, 10, 128, type: 1);

        // Act
        var result = PdfImageFixture.DecodeXObject(
            JpxImage("/ColorSpace /DeviceRGB /SMaskInData 1", jpx), new PdfImageDecodeOptions { ApplyMasks = false });

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 3, 3, 200, 50, 10, 255);
    }

    /// <summary>Proves that JPEG 2000 data is not passed through even with passthrough allowed (it is not <c>image/jp2</c>).</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpxWithPassthroughAllowed_StillDecodesToPng()
    {
        // Arrange
        var jpx = Jp2(FlatJ2k(8, 8, 1, 2, 3), new J2kJp2Options { EnumCs = 16 });

        // Act
        var result = PdfImageFixture.DecodeXObject(
            JpxImage("/ColorSpace /DeviceRGB", jpx), new PdfImageDecodeOptions { AllowJpegPassthrough = true });

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
        Assert.Equal("image/png", result.MediaType);
    }

    /// <summary>Proves that a JPEG 2000 soft mask is accepted as an <c>/SMask</c>.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpxSoftMask_BecomesAlpha()
    {
        // Arrange: a gray JPEG 2000 soft mask of 8 x 8, value 64
        var mask = JpxImage("/ColorSpace /DeviceGray", Jp2(FlatJ2k(8, 8, 64), new J2kJp2Options { EnumCs = 17 }));
        var image = PdfImageFixture.RgbImage(8, 8, new byte[8 * 8 * 3], "/SMask 6 0 R");

        // Act
        var result = PdfImageFixture.DecodeXObject(image, null, mask);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 2, 2, 0, 0, 0, 64);
    }

    /// <summary>Proves that a color key on JPEG 2000 data (not applied) is reported rather than silently dropped.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpxWithColorKey_ReportsItIsNotApplied()
    {
        // Arrange
        var jpx = Jp2(FlatJ2k(8, 8, 200, 100, 50), new J2kJp2Options { EnumCs = 16 });

        // Act
        var result = PdfImageFixture.DecodeXObject(JpxImage("/ColorSpace /DeviceRGB /Mask [0 255 0 255 0 255]", jpx));

        // Assert
        PdfImageFixture.AssertConversion(result, "color-key-mask-ignored");
    }

    /// <summary>
    ///     Proves that a custom pixel limit is enforced from the JPEG 2000 header, before any decoding: a codestream that
    ///     cannot be decoded (its tile data is corrupted) is <c>TooLarge</c> under a small limit, while the same data under
    ///     the default limit proceeds to decoding and fails as <c>Invalid</c>. The dictionary declares a size within the
    ///     limit, so only the codestream's own size can trigger the limit.
    /// </summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpxHeaderOverMaxPixels_IsTooLargeBeforeDecoding()
    {
        // Arrange: an 8 x 8 codestream whose body is corrupted, declared as 2 x 2 in the image dictionary
        var jpx = Jp2(FlatJ2k(8, 8, 200, 100, 50), new J2kJp2Options { EnumCs = 16 });
        var cut = (byte[])jpx.Clone();
        Array.Fill(cut, (byte)0xFF, cut.Length - 16, 12);
        var image = PdfImageFixture.Image(
            "/Width 2 /Height 2 /BitsPerComponent 8 /Filter /JPXDecode /ColorSpace /DeviceRGB", cut);

        // Act
        var limited = PdfImageFixture.DecodeXObject(image, new PdfImageDecodeOptions { MaxPixels = 10 });
        var unlimited = PdfImageFixture.DecodeXObject(image);

        // Assert
        PdfImageFixture.AssertFailure(limited, PdfImageDecodeStatus.TooLarge, "image-too-large");
        Assert.NotEqual(PdfImageDecodeStatus.TooLarge, unlimited.Status);
    }
}
