using System.Numerics;
using System.Xml.Linq;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.PlantUml.Scenegraph;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.PlantUml.Tests.Scenegraph;

/// <summary>
///     Unit tests for the <c>SceneSvgBuilder</c> unit: the typed SVG model that each kind of scene item becomes (paths with
///     their fills, strokes, and dashes; text lines of styled runs; the bars of underlined and struck runs), the document
///     around them (size, view box, background, placement, title), the written SVG, the pinned font-family chains, and the
///     reports and failures of the builder.
/// </summary>
public class SceneSvgBuilderTests
{
    /// <summary>A red paint.</summary>
    private static readonly Rgba32 Red = new(255, 0, 0, 255);

    /// <summary>A black paint.</summary>
    private static readonly Rgba32 Black = new(0, 0, 0, 255);

    /// <summary>A blue paint.</summary>
    private static readonly Rgba32 Blue = new(0, 0, 255, 255);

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
    /// <returns>The document.</returns>
    private static SvgDocument Build(Scene scene, Rgba32? background = null, string? title = null, PlantUmlReportSink? sink = null) =>
        SceneSvgBuilder.Build(
            scene,
            ScenePlacement.Uniform(scene.ViewBox, 1),
            (int)scene.ViewBox.Width,
            (int)scene.ViewBox.Height,
            background,
            title,
            sink ?? new PlantUmlReportSink(100, false),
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
    /// <param name="x">The x of the start.</param>
    /// <param name="baseline">The y of the baseline.</param>
    /// <param name="runs">The runs.</param>
    /// <returns>The item.</returns>
    private static SceneText Line(double x, double baseline, params SceneTextRun[] runs) =>
        new(x, baseline, runs, new SceneRect(x, baseline - 14, runs.Sum(r => r.Width), 17)) { Role = "label" };

    /// <summary>
    ///     Validates that a filled and stroked path is one <c>path</c> with its geometry, its fill, its stroke width, the
    ///     miter limit of the painter, no dash, and its role as the class.
    /// </summary>
    [Fact]
    public void PlantUmlSceneSvgBuilder_Build_FilledAndStrokedPath_IsAPathWithPaints()
    {
        // Arrange
        var segments = SceneShapes.Rect(10, 5, 30, 20, 4);
        var scene = SceneOf(new ScenePath(segments) { Role = "participant-head", Fill = Red, Stroke = new SceneStroke(Blue, 1.5) });

        // Act
        var document = Build(scene);

        // Assert
        var path = Assert.IsType<SvgPath>(Assert.Single(Items(document)));
        Assert.Equal(new SvgPaintColor(Red), path.Style.Fill.Value);
        Assert.Equal(new SvgPaintColor(Blue), path.Style.Stroke.Value);
        Assert.Equal(1.5f, path.Style.StrokeWidth.Value.Value);
        Assert.Equal(10f, path.Style.StrokeMiterLimit.Value);
        Assert.Equal(SvgValueKind.Unspecified, path.Style.StrokeDashArray.Kind);
        Assert.Equal(new SvgPathData(Scene.ToPath(segments, 1, 0, 0)), path.D);
        Assert.Equal(["plantuml-participant-head"], path.Class.ToArray());
    }

    /// <summary>
    ///     Validates that a path with only a stroke has no fill, a path with only a fill has no stroke, and a dash pattern
    ///     is written in scene units.
    /// </summary>
    [Fact]
    public void PlantUmlSceneSvgBuilder_Build_StrokeOnlyFillOnlyAndDash_AreWrittenAsPaints()
    {
        // Arrange
        var scene = SceneOf(
            new ScenePath(SceneShapes.Line(0, 10, 50, 10)) { Role = "lifeline", Stroke = new SceneStroke(Black, 0.5) { Dash = [5, 3] } },
            new ScenePath(SceneShapes.Polygon((0, 0), (10, 0), (5, 8))) { Role = "arrow", Fill = Black });

        // Act
        var items = Items(Build(scene));

        // Assert
        var line = Assert.IsType<SvgPath>(items[0]);
        Assert.Equal(SvgPaintNone.Instance, line.Style.Fill.Value);
        Assert.Equal([SvgLength.User(5), SvgLength.User(3)], line.Style.StrokeDashArray.Value.ToArray());
        var arrow = Assert.IsType<SvgPath>(items[1]);
        Assert.Equal(new SvgPaintColor(Black), arrow.Style.Fill.Value);
        Assert.Equal(SvgValueKind.Unspecified, arrow.Style.Stroke.Kind);
    }

    /// <summary>
    ///     Validates that what the painter does not draw is not written: a transparent fill and stroke, a stroke of no
    ///     width, an empty path, and an item with a coordinate that is not finite.
    /// </summary>
    [Fact]
    public void PlantUmlSceneSvgBuilder_Build_ItemsThePainterSkips_AreNotWritten()
    {
        // Arrange
        var transparent = new Rgba32(0, 0, 0, 0);
        var scene = SceneOf(
            new ScenePath(SceneShapes.Rect(0, 0, 10, 10)) { Role = "a", Fill = transparent, Stroke = new SceneStroke(transparent, 2) },
            new ScenePath(SceneShapes.Rect(0, 0, 10, 10)) { Role = "b", Stroke = new SceneStroke(Black, 0) },
            new ScenePath([]) { Role = "c", Fill = Red },
            new ScenePath(SceneShapes.Rect(double.NaN, 0, 10, 10)) { Role = "d", Fill = Red },
            new ScenePath(SceneShapes.Rect(0, 0, 10, 10)) { Role = "e", Fill = Red });

        // Act
        var items = Items(Build(scene));

        // Assert: only the last item is drawn
        Assert.Equal(["plantuml-e"], items.Select(item => item.Class.Single()));
    }

    /// <summary>
    ///     Validates that a dash pattern that the painter draws solid (finer than a quarter pixel) is written solid.
    /// </summary>
    [Fact]
    public void PlantUmlSceneSvgBuilder_Build_TooFineDash_IsSolid()
    {
        // Arrange
        var scene = SceneOf(new ScenePath(SceneShapes.Line(0, 10, 50, 10)) { Role = "line", Stroke = new SceneStroke(Black, 1) { Dash = [0.05, 0.05] } });

        // Act
        var path = Assert.IsType<SvgPath>(Assert.Single(Items(Build(scene))));

        // Assert
        Assert.Equal(SvgValueKind.Unspecified, path.Style.StrokeDashArray.Kind);
    }

    /// <summary>
    ///     Validates that under a placement that scales the picture the dash lengths stay the raw scene units (the group
    ///     transform scales them once, with the stroke, as the painter does), and that the dashed line drawn from the SVG
    ///     has the pixels of the raster picture, so a pattern scaled twice would fail.
    /// </summary>
    [Fact]
    public void PlantUmlSceneSvgBuilder_Build_DashUnderPlacement_IsInSceneUnitsAndDrawsLikeTheRaster()
    {
        // Arrange: a dashed line and a placement of scale 2.5 with an offset
        var scene = new Scene(
            new SceneRect(0, 0, 40, 20),
            [new ScenePath(SceneShapes.Line(0, 10, 40, 10)) { Role = "line", Stroke = new SceneStroke(Black, 2) { Dash = [5, 3] } }]);
        var placement = new ScenePlacement(2.5, 3, 4);
        var token = TestContext.Current.CancellationToken;

        // Act
        var document = SceneSvgBuilder.Build(scene, placement, 110, 60, new Rgba32(255, 255, 255, 255), null, new PlantUmlReportSink(10, false), token);
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(SvgWriter.WriteToString(document)));
        using var fromSvg = DemaConsulting.CanvasNet.Svg.SvgCodec.Load(stream, 110, 60);
        var painter = new ScenePainter(new TextLayout(TextLayout.CreateFontResolver())) { FlattenTolerance = PlantUmlSvgParityTests.SvgRendererFlattenTolerance };
        using var raster = painter.Paint(scene, 110, 60, placement, new Rgba32(255, 255, 255, 255), token);

        // Assert: the dash array is the scene's, the group carries the scale, and the pictures agree
        var path = Assert.IsType<SvgPath>(Assert.Single(Items(document)));
        Assert.Equal([SvgLength.User(5), SvgLength.User(3)], path.Style.StrokeDashArray.Value.ToArray());
        Assert.Equal(2.5f, document.Root.Children.OfType<SvgGroup>().Single().Transform!.Value.M11);
        PlantUmlSvgParityTests.AssertParity(raster, fromSvg, "dashed line at scale 2.5");
    }

