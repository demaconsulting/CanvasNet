using System.Text.Json;

namespace DemaConsulting.CanvasNet.Tool.Tests;

/// <summary>
///     System-level tests of the <c>flatten</c> command of the CanvasNet Tool, run as a real process via <c>dotnet</c>, so
///     that the SVG library, the format libraries, and the viewer are proven to work together next to the tool assembly.
/// </summary>
public partial class CanvasNetToolTests
{
    /// <summary>
    ///     Test that the tool, run as a real process, flattens a drawing that links a model and a raster: the model becomes
    ///     a picture, the raster link stays, and the exit code is 0.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Flatten_CompositeSvg_WritesFlattenedCopy()
    {
        // Arrange
        using var directory = new TempDirectory();
        File.Copy(FixtureFactory.FixturePath("cube.scad"), directory.Combine("part.scad"));
        var input = FixtureFactory.WriteText(
            directory.Path,
            "diagram.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' width='120' height='60'>"
            + "<image href='part.scad' width='60' height='60'/><image href='logo.png' x='60' width='60' height='60'/></svg>");
        var output = directory.Combine("flat.svg");

        // Act
        var exitCode = Runner.Run(out var result, "dotnet", _dllPath, "flatten", input, "-o", output, "--json");

        // Assert
        Assert.Equal(0, exitCode);
        using var document = JsonDocument.Parse(result);
        Assert.True(document.RootElement.GetProperty("flattened").GetBoolean());
        Assert.Equal("scad", Assert.Single(document.RootElement.GetProperty("replaced").EnumerateArray()).GetProperty("format").GetString());
        var text = File.ReadAllText(output);
        Assert.Contains("href=\"data:image/png;base64,", text, StringComparison.Ordinal);
        Assert.Contains("href=\"logo.png\"", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that the tool, run as a real process, exits with 0 and writes nothing for a drawing with nothing to flatten.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Flatten_PlainSvg_ExitsZeroWithoutOutput()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteText(directory.Path, "plain.svg", "<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var exitCode = Runner.Run(out var result, "dotnet", _dllPath, "flatten", input, "-o", output);

        // Assert
        Assert.Equal(0, exitCode);
        Assert.StartsWith("nothing to flatten", result, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
    }

    /// <summary>
    ///     Test that the tool, run as a real process with <c>--self-contained</c>, writes a copy of a drawing that links a
    ///     photo and an SVG file which links the same photo, so that no link of the copy names another file: the photo is
    ///     embedded, the SVG file is spliced in as vector graphics, and both are listed in the JSON document.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Flatten_SelfContained_CopyNeedsNoOtherFile()
    {
        // Arrange: a drawing that links a PNG photo and an SVG panel that links the same photo
        using var directory = new TempDirectory();
        using (var surface = new DemaConsulting.CanvasNet.Canvas.Surface(6, 4))
        {
            DemaConsulting.CanvasNet.Codecs.PngCodec.Save(surface, directory.Combine("photo.png"));
        }

        FixtureFactory.WriteText(directory.Path, "panel.svg", "<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'><image href='photo.png' width='10' height='10'/></svg>");
        var input = FixtureFactory.WriteText(
            directory.Path,
            "board.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' width='120' height='60'><text x='2' y='10'>Board</text>"
            + "<image href='photo.png' y='12' width='24' height='16'/><image href='panel.svg' x='60' width='40' height='40'/></svg>");
        var output = directory.Combine("out", "board.svg");

        // Act
        var exitCode = Runner.Run(out var result, "dotnet", _dllPath, "flatten", input, "-o", output, "--self-contained", "--json");

        // Assert: the photo is embedded and the panel spliced, and the copy, in another folder, links no other file
        Assert.Equal(0, exitCode);
        using var document = JsonDocument.Parse(result);
        Assert.Equal(
            ["image/png"],
            document.RootElement.GetProperty("inlined").EnumerateArray().Select(i => i.GetProperty("mediaType").GetString()));
        var panel = Assert.Single(document.RootElement.GetProperty("replaced").EnumerateArray());
        Assert.Equal(("panel.svg", "svg", "vector"), (panel.GetProperty("href").GetString(), panel.GetProperty("format").GetString(), panel.GetProperty("mode").GetString()));
        Assert.Equal(0, document.RootElement.GetProperty("rebased").GetArrayLength());
        var text = File.ReadAllText(output);
        Assert.DoesNotContain("photo.png", text, StringComparison.Ordinal);
        Assert.DoesNotContain("panel.svg", text, StringComparison.Ordinal);
        Assert.Contains("<text x=\"2\" y=\"10\">Board</text>", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that the tool, run as a real process, flattens a composite drawing that links a MathML equation, a PlantUML
    ///     diagram, a Mermaid diagram, an SVG file, and a PNG file into one SVG: the equation and the diagrams are spliced
    ///     as vector graphics with their text as text, the SVG file is spliced in too, the PNG file stays a raster picture,
    ///     and the JSON document tells how each one is in the copy.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Flatten_VectorComposite_KeepsDiagramsAsVectorAndPngAsRaster()
    {
        // Arrange
        using var directory = new TempDirectory();
        File.Copy(FixtureFactory.FixturePath("mathml/quadratic.mml"), directory.Combine("eq.mml"));
        File.Copy(FixtureFactory.FixturePath("plantuml/sequence.puml"), directory.Combine("seq.puml"));
        File.Copy(FixtureFactory.FixturePath("mermaid/flow.mmd"), directory.Combine("flow.mmd"));
        using (var surface = new DemaConsulting.CanvasNet.Canvas.Surface(6, 4))
        {
            DemaConsulting.CanvasNet.Codecs.PngCodec.Save(surface, directory.Combine("photo.png"));
        }

        FixtureFactory.WriteText(
            directory.Path,
            "panel.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 40 40' width='40' height='40'><circle cx='20' cy='20' r='15' fill='teal'/></svg>");
        var input = FixtureFactory.WriteText(
            directory.Path,
            "board.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' width='400' height='300'>"
            + "<image href='eq.mml' x='10' y='10' width='150' height='50'/><image href='seq.puml' x='10' y='70' width='160' height='100'/>"
            + "<image href='flow.mmd' x='200' y='10' width='180' height='100'/><image href='panel.svg' x='200' y='120' width='40' height='40'/>"
            + "<image href='photo.png' x='250' y='120' width='60' height='40'/></svg>");
        var output = directory.Combine("flat.svg");

        // Act
        var exitCode = Runner.Run(out var result, "dotnet", _dllPath, "flatten", input, "-o", output, "--self-contained", "--json");

        // Assert: each picture says how it is in the copy, and the copy has text and paths where the diagrams were
        Assert.Equal(0, exitCode);
        using var document = JsonDocument.Parse(result);
        var modes = document.RootElement.GetProperty("replaced").EnumerateArray()
            .ToDictionary(p => p.GetProperty("href").GetString()!, p => p.GetProperty("mode").GetString());
        Assert.Equal(
            new Dictionary<string, string?> { ["eq.mml"] = "vector", ["seq.puml"] = "vector", ["flow.mmd"] = "vector", ["panel.svg"] = "vector" },
            modes);
        Assert.Equal("photo.png", Assert.Single(document.RootElement.GetProperty("inlined").EnumerateArray()).GetProperty("href").GetString());
        var copy = File.ReadAllText(output);
        Assert.Contains("<text", copy, StringComparison.Ordinal);
        Assert.Contains("<path", copy, StringComparison.Ordinal);
        Assert.Contains("<circle", copy, StringComparison.Ordinal);
        Assert.DoesNotContain("data:image/svg+xml", copy, StringComparison.Ordinal);

        // The only picture left as pixels is the PNG file: one data URI, of the photo's own bytes
        var uris = System.Text.RegularExpressions.Regex.Matches(copy, "data:image/png;base64,[A-Za-z0-9+/=]+", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(5));
        var uri = Assert.Single(uris).Value;
        Assert.Equal(File.ReadAllBytes(directory.Combine("photo.png")), Convert.FromBase64String(uri["data:image/png;base64,".Length..]));
    }

    /// <summary>
    ///     Test that the tool, run as a real process, reports the failures of flatten as expected errors with exit code 1.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Flatten_Errors_AreReportedAsExpectedErrors()
    {
        // Arrange: a drawing that links a missing model
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteText(
            directory.Path,
            "diagram.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'><image href='missing.scad' width='10' height='10'/></svg>");

        // Act
        var strict = Runner.Run(out var strictResult, "dotnet", _dllPath, "flatten", input, "-o", directory.Combine("flat.svg"), "--strict", "--json");
        var usage = Runner.Run(out var usageResult, "dotnet", _dllPath, "flatten", input, "--json");

        // Assert: the JSON failure document is the first line; the error is also on standard error
        Assert.Equal(1, strict);
        using var strictDocument = JsonDocument.Parse(strictResult.Split('\n')[0]);
        Assert.Equal("unsupported-feature", strictDocument.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(1, usage);
        using var usageDocument = JsonDocument.Parse(usageResult.Split('\n')[0]);
        Assert.Equal("usage-error", usageDocument.RootElement.GetProperty("error").GetProperty("code").GetString());
    }
}
