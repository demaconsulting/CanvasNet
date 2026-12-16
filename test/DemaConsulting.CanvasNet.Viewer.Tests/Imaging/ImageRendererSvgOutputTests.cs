using System.Xml.Linq;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.MathMl;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Viewer.Tests.Imaging;

/// <summary>
///     Unit tests for the SVG output of the render operation: a MathML equation written through the typed SVG model, an
///     SVG drawing read and written back, the refusal of every other source, the pixel operations, and the staging of the
///     output file.
/// </summary>
public class ImageRendererSvgOutputTests
{
    /// <summary>The SVG namespace.</summary>
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";

    /// <summary>
    ///     Renders a source to an SVG output.
    /// </summary>
    /// <param name="path">The input path.</param>
    /// <param name="output">The output path.</param>
    /// <param name="source">The loading options, or <see langword="null"/> for the defaults.</param>
    /// <param name="write">The write options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The result.</returns>
    private static RenderResult Render(string path, string output, SourceOptions? source = null, WriteOptions? write = null) =>
        ImageRenderer.Execute(
            SourceLoader.Probe(path),
            new RenderRequest(output) { Source = source ?? new SourceOptions(), Write = write ?? WriteOptions.Default });

    /// <summary>
    ///     Copies the quadratic formula fixture into a directory.
    /// </summary>
    /// <param name="directory">The directory.</param>
    /// <returns>The path of the copy.</returns>
    private static string CopyQuadratic(TempDirectory directory)
    {
        var path = directory.Combine("quadratic.mml");
        File.Copy(FixtureFactory.FixturePath(Path.Join("mathml", "quadratic.mml")), path);
        return path;
    }

    /// <summary>
    ///     Test that an equation is written as an SVG of the size of its picture, as the SVG format with the same facts a
    ///     raster output has, and that the file is well-formed SVG with the equation as text, paths, and rectangles.
    /// </summary>
    [Fact]
    public void ImageRenderer_Execute_MathMlToSvg_WritesTheEquationAtThePictureSize()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = CopyQuadratic(directory);
        var output = directory.Combine("quadratic.svg");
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

