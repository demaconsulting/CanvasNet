using System.Numerics;
using System.Xml.Linq;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.VegaLite.Guides;
using DemaConsulting.CanvasNet.VegaLite.Scenegraph;
using DemaConsulting.Fonts;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.VegaLite.Tests.Scenegraph;

/// <summary>
///     Unit tests for the <c>SceneSvgBuilder</c> unit: the typed SVG model that each kind of scene item becomes (groups with their
///     backgrounds and clips, rectangles, rules, paths, arcs, trails, symbols, text, and pictures), the paints (fills, gradients, strokes,
///     dashes, and opacities), the document around them (size, view box, background, placement, title), the written SVG, the pinned
///     font-family chains, and the reports and failures of the builder.
/// </summary>
public class SceneSvgBuilderTests
{
    /// <summary>The measurer of the tests, which resolves to the bundled fonts as the charts do.</summary>
    private static readonly TextMeasurer Measurer = new();

    /// <summary>
    ///     A resolver that returns a solid picture of a fixed size (or the size asked for when none is fixed) and records what it was asked for.
    /// </summary>
    /// <param name="width">The width of the picture it returns, or 0 for the size asked for.</param>
    /// <param name="height">The height of the picture it returns, or 0 for the size asked for.</param>
    private sealed class FakeResolver(int width = 0, int height = 0) : IImageResolver
    {
        /// <summary>Gets the requests as (link, width, height).</summary>
        public List<(string Href, int Width, int Height)> Requests { get; } = [];

        /// <summary>Gets a value indicating whether the resolver finds nothing.</summary>
        public bool Missing { get; init; }

        /// <inheritdoc />
        public Surface? Resolve(string href, int pixelWidth, int pixelHeight)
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
    private sealed record UnknownItem() : SceneItem("mystery");

    /// <summary>
    ///     Creates a scene of items in a root group, on a 200 by 100 canvas.
    /// </summary>
    /// <param name="items">The items.</param>
    /// <returns>The scene.</returns>
    private static Scene SceneOf(params SceneItem[] items) => new(200, 100, null, new SceneGroup("root", 0, 0) { Children = items });

    /// <summary>
    ///     Builds the document of a scene at scale 1.
    /// </summary>
    /// <param name="scene">The scene.</param>
    /// <param name="title">The title, or null.</param>
    /// <param name="sink">The report sink, or null for a new one.</param>
    /// <param name="images">The loader of pictures, or null for none.</param>
    /// <param name="maxPixels">The most picture pixels the document may embed.</param>
    /// <param name="placement">The placement, or null for the identity.</param>
    /// <returns>The document.</returns>
    private static SvgDocument Build(Scene scene, string? title = null, VegaLiteReportSink? sink = null, SceneImageSource? images = null, long maxPixels = long.MaxValue, ScenePlacement? placement = null) =>
        SceneSvgBuilder.Build(
            scene,
            placement ?? ScenePlacement.Uniform(1),
            (int)scene.Width,
            (int)scene.Height,
            title,
            Measurer,
            images,
            maxPixels,
            sink ?? new VegaLiteReportSink(100, false),
            TestContext.Current.CancellationToken);

    /// <summary>
    ///     Gets the nodes of the items of a document: the children of its root group.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The children of the root group of the scene (none when the root drew nothing).</returns>
    private static List<SvgNode> Items(SvgDocument document) =>
        [.. document.Root.Children.OfType<SvgGroup>().Single().Children.OfType<SvgGroup>().SingleOrDefault()?.Children ?? []];

    /// <summary>
    ///     Enumerates every node below some nodes, depth first.
    /// </summary>
    /// <param name="nodes">The nodes.</param>
    /// <returns>The nodes and all their descendants.</returns>
    private static IEnumerable<SvgNode> Descendants(IEnumerable<SvgNode> nodes) =>
        nodes.SelectMany(node => node.DescendantsAndSelf());

    /// <summary>
    ///     Gets the definitions of a document.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The children of its defs, or none.</returns>
    private static List<SvgNode> Definitions(SvgDocument document) =>
        [.. document.Root.Children.OfType<SvgDefs>().SelectMany(defs => defs.Children)];

    /// <summary>
    ///     Delivers the warnings of a sink.
    /// </summary>
    /// <param name="sink">The sink.</param>
    /// <returns>The messages of the warnings.</returns>
    private static List<string> Warnings(VegaLiteReportSink sink)
    {
        var warnings = new List<VegaLiteDiagnostic>();
        sink.Deliver(warnings.Add, null);
        return [.. warnings.Select(w => w.Message)];
    }

    /// <summary>
    ///     Creates a rule.
    /// </summary>
    /// <param name="x">The start x.</param>
    /// <param name="y">The start y.</param>
    /// <param name="x2">The end x.</param>
    /// <param name="y2">The end y.</param>
    /// <returns>The rule with a black stroke.</returns>
    private static SceneRule Rule(double x, double y, double x2, double y2) => new("mark-rule", x, y, x2, y2) { Stroke = "#000000" };

    /// <summary>
    ///     Validates that a rectangle is a <c>rect</c> with its fill, its stroke, and its corner radius clamped to half the smaller side, that a
    ///     rectangle whose corners have their own radii is the outline the painter draws, and that a rectangle without area, without paint, or
    ///     without opacity is not written.
    /// </summary>
    [Fact]
    public void VegaLiteSceneSvgBuilder_Build_Rectangles_AreRectsWithCornersAndPaints()
    {
        // Arrange
        var radii = new SceneCornerRadii(1, 2, 3, 4);
        var scene = SceneOf(
            new SceneRect("mark-bar", 10, 20, 50, 30) { Fill = "#ff0000", Stroke = "#0000ff", StrokeWidth = 2, CornerRadius = 4 },
            new SceneRect("mark-bar", 0, 0, 20, 10) { Fill = "#ff0000", CornerRadius = 100 },
            new SceneRect("mark-bar", 0, 0, 20, 10) { Fill = "#ff0000", CornerRadii = radii },
            new SceneRect("mark-bar", 0, 0, 0, 10) { Fill = "#ff0000" },
            new SceneRect("mark-bar", 0, 0, 20, 10),
            new SceneRect("mark-bar", 0, 0, 20, 10) { Fill = "#ff0000", Opacity = 0 },
            new SceneRect("mark-bar", 0, 0, 20, 10) { Fill = "none", Stroke = "#000000", StrokeWidth = 0 });

        // Act
        var items = Items(Build(scene));

        // Assert: three items are written, in order
        Assert.Equal(3, items.Count);
        var plain = Assert.IsType<SvgRect>(items[0]);
        Assert.Equal((SvgLength.User(10), SvgLength.User(20), SvgLength.User(50), SvgLength.User(30)), (plain.X, plain.Y, plain.Width, plain.Height));
        Assert.Equal((SvgLength.User(4), SvgLength.User(4)), (plain.Rx!.Value, plain.Ry!.Value));
        Assert.Equal(new SvgPaintColor(new Rgba32(255, 0, 0, 255)), plain.Style.Fill.Value);
        Assert.Equal(new SvgPaintColor(new Rgba32(0, 0, 255, 255)), plain.Style.Stroke.Value);
        Assert.Equal(SvgLength.User(2), plain.Style.StrokeWidth.Value);
        Assert.Equal(["vl-mark-bar"], plain.Class);

        // Assert: a radius larger than half the smaller side is half of it, and the corners of their own are an outline
        Assert.Equal(SvgLength.User(5), Assert.IsType<SvgRect>(items[1]).Rx!.Value);
        var outline = Assert.IsType<SvgPath>(items[2]);
        Assert.Equal(SvgPathData.FromPath(ScenePainter.RectanglePath(0, 0, 20, 10, radii)), outline.D);
    }

