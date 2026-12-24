using System.Xml.Linq;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.MathMl;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Viewer.Tests.Imaging;

/// <summary>
///     Unit tests for the TeX math source of the SourceLoader class: recognizing a <c>.tex</c> equation, probing it, the
///     delimiters and the display mode, the fragment that overrides it, drawing and SVG output, the examples of the user
///     guide, and the mapping of the library's failures with the positions in the TeX file.
/// </summary>
public class SourceLoaderTexTests
{
    /// <summary>The SVG namespace.</summary>
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";

    /// <summary>
    ///     Finds the folder that contains the solution file by walking up from the test output folder.
    /// </summary>
    /// <returns>The repository root.</returns>
    private static string FindRepositoryRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
        {
            if (File.Exists(Path.Join(folder.FullName, "CanvasNet.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException($"The repository root (the folder with CanvasNet.slnx) was not found above {AppContext.BaseDirectory}.");
    }

    /// <summary>
    ///     Counts the pixels of a surface that are dark ink.
    /// </summary>
    /// <param name="surface">The surface.</param>
    /// <returns>The number of opaque pixels whose channels are all below 80.</returns>
    private static int CountInk(Surface surface) =>
        Enumerable.Range(0, surface.Height).Sum(y => Enumerable.Range(0, surface.Width).Count(x =>
            surface[x, y].A == 255 && surface[x, y].R < 80 && surface[x, y].G < 80 && surface[x, y].B < 80));

    /// <summary>
    ///     Test that the <c>.tex</c> extension is recognized by name in any case, even when the text holds an SVG element,
    ///     and that the kind is the equation kind of MathML.
    /// </summary>
    [Fact]
    public void SourceLoader_Detect_TexExtension_ReturnsMathMl()
    {
        // Arrange
        using var directory = new TempDirectory();
        const string text = "x = \\text{<svg xmlns=\"http://www.w3.org/2000/svg\"/>}";
        var lower = FixtureFactory.WriteText(directory.Path, "eq.tex", text);
        var upper = FixtureFactory.WriteText(directory.Path, "Eq.TEX", text);

        // Act / Assert
        Assert.Equal(SourceKind.MathMl, SourceLoader.Detect(lower));
        Assert.Equal(SourceKind.MathMl, SourceLoader.Detect(upper));
        Assert.Equal(SourceKind.MathMl, SourceLoader.DetectContent("<svg xmlns='http://www.w3.org/2000/svg'/>"u8, ".tex"));
        Assert.Equal(SourceKind.MathMl, SourceLoader.ExtensionKinds[".tex"]);
    }

    /// <summary>
    ///     Test that a link never names a TeX equation: no image source draws one, so the kind of a link to a <c>.tex</c>
    ///     file is unknown (the kind of a <c>.mml</c> link stays the equation), whatever the case of the name.
    /// </summary>
    [Fact]
    public void SourceLoader_KindOfFile_TexEquation_IsNotALinkKind()
    {
        // Act / Assert
        Assert.Null(SourceLoader.SvgImages.KindOfFile("eq.tex"));
        Assert.Null(SourceLoader.SvgImages.KindOfFile("Eq.TEX"));
        Assert.Null(SourceLoader.SvgImages.KindOfName("figures/eq.tex#display=inline"));
        Assert.Equal(SourceKind.MathMl, SourceLoader.SvgImages.KindOfFile("eq.mml"));
    }

    /// <summary>
    ///     Test that a TeX equation is probed without drawing it: the natural size and baseline that the library measures
    ///     for the same TeX text, one page with transparency, the block display of a file without delimiters, and the TeX
    ///     text as an annotation.
    /// </summary>
    [Fact]
    public void SourceLoader_Probe_TexEquation_ReportsEquationFacts()
    {
        // Arrange
        using var directory = new TempDirectory();
        var path = FixtureFactory.WriteText(directory.Path, "quadratic.tex", "x = \\frac{-b \\pm \\sqrt{b^2 - 4ac}}{2a}\n");

        // Act
        var info = SourceLoader.Probe(path);

        // Assert: the size the library measures for the same text in block display
        var measured = MathMlDocument.ParseTex("x = \\frac{-b \\pm \\sqrt{b^2 - 4ac}}{2a}\n", MathMlDisplay.Block).Measure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(SourceKind.MathMl, info.Format);
        Assert.Equal((1, 4, true), (info.PageCount, info.Channels, info.HasAlpha));
        Assert.Equal((measured.Width, measured.Height), (info.Width, info.Height));
        var facts = Assert.IsType<EquationFacts>(info.Equation);
        Assert.Equal(("block", measured.Baseline), (facts.Display, facts.Baseline));
        Assert.Equal(["application/x-tex"], facts.AnnotationEncodings);
        Assert.True(facts.ElementCount > 10);
    }

    /// <summary>
    ///     Test that the delimiters around the whole text set the display mode and are not part of the equation: a dollar
    ///     sign or <c>\(</c> is inline, two dollar signs or <c>\[</c> are block, no delimiters are block, and white space
    ///     around them is allowed.
    /// </summary>
    /// <param name="text">The text of the file.</param>
    /// <param name="display">The expected display mode.</param>
    [Theory]
    [InlineData("x^2", "block")]
    [InlineData("$x^2$", "inline")]
    [InlineData("\\(x^2\\)", "inline")]
    [InlineData("$$x^2$$", "block")]
    [InlineData("\\[x^2\\]", "block")]
    [InlineData("\n  $ x^2 $  \n", "inline")]
    [InlineData("\n  $$\n x^2\n $$\n", "block")]
    public void SourceLoader_Probe_TexDelimiters_SetTheDisplay(string text, string display)
    {
        // Arrange
        using var directory = new TempDirectory();
        var path = FixtureFactory.WriteText(directory.Path, "eq.tex", text);
        var plain = FixtureFactory.WriteText(directory.Path, "plain.tex", "x^2");

        // Act
        var info = SourceLoader.Probe(path);
        var plainInfo = SourceLoader.Probe(plain);

        // Assert: the display, and the same equation as without the delimiters in the same display
        Assert.Equal(display, info.Equation!.Display);
        var reference = SourceLoader.Probe(InputReference.Parse(plain + "#display=" + display));
        Assert.Equal((reference.Width, reference.Height), (info.Width, info.Height));
        Assert.Equal(info.Equation.ElementCount, plainInfo.Equation!.ElementCount);
    }

    /// <summary>
    ///     Test that the delimiters are replaced by spaces and not removed (so a position in the file is the position in the
    ///     TeX text), that a dollar sign that is escaped does not close the equation, and that text that only looks like
    ///     delimiters stays as written.
    /// </summary>
    [Fact]
    public void SourceLoader_StripMathDelimiters_KeepsEveryPosition()
    {
        // Act
        var dollars = SourceLoader.StripMathDelimiters("$x$");
        var doubled = SourceLoader.StripMathDelimiters("  $$x$$\n");
        var parentheses = SourceLoader.StripMathDelimiters("\\(x\\)");
        var brackets = SourceLoader.StripMathDelimiters("\\[x\\]");
        var escaped = SourceLoader.StripMathDelimiters("$x\\$");
        var none = SourceLoader.StripMathDelimiters("x");
        var single = SourceLoader.StripMathDelimiters("$");
        var empty = SourceLoader.StripMathDelimiters(string.Empty);

        // Assert
        Assert.Equal((MathMlDisplay.Inline, " x "), dollars);
        Assert.Equal((MathMlDisplay.Block, "    x  \n"), doubled);
        Assert.Equal((MathMlDisplay.Inline, "  x  "), parentheses);
        Assert.Equal((MathMlDisplay.Block, "  x  "), brackets);
        Assert.Equal((MathMlDisplay.Block, "$x\\$"), escaped);
        Assert.Equal((MathMlDisplay.Block, "x"), none);
        Assert.Equal((MathMlDisplay.Block, "$"), single);
        Assert.Equal((MathMlDisplay.Block, string.Empty), empty);
    }

    /// <summary>
    ///     Test that the display fragment of the input replaces the display mode of the file, as it does for MathML, that an
    ///     inline summation is smaller than the block one, and that the operation names the display mode.
    /// </summary>
    [Fact]
    public void SourceLoader_Load_TexDisplayFragment_OverridesTheDisplay()
    {
        // Arrange: a summation with limits, which is much taller in display style
        using var directory = new TempDirectory();
        var path = FixtureFactory.WriteText(directory.Path, "sum.tex", "\\sum_{i=1}^{n} i");
        var info = SourceLoader.Probe(path);

        // Act
        var selected = SourceLoader.Probe(InputReference.Parse(path + "#display=inline"));
        using var block = SourceLoader.Load(path, new SourceOptions());
        using var inline = SourceLoader.Load(path, new SourceOptions { MathMl = new EquationOptions { Display = MathMlDisplay.Inline } });

        // Assert: the file is block, the fragment lays it out inline, and the inline picture is smaller
        Assert.Equal("block", info.Equation!.Display);
        Assert.Equal("inline", selected.Equation!.Display);
        Assert.Equal((info.Width, info.Height), (block.Surface.Width, block.Surface.Height));
        Assert.True(inline.Surface.Height < block.Surface.Height);
        Assert.Equal((inline.Surface.Width, inline.Surface.Height), (selected.Width, selected.Height));
        Assert.Contains(new KeyValuePair<string, object>("display", "inline"), Assert.Single(inline.Operations).Fields);
    }

    /// <summary>
    ///     Test that a TeX equation is drawn at its natural size over white in black ink without a note, that a scale lays
    ///     it out again at a larger size.
    /// </summary>
    [Fact]
    public void SourceLoader_Load_TexEquation_DrawsAtTheNaturalSizeOverWhite()
    {
        // Arrange
        using var directory = new TempDirectory();
        var path = FixtureFactory.WriteText(directory.Path, "gauss.tex", "$$\\int_{-\\infty}^{\\infty} e^{-x^2}\\,dx = \\sqrt{\\pi}$$");
        var info = SourceLoader.Probe(path);

        // Act
        using var loaded = SourceLoader.Load(path, new SourceOptions { Strict = true });
        using var scaled = SourceLoader.Load(path, new SourceOptions { Scale = 2, Strict = true });

        // Assert
        Assert.Equal((info.Width, info.Height), (loaded.Surface.Width, loaded.Surface.Height));
        Assert.True(loaded.IsVector);
        Assert.Equal(new Rgba32(255, 255, 255, 255), loaded.Surface[0, 0]);
        Assert.True(CountInk(loaded.Surface) > 100);
        Assert.Empty(loaded.Diagnostics);
        Assert.True(scaled.Surface.Width >= loaded.Surface.Width * 2 - 2 && scaled.Surface.Height >= loaded.Surface.Height * 2 - 2);
    }

    /// <summary>
    ///     Test that a TeX equation is written as SVG of the size of its picture, well-formed, with the glyphs as text and
    ///     paths and the fraction bar as a rectangle.
    /// </summary>
    [Fact]
    public void ImageRenderer_Execute_TexToSvg_WritesTheEquationAtThePictureSize()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteText(directory.Path, "fraction.tex", "\\frac{a+b}{\\sqrt{c}}");
        var output = directory.Combine("fraction.svg");
        var natural = SourceLoader.Probe(input);

        // Act
        var result = ImageRenderer.Execute(
            natural,
            new RenderRequest(output) { Source = new SourceOptions(), Write = WriteOptions.Default });

        // Assert
        var page = Assert.Single(result.Pages);
        Assert.Equal((OutputFormat.Svg, natural.Width, natural.Height), (page.Result.Format, page.Result.Width, page.Result.Height));
        Assert.Empty(page.Diagnostics);
        var root = XDocument.Load(output).Root!;
        Assert.Equal(Svg + "svg", root.Name);
        Assert.NotEmpty(root.Descendants(Svg + "text"));
        Assert.NotEmpty(root.Descendants(Svg + "rect"));
    }

    /// <summary>
    ///     Test that every TeX example of the user guide gallery (<c>docs/user_guide/examples/tex-*.tex</c>) draws in strict
    ///     mode without a diagnostic and is not blank.
    /// </summary>
    [Fact]
    public void SourceLoader_Load_TexGalleryExamples_RenderStrictWithoutDiagnostics()
    {
        // Arrange
        var examples = Directory.GetFiles(Path.Join(FindRepositoryRoot(), "docs", "user_guide", "examples"), "tex-*.tex");

        // Act / Assert
        Assert.True(examples.Length >= 5, $"Only {examples.Length} TeX examples were found.");
        foreach (var example in examples)
        {
            using var loaded = SourceLoader.Load(example, new SourceOptions { Strict = true });
            Assert.True(loaded.Diagnostics.Count == 0, $"'{example}' reports: {string.Join("; ", loaded.Diagnostics.Select(d => d.Message))}");
            Assert.True(CountInk(loaded.Surface) > 50, $"'{example}' is blank.");
        }
    }

    /// <summary>
    ///     Test that malformed TeX is a <c>mathml-error</c> that names the file, carries the TeX code and the hint of the
    ///     library, and locates the error at the line and column in the file, also when the text is between delimiters
    ///     (they keep their place).
    /// </summary>
    [Fact]
    public void SourceLoader_Probe_TexSyntaxError_IsMathMlErrorLocatedInTheFile()
    {
        // Arrange: a fraction that is never closed, on the second line, after a dollar sign
        using var directory = new TempDirectory();
        var path = FixtureFactory.WriteText(directory.Path, "broken.tex", "$$\n x + \\frac{a}{b\n$$");

        // Act
        var error = Assert.Throws<ViewerException>(() => SourceLoader.Probe(path));

        // Assert
        Assert.Equal((ErrorCodes.MathMlError, MathMlDiagnosticCodes.TexSyntaxError), (error.Code, error.DetailCode));
        Assert.Contains("broken.tex", error.Message, StringComparison.Ordinal);
        Assert.NotNull(error.Hint);
        Assert.Equal(2, error.Location!.Line);
    }

    /// <summary>
    ///     Test that a command that is not supported is drawn as an error marker with the unsupported note of the library
    ///     at its position, and that strict mode makes it an <c>unsupported-feature</c> error.
    /// </summary>
    [Fact]
    public void SourceLoader_Load_TexUnsupportedCommand_IsNoteOrStrictError()
    {
        // Arrange
        using var directory = new TempDirectory();
        var path = FixtureFactory.WriteText(directory.Path, "color.tex", "x + \\color{red} y");

        // Act
        using var loaded = SourceLoader.Load(path, new SourceOptions());
        var strict = Assert.Throws<ViewerException>(() => SourceLoader.Load(path, new SourceOptions { Strict = true }));

        // Assert
        var note = Assert.Single(loaded.Diagnostics);
        Assert.Equal(MathMlDiagnosticCodes.TexCommandUnsupported, note.Code);
        Assert.Equal("unsupported", note.Severity);
        Assert.Equal(1, note.Location!.Line);
        Assert.Equal(ErrorCodes.UnsupportedFeature, strict.Code);
    }

    /// <summary>
    ///     Test that a TeX text longer than the text limit is <c>corrupt-input</c> naming the file and the limit, and that a
    ///     structural limit (nesting) is <c>budget-exceeded</c>.
    /// </summary>
    [Fact]
    public void SourceLoader_Probe_TexLimits_AreCorruptInputAndBudgetExceeded()
    {
        // Arrange
        using var directory = new TempDirectory();
        var huge = FixtureFactory.WriteText(directory.Path, "huge.tex", "x" + new string(' ', MathMlLimits.Default.MaxTextSize + 1));
        var deep = FixtureFactory.WriteText(directory.Path, "deep.tex", new string('{', 2_000) + "x" + new string('}', 2_000));

        // Act
        var corrupt = Assert.Throws<ViewerException>(() => SourceLoader.Probe(huge));
        var budget = Assert.Throws<ViewerException>(() => SourceLoader.Probe(deep));

        // Assert
        Assert.Equal(ErrorCodes.CorruptInput, corrupt.Code);
        Assert.Contains("huge.tex", corrupt.Message, StringComparison.Ordinal);
        Assert.Contains("MaxTextSize", corrupt.Message, StringComparison.Ordinal);
        Assert.Equal((ErrorCodes.BudgetExceeded, MathMlDiagnosticCodes.LimitExceeded), (budget.Code, budget.DetailCode));
    }

    /// <summary>
    ///     Test that a TeX file that is not valid UTF-8 is a <c>mathml-error</c> that names the file and is located at the
    ///     first malformed byte, with the hint of the MathML reader, and never the replacement character in the equation;
    ///     and that a byte-order mark and multibyte characters before the error are counted as characters.
    /// </summary>
    [Fact]
    public void SourceLoader_Probe_TexInvalidUtf8_IsMathMlErrorLocatedAtTheMalformedByte()
    {
        // Arrange: a lone continuation start (0xC3 without its second byte) after a byte-order mark, a line and two letters
        using var directory = new TempDirectory();
        var path = Path.Join(directory.Path, "bad.tex");
        byte[] bytes = [0xEF, 0xBB, 0xBF, .. "x\n \u00E9y "u8, 0xC3, 0x28, .. "z"u8];
        File.WriteAllBytes(path, bytes);
        var good = Path.Join(directory.Path, "good.tex");
        File.WriteAllBytes(good, [0xEF, 0xBB, 0xBF, .. "x = \u00E9"u8]);

        // Act
        var error = Assert.Throws<ViewerException>(() => SourceLoader.Probe(path));
        var info = SourceLoader.Probe(good);

        // Assert: line 2, after a space, an e acute, a y and a space, so column 5; the file with a mark and a letter is read
        Assert.Equal((ErrorCodes.MathMlError, MathMlDiagnosticCodes.SyntaxError), (error.Code, error.DetailCode));
        Assert.Contains("bad.tex", error.Message, StringComparison.Ordinal);
        Assert.Contains("UTF-8", error.Message, StringComparison.Ordinal);
        Assert.Equal((2, 5), (error.Location!.Line, error.Location.Column));
        Assert.NotNull(error.Hint);
        Assert.Equal(SourceKind.MathMl, info.Format);
    }
}
