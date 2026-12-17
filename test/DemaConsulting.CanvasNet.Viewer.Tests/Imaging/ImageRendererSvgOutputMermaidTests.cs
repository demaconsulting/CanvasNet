using System.Xml.Linq;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Viewer.Tests.Imaging;

/// <summary>
///     Unit tests for the SVG output of the render operation for a Mermaid diagram: the diagram written through the typed
///     SVG model at the size of its raster picture, transparent unless the options give a background, with the theme, the
///     pictures of its nodes, the notes, the strict policy, and the errors of the pixel output.
/// </summary>
public class ImageRendererSvgOutputMermaidTests
{
    /// <summary>The SVG namespace.</summary>
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";

    /// <summary>A flowchart of one node that shows the picture <c>logo.png</c>.</summary>
    private const string OnePicture = "flowchart LR\n  A@{ img: \"logo.png\", label: \"Logo\", pos: \"b\", w: 40, h: 30, constraint: \"on\" }\n";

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
    ///     Copies the flowchart fixture into a directory.
    /// </summary>
    /// <param name="directory">The directory.</param>
    /// <returns>The path of the copy.</returns>
    private static string CopyFlow(TempDirectory directory)
    {
        var path = directory.Combine("flow.mmd");
        File.Copy(FixtureFactory.FixturePath(Path.Join("mermaid", "flow.mmd")), path);
        return path;
    }

    /// <summary>
    ///     Test that a diagram is written as an SVG of the size of its picture, as the SVG format with the same facts a
    ///     raster output has, with paths and text, a transparent background (no rectangle of the picture's size), and the
    ///     class of each item.
    /// </summary>
    [Fact]
    public void ImageRenderer_Execute_MermaidToSvg_WritesTheDiagramAtThePictureSize()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = CopyFlow(directory);
        var output = directory.Combine("flow.svg");
        var natural = SourceLoader.Probe(input);

        // Act
        var result = Render(input, output);

        // Assert: one page of the SVG format at the natural size, and the facts of the file
        var page = Assert.Single(result.Pages);
        Assert.Equal((OutputFormat.Svg, natural.Width, natural.Height, false), (page.Result.Format, page.Result.Width, page.Result.Height, page.Result.Flattened));
        Assert.Equal(new FileInfo(output).Length, page.Result.Bytes);
        Assert.Equal(["render"], page.Operations.Select(o => o.Op));
        Assert.Contains(page.Operations[0].Fields, f => f is { Key: "format", Value: "svg" });
        Assert.Empty(page.Diagnostics);