    /// <summary>
    ///     Validates that a rule is a <c>line</c> that is stroked and not filled, and that a rule that has no stroke, no length, or no opacity is
    ///     not written.
    /// </summary>
    [Fact]
    public void VegaLiteSceneSvgBuilder_Build_Rules_AreStrokedLines()
    {
        // Arrange
        var scene = SceneOf(
            Rule(1, 2, 30, 40) with { StrokeWidth = 3, StrokeCap = "round" },
            new SceneRule("mark-rule", 0, 0, 10, 10),
            Rule(5, 5, 5, 5),
            Rule(0, 0, 10, 10) with { Opacity = 0 },
            Rule(0, 0, double.NaN, 10));

        // Act
        var items = Items(Build(scene));

        // Assert
        var line = Assert.IsType<SvgLine>(Assert.Single(items));
        Assert.Equal((SvgLength.User(1), SvgLength.User(2), SvgLength.User(30), SvgLength.User(40)), (line.X1, line.Y1, line.X2, line.Y2));
        Assert.Equal(SvgLength.User(3), line.Style.StrokeWidth.Value);
        Assert.Equal(SvgLineCap.Round, line.Style.StrokeLineCap.Value);
        Assert.False(line.Style.Fill.IsSpecified);
    }

    /// <summary>
    ///     Validates that a path of points is a <c>polyline</c> (a <c>polygon</c> when closed) filled implicitly and stroked, that a path of drawing
    ///     commands is the path the painter builds (a command after a close continues at the start of the subpath, a command before a move is
    ///     skipped), and that a path with a point or a coordinate that cannot be drawn, or with fewer than two points, is not written.
    /// </summary>
    [Fact]
    public void VegaLiteSceneSvgBuilder_Build_Paths_ArePolylinesPolygonsAndCommandPaths()
    {
        // Arrange
        ScenePathSegment[] commands =
        [
            ScenePathSegment.Line(1, 1),
            ScenePathSegment.Move(0, 0),
            ScenePathSegment.Line(10, 0),
            ScenePathSegment.Cubic(12, 2, 14, 4, 10, 10),
            ScenePathSegment.Close(),
            ScenePathSegment.Line(0, 10),
        ];
        var scene = SceneOf(
            new ScenePath("mark-line", [new ScenePoint(0, 0), new ScenePoint(10, 5), new ScenePoint(20, 0)]) { Stroke = "#000000", Fill = "none" },
            new ScenePath("mark-area", [new ScenePoint(0, 0), new ScenePoint(10, 5), new ScenePoint(20, 0)]) { Fill = "#ff0000", Closed = true },
            new ScenePath("mark-line", commands) { Stroke = "#000000" },
            new ScenePath("mark-line", [new ScenePoint(0, 0)]) { Stroke = "#000000" },
            new ScenePath("mark-line", [new ScenePoint(0, 0), new ScenePoint(double.PositiveInfinity, 3)]) { Stroke = "#000000" },
            new ScenePath("mark-line", [new ScenePoint(0, 0), new ScenePoint(1e300, 3)]) { Stroke = "#000000" },
            new ScenePath("mark-line", [new ScenePoint(0, 0), new ScenePoint(3, 3)]) { Stroke = "#000000", Opacity = 0 },
            new ScenePath("mark-line", [ScenePathSegment.Move(0, 0), ScenePathSegment.Line(3, double.NaN)]) { Stroke = "#000000" });

        // Act
        var items = Items(Build(scene));

        // Assert
        Assert.Equal(3, items.Count);
        var polyline = Assert.IsType<SvgPolyline>(items[0]);
        Assert.Equal([new Vector2(0, 0), new Vector2(10, 5), new Vector2(20, 0)], polyline.Points);
        Assert.Equal(SvgPaintNone.Instance, polyline.Style.Fill.Value);
        var polygon = Assert.IsType<SvgPolygon>(items[1]);
        Assert.Equal(3, polygon.Points.Count);
        Assert.Equal(new SvgPaintColor(new Rgba32(255, 0, 0, 255)), polygon.Style.Fill.Value);
        var path = Assert.IsType<SvgPath>(items[2]);
        Assert.Equal(SvgPathData.FromPath(ScenePainter.SegmentsPath((ScenePath)scene.Root.Children[2], 1)), path.D);
        Assert.Equal(2, path.D.ToPath().Subpaths.Count);
        Assert.Equal(new Vector2(0, 0), path.D.ToPath().Subpaths[1].Start);
    }

    /// <summary>
    ///     Validates that an arc is the outline of the arc geometry as a <c>path</c> translated to the center of the arc, that a trail is one
    ///     <c>path</c> of the capsules of all its runs, and that a circle symbol is a <c>circle</c> while any other symbol is its outline placed
    ///     by its position and rotation; and that the items the painter does not draw (a radius beyond the bound, a size that cannot be written)
    ///     are not written.
    /// </summary>
    [Fact]
    public void VegaLiteSceneSvgBuilder_Build_ArcsTrailsAndSymbols_AreOutlinesWithTheirPlacement()
    {
        // Arrange
        var arc = new SceneArc("mark-arc", 50, 60) { InnerRadius = 10, OuterRadius = 40, StartAngle = 0.5, EndAngle = 2, PadAngle = 0.02, CornerRadius = 2, Fill = "#4c78a8" };
        var trail = new SceneTrail("mark-trail", [[new SceneTrailPoint(0, 0, 4), new SceneTrailPoint(20, 0, 8), new SceneTrailPoint(40, 10, 4)], [new SceneTrailPoint(0, 30, 3), new SceneTrailPoint(9, 30, 3)]]) { Fill = "#4c78a8" };
        var circle = new SceneSymbol("mark-point", 30, 40) { Size = 64, Fill = "#ff0000", Stroke = "#000000" };
        var diamond = new SceneSymbol("mark-point", 70, 40) { Shape = "diamond", Size = 100, Angle = 90, Fill = "#ff0000" };
        var scene = SceneOf(
            arc,
            trail,
            circle,
            diamond,
            arc with { OuterRadius = 1e9 },
            new SceneSymbol("mark-point", 0, 0) { Size = 1e300, Fill = "#ff0000" },
            new SceneSymbol("mark-point", 0, 0) { Size = 0, Fill = "#ff0000" },
            new SceneTrail("mark-trail", [[new SceneTrailPoint(0, 0, 4)]]) { Fill = "#ff0000" });

        // Act
        var items = Items(Build(scene));

        // Assert: the four items that are drawn
        Assert.Equal(4, items.Count);
        var sector = Assert.IsType<SvgPath>(items[0]);
        Assert.Equal(SvgPathData.FromPath(ArcGeometry.Build(10, 40, 0.5, 2, 0.02, 2)), sector.D);
        Assert.Equal(Matrix3x2.CreateTranslation(50, 60), sector.Transform);
        var capsules = Assert.IsType<SvgPath>(items[1]);
        Assert.Equal(SvgPathData.FromPath(ScenePainter.TrailPath((SceneTrail)scene.Root.Children[1], 1, CancellationToken.None)), capsules.D);
        Assert.Equal(3, capsules.D.ToPath().Subpaths.Count);
        var dot = Assert.IsType<SvgCircle>(items[2]);
        Assert.Equal((SvgLength.User(30), SvgLength.User(40), SvgLength.User(4)), (dot.Cx, dot.Cy, dot.R));
        var rhombus = Assert.IsType<SvgPath>(items[3]);
        Assert.Equal(SvgPathData.FromPath(ScenePainter.SymbolPath("diamond", 100)), rhombus.D);
        var expected = Matrix3x2.CreateRotation((float)(Math.PI / 2)) * Matrix3x2.CreateTranslation(70, 40);
        Assert.Equal(expected, rhombus.Transform);
    }

