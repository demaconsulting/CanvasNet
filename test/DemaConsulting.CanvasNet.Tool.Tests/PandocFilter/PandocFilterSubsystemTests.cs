using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Tool.PandocFilter;

namespace DemaConsulting.CanvasNet.Tool.Tests.PandocFilter;

/// <summary>
///     Subsystem tests for the PandocFilter subsystem: real pictures drawn by the tool's commands through the engine.
/// </summary>
public partial class PandocFilterSubsystemTests
{
    /// <summary>
    ///     Matches the <c>scale</c> a size-limit error suggests for a diagram block.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"\{\.mermaid scale=([0-9.]+)\}")]
    private static partial Regex MermaidScaleHint();
    /// <summary>
    ///     Test that a document of every kind of picture is drawn by the tool, as figures and pictures in the cache, and
    ///     that one job and four jobs give the same document and the same cache files.
    /// </summary>
    [Fact]
    public void PandocFilter_Run_RealPictures_DrawnTheSameWithOneOrFourJobs()
    {
        // Arrange: a model, a chart, a diagram, a drawing that links the diagram, and a captioned diagram block
        using var tree = new FilterTree();
        File.Copy(FixtureFactory.FixturePath("cube.scad"), Path.Join(tree.Guide, "cube.scad"));
        File.Copy(FixtureFactory.FixturePath("baskets.vl.json"), Path.Join(tree.Guide, "baskets.vl.json"));
        File.Copy(FixtureFactory.FixturePath("mermaid/flow.mmd"), Path.Join(tree.Guide, "flow.mmd"));
        tree.Write("drawing.svg", "<svg xmlns='http://www.w3.org/2000/svg' width='60' height='40'><image href='flow.mmd' width='60' height='40'/></svg>");
        var document = PandocDoc.Document(
            PandocDoc.Para(
                PandocDoc.Image("cube.scad", ("size", "32x24")),
                PandocDoc.Image("baskets.vl.json"),
                PandocDoc.Image("flow.mmd", ("theme", "forest")),
                PandocDoc.Image("drawing.svg")),
            PandocDoc.CodeBlock("fig-order", ["mermaid"], "flowchart LR\n  O[Order] --> P[Pay]", ("caption", "The order")));
        var drawer = new ToolPictureDrawer();

        // Act: one job, then four jobs over an empty cache
        var sequential = tree.Run(drawer, document, jobs: 1);
        var files = tree.CacheFiles();
        Directory.Delete(tree.Cache, true);
        var parallel = tree.Run(drawer, document, jobs: 4);

        // Assert: the same document and files either way, no warnings, and the model at the size asked for
        Assert.Equal(sequential, parallel);
        Assert.Equal(files, tree.CacheFiles());
        Assert.Empty(PandocDoc.Warnings(parallel));
        Assert.Equal(5, PandocDoc.ImageSources(parallel).Count);
        Assert.Contains(files, name => name.StartsWith("baskets-", StringComparison.Ordinal) && name.EndsWith(".png", StringComparison.Ordinal));
        Assert.Contains(files, name => name.StartsWith("drawing-", StringComparison.Ordinal) && name.EndsWith(".svg", StringComparison.Ordinal));
        using var model = PngCodec.Load(Path.Join(tree.Cache, files.Single(name => name.StartsWith("cube-", StringComparison.Ordinal))));
        Assert.Equal((32, 24), (model.Width, model.Height));
        using var json = JsonDocument.Parse(parallel);
        Assert.Equal("Figure", json.RootElement.GetProperty("blocks")[1].GetProperty("t").GetString());
    }

