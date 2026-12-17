using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Svg;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.VegaLite.Guides;
using DemaConsulting.CanvasNet.VegaLite.Scenegraph;

namespace DemaConsulting.CanvasNet.VegaLite.Tests;

/// <summary>
///     The parity harness of the SVG export: every chart of the test corpus (the fixtures, the documentation gallery, and the charts that
///     the SVG export adds for the marks the others do not reach) is drawn the raster way, written as SVG, loaded back through the current
///     <see cref="SvgCodec"/> renderer, and the two pictures are compared pixel by pixel.
/// </summary>
/// <remarks>
///     <para>
///         <b>What the comparison proves.</b> The SVG is the same scene as the raster picture, so the shapes agree to within the arithmetic
///         of the two renderers. What may differ is how each renderer rasterizes the same outline: the raster painter fills the outline of
///         every path and of every line of text, and the SVG renderer fills a shape through its own shape code and a <c>text</c> through its
///         own text path and layout, each with float arithmetic that is not bit-identical. The comparison therefore allows a small channel
///         difference on a small fraction of the pixels: <see cref="ChannelTolerance"/> and <see cref="MaxDifferingFraction"/>.
///     </para>
///     <para>
///         <b>Same flattening.</b> The raster painter flattens curves at 0.02 pixel, the SVG renderer at the 0.25 pixel of the core path
///         filler, so a curved edge differs by up to a quarter of a pixel between the two however exact the SVG is. The scene-level theories
///         therefore paint the scene with the painter set to the tolerance of the SVG renderer
///         (<see cref="SvgRendererFlattenTolerance"/>), which leaves what the test is about (shapes, text, positions, colors, order); the
///         production picture, flattened at its own tolerance, is compared with the SVG picture by
///         <see cref="CanvasNetVegaLite_SvgExport_ProductionRasterDiffersOnlyByCurveFlattening"/>, with a bound that says what the flattening
///         can change and a count that says how few pixels it does.
///     </para>
///     <para>
///         <b>Fonts.</b> The SVG names the bundled Liberation faces first. The SVG renderer looks a named family up among the installed
///         fonts before it uses the bundled one, while the raster painter never uses installed fonts, so the SVG is drawn with the bundled
///         fonts only (<see cref="BundledFontsOnly"/>); otherwise the comparison would depend on the fonts of the host.
///     </para>
///     <para>
///         The pictures are composited over white before they are compared, so a pixel that is nearly transparent does not count for its
///         (meaningless) color channels.
///     </para>
/// </remarks>
public class VegaLiteSvgParityTests
{
    /// <summary>
    ///     The largest difference of one color channel (0 to 255, after compositing over white) that still counts as the same pixel: two
    ///     levels of rounding, as for the MathML, PlantUML, and Mermaid exports. A shape that is wrong or misplaced by even a fraction of
    ///     a pixel changes the edge pixels by tens of levels, so the tolerance cannot hide it.
    /// </summary>
    internal const int ChannelTolerance = 2;

    /// <summary>
    ///     The largest fraction of the pixels that may differ by more than <see cref="ChannelTolerance"/>: a tenth of a percent, as for the
    ///     other exports (see <see cref="CanvasNetVegaLite_ParityHarness_DetectsAPictureShiftedByOnePixel"/> for what it still catches).
    /// </summary>
    internal const double MaxDifferingFraction = 0.001;

    /// <summary>The curve flattening tolerance, in pixels, of the SVG renderer (the default of the core path filler).</summary>
    internal const float SvgRendererFlattenTolerance = 0.25f;

    /// <summary>The smallest side, in device pixels, of a picture of an image mark whose edge ring is left out of the comparison (see <see cref="IsRingPixel"/>).</summary>
    internal const double MinRingBoxSide = 3;

    /// <summary>
    ///     The largest channel difference between the production raster picture and the picture drawn from the SVG, which differ in how
    ///     finely they flatten curves: half the range, because a curve of a hairline stroke has two edges that each move by up to a quarter
    ///     of a pixel (the deviation of a curve from its polyline is at most 0.25 pixel).
    /// </summary>
    internal const int ProductionChannelBound = 128;

    /// <summary>The largest fraction of the pixels of the production picture that may differ from the SVG picture.</summary>
    internal const double ProductionMaxDifferingFraction = 0.05;

    /// <summary>
    ///     The options with which the parity harness draws an SVG: the fonts of the host are not used (see the remarks of the class).
    /// </summary>
    internal static readonly SvgLoadOptions BundledFontsOnly = new() { UseSystemFonts = false };

    /// <summary>The corpus folders below the test assembly, each with how many charts it holds.</summary>
    private static readonly (string Folder, int Count)[] CorpusFolders =
    [
        ("Fixtures", 24),
        ("Gallery", 18),
    ];

    /// <summary>
    ///     A resolver that hands out a solid picture of the requested size for every link, so the charts of the corpus that show pictures are
    ///     drawn with them by both outputs.
    /// </summary>
    private sealed class SolidResolver : IImageResolver
    {
        /// <inheritdoc />
        public Surface? Resolve(string href, int pixelWidth, int pixelHeight)
        {
            var surface = new Surface(pixelWidth, pixelHeight);
            surface.Clear(new Rgba32(0x2a, 0x9d, 0x8f, 255));
            return surface;
        }
    }

    /// <summary>
    ///     Gets the charts of the corpus, for the theories.
    /// </summary>
    /// <returns>The folder (or <c>Inline</c>) and the file name (or the name) of each chart.</returns>
    public static TheoryData<string, string> Corpus()
    {
        var data = new TheoryData<string, string>();
        foreach (var (folder, name) in CorpusEntries())
        {
            data.Add(folder, name);
        }

        return data;
    }

    /// <summary>
    ///     Enumerates the charts of the corpus in order: the fixtures, the gallery, then the inline charts.
    /// </summary>
    /// <returns>The folder and the name of each chart.</returns>
    internal static IEnumerable<(string Folder, string Name)> CorpusEntries()
    {
        foreach (var (folder, _) in CorpusFolders)
        {
            foreach (var path in Directory.GetFiles(Path.Join(AppContext.BaseDirectory, folder), "*.vl.json").Order(StringComparer.Ordinal))
            {
                yield return (folder, Path.GetFileName(path));
            }
        }

        foreach (var (name, _) in VegaLiteSvgCharts.All)
        {
            yield return (VegaLiteSvgCharts.Folder, name);
        }
    }

