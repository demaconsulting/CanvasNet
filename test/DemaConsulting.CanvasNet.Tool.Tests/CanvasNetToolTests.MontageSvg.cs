using System.Text.Json;
using System.Xml.Linq;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Tool.Tests.Commands;

namespace DemaConsulting.CanvasNet.Tool.Tests;

/// <summary>
///     System-level tests of the SVG output of the <c>montage</c> command: an output named <c>.svg</c> (or <c>--format svg</c>)
///     writes the contact sheet as one SVG in which the inputs that can be written as SVG stay vector, run through the whole
///     tool (the process test also proves that the SVG model assembly loads next to the tool).
/// </summary>
public partial class CanvasNetToolTests
{
    /// <summary>
    ///     Test that the tool, run as a real process, writes <c>-o sheet.svg</c> as an SVG of the layout of the sheet of
    ///     pixels, with a diagram and an equation as vector and a picture as a PNG cell, and the modes in the result.
    /// </summary>
    [Fact]
    public void CanvasNetTool_MontageSvg_AsProcess_WritesVectorAndRasterCells()
    {
        // Arrange: a diagram, an equation, and a picture
        using var directory = new TempDirectory();
        var flow = directory.Combine("flow.mmd");
        File.Copy(FixtureFactory.FixturePath(Path.Join("mermaid", "flow.mmd")), flow);
        var equation = directory.Combine("quadratic.mml");
        File.Copy(FixtureFactory.FixturePath(Path.Join("mathml", "quadratic.mml")), equation);
        var picture = CompareCommandTests.SaveSolid(directory, "red.png", 8, 6, new Rgba32(255, 0, 0, 255));
        var svg = directory.Combine("sheet.svg");
        var png = directory.Combine("sheet.png");

        // Act
        var svgExitCode = Runner.Run(out var svgOutput, "dotnet", _dllPath, "montage", flow, equation, picture, "--cell", "120x90", "--labels", "-o", svg, "--json");
        var pngExitCode = Runner.Run(out var pngOutput, "dotnet", _dllPath, "montage", flow, equation, picture, "--cell", "120x90", "--labels", "-o", png, "--json");

        // Assert: both succeed with the same sheet and cells, and only the modes and the output differ
        Assert.Equal(0, svgExitCode);
        Assert.Equal(0, pngExitCode);
        using var svgDocument = JsonDocument.Parse(svgOutput);
        using var pngDocument = JsonDocument.Parse(pngOutput);
        Assert.Equal(pngDocument.RootElement.GetProperty("sheet").GetRawText(), svgDocument.RootElement.GetProperty("sheet").GetRawText());
        var cells = svgDocument.RootElement.GetProperty("cells");
        Assert.Equal(["vector", "vector", "raster"], cells.EnumerateArray().Select(c => c.GetProperty("mode").GetString()));
        Assert.All(pngDocument.RootElement.GetProperty("cells").EnumerateArray(), c => Assert.Equal("raster", c.GetProperty("mode").GetString()));
        Assert.Equal(
            pngDocument.RootElement.GetProperty("cells").EnumerateArray().Select(c => (c.GetProperty("x").GetInt32(), c.GetProperty("y").GetInt32(), c.GetProperty("label").GetString())),
            cells.EnumerateArray().Select(c => (c.GetProperty("x").GetInt32(), c.GetProperty("y").GetInt32(), c.GetProperty("label").GetString())));
        var written = svgDocument.RootElement.GetProperty("outputs")[0];
        Assert.Equal("svg", written.GetProperty("format").GetString());
        Assert.Equal(new FileInfo(svg).Length, written.GetProperty("bytes").GetInt64());
        Assert.Empty(svgDocument.RootElement.GetProperty("diagnostics").EnumerateArray());

        // Assert: the file is SVG of the size of the sheet, with the vector cells as text and one PNG cell
        var root = XDocument.Load(svg).Root!;
        Assert.Equal(XNamespace.Get("http://www.w3.org/2000/svg") + "svg", root.Name);
        Assert.Equal(written.GetProperty("width").GetInt32().ToString(System.Globalization.CultureInfo.InvariantCulture), root.Attribute("width")!.Value);
        var images = root.Descendants(XNamespace.Get("http://www.w3.org/2000/svg") + "image").ToList();
        Assert.Single(images);
        Assert.NotEmpty(root.Descendants(XNamespace.Get("http://www.w3.org/2000/svg") + "text"));
    }