    /// <summary>
    ///     Writes a PNG photo of one color into the guide folder of a tree.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="name">The relative name of the photo.</param>
    /// <param name="color">The color.</param>
    private static void WritePhoto(FilterTree tree, string name, Rgba32 color)
    {
        var path = Path.Join(tree.Guide, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var surface = new Surface(6, 4);
        surface.Clear(color);
        PngCodec.Save(surface, path);
    }

    /// <summary>
    ///     Test the reported case: a drawing with text and photos linked by relative paths (which Pandoc would embed as a
    ///     <c>data:</c> URI, where the relative links find nothing) points at a copy that embeds the photos, with no
    ///     relative link left.
    /// </summary>
    [Fact]
    public void PandocFilter_Run_SvgLinkingLocalPhotos_CopyHasNoRelativeLinks()
    {
        // Arrange: a board with a title and two photos in a subfolder
        using var tree = new FilterTree();
        WritePhoto(tree, "photos/front.png", new Rgba32(200, 0, 0, 255));
        WritePhoto(tree, "photos/back.png", new Rgba32(0, 0, 200, 255));
        tree.Write(
            "board.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' width='120' height='60'><text x='4' y='12'>Board</text>"
            + "<image href='photos/front.png' y='20' width='48' height='32'/><image href='photos/back.png' x='60' y='20' width='48' height='32'/></svg>");
        var document = PandocDoc.Document(PandocDoc.Para(PandocDoc.Image("board.svg")));

        // Act
        var output = tree.Run(new ToolPictureDrawer(), document);

        // Assert: the picture points at the copy, which embeds both photos as they are and links no other file
        var src = Assert.Single(PandocDoc.ImageSources(output));
        Assert.Matches("^../docs/generated/canvasnet/board-[0-9a-f]{40}\\.svg$", src);
        var copy = File.ReadAllText(Path.Join(tree.Cache, Path.GetFileName(src)));
        Assert.Contains("<text x=\"4\" y=\"12\">Board</text>", copy, StringComparison.Ordinal);
        Assert.Contains("href=\"data:image/png;base64," + Convert.ToBase64String(File.ReadAllBytes(Path.Join(tree.Guide, "photos", "front.png"))) + "\"", copy, StringComparison.Ordinal);
        Assert.Contains("href=\"data:image/png;base64," + Convert.ToBase64String(File.ReadAllBytes(Path.Join(tree.Guide, "photos", "back.png"))) + "\"", copy, StringComparison.Ordinal);
        Assert.DoesNotMatch("href=['\"](?!data:)", copy);
        Assert.Empty(PandocDoc.Warnings(output));
    }

    /// <summary>
    ///     Test that a framed figure with callouts, a drawing that links a Mermaid and a PlantUML diagram, points at a copy
    ///     that keeps both diagrams as vector graphics, their text as text, with no PNG picture in it.
    /// </summary>
    [Fact]
    public void PandocFilter_Run_FramedFigureWithDiagrams_CopyKeepsDiagramsAsVector()
    {
        // Arrange: a frame, a callout, and two diagrams placed in it
        using var tree = new FilterTree();
        File.Copy(FixtureFactory.FixturePath("mermaid/flow.mmd"), Path.Join(tree.Guide, "flow.mmd"));
        File.Copy(FixtureFactory.FixturePath("plantuml/sequence.puml"), Path.Join(tree.Guide, "seq.puml"));
        tree.Write(
            "figure.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' width='420' height='200' viewBox='0 0 420 200'>"
            + "<rect x='1' y='1' width='418' height='198' fill='none' stroke='#333333'/>"
            + "<image href='flow.mmd' x='10' y='20' width='200' height='120'/><image href='seq.puml' x='220' y='20' width='190' height='150'/>"
            + "<line x1='60' y1='150' x2='60' y2='130' stroke='red'/><text x='40' y='170' fill='red'>1 Start</text></svg>");
        var document = PandocDoc.Document(PandocDoc.Para(PandocDoc.Image("figure.svg")));

        // Act
        var output = tree.Run(new ToolPictureDrawer(), document);

        // Assert: the copy is one SVG of vector graphics: the callout and the diagrams' labels are text, and nothing is a PNG
        var src = Assert.Single(PandocDoc.ImageSources(output));
        var copy = File.ReadAllText(Path.Join(tree.Cache, Path.GetFileName(src)));
        Assert.DoesNotContain("data:image/png", copy, StringComparison.Ordinal);
        Assert.Contains(">1 Start</text>", copy, StringComparison.Ordinal);
        Assert.Contains(">Check</text>", copy, StringComparison.Ordinal);
        Assert.Contains(">Alice</text>", copy, StringComparison.Ordinal);
        Assert.Contains("<path", copy, StringComparison.Ordinal);
        Assert.Empty(PandocDoc.Warnings(output));
    }

    /// <summary>
    ///     Test that changing a photo a drawing links draws a new self-contained copy that embeds the new photo.
    /// </summary>
    [Fact]
    public void PandocFilter_Run_SvgLinkedPngChanged_DrawsANewCopy()
    {
        // Arrange
        using var tree = new FilterTree();
        WritePhoto(tree, "photo.png", new Rgba32(200, 0, 0, 255));
        tree.Write("board.svg", "<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'><image href='photo.png' width='10' height='10'/></svg>");
        var document = PandocDoc.Document(PandocDoc.Para(PandocDoc.Image("board.svg")));
        var drawer = new CountingDrawer();

        // Act: draw, change the photo, and draw again
        var first = tree.Run(drawer, document);
        WritePhoto(tree, "photo.png", new Rgba32(0, 200, 0, 255));
        var second = tree.Run(drawer, document);

        // Assert: two flattens, two copies, and the second embeds the new photo
        Assert.Equal(2, drawer.Count);
        var before = Assert.Single(PandocDoc.ImageSources(first));
        var after = Assert.Single(PandocDoc.ImageSources(second));
        Assert.NotEqual(before, after);
        var photo = Convert.ToBase64String(File.ReadAllBytes(Path.Join(tree.Guide, "photo.png")));
        Assert.Contains(photo, File.ReadAllText(Path.Join(tree.Cache, Path.GetFileName(after))), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that a second run over an unchanged document draws nothing and gives the same document, and that a changed
    ///     file the picture reads draws it again.
    /// </summary>
    [Fact]
    public void PandocFilter_Run_UnchangedAndChangedSources_DrawOnlyWhatChanged()
    {
        // Arrange: a model that includes a second file
        using var tree = new FilterTree();
        tree.Write("part.scad", "include <size.scad>\ncube(edge);");
        tree.Write("size.scad", "edge = 5;");
        var document = PandocDoc.Document(PandocDoc.Para(PandocDoc.Image("part.scad", ("size", "32x24"))));
        var drawer = new CountingDrawer();

        // Act: draw, draw again, change the included file, and draw again
        var first = tree.Run(drawer, document);
        var afterFirst = drawer.Count;
        var second = tree.Run(drawer, document);
        var afterSecond = drawer.Count;
        tree.Write("size.scad", "edge = 7;");
        var third = tree.Run(drawer, document);

        // Assert: one drawing, then none, then one more with a new picture
        Assert.Equal(1, afterFirst);
        Assert.Equal(1, afterSecond);
        Assert.Equal(first, second);
        Assert.Equal(2, drawer.Count);
        Assert.NotEqual(PandocDoc.ImageSources(first), PandocDoc.ImageSources(third));
        Assert.Equal(2, tree.CacheFiles().Count(name => name.EndsWith(".png", StringComparison.Ordinal)));
    }

    /// <summary>
    ///     Test that a PlantUML picture and a PlantUML code block are drawn by the tool, that a second run draws nothing,
    ///     that a change to a file the picture includes draws it again, and that a type the tool does not draw is left as
    ///     written with a warning.
    /// </summary>
    [Fact]
    public void PandocFilter_Run_PlantUmlPictureAndBlock_DrawnAndRedrawnWhenAnIncludeChanges()
    {
        // Arrange: a diagram that includes its participants, a sequence block, and a class block
        using var tree = new FilterTree();
        tree.Write("seq.puml", "@startuml\n!include people.iuml\nAlice -> Bob : hi\n@enduml\n");
        tree.Write("people.iuml", "participant Alice\nparticipant Bob\n");
        var document = PandocDoc.Document(
            PandocDoc.Para(PandocDoc.Image("seq.puml")),
            PandocDoc.CodeBlock("fig-talk", ["plantuml"], "Alice -> Bob : hello", ("caption", "The talk")),
            PandocDoc.CodeBlock("", ["plantuml"], "@startuml\n(*) --> First\n@enduml"));
        var drawer = new CountingDrawer();

        // Act: draw, draw again, change the included file, and draw again
        var first = tree.Run(drawer, document);
        var afterFirst = drawer.Count;
        var second = tree.Run(drawer, document);
        var afterSecond = drawer.Count;
        tree.Write("people.iuml", "participant Alice\nparticipant Carol\nparticipant Bob\n");
        var third = tree.Run(drawer, document);

        // Assert: three drawings (the legacy activity diagram is left as written), then none, then the picture again
        Assert.Equal(3, afterFirst);
        Assert.Equal(3, afterSecond);
        Assert.Equal(first, second);
        Assert.Equal(4, drawer.Count);
        Assert.NotEqual(PandocDoc.ImageSources(first)[0], PandocDoc.ImageSources(third)[0]);
        Assert.Equal(PandocDoc.ImageSources(first)[1], PandocDoc.ImageSources(third)[1]);
        Assert.Equal(["plantuml block (@startuml): "], PandocDoc.Warnings(first).Select(w => w[..w.IndexOf(": ", StringComparison.Ordinal)] + ": "));
        Assert.EndsWith("it is left as written and not drawn", Assert.Single(PandocDoc.Warnings(first)), StringComparison.Ordinal);
        using var json = JsonDocument.Parse(first);
        Assert.Equal(["Para", "Figure", "CodeBlock"], json.RootElement.GetProperty("blocks").EnumerateArray().Select(b => b.GetProperty("t").GetString()));
    }

    /// <summary>
    ///     Test that a captioned MathML code block and a <c>.mml</c> picture are drawn by the tool at scale 2, that the block
    ///     becomes a figure, that all show at their natural width in em, that the picture in a sentence also sits on the
    ///     text's baseline, and that the drawing reports nothing.
    /// </summary>
    [Fact]
    public void PandocFilter_Run_MathMlBlockWithCaption_BecomesAFigure()
    {
        // Arrange: the quadratic formula as a picture and as a captioned block, and its natural size
        using var tree = new FilterTree();
        var fixture = FixtureFactory.FixturePath(Path.Join("mathml", "quadratic.mml"));
        File.Copy(fixture, Path.Join(tree.Guide, "quadratic.mml"));
        var natural = SourceLoader.Probe(fixture);
        var text = File.ReadAllText(fixture).ReplaceLineEndings("\n").TrimEnd('\n');
        var document = PandocDoc.Document(
            PandocDoc.Para(PandocDoc.Image("quadratic.mml")),
            PandocDoc.CodeBlock("fig-roots", ["mathml"], text, ("caption", "The roots")),
            PandocDoc.Para(PandocDoc.Str("Roots"), PandocDoc.Space(), PandocDoc.Image("quadratic.mml")));

        // Act
        var output = tree.Run(new ToolPictureDrawer(), document);

        // Assert: no warnings, a paragraph, a figure, and a sentence, and the natural width in em on every picture
        Assert.Empty(PandocDoc.Warnings(output));
        using var json = JsonDocument.Parse(output);
        var blocks = json.RootElement.GetProperty("blocks");
        Assert.Equal(["Para", "Figure", "Para"], blocks.EnumerateArray().Select(b => b.GetProperty("t").GetString()));
        Assert.Equal("fig-roots", blocks[1].GetProperty("c")[0][0].GetString());
        var width = Regex.Escape(PictureAttributes.Em(natural.Width));
        Assert.Equal(3, Regex.Count(Encoding.UTF8.GetString(output), $"""\["width","{width}"\]""", RegexOptions.None, TimeSpan.FromSeconds(5)));

        // Assert: the picture in the sentence is placed in the line, its baseline on the text's
        var depth = natural.Height - natural.Equation!.Baseline;
        var align = PictureAttributes.FormatNumber(-(double)depth / PictureAttributes.MathMlFontSize);
        Assert.Equal(
            $$"""["",[],[["style","display:inline;margin:0;vertical-align:{{align}}em"],["width","{{PictureAttributes.Em(natural.Width)}}"]]]""",
            blocks[2].GetProperty("c")[2].GetProperty("c")[0].GetRawText());

        // Assert: the pictures are twice the natural size, rounded out at that scale
        var pictures = tree.CacheFiles().Where(name => name.EndsWith(".png", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, pictures.Count);
        foreach (var name in pictures)
        {
            using var image = PngCodec.Load(Path.Join(tree.Cache, name));
            Assert.InRange(image.Width, (natural.Width * 2) - 2, natural.Width * 2);
            Assert.InRange(image.Height, (natural.Height * 2) - 2, natural.Height * 2);
        }
    }

    /// <summary>
    ///     Test that a captioned Vega-Lite block and an OpenSCAD block marked <c>draw</c> are drawn by the tool with their
    ///     attributes, that a plain OpenSCAD block stays code, that the drawing reports nothing, and that a second run draws
    ///     nothing.
    /// </summary>
    [Fact]
    public void PandocFilter_Run_VegaLiteAndOpenScadBlocks_DrawnWithTheirAttributes()
    {
        // Arrange: a captioned chart with a parameter, a model to draw at a small size, and a model shown as code
        using var tree = new FilterTree();
        const string chart =
            "{\"params\": [{\"name\": \"cutoff\", \"value\": 0}],\n \"data\": {\"values\": [{\"a\": \"A\", \"b\": 3}, {\"a\": \"B\", \"b\": 5}]},\n"
            + " \"mark\": \"bar\",\n \"encoding\": {\"x\": {\"field\": \"a\", \"type\": \"nominal\"}, \"y\": {\"field\": \"b\", \"type\": \"quantitative\"}}}";
        var document = PandocDoc.Document(
            PandocDoc.CodeBlock("fig-chart", ["vega-lite"], chart, ("caption", "The chart"), ("param-cutoff", "4")),
            PandocDoc.CodeBlock("", ["openscad", "draw"], "cube(10);", ("view", "iso"), ("size", "32x24")),
            PandocDoc.CodeBlock("", ["openscad"], "sphere(5);"));
        var drawer = new CountingDrawer();

        // Act: draw, then draw again
        var first = tree.Run(drawer, document);
        var afterFirst = drawer.Count;
        var second = tree.Run(drawer, document);

        // Assert: a figure, a picture, and the code block, with nothing reported
        Assert.Empty(PandocDoc.Warnings(first));
        using var json = JsonDocument.Parse(first);
        Assert.Equal(["Figure", "Para", "CodeBlock"], json.RootElement.GetProperty("blocks").EnumerateArray().Select(b => b.GetProperty("t").GetString()));

        // Assert: the model at the size asked for, and the chart drawn
        var files = tree.CacheFiles();
        using var model = PngCodec.Load(Path.Join(tree.Cache, files.Single(name => name.StartsWith("scad-", StringComparison.Ordinal) && name.EndsWith(".png", StringComparison.Ordinal))));
        Assert.Equal((32, 24), (model.Width, model.Height));
        Assert.Single(files, name => name.StartsWith("vegalite-", StringComparison.Ordinal) && name.EndsWith(".png", StringComparison.Ordinal));

        // Assert: two drawings, then none, and the same document
        Assert.Equal(2, afterFirst);
        Assert.Equal(2, drawer.Count);
        Assert.Equal(first, second);
    }

    /// <summary>
    ///     Test that a mistake in a picture stops the run with the filter's error and a message that names the picture, and
    ///     that a picture the filter does not handle is left to Pandoc.
    /// </summary>
    [Fact]
    public void PandocFilter_Run_PictureMistakes_StopTheRunNamingThePicture()
    {
        // Arrange: a model with a bad attribute, a picture that is not in the resource path, and a plain raster
        using var tree = new FilterTree();
        File.Copy(FixtureFactory.FixturePath("cube.scad"), Path.Join(tree.Guide, "cube.scad"));
        var drawer = new ToolPictureDrawer();
        var raster = PandocDoc.Document(PandocDoc.Para(PandocDoc.Image("logo.png")));

        // Act
        var badAttribute = Assert.Throws<ToolException>(() => tree.Run(drawer, PandocDoc.Document(PandocDoc.Para(PandocDoc.Image("cube.scad", ("view", "sideways"))))));
        var missing = Assert.Throws<ToolException>(() => tree.Run(drawer, PandocDoc.Document(PandocDoc.Para(PandocDoc.Image("gone.mmd")))));
        var untouched = tree.Run(drawer, raster);

        // Assert
        Assert.Equal("pandoc-filter-error", badAttribute.Code);
        Assert.StartsWith("'cube.scad' has view=sideways", badAttribute.Message, StringComparison.Ordinal);
        Assert.Equal("pandoc-filter-error", missing.Code);
        Assert.Equal("cannot find 'gone.mmd' in the document's resource path", missing.Message);
        Assert.Equal(["logo.png"], PandocDoc.ImageSources(untouched));
        Assert.Empty(tree.CacheFiles());
    }

    /// <summary>
    ///     Test that the informational note of a chart field without a type (<c>vega-lite-info</c>) is not returned as a Pandoc warning, so a build that treats warnings as
    ///     failures still passes, while the chart is drawn.
    /// </summary>
    [Fact]
    public void PandocFilter_Run_ChartFieldWithoutType_GivesNoWarning()
    {
        // Arrange: the chart of issue #165
        using var tree = new FilterTree();
        tree.Write("chart.vl.json", """{ "data": { "values": [ { "a": 1 } ] }, "mark": "bar", "encoding": { "x": { "field": "a" } } }""");
        var document = PandocDoc.Document(PandocDoc.Para(PandocDoc.Image("chart.vl.json")));

        // Act
        var output = tree.Run(new ToolPictureDrawer(), document);

        // Assert: drawn, without a warning
        Assert.Empty(PandocDoc.Warnings(output));
        Assert.StartsWith("chart-", Path.GetFileName(Assert.Single(PandocDoc.ImageSources(output))), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that a picture a restrictive file-access mode denies stops the run with file-access-denied, and that the
    ///     same picture is drawn when the variables allow its folder.
    /// </summary>
    [Fact]
    public void PandocFilter_Run_FileAccessVariables_ConfineWhatAPictureReads()
    {
        // Arrange: a diagram whose node shows a picture in the folder above the guide
        using var tree = new FilterTree();
        tree.Write("flow.mmd", "flowchart LR\n  A@{ img: \"../outside.png\", w: 20, h: 20 }");
        using (var surface = new Surface(4, 4))
        {
            PngCodec.Save(surface, Path.Join(tree.Root, "docs", "outside.png"));
        }

        var document = PandocDoc.Document(PandocDoc.Para(PandocDoc.Image("flow.mmd")));
        var drawer = new ToolPictureDrawer();

        // Act: only the guide folder is allowed, then the docs folder is
        tree.Environment[FilterSettings.FileAccessVariable] = "roots";
        tree.Environment[FilterSettings.RootsVariable] = tree.Guide;
        var denied = Assert.Throws<ToolException>(() => tree.Run(drawer, document));
        tree.Environment[FilterSettings.RootsVariable] = Path.Join(tree.Root, "docs");
        var allowed = tree.Run(drawer, document);

        // Assert
        Assert.Equal("file-access-denied", denied.Code);
        Assert.StartsWith("drawing 'flow.mmd' failed: ", denied.Message, StringComparison.Ordinal);
        Assert.Empty(PandocDoc.Warnings(allowed));
        Assert.StartsWith("flow-", Path.GetFileName(Assert.Single(PandocDoc.ImageSources(allowed))), StringComparison.Ordinal);
        Assert.Single(tree.CacheFiles(), name => name.EndsWith(".png", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Test that the shim the tool writes speaks a protocol the tool accepts, and that a shim of an older protocol is
    ///     told to write the shim again at its own path.
    /// </summary>
    [Fact]
    public void PandocFilter_Shim_WrittenShimSpeaksTheProtocolTheToolAccepts()
    {
        // Arrange
        using var tree = new FilterTree();
        var path = Path.Join(tree.Root, "docs", "filters", "canvasnet.lua");

        // Act: write the shim, read the protocol it passes, and check it and the one before it
        PandocFilterShim.Write(path);
        var text = File.ReadAllText(path);
        var protocol = int.Parse(Regex.Match(text, "local PROTOCOL = \"(\\d+)\"", RegexOptions.None, TimeSpan.FromSeconds(5)).Groups[1].Value, CultureInfo.InvariantCulture);
        var older = Assert.Throws<ToolException>(() => PandocFilterShim.CheckProtocol(protocol - 1, path));

        // Assert: the shim passes its protocol with every call and the tool accepts it
        Assert.Contains("\"--protocol\", PROTOCOL", text, StringComparison.Ordinal);
        PandocFilterShim.CheckProtocol(protocol, path);
        Assert.Equal("usage-error", older.Code);
        Assert.Equal($"Write the shim again: dotnet canvasnet pandoc-filter --write-shim {path}", older.Hint);
    }

    /// <summary>
    ///     Test that a Mermaid block that lays out larger than the maximum image size stops the run with size-limit, the
    ///     laid-out size, the limit, and the <c>scale</c> attribute that fits, and that the block draws with that scale.
    /// </summary>
    [Fact]
    public void PandocFilter_Run_OversizedMermaidBlock_SuggestsTheScaleAttribute()
    {
        // Arrange: a flowchart of a long chain, far wider than 8192 pixels
        using var tree = new FilterTree();
        var text = "flowchart LR\n" + string.Join("\n", Enumerable.Range(0, 150).Select(i => $"  N{i} --> N{i + 1}"));
        var drawer = new ToolPictureDrawer();

        // Act
        var error = Assert.Throws<ToolException>(() => tree.Run(drawer, PandocDoc.Document(PandocDoc.CodeBlock("", ["mermaid"], text))));
        var fit = MermaidScaleHint().Match(error.Message).Groups[1].Value;
        var drawn = tree.Run(drawer, PandocDoc.Document(PandocDoc.CodeBlock("", ["mermaid"], text, ("scale", fit))));

        // Assert
        Assert.Equal("size-limit", error.Code);
        Assert.StartsWith("drawing 'mermaid block (flowchart LR)' failed: ", error.Message, StringComparison.Ordinal);
        Assert.Contains($" pixels, which is larger than the maximum of 8192 pixels per side; a scale of {fit} or less fits. ", error.Message, StringComparison.Ordinal);
        Assert.Contains($"(Set the block's scale attribute to {fit} or less, for example {{.mermaid scale={fit}}}.)", error.Message, StringComparison.Ordinal);
        Assert.Single(PandocDoc.ImageSources(drawn));
    }

    /// <summary>
    ///     A drawer that draws with the tool and counts the pictures it drew.
    /// </summary>
    private sealed class CountingDrawer : IPictureDrawer
    {
        /// <summary>
        ///     The drawer of the tool.
        /// </summary>
        private readonly ToolPictureDrawer _tool = new();

        /// <summary>
        ///     The number of pictures drawn.
        /// </summary>
        private int _count;

        /// <summary>
        ///     Gets the number of pictures drawn.
        /// </summary>
        public int Count => _count;

        /// <inheritdoc />
        public PictureDrawing Render(IReadOnlyList<string> args)
        {
            Interlocked.Increment(ref _count);
            return _tool.Render(args);
        }

        /// <inheritdoc />
        public PictureDrawing Flatten(IReadOnlyList<string> args)
        {
            Interlocked.Increment(ref _count);
            return _tool.Flatten(args);
        }
    }
}
