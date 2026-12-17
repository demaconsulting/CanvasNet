using System.Xml.Linq;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Positions;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.VegaLite.Scenegraph;

namespace DemaConsulting.CanvasNet.VegaLite.Tests;

/// <summary>
///     System-level tests of the SVG export of a document: the same pipeline as the render (the size, the reports, the strict policy, the
///     limits, the failures), the nodes of the charts, the background, the title, the pictures of image marks, the exact-size overload, and the
///     cancellation of the export.
/// </summary>
public class VegaLiteSvgExportTests
{
    /// <summary>A small bar chart with a title.</summary>
    private const string BarChart = """
        { "title": "Crates sold", "width": 200, "height": 120,
          "data": { "values": [ { "k": "North", "v": 28 }, { "k": "South", "v": 55 } ] },
          "mark": "bar",
          "encoding": { "x": { "field": "k", "type": "nominal" }, "y": { "field": "v", "type": "quantitative" } } }
        """;

    /// <summary>Gets the cancellation token of the running test.</summary>
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    ///     A resolver that hands out a solid picture of the requested size for every link and records the links it was asked for.
    /// </summary>
    private sealed class SolidResolver : IImageResolver
    {
        /// <summary>Gets the links that were asked for.</summary>
        public List<string> Links { get; } = [];

        /// <summary>Gets a value indicating whether the resolver finds nothing.</summary>
        public bool Missing { get; init; }

        /// <inheritdoc />
        public Surface? Resolve(string href, int pixelWidth, int pixelHeight)
        {
            Links.Add(href);
            if (Missing)
            {
                return null;
            }

            var surface = new Surface(pixelWidth, pixelHeight);
            surface.Clear(new Rgba32(0x2a, 0x9d, 0x8f, 255));
            return surface;
        }
    }

    /// <summary>
    ///     Gets the names of the specifications of the gallery, for the theory.
    /// </summary>
    /// <returns>The file names, in order.</returns>
    public static TheoryData<string> Gallery()
    {
        var data = new TheoryData<string>();
        foreach (var path in Directory.GetFiles(Path.Join(AppContext.BaseDirectory, "Gallery"), "*.vl.json").Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetFileName(path));
        }

