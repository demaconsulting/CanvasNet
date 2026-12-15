using System.Text;
using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Tests of inline images (<c>BI</c> ... <c>ID</c> ... <c>EI</c>) as the page renderer paints them: an inline image
///     goes through the same pixel pipeline as an image XObject. Each test renders a synthetic one-page PDF over a
///     transparent backdrop and asserts pixels; images are placed one sample per device pixel (a 100 x 100 page,
///     device y = 100 minus page y), so a sample is a pixel. The image data is written as hexadecimal
///     (<c>/AHx</c>) so the content stays text.
/// </summary>
public class PdfDocumentInlineImageTests
{
    private static readonly Rgba32 Red = new(255, 0, 0, 255);

    private static readonly Rgba32 Green = new(0, 255, 0, 255);

    private static readonly Rgba32 Blue = new(0, 0, 255, 255);

    private static readonly Rgba32 Yellow = new(255, 255, 0, 255);

    private static readonly Rgba32 Black = new(0, 0, 0, 255);

    private static readonly Rgba32 White = new(255, 255, 255, 255);

    /// <summary>Writes an inline image with the given dictionary entries, filter and data.</summary>
    private static string Inline(string entries, byte[] data, string filter = "/AHx") =>
        $"BI {entries} /F {filter} ID {Convert.ToHexString(data)}> EI";

    /// <summary>Draws <paramref name="image"/> scaled to <paramref name="width"/> x <paramref name="height"/> with its lower left corner at page (10, 10).</summary>
    private static string Place(int width, int height, string image) => $"q {width} 0 0 {height} 10 10 cm {image} Q";

    /// <summary>Renders the page over a transparent backdrop.</summary>
    private static PdfRenderOutcome Render(byte[] pdf) => PdfRenderOutcome.Render(pdf);

    /// <summary>Renders page content with no resources.</summary>
    private static PdfRenderOutcome RenderContent(string content, string resources = "<< >>", params byte[][] extraObjects) =>
        Render(PdfImageFixture.Pdf(content, resources, extraObjects));

    /// <summary>Asserts a pixel is within <paramref name="tolerance"/> per channel of <paramref name="expected"/>.</summary>
    private static void AssertPixel(Surface surface, int x, int y, Rgba32 expected, int tolerance = 0)
    {
        var actual = surface[x, y];
        Assert.True(
            Math.Abs(actual.R - expected.R) <= tolerance && Math.Abs(actual.G - expected.G) <= tolerance
            && Math.Abs(actual.B - expected.B) <= tolerance && Math.Abs(actual.A - expected.A) <= tolerance,
            $"pixel ({x},{y}) was {actual}; expected {expected} +/- {tolerance}");
    }

    /// <summary>Proves that an inline 8-bit DeviceRGB image (abbreviated keys) paints its samples, one per pixel.</summary>
    [Fact]
    public void PdfDocument_Images_InlineRgb_PaintsTheSamples()
    {
        // Arrange
        var image = Inline("/W 2 /H 2 /CS /RGB /BPC 8", [255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 0]);

        // Act
        using var outcome = RenderContent(Place(2, 2, image));

        // Assert
        Assert.Empty(outcome.Notes);
        AssertPixel(outcome.Surface, 10, 88, Red);
        AssertPixel(outcome.Surface, 11, 88, Green);
        AssertPixel(outcome.Surface, 10, 89, Blue);
        AssertPixel(outcome.Surface, 11, 89, Yellow);
        Assert.Equal(4, outcome.Surface.PaintedPixels());
    }

    /// <summary>Proves that inline gray images of 1, 4 and 8 bits per component paint their samples.</summary>
    [Fact]
    public void PdfDocument_Images_InlineGrayBitDepths_PaintTheSamples()
    {
        // Arrange: 1-bit 0xA0 = 1010 0000 (white, black, white, black, then four black); 4-bit 0x0F; 8-bit 0x40 0xC0
        var oneBit = Place(8, 1, Inline("/W 8 /H 1 /CS /G /BPC 1", [0xA0]));
        var fourBit = $"q 2 0 0 1 10 20 cm {Inline("/W 2 /H 1 /CS /G /BPC 4", [0x0F])} Q";
        var eightBit = $"q 2 0 0 1 10 30 cm {Inline("/W 2 /H 1 /CS /G /BPC 8", [0x40, 0xC0])} Q";

        // Act
        using var outcome = RenderContent($"{oneBit} {fourBit} {eightBit}");

        // Assert
        Assert.Empty(outcome.Notes);
        Rgba32[] expected = [White, Black, White, Black, Black, Black, Black, Black];
        for (var x = 0; x < 8; x++)
        {
            AssertPixel(outcome.Surface, 10 + x, 89, expected[x]);
        }

        AssertPixel(outcome.Surface, 10, 79, Black);
        AssertPixel(outcome.Surface, 11, 79, White);
        AssertPixel(outcome.Surface, 10, 69, new Rgba32(64, 64, 64, 255));
        AssertPixel(outcome.Surface, 11, 69, new Rgba32(192, 192, 192, 255));
    }

