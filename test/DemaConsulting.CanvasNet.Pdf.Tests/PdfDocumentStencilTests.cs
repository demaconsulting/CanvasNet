using System.Text;
using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Tests of stencil masks (<c>/ImageMask true</c>, ISO 32000-1 8.9.6.2) as the page renderer paints them: the
///     samples select where the current fill paint is applied and the backdrop stays elsewhere. Each test renders a
///     synthetic one-page PDF over a transparent backdrop (so an unpainted pixel is exactly
///     <see langword="default"/>) and asserts pixels. The stencil is the 8 x 8 checker <see cref="Checker"/> placed
///     one sample per device pixel by <see cref="Place"/> unless a test says otherwise, so a sample is a pixel.
/// </summary>
public class PdfDocumentStencilTests
{
    /// <summary>An 8 x 8 stencil whose sample (column <c>c</c>, row <c>r</c>) is <c>0</c> (painted) when <c>c + r</c> is odd.</summary>
    private static readonly byte[] Checker = [0xAA, 0x55, 0xAA, 0x55, 0xAA, 0x55, 0xAA, 0x55];

    /// <summary>The same checker as hexadecimal, for an inline image.</summary>
    private const string CheckerHex = "AA55AA55AA55AA55>";

    /// <summary>Draws <c>/Im0</c> with one sample per device pixel: the stencil covers device pixels 10..17 by 82..89.</summary>
    private const string Place = "q 8 0 0 8 10 10 cm /Im0 Do Q";

    /// <summary>The stencil dictionary entries of <see cref="Checker"/>.</summary>
    private const string CheckerEntries = "/Width 8 /Height 8 /ImageMask true /BitsPerComponent 1";

    private static readonly Rgba32 Red = new(255, 0, 0, 255);

    private static readonly Rgba32 White = new(255, 255, 255, 255);

    private static readonly Rgba32 Clear = default;

    /// <summary>Gets whether sample (<paramref name="column"/>, <paramref name="row"/>) of <see cref="Checker"/> paints.</summary>
    private static bool IsPainted(int column, int row) => (column + row) % 2 == 1;

    /// <summary>Gets the device pixel the sample of <see cref="Place"/> lands on.</summary>
    private static (int X, int Y) PixelOf(int column, int row) => (10 + column, 82 + row);

    /// <summary>Builds a PDF that draws stencil object 5 (with <paramref name="entries"/>) as <c>/Im0</c>, plus extra objects from 6.</summary>
    private static byte[] StencilPdf(string content, string entries, byte[] data, string resourceExtras = "", params byte[][] extraObjects) =>
        PdfImageFixture.Pdf(content, $"<< /XObject << /Im0 5 0 R >> {resourceExtras} >>", [PdfImageFixture.Image(entries, data), .. extraObjects]);

    /// <summary>Renders the first page at 100 x 100 over a transparent backdrop.</summary>
    private static PdfRenderOutcome Render(byte[] pdf) => PdfRenderOutcome.Render(pdf);

    /// <summary>
    ///     Asserts a pixel is exactly <paramref name="expected"/>, or within <paramref name="tolerance"/> per channel; a pixel
    ///     that must be transparent is checked by its alpha alone (its color is meaningless).
    /// </summary>
    private static void AssertPixel(Surface surface, int x, int y, Rgba32 expected, int tolerance = 0)
    {
        var actual = surface[x, y];
        var colorMatches = expected.A == 0
            || (Math.Abs(actual.R - expected.R) <= tolerance && Math.Abs(actual.G - expected.G) <= tolerance
                && Math.Abs(actual.B - expected.B) <= tolerance);
        Assert.True(
            colorMatches && Math.Abs(actual.A - expected.A) <= tolerance,
            $"pixel ({x},{y}) was {actual}; expected {expected} +/- {tolerance}");
    }

    /// <summary>Asserts every sample of the checker shows <paramref name="painted"/> or <paramref name="unpainted"/> (swapped when <paramref name="inverted"/>).</summary>
    private static void AssertChecker(Surface surface, Rgba32 painted, Rgba32 unpainted, bool inverted = false, int tolerance = 0)
    {
        for (var row = 0; row < 8; row++)
        {
            for (var column = 0; column < 8; column++)
            {
                var (x, y) = PixelOf(column, row);
                AssertPixel(surface, x, y, IsPainted(column, row) != inverted ? painted : unpainted, tolerance);
            }
        }
    }

