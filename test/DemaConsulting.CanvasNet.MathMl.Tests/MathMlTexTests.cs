using System.Globalization;

namespace DemaConsulting.CanvasNet.MathMl.Tests;

/// <summary>
///     System tests of the TeX front end through the public API: <see cref="MathMlDocument.ParseTex"/> with its display
///     modes, sizes and baselines, the diagnostics, the limits and the determinism of what it draws.
/// </summary>
/// <remarks>
///     The golden corpus (equations drawn the same as hand-written MathML) is in <c>MathMlTexTests.Corpus.cs</c>.
/// </remarks>
public partial class MathMlTexTests
{
    /// <summary>
    ///     Measures a TeX equation.
    /// </summary>
    /// <param name="tex">The TeX text.</param>
    /// <param name="display">The display mode.</param>
    /// <returns>The size and the baseline at the default options.</returns>
    private static MathMlSize Measure(string tex, MathMlDisplay display = MathMlDisplay.Inline) =>
        MathMlDocument.ParseTex(tex, display).Measure(new MathMlRenderOptions { FontSize = 20 }, TestContext.Current.CancellationToken);

    /// <summary>
    ///     Validates that a null text is rejected and the defaults are an inline equation.
    /// </summary>
    [Fact]
    public void MathMlTex_ParseTex_NullText_ThrowsArgumentNullException()
    {
        // Act and Assert
        Assert.Throws<ArgumentNullException>(() => MathMlDocument.ParseTex(null!));
        Assert.Equal(MathMlDisplay.Inline, MathMlDocument.ParseTex("x").Display);
    }

    /// <summary>
    ///     Validates the description of a TeX document: the display mode, the source name, the element count, the
    ///     annotation that holds the TeX text, and no alternative text.
    /// </summary>
    [Fact]
    public void MathMlTex_ParseTex_Description_HasDisplaySourceAnnotationAndCount()
    {
        // Act
        var block = MathMlDocument.ParseTex("\\frac{a}{b}", MathMlDisplay.Block, new MathMlOpenOptions { SourceName = "eq.tex" });
        var inline = MathMlDocument.ParseTex("\\frac{a}{b}", MathMlDisplay.Inline);

        // Assert
        Assert.Equal(MathMlDisplay.Block, block.Display);
        Assert.Equal(MathMlDisplay.Inline, inline.Display);
        Assert.Equal("eq.tex", block.SourceName);
        Assert.Null(inline.SourceName);
        Assert.Equal(4, block.ElementCount);
        Assert.Null(block.AltText);
        var annotation = Assert.Single(block.Annotations);
        Assert.Equal(new MathMlAnnotation("application/x-tex", "\\frac{a}{b}"), annotation);
    }

