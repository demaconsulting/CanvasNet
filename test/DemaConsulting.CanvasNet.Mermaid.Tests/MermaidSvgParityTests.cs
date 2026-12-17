using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Mermaid.Scenegraph;
using DemaConsulting.CanvasNet.Svg;
using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.Mermaid.Tests;

/// <summary>
///     The parity harness of the SVG export: every diagram of the test corpus (the fixtures of every diagram type and the
///     documentation gallery) is drawn the raster way, written as SVG, loaded back through the current
///     <see cref="SvgCodec"/> renderer, and the two pictures are compared pixel by pixel.
/// </summary>
/// <remarks>
///     <para>
///         <b>What the comparison proves.</b> The SVG is the same scene as the raster picture, so the shapes agree to
///         within the arithmetic of the two renderers. What may differ is how each renderer rasterizes the same outline:
///         the raster painter fills the outline of every path and of every run of text, and the SVG renderer fills a
///         <c>path</c> through its shape code and a <c>text</c> through its own text path and layout, each with float
///         arithmetic that is not bit-identical. The comparison therefore allows a small channel difference on a small
///         fraction of the pixels: <see cref="ChannelTolerance"/> and <see cref="MaxDifferingFraction"/>.
///     </para>
///     <para>
///         <b>Fonts.</b> The SVG names the bundled Liberation faces first, which the renderer resolves to the same bundled
///         fonts without any font being registered, as the layout and the raster painter use them.
///     </para>
///     <para>
///         The pictures are composited over white before they are compared, so a pixel that is nearly transparent does not
///         count for its (meaningless) color channels.
///     </para>
/// </remarks>
public class MermaidSvgParityTests
{
    /// <summary>
    ///     The largest difference of one color channel (0 to 255, after compositing over white) that still counts as the same
    ///     pixel: two levels of rounding, as for the MathML and PlantUML exports. A shape that is wrong or misplaced by even
    ///     a fraction of a pixel changes the edge pixels by tens of levels, so the tolerance cannot hide it.
    /// </summary>
    internal const int ChannelTolerance = 2;

    /// <summary>
    ///     The largest fraction of the pixels that may differ by more than <see cref="ChannelTolerance"/>: a tenth of a
    ///     percent, as for the MathML and PlantUML exports (see
    ///     <see cref="CanvasNetMermaid_ParityHarness_DetectsAPictureShiftedByOnePixel"/> for what it still catches).
    /// </summary>
    internal const double MaxDifferingFraction = 0.001;

    /// <summary>The curve flattening tolerance, in pixels, of the SVG renderer (the default of the core path filler).</summary>
    internal const float SvgRendererFlattenTolerance = 0.25f;

    /// <summary>
    ///     The options with which the parity harness draws an SVG: the fonts of the host are not used. The text of the SVG
    ///     names Liberation Sans first, and the SVG renderer looks a named family up among the installed fonts before it
    ///     falls back to the bundled one, so a host that has another build of that family (or a font of another name that
    ///     it maps to) would draw glyphs that are not the ones the raster painter draws and the comparison would depend on
    ///     the machine; the painter itself never uses installed fonts.
    /// </summary>
    internal static readonly SvgLoadOptions BundledFontsOnly = new() { UseSystemFonts = false };

    /// <summary>
    ///     Draws an SVG with the bundled fonts only (see <see cref="BundledFontsOnly"/>).
    /// </summary>
    /// <param name="stream">The SVG text.</param>
    /// <param name="width">The width of the picture.</param>
    /// <param name="height">The height of the picture.</param>
    /// <returns>The picture.</returns>
    internal static Surface LoadSvg(Stream stream, int width, int height) => SvgCodec.Load(stream, width, height, null, BundledFontsOnly);

    /// <summary>
    ///     The largest channel difference between the production raster picture and the picture drawn from the SVG, which
    ///     differ in how finely they flatten curves: half the range, because a curve of a hairline stroke has two edges that
    ///     each move by up to a quarter of a pixel (the flattening tolerances differ by 0.15 pixel and the deviation of a
    ///     curve from its polyline is at most 0.25 pixel), and the shadow of a box, which the SVG renderer blurs wider.
    /// </summary>
    internal const int ProductionChannelBound = 128;

