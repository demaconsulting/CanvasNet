using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Svg;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Viewer.Tests.Imaging;

/// <summary>
///     The parity harness of the vector composition: a drawing that links a picture is flattened with the picture spliced
///     in as vector graphics, and again the way a flatten embedded it before (a PNG picture drawn at the size of its
///     placement); both copies are drawn with the SVG renderer, with the bundled fonts only, and compared pixel by pixel.
/// </summary>
/// <remarks>
///     <para>
///         <b>Two comparisons.</b> The splice maps the picture 1:1 onto its placement, so it must add nothing: the copy
///         is compared with the SVG of the picture drawn alone and placed on the page, to the tolerance every producer's own
///         export is held to (<see cref="ChannelTolerance"/> and <see cref="MaxDifferingFraction"/>). And the copy is
///         compared with the drawing that embeds the PNG picture the way a flatten did before, which measures how the SVG
///         renderer draws the SVG of the picture against how the picture was drawn onto pixels, at the natural size, at
///         twice it, and fitted into a wide and a tall box: no pixel of a diagram may differ by more than
///         <see cref="FittedChannelBound"/> levels, and at most <see cref="FittedMaxDifferingFraction"/> of the pixels by
///         more than <see cref="FittedChannelTolerance"/> (the edges of the same outlines differ by the rounding of the two
///         renderers). The pictures are composited over white before they are compared.
///     </para>
///     <para>
///         The glyphs of an equation are placed by the text layout of the SVG renderer, which differs from the painter's
///         (a producer matter, outside the splice), so an equation is only bound by
///         <see cref="EquationMaxDifferingFraction"/> at the larger difference, and compared at whole multiples of its
///         natural size.
///     </para>
///     <para>
///         <b>Measured evidence for the constants</b> (every case of <see cref="Cases"/>, 38 of them, each with ink: a case
///         that draws nothing fails). The splice against the picture drawn alone: 0 pixels differ by more than
///         <see cref="ChannelTolerance"/> in all 38 cases (the limit is <see cref="MaxDifferingFraction"/> of the pixels).
///         A diagram or a chart against its PNG picture (36 cases, the 3 of a Vega-Lite chart among them, which differ by
///         no pixel at all above 16 levels): no pixel differs by more than <see cref="FittedChannelBound"/> levels,
///         and at most 121 pixels (0.16% of the 320 by 240 page, a PlantUML use case diagram at its natural size) by more
///         than <see cref="FittedChannelTolerance"/>, where <see cref="FittedMaxDifferingFraction"/> is 0.3%. The equation
///         against its PNG picture: 173 pixels (0.23% of the page) differ by more than <see cref="FittedChannelBound"/> levels
///         at its natural size and 668 (0.87%) at twice it, where <see cref="EquationMaxDifferingFraction"/> is 1.5%. The
///         limits are about twice the worst measured value, so a change that doubles the difference is caught and rounding
///         noise is not. A one pixel shift is caught as well (see
///         <see cref="SvgFlattener_VectorParityHarness_DetectsAPictureShiftedByOnePixel"/>).
///     </para>
/// </remarks>
public class SvgFlattenerVectorParityTests
{
    /// <summary>The largest difference of one color channel that still counts as the same pixel, as for the producers.</summary>
    internal const int ChannelTolerance = 2;

    /// <summary>The largest fraction of the pixels that may differ by more than <see cref="ChannelTolerance"/>, as for the producers.</summary>
    internal const double MaxDifferingFraction = 0.001;

    /// <summary>The channel difference above which a pixel of a picture counts as differing from its PNG picture.</summary>
    internal const int FittedChannelTolerance = 16;

    /// <summary>The largest fraction of the pixels that may differ from the PNG picture by more than <see cref="FittedChannelTolerance"/> (not for an equation).</summary>
    internal const double FittedMaxDifferingFraction = 0.003;

    /// <summary>The channel difference that no pixel of a diagram may exceed against its PNG picture: a misplaced shape changes its edges by more.</summary>
    internal const int FittedChannelBound = 64;

    /// <summary>The largest fraction of the pixels of an equation that may differ from its PNG picture by more than <see cref="FittedChannelBound"/> (the glyphs' placement).</summary>
    internal const double EquationMaxDifferingFraction = 0.015;

    /// <summary>The smallest fraction of the pixels of the placement that must be ink, for a case to count as drawing something (every fixture measured far above it).</summary>
    internal const double MinInkFraction = 0.005;

    /// <summary>The kinds of placement: the natural size of the picture, twice it, a wide box, and a tall box.</summary>
    public enum Placement
    {
        /// <summary>The natural size of the picture.</summary>
        Natural,

        /// <summary>Twice the natural size of the picture.</summary>
        Double,

        /// <summary>A box wider than the picture, which it is fitted into.</summary>
        WideBox,

        /// <summary>A box taller than the picture, which it is fitted into.</summary>
        TallBox
    }