        return data;
    }

    /// <summary>
    ///     Gets the nodes inside the scene group of a picture, depth first.
    /// </summary>
    /// <param name="picture">The picture.</param>
    /// <returns>Every node below the scene group.</returns>
    private static List<SvgNode> Nodes(VegaLiteSvgPicture picture) =>
        [.. Descendants(picture.Document.Root.Children.OfType<SvgGroup>().Single().Children)];

    /// <summary>
    ///     Enumerates every node below some nodes, depth first.
    /// </summary>
    /// <param name="nodes">The nodes.</param>
    /// <returns>The nodes and all their descendants.</returns>
    private static IEnumerable<SvgNode> Descendants(IEnumerable<SvgNode> nodes) =>
        nodes.SelectMany(node => new[] { node }.Concat(Descendants(node.GetChildren())));

    /// <summary>
    ///     Gets the characters of the text nodes of a picture.
    /// </summary>
    /// <param name="picture">The picture.</param>
    /// <returns>The characters of each <c>text</c>, in order.</returns>
    private static List<string> Texts(VegaLiteSvgPicture picture) =>
        [.. Nodes(picture).OfType<SvgText>().Select(t => string.Concat(t.Content.OfType<SvgTextRun>().Select(r => r.Raw)))];

    /// <summary>
    ///     Validates that the export has the size of the surface the render gives for the same options, at the natural scale and at a scale, that
    ///     the chart's marks and text are in it, and that the title of the document is the title of the chart.
    /// </summary>
    [Fact]
    public void CanvasNetVegaLite_SvgExport_Chart_HasTheRasterSizeAndItsShapesAndText()
    {
        // Arrange
        var document = VegaLiteDocument.Parse(BarChart);
        var scaled = new VegaLiteRenderOptions { Scale = 2 };

        // Act
        var picture = document.RenderSvg(null, Ct);
        var twice = document.RenderSvg(scaled, Ct);
        using var raster = document.Render(null, Ct);
        using var rasterTwice = document.Render(scaled, Ct);

        // Assert
        Assert.Equal((raster.Width, raster.Height), (picture.Width, picture.Height));
        Assert.Equal((rasterTwice.Width, rasterTwice.Height), (twice.Width, twice.Height));
        Assert.Equal(new SvgViewBox(0, 0, twice.Width, twice.Height), twice.Document.Root.ViewBox);
        Assert.Equal("Crates sold", picture.Document.Root.Extras!.Title);
        Assert.Equal(2f, twice.Document.Root.Children.OfType<SvgGroup>().Single().Transform!.Value.M11);
        var nodes = Nodes(picture);
        Assert.Equal(2, nodes.OfType<SvgRect>().Count(r => r.Class.Contains("vl-mark-bar")));
        var texts = Texts(picture);
        Assert.Contains("Crates sold", texts);
        Assert.Contains("North", texts);
        Assert.Contains("South", texts);
        Assert.Contains("20", texts);
    }

    /// <summary>
    ///     Validates that the background is the one of the chart (white by default) as a rectangle under it, that a background of the options
    ///     replaces it, and that a transparent background leaves the picture transparent.
    /// </summary>
    [Fact]
    public void CanvasNetVegaLite_SvgExport_Background_IsTheChartsUnlessTheOptionsGiveOne()
    {
        // Arrange
        var document = VegaLiteDocument.Parse(BarChart);

        // Act
        var plain = document.RenderSvg(null, Ct);
        var colored = document.RenderSvg(new VegaLiteRenderOptions { Background = new Rgba32(250, 240, 200, 255) }, Ct);
        var transparent = document.RenderSvg(new VegaLiteRenderOptions { Background = new Rgba32(0, 0, 0, 0) }, Ct);

        // Assert
        Assert.Equal(new SvgPaintColor(new Rgba32(255, 255, 255, 255)), Assert.IsType<SvgRect>(plain.Document.Root.Children[0]).Style.Fill.Value);
        Assert.Equal(new SvgPaintColor(new Rgba32(250, 240, 200, 255)), Assert.IsType<SvgRect>(colored.Document.Root.Children[0]).Style.Fill.Value);
        Assert.IsType<SvgGroup>(Assert.Single(transparent.Document.Root.Children));
    }

    /// <summary>
    ///     Validates that an exact size fits the chart into the box as the raster overload does: the size of the picture is the box, and the
    ///     placement is the uniform scale and the centering offset of the fit.
    /// </summary>
    [Fact]
    public void CanvasNetVegaLite_SvgExport_ExactSize_FitsTheBox()
    {
        // Arrange
        var document = VegaLiteDocument.Parse(BarChart);
        var natural = document.Measure(null, Ct);
        var expected = ScenePlacement.Fit(natural.Width, natural.Height, 600, 150);

        // Act
        var picture = document.RenderSvg(600, 150, null, Ct);

        // Assert
        Assert.Equal((600, 150), (picture.Width, picture.Height));
        Assert.Equal(new SvgViewBox(0, 0, 600, 150), picture.Document.Root.ViewBox);
        var transform = picture.Document.Root.Children.OfType<SvgGroup>().Single().Transform!.Value;
        Assert.Equal(((float)expected.Scale, (float)expected.OffsetX, (float)expected.OffsetY), (transform.M11, transform.M31, transform.M32));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderSvg(0, 10, null, Ct));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderSvg(10, Surface.MaxDimension + 1, null, Ct));
    }

    /// <summary>
    ///     Validates that the export delivers the reports of the render of the same options, in the same order and on the calling thread (the
    ///     warnings, the information, and the unsupported features), that strict mode stops at the same first feature, and that a chart that fails
    ///     the render fails the export with the same error.
    /// </summary>
    [Fact]
    public void CanvasNetVegaLite_SvgExport_Reports_AreThoseOfTheRender()
    {
        // Arrange
        var fixture = VegaLiteDocument.Open(Path.Join(AppContext.BaseDirectory, "Fixtures", "unsupported.vl.json"));
        var forRaster = new List<string>();
        var forSvg = new List<string>();
        VegaLiteRenderOptions Options(List<string> into) => new()
        {
            WarningHandler = w => into.Add("warning " + w.Message),
            InfoHandler = i => into.Add("info " + i.Message),
            UnsupportedFeatureHandler = u => into.Add("unsupported " + u.Feature + " " + u.Location.Pointer),
        };

        // Act
        using var raster = fixture.Render(Options(forRaster), Ct);
        var picture = fixture.RenderSvg(Options(forSvg), Ct);
        var strict = new VegaLiteRenderOptions { ThrowOnUnsupportedFeature = true };
        var rasterFailure = Assert.Throws<VegaLiteUnsupportedFeatureException>(() => fixture.Render(strict, Ct));
        var svgFailure = Assert.Throws<VegaLiteUnsupportedFeatureException>(() => fixture.RenderSvg(strict, Ct));

        // Assert
        Assert.NotEmpty(forRaster);
        Assert.Equal(forRaster, forSvg);
        Assert.Equal((raster.Width, raster.Height), (picture.Width, picture.Height));
        Assert.Equal((rasterFailure.Feature, rasterFailure.Location), (svgFailure.Feature, svgFailure.Location));
        Assert.Throws<ArgumentException>(() => VegaLiteDocument.Parse(BarChart).RenderSvg(new VegaLiteRenderOptions { Parameters = new Dictionary<string, object?> { ["nope"] = 1 } }, Ct));
        Assert.Throws<ArgumentOutOfRangeException>(() => VegaLiteDocument.Parse(BarChart).RenderSvg(new VegaLiteRenderOptions { Scale = 100000 }, Ct));
        var limits = new VegaLiteRenderOptions { Limits = new VegaLiteLimits { MaxSceneItems = 5 } };
        var rasterLimit = Assert.Throws<VegaLiteRenderException>(() => VegaLiteDocument.Parse(BarChart).Render(limits, Ct));
        var svgLimit = Assert.Throws<VegaLiteRenderException>(() => VegaLiteDocument.Parse(BarChart).RenderSvg(limits, Ct));
        Assert.Equal(rasterLimit.Message, svgLimit.Message);
    }

    /// <summary>
    ///     Validates that the position handler of the options is not called by the export (positions are positions in the pixels of a surface),
    ///     and that the reports of a render with a handler are still delivered.
    /// </summary>
    [Fact]
    public void CanvasNetVegaLite_SvgExport_Positions_AreNotReported()
    {
        // Arrange
        var document = VegaLiteDocument.Parse(BarChart);
        var forRaster = new List<ImagePosition>();
        var forSvg = new List<ImagePosition>();

        // Act
        using var raster = document.Render(new VegaLiteRenderOptions { PositionHandler = forRaster.Add }, Ct);
        var picture = document.RenderSvg(new VegaLiteRenderOptions { PositionHandler = forSvg.Add }, Ct);

        // Assert
        Assert.NotEmpty(forRaster);
        Assert.Empty(forSvg);
        Assert.Equal((raster.Width, raster.Height), (picture.Width, picture.Height));
    }

    /// <summary>
    ///     Validates that the written SVG is well-formed XML in the SVG namespace, that it is the same text on every call, that it names the
    ///     bundled fonts first, and that nothing the SVG renderer would have to resolve (a style sheet, a script, a link to a file) is written.
    /// </summary>
    [Fact]
    public void CanvasNetVegaLite_SvgExport_WrittenSvg_IsWellFormedAndDeterministic()
    {
        // Arrange
        var document = VegaLiteDocument.Parse(BarChart);

        // Act
        var first = document.RenderSvg(null, Ct).ToSvgText();
        var second = document.RenderSvg(null, Ct).ToSvgText();
        var parsed = XDocument.Parse(first);

        // Assert
        Assert.Equal(first, second);
        Assert.Equal("{http://www.w3.org/2000/svg}svg", parsed.Root!.Name.ToString());
        Assert.Contains("font-family=\"'Liberation Sans', Arial, Helvetica, sans-serif\"", first, StringComparison.Ordinal);
        Assert.DoesNotContain("<style", first, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", first, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("href=\"http", first, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Validates that the pictures of an image mark are embedded as PNG <c>image</c> elements in the boxes the raster picture draws them in,
    ///     that the resolver is asked for each distinct link once, and that the chart draws the same number of pictures as the raster does.
    /// </summary>
    [Fact]
    public void CanvasNetVegaLite_SvgExport_ImageMarkPictures_AreEmbedded()
    {
        // Arrange
        var chart = VegaLiteDocument.Open(Path.Join(AppContext.BaseDirectory, "Gallery", "14-image-marks.vl.json"));
        var resolver = new SolidResolver();

        // Act
        var picture = chart.RenderSvg(new VegaLiteRenderOptions { ImageResolver = resolver }, Ct);

        // Assert
        var images = Nodes(picture).OfType<SvgImage>().ToList();
        Assert.Equal(5, images.Count);
        Assert.Equal(["gallery-badge.svg", "gallery-flag.svg"], resolver.Links.Order(StringComparer.Ordinal).Distinct());
        Assert.All(images, image =>
        {
            Assert.Equal(SvgHrefKind.Data, image.Href!.Value.Kind);
            Assert.StartsWith("data:image/png;base64,", image.Href.Value.Raw, StringComparison.Ordinal);
            Assert.Equal((32f, 32f), (image.Width!.Value.Value, image.Height!.Value.Value));
        });
    }

    /// <summary>
    ///     Validates that a picture that is not drawn is reported and not lost silently: a resolver that finds nothing gives the unresolved-picture
    ///     warning for each link and writes no picture, and a chart without a resolver reports the image mark as an unsupported feature, as the
    ///     raster render does.
    /// </summary>
    [Fact]
    public void CanvasNetVegaLite_SvgExport_PicturesThatAreNotDrawn_AreReported()
    {
        // Arrange
        var chart = VegaLiteDocument.Open(Path.Join(AppContext.BaseDirectory, "Gallery", "14-image-marks.vl.json"));
        var warnings = new List<string>();
        var unsupported = new List<string>();

        // Act
        var missing = chart.RenderSvg(new VegaLiteRenderOptions { ImageResolver = new SolidResolver { Missing = true }, WarningHandler = w => warnings.Add(w.Message) }, Ct);
        var none = chart.RenderSvg(new VegaLiteRenderOptions { UnsupportedFeatureHandler = u => unsupported.Add(u.Feature) }, Ct);

        // Assert
        Assert.Empty(Nodes(missing).OfType<SvgImage>());
        Assert.Equal(2, warnings.Count(w => w.StartsWith("vl-mark-image-unresolved:", StringComparison.Ordinal)));
        Assert.Empty(Nodes(none).OfType<SvgImage>());
        Assert.Equal(["vl-mark-image"], unsupported);
    }

    /// <summary>
    ///     Validates the limits of the export: the pixels of the embedded pictures count against the limit of painted pixels and the failure names
    ///     it with the location of the mark, and the limit of pictures is the loader's.
    /// </summary>
    [Fact]
    public void CanvasNetVegaLite_SvgExport_Limits_AreThoseOfThePictures()
    {
        // Arrange
        var chart = VegaLiteDocument.Open(Path.Join(AppContext.BaseDirectory, "Gallery", "14-image-marks.vl.json"));
        var resolver = new SolidResolver();

        // Act
        var pixels = Assert.Throws<VegaLiteRenderException>(() => chart.RenderSvg(new VegaLiteRenderOptions { ImageResolver = resolver, Limits = new VegaLiteLimits { MaxPaintedPixels = 3000 } }, Ct));
        var pictures = Assert.Throws<VegaLiteRenderException>(() => chart.RenderSvg(new VegaLiteRenderOptions { ImageResolver = new SolidResolver(), Limits = new VegaLiteLimits { MaxImages = 1 } }, Ct));

        // Assert
        Assert.Contains("MaxPaintedPixels", pixels.Message, StringComparison.Ordinal);
        Assert.True(pixels.Location.IsKnown);
        Assert.Contains("MaxImages", pictures.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that text that XML cannot carry (a control character in the data or in the title) is written as U+FFFD and reported as the
    ///     missing-glyph warning, as the raster picture reports the glyph that cannot be drawn.
    /// </summary>
    [Fact]
    public void CanvasNetVegaLite_SvgExport_TextXmlCannotCarry_IsReplacedAndReported()
    {
        // Arrange
        const string Json = """
            { "title": "a\u0001b", "width": 100, "height": 60,
              "data": { "values": [ { "k": "x\u0002y", "v": 3 } ] },
              "mark": "bar",
              "encoding": { "x": { "field": "k", "type": "nominal" }, "y": { "field": "v", "type": "quantitative" } } }
            """;
        var warnings = new List<string>();

        // Act
        var picture = VegaLiteDocument.Parse(Json).RenderSvg(new VegaLiteRenderOptions { WarningHandler = w => warnings.Add(w.Message) }, Ct);
        var written = picture.ToSvgText();

        // Assert
        Assert.Equal("a\ufffdb", picture.Document.Root.Extras!.Title);
        Assert.Contains("x\ufffdy", Texts(picture));
        Assert.Contains(warnings, w => w.StartsWith("vl-text-missing-glyph:", StringComparison.Ordinal) && w.Contains("SVG cannot carry", StringComparison.Ordinal));
        Assert.NotNull(XDocument.Parse(written).Root);
    }

    /// <summary>
    ///     Validates that every chart of the gallery exports with the strict policy and no warning, at the size of its raster picture, with marks
    ///     and text in it.
    /// </summary>
    /// <param name="name">The file name of the specification.</param>
    [Theory]
    [MemberData(nameof(Gallery))]
    public void CanvasNetVegaLite_SvgExport_Gallery_ExportsEveryChartStrict(string name)
    {
        // Arrange
        var chart = VegaLiteDocument.Open(Path.Join(AppContext.BaseDirectory, "Gallery", name));
        var warnings = new List<string>();
        var options = new VegaLiteRenderOptions { ThrowOnUnsupportedFeature = true, ImageResolver = new SolidResolver(), WarningHandler = w => warnings.Add(w.Message) };

        // Act
        var size = chart.Measure(options, Ct);
        var picture = chart.RenderSvg(options, Ct);

        // Assert
        Assert.Empty(warnings);
        Assert.Equal((size.Width, size.Height), (picture.Width, picture.Height));
        Assert.NotEmpty(Texts(picture));
        Assert.True(Nodes(picture).Count > 20, $"{name} has no marks");
    }

    /// <summary>
    ///     Validates that a canceled token stops the export, whether it is canceled before the call or when the paint stage starts (a known point
    ///     inside the work, not a delay), and that the stage never finishes.
    /// </summary>
    [Fact]
    public void CanvasNetVegaLite_SvgExport_Cancellation_StopsTheWork()
    {
        // Arrange
        var document = VegaLiteDocument.Parse(BarChart);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        using var atPaint = new CancellationTokenSource();
        var stages = new List<string>();
        var previous = VegaLiteDocument.StageHookForCurrentThread;

        // Act and assert
        Assert.Throws<OperationCanceledException>(() => document.RenderSvg(null, canceled.Token));
        Assert.Throws<OperationCanceledException>(() => document.RenderSvg(100, 100, null, canceled.Token));
        try
        {
            VegaLiteDocument.StageHookForCurrentThread = (stage, finished) =>
            {
                stages.Add($"{stage}:{finished}");
                if (stage == "paint" && !finished)
                {
                    atPaint.Cancel();
                }
            };
            Assert.Throws<OperationCanceledException>(() => document.RenderSvg(null, atPaint.Token));
        }
        finally
        {
            VegaLiteDocument.StageHookForCurrentThread = previous;
        }

        Assert.Equal(["paint:False"], stages);
    }
}
