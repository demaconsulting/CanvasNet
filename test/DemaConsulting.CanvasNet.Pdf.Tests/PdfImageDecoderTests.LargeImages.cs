using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Images larger than 8192 pixels on a side of <see cref="PdfImageDecoder"/>: a single image is written to a file and
///     never drawn on a page surface, so only <see cref="PdfImageDecodeOptions.MaxPixels"/> limits its size.
/// </summary>
public partial class PdfImageDecoderTests
{
    /// <summary>A length beyond the largest surface (<see cref="Surface.MaxDimension"/>) on one side.</summary>
    private const int Long = 9000;

    /// <summary>Builds <paramref name="count"/> bytes of a ramp: sample <c>i</c> of component <c>c</c> is <c>(i * (2c + 3)) mod 256</c>.</summary>
    private static byte[] Ramp(int count, int components = 1)
    {
        var data = new byte[count * components];
        for (var i = 0; i < count; i++)
        {
            for (var c = 0; c < components; c++)
            {
                data[(i * components) + c] = (byte)(i * ((2 * c) + 3));
            }
        }

        return data;
    }

    /// <summary>Gets the pixel index of the pixel at <paramref name="x"/>, <paramref name="y"/> of an image <paramref name="width"/> wide.</summary>
    private static int Index(int width, int x, int y) => (y * width) + x;

    /// <summary>Gets a few positions of a <paramref name="width"/> x <paramref name="height"/> image, including both ends and the 8192 boundary.</summary>
    private static IEnumerable<(int X, int Y)> Probes(int width, int height)
    {
        var count = width * height;
        foreach (var i in new[] { 0, 1, 4095, 8191, 8192, 8193, count - 1 })
        {
            yield return (i % width, i / width);
        }
    }

    /// <summary>Proves that a gray image larger than a surface on one side decodes, with its dimensions and its pixels.</summary>
    [Theory]
    [InlineData(Long, 1)]
    [InlineData(1, Long)]
    public void PdfImageDecoder_Decode_GrayBeyondSurfaceDimension_DecodesPixels(int width, int height)
    {
        // Arrange
        var image = PdfImageFixture.GrayImage(width, height, Ramp(width * height));

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
        Assert.Equal(width, result.Width);
        Assert.Equal(height, result.Height);
        var png = RawPng.Read(result.Data!);
        Assert.Equal((width, height, 3), (png.Width, png.Height, png.Channels));
        foreach (var (x, y) in Probes(width, height))
        {
            var v = (byte)(Index(width, x, y) * 3);
            Assert.Equal((v, v, v, (byte)255), png[x, y]);
        }
    }

    /// <summary>Proves that a DeviceRGB image larger than a surface on one side decodes, with its dimensions and its pixels.</summary>
    [Theory]
    [InlineData(Long, 1)]
    [InlineData(1, Long)]
    public void PdfImageDecoder_Decode_RgbBeyondSurfaceDimension_DecodesPixels(int width, int height)
    {
        // Arrange
        var image = PdfImageFixture.RgbImage(width, height, Ramp(width * height, 3));

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
        var png = RawPng.Read(result.Data!);
        Assert.Equal((width, height), (png.Width, png.Height));
        foreach (var (x, y) in Probes(width, height))
        {
            var i = Index(width, x, y);
            Assert.Equal(((byte)(i * 3), (byte)(i * 5), (byte)(i * 7), (byte)255), png[x, y]);
        }
    }

    /// <summary>Builds a 2-bit-index-in-8-bit Indexed image: index <c>i mod 4</c> into a four-color RGB palette.</summary>
    private static byte[] IndexedImage(int width, int height, string extra = "")
    {
        var indices = new byte[width * height];
        for (var i = 0; i < indices.Length; i++)
        {
            indices[i] = (byte)(i % 4);
        }

        return PdfImageFixture.Image(
            $"/Width {width} /Height {height} /ColorSpace [/Indexed /DeviceRGB 3 <FF0000 00FF00 0000FF 102030>] /BitsPerComponent 8 {extra}",
            indices);
    }

    /// <summary>The colors of the palette of <see cref="IndexedImage"/>.</summary>
    private static readonly (byte R, byte G, byte B)[] IndexedPalette = [(255, 0, 0), (0, 255, 0), (0, 0, 255), (0x10, 0x20, 0x30)];