    /// <summary>Renders the checker with the fill operators <paramref name="fill"/> and returns the color of its first painted sample.</summary>
    private static Rgba32 PaintedColor(string fill, string resourceExtras = "", params byte[][] extraObjects)
    {
        using var outcome = Render(StencilPdf($"{fill} {Place}", CheckerEntries, Checker, resourceExtras, extraObjects));
        Assert.Empty(outcome.Notes);
        var (x, y) = PixelOf(1, 0);
        return outcome.Surface[x, y];
    }

    /// <summary>Renders a filled 8 x 8 square at the stencil's place with the fill operators <paramref name="fill"/> and returns its color.</summary>
    private static Rgba32 FilledColor(string fill, string resourceExtras = "")
    {
        using var outcome = Render(PdfImageFixture.Pdf($"{fill} 10 10 8 8 re f", $"<< {resourceExtras} >>"));
        return outcome.Surface[11, 82];
    }

    /// <summary>Proves that a stencil with a red fill paints red where the samples are 0 and leaves the white backdrop elsewhere.</summary>
    [Fact]
    public void PdfDocument_Images_StencilMask_PaintsFillColorWhereSamplesAreZero()
    {
        // Arrange
        var pdf = StencilPdf($"1 g 0 0 100 100 re f 1 0 0 rg {Place}", CheckerEntries, Checker);

        // Act
        using var outcome = Render(pdf);

        // Assert
        Assert.Empty(outcome.Notes);
        AssertChecker(outcome.Surface, Red, White);
        AssertPixel(outcome.Surface, 5, 5, White);
        AssertPixel(outcome.Surface, 9, 82, White);
        AssertPixel(outcome.Surface, 18, 82, White);
    }

    /// <summary>Proves that a stencil leaves a transparent backdrop transparent where it does not paint, and is not gray.</summary>
    [Fact]
    public void PdfDocument_Images_StencilMask_UnmarkedSamplesLeaveBackdropUnchanged()
    {
        // Arrange
        var pdf = StencilPdf($"0 0 1 rg {Place}", CheckerEntries, Checker);

        // Act
        using var outcome = Render(pdf);

        // Assert: blue where it paints, the untouched transparent backdrop elsewhere
        AssertChecker(outcome.Surface, new Rgba32(0, 0, 255, 255), Clear);
        Assert.Equal(32, outcome.Surface.PaintedPixels());
    }

    /// <summary>Proves that <c>/Decode [1 0]</c> paints the other samples.</summary>
    [Fact]
    public void PdfDocument_Images_StencilMaskWithInvertedDecode_PaintsTheOtherSamples()
    {
        // Arrange
        var pdf = StencilPdf($"1 0 0 rg {Place}", $"{CheckerEntries} /Decode [1 0]", Checker);

        // Act
        using var outcome = Render(pdf);

        // Assert
        Assert.Empty(outcome.Notes);
        AssertChecker(outcome.Surface, Red, Clear, inverted: true);
    }

    /// <summary>Proves that an explicit identity <c>/Decode [0 1]</c> and an <c>/Interpolate</c> flag change nothing (the flag is not consulted, as for other images).</summary>
    [Fact]
    public void PdfDocument_Images_StencilMaskWithDecodeAndInterpolate_PaintsLikeTheDefault()
    {
        // Arrange
        var pdf = StencilPdf($"1 0 0 rg {Place}", $"{CheckerEntries} /Decode [0 1] /Interpolate true", Checker);

        // Act
        using var outcome = Render(pdf);

        // Assert
        AssertChecker(outcome.Surface, Red, Clear);
    }

    /// <summary>Proves that a DeviceCMYK fill paints the stencil with exactly the color a fill of the same operator paints.</summary>
    [Fact]
    public void PdfDocument_Images_StencilMaskWithCmykFill_PaintsTheCmykColor()
    {
        // Arrange / Act
        var stencil = PaintedColor("0 1 1 0 k");
        var reference = FilledColor("0 1 1 0 k");

        // Assert
        Assert.Equal(reference, stencil);
        Assert.NotEqual(Clear, stencil);
        Assert.True(stencil.R > stencil.G && stencil.R > stencil.B, $"{stencil} is not reddish");
    }

