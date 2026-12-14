using System.Text;
using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>Color spaces of <see cref="PdfImageDecoder"/>.</summary>
public partial class PdfImageDecoderTests
{
    /// <summary>Decodes a width x 1 image of the color space, with an optional extra object 6, and returns the PNG pixels.</summary>
    private static (PdfImageDecodeResult Result, Surface Png) DecodeColors(
        string colorSpace, byte[] samples, int width, string extraEntries = "", byte[]? extraObjects = null)
    {
        var image = PdfImageFixture.Image(
            $"/Width {width} /Height 1 /ColorSpace {colorSpace} /BitsPerComponent 8 {extraEntries}", samples);
        var result = PdfImageFixture.DecodeXObject(image, null, extraObjects is null ? [] : [extraObjects]);
        return (result, PdfImageFixture.LoadPng(result));
    }

    /// <summary>Proves that DeviceRGB samples are copied.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_DeviceRgb_CopiesSamples()
    {
        // Arrange / Act
        var (result, png) = DecodeColors("/DeviceRGB", [255, 0, 0, 10, 20, 30], 2);

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 0, 0, 255, 0, 0);
            PdfImageFixture.AssertPixel(png, 1, 0, 10, 20, 30);
            Assert.Empty(result.Conversions);
        }
    }

    /// <summary>Proves that DeviceCMYK samples convert to RGB and the conversion is reported.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_DeviceCmyk_ConvertsToRgbAndReportsIt()
    {
        // Arrange / Act: white, cyan, black key, magenta
        var (result, png) = DecodeColors("/DeviceCMYK", [0, 0, 0, 0, 255, 0, 0, 0, 0, 0, 0, 255, 0, 255, 0, 0], 4);

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 0, 0, 255, 255, 255);
            PdfImageFixture.AssertPixel(png, 1, 0, 0, 255, 255);
            PdfImageFixture.AssertPixel(png, 2, 0, 0, 0, 0);
            PdfImageFixture.AssertPixel(png, 3, 0, 255, 0, 255);
            PdfImageFixture.AssertConversion(result, "cmyk-to-rgb");
        }
    }

    /// <summary>Proves that CalGray white decodes to (near) white and the conversion is reported.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CalGray_ConvertsAndReportsIt()
    {
        // Arrange / Act
        var (result, png) = DecodeColors(
            "[/CalGray << /WhitePoint [0.9505 1 1.089] /Gamma 1 >>]", [0, 255], 2);

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 0, 0, 0, 0, 0, tolerance: 1);
            PdfImageFixture.AssertPixel(png, 1, 0, 255, 255, 255, tolerance: 3);
            PdfImageFixture.AssertConversion(result, "cie-to-srgb");
        }
    }

    /// <summary>Proves that CalRGB white and black decode to (near) white and black.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CalRgb_ConvertsAndReportsIt()
    {
        // Arrange / Act
        var (result, png) = DecodeColors(
            "[/CalRGB << /WhitePoint [0.9505 1 1.089] /Gamma [1 1 1] /Matrix [0.4124 0.2126 0.0193 0.3576 0.7152 0.1192 0.1805 0.0722 0.9505] >>]",
            [0, 0, 0, 255, 255, 255],
            2);

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 0, 0, 0, 0, 0, tolerance: 1);
            PdfImageFixture.AssertPixel(png, 1, 0, 255, 255, 255, tolerance: 4);
            PdfImageFixture.AssertConversion(result, "cie-to-srgb");
        }
    }

    /// <summary>Proves that Lab black and a neutral white decode to black and (near) white.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_Lab_ConvertsAndReportsIt()
    {
        // Arrange / Act: L = 0, and L = 100 with a and b at the middle of the range (about 0)
        var (result, png) = DecodeColors(
            "[/Lab << /WhitePoint [0.9642 1 0.8249] /Range [-128 127 -128 127] >>]", [0, 128, 128, 255, 128, 128], 2);

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 0, 0, 0, 0, 0, tolerance: 3);
            PdfImageFixture.AssertPixel(png, 1, 0, 255, 255, 255, tolerance: 6);
            PdfImageFixture.AssertConversion(result, "cie-to-srgb");
        }
    }

    /// <summary>Proves that ICCBased with N = 3 and an RGB alternate uses the alternate and reports the approximation.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_IccBasedRgb_UsesAlternateAndReportsIt()
    {
        // Arrange: object 6 is the (here empty) profile stream
        var profile = PdfImageFixture.Stream("/N 3 /Alternate /DeviceRGB", [0, 0, 0, 0]);

        // Act
        var (result, png) = DecodeColors("[/ICCBased 6 0 R]", [10, 20, 30], 1, extraObjects: profile);

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 0, 0, 10, 20, 30);
            PdfImageFixture.AssertConversion(result, "icc-profile-not-applied");
        }
    }

    /// <summary>Proves that ICCBased with N = 1 decodes as gray.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_IccBasedGray_DecodesAsGray()
    {
        // Arrange
        var profile = PdfImageFixture.Stream("/N 1", [0, 0, 0, 0]);

        // Act
        var (_, png) = DecodeColors("[/ICCBased 6 0 R]", [77], 1, extraObjects: profile);

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 0, 0, 77, 77, 77);
        }
    }

    /// <summary>Proves that ICCBased with N = 4 decodes as CMYK and reports both conversions.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_IccBasedCmyk_DecodesAsCmykAndReportsIt()
    {
        // Arrange
        var profile = PdfImageFixture.Stream("/N 4", [0, 0, 0, 0]);

        // Act
        var (result, png) = DecodeColors("[/ICCBased 6 0 R]", [255, 0, 0, 0], 1, extraObjects: profile);

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 0, 0, 0, 255, 255);
            PdfImageFixture.AssertConversion(result, "icc-profile-not-applied");
            PdfImageFixture.AssertConversion(result, "cmyk-to-rgb");
        }
    }

    /// <summary>Proves that an Indexed color space with the palette as a string looks up its entries.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_IndexedPaletteString_LooksUpEntries()
    {
        // Arrange / Act
        var (_, png) = DecodeColors("[/Indexed /DeviceRGB 3 <FF000000FF000000FF102030>]", [3, 0, 2, 1], 4);

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 0, 0, 16, 32, 48);
            PdfImageFixture.AssertPixel(png, 1, 0, 255, 0, 0);
            PdfImageFixture.AssertPixel(png, 2, 0, 0, 0, 255);
            PdfImageFixture.AssertPixel(png, 3, 0, 0, 255, 0);
        }
    }

    /// <summary>Proves that an Indexed color space with the palette as a stream looks up its entries.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_IndexedPaletteStream_LooksUpEntries()
    {
        // Arrange
        var palette = PdfImageFixture.Stream(string.Empty, [255, 0, 0, 0, 0, 255]);

        // Act
        var (_, png) = DecodeColors("[/Indexed /DeviceRGB 1 6 0 R]", [1, 0], 2, extraObjects: palette);

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 0, 0, 0, 0, 255);
            PdfImageFixture.AssertPixel(png, 1, 0, 255, 0, 0);
        }
    }

    /// <summary>Proves that an Indexed color space over CMYK converts the palette through CMYK and reports it.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_IndexedOverCmyk_ConvertsPalette()
    {
        // Arrange / Act: palette entry 0 is white (0 0 0 0), entry 1 is cyan (255 0 0 0)
        var (result, png) = DecodeColors("[/Indexed /DeviceCMYK 1 <00000000FF000000>]", [0, 1], 2);

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 0, 0, 255, 255, 255);
            PdfImageFixture.AssertPixel(png, 1, 0, 0, 255, 255);
            PdfImageFixture.AssertConversion(result, "cmyk-to-rgb");
        }
    }

    /// <summary>Proves that a 2-bit Indexed image uses the raw sample as the palette index.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_IndexedTwoBit_UsesRawIndices()
    {
        // Arrange: indices 3 2 1 0
        var image = PdfImageFixture.Image(
            "/Width 4 /Height 1 /ColorSpace [/Indexed /DeviceGray 3 <00 40 80 C0>] /BitsPerComponent 2", [0b11100100]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        byte[] expected = [0xC0, 0x80, 0x40, 0x00];
        for (var x = 0; x < 4; x++)
        {
            PdfImageFixture.AssertPixel(png, x, 0, expected[x], expected[x], expected[x]);
        }
    }

    /// <summary>Proves that a Separation color space with a type 2 (exponential) tint function converts.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_SeparationType2_AppliesTintTransform()
    {
        // Arrange / Act: tint 0 = white, tint 255 = blue
        var (result, png) = DecodeColors(
            "[/Separation /Spot /DeviceRGB << /FunctionType 2 /Domain [0 1] /C0 [1 1 1] /C1 [0 0 1] /N 1 >>]", [0, 255], 2);

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 0, 0, 255, 255, 255);
            PdfImageFixture.AssertPixel(png, 1, 0, 0, 0, 255);
            PdfImageFixture.AssertConversion(result, "tint-transform-to-rgb");
        }
    }

    /// <summary>Proves that a Separation color space with a type 0 (sampled) tint function converts.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_SeparationType0_AppliesTintTransform()
    {
        // Arrange: object 6 is a 2-sample function from tint to RGB: 0 -> white, 1 -> green
        var function = PdfImageFixture.Stream(
            "/FunctionType 0 /Domain [0 1] /Range [0 1 0 1 0 1] /Size [2] /BitsPerSample 8",
            [255, 255, 255, 0, 255, 0]);

        // Act
        var (_, png) = DecodeColors("[/Separation /Spot /DeviceRGB 6 0 R]", [0, 255], 2, extraObjects: function);

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 0, 0, 255, 255, 255);
            PdfImageFixture.AssertPixel(png, 1, 0, 0, 255, 0);
        }
    }

    /// <summary>Proves that a Separation color space with a type 3 (stitching) tint function converts.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_SeparationType3_AppliesTintTransform()
    {
        // Arrange: tint 0..0.5 goes white to red, 0.5..1 goes red to black
        const string Function =
            "<< /FunctionType 3 /Domain [0 1] /Bounds [0.5] /Encode [0 1 0 1] /Functions ["
            + "<< /FunctionType 2 /Domain [0 1] /C0 [1 1 1] /C1 [1 0 0] /N 1 >> "
            + "<< /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 0 0] /N 1 >>] >>";

        // Act: tints 0, 1
        var (_, png) = DecodeColors($"[/Separation /Spot /DeviceRGB {Function}]", [0, 255], 2);

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 0, 0, 255, 255, 255);
            PdfImageFixture.AssertPixel(png, 1, 0, 0, 0, 0);
        }
    }

    /// <summary>Proves that a Separation color space with a type 4 (PostScript) tint function converts.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_SeparationType4_AppliesTintTransform()
    {
        // Arrange: the PostScript function maps tint t to the gray (1 - t) in RGB
        var function = PdfImageFixture.Stream(
            "/FunctionType 4 /Domain [0 1] /Range [0 1 0 1 0 1]", Encoding.ASCII.GetBytes("{ 1 exch sub dup dup }"));

        // Act
        var (_, png) = DecodeColors("[/Separation /Spot /DeviceRGB 6 0 R]", [0, 255], 2, extraObjects: function);

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 0, 0, 255, 255, 255);
            PdfImageFixture.AssertPixel(png, 1, 0, 0, 0, 0);
        }
    }

    /// <summary>Proves that a DeviceN color space with two colorants converts through its tint function.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_DeviceNType4_AppliesTintTransform()
    {
        // Arrange: the function maps (a, b) to the RGB color (a, b, 0)
        var function = PdfImageFixture.Stream(
            "/FunctionType 4 /Domain [0 1 0 1] /Range [0 1 0 1 0 1]", Encoding.ASCII.GetBytes("{ 0 }"));

        // Act
        var (result, png) = DecodeColors("[/DeviceN [/A /B] /DeviceRGB 6 0 R]", [255, 0, 0, 255, 128, 64], 3, extraObjects: function);

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 0, 0, 255, 0, 0);
            PdfImageFixture.AssertPixel(png, 1, 0, 0, 255, 0);
            PdfImageFixture.AssertPixel(png, 2, 0, 128, 64, 0);
            PdfImageFixture.AssertConversion(result, "tint-transform-to-rgb");
        }
    }

    /// <summary>Proves that a named color space of an XObject image resolves through the page resources.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_NamedColorSpaceInPageResources_Resolves()
    {
        // Arrange: /Cs0 is defined by the page's /ColorSpace resources
        var image = PdfImageFixture.Image("/Width 1 /Height 1 /ColorSpace /Cs0 /BitsPerComponent 8", [1]);
        var pdf = PdfImageFixture.Pdf(
            PdfImageFixture.DrawIm0,
            "<< /XObject << /Im0 5 0 R >> /ColorSpace << /Cs0 [/Indexed /DeviceRGB 1 <000000 FF8000>] >> >>",
            image);

        // Act
        var result = PdfImageFixture.DecodeImage(pdf);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 255, 128, 0);
    }

    /// <summary>Proves that a <c>/Decode</c> array inverts a gray image.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_DecodeArrayOnGray_InvertsSamples()
    {
        // Arrange / Act
        var (_, png) = DecodeColors("/DeviceGray", [0, 100, 255], 3, "/Decode [1 0]");

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 0, 0, 255, 255, 255);
            PdfImageFixture.AssertPixel(png, 1, 0, 155, 155, 155);
            PdfImageFixture.AssertPixel(png, 2, 0, 0, 0, 0);
        }
    }

    /// <summary>Proves that a <c>/Decode</c> array maps RGB components individually.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_DecodeArrayOnRgb_MapsEachComponent()
    {
        // Arrange / Act: red is inverted, green and blue are not
        var (_, png) = DecodeColors("/DeviceRGB", [255, 10, 20], 1, "/Decode [1 0 0 1 0 1]");

        // Assert
        using (png)
        {
            PdfImageFixture.AssertPixel(png, 0, 0, 0, 10, 20);
        }
    }

    /// <summary>Proves that a <c>/Decode</c> array on a 1-bit Indexed image remaps the palette indices.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_DecodeArrayOnIndexed_RemapsIndices()
    {
        // Arrange / Act: indices 0 and 1 are swapped by [1 0]
        var image = PdfImageFixture.Image(
            "/Width 2 /Height 1 /ColorSpace [/Indexed /DeviceGray 1 <00 FF>] /BitsPerComponent 1 /Decode [1 0]", [0b01000000]);
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 255, 255, 255);
        PdfImageFixture.AssertPixel(png, 1, 0, 0, 0, 0);
    }

    /// <summary>Proves that an explicit <c>/Decode</c> on a Lab image is reported as unsupported rather than decoded wrongly.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_DecodeArrayOnLab_ReportsUnsupported()
    {
        // Arrange / Act
        var result = PdfImageFixture.DecodeXObject(PdfImageFixture.Image(
            "/Width 1 /Height 1 /ColorSpace [/Lab << /WhitePoint [0.9642 1 0.8249] >>] /BitsPerComponent 8 /Decode [0 100 -128 127 -128 127]",
            [1, 2, 3]));

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Unsupported, "unsupported-feature");
    }
}
