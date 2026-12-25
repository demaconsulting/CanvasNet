using System.Numerics;
using System.Xml.Linq;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Mermaid.Scenegraph;
using DemaConsulting.CanvasNet.Rendering;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.Fonts;

namespace DemaConsulting.CanvasNet.Mermaid.Tests.Scenegraph;

/// <summary>
///     Unit tests for the <c>SceneSvgBuilder</c> unit: the typed SVG model that each kind of scene item becomes (groups,
///     paths with their fills, strokes, dashes, and shadows, text lines of styled runs, rotated and underlined text, and
///     pictures), the document around them (size, view box, background, placement, title), the written SVG, the pinned
///     font-family chains, and the reports and failures of the builder.
/// </summary>
public class SceneSvgBuilderTests
{
    /// <summary>A red paint.</summary>
    private static readonly Rgba32 Red = new(255, 0, 0, 255);

    /// <summary>A black paint.</summary>
    private static readonly Rgba32 Black = new(0, 0, 0, 255);

    /// <summary>A blue paint.</summary>
    private static readonly Rgba32 Blue = new(0, 0, 255, 255);

    /// <summary>A transparent paint.</summary>
    private static readonly Rgba32 Transparent = new(0, 0, 0, 0);

    /// <summary>The font resolver of the tests, which resolves to the fonts of DemaConsulting.Fonts as the diagrams do.</summary>
    private static readonly FontResolver Fonts = ScenePainter.CreateFontResolver();

    /// <summary>
    ///     A loader that returns a solid picture of a size and records what it was asked for.
    /// </summary>
    /// <param name="width">The width of the picture it returns, or 0 for the size asked for.</param>
    /// <param name="height">The height of the picture it returns, or 0 for the size asked for.</param>
    private sealed class FakeLoader(int width = 0, int height = 0) : ISceneImageLoader
    {
        /// <summary>Gets the requests as (link, width, height).</summary>
        public List<(string Href, int Width, int Height)> Requests { get; } = [];

        /// <summary>Gets or sets a value indicating whether the loader finds nothing.</summary>
        public bool Missing { get; init; }

        /// <inheritdoc />
        public Surface? Load(string href, int pixelWidth, int pixelHeight)
        {
            Requests.Add((href, pixelWidth, pixelHeight));
            if (Missing)
            {
                return null;
            }

            var surface = new Surface(width > 0 ? width : pixelWidth, height > 0 ? height : pixelHeight);
            surface.Clear(new Rgba32(0x2a, 0x9d, 0x8f, 255));
            return surface;
        }
    }

    /// <summary>A scene item of a kind the builder does not know.</summary>
    private sealed record UnknownItem : SceneItem;

    /// <summary>
    ///     Creates a scene of items on a 100 by 50 view box.
    /// </summary>
    /// <param name="items">The items.</param>
    /// <returns>The scene.</returns>
    private static Scene SceneOf(params SceneItem[] items) => new(new SceneRect(0, 0, 100, 50), items);

    /// <summary>
    ///     Builds the document of a scene at scale 1.
    /// </summary>
    /// <param name="scene">The scene.</param>
    /// <param name="background">The background, or null for a transparent picture.</param>
    /// <param name="title">The title, or null.</param>
    /// <param name="sink">The report sink, or null for a new one.</param>
    /// <param name="maxPixels">The most picture pixels the document may embed.</param>
    /// <returns>The document.</returns>
    private static SvgDocument Build(Scene scene, Rgba32? background = null, string? title = null, MermaidReportSink? sink = null, long maxPixels = long.MaxValue) =>
        SceneSvgBuilder.Build(
            scene,
            ScenePlacement.Uniform(scene.ViewBox, 1),
            (int)scene.ViewBox.Width,
            (int)scene.ViewBox.Height,
            background,
            title,
            Fonts,
            maxPixels,
            sink ?? new MermaidReportSink(100, false),
            TestContext.Current.CancellationToken);

    /// <summary>
    ///     Gets the nodes of the scene group of a document: the nodes of the items.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The children of the scene group.</returns>
    private static List<SvgNode> Items(SvgDocument document) =>
        [.. document.Root.Children.OfType<SvgGroup>().Single().Children];

    /// <summary>
    ///     Gets the characters that the content of a text holds, run by run.
    /// </summary>
    /// <param name="text">The text node.</param>
    /// <returns>The raw characters of the runs and of the tspans.</returns>
    private static List<string> Runs(SvgText text) =>
        [.. text.Content.Select(node => node switch
        {
            SvgTextRun run => run.Raw,
            SvgTspan span => string.Concat(span.Content.OfType<SvgTextRun>().Select(r => r.Raw)),
            _ => string.Empty,
        })];

    /// <summary>
    ///     Creates a text line item.
    /// </summary>
    /// <param name="x">The x of the anchor.</param>
    /// <param name="baseline">The y of the baseline.</param>
    /// <param name="anchor">Where the anchor is on the line.</param>
    /// <param name="runs">The runs.</param>
    /// <returns>The item.</returns>
    private static SceneText Line(double x, double baseline, SceneTextAnchor anchor, params SceneTextRun[] runs) =>
        new(x, baseline, anchor, runs, new SceneRect(x, baseline - 14, 50, 17)) { Role = "label" };

    /// <summary>
    ///     Measures a run the way the builder does: the advance at the font size of the run.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <returns>The advance in scene units.</returns>
    private static float Advance(SceneTextRun run)
    {
        var face = Fonts.Resolve(run.Font.Family, run.Font.Weight, run.Font.Italic, out _);
        return TextRenderer.MeasureText(run.Text, FontChain.LoadResolved(face), (float)run.Font.Size).Width;
    }