    /// <summary>
    ///     Validates that a title with a character that XML cannot carry is written with U+FFFD, reported once as the
    ///     missing-glyph warning, and that the writer then writes the document instead of failing.
    /// </summary>
    [Fact]
    public void PlantUmlSceneSvgBuilder_Build_TitleXmlCannotCarry_IsReplacedAndReported()
    {
        // Arrange
        var sink = new PlantUmlReportSink(10, false);
        var warnings = new List<PlantUmlDiagnostic>();

        // Act
        var document = Build(SceneOf(), title: "a\u0001b\ud800c", sink: sink);
        var text = SvgWriter.WriteToString(document);
        sink.Deliver(warnings.Add, null);

        // Assert
        Assert.Equal("a\ufffdb\ufffdc", document.Root.Extras!.Title);
        Assert.Contains("a\ufffdb\ufffdc", text, StringComparison.Ordinal);
        Assert.Equal(PlantUmlDiagnosticCodes.TextMissingGlyph, Assert.Single(warnings).Code);
    }

    /// <summary>
    ///     Validates that a line of one run is one <c>text</c> at the start of the line on its baseline, with the font
    ///     chain, size, weight, style, and fill of the run, preserving white space.
    /// </summary>
    [Fact]
    public void PlantUmlSceneSvgBuilder_Build_SingleRunLine_IsTextAtTheBaseline()
    {
        // Arrange
        var font = new SceneFont("SansSerif", 14, true, true);
        var scene = SceneOf(Line(12.5, 30.25, new SceneTextRun("Hello  world", font, Blue, 70)));

        // Act
        var text = Assert.IsType<SvgText>(Assert.Single(Items(Build(scene))));

        // Assert
        Assert.Equal(["Hello  world"], Runs(text));
        Assert.Equal([SvgLength.User(12.5f)], text.Position.X.ToArray());
        Assert.Equal([SvgLength.User(30.25f)], text.Position.Y.ToArray());
        Assert.Equal(SvgXmlSpace.Preserve, text.Space);
        Assert.Equal(new SvgPaintColor(Blue), text.Style.Fill.Value);
        Assert.Equal(SvgLength.User(14), text.Style.FontSize.Value);
        Assert.Equal(new SvgFontWeight(SvgFontWeightKind.Number, 700), text.Style.FontWeight.Value);
        Assert.Equal(SvgFontSlant.Italic, text.Style.FontStyle.Value);
        Assert.Equal(["plantuml-label"], text.Class.ToArray());
    }