    /// <summary>
    ///     Opens a chart of the corpus.
    /// </summary>
    /// <param name="folder">The folder, or <c>Inline</c>.</param>
    /// <param name="name">The file name, or the name of the inline chart.</param>
    /// <returns>The chart.</returns>
    internal static VegaLiteDocument Open(string folder, string name) =>
        folder == VegaLiteSvgCharts.Folder
            ? VegaLiteDocument.Parse(VegaLiteSvgCharts.All.Single(c => c.Name == name).Json)
            : VegaLiteDocument.Open(Path.Join(AppContext.BaseDirectory, folder, name));

    /// <summary>
    ///     Draws an SVG with the bundled fonts only (see <see cref="BundledFontsOnly"/>).
    /// </summary>
    /// <param name="stream">The SVG text.</param>
    /// <param name="width">The width of the picture.</param>
    /// <param name="height">The height of the picture.</param>
    /// <returns>The picture.</returns>
    internal static Surface LoadSvg(Stream stream, int width, int height) => SvgCodec.Load(stream, width, height, null, BundledFontsOnly);

    /// <summary>
    ///     Validates that a chart drawn from its SVG is the chart drawn onto a surface, at the natural scale.
    /// </summary>
    /// <param name="folder">The corpus folder.</param>
    /// <param name="name">The name of the chart.</param>
    [Theory]
    [MemberData(nameof(Corpus))]
    public void CanvasNetVegaLite_SvgExport_MatchesRasterAtNaturalScale(string folder, string name)
    {
        // Arrange
        var document = Open(folder, name);
        var options = new VegaLiteRenderOptions { Scale = 1, ImageResolver = new SolidResolver() };

        // Act
        using var both = RenderBoth(document, options, null);

        // Assert
        AssertParity(both, $"{folder}/{name}");
        Assert.Equal((both.Raster.Width, both.Raster.Height), (both.Svg.Width, both.Svg.Height));
    }

    /// <summary>
    ///     Validates that the parity holds at a larger scale and over a background, where the sizes and the positions take other values.
    /// </summary>
    /// <param name="folder">The corpus folder.</param>
    /// <param name="name">The name of the chart.</param>
    [Theory]
    [MemberData(nameof(Corpus))]
    public void CanvasNetVegaLite_SvgExport_MatchesRasterAtLargerScaleOverBackground(string folder, string name)
    {
        // Arrange
        var document = Open(folder, name);
        var options = new VegaLiteRenderOptions { Scale = 1.5, Background = new Rgba32(250, 240, 200, 255), ImageResolver = new SolidResolver() };

        // Act
        using var both = RenderBoth(document, options, null);

        // Assert
        AssertParity(both, $"{folder}/{name} at scale 1.5");
    }

    /// <summary>
    ///     Validates that the parity holds when the picture has an exact size that the chart is fitted into.
    /// </summary>
    /// <param name="folder">The corpus folder.</param>
    /// <param name="name">The name of the chart.</param>
    [Theory]
    [MemberData(nameof(Corpus))]
    public void CanvasNetVegaLite_SvgExport_MatchesRasterInAFittedBox(string folder, string name)
    {
        // Arrange
        var document = Open(folder, name);
        var options = new VegaLiteRenderOptions { ImageResolver = new SolidResolver() };

        // Act
        using var both = RenderBoth(document, options, (320, 240));

        // Assert
        AssertParity(both, $"{folder}/{name} in 320x240");
    }

    /// <summary>
    ///     Validates that the production raster picture (curves flattened at 0.02 pixel) differs from the picture drawn from the SVG (curves
    ///     flattened at 0.25 pixel by the SVG renderer) only by that flattening: no pixel differs by more than
    ///     <see cref="ProductionChannelBound"/> levels, and at most <see cref="ProductionMaxDifferingFraction"/> of the pixels differ at all
    ///     by more than <see cref="ChannelTolerance"/>. A misplaced shape or glyph is far outside both bounds (see
    ///     <see cref="CanvasNetVegaLite_ParityHarness_DetectsAPictureShiftedByOnePixel"/>).
    /// </summary>
    /// <param name="folder">The corpus folder.</param>
    /// <param name="name">The name of the chart.</param>
    [Theory]
    [MemberData(nameof(Corpus))]
    public void CanvasNetVegaLite_SvgExport_ProductionRasterDiffersOnlyByCurveFlattening(string folder, string name)
    {
        // Arrange
        var document = Open(folder, name);
        var options = new VegaLiteRenderOptions { Scale = 1, ImageResolver = new SolidResolver() };
        var token = TestContext.Current.CancellationToken;

        // Act
        using var production = document.Render(options, token);
        var picture = document.RenderSvg(options, token);
        using var stream = new MemoryStream(new UTF8Encoding(false).GetBytes(picture.ToSvgText()));
        using var fromSvg = LoadSvg(stream, picture.Width, picture.Height);
        var (max, differing, total) = Compare(production, fromSvg, ChannelTolerance);

        // Assert
        Assert.True(max <= ProductionChannelBound, $"{folder}/{name}: the largest channel difference is {max}");
        Assert.True(
            (double)differing / total <= ProductionMaxDifferingFraction,
            $"{folder}/{name}: {differing} of {total} pixels differ by more than {ChannelTolerance}");
    }