    /// <summary>The largest channel difference of a semicircle diagram in a fitted box: a third of the range.</summary>
    internal const int SemicircleChannelBound = 96;

    /// <summary>The largest fraction of the pixels of a semicircle diagram in a fitted box that may differ by more than <see cref="ChannelTolerance"/>.</summary>
    internal const double SemicircleMaxDifferingFraction = 0.01;

    /// <summary>The largest fraction of the pixels of the production picture that may differ from the SVG picture.</summary>
    internal const double ProductionMaxDifferingFraction = 0.05;

    /// <summary>
    ///     The diagrams that have a drop shadow (a sequence diagram's boxes and activations, a git graph of the neo look),
    ///     which the parity theories compare without the shadow: the SVG renderer's blur is wider than the specification's.
    /// </summary>
    private static readonly HashSet<string> ShadowFixtures =
    [
        "Fixtures/sequence/16-boxes.mmd",
        "Fixtures/sequence/24-menus-forced-properties.mmd",
        "Fixtures/gitgraph/17-neutral-neo.mmd",
        "Gallery/mermaid-sequence-participants.mmd",
    ];

    /// <summary>
    ///     The diagrams with a circle drawn as two semicircle arcs (the outer circle of a pie chart, the bullets of a git
    ///     graph), which the parity theory of the fitted box compares with the looser arc bound
    ///     <see cref="SemicircleChannelBound"/> and <see cref="SemicircleMaxDifferingFraction"/>. The two arcs of a circle
    ///     have a chord that is the diameter, so the center of each is only as well defined as the float rounding of its end
    ///     points and radius: at a fitted scale (not one the placement of the natural size has) the painter, which scales
    ///     the double coordinates once, and the SVG renderer, which multiplies the float coordinates by the matrix, round
    ///     the chord a few millionths of a pixel apart, which moves the center of the semicircle by about
    ///     <c>sqrt(2 * r * e)</c>, some hundredths of a pixel, and so a long edge of the circle by a few percent of the
    ///     coverage of its pixels.
    /// </summary>
    private static readonly HashSet<string> SemicircleFixtures =
    [
        "Fixtures/pie/03-acc-comments.mmd",
        "Fixtures/pie/06-legend-left-donut-textposition.mmd",
        "Fixtures/gitgraph/10-rotate-false.mmd",
    ];

    /// <summary>The corpus folders below the test assembly, each with the file pattern of its diagrams and how many it holds.</summary>
    private static readonly (string Folder, string Pattern, int Count)[] CorpusFolders =
    [
        ("Fixtures/flowchart", "*.mmd", 42),
        ("Fixtures/sequence", "*.mmd", 24),
        ("Fixtures/class", "*.mmd", 16),
        ("Fixtures/state", "*.mmd", 14),
        ("Fixtures/er", "*.mmd", 12),
        ("Fixtures/pie", "*.mmd", 8),
        ("Fixtures/gantt", "*.mmd", 18),
        ("Fixtures/mindmap", "*.mmd", 14),
        ("Fixtures/packet", "*.mmd", 13),
        ("Fixtures/gitgraph", "*.mmd", 18),
        ("Gallery", "mermaid-*.mmd", 24),
    ];

    /// <summary>
    ///     A resolver that hands out a solid picture of the requested size for every link, so the diagrams of the corpus that
    ///     show pictures are drawn with them by both outputs.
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
    ///     Gets the diagrams of the corpus, for the theories.
    /// </summary>
    /// <returns>The folder and the file name of each diagram.</returns>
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
    ///     Enumerates the diagrams of the corpus folders in order.
    /// </summary>
    /// <returns>The folder and the file name of each diagram.</returns>
    private static IEnumerable<(string Folder, string Name)> CorpusEntries()
    {
        foreach (var (folder, pattern, _) in CorpusFolders)
        {
            foreach (var path in Directory.GetFiles(Path.Join(AppContext.BaseDirectory, folder), pattern).Order(StringComparer.Ordinal))
            {
                yield return (folder, Path.GetFileName(path));
            }
        }
    }