    /// <summary>Proves that a Separation fill paints the stencil with its tint transform's color.</summary>
    [Fact]
    public void PdfDocument_Images_StencilMaskWithSeparationFill_PaintsTheSpotColor()
    {
        // Arrange
        const string Spot =
            "/ColorSpace << /CS0 [/Separation /Spot /DeviceRGB << /FunctionType 2 /Domain [0 1] /C0 [1 1 1] /C1 [0 0 1] /N 1 >>] >>";

        // Act
        using var outcome = Render(StencilPdf($"/CS0 cs 1 scn {Place}", CheckerEntries, Checker, Spot));

        // Assert
        Assert.Empty(outcome.Notes);
        AssertChecker(outcome.Surface, new Rgba32(0, 0, 255, 255), Clear);
        Assert.Equal(FilledColor("/CS0 cs 1 scn", Spot), outcome.Surface[PixelOf(1, 0).X, PixelOf(1, 0).Y]);
    }

    /// <summary>Proves that a colored tiling pattern is applied through the stencil: the cell's own colors show where it paints.</summary>
    [Fact]
    public void PdfDocument_Images_StencilMaskWithTilingPattern_PaintsThePatternThroughTheStencil()
    {
        // Arrange: the tile is red left of x = 14 and blue from there on
        var tile = PdfImageFixture.Stream(
            "/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 100 100] /XStep 100 /YStep 100 /Resources << >>",
            Encoding.ASCII.GetBytes("1 0 0 rg 0 0 14 100 re f 0 0 1 rg 14 0 86 100 re f"));
        var pdf = StencilPdf($"/Pattern cs /P0 scn {Place}", CheckerEntries, Checker, "/Pattern << /P0 6 0 R >>", tile);

        // Act
        using var outcome = Render(pdf);

        // Assert
        Assert.Empty(outcome.Notes);
        for (var row = 0; row < 8; row++)
        {
            for (var column = 0; column < 8; column++)
            {
                var (x, y) = PixelOf(column, row);
                var expected = column < 4 ? Red : new Rgba32(0, 0, 255, 255);
                AssertPixel(outcome.Surface, x, y, IsPainted(column, row) ? expected : Clear, 3);
            }
        }
    }

    /// <summary>Proves that an uncolored tiling pattern takes its tint from the fill color when applied through the stencil.</summary>
    [Fact]
    public void PdfDocument_Images_StencilMaskWithUncoloredTilingPattern_UsesTheTint()
    {
        // Arrange
        var tile = PdfImageFixture.Stream(
            "/Type /Pattern /PatternType 1 /PaintType 2 /TilingType 1 /BBox [0 0 100 100] /XStep 100 /YStep 100 /Resources << >>",
            Encoding.ASCII.GetBytes("0 0 100 100 re f"));
        var pdf = StencilPdf(
            $"/CS0 cs 0 1 0 /P0 scn {Place}", CheckerEntries, Checker, "/ColorSpace << /CS0 [/Pattern /DeviceRGB] >> /Pattern << /P0 6 0 R >>", tile);

        // Act
        using var outcome = Render(pdf);

        // Assert
        Assert.Empty(outcome.Notes);
        AssertChecker(outcome.Surface, new Rgba32(0, 255, 0, 255), Clear, tolerance: 3);
    }

    /// <summary>Proves that a shading pattern (an axial gradient from red to blue across the stencil) is applied through the stencil.</summary>
    [Fact]
    public void PdfDocument_Images_StencilMaskWithShadingPattern_PaintsTheGradientThroughTheStencil()
    {
        // Arrange
        var shadingPattern = Encoding.ASCII.GetBytes(
            "<< /Type /Pattern /PatternType 2 /Shading << /ShadingType 2 /ColorSpace /DeviceRGB /Coords [10 0 18 0] "
            + "/Function << /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 0 1] /N 1 >> /Extend [true true] >> >>");
        var pdf = StencilPdf($"/Pattern cs /P0 scn {Place}", CheckerEntries, Checker, "/Pattern << /P0 6 0 R >>", shadingPattern);

        // Act
        using var outcome = Render(pdf);

        // Assert: the sample in column c sits at t = (c + 0.5) / 8
        Assert.Empty(outcome.Notes);
        for (var row = 0; row < 8; row++)
        {
            for (var column = 0; column < 8; column++)
            {
                var (x, y) = PixelOf(column, row);
                var t = (column + 0.5) / 8;
                var expected = new Rgba32((byte)Math.Round(255 * (1 - t)), 0, (byte)Math.Round(255 * t), 255);
                AssertPixel(outcome.Surface, x, y, IsPainted(column, row) ? expected : Clear, 4);
            }
        }
    }