    /// <summary>
    ///     Test that <c>--format svg</c> writes an SVG whatever the extension says, that <c>--format png</c> wins over an
    ///     <c>.svg</c> extension, and that an unknown format is refused before anything is loaded.
    /// </summary>
    [Fact]
    public void CanvasNetTool_MontageSvg_FormatOption_SelectsTheFormat()
    {
        // Arrange
        using var directory = new TempDirectory();
        var picture = CompareCommandTests.SaveSolid(directory, "red.png", 8, 6, new Rgba32(255, 0, 0, 255));

        // Act
        var (svgExit, svgOut, _) = ToolHost.Invoke("montage", picture, "--format", "svg", "-o", directory.Combine("sheet.out"));
        var (pngExit, _, _) = ToolHost.Invoke("montage", picture, "--format", "png", "-o", directory.Combine("sheet.svg"));
        var (badExit, _, badErr) = ToolHost.Invoke("montage", picture, "--format", "nope", "-o", directory.Combine("bad.svg"));

        // Assert: the SVG sheet says it is SVG with its modes, the PNG sheet is a PNG, and the unknown format writes nothing
        Assert.Equal(0, svgExit);
        Assert.Contains("svg,", svgOut, StringComparison.Ordinal);
        Assert.EndsWith("1 image in 1 column (0 vector, 1 raster)" + Environment.NewLine, svgOut, StringComparison.Ordinal);
        Assert.Equal(XNamespace.Get("http://www.w3.org/2000/svg") + "svg", XDocument.Load(directory.Combine("sheet.out")).Root!.Name);
        Assert.Equal(0, pngExit);
        using (var sheet = PngCodec.Load(directory.Combine("sheet.svg")))
        {
            Assert.True(sheet.Width > 0);
        }

        Assert.NotEqual(0, badExit);
        Assert.Contains("Unknown output format", badErr, StringComparison.Ordinal);
        Assert.False(File.Exists(directory.Combine("bad.svg")));
    }

    /// <summary>
    ///     Test that the SVG sheet honors the options of the sheet as the sheet of pixels does (columns, cell size, spacing,
    ///     padding, background, fit), so every option of the montage is represented in SVG.
    /// </summary>
    [Fact]
    public void CanvasNetTool_MontageSvg_SheetOptions_AreMirrored()
    {
        // Arrange: three pictures
        using var directory = new TempDirectory();
        var a = CompareCommandTests.SaveSolid(directory, "a.png", 8, 6, new Rgba32(255, 0, 0, 255));
        var b = CompareCommandTests.SaveSolid(directory, "b.png", 6, 8, new Rgba32(0, 0, 255, 255));
        var c = CompareCommandTests.SaveSolid(directory, "c.png", 8, 8, new Rgba32(0, 255, 0, 255));
        string[] options = ["--columns", "2", "--cell", "50x40", "--spacing", "3", "--padding", "9", "--background", "#336699", "--fit", "stretch", "--labels", "--filter", "nearest"];

        // Act
        var (svgExit, svgOut, _) = ToolHost.Invoke(["montage", a, b, c, .. options, "-o", directory.Combine("sheet.svg"), "--json"]);
        var (pngExit, pngOut, _) = ToolHost.Invoke(["montage", a, b, c, .. options, "-o", directory.Combine("sheet.png"), "--json"]);

        // Assert: the sheet and cells of the two documents are the same, and the background rectangle of the SVG is the color
        Assert.Equal((0, 0), (svgExit, pngExit));
        using var svgDocument = JsonDocument.Parse(svgOut);
        using var pngDocument = JsonDocument.Parse(pngOut);
        Assert.Equal(pngDocument.RootElement.GetProperty("sheet").GetRawText(), svgDocument.RootElement.GetProperty("sheet").GetRawText());
        Assert.Equal("stretch", svgDocument.RootElement.GetProperty("sheet").GetProperty("fit").GetString());
        var root = XDocument.Load(directory.Combine("sheet.svg")).Root!;
        var background = root.Elements(XNamespace.Get("http://www.w3.org/2000/svg") + "rect").First();
        Assert.Equal("#336699", background.Attribute("fill")!.Value, ignoreCase: true);
    }
}