    /// <summary>Proves that <c>/D [1 0]</c> inverts an inline gray image.</summary>
    [Fact]
    public void PdfDocument_Images_InlineWithDecode_InvertsTheSamples()
    {
        // Arrange
        var image = Inline("/W 2 /H 1 /CS /G /BPC 8 /D [1 0]", [0x00, 0xFF]);

        // Act
        using var outcome = RenderContent(Place(2, 1, image));

        // Assert
        AssertPixel(outcome.Surface, 10, 89, White);
        AssertPixel(outcome.Surface, 11, 89, Black);
    }

    /// <summary>Proves that an inline Indexed image with a literal palette paints the palette colors.</summary>
    [Fact]
    public void PdfDocument_Images_InlineIndexedWithLiteralPalette_PaintsPaletteColors()
    {
        // Arrange: the palette is written in the image's own color space array
        var image = Inline("/W 2 /H 1 /CS [/I /RGB 1 <FF000000FF00>] /BPC 8", [0x00, 0x01]);

        // Act
        using var outcome = RenderContent(Place(2, 1, image));

        // Assert
        Assert.Empty(outcome.Notes);
        AssertPixel(outcome.Surface, 10, 89, Red);
        AssertPixel(outcome.Surface, 11, 89, Green);
    }

    /// <summary>Proves that the named color space of an inline image resolves against the resources of the Form that draws it, not the page's.</summary>
    [Fact]
    public void PdfDocument_Images_InlineWithColorSpaceNamedInFormResources_UsesTheFormsResources()
    {
        // Arrange: the page also defines /CS0, differently (index 0 green); only the Form's definition (index 0 red) may apply
        var image = Inline("/W 2 /H 1 /CS /CS0 /BPC 8", [0x00, 0x01]);
        var form = PdfImageFixture.Stream(
            "/Type /XObject /Subtype /Form /BBox [0 0 100 100] "
            + "/Resources << /ColorSpace << /CS0 [/Indexed /DeviceRGB 1 <FF00000000FF>] >> >>",
            Encoding.ASCII.GetBytes(Place(2, 1, image)));

        // Act
        using var outcome = RenderContent(
            "/Fm0 Do",
            "<< /XObject << /Fm0 5 0 R >> /ColorSpace << /CS0 [/Indexed /DeviceRGB 1 <00FF0000FF00>] >> >>",
            form);

        // Assert
        Assert.Empty(outcome.Notes);
        AssertPixel(outcome.Surface, 10, 89, Red);
        AssertPixel(outcome.Surface, 11, 89, Blue);
    }

    /// <summary>Proves that a named color space of an inline image defined by the page resources resolves.</summary>
    [Fact]
    public void PdfDocument_Images_InlineWithColorSpaceNamedInPageResources_UsesThePageResources()
    {
        // Arrange
        var image = Inline("/W 2 /H 1 /CS /CS0 /BPC 8", [0x01, 0x00]);

        // Act
        using var outcome = RenderContent(
            Place(2, 1, image), "<< /ColorSpace << /CS0 [/Indexed /DeviceRGB 1 <FF00000000FF>] >> >>");

        // Assert
        AssertPixel(outcome.Surface, 10, 89, Blue);
        AssertPixel(outcome.Surface, 11, 89, Red);
    }

    /// <summary>Proves that an inline DCT (JPEG) image is decoded and painted.</summary>
    [Fact]
    public void PdfDocument_Images_InlineDct_PaintsTheJpeg()
    {
        // Arrange
        var jpeg = PdfImageFixture.SolidJpeg(8, 8, Red);
        var image = Inline("/W 8 /H 8 /CS /RGB /BPC 8", jpeg, "[/AHx /DCT]");

        // Act
        using var outcome = RenderContent(Place(8, 8, image));

        // Assert
        Assert.Empty(outcome.Notes);
        AssertPixel(outcome.Surface, 13, 85, Red, 12);
    }