    /// <summary>Proves that an Indexed image larger than a surface on one side decodes through its palette.</summary>
    [Theory]
    [InlineData(Long, 1)]
    [InlineData(1, Long)]
    public void PdfImageDecoder_Decode_IndexedBeyondSurfaceDimension_DecodesPalettePixels(int width, int height)
    {
        // Arrange / Act
        var result = PdfImageFixture.DecodeXObject(IndexedImage(width, height));

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
        var png = RawPng.Read(result.Data!);
        Assert.Equal((width, height), (png.Width, png.Height));
        foreach (var (x, y) in Probes(width, height))
        {
            var (r, g, b) = IndexedPalette[Index(width, x, y) % 4];
            Assert.Equal((r, g, b, (byte)255), png[x, y]);
        }
    }

    /// <summary>Proves that a soft mask on the image's own grid becomes the alpha channel of a gray, RGB or Indexed image larger than a surface.</summary>
    [Theory]
    [InlineData("gray", Long, 1)]
    [InlineData("gray", 1, Long)]
    [InlineData("rgb", Long, 1)]
    [InlineData("rgb", 1, Long)]
    [InlineData("indexed", Long, 1)]
    [InlineData("indexed", 1, Long)]
    public void PdfImageDecoder_Decode_SoftMaskBeyondSurfaceDimension_AppliesAlpha(string kind, int width, int height)
    {
        // Arrange: the mask opacity of pixel i is (3 i) mod 256
        var image = kind switch
        {
            "gray" => PdfImageFixture.GrayImage(width, height, Ramp(width * height), "/SMask 6 0 R"),
            "rgb" => PdfImageFixture.RgbImage(width, height, Ramp(width * height, 3), "/SMask 6 0 R"),
            _ => IndexedImage(width, height, "/SMask 6 0 R"),
        };
        var mask = PdfImageFixture.GrayImage(width, height, Ramp(width * height));

        // Act
        var result = PdfImageFixture.DecodeXObject(image, null, mask);

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
        Assert.Empty(result.Conversions);
        var png = RawPng.Read(result.Data!);
        Assert.Equal((width, height, 4), (png.Width, png.Height, png.Channels));
        foreach (var (x, y) in Probes(width, height))
        {
            var i = Index(width, x, y);
            var (r, g, b, a) = png[x, y];
            Assert.Equal((byte)(i * 3), a);
            var expected = kind switch
            {
                "gray" => ((byte)(i * 3), (byte)(i * 3), (byte)(i * 3)),
                "rgb" => ((byte)(i * 3), (byte)(i * 5), (byte)(i * 7)),
                _ => IndexedPalette[i % 4],
            };
            Assert.Equal(expected, (r, g, b));
        }
    }