    /// <summary>
    ///     Validates that the SVG of the document is the SVG of the scene the layout gives, built at the placement the render of the same
    ///     options uses: the export adds nothing and drops nothing between the scene and the typed model, and the two sizes of a call (the
    ///     natural size times the scale, and a box) agree with the scene-level pictures the parity theories compare.
    /// </summary>
    /// <param name="folder">The corpus folder.</param>
    /// <param name="name">The name of the chart.</param>
    [Theory]
    [MemberData(nameof(Corpus))]
    public void CanvasNetVegaLite_SvgExport_IsTheBuildOfTheLayoutScene(string folder, string name)
    {
        // Arrange
        var document = Open(folder, name);
        var options = new VegaLiteRenderOptions { Scale = 1.5, Background = new Rgba32(250, 240, 200, 255), ImageResolver = new SolidResolver() };
        var token = TestContext.Current.CancellationToken;
        var scene = document.BuildScene(options, token);
        var (width, height, placement) = PictureOf(document, options, null, token);
        var (boxWidth, boxHeight, boxPlacement) = PictureOf(document, options, (400, 300), token);

        // Act
        var natural = document.RenderSvg(options, token);
        var boxed = document.RenderSvg(400, 300, options, token);

        // Assert
        Assert.Equal(SvgOfScene(scene, placement, width, height, options, document.Title, token).ToSvgText(), natural.ToSvgText());
        Assert.Equal(SvgOfScene(scene, boxPlacement, boxWidth, boxHeight, options, document.Title, token).ToSvgText(), boxed.ToSvgText());
    }

    /// <summary>
    ///     Validates that the corpus is not vacuous: every folder holds exactly the charts the theories are written for (an absent or emptied
    ///     folder would let every theory pass with no case), and the inline charts are the ones the harness defines, so the harness draws all
    ///     of them.
    /// </summary>
    [Fact]
    public void CanvasNetVegaLite_ParityHarness_CorpusHasEveryExpectedChart()
    {
        // Arrange and Act
        var counts = CorpusFolders.Select(c => (c.Folder, Count: Directory.GetFiles(Path.Join(AppContext.BaseDirectory, c.Folder), "*.vl.json").Length)).ToList();

        // Assert
        Assert.Equal(CorpusFolders.Select(c => (c.Folder, c.Count)), counts);
        Assert.Equal(CorpusFolders.Sum(c => c.Count) + VegaLiteSvgCharts.All.Count, CorpusEntries().Count());
        Assert.Equal(42 + VegaLiteSvgCharts.All.Count, CorpusEntries().Count());
        Assert.Equal(VegaLiteSvgCharts.All.Count, VegaLiteSvgCharts.All.Select(c => c.Name).Distinct(StringComparer.Ordinal).Count());
    }

    /// <summary>
    ///     Validates that the exception of the harness for the edges of pictures is only that: a chart with no picture has no ring, the
    ///     chart of the gallery with pictures has one ring for each of its five pictures, and the inside of a picture is compared (its pixels
    ///     are the same color in both pictures).
    /// </summary>
    [Fact]
    public void CanvasNetVegaLite_ParityHarness_ImageEdgeExceptionIsOnlyTheRingOfThePictures()
    {
        // Arrange and Act
        using var none = RenderBoth(Open("Fixtures", "bar-inline.vl.json"), new VegaLiteRenderOptions { Scale = 1 }, null);
        using var pictures = RenderBoth(Open("Gallery", "14-image-marks.vl.json"), new VegaLiteRenderOptions { Scale = 1, ImageResolver = new SolidResolver() }, null);
        var left = (int)Math.Ceiling(pictures.ImageBoxes[0].Left) + 2;
        var top = (int)Math.Ceiling(pictures.ImageBoxes[0].Top) + 2;
        var skipped = Enumerable.Range(0, pictures.Raster.Height).Sum(y => Enumerable.Range(0, pictures.Raster.Width).Count(x => InEdgeBand(pictures.ImageBoxes, x, y)));

        // Assert: no pictures, no exception; five pictures of about 32 by 32 pixels, each with a ring one pixel wide and about 4 * 32 pixels long
        Assert.Empty(none.ImageBoxes);
        Assert.Equal(5, pictures.ImageBoxes.Count);
        Assert.InRange(skipped, 5 * 4 * 10, 5 * 4 * 45);
        Assert.False(InEdgeBand(pictures.ImageBoxes, left, top));
        Assert.Equal(pictures.Raster[left, top], pictures.FromSvg[left, top]);
        Assert.Equal(new Rgba32(0x2a, 0x9d, 0x8f, 255), pictures.FromSvg[left, top]);
    }

    /// <summary>
    ///     Validates that a scene built by hand, which holds what no chart of the corpus draws (a gradient on every kind of item, nested and
    ///     fractional clips, text of several lines and of every alignment with a stroke, a pixelated picture, an item of a group with an opacity,
    ///     a closed path), is drawn the same by the two outputs at a scale and fitted into a box.
    /// </summary>
    /// <param name="scale">The scale of the placement.</param>
    [Theory]
    [InlineData(1.0)]
    [InlineData(2.5)]
    public void CanvasNetVegaLite_SvgExport_MatchesRasterForAHandBuiltScene(double scale)
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        var options = new VegaLiteRenderOptions { ImageResolver = new SolidResolver() };
        var scene = HandBuiltScene();

        // Act
        using var natural = RenderBoth(scene, ScenePlacement.Uniform(scale), (int)Math.Ceiling(scene.Width * scale), (int)Math.Ceiling(scene.Height * scale), options, token);
        using var fitted = RenderBoth(scene, ScenePlacement.Fit(scene.Width, scene.Height, 250, 400), 250, 400, options, token);