        // Assert: well-formed SVG of that size, with text, paths, and the fraction bar as shapes
        var root = XDocument.Load(output).Root!;
        Assert.Equal(Svg + "svg", root.Name);
        Assert.Equal(natural.Width.ToString(System.Globalization.CultureInfo.InvariantCulture), root.Attribute("width")!.Value);
        Assert.NotEmpty(root.Descendants(Svg + "text"));
        Assert.NotEmpty(root.Descendants(Svg + "path"));
        Assert.NotEmpty(root.Descendants(Svg + "rect"));
        Assert.DoesNotContain(root.Descendants(), element => element.Name.LocalName is "script" or "style");
        Assert.Empty(Directory.GetFiles(directory.Path, ".canvasnet-*"));
    }

    /// <summary>
    ///     Test that the scale, a requested size, and the display fragment size the SVG as they size the pixels, that the
    ///     picture is transparent unless a background is given, and that a given background is the first rectangle.
    /// </summary>
    [Fact]
    public void ImageRenderer_Execute_MathMlToSvg_FollowsScaleSizeDisplayAndBackground()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = CopyQuadratic(directory);
        var natural = SourceLoader.Probe(input);
        var scaled = SourceLoader.Load(input, new SourceOptions { Scale = 2 });

        // Act
        var twice = Render(input, directory.Combine("twice.svg"), new SourceOptions { Scale = 2 });
        var boxed = Render(input, directory.Combine("boxed.svg"), new SourceOptions { Width = 100, Height = 100 });
        var inline = Render(input, directory.Combine("inline.svg"), new SourceOptions { MathMl = new EquationOptions { Display = MathMlDisplay.Inline } });
        var plain = XDocument.Load(directory.Combine("twice.svg")).Root!;
        var colored = Render(input, directory.Combine("colored.svg"), new SourceOptions { Background = new Rgba32(255, 0, 0, 255) });
        var filled = XDocument.Load(directory.Combine("colored.svg")).Root!;

        // Assert: the sizes are those of the raster pictures
        using (scaled)
        {
            Assert.Equal((scaled.Surface.Width, scaled.Surface.Height), (twice.Pages[0].Result.Width, twice.Pages[0].Result.Height));
        }

        Assert.Equal((100, 100), (boxed.Pages[0].Result.Width, boxed.Pages[0].Result.Height));
        Assert.True(inline.Pages[0].Result.Width < natural.Width);
        Assert.Contains(inline.Pages[0].Operations[0].Fields, f => f is { Key: "display", Value: "inline" });

        // Assert: the facts of the page carry the display and the baseline of the mode drawn, as the pixel loader's do
        using var loadedInline = SourceLoader.Load(input, new SourceOptions { MathMl = new EquationOptions { Display = MathMlDisplay.Inline } });
        var facts = inline.Pages[0].Info.Equation;
        Assert.Equal(("inline", loadedInline.Info.Equation!.Baseline), (facts!.Display, facts.Baseline));
        Assert.Equal((inline.Pages[0].Info.Width, inline.Pages[0].Info.Height), (loadedInline.Info.Width, loadedInline.Info.Height));
        Assert.Equal("block", natural.Equation!.Display);

        // Assert: transparent without a background, a filled first rectangle with one
        Assert.DoesNotContain(plain.Elements(Svg + "rect"), rect => (string?)rect.Attribute("width") == plain.Attribute("width")!.Value);
        var first = filled.Elements().First(element => element.Name != Svg + "title");
        Assert.Equal(Svg + "rect", first.Name);
        Assert.Equal("#ff0000", (string?)first.Attribute("fill"), ignoreCase: true);
        Assert.Contains(colored.Pages[0].Operations[0].Fields, f => f is { Key: "background", Value: "#FF0000" });
    }

    /// <summary>
    ///     Test that the notes of the equation (an element MathML Core does not have) reach the result, and that strict mode
    ///     fails with <c>unsupported-feature</c> and writes nothing; a syntax error is <c>mathml-error</c>.
    /// </summary>
    [Fact]
    public void ImageRenderer_Execute_MathMlToSvg_ReportsNotesStrictAndSyntaxErrors()
    {
        // Arrange
        using var directory = new TempDirectory();
        var fenced = FixtureFactory.WriteText(directory.Path, "fenced.mml", "<math xmlns=\"http://www.w3.org/1998/Math/MathML\"><mfenced><mi>x</mi></mfenced></math>");
        var broken = FixtureFactory.WriteText(directory.Path, "broken.mml", "<math xmlns=\"http://www.w3.org/1998/Math/MathML\"><mi>x</mo></math>");

        // Act
        var lenient = Render(fenced, directory.Combine("lenient.svg"));
        var strict = Assert.Throws<ViewerException>(() => Render(fenced, directory.Combine("strict.svg"), new SourceOptions { Strict = true }));
        var syntax = Assert.Throws<ViewerException>(() => Render(broken, directory.Combine("broken.svg")));

        // Assert
        Assert.Contains(lenient.Pages[0].Diagnostics, d => d is { Severity: "unsupported", Code: "mathml-element-unsupported" });
        Assert.Equal(ErrorCodes.UnsupportedFeature, strict.Code);
        Assert.False(File.Exists(directory.Combine("strict.svg")));
        Assert.Equal(ErrorCodes.MathMlError, syntax.Code);
        Assert.False(File.Exists(directory.Combine("broken.svg")));
    }

    /// <summary>
    ///     Test that an SVG drawing is read into the typed model and written back: what the model does not carry (a script,
    ///     an unknown element) is dropped and reported, the style sheet is resolved into presentation attributes, and
    ///     writing the result again changes nothing.
    /// </summary>
    [Fact]
    public void ImageRenderer_Execute_SvgToSvg_SanitizesReportsAndIsStable()
    {
        // Arrange: a drawing with a script, an unknown element, and a style sheet rule
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteText(
            directory.Path,
            "dirty.svg",
            "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"40\" height=\"20\" viewBox=\"0 0 40 20\">"
            + "<style>.a { fill: #ff0000 }</style><script>alert(1)</script><bogus/><rect class=\"a\" x=\"2\" y=\"2\" width=\"10\" height=\"10\"/></svg>");

        // Act
        var first = Render(input, directory.Combine("clean.svg"));
        var second = Render(directory.Combine("clean.svg"), directory.Combine("again.svg"));

        // Assert: the facts, the reports, and the content
        var page = Assert.Single(first.Pages);
        Assert.Equal((OutputFormat.Svg, 40, 20), (page.Result.Format, page.Result.Width, page.Result.Height));
        Assert.Equal(["sanitize"], page.Operations.Select(o => o.Op));
        Assert.NotEmpty(page.Diagnostics);
        Assert.All(page.Diagnostics, d => Assert.Equal(("svg", "unsupported"), (d.Source, d.Severity)));
        var root = XDocument.Load(directory.Combine("clean.svg")).Root!;
        Assert.DoesNotContain(root.Descendants(), element => element.Name.LocalName is "script" or "style" or "bogus");
        Assert.Equal("#ff0000", (string?)root.Element(Svg + "rect")!.Attribute("fill"), ignoreCase: true);

        // Assert: writing the written drawing again has nothing to drop and gives the same text
        Assert.Empty(second.Pages[0].Diagnostics);
        Assert.Equal(File.ReadAllText(directory.Combine("clean.svg")), File.ReadAllText(directory.Combine("again.svg")));
    }

    /// <summary>
    ///     Test that an SVG drawing whose only loss is an element the model does not represent (foreignObject, a script,
    ///     metadata, animation) is reported as an <c>svg-unsupported-element</c> note, refused under strict mode with
    ///     <c>unsupported-feature</c>, and written without it, and that title, desc, and style are not findings.
    /// </summary>
    [Fact]
    public void ImageRenderer_Execute_SvgToSvg_UnsupportedElementsAreReportedAndStrictRefuses()
    {
        // Arrange
        using var directory = new TempDirectory();
        const string Head = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"20\" height=\"10\">";
        var quiet = FixtureFactory.WriteText(directory.Path, "quiet.svg", Head + "<title>t</title><desc>d</desc><style>.a{fill:red}</style><rect class=\"a\" width=\"5\" height=\"5\"/></svg>");
        string[] losses = ["<foreignObject width=\"5\" height=\"5\"><p xmlns=\"http://www.w3.org/1999/xhtml\">x</p></foreignObject>", "<script>alert(1)</script>", "<metadata>m</metadata>", "<animate attributeName=\"x\"/>"];

        // Act
        var clean = Render(quiet, directory.Combine("quiet-out.svg"));

        // Assert: nothing is lost, so nothing is reported
        Assert.Empty(clean.Pages[0].Diagnostics);
        foreach (var (loss, index) in losses.Select((loss, index) => (loss, index)))
        {
            var path = FixtureFactory.WriteText(directory.Path, $"loss{index}.svg", Head + loss + "<rect width=\"5\" height=\"5\"/></svg>");
            var output = directory.Combine($"loss{index}-out.svg");
            var result = Render(path, output);
            var note = Assert.Single(result.Pages[0].Diagnostics);
            Assert.Equal(("svg", "unsupported", "svg-unsupported-element"), (note.Source, note.Severity, note.Code));
            Assert.DoesNotContain("script", File.ReadAllText(output), StringComparison.Ordinal);

            var strict = Assert.Throws<ViewerException>(() => Render(path, directory.Combine($"loss{index}-strict.svg"), new SourceOptions { Strict = true }));
            Assert.Equal(ErrorCodes.UnsupportedFeature, strict.Code);
            Assert.False(File.Exists(directory.Combine($"loss{index}-strict.svg")));
        }
    }

    /// <summary>
    ///     Test that strict mode refuses to drop anything from an SVG drawing, with <c>unsupported-feature</c>, and writes
    ///     nothing; and that a malformed drawing is <c>corrupt-input</c>.
    /// </summary>
    [Fact]
    public void ImageRenderer_Execute_SvgToSvg_StrictRefusesDropsAndMalformedIsCorrupt()
    {
        // Arrange
        using var directory = new TempDirectory();
        var dirty = FixtureFactory.WriteText(directory.Path, "dirty.svg", "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"4\" height=\"4\"><bogus/></svg>");
        var info = SourceLoader.Probe(dirty);
        var malformed = FixtureFactory.WriteText(directory.Path, "bad.svg", "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"4\" height=\"4\"><g></svg>");

        // Act
        var strict = Assert.Throws<ViewerException>(
            () => ImageRenderer.Execute(info, new RenderRequest(directory.Combine("strict.svg")) { Source = new SourceOptions { Strict = true } }));

        // Assert
        Assert.Equal(ErrorCodes.UnsupportedFeature, strict.Code);
        Assert.False(File.Exists(directory.Combine("strict.svg")));
        var corrupt = Assert.Throws<ViewerException>(() => Render(malformed, directory.Combine("bad-out.svg")));
        Assert.Equal(ErrorCodes.CorruptInput, corrupt.Code);
        Assert.False(File.Exists(directory.Combine("bad-out.svg")));
    }

    /// <summary>
    ///     Test that every other kind of source fails with <c>unsupported-format</c> before anything is loaded or written,
    ///     naming the kind, and that the unsupported kind is judged before the pixel operations.
    /// </summary>
    [Fact]
    public void ImageRenderer_Execute_OtherSources_AreUnsupportedFormat()
    {
        // Arrange: a PNG
        using var directory = new TempDirectory();
        var png = directory.Combine("in.png");
        using (var surface = FixtureFactory.CreateGradient())
        {
            PngCodec.Save(surface, png);
        }

        var output = directory.Combine("out.svg");

        // Act
        var plain = Assert.Throws<ViewerException>(() => Render(png, output));
        var withOperation = Assert.Throws<ViewerException>(
            () => ImageRenderer.Execute(
                SourceLoader.Probe(png),
                new RenderRequest(output) { Operations = [new ResizeOperation(2, 2, ResamplingMode.Nearest)] }));

        // Assert
        Assert.Equal(ErrorCodes.UnsupportedFormat, plain.Code);
        Assert.Contains("png", plain.Message, StringComparison.Ordinal);
        Assert.Equal(ErrorCodes.UnsupportedFormat, withOperation.Code);
        Assert.False(File.Exists(output));
    }

    /// <summary>
    ///     Test that the pixel operations are refused for an SVG output with <c>usage-error</c>.
    /// </summary>
    [Fact]
    public void ImageRenderer_Execute_SvgOutputWithOperations_IsUsageError()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = CopyQuadratic(directory);
        var output = directory.Combine("out.svg");

        // Act
        var error = Assert.Throws<ViewerException>(
            () => ImageRenderer.Execute(
                SourceLoader.Probe(input),
                new RenderRequest(output) { Operations = [new ResizeOperation(2, 2, ResamplingMode.Nearest)] }));

        // Assert
        Assert.Equal(ErrorCodes.UsageError, error.Code);
        Assert.False(File.Exists(output));
    }

    /// <summary>
    ///     Test that the checks of every output apply to an SVG output: the input is never overwritten, an existing file is
    ///     kept under no-clobber, an existing file is replaced otherwise, and the page placeholder names each page.
    /// </summary>
    [Fact]
    public void ImageRenderer_Execute_SvgOutput_ChecksTheTargetAndReplacesAtomically()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteText(directory.Path, "drawing.svg", "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"4\" height=\"4\"><rect width=\"2\" height=\"2\"/></svg>");
        var existing = FixtureFactory.WriteText(directory.Path, "existing.svg", "old");

        // Act
        var same = Assert.Throws<ViewerException>(() => Render(input, input));
        var exists = Assert.Throws<ViewerException>(() => Render(input, existing, null, WriteOptions.Default with { NoClobber = true }));
        var untouched = File.ReadAllText(existing);
        Render(input, existing);
        var paged = ImageRenderer.Execute(SourceLoader.Probe(input), new RenderRequest(directory.Combine("page-{page}.svg")) { AllPages = true });

        // Assert
        Assert.Equal(ErrorCodes.SameInputOutput, same.Code);
        Assert.Equal(ErrorCodes.OutputExists, exists.Code);
        Assert.Equal("old", untouched);
        Assert.StartsWith("<svg", File.ReadAllText(existing), StringComparison.Ordinal);
        Assert.Equal([directory.Combine("page-1.svg")], paged.Pages.Select(p => p.Result.Path));
        Assert.True(File.Exists(directory.Combine("page-1.svg")));
        Assert.Empty(Directory.GetFiles(directory.Path, ".canvasnet-*"));
    }

    /// <summary>
    ///     Test that the SVG output is chosen by the extension in any case, that the format <see cref="OutputFormat.Svg"/>
    ///     chooses it for any name, and that naming a pixel format wins over the extension.
    /// </summary>
    [Fact]
    public void ImageRenderer_Execute_SvgFormatIsChosenByExtensionOrFormat()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = CopyQuadratic(directory);

        // Act
        var upper = Render(input, directory.Combine("UPPER.SVG"));
        var named = Render(input, directory.Combine("named.txt"), null, WriteOptions.Default with { Format = OutputFormat.Svg });
        var pixels = Render(input, directory.Combine("pixels.svg"), null, WriteOptions.Default with { Format = OutputFormat.Png });

        // Assert
        Assert.Equal(OutputFormat.Svg, upper.Pages[0].Result.Format);
        Assert.Equal(OutputFormat.Svg, named.Pages[0].Result.Format);
        Assert.StartsWith("<svg", File.ReadAllText(directory.Combine("named.txt")), StringComparison.Ordinal);
        Assert.Equal(OutputFormat.Png, pixels.Pages[0].Result.Format);
        Assert.Equal(0x89, File.ReadAllBytes(directory.Combine("pixels.svg"))[0]);
    }
}