    /// <summary>Proves that the constant opacity <c>/ca</c> applies to the stencil's paint.</summary>
    [Fact]
    public void PdfDocument_Images_StencilMaskWithConstantAlpha_BlendsWithTheBackdrop()
    {
        // Arrange
        var pdf = StencilPdf(
            $"1 g 0 0 100 100 re f /GS0 gs 1 0 0 rg {Place}", CheckerEntries, Checker, "/ExtGState << /GS0 << /ca 0.5 >> >>");

        // Act
        using var outcome = Render(pdf);

        // Assert
        AssertChecker(outcome.Surface, new Rgba32(255, 128, 128, 255), White, tolerance: 1);
    }

    /// <summary>Proves that the blend mode applies to the stencil's paint (red multiplied with a green backdrop is black).</summary>
    [Fact]
    public void PdfDocument_Images_StencilMaskWithBlendMode_BlendsWithTheBackdrop()
    {
        // Arrange
        var green = new Rgba32(0, 255, 0, 255);
        var pdf = StencilPdf(
            $"0 1 0 rg 0 0 100 100 re f /GS0 gs 1 0 0 rg {Place}", CheckerEntries, Checker, "/ExtGState << /GS0 << /BM /Multiply >> >>");

        // Act
        using var outcome = Render(pdf);

        // Assert
        AssertChecker(outcome.Surface, new Rgba32(0, 0, 0, 255), green, tolerance: 1);
    }

    /// <summary>Proves that a soft mask applies to the stencil's paint (a 50 percent gray luminosity mask halves it).</summary>
    [Fact]
    public void PdfDocument_Images_StencilMaskWithSoftMask_AppliesTheMask()
    {
        // Arrange
        var mask = PdfImageFixture.Stream(
            "/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Group << /S /Transparency /CS /DeviceGray >>",
            Encoding.ASCII.GetBytes("0.5 g 0 0 100 100 re f"));
        var pdf = StencilPdf(
            $"1 g 0 0 100 100 re f /GS0 gs 1 0 0 rg {Place}",
            CheckerEntries,
            Checker,
            "/ExtGState << /GS0 << /SMask << /Type /Mask /S /Luminosity /G 6 0 R >> >> >>",
            mask);

        // Act
        using var outcome = Render(pdf);

        // Assert
        AssertChecker(outcome.Surface, new Rgba32(255, 128, 128, 255), White, tolerance: 2);
    }

    /// <summary>Proves that a stencil drawn inside a soft-mask group shapes the mask: a full-page red fill shows only where the stencil painted.</summary>
    [Fact]
    public void PdfDocument_Images_StencilMaskInsideSoftMaskGroup_ShapesTheMask()
    {
        // Arrange: the mask group draws the stencil in white on its black backdrop
        var mask = PdfImageFixture.Stream(
            "/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Group << /S /Transparency /CS /DeviceGray >> "
            + "/Resources << /XObject << /Im0 5 0 R >> >>",
            Encoding.ASCII.GetBytes($"1 g {Place}"));
        var pdf = StencilPdf(
            "1 g 0 0 100 100 re f /GS0 gs 1 0 0 rg 0 0 100 100 re f",
            CheckerEntries,
            Checker,
            "/ExtGState << /GS0 << /SMask << /Type /Mask /S /Luminosity /G 6 0 R >> >> >>",
            mask);

        // Act
        using var outcome = Render(pdf);

        // Assert
        Assert.Empty(outcome.Notes);
        AssertChecker(outcome.Surface, Red, White, tolerance: 2);
        AssertPixel(outcome.Surface, 50, 50, White);
    }

    /// <summary>Proves that a stencil drawn inside a transparency group is composited with the group's opacity.</summary>
    [Fact]
    public void PdfDocument_Images_StencilMaskInsideTransparencyGroup_UsesTheGroupOpacity()
    {
        // Arrange
        var form = PdfImageFixture.Stream(
            "/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Group << /S /Transparency >> /Resources << /XObject << /Im0 5 0 R >> >>",
            Encoding.ASCII.GetBytes($"1 0 0 rg {Place}"));
        var pdf = StencilPdf(
            "1 g 0 0 100 100 re f /GS0 gs /Fm0 Do",
            CheckerEntries,
            Checker,
            "/ExtGState << /GS0 << /ca 0.5 >> >> /XObject << /Im0 5 0 R /Fm0 6 0 R >>",
            form);

        // Act
        using var outcome = Render(pdf);

        // Assert
        Assert.Empty(outcome.Notes);
        AssertChecker(outcome.Surface, new Rgba32(255, 128, 128, 255), White, tolerance: 2);
    }