    /// <summary>
    ///     Gets the diagrams of the corpus that the tight comparison of a fitted box covers: all but the semicircle diagrams.
    /// </summary>
    /// <returns>The folder and the file name of each diagram.</returns>
    public static TheoryData<string, string> FittedCorpus()
    {
        var data = new TheoryData<string, string>();
        foreach (var (folder, name) in CorpusEntries().Where(entry => !SemicircleFixtures.Contains($"{entry.Folder}/{entry.Name}")))
        {
            data.Add(folder, name);
        }

        return data;
    }

    /// <summary>
    ///     Gets the semicircle diagrams, for the theory with the looser bound.
    /// </summary>
    /// <returns>The folder and the file name of each diagram.</returns>
    public static TheoryData<string, string> SemicircleCorpus()
    {
        var data = new TheoryData<string, string>();
        foreach (var fixture in SemicircleFixtures.Order(StringComparer.Ordinal))
        {
            var split = fixture.LastIndexOf('/');
            data.Add(fixture[..split], fixture[(split + 1)..]);
        }

        return data;
    }

    /// <summary>
    ///     Validates that a diagram drawn from its SVG is the diagram drawn onto a surface, at the natural scale on a
    ///     transparent picture.
    /// </summary>
    /// <param name="folder">The corpus folder.</param>
    /// <param name="name">The file name of the diagram.</param>
    [Theory]
    [MemberData(nameof(Corpus))]
    public void CanvasNetMermaid_SvgExport_MatchesRasterAtNaturalScale(string folder, string name)
    {
        // Arrange
        var document = MermaidDocument.Open(Path.Join(AppContext.BaseDirectory, folder, name));
        var options = new MermaidRenderOptions { Scale = 1, ImageResolver = new SolidResolver() };

        // Act
        var (raster, fromSvg, picture) = RenderBoth(document, options, null);
        using (raster)
        using (fromSvg)
        {
            // Assert
            AssertParity(raster, fromSvg, $"{folder}/{name}");
            Assert.Equal((raster.Width, raster.Height), (picture.Width, picture.Height));
        }
    }

    /// <summary>
    ///     Validates that the parity holds at a larger scale and over a background, where the sizes and the positions take
    ///     other values.
    /// </summary>
    /// <param name="folder">The corpus folder.</param>
    /// <param name="name">The file name of the diagram.</param>
    [Theory]
    [MemberData(nameof(Corpus))]
    public void CanvasNetMermaid_SvgExport_MatchesRasterAtLargerScaleOverBackground(string folder, string name)
    {
        // Arrange
        var document = MermaidDocument.Open(Path.Join(AppContext.BaseDirectory, folder, name));
        var options = new MermaidRenderOptions { Scale = 2.5, Background = new Rgba32(250, 240, 200, 255), ImageResolver = new SolidResolver() };

        // Act
        var (raster, fromSvg, _) = RenderBoth(document, options, null);
        using (raster)
        using (fromSvg)
        {
            // Assert
            AssertParity(raster, fromSvg, $"{folder}/{name} at scale 2.5");
        }
    }

    /// <summary>
    ///     Validates that the parity holds when the picture has an exact size that the diagram is fitted into.
    /// </summary>
    /// <param name="folder">The corpus folder.</param>
    /// <param name="name">The file name of the diagram.</param>
    [Theory]
    [MemberData(nameof(FittedCorpus))]
    public void CanvasNetMermaid_SvgExport_MatchesRasterInAFittedBox(string folder, string name)
    {
        // Arrange
        var document = MermaidDocument.Open(Path.Join(AppContext.BaseDirectory, folder, name));
        var options = new MermaidRenderOptions { ImageResolver = new SolidResolver() };

        // Act
        var (raster, fromSvg, _) = RenderBoth(document, options, (320, 240));
        using (raster)
        using (fromSvg)
        {
            // Assert
            AssertParity(raster, fromSvg, $"{folder}/{name} in 320x240");
        }
    }

