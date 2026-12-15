using System.Text.Json;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;

namespace DemaConsulting.CanvasNet.Tool.Tests.Commands;

/// <summary>
///     Unit tests for the InspectCommand class with different kinds of input: a JPEG with an EXIF orientation, vector
///     sources and models, a page of a document, and transparency.
/// </summary>
[Collection("Sequential")]
public class InspectCommandSourceTests
{
    /// <summary>
    ///     Runs <c>inspect colors</c> with the JSON option and parses the result.
    /// </summary>
    /// <param name="args">The arguments after <c>colors</c>.</param>
    /// <returns>The document; the caller disposes it.</returns>
    private static JsonDocument Colors(params string[] args)
    {
        return JsonDocument.Parse(InspectCommandTests.Run(true, ["colors", .. args]));
    }

    /// <summary>
    ///     Reads the size of the analyzed image from the result.
    /// </summary>
    /// <param name="document">The result.</param>
    /// <returns>The width and the height.</returns>
    private static (int Width, int Height) ImageSize(JsonDocument document)
    {
        var image = document.RootElement.GetProperty("image");
        return (image.GetProperty("width").GetInt32(), image.GetProperty("height").GetInt32());
    }

    /// <summary>
    ///     Test that, without --json, the notes of a chart are written to standard error by <c>inspect colors</c> and
    ///     <c>inspect pixel</c> with the input, and with --json or --silent standard error stays empty.
    /// </summary>
    /// <param name="subcommand">The subcommand and its point.</param>
    [Theory]
    [InlineData("colors")]
    [InlineData("pixel")]
    public void InspectCommand_Run_DiagnosticsInTextMode_AreWrittenToStandardError(string subcommand)
    {
        // Arrange: a chart with a channel that its mark does not draw
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteText(directory.Path, "shape.vl.json", FixtureFactory.ShapeOnBarChart);
        string[] args = subcommand == "colors" ? ["inspect", "colors", input] : ["inspect", "pixel", input, "3,4"];

        // Act
        var (exitCode, stdOut, stdErr) = ToolHost.Invoke(args);
        var json = ToolHost.Invoke([.. args, "--json"]);
        var silent = ToolHost.Invoke([.. args, "--silent"]);

        // Assert: the result is on standard output, the note is one line on standard error that ends with the input
        Assert.Equal(0, exitCode);
        Assert.DoesNotContain("vl-channel-shape", stdOut, StringComparison.Ordinal);
        var line = Assert.Single(stdErr.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
        Assert.StartsWith("Unsupported: vl-channel-shape: ", line, StringComparison.Ordinal);
        Assert.EndsWith($"({input})", line, StringComparison.Ordinal);
        Assert.Equal(0, json.ExitCode);
        Assert.Equal(string.Empty, json.StdErr);
        Assert.Equal((0, string.Empty, string.Empty), silent);
    }

    /// <summary>
    ///     Test that the echo of a model is written to standard error by <c>inspect colors</c> without --json.
    /// </summary>
    [Fact]
    public void InspectCommand_Run_ScadEchoInTextMode_IsWrittenToStandardError()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteText(directory.Path, "echo.scad", "echo(\"hello\");\ncube(1);\n");

        // Act
        var (exitCode, _, stdErr) = ToolHost.Invoke("inspect", "colors", input, "--size", "32x32");

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Equal("ECHO: \"hello\"", Assert.Single(stdErr.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)));
    }

    /// <summary>
    ///     Test that a JPEG with an EXIF orientation is analyzed upright unless the orientation is disabled.
    /// </summary>
    [Fact]
    public void InspectCommand_Colors_JpegWithExif_UsesUprightImage()
    {
        // Arrange: the 12x8 gradient stored with the orientation 6 (turn a quarter turn clockwise)
        using var directory = new TempDirectory();
        var path = directory.Combine("camera.jpg");
        using (var surface = FixtureFactory.CreateGradient())
        using (var stream = new MemoryStream())
        {
            JpegCodec.Save(surface, stream);
            File.WriteAllBytes(path, FixtureFactory.InsertExifOrientation(stream.ToArray(), 6, true));
        }

        // Act
        using var upright = Colors(path);
        using var stored = Colors(path, "--no-auto-orient");

        // Assert: the natural size is as stored; the analyzed image is upright (8x12) or as stored (12x8)
        Assert.Equal((12, 8), (upright.RootElement.GetProperty("input").GetProperty("natural").GetProperty("width").GetInt32(), upright.RootElement.GetProperty("input").GetProperty("natural").GetProperty("height").GetInt32()));
        Assert.Equal("jpeg", upright.RootElement.GetProperty("input").GetProperty("format").GetString());
        Assert.Equal((8, 12), ImageSize(upright));
        Assert.Equal((12, 8), ImageSize(stored));
        Assert.Contains(upright.RootElement.GetProperty("operations").EnumerateArray(), o => o.GetProperty("op").GetString() == "auto-orient");
        Assert.DoesNotContain(stored.RootElement.GetProperty("operations").EnumerateArray(), o => o.GetProperty("op").GetString() == "auto-orient");
    }

    /// <summary>
    ///     Test that an SVG drawing and an OpenSCAD model are rendered before they are analyzed.
    /// </summary>
    [Fact]
    public void InspectCommand_Colors_SvgAndScad_AreRenderedFirst()
    {
        // Arrange
        using var directory = new TempDirectory();
        var svg = FixtureFactory.WriteSource(directory.Path, "svg");
        var scad = FixtureFactory.WriteSource(directory.Path, "scad");

        // Act
        using var drawing = Colors(svg);
        using var sized = Colors(svg, "--width", "50");
        using var model = Colors(scad, "--view", "top");
        using var white = Colors(svg, "--count", "1");

        // Assert: the drawing is rendered at its natural size, or at the width asked for, flattened over white; the model is
        // drawn at 800x800
        Assert.Equal((100, 80), ImageSize(drawing));
        Assert.Equal((50, 40), ImageSize(sized));
        Assert.Equal("render", drawing.RootElement.GetProperty("operations")[0].GetProperty("op").GetString());
        Assert.Equal((800, 800), ImageSize(model));
        Assert.Equal("render", model.RootElement.GetProperty("operations")[0].GetProperty("op").GetString());
        Assert.NotEmpty(model.RootElement.GetProperty("colors").EnumerateArray());
        Assert.Equal("#FFFFFF", drawing.RootElement.GetProperty("background").GetString());
        Assert.Single(white.RootElement.GetProperty("colors").EnumerateArray());
    }

    /// <summary>
    ///     Test that the page chosen with --page of a document is the one analyzed.
    /// </summary>
    [Fact]
    public void InspectCommand_Colors_DocumentPage_UsesChosenPage()
    {
        // Arrange: the PDF of the fixtures has a landscape first page and a portrait second page
        using var directory = new TempDirectory();
        var pdf = FixtureFactory.WriteSource(directory.Path, "pdf");

        // Act
        using var first = Colors(pdf);
        using var second = Colors(pdf, "--page", "2");

        // Assert: the pages have different sizes, and the document facts name the page
        var firstSize = ImageSize(first);
        var secondSize = ImageSize(second);
        Assert.NotEqual(firstSize, secondSize);
        Assert.Equal((firstSize.Height, firstSize.Width), secondSize);
        Assert.Equal(1, first.RootElement.GetProperty("input").GetProperty("page").GetInt32());
        Assert.Equal(2, second.RootElement.GetProperty("input").GetProperty("page").GetInt32());
        Assert.Equal(2, second.RootElement.GetProperty("input").GetProperty("pageCount").GetInt32());
        Assert.Equal(ErrorCodes.PageOutOfRange, InspectCommandTests.RunFailing("colors", pdf, "--page", "3").Code);
    }

    /// <summary>
    ///     Test that transparent pixels are flattened over the background before they are counted.
    /// </summary>
    [Fact]
    public void InspectCommand_Colors_TransparentPng_FlattensOverBackground()
    {
        // Arrange: a fully transparent red image
        using var directory = new TempDirectory();
        var path = directory.Combine("clear.png");
        using (var surface = new Surface(10, 10))
        {
            surface.Clear(new Rgba32(255, 0, 0, 0));
            PngCodec.Save(surface, path);
        }

        // Act
        using var byDefault = Colors(path);
        using var green = Colors(path, "--background", "#00FF00");
        using var transparent = Colors(path, "--background", "transparent");
        using var translucent = Colors(path, "--background", "#0000FF80");

        // Assert: white by default (and for a transparent background), the background color when one is given
        // (a translucent one over white, counted once: the loader's flattening is not repeated by the analysis)
        var translucentHex = Assert.Single(translucent.RootElement.GetProperty("colors").EnumerateArray()).GetProperty("hex").GetString();
        Assert.Equal("#7F7FFF", translucent.RootElement.GetProperty("background").GetString());
        Assert.Equal("#7F7FFF", translucentHex);
        Assert.Equal("#FFFFFF", Assert.Single(byDefault.RootElement.GetProperty("colors").EnumerateArray()).GetProperty("hex").GetString());
        Assert.Equal("#FFFFFF", byDefault.RootElement.GetProperty("background").GetString());
        Assert.Equal("#00FF00", Assert.Single(green.RootElement.GetProperty("colors").EnumerateArray()).GetProperty("hex").GetString());
        Assert.Equal("#00FF00", green.RootElement.GetProperty("background").GetString());
        Assert.Equal("#FFFFFF", Assert.Single(transparent.RootElement.GetProperty("colors").EnumerateArray()).GetProperty("hex").GetString());
        Assert.Equal("#FFFFFF", transparent.RootElement.GetProperty("background").GetString());
        Assert.Equal(1.0, Assert.Single(green.RootElement.GetProperty("colors").EnumerateArray()).GetProperty("fraction").GetDouble());
    }

    /// <summary>
    ///     Test that transparency that the pipeline adds (a rotation filled with transparent) is flattened over the
    ///     background, and over white when there is none.
    /// </summary>
    [Fact]
    public void InspectCommand_Colors_RotationFilledWithTransparent_FlattensOverBackground()
    {
        // Arrange: a flat red image
        using var directory = new TempDirectory();
        var path = directory.Combine("red.png");
        using (var surface = new Surface(40, 40))
        {
            surface.Clear(new Rgba32(255, 0, 0, 255));
            PngCodec.Save(surface, path);
        }

        // Act: turn it 45 degrees with the corners left transparent
        using var green = Colors(path, "--rotate", "45", "--rotate-fill", "transparent", "--filter", "nearest", "--background", "#00FF00");
        using var byDefault = Colors(path, "--rotate", "45", "--rotate-fill", "transparent", "--filter", "nearest");

        // Assert: the exposed corners are green with a background, white without, and never white with a background
        var greenColors = green.RootElement.GetProperty("colors").EnumerateArray().Select(c => c.GetProperty("hex").GetString()).ToList();
        var defaultColors = byDefault.RootElement.GetProperty("colors").EnumerateArray().Select(c => c.GetProperty("hex").GetString()).ToList();
        Assert.Contains("#00FF00", greenColors);
        Assert.DoesNotContain("#FFFFFF", greenColors);
        Assert.Contains("#FFFFFF", defaultColors);
    }

    /// <summary>
    ///     Test that <c>inspect</c> applies <c>--file-access roots</c> to its input: a picture outside the folder of the
    ///     drawing is left out of the analysis and reported, and is drawn and counted by default.
    /// </summary>
    [Fact]
    public void InspectCommand_Run_FileAccessRoots_DeniedPictureIsLeftOutAndReported()
    {
        // Arrange: a red drawing in a sub folder that links a green picture in the folder above it
        using var directory = new TempDirectory();
        using (var surface = new Surface(4, 4))
        {
            surface.Clear(new Rgba32(0, 255, 0, 255));
            PngCodec.Save(surface, directory.Combine("secret.png"));
        }

        var input = FixtureFactory.WriteText(
            directory.Path,
            "site/diagram.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 40 40' width='40' height='40'>"
            + "<rect width='40' height='40' fill='#ff0000'/><image href='../secret.png' x='0' y='0' width='20' height='20'/></svg>");

        // Act
        using var denied = Colors(input, "--file-access", "roots");
        using var allowed = Colors(input);

        // Assert: under roots, one warning and only red; by default, green is counted and there is no note
        var diagnostic = Assert.Single(denied.RootElement.GetProperty("diagnostics").EnumerateArray());
        Assert.Equal("image-access-denied", diagnostic.GetProperty("code").GetString());
        Assert.Equal(["#FF0000"], denied.RootElement.GetProperty("colors").EnumerateArray().Select(c => c.GetProperty("hex").GetString()));
        Assert.Empty(allowed.RootElement.GetProperty("diagnostics").EnumerateArray());
        Assert.Contains("#00FF00", allowed.RootElement.GetProperty("colors").EnumerateArray().Select(c => c.GetProperty("hex").GetString()));
    }
}