    /// <summary>Proves that the stencil follows flips of the CTM: the marked top-left sample lands in the corner the matrix puts it.</summary>
    [Theory]
    [InlineData("80 0 0 80 10 10 cm", 30, 30)]
    [InlineData("80 0 0 -80 10 90 cm", 30, 70)]
    [InlineData("-80 0 0 80 90 10 cm", 70, 30)]
    [InlineData("-80 0 0 -80 90 90 cm", 70, 70)]
    public void PdfDocument_Images_StencilMaskWithFlippedMatrix_PlacesTheMarkedSample(string matrix, int x, int y)
    {
        // Arrange: a 2 x 2 stencil that paints only its top-left sample
        var pdf = StencilPdf($"1 0 0 rg q {matrix} /Im0 Do Q", "/Width 2 /Height 2 /ImageMask true /BitsPerComponent 1", [0x40, 0xC0]);

        // Act
        using var outcome = Render(pdf);

        // Assert: only the quadrant the top-left sample maps to is painted
        Assert.Empty(outcome.Notes);
        foreach (var (qx, qy) in new[] { (30, 30), (70, 30), (30, 70), (70, 70) })
        {
            AssertPixel(outcome.Surface, qx, qy, qx == x && qy == y ? Red : Clear, 12);
        }
    }

    /// <summary>Proves that a stencil under a rotation by 45 degrees paints the rotated square and nothing outside it.</summary>
    [Fact]
    public void PdfDocument_Images_StencilMaskWithRotatedMatrix_PaintsTheRotatedSquare()
    {
        // Arrange: a one-sample stencil that paints, as a diamond centered on (50, 50) with half-diagonal 30
        var pdf = StencilPdf("1 0 0 rg q 30 30 -30 30 50 20 cm /Im0 Do Q", "/Width 1 /Height 1 /ImageMask true /BitsPerComponent 1", [0x00]);

        // Act
        using var outcome = Render(pdf);

        // Assert
        Assert.Empty(outcome.Notes);
        AssertPixel(outcome.Surface, 50, 50, Red);
        AssertPixel(outcome.Surface, 50, 30, Red);
        AssertPixel(outcome.Surface, 68, 50, Red);
        AssertPixel(outcome.Surface, 25, 25, Clear);
        AssertPixel(outcome.Surface, 75, 75, Clear);
        AssertPixel(outcome.Surface, 85, 50, Clear);
    }

    /// <summary>Proves that a stencil under a skewing matrix paints the parallelogram and nothing outside it.</summary>
    [Fact]
    public void PdfDocument_Images_StencilMaskWithSkewedMatrix_PaintsTheParallelogram()
    {
        // Arrange: the unit square maps to the parallelogram (10,10) (50,10) (70,50) (30,50) in page space
        var pdf = StencilPdf("1 0 0 rg q 40 0 20 40 10 10 cm /Im0 Do Q", "/Width 1 /Height 1 /ImageMask true /BitsPerComponent 1", [0x00]);

        // Act
        using var outcome = Render(pdf);

        // Assert (device y is 100 minus page y)
        Assert.Empty(outcome.Notes);
        AssertPixel(outcome.Surface, 40, 70, Red);
        AssertPixel(outcome.Surface, 30, 85, Red);
        AssertPixel(outcome.Surface, 65, 85, Clear);
        AssertPixel(outcome.Surface, 20, 55, Clear);
    }

    /// <summary>Proves that a stencil enlarged many times keeps the marked samples solid at their centers and the unmarked ones empty (the bicubic enlargement of other images lets a few percent of ringing through).</summary>
    [Fact]
    public void PdfDocument_Images_StencilMaskEnlarged_KeepsSampleCenters()
    {
        // Arrange: each sample of the checker covers 10 x 10 device pixels
        var pdf = StencilPdf("1 0 0 rg q 80 0 0 80 10 10 cm /Im0 Do Q", CheckerEntries, Checker);

        // Act
        using var outcome = Render(pdf);

        // Assert
        Assert.Empty(outcome.Notes);
        for (var row = 0; row < 8; row++)
        {
            for (var column = 0; column < 8; column++)
            {
                AssertPixel(outcome.Surface, 14 + (10 * column), 14 + (10 * row), IsPainted(column, row) ? Red : Clear, 24);
            }
        }
    }

