using System.Text.Json;
using DemaConsulting.CanvasNet.Tool.Commands;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Tool.Tests.Commands;

/// <summary>
///     Unit tests for the FlattenCommand class: the options, the text and JSON results, and the errors.
/// </summary>
[Collection("Sequential")]
public class FlattenCommandTests
{
    /// <summary>
    ///     Runs the flatten command and captures what it writes.
    /// </summary>
    /// <param name="json"><see langword="true"/> to run with the global <c>--json</c> option.</param>
    /// <param name="args">The command arguments.</param>
    /// <returns>The captured standard output and standard error.</returns>
    private static (string StdOut, string StdErr) Run(bool json, params string[] args)
    {
        using var context = Context.Create(json ? ["--json"] : []);
        var command = new FlattenCommand();
        return ToolHost.Capture(() => command.Run(context, args));
    }

    /// <summary>
    ///     Runs the flatten command and returns the error it fails with.
    /// </summary>
    /// <param name="args">The command arguments.</param>
    /// <returns>The exception.</returns>
    private static ToolException RunFailing(params string[] args)
    {
        using var context = Context.Create([]);
        var command = new FlattenCommand();
        var (exception, _, _) = ToolHost.Capture(() => ToolHost.ExpectFailure(() => command.Run(context, args)));
        return exception;
    }

    /// <summary>
    ///     Writes a drawing of 100 by 100 pixels with the given markup, and the Mermaid diagram of the fixtures beside it.
    /// </summary>
    /// <param name="directory">The folder.</param>
    /// <param name="body">The markup inside the root element.</param>
    /// <returns>The path of the drawing.</returns>
    internal static string WriteDrawing(TempDirectory directory, string body)
    {
        File.Copy(FixtureFactory.FixturePath("mermaid/flow.mmd"), directory.Combine("flow.mmd"), true);
        return FixtureFactory.WriteText(
            directory.Path,
            "dashboard.svg",
            $"<svg xmlns='http://www.w3.org/2000/svg' width='100' height='100'><rect width='100' height='100' fill='#eeeeee'/>{body}</svg>");
    }

    /// <summary>
    ///     Test that the command declares its name, usage, and options.
    /// </summary>
    [Fact]
    public void FlattenCommand_Help_ShowsUsageAndOptions()
    {
        // Arrange / Act
        var command = new FlattenCommand();

        // Assert
        Assert.Equal("flatten", command.Name);
        Assert.Empty(command.Aliases);
        Assert.False(string.IsNullOrWhiteSpace(command.Summary));
        Assert.StartsWith("canvasnet flatten <input.svg> -o <output.svg>", command.Usage, StringComparison.Ordinal);
        Assert.Contains("Examples:", command.Usage, StringComparison.Ordinal);
        Assert.Contains("[--self-contained]", command.Usage, StringComparison.Ordinal);
        Assert.Contains("canvasnet flatten board.svg -o board-standalone.svg --self-contained", command.Usage, StringComparison.Ordinal);
        Assert.Equal(["--output", "--scale", "--self-contained", "--strict", "--file-access", "--allow-root", "--no-clobber"], command.Options.Select(o => o.Name));
        Assert.Equal(["-o"], command.Options.Single(o => o.Name == "--output").Aliases);
        Assert.False(command.Options.Single(o => o.Name == "--self-contained").TakesValue);
    }

