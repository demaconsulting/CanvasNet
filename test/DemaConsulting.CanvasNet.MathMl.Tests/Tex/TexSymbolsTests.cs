using DemaConsulting.CanvasNet.MathMl.Layout;
using DemaConsulting.CanvasNet.MathMl.Tex;

namespace DemaConsulting.CanvasNet.MathMl.Tests.Tex;

/// <summary>
///     Unit tests of <see cref="TexSymbols"/>: the integrity of the tables, the commands the package promises, and the
///     proof that every character the tables can draw has a glyph in the Noto Sans Math font.
/// </summary>
public class TexSymbolsTests
{
    /// <summary>The commands that the feature promises (symbols, fonts, accents, spaces, delimiters, environments).</summary>
    private static readonly string[] PromisedSymbols =
    [
        "cdot", "times", "pm", "leq", "geq", "neq", "approx", "infty", "partial", "nabla", "sum", "prod", "int", "oint",
        "sin", "cos", "tan", "log", "ln", "exp", "lim", "max", "min", "sup", "inf", "det", "arg", "to", "rightarrow",
        "leftarrow", "Rightarrow", "Leftarrow", "Leftrightarrow", "leftrightarrow", "mapsto", "in", "notin", "subset",
        "subseteq", "supset", "cup", "cap", "wedge", "vee", "forall", "exists", "neg", "emptyset", "ldots", "cdots",
        "vdots", "ddots", "langle", "rangle", "lfloor", "rfloor", "lceil", "rceil", "implies", "iff", "sim", "equiv",
        "propto", "perp", "parallel", "setminus", "oplus", "otimes", "hbar", "ell", "prime", "angle",
    ];

    /// <summary>
    ///     Validates that the lower- and upper-case Greek letters of TeX are all present, with the upper-case ones upright.
    /// </summary>
    [Fact]
    public void TexSymbols_TryGetSymbol_Greek_IsComplete()
    {
        // Arrange
        string[] lower =
        [
            "alpha", "beta", "gamma", "delta", "epsilon", "varepsilon", "zeta", "eta", "theta", "vartheta", "iota", "kappa",
            "lambda", "mu", "nu", "xi", "pi", "varpi", "rho", "varrho", "sigma", "varsigma", "tau", "upsilon", "phi",
            "varphi", "chi", "psi", "omega",
        ];
        string[] upper = ["Gamma", "Delta", "Theta", "Lambda", "Xi", "Pi", "Sigma", "Upsilon", "Phi", "Psi", "Omega"];

        // Act and Assert
        foreach (var name in lower)
        {
            Assert.True(TexSymbols.TryGetSymbol(name, out var symbol), name);
            Assert.Equal(TexSymbolKind.Letter, symbol.Kind);
            Assert.False(symbol.Upright);
        }

        foreach (var name in upper)
        {
            Assert.True(TexSymbols.TryGetSymbol(name, out var symbol), name);
            Assert.Equal(TexSymbolKind.Letter, symbol.Kind);
            Assert.True(symbol.Upright);
        }
    }

    /// <summary>
    ///     Validates that every command that the feature promises is in the tables.
    /// </summary>
    [Fact]
    public void TexSymbols_TryGetSymbol_PromisedCommands_ArePresent()
    {
        // Act and Assert
        foreach (var name in PromisedSymbols)
        {
            Assert.True(TexSymbols.TryGetSymbol(name, out _), name);
        }

        foreach (var name in new[] { "hat", "bar", "vec", "dot", "tilde", "overline", "underline", "check", "breve", "acute", "grave", "ddot" })
        {
            Assert.True(TexSymbols.TryGetAccent(name, out _), name);
        }

        foreach (var name in new[] { "overbrace", "underbrace" })
        {
            Assert.True(TexSymbols.TryGetBrace(name, out _), name);
        }

        foreach (var name in new[] { "mathrm", "mathbf", "mathit", "mathsf", "mathtt", "mathcal", "mathbb", "mathfrak" })
        {
            Assert.True(TexSymbols.TryGetFont(name, out _), name);
        }

        foreach (var name in new[] { "text", "textrm", "textbf", "mbox" })
        {
            Assert.True(TexSymbols.TryGetText(name, out _), name);
        }

        foreach (var name in new[] { "matrix", "pmatrix", "bmatrix", "vmatrix", "Bmatrix", "Vmatrix", "cases", "aligned", "align*", "array" })
        {
            Assert.True(TexSymbols.TryGetEnvironment(name, out _), name);
        }

        foreach (var name in new[] { ",", ";", ":", "quad", "qquad", " " })
        {
            Assert.True(TexSymbols.TryGetSpace(name, out _), name);
        }
    }