    /// <summary>Proves that a stencil is restricted by the current clip.</summary>
    [Fact]
    public void PdfDocument_Images_StencilMaskUnderClip_PaintsOnlyInsideTheClip()
    {
        // Arrange: the clip keeps the left half of the stencil (columns 0 to 3)
        var pdf = StencilPdf($"1 0 0 rg 10 0 4 100 re W n {Place}", CheckerEntries, Checker);

        // Act
        using var outcome = Render(pdf);

        // Assert
        for (var row = 0; row < 8; row++)
        {
            for (var column = 0; column < 8; column++)
            {
                var (x, y) = PixelOf(column, row);
                AssertPixel(outcome.Surface, x, y, IsPainted(column, row) && column < 4 ? Red : Clear);
            }
        }
    }

    /// <summary>Proves that an inline image mask (<c>/IM true</c>) paints the fill color like an XObject stencil.</summary>
    [Fact]
    public void PdfDocument_Images_InlineStencilMask_PaintsFillColorWhereSamplesAreZero()
    {
        // Arrange
        var pdf = PdfImageFixture.Pdf($"1 g 0 0 100 100 re f 1 0 0 rg q 8 0 0 8 10 10 cm BI /IM true /W 8 /H 8 /BPC 1 /F /AHx ID {CheckerHex} EI Q", "<< >>");

        // Act
        using var outcome = Render(pdf);

        // Assert
        Assert.Empty(outcome.Notes);
        AssertChecker(outcome.Surface, Red, White);
    }

    /// <summary>Proves that an inline image mask honors <c>/D [1 0]</c> and the abbreviated <c>/ImageMask</c> spelling.</summary>
    [Fact]
    public void PdfDocument_Images_InlineStencilMaskWithDecode_PaintsTheOtherSamples()
    {
        // Arrange
        var pdf = PdfImageFixture.Pdf($"0 0 1 rg q 8 0 0 8 10 10 cm BI /ImageMask true /Width 8 /Height 8 /D [1 0] /Filter /ASCIIHexDecode ID {CheckerHex} EI Q", "<< >>");

        // Act
        using var outcome = Render(pdf);

        // Assert
        AssertChecker(outcome.Surface, new Rgba32(0, 0, 255, 255), Clear, inverted: true);
    }

    /// <summary>Proves that a Type 3 bitmap glyph (a <c>d1</c> procedure with an inline mask) is painted in the color of the text run.</summary>
    [Fact]
    public void PdfDocument_Images_Type3BitmapGlyph_PaintsInTheTextFillColor()
    {
        // Arrange: one glyph of 80 glyph units (8 user units at size 1) drawn from an 8 x 8 inline mask
        var glyph = PdfImageFixture.Stream(
            string.Empty,
            Encoding.ASCII.GetBytes($"80 0 0 0 80 80 d1 q 80 0 0 80 0 0 cm BI /IM true /W 8 /H 8 /BPC 1 /F /AHx ID {CheckerHex} EI Q"));
        var font =
            "<< /Type /Font /Subtype /Type3 /FontBBox [0 0 80 80] /FontMatrix [0.1 0 0 0.1 0 0] /CharProcs << /a 6 0 R >> "
            + "/Encoding << /Type /Encoding /Differences [97 /a] >> /FirstChar 97 /LastChar 97 /Widths [80] >>";
        var pdf = PdfImageFixture.Pdf(
            "1 g 0 0 100 100 re f 1 0 0 rg BT /F1 1 Tf 10 10 Td (a) Tj ET 0 0 1 rg BT /F1 1 Tf 30 10 Td (a) Tj ET",
            "<< /Font << /F1 5 0 R >> >>",
            Encoding.ASCII.GetBytes(font),
            glyph);

        // Act
        using var outcome = Render(pdf);

        // Assert: the first run is red, the second blue, each only where the glyph's mask paints
        Assert.Empty(outcome.Notes);
        for (var row = 0; row < 8; row++)
        {
            for (var column = 0; column < 8; column++)
            {
                var (x, y) = PixelOf(column, row);
                AssertPixel(outcome.Surface, x, y, IsPainted(column, row) ? Red : White, 8);
                AssertPixel(outcome.Surface, x + 20, y, IsPainted(column, row) ? new Rgba32(0, 0, 255, 255) : White, 8);
            }
        }
    }

