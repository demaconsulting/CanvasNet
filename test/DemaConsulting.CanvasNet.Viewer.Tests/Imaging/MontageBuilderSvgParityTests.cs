using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Svg;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Viewer.Tests.Imaging;

/// <summary>
///     The parity harness of the SVG sheet: the same inputs are composed into a sheet of pixels and into an SVG sheet, the SVG
///     sheet is drawn with the SVG renderer (with the bundled fonts only), and the two pictures are compared pixel by pixel,
///     cell by cell and label by label.
/// </summary>
/// <remarks>
///     <para>
///         <b>Tolerances.</b> The no-pixel-above-<see cref="BoundChannel"/> rule and the rounding allowance are those of the
///         vector composition of the flattener (<see cref="SvgFlattenerVectorParityTests"/>), which are those every producer's
///         own SVG export is held to: no pixel of a cell of a diagram, a chart, or a drawing differs by more than
///         <see cref="BoundChannel"/> levels, and at most <see cref="MaxDifferingFraction"/> of its pixels by more than
///         <see cref="DifferingChannel"/> levels (the edges of one outline differ by the rounding of the two renderers). The
///         glyphs of an equation are placed by the text layout of the SVG renderer, which differs from the painter's (a
///         producer matter), so an equation is only bound by <see cref="EquationMaxDifferingFraction"/> of its pixels at the
///         larger difference. A PNG cell is the pixels of the sheet of pixels drawn 1:1, so it may differ from them by no
///         pixel at all above 2 levels. A label is text laid out by the SVG renderer against text drawn by the sheet; at most
///         <see cref="LabelMaxDifferingFraction"/> of the pixels of its strip may differ by more than
///         <see cref="DifferingChannel"/> levels.
///     </para>
///     <para>
///         <b>Measured evidence for the constants</b> (every case of <see cref="Cases"/>: 15 inputs in 3 cell shapes, 45
///         cases, each with ink in both pictures: a case that draws nothing fails). The SVG sheet against the sheet of pixels:
///         no pixel of any cell of a diagram, a chart, or a drawing (42 cases) differs by more than
///         <see cref="BoundChannel"/> levels; at most 100 pixels (0.31% of the 180 by 180 cell, a PlantUML activity diagram)
///         differ by more than <see cref="DifferingChannel"/> levels, and the Vega-Lite chart and the SVG drawing not at all;
///         the glyphs of the equation differ by more than <see cref="BoundChannel"/> levels in 121 to 349 pixels (at most 1.16%
///         of the 200 by 150 cell); the PNG cell differs by no pixel; and no pixel of any label differs at all (the same
///         font, size, position, and color). The limits are about twice the worst measured value, so a change that doubles
///         the difference is caught and rounding noise is not. A one pixel shift is caught as well (see
///         <see cref="MontageBuilder_SvgParityHarness_DetectsACellShiftedByOnePixel"/>).
///     </para>
/// </remarks>
public class MontageBuilderSvgParityTests
{
    /// <summary>The channel difference above which a pixel counts as differing.</summary>
    internal const int DifferingChannel = 16;

    /// <summary>The channel difference that no pixel of a cell may exceed (except for an equation): a misplaced shape changes its edges by more.</summary>
    internal const int BoundChannel = 64;

    /// <summary>The largest fraction of the pixels of a cell that may differ by more than <see cref="DifferingChannel"/> (not for an equation).</summary>
    internal const double MaxDifferingFraction = 0.006;

    /// <summary>The largest fraction of the pixels of the cell of an equation that may differ by more than <see cref="BoundChannel"/>.</summary>
    internal const double EquationMaxDifferingFraction = 0.025;

    /// <summary>The largest fraction of the pixels of a label strip that may differ by more than <see cref="DifferingChannel"/>.</summary>
    internal const double LabelMaxDifferingFraction = 0.01;

    /// <summary>The smallest fraction of the pixels of a cell that must differ from the background in both pictures, for the case to count as drawing something.</summary>
    internal const double MinInkFraction = 0.005;

    /// <summary>The background of the sheet: not white, so that the margins of a contained picture and the color of the labels are compared too.</summary>
    private static readonly Rgba32 Background = new(0xEE, 0xEE, 0xDD, 255);

