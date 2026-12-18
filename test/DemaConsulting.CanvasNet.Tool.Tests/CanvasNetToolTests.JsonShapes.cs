using System.Text.Json;
using DemaConsulting.CanvasNet.Tool.Commands;
using static DemaConsulting.CanvasNet.Tool.Tests.JsonShape;
using static DemaConsulting.CanvasNet.Tool.Tests.ToolJsonShapes;

namespace DemaConsulting.CanvasNet.Tool.Tests;

/// <summary>
///     System-level tests that pin the shape of the success documents of every command of the CanvasNet Tool: the
///     properties a script or an agent may rely on, with their kinds, and the nesting. A document may carry more
///     properties than the shapes name (it may grow); a missing or wrongly typed property fails the test.
/// </summary>
public partial class CanvasNetToolTests
{
    /// <summary>
    ///     A command run with <c>--json</c> and the shape of the success document it writes.
    /// </summary>
    /// <param name="Name">The name of the case, which names the test.</param>
    /// <param name="Command">The canonical name of the command that writes the document.</param>
    /// <param name="Fields">The shape of the fields of the command after the envelope.</param>
    /// <param name="Args">Creates the command line, with the fixtures it needs in the given folder, without <c>--json</c>.</param>
    /// <param name="Carries">
    ///     The dotted paths of the properties that the document of this variant must have, with items when the property is
    ///     an array, so that the shapes of the optional and conditional properties are exercised.
    /// </param>
    private sealed record JsonCase(
        string Name, string Command, JsonShape Fields, Func<TempDirectory, string[]> Args, string[]? Carries = null);

    /// <summary>
    ///     The success documents that are pinned: every command at least once, with the variants that add properties.
    /// </summary>
    private static readonly IReadOnlyList<JsonCase> SuccessCases = CreateSuccessCases();

    /// <summary>
    ///     Gets the names of the success cases, for the theory that runs each.
    /// </summary>
    public static TheoryData<string> SuccessCaseNames => new(SuccessCases.Select(c => c.Name));

    /// <summary>
    ///     Test that the success document of every command, in each variant, has the pinned shape: the envelope with
    ///     <c>ok</c> true and the canonical command name, then the fields of the command, and that it is the only thing on
    ///     standard output.
    /// </summary>
    /// <param name="name">The name of the case.</param>
    [Theory]
    [MemberData(nameof(SuccessCaseNames))]
    public void CanvasNetTool_JsonShape_SuccessDocument_HasThePinnedShape(string name)
    {
        // Arrange / Act / Assert: run the case and check its document
        RunSuccessCase(SuccessCases.Single(c => c.Name == name));
    }

    /// <summary>
    ///     Test that every object shape of the pinned documents is matched by a document that this test itself produces, so
    ///     that a nested shape no case produces cannot silently pin nothing. The test does not depend on any other test: it
    ///     clears what was matched before, runs every case, and then looks for the shapes that nothing matched.
    /// </summary>
    [Fact]
    public void CanvasNetTool_JsonShape_EveryObjectShape_IsExercised()
    {
        // Arrange: the shapes of the tool, with nothing matched yet (this class does not run in parallel with itself)
        var roots = typeof(ToolJsonShapes)
            .GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
            .Where(f => f.FieldType == typeof(JsonShape))
            .Select(f => (JsonShape)f.GetValue(null)!)
            .ToArray();
        ResetMatches(roots);

        // Act: produce every kind of document that the shapes describe
        foreach (var jsonCase in SuccessCases)
        {
            RunSuccessCase(jsonCase);
        }

        RunCompareThresholdFailed();
        RunUnknownCommandAndBadGlobalOption();
        RunVersionAndNoCommandDocuments();
        foreach (var (kind, commandLine) in HelpDocumentCases)
        {
            RunHelpDocumentCase(kind, commandLine);
        }

        // Assert: no object shape of the tool's shapes is left unmatched
        Assert.Empty(Unexercised(roots));
    }