    /// <summary>
    ///     Validates the paints of an item: the opacities are folded into the alpha as the painter folds them, a fill that is none, not a color, or
    ///     fully transparent is <c>none</c>, the stroke has the width, cap, join, and miter limit of the item (the defaults are not written, and a
    ///     miter limit is held to 1 to 1,000), and a dash pattern is written with its offset, an odd pattern repeated as the painter repeats it.
    /// </summary>
    [Fact]
    public void VegaLiteSceneSvgBuilder_Build_Paints_FoldOpacityAndWriteTheStroke()
    {
        // Arrange
        var scene = SceneOf(
            new SceneRect("a", 0, 0, 10, 10) { Fill = "#ff0000", FillOpacity = 0.5, Opacity = 0.5, Stroke = "rgba(0, 0, 255, 0.5)", StrokeOpacity = 0.5 },
            new SceneRect("b", 0, 0, 10, 10) { Fill = "not a color", Stroke = "#000000", StrokeCap = "square", StrokeJoin = "bevel", StrokeMiterLimit = 0.5 },
            new SceneRect("c", 0, 0, 10, 10) { Fill = "#00ff00", Stroke = "#000000", StrokeMiterLimit = 4, StrokeCap = "butt", StrokeJoin = "miter" },
            new SceneRect("d", 0, 0, 10, 10) { Fill = "#00ff00", Stroke = "#000000", StrokeMiterLimit = 5000, StrokeJoin = "round" },
            new SceneRect("e", 0, 0, 10, 10) { Fill = "#00ff00", Stroke = "#000000", StrokeDash = [4, 2, 1], StrokeDashOffset = 1.5 },
            new SceneRect("f", 0, 0, 10, 10) { Fill = "#00ff00", Stroke = "#000000", StrokeDash = [4, -2] },
            new SceneRect("g", 0, 0, 10, 10) { Fill = "rgba(0, 0, 0, 0)" });

        // Act
        var items = Items(Build(scene)).Cast<SvgRect>().ToList();

        // Assert: the alpha is the rounded product of the opacities, and the stroke width is 1 without one
        Assert.Equal(6, items.Count);
        Assert.Equal(new SvgPaintColor(new Rgba32(255, 0, 0, 64)), items[0].Style.Fill.Value);
        Assert.Equal(new SvgPaintColor(new Rgba32(0, 0, 255, 32)), items[0].Style.Stroke.Value);
        Assert.Equal(SvgLength.User(1), items[0].Style.StrokeWidth.Value);

        // Assert: a fill that is not a color is none, and the cap, join, and miter limit
        Assert.Equal(SvgPaintNone.Instance, items[1].Style.Fill.Value);
        Assert.Equal((SvgLineCap.Square, SvgLineJoin.Bevel, 1f), (items[1].Style.StrokeLineCap.Value, items[1].Style.StrokeLineJoin.Value, items[1].Style.StrokeMiterLimit.Value));
        Assert.False(items[2].Style.StrokeLineCap.IsSpecified || items[2].Style.StrokeLineJoin.IsSpecified || items[2].Style.StrokeMiterLimit.IsSpecified);
        Assert.Equal((SvgLineJoin.Round, 1000f), (items[3].Style.StrokeLineJoin.Value, items[3].Style.StrokeMiterLimit.Value));

        // Assert: an odd pattern is repeated, with its offset in scene units, and a pattern that is not lengths is a solid stroke
        Assert.Equal([4f, 2f, 1f, 4f, 2f, 1f], items[4].Style.StrokeDashArray.Value!.Select(l => l.Value));
        Assert.Equal(SvgLength.User(1.5f), items[4].Style.StrokeDashOffset.Value);
        Assert.False(items[5].Style.StrokeDashArray.IsSpecified);
    }

    /// <summary>
    ///     Validates that a dash pattern is written exactly when the painter draws dashes at the placement: a pattern that is too fine at a scale
    ///     is solid, and dashed at a larger one, while the pattern itself stays in scene units.
    /// </summary>
    [Fact]
    public void VegaLiteSceneSvgBuilder_Build_DashesUnderPlacement_AreInSceneUnitsAndSolidWhenTooFine()
    {
        // Arrange: a period of 0.2 units is 0.2 pixels at scale 1 (too fine) and 0.8 pixels at scale 4
        var scene = SceneOf(Rule(0, 0, 50, 0) with { StrokeDash = [0.1, 0.1] });

        // Act
        var fine = Assert.IsType<SvgLine>(Assert.Single(Items(Build(scene))));
        var coarse = Assert.IsType<SvgLine>(Assert.Single(Items(Build(scene, placement: new ScenePlacement(4, 0, 0)))));

        // Assert
        Assert.False(fine.Style.StrokeDashArray.IsSpecified);
        Assert.Equal([0.1f, 0.1f], coarse.Style.StrokeDashArray.Value!.Select(l => l.Value));
    }

    /// <summary>
    ///     Validates that a gradient is a linear gradient in the user space of the item whose vector is placed on the bounding box of the geometry
    ///     as the painter places it, whose stops have the opacity of the fill in their stop opacity, whose unusable stops are dropped and whose
    ///     offsets are clamped, that equal gradients share one element, that an unusable gradient is the solid fill, and that a gradient with no
    ///     opacity (and no solid fill under it) draws nothing.
    /// </summary>
    [Fact]
    public void VegaLiteSceneSvgBuilder_Build_Gradients_AreLinearGradientsOnTheBoundingBox()
    {
        // Arrange
        var gradient = new SceneGradient(0, 1, 0.5, 0, [new SceneGradientStop(-1, "#ff0000"), new SceneGradientStop(double.NaN, "#00ff00"), new SceneGradientStop(0.5, "bad"), new SceneGradientStop(2, "#0000ff")]);
        var scene = SceneOf(
            new SceneRect("legend", 10, 20, 100, 40) { FillGradient = gradient, FillOpacity = 0.5, Fill = "#808080" },
            new SceneRect("legend", 10, 20, 100, 40) { FillGradient = gradient, FillOpacity = 0.5 },
            new SceneRect("legend", 0, 0, 100, 40) { FillGradient = gradient },
            new SceneRect("legend", 0, 0, 100, 40) { FillGradient = new SceneGradient(0, 0, 1, 0, [new SceneGradientStop(0, "bad")]), Fill = "#808080" },
            new SceneRect("legend", 0, 0, 100, 40) { FillGradient = gradient, FillOpacity = 0 });

        // Act
        var document = Build(scene);
        var items = Items(document).Cast<SvgRect>().ToList();
        var servers = Definitions(document).OfType<SvgLinearGradient>().ToList();

        // Assert: three gradient fills, one of them the solid fallback, and the one with no opacity is not drawn at all
        Assert.Equal(4, items.Count);
        Assert.Equal(2, servers.Count);
        var first = servers[0];
        Assert.Equal(SvgUnits.UserSpaceOnUse, first.Units);
        Assert.Equal((SvgLength.User(10), SvgLength.User(60), SvgLength.User(60), SvgLength.User(20)), (first.X1!.Value, first.Y1!.Value, first.X2!.Value, first.Y2!.Value));
        Assert.Equal([0f, 1f], first.Stops.Select(s => s.Offset));
        Assert.Equal(new Rgba32(255, 0, 0, 255), first.Stops[0].Style.StopColor.Value);
        Assert.Equal(128 / 255f, first.Stops[0].Style.StopOpacity.Value);
        Assert.Equal(new SvgPaintReference(new SvgRef<SvgPaintServer>(first.Id!), null), items[0].Style.Fill.Value);
        Assert.Equal(items[0].Style.Fill.Value, items[1].Style.Fill.Value);
        Assert.False(servers[1].Stops[0].Style.StopOpacity.IsSpecified);
        Assert.Equal(new SvgPaintColor(new Rgba32(128, 128, 128, 255)), items[3].Style.Fill.Value);
    }