    /// <summary>
    ///     Gets the cases of the parity theory: every fixture of every kind that is spliced as vector, in every placement
    ///     that is compared for it.
    /// </summary>
    /// <returns>The fixture and the placement.</returns>
    public static TheoryData<string, Placement> Cases()
    {
        string[] diagrams =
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
            "plantuml/usecase.puml"
        ];
        var data = new TheoryData<string, Placement>
        {
            { "mathml/quadratic.mml", Placement.Natural },
            { "mathml/quadratic.mml", Placement.Double },
            { "baskets.vl.json", Placement.Natural },
            { "baskets.vl.json", Placement.WideBox },
            { "baskets.vl.json", Placement.TallBox }
        };
        foreach (var fixture in diagrams)
        {
            data.Add(fixture, Placement.Natural);
            data.Add(fixture, Placement.WideBox);
            data.Add(fixture, Placement.TallBox);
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
    ///     Counts the pixels of two pictures that differ by more than a tolerance, after compositing them over white.
    /// </summary>
    /// <param name="a">The first picture.</param>
    /// <param name="b">The second picture.</param>
    /// <param name="tolerance">The largest channel difference that counts as the same.</param>
    /// <returns>The number of pixels that differ.</returns>
    private static int CountAt(Surface a, Surface b, int tolerance)
    {
        var count = 0;
        for (var y = 0; y < a.Height; y++)
        {
            for (var x = 0; x < a.Width; x++)
            {
                var p = OverWhite(a[x, y]);
                var q = OverWhite(b[x, y]);
                if (Math.Abs(p.R - q.R) > tolerance || Math.Abs(p.G - q.G) > tolerance || Math.Abs(p.B - q.B) > tolerance)
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>
    ///     Counts the pixels of a rectangle of a picture that are not white after compositing over white: the ink of the
    ///     picture.
    /// </summary>
    /// <param name="surface">The picture.</param>
    /// <param name="x">The left of the rectangle.</param>
    /// <param name="y">The top of the rectangle.</param>
    /// <param name="width">The width of the rectangle.</param>
    /// <param name="height">The height of the rectangle.</param>
    /// <returns>The number of pixels that are not white.</returns>
    private static int CountInk(Surface surface, int x, int y, int width, int height)
    {
        var count = 0;
        for (var py = y; py < y + height; py++)
        {
            for (var px = x; px < x + width; px++)
            {
                if (OverWhite(surface[px, py]) != (255, 255, 255))
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>
    ///     Composites a pixel over white.
    /// </summary>
    /// <param name="pixel">The pixel.</param>
    /// <returns>The opaque color.</returns>
    private static (int R, int G, int B) OverWhite(Rgba32 pixel)
    {
        int Mix(int channel) => ((channel * pixel.A) + (255 * (255 - pixel.A)) + 127) / 255;
        return (Mix(pixel.R), Mix(pixel.G), Mix(pixel.B));
    }

    /// <summary>
    ///     Test that a drawing flattened with a picture spliced in as vector graphics looks like the drawing flattened the
    ///     way it was before, with the picture as a PNG picture of its placement size.
    /// </summary>
    /// <param name="fixture">The fixture, below the fixtures folder.</param>
    /// <param name="placement">How the picture is placed.</param>
    [Theory]
    [MemberData(nameof(Cases))]
    public void SvgFlattener_Execute_VectorSplice_MatchesTheEmbeddedPngPicture(string fixture, Placement placement)
    {
        // Arrange: a drawing that places the picture in the box over a white page
        using var directory = new TempDirectory();
        var name = Path.GetFileName(fixture);
        File.Copy(FixtureFactory.FixturePath(fixture), directory.Combine(name));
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

        var natural = SourceLoader.Probe(directory.Combine(name));
        var (x, y, width, height) = placement switch
        {
            Placement.Natural => (10, 10, natural.Width, natural.Height),
            Placement.Double => (10, 10, 2 * natural.Width, 2 * natural.Height),
            Placement.WideBox => (10, 20, 300, 120),
            _ => (30, 10, 110, 220)
        };
        var (canvasWidth, canvasHeight) = (Math.Max(320, x + width + 10), Math.Max(240, y + height + 10));
        var drawing = "<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink' "
                      + $"width='{canvasWidth}' height='{canvasHeight}' viewBox='0 0 {canvasWidth} {canvasHeight}'><rect width='{canvasWidth}' height='{canvasHeight}' fill='#ffffff'/>"
                      + $"<image href='{name}' x='{x}' y='{y}' width='{width}' height='{height}'/></svg>";
        var input = FixtureFactory.WriteText(directory.Path, "host.svg", drawing);

        // Act: the vector copy, and the picture as it was embedded before: drawn through the resolver at the placement size
        var output = directory.Combine("flat.svg");
        var result = SvgFlattener.Execute(SourceLoader.Probe(input), new FlattenRequest(output));
        var vector = File.ReadAllText(output);
        string raster;
        using (var picture = CanvasNetViewer.CreateImageResolver(directory.Path).Resolve(name, width, height))
        {
            Assert.NotNull(picture);
            using var png = new MemoryStream();
            PngCodec.Save(picture, png);
            raster = drawing.Replace($"href='{name}'", $"href='{SvgFlattener.DataUriPrefix}{Convert.ToBase64String(png.ToArray())}'", StringComparison.Ordinal);
        }

        // Assert: the copy is vector, and the two renderings agree
        Assert.Equal(SvgFlattener.VectorMode, Assert.Single(result.Replaced).Mode);
        Assert.DoesNotContain("data:image/png", vector, StringComparison.Ordinal);
        using var drawnVector = Draw(vector, canvasWidth, canvasHeight);
        using var drawnRaster = Draw(raster, canvasWidth, canvasHeight);
        var pixels = canvasWidth * canvasHeight;

        // The splice adds nothing: the copy is the SVG of the picture drawn alone, placed on the page, to the tolerance of
        // the producers
        var page = SourceLoader.LoadSvgOutput(natural, new SourceOptions { Width = width, Height = height, Background = new Rgba32(0, 0, 0, 0) });
        using var alone = Draw(page.Svg, page.Width, page.Height);
        Assert.Equal((width, height), (page.Width, page.Height));
        var shifted = 0;
        for (var py = 0; py < height; py++)
        {
            for (var px = 0; px < width; px++)
            {
                var p = OverWhite(alone[px, py]);
                var q = OverWhite(drawnVector[x + px, y + py]);
                if (Math.Abs(p.R - q.R) > ChannelTolerance || Math.Abs(p.G - q.G) > ChannelTolerance || Math.Abs(p.B - q.B) > ChannelTolerance)
                {
                    shifted++;
                }
            }
        }

        Assert.True(shifted <= MaxDifferingFraction * width * height, $"{fixture} {placement}: {shifted} pixels of the splice differ from the picture drawn alone");

        // The case draws something: the picture has ink on the page (not just the background), in the splice, the picture
        // alone, and the PNG picture alike
        var inkVector = CountInk(drawnVector, x, y, width, height);
        var inkAlone = CountInk(alone, 0, 0, width, height);
        var inkRaster = CountInk(drawnRaster, x, y, width, height);
        Assert.True(inkVector > MinInkFraction * width * height, $"{fixture} {placement}: the splice draws only {inkVector} pixels of ink");
        Assert.True(inkAlone > MinInkFraction * width * height, $"{fixture} {placement}: the picture alone draws only {inkAlone} pixels of ink");
        Assert.True(inkRaster > MinInkFraction * width * height, $"{fixture} {placement}: the PNG picture draws only {inkRaster} pixels of ink");

        // The copy looks like the PNG picture it replaces: shapes agree to the rounding of the two renderers; an equation's
        // glyphs are placed by the text layout of the SVG renderer, which differs from the painter's by more
        var isEquation = fixture.StartsWith("mathml", StringComparison.Ordinal);
        var beyondBound = CountAt(drawnVector, drawnRaster, FittedChannelBound);
        Assert.True(
            beyondBound <= (isEquation ? EquationMaxDifferingFraction * pixels : 0),
            $"{fixture} {placement}: {beyondBound} of {pixels} pixels differ by more than {FittedChannelBound} levels");
        if (!isEquation)
        {
            var different = CountAt(drawnVector, drawnRaster, FittedChannelTolerance);
            Assert.True(
                different <= FittedMaxDifferingFraction * pixels,
                $"{fixture} {placement}: {different} of {pixels} pixels differ by more than {FittedChannelTolerance} levels");
        }
    }

    /// <summary>
    ///     Test that the harness catches a picture placed one pixel off: it is the proof that the tolerances cannot hide a
    ///     misplaced splice.
    /// </summary>
    [Fact]
    public void SvgFlattener_VectorParityHarness_DetectsAPictureShiftedByOnePixel()
    {
        // Arrange: a diagram spliced at 10,20 and the same one at 11,20
        using var directory = new TempDirectory();
        File.Copy(FixtureFactory.FixturePath("mermaid/flow.mmd"), directory.Combine("flow.mmd"));
        string Flatten(int x)
        {
            var input = FixtureFactory.WriteText(
                directory.Path,
                $"host{x}.svg",
                "<svg xmlns='http://www.w3.org/2000/svg' width='320' height='240'><rect width='320' height='240' fill='#ffffff'/>"
                + $"<image href='flow.mmd' x='{x}' y='20' width='300' height='120'/></svg>");
            var output = directory.Combine($"flat{x}.svg");
            SvgFlattener.Execute(SourceLoader.Probe(input), new FlattenRequest(output));
            return File.ReadAllText(output);
        }

        // Act
        using var a = Draw(Flatten(10), 320, 240);
        using var b = Draw(Flatten(11), 320, 240);

        // Assert: a shift is far outside both the natural-size and the fitted tolerances
        Assert.True(CountAt(a, b, ChannelTolerance) > 10 * MaxDifferingFraction * 320 * 240);
        Assert.True(CountAt(a, b, FittedChannelBound) > 0);
    }
}