    /// <summary>
    ///     Validates the classes: the big operators take limits, the integrals do not, and the functions are named.
    /// </summary>
    [Theory]
    [InlineData("sum", "LargeOperator")]
    [InlineData("prod", "LargeOperator")]
    [InlineData("bigcup", "LargeOperator")]
    [InlineData("int", "Integral")]
    [InlineData("oint", "Integral")]
    [InlineData("sin", "Function")]
    [InlineData("lim", "LimitFunction")]
    [InlineData("max", "LimitFunction")]
    [InlineData("cdot", "Binary")]
    [InlineData("leq", "Relation")]
    [InlineData("to", "Relation")]
    [InlineData("langle", "Opening")]
    [InlineData("rangle", "Closing")]
    [InlineData("infty", "Ordinary")]
    [InlineData("ldots", "Operator")]
    public void TexSymbols_TryGetSymbol_Classes_AreAsTexSetsThem(string name, string kind)
    {
        // Act
        var found = TexSymbols.TryGetSymbol(name, out var symbol);

        // Assert
        Assert.True(found);
        Assert.Equal(Enum.Parse<TexSymbolKind>(kind), symbol.Kind);
    }

    /// <summary>
    ///     Validates the text of the functions: <c>\liminf</c> is "lim inf" and the others are their names.
    /// </summary>
    [Fact]
    public void TexSymbols_TryGetSymbol_Functions_AreTheirNames()
    {
        // Act and Assert
        foreach (var name in TexSymbols.FunctionNames)
        {
            Assert.True(TexSymbols.TryGetSymbol(name, out var symbol));
            var expected = name switch { "liminf" => "lim inf", "limsup" => "lim sup", "injlim" => "inj lim", "projlim" => "proj lim", _ => name };
            Assert.Equal(expected, symbol.Text);
        }
    }

    /// <summary>
    ///     Validates that no table has an empty or malformed name or text, and that no name is both a symbol and an accent,
    ///     a font command, or a text command (so the parser's order of lookup cannot hide an entry).
    /// </summary>
    [Fact]
    public void TexSymbols_Tables_AreWellFormedAndDisjoint()
    {
        // Act
        var symbols = TexSymbols.SymbolNames.ToList();

        // Assert
        Assert.All(symbols, name => Assert.Matches("^[A-Za-z]+$", name));
        Assert.All(symbols, name =>
        {
            TexSymbols.TryGetSymbol(name, out var symbol);
            Assert.False(string.IsNullOrEmpty(symbol.Text));
        });
        Assert.Empty(symbols.Intersect(TexSymbols.AccentNames));
        Assert.Empty(symbols.Intersect(TexSymbols.FontNames));
        Assert.Empty(symbols.Intersect(TexSymbols.TextNames));
        Assert.Empty(symbols.Intersect(TexSymbols.EnvironmentNames));
        Assert.Empty(TexSymbols.AccentNames.Intersect(TexSymbols.FontNames));
    }

    /// <summary>
    ///     Validates that every character that the tables can draw has a glyph in the Noto Sans Math font itself (not in a
    ///     fallback font), so an equation never shows a missing-glyph box.
    /// </summary>
    [Fact]
    public void TexSymbols_CodePoints_AllHaveAGlyphInTheMathFont()
    {
        // Arrange
        var font = MathFont.Default;

        // Act
        var missing = TexSymbols.CodePoints
            .Where(codePoint =>
            {
                var (resolved, glyph) = font.Resolve(codePoint);
                return glyph == 0 || !ReferenceEquals(resolved, font.Primary);
            })
            .Select(codePoint => $"U+{codePoint:X4}")
            .ToList();

        // Assert
        Assert.True(missing.Count == 0, string.Join(' ', missing));
    }

    /// <summary>
    ///     Validates that an equation of every symbol, accent, brace, function and delimiter of the tables draws without a
    ///     missing-glyph report once the layout has transformed the characters (the italic letters, the variants).
    /// </summary>
    [Fact]
    public void TexSymbols_AllCommands_DrawWithoutMissingGlyphs()
    {
        // Arrange
        List<string> commands =
        [
            .. TexSymbols.SymbolNames.Select(name => "\\" + name),
            .. TexSymbols.AccentNames.Select(name => "\\" + name + "{x}"),
            .. new[] { "overbrace", "underbrace" }.Select(name => "\\" + name + "{x}"),
            .. TexSymbols.FontNames.Select(name => "\\" + name + "{aA1\\alpha}"),
        ];
        var (options, warnings, _) = MathMlTestHelpers.Collecting();

        // Act
        foreach (var chunk in commands.Chunk(25))
        {
            _ = MathMlDocument.ParseTex(string.Join(' ', chunk), MathMlDisplay.Block).Measure(options, TestContext.Current.CancellationToken);
        }
        // Assert
        Assert.DoesNotContain(warnings, warning => warning.Code == MathMlDiagnosticCodes.TextMissingGlyph);
    }