    /// <summary>
    ///     Validates that the diagrams with a circle of two semicircle arcs agree with the raster picture in a fitted box
    ///     within <see cref="SemicircleChannelBound"/> levels on at most <see cref="SemicircleMaxDifferingFraction"/> of the
    ///     pixels (see <see cref="SemicircleFixtures"/> for why they are not compared with the tight tolerance there), and
    ///     that they do agree with it tightly at the natural scale (see
    ///     <see cref="CanvasNetMermaid_SvgExport_MatchesRasterAtNaturalScale"/>).
    /// </summary>
    /// <param name="folder">The corpus folder.</param>
    /// <param name="name">The file name of the diagram.</param>
    [Theory]
    [MemberData(nameof(SemicircleCorpus))]
    public void CanvasNetMermaid_SvgExport_SemicircleDiagramsInAFittedBox_AgreeWithinTheArcBound(string folder, string name)
    {
        // Arrange
        var document = MermaidDocument.Open(Path.Join(AppContext.BaseDirectory, folder, name));
        var options = new MermaidRenderOptions { ImageResolver = new SolidResolver() };

        // Act
        var (raster, fromSvg, _) = RenderBoth(document, options, (320, 240));
        using (raster)
        using (fromSvg)
        {
            var (max, differing, total) = Compare(raster, fromSvg, ChannelTolerance);

            // Assert
            Assert.True(max <= SemicircleChannelBound, $"{folder}/{name}: the largest channel difference is {max}");
            Assert.True(
                (double)differing / total <= SemicircleMaxDifferingFraction,
                $"{folder}/{name}: {differing} of {total} pixels differ by more than {ChannelTolerance}");
        }
    }