    /// <summary>
    ///     Validates that a line of several runs has one <c>tspan</c> per run at the exact start the text layout measured
    ///     (the advances of the runs before it), each with its own font and color, so no consumer shaping moves a run.
    /// </summary>
    [Fact]
    public void PlantUmlSceneSvgBuilder_Build_MultiRunLine_IsTspansAtMeasuredStarts()
    {
        // Arrange
        var plain = new SceneFont("SansSerif", 14, false, false);
        var bold = new SceneFont("Monospaced", 14, true, false);
        var scene = SceneOf(Line(10, 20, new SceneTextRun("one ", plain, Black, 25.5), new SceneTextRun("two", bold, Red, 24), new SceneTextRun(" three", plain, Blue, 40)));

        // Act
        var text = Assert.IsType<SvgText>(Assert.Single(Items(Build(scene))));
        var spans = text.Content.OfType<SvgTspan>().ToList();

        // Assert
        Assert.Equal(["one ", "two", " three"], Runs(text));
        Assert.Equal([10f, 35.5f, 59.5f], spans.Select(s => s.Position.X.Single().Value));
        Assert.All(spans, s => Assert.Equal([SvgLength.User(20)], s.Position.Y.ToArray()));
        Assert.Equal([Black, Red, Blue], spans.Select(s => ((SvgPaintColor)s.Style.Fill.Value!).Color));
        Assert.Equal(SvgSceneFonts.Monospace, spans[1].Style.FontFamily.Value.ToArray());
        Assert.Equal(new SvgFontWeight(SvgFontWeightKind.Number, 700), spans[1].Style.FontWeight.Value);
        Assert.Equal(SvgXmlSpace.Preserve, text.Space);
    }