    /// <summary>
    ///     Test that <c>--self-contained</c> embeds a linked raster as it is, and that the JSON document lists it in
    ///     <c>inlined</c> right after <c>rebased</c> while the text summary names it.
    /// </summary>
    [Fact]
    public void FlattenCommand_Run_SelfContained_EmbedsRasterAndReportsInlined()
    {
        // Arrange: a drawing that links a diagram and a PNG photo
        using var directory = new TempDirectory();
        using (var surface = new DemaConsulting.CanvasNet.Canvas.Surface(3, 2))
        {
            DemaConsulting.CanvasNet.Codecs.PngCodec.Save(surface, directory.Combine("photo.png"));
        }

        var input = WriteDrawing(directory, "<image href='flow.mmd' width='60' height='40'/><image href='photo.png' y='50' width='30' height='20'/>");
        var output = directory.Combine("flat.svg");
        var textOutput = directory.Combine("flat-text.svg");
        var photo = File.ReadAllBytes(directory.Combine("photo.png"));

        // Act
        var (stdOut, _) = Run(true, input, "-o", output, "--self-contained");
        var (text, _) = Run(false, input, "-o", textOutput, "--self-contained");

        // Assert: the key order, the entry of the photo, the embedded bytes, and the text summary
        using var document = JsonDocument.Parse(stdOut);
        var root = document.RootElement;
        Assert.Equal(
            ["schemaVersion", "ok", "command", "tool", "input", "scale", "flattened", "replaced", "rebased", "inlined", "outputs", "diagnostics", "echo"],
            root.EnumerateObject().Select(p => p.Name));
        var inlined = Assert.Single(root.GetProperty("inlined").EnumerateArray());
        Assert.Equal(["href", "format", "mediaType", "elements", "bytes"], inlined.EnumerateObject().Select(p => p.Name));
        Assert.Equal(("photo.png", "png", "image/png", 1, photo.LongLength), (
            inlined.GetProperty("href").GetString(),
            inlined.GetProperty("format").GetString(),
            inlined.GetProperty("mediaType").GetString(),
            inlined.GetProperty("elements").GetInt32(),
            inlined.GetProperty("bytes").GetInt64()));
        Assert.Contains("data:image/png;base64," + Convert.ToBase64String(photo), File.ReadAllText(output), StringComparison.Ordinal);
        Assert.Equal(
            $"wrote {textOutput} ({new FileInfo(textOutput).Length} bytes): 1 picture replaced (flow.mmd 60x40 mermaid vector), 1 file embedded (photo.png png){Environment.NewLine}",
            text);
    }