    /// <summary>
    ///     Runs a success case and asserts the shape of its document.
    /// </summary>
    /// <param name="jsonCase">The case.</param>
    private static void RunSuccessCase(JsonCase jsonCase)
    {
        var name = jsonCase.Name;

        // Arrange: the fixtures of the case in a new folder
        using var directory = new TempDirectory();
        var args = jsonCase.Args(directory).Append("--json").ToArray();

        // Act: run the command in process and parse its standard output as one document
        var (exitCode, stdOut, _) = ToolHost.Invoke(args);
        using var document = ParseSingleDocument(stdOut);

        // Assert: the command succeeded and the document has the shape of the envelope and of the command
        Assert.Equal(0, exitCode);
        Success(jsonCase.Command, jsonCase.Fields).AssertMatches(document.RootElement, name);

        // Assert: the properties this variant exists to exercise are there, and the arrays have items
        foreach (var path in jsonCase.Carries ?? [])
        {
            var value = document.RootElement;
            foreach (var part in path.Split('.'))
            {
                Assert.True(value.TryGetProperty(part, out value), $"{name} has no {path}.");
            }

            if (value.ValueKind == JsonValueKind.Array)
            {
                Assert.True(value.GetArrayLength() > 0, $"{name}: {path} has no items.");
            }
        }
    }

    /// <summary>
    ///     Test that the success cases cover every command of the tool, so that a command added to the tool is not
    ///     shipped without a pinned document.
    /// </summary>
    [Fact]
    public void CanvasNetTool_JsonShape_SuccessCases_CoverEveryCommand()
    {
        // Arrange: the names of the registered commands
        var commands = CommandRegistry.CreateDefault().Commands.Select(c => c.Name).Order().ToArray();

        // Act: the commands of the success cases
        var covered = SuccessCases.Select(c => c.Command).Distinct().Order().ToArray();

        // Assert: every command has a case that writes its document
        Assert.Empty(commands.Except(covered));
        Assert.Empty(covered.Except(commands));
    }

    /// <summary>
    ///     Test that the alias <c>convert</c> writes the document of <c>render</c> under the canonical name.
    /// </summary>
    [Fact]
    public void CanvasNetTool_JsonShape_ConvertAlias_WritesTheRenderDocument()
    {
        // Arrange: a picture
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteSource(directory.Path, "png");

        // Act: run the alias
        var (exitCode, stdOut, _) = ToolHost.Invoke("convert", input, "-o", directory.Combine("out.png"), "--json");
        using var document = ParseSingleDocument(stdOut);

        // Assert: the document is the one of render, with the canonical name
        Assert.Equal(0, exitCode);
        Success("render", Render).AssertMatches(document.RootElement, "convert");
    }