    /// <summary>
    ///     Validates that an underlined run and a struck run get a bar of the geometry the painter draws, after the text,
    ///     and that a run the painter does not draw (transparent) is neither written nor drawn but still takes its advance.
    /// </summary>
    [Fact]
    public void PlantUmlSceneSvgBuilder_Build_UnderlineStrikeAndInvisibleRun_AreBarsAndAnAdvance()
    {
        // Arrange
        var font = new SceneFont("SansSerif", 20, false, false);
        var scene = SceneOf(Line(
            5,
            30,
            new SceneTextRun("ghost", font, new Rgba32(0, 0, 0, 0), 40),
            new SceneTextRun("under", font, Black, 50) { Underline = true, Strike = true }));

        // Act
        var items = Items(Build(scene));

        // Assert: the text starts after the invisible run's advance
        var text = Assert.IsType<SvgText>(items[0]);
        Assert.Equal(["under"], Runs(text));
        Assert.Equal([SvgLength.User(45)], text.Position.X.ToArray());

        // Assert: the underline is 0.1 of the size below the baseline, the strike 0.3 above, each 0.07 of the size thick
        var underline = Assert.IsType<SvgRect>(items[1]);
        var strike = Assert.IsType<SvgRect>(items[2]);
        Assert.Equal((45f, 50f), (underline.X.Value, underline.Width.Value));
        Assert.Equal(30 + 2 - 0.7f, underline.Y.Value, 3);
        Assert.Equal(1.4f, underline.Height.Value, 3);
        Assert.Equal(30 - 6 - 0.7f, strike.Y.Value, 3);
        Assert.Equal(new SvgPaintColor(Black), underline.Style.Fill.Value);
    }