    /// <summary>
    ///     Validates the group: a translated <c>g</c> whose children come after its background (a filled and stroked box offset as Vega offsets a
    ///     stroked group, with its corner radius), that a group with nothing to draw is not written, and that a group beyond the bound is not
    ///     written with everything in it.
    /// </summary>
    [Fact]
    public void VegaLiteSceneSvgBuilder_Build_Groups_AreTranslatedGroupsWithTheirBackgroundFirst()
    {
        // Arrange
        var scene = SceneOf(
            new SceneGroup("view", 44, 27) { Width = 320, Height = 180, Stroke = "#dddddd", CornerRadius = 3, Children = [new SceneRect("mark-bar", 1, 2, 3, 4) { Fill = "#ff0000" }] },
            new SceneGroup("empty", 5, 5) { Width = 10, Height = 10 },
            new SceneGroup("far", 1e9, 0) { Children = [new SceneRect("mark-bar", 1, 2, 3, 4) { Fill = "#ff0000" }] },
            new SceneGroup("plain", 0, 0) { Children = [new SceneRect("mark-bar", 0, 0, 3, 4) { Fill = "#ff0000" }] });

        // Act
        var items = Items(Build(scene));

        // Assert
        Assert.Equal(2, items.Count);
        var view = Assert.IsType<SvgGroup>(items[0]);
        Assert.Equal(Matrix3x2.CreateTranslation(44, 27), view.Transform);
        Assert.Equal(["vl-view"], view.Class);
        var background = Assert.IsType<SvgRect>(view.Children[0]);
        Assert.Equal((SvgLength.User(0.5f), SvgLength.User(0.5f), SvgLength.User(320), SvgLength.User(180)), (background.X, background.Y, background.Width, background.Height));
        Assert.Equal(SvgLength.User(3), background.Rx!.Value);
        Assert.Equal(SvgPaintNone.Instance, background.Style.Fill.Value);
        Assert.Equal(new SvgPaintColor(new Rgba32(221, 221, 221, 255)), background.Style.Stroke.Value);
        Assert.IsType<SvgRect>(view.Children[1]);
        var plain = Assert.IsType<SvgGroup>(items[1]);
        Assert.Null(plain.Transform);
    }

    /// <summary>
    ///     Validates that a group with a clip draws its children inside a <c>g</c> whose <c>clip-path</c> is a <c>clipPath</c> of the clip rectangle,
    ///     that groups with the same rectangle share one <c>clipPath</c>, that a clip with no area (or that is not a number) hides the children but
    ///     not the background, that the corner radius of the clip is not applied, and that a clip beyond the bound is held within it.
    /// </summary>
    [Fact]
    public void VegaLiteSceneSvgBuilder_Build_Clips_AreClipPathsOfTheClipRectangle()
    {
        // Arrange
        SceneItem[] children = [new SceneRect("mark-bar", 0, 0, 100, 100) { Fill = "#ff0000" }];
        var scene = SceneOf(
            new SceneGroup("marks", 10, 10) { Clip = new SceneClip(0, 0, 50, 40), CornerRadius = 6, Children = children },
            new SceneGroup("marks", 70, 10) { Clip = new SceneClip(0, 0, 50, 40), Children = children },
            new SceneGroup("marks", 10, 60) { Clip = new SceneClip(-5, -5, 20, 10), Children = children },
            new SceneGroup("hidden", 0, 0) { Clip = new SceneClip(0, 0, 0, 40), Fill = "#00ff00", Width = 5, Height = 5, Children = children },
            new SceneGroup("hidden", 0, 0) { Clip = new SceneClip(0, 0, double.NaN, 40), Children = children },
            new SceneGroup("huge", 0, 0) { Clip = new SceneClip(-1e30, -1e30, 2e30, 2e30), Children = children });

        // Act
        var document = Build(scene);
        var items = Items(document);
        var clips = Definitions(document).OfType<SvgClipPath>().ToList();

        // Assert: three distinct rectangles (the huge one held within the bound), shared by the groups that use them; the group whose clip is not a
        // number has nothing to draw
        Assert.Equal(5, items.Count);
        Assert.Equal(["vl-clip-1", "vl-clip-2", "vl-clip-3"], clips.Select(c => c.Id));
        var rectangle = Assert.IsType<SvgRect>(Assert.Single(clips[0].Children));
        Assert.Equal((SvgLength.User(0), SvgLength.User(0), SvgLength.User(50), SvgLength.User(40)), (rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height));
        Assert.Null(rectangle.Rx);
        var first = Assert.IsType<SvgGroup>(Assert.IsType<SvgGroup>(items[0]).Children.Single());
        Assert.Equal("vl-clip-1", first.Style.ClipPath.Value.Id);
        Assert.IsType<SvgRect>(Assert.Single(first.Children));
        Assert.Equal("vl-clip-1", Assert.IsType<SvgGroup>(Assert.IsType<SvgGroup>(items[1]).Children.Single()).Style.ClipPath.Value.Id);
        Assert.Equal("vl-clip-2", Assert.IsType<SvgGroup>(Assert.IsType<SvgGroup>(items[2]).Children.Single()).Style.ClipPath.Value.Id);

        // Assert: the group whose clip has no area keeps its background and loses its children, and the huge clip is a number that can be written
        var hidden = Assert.IsType<SvgGroup>(items[3]);
        Assert.IsType<SvgRect>(Assert.Single(hidden.Children));
        var huge = Assert.IsType<SvgRect>(Assert.Single(clips[2].Children));
        Assert.Equal((-32768f, 65536f), (huge.X.Value, huge.Width.Value));
    }