    /// <summary>
    ///     Validates that the production raster picture (curves flattened at 0.1 pixel) differs from the picture drawn from
    ///     the SVG (curves flattened at 0.25 pixel by the SVG renderer) only by that flattening: no pixel differs by more
    ///     than <see cref="ProductionChannelBound"/> levels (the deviation of a curve from its polyline is at most 0.25
    ///     pixel, which changes the coverage of an edge pixel by at most a quarter of the range), and at most
    ///     <see cref="ProductionMaxDifferingFraction"/> of the pixels differ at all by more than <see cref="ChannelTolerance"/>.
    ///     A misplaced shape or glyph is far outside both bounds (see
    ///     <see cref="CanvasNetMermaid_ParityHarness_DetectsAPictureShiftedByOnePixel"/>).
    /// </summary>
    /// <param name="folder">The corpus folder.</param>
    /// <param name="name">The file name of the diagram.</param>
    [Theory]
    [MemberData(nameof(Corpus))]
    public void CanvasNetMermaid_SvgExport_ProductionRasterDiffersOnlyByCurveFlattening(string folder, string name)
    {
        // Arrange
        var document = MermaidDocument.Open(Path.Join(AppContext.BaseDirectory, folder, name));
        var options = new MermaidRenderOptions { Scale = 1, ImageResolver = new SolidResolver() };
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
    ///     Validates that the SVG of the document is the SVG of the scene the layout gives, built at the placement the render
    ///     of the same options uses: the export adds nothing and drops nothing between the scene and the typed model, and the
    ///     two sizes of a call (the natural size times the scale, and a box) agree with the scene-level pictures the parity
    ///     theories compare.
    /// </summary>
    /// <param name="folder">The corpus folder.</param>
    /// <param name="name">The file name of the diagram.</param>
    [Theory]
    [MemberData(nameof(Corpus))]
    public void CanvasNetMermaid_SvgExport_IsTheBuildOfTheLayoutScene(string folder, string name)
    {
        // Arrange
        var document = MermaidDocument.Open(Path.Join(AppContext.BaseDirectory, folder, name));
        var options = new MermaidRenderOptions { Scale = 1.5, Background = new Rgba32(250, 240, 200, 255), ImageResolver = new SolidResolver() };
        var token = TestContext.Current.CancellationToken;
        var scene = document.LayoutScene(options, token);
        var (width, height, placement) = PictureOf(document, scene, options, null, token);
        var (boxWidth, boxHeight, boxPlacement) = PictureOf(document, scene, options, (400, 300), token);

        // Act
        var natural = document.RenderSvg(options, token);
        var boxed = document.RenderSvg(400, 300, options, token);

        // Assert
        Assert.Equal(SvgOfScene(scene, placement, width, height, options, document.AccTitle ?? document.Title, token).ToSvgText(), natural.ToSvgText());
        Assert.Equal(SvgOfScene(scene, boxPlacement, boxWidth, boxHeight, options, document.AccTitle ?? document.Title, token).ToSvgText(), boxed.ToSvgText());
    }

    /// <summary>
    ///     Validates that the diagrams whose pictures the parity theories compare without their drop shadows are exactly the
    ///     ones the expected list names (so no diagram leaves the comparison unseen), and that each shadow is written as an
    ///     <c>feDropShadow</c> filter of the offset and blur of the scene. The picture of the full export, shadows included,
    ///     is compared with the production picture by
    ///     <see cref="CanvasNetMermaid_SvgExport_ProductionRasterDiffersOnlyByCurveFlattening"/>; what separates the two
    ///     there is the width of the blur, which the SVG renderer makes wider than the specification (its box blur takes the
    ///     box size of the specification as a radius), so the shadow falls off more slowly.
    /// </summary>
    /// <param name="folder">The corpus folder.</param>
    /// <param name="name">The file name of the diagram.</param>
    [Theory]
    [MemberData(nameof(Corpus))]
    public void CanvasNetMermaid_ParityHarness_ShadowFixturesAreTheExpectedOnes(string folder, string name)
    {
        // Arrange
        var document = MermaidDocument.Open(Path.Join(AppContext.BaseDirectory, folder, name));
        var options = new MermaidRenderOptions { Scale = 1, ImageResolver = new SolidResolver() };
        var token = TestContext.Current.CancellationToken;
        var scene = document.LayoutScene(options, token);

        // Act
        var shadowed = scene.Walk().Select(entry => entry.Item).OfType<ScenePath>().Where(path => path.Shadow is not null).ToList();
        var picture = document.RenderSvg(options, token);
        var filters = picture.Document.Root.Children.OfType<SvgDefs>().SelectMany(defs => defs.Children).OfType<SvgFilter>().ToList();

        // Assert: the diagram is in the list exactly when it has a shadow, and every shadowed path, in order, refers to the
        // filter of its own shadow (and every filter is referred to)
        Assert.Equal(ShadowFixtures.Contains($"{folder}/{name}"), shadowed.Count > 0);
        Assert.Equal(shadowed.Count > 0, filters.Count > 0);
        AssertEveryShadowHasItsFilter(scene, picture.Document);
    }

    /// <summary>
    ///     Validates that the check of the shadows is one to one: a document that omits the shadow of one of several
    ///     shadowed paths is detected, even though every filter it keeps matches some shadow of the scene.
    /// </summary>
    [Fact]
    public void CanvasNetMermaid_ParityHarness_AnOmittedShadow_IsDetected()
    {
        // Arrange: three shadowed boxes, the first two with the same shadow
        SceneSegment[] box = [SceneSegment.Move(0, 0), SceneSegment.Line(10, 0), SceneSegment.Line(10, 10), SceneSegment.Close()];
        var black = new Rgba32(0, 0, 0, 255);
        var same = new SceneShadow(1, 2, 2, new Rgba32(10, 20, 30, 128));
        var other = new SceneShadow(3, 4, 1, new Rgba32(50, 60, 70, 255));
        var items = new SceneItem[]
        {
            new ScenePath(box) { Role = "a", Fill = black, Shadow = same },
            new ScenePath(box) { Role = "b", Fill = black, Shadow = same },
            new ScenePath(box) { Role = "c", Fill = black, Shadow = other },
        };
        var scene = new Scene(new SceneRect(0, 0, 100, 50), items);
        var options = new MermaidRenderOptions { Scale = 1 };
        var token = TestContext.Current.CancellationToken;
        var placement = ScenePlacement.Uniform(scene.ViewBox, 1);
        var whole = SvgOfScene(scene, placement, 100, 50, options, null, token).Document;
        var missingFirst = SvgOfScene(new Scene(scene.ViewBox, [((ScenePath)items[0]) with { Shadow = null }, items[1], items[2]]), placement, 100, 50, options, null, token).Document;
        var missingLast = SvgOfScene(new Scene(scene.ViewBox, [items[0], items[1], ((ScenePath)items[2]) with { Shadow = null }]), placement, 100, 50, options, null, token).Document;

        // Act and assert: the whole export passes, and an export that omits either kind of shadow fails
        AssertEveryShadowHasItsFilter(scene, whole);
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => AssertEveryShadowHasItsFilter(scene, missingFirst));
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => AssertEveryShadowHasItsFilter(scene, missingLast));
    }

    /// <summary>
    ///     Asserts that every path of a scene with a shadow, in paint order, is written with a reference to a filter that is
    ///     the <c>feDropShadow</c> of its own shadow (offset, blur, color, and opacity), that no other path refers to a
    ///     filter, and that every filter is referred to.
    /// </summary>
    /// <param name="scene">The scene.</param>
    /// <param name="document">The SVG document of the scene at scale 1.</param>
    private static void AssertEveryShadowHasItsFilter(Scene scene, SvgDocument document)
    {
        var expected = scene.Walk()
            .Select(entry => entry.Item)
            .OfType<ScenePath>()
            .Where(path => path.Shadow is not null)
            .Select(path => (Dx: (float)path.Shadow!.OffsetX, Dy: (float)path.Shadow.OffsetY, Sigma: (float)path.Shadow.Blur, Color: (path.Shadow.Color.R, path.Shadow.Color.G, path.Shadow.Color.B, path.Shadow.Color.A)))
            .ToList();
        var referring = AllNodes(document.Root).OfType<SvgPath>().Where(path => path.Style.Filter.Kind == SvgValueKind.Value).ToList();
        var actual = referring
            .Select(path => document.Resolve(path.Style.Filter.Value))
            .Select(filter => filter is null ? throw new Xunit.Sdk.XunitException("a path refers to a filter that is not in the document") : Assert.IsType<SvgFeDropShadow>(Assert.Single(filter.Primitives)))
            .Select(drop => (drop.Dx, drop.Dy, Sigma: drop.StdDeviationX, Color: (drop.Style.FloodColor.Value.R, drop.Style.FloodColor.Value.G, drop.Style.FloodColor.Value.B, (byte)Math.Round(drop.Style.FloodOpacity.Value * 255))))
            .ToList();
        Assert.Equal(expected, actual);
        var filterIds = AllNodes(document.Root).OfType<SvgFilter>().Select(filter => filter.Id!).ToHashSet();
        Assert.Equal(filterIds, referring.Select(path => path.Style.Filter.Value.Id).ToHashSet());
    }

    /// <summary>
    ///     Enumerates a node and everything below it, depth first.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The node and its descendants.</returns>
    private static IEnumerable<SvgNode> AllNodes(SvgNode node) =>
        new[] { node }.Concat(node.GetChildren().SelectMany(AllNodes));

    /// <summary>
    ///     Validates that the corpus is not vacuous: every folder holds exactly the diagrams the theories are written for (an
    ///     absent or emptied folder would let every theory pass with no case), so the harness draws all of them.
    /// </summary>
    [Fact]
    public void CanvasNetMermaid_ParityHarness_CorpusHasEveryExpectedDiagram()
    {
        // Arrange and Act
        var counts = CorpusFolders.Select(c => (c.Folder, Count: Directory.GetFiles(Path.Join(AppContext.BaseDirectory, c.Folder), c.Pattern).Length)).ToList();

        // Assert
        Assert.Equal(CorpusFolders.Select(c => (c.Folder, c.Count)), counts);
        Assert.Equal(CorpusFolders.Sum(c => c.Count), counts.Sum(c => c.Count));
        Assert.Equal(203, counts.Sum(c => c.Count));
        Assert.All(ShadowFixtures.Concat(SemicircleFixtures), fixture => Assert.True(File.Exists(Path.Join(AppContext.BaseDirectory, fixture)), fixture));
    }

    /// <summary>
    ///     Validates that the harness is not vacuous: the same picture moved by one pixel is far outside the tolerance.
    /// </summary>
    [Fact]
    public void CanvasNetMermaid_ParityHarness_DetectsAPictureShiftedByOnePixel()
    {
        // Arrange
        var document = MermaidDocument.Open(Path.Join(AppContext.BaseDirectory, "Fixtures/flowchart", "01-two-nodes.mmd"));
        var (raster, fromSvg, _) = RenderBoth(document, new MermaidRenderOptions { Scale = 1 }, null);
        using var shifted = new Surface(raster.Width, raster.Height);
        using (raster)
        using (fromSvg)
        {
            // Act
            for (var y = 0; y < fromSvg.Height; y++)
            {
                fromSvg.GetRowSpan(y)[..^1].CopyTo(shifted.GetRowSpan(y)[1..]);
            }

            var (_, differing, total) = Compare(raster, shifted, ChannelTolerance);

            // Assert
            Assert.True((double)differing / total > 10 * MaxDifferingFraction, $"{differing} of {total} pixels differ");
        }
    }

    /// <summary>
    ///     Renders the scene of a diagram without its drop shadows onto a surface, and again from its SVG through the SVG
    ///     renderer.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Both pictures are built from one scene, so the comparison is of the two outputs and not of two layouts. The
    ///         drop shadows are left out of both, because the SVG renderer blurs wider than the specification and the raster
    ///         painter (see <see cref="CanvasNetMermaid_ParityHarness_ShadowFixturesAreTheExpectedOnes"/>); everything else
    ///         the diagram draws is compared. The full path of the export, with the shadows, is compared with the
    ///         production picture by <see cref="CanvasNetMermaid_SvgExport_ProductionRasterDiffersOnlyByCurveFlattening"/>
    ///         and with this scene-level build by <see cref="CanvasNetMermaid_SvgExport_IsTheBuildOfTheLayoutScene"/>.
    ///     </para>
    ///     <para>
    ///         The raster painter fills the curves of its paths with a flattening tolerance of 0.1 pixel and the SVG
    ///         renderer with the 0.25 pixel of the core filler, so curved edges (glyphs, rounded corners) differ by up to a
    ///         few tens of levels on their edge pixels between the two renderers however exact the SVG is. Comparing at one
    ///         tolerance leaves what the test is about, the scene (shapes, text, positions, colors, order), and shows the
    ///         differences of the geometry as they are.
    ///     </para>
    /// </remarks>
    /// <param name="document">The diagram.</param>
    /// <param name="options">The render options.</param>
    /// <param name="box">The exact picture size, or null for the natural size.</param>
    /// <returns>The raster picture, the picture rendered from the SVG, and the SVG picture.</returns>
    internal static (Surface Raster, Surface FromSvg, MermaidSvgPicture Svg) RenderBoth(MermaidDocument document, MermaidRenderOptions options, (int Width, int Height)? box)
    {
        var token = TestContext.Current.CancellationToken;
        var scene = WithoutShadows(document.LayoutScene(options, token));
        var (width, height, placement) = PictureOf(document, scene, options, box, token);
        var painter = new ScenePainter(ScenePainter.CreateFontResolver(), scene.Images, options.Limits.MaxPaintedPixels) { FlattenTolerance = SvgRendererFlattenTolerance };
        var raster = painter.Paint(scene, width, height, placement, options.Background, token);
        try
        {
            var picture = SvgOfScene(scene, placement, width, height, options, null, token);
            using var stream = new MemoryStream(new UTF8Encoding(false).GetBytes(picture.ToSvgText()));
            return (raster, LoadSvg(stream, picture.Width, picture.Height), picture);
        }
        catch
        {
            raster.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     Gets the size and the placement the render of the same options gives a scene: the natural size times the scale, or
    ///     the diagram fitted into the box.
    /// </summary>
    /// <param name="document">The diagram.</param>
    /// <param name="scene">The scene of the diagram.</param>
    /// <param name="options">The render options.</param>
    /// <param name="box">The exact picture size, or null for the natural size.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The width, the height, and the placement.</returns>
    internal static (int Width, int Height, ScenePlacement Placement) PictureOf(MermaidDocument document, Scene scene, MermaidRenderOptions options, (int Width, int Height)? box, CancellationToken token)
    {
        if (box is { } fit)
        {
            return (fit.Width, fit.Height, ScenePlacement.Fit(scene.ViewBox, fit.Width, fit.Height));
        }

        var natural = document.Measure(options, token);
        return (natural.Width, natural.Height, ScenePlacement.Uniform(scene.ViewBox, options.Scale));
    }

    /// <summary>
    ///     Builds the SVG picture of a scene the way <see cref="MermaidDocument"/> does for its export, from the scene.
    /// </summary>
    /// <param name="scene">The scene.</param>
    /// <param name="placement">The placement.</param>
    /// <param name="width">The width of the picture.</param>
    /// <param name="height">The height of the picture.</param>
    /// <param name="options">The render options, which hold the background and the limit.</param>
    /// <param name="title">The title, or null.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The picture.</returns>
    internal static MermaidSvgPicture SvgOfScene(Scene scene, ScenePlacement placement, int width, int height, MermaidRenderOptions options, string? title, CancellationToken token)
    {
        var sink = new MermaidReportSink(options.Limits.MaxDiagnostics, false);
        var document = SceneSvgBuilder.Build(scene, placement, width, height, options.Background, title, ScenePainter.CreateFontResolver(), options.Limits.MaxPaintedPixels, sink, token);
        return new MermaidSvgPicture(document, width, height);
    }

    /// <summary>
    ///     Gets whether a scene has a path with a drop shadow.
    /// </summary>
    /// <param name="scene">The scene.</param>
    /// <returns>Whether any path of the scene, at any depth, has a shadow.</returns>
    internal static bool HasShadow(Scene scene) => scene.Walk().Any(entry => entry.Item is ScenePath { Shadow: not null });

    /// <summary>
    ///     Gets a scene without the drop shadows of its paths.
    /// </summary>
    /// <param name="scene">The scene.</param>
    /// <returns>The scene with every shadow removed; the same items otherwise.</returns>
    internal static Scene WithoutShadows(Scene scene) => scene with { Items = WithoutShadows(scene.Items) };

    /// <summary>
    ///     Gets items without the drop shadows of their paths.
    /// </summary>
    /// <param name="items">The items.</param>
    /// <returns>The items with every shadow removed.</returns>
    private static List<SceneItem> WithoutShadows(IReadOnlyList<SceneItem> items) =>
        [.. items.Select(item => item switch
        {
            ScenePath path => path with { Shadow = null },
            SceneGroup group => group with { Children = WithoutShadows(group.Children) },
            _ => item,
        })];

    /// <summary>
    ///     Asserts that two pictures agree within the tolerance.
    /// </summary>
    /// <param name="expected">The raster picture.</param>
    /// <param name="actual">The picture rendered from the SVG.</param>
    /// <param name="what">What is compared, for the message.</param>
    internal static void AssertParity(Surface expected, Surface actual, string what)
    {
        Assert.Equal((expected.Width, expected.Height), (actual.Width, actual.Height));
        var (max, differing, total) = Compare(expected, actual, ChannelTolerance);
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
    /// <returns>The largest channel difference, the number of pixels that differ by more than the tolerance, and the number of pixels.</returns>
    internal static (int Max, int Differing, int Total) Compare(Surface a, Surface b, int tolerance)
    {
        var max = 0;
        var differing = 0;
        for (var y = 0; y < a.Height; y++)
        {
            var rowA = a.GetRowSpan(y);
            var rowB = b.GetRowSpan(y);
            for (var x = 0; x < rowA.Length; x++)
            {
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

        return (max, differing, a.Width * a.Height);
    }

    /// <summary>
    ///     Composites a color channel over white.
    /// </summary>
    /// <param name="channel">The channel value of a straight-alpha pixel.</param>
    /// <param name="alpha">The alpha of the pixel.</param>
    /// <returns>The channel value over white.</returns>
    private static int OverWhite(byte channel, byte alpha) => ((channel * alpha) + (255 * (255 - alpha)) + 127) / 255;
}