    /// <summary>Proves that the filters and predictors that produce 1-bit data all give the same stencil.</summary>
    [Theory]
    [InlineData("flate")]
    [InlineData("flate-png-predictor")]
    [InlineData("lzw")]
    [InlineData("runlength")]
    [InlineData("ascii-hex")]
    public void PdfDocument_Images_StencilMaskWithFilter_PaintsTheSameStencil(string filter)
    {
        // Arrange
        var (entries, data) = filter switch
        {
            "flate" => ("/Filter /FlateDecode", PdfImageFixture.Flate(Checker)),
            "flate-png-predictor" => (
                "/Filter /FlateDecode /DecodeParms << /Predictor 15 /Colors 1 /BitsPerComponent 1 /Columns 8 >>",
                PdfImageFixture.Flate(PngSubRows(Checker))),
            "lzw" => ("/Filter /LZWDecode", LzwLiterals(Checker)),
            "runlength" => ("/Filter /RunLengthDecode", RunLength(Checker)),
            _ => ("/Filter /ASCIIHexDecode", Encoding.ASCII.GetBytes(CheckerHex)),
        };
        var pdf = StencilPdf($"1 0 0 rg {Place}", $"{CheckerEntries} {entries}", data);

        // Act
        using var outcome = Render(pdf);

        // Assert
        Assert.Empty(outcome.Notes);
        AssertChecker(outcome.Surface, Red, Clear);
    }

    /// <summary>Proves that a CCITT-encoded stencil (Group 3 and Group 4) is painted with the fill color.</summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(4)]
    public void PdfDocument_Images_CcittStencilMask_PaintsFillColor(int k)
    {
        // Arrange: black pixels (CCITT sample 0) paint
        var pixels = CcittHarness.Pattern("text", 24, 6);
        var data = CcittTestEncoder.Encode(pixels, new CcittTestEncoder.Options(k, Eol: k > 0));
        var pdf = CcittHarness.Pdf(24, 6, CcittHarness.ImageEntries(24, 6, CcittHarness.Parms(24, 6, k), imageMask: true), data, "1 0 0 rg");

        // Act
        using var outcome = CcittHarness.Render(pdf, pixels);

        // Assert
        Assert.Empty(outcome.Notes);
        for (var y = 0; y < 6; y++)
        {
            for (var x = 0; x < 24; x++)
            {
                Assert.Equal(pixels[x, y] ? Red : Clear, outcome.Surface[x, y]);
            }
        }
    }

    /// <summary>Proves that a stencil with a <c>/BitsPerComponent</c> other than 1 is skipped with a note.</summary>
    [Fact]
    public void PdfDocument_Images_StencilMaskWithWrongBitsPerComponent_IsSkippedWithNote()
    {
        // Arrange
        var pdf = StencilPdf($"1 0 0 rg {Place}", "/Width 8 /Height 8 /ImageMask true /BitsPerComponent 8", new byte[64]);

        // Act
        using var outcome = Render(pdf);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
    }

    /// <summary>Proves that a stencil with a <c>/ColorSpace</c> is skipped with a note.</summary>
    [Fact]
    public void PdfDocument_Images_StencilMaskWithColorSpace_IsSkippedWithNote()
    {
        // Arrange
        var pdf = StencilPdf($"1 0 0 rg {Place}", $"{CheckerEntries} /ColorSpace /DeviceGray", Checker);

        // Act
        using var outcome = Render(pdf);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
    }

    /// <summary>Proves that a stencil with too little data is skipped with a note, and the rest of the page is still painted.</summary>
    [Fact]
    public void PdfDocument_Images_StencilMaskWithShortData_IsSkippedWithNote()
    {
        // Arrange: 8 rows are declared and 4 are present; a rectangle follows
        var pdf = StencilPdf($"1 0 0 rg {Place} 0 0 1 rg 50 50 10 10 re f", CheckerEntries, Checker[..4]);

        // Act
        using var outcome = Render(pdf);

        // Assert
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
        AssertPixel(outcome.Surface, 55, 45, new Rgba32(0, 0, 255, 255));
        var (x, y) = PixelOf(1, 0);
        AssertPixel(outcome.Surface, x, y, Clear);
    }

    /// <summary>Proves that a malformed inline stencil (a color space present) is skipped with a note.</summary>
    [Fact]
    public void PdfDocument_Images_InlineStencilMaskWithColorSpace_IsSkippedWithNote()
    {
        // Arrange
        var pdf = PdfImageFixture.Pdf($"1 0 0 rg q 8 0 0 8 10 10 cm BI /IM true /W 8 /H 8 /BPC 1 /CS /G /F /AHx ID {CheckerHex} EI Q", "<< >>");

        // Act
        using var outcome = Render(pdf);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
    }