        // Assert: well-formed SVG of that size with paths and text, and no background rectangle
        var root = XDocument.Load(output).Root!;
        Assert.Equal(Svg + "svg", root.Name);
        Assert.Equal(natural.Width.ToString(System.Globalization.CultureInfo.InvariantCulture), root.Attribute("width")!.Value);
        Assert.NotEmpty(root.Descendants(Svg + "path"));
        Assert.NotEmpty(root.Descendants(Svg + "text"));
        Assert.Contains(root.Descendants(Svg + "path"), path => ((string?)path.Attribute("class"))?.StartsWith("mermaid-", StringComparison.Ordinal) == true);
        Assert.DoesNotContain(root.Elements(Svg + "rect"), rect => (string?)rect.Attribute("width") == root.Attribute("width")!.Value);
        Assert.DoesNotContain(root.Descendants(), element => element.Name.LocalName is "script" or "style");
        Assert.Empty(Directory.GetFiles(directory.Path, ".canvasnet-*"));
    }

    /// <summary>
    ///     Test that the scale and a requested size size the SVG as they size the pixels, that a background of the options
    ///     is the first rectangle (a transparent one leaves none), and that the theme changes the drawing.
    /// </summary>
    [Fact]
    public void ImageRenderer_Execute_MermaidToSvg_FollowsScaleSizeBackgroundAndTheme()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = CopyFlow(directory);
        using var scaled = SourceLoader.Load(input, new SourceOptions { Scale = 2 });

        // Act
        var twice = Render(input, directory.Combine("twice.svg"), new SourceOptions { Scale = 2 });
        var boxed = Render(input, directory.Combine("boxed.svg"), new SourceOptions { Width = 100, Height = 100 });
        var colored = Render(input, directory.Combine("colored.svg"), new SourceOptions { Background = new Rgba32(255, 0, 0, 255) });
        _ = Render(input, directory.Combine("clear.svg"), new SourceOptions { Background = new Rgba32(0, 0, 0, 0) });
        var dark = Render(input, directory.Combine("dark.svg"), new SourceOptions { Mermaid = new DiagramOptions { Theme = "dark" } });
        var filled = XDocument.Load(directory.Combine("colored.svg")).Root!;
        var transparent = XDocument.Load(directory.Combine("clear.svg")).Root!;

        // Assert: the sizes are those of the raster pictures
        Assert.Equal((scaled.Surface.Width, scaled.Surface.Height), (twice.Pages[0].Result.Width, twice.Pages[0].Result.Height));
        Assert.Equal((100, 100), (boxed.Pages[0].Result.Width, boxed.Pages[0].Result.Height));

        // Assert: the background is the first rectangle, a transparent one leaves no rectangle of the picture's size
        Assert.Equal("#ff0000", (string?)filled.Elements(Svg + "rect").First().Attribute("fill"), ignoreCase: true);
        Assert.Contains(colored.Pages[0].Operations[0].Fields, f => f is { Key: "background", Value: "#FF0000" });
        Assert.DoesNotContain(transparent.Elements(Svg + "rect"), rect => (string?)rect.Attribute("width") == transparent.Attribute("width")!.Value);

        // Assert: the theme is part of the operation and changes the file
        Assert.Contains(dark.Pages[0].Operations[0].Fields, f => f is { Key: "theme", Value: "dark" });
        Assert.NotEqual(File.ReadAllText(directory.Combine("clear.svg")), File.ReadAllText(directory.Combine("dark.svg")));
    }

    /// <summary>
    ///     Test that a diagram that is not drawn is reported as the unsupported note of the pixel output and written as an
    ///     empty picture, that strict mode fails with <c>unsupported-feature</c> and writes nothing, that a syntax error is
    ///     <c>mermaid-error</c>, and that feature positions are refused with <c>usage-error</c> rather than dropped.
    /// </summary>
    [Fact]
    public void ImageRenderer_Execute_MermaidToSvg_ReportsNotesStrictSyntaxErrorsAndPositions()
    {
        // Arrange
        using var directory = new TempDirectory();
        var journey = directory.Combine("journey.mmd");
        File.Copy(FixtureFactory.FixturePath(Path.Join("mermaid", "journey.mmd")), journey);
        var broken = FixtureFactory.WriteText(directory.Path, "broken.mmd", "flowchart LR\n    a[open --> b\n");
        var flow = CopyFlow(directory);

        // Act
        var lenient = Render(journey, directory.Combine("journey.svg"));
        var strict = Assert.Throws<ViewerException>(() => Render(journey, directory.Combine("strict.svg"), new SourceOptions { Strict = true }));
        var syntax = Assert.Throws<ViewerException>(() => Render(broken, directory.Combine("broken.svg")));
        var positions = Assert.Throws<ViewerException>(() => Render(flow, directory.Combine("positions.svg"), new SourceOptions { Positions = DemaConsulting.CanvasNet.Positions.PositionSelection.Parse(["node"]) }));

        // Assert
        Assert.Contains(lenient.Pages[0].Diagnostics, d => d is { Severity: "unsupported", Code: "mermaid-diagram-unsupported" });
        Assert.Equal(ErrorCodes.UnsupportedFeature, strict.Code);
        Assert.False(File.Exists(directory.Combine("strict.svg")));
        Assert.Equal(ErrorCodes.MermaidError, syntax.Code);
        Assert.False(File.Exists(directory.Combine("broken.svg")));
        Assert.Equal(ErrorCodes.UsageError, positions.Code);
        Assert.False(File.Exists(directory.Combine("positions.svg")));
    }

    /// <summary>
    ///     Test that the pictures of the nodes are embedded as PNG images through the resolver based at the folder of the
    ///     diagram (the same links as for pixels, with the <c>embed</c> operation of each), and that a picture that cannot be
    ///     drawn is the note of the pixel output and an error under <c>--strict</c>.
    /// </summary>
    [Fact]
    public void ImageRenderer_Execute_MermaidToSvg_EmbedsThePicturesOfItsNodes()
    {
        // Arrange
        using var directory = new TempDirectory();
        FixtureFactory.WriteSource(directory.Path, "png");
        var png = Directory.GetFiles(directory.Path, "*.png").Single();
        File.Move(png, directory.Combine("logo.png"));
        var present = FixtureFactory.WriteText(directory.Path, "present.mmd", OnePicture);
        var absent = FixtureFactory.WriteText(directory.Combine("empty"), "absent.mmd", OnePicture);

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

    /// <summary>
    ///     Test that a diagram whose picture node has no <c>w</c> and <c>h</c> (so the picture enlarges the layout beyond what
    ///     the probe measured without pictures) reports the natural size of the drawn diagram in the facts of the page, as
    ///     the pixel output does, at the natural scale and at a scale.
    /// </summary>
    [Fact]
    public void ImageRenderer_Execute_MermaidToSvg_PictureEnlargingTheLayout_ReportsTheDrawnNaturalSize()
    {
        // Arrange
        using var directory = new TempDirectory();
        File.WriteAllBytes(directory.Combine("big.png"), ViewerFixtures.Png(400, 300, new Rgba32(0, 160, 0, 255)));
        var input = FixtureFactory.WriteText(directory.Path, "big.mmd", "flowchart LR\n    p@{ img: \"big.png\" }\n");
        var probe = SourceLoader.Probe(input);

        // Act
        var natural = Assert.Single(Render(input, directory.Combine("big.svg")).Pages);
        var doubled = Assert.Single(Render(input, directory.Combine("big2.svg"), new SourceOptions { Scale = 2 }).Pages);
        using var raster = SourceLoader.Load(input, new SourceOptions());

        // Assert: the picture enlarged the diagram, and the facts are the drawn size, as for pixels
        Assert.True(natural.Result.Width * natural.Result.Height > probe.Width * probe.Height);
        Assert.Equal((natural.Result.Width, natural.Result.Height), (natural.Info.Width, natural.Info.Height));
        Assert.Equal((raster.Info.Width, raster.Info.Height), (natural.Info.Width, natural.Info.Height));
        Assert.Equal((natural.Info.Width, natural.Info.Height), (doubled.Info.Width, doubled.Info.Height));
    }
}