    /// <summary>Proves that a soft mask on a different pixel grid (smaller, or larger than a surface itself) is scaled to a large image's grid.</summary>
    [Theory]
    [InlineData(Long, 1, 4500, 1)]
    [InlineData(1, Long, 1, 4500)]
    [InlineData(Long, 1, 30000, 1)]
    [InlineData(1, Long, 1, 30000)]
    [InlineData(Long, 2, 20000, 3)]
    public void PdfImageDecoder_Decode_SoftMaskOnOtherGridBeyondSurfaceDimension_ScalesMask(
        int width, int height, int maskWidth, int maskHeight)
    {
        // Arrange: a constant mask stays constant however it is scaled
        var image = PdfImageFixture.RgbImage(width, height, Ramp(width * height, 3), "/SMask 6 0 R");
        var mask = PdfImageFixture.GrayImage(maskWidth, maskHeight, Enumerable.Repeat((byte)128, maskWidth * maskHeight).ToArray());

        // Act
        var result = PdfImageFixture.DecodeXObject(image, new PdfImageDecodeOptions { MaxPixels = 100_000 }, mask);

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
        PdfImageFixture.AssertConversion(result, "mask-scaled");
        var png = RawPng.Read(result.Data!);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                Assert.Equal(128, png[x, y].A);
            }
        }
    }

    /// <summary>Proves that a soft mask that varies along a large image is scaled to the right pixels (a ramp over the mask's grid).</summary>
    [Fact]
    public void PdfImageDecoder_Decode_SoftMaskRampOnHalfGridBeyondSurfaceDimension_ScalesSmoothly()
    {
        // Arrange: mask sample j of a 4500-wide mask is j / 18 (0 to 250); the image is twice as wide
        var maskSamples = new byte[4500];
        for (var j = 0; j < maskSamples.Length; j++)
        {
            maskSamples[j] = (byte)(j / 18);
        }

        var image = PdfImageFixture.GrayImage(Long, 1, new byte[Long], "/SMask 6 0 R");
        var mask = PdfImageFixture.GrayImage(4500, 1, maskSamples);

        // Act
        var result = PdfImageFixture.DecodeXObject(image, null, mask);

        // Assert: the interpolated alpha follows the ramp (within the interpolation's rounding) at both ends of the surface boundary
        var png = RawPng.Read(result.Data!);
        foreach (var x in new[] { 1000, 4095, 4096, 8191, 8192, 8500 })
        {
            var expected = (((x + 0.5) / 2.0) - 0.5) / 18.0;
            Assert.InRange(png[x, 0].A, (int)expected - 2, (int)expected + 2);
        }
    }

    /// <summary>Proves that the colors of a large premultiplied image are restored with the soft mask's <c>/Matte</c>.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_MatteBeyondSurfaceDimension_RemovesMatte()
    {
        // Arrange: opacity 128 everywhere; samples are premultiplied against a black matte
        var image = PdfImageFixture.RgbImage(Long, 1, Enumerable.Repeat((byte)60, Long * 3).ToArray(), "/SMask 6 0 R");
        var mask = PdfImageFixture.Image(
            $"/Width {Long} /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /Matte [0 0 0]",
            Enumerable.Repeat((byte)128, Long).ToArray());

        // Act
        var result = PdfImageFixture.DecodeXObject(image, null, mask);

        // Assert: 60 * 255 / 128 = 119.5 -> 120
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
        PdfImageFixture.AssertConversion(result, "matte-removed");
        var png = RawPng.Read(result.Data!);
        Assert.Equal(((byte)120, (byte)120, (byte)120, (byte)128), png[0, 0]);
        Assert.Equal(((byte)120, (byte)120, (byte)120, (byte)128), png[Long - 1, 0]);
    }

    /// <summary>Proves that a stencil mask larger than a surface decodes: black where it paints, transparent elsewhere.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_StencilMaskBeyondSurfaceDimension_DecodesBlackAndTransparent()
    {
        // Arrange: 0xAA is bits 1010 1010; a stencil paints where the sample is 0
        var image = PdfImageFixture.Image(
            $"/Width {Long} /Height 1 /ImageMask true /BitsPerComponent 1",
            Enumerable.Repeat((byte)0xAA, Long / 8).ToArray());

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
        PdfImageFixture.AssertConversion(result, "stencil-drawn-black");
        var png = RawPng.Read(result.Data!);
        Assert.Equal(((byte)0, (byte)0, (byte)0, (byte)0), png[0, 0]);
        Assert.Equal(((byte)0, (byte)0, (byte)0, (byte)255), png[1, 0]);
        Assert.Equal(((byte)0, (byte)0, (byte)0, (byte)255), png[Long - 1, 0]);
    }

    /// <summary>Proves that an explicit stencil <c>/Mask</c> on a coarser grid is scaled (nearest neighbor) to a large image.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_ExplicitMaskBeyondSurfaceDimension_ScalesMask()
    {
        // Arrange: the first 8 samples of the 4500-wide stencil are 1 (not painted); the rest are 0 (painted)
        var stencil = new byte[(4500 + 7) / 8];
        stencil[0] = 0xFF;
        var image = PdfImageFixture.RgbImage(Long, 1, Ramp(Long, 3), "/Mask 6 0 R");
        var mask = PdfImageFixture.Image("/Width 4500 /Height 1 /ImageMask true /BitsPerComponent 1", stencil);

        // Act
        var result = PdfImageFixture.DecodeXObject(image, null, mask);

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
        PdfImageFixture.AssertConversion(result, "mask-scaled");
        var png = RawPng.Read(result.Data!);
        Assert.Equal(0, png[0, 0].A);
        Assert.Equal(0, png[15, 0].A);
        Assert.Equal(255, png[16, 0].A);
        Assert.Equal(255, png[Long - 1, 0].A);
    }

    /// <summary>Proves that the samples of a large image may be packed (1-bit gray) and are still decoded.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_OneBitGrayBeyondSurfaceDimension_DecodesPixels()
    {
        // Arrange: 0x0F is bits 0000 1111
        var image = PdfImageFixture.Image(
            $"/Width {Long} /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 1",
            Enumerable.Repeat((byte)0x0F, Long / 8).ToArray());

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        var png = RawPng.Read(result.Data!);
        Assert.Equal(((byte)0, (byte)0, (byte)0, (byte)255), png[3, 0]);
        Assert.Equal(((byte)255, (byte)255, (byte)255, (byte)255), png[4, 0]);
        Assert.Equal(((byte)255, (byte)255, (byte)255, (byte)255), png[Long - 1, 0]);
    }

    /// <summary>Proves that a <c>/Decode</c> array and Flate compression still work on an image larger than a surface.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_FlateWithDecodeBeyondSurfaceDimension_InvertsSamples()
    {
        // Arrange
        var image = PdfImageFixture.GrayImage(
            Long, 1, PdfImageFixture.Flate(Ramp(Long)), "/Filter /FlateDecode /Decode [1 0]");

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        var png = RawPng.Read(result.Data!);
        var inverted = (byte)(255 - unchecked((byte)(8500 * 3)));
        Assert.Equal((inverted, inverted, inverted, (byte)255), png[8500, 0]);
    }

    /// <summary>Proves that a CCITT Group 4 image wider than a surface decodes.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CcittBeyondSurfaceDimension_DecodesRows()
    {
        // Arrange
        var expected = CcittHarness.Pattern("text", Long, 3);
        var data = CcittTestEncoder.Encode(expected, new CcittTestEncoder.Options(-1));
        var image = PdfImageFixture.Image(CcittHarness.ImageEntries(Long, 3, CcittHarness.Parms(Long, 3, -1)), data);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
        var png = RawPng.Read(result.Data!);
        Assert.Equal((Long, 3), (png.Width, png.Height));
        for (var y = 0; y < 3; y++)
        {
            for (var x = 0; x < Long; x += 7)
            {
                var v = expected[x, y] ? (byte)0 : (byte)255;
                Assert.Equal((v, v, v, (byte)255), png[x, y]);
            }
        }
    }

    /// <summary>Builds a baseline grayscale JPEG of <paramref name="width"/> x 8 pixels that is mid-gray everywhere, byte by byte (the core encoder cannot make a file wider than a surface).</summary>
    private static byte[] WideGrayJpeg(int width)
    {
        var scan = new List<byte>();
        var blocks = (width + 7) / 8;
        var bits = new System.Collections.BitArray(blocks * 2 + ((8 - ((blocks * 2) % 8)) % 8), true);
        for (var i = 0; i < blocks * 2; i++)
        {
            // Per block: the DC code (difference 0, the single DC symbol) and the end-of-block code, both the bit 0
            bits[i] = false;
        }

        var packed = new byte[bits.Length / 8];
        for (var i = 0; i < bits.Length; i++)
        {
            if (bits[i])
            {
                packed[i / 8] |= (byte)(0x80 >> (i % 8));
            }
        }

        scan.AddRange(packed);
        List<byte> jpeg =
        [
            0xFF, 0xD8,
            0xFF, 0xDB, 0x00, 0x43, 0x00, .. Enumerable.Repeat((byte)1, 64),
            0xFF, 0xC0, 0x00, 0x0B, 0x08, 0x00, 0x08, (byte)(width >> 8), (byte)width, 0x01, 0x01, 0x11, 0x00,
            0xFF, 0xC4, 0x00, 0x14, 0x00, 0x01, .. new byte[15], 0x00,
            0xFF, 0xC4, 0x00, 0x14, 0x10, 0x01, .. new byte[15], 0x00,
            0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x3F, 0x00,
            .. scan,
            0xFF, 0xD9,
        ];
        return [.. jpeg];
    }

    /// <summary>Proves that a baseline JPEG wider than a surface that cannot pass through (here by an option) is decoded.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpegBeyondSurfaceDimension_DecodesPixels()
    {
        // Arrange
        var jpeg = WideGrayJpeg(Long);
        var image = PdfImageFixture.Image(
            $"/Width {Long} /Height 8 /ColorSpace /DeviceGray /BitsPerComponent 8 /Filter /DCTDecode", jpeg);

        // Act
        var result = PdfImageFixture.DecodeXObject(image, new PdfImageDecodeOptions { AllowJpegPassthrough = false });

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
        Assert.Equal((Long, 8), (result.Width, result.Height));
        var png = RawPng.Read(result.Data!);
        Assert.Equal(((byte)128, (byte)128, (byte)128, (byte)255), png[0, 0]);
        Assert.Equal(((byte)128, (byte)128, (byte)128, (byte)255), png[Long - 1, 7]);
    }

    /// <summary>Proves that a faithful JPEG wider than a surface is still passed through unchanged.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_JpegBeyondSurfaceDimension_StillPassesThrough()
    {
        // Arrange
        var jpeg = WideGrayJpeg(Long);
        var image = PdfImageFixture.Image(
            $"/Width {Long} /Height 8 /ColorSpace /DeviceGray /BitsPerComponent 8 /Filter /DCTDecode", jpeg);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Passthrough, result.Status);
        Assert.Equal(jpeg, result.Data);
    }

    /// <summary>Proves that <see cref="PdfImageDecodeOptions.MaxPixels"/> still limits a large image: one pixel fewer than it has is too large.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_BeyondSurfaceDimensionOverMaxPixels_ReportsTooLarge()
    {
        // Arrange
        var image = PdfImageFixture.GrayImage(Long, 1, Ramp(Long));

        // Act
        var result = PdfImageFixture.DecodeXObject(image, new PdfImageDecodeOptions { MaxPixels = Long - 1 });

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.TooLarge, "image-too-large");
        Assert.Contains("9000 x 1", result.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("on a side", result.Reason, StringComparison.Ordinal);
    }

    /// <summary>Proves that an image larger than a surface on one side with exactly <see cref="PdfImageDecodeOptions.MaxPixels"/> pixels decodes.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_BeyondSurfaceDimensionExactlyMaxPixels_Decodes()
    {
        // Arrange
        var image = PdfImageFixture.GrayImage(1, Long, Ramp(Long));

        // Act
        var result = PdfImageFixture.DecodeXObject(image, new PdfImageDecodeOptions { MaxPixels = Long });

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
    }

    /// <summary>Proves that the default pixel limit (8192 by 8192 pixels) is a pixel count: an image with more pixels is too large however it is shaped.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_DefaultLimitOverPixelCount_ReportsTooLarge()
    {
        // Arrange: 8192 x 8193 pixels, declared with no data (the size is judged first)
        var image = PdfImageFixture.GrayImage(Surface.MaxDimension, Surface.MaxDimension + 1, [0]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.TooLarge, "image-too-large");
    }

    /// <summary>Proves that a soft mask with more pixels than the limit still fails a large image's decode as too large.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_SoftMaskBeyondSurfaceDimensionOverMaxPixels_ReportsTooLarge()
    {
        // Arrange: the image has exactly the limit; its mask has twice as many pixels
        var image = PdfImageFixture.GrayImage(Long, 1, Ramp(Long), "/SMask 6 0 R");
        var mask = PdfImageFixture.GrayImage(Long, 2, new byte[Long * 2]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image, new PdfImageDecodeOptions { MaxPixels = Long }, mask);

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.TooLarge, "image-too-large");
    }

    /// <summary>Proves that decoding the same large image twice, in two documents, gives identical bytes.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_BeyondSurfaceDimension_IsByteIdentical()
    {
        // Arrange
        var pdf = PdfImageFixture.ImagePdf(
            PdfImageFixture.RgbImage(Long, 1, Ramp(Long, 3), "/SMask 6 0 R"),
            PdfImageFixture.GrayImage(4500, 1, Ramp(4500)));

        // Act
        var first = PdfImageFixture.DecodeImage(pdf);
        var second = PdfImageFixture.DecodeImage(pdf);

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, first.Status);
        Assert.Equal(first.Data, second.Data);
    }

    /// <summary>Proves that a mask is scaled to the same alpha by tiles as by one whole resampling, however the tiles fall.</summary>
    [Theory]
    [InlineData(300, 200, 500, 400, 64)]
    [InlineData(700, 500, 300, 200, 64)]
    [InlineData(300, 200, 301, 199, 50)]
    [InlineData(90, 3, 40, 70, 33)]
    public void PdfDocument_ApplySoftMaskOpacity_TiledMatchesWholeResampling(
        int maskWidth, int maskHeight, int width, int height, int tileLimit)
    {
        // Arrange: a mask of mixed values and a white opaque image
        using var mask = ImageRaster.Create(maskWidth, maskHeight, large: true);
        for (var y = 0; y < maskHeight; y++)
        {
            for (var x = 0; x < maskWidth; x++)
            {
                var v = (byte)(((x * 7) + (y * 13) + (x * y % 11)) % 256);
                mask[x, y] = new Rgba32(v, v, v, 255);
            }
        }

        using var whole = ImageRaster.Create(width, height, large: true);
        using var tiled = ImageRaster.Create(width, height, large: true);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                whole[x, y] = new Rgba32(255, 255, 255, 255);
                tiled[x, y] = new Rgba32(255, 255, 255, 255);
            }
        }

        var export = new PdfDocument.ImageExportContext(long.MaxValue, true, CancellationToken.None);

        // Act: the whole resampling is the surface's own resize; the tiled one is forced to small tiles
        using var maskSurface = new Surface(maskWidth, maskHeight);
        for (var y = 0; y < maskHeight; y++)
        {
            for (var x = 0; x < maskWidth; x++)
            {
                maskSurface[x, y] = mask[x, y];
            }
        }

        using var resized = maskSurface.Resize(width, height, ResamplingMode.Bilinear);
        PdfDocument.ApplySoftMaskOpacity(whole, mask, export);
        PdfDocument.ApplySoftMaskOpacity(tiled, mask, export, tileLimit);

        // Assert: pixel by pixel, and the whole path is the engine's own resize
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                Assert.Equal(resized[x, y].R, whole[x, y].A);
                Assert.Equal(whole[x, y].A, tiled[x, y].A);
            }
        }
    }

    /// <summary>Proves that a mask too different in size from the image to be scaled within a surface is ignored, and reported, not fatal.</summary>
    [Fact]
    public void PdfDocument_ApplySoftMaskOpacity_MaskFarTooLargeForTile_ThrowsInvalidDataException()
    {
        // Arrange: one output pixel would need 100 source pixels, and tiles are 64 wide
        using var mask = ImageRaster.Create(1000, 1, large: true);
        using var image = ImageRaster.Create(10, 1, large: true);
        var export = new PdfDocument.ImageExportContext(long.MaxValue, true, CancellationToken.None);

        // Act / Assert
        Assert.Throws<InvalidDataException>(() => PdfDocument.ApplySoftMaskOpacity(image, mask, export, 64));
    }

    /// <summary>Proves that a surface-backed raster refuses a side beyond the surface, while a large raster allows it (the renderer keeps its ceiling).</summary>
    [Fact]
    public void ImageRaster_Create_SurfaceBackedKeepsCeilingLargeDoesNot()
    {
        // Arrange / Act / Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageRaster.Create(Surface.MaxDimension + 1, 1, large: false));
        using var large = ImageRaster.Create(Surface.MaxDimension + 1, 1, large: true);
        Assert.Equal(Surface.MaxDimension + 1, large.Width);
        Assert.Throws<PdfDocument.PdfImageTooLargeException>(() => ImageRaster.Create(40000, 40000, large: true));
    }

    /// <summary>Proves that the renderer still refuses an image beyond the surface's size (rendering is unchanged by large single-image decoding).</summary>
    [Fact]
    public void PdfDocument_Render_ImageBeyondSurfaceDimension_IsSkippedWithNote()
    {
        // Arrange: a 9000 x 1 gray image drawn on a page
        var pdf = PdfImageFixture.ImagePdf(PdfImageFixture.GrayImage(Long, 1, Ramp(Long)));

        // Act
        using var outcome = PdfRenderOutcome.Render(pdf);

        // Assert: the page renders blank and says why, as before
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
    }
}