    /// <summary>
    ///     Test that <c>--self-contained</c> on a drawing that links no local file says so, writes nothing, and reports an
    ///     empty <c>inlined</c> array.
    /// </summary>
    [Fact]
    public void FlattenCommand_Run_SelfContainedNoLocalLinks_PrintsNothingToFlatten()
    {
        // Arrange: only a network link
        using var directory = new TempDirectory();
        var input = WriteDrawing(directory, "<image href='https://example.com/a.png' width='10' height='10'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var (stdOut, _) = Run(false, input, "-o", output, "--self-contained");
        var (json, _) = Run(true, input, "-o", output, "--self-contained");

        // Assert
        Assert.Equal($"nothing to flatten: {input} links no local file; {output} was not written{Environment.NewLine}", stdOut);
        Assert.False(File.Exists(output));
        using var document = JsonDocument.Parse(json);
        Assert.False(document.RootElement.GetProperty("flattened").GetBoolean());
        Assert.Equal(0, document.RootElement.GetProperty("inlined").GetArrayLength());
    }

    /// <summary>
    ///     Test that a drawing that links a diagram is flattened to vector graphics and the text names what was replaced and how.
    /// </summary>
    [Fact]
    public void FlattenCommand_Run_CompositeSvg_WritesCopyAndPrintsSummary()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = WriteDrawing(directory, "<image href='flow.mmd' width='60' height='40'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var (stdOut, stdErr) = Run(false, input, "-o", output);

        // Assert
        Assert.Equal(
            $"wrote {output} ({new FileInfo(output).Length} bytes): 1 picture replaced (flow.mmd 60x40 mermaid vector){Environment.NewLine}",
            stdOut);
        Assert.Empty(stdErr);
        var copy = File.ReadAllText(output);
        Assert.DoesNotContain("data:image/png", copy, StringComparison.Ordinal);
        Assert.Contains("<text", copy, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that the JSON document has the documented keys in the documented order, and that each replaced picture
    ///     says whether it was spliced as vector or embedded as raster.
    /// </summary>
    [Fact]
    public void FlattenCommand_Run_Json_HasDocumentedShapeAndKeyOrder()
    {
        // Arrange: a diagram (vector) and a model (raster)
        using var directory = new TempDirectory();
        File.Copy(FixtureFactory.FixturePath("cube.scad"), directory.Combine("part.scad"), true);
        var input = WriteDrawing(directory, "<image href='flow.mmd' width='60' height='40'/><image href='part.scad' x='60' width='30' height='30'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var (stdOut, _) = Run(true, input, "-o", output);

        // Assert
        using var document = JsonDocument.Parse(stdOut);
        var root = document.RootElement;
        Assert.Equal(
            ["schemaVersion", "ok", "command", "tool", "input", "scale", "flattened", "replaced", "rebased", "outputs", "diagnostics", "echo"],
            root.EnumerateObject().Select(p => p.Name));
        Assert.Equal("flatten", root.GetProperty("command").GetString());
        Assert.Equal("svg", root.GetProperty("input").GetProperty("format").GetString());
        Assert.Equal(100, root.GetProperty("input").GetProperty("natural").GetProperty("width").GetInt32());
        Assert.True(root.GetProperty("flattened").GetBoolean());
        var pictures = root.GetProperty("replaced").EnumerateArray().ToList();
        Assert.Equal(2, pictures.Count);
        Assert.All(pictures, picture => Assert.Equal(["href", "format", "width", "height", "elements", "bytes", "mode"], picture.EnumerateObject().Select(p => p.Name)));
        Assert.Equal(("flow.mmd", "vector"), (pictures[0].GetProperty("href").GetString(), pictures[0].GetProperty("mode").GetString()));
        Assert.Equal(("part.scad", "raster"), (pictures[1].GetProperty("href").GetString(), pictures[1].GetProperty("mode").GetString()));
        var written = Assert.Single(root.GetProperty("outputs").EnumerateArray());
        Assert.Equal(output, written.GetProperty("path").GetString());
        Assert.Equal(new FileInfo(output).Length, written.GetProperty("bytes").GetInt64());
    }

    /// <summary>
    ///     Test that the JSON document of a drawing with position bindings has the object <c>bindings</c> after
    ///     <c>rebased</c>, and the text summary counts the resolved bindings.
    /// </summary>
    [Fact]
    public void FlattenCommand_Run_Bindings_AreCountedInJsonAndText()
    {
        // Arrange: one binding that resolves and one whose selector matches nothing
        using var directory = new TempDirectory();
        File.Copy(FixtureFactory.FixturePath("mermaid/flow.mmd"), directory.Combine("flow.mmd"), true);
        var input = FixtureFactory.WriteText(
            directory.Path,
            "bound.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' xmlns:cn='https://demaconsulting.com/canvasnet' width='100' height='100'>"
            + "<image id='pic' href='flow.mmd' width='60' height='40'/>"
            + "<circle r='2' cn:center='#pic node'/><circle r='3' cn:center='#pic node:Zed'/></svg>");
        var output = directory.Combine("flat.svg");
        var textOutput = directory.Combine("flat-text.svg");

        // Act
        var (stdOut, _) = Run(true, input, "-o", output);
        var (text, _) = Run(false, input, "-o", textOutput);

        // Assert: "node" matches every node of the diagram, so it is ambiguous; node:Zed matches nothing
        using var document = JsonDocument.Parse(stdOut);
        var root = document.RootElement;
        Assert.Equal(
            ["schemaVersion", "ok", "command", "tool", "input", "scale", "flattened", "replaced", "rebased", "bindings", "outputs", "diagnostics", "echo"],
            root.EnumerateObject().Select(p => p.Name));
        Assert.Equal(0, root.GetProperty("bindings").GetProperty("resolved").GetInt32());
        Assert.Equal(2, root.GetProperty("bindings").GetProperty("unresolved").GetInt32());
        Assert.Equal(
            ["svg-binding-ambiguous", "svg-binding-unmatched"],
            root.GetProperty("diagnostics").EnumerateArray().Select(d => d.GetProperty("code").GetString()));
        Assert.DoesNotContain("bindings resolved", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test the text summary of a flatten that baked bindings.
    /// </summary>
    [Fact]
    public void FlattenCommand_RenderText_ResolvedBindings_AreCounted()
    {
        // Arrange
        var info = new SourceInfo("a.svg", SourceKind.Svg, 1, 10, 10, 4, true, true, 1, 1, null, [], [], []);
        var replaced = new List<FlattenedImage> { new("flow.mmd", "mermaid", 60, 40, 1, 100) { Mode = SvgFlattener.VectorMode } };
        var one = new FlattenResult(info, "flat.svg", 500, replaced, [], [], []) { ResolvedBindings = 1 };
        var three = one with { ResolvedBindings = 3 };

        // Act / Assert
        Assert.EndsWith("(flow.mmd 60x40 mermaid vector), 1 binding resolved", FlattenCommand.RenderText(one, "flat.svg"), StringComparison.Ordinal);
        Assert.EndsWith("(flow.mmd 60x40 mermaid vector), 3 bindings resolved", FlattenCommand.RenderText(three, "flat.svg"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that a drawing with nothing to flatten says so and writes nothing.
    /// </summary>
    [Fact]
    public void FlattenCommand_Run_PlainSvg_PrintsNothingToFlattenAndWritesNothing()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = WriteDrawing(directory, string.Empty);
        var output = directory.Combine("flat.svg");

        // Act
        var (stdOut, _) = Run(false, input, "-o", output);

        // Assert
        Assert.Equal(
            $"nothing to flatten: {input} links no picture that only CanvasNet draws; {output} was not written{Environment.NewLine}",
            stdOut);
        Assert.False(File.Exists(output));
    }

    /// <summary>
    ///     Test that the JSON document of a drawing with nothing to flatten has flattened false and no outputs.
    /// </summary>
    [Fact]
    public void FlattenCommand_Run_Json_PlainSvg_FlattenedFalse()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = WriteDrawing(directory, string.Empty);

        // Act
        var (stdOut, _) = Run(true, input, "-o", directory.Combine("flat.svg"));

        // Assert
        using var document = JsonDocument.Parse(stdOut);
        var root = document.RootElement;
        Assert.False(root.GetProperty("flattened").GetBoolean());
        Assert.Equal(0, root.GetProperty("replaced").GetArrayLength());
        Assert.Equal(0, root.GetProperty("outputs").GetArrayLength());
    }

    /// <summary>
    ///     Test that a note about a page of a linked document carries its page, as the notes of render do.
    /// </summary>
    [Fact]
    public void FlattenCommand_Run_Json_LinkedDocumentNote_HasPage()
    {
        // Arrange: a drawing that links a presentation whose first slide has a picture the renderer skips
        using var directory = new TempDirectory();
        File.WriteAllBytes(directory.Combine("deck.pptx"), FixtureFactory.CreatePptx(withMetafile: true));
        var input = WriteDrawing(directory, "<image href='deck.pptx' width='60' height='40'/>");

        // Act
        var (stdOut, _) = Run(true, input, "-o", directory.Combine("flat.svg"));

        // Assert: the note has its page right after the message
        using var document = JsonDocument.Parse(stdOut);
        var note = Assert.Single(
            document.RootElement.GetProperty("diagnostics").EnumerateArray(),
            n => n.GetProperty("source").GetString() == "pptx");
        Assert.Equal(["source", "severity", "code", "message", "page"], note.EnumerateObject().Select(p => p.Name).Take(5));
        Assert.Equal(1, note.GetProperty("page").GetInt32());
    }

    /// <summary>
    ///     Test that <c>--scale</c> multiplies the size of the replaced picture.
    /// </summary>
    [Fact]
    public void FlattenCommand_Run_Scale_DoublesReplacedSize()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = WriteDrawing(directory, "<image href='flow.mmd' width='60' height='40'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var (stdOut, _) = Run(false, input, "-o", output, "--scale", "2");

        // Assert
        Assert.Contains("(flow.mmd 120x80 mermaid vector)", stdOut, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that a link that is not drawn fails the command with <c>--strict</c>.
    /// </summary>
    [Fact]
    public void FlattenCommand_Run_Strict_UnresolvedLink_FailsUnsupportedFeature()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = WriteDrawing(directory, "<image href='missing.scad' width='60' height='40'/>");

        // Act
        var ex = RunFailing(input, "-o", directory.Combine("flat.svg"), "--strict");

        // Assert
        Assert.Equal(ErrorCodes.UnsupportedFeature, ex.Code);
    }

    /// <summary>
    ///     Test that under <c>--file-access roots</c> a link to a diagram outside the folder of the drawing is the warning
    ///     <c>image-access-denied</c> (the diagram is not drawn), and the error <c>file-access-denied</c> with
    ///     <c>--strict</c>, which writes nothing.
    /// </summary>
    [Fact]
    public void FlattenCommand_Run_FileAccessRoots_DeniedLinkIsAWarningAndAnErrorWhenStrict()
    {
        // Arrange: the drawing in a sub folder links the diagram in the folder above it
        using var directory = new TempDirectory();
        File.Copy(FixtureFactory.FixturePath("mermaid/flow.mmd"), directory.Combine("flow.mmd"));
        var input = FixtureFactory.WriteText(
            directory.Path,
            "site/dashboard.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' width='100' height='100'><image href='../flow.mmd' width='60' height='40'/></svg>");
        var output = directory.Combine("flat.svg");
        var strictOutput = directory.Combine("strict.svg");

        // Act
        var (stdOut, _) = Run(true, input, "-o", output, "--file-access", "roots");
        var strict = RunFailing(input, "-o", strictOutput, "--file-access", "roots", "--strict");

        // Assert: one warning and nothing replaced; strict fails and writes nothing
        using var document = JsonDocument.Parse(stdOut);
        var diagnostic = Assert.Single(document.RootElement.GetProperty("diagnostics").EnumerateArray());
        Assert.Equal("image-access-denied", diagnostic.GetProperty("code").GetString());
        Assert.False(document.RootElement.GetProperty("flattened").GetBoolean());
        Assert.Equal(ErrorCodes.FileAccessDenied, strict.Code);
        Assert.False(File.Exists(strictOutput));
    }

    /// <summary>
    ///     Test that a diagram the drawing never shows is a warning on standard error.
    /// </summary>
    [Fact]
    public void FlattenCommand_Run_HiddenDiagram_WarnsOnStandardError()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = WriteDrawing(directory, "<defs><image id='x' href='flow.mmd' width='60' height='40'/></defs>");

        // Act
        var (stdOut, stdErr) = Run(false, input, "-o", directory.Combine("flat.svg"));

        // Assert
        Assert.StartsWith("nothing to flatten", stdOut, StringComparison.Ordinal);
        Assert.Contains($"Warning: {SvgFlattener.ImageNotDrawnCode}: image 'flow.mmd'", stdErr, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that a missing output is a usage error.
    /// </summary>
    [Fact]
    public void FlattenCommand_Run_NoOutput_UsageError()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = WriteDrawing(directory, string.Empty);

        // Act
        var ex = RunFailing(input);

        // Assert
        Assert.Equal(ErrorCodes.UsageError, ex.Code);
        Assert.Contains("-o", ex.Hint, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that two inputs are a usage error.
    /// </summary>
    [Fact]
    public void FlattenCommand_Run_TwoInputs_UsageError()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = WriteDrawing(directory, string.Empty);

        // Act
        var ex = RunFailing(input, input, "-o", directory.Combine("flat.svg"));

        // Assert
        Assert.Equal(ErrorCodes.UsageError, ex.Code);
    }

    /// <summary>
    ///     Test that an input that is not an SVG drawing is refused.
    /// </summary>
    [Fact]
    public void FlattenCommand_Run_NotSvg_UnsupportedFormat()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = CompareCommandTests.SaveSolid(directory, "a.png", 4, 4, MontageCommandTests.Red);

        // Act
        var ex = RunFailing(input, "-o", directory.Combine("flat.svg"));

        // Assert
        Assert.Equal(ErrorCodes.UnsupportedFormat, ex.Code);
    }

    /// <summary>
    ///     Test that an existing output is refused with <c>--no-clobber</c>.
    /// </summary>
    [Fact]
    public void FlattenCommand_Run_NoClobber_OutputExists()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = WriteDrawing(directory, "<image href='flow.mmd' width='60' height='40'/>");
        var output = FixtureFactory.WriteText(directory.Path, "flat.svg", "keep");

        // Act
        var ex = RunFailing(input, "-o", output, "--no-clobber");

        // Assert
        Assert.Equal(ErrorCodes.OutputExists, ex.Code);
        Assert.Equal("keep", File.ReadAllText(output));
    }
}