        // Assert
        AssertParity(natural, $"the hand-built scene at scale {scale}");
        AssertParity(fitted, "the hand-built scene in 250x400");
    }

    /// <summary>
    ///     Validates that the corpus is not vacuous in what it draws: the charts alone reach every kind of scene item, a gradient, a clip, rotated
    ///     text, dashes, corner radii of both kinds, commands, circle symbols and other symbols that rotate, translucent items, truncated
    ///     text, and caps and joins; and the hand-built scene adds the rest (paths of points, a closed path, text of several lines and with a stroke, the
    ///     picture that is not smoothed, and the opacity of a group).
    /// </summary>
    [Fact]
    public void CanvasNetVegaLite_ParityHarness_CorpusReachesEveryKindOfSceneItemAndPaint()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        var options = new VegaLiteRenderOptions { ImageResolver = new SolidResolver() };

        // Act
        var fromCharts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (folder, name) in CorpusEntries())
        {
            fromCharts.UnionWith(Kinds(Open(folder, name).BuildScene(options, token)));
        }

        var fromHand = Kinds(HandBuiltScene());

        // Assert
        string[] charts =
        [
            nameof(SceneGroup), nameof(SceneRect), nameof(SceneRule), nameof(ScenePath), nameof(SceneArc), nameof(SceneTrail), nameof(SceneSymbol), nameof(SceneText), nameof(SceneImage),
            "gradient", "clip", "rotated-text", "dash", "corner-radius", "corner-radii", "commands", "symbol-circle", "symbol-other", "symbol-rotated", "translucent", "truncated-text", "cap", "join",
        ];
        string[] hand = ["points", "closed", "multi-line-text", "pixelated-picture", "group-opacity", "text-stroke"];
        Assert.All(charts, kind => Assert.Contains(kind, fromCharts));
        Assert.All(hand, kind => Assert.Contains(kind, fromHand));
    }

    /// <summary>
    ///     Describes what a scene draws: the kinds of its items and the paints and strokes they use.
    /// </summary>
    /// <param name="scene">The scene.</param>
    /// <returns>The names of what the scene holds.</returns>
    private static HashSet<string> Kinds(Scene scene)
    {
        var kinds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in scene.Enumerate().Select(e => e.Item))
        {
            kinds.Add(item.GetType().Name);
            AddIf(kinds, "gradient", item.FillGradient is not null);
            AddIf(kinds, "dash", item.StrokeDash is { Count: > 0 });
            AddIf(kinds, "translucent", item.Opacity < 1 || item.FillOpacity < 1 || item.StrokeOpacity < 1);
            AddIf(kinds, "cap", item.StrokeCap is not null);
            AddIf(kinds, "join", item.StrokeJoin is not null);
            switch (item)
            {
                case SceneGroup group:
                    AddIf(kinds, "clip", group.Clip is not null);
                    AddIf(kinds, "corner-radius", group.CornerRadius > 0);
                    AddIf(kinds, "group-opacity", group.Opacity < 1);
                    break;
                case SceneRect rect:
                    AddIf(kinds, "corner-radius", rect.CornerRadius > 0);
                    AddIf(kinds, "corner-radii", rect.CornerRadii is not null);
                    break;
                case ScenePath path:
                    AddIf(kinds, "commands", path.Segments.Count > 0);
                    AddIf(kinds, "points", path.Points.Count > 0);
                    AddIf(kinds, "closed", path.Closed);
                    break;
                case SceneSymbol symbol:
                    AddIf(kinds, "symbol-circle", symbol.Shape == "circle");
                    AddIf(kinds, "symbol-other", symbol.Shape != "circle");
                    AddIf(kinds, "symbol-rotated", symbol.Angle != 0);
                    break;
                case SceneText text:
                    AddIf(kinds, "rotated-text", text.Angle != 0);
                    AddIf(kinds, "truncated-text", text.Limit > 0 && text.Lines.Any(line => new TextMeasurer().TextValue(line, new TextFont(text.FontFamily, text.FontSize, text.FontWeight, text.FontStyle), text.Limit, text.Ellipsis) != line.Trim()));
                    AddIf(kinds, "multi-line-text", text.Lines.Count > 1);
                    AddIf(kinds, "text-stroke", !CssPaint.IsNone(text.Stroke));
                    break;
                case SceneImage image:
                    AddIf(kinds, "pixelated-picture", !image.Smooth);
                    break;
                default:
                    break;
            }
        }

        return kinds;
    }

    /// <summary>
    ///     Adds a name to a set when a condition holds.
    /// </summary>
    /// <param name="kinds">The set.</param>
    /// <param name="kind">The name.</param>
    /// <param name="condition">The condition.</param>
    private static void AddIf(HashSet<string> kinds, string kind, bool condition)
    {
        if (condition)
        {
            kinds.Add(kind);
        }
    }

    /// <summary>
    ///     Creates the scene built by hand: every kind of item, with gradients, clips (nested and on fractional edges), dashes, caps, joins,
    ///     opacities, text of every alignment, several lines, a rotation, a limit and a stroke, and the pictures of an image mark.
    /// </summary>
    /// <returns>The scene, 300 by 220 pixels, with a background.</returns>
    private static Scene HandBuiltScene()
    {
        var gradient = new SceneGradient(0, 0, 1, 0, [new SceneGradientStop(0, "#e45756"), new SceneGradientStop(0.4, "#f2cf5b"), new SceneGradientStop(1, "#4c78a8")]);
        SceneItem[] inner =
        [
            new SceneRect("mark-rect", 0, 0, 260, 180) { FillGradient = gradient, FillOpacity = 0.8 },
            new SceneRect("mark-bar", 10, 10, 50, 30) { Fill = "#54a24b", Stroke = "#1b4332", StrokeWidth = 2, CornerRadii = new SceneCornerRadii(10, 0, 20, 5), StrokeDash = [5, 3], StrokeCap = "round" },
            new SceneRule("mark-rule", 70, 15, 140, 40) { Stroke = "#222222", StrokeWidth = 3, StrokeDash = [8, 4, 2], StrokeDashOffset = 3, StrokeCap = "square" },
            new ScenePath("mark-line", [new ScenePoint(10, 60), new ScenePoint(40, 90), new ScenePoint(70, 55), new ScenePoint(100, 85)]) { Stroke = "#b279a2", StrokeWidth = 4, StrokeJoin = "round", StrokeCap = "round", Opacity = 0.7 },
            new ScenePath("mark-area", [new ScenePoint(110, 60), new ScenePoint(160, 60), new ScenePoint(135, 100)]) { Closed = true, Fill = "#f58518", Stroke = "#7f3f00", StrokeMiterLimit = 1.5, StrokeWidth = 3 },
            new ScenePath(
                "mark-line",
                [
                    ScenePathSegment.Move(170, 60),
                    ScenePathSegment.Cubic(190, 30, 210, 100, 230, 60),
                    ScenePathSegment.Line(230, 100),
                    ScenePathSegment.Close(),
                    ScenePathSegment.Line(200, 110),
                ])
            { Fill = "#72b7b2", Stroke = "#264653", StrokeJoin = "bevel", StrokeWidth = 2 },
            new SceneArc("mark-arc", 60, 135) { InnerRadius = 12, OuterRadius = 35, StartAngle = 0.4, EndAngle = 4.2, PadAngle = 0.05, CornerRadius = 3, FillGradient = SceneGradient.Vertical([new SceneGradientStop(0, "#ffffff"), new SceneGradientStop(1, "#7a1f5c")]), Stroke = "#444444", StrokeDash = [3, 2] },
            new SceneTrail("mark-trail", [[new SceneTrailPoint(110, 150, 6), new SceneTrailPoint(140, 120, 14), new SceneTrailPoint(170, 160, 8), new SceneTrailPoint(200, 140, 3)]]) { Fill = "#5a3d9a", FillOpacity = 0.5, Stroke = "#222222", StrokeOpacity = 0.5, StrokeWidth = 1.5 },
            new SceneSymbol("mark-point", 230, 140) { Shape = "cross", Size = 400, Angle = 45, FillGradient = SceneGradient.Horizontal([new SceneGradientStop(0, "#ff0000"), new SceneGradientStop(1, "#0000ff")]) },
            new SceneSymbol("mark-point", 235, 100) { Shape = "triangle-up", Size = 200, Fill = "#9d755d", Stroke = "#000000" },
            new SceneSymbol("mark-point", 215, 165) { Shape = "M-1,-1 L1,0 L-1,1 Z", Size = 150, Fill = "#bab0ac" },
            new SceneSymbol("mark-point", 250, 165) { Size = 120, Fill = "#ff9da6", Stroke = "#000000", StrokeWidth = 1.5, Opacity = 0.8 },
            new SceneText("axis-label", 130, 20, ["Three lines", "of centered", "text"]) { Fill = "#111111", FontSize = 11, Align = "center", Baseline = "middle", LineHeight = 14 },
            new SceneText("axis-title", 20, 130, ["Rotated and right"]) { Fill = "#111111", FontSize = 12, Align = "right", Angle = -30, FontWeight = "bold", Stroke = "#ff0000", StrokeWidth = 1 },
            new SceneText("title-text", 150, 175, ["A long title that is truncated"]) { Fill = "#7a1f5c", FillOpacity = 0.6, FontSize = 12, Limit = 90, FontFamily = "Georgia, serif", FontStyle = "italic" },
            new SceneText("mark-text", 100, 100, ["monospace"]) { Fill = "#000000", FontSize = 10, FontFamily = "Courier New", Baseline = "bottom" },
            new SceneGroup("nested", 5.5, 100.25) { Clip = new SceneClip(0.25, 0.5, 40.5, 20.75), Children = [new SceneRect("mark-bar", -5, -5, 80, 60) { Fill = "#3366cc" }] },
            new SceneImage("mark-image", "badge", 180, 10) { Width = 30, Height = 20 },
            new SceneImage("mark-image", "badge", 220, 10) { Width = 30, Height = 20, Aspect = false, Smooth = false, Opacity = 0.7 },
        ];
        return new Scene(
            300,
            220,
            "#fffdf5",
            new SceneGroup("root", 0, 0)
            {
                Children =
                [
                    new SceneGroup("view", 20, 20) { Width = 260, Height = 180, Fill = "#f0f4ff", Stroke = "#336699", CornerRadius = 8, Opacity = 0.5, Clip = new SceneClip(0, 0, 260, 180), Children = inner },
                ],
            });
    }

    /// <summary>
    ///     Validates that the harness is not vacuous: the same picture moved by one pixel is far outside the tolerance.
    /// </summary>
    [Fact]
    public void CanvasNetVegaLite_ParityHarness_DetectsAPictureShiftedByOnePixel()
    {
        // Arrange
        var document = Open("Fixtures", "bar-inline.vl.json");
        using var both = RenderBoth(document, new VegaLiteRenderOptions { Scale = 1 }, null);
        using var shifted = new Surface(both.Raster.Width, both.Raster.Height);

        // Act
        for (var y = 0; y < both.FromSvg.Height; y++)
        {
            both.FromSvg.GetRowSpan(y)[..^1].CopyTo(shifted.GetRowSpan(y)[1..]);
        }

        var (_, differing, total) = Compare(both.Raster, shifted, ChannelTolerance);

        // Assert
        Assert.True((double)differing / total > 10 * MaxDifferingFraction, $"{differing} of {total} pixels differ");
    }

    /// <summary>
    ///     Renders the scene of a chart onto a surface, and again from its SVG through the SVG renderer.
    /// </summary>
    /// <remarks>
    ///     Both pictures are built from one scene, so the comparison is of the two outputs and not of two layouts. The raster painter flattens
    ///     curves at the tolerance of the SVG renderer (see the remarks of the class). The full path of the export, through the document, is
    ///     compared with the production picture by <see cref="CanvasNetVegaLite_SvgExport_ProductionRasterDiffersOnlyByCurveFlattening"/> and
    ///     with this scene-level build by <see cref="CanvasNetVegaLite_SvgExport_IsTheBuildOfTheLayoutScene"/>.
    /// </remarks>
    /// <param name="document">The chart.</param>
    /// <param name="options">The render options.</param>
    /// <param name="box">The exact picture size, or null for the natural size.</param>
    /// <returns>The raster picture, the picture rendered from the SVG, and the SVG picture.</returns>
    internal static BothPictures RenderBoth(VegaLiteDocument document, VegaLiteRenderOptions options, (int Width, int Height)? box)
    {
        var token = TestContext.Current.CancellationToken;
        var scene = document.BuildScene(options, token);
        var (width, height, placement) = PictureOf(document, options, box, token);
        return RenderBoth(scene, placement, width, height, options, token);
    }

    /// <summary>
    ///     Renders a scene onto a surface, and again from its SVG through the SVG renderer.
    /// </summary>
    /// <param name="scene">The scene.</param>
    /// <param name="placement">The placement.</param>
    /// <param name="width">The width of the picture.</param>
    /// <param name="height">The height of the picture.</param>
    /// <param name="options">The render options, which hold the resolver and the limits.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The pictures; the caller disposes them.</returns>
    internal static BothPictures RenderBoth(Scene scene, ScenePlacement placement, int width, int height, VegaLiteRenderOptions options, CancellationToken token)
    {
        using var images = new SceneImageSource(options.ImageResolver, options.Limits.MaxImages, (_, _, _) => { });
        var drawn = new Dictionary<SceneImage, SceneBounds>(ReferenceEqualityComparer.Instance);
        var painter = new ScenePainter(new TextMeasurer(options.Fonts), images, options.Limits.MaxPaintedPixels) { FlattenTolerance = SvgRendererFlattenTolerance, DrawnImages = drawn };
        var raster = painter.Paint(scene, width, height, placement, token);
        try
        {
            var picture = SvgOfScene(scene, placement, width, height, options, null, token);
            using var stream = new MemoryStream(new UTF8Encoding(false).GetBytes(picture.ToSvgText()));
            return new BothPictures(raster, LoadSvg(stream, picture.Width, picture.Height), picture, DeviceImageBoxes(scene, drawn, placement));
        }
        catch
        {
            raster.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     Gets the boxes in device pixels that the painter drew the pictures of a scene in.
    /// </summary>
    /// <param name="scene">The scene.</param>
    /// <param name="drawn">The boxes the painter drew the pictures in, in the units of their groups.</param>
    /// <param name="placement">The placement.</param>
    /// <returns>The left, top, right, and bottom edges of each picture, in drawing order.</returns>
    private static List<(double Left, double Top, double Right, double Bottom)> DeviceImageBoxes(Scene scene, Dictionary<SceneImage, SceneBounds> drawn, ScenePlacement placement)
    {
        var boxes = new List<(double Left, double Top, double Right, double Bottom)>();
        foreach (var entry in scene.Enumerate())
        {
            if (entry.Item is SceneImage image && drawn.TryGetValue(image, out var box))
            {
                boxes.Add((
                    ((box.X1 + entry.OffsetX) * placement.Scale) + placement.OffsetX,
                    ((box.Y1 + entry.OffsetY) * placement.Scale) + placement.OffsetY,
                    ((box.X2 + entry.OffsetX) * placement.Scale) + placement.OffsetX,
                    ((box.Y2 + entry.OffsetY) * placement.Scale) + placement.OffsetY));
            }
        }

        return boxes;
    }

    /// <summary>
    ///     Gets the size and the placement the render of the same options gives a chart: the natural size times the scale, or the chart
    ///     fitted into the box.
    /// </summary>
    /// <param name="document">The chart.</param>
    /// <param name="options">The render options.</param>
    /// <param name="box">The exact picture size, or null for the natural size.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The width, the height, and the placement.</returns>
    internal static (int Width, int Height, ScenePlacement Placement) PictureOf(VegaLiteDocument document, VegaLiteRenderOptions options, (int Width, int Height)? box, CancellationToken token)
    {
        if (box is { } fit)
        {
            var natural = document.Measure(new VegaLiteRenderOptions { Scale = 1, Parameters = options.Parameters, Limits = options.Limits }, token);
            return (fit.Width, fit.Height, ScenePlacement.Fit(natural.Width, natural.Height, fit.Width, fit.Height));
        }

        var size = document.Measure(options, token);
        return (size.Width, size.Height, ScenePlacement.Uniform(options.Scale));
    }

    /// <summary>
    ///     Builds the SVG picture of a scene the way <see cref="VegaLiteDocument"/> does for its export, from the scene.
    /// </summary>
    /// <param name="scene">The scene.</param>
    /// <param name="placement">The placement.</param>
    /// <param name="width">The width of the picture.</param>
    /// <param name="height">The height of the picture.</param>
    /// <param name="options">The render options, which hold the resolver and the limits.</param>
    /// <param name="title">The title, or null.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The picture.</returns>
    internal static VegaLiteSvgPicture SvgOfScene(Scene scene, ScenePlacement placement, int width, int height, VegaLiteRenderOptions options, string? title, CancellationToken token)
    {
        var sink = new VegaLiteReportSink(options.Limits.MaxDiagnostics, false);
        using var images = new SceneImageSource(options.ImageResolver, options.Limits.MaxImages, (message, location, key) => sink.Warn(message, location, key));
        var document = SceneSvgBuilder.Build(scene, placement, width, height, title, new TextMeasurer(options.Fonts), images, options.Limits.MaxPaintedPixels, sink, token);
        return new VegaLiteSvgPicture(document, width, height);
    }

    /// <summary>
    ///     Asserts that the two pictures of a scene agree within the tolerance, leaving out the one pixel ring around the edge of every picture
    ///     of an image mark that is cut by a pixel boundary (see <see cref="InEdgeBand"/>).
    /// </summary>
    /// <param name="pictures">The two pictures.</param>
    /// <param name="what">What is compared, for the message.</param>
    internal static void AssertParity(BothPictures pictures, string what)
    {
        var (expected, actual) = (pictures.Raster, pictures.FromSvg);
        Assert.Equal((expected.Width, expected.Height), (actual.Width, actual.Height));
        var (max, differing, total) = Compare(expected, actual, ChannelTolerance, pictures.ImageBoxes);
        var fraction = (double)differing / total;
        Assert.True(
            fraction <= MaxDifferingFraction,
            $"{what}: {differing} of {total} pixels ({fraction:P3}) differ by more than {ChannelTolerance}; the largest channel difference is {max}");
    }

    /// <summary>
    ///     Compares two pictures after compositing them over white.
    /// </summary>
    /// <param name="a">The first picture.</param>
    /// <param name="b">The second picture, of the same size.</param>
    /// <param name="tolerance">The largest channel difference that counts as the same pixel.</param>
    /// <param name="imageBoxes">The device boxes of the pictures of image marks, whose edge pixels are left out; null or empty for none.</param>
    /// <returns>The largest channel difference, the number of pixels that differ by more than the tolerance, and the number of pixels (the ones left out are not counted).</returns>
    internal static (int Max, int Differing, int Total) Compare(Surface a, Surface b, int tolerance, IReadOnlyList<(double Left, double Top, double Right, double Bottom)>? imageBoxes = null)
    {
        var max = 0;
        var differing = 0;
        var total = 0;
        for (var y = 0; y < a.Height; y++)
        {
            var rowA = a.GetRowSpan(y);
            var rowB = b.GetRowSpan(y);
            for (var x = 0; x < rowA.Length; x++)
            {
                if (imageBoxes is { Count: > 0 } && InEdgeBand(imageBoxes, x, y))
                {
                    continue;
                }

                total++;
                var worst = Math.Max(
                    Math.Max(Math.Abs(OverWhite(rowA[x].R, rowA[x].A) - OverWhite(rowB[x].R, rowB[x].A)), Math.Abs(OverWhite(rowA[x].G, rowA[x].A) - OverWhite(rowB[x].G, rowB[x].A))),
                    Math.Abs(OverWhite(rowA[x].B, rowA[x].A) - OverWhite(rowB[x].B, rowB[x].A)));
                max = Math.Max(max, worst);
                if (worst > tolerance)
                {
                    differing++;
                }
            }
        }

        return (max, differing, total);
    }

    /// <summary>
    ///     Determines whether a pixel lies in the one pixel ring around the edge of a picture: the exception of the harness.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The raster painter draws the box of a picture, which lies on fractional pixels, with anti-aliased edges (the pixels at the edge
    ///         take their share of the picture), and the SVG renderer draws an <c>image</c> into the whole pixels of its box, with no
    ///         partial coverage at the edge (a documented rule of its image code: the region "is" the placement rectangle converted to pixel
    ///         space). So the pixels at the edge of a picture differ by up to the share of the picture they cover, whatever the SVG says,
    ///         and the SVG is right: it holds the exact box, which a browser draws with anti-aliased edges as the painter does.
    ///     </para>
    ///     <para>
    ///         The ring is the one layer of pixels that the boundary of the box cuts (<see cref="IsRingPixel"/>), not the pixels beside it.
    ///         The exception is this ring and nothing else: the inside of every picture, its place, and everything else of the chart are
    ///         compared as for every other chart, and a chart that has no picture has no ring (see
    ///         <see cref="CanvasNetVegaLite_ParityHarness_ImageEdgeExceptionIsOnlyTheRingOfThePictures"/>).
    ///     </para>
    /// </remarks>
    /// <param name="boxes">The device boxes of the pictures.</param>
    /// <param name="x">The column of the pixel.</param>
    /// <param name="y">The row of the pixel.</param>
    /// <returns><see langword="true"/> when the pixel is within one pixel of the boundary of a box.</returns>
    internal static bool InEdgeBand(IReadOnlyList<(double Left, double Top, double Right, double Bottom)> boxes, int x, int y) =>
        boxes.Any(b => IsRingPixel(b, x, y));

    /// <summary>
    ///     Determines whether a pixel is in the ring of one box: the layer of pixels that the boundary of the box cuts, and only where it cuts them.
    /// </summary>
    /// <remarks>
    ///     A side of the box that lies on a whole pixel cuts no pixel, so both renderers draw it the same and it has no ring (the pixels of
    ///     that side are compared); a side that lies between pixels has the one layer of pixels that it partly covers. A box that is narrower or
    ///     lower than <see cref="MinRingBoxSide"/> pixels has no ring at all: its pixels are all edge, so an exception would hide the whole
    ///     picture, and it is compared strictly. The pixel one step outside the ring, or one step inside it, is never in it.
    /// </remarks>
    /// <param name="box">The device box.</param>
    /// <param name="x">The column of the pixel.</param>
    /// <param name="y">The row of the pixel.</param>
    /// <returns><see langword="true"/> when the pixel is in the ring of the box.</returns>
    internal static bool IsRingPixel((double Left, double Top, double Right, double Bottom) box, int x, int y)
    {
        if (box.Right - box.Left < MinRingBoxSide || box.Bottom - box.Top < MinRingBoxSide)
        {
            return false;
        }

        var left = (int)Math.Floor(box.Left);
        var top = (int)Math.Floor(box.Top);
        var right = (int)Math.Ceiling(box.Right) - 1;
        var bottom = (int)Math.Ceiling(box.Bottom) - 1;
        if (x < left || x > right || y < top || y > bottom)
        {
            return false;
        }

        return (x == left && IsCut(box.Left))
            || (x == right && IsCut(box.Right))
            || (y == top && IsCut(box.Top))
            || (y == bottom && IsCut(box.Bottom));
    }

    /// <summary>
    ///     Determines whether a coordinate lies between two pixels (so that the pixel it is in is only partly covered).
    /// </summary>
    /// <param name="edge">The coordinate in device pixels.</param>
    /// <returns><see langword="true"/> when the coordinate is not (within rounding) a whole number.</returns>
    private static bool IsCut(double edge) => Math.Abs(edge - Math.Round(edge)) > 1e-6;

    /// <summary>
    ///     The two pictures of one scene, and where the pictures of its image marks are.
    /// </summary>
    /// <param name="Raster">The picture the raster painter draws.</param>
    /// <param name="FromSvg">The picture the SVG renderer draws from the SVG.</param>
    /// <param name="Svg">The SVG picture.</param>
    /// <param name="ImageBoxes">The device boxes of the pictures of image marks.</param>
    internal sealed record BothPictures(Surface Raster, Surface FromSvg, VegaLiteSvgPicture Svg, IReadOnlyList<(double Left, double Top, double Right, double Bottom)> ImageBoxes) : IDisposable
    {
        /// <inheritdoc/>
        public void Dispose()
        {
            Raster.Dispose();
            FromSvg.Dispose();
        }
    }

    /// <summary>
    ///     Composites a color channel over white.
    /// </summary>
    /// <param name="channel">The channel value of a straight-alpha pixel.</param>
    /// <param name="alpha">The alpha of the pixel.</param>
    /// <returns>The channel value over white.</returns>
    private static int OverWhite(byte channel, byte alpha) => ((channel * alpha) + (255 * (255 - alpha)) + 127) / 255;

    /// <summary>
    ///     Validates that the ring of the exception is exactly the layer of pixels the boundary of a picture cuts: the pixels of the left, right,
    ///     top, and bottom layers of a picture with fractional edges are in it; the pixel one step outside, one step inside, and the inside are
    ///     not; a side that lies on a whole pixel has no ring; and a picture narrower or lower than <see cref="MinRingBoxSide"/> has none at all.
    /// </summary>
    [Fact]
    public void CanvasNetVegaLite_ParityHarness_RingIsExactlyTheCutBoundaryLayer()
    {
        // Arrange: pixels 10 to 42 by 20 to 52 are cut (the box is 10.4 to 42.4 by 20.5 to 52.5)
        (double, double, double, double) box = (10.4, 20.5, 42.4, 52.5);
        (double, double, double, double) whole = (10, 20, 42, 52);
        (double, double, double, double) tiny = (10.5, 10.5, 12.5, 12.5);
        (double, double, double, double) thin = (10.5, 10.5, 40.5, 12.4);

        // Act and Assert: the four layers
        Assert.All(new[] { (10, 30), (42, 30), (25, 20), (25, 52), (10, 20), (42, 52) }, p => Assert.True(IsRingPixel(box, p.Item1, p.Item2), $"{p} is in the ring"));

        // Assert: one step outside, one step inside, and the inside are not in the ring
        Assert.All(
            new[] { (9, 30), (43, 30), (25, 19), (25, 53), (11, 30), (41, 30), (25, 21), (25, 51), (25, 35), (9, 19), (43, 53) },
            p => Assert.False(IsRingPixel(box, p.Item1, p.Item2), $"{p} is not in the ring"));

        // Assert: a box on whole pixels is not cut, so it has no ring; a box under the least side has no ring
        Assert.All(new[] { (10, 30), (41, 30), (25, 20), (25, 51), (9, 30) }, p => Assert.False(IsRingPixel(whole, p.Item1, p.Item2)));
        Assert.All(new[] { (10, 10), (11, 11), (12, 12), (9, 9) }, p => Assert.False(IsRingPixel(tiny, p.Item1, p.Item2)));
        Assert.All(new[] { (10, 10), (25, 11), (40, 11) }, p => Assert.False(IsRingPixel(thin, p.Item1, p.Item2)));
        Assert.True(InEdgeBand([box], 10, 30));
        Assert.False(InEdgeBand([box], 9, 30));
    }

    /// <summary>
    ///     Validates that the comparison counts a difference one pixel outside the ring of a picture (and inside it, and beside an adjacent
    ///     picture, and in a picture too small to have a ring), and leaves out only the difference in the ring: the harness cannot pass a chart
    ///     whose content next to a picture is wrong.
    /// </summary>
    [Fact]
    public void CanvasNetVegaLite_ParityHarness_DifferenceOutsideTheRingIsCounted()
    {
        // Arrange: a picture with its box at 10.4 to 42.4 by 20.5 to 52.5, a second one adjacent to it, and a tiny one
        (double, double, double, double) box = (10.4, 20.5, 42.4, 52.5);
        (double, double, double, double) adjacentBox = (42.4, 20.5, 74.4, 52.5);
        (double, double, double, double) tiny = (80.5, 10.5, 82.5, 12.5);
        List<(double Left, double Top, double Right, double Bottom)> boxes = [box, adjacentBox, tiny];
        var white = new Rgba32(255, 255, 255, 255);
        var black = new Rgba32(0, 0, 0, 255);

        // Act: the count of a picture that differs from a white one at one pixel
        (int Differing, int Total) Count(int x, int y)
        {
            using var a = new Surface(100, 60);
            using var b = new Surface(100, 60);
            a.Clear(white);
            b.Clear(white);
            b.GetRowSpan(y)[x] = black;
            var (_, differing, total) = Compare(a, b, ChannelTolerance, boxes);
            return (differing, total);
        }

        var inRing = Count(10, 30);
        var outside = Count(9, 30);
        var inside = Count(11, 30);
        var inTheMiddle = Count(25, 35);
        var inTheTiny = Count(81, 11);
        var seamRing = Count(42, 30);
        var beside = Count(43, 30);
        using var one = new Surface(100, 60);
        using var two = new Surface(100, 60);
        var plain = Compare(one, two, ChannelTolerance);

        // Assert: in the ring nothing counts (and the pixel is not counted); everywhere else the difference does
        Assert.Equal(0, inRing.Differing);
        Assert.Equal(0, seamRing.Differing);
        Assert.Equal(1, outside.Differing);
        Assert.Equal(1, inside.Differing);
        Assert.Equal(1, inTheMiddle.Differing);
        Assert.Equal(1, inTheTiny.Differing);
        Assert.Equal(1, beside.Differing);
        Assert.True(inRing.Total < plain.Total);
        Assert.Equal(inRing.Total, outside.Total);
    }

    /// <summary>
    ///     Validates that text and symbols at the extreme angles (a full turn either way, a hair under a right angle, a large angle) are
    ///     drawn the same by the two outputs: the angle is converted once, as the painter converts it, and not reduced modulo a turn in
    ///     another precision.
    /// </summary>
    /// <param name="degrees">The angle in degrees.</param>
    [Theory]
    [InlineData(720)]
    [InlineData(-720)]
    [InlineData(89.999)]
    [InlineData(30000.5)]
    [InlineData(-0.0)]
    public void CanvasNetVegaLite_SvgExport_MatchesRasterAtExtremeAngles(double degrees)
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        var scene = new Scene(
            160,
            100,
            "#ffffff",
            new SceneGroup("root", 0, 0)
            {
                Children =
                [
                    new SceneText("axis-title", 30, 50, ["Turned text"]) { Fill = "#111111", FontSize = 13, Angle = degrees },
                    new SceneSymbol("mark-point", 110, 30) { Shape = "triangle-up", Size = 600, Angle = degrees, Fill = "#e45756", Stroke = "#000000" },
                    new SceneSymbol("mark-point", 120, 75) { Shape = "cross", Size = 500, Angle = degrees, Fill = "#4c78a8" },
                ],
            });

        // Act
        using var both = RenderBoth(scene, ScenePlacement.Uniform(1), 160, 100, new VegaLiteRenderOptions(), token);

        // Assert
        AssertParity(both, $"the scene at {degrees} degrees");
    }
}
