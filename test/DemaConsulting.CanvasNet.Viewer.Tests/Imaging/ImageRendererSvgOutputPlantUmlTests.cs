using System.Xml.Linq;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Viewer.Tests.Imaging;

/// <summary>
///     Unit tests for the SVG output of the render operation for a PlantUML diagram: the diagram written through the typed
///     SVG model at the size of its raster picture, over its own background unless the options replace it, with the notes,
///     the strict policy, and the errors of the pixel output.
/// </summary>
public class ImageRendererSvgOutputPlantUmlTests
{
    /// <summary>The SVG namespace.</summary>
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";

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
    ///     Copies the sequence diagram fixture into a directory.
    /// </summary>
    /// <param name="directory">The directory.</param>
    /// <returns>The path of the copy.</returns>
    private static string CopySequence(TempDirectory directory)
    {
        var path = directory.Combine("order.puml");
        File.Copy(FixtureFactory.FixturePath(Path.Join("plantuml", "sequence.puml")), path);
        return path;
    }

    /// <summary>
    ///     Test that a diagram is written as an SVG of the size of its picture, as the SVG format with the same facts a
    ///     raster output has, with paths and text, the title, and the white background of the diagram as the first
    ///     rectangle.
    /// </summary>
    [Fact]
    public void ImageRenderer_Execute_PlantUmlToSvg_WritesTheDiagramAtThePictureSize()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = CopySequence(directory);
        var output = directory.Combine("order.svg");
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

        // Assert: well-formed SVG of that size with paths, the text of the messages, the title, and the background first
        var root = XDocument.Load(output).Root!;
        Assert.Equal(Svg + "svg", root.Name);
        Assert.Equal(natural.Width.ToString(System.Globalization.CultureInfo.InvariantCulture), root.Attribute("width")!.Value);
        Assert.Equal("Order", root.Element(Svg + "title")!.Value);
        Assert.NotEmpty(root.Descendants(Svg + "path"));
        Assert.Contains(root.Descendants(Svg + "text"), text => text.Value == "request");
        var first = root.Elements().First(element => element.Name != Svg + "title");
        Assert.Equal(Svg + "rect", first.Name);
        Assert.Equal("#ffffff", (string?)first.Attribute("fill"), ignoreCase: true);
        Assert.DoesNotContain(root.Descendants(), element => element.Name.LocalName is "script" or "style");
        Assert.Empty(Directory.GetFiles(directory.Path, ".canvasnet-*"));
    }

    /// <summary>
    ///     Test that the scale and a requested size size the SVG as they size the pixels, and that a background of the
    ///     options replaces the diagram's own (and a transparent one removes it).
    /// </summary>
    [Fact]
    public void ImageRenderer_Execute_PlantUmlToSvg_FollowsScaleSizeAndBackground()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = CopySequence(directory);
        using var scaled = SourceLoader.Load(input, new SourceOptions { Scale = 2 });

        // Act
        var twice = Render(input, directory.Combine("twice.svg"), new SourceOptions { Scale = 2 });
        var boxed = Render(input, directory.Combine("boxed.svg"), new SourceOptions { Width = 100, Height = 100 });
        var colored = Render(input, directory.Combine("colored.svg"), new SourceOptions { Background = new Rgba32(255, 0, 0, 255) });
        var clear = Render(input, directory.Combine("clear.svg"), new SourceOptions { Background = new Rgba32(0, 0, 0, 0) });
        var filled = XDocument.Load(directory.Combine("colored.svg")).Root!;
        var transparent = XDocument.Load(directory.Combine("clear.svg")).Root!;

        // Assert: the sizes are those of the raster pictures
        Assert.Equal((scaled.Surface.Width, scaled.Surface.Height), (twice.Pages[0].Result.Width, twice.Pages[0].Result.Height));
        Assert.Equal((100, 100), (boxed.Pages[0].Result.Width, boxed.Pages[0].Result.Height));

        // Assert: the background replaces the diagram's own, and a transparent one leaves no rectangle of the picture's size
        Assert.Equal("#ff0000", (string?)filled.Elements(Svg + "rect").First().Attribute("fill"), ignoreCase: true);
        Assert.Contains(colored.Pages[0].Operations[0].Fields, f => f is { Key: "background", Value: "#FF0000" });
        Assert.DoesNotContain(transparent.Elements(Svg + "rect"), rect => (string?)rect.Attribute("width") == transparent.Attribute("width")!.Value);
        Assert.Equal(clear.Pages[0].Result.Width, twice.Pages[0].Result.Width / 2);
    }

    /// <summary>
    ///     Test that a diagram that is not drawn is reported as the unsupported note of the pixel output and written as an
    ///     empty picture, that strict mode fails with <c>unsupported-feature</c> and writes nothing, that a syntax error is
    ///     <c>plantuml-error</c>, and that the included file of a diagram is read.
    /// </summary>
    [Fact]
    public void ImageRenderer_Execute_PlantUmlToSvg_ReportsNotesStrictAndSyntaxErrors()
    {
        // Arrange
        using var directory = new TempDirectory();
        var legacy = FixtureFactory.WriteText(directory.Path, "legacy.puml", "@startuml\n(*) --> First\nFirst --> Second\n@enduml\n");
        var broken = FixtureFactory.WriteText(directory.Path, "broken.puml", "@startuml\nAlice ~~ Bob\n@enduml\n");
        var included = directory.Combine("included.puml");
        File.Copy(FixtureFactory.FixturePath(Path.Join("plantuml", "included.puml")), included);
        Directory.CreateDirectory(directory.Combine("parts"));
        File.Copy(FixtureFactory.FixturePath(Path.Join("plantuml", "parts", "people.iuml")), directory.Combine("parts", "people.iuml"));

        // Act
        var lenient = Render(legacy, directory.Combine("legacy.svg"));
        var strict = Assert.Throws<ViewerException>(() => Render(legacy, directory.Combine("strict.svg"), new SourceOptions { Strict = true }));
        var syntax = Assert.Throws<ViewerException>(() => Render(broken, directory.Combine("broken.svg")));
        _ = Render(included, directory.Combine("included.svg"));

        // Assert
        Assert.Contains(lenient.Pages[0].Diagnostics, d => d is { Severity: "unsupported", Code: "plantuml-diagram-unsupported" });
        Assert.Equal(ErrorCodes.UnsupportedFeature, strict.Code);
        Assert.False(File.Exists(directory.Combine("strict.svg")));
        Assert.Equal(ErrorCodes.PlantUmlError, syntax.Code);
        Assert.False(File.Exists(directory.Combine("broken.svg")));
        Assert.Contains(XDocument.Load(directory.Combine("included.svg")).Descendants(Svg + "text"), text => text.Value == "hello");
    }
}