    /// <summary>
    ///     Validates the font-family chain of each bundled face as written: the bundled Liberation family first, the usual
    ///     installed equivalents, and a CSS generic family last, for the sans-serif, serif, and monospace faces and for the
    ///     PlantUML names that map to them.
    /// </summary>
    [Fact]
    public void PlantUmlSceneSvgBuilder_Families_AreTheBundledFontThenEquivalentsThenAGeneric()
    {
        // Arrange
        var sizes = new SceneFont[]
        {
            new("SansSerif", 12, false, false),
            new("Arial", 12, false, false),
            new("Unknown Font", 12, false, false),
            new("Serif", 12, false, false),
            new("Times New Roman", 12, false, false),
            new("Monospaced", 12, false, false),
            new("Courier", 12, false, false),
        };
        var scene = SceneOf([.. sizes.Select((font, i) => Line(0, 20 + i, new SceneTextRun("x", font, Black, 7)))]);

        // Act
        var document = Build(scene);
        var families = Items(document).OfType<SvgText>().Select(t => t.Style.FontFamily.Value.ToArray()).ToList();
        var written = SvgWriter.WriteToString(document);

        // Assert
        Assert.Equal(SvgSceneFonts.Sans, families[0]);
        Assert.Equal(SvgSceneFonts.Sans, families[1]);
        Assert.Equal(SvgSceneFonts.Sans, families[2]);
        Assert.Equal(SvgSceneFonts.Serif, families[3]);
        Assert.Equal(SvgSceneFonts.Serif, families[4]);
        Assert.Equal(SvgSceneFonts.Monospace, families[5]);
        Assert.Equal(SvgSceneFonts.Monospace, families[6]);
        Assert.Contains("font-family=\"'Liberation Sans', Arial, Helvetica, sans-serif\"", written, StringComparison.Ordinal);
        Assert.Contains("font-family=\"'Liberation Serif', 'Times New Roman', Times, serif\"", written, StringComparison.Ordinal);
        Assert.Contains("font-family=\"'Liberation Mono', 'Courier New', Courier, monospace\"", written, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates the document around the items: the size and view box of the picture, the title, the background as the
    ///     first rectangle (none for a transparent or absent one), and the placement as the transform of the scene group.
    /// </summary>
    [Fact]
    public void PlantUmlSceneSvgBuilder_Build_Document_HasSizeBackgroundTitleAndPlacement()
    {
        // Arrange
        var scene = SceneOf(new ScenePath(SceneShapes.Rect(0, 0, 10, 10)) { Role = "box", Fill = Red });
        var placement = new ScenePlacement(2.5, 3, -4);

        // Act
        var plain = Build(scene);
        var colored = Build(scene, Blue, "The title");
        var transparent = Build(scene, new Rgba32(1, 2, 3, 0));
        var placed = SceneSvgBuilder.Build(scene, placement, 250, 125, null, null, new PlantUmlReportSink(10, false), TestContext.Current.CancellationToken);

        // Assert: size and view box
        Assert.Equal((SvgLength.User(100), SvgLength.User(50)), (plain.Root.Width, plain.Root.Height));
        Assert.Equal(new SvgViewBox(0, 0, 100, 50), plain.Root.ViewBox);
        Assert.Null(plain.Root.Extras);

        // Assert: the background rectangle comes first with the size of the picture, the title is kept, a transparent
        // background adds nothing
        var background = Assert.IsType<SvgRect>(colored.Root.Children[0]);
        Assert.Equal((SvgLength.User(0), SvgLength.User(0), SvgLength.User(100), SvgLength.User(50)), (background.X, background.Y, background.Width, background.Height));
        Assert.Equal(new SvgPaintColor(Blue), background.Style.Fill.Value);
        Assert.Equal("The title", colored.Root.Extras!.Title);
        Assert.IsType<SvgGroup>(Assert.Single(transparent.Root.Children));

        // Assert: the identity placement has no transform, another one is the matrix of the placement
        Assert.Null(plain.Root.Children.OfType<SvgGroup>().Single().Transform);
        Assert.Equal(new Matrix3x2(2.5f, 0, 0, 2.5f, 3, -4), placed.Root.Children.OfType<SvgGroup>().Single().Transform);
    }

    /// <summary>
    ///     Validates that the written SVG is well-formed XML in the SVG namespace of the size of the picture, that reading
    ///     it back gives an equal document without findings, that writing is deterministic, and that nothing the SVG
    ///     renderer would have to resolve (a style sheet or a script) is written.
    /// </summary>
    [Fact]
    public void PlantUmlSceneSvgBuilder_Build_WrittenSvg_IsWellFormedAndRoundTrips()
    {
        // Arrange
        var font = new SceneFont("SansSerif", 14, false, false);
        var scene = SceneOf(
            new ScenePath(SceneShapes.Ellipse(50, 25, 20, 10)) { Role = "node", Fill = Red, Stroke = new SceneStroke(Black, 1) { Dash = [2, 2] } },
            Line(30, 28, new SceneTextRun("a & b <c>", font, Black, 52), new SceneTextRun(" end", font, Blue, 25)));
        var document = Build(scene, Blue, "a & b");

        // Act
        var text = SvgWriter.WriteToString(document);
        var parsed = XDocument.Parse(text);
        var reread = SvgReader.Read(text);

        // Assert
        Assert.Equal("{http://www.w3.org/2000/svg}svg", parsed.Root!.Name.ToString());
        Assert.Equal("100", parsed.Root.Attribute("width")!.Value);
        Assert.Equal("a & b", parsed.Root.Elements().First(element => element.Name.LocalName == "title").Value);
        Assert.Equal(document, reread);
        Assert.Empty(reread.Diagnostics.Items);
        Assert.Equal(text, SvgWriter.WriteToString(Build(scene, Blue, "a & b")));
        Assert.DoesNotContain("<style", text, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", text, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Validates that a character that XML cannot carry (a control character, an unpaired surrogate) is written as
    ///     U+FFFD with one missing-glyph warning, while a valid surrogate pair is kept.
    /// </summary>
    [Fact]
    public void PlantUmlSceneSvgBuilder_Build_CharacterXmlCannotCarry_IsReplacedAndReported()
    {
        // Arrange
        var font = new SceneFont("SansSerif", 14, false, false);
        var scene = SceneOf(
            Line(0, 20, new SceneTextRun("a\u0001b\ud800c", font, Black, 40)),
            Line(0, 40, new SceneTextRun("\ud83d\ude00", font, Black, 20)));
        var sink = new PlantUmlReportSink(10, false);
        var warnings = new List<PlantUmlDiagnostic>();

        // Act
        var items = Items(Build(scene, sink: sink));
        sink.Deliver(warnings.Add, null);

        // Assert
        Assert.Equal(["a\ufffdb\ufffdc"], Runs((SvgText)items[0]));
        Assert.Equal(["\ud83d\ude00"], Runs((SvgText)items[1]));
        var warning = Assert.Single(warnings);
        Assert.Equal(PlantUmlDiagnosticCodes.TextMissingGlyph, warning.Code);
    }

    /// <summary>
    ///     Validates that an item of a kind the builder has no SVG form for fails with the located render failure instead
    ///     of being dropped, and that a canceled token stops the build.
    /// </summary>
    [Fact]
    public void PlantUmlSceneSvgBuilder_Build_UnknownItemAndCanceledToken_Fail()
    {
        // Arrange
        var scene = SceneOf(new UnknownItem { Role = "mystery" });
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        // Act
        var failure = Assert.Throws<PlantUmlRenderException>(() => Build(scene));

        // Assert
        Assert.Equal(PlantUmlDiagnosticCodes.RenderFailed, failure.Code);
        Assert.Contains(nameof(UnknownItem), failure.Message, StringComparison.Ordinal);
        Assert.Throws<OperationCanceledException>(() => SceneSvgBuilder.Build(
            SceneOf(),
            ScenePlacement.Uniform(new SceneRect(0, 0, 10, 10), 1),
            10,
            10,
            null,
            null,
            new PlantUmlReportSink(10, false),
            canceled.Token));
    }

    /// <summary>The font-family chains of the three bundled faces, as the tests expect them.</summary>
    private static class SvgSceneFonts
    {
        /// <summary>The sans-serif chain.</summary>
        public static readonly string[] Sans = ["Liberation Sans", "Arial", "Helvetica", "sans-serif"];

        /// <summary>The serif chain.</summary>
        public static readonly string[] Serif = ["Liberation Serif", "Times New Roman", "Times", "serif"];

        /// <summary>The monospace chain.</summary>
        public static readonly string[] Monospace = ["Liberation Mono", "Courier New", "Courier", "monospace"];
    }

    /// <summary>A scene item of a kind the builder does not know.</summary>
    private sealed record UnknownItem : SceneItem;
}