    /// <summary>
    ///     Test that a success writes its document with <c>--silent</c> too, and nothing else.
    /// </summary>
    [Fact]
    public void CanvasNetTool_JsonShape_Silent_StillWritesTheDocument()
    {
        // Arrange: a picture
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteSource(directory.Path, "png");

        // Act: run info with --silent and --json
        var (exitCode, stdOut, stdErr) = ToolHost.Invoke("info", input, "--json", "--silent");
        using var document = ParseSingleDocument(stdOut);

        // Assert: the document is written, and nothing else
        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, stdErr);
        Success("info", InfoImageDocument).AssertMatches(document.RootElement, "info --silent");
    }

    /// <summary>
    ///     Creates the success cases.
    /// </summary>
    /// <returns>The cases.</returns>
    private static List<JsonCase> CreateSuccessCases()
    {
        var cases = new List<JsonCase>
        {
            new("formats", "formats", Formats, _ => ["formats"]),
            new("pandoc-filter-write-shim", "pandoc-filter", PandocFilterShim, d => ["pandoc-filter", "--write-shim", d.Combine("filters", "canvasnet.lua")])
        };

        // info and render of every kind of source
        foreach (var (key, _) in FixtureFactory.Sources)
        {
            var source = key;
            cases.Add(new($"info-{source}", "info", InfoShapeOf(source), d => ["info", FixtureFactory.WriteSource(d.Path, source)], InfoCarries(source)));
            cases.Add(new($"render-{source}", "render", Render, d => ["render", FixtureFactory.WriteSource(d.Path, source), "-o", d.Combine("out.png")]));
        }

        // render variants that add properties: diagnostics, echo with anchors, positions, a page, and a fragment
        cases.Add(new("render-diagnostics", "render", Render, d => ["render", Copy(d, "mermaid/journey.mmd"), "-o", d.Combine("out.png")], ["diagnostics"]));
        cases.Add(new("render-echo-anchors", "render", Render, d => ["render", ScadWithAnchors(d), "-o", d.Combine("out.png"), "--view", "top"], ["echo", "anchors"]));
        cases.Add(new("render-positions", "render", Render, d => ["render", Copy(d, "mermaid/flow.mmd"), "-o", d.Combine("out.png"), "--positions", "node"], ["positions", "positionsTruncated"]));
        cases.Add(new("render-page", "render", Render, d => ["render", FixtureFactory.WriteSource(d.Path, "pdf"), "-o", d.Combine("out.png"), "--page", "1"], ["input.pageCount", "input.page"]));
        cases.Add(new("render-fragment", "render", Render, d => ["render", FixtureFactory.WriteSource(d.Path, "scad") + "#width=30", "-o", d.Combine("out.png")], ["input.fragment"]));

        cases.Add(new("info-scad-directives", "info", InfoModel, d => ["info", ScadWithDirectives(d)], ["model.directives"]));
        cases.Add(new("render-embed-bind", "render", Render, d => ["render", BoundFigure(d, false), "-o", d.Combine("out.png"), "--strict"], ["operations"]));

        // the verbs are render with one operation
        cases.Add(new("crop", "crop", Render, d => ["crop", Png(d), "0,0,6,4", "-o", d.Combine("out.png")]));
        cases.Add(new("resize", "resize", Render, d => ["resize", Png(d), "6x4", "-o", d.Combine("out.png")]));
        cases.Add(new("rotate", "rotate", Render, d => ["rotate", Png(d), "90", "-o", d.Combine("out.png")]));
        cases.Add(new("flip", "flip", Render, d => ["flip", Png(d), "h", "-o", d.Combine("out.png")]));
        cases.Add(new("pad", "pad", Render, d => ["pad", Png(d), "2", "-o", d.Combine("out.png")]));

        cases.Add(new("compare-identical", "compare", Compare, d => ["compare", Png(d), Png(d)]));
        cases.Add(new("compare-different", "compare", Compare, d => ["compare", Png(d), Copy(d, "gradient-100x70.jp2"), "--resize-to", "a", "--grid", "2x2"]));
        cases.Add(new("compare-thresholds-met", "compare", Compare, d => ["compare", Png(d), Png(d), "--threshold", "rmse=1", "--diff", d.Combine("diff.png")], ["thresholds.checks", "outputs"]));
        cases.Add(new("compare-threshold-infinite-value", "compare", Compare, d => ["compare", Png(d), Png(d), "--threshold", "psnr=30"], ["thresholds.checks"]));
        cases.Add(new("montage", "montage", Montage, d => ["montage", Png(d), Copy(d, "gradient-100x70.jp2"), "-o", d.Combine("sheet.png"), "--labels"]));
        cases.Add(new("montage-svg", "montage", Montage, d => ["montage", Png(d), Copy(d, "mathml/quadratic.mml"), "-o", d.Combine("sheet.svg"), "--labels"]));
        cases.Add(new("inspect-colors", "inspect", AllOf(InspectCommon, InspectColors), d => ["inspect", "colors", Png(d)]));
        cases.Add(new("inspect-pixel", "inspect", AllOf(InspectCommon, InspectPixel), d => ["inspect", "pixel", Png(d), "3,4"]));
        cases.Add(new("flatten-nothing-to-do", "flatten", Flatten, d => ["flatten", Copy(d, "shapes.svg"), "-o", d.Combine("flat.svg")]));
        cases.Add(new("flatten-replaced", "flatten", Flatten, d => ["flatten", DrawingLinking(d, "part.scad"), "-o", d.Combine("flat.svg")], ["replaced", "outputs"]));
        cases.Add(new("flatten-self-contained", "flatten", Flatten, d => ["flatten", DrawingLinking(d, "photo.png"), "-o", d.Combine("flat.svg"), "--self-contained"], ["inlined", "outputs"]));
        cases.Add(new("flatten-bindings-rebased", "flatten", Flatten, d => ["flatten", BoundFigure(d, true), "-o", d.Combine("copy", "flat.svg")], ["bindings", "rebased", "replaced"]));
        return cases;
    }

    /// <summary>
    ///     Gets the properties that the <c>info</c> document of a kind of source must have with items.
    /// </summary>
    /// <param name="key">The key of the source.</param>
    /// <returns>The dotted paths, or <see langword="null"/> for none.</returns>
    private static string[]? InfoCarries(string key)
    {
        return key switch
        {
            "pdf" or "pptx" or "vsdx" => ["document.pages"],
            "vega-lite" => ["chart.marks", "chart.dataReferences"],
            _ => null
        };
    }

    /// <summary>
    ///     Writes an OpenSCAD model with an <c>include</c> and a <c>use</c> directive.
    /// </summary>
    /// <param name="directory">The folder.</param>
    /// <returns>The path of the model.</returns>
    private static string ScadWithDirectives(TempDirectory directory)
    {
        return FixtureFactory.WriteText(directory.Path, "directives.scad", "include <lib.scad>;\nuse <other.scad>;\ncube(1);\n");
    }

    /// <summary>
    ///     Writes a figure with a Mermaid diagram and an arrow bound to a node of it, and the diagram beside it.
    /// </summary>
    /// <param name="directory">The folder.</param>
    /// <param name="withPhoto">Whether the figure also links a PNG photo, which a flattened copy in another folder must rebase.</param>
    /// <returns>The path of the figure.</returns>
    private static string BoundFigure(TempDirectory directory, bool withPhoto)
    {
        FixtureFactory.WriteText(directory.Path, "flow.mmd", "flowchart LR\n    A[One] --> B[Two]\n");
        if (withPhoto)
        {
            File.Copy(Png(directory), directory.Combine("photo.png"), true);
            Directory.CreateDirectory(directory.Combine("copy"));
        }

        return FixtureFactory.WriteText(
            directory.Path,
            "figure.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' xmlns:cn='https://demaconsulting.com/canvasnet' width='400' height='200'>"
            + "<image id='flow' href='flow.mmd' x='20' y='30' width='300' height='120'/>"
            + (withPhoto ? "<image href='photo.png' x='330' y='30' width='60' height='40'/>" : string.Empty)
            + "<line x1='0' y1='0' x2='1' y2='1' stroke='black' cn:x2y2='#flow node:B'/></svg>");
    }

    /// <summary>
    ///     Gets the shape of the <c>info</c> document of a kind of source.
    /// </summary>
    /// <param name="key">The key of the source, as in <see cref="FixtureFactory.Sources"/>.</param>
    /// <returns>The shape of the fields after the envelope.</returns>
    private static JsonShape InfoShapeOf(string key)
    {
        return key switch
        {
            "pdf" or "pptx" or "vsdx" => InfoDocument,
            "scad" => InfoModel,
            "vega-lite" => InfoChart,
            "mermaid" or "plantuml" => InfoDiagram,
            "mathml" => InfoEquation,
            _ => InfoImageDocument
        };
    }

    /// <summary>
    ///     Writes the PNG test picture into a folder.
    /// </summary>
    /// <param name="directory">The folder.</param>
    /// <returns>The path of the picture.</returns>
    private static string Png(TempDirectory directory)
    {
        return FixtureFactory.WriteSource(directory.Path, "png");
    }

    /// <summary>
    ///     Copies a fixture file into a folder.
    /// </summary>
    /// <param name="directory">The folder.</param>
    /// <param name="fixture">The name of the fixture, relative to the fixtures folder.</param>
    /// <returns>The path of the copy.</returns>
    private static string Copy(TempDirectory directory, string fixture)
    {
        var copy = directory.Combine(Path.GetFileName(fixture));
        File.Copy(FixtureFactory.FixturePath(fixture), copy, true);
        return copy;
    }

    /// <summary>
    ///     Writes an OpenSCAD model that echoes a line and declares an anchor.
    /// </summary>
    /// <param name="directory">The folder.</param>
    /// <returns>The path of the model.</returns>
    private static string ScadWithAnchors(TempDirectory directory)
    {
        return FixtureFactory.WriteText(
            directory.Path,
            "anchored.scad",
            "cube([40, 20, 10]);\necho(\"hello\");\necho(\"anchor\", \"corner\", [0, 20, 10]);\n");
    }

    /// <summary>
    ///     Writes a drawing that links one file, and the file beside it.
    /// </summary>
    /// <param name="directory">The folder.</param>
    /// <param name="link">The file the drawing links: <c>part.scad</c> or <c>photo.png</c>.</param>
    /// <returns>The path of the drawing.</returns>
    private static string DrawingLinking(TempDirectory directory, string link)
    {
        if (link.EndsWith(".png", StringComparison.Ordinal))
        {
            File.Copy(Png(directory), directory.Combine(link), true);
        }
        else
        {
            File.Copy(FixtureFactory.FixturePath("cube.scad"), directory.Combine(link), true);
        }

        return FixtureFactory.WriteText(
            directory.Path,
            "drawing.svg",
            $"<svg xmlns='http://www.w3.org/2000/svg' width='80' height='40'><image href='{link}' width='40' height='40'/></svg>");
    }
}