    /// <summary>
    ///     Gets the cases of the parity theory: every kind of input that has an SVG producer, with each fixture of the kinds
    ///     the flattener's parity harness uses, and the kinds that are PNG cells, in cells of three shapes.
    /// </summary>
    /// <returns>The fixture, and the width and height of the cell.</returns>
    public static TheoryData<string, int, int> Cases()
    {
        string[] fixtures =
        [
            "mermaid/flow.mmd",
            "mermaid/class.mmd",
            "mermaid/sequence.mmd",
            "mermaid/shipping.mermaid",
            "plantuml/sequence.puml",
            "plantuml/class.pu",
            "plantuml/activity.plantuml",
            "plantuml/component.puml",
            "plantuml/deployment.puml",
            "plantuml/state.puml",
            "plantuml/usecase.puml",
            "mathml/quadratic.mml",
            "baskets.vl.json",
            "shapes.svg",
            "gradient.png"
        ];
        (int Width, int Height)[] cells = [(200, 150), (120, 200), (180, 180)];
        var data = new TheoryData<string, int, int>();
        foreach (var fixture in fixtures)
        {
            foreach (var (width, height) in cells)
            {
                data.Add(fixture, width, height);
            }
        }

        return data;
    }

    /// <summary>
    ///     Draws an SVG text with the bundled fonts only, so the comparison does not depend on the fonts of the machine.
    /// </summary>
    /// <param name="svg">The SVG text.</param>
    /// <param name="width">The width of the picture.</param>
    /// <param name="height">The height of the picture.</param>
    /// <returns>The picture.</returns>
    private static Surface Draw(string svg, int width, int height)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg));
        return SvgCodec.Load(stream, width, height, null, new SvgLoadOptions { UseSystemFonts = false });
    }

    /// <summary>
    ///     Composites a pixel over the background of the sheet.
    /// </summary>
    /// <param name="pixel">The pixel.</param>
    /// <returns>The opaque color.</returns>
    private static (int R, int G, int B) OverBackground(Rgba32 pixel)
    {
        int Mix(int channel, int back) => ((channel * pixel.A) + (back * (255 - pixel.A)) + 127) / 255;
        return (Mix(pixel.R, Background.R), Mix(pixel.G, Background.G), Mix(pixel.B, Background.B));
    }

    /// <summary>
    ///     Counts the pixels of a rectangle of two pictures that differ by more than a tolerance.
    /// </summary>
    /// <param name="a">The first picture.</param>
    /// <param name="b">The second picture.</param>
    /// <param name="x">The left of the rectangle.</param>
    /// <param name="y">The top of the rectangle.</param>
    /// <param name="width">The width of the rectangle.</param>
    /// <param name="height">The height of the rectangle.</param>
    /// <param name="tolerance">The largest channel difference that counts as the same.</param>
    /// <returns>The number of pixels that differ.</returns>
    private static int CountDifferences(Surface a, Surface b, int x, int y, int width, int height, int tolerance)
    {
        var count = 0;
        for (var py = y; py < y + height; py++)
        {
            for (var px = x; px < x + width; px++)
            {
                var p = OverBackground(a[px, py]);
                var q = OverBackground(b[px, py]);
                if (Math.Abs(p.R - q.R) > tolerance || Math.Abs(p.G - q.G) > tolerance || Math.Abs(p.B - q.B) > tolerance)
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>
    ///     Counts the pixels of a rectangle of a picture that are not the background of the sheet: the ink.
    /// </summary>
    /// <param name="surface">The picture.</param>
    /// <param name="x">The left of the rectangle.</param>
    /// <param name="y">The top of the rectangle.</param>
    /// <param name="width">The width of the rectangle.</param>
    /// <param name="height">The height of the rectangle.</param>
    /// <returns>The number of pixels that differ from the background.</returns>
    private static int CountInk(Surface surface, int x, int y, int width, int height)
    {
        var count = 0;
        for (var py = y; py < y + height; py++)
        {
            for (var px = x; px < x + width; px++)
            {
                if (OverBackground(surface[px, py]) != (Background.R, Background.G, Background.B))
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>
    ///     Composes the sheet of one input both ways and returns the two pictures and the layout.
    /// </summary>
    /// <param name="directory">The directory of the files.</param>
    /// <param name="fixture">The fixture.</param>
    /// <param name="cellWidth">The width of the cell.</param>
    /// <param name="cellHeight">The height of the cell.</param>
    /// <param name="fit">How the picture is fitted.</param>
    /// <param name="vector">The mode of the cell in the SVG sheet.</param>
    /// <param name="drawn">The SVG sheet drawn by the SVG renderer.</param>
    /// <returns>The sheet of pixels, and the layout of the sheets.</returns>
    private static (Surface Raster, SheetLayout Layout) Compose(
        TempDirectory directory, string fixture, int cellWidth, int cellHeight, FitMode fit, out string vector, out Surface drawn)
    {
        var path = directory.Combine(Path.GetFileName(fixture));
        if (fixture == "gradient.png")
        {
            using var gradient = FixtureFactory.CreateGradient(120, 80);
            PngCodec.Save(gradient, path);
        }
        else
        {
            File.Copy(FixtureFactory.FixturePath(fixture), path);
        }

        var parts = FixtureFactory.FixturePath("plantuml/parts");
        if (fixture.StartsWith("plantuml", StringComparison.Ordinal) && Directory.Exists(parts))
        {
            // Some diagrams include a part that lies beside them
            Directory.CreateDirectory(directory.Combine("parts"));
            foreach (var part in Directory.GetFiles(parts))
            {
                File.Copy(part, directory.Combine("parts", Path.GetFileName(part)));
            }
        }

        var info = SourceLoader.Probe(path);
        var sheet = new SheetOptions { Columns = 1, CellWidth = cellWidth, CellHeight = cellHeight, Spacing = 6, Padding = 7, Labels = true, Background = Background, Fit = fit };
        var raster = MontageBuilder.Execute([info], new MontageRequest(directory.Combine("sheet.png")) { Sheet = sheet });
        var svg = MontageBuilder.Execute([info], new MontageRequest(directory.Combine("sheet.svg")) { Sheet = sheet });
        vector = svg.Cells[0].Mode;
        drawn = Draw(File.ReadAllText(directory.Combine("sheet.svg")), raster.Layout.Width, raster.Layout.Height);
        return (PngCodec.Load(directory.Combine("sheet.png")), raster.Layout);
    }

    /// <summary>
    ///     Test that the SVG sheet drawn by the SVG renderer looks like the sheet of pixels, cell by cell and label by label,
    ///     within the tolerances of the producers.
    /// </summary>
    /// <param name="fixture">The fixture, below the fixtures folder (<c>gradient.png</c> is made).</param>
    /// <param name="cellWidth">The width of the cell.</param>
    /// <param name="cellHeight">The height of the cell.</param>
    [Theory]
    [MemberData(nameof(Cases))]
    public void MontageBuilder_Execute_SvgSheet_DrawnBySvgRenderer_MatchesTheSheetOfPixels(string fixture, int cellWidth, int cellHeight)
    {
        // Arrange / Act: the sheet both ways, the SVG one drawn with the bundled fonts only
        using var directory = new TempDirectory();
        var (raster, layout) = Compose(directory, fixture, cellWidth, cellHeight, FitMode.Contain, out var mode, out var drawn);
        using var rasterPicture = raster;
        using var drawnPicture = drawn;
        var (x, y) = layout.CellOrigin(0);
        var isEquation = fixture.StartsWith("mathml", StringComparison.Ordinal);
        var area = cellWidth * cellHeight;
        var strip = cellWidth * layout.LabelHeight;

        // Assert: the kinds that have a producer are vector, the others PNG
        Assert.Equal(fixture == "gradient.png" ? SvgFlattener.RasterMode : SvgFlattener.VectorMode, mode);

        // The cell draws something in both pictures
        Assert.True(CountInk(rasterPicture, x, y, cellWidth, cellHeight) > MinInkFraction * area, $"{fixture}: the sheet of pixels draws no ink");
        Assert.True(CountInk(drawnPicture, x, y, cellWidth, cellHeight) > MinInkFraction * area, $"{fixture}: the SVG sheet draws no ink");

        // The cell agrees to the rounding of the two renderers (an equation: to the placement of its glyphs)
        var beyondBound = CountDifferences(rasterPicture, drawnPicture, x, y, cellWidth, cellHeight, BoundChannel);
        Assert.True(
            beyondBound <= (isEquation ? EquationMaxDifferingFraction * area : 0),
            $"{fixture} {cellWidth}x{cellHeight}: {beyondBound} of {area} pixels of the cell differ by more than {BoundChannel} levels");
        var different = CountDifferences(rasterPicture, drawnPicture, x, y, cellWidth, cellHeight, DifferingChannel);
        if (!isEquation)
        {
            Assert.True(
                different <= MaxDifferingFraction * area,
                $"{fixture} {cellWidth}x{cellHeight}: {different} of {area} pixels of the cell differ by more than {DifferingChannel} levels");
        }

        // The label is where, and as large as, the label of the sheet of pixels
        Assert.True(CountInk(drawnPicture, x, y + cellHeight, cellWidth, layout.LabelHeight) > 0, $"{fixture}: the SVG sheet draws no label");
        var labelDiffers = CountDifferences(rasterPicture, drawnPicture, x, y + cellHeight, cellWidth, layout.LabelHeight, DifferingChannel);
        Assert.True(
            labelDiffers <= LabelMaxDifferingFraction * strip,
            $"{fixture} {cellWidth}x{cellHeight}: {labelDiffers} of {strip} pixels of the label differ by more than {DifferingChannel} levels");

        // Everything outside the cells and the labels is the background, as on pixels
        Assert.Equal(0, CountDifferences(rasterPicture, drawnPicture, 0, 0, layout.Width, y, DifferingChannel));
        Assert.Equal(0, CountDifferences(rasterPicture, drawnPicture, 0, 0, x, layout.Height, DifferingChannel));
    }

    /// <summary>
    ///     Test that a PNG cell of the SVG sheet, drawn by the SVG renderer, is the pixels of the sheet of pixels in every
    ///     fit mode: no pixel of the cell differs.
    /// </summary>
    /// <param name="fit">How the picture is fitted into its cell.</param>
    [Theory]
    [InlineData(FitMode.Contain)]
    [InlineData(FitMode.Stretch)]
    public void MontageBuilder_Execute_SvgSheet_PngCell_DrawnBySvgRenderer_IsThePixelsOfTheSheet(FitMode fit)
    {
        // Arrange / Act
        using var directory = new TempDirectory();
        var (raster, layout) = Compose(directory, "gradient.png", 150, 110, fit, out _, out var drawn);
        using var rasterPicture = raster;
        using var drawnPicture = drawn;
        var (x, y) = layout.CellOrigin(0);

        // Assert
        Assert.Equal(0, CountDifferences(rasterPicture, drawnPicture, x, y, 150, 110, 2));
    }

    /// <summary>
    ///     Test that an SVG drawing whose root has a transform (SVG 2) is placed in its cell as the sheet of pixels draws it:
    ///     the picture is shifted by the transform in both sheets, and the two agree.
    /// </summary>
    [Fact]
    public void MontageBuilder_Execute_SvgSheet_RootTransform_IsDrawnAsOnPixels()
    {
        // Arrange: a 60x60 drawing with a red square at its origin and a root transform that moves it by 24 pixels
        using var directory = new TempDirectory();
        var info = SourceLoader.Probe(FixtureFactory.WriteText(
            directory.Path,
            "moved.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' width='60' height='60' viewBox='0 0 60 60' transform='translate(24 12)'>"
            + "<rect width='20' height='20' fill='#cc0000'/></svg>"));
        var sheet = new SheetOptions { Columns = 1, CellWidth = 60, CellHeight = 60, Spacing = 6, Padding = 7, Background = Background };
        var raster = MontageBuilder.Execute([info], new MontageRequest(directory.Combine("sheet.png")) { Sheet = sheet });
        var vector = MontageBuilder.Execute([info], new MontageRequest(directory.Combine("sheet.svg")) { Sheet = sheet });
        using var rasterPicture = PngCodec.Load(directory.Combine("sheet.png"));
        using var drawnPicture = Draw(File.ReadAllText(directory.Combine("sheet.svg")), raster.Layout.Width, raster.Layout.Height);
        var (x, y) = raster.Layout.CellOrigin(0);

        // Act / Assert: the cell is vector, the square is where the transform puts it in the sheet of pixels, and the two agree
        Assert.Equal(SvgFlattener.VectorMode, vector.Cells[0].Mode);
        Assert.Equal(new Rgba32(0xCC, 0, 0, 255), rasterPicture[x + 24 + 10, y + 12 + 10]);
        Assert.Equal(Background.R, rasterPicture[x + 10, y + 10].R);
        Assert.Equal(0, CountDifferences(rasterPicture, drawnPicture, x, y, 60, 60, DifferingChannel));
    }

    /// <summary>
    ///     Test that the harness catches a picture placed one pixel off, which proves that the tolerances cannot hide a
    ///     misplaced cell.
    /// </summary>
    [Fact]
    public void MontageBuilder_SvgParityHarness_DetectsACellShiftedByOnePixel()
    {
        // Arrange: the sheets of one diagram, one drawn from the SVG of the other with its cell moved by a pixel
        using var directory = new TempDirectory();
        var (raster, layout) = Compose(directory, "mermaid/flow.mmd", 200, 150, FitMode.Contain, out _, out var drawn);
        using var rasterPicture = raster;
        using var drawnPicture = drawn;
        var shifted = File.ReadAllText(directory.Combine("sheet.svg")).Replace("translate(7 7)", "translate(8 7)", StringComparison.Ordinal);
        Assert.NotEqual(File.ReadAllText(directory.Combine("sheet.svg")), shifted);
        using var drawnShifted = Draw(shifted, layout.Width, layout.Height);
        var (x, y) = layout.CellOrigin(0);

        // Act
        var beyondBound = CountDifferences(rasterPicture, drawnShifted, x, y, 200, 150, BoundChannel);

        // Assert: the shift is outside both tolerances that the aligned sheet meets (no pixel above the bound, few above the other)
        Assert.True(beyondBound > 0);
        Assert.True(CountDifferences(rasterPicture, drawnShifted, x, y, 200, 150, DifferingChannel) > MaxDifferingFraction * 200 * 150);
    }
}