    /// <summary>
    ///     Validates the size commands, with and without a side.
    /// </summary>
    [Theory]
    [InlineData("big", "1.2em", "")]
    [InlineData("Big", "1.8em", "")]
    [InlineData("bigg", "2.4em", "")]
    [InlineData("Bigg", "3em", "")]
    [InlineData("bigl", "1.2em", "l")]
    [InlineData("Bigr", "1.8em", "r")]
    [InlineData("biggm", "2.4em", "m")]
    public void TexSymbols_TryGetSize_Sizes_AreRecognized(string name, string size, string side)
    {
        // Act
        var found = TexSymbols.TryGetSize(name, out var actualSize, out var actualSide);

        // Assert
        Assert.True(found);
        Assert.Equal((size, side), (actualSize, actualSide));
        Assert.False(TexSymbols.TryGetSize("bigotimes", out _, out _));
        Assert.False(TexSymbols.TryGetSize("l", out _, out _));
    }

    /// <summary>
    ///     Validates the delimiters: characters, commands, the null delimiter and non-delimiters.
    /// </summary>
    [Fact]
    public void TexSymbols_TryGetDelimiter_RecognizesDelimitersOnly()
    {
        // Act and Assert
        Assert.True(TexSymbols.TryGetDelimiter(new TexToken(TexTokenKind.Character, "(", 0, 1, 1), out var paren));
        Assert.Equal("(", paren);
        Assert.True(TexSymbols.TryGetDelimiter(new TexToken(TexTokenKind.Command, "langle", 0, 1, 1), out var angle));
        Assert.Equal("\u27E8", angle);
        Assert.True(TexSymbols.TryGetDelimiter(new TexToken(TexTokenKind.Command, "|", 0, 1, 1), out var norm));
        Assert.Equal("\u2016", norm);
        Assert.True(TexSymbols.TryGetDelimiter(new TexToken(TexTokenKind.Character, ".", 0, 1, 1), out var none));
        Assert.Equal(string.Empty, none);
        Assert.False(TexSymbols.TryGetDelimiter(new TexToken(TexTokenKind.Letter, "x", 0, 1, 1), out _));
        Assert.False(TexSymbols.TryGetDelimiter(new TexToken(TexTokenKind.Command, "alpha", 0, 1, 1), out _));
        Assert.False(TexSymbols.TryGetDelimiter(new TexToken(TexTokenKind.End, string.Empty, 0, 1, 1), out _));
    }

    /// <summary>
    ///     Validates the accents: a hat is narrow, a wide hat and an overline stretch, an underline goes under.
    /// </summary>
    [Fact]
    public void TexSymbols_TryGetAccent_WideAndUnderFlags_AreSet()
    {
        // Act and Assert
        Assert.True(TexSymbols.TryGetAccent("hat", out var hat));
        Assert.False(hat.Wide);
        Assert.False(hat.Under);
        Assert.True(TexSymbols.TryGetAccent("widehat", out var wide));
        Assert.True(wide.Wide);
        Assert.True(TexSymbols.TryGetAccent("underline", out var under));
        Assert.True(under.Under);
        Assert.True(TexSymbols.TryGetBrace("underbrace", out var brace));
        Assert.True(brace.Under);
        Assert.Equal("\u23DF", brace.Mark);
    }

    /// <summary>
    ///     Validates the environments: the fences of the matrices, the left brace of cases, and an unknown name.
    /// </summary>
    [Fact]
    public void TexSymbols_TryGetEnvironment_FencesAndKinds_AreSet()
    {
        // Act and Assert
        Assert.True(TexSymbols.TryGetEnvironment("pmatrix", out var p));
        Assert.Equal(("(", ")"), (p.Open, p.Close));
        Assert.True(TexSymbols.TryGetEnvironment("Vmatrix", out var v));
        Assert.Equal(("\u2016", "\u2016"), (v.Open, v.Close));
        Assert.True(TexSymbols.TryGetEnvironment("cases", out var cases));
        Assert.Equal("{", cases.Open);
        Assert.Null(cases.Close);
        Assert.Equal(TexEnvironmentKind.Aligned, TexSymbols.TryGetEnvironment("align*", out var align) ? align.Kind : default);
        Assert.False(TexSymbols.TryGetEnvironment("tikzpicture", out _));
    }

    /// <summary>
    ///     Validates the tight characters and the negation table.
    /// </summary>
    [Fact]
    public void TexSymbols_TightCharactersAndNegations_AreRecognized()
    {
        // Act and Assert
        Assert.True(TexSymbols.IsTightCharacter('.'));
        Assert.True(TexSymbols.IsTightCharacter('|'));
        Assert.False(TexSymbols.IsTightCharacter('+'));
        Assert.True(TexSymbols.TryGetNegation("=", out var notEqual));
        Assert.Equal("\u2260", notEqual);
        Assert.True(TexSymbols.TryGetNegation("in", out var notIn));
        Assert.Equal("\u2209", notIn);
        Assert.False(TexSymbols.TryGetNegation("alpha", out _));
    }
}