    /// <summary>
    ///     Validates that a line of text is a <c>text</c> on its baseline with the anchor of the scene, the offsets, the font, and the fill, one for
    ///     each line, with the baselines of Vega's text mark, trimmed and truncated to the limit as the painter draws it, and that a rotated item is a
    ///     group that turns about the position of the item.
    /// </summary>
    [Fact]
    public void VegaLiteSceneSvgBuilder_Build_Text_IsTextOnItsBaselineWithTheAnchorOfTheScene()
    {
        // Arrange
        var long_ = "abcdefghijklmnopqrstuvwxyz";
        var scene = SceneOf(
            new SceneText("axis-label", 50, 20, ["  first  ", "", "second"]) { Fill = "#222222", FontSize = 10, Align = "center", Baseline = "top", Dx = 3, Dy = 1, FontWeight = "bold", FontStyle = "italic", FillOpacity = 0.5 },
            new SceneText("title-text", 10, 80, [long_]) { Fill = "#000000", FontSize = 10, Limit = 40, Align = "right", LineHeight = 20 },
            new SceneText("axis-title", 70, 50, ["Turned"]) { Fill = "#000000", Angle = 90, FontFamily = "Times New Roman, serif" });

        // Act
        var items = Items(Build(scene));

        // Assert: two lines of the first item (the empty one is not written), in a bold italic font, with the alpha of the fill
        Assert.Equal(4, items.Count);
        var first = Assert.IsType<SvgText>(items[0]);
        var second = Assert.IsType<SvgText>(items[1]);
        Assert.Equal(["first"], first.Content.OfType<SvgTextRun>().Select(r => r.Raw));
        Assert.Equal(["second"], second.Content.OfType<SvgTextRun>().Select(r => r.Raw));
        Assert.Equal((SvgLength.User(53), SvgLength.User(29)), (first.Position.X[0], first.Position.Y[0]));
        Assert.Equal(SvgLength.User(53), second.Position.X[0]);
        Assert.Equal(SvgLength.User(53), second.Position.Y[0]);
        Assert.Equal(SvgXmlSpace.Preserve, first.Space);
        Assert.Equal(["vl-axis-label"], first.Class);
        Assert.Equal(new SvgPaintColor(new Rgba32(0x22, 0x22, 0x22, 128)), first.Style.Fill.Value);
        Assert.Equal((SvgTextAnchor.Middle, SvgLength.User(10), SvgFontSlant.Italic), (first.Style.TextAnchor.Value, first.Style.FontSize.Value.Length, first.Style.FontStyle.Value));
        Assert.Equal(new SvgFontWeight(SvgFontWeightKind.Number, 700), first.Style.FontWeight.Value);
        Assert.Equal(SceneSvgBuilder.SansFamilies, first.Style.FontFamily.Value);
        Assert.Same(first.Style, second.Style);

        // Assert: a limit cuts the line with the ellipsis that the measurer gives, aligned right
        var truncated = Assert.IsType<SvgText>(items[2]);
        var expected = Measurer.TextValue(long_, new TextFont(null, 10), 40, "\u2026");
        Assert.EndsWith("\u2026", expected, StringComparison.Ordinal);
        Assert.Equal([expected], truncated.Content.OfType<SvgTextRun>().Select(r => r.Raw));
        Assert.Equal(SvgTextAnchor.End, truncated.Style.TextAnchor.Value);

        // Assert: the rotated item turns about its position, in the serif family of the font it names
        var turned = Assert.IsType<SvgGroup>(items[3]);
        Assert.Equal(Matrix3x2.CreateRotation((float)(Math.PI / 2), new Vector2(70, 50)), turned.Transform);
        Assert.Equal(SceneSvgBuilder.SerifFamilies, Assert.IsType<SvgText>(Assert.Single(turned.Children)).Style.FontFamily.Value);
    }

    /// <summary>
    ///     Validates that the weight written for a text is the weight of the face that was drawn: Montserrat at 300 and 800 writes 300
    ///     and 800 and its family first, a weight the family lacks writes the nearest face's weight (Liberation 600 is 700 and 500 is
    ///     400, as the two-weight reading wrote them), and 400 and 700 and the keywords write 400 and 700.
    /// </summary>
    /// <param name="family">The family of the text.</param>
    /// <param name="weight">The weight of the text.</param>
    /// <param name="expected">The weight that is written.</param>
    [Theory]
    [InlineData("Montserrat", "300", 300)]
    [InlineData("Montserrat", "800", 800)]
    [InlineData("Montserrat", "200", 300)]
    [InlineData("Montserrat", "900", 800)]
    [InlineData("Montserrat", "400", 400)]
    [InlineData("Montserrat", "bold", 700)]
    [InlineData("Montserrat", "bolder", 700)]
    [InlineData("Montserrat", "lighter", 300)]
    [InlineData("Montserrat", null, 400)]
    [InlineData(null, "bold", 700)]
    [InlineData(null, "normal", 400)]
    [InlineData(null, "700", 700)]
    [InlineData(null, "600", 700)]
    [InlineData(null, "500", 400)]
    [InlineData(null, "300", 400)]
    [InlineData(null, "800", 700)]
    public void VegaLiteSceneSvgBuilder_Build_TextWeight_IsTheWeightOfTheFaceThatWasDrawn(string? family, string? weight, int expected)
    {
        // Arrange
        var scene = SceneOf(new SceneText("t", 5, 20, ["Weight"]) { Fill = "#000000", FontSize = 14, FontFamily = family, FontWeight = weight });

        // Act
        var text = Assert.IsType<SvgText>(Assert.Single(Items(Build(scene))));

        // Assert: the weight of the face, and the family of a face that is not Liberation names itself first
        Assert.Equal(new SvgFontWeight(SvgFontWeightKind.Number, expected), text.Style.FontWeight.Value);
        if (family == "Montserrat")
        {
            Assert.Equal(["Montserrat", "Liberation Sans", "Arial", "Helvetica", "sans-serif"], text.Style.FontFamily.Value);
        }
    }

    /// <summary>
    ///     Validates that text the painter does not draw is not written: no fill, a transparent fill, a font size that is not positive, a position
    ///     beyond the bound, a line of white space, and an item whose lines are all empty.
    /// </summary>
    [Fact]
    public void VegaLiteSceneSvgBuilder_Build_TextThePainterSkips_IsNotWritten()
    {
        // Arrange
        var scene = SceneOf(
            new SceneText("t", 0, 10, ["a"]),
            new SceneText("t", 0, 10, ["a"]) { Fill = "rgba(0, 0, 0, 0)" },
            new SceneText("t", 0, 10, ["a"]) { Fill = "#000000", FontSize = 0 },
            new SceneText("t", 1e9, 10, ["a"]) { Fill = "#000000" },
            new SceneText("t", 0, 10, ["   ", ""]) { Fill = "#000000" },
            new SceneText("t", 0, 10, ["a"]) { Fill = "#000000", Opacity = 0 },
            new SceneText("t", 0, 10, ["a"]) { Fill = "#000000", Angle = double.NaN },
            new SceneText("t", 0, 10, ["kept"]) { Fill = "#000000" });

        // Act
        var items = Items(Build(scene));

        // Assert
        Assert.Equal(["kept"], Assert.Single(items).DescendantsAndSelf().OfType<SvgTextRun>().Select(r => r.Raw));
    }

    /// <summary>
    ///     Pins the font-family chains: the bundled Liberation family, then its usual installed equivalents, and last a CSS generic family, for the
    ///     three bundled faces; and that a face that is not a bundled one names its own family first.
    /// </summary>
    [Fact]
    public void VegaLiteSceneSvgBuilder_Families_AreTheBundledFontThenEquivalentsThenAGeneric()
    {
        // Arrange
        var resolver = FontChain.CreateResolver(cancellationToken: TestContext.Current.CancellationToken);
        var sans = resolver.Resolve("sans-serif", false, false, out _);
        var serif = resolver.Resolve("serif", false, false, out _);
        var mono = resolver.Resolve("monospace", false, false, out _);

        // Act
        var other = SceneSvgBuilder.Families(new ResolvedFont(sans.Face, "Fira Sans", FontSource.AdditionalDirectory, false, false));
        var noto = SceneSvgBuilder.Families(resolver.Resolve("Noto Sans", false, false, out _));

        // Assert
        Assert.Equal(["Noto Sans", "Liberation Sans", "Arial", "Helvetica", "sans-serif"], noto);
        Assert.Equal(["Liberation Sans", "Arial", "Helvetica", "sans-serif"], SceneSvgBuilder.Families(sans));
        Assert.Equal(["Liberation Serif", "Times New Roman", "Times", "serif"], SceneSvgBuilder.Families(serif));
        Assert.Equal(["Liberation Mono", "Courier New", "Courier", "monospace"], SceneSvgBuilder.Families(mono));
        Assert.Equal(["Fira Sans", "Liberation Sans", "Arial", "Helvetica", "sans-serif"], other);
    }

