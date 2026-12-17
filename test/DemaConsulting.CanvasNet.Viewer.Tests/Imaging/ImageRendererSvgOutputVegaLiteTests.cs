using System.Xml.Linq;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Viewer.Tests.Imaging;

/// <summary>
///     Unit tests for the SVG output of the render operation for a Vega-Lite chart: the chart written through the typed SVG model at
///     the size of its raster picture, over its own background unless the options give one, with the parameters, the pictures of its image
///     marks, the notes, the strict policy, and the errors of the pixel output.
/// </summary>
public class ImageRendererSvgOutputVegaLiteTests
{
    /// <summary>The SVG namespace.</summary>
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";

    /// <summary>A chart with a numeric parameter that a filter reads, so the parameter changes the number of bars.</summary>
    private const string ParameterChart =
        "{\"params\":[{\"name\":\"cutoff\",\"value\":1}],\"data\":{\"values\":[{\"x\":1,\"y\":3},{\"x\":2,\"y\":5}]},"
        + "\"transform\":[{\"filter\":\"datum.x >= cutoff\"}],\"width\":50,\"height\":50,\"mark\":\"bar\","
        + "\"encoding\":{\"x\":{\"field\":\"x\",\"type\":\"ordinal\"},\"y\":{\"field\":\"y\",\"type\":\"quantitative\"}}}";

    /// <summary>A chart that shows the picture <c>logo.png</c> as an image mark.</summary>
    private const string PictureChart =
        "{\"width\":120,\"height\":80,\"data\":{\"values\":[{\"x\":1,\"y\":2,\"u\":\"logo.png\"}]},\"mark\":{\"type\":\"image\",\"width\":20,\"height\":20},"
        + "\"encoding\":{\"x\":{\"field\":\"x\",\"type\":\"quantitative\"},\"y\":{\"field\":\"y\",\"type\":\"quantitative\"},\"url\":{\"field\":\"u\",\"type\":\"nominal\"}}}";

    /// <summary>
    ///     Renders a source to an SVG output.
    /// </summary>
    /// <param name="path">The input path.</param>
    /// <param name="output">The output path.</param>
    /// <param name="source">The loading options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The result.</returns>
    private static RenderResult Render(string path, string output, SourceOptions? source = null) =>
        ImageRenderer.Execute(SourceLoader.Probe(path), new RenderRequest(output) { Source = source ?? new SourceOptions() });

    /// <summary>
    ///     Test that a chart is written as an SVG of the size of its picture, as the SVG format with the same facts a raster output has,
    ///     with the marks and text of the chart over the white background, the class of each item, and the time zone of the render.
    /// </summary>
    [Fact]
    public void ImageRenderer_Execute_VegaLiteToSvg_WritesTheChartAtThePictureSize()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteText(directory.Path, "bars.vl.json", FixtureFactory.TwoBarChart);
        var output = directory.Combine("bars.svg");
        var natural = SourceLoader.Probe(input);

        // Act
        var result = Render(input, output);

        // Assert: one page of the SVG format at the natural size, and the facts of the file
        var page = Assert.Single(result.Pages);
        Assert.Equal((OutputFormat.Svg, natural.Width, natural.Height, false), (page.Result.Format, page.Result.Width, page.Result.Height, page.Result.Flattened));
        Assert.Equal(new FileInfo(output).Length, page.Result.Bytes);
        Assert.Equal(["render"], page.Operations.Select(o => o.Op));
        Assert.Contains(page.Operations[0].Fields, f => f is { Key: "format", Value: "svg" });
        Assert.Contains(page.Operations[0].Fields, f => f is { Key: "timeZone", Value: "UTC" });
        Assert.Empty(page.Diagnostics);

