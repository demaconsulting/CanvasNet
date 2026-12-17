using System.Text.Json;
using System.Xml.Linq;

namespace DemaConsulting.CanvasNet.Tool.Tests;

/// <summary>
///     System-level tests of the SVG output of the render command: an output named <c>.svg</c> writes SVG for a MathML
///     equation, a Mermaid diagram, a PlantUML diagram, a Vega-Lite chart, and an SVG drawing, and fails with a stable code for
///     every other input, run through the whole tool (the
///     process test also proves that the SVG model assembly loads next to the tool).
/// </summary>
public partial class CanvasNetToolTests
{
    /// <summary>The SVG namespace.</summary>
    private static readonly XNamespace SvgNamespace = "http://www.w3.org/2000/svg";

    /// <summary>
    ///     Test that the tool, run as a real process, writes an equation as an SVG of the size that <c>info</c> reports for its
    ///     picture, with the result document naming the format, and lists the SVG output format.
    /// </summary>
    [Fact]
    public void CanvasNetTool_SvgOutput_MathMlAsProcess_WritesSvgOfThePictureSize()
    {
        // Arrange: the quadratic formula and an output path
        using var directory = new TempDirectory();
        var input = directory.Combine("quadratic.mml");
        File.Copy(FixtureFactory.FixturePath(Path.Join("mathml", "quadratic.mml")), input);
        var output = directory.Combine("quadratic.svg");

        // Act
        var infoExitCode = Runner.Run(out var info, "dotnet", _dllPath, "info", input, "--json");
        var renderExitCode = Runner.Run(out var render, "dotnet", _dllPath, "render", input, "-o", output, "--strict", "--json");
        var formatsExitCode = Runner.Run(out var formats, "dotnet", _dllPath, "formats", "--json");

        // Assert: the result document names the SVG format and the size info reported
        Assert.Equal(0, infoExitCode);
        Assert.Equal(0, renderExitCode);
        using var infoDocument = JsonDocument.Parse(info);
        using var renderDocument = JsonDocument.Parse(render);
        var size = infoDocument.RootElement.GetProperty("image");
        var written = renderDocument.RootElement.GetProperty("outputs")[0];
        Assert.Equal("svg", written.GetProperty("format").GetString());
        Assert.Equal(size.GetProperty("width").GetInt32(), written.GetProperty("width").GetInt32());
        Assert.Equal(size.GetProperty("height").GetInt32(), written.GetProperty("height").GetInt32());
        Assert.Equal(new FileInfo(output).Length, written.GetProperty("bytes").GetInt64());
        Assert.Empty(renderDocument.RootElement.GetProperty("diagnostics").EnumerateArray());

        // Assert: the file is SVG with the equation as text, and the formats list the output
        var root = XDocument.Load(output).Root!;
        Assert.Equal(SvgNamespace + "svg", root.Name);
        Assert.Equal(size.GetProperty("width").GetInt32().ToString(System.Globalization.CultureInfo.InvariantCulture), root.Attribute("width")!.Value);
        Assert.NotEmpty(root.Descendants(SvgNamespace + "text"));
        Assert.Equal(0, formatsExitCode);
        Assert.Contains("\"format\":\"svg\",\"extensions\":[\".svg\"]", formats, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that an SVG drawing is written back sanitized with its drops reported as notes (and as an error under
    ///     <c>--strict</c>), and that the scale and the display fragment of an equation size the SVG.
    /// </summary>
    [Fact]
    public void CanvasNetTool_SvgOutput_SvgDrawingAndEquationOptions()
    {
        // Arrange
        using var directory = new TempDirectory();
        var drawing = FixtureFactory.WriteText(
            directory.Path,
            "drawing.svg",
            "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"40\" height=\"20\"><bogus/><rect width=\"10\" height=\"10\"/></svg>");
        var equation = directory.Combine("quadratic.mml");
        File.Copy(FixtureFactory.FixturePath(Path.Join("mathml", "quadratic.mml")), equation);

        // Act
        var (cleanExit, cleanOut, _) = ToolHost.Invoke("render", drawing, "-o", directory.Combine("clean.svg"), "--json");
        var (strictExit, strictOut, _) = ToolHost.Invoke("render", drawing, "-o", directory.Combine("strict.svg"), "--strict", "--json");
        var (naturalExit, naturalOut, _) = ToolHost.Invoke("render", equation, "-o", directory.Combine("natural.svg"), "--json");
        var (doubleExit, doubleOut, _) = ToolHost.Invoke("render", equation, "--scale", "2", "-o", directory.Combine("double.svg"), "--json");
        var (inlineExit, inlineOut, _) = ToolHost.Invoke("render", equation + "#display=inline", "-o", directory.Combine("inline.svg"), "--json");

        // Assert: the drawing is clean, the drop is a note, and strict refuses it
        Assert.Equal(0, cleanExit);
        using var clean = JsonDocument.Parse(cleanOut);
        Assert.Contains(clean.RootElement.GetProperty("diagnostics").EnumerateArray(), d => d.GetProperty("severity").GetString() == "unsupported");
        Assert.DoesNotContain("bogus", File.ReadAllText(directory.Combine("clean.svg")), StringComparison.Ordinal);
        Assert.Equal(1, strictExit);
        Assert.Contains("\"code\":\"unsupported-feature\"", strictOut, StringComparison.Ordinal);
        Assert.False(File.Exists(directory.Combine("strict.svg")));

        // Assert: the scale lays the equation out again at twice the size (rounded out at that scale, so within a pixel
        // or two of double), the fragment lays the equation out inline
        Assert.Equal((0, 0, 0), (naturalExit, doubleExit, inlineExit));
        var natural = WrittenSize(naturalOut);
        var doubled = WrittenSize(doubleOut);
        Assert.InRange(doubled.Width, (natural.Width * 2) - 2, (natural.Width * 2) + 2);
        Assert.InRange(doubled.Height, (natural.Height * 2) - 2, (natural.Height * 2) + 2);
        Assert.True(WrittenSize(inlineOut).Width < natural.Width);
    }

    /// <summary>
    ///     Test that a PlantUML diagram is written as SVG at the size <c>info</c> reports for its picture (and at the scale
    ///     and box that size the pixels), as paths and text over the diagram's own background, that the result document
    ///     names the format, and that a diagram that is not drawn is a note (an error under <c>--strict</c>).
    /// </summary>
    [Fact]
    public void CanvasNetTool_SvgOutput_PlantUml_WritesPathsAndTextAtThePictureSize()
    {
        // Arrange
        using var directory = new TempDirectory();
        var diagram = FixtureFactory.WriteText(directory.Path, "talk.puml", "@startuml\ntitle Talk\nAlice -> Bob : Hello\nBob --> Alice : Hi\n@enduml\n");
        var legacy = FixtureFactory.WriteText(directory.Path, "legacy.puml", "@startuml\n(*) --> First\nFirst --> Second\n@enduml\n");
        var output = directory.Combine("talk.svg");

        // Act
        var (infoExit, infoOut, _) = ToolHost.Invoke("info", diagram, "--json");
        var (renderExit, renderOut, _) = ToolHost.Invoke("render", diagram, "-o", output, "--strict", "--json");
        var (doubleExit, doubleOut, _) = ToolHost.Invoke("render", diagram, "--scale", "2", "-o", directory.Combine("double.svg"), "--json");
        var (boxExit, boxOut, _) = ToolHost.Invoke("render", diagram, "--width", "300", "--height", "200", "-o", directory.Combine("box.svg"), "--json");
        var (legacyExit, legacyOut, _) = ToolHost.Invoke("render", legacy, "-o", directory.Combine("legacy.svg"), "--json");
        var (strictExit, strictOut, _) = ToolHost.Invoke("render", legacy, "-o", directory.Combine("strict.svg"), "--strict", "--json");

        // Assert: the result document names the SVG format and the size info reported
        Assert.Equal((0, 0, 0, 0, 0), (infoExit, renderExit, doubleExit, boxExit, legacyExit));
        using var infoDocument = JsonDocument.Parse(infoOut);
        using var renderDocument = JsonDocument.Parse(renderOut);
        var size = infoDocument.RootElement.GetProperty("image");
        var written = renderDocument.RootElement.GetProperty("outputs")[0];
        Assert.Equal("svg", written.GetProperty("format").GetString());
        Assert.Equal(size.GetProperty("width").GetInt32(), written.GetProperty("width").GetInt32());
        Assert.Equal(size.GetProperty("height").GetInt32(), written.GetProperty("height").GetInt32());
        Assert.Equal(new FileInfo(output).Length, written.GetProperty("bytes").GetInt64());
        Assert.Empty(renderDocument.RootElement.GetProperty("diagnostics").EnumerateArray());

        // Assert: the file is SVG with the diagram as paths and text, and its title
        var root = XDocument.Load(output).Root!;
        Assert.Equal(SvgNamespace + "svg", root.Name);
        Assert.Equal("Talk", root.Element(SvgNamespace + "title")!.Value);
        Assert.NotEmpty(root.Descendants(SvgNamespace + "path"));
        Assert.Contains(root.Descendants(SvgNamespace + "text"), text => text.Value == "Hello");

        // Assert: the scale and the box size the picture as they size the pixels
        var natural = WrittenSize(renderOut);
        var doubled = WrittenSize(doubleOut);
        Assert.InRange(doubled.Width, (natural.Width * 2) - 2, (natural.Width * 2) + 2);
        Assert.Equal((300, 200), WrittenSize(boxOut));

        // Assert: a diagram that is not drawn is a note, and strict refuses it and writes nothing
        using var legacyDocument = JsonDocument.Parse(legacyOut);
        Assert.Contains(legacyDocument.RootElement.GetProperty("diagnostics").EnumerateArray(), d => d.GetProperty("code").GetString() == "plantuml-diagram-unsupported");
        Assert.Equal(1, strictExit);
        Assert.Equal("unsupported-feature", ErrorCodeOf(strictOut));
        Assert.False(File.Exists(directory.Combine("strict.svg")));
    }

    /// <summary>
    ///     Test that every other input fails with <c>unsupported-format</c> and the pixel operations with
    ///     <c>usage-error</c>, as the JSON failure document, writing nothing; and that another command that writes pixels
    ///     refuses an SVG output.
    /// </summary>
    [Fact]
    public void CanvasNetTool_SvgOutput_UnsupportedInputsAndOperations_FailWithStableCodes()
    {
        // Arrange: a PNG and an equation
        using var directory = new TempDirectory();
        var png = FixtureFactory.WriteSource(directory.Path, "png");
        var equation = directory.Combine("quadratic.mml");
        File.Copy(FixtureFactory.FixturePath(Path.Join("mathml", "quadratic.mml")), equation);
        var output = directory.Combine("out.svg");

        // Act
        var (otherExit, otherOut, otherErr) = ToolHost.Invoke("render", png, "-o", output, "--json");
        var (operationExit, operationOut, _) = ToolHost.Invoke("render", equation, "--rotate", "90", "-o", output, "--json");
        var (cropExit, cropOut, _) = ToolHost.Invoke("crop", equation, "0,0,10,10", "-o", output, "--json");
        var (montageExit, montageOut, _) = ToolHost.Invoke("montage", png, "-o", output, "--json");
        var (montageFormatExit, montageFormatOut, _) = ToolHost.Invoke("montage", png, "-o", directory.Combine("sheet.png"), "--format", "svg", "--json");

        // Assert: the stable codes in the failure documents, the error line, and nothing written
        Assert.Equal(1, otherExit);
        Assert.Equal("unsupported-format", ErrorCodeOf(otherOut));
        Assert.Contains("Error: unsupported-format:", otherErr, StringComparison.Ordinal);
        Assert.Equal((1, "usage-error"), (operationExit, ErrorCodeOf(operationOut)));
        Assert.Equal((1, "usage-error"), (cropExit, ErrorCodeOf(cropOut)));
        Assert.Equal((1, "usage-error"), (montageExit, ErrorCodeOf(montageOut)));
        Assert.Equal((1, "usage-error"), (montageFormatExit, ErrorCodeOf(montageFormatOut)));
        Assert.False(File.Exists(output));
        Assert.False(File.Exists(directory.Combine("sheet.png")));
    }

    /// <summary>
    ///     Test that <c>--format svg</c> selects SVG output as the extension does (same input rules and errors), and wins
    ///     over a mismatched extension as every format option does, while <c>--format png</c> wins over <c>.svg</c>.
    /// </summary>
    [Fact]
    public void CanvasNetTool_SvgOutput_FormatOption_SelectsSvgLikeTheExtension()
    {
        // Arrange
        using var directory = new TempDirectory();
        var equation = directory.Combine("quadratic.mml");
        File.Copy(FixtureFactory.FixturePath(Path.Join("mathml", "quadratic.mml")), equation);
        var png = FixtureFactory.WriteSource(directory.Path, "png");

        // Act
        var (svgExit, svgOut, _) = ToolHost.Invoke("render", equation, "--format", "svg", "-o", directory.Combine("named.txt"), "--json");
        var (pixelExit, _, _) = ToolHost.Invoke("render", equation, "--format", "png", "-o", directory.Combine("pixels.svg"));
        var (otherExit, otherOut, _) = ToolHost.Invoke("render", png, "--format", "svg", "-o", directory.Combine("other.txt"), "--json");
        var (operationExit, operationOut, _) = ToolHost.Invoke("render", equation, "--format", "svg", "--rotate", "90", "-o", directory.Combine("rot.txt"), "--json");

        // Assert: SVG text under the given name, a PNG under an .svg name, and the same errors as for the extension
        Assert.Equal(0, svgExit);
        using (var document = JsonDocument.Parse(svgOut))
        {
            Assert.Equal("svg", document.RootElement.GetProperty("outputs")[0].GetProperty("format").GetString());
        }

        Assert.StartsWith("<svg", File.ReadAllText(directory.Combine("named.txt")), StringComparison.Ordinal);
        Assert.Equal(0, pixelExit);
        Assert.Equal(0x89, File.ReadAllBytes(directory.Combine("pixels.svg"))[0]);
        Assert.Equal((1, "unsupported-format"), (otherExit, ErrorCodeOf(otherOut)));
        Assert.Equal((1, "usage-error"), (operationExit, ErrorCodeOf(operationOut)));
        Assert.False(File.Exists(directory.Combine("other.txt")));
        Assert.False(File.Exists(directory.Combine("rot.txt")));
    }

    /// <summary>
    ///     Test that <c>--format svg</c> writes a PlantUML diagram as SVG under any output name, with the size and the
    ///     content of the <c>.svg</c> output, that <c>--format png</c> wins over an <c>.svg</c> name, and that the image
    ///     operations stay a usage error.
    /// </summary>
    [Fact]
    public void CanvasNetTool_SvgOutput_PlantUml_FormatOptionSelectsSvgLikeTheExtension()
    {
        // Arrange
        using var directory = new TempDirectory();
        var diagram = FixtureFactory.WriteText(directory.Path, "talk.puml", "@startuml\nAlice -> Bob : Hello\n@enduml\n");

        // Act
        var (formatExit, formatOut, _) = ToolHost.Invoke("render", diagram, "--format", "svg", "-o", directory.Combine("named.txt"), "--json");
        var (extensionExit, extensionOut, _) = ToolHost.Invoke("render", diagram, "-o", directory.Combine("talk.svg"), "--json");
        var (pixelExit, _, _) = ToolHost.Invoke("render", diagram, "--format", "png", "-o", directory.Combine("pixels.svg"));
        var (operationExit, operationOut, _) = ToolHost.Invoke("render", diagram, "--format", "svg", "--rotate", "90", "-o", directory.Combine("rot.txt"), "--json");

        // Assert: SVG text under the given name, the same size and text as the extension gives, a PNG under an .svg name
        Assert.Equal((0, 0, 0), (formatExit, extensionExit, pixelExit));
        using (var document = JsonDocument.Parse(formatOut))
        {
            Assert.Equal("svg", document.RootElement.GetProperty("outputs")[0].GetProperty("format").GetString());
        }

        Assert.Equal(WrittenSize(extensionOut), WrittenSize(formatOut));
        Assert.Equal(File.ReadAllText(directory.Combine("talk.svg")), File.ReadAllText(directory.Combine("named.txt")));
        Assert.Contains(XDocument.Parse(File.ReadAllText(directory.Combine("named.txt"))).Descendants(SvgNamespace + "text"), text => text.Value == "Hello");
        Assert.Equal(0x89, File.ReadAllBytes(directory.Combine("pixels.svg"))[0]);
        Assert.Equal((1, "usage-error"), (operationExit, ErrorCodeOf(operationOut)));
        Assert.False(File.Exists(directory.Combine("rot.txt")));
    }

    /// <summary>
    ///     Test that a Mermaid diagram is written as SVG at the size <c>info</c> reports for its picture (and at the scale,
    ///     box, and theme that size and color the pixels), as paths and text without a background, that the result document
    ///     names the format, and that a diagram that is not drawn is a note (an error under <c>--strict</c>).
    /// </summary>
    [Fact]
    public void CanvasNetTool_SvgOutput_Mermaid_WritesPathsAndTextAtThePictureSize()
    {
        // Arrange
        using var directory = new TempDirectory();
        var diagram = FixtureFactory.WriteText(directory.Path, "flow.mmd", "---\ntitle: Orders\n---\nflowchart LR\n  A[Start] --> B[Ship]\n");
        var journey = FixtureFactory.WriteText(directory.Path, "journey.mmd", "journey\n  title Ducks\n");
        var output = directory.Combine("flow.svg");

        // Act
        var (infoExit, infoOut, _) = ToolHost.Invoke("info", diagram, "--json");
        var (renderExit, renderOut, _) = ToolHost.Invoke("render", diagram, "-o", output, "--strict", "--json");
        var (doubleExit, doubleOut, _) = ToolHost.Invoke("render", diagram, "--scale", "2", "-o", directory.Combine("double.svg"), "--json");
        var (boxExit, boxOut, _) = ToolHost.Invoke("render", diagram, "--width", "300", "--height", "200", "-o", directory.Combine("box.svg"), "--json");
        var (darkExit, _, _) = ToolHost.Invoke("render", diagram, "--theme", "dark", "-o", directory.Combine("dark.svg"), "--json");
        var (journeyExit, journeyOut, _) = ToolHost.Invoke("render", journey, "-o", directory.Combine("journey.svg"), "--json");
        var (strictExit, strictOut, _) = ToolHost.Invoke("render", journey, "-o", directory.Combine("strict.svg"), "--strict", "--json");
        var (positionsExit, positionsOut, _) = ToolHost.Invoke("render", diagram, "--positions", "node", "-o", directory.Combine("positions.svg"), "--json");

        // Assert: the result document names the SVG format and the size info reported
        Assert.Equal((0, 0, 0, 0, 0, 0), (infoExit, renderExit, doubleExit, boxExit, darkExit, journeyExit));
        using var infoDocument = JsonDocument.Parse(infoOut);
        using var renderDocument = JsonDocument.Parse(renderOut);
        var size = infoDocument.RootElement.GetProperty("image");
        var written = renderDocument.RootElement.GetProperty("outputs")[0];
        Assert.Equal("svg", written.GetProperty("format").GetString());
        Assert.Equal(size.GetProperty("width").GetInt32(), written.GetProperty("width").GetInt32());
        Assert.Equal(size.GetProperty("height").GetInt32(), written.GetProperty("height").GetInt32());
        Assert.Equal(new FileInfo(output).Length, written.GetProperty("bytes").GetInt64());
        Assert.Empty(renderDocument.RootElement.GetProperty("diagnostics").EnumerateArray());

        // Assert: the file is SVG with the diagram as paths and text, and its title
        var root = XDocument.Load(output).Root!;
        Assert.Equal(SvgNamespace + "svg", root.Name);
        Assert.Equal("Orders", root.Element(SvgNamespace + "title")!.Value);
        Assert.NotEmpty(root.Descendants(SvgNamespace + "path"));
        Assert.Contains(root.Descendants(SvgNamespace + "text"), text => text.Value == "Start");
        Assert.NotEqual(File.ReadAllText(output), File.ReadAllText(directory.Combine("dark.svg")));

        // Assert: the scale and the box size the picture as they size the pixels
        var natural = WrittenSize(renderOut);
        var doubled = WrittenSize(doubleOut);
        Assert.InRange(doubled.Width, (natural.Width * 2) - 2, (natural.Width * 2) + 2);
        Assert.Equal((300, 200), WrittenSize(boxOut));

        // Assert: a diagram that is not drawn is a note, strict refuses it and writes nothing, and positions are refused
        using var journeyDocument = JsonDocument.Parse(journeyOut);
        Assert.Contains(journeyDocument.RootElement.GetProperty("diagnostics").EnumerateArray(), d => d.GetProperty("code").GetString() == "mermaid-diagram-unsupported");
        Assert.Equal(1, strictExit);
        Assert.Equal("unsupported-feature", ErrorCodeOf(strictOut));
        Assert.False(File.Exists(directory.Combine("strict.svg")));
        Assert.Equal((1, "usage-error"), (positionsExit, ErrorCodeOf(positionsOut)));
        Assert.False(File.Exists(directory.Combine("positions.svg")));
    }

    /// <summary>
    ///     Test that <c>--format svg</c> writes a Mermaid diagram as SVG under any output name, with the size and the
    ///     content of the <c>.svg</c> output, that <c>--format png</c> wins over an <c>.svg</c> name, that the other Mermaid
    ///     extension is an input of the SVG output too, and that the image operations stay a usage error.
    /// </summary>
    [Fact]
    public void CanvasNetTool_SvgOutput_Mermaid_FormatOptionSelectsSvgLikeTheExtension()
    {
        // Arrange
        using var directory = new TempDirectory();
        var text = "flowchart LR\n  A[Start] --> B[Ship]\n";
        var diagram = FixtureFactory.WriteText(directory.Path, "flow.mmd", text);
        var other = FixtureFactory.WriteText(directory.Path, "flow2.mermaid", text);

        // Act
        var (formatExit, formatOut, _) = ToolHost.Invoke("render", diagram, "--format", "svg", "-o", directory.Combine("named.txt"), "--json");
        var (extensionExit, extensionOut, _) = ToolHost.Invoke("render", diagram, "-o", directory.Combine("flow.svg"), "--json");
        var (otherExit, _, _) = ToolHost.Invoke("render", other, "-o", directory.Combine("flow2.svg"), "--json");
        var (pixelExit, _, _) = ToolHost.Invoke("render", diagram, "--format", "png", "-o", directory.Combine("pixels.svg"));
        var (operationExit, operationOut, _) = ToolHost.Invoke("render", diagram, "--format", "svg", "--rotate", "90", "-o", directory.Combine("rot.txt"), "--json");

        // Assert: SVG text under the given name, the same size and text as the extension gives, a PNG under an .svg name
        Assert.Equal((0, 0, 0, 0), (formatExit, extensionExit, otherExit, pixelExit));
        using (var document = JsonDocument.Parse(formatOut))
        {
            Assert.Equal("svg", document.RootElement.GetProperty("outputs")[0].GetProperty("format").GetString());
        }

        Assert.Equal(WrittenSize(extensionOut), WrittenSize(formatOut));
        Assert.Equal(File.ReadAllText(directory.Combine("flow.svg")), File.ReadAllText(directory.Combine("named.txt")));
        Assert.Equal(File.ReadAllText(directory.Combine("flow.svg")), File.ReadAllText(directory.Combine("flow2.svg")));
        Assert.Contains(XDocument.Parse(File.ReadAllText(directory.Combine("named.txt"))).Descendants(SvgNamespace + "text"), t => t.Value == "Ship");
        Assert.Equal(0x89, File.ReadAllBytes(directory.Combine("pixels.svg"))[0]);
        Assert.Equal((1, "usage-error"), (operationExit, ErrorCodeOf(operationOut)));
        Assert.False(File.Exists(directory.Combine("rot.txt")));
    }

    /// <summary>
    ///     Reads the size of the first output of a render result document.
    /// </summary>
    /// <param name="json">The JSON result.</param>
    /// <returns>The width and the height.</returns>
    private static (int Width, int Height) WrittenSize(string json)
    {
        using var document = JsonDocument.Parse(json);
        var written = document.RootElement.GetProperty("outputs")[0];
        return (written.GetProperty("width").GetInt32(), written.GetProperty("height").GetInt32());
    }

    /// <summary>
    ///     Reads the error code of a JSON failure document.
    /// </summary>
    /// <param name="json">The JSON failure document.</param>
    /// <returns>The code.</returns>
    private static string? ErrorCodeOf(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("error").GetProperty("code").GetString();
    }

    /// <summary>
    ///     Test that a Vega-Lite chart is written as SVG at the size <c>info</c> reports for its picture (and at the scale and
    ///     box that size the pixels), as rectangles and text over the white background of the chart (none for a transparent
    ///     background), that the result document names the format, that a construct that is not drawn is a note (an error under
    ///     <c>--strict</c>), that a parameter the chart does not declare is the error of the pixels, and that feature positions
    ///     are refused.
    /// </summary>
    [Fact]
    public void CanvasNetTool_SvgOutput_VegaLite_WritesRectsAndTextAtThePictureSize()
    {
        // Arrange
        using var directory = new TempDirectory();
        var chart = FixtureFactory.WriteText(directory.Path, "bars.vl.json", FixtureFactory.TwoBarChart);
        var shapes = FixtureFactory.WriteText(
            directory.Path,
            "shapes.vl.json",
            "{\"data\": {\"values\": [{\"v\": 1}]}, \"mark\": \"geoshape\", \"encoding\": {\"longitude\": {\"field\": \"v\", \"type\": \"quantitative\"}}}");
        var output = directory.Combine("bars.svg");

        // Act
        var (infoExit, infoOut, _) = ToolHost.Invoke("info", chart, "--json");
        var (renderExit, renderOut, _) = ToolHost.Invoke("render", chart, "-o", output, "--strict", "--json");
        var (doubleExit, doubleOut, _) = ToolHost.Invoke("render", chart, "--scale", "2", "-o", directory.Combine("double.svg"), "--json");
        var (boxExit, boxOut, _) = ToolHost.Invoke("render", chart, "--width", "300", "--height", "200", "-o", directory.Combine("box.svg"), "--json");
        var (clearExit, _, _) = ToolHost.Invoke("render", chart, "--background", "transparent", "-o", directory.Combine("clear.svg"), "--json");
        var (shapesExit, shapesOut, _) = ToolHost.Invoke("render", shapes, "-o", directory.Combine("shapes.svg"), "--json");
        var (strictExit, strictOut, _) = ToolHost.Invoke("render", shapes, "-o", directory.Combine("strict.svg"), "--strict", "--json");
        var (positionsExit, positionsOut, _) = ToolHost.Invoke("render", chart, "--positions", "all", "-o", directory.Combine("positions.svg"), "--json");
        var (paramExit, paramOut, _) = ToolHost.Invoke("render", chart, "--param", "nope=1", "-o", directory.Combine("param.svg"), "--json");

        // Assert: the result document names the SVG format and the size info reported
        Assert.Equal((0, 0, 0, 0, 0, 0), (infoExit, renderExit, doubleExit, boxExit, clearExit, shapesExit));
        using var infoDocument = JsonDocument.Parse(infoOut);
        using var renderDocument = JsonDocument.Parse(renderOut);
        var size = infoDocument.RootElement.GetProperty("image");
        var written = renderDocument.RootElement.GetProperty("outputs")[0];
        Assert.Equal("svg", written.GetProperty("format").GetString());
        Assert.Equal(size.GetProperty("width").GetInt32(), written.GetProperty("width").GetInt32());
        Assert.Equal(size.GetProperty("height").GetInt32(), written.GetProperty("height").GetInt32());
        Assert.Equal(new FileInfo(output).Length, written.GetProperty("bytes").GetInt64());
        Assert.Empty(renderDocument.RootElement.GetProperty("diagnostics").EnumerateArray());

        // Assert: the file is SVG with the two bars as rectangles, the text of the axes, and the white background first
        var root = XDocument.Load(output).Root!;
        Assert.Equal(SvgNamespace + "svg", root.Name);
        Assert.Equal(2, root.Descendants(SvgNamespace + "rect").Count(r => (string?)r.Attribute("class") == "vl-mark-bar"));
        Assert.Contains(root.Descendants(SvgNamespace + "text"), text => text.Value == "a");
        Assert.Equal("#ffffff", (string?)root.Elements(SvgNamespace + "rect").First().Attribute("fill"), ignoreCase: true);
        var clear = XDocument.Load(directory.Combine("clear.svg")).Root!;
        Assert.DoesNotContain(clear.Elements(SvgNamespace + "rect"), rect => (string?)rect.Attribute("width") == clear.Attribute("width")!.Value);

        // Assert: the scale and the box size the picture as they size the pixels
        var natural = WrittenSize(renderOut);
        var doubled = WrittenSize(doubleOut);
        Assert.InRange(doubled.Width, (natural.Width * 2) - 2, (natural.Width * 2) + 2);
        Assert.Equal((300, 200), WrittenSize(boxOut));

        // Assert: a construct that is not drawn is a note, strict refuses it and writes nothing, and positions and an unknown parameter are refused
        using var shapesDocument = JsonDocument.Parse(shapesOut);
        Assert.Contains(shapesDocument.RootElement.GetProperty("diagnostics").EnumerateArray(), d => d.GetProperty("code").GetString() == "vl-mark-geoshape");
        Assert.Equal((1, "unsupported-feature"), (strictExit, ErrorCodeOf(strictOut)));
        Assert.False(File.Exists(directory.Combine("strict.svg")));
        Assert.Equal((1, "usage-error"), (positionsExit, ErrorCodeOf(positionsOut)));
        Assert.False(File.Exists(directory.Combine("positions.svg")));
        Assert.Equal((1, "vega-lite-error"), (paramExit, ErrorCodeOf(paramOut)));
        Assert.False(File.Exists(directory.Combine("param.svg")));
    }

    /// <summary>
    ///     Test that <c>--format svg</c> writes a Vega-Lite chart as SVG under any output name, with the size and the content of
    ///     the <c>.svg</c> output, that <c>--format png</c> wins over an <c>.svg</c> name, that the file is identical on every
    ///     run, and that the image operations stay a usage error.
    /// </summary>
    [Fact]
    public void CanvasNetTool_SvgOutput_VegaLite_FormatOptionSelectsSvgLikeTheExtension()
    {
        // Arrange
        using var directory = new TempDirectory();
        var chart = FixtureFactory.WriteText(directory.Path, "bars.vl.json", FixtureFactory.TwoBarChart);

        // Act
        var (formatExit, formatOut, _) = ToolHost.Invoke("render", chart, "--format", "svg", "-o", directory.Combine("named.txt"), "--json");
        var (extensionExit, extensionOut, _) = ToolHost.Invoke("render", chart, "-o", directory.Combine("bars.svg"), "--json");
        var (again, _, _) = ToolHost.Invoke("render", chart, "-o", directory.Combine("again.svg"), "--json");
        var (pixelExit, _, _) = ToolHost.Invoke("render", chart, "--format", "png", "-o", directory.Combine("pixels.svg"));
        var (operationExit, operationOut, _) = ToolHost.Invoke("render", chart, "--format", "svg", "--rotate", "90", "-o", directory.Combine("rot.txt"), "--json");

        // Assert: SVG text under the given name, the same size and text as the extension gives, a PNG under an .svg name
        Assert.Equal((0, 0, 0, 0), (formatExit, extensionExit, again, pixelExit));
        using (var document = JsonDocument.Parse(formatOut))
        {
            Assert.Equal("svg", document.RootElement.GetProperty("outputs")[0].GetProperty("format").GetString());
        }

        Assert.Equal(WrittenSize(extensionOut), WrittenSize(formatOut));
        Assert.Equal(File.ReadAllText(directory.Combine("bars.svg")), File.ReadAllText(directory.Combine("named.txt")));
        Assert.Equal(File.ReadAllText(directory.Combine("bars.svg")), File.ReadAllText(directory.Combine("again.svg")));
        Assert.Contains(XDocument.Parse(File.ReadAllText(directory.Combine("named.txt"))).Descendants(SvgNamespace + "text"), text => text.Value == "b");
        Assert.Equal(0x89, File.ReadAllBytes(directory.Combine("pixels.svg"))[0]);
        Assert.Equal((1, "usage-error"), (operationExit, ErrorCodeOf(operationOut)));
        Assert.False(File.Exists(directory.Combine("rot.txt")));
    }
}