    /// <summary>
    ///     Validates that a picture is an <c>image</c> in the box the painter draws it in, with the opacity of the item and a PNG <c>data:</c> URI of
    ///     the picture the resolver gave at its own size, that a picture whose aspect differs from its box is fitted inside it, that a picture that
    ///     is not smoothed is pixelated, that a picture shown again is loaded once and encoded once, and that the opacity of the item is kept.
    /// </summary>
    [Fact]
    public void VegaLiteSceneSvgBuilder_Build_Pictures_AreImagesInTheBoxOfThePainter()
    {
        // Arrange: a picture of 4 by 3 pixels, the box of 40 by 30 at scale 2 (so 80 by 60 device pixels), and the same picture in a wide box
        var resolver = new FakeResolver(4, 3);
        using var images = new SceneImageSource(resolver, 10, (_, _, _) => { });
        var scene = SceneOf(
            new SceneGroup("marks", 5, 0)
            {
                Children =
                [
                    new SceneImage("mark-image", "pic.png", 10, 20) { Width = 40, Height = 30, Opacity = 0.5 },
                    new SceneImage("mark-image", "pic.png", 10, 70) { Width = 40, Height = 10, Align = "center", Baseline = "middle", Smooth = false },
                ],
            });

        // Act
        var document = Build(scene, images: images, placement: new ScenePlacement(2, 0, 0));
        var written = Descendants(Items(document)).OfType<SvgImage>().ToList();

        // Assert: both are asked for at their device size, once each
        Assert.Equal([("pic.png", 80, 60), ("pic.png", 80, 20)], resolver.Requests);
        Assert.Equal(2, written.Count);
        var plain = written[0];
        Assert.Equal((SvgLength.User(10), SvgLength.User(20), SvgLength.User(40), SvgLength.User(30)), (plain.X, plain.Y, plain.Width!.Value, plain.Height!.Value));
        Assert.Equal(SvgAlign.None, plain.AspectRatio.Align);
        Assert.Equal(0.5f, plain.Style.Opacity.Value);
        Assert.False(plain.Style.ImageRendering.IsSpecified);
        const string Prefix = "data:image/png;base64,";
        Assert.StartsWith(Prefix, plain.Href!.Value.Raw, StringComparison.Ordinal);
        using var png = PngCodec.Load(new MemoryStream(Convert.FromBase64String(plain.Href.Value.Raw[Prefix.Length..])));
        Assert.Equal((4, 3), (png.Width, png.Height));

        // Assert: the wide box fits the 4:3 picture inside it (13.33 wide) and centers it, anchored at its middle, pixelated
        var fitted = written[1];
        Assert.Equal(SvgImageRendering.Pixelated, fitted.Style.ImageRendering.Value);
        Assert.Equal(40f / 3, fitted.Width!.Value.Value, 3);
        Assert.Equal(10f, fitted.Height!.Value.Value, 3);
        Assert.Equal(10 - (40f / 2) + ((40f - (40f / 3)) / 2), fitted.X.Value, 3);
        Assert.Equal(70 - 5f, fitted.Y.Value, 3);
    }