    /// <summary>
    ///     Validates that a display equation lays out its limits above and below and an inline one as scripts, and that the
    ///     render option overrides the display mode of the document.
    /// </summary>
    [Fact]
    public void MathMlTex_Measure_BlockVersusInline_ChangesTheLimitsAndTheOptionOverrides()
    {
        // Arrange
        const string Tex = "\\sum_{i=1}^{n} i";
        var options = new MathMlRenderOptions { FontSize = 20 };
        var overridden = new MathMlRenderOptions { FontSize = 20, Display = MathMlDisplay.Block };
        var inline = MathMlDocument.ParseTex(Tex, MathMlDisplay.Inline);

        // Act
        var inlineSize = inline.Measure(options, TestContext.Current.CancellationToken);
        var blockSize = MathMlDocument.ParseTex(Tex, MathMlDisplay.Block).Measure(options, TestContext.Current.CancellationToken);
        var overriddenSize = inline.Measure(overridden, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(blockSize.Height > inlineSize.Height, "limits above and below are taller than scripts");
        Assert.Equal(blockSize, overriddenSize);
    }

    /// <summary>
    ///     Validates the size and the baseline of the vector picture: the same as the measure and the raster size, and the
    ///     ascent and the descent add up to the height.
    /// </summary>
    [Theory]
    [InlineData("x", MathMlDisplay.Inline)]
    [InlineData("\\frac{a+b}{c}", MathMlDisplay.Block)]
    [InlineData("\\sqrt{\\sum_{i} x_i^2}", MathMlDisplay.Block)]
    [InlineData("\\begin{pmatrix}a&b\\\\c&d\\end{pmatrix}", MathMlDisplay.Block)]
    public void MathMlTex_RenderSvg_SizeAndBaseline_EqualMeasureAndRaster(string tex, MathMlDisplay display)
    {
        // Arrange
        var document = MathMlDocument.ParseTex(tex, display);
        var options = new MathMlRenderOptions { FontSize = 24, Scale = 2 };

        // Act
        var size = document.Measure(options, TestContext.Current.CancellationToken);
        var picture = document.RenderSvg(options, TestContext.Current.CancellationToken);
        using var surface = document.Render(options, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(size, picture.Size);
        Assert.Equal((size.Width, size.Height), (surface.Width, surface.Height));
        Assert.Equal(picture.Height, picture.Ascent + picture.Descent);
        Assert.InRange(picture.Baseline, 0, picture.Height);
    }

    /// <summary>
    ///     Validates structural size relations of TeX equations: a script and a fraction make the picture taller, a stretched
    ///     delimiter is taller than a plain one, and a fraction sits on the math axis (it reaches below the baseline).
    /// </summary>
    [Fact]
    public void MathMlTex_Measure_Structure_HasTheExpectedSizes()
    {
        // Act
        var plain = Measure("x");
        var superscript = Measure("x^2");
        var fraction = Measure("\\frac{a}{b}", MathMlDisplay.Block);
        var plainParens = Measure("(\\frac{a}{b})", MathMlDisplay.Block);
        var stretchedParens = Measure("\\left(\\frac{a}{b}\\right)", MathMlDisplay.Block);
        var matrix = Measure("\\begin{matrix}a&b&c\\\\d&e&f\\end{matrix}", MathMlDisplay.Block);
        var smallMatrix = Measure("\\begin{matrix}a&b\\\\d&e\\end{matrix}", MathMlDisplay.Block);

        // Assert
        Assert.True(superscript.Baseline > plain.Baseline, "a superscript raises the top");
        Assert.True(superscript.Width > plain.Width);
        Assert.True(fraction.Height > plain.Height);
        Assert.True(fraction.Height - fraction.Baseline > plain.Height - plain.Baseline, "the denominator hangs below the baseline");
        Assert.True(stretchedParens.Height > plainParens.Height, "\\left( stretches, ( does not");
        Assert.True(matrix.Width > smallMatrix.Width, "a third column makes the table wider");
    }

    /// <summary>
    ///     Validates that an empty or blank text is an empty equation of one transparent pixel, as an empty MathML
    ///     equation is.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("% only a comment")]
    public void MathMlTex_ParseTex_EmptyText_IsOnePixel(string tex)
    {
        // Act
        var size = Measure(tex);
        var empty = MathMlDocument.Parse(MathMlTestHelpers.Math(string.Empty)).Measure(new MathMlRenderOptions { FontSize = 20 }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(empty, size);
        Assert.Equal((1, 1), (size.Width, size.Height));
    }

    /// <summary>
    ///     Validates the text of the equation as the picture's alternative: there is none, and the picture has the TeX
    ///     characters as glyphs, drawn as text of the math font.
    /// </summary>
    [Fact]
    public void MathMlTex_RenderSvg_DrawsTheEquationAsTextInTheMathFont()
    {
        // Act
        var svg = MathMlDocument.ParseTex("x+y=1").RenderSvg(null, TestContext.Current.CancellationToken).ToSvgText();

        // Assert
        Assert.Contains("Noto Sans Math", svg, StringComparison.Ordinal);
        Assert.Contains("\U0001D465", svg, StringComparison.Ordinal);
        Assert.Contains("=", svg, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that the background option makes a rectangle in the vector picture.
    /// </summary>
    [Fact]
    public void MathMlTex_RenderSvg_Background_IsARectangle()
    {
        // Arrange
        var options = new MathMlRenderOptions { Background = new Canvas.Rgba32(255, 0, 0, 255) };

        // Act
        var svg = MathMlDocument.ParseTex("x").RenderSvg(options, TestContext.Current.CancellationToken).ToSvgText();

        // Assert
        Assert.Contains("<rect", svg, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a canceled token stops the work.
    /// </summary>
    [Fact]
    public void MathMlTex_RenderSvg_CanceledToken_Throws()
    {
        // Arrange
        var document = MathMlDocument.ParseTex("x");
        using var source = new CancellationTokenSource();
        source.Cancel();

        // Act and Assert
        Assert.Throws<OperationCanceledException>(() => document.RenderSvg(null, source.Token));
        Assert.Throws<OperationCanceledException>(() => document.Measure(null, source.Token));
    }

    /// <summary>
    ///     Validates that an unknown command is drawn visibly, is delivered once to the unsupported handler at its TeX
    ///     location in the order it occurs, and does not make the document unusable.
    /// </summary>
    [Fact]
    public void MathMlTex_Measure_UnknownCommand_IsDrawnAndReportedOnce()
    {
        // Arrange
        var document = MathMlDocument.ParseTex("x +\n\\foo y", MathMlDisplay.Inline, new MathMlOpenOptions { SourceName = "a.tex" });
        var (options, warnings, unsupported) = MathMlTestHelpers.Collecting();

        // Act
        var size = document.Measure(options, TestContext.Current.CancellationToken);
        var plain = Measure("x + y");
        var again = document.Measure(options, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(size.Width > plain.Width, "the error marker takes room");
        Assert.Equal(size, again);
        Assert.Equal(2, unsupported.Count);
        Assert.Equal(unsupported[0], unsupported[1]);
        var report = unsupported[0];
        Assert.Equal(MathMlDiagnosticCodes.TexCommandUnsupported, report.Feature);
        Assert.Equal(new MathMlLocation("a.tex", 2, 1), report.Location);
        Assert.DoesNotContain(warnings, warning => warning.Code == MathMlDiagnosticCodes.TextMissingGlyph);
    }

    /// <summary>
    ///     Validates strict mode: an unknown command, an unknown environment and <c>\!</c> become exceptions with the TeX
    ///     code and location, for both the measure and the vector export.
    /// </summary>
    [Theory]
    [InlineData("a \\foo b", 1, 3)]
    [InlineData("\\begin{tikz} a \\end{tikz}", 1, 1)]
    [InlineData("a\\!b", 1, 2)]
    [InlineData("\\text{\\foo}", 1, 7)]
    public void MathMlTex_RenderSvg_StrictMode_ThrowsForUnsupportedCommands(string tex, int line, int column)
    {
        // Arrange
        var document = MathMlDocument.ParseTex(tex);
        var (options, _, delivered) = MathMlTestHelpers.Collecting(strict: true);

        // Act
        var error = Assert.Throws<MathMlUnsupportedFeatureException>(() => document.RenderSvg(options, TestContext.Current.CancellationToken));
        Assert.Throws<MathMlUnsupportedFeatureException>(() => document.Measure(options, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(MathMlDiagnosticCodes.TexCommandUnsupported, error.Feature);
        Assert.Equal(new MathMlLocation(null, line, column), error.Location);
        Assert.NotEmpty(delivered);
    }

    /// <summary>
    ///     Validates that the accepted no-op commands and the <c>\</c> escapes draw strictly, with no report.
    /// </summary>
    [Fact]
    public void MathMlTex_RenderSvg_AcceptedNoOps_DrawStrictly()
    {
        // Arrange
        var document = MathMlDocument.ParseTex("x \\label{a} \\nonumber \\notag \\/ \\{ \\} \\% \\& \\# \\_ \\$ \\, \\; \\: \\quad");
        var (options, warnings, unsupported) = MathMlTestHelpers.Collecting(strict: true);

        // Act
        var picture = document.RenderSvg(options, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(picture.Width > 1);
        Assert.Empty(warnings);
        Assert.Empty(unsupported);
    }

    /// <summary>
    ///     Validates that malformed text throws the located syntax exception with the TeX code and a hint, through the
    ///     public API with a source name.
    /// </summary>
    [Theory]
    [InlineData("\\frac{a}", 1, 1)]
    [InlineData("a\n b }", 2, 4)]
    [InlineData("\\begin{cases} a \\end{matrix}", 1, 17)]
    public void MathMlTex_ParseTex_MalformedText_ThrowsLocatedSyntaxException(string tex, int line, int column)
    {
        // Act
        var error = Assert.Throws<MathMlSyntaxException>(() => MathMlDocument.ParseTex(tex, MathMlDisplay.Inline, new MathMlOpenOptions { SourceName = "bad.tex" }));

        // Assert
        Assert.Equal(MathMlDiagnosticCodes.TexSyntaxError, error.Code);
        Assert.Equal(new MathMlLocation("bad.tex", line, column), error.Location);
        Assert.False(string.IsNullOrEmpty(error.Hint));
        Assert.Contains($"bad.tex:{line}:{column}", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a text over the size limit is an <see cref="InvalidDataException"/> and one at the limit is read.
    /// </summary>
    [Fact]
    public void MathMlTex_ParseTex_TextOverTheLimit_ThrowsInvalidData()
    {
        // Arrange
        var options = new MathMlOpenOptions { Limits = new MathMlLimits { MaxTextSize = 5 } };

        // Act
        var document = MathMlDocument.ParseTex("x+y+z", MathMlDisplay.Inline, options);
        var error = Assert.Throws<InvalidDataException>(() => MathMlDocument.ParseTex("x+y+z+", MathMlDisplay.Inline, options));

        // Assert
        Assert.Equal(6, document.ElementCount);
        Assert.Contains("MaxTextSize", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates the limits through the public API: depth, elements, a long input of cheap tokens, and a table of many
    ///     cells are located limit errors, never another exception.
    /// </summary>
    [Fact]
    public void MathMlTex_ParseTex_HostileInput_FailsWithTheLimitErrors()
    {
        // Arrange
        var deep = new string('{', 400) + "x" + new string('}', 400);
        var wide = new string('x', 200_000);
        var table = "\\begin{matrix}" + string.Join("&", Enumerable.Repeat("x", 200)) + "\\end{matrix}";
        var small = new MathMlOpenOptions { Limits = new MathMlLimits { MaxTableCells = 100 } };

        // Act
        var deepError = Assert.Throws<MathMlSyntaxException>(() => MathMlDocument.ParseTex(deep));
        var wideError = Assert.Throws<MathMlSyntaxException>(() => MathMlDocument.ParseTex(wide));
        var tableError = Assert.Throws<MathMlSyntaxException>(() => MathMlDocument.ParseTex(table, MathMlDisplay.Block, small));

        // Assert
        Assert.All(new[] { deepError, wideError, tableError }, error => Assert.Equal(MathMlDiagnosticCodes.LimitExceeded, error.Code));
        Assert.Contains("MaxNestingDepth", deepError.Message, StringComparison.Ordinal);
        Assert.Contains("MaxElements", wideError.Message, StringComparison.Ordinal);
        Assert.Contains("MaxTableCells", tableError.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that the reports are capped by the diagnostics limit when delivered, with the standard notice.
    /// </summary>
    [Fact]
    public void MathMlTex_Measure_ManyUnsupportedCommands_AreCapped()
    {
        // Arrange
        var document = MathMlDocument.ParseTex(string.Concat(Enumerable.Repeat("\\foo ", 20)), MathMlDisplay.Inline, new MathMlOpenOptions { Limits = new MathMlLimits { MaxDiagnostics = 2 } });
        var (options, warnings, unsupported) = MathMlTestHelpers.Collecting();

        // Act
        _ = document.Measure(options, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(2, unsupported.Count);
        Assert.Contains(warnings, warning => warning.Code == MathMlDiagnosticCodes.DiagnosticsSuppressed);
    }

    /// <summary>
    ///     Validates determinism: the same TeX text gives the same SVG, under another culture and on several threads.
    /// </summary>
    [Fact]
    public void MathMlTex_RenderSvg_IsDeterministicAcrossCultureAndThreads()
    {
        // Arrange
        const string Tex = "\\int_0^1 \\frac{\\sin x}{x}\\,dx \\approx 0.946 \\quad \\begin{pmatrix}1.5&2\\\\3&4\\end{pmatrix}";
        var options = new MathMlRenderOptions { FontSize = 18.5 };
        var expected = MathMlDocument.ParseTex(Tex, MathMlDisplay.Block).RenderSvg(options, TestContext.Current.CancellationToken).ToSvgText();
        var previous = CultureInfo.CurrentCulture;
        string turkish;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            turkish = MathMlDocument.ParseTex(Tex, MathMlDisplay.Block).RenderSvg(options, TestContext.Current.CancellationToken).ToSvgText();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }

        var shared = MathMlDocument.ParseTex(Tex, MathMlDisplay.Block);
        var results = new string[8];

        // Act
        Parallel.For(0, results.Length, i => results[i] = shared.RenderSvg(options, CancellationToken.None).ToSvgText());

        // Assert
        Assert.Equal(expected, turkish);
        Assert.All(results, result => Assert.Equal(expected, result));
    }
}