    /// <summary>
    ///     Validates that a filled and stroked path is one <c>path</c> with its geometry, its fill, its stroke width, the
    ///     defaults of SVG for the rule, cap, join, and miter limit that the scene has by default, no dash, and its role as
    ///     the class.
    /// </summary>
    [Fact]
    public void MermaidSceneSvgBuilder_Build_FilledAndStrokedPath_IsAPathWithPaints()
    {
        // Arrange
        SceneSegment[] segments = [SceneSegment.Move(10, 5), SceneSegment.Line(40, 5), SceneSegment.Quadratic(45, 15, 40, 25), SceneSegment.Cubic(30, 30, 20, 30, 10, 25), SceneSegment.Close()];
        var scene = SceneOf(new ScenePath(segments) { Role = "node", Fill = Red, Stroke = new SceneStroke(Blue, 1.5) });

        // Act
        var path = Assert.IsType<SvgPath>(Assert.Single(Items(Build(scene))));

        // Assert
        Assert.Equal(new SvgPaintColor(Red), path.Style.Fill.Value);
        Assert.Equal(new SvgPaintColor(Blue), path.Style.Stroke.Value);
        Assert.Equal(1.5f, path.Style.StrokeWidth.Value.Value);
        Assert.Equal(SvgValueKind.Unspecified, path.Style.FillRule.Kind);
        Assert.Equal(SvgValueKind.Unspecified, path.Style.StrokeLineCap.Kind);
        Assert.Equal(SvgValueKind.Unspecified, path.Style.StrokeLineJoin.Kind);
        Assert.Equal(SvgValueKind.Unspecified, path.Style.StrokeMiterLimit.Kind);
        Assert.Equal(SvgValueKind.Unspecified, path.Style.StrokeDashArray.Kind);
        Assert.Equal(SvgPathData.FromPath(Scene.ToPath(segments, 1, 0, 0)), path.D);
        Assert.Equal(["mermaid-node"], path.Class.ToArray());
    }

    /// <summary>
    ///     Validates that the even-odd rule, a round cap, a bevel join, and a dash pattern with its offset are written in
    ///     scene units, and that a path with only a stroke has no fill.
    /// </summary>
    [Fact]
    public void MermaidSceneSvgBuilder_Build_RuleCapJoinAndDash_AreWrittenAsPaints()
    {
        // Arrange
        var stroke = new SceneStroke(Black, 2) { Dash = [5, 3], DashOffset = 1.5, Cap = LineCap.Round, Join = LineJoin.Bevel };
        var scene = SceneOf(
            new ScenePath([SceneSegment.Move(0, 10), SceneSegment.Line(50, 10)]) { Role = "edge", Stroke = stroke },
            new ScenePath([SceneSegment.Move(0, 0), SceneSegment.Line(10, 0), SceneSegment.Line(5, 8), SceneSegment.Close()]) { Role = "star", Fill = Black, FillRule = FillRule.EvenOdd });

        // Act
        var items = Items(Build(scene));

        // Assert
        var edge = Assert.IsType<SvgPath>(items[0]);
        Assert.Equal(SvgPaintNone.Instance, edge.Style.Fill.Value);
        Assert.Equal([SvgLength.User(5), SvgLength.User(3)], edge.Style.StrokeDashArray.Value!.ToArray());
        Assert.Equal(SvgLength.User(1.5f), edge.Style.StrokeDashOffset.Value);
        Assert.Equal(SvgLineCap.Round, edge.Style.StrokeLineCap.Value);
        Assert.Equal(SvgLineJoin.Bevel, edge.Style.StrokeLineJoin.Value);
        var star = Assert.IsType<SvgPath>(items[1]);
        Assert.Equal(SvgFillRule.EvenOdd, star.Style.FillRule.Value);
        Assert.Equal(SvgValueKind.Unspecified, star.Style.Stroke.Kind);
    }

    /// <summary>
    ///     Validates that what the painter does not draw is not written: a transparent fill and stroke, a stroke of no
    ///     width, an empty path, and an item with a coordinate that is not finite.
    /// </summary>
    [Fact]
    public void MermaidSceneSvgBuilder_Build_ItemsThePainterSkips_AreNotWritten()
    {
        // Arrange
        SceneSegment[] box = [SceneSegment.Move(0, 0), SceneSegment.Line(10, 0), SceneSegment.Line(10, 10), SceneSegment.Line(0, 10), SceneSegment.Close()];
        var scene = SceneOf(
            new ScenePath(box) { Role = "a", Fill = Transparent, Stroke = new SceneStroke(Transparent, 2) },
            new ScenePath(box) { Role = "b", Stroke = new SceneStroke(Black, 0) },
            new ScenePath([]) { Role = "c", Fill = Red },
            new ScenePath([SceneSegment.Move(double.NaN, 0), SceneSegment.Line(10, 10)]) { Role = "d", Fill = Red },
            new ScenePath(box) { Role = "e", Fill = Red });

        // Act
        var items = Items(Build(scene));

        // Assert: only the last item is drawn
        Assert.Equal(["mermaid-e"], items.Select(item => item.Class.Single()));
    }

    /// <summary>
    ///     Validates that a dash pattern that the painter draws solid (finer than a quarter pixel) is written solid.
    /// </summary>
    [Fact]
    public void MermaidSceneSvgBuilder_Build_TooFineDash_IsSolid()
    {
        // Arrange
        var scene = SceneOf(new ScenePath([SceneSegment.Move(0, 10), SceneSegment.Line(50, 10)]) { Role = "line", Stroke = new SceneStroke(Black, 1) { Dash = [0.05, 0.05] } });

        // Act
        var path = Assert.IsType<SvgPath>(Assert.Single(Items(Build(scene))));

        // Assert
        Assert.Equal(SvgValueKind.Unspecified, path.Style.StrokeDashArray.Kind);
        Assert.Equal(SvgValueKind.Unspecified, path.Style.StrokeDashOffset.Kind);
    }