    /// <summary>
    ///     Validates that a picture that cannot be written is not dropped silently: a resolver that finds nothing gives the unresolved-picture
    ///     warning and no node, and a chart without a resolver draws no picture (the feature catalog reports it, as for pixels), as the painter does.
    /// </summary>
    [Fact]
    public void VegaLiteSceneSvgBuilder_Build_PictureThatCannotBeWritten_IsReportedOrNotDrawn()
    {
        // Arrange
        var scene = SceneOf(new SceneImage("mark-image", "pic.png", 0, 0) { Width = 20, Height = 10 });
        var sink = new VegaLiteReportSink(10, false);
        using var missing = new SceneImageSource(new FakeResolver { Missing = true }, 10, (message, location, key) => sink.Warn(message, location, key));
        using var none = new SceneImageSource(null, 10, (_, _, _) => throw new InvalidOperationException("a chart without a resolver reports nothing"));

        // Act
        var unresolved = Build(scene, sink: sink, images: missing);
        var withoutResolver = Build(scene, images: none);
        var withoutLoader = Build(scene);

        // Assert
        Assert.Empty(Items(unresolved));
        Assert.Empty(Items(withoutResolver));
        Assert.Empty(Items(withoutLoader));
        Assert.StartsWith("vl-mark-image-unresolved:", Assert.Single(Warnings(sink)), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that the pixels of the pictures count against the limit, as painted pixels do, so a document cannot embed more than the limit
    ///     allows: the picture that would pass it fails the build with the located limit error that names the limit, the pictures within the limit
    ///     are written, and the limit of resolver calls is the loader's.
    /// </summary>
    [Fact]
    public void VegaLiteSceneSvgBuilder_Build_PicturesPastTheLimits_Fail()
    {
        // Arrange: two pictures of 20 by 10 pixels (200 each) and a limit of 300, and a loader that allows one call
        var location = new VegaLiteLocation("chart.vl.json", "/layer/0", 7, 3);
        var scene = SceneOf(
            new SceneImage("mark-image", "a.png", 0, 0) { Width = 20, Height = 10 },
            new SceneImage("mark-image", "b.png", 30, 0) { Width = 20, Height = 10, Source = location });
        using var images = new SceneImageSource(new FakeResolver(), 10, (_, _, _) => { });
        using var one = new SceneImageSource(new FakeResolver(), 1, (_, _, _) => { });

        // Act
        var failure = Assert.Throws<VegaLiteRenderException>(() => Build(scene, images: images, maxPixels: 300));
        var written = Items(Build(scene, images: images, maxPixels: 400));
        var calls = Assert.Throws<VegaLiteRenderException>(() => Build(scene, images: one));

        // Assert
        Assert.Contains("VegaLiteLimits.MaxPaintedPixels", failure.Message, StringComparison.Ordinal);
        Assert.Equal(location, failure.Location);
        Assert.Equal(2, written.Count);
        Assert.Contains("MaxImages", calls.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates the document around the items: the size and view box of the picture, the title, the background of the scene as the first
    ///     rectangle (none for a transparent or absent one), and the placement as the transform of the scene group.
    /// </summary>
    [Fact]
    public void VegaLiteSceneSvgBuilder_Build_Document_HasSizeBackgroundTitleAndPlacement()
    {
        // Arrange
        SceneItem[] items = [new SceneRect("mark-bar", 0, 0, 10, 10) { Fill = "#ff0000" }];
        var plain = SceneOf(items);
        var colored = new Scene(200, 100, "#0000ff", new SceneGroup("root", 0, 0) { Children = items });
        var transparent = new Scene(200, 100, "rgba(1, 2, 3, 0)", new SceneGroup("root", 0, 0) { Children = items });
        var notAColor = new Scene(200, 100, "not a color", new SceneGroup("root", 0, 0) { Children = items });

        // Act
        var bare = Build(plain);
        var titled = Build(colored, "The title");
        var placed = Build(plain, placement: new ScenePlacement(2.5, 3, -4));

        // Assert: size and view box, and no title
        Assert.Equal((SvgLength.User(200), SvgLength.User(100)), (bare.Root.Width, bare.Root.Height));
        Assert.Equal(new SvgViewBox(0, 0, 200, 100), bare.Root.ViewBox);
        Assert.Null(bare.Root.Title);

        // Assert: the background rectangle comes first with the size of the picture; a transparent background or one that is not a color adds nothing
        var background = Assert.IsType<SvgRect>(titled.Root.Children[0]);
        Assert.Equal((SvgLength.User(0), SvgLength.User(0), SvgLength.User(200), SvgLength.User(100)), (background.X, background.Y, background.Width, background.Height));
        Assert.Equal(new SvgPaintColor(new Rgba32(0, 0, 255, 255)), background.Style.Fill.Value);
        Assert.Equal("The title", titled.Root.Title);
        Assert.IsType<SvgGroup>(Assert.Single(Build(transparent).Root.Children));
        Assert.IsType<SvgGroup>(Assert.Single(Build(notAColor).Root.Children));

        // Assert: the identity placement has no transform, another one is the matrix of the placement
        Assert.Null(bare.Root.Children.OfType<SvgGroup>().Single().Transform);
        Assert.Equal(new Matrix3x2(2.5f, 0, 0, 2.5f, 3, -4), placed.Root.Children.OfType<SvgGroup>().Single().Transform);
    }

    /// <summary>
    ///     Validates that a title or a line of text with a character that XML cannot carry is written with U+FFFD, reported as the missing-glyph
    ///     warning, and that the writer then writes the document that reads back equal, while a valid surrogate pair is kept.
    /// </summary>
    [Fact]
    public void VegaLiteSceneSvgBuilder_Build_CharacterXmlCannotCarry_IsReplacedAndReported()
    {
        // Arrange
        var scene = SceneOf(
            new SceneText("t", 0, 20, ["a\u0001b\ud800c"]) { Fill = "#000000" },
            new SceneText("t", 0, 40, ["\ud83d\ude00"]) { Fill = "#000000" });
        var sink = new VegaLiteReportSink(10, false);

        // Act
        var document = Build(scene, "x\u0002y", sink);
        var items = Items(document);
        var written = document.ToSvgString();

        // Assert
        Assert.Equal(["a\ufffdb\ufffdc"], items[0].DescendantsAndSelf().OfType<SvgTextRun>().Select(r => r.Raw));
        Assert.Equal(["\ud83d\ude00"], items[1].DescendantsAndSelf().OfType<SvgTextRun>().Select(r => r.Raw));
        Assert.Equal("x\ufffdy", document.Root.Title);
        var warnings = Warnings(sink);
        Assert.Equal(2, warnings.Count);
        Assert.All(warnings, w => Assert.StartsWith("vl-text-missing-glyph:", w, StringComparison.Ordinal));
        Assert.Equal(document, SvgDocument.Parse(written));
    }

    /// <summary>
    ///     Validates that the written SVG is well-formed XML in the SVG namespace of the size of the picture, that reading it back gives an equal
    ///     document without findings, that writing is deterministic, that the classes are the roles (with white space and characters XML cannot
    ///     carry replaced), and that nothing the SVG renderer would have to resolve (a style sheet or a script) is written.
    /// </summary>
    [Fact]
    public void VegaLiteSceneSvgBuilder_Build_WrittenSvg_IsWellFormedAndRoundTrips()
    {
        // Arrange
        var scene = new Scene(
            200,
            100,
            "#ffffff",
            new SceneGroup("root", 0, 0)
            {
                Children =
                [
                    new SceneGroup("view", 10, 10)
                    {
                        Width = 100,
                        Height = 50,
                        Stroke = "#dddddd",
                        Clip = new SceneClip(0, 0, 100, 50),
                        Children =
                        [
                            new SceneRect("mark bar\u0001", 0, 0, 20, 30) { FillGradient = SceneGradient.Vertical([new SceneGradientStop(0, "#ff0000"), new SceneGradientStop(1, "#0000ff")]) },
                            new SceneText("title-text", 5, 20, ["a & b <c>"]) { Fill = "#000000", Angle = 15 },
                            new SceneArc("mark-arc", 50, 25) { OuterRadius = 20, EndAngle = 3, Fill = "#4c78a8", StrokeDash = [2, 2], Stroke = "#000000" },
                        ],
                    },
                ],
            });

        // Act
        var document = Build(scene, "a & b");
        var text = document.ToSvgString();
        var parsed = XDocument.Parse(text);
        var reread = SvgDocument.Parse(text);

        // Assert
        Assert.Equal("{http://www.w3.org/2000/svg}svg", parsed.Root!.Name.ToString());
        Assert.Equal("200", parsed.Root.Attribute("width")!.Value);
        Assert.Equal("a & b", parsed.Root.Elements().First(element => element.Name.LocalName == "title").Value);
        Assert.Contains("vl-mark-bar\ufffd", parsed.Descendants().Select(e => e.Attribute("class")?.Value ?? string.Empty), StringComparer.Ordinal);
        Assert.Equal(document, reread);
        Assert.Empty(reread.Diagnostics.Items);
        Assert.Equal(text, Build(scene, "a & b").ToSvgString());
        Assert.DoesNotContain("<style", text, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", text, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Validates that a number that cannot be written (it is not finite as a single) never reaches the writer: the item that holds it is not
    ///     written, and the document that is written is still well formed.
    /// </summary>
    [Fact]
    public void VegaLiteSceneSvgBuilder_Build_NumbersThatCannotBeWritten_AreNotWritten()
    {
        // Arrange
        var scene = SceneOf(
            new SceneRect("a", 1e300, 0, 10, 10) { Fill = "#ff0000" },
            new SceneRect("a", 0, 0, 1e300, 10) { Fill = "#ff0000" },
            Rule(0, 0, 1e300, 5),
            new SceneSymbol("a", 1e300, 0) { Fill = "#ff0000" },
            new SceneText("a", 0, 5, ["x"]) { Fill = "#000000", Dx = 1e300 },
            new SceneRect("ok", 1, 2, 3, 4) { Fill = "#ff0000" });

        // Act
        var document = Build(scene);
        var items = Items(document);

        // Assert
        Assert.Equal(["vl-ok"], Assert.IsType<SvgRect>(Assert.Single(items)).Class);
        Assert.Equal(document, SvgDocument.Parse(document.ToSvgString()));
    }

    /// <summary>
    ///     Validates that an item of a kind the builder has no SVG form for fails with the located render failure instead of being dropped, also
    ///     inside a group, and that a canceled token stops the build.
    /// </summary>
    [Fact]
    public void VegaLiteSceneSvgBuilder_Build_UnknownItemAndCanceledToken_Fail()
    {
        // Arrange
        var location = new VegaLiteLocation("chart.vl.json", "/layer/1", 3, 1);
        var scene = SceneOf(new UnknownItem());
        var nested = SceneOf(new SceneGroup("group", 1, 1) { Source = location, Children = [new UnknownItem()] });
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        // Act
        var failure = Assert.Throws<VegaLiteRenderException>(() => Build(scene));
        var inner = Assert.Throws<VegaLiteRenderException>(() => Build(nested));

        // Assert: the kind is named, and the failure is located at the nearest group that has a location
        Assert.Contains(nameof(UnknownItem), failure.Message, StringComparison.Ordinal);
        Assert.Contains(nameof(UnknownItem), inner.Message, StringComparison.Ordinal);
        Assert.Equal(location, inner.Location);
        Assert.Throws<OperationCanceledException>(() => SceneSvgBuilder.Build(
            SceneOf(),
            ScenePlacement.Uniform(1),
            10,
            10,
            null,
            Measurer,
            null,
            long.MaxValue,
            new VegaLiteReportSink(10, false),
            canceled.Token));
    }

    /// <summary>
    ///     Validates that text and symbols turn by the same rotation as the painter's (the angle itself, as single-precision radians, about its
    ///     position) for the extreme angles: not reduced modulo a turn, so a legal large angle is written as the matrix the painter turns by.
    /// </summary>
    /// <param name="degrees">The angle in degrees.</param>
    [Theory]
    [InlineData(720)]
    [InlineData(-720)]
    [InlineData(89.999)]
    [InlineData(30000.5)]
    public void VegaLiteSceneSvgBuilder_Build_ExtremeAngles_AreTheRotationOfThePainter(double degrees)
    {
        // Arrange
        var scene = SceneOf(
            new SceneText("t", 40, 30, ["Turned"]) { Fill = "#000000", Angle = degrees },
            new SceneSymbol("mark-point", 70, 50) { Shape = "square", Size = 100, Angle = degrees, Fill = "#ff0000" });

        // Act
        var items = Items(Build(scene));

        // Assert
        var text = Assert.IsType<SvgGroup>(items[0]);
        Assert.Equal(ScenePainter.Rotation(degrees, new Vector2(40, 30)), text.Transform);
        Assert.Equal(ScenePainter.Rotation(degrees) * Matrix3x2.CreateTranslation(70, 50), Assert.IsType<SvgPath>(items[1]).Transform);
    }

    /// <summary>
    ///     Validates that an angle of zero (of either sign) writes no rotation, and that an angle the painter does not draw (not a number, an
    ///     infinity, or for text beyond the bound) writes nothing, so the two outputs agree on what is drawn.
    /// </summary>
    [Fact]
    public void VegaLiteSceneSvgBuilder_Build_ZeroAngleIsNotRotated_AndAnAngleThePainterRejectsIsNotWritten()
    {
        // Arrange
        var scene = SceneOf(
            new SceneText("t", 0, 10, ["zero"]) { Fill = "#000000", Angle = 0 },
            new SceneText("t", 0, 20, ["negative zero"]) { Fill = "#000000", Angle = -0.0 },
            new SceneText("t", 0, 30, ["infinity"]) { Fill = "#000000", Angle = double.PositiveInfinity },
            new SceneText("t", 0, 40, ["negative infinity"]) { Fill = "#000000", Angle = double.NegativeInfinity },
            new SceneText("t", 0, 50, ["huge"]) { Fill = "#000000", Angle = 1e9 },
            new SceneSymbol("mark-point", 10, 60) { Fill = "#ff0000", Size = 100, Angle = double.NaN },
            new SceneSymbol("mark-point", 20, 60) { Fill = "#ff0000", Size = 100, Angle = double.PositiveInfinity },
            new SceneSymbol("mark-point", 30, 60) { Fill = "#ff0000", Size = 100, Angle = double.NegativeInfinity },
            new SceneSymbol("mark-point", 40, 60) { Shape = "square", Fill = "#ff0000", Size = 100, Angle = -0.0 });

        // Act
        var items = Items(Build(scene));

        // Assert: the two texts at zero are bare text elements, the symbol at minus zero has no rotation, and nothing else is written
        Assert.Equal(3, items.Count);
        Assert.All(items.Take(2), item => Assert.IsType<SvgText>(item));
        Assert.Equal(Matrix3x2.CreateTranslation(40, 60), Assert.IsType<SvgPath>(items[2]).Transform);
    }

    /// <summary>
    ///     Creates a picture of noise that does not compress, so its PNG is about as large as its pixels.
    /// </summary>
    private sealed class NoiseResolver(int side) : IImageResolver
    {
        /// <inheritdoc />
        public Surface? Resolve(string href, int pixelWidth, int pixelHeight)
        {
            var random = new Random(184);
            var surface = new Surface(side, side);
            for (var y = 0; y < side; y++)
            {
                var row = surface.GetRowSpan(y);
                for (var x = 0; x < row.Length; x++)
                {
                    row[x] = new Rgba32((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), 255);
                }
            }

            return surface;
        }
    }

    /// <summary>
    ///     Validates the size limit of one embedded picture: a picture that is noise and large enough that its PNG as a data URI passes the longest
    ///     attribute the SVG reader accepts fails the build with the located limit error that names the limit and the item, while a smaller one
    ///     is written and reads back.
    /// </summary>
    [Fact]
    public void VegaLiteSceneSvgBuilder_Build_PictureTooLargeForAnAttribute_FailsWithTheLimit()
    {
        // Arrange: noise of 400 by 400 pixels is about 640 KB (under the limit as base64), and of 700 by 700 about 1.5 MB (over it)
        var location = new VegaLiteLocation("chart.vl.json", "/layer/0", 7, 3);
        var scene = SceneOf(new SceneImage("mark-image", "noise.png", 0, 0) { Width = 20, Height = 20, Source = location });
        using var small = new SceneImageSource(new NoiseResolver(400), 10, (_, _, _) => { });
        using var large = new SceneImageSource(new NoiseResolver(700), 10, (_, _, _) => { });

        // Act
        var written = Build(scene, images: small);
        var failure = Assert.Throws<VegaLiteRenderException>(() => Build(scene, images: large));

        // Assert
        var href = Descendants(Items(written)).OfType<SvgImage>().Single().Href!.Value.Raw;
        Assert.InRange(href.Length, 1, SceneSvgBuilder.MaxImageCharacters);
        Assert.Contains("SvgDocument.MaxAttributeLength", failure.Message, StringComparison.Ordinal);
        Assert.Contains("mark-image", failure.Message, StringComparison.Ordinal);
        Assert.Equal(location, failure.Location);
    }

    /// <summary>
    ///     Validates the size limit of all the embedded pictures together: the same picture shown again is written again, each copy carries its
    ///     data, so the copies are charged each time and a chart of many pictures fails with the located limit error that names the limit before the
    ///     document is built, instead of allocating the whole file; and the limit is that of the SVG document, so what is written reads back.
    /// </summary>
    [Fact]
    public void VegaLiteSceneSvgBuilder_Build_RepeatedPicturesPastTheDocumentSize_FailWithTheLimit()
    {
        // Arrange: one noise picture of 300 by 300 pixels is about 360 KB as base64, so the limit of 5 million characters is passed by the fifteenth copy
        var location = new VegaLiteLocation("chart.vl.json", "/layer/1", 9, 5);
        using var images = new SceneImageSource(new NoiseResolver(300), 100, (_, _, _) => { });
        var copies = Enumerable.Range(0, 40).Select(i => (SceneItem)new SceneImage("mark-image", "noise.png", i, 0) { Width = 10, Height = 10, Source = location }).ToArray();
        var few = Enumerable.Range(0, 3).Select(i => (SceneItem)new SceneImage("mark-image", "noise.png", i, 0) { Width = 10, Height = 10 }).ToArray();

        // Act
        var failure = Assert.Throws<VegaLiteRenderException>(() => Build(SceneOf(copies), images: images));
        var written = Build(SceneOf(few), images: images);

        // Assert: the three copies are written, each with its own copy of the data, and the document reads back
        var hrefs = Descendants(Items(written)).OfType<SvgImage>().Select(i => i.Href!.Value.Raw).ToList();
        Assert.Equal(3, hrefs.Count);
        Assert.Equal(hrefs[0], hrefs[2]);
        Assert.True(hrefs.Sum(h => (long)h.Length) <= SceneSvgBuilder.MaxEmbeddedCharacters);
        Assert.Contains("SvgDocument.MaxDocumentCharacters", failure.Message, StringComparison.Ordinal);
        Assert.Equal(location, failure.Location);
        var text = new VegaLiteSvgPicture(written, 200, 100).ToSvgText();
        using var reader = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text));
        Assert.Equal(3, Descendants(SvgDocument.Load(reader).Root.Children).OfType<SvgImage>().Count());
    }

    /// <summary>
    ///     Validates that a document longer than the size limit of an SVG document is not written as text: the picture refuses with the limit
    ///     error that names the limit, instead of a file the reader of this library would refuse.
    /// </summary>
    [Fact]
    public void VegaLiteSvgPicture_ToSvgText_DocumentPastTheLimit_FailsWithTheLimit()
    {
        // Arrange: a title of more than 5 million characters is not a picture of pictures, but it is a document past the limit
        var scene = SceneOf(new SceneRect("mark-bar", 0, 0, 10, 10) { Fill = "#ff0000" });
        var document = Build(scene, title: new string('t', SvgDocument.MaxDocumentCharacters + 1));
        var picture = new VegaLiteSvgPicture(document, 200, 100);

        // Act
        var failure = Assert.Throws<VegaLiteRenderException>(picture.ToSvgText);

        // Assert
        Assert.Contains("SvgDocument.MaxDocumentCharacters", failure.Message, StringComparison.Ordinal);
    }
}