    /// <summary>Proves that an inline DeviceCMYK image paints exactly the color a fill with the same CMYK operands paints.</summary>
    [Fact]
    public void PdfDocument_Images_InlineCmyk_PaintsTheCmykColor()
    {
        // Arrange
        var image = Inline("/W 1 /H 1 /CS /CMYK /BPC 8", [0x00, 0xFF, 0xFF, 0x00]);

        // Act
        using var inline = RenderContent(Place(1, 1, image));
        using var reference = RenderContent("0 1 1 0 k 10 10 1 1 re f");

        // Assert
        Assert.Empty(inline.Notes);
        Assert.Equal(reference.Surface[10, 89], inline.Surface[10, 89]);
        Assert.Equal(255, inline.Surface[10, 89].A);
        Assert.True(inline.Surface[10, 89].R > 200 && inline.Surface[10, 89].B < 100);
    }

    /// <summary>Proves that the constant opacity <c>/ca</c> applies to an inline image.</summary>
    [Fact]
    public void PdfDocument_Images_InlineWithConstantAlpha_BlendsWithTheBackdrop()
    {
        // Arrange
        var image = Inline("/W 1 /H 1 /CS /RGB /BPC 8", [255, 0, 0]);

        // Act
        using var outcome = RenderContent(
            $"1 g 0 0 100 100 re f /GS0 gs {Place(1, 1, image)}", "<< /ExtGState << /GS0 << /ca 0.5 >> >> >>");

        // Assert
        AssertPixel(outcome.Surface, 10, 89, new Rgba32(255, 128, 128, 255), 1);
        AssertPixel(outcome.Surface, 12, 89, White);
    }

    /// <summary>Proves that the blend mode applies to an inline image (red multiplied with a green backdrop is black).</summary>
    [Fact]
    public void PdfDocument_Images_InlineWithBlendMode_BlendsWithTheBackdrop()
    {
        // Arrange
        var image = Inline("/W 1 /H 1 /CS /RGB /BPC 8", [255, 0, 0]);

        // Act
        using var outcome = RenderContent(
            $"0 1 0 rg 0 0 100 100 re f /GS0 gs {Place(1, 1, image)}", "<< /ExtGState << /GS0 << /BM /Multiply >> >> >>");

        // Assert
        AssertPixel(outcome.Surface, 10, 89, Black, 1);
        AssertPixel(outcome.Surface, 12, 89, Green);
    }

    /// <summary>Proves that a soft mask applies to an inline image (a 50 percent gray luminosity mask halves it).</summary>
    [Fact]
    public void PdfDocument_Images_InlineWithSoftMask_AppliesTheMask()
    {
        // Arrange
        var image = Inline("/W 1 /H 1 /CS /RGB /BPC 8", [255, 0, 0]);
        var mask = PdfImageFixture.Stream(
            "/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Group << /S /Transparency /CS /DeviceGray >>",
            Encoding.ASCII.GetBytes("0.5 g 0 0 100 100 re f"));

        // Act
        using var outcome = RenderContent(
            $"1 g 0 0 100 100 re f /GS0 gs {Place(1, 1, image)}",
            "<< /ExtGState << /GS0 << /SMask << /Type /Mask /S /Luminosity /G 5 0 R >> >> >> >>",
            mask);

        // Assert
        AssertPixel(outcome.Surface, 10, 89, new Rgba32(255, 128, 128, 255), 2);
    }

    /// <summary>Proves that the clip in effect restricts an inline image.</summary>
    [Fact]
    public void PdfDocument_Images_InlineUnderClip_PaintsOnlyInsideTheClip()
    {
        // Arrange: the clip keeps the first column
        var image = Inline("/W 2 /H 1 /CS /RGB /BPC 8", [255, 0, 0, 0, 255, 0]);

        // Act
        using var outcome = RenderContent($"10 0 1 100 re W n {Place(2, 1, image)}");

        // Assert
        AssertPixel(outcome.Surface, 10, 89, Red);
        AssertPixel(outcome.Surface, 11, 89, default);
    }