    /// <summary>
    ///     Validates that under a placement that scales the picture the dash lengths stay the raw scene units (the group
    ///     transform scales them once, with the stroke, as the painter does), and that the dashed line drawn from the SVG
    ///     has the pixels of the raster picture, so a pattern scaled twice would fail.
    /// </summary>
    [Fact]
    public void MermaidSceneSvgBuilder_Build_DashUnderPlacement_IsInSceneUnitsAndDrawsLikeTheRaster()
    {
        // Arrange: a dashed line and a placement of scale 2.5 with an offset
        var scene = new Scene(
            new SceneRect(0, 0, 40, 20),
            [new ScenePath([SceneSegment.Move(0, 10), SceneSegment.Line(40, 10)]) { Role = "line", Stroke = new SceneStroke(Black, 2) { Dash = [5, 3] } }]);
        var placement = new ScenePlacement(2.5, 3, 4);
        var token = TestContext.Current.CancellationToken;

        // Act
        var document = SceneSvgBuilder.Build(scene, placement, 110, 60, new Rgba32(255, 255, 255, 255), null, Fonts, long.MaxValue, new MermaidReportSink(10, false), token);
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(document.ToSvgString()));
        using var fromSvg = MermaidSvgParityTests.LoadSvg(stream, 110, 60);
        var painter = new ScenePainter(Fonts) { FlattenTolerance = MermaidSvgParityTests.SvgRendererFlattenTolerance };
        using var raster = painter.Paint(scene, 110, 60, placement, new Rgba32(255, 255, 255, 255), token);