        // Assert: well-formed SVG of that size, the chart's own white background first, two bars, and text
        var root = XDocument.Load(output).Root!;
        Assert.Equal(Svg + "svg", root.Name);
        Assert.Equal(natural.Width.ToString(System.Globalization.CultureInfo.InvariantCulture), root.Attribute("width")!.Value);
        Assert.Equal("#ffffff", (string?)root.Elements(Svg + "rect").First().Attribute("fill"), ignoreCase: true);
        Assert.Equal(2, root.Descendants(Svg + "rect").Count(r => (string?)r.Attribute("class") == "vl-mark-bar"));
        Assert.NotEmpty(root.Descendants(Svg + "text"));
        Assert.DoesNotContain(root.Descendants(), element => element.Name.LocalName is "script" or "style");
        Assert.Empty(Directory.GetFiles(directory.Path, ".canvasnet-*"));
    }

    /// <summary>
    ///     Test that the scale and a requested size size the SVG as they size the pixels, and that a background of the options replaces the
    ///     background of the chart (a transparent one leaves no rectangle of the picture's size).
    /// </summary>
    [Fact]
    public void ImageRenderer_Execute_VegaLiteToSvg_FollowsScaleSizeAndBackground()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteText(directory.Path, "bars.vl.json", FixtureFactory.TwoBarChart);
        using var scaled = SourceLoader.Load(input, new SourceOptions { Scale = 2 });

        // Act
        var twice = Render(input, directory.Combine("twice.svg"), new SourceOptions { Scale = 2 });
        var boxed = Render(input, directory.Combine("boxed.svg"), new SourceOptions { Width = 100, Height = 100 });
        var colored = Render(input, directory.Combine("colored.svg"), new SourceOptions { Background = new Rgba32(255, 0, 0, 255) });
        _ = Render(input, directory.Combine("clear.svg"), new SourceOptions { Background = new Rgba32(0, 0, 0, 0) });
        var filled = XDocument.Load(directory.Combine("colored.svg")).Root!;
        var transparent = XDocument.Load(directory.Combine("clear.svg")).Root!;

        // Assert: the sizes are those of the raster pictures
        Assert.Equal((scaled.Surface.Width, scaled.Surface.Height), (twice.Pages[0].Result.Width, twice.Pages[0].Result.Height));
        Assert.Equal((100, 100), (boxed.Pages[0].Result.Width, boxed.Pages[0].Result.Height));

        // Assert: the background replaces the chart's, and a transparent one leaves no rectangle of the picture's size
        Assert.Equal("#ff0000", (string?)filled.Elements(Svg + "rect").First().Attribute("fill"), ignoreCase: true);
        Assert.Contains(colored.Pages[0].Operations[0].Fields, f => f is { Key: "background", Value: "#FF0000" });
        Assert.DoesNotContain(transparent.Elements(Svg + "rect"), rect => (string?)rect.Attribute("width") == transparent.Attribute("width")!.Value);
    }

    /// <summary>
    ///     Test that the parameters of the options and of the fragment of the input are applied and named in the operation, that the chart is
    ///     measured again with them (the size is that of the pixels), and that a parameter the chart does not declare is the
    ///     <c>vega-lite-error</c> of the pixels.
    /// </summary>
    [Fact]
    public void ImageRenderer_Execute_VegaLiteToSvg_AppliesParameters()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteText(directory.Path, "chart.vl.json", ParameterChart);
        var withParameter = new SourceOptions { VegaLite = new ChartOptions { Parameters = new Dictionary<string, object?> { ["cutoff"] = 2.0 } } };
        var unknown = new SourceOptions { VegaLite = new ChartOptions { Parameters = new Dictionary<string, object?> { ["nope"] = 2.0 } } };
        using var raster = SourceLoader.Load(input, withParameter);

        // Act
        var defaults = Render(input, directory.Combine("defaults.svg"));
        var changed = Render(input, directory.Combine("changed.svg"), withParameter);
        var failure = Assert.Throws<ViewerException>(() => Render(input, directory.Combine("unknown.svg"), unknown));

        // Assert: one bar fewer, the parameter named in the operation, and the size of the pixels with the parameter
        Assert.Equal(2, XDocument.Load(directory.Combine("defaults.svg")).Root!.Descendants(Svg + "rect").Count(r => (string?)r.Attribute("class") == "vl-mark-bar"));
        Assert.Single(XDocument.Load(directory.Combine("changed.svg")).Root!.Descendants(Svg + "rect"), r => (string?)r.Attribute("class") == "vl-mark-bar");
        Assert.Contains(changed.Pages[0].Operations[0].Fields, f => f.Key == "params" && f.Value is IEnumerable<string> values && values.Contains("cutoff=2"));
        Assert.DoesNotContain(defaults.Pages[0].Operations[0].Fields, f => f.Key == "params");
        Assert.Equal((raster.Surface.Width, raster.Surface.Height), (changed.Pages[0].Result.Width, changed.Pages[0].Result.Height));
        Assert.Equal(ErrorCodes.VegaLiteError, failure.Code);
        Assert.False(File.Exists(directory.Combine("unknown.svg")));
    }

    /// <summary>
    ///     Test that a construct that is not drawn is reported as the unsupported note of the pixel output, that strict mode fails with
    ///     <c>unsupported-feature</c> and writes nothing, that a chart with an error is <c>vega-lite-error</c>, and that feature positions are
    ///     refused with <c>usage-error</c> rather than dropped.
    /// </summary>
    [Fact]
    public void ImageRenderer_Execute_VegaLiteToSvg_ReportsNotesStrictErrorsAndPositions()
    {
        // Arrange
        using var directory = new TempDirectory();
        var shapes = FixtureFactory.WriteText(
            directory.Path,
            "shapes.vl.json",
            "{\"data\": {\"values\": [{\"v\": 1}]}, \"mark\": \"geoshape\", \"encoding\": {\"longitude\": {\"field\": \"v\", \"type\": \"quantitative\"}}}");
        var broken = FixtureFactory.WriteText(directory.Path, "broken.vl.json", "{\"mark\": ");
        var chart = FixtureFactory.WriteText(directory.Path, "bars.vl.json", FixtureFactory.TwoBarChart);

        // Act
        var lenient = Render(shapes, directory.Combine("shapes.svg"));
        var strict = Assert.Throws<ViewerException>(() => Render(shapes, directory.Combine("strict.svg"), new SourceOptions { Strict = true }));
        var syntax = Assert.Throws<ViewerException>(() => Render(broken, directory.Combine("broken.svg")));
        var positions = Assert.Throws<ViewerException>(() => Render(chart, directory.Combine("positions.svg"), new SourceOptions { Positions = DemaConsulting.CanvasNet.Positions.PositionSelection.Parse(["all"]) }));

        // Assert
        Assert.Contains(lenient.Pages[0].Diagnostics, d => d is { Severity: "unsupported", Code: "vl-mark-geoshape" });
        Assert.Equal(ErrorCodes.UnsupportedFeature, strict.Code);
        Assert.False(File.Exists(directory.Combine("strict.svg")));
        Assert.Equal(ErrorCodes.VegaLiteError, syntax.Code);
        Assert.False(File.Exists(directory.Combine("broken.svg")));
        Assert.Equal(ErrorCodes.UsageError, positions.Code);
        Assert.False(File.Exists(directory.Combine("positions.svg")));
    }

    /// <summary>
    ///     Test that the picture of an image mark is embedded as a PNG image through the resolver based at the folder of the chart (the same
    ///     link as for pixels, with the <c>embed</c> operation of it), and that a picture that cannot be drawn is the note of the pixel output,
    ///     is not written, and is an error under <c>--strict</c>.
    /// </summary>
    [Fact]
    public void ImageRenderer_Execute_VegaLiteToSvg_EmbedsThePicturesOfItsImageMarks()
    {
        // Arrange
        using var directory = new TempDirectory();
        File.WriteAllBytes(directory.Combine("logo.png"), ViewerFixtures.Png(40, 30, new Rgba32(0, 160, 0, 255)));
        var present = FixtureFactory.WriteText(directory.Path, "present.vl.json", PictureChart);
        var absent = FixtureFactory.WriteText(directory.Combine("empty"), "absent.vl.json", PictureChart);

        // Act
        var drawn = Render(present, directory.Combine("present.svg"));
        var missing = Render(absent, directory.Combine("absent.svg"));
        var strict = Assert.Throws<ViewerException>(() => Render(absent, directory.Combine("strict.svg"), new SourceOptions { Strict = true }));

        // Assert: the picture is an embedded PNG, and the embed operation names the link
        var root = XDocument.Load(directory.Combine("present.svg")).Root!;
        var image = Assert.Single(root.Descendants(Svg + "image"));
        var href = image.Attributes().Single(a => a.Name.LocalName == "href").Value;
        Assert.StartsWith("data:image/png;base64,", href, StringComparison.Ordinal);
        Assert.Contains(drawn.Pages[0].Operations, o => o.Op == "embed" && o.Fields.Any(f => f.Key == "href" && Equals(f.Value, "logo.png")));
        Assert.DoesNotContain(drawn.Pages[0].Diagnostics, d => d.Severity == "warning");

        // Assert: a picture that is not there is a warning, no image, and an error under strict
        Assert.Contains(missing.Pages[0].Diagnostics, d => d.Severity == "warning");
        Assert.Empty(XDocument.Load(directory.Combine("absent.svg")).Root!.Descendants(Svg + "image"));
        Assert.Equal(ErrorCodes.UnsupportedFeature, strict.Code);
        Assert.False(File.Exists(directory.Combine("strict.svg")));
    }
}