    /// <summary>Proves that an inline image drawn in a tiling pattern cell paints, using the cell's resources for its named color space.</summary>
    [Fact]
    public void PdfDocument_Images_InlineInsideTilingPatternCell_PaintsTheImage()
    {
        // Arrange: the cell is one tile covering the page and draws a 2 x 1 Indexed inline image at (10, 10)
        var image = Inline("/W 2 /H 1 /CS /CS0 /BPC 8", [0x00, 0x01]);
        var tile = PdfImageFixture.Stream(
            "/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 100 100] /XStep 100 /YStep 100 "
            + "/Resources << /ColorSpace << /CS0 [/Indexed /DeviceRGB 1 <FF00000000FF>] >> >>",
            Encoding.ASCII.GetBytes(Place(2, 1, image)));

        // Act
        using var outcome = RenderContent("/Pattern cs /P0 scn 0 0 100 100 re f", "<< /Pattern << /P0 5 0 R >> >>", tile);

        // Assert
        Assert.Empty(outcome.Notes);
        AssertPixel(outcome.Surface, 10, 89, Red, 3);
        AssertPixel(outcome.Surface, 11, 89, Blue, 3);
    }

    /// <summary>Proves that an inline image drawn by a colored (<c>d0</c>) Type 3 glyph paints, using the glyph's resources for its named color space.</summary>
    [Fact]
    public void PdfDocument_Images_InlineInsideType3Glyph_PaintsTheImage()
    {
        // Arrange: the glyph is 80 glyph units, 8 user units at size 1, drawn from an 8 x 1 Indexed inline image
        var image = Inline("/W 8 /H 1 /CS /CS0 /BPC 8", [0, 1, 0, 1, 0, 1, 0, 1]);
        var glyph = PdfImageFixture.Stream(string.Empty, Encoding.ASCII.GetBytes($"80 0 d0 q 80 0 0 80 0 0 cm {image} Q"));
        var font =
            "<< /Type /Font /Subtype /Type3 /FontBBox [0 0 80 80] /FontMatrix [0.1 0 0 0.1 0 0] /CharProcs << /a 6 0 R >> "
            + "/Encoding << /Type /Encoding /Differences [97 /a] >> /FirstChar 97 /LastChar 97 /Widths [80] "
            + "/Resources << /ColorSpace << /CS0 [/Indexed /DeviceRGB 1 <FF00000000FF>] >> >> >>";

        // Act
        using var outcome = RenderContent(
            "BT /F1 1 Tf 10 10 Td (a) Tj ET", "<< /Font << /F1 5 0 R >> >>", Encoding.ASCII.GetBytes(font), glyph);

        // Assert
        Assert.Empty(outcome.Notes);
        for (var x = 0; x < 8; x++)
        {
            AssertPixel(outcome.Surface, 10 + x, 85, x % 2 == 0 ? Red : Blue, 8);
        }
    }

    /// <summary>Proves that an inline image with too little data is skipped with a note and the rest of the page is still painted.</summary>
    [Fact]
    public void PdfDocument_Images_InlineWithShortData_IsSkippedWithNote()
    {
        // Arrange: 4 x 4 RGB needs 48 bytes and 6 are present
        var image = Inline("/W 4 /H 4 /CS /RGB /BPC 8", [255, 0, 0, 0, 255, 0]);

        // Act
        using var outcome = RenderContent($"{Place(4, 4, image)} 0 0 1 rg 50 50 10 10 re f");

        // Assert
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
        AssertPixel(outcome.Surface, 11, 88, default);
        AssertPixel(outcome.Surface, 55, 45, Blue);
    }

    /// <summary>Proves that an inline image naming a color space that does not exist is skipped with a note.</summary>
    [Fact]
    public void PdfDocument_Images_InlineWithUnknownColorSpaceName_IsSkippedWithNote()
    {
        // Arrange
        var image = Inline("/W 2 /H 1 /CS /Nope /BPC 8", [0, 1]);

        // Act
        using var outcome = RenderContent(Place(2, 1, image));

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.NotNull(outcome.FirstCode);
    }

    /// <summary>Proves that an inline image using <c>JPXDecode</c> (not allowed inline) is skipped with a note.</summary>
    [Fact]
    public void PdfDocument_Images_InlineWithJpxDecode_IsSkippedWithNote()
    {
        // Arrange
        var image = Inline("/W 1 /H 1 /CS /RGB /BPC 8", [0, 0, 0, 0], "[/AHx /JPXDecode]");

        // Act
        using var outcome = RenderContent(Place(1, 1, image));

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
    }
}