        // Assert: the dash array is the scene's, the group carries the scale, and the pictures agree
        var path = Assert.IsType<SvgPath>(Assert.Single(Items(document)));
        Assert.Equal([SvgLength.User(5), SvgLength.User(3)], path.Style.StrokeDashArray.Value!.ToArray());
        Assert.Equal(2.5f, document.Root.Children.OfType<SvgGroup>().Single().Transform!.Value.M11);
        MermaidSvgParityTests.AssertParity(raster, fromSvg, "dashed line at scale 2.5");
    }

    /// <summary>
    ///     Validates that a group is a <c>g</c> with its translation around its children, that the children of nested
    ///     groups are in order, that a group without drawn children is not written, and that a group the painter would not
    ///     draw (an offset that is not finite) is not written either.
    /// </summary>
    [Fact]
    public void MermaidSceneSvgBuilder_Build_Groups_AreTranslatedGroupsOfTheirChildren()
    {
        // Arrange
        SceneSegment[] box = [SceneSegment.Move(0, 0), SceneSegment.Line(10, 0), SceneSegment.Line(10, 10), SceneSegment.Close()];
        var inner = new ScenePath(box) { Role = "inner", Fill = Red };
        var scene = SceneOf(
            new SceneGroup(20, 5, [new SceneGroup(3, 4, [inner]) { Role = "nested" }, new ScenePath(box) { Role = "second", Fill = Blue }]) { Role = "outer" },
            new SceneGroup(1, 1, [new ScenePath([]) { Role = "nothing", Fill = Red }]) { Role = "empty" },
            new SceneGroup(double.PositiveInfinity, 0, [inner]) { Role = "infinite" },
            new SceneGroup(0, 0, [inner]) { Role = "plain" });

        // Act
        var items = Items(Build(scene));

        // Assert
        Assert.Equal(["mermaid-outer", "mermaid-plain"], items.Select(item => item.Class.Single()));
        var outer = Assert.IsType<SvgGroup>(items[0]);
        Assert.Equal(Matrix3x2.CreateTranslation(20, 5), outer.Transform);
        var nested = Assert.IsType<SvgGroup>(outer.Children[0]);
        Assert.Equal(Matrix3x2.CreateTranslation(3, 4), nested.Transform);
        Assert.Equal(["mermaid-inner"], nested.Children.Select(child => child.Class.Single()));
        Assert.Equal("mermaid-second", outer.Children[1].Class.Single());
        Assert.Null(Assert.IsType<SvgGroup>(items[1]).Transform);
    }

    /// <summary>
    ///     Validates that a line of one run is one <c>text</c> at the anchor of the line on its baseline, with the anchor,
    ///     the font chain, size, weight, style, and fill of the run, preserving white space.
    /// </summary>
    [Fact]
    public void MermaidSceneSvgBuilder_Build_SingleRunLine_IsTextWithTheAnchorOfTheScene()
    {
        // Arrange
        var font = new SceneFont("sans-serif", 14, true, true);
        var scene = SceneOf(
            Line(12.5, 30.25, SceneTextAnchor.Middle, new SceneTextRun("Hello  world", font, Blue)),
            Line(40, 40, SceneTextAnchor.End, new SceneTextRun("end", font, Blue)),
            Line(40, 45, SceneTextAnchor.Start, new SceneTextRun("start", font, Blue)));

        // Act
        var items = Items(Build(scene));

        // Assert
        var middle = Assert.IsType<SvgText>(items[0]);
        Assert.Equal(["Hello  world"], Runs(middle));
        Assert.Equal([SvgLength.User(12.5f)], middle.Position.X.ToArray());
        Assert.Equal([SvgLength.User(30.25f)], middle.Position.Y.ToArray());
        Assert.Equal(SvgXmlSpace.Preserve, middle.Space);
        Assert.Equal(SvgTextAnchor.Middle, middle.Style.TextAnchor.Value);
        Assert.Equal(new SvgPaintColor(Blue), middle.Style.Fill.Value);
        Assert.Equal(SvgLength.User(14), middle.Style.FontSize.Value.Length);
        Assert.Equal(new SvgFontWeight(SvgFontWeightKind.Number, 700), middle.Style.FontWeight.Value);
        Assert.Equal(SvgFontSlant.Italic, middle.Style.FontStyle.Value);
        Assert.Equal(["mermaid-label"], middle.Class.ToArray());
        Assert.Equal(SvgTextAnchor.End, Assert.IsType<SvgText>(items[1]).Style.TextAnchor.Value);
        Assert.Equal(SvgValueKind.Unspecified, Assert.IsType<SvgText>(items[2]).Style.TextAnchor.Kind);
    }

    /// <summary>
    ///     Validates that a line of several runs has one <c>tspan</c> per run at the start the measured advances give for the
    ///     anchor (the advances of the runs before it, from the start of the line a middle or end anchor leaves), each with its
    ///     own font and color, so no consumer shaping moves a run.
    /// </summary>
    [Fact]
    public void MermaidSceneSvgBuilder_Build_MultiRunLine_IsTspansAtMeasuredStarts()
    {
        // Arrange
        var plain = new SceneFont("sans-serif", 14, false, false);
        var bold = new SceneFont("monospace", 14, true, false);
        SceneTextRun[] runs = [new("one ", plain, Black), new("two", bold, Red), new(" three", plain, Blue)];
        var total = runs.Sum(Advance);
        var scene = SceneOf(
            Line(10, 20, SceneTextAnchor.Start, runs),
            Line(60, 40, SceneTextAnchor.Middle, runs),
            Line(95, 60, SceneTextAnchor.End, runs));

        // Act
        var items = Items(Build(scene));

        // Assert
        var starts = new[] { 10f, 60 - (total / 2), 95 - total };
        for (var line = 0; line < 3; line++)
        {
            var text = Assert.IsType<SvgText>(items[line]);
            var spans = text.Content.OfType<SvgTspan>().ToList();
            Assert.Equal(["one ", "two", " three"], Runs(text));
            Assert.Equal(starts[line], spans[0].Position.X.Single().Value, 3);
            Assert.Equal(starts[line] + Advance(runs[0]), spans[1].Position.X.Single().Value, 3);
            Assert.Equal(starts[line] + Advance(runs[0]) + Advance(runs[1]), spans[2].Position.X.Single().Value, 3);
            Assert.All(spans, s => Assert.Equal([SvgLength.User(20 * (line + 1))], s.Position.Y.ToArray()));
            Assert.Equal([Black, Red, Blue], spans.Select(s => ((SvgPaintColor)s.Style.Fill.Value!).Color));
            Assert.Equal(SvgSceneFonts.Monospace, spans[1].Style.FontFamily.Value!.ToArray());
            Assert.Equal(new SvgFontWeight(SvgFontWeightKind.Number, 700), spans[1].Style.FontWeight.Value);
            Assert.Equal(SvgXmlSpace.Preserve, text.Space);
        }
    }

    /// <summary>
    ///     Validates that the weight written for a run is the weight of the face that was drawn: Montserrat at 300 and 800 writes 300
    ///     and 800 with its family first, a weight the family lacks writes the nearest face's weight, and Liberation writes 400 or 700
    ///     as the two-weight reading wrote them (600 is 700 and 500 is 400).
    /// </summary>
    /// <param name="family">The family of the run.</param>
    /// <param name="weight">The weight of the run.</param>
    /// <param name="expected">The weight that is written.</param>
    [Theory]
    [InlineData("Montserrat", 300, 300)]
    [InlineData("Montserrat", 800, 800)]
    [InlineData("Montserrat", 100, 300)]
    [InlineData("Montserrat", 900, 800)]
    [InlineData("Montserrat", 400, 400)]
    [InlineData("Montserrat", 700, 700)]
    [InlineData("sans-serif", 700, 700)]
    [InlineData("sans-serif", 400, 400)]
    [InlineData("sans-serif", 600, 700)]
    [InlineData("sans-serif", 500, 400)]
    [InlineData("sans-serif", 300, 400)]
    [InlineData("sans-serif", 900, 700)]
    public void MermaidSceneSvgBuilder_Build_RunWeight_IsTheWeightOfTheFaceThatWasDrawn(string family, int weight, int expected)
    {
        // Arrange
        var scene = SceneOf(Line(10, 20, SceneTextAnchor.Start, new SceneTextRun("Weight", new SceneFont(family, 14, weight, false), Black)));

        // Act
        var text = Assert.IsType<SvgText>(Assert.Single(Items(Build(scene))));

        // Assert
        Assert.Equal(new SvgFontWeight(SvgFontWeightKind.Number, expected), text.Style.FontWeight.Value);
        if (family == "Montserrat")
        {
            Assert.Equal("Montserrat", text.Style.FontFamily.Value![0]);
        }
    }

    /// <summary>
    ///     Validates that an underlined run gets a bar path of the geometry the painter draws after the text, and that a run
    ///     with no color (and no stroke) is neither written nor drawn but still takes its advance.
    /// </summary>
    [Fact]
    public void MermaidSceneSvgBuilder_Build_UnderlineAndInvisibleRun_AreABarAndAnAdvance()
    {
        // Arrange
        var font = new SceneFont("sans-serif", 20, false, false);
        var ghost = new SceneTextRun("ghost", font, Transparent);
        var under = new SceneTextRun("under", font, Black) { Underline = true };
        var scene = SceneOf(Line(5, 30, SceneTextAnchor.Start, ghost, under));

        // Act
        var items = Items(Build(scene));

        // Assert: the text starts after the invisible run's advance
        var text = Assert.IsType<SvgText>(items[0]);
        Assert.Equal(["under"], Runs(text));
        Assert.Equal(5 + Advance(ghost), text.Content.OfType<SvgTspan>().Single().Position.X.Single().Value, 3);

        // Assert: the bar is the path the painter fills, under the advance of the run
        var bar = Assert.IsType<SvgPath>(items[1]);
        var face = Fonts.Resolve(font.Family, false, false, out _);
        var expected = ScenePainter.UnderlineBar(face, 20, 5 + Advance(ghost), 30, Advance(under));
        Assert.Equal(SvgPathData.FromPath(expected), bar.D);
        Assert.Equal(new SvgPaintColor(Black), bar.Style.Fill.Value);
        Assert.Equal(2, items.Count);
    }

    /// <summary>
    ///     Validates that the stroke of a line is the stroke of its runs (the width, the cap, and the join), that a run
    ///     with no fill is still written when the line has a stroke, and that the stroke of no width is not written.
    /// </summary>
    [Fact]
    public void MermaidSceneSvgBuilder_Build_StrokedLine_StrokesItsRuns()
    {
        // Arrange
        var font = new SceneFont("sans-serif", 14, false, false);
        var stroke = new SceneStroke(Blue, 1) { Cap = LineCap.Round, Join = LineJoin.Round };
        var scene = SceneOf(
            Line(10, 20, SceneTextAnchor.Start, new SceneTextRun("outline", font, Transparent)) with { Stroke = stroke },
            Line(10, 40, SceneTextAnchor.Start, new SceneTextRun("flat", font, Black)) with { Stroke = new SceneStroke(Blue, 0) });

        // Act
        var items = Items(Build(scene));

        // Assert
        var outline = Assert.IsType<SvgText>(items[0]);
        Assert.Equal(SvgPaintNone.Instance, outline.Style.Fill.Value);
        Assert.Equal(new SvgPaintColor(Blue), outline.Style.Stroke.Value);
        Assert.Equal(SvgLength.User(1), outline.Style.StrokeWidth.Value);
        Assert.Equal(SvgLineCap.Round, outline.Style.StrokeLineCap.Value);
        Assert.Equal(SvgLineJoin.Round, outline.Style.StrokeLineJoin.Value);
        Assert.Equal(SvgValueKind.Unspecified, Assert.IsType<SvgText>(items[1]).Style.Stroke.Kind);
    }

    /// <summary>
    ///     Validates that a rotated line is a group that turns by the angle about the pivot, in the units of the item, around
    ///     the text and its bars, and that an angle that is not finite ends the line.
    /// </summary>
    [Fact]
    public void MermaidSceneSvgBuilder_Build_RotatedLine_IsAGroupThatTurnsAboutThePivot()
    {
        // Arrange
        var font = new SceneFont("sans-serif", 14, false, false);
        var run = new SceneTextRun("tag", font, Black) { Underline = true };
        var scene = SceneOf(
            Line(30, 25, SceneTextAnchor.Start, run) with { Rotation = new SceneRotation(-45, 30, 25) },
            Line(30, 25, SceneTextAnchor.Start, run) with { Rotation = new SceneRotation(double.NaN, 30, 25) });

        // Act
        var items = Items(Build(scene));

        // Assert
        var turned = Assert.IsType<SvgGroup>(Assert.Single(items));
        var expected = Matrix3x2.CreateRotation((float)(-45 * Math.PI / 180), new Vector2(30, 25));
        Assert.Equal(expected, turned.Transform);
        Assert.IsType<SvgText>(turned.Children[0]);
        Assert.IsType<SvgPath>(turned.Children[1]);
    }

    /// <summary>
    ///     Validates that a run the painter cannot draw (empty, a size that is not positive, an anchor beyond the bound)
    ///     ends the line without a node, and that a zero-size run still lets the other runs of the line be drawn.
    /// </summary>
    [Fact]
    public void MermaidSceneSvgBuilder_Build_RunsThePainterSkips_AreNotWritten()
    {
        // Arrange
        var font = new SceneFont("sans-serif", 14, false, false);
        var scene = SceneOf(
            Line(0, 10, SceneTextAnchor.Start, new SceneTextRun(string.Empty, font, Black)),
            Line(0, 20, SceneTextAnchor.Start, new SceneTextRun("zero", font with { Size = 0 }, Black)),
            Line(double.NaN, 30, SceneTextAnchor.Start, new SceneTextRun("nan", font, Black)),
            Line(0, 40, SceneTextAnchor.Start, new SceneTextRun("zero", font with { Size = 0 }, Black), new SceneTextRun("kept", font, Black)));

        // Act
        var items = Items(Build(scene));

        // Assert
        var text = Assert.IsType<SvgText>(Assert.Single(items));
        Assert.Equal(["kept"], Runs(text));
    }

    /// <summary>
    ///     Validates the font-family chain of each face as written: the Liberation family (or Noto Sans) first, the usual
    ///     installed equivalents, and a CSS generic family last, for the sans-serif, serif, and monospace faces, for the
    ///     font stack Mermaid uses by default, and for the generic names.
    /// </summary>
    [Fact]
    public void MermaidSceneSvgBuilder_Families_AreTheBundledFontThenEquivalentsThenAGeneric()
    {
        // Arrange
        var families = new[]
        {
            "\"trebuchet ms\", verdana, arial",
            "sans-serif",
            "unknown font",
            "serif",
            "Times New Roman",
            "monospace",
            "Courier New",
            "Noto Sans",
        };
        var scene = SceneOf([.. families.Select((family, i) => Line(0, 20 + i, SceneTextAnchor.Start, new SceneTextRun("x", new SceneFont(family, 12, false, false), Black)))]);

        // Act
        var document = Build(scene);
        var chains = Items(document).OfType<SvgText>().Select(t => t.Style.FontFamily.Value!.ToArray()).ToList();
        var written = document.ToSvgString();

        // Assert
        Assert.Equal(SvgSceneFonts.Sans, chains[0]);
        Assert.Equal(SvgSceneFonts.Sans, chains[1]);
        Assert.Equal(SvgSceneFonts.Sans, chains[2]);
        Assert.Equal(SvgSceneFonts.Serif, chains[3]);
        Assert.Equal(SvgSceneFonts.Serif, chains[4]);
        Assert.Equal(SvgSceneFonts.Monospace, chains[5]);
        Assert.Equal(SvgSceneFonts.Monospace, chains[6]);
        Assert.Equal(SvgSceneFonts.NotoSans, chains[7]);
        Assert.Contains("font-family=\"'Liberation Sans', Arial, Helvetica, sans-serif\"", written, StringComparison.Ordinal);
        Assert.Contains("font-family=\"'Liberation Serif', 'Times New Roman', Times, serif\"", written, StringComparison.Ordinal);
        Assert.Contains("font-family=\"'Liberation Mono', 'Courier New', Courier, monospace\"", written, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a drop shadow is an <c>feDropShadow</c> filter in <c>defs</c> that the path refers to, of the
    ///     offset, the blur, and the color of the scene (the alpha as the flood opacity), over a region that holds the shape
    ///     and the moved shadow with the reach of the blur, that equal shadows of equal shapes share one filter, and that a
    ///     shadow the painter does not draw (a transparent color) is not written.
    /// </summary>
    [Fact]
    public void MermaidSceneSvgBuilder_Build_DropShadow_IsAFilterOverARegionThatHoldsIt()
    {
        // Arrange
        SceneSegment[] box = [SceneSegment.Move(10, 10), SceneSegment.Line(40, 10), SceneSegment.Line(40, 30), SceneSegment.Line(10, 30), SceneSegment.Close()];
        var shadow = new SceneShadow(3, 4, 2, new Rgba32(10, 20, 30, 128));
        var scene = SceneOf(
            new ScenePath(box) { Role = "a", Fill = Red, Shadow = shadow },
            new ScenePath(box) { Role = "b", Fill = Red, Shadow = shadow },
            new ScenePath(box) { Role = "c", Fill = Red, Shadow = shadow with { Color = Transparent } },
            new ScenePath(box) { Role = "d", Fill = Red, Stroke = new SceneStroke(Black, 2), Shadow = shadow });

        // Act
        var document = Build(scene);
        var items = Items(document);
        var filters = document.Root.Children.OfType<SvgDefs>().Single().Children.OfType<SvgFilter>().ToList();

        // Assert: one filter for the equal shadows, one for the stroked shape, none for the transparent shadow
        Assert.Equal(2, filters.Count);
        var path = Assert.IsType<SvgPath>(items[0]);
        Assert.Equal(new SvgRef<SvgFilter>(filters[0].Id!), path.Style.Filter.Value);
        Assert.Equal(path.Style.Filter, Assert.IsType<SvgPath>(items[1]).Style.Filter);
        Assert.Equal(SvgValueKind.Unspecified, Assert.IsType<SvgPath>(items[2]).Style.Filter.Kind);
        Assert.Equal(new SvgRef<SvgFilter>(filters[1].Id!), Assert.IsType<SvgPath>(items[3]).Style.Filter.Value);

        // Assert: the primitive carries the offset, the blur, and the color
        var drop = Assert.IsType<SvgFeDropShadow>(Assert.Single(filters[0].Primitives));
        Assert.Equal((3f, 4f, 2f), (drop.Dx, drop.Dy, drop.StdDeviationX));
        Assert.Equal(new Rgba32(10, 20, 30, 255), drop.Style.FloodColor.Value);
        Assert.Equal(128 / 255f, drop.Style.FloodOpacity.Value, 4);

        // Assert: the region is user space and holds the shape (10..40, 10..30) and the shadow moved by (3, 4) and
        // reached by the blur (three boxes of d = 4, a reach of 9)
        var filter = filters[0];
        Assert.Equal(SvgUnits.UserSpaceOnUse, filter.Units);
        Assert.True(filter.X!.Value.Value <= 10 + 3 - 9);
        Assert.True(filter.Y!.Value.Value <= 10 + 4 - 9);
        Assert.True(filter.X.Value.Value + filter.Width!.Value.Value >= 40 + 3 + 9);
        Assert.True(filter.Y.Value.Value + filter.Height!.Value.Value >= 30 + 4 + 9);
        Assert.Equal("mermaid-shadow-1", filters[0].Id);
        Assert.Equal("mermaid-shadow-2", filters[1].Id);
    }

    /// <summary>
    ///     Validates that a shadow the painter does not draw (a blur that is negative or not finite, an offset beyond the
    ///     bounds) is not written, while the shape is.
    /// </summary>
    [Fact]
    public void MermaidSceneSvgBuilder_Build_ShadowsThePainterSkips_AreNotWritten()
    {
        // Arrange
        SceneSegment[] box = [SceneSegment.Move(10, 10), SceneSegment.Line(40, 10), SceneSegment.Line(40, 30), SceneSegment.Close()];
        var scene = SceneOf(
            new ScenePath(box) { Role = "a", Fill = Red, Shadow = new SceneShadow(1, 1, -1, Black) },
            new ScenePath(box) { Role = "b", Fill = Red, Shadow = new SceneShadow(1, 1, double.NaN, Black) },
            new ScenePath(box) { Role = "c", Fill = Red, Shadow = new SceneShadow(1e9, 1, 1, Black) });

        // Act
        var document = Build(scene);

        // Assert
        Assert.Equal(3, Items(document).Count);
        Assert.All(Items(document), item => Assert.Equal(SvgValueKind.Unspecified, ((SvgPath)item).Style.Filter.Kind));
        Assert.DoesNotContain(document.Root.Children, child => child is SvgDefs);
    }

    /// <summary>
    ///     Validates that a picture is an <c>image</c> with the opacity of the item and a PNG <c>data:</c> URI of the picture
    ///     the loader gave for the device box snapped outward, in the units of the enclosing group, stretched to that box
    ///     when the loader returns another size, with the aspect ratio not preserved.
    /// </summary>
    [Fact]
    public void MermaidSceneSvgBuilder_Build_Picture_IsAnImageWithAnEmbeddedPng()
    {
        // Arrange: a box at fractional scene coordinates, drawn at scale 2 under a group
        var loader = new FakeLoader(3, 5);
        var scene = new Scene(new SceneRect(0, 0, 100, 50), [new SceneGroup(10, 0, [new SceneImage(new SceneRect(5.25, 6.5, 20, 10), "pic.png") { Role = "node-image", Opacity = 0.5 }]) { Role = "node" }]) { Images = loader };
        var placement = new ScenePlacement(2, 0, 0);

        // Act
        var document = SceneSvgBuilder.Build(scene, placement, 200, 100, null, null, Fonts, long.MaxValue, new MermaidReportSink(10, false), TestContext.Current.CancellationToken);
        var image = Assert.IsType<SvgImage>(Assert.IsType<SvgGroup>(Assert.Single(Items(document))).Children.Single());

        // Assert: the device box is x 30.5 to 70.5, y 13 to 33, snapped outward to x 30 to 71 (41 pixels wide)
        Assert.Equal([("pic.png", 41, 20)], loader.Requests);
        Assert.Equal((SvgLength.User(5f), SvgLength.User(6.5f), SvgLength.User(20.5f), SvgLength.User(10)), (image.X, image.Y, image.Width!.Value, image.Height!.Value));
        Assert.Equal(SvgAlign.None, image.AspectRatio.Align);
        Assert.Equal(0.5f, image.Style.Opacity.Value);
        Assert.Equal(SvgHrefKind.Data, image.Href!.Value.Kind);
        const string Prefix = "data:image/png;base64,";
        Assert.StartsWith(Prefix, image.Href.Value.Raw, StringComparison.Ordinal);
        using var png = PngCodec.Load(new MemoryStream(Convert.FromBase64String(image.Href.Value.Raw[Prefix.Length..])));
        Assert.Equal((41, 20), (png.Width, png.Height));
    }

    /// <summary>
    ///     Validates that a picture that cannot be written is reported and not dropped silently: a loader that finds
    ///     nothing, a scene without a loader, and a box larger than the largest picture each give the unresolved-picture
    ///     warning, and no node.
    /// </summary>
    [Fact]
    public void MermaidSceneSvgBuilder_Build_PictureThatCannotBeWritten_IsReported()
    {
        // Arrange
        var picture = new SceneImage(new SceneRect(0, 0, 20, 10), "pic.png") { Role = "node-image" };
        var huge = new SceneImage(new SceneRect(0, 0, Surface.MaxDimension + 10, 10), "huge.png") { Role = "node-image" };
        var sink = new MermaidReportSink(10, false);
        var warnings = new List<MermaidDiagnostic>();

        // Act
        var missing = Build(new Scene(new SceneRect(0, 0, 100, 50), [picture]) { Images = new FakeLoader { Missing = true } }, sink: sink);
        var unloaded = Build(new Scene(new SceneRect(0, 0, 100, 50), [picture]), sink: sink);
        var large = Build(new Scene(new SceneRect(0, 0, 100, 50), [huge]) { Images = new FakeLoader() }, sink: sink);
        sink.Deliver(warnings.Add, null);

        // Assert
        Assert.Empty(Items(missing));
        Assert.Empty(Items(unloaded));
        Assert.Empty(Items(large));
        Assert.Equal(
            [MermaidDiagnosticCodes.ImageUnresolved, MermaidDiagnosticCodes.ImageUnresolved, MermaidDiagnosticCodes.ImageUnresolved],
            warnings.Select(w => w.Code));
    }

    /// <summary>
    ///     Validates that the pixels of the pictures count against the limit, as painted pixels do, so a document cannot
    ///     embed more than the limit allows: the picture that would pass it fails the build with the located limit error
    ///     before it is loaded, and the pictures within the limit are written.
    /// </summary>
    [Fact]
    public void MermaidSceneSvgBuilder_Build_PicturesPastTheLimit_FailBeforeTheyAreLoaded()
    {
        // Arrange: two pictures of 20 by 10 pixels (200 each) and a limit of 300
        var loader = new FakeLoader();
        var scene = new Scene(
            new SceneRect(0, 0, 100, 50),
            [
                new SceneImage(new SceneRect(0, 0, 20, 10), "a.png") { Role = "node-image" },
                new SceneImage(new SceneRect(30, 0, 20, 10), "b.png") { Role = "node-image" },
            ])
        { Images = loader };

        // Act
        var failure = Assert.Throws<MermaidRenderException>(() => Build(scene, maxPixels: 300));

        // Assert: the second picture is refused before it is requested
        Assert.Equal(MermaidDiagnosticCodes.LimitExceeded, failure.Code);
        Assert.Contains("MaxPaintedPixels", failure.Message, StringComparison.Ordinal);
        Assert.Equal([("a.png", 20, 10)], loader.Requests);
        Assert.Equal(2, Items(Build(scene, maxPixels: 400)).Count);
    }

    /// <summary>
    ///     Validates the document around the items: the size and view box of the picture, the title, the background as the
    ///     first rectangle (none for a transparent or absent one), and the placement as the transform of the scene group.
    /// </summary>
    [Fact]
    public void MermaidSceneSvgBuilder_Build_Document_HasSizeBackgroundTitleAndPlacement()
    {
        // Arrange
        var scene = SceneOf(new ScenePath([SceneSegment.Move(0, 0), SceneSegment.Line(10, 0), SceneSegment.Line(10, 10), SceneSegment.Close()]) { Role = "box", Fill = Red });
        var placement = new ScenePlacement(2.5, 3, -4);

        // Act
        var plain = Build(scene);
        var colored = Build(scene, Blue, "The title");
        var transparent = Build(scene, new Rgba32(1, 2, 3, 0));
        var placed = SceneSvgBuilder.Build(scene, placement, 250, 125, null, null, Fonts, long.MaxValue, new MermaidReportSink(10, false), TestContext.Current.CancellationToken);

        // Assert: size and view box
        Assert.Equal((SvgLength.User(100), SvgLength.User(50)), (plain.Root.Width, plain.Root.Height));
        Assert.Equal(new SvgViewBox(0, 0, 100, 50), plain.Root.ViewBox);
        Assert.Null(plain.Root.Title);

        // Assert: the background rectangle comes first with the size of the picture, the title is kept, a transparent
        // background adds nothing
        var background = Assert.IsType<SvgRect>(colored.Root.Children[0]);
        Assert.Equal((SvgLength.User(0), SvgLength.User(0), SvgLength.User(100), SvgLength.User(50)), (background.X, background.Y, background.Width, background.Height));
        Assert.Equal(new SvgPaintColor(Blue), background.Style.Fill.Value);
        Assert.Equal("The title", colored.Root.Title);
        Assert.IsType<SvgGroup>(Assert.Single(transparent.Root.Children));

        // Assert: the identity placement has no transform, another one is the matrix of the placement
        Assert.Null(plain.Root.Children.OfType<SvgGroup>().Single().Transform);
        Assert.Equal(new Matrix3x2(2.5f, 0, 0, 2.5f, 3, -4), placed.Root.Children.OfType<SvgGroup>().Single().Transform);
    }

    /// <summary>
    ///     Validates that a title with a character that XML cannot carry is written with U+FFFD, reported once as the
    ///     missing-glyph warning, and that the writer then writes the document instead of failing.
    /// </summary>
    [Fact]
    public void MermaidSceneSvgBuilder_Build_TitleXmlCannotCarry_IsReplacedAndReported()
    {
        // Arrange
        var sink = new MermaidReportSink(10, false);
        var warnings = new List<MermaidDiagnostic>();

        // Act
        var document = Build(SceneOf(), title: "a\u0001b\ud800c", sink: sink);
        var text = document.ToSvgString();
        sink.Deliver(warnings.Add, null);

        // Assert
        Assert.Equal("a\ufffdb\ufffdc", document.Root.Title);
        Assert.Contains("a\ufffdb\ufffdc", text, StringComparison.Ordinal);
        Assert.Equal(MermaidDiagnosticCodes.TextMissingGlyph, Assert.Single(warnings).Code);
    }

    /// <summary>
    ///     Validates that a character that XML cannot carry (a control character, an unpaired surrogate) in a run is written
    ///     as U+FFFD with one missing-glyph warning, while a valid surrogate pair is kept.
    /// </summary>
    [Fact]
    public void MermaidSceneSvgBuilder_Build_CharacterXmlCannotCarry_IsReplacedAndReported()
    {
        // Arrange
        var font = new SceneFont("sans-serif", 14, false, false);
        var scene = SceneOf(
            Line(0, 20, SceneTextAnchor.Start, new SceneTextRun("a\u0001b\ud800c", font, Black)),
            Line(0, 40, SceneTextAnchor.Start, new SceneTextRun("\ud83d\ude00", font, Black)));
        var sink = new MermaidReportSink(10, false);
        var warnings = new List<MermaidDiagnostic>();

        // Act
        var document = Build(scene, sink: sink);
        var items = Items(document);
        var written = document.ToSvgString();
        sink.Deliver(warnings.Add, null);

        // Assert
        Assert.Equal(["a\ufffdb\ufffdc"], Runs((SvgText)items[0]));
        Assert.Equal(["\ud83d\ude00"], Runs((SvgText)items[1]));
        Assert.Equal(MermaidDiagnosticCodes.TextMissingGlyph, Assert.Single(warnings).Code);
        Assert.Equal(document, SvgDocument.Parse(written));
    }

    /// <summary>
    ///     Validates that the written SVG is well-formed XML in the SVG namespace of the size of the picture, that reading
    ///     it back gives an equal document without findings, that writing is deterministic, and that nothing the SVG
    ///     renderer would have to resolve (a style sheet or a script) is written.
    /// </summary>
    [Fact]
    public void MermaidSceneSvgBuilder_Build_WrittenSvg_IsWellFormedAndRoundTrips()
    {
        // Arrange
        var font = new SceneFont("sans-serif", 14, false, false);
        var scene = SceneOf(
            new ScenePath([SceneSegment.Move(30, 25), SceneSegment.Arc(20, 10, 0, false, true, 70, 25), SceneSegment.Arc(20, 10, 0, false, true, 30, 25), SceneSegment.Close()])
            {
                Role = "node",
                Fill = Red,
                Stroke = new SceneStroke(Black, 1) { Dash = [2, 2] },
                Shadow = new SceneShadow(1, 2, 2, new Rgba32(0, 0, 0, 100)),
            },
            Line(30, 28, SceneTextAnchor.Middle, new SceneTextRun("a & b <c>", font, Black), new SceneTextRun(" end", font, Blue)));
        var document = Build(scene, Blue, "a & b");

        // Act
        var text = document.ToSvgString();
        var parsed = XDocument.Parse(text);
        var reread = SvgDocument.Parse(text);

        // Assert
        Assert.Equal("{http://www.w3.org/2000/svg}svg", parsed.Root!.Name.ToString());
        Assert.Equal("100", parsed.Root.Attribute("width")!.Value);
        Assert.Equal("a & b", parsed.Root.Elements().First(element => element.Name.LocalName == "title").Value);
        Assert.Equal(document, reread);
        Assert.Empty(reread.Diagnostics.Items);
        Assert.Equal(text, Build(scene, Blue, "a & b").ToSvgString());
        Assert.DoesNotContain("<style", text, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", text, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Validates that an item of a kind the builder has no SVG form for fails with the located render failure instead
    ///     of being dropped, also inside a group, and that a canceled token stops the build.
    /// </summary>
    [Fact]
    public void MermaidSceneSvgBuilder_Build_UnknownItemAndCanceledToken_Fail()
    {
        // Arrange
        var scene = SceneOf(new UnknownItem { Role = "mystery" });
        var nested = SceneOf(new SceneGroup(1, 1, [new UnknownItem { Role = "mystery" }]) { Role = "group" });
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        // Act
        var failure = Assert.Throws<MermaidRenderException>(() => Build(scene));
        var inner = Assert.Throws<MermaidRenderException>(() => Build(nested));

        // Assert
        Assert.Equal(MermaidDiagnosticCodes.RenderFailed, failure.Code);
        Assert.Equal(MermaidDiagnosticCodes.RenderFailed, inner.Code);
        Assert.Contains(nameof(UnknownItem), failure.Message, StringComparison.Ordinal);
        Assert.Throws<OperationCanceledException>(() => SceneSvgBuilder.Build(
            SceneOf(),
            ScenePlacement.Uniform(new SceneRect(0, 0, 10, 10), 1),
            10,
            10,
            null,
            null,
            Fonts,
            long.MaxValue,
            new MermaidReportSink(10, false),
            canceled.Token));
    }

    /// <summary>The font-family chains of the faces, as the tests expect them.</summary>
    private static class SvgSceneFonts
    {
        /// <summary>The sans-serif chain.</summary>
        public static readonly string[] Sans = ["Liberation Sans", "Arial", "Helvetica", "sans-serif"];

        /// <summary>The serif chain.</summary>
        public static readonly string[] Serif = ["Liberation Serif", "Times New Roman", "Times", "serif"];

        /// <summary>The monospace chain.</summary>
        public static readonly string[] Monospace = ["Liberation Mono", "Courier New", "Courier", "monospace"];

        /// <summary>The chain of a family list that names Noto Sans (which resolves to the real Noto Sans).</summary>
        public static readonly string[] NotoSans = ["Noto Sans", "Liberation Sans", "Arial", "Helvetica", "sans-serif"];
    }
}
