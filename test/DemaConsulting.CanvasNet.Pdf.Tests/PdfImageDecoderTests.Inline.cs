namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>Inline images (<c>BI</c>/<c>ID</c>/<c>EI</c>) as listed by PdfKit, decoded by <see cref="PdfImageDecoder"/>.</summary>
public partial class PdfImageDecoderTests
{
    private const string InlinePrefix = "q 100 0 0 100 0 0 cm ";

    /// <summary>Proves that an inline gray image written with abbreviated keys and names decodes.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_InlineGrayWithAbbreviations_Decodes()
    {
        // Arrange: /W /H /CS /G /BPC /F /AHx are the abbreviated forms of Width, Height, ColorSpace, DeviceGray, ...
        var content = InlinePrefix + "BI /W 2 /H 2 /CS /G /BPC 8 /F /AHx ID\n0055AAFF>\nEI Q";

        // Act
        var result = PdfImageFixture.DecodeInline(content);

        // Assert
        Assert.Equal(2, result.Width);
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 0, 0, 0);
        PdfImageFixture.AssertPixel(png, 1, 0, 85, 85, 85);
        PdfImageFixture.AssertPixel(png, 0, 1, 170, 170, 170);
        PdfImageFixture.AssertPixel(png, 1, 1, 255, 255, 255);
    }

    /// <summary>Proves that an inline RGB image decodes.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_InlineRgb_Decodes()
    {
        // Arrange
        var content = InlinePrefix + "BI /W 2 /H 1 /CS /RGB /BPC 8 /F /AHx ID\nFF0000 0000FF>\nEI Q";

        // Act
        var result = PdfImageFixture.DecodeInline(content);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 255, 0, 0);
        PdfImageFixture.AssertPixel(png, 1, 0, 0, 0, 255);
    }

    /// <summary>Proves that an inline CMYK image decodes and reports the conversion.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_InlineCmyk_DecodesAndReportsConversion()
    {
        // Arrange
        var content = InlinePrefix + "BI /W 1 /H 1 /CS /CMYK /BPC 8 /F /AHx ID\n00000000>\nEI Q";

        // Act
        var result = PdfImageFixture.DecodeInline(content);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 255, 255, 255);
        PdfImageFixture.AssertConversion(result, "cmyk-to-rgb");
    }

    /// <summary>Proves that an inline Indexed color space with abbreviations (<c>/I</c>, <c>/RGB</c>) decodes.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_InlineIndexedWithAbbreviations_Decodes()
    {
        // Arrange
        var content = InlinePrefix + "BI /W 2 /H 1 /CS [/I /RGB 1 <FF0000 00FF00>] /BPC 8 /F /AHx ID\n0100>\nEI Q";

        // Act
        var result = PdfImageFixture.DecodeInline(content);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 0, 255, 0);
        PdfImageFixture.AssertPixel(png, 1, 0, 255, 0, 0);
    }

    /// <summary>Proves that an inline image's named color space resolves through the page's resources.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_InlineNamedColorSpace_ResolvesThroughPageResources()
    {
        // Arrange
        var content = InlinePrefix + "BI /W 2 /H 1 /CS /CS0 /BPC 8 /F /AHx ID\n0001>\nEI Q";
        const string Resources = "<< /ColorSpace << /CS0 [/Indexed /DeviceRGB 1 <102030 405060>] >> >>";

        // Act
        var result = PdfImageFixture.DecodeInline(content, Resources);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 0x10, 0x20, 0x30);
        PdfImageFixture.AssertPixel(png, 1, 0, 0x40, 0x50, 0x60);
    }

    /// <summary>Proves that an inline image in a form XObject resolves its named color space through the form's own resources.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_InlineImageInForm_ResolvesThroughFormResources()
    {
        // Arrange: only the form defines /CS0; the page does not
        var form = PdfImageFixture.Stream(
            "/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Resources << /ColorSpace << /CS0 [/Indexed /DeviceRGB 1 <102030 405060>] >> >>",
            "BI /W 2 /H 1 /CS /CS0 /BPC 8 /F /AHx ID\n0001>\nEI"u8.ToArray());
        var pdf = PdfImageFixture.Pdf("q 100 0 0 100 0 0 cm /Fm0 Do Q", "<< /XObject << /Fm0 5 0 R >> >>", form);

        // Act
        var result = PdfImageFixture.DecodeImage(pdf);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 1, 0, 0x40, 0x50, 0x60);
    }

    /// <summary>Proves that an inline color space that no resource defines is reported, not thrown.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_InlineUndefinedNamedColorSpace_ReportsUnsupportedColorSpace()
    {
        // Arrange
        var content = InlinePrefix + "BI /W 1 /H 1 /CS /Nope /BPC 8 /F /AHx ID\n00>\nEI Q";

        // Act
        var result = PdfImageFixture.DecodeInline(content);

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Unsupported, "unsupported-color-space");
    }

    /// <summary>Proves that an inline image mask (<c>/IM true</c>) with an abbreviated <c>/D</c> decodes as a stencil.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_InlineImageMask_IsBlackOnTransparent()
    {
        // Arrange: samples 1 0 1 0 1 0 1 0, painted where the sample is 0
        var content = InlinePrefix + "BI /W 8 /H 1 /IM true /F /AHx ID\nAA>\nEI Q";

        // Act
        var result = PdfImageFixture.DecodeInline(content);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 0, 0, 0, 0);
        PdfImageFixture.AssertPixel(png, 1, 0, 0, 0, 0, 255);
        PdfImageFixture.AssertConversion(result, "stencil-drawn-black");
    }

    /// <summary>Proves that the inline <c>/D</c> (decode) abbreviation is honored.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_InlineDecodeAbbreviation_InvertsSamples()
    {
        // Arrange
        var content = InlinePrefix + "BI /W 2 /H 1 /CS /G /BPC 8 /D [1 0] /F /AHx ID\n00FF>\nEI Q";

        // Act
        var result = PdfImageFixture.DecodeInline(content);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 255, 255, 255);
        PdfImageFixture.AssertPixel(png, 1, 0, 0, 0, 0);
    }

    /// <summary>Proves that an inline image with a color-key mask has the matching pixels made transparent.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_InlineColorKeyMask_MakesMatchingPixelsTransparent()
    {
        // Arrange: inline images cannot carry an SMask, but a /Mask color key array is allowed
        var content = InlinePrefix + "BI /W 2 /H 1 /CS /RGB /BPC 8 /Mask [250 255 0 5 0 5] /F /AHx ID\nFF0000 00FF00>\nEI Q";

        // Act
        var result = PdfImageFixture.DecodeInline(content);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 255, 0, 0, 0);
        PdfImageFixture.AssertPixel(png, 1, 0, 0, 255, 0, 255);
    }

    /// <summary>Proves that both an XObject image and an inline image of one page can be decoded, by index.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_XObjectAndInlineOnOnePage_DecodeIndependently()
    {
        // Arrange
        var content = "q 50 0 0 50 0 0 cm /Im0 Do Q " + InlinePrefix + "BI /W 1 /H 1 /CS /G /BPC 8 /F /AHx ID\n7F>\nEI Q";
        var pdf = PdfImageFixture.Pdf(content, PdfImageFixture.Im0Resources, PdfImageFixture.GrayImage(1, 1, [9]));

        // Act
        var xobject = PdfImageFixture.DecodeImage(pdf, null, 0);
        var inline = PdfImageFixture.DecodeImage(pdf, null, 1);

        // Assert
        using var first = PdfImageFixture.LoadPng(xobject);
        using var second = PdfImageFixture.LoadPng(inline);
        PdfImageFixture.AssertPixel(first, 0, 0, 9, 9, 9);
        PdfImageFixture.AssertPixel(second, 0, 0, 0x7F, 0x7F, 0x7F);
    }
}
