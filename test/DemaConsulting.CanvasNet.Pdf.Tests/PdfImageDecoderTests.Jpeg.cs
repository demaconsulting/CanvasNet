using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>JPEG passthrough and decoding rules of <see cref="PdfImageDecoder"/>.</summary>
public partial class PdfImageDecoderTests
{
    private static readonly Rgba32 Salmon = new(250, 128, 114, 255);

    private static byte[] DctImage(int width, int height, string entries, byte[] jpeg) =>
        PdfImageFixture.Image($"/Width {width} /Height {height} /BitsPerComponent 8 /Filter /DCTDecode {entries}", jpeg);

    private static byte[] RgbJpeg8() => PdfImageFixture.SolidJpeg(8, 8, Salmon);

    private static PdfImageDecodeResult DecodeDct(
        byte[] jpeg, string entries, PdfImageDecodeOptions? options = null, int width = 8, int height = 8, byte[]? extra = null) =>
        PdfImageFixture.DecodeXObject(DctImage(width, height, entries, jpeg), options, extra is null ? [] : [extra]);

    /// <summary>Proves that a faithful RGB JPEG is passed through byte for byte.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_RgbJpeg_PassesThroughUnchanged()
    {
        // Arrange
        var jpeg = RgbJpeg8();

        // Act
        var result = DecodeDct(jpeg, "/ColorSpace /DeviceRGB");

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Passthrough, result.Status);
        Assert.Equal("image/jpeg", result.MediaType);
        Assert.Equal(jpeg, result.Data);
        Assert.Equal(8, result.Width);
        Assert.Equal(8, result.Height);
        Assert.Null(result.ReasonCode);
        Assert.Empty(result.Conversions);
    }

    /// <summary>Proves that a JPEG cut off inside its scan is not passed through, even though its frame header matches.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpegTruncatedAfterStartOfScan_IsNotPassedThrough()
    {
        // Arrange: keep the header segments and the start of the scan, but not the rest
        var jpeg = RgbJpeg8();
        var scan = Array.FindIndex(jpeg, 2, i => i == 0xDA) - 1;
        var truncated = jpeg[..Math.Min(jpeg.Length - 4, scan + 12)];

        // Act
        var result = DecodeDct(truncated, "/ColorSpace /DeviceRGB");

        // Assert: the decode path decides (it reports the damage when it cannot decode)
        Assert.NotEqual(PdfImageDecodeStatus.Passthrough, result.Status);
    }

    /// <summary>Proves that a JPEG without its end-of-image marker is not passed through.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpegWithoutEndOfImage_IsNotPassedThrough()
    {
        // Arrange
        var jpeg = RgbJpeg8();

        // Act
        var result = DecodeDct(jpeg[..^2], "/ColorSpace /DeviceRGB");

        // Assert
        Assert.NotEqual(PdfImageDecodeStatus.Passthrough, result.Status);
    }

    /// <summary>Proves that zero padding after the end-of-image marker is tolerated and passed through unchanged.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpegWithTrailingZeroPadding_PassesThroughUnchanged()
    {
        // Arrange
        byte[] jpeg = [.. RgbJpeg8(), 0, 0, 0, 0];

        // Act
        var result = DecodeDct(jpeg, "/ColorSpace /DeviceRGB");

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Passthrough, result.Status);
        Assert.Equal(jpeg, result.Data);
    }

    /// <summary>Proves that other trailing bytes after the end-of-image marker are not tolerated.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpegWithTrailingGarbage_IsNotPassedThrough()
    {
        // Arrange
        byte[] jpeg = [.. RgbJpeg8(), 1, 2, 3];

        // Act
        var result = DecodeDct(jpeg, "/ColorSpace /DeviceRGB");

        // Assert
        Assert.NotEqual(PdfImageDecodeStatus.Passthrough, result.Status);
    }

    /// <summary>Proves that the completeness check accepts whole files and rejects incomplete ones.</summary>
    [Fact]
    public void PdfJpegHeader_IsComplete_RequiresScanAndEndOfImage()
    {
        // Arrange
        var jpeg = RgbJpeg8();

        // Act / Assert
        Assert.True(PdfJpegHeader.IsComplete(jpeg));
        Assert.True(PdfJpegHeader.IsComplete(PdfImageFixture.GrayJpeg()));
        Assert.False(PdfJpegHeader.IsComplete(jpeg[..^2]));
        Assert.False(PdfJpegHeader.IsComplete(jpeg[..20]));
        Assert.False(PdfJpegHeader.IsComplete([]));
    }

    /// <summary>Proves that a faithful gray JPEG is passed through byte for byte.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_GrayJpeg_PassesThroughUnchanged()
    {
        // Arrange
        var jpeg = PdfImageFixture.GrayJpeg();
        var header = PdfJpegHeader.Read(jpeg)!;

        // Act
        var result = DecodeDct(jpeg, "/ColorSpace /DeviceGray", null, header.Width, header.Height);

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Passthrough, result.Status);
        Assert.Equal(jpeg, result.Data);
        Assert.Equal(header.Width, result.Width);
    }

    /// <summary>Proves that a progressive JPEG is passed through.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_ProgressiveJpeg_PassesThroughUnchanged()
    {
        // Arrange
        var jpeg = File.ReadAllBytes(Path.Join(AppContext.BaseDirectory, "JpegFixtures", "progressive_420.jpg"));
        var header = PdfJpegHeader.Read(jpeg)!;

        // Act
        var result = DecodeDct(jpeg, "/ColorSpace /DeviceRGB", null, header.Width, header.Height);

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Passthrough, result.Status);
        Assert.Equal(jpeg, result.Data);
    }

    /// <summary>Proves that an ICCBased JPEG is passed through and the lost profile is reported.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_IccBasedJpeg_PassesThroughAndReportsDroppedProfile()
    {
        // Arrange
        var jpeg = RgbJpeg8();
        var profile = PdfImageFixture.Stream("/N 3 /Alternate /DeviceRGB", [0, 0, 0, 0]);

        // Act
        var result = DecodeDct(jpeg, "/ColorSpace [/ICCBased 6 0 R]", null, extra: profile);

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Passthrough, result.Status);
        Assert.Equal(jpeg, result.Data);
        PdfImageFixture.AssertConversion(result, "icc-profile-dropped");
    }

    /// <summary>Proves that an ICCBased gray JPEG (N = 1) is passed through.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_IccBasedGrayJpeg_PassesThrough()
    {
        // Arrange
        var jpeg = PdfImageFixture.GrayJpeg();
        var header = PdfJpegHeader.Read(jpeg)!;
        var profile = PdfImageFixture.Stream("/N 1", [0, 0, 0, 0]);

        // Act
        var result = DecodeDct(jpeg, "/ColorSpace [/ICCBased 6 0 R]", null, header.Width, header.Height, profile);

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Passthrough, result.Status);
    }

    /// <summary>Proves that passthrough can be turned off, giving a PNG with (nearly) the JPEG's colors.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpegWithPassthroughDisabled_DecodesToPng()
    {
        // Arrange / Act
        var result = DecodeDct(RgbJpeg8(), "/ColorSpace /DeviceRGB", new PdfImageDecodeOptions { AllowJpegPassthrough = false });

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 4, 4, Salmon.R, Salmon.G, Salmon.B, 255, tolerance: 4);
    }

    /// <summary>Proves that an identity <c>/Decode</c> still allows passthrough.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpegWithIdentityDecode_PassesThrough()
    {
        // Arrange / Act
        var result = DecodeDct(RgbJpeg8(), "/ColorSpace /DeviceRGB /Decode [0 1 0 1 0 1]");

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Passthrough, result.Status);
    }

    /// <summary>Proves that an inverting <c>/Decode</c> prevents passthrough and is applied to the pixels.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpegWithInvertedDecode_DecodesInverted()
    {
        // Arrange / Act
        var result = DecodeDct(RgbJpeg8(), "/ColorSpace /DeviceRGB /Decode [1 0 1 0 1 0]");

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 4, 4, (byte)(255 - Salmon.R), (byte)(255 - Salmon.G), (byte)(255 - Salmon.B), 255, tolerance: 4);
    }

    /// <summary>Proves that a JPEG with an <c>/SMask</c> is decoded to a PNG with alpha.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpegWithSoftMask_DecodesWithAlpha()
    {
        // Arrange
        var mask = PdfImageFixture.GrayImage(8, 8, Enumerable.Repeat((byte)100, 64).ToArray());

        // Act
        var result = DecodeDct(RgbJpeg8(), "/ColorSpace /DeviceRGB /SMask 6 0 R", extra: mask);

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 4, 4, Salmon.R, Salmon.G, Salmon.B, 100, tolerance: 4);
    }

    /// <summary>Proves that masks turned off let a masked JPEG pass through (the delivered image is opaque).</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpegWithSoftMaskAndMasksOff_PassesThrough()
    {
        // Arrange
        var mask = PdfImageFixture.GrayImage(8, 8, new byte[64]);

        // Act
        var result = DecodeDct(
            RgbJpeg8(), "/ColorSpace /DeviceRGB /SMask 6 0 R", new PdfImageDecodeOptions { ApplyMasks = false }, extra: mask);

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Passthrough, result.Status);
    }

    /// <summary>Proves that a JPEG with a color-key <c>/Mask</c> is decoded and the matching pixels become transparent.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpegWithColorKeyMask_MakesMatchingPixelsTransparent()
    {
        // Arrange: the key covers the (near) salmon the JPEG decodes to
        var result = DecodeDct(RgbJpeg8(), "/ColorSpace /DeviceRGB /Mask [240 255 118 138 104 124]");

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
        using var png = PdfImageFixture.LoadPng(result);
        Assert.Equal(0, png[4, 4].A);
    }

    /// <summary>Proves that a JPEG whose frame size differs from <c>/Width</c> and <c>/Height</c> is decoded at the JPEG's size.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpegWithSizeMismatch_DecodesAtJpegSize()
    {
        // Arrange / Act: the dictionary claims 9 x 9
        var result = DecodeDct(RgbJpeg8(), "/ColorSpace /DeviceRGB", null, 9, 9);

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
        Assert.Equal(8, result.Width);
        Assert.Equal(8, result.Height);
    }

    /// <summary>Proves that <c>/ColorTransform 0</c> on three-component YCbCr data prevents passthrough and is reported as unsupported.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpegWithOverridingColorTransform_IsNotPassedThrough()
    {
        // Arrange
        var image = PdfImageFixture.Image(
            "/Width 8 /Height 8 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /DecodeParms << /ColorTransform 0 >>",
            RgbJpeg8());

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert: the transform says "RGB components", which the core JPEG decoder cannot decode
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Unsupported, "unsupported-jpeg");
    }

    /// <summary>Proves that <c>/ColorTransform 1</c> matching the JPEG's own transform still allows passthrough.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpegWithMatchingColorTransform_PassesThrough()
    {
        // Arrange
        var image = PdfImageFixture.Image(
            "/Width 8 /Height 8 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /DecodeParms << /ColorTransform 1 >>",
            RgbJpeg8());

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Passthrough, result.Status);
    }

    /// <summary>Proves that an Adobe marker with transform 1 (YCbCr) is passed through.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpegWithAdobeYCbCr_PassesThrough()
    {
        // Arrange
        var jpeg = PdfImageFixture.WithAdobeTransform(RgbJpeg8(), 1);

        // Act
        var result = DecodeDct(jpeg, "/ColorSpace /DeviceRGB");

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Passthrough, result.Status);
        Assert.Equal(jpeg, result.Data);
    }

    /// <summary>Proves that JPEG data that stores RGB (Adobe transform 0) is passed through, because readers honor the marker.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpegWithAdobeRgbMarker_PassesThrough()
    {
        // Arrange
        var jpeg = PdfImageFixture.WithAdobeTransform(RgbJpeg8(), 0);

        // Act
        var result = DecodeDct(jpeg, "/ColorSpace /DeviceRGB");

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Passthrough, result.Status);
    }

    /// <summary>Proves that JPEG data that stores RGB cannot be decoded when passthrough is off.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpegWithAdobeRgbMarkerAndNoPassthrough_ReportsUnsupportedJpeg()
    {
        // Arrange
        var jpeg = PdfImageFixture.WithAdobeTransform(RgbJpeg8(), 0);

        // Act
        var result = DecodeDct(jpeg, "/ColorSpace /DeviceRGB", new PdfImageDecodeOptions { AllowJpegPassthrough = false });

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Unsupported, "unsupported-jpeg");
    }

    /// <summary>Proves that a non-baseline (extended sequential) JPEG is neither passed through nor decodable.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PdfImageDecoder_Decode_NonBaselineJpeg_ReportsUnsupportedJpeg(bool allowPassthrough)
    {
        // Arrange: the frame marker says SOF1 (extended sequential), which the passthrough rule and the codec exclude
        var jpeg = PdfImageFixture.WithFrameMarker(RgbJpeg8(), 0xC1);

        // Act
        var result = DecodeDct(jpeg, "/ColorSpace /DeviceRGB", new PdfImageDecodeOptions { AllowJpegPassthrough = allowPassthrough });

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Unsupported, "unsupported-jpeg");
    }

    /// <summary>Proves that a four-component (CMYK or YCCK) JPEG is reported as unsupported.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CmykJpeg_ReportsUnsupportedJpeg()
    {
        // Arrange: the frame header declares four components
        var jpeg = PdfImageFixture.WithAdobeTransform(PdfImageFixture.WithComponentCount(RgbJpeg8(), 4), 2);

        // Act
        var result = DecodeDct(jpeg, "/ColorSpace /DeviceCMYK /Decode [1 0 1 0 1 0 1 0]");

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Unsupported, "unsupported-jpeg");
    }

    /// <summary>Proves that a JPEG whose component count does not fit the color space is decoded, not passed through.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_GrayJpegWithRgbColorSpace_IsDecodedAndReported()
    {
        // Arrange
        var jpeg = PdfImageFixture.GrayJpeg();
        var header = PdfJpegHeader.Read(jpeg)!;

        // Act
        var result = DecodeDct(jpeg, "/ColorSpace /DeviceRGB", null, header.Width, header.Height);

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
        PdfImageFixture.AssertConversion(result, "jpeg-colorspace-ignored");
    }

    /// <summary>Proves that a gray JPEG in a Separation color space is routed through the tint transform.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_GrayJpegInSeparation_AppliesTintTransform()
    {
        // Arrange: tint t maps to (1, 1 - t, 1 - t), so green and blue equal 255 minus the decoded gray
        var jpeg = PdfImageFixture.GrayJpeg();
        var header = PdfJpegHeader.Read(jpeg)!;
        using var referenceStream = new MemoryStream(jpeg);
        using var reference = JpegCodec.Load(referenceStream);

        // Act
        var result = DecodeDct(
            jpeg,
            "/ColorSpace [/Separation /Spot /DeviceRGB << /FunctionType 2 /Domain [0 1] /C0 [1 1 1] /C1 [1 0 0] /N 1 >>]",
            null,
            header.Width,
            header.Height);

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
        using var png = PdfImageFixture.LoadPng(result);
        var tint = reference[2, 2].R;
        PdfImageFixture.AssertPixel(png, 2, 2, 255, (byte)(255 - tint), (byte)(255 - tint), 255, tolerance: 1);
        PdfImageFixture.AssertConversion(result, "tint-transform-to-rgb");
    }

    /// <summary>Proves that a JPEG in a CalRGB color space is converted rather than passed through.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpegInCalRgb_IsConverted()
    {
        // Arrange / Act
        var result = DecodeDct(
            RgbJpeg8(),
            "/ColorSpace [/CalRGB << /WhitePoint [0.9505 1 1.089] /Gamma [1 1 1] >>]");

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
        PdfImageFixture.AssertConversion(result, "cie-to-srgb");
    }

    /// <summary>Proves that corrupt JPEG data is reported as invalid.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CorruptJpeg_ReportsInvalid()
    {
        // Arrange: not a JPEG at all
        var result = DecodeDct([1, 2, 3, 4, 5, 6], "/ColorSpace /DeviceRGB");

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Invalid, "invalid-image-data");
    }

    /// <summary>Proves that a truncated JPEG (cut inside its tables and scan) is reported as invalid, not thrown.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_TruncatedJpeg_ReportsInvalid()
    {
        // Arrange: keep only the first half of the file
        var jpeg = RgbJpeg8();
        var truncated = jpeg[..(jpeg.Length / 2)];

        // Act
        var result = DecodeDct(truncated, "/ColorSpace /DeviceRGB", new PdfImageDecodeOptions { AllowJpegPassthrough = false });

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Invalid, "invalid-image-data");
    }

    /// <summary>Proves that a JPEG over the pixel limit is reported as too large before it is decoded.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpegOverMaxPixels_ReportsTooLarge()
    {
        // Arrange / Act
        var result = DecodeDct(
            RgbJpeg8(), "/ColorSpace /DeviceRGB", new PdfImageDecodeOptions { AllowJpegPassthrough = false, MaxPixels = 10 });

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.TooLarge, "image-too-large");
    }

    /// <summary>Proves that passthrough does not decode pixels and so is not limited by <see cref="PdfImageDecodeOptions.MaxPixels"/>.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_PassthroughJpegOverMaxPixels_StillPassesThrough()
    {
        // Arrange / Act
        var result = DecodeDct(RgbJpeg8(), "/ColorSpace /DeviceRGB", new PdfImageDecodeOptions { MaxPixels = 10 });

        // Assert: passthrough judges the header only, so the pixel limit (checked when decoding) does not apply
        Assert.Equal(PdfImageDecodeStatus.Passthrough, result.Status);
    }

    /// <summary>Proves that the JPEG header reader reports size, components and the Adobe transform.</summary>
    [Fact]
    public void PdfJpegHeader_Read_ReportsFrameAndAdobeMarker()
    {
        // Arrange
        var jpeg = PdfImageFixture.WithAdobeTransform(RgbJpeg8(), 1);

        // Act
        var header = PdfJpegHeader.Read(jpeg);

        // Assert
        Assert.NotNull(header);
        Assert.Equal(8, header.Width);
        Assert.Equal(8, header.Height);
        Assert.Equal(3, header.Components);
        Assert.Equal(8, header.Precision);
        Assert.Equal(1, header.AdobeTransform);
        Assert.True(header.IsCommonEncoding);
        Assert.Equal(1, header.OwnColorTransform);
    }

    /// <summary>Proves that the JPEG header reader rejects data that is not a JPEG or has no frame.</summary>
    [Theory]
    [InlineData(new byte[] { })]
    [InlineData(new byte[] { 0xFF, 0xD8 })]
    [InlineData(new byte[] { 1, 2, 3, 4, 5 })]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xDA, 0x00, 0x02 })]
    public void PdfJpegHeader_Read_NotAJpegOrNoFrame_ReturnsNull(byte[] data) =>
        Assert.Null(PdfJpegHeader.Read(data));
}