    /// <summary>Encodes rows of one byte each as PNG scanlines using the Sub filter (type 1), which a predictor decoder must undo.</summary>
    private static byte[] PngSubRows(byte[] rows) => [.. rows.SelectMany(row => new byte[] { 1, row })];

    /// <summary>Proves that a stencil whose <c>/BitsPerComponent</c>, <c>/Width</c> or <c>/Height</c> is not an integer (1.5 would truncate to 1) is skipped with a note.</summary>
    [Theory]
    [InlineData("/Width 8 /Height 8 /ImageMask true /BitsPerComponent 1.5")]
    [InlineData("/Width 8.5 /Height 8 /ImageMask true /BitsPerComponent 1")]
    [InlineData("/Width 8 /Height 8.5 /ImageMask true /BitsPerComponent 1")]
    [InlineData("/Width 8 /Height 8 /ImageMask true /BitsPerComponent (1)")]
    public void PdfDocument_Images_StencilMaskWithNonIntegerEntry_IsSkippedWithNote(string entries)
    {
        // Arrange
        var pdf = StencilPdf($"1 0 0 rg {Place}", entries, Checker);

        // Act
        using var outcome = Render(pdf);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
    }

    /// <summary>Proves that a CCITT stencil whose <c>/Columns</c> differs from its <c>/Width</c>, or whose <c>/Rows</c> exceeds its <c>/Height</c>, is skipped with a note before it is decoded.</summary>
    [Theory]
    [InlineData(16, 2)]
    [InlineData(8, 10)]
    public void PdfDocument_Images_CcittStencilMaskWithInconsistentSize_IsSkippedWithNote(int columns, int rows)
    {
        // Arrange: a 8 x 2 stencil whose decode parameters ask for more pixels than it declares (the data is never read)
        var pdf = CcittHarness.Pdf(8, 2, CcittHarness.ImageEntries(8, 2, CcittHarness.Parms(columns, rows, -1), imageMask: true), [0x26, 0xA0], "1 0 0 rg");

        // Act
        using var outcome = PdfRenderOutcome.Render(pdf, 8, 2);

        // Assert: skipped before decoding, for the size, not for the (meaningless) data
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
        Assert.Contains("/Columns must equal its /Width", outcome.Notes[0].Message);
    }

    /// <summary>Proves that a CCITT stencil whose size is consistent is still painted.</summary>
    [Fact]
    public void PdfDocument_Images_CcittStencilMaskWithConsistentSize_IsPainted()
    {
        // Arrange: Group 4 data of two white rows of 8 pixels: V0 V0 (two vertical codes), then padding
        var pdf = CcittHarness.Pdf(8, 2, CcittHarness.ImageEntries(8, 2, CcittHarness.Parms(8, 2, -1), imageMask: true), [0xC0, 0x00], "1 0 0 rg");

        // Act
        using var outcome = PdfRenderOutcome.Render(pdf, 8, 2);

        // Assert: no note, and nothing painted (a white row is not marked)
        Assert.Empty(outcome.Notes);
        Assert.True(outcome.IsBlank);
    }

    /// <summary>Encodes data as RunLength literal runs (a run of up to 128 bytes, then the end-of-data marker).</summary>
    private static byte[] RunLength(byte[] data) => [(byte)(data.Length - 1), .. data, 128];

    /// <summary>
    ///     Encodes data as LZW with a clear code, one 9-bit literal code per byte and an end-of-data code. With fewer than
    ///     250 bytes the code table never reaches the size at which the code width grows.
    /// </summary>
    private static byte[] LzwLiterals(byte[] data)
    {
        var output = new List<byte>();
        var accumulator = 0;
        var bits = 0;
        foreach (var code in new[] { 256 }.Concat(data.Select(b => (int)b)).Append(257))
        {
            accumulator = (accumulator << 9) | code;
            bits += 9;
            while (bits >= 8)
            {
                output.Add((byte)(accumulator >> (bits - 8)));
                bits -= 8;
                accumulator &= (1 << bits) - 1;
            }
        }

        if (bits > 0)
        {
            output.Add((byte)(accumulator << (8 - bits)));
        }

        return [.. output];
    }
}
