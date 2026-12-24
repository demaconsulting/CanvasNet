using DemaConsulting.CanvasNet.MathMl.Syntax;
using DemaConsulting.CanvasNet.MathMl.Tex;

namespace DemaConsulting.CanvasNet.MathMl.Tests.Tex;

/// <summary>
///     Unit tests of <see cref="TexParser"/>: the shape of the equation tree each construct of TeX is read into, the
///     diagnostics, the reports and the limits, asserted on the tree itself (the golden corpus compares the drawings).
/// </summary>
public class TexParserTests
{
    /// <summary>
    ///     Reads a text and writes the children of the <c>math</c> element as a compact tree: <c>name:text</c> for a token,
    ///     <c>name(child child)</c> for an element, with <c>{key=value}</c> attributes when asked for.
    /// </summary>
    /// <param name="tex">The TeX text.</param>
    /// <param name="attributes">Whether to write the attributes.</param>
    /// <returns>The tree.</returns>
    private static string Shape(string tex, bool attributes = false)
    {
        var result = TexParser.Parse(tex, MathMlDisplay.Inline, null, MathMlLimits.Default);
        return string.Join(' ', result.Root.ElementChildren.Select(child => Dump(child, attributes)));
    }

    /// <summary>
    ///     Writes one node.
    /// </summary>
    /// <param name="node">The element.</param>
    /// <param name="attributes">Whether to write the attributes.</param>
    /// <returns>The text.</returns>
    private static string Dump(MathElement node, bool attributes)
    {
        var name = node.Name;
        if (attributes && node.Attributes.Count > 0)
        {
            name += "{" + string.Join(',', node.Attributes.OrderBy(a => a.Key, StringComparer.Ordinal).Select(a => $"{a.Key}={a.Value.Value}")) + "}";
        }

        if (MathElement.IsTextTokenName(name.Split('{')[0]) || node.Name == "mspace")
        {
            return node.TextContent.Length > 0 ? $"{name}:{node.TextContent}" : name;
        }

        var children = node.ElementChildren.Select(child => Dump(child, attributes)).ToList();
        return children.Count == 0 ? name : $"{name}({string.Join(' ', children)})";
    }

    /// <summary>
    ///     Validates the shapes of scripts, fractions, radicals and limits.
    /// </summary>
    [Theory]
    [InlineData("x", "mi:x")]
    [InlineData("x^2", "msup(mi:x mn:2)")]
    [InlineData("x_i", "msub(mi:x mi:i)")]
    [InlineData("x_i^2", "msubsup(mi:x mi:i mn:2)")]
    [InlineData("x^2_i", "msubsup(mi:x mi:i mn:2)")]
    [InlineData("x^{y^z}", "msup(mi:x msup(mi:y mi:z))")]
    [InlineData("x^{ab}", "msup(mi:x mrow(mi:a mi:b))")]
    [InlineData("x^\\alpha", "msup(mi:x mi:\u03B1)")]
    [InlineData("x^23", "msup(mi:x mn:2) mn:3")]
    [InlineData("^2", "msup(mrow mn:2)")]
    [InlineData("{}_1x", "msub(mrow mn:1) mi:x")]
    [InlineData("\\frac{a}{b}", "mfrac(mi:a mi:b)")]
    [InlineData("\\frac12", "mfrac(mn:1 mn:2)")]
    [InlineData("\\frac a b", "mfrac(mi:a mi:b)")]
    [InlineData("\\frac{1}{\\frac{2}{3}}", "mfrac(mn:1 mfrac(mn:2 mn:3))")]
    [InlineData("\\dfrac{a}{b}", "mstyle(mfrac(mi:a mi:b))")]
    [InlineData("\\tfrac{a}{b}", "mstyle(mfrac(mi:a mi:b))")]
    [InlineData("a \\over b", "mfrac(mi:a mi:b)")]
    [InlineData("a+b \\over c", "mfrac(mrow(mi:a mo:+ mi:b) mi:c)")]
    [InlineData("\\sqrt{x}", "msqrt(mi:x)")]
    [InlineData("\\sqrt[3]{x}", "mroot(mi:x mn:3)")]
    [InlineData("\\sqrt x", "msqrt(mi:x)")]
    [InlineData("\\sum_{i=1}^n", "munderover(mo:\u2211 mrow(mi:i mo:= mn:1) mi:n)")]
    [InlineData("\\sum^n", "mover(mo:\u2211 mi:n)")]
    [InlineData("\\sum_i", "munder(mo:\u2211 mi:i)")]
    [InlineData("\\sum\\nolimits_i", "msub(mo:\u2211 mi:i)")]
    [InlineData("\\int_a^b", "msubsup(mo:\u222B mi:a mi:b)")]
    [InlineData("\\int\\limits_a^b", "munderover(mo:\u222B mi:a mi:b)")]
    [InlineData("\\lim_{x\\to 0}", "munder(mo:lim mrow(mi:x mo:\u2192 mn:0)) mo:\u2061")]
    [InlineData("\\overbrace{x}^{n}", "mover(mover(mi:x mo:\u23DE) mi:n)")]
    [InlineData("\\underbrace{x}_{n}", "munder(munder(mi:x mo:\u23DF) mi:n)")]
    [InlineData("f'", "msup(mi:f mo:\u2032)")]
    [InlineData("f''", "msup(mi:f mo:\u2033)")]
    [InlineData("f'''", "msup(mi:f mo:\u2034)")]
    [InlineData("f''''", "msup(mi:f mo:\u2057)")]
    [InlineData("f'''''", "msup(mi:f mo:\u2032\u2032\u2032\u2032\u2032)")]
    [InlineData("f'_1", "msubsup(mi:f mn:1 mo:\u2032)")]
    [InlineData("f'^2", "msup(mi:f mrow(mo:\u2032 mn:2))")]
    [InlineData("'", "msup(mrow mo:\u2032)")]
    [InlineData("12.5", "mn:12.5")]
    [InlineData("a+b", "mi:a mo:+ mi:b")]
    [InlineData("a-b", "mi:a mo:\u2212 mi:b")]
    [InlineData("a*b", "mi:a mo:\u2217 mi:b")]
    [InlineData("\\alpha\\Gamma", "mi:\u03B1 mi:\u0393")]
    [InlineData("a\\leq b", "mi:a mo:\u2264 mi:b")]
    [InlineData("a\\to b", "mi:a mo:\u2192 mi:b")]
    [InlineData("\\infty", "mi:\u221E")]
    [InlineData("\\sin x", "mi:sin mo:\u2061 mi:x")]
    [InlineData("\\sin^2 x", "msup(mi:sin mn:2) mo:\u2061 mi:x")]
    [InlineData("\\operatorname{sgn} x", "mi:sgn mo:\u2061 mi:x")]
    [InlineData("\\operatorname*{argmax}_x", "munder(mo:argmax mi:x) mo:\u2061")]
    [InlineData("\\ldots", "mo:\u2026")]
    [InlineData("(a)", "mo:( mi:a mo:)")]
    [InlineData("\\{a\\}", "mo:{ mi:a mo:}")]
    [InlineData("a\\%b", "mi:a mi:% mi:b")]
    [InlineData("a,b", "mi:a mo:, mi:b")]
    [InlineData("\\not=", "mo:\u2260")]
    [InlineData("a~b", "mi:a mspace mi:b")]
    [InlineData("\\bmod", "mo:mod")]
    [InlineData("\u03B1\u2264\u00E9", "mi:\u03B1 mo:\u2264 mi:\u00E9")]
    [InlineData("\\left(x\\right)", "mrow(mo:( mi:x mo:))")]
    [InlineData("\\left. x \\right|", "mrow(mi:x mo:|)")]
    [InlineData("\\left( a \\middle| b \\right)", "mrow(mo:( mi:a mo:| mi:b mo:))")]
    [InlineData("\\left\\langle x\\right\\rangle", "mrow(mo:\u27E8 mi:x mo:\u27E9)")]
    [InlineData("\\left\\{ x\\right.", "mrow(mo:{ mi:x)")]
    [InlineData("\\left[\\frac12\\right]^2", "msup(mrow(mo:[ mfrac(mn:1 mn:2) mo:]) mn:2)")]
    [InlineData("\\bigl( x \\bigr)", "mo:( mi:x mo:)")]
    [InlineData("\\Bigg| x", "mo:| mi:x")]
    [InlineData("\\hat{x}", "mover(mi:x mo:\u0302)")]
    [InlineData("\\hat x", "mover(mi:x mo:\u0302)")]
    [InlineData("\\bar{x}", "mover(mi:x mo:\u0304)")]
    [InlineData("\\vec{v}", "mover(mi:v mo:\u20D7)")]
    [InlineData("\\overline{ab}", "mover(mrow(mi:a mi:b) mo:\u0305)")]
    [InlineData("\\underline{ab}", "munder(mrow(mi:a mi:b) mo:\u0332)")]
    [InlineData("\\hat{x}^2", "msup(mover(mi:x mo:\u0302) mn:2)")]
    [InlineData("\\overset{a}{b}", "mover(mi:b mi:a)")]
    [InlineData("\\underset{a}{b}", "munder(mi:b mi:a)")]
    [InlineData("\\xrightarrow{f}", "mover(mo:\u2192 mi:f)")]
    [InlineData("\\xleftarrow[g]{f}", "munderover(mo:\u2190 mi:g mi:f)")]
    [InlineData("\\phantom{x}", "mphantom(mi:x)")]
    [InlineData("\\hphantom{x}", "mpadded(mphantom(mi:x))")]
    [InlineData("\\begin{matrix}a&b\\\\c&d\\end{matrix}", "mtable(mtr(mtd(mi:a) mtd(mi:b)) mtr(mtd(mi:c) mtd(mi:d)))")]
    [InlineData("\\begin{pmatrix}a\\end{pmatrix}", "mrow(mo:( mtable(mtr(mtd(mi:a))) mo:))")]
    [InlineData("\\begin{bmatrix}a\\end{bmatrix}", "mrow(mo:[ mtable(mtr(mtd(mi:a))) mo:])")]
    [InlineData("\\begin{Bmatrix}a\\end{Bmatrix}", "mrow(mo:{ mtable(mtr(mtd(mi:a))) mo:})")]
    [InlineData("\\begin{vmatrix}a\\end{vmatrix}", "mrow(mo:| mtable(mtr(mtd(mi:a))) mo:|)")]
    [InlineData("\\begin{Vmatrix}a\\end{Vmatrix}", "mrow(mo:\u2016 mtable(mtr(mtd(mi:a))) mo:\u2016)")]
    [InlineData("\\begin{cases}a&b\\end{cases}", "mrow(mo:{ mtable(mtr(mtd(mi:a) mtd(mi:b))))")]
    [InlineData("\\begin{aligned}a&=b\\\\c&=d\\end{aligned}", "mtable(mtr(mtd(mi:a) mtd(mrow(mo:= mi:b))) mtr(mtd(mi:c) mtd(mrow(mo:= mi:d))))")]
    [InlineData("\\begin{matrix}a&b\\\\\\end{matrix}", "mtable(mtr(mtd(mi:a) mtd(mi:b)))")]
    [InlineData("\\begin{matrix}a&\\\\&b\\end{matrix}", "mtable(mtr(mtd(mi:a) mtd) mtr(mtd mtd(mi:b)))")]
    [InlineData("\\begin{matrix}\\end{matrix}", "mtable(mtr(mtd))")]
    [InlineData("\\begin{matrix}a\\\\[2pt]b\\end{matrix}", "mtable(mtr(mtd(mi:a)) mtr(mtd(mi:b)))")]
    [InlineData("\\begin{matrix}\\begin{matrix}a\\end{matrix}\\end{matrix}", "mtable(mtr(mtd(mtable(mtr(mtd(mi:a))))))")]
    [InlineData("\\sum_{\\substack{a\\\\b}}", "munder(mo:\u2211 mtable(mtr(mtd(mi:a)) mtr(mtd(mi:b))))")]
    [InlineData("a\\displaystyle b c", "mi:a mstyle(mrow(mi:b mi:c))")]
    [InlineData("\\scriptstyle x", "mstyle(mi:x)")]
    [InlineData("{\\textstyle x}y", "mstyle(mi:x) mi:y")]
    [InlineData("n \\choose k", "mrow(mo:( mfrac(mi:n mi:k) mo:))")]
    [InlineData("n \\atop k", "mfrac(mi:n mi:k)")]
    [InlineData("x\\label{a}", "mi:x")]
    [InlineData("x\\nonumber", "mi:x")]
    [InlineData("x\\notag y", "mi:x mi:y")]
    [InlineData("x\\/y", "mi:x mi:y")]
    [InlineData("a\\,b", "mi:a mspace mi:b")]
    [InlineData("a\\quad b", "mi:a mspace mi:b")]
    [InlineData("x % comment\n y", "mi:x mi:y")]
    [InlineData("", "")]
    [InlineData("   \n ", "")]
    public void TexParser_Parse_Constructs_HaveTheShape(string tex, string expected)
    {
        // Act
        var shape = Shape(tex);

        // Assert
        Assert.Equal(expected, shape);
    }

    /// <summary>
    ///     Validates that a font command sets the variant of letters, digits and symbols inside it and no further.
    /// </summary>
    [Theory]
    [InlineData("\\mathbf{ab}c", "mrow(mi{mathvariant=bold}:a mi{mathvariant=bold}:b) mi:c")]
    [InlineData("\\mathrm{d}x", "mi{mathvariant=normal}:d mi:x")]
    [InlineData("\\mathbb{R}", "mi{mathvariant=double-struck}:R")]
    [InlineData("\\mathcal{L}", "mi{mathvariant=script}:L")]
    [InlineData("\\mathbf{1+x}", "mrow(mn{mathvariant=bold}:1 mo:+ mi{mathvariant=bold}:x)")]
    [InlineData("\\mathbf{\\mathrm{a}b}", "mrow(mi{mathvariant=normal}:a mi{mathvariant=bold}:b)")]
    [InlineData("\\boldsymbol{x}", "mi{mathvariant=bold-italic}:x")]
    [InlineData("{\\bf x y}z", "mrow(mi{mathvariant=bold}:x mi{mathvariant=bold}:y) mi:z")]
    [InlineData("\\Gamma", "mi{mathvariant=normal}:\u0393")]
    [InlineData("\\mathit{\\Gamma}", "mi{mathvariant=italic}:\u0393")]
    [InlineData("\\text{abc}", "mtext:abc")]
    [InlineData("\\text{a \\% b}", "mtext:a % b")]
    [InlineData("\\text{ a  b }", "mrow(mspace{width=0.3333em} mtext:a b mspace{width=0.3333em})")]
    [InlineData("\\text{if $x>0$ then}", "mrow(mtext:if mspace{width=0.3333em} mrow(mi:x mo:> mn:0) mspace{width=0.3333em} mtext:then)")]
    [InlineData("\\textbf{x}", "mtext{mathvariant=bold}:x")]
    [InlineData("\\mbox{x}", "mtext:x")]
    [InlineData("\\text{a{b}c}", "mtext:abc")]
    [InlineData("\\text{\\textbackslash}", "mtext:\\")]
    public void TexParser_Parse_FontsAndText_HaveTheAttributedShape(string tex, string expected)
    {
        // Act
        var shape = Shape(tex, attributes: true);

        // Assert
        Assert.Equal(expected, shape);
    }

    /// <summary>
    ///     Validates the attributes of the tables: the alignment of cases and aligned equations, the column rules and the
    ///     row lines of arrays.
    /// </summary>
    [Theory]
    [InlineData("\\begin{cases}a&b\\end{cases}", "columnalign=left left")]
    [InlineData("\\begin{aligned}a&b&c&d\\end{aligned}", "columnalign=right left right left")]
    [InlineData("\\begin{aligned}a&b&c&d\\end{aligned}", "columnspacing=0em 2em 0em")]
    [InlineData("\\begin{array}{l|cr}a&b&c\\end{array}", "columnalign=left center right")]
    [InlineData("\\begin{array}{l|cr}a&b&c\\end{array}", "columnlines=solid none")]
    [InlineData("\\begin{array}{|c|}a\\end{array}", "frame=solid")]
    [InlineData("\\begin{array}{c}a\\\\\\hline b\\end{array}", "rowlines=solid")]
    [InlineData("\\begin{array}{c}\\hline a\\\\ b\\\\ \\hline\\end{array}", "frame=solid")]
    [InlineData("\\begin{gathered}a\\end{gathered}", "displaystyle=true")]
    public void TexParser_Parse_TableAttributes_AreSet(string tex, string expected)
    {
        // Act
        var table = FindElement(TexParser.Parse(tex, MathMlDisplay.Block, null, MathMlLimits.Default).Root, "mtable");
        Assert.NotNull(table);

        // Assert
        Assert.Contains(table.Attributes, a => $"{a.Key}={a.Value.Value}" == expected);
    }

    /// <summary>
    ///     Finds the first element of a name in a tree.
    /// </summary>
    /// <param name="root">The root.</param>
    /// <param name="name">The name.</param>
    /// <returns>The element, or null.</returns>
    private static MathElement? FindElement(MathElement root, string name) =>
        root.Name == name ? root : root.ElementChildren.Select(child => FindElement(child, name)).FirstOrDefault(found => found is not null);

    /// <summary>
    ///     Validates the root: the display attribute, the annotation holding the TeX text, the element count and the
    ///     locations (line and column in the TeX text, with the source name).
    /// </summary>
    [Fact]
    public void TexParser_Parse_Root_HasDisplayAnnotationCountAndLocations()
    {
        // Arrange
        const string Tex = "x\n + \\frac{1}{2}";

        // Act
        var block = TexParser.Parse(Tex, MathMlDisplay.Block, "eq.tex", MathMlLimits.Default);
        var inline = TexParser.Parse(Tex, MathMlDisplay.Inline, "eq.tex", MathMlLimits.Default);

        // Assert
        Assert.Equal("math", block.Root.Name);
        Assert.Equal("block", block.Root.GetAttribute("display"));
        Assert.Equal("inline", inline.Root.GetAttribute("display"));
        Assert.Equal(("application/x-tex", Tex), (block.Annotations[0].Encoding, block.Annotations[0].Text));
        Assert.Equal(6, block.ElementCount);
        var fraction = block.Root.ElementChildren.Last();
        Assert.Equal(new MathMlLocation("eq.tex", 2, 4), fraction.Location);
        Assert.Equal(new MathMlLocation("eq.tex", 1, 1), block.Root.Location);
    }

    /// <summary>
    ///     Validates that an unknown command is drawn as an <c>merror</c> that shows it, with one pending unsupported
    ///     report at the command, and that parsing goes on.
    /// </summary>
    [Fact]
    public void TexParser_Parse_UnknownCommand_IsAnErrorMarkerAndAPendingReport()
    {
        // Act
        var result = TexParser.Parse("x +\n \\foo y", MathMlDisplay.Inline, "a.tex", MathMlLimits.Default);

        // Assert
        Assert.Equal("mi:x mo:+ merror(mtext:\\foo) mi:y", string.Join(' ', result.Root.ElementChildren.Select(child => Dump(child, false))));
        var report = Assert.Single(result.Reports);
        Assert.False(report.IsWarning);
        Assert.Equal(MathMlDiagnosticCodes.TexCommandUnsupported, report.Code);
        Assert.Equal(new MathMlLocation("a.tex", 2, 2), report.Location);
        Assert.Contains("\\foo", report.Message, StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty(report.Hint));
    }

    /// <summary>
    ///     Validates the reports of the unsupported spaces, environments, negations and text commands.
    /// </summary>
    [Theory]
    [InlineData("a\\!b", 1)]
    [InlineData("\\begin{tikzpicture} a & b \\end{tikzpicture}", 1)]
    [InlineData("\\not\\alpha", 1)]
    [InlineData("\\text{a \\foo b}", 1)]
    [InlineData("\\hline", 1)]
    [InlineData("\\foo\\baz\\foo", 3)]
    [InlineData("\\begin{array}{|c}a\\end{array}", 1)]
    [InlineData("x\\label{a}\\nonumber\\notag", 0)]
    public void TexParser_Parse_UnsupportedConstructs_AreReported(string tex, int count)
    {
        // Act
        var result = TexParser.Parse(tex, MathMlDisplay.Inline, null, MathMlLimits.Default);

        // Assert
        Assert.Equal(count, result.Reports.Count);
        Assert.All(result.Reports, report => Assert.Equal(MathMlDiagnosticCodes.TexCommandUnsupported, report.Code));
    }

    /// <summary>
    ///     Validates that an unknown environment is skipped to its own end, also when the same name is nested.
    /// </summary>
    [Fact]
    public void TexParser_Parse_UnknownEnvironment_IsSkippedToItsEnd()
    {
        // Act
        var shape = Shape("a \\begin{foo} x \\begin{foo} y \\end{foo} z \\end{foo} b");

        // Assert
        Assert.Equal("mi:a merror(mtext:\\begin{foo}) mi:b", shape);
    }

    /// <summary>
    ///     Validates the located diagnostics of malformed text: the code, the line and the column, and a hint.
    /// </summary>
    [Theory]
    [InlineData("{x", 1, 1, "missing }")]
    [InlineData("x}", 1, 2, "unmatched }")]
    [InlineData("\\frac{a}", 1, 1, "missing argument")]
    [InlineData("\\frac{a}{b", 1, 9, "missing }")]
    [InlineData("x +\n  \\frac{a}", 2, 3, "missing argument")]
    [InlineData("\\left( x", 1, 1, "\\left without a matching \\right")]
    [InlineData("x \\right)", 1, 3, "\\right without a matching \\left")]
    [InlineData("\\middle| x", 1, 1, "\\middle outside")]
    [InlineData("\\left", 1, 1, "missing delimiter")]
    [InlineData("\\left\\foo x \\right)", 1, 6, "is not a delimiter")]
    [InlineData("\\begin{matrix} a", 1, 1, "missing \\end{matrix}")]
    [InlineData("\\begin{matrix} a \\end{pmatrix}", 1, 18, "does not match")]
    [InlineData("\\end{matrix}", 1, 1, "\\end without a matching \\begin")]
    [InlineData("\\begin matrix", 1, 1, "missing environment name")]
    [InlineData("x^1^2", 1, 4, "double superscript")]
    [InlineData("x_1_2", 1, 4, "double subscript")]
    [InlineData("x^2'", 1, 4, "double superscript")]
    [InlineData("x^", 1, 2, "missing argument")]
    [InlineData("a & b", 1, 3, "a & outside a table")]
    [InlineData("a \\\\ b", 1, 3, "a \\\\ outside a table")]
    [InlineData("$x$", 1, 1, "a $ inside the equation")]
    [InlineData("a # b", 1, 3, "a # inside the equation")]
    [InlineData("\\text{abc", 1, 6, "never closed")]
    [InlineData("\\text{a $b}", 1, 9, "missing $")]
    [InlineData("\\text x", 1, 1, "missing argument")]
    [InlineData("\\sqrt[3 x", 1, 6, "never closed")]
    [InlineData("x \\limits", 1, 3, "must follow a large operator")]
    [InlineData("a \\over b \\over c", 1, 11, "ambiguous")]
    [InlineData("\\begin{array}{x} a \\end{array}", 1, 15, "column type")]
    [InlineData("\\begin{array} a \\end{array}", 1, 1, "missing column specification")]
    [InlineData("\\operatorname x", 1, 1, "missing argument")]
    [InlineData("\\bigl. x", 1, 1, "needs a delimiter")]
    [InlineData("x \\", 1, 3, "backslash at the end")]
    [InlineData("\\displaystyle^", 1, 14, "missing argument")]
    [InlineData("\\frac\\over{a}", 1, 6, "misplaced \\over")]
    public void TexParser_Parse_MalformedText_ThrowsLocatedSyntaxException(string tex, int line, int column, string fragment)
    {
        // Act
        var error = Assert.Throws<MathMlSyntaxException>(() => TexParser.Parse(tex, MathMlDisplay.Inline, "m.tex", MathMlLimits.Default));

        // Assert
        Assert.Equal(MathMlDiagnosticCodes.TexSyntaxError, error.Code);
        Assert.Equal(new MathMlLocation("m.tex", line, column), error.Location);
        Assert.Contains(fragment, error.Message, StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty(error.Hint));
        Assert.StartsWith($"m.tex:{line}:{column}: mathml-tex-syntax-error: ", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that characters that cannot be part of an equation (a control character, an unpaired surrogate) are a
    ///     located syntax error. The texts are built in code because a test data attribute cannot carry an unpaired surrogate.
    /// </summary>
    /// <param name="character">The character after the letter x.</param>
    [Theory]
    [InlineData('\u0001')]
    [InlineData('\u001F')]
    [InlineData('\uFFFE')]
    [InlineData('\uD800')]
    [InlineData('\uDFFF')]
    public void TexParser_Parse_InvalidCharacters_ThrowLocatedSyntaxException(char character)
    {
        // Act
        var error = Assert.Throws<MathMlSyntaxException>(() => TexParser.Parse("x" + character, MathMlDisplay.Inline, "m.tex", MathMlLimits.Default));

        // Assert
        Assert.Equal(MathMlDiagnosticCodes.TexSyntaxError, error.Code);
        Assert.Equal(new MathMlLocation("m.tex", 1, 2), error.Location);
        Assert.Contains("cannot be part of an equation", error.Message, StringComparison.Ordinal);
    }
    /// <summary>
    ///     Validates that a limit is a located <see cref="MathMlDiagnosticCodes.LimitExceeded"/> error that names the
    ///     property, for the nesting of groups, of arguments and of delimiters, the elements, a token and the table cells.
    /// </summary>
    [Theory]
    [InlineData("{{{{x}}}}", "MaxNestingDepth", 3, 1000, 100, 100)]
    [InlineData("\\frac\\frac\\frac\\frac\\frac\\frac{a}{b}{c}{d}{e}{f}{g}", "MaxNestingDepth", 4, 1000, 100, 100)]
    [InlineData("x^{x^{x^{x^{x}}}}", "MaxNestingDepth", 4, 1000, 100, 100)]
    [InlineData("\\left(\\left(\\left(\\left(x\\right)\\right)\\right)\\right)", "MaxNestingDepth", 3, 1000, 100, 100)]
    [InlineData("\\text{{{{x}}}}", "MaxNestingDepth", 3, 1000, 100, 100)]
    [InlineData("\\textbf{{{{x}}}}", "MaxNestingDepth", 3, 1000, 100, 100)]
    [InlineData("\\label{{{{x}}}}", "MaxNestingDepth", 3, 1000, 100, 100)]
    [InlineData("\\operatorname{{{{x}}}}", "MaxNestingDepth", 3, 1000, 100, 100)]
    [InlineData("\\operatorname*{a{{{b}}}}", "MaxNestingDepth", 3, 1000, 100, 100)]
    [InlineData("\\begin{a{{{{b}}}}}x\\end{a}", "MaxNestingDepth", 3, 1000, 100, 100)]
    [InlineData("\\begin{array}{c{{{{d}}}}}x\\end{array}", "MaxNestingDepth", 3, 1000, 100, 100)]
    [InlineData("\\sqrt[{{{{x}}}}]{y}", "MaxNestingDepth", 3, 1000, 100, 100)]
    [InlineData("{\\text{{{x}}}}", "MaxNestingDepth", 3, 1000, 100, 100)]
    [InlineData("a+b+c+d+e+f", "MaxElements", 100, 10, 100, 100)]
    [InlineData("\\text{abcdefgh}", "MaxTokenLength", 100, 1000, 5, 100)]
    [InlineData("x''''''", "MaxTokenLength", 100, 1000, 5, 100)]
    [InlineData("\\begin{matrix}a&b&c\\\\d&e&f\\end{matrix}", "MaxTableCells", 100, 1000, 100, 5)]
    public void TexParser_Parse_Limits_AreLocatedLimitErrors(string tex, string property, int depth, int elements, int tokenLength, int cells)
    {
        // Arrange
        var limits = new MathMlLimits { MaxNestingDepth = depth, MaxElements = elements, MaxTokenLength = tokenLength, MaxTableCells = cells };

        // Act
        var error = Assert.Throws<MathMlSyntaxException>(() => TexParser.Parse(tex, MathMlDisplay.Inline, "m.tex", limits));

        // Assert
        Assert.Equal(MathMlDiagnosticCodes.LimitExceeded, error.Code);
        Assert.Contains(property, error.Message, StringComparison.Ordinal);
        Assert.True(error.Location.IsKnown);
        Assert.Equal("m.tex", error.Location.SourceName);
    }

    /// <summary>
    ///     Validates that hostile nesting up to the highest allowed limit fails with the limit error.
    /// </summary>
    [Fact]
    public void TexParser_Parse_VeryDeepNesting_FailsWithTheLimitError()
    {
        // Arrange
        var limits = new MathMlLimits { MaxNestingDepth = 1_024 };
        var text = string.Concat(Enumerable.Repeat("\\frac", 10_000)) + string.Concat(Enumerable.Repeat("{x}", 10_001));

        // Act
        var error = Assert.Throws<MathMlSyntaxException>(() => TexParser.Parse(text, MathMlDisplay.Inline, null, limits));

        // Assert
        Assert.Equal(MathMlDiagnosticCodes.LimitExceeded, error.Code);
    }

    /// <summary>
    ///     Validates that the braces inside a raw argument (the text of <c>\text</c>, a label, a name) are charged to the
    ///     nesting limit exactly as the braces of a group are: the deepest nesting that the limit allows parses, one level
    ///     more is the limit error, located at the opening brace of the argument.
    /// </summary>
    /// <param name="command">The command whose argument holds the braces.</param>
    [Theory]
    [InlineData("\\text")]
    [InlineData("\\label")]
    [InlineData("\\operatorname")]
    public void TexParser_Parse_RawArgumentBraces_AreChargedToTheNestingLimit(string command)
    {
        // Arrange
        var depth = MathMlLimits.Default.MaxNestingDepth;
        string Equation(int inner) => command + "{a" + string.Concat(Enumerable.Repeat("{", inner)) + "b" + string.Concat(Enumerable.Repeat("}", inner)) + "}";

        // Act: the equation itself is one level and the argument another, so depth - 2 braces inside it reach the limit
        var allowed = TexParser.Parse(Equation(depth - 2), MathMlDisplay.Inline, "m.tex", MathMlLimits.Default);
        var error = Assert.Throws<MathMlSyntaxException>(() => TexParser.Parse(Equation(depth - 1), MathMlDisplay.Inline, "m.tex", MathMlLimits.Default));

        // Assert
        Assert.NotNull(allowed.Root);
        Assert.Equal(MathMlDiagnosticCodes.LimitExceeded, error.Code);
        Assert.Contains("MaxNestingDepth", error.Message, StringComparison.Ordinal);
        Assert.Equal(1, error.Location.Line);
        Assert.Equal(command.Length + 1, error.Location.Column);
    }

    /// <summary>
    ///     Validates that the guard of the remaining stack turns a nesting that the stack of a small thread cannot hold
    ///     into the limit error (or parses it when the stack suffices), and never crashes the process.
    /// </summary>
    [Fact]
    public void TexParser_Parse_SmallStack_NeverOverflows()
    {
        // Arrange
        var limits = new MathMlLimits { MaxNestingDepth = 1_024 };
        var text = string.Concat(Enumerable.Repeat("{", 1_000)) + "x" + string.Concat(Enumerable.Repeat("}", 1_000));
        Exception? failure = null;
        var finished = false;
        var thread = new Thread(
            () =>
            {
                try
                {
                    TexParser.Parse(text, MathMlDisplay.Inline, null, limits);
                    finished = true;
                }
                catch (MathMlSyntaxException error)
                {
                    failure = error;
                }
            },
            maxStackSize: 192 * 1024);

        // Act
        thread.Start();
        thread.Join();

        // Assert
        Assert.True(finished || failure is MathMlSyntaxException { Code: MathMlDiagnosticCodes.LimitExceeded });
    }
    /// <summary>
    ///     Validates that the reports are bounded by the diagnostics limit, with one suppression notice after them.
    /// </summary>
    [Fact]
    public void TexParser_Parse_ManyReports_AreCappedWithOneNotice()
    {
        // Arrange
        var limits = new MathMlLimits { MaxDiagnostics = 3 };

        // Act
        var result = TexParser.Parse(string.Concat(Enumerable.Repeat("\\foo ", 50)), MathMlDisplay.Inline, null, limits);

        // Assert
        Assert.Equal(4, result.Reports.Count);
        Assert.Equal(3, result.Reports.Count(report => !report.IsWarning));
        var notice = result.Reports[^1];
        Assert.True(notice.IsWarning);
        Assert.Equal(MathMlDiagnosticCodes.DiagnosticsSuppressed, notice.Code);
    }

    /// <summary>
    ///     Validates that parsing is a pure function of the text: the same text gives the same tree and reports.
    /// </summary>
    [Fact]
    public void TexParser_Parse_SameText_GivesTheSameTree()
    {
        // Arrange
        const string Tex = "\\sum_{i=1}^n \\frac{x_i}{\\sqrt{i}} + \\foo";

        // Act
        var first = TexParser.Parse(Tex, MathMlDisplay.Block, "a", MathMlLimits.Default);
        var second = TexParser.Parse(Tex, MathMlDisplay.Block, "a", MathMlLimits.Default);

        // Assert
        Assert.Equal(Dump(first.Root, true), Dump(second.Root, true));
        Assert.Equal(first.ElementCount, second.ElementCount);
        Assert.Equal(first.Reports, second.Reports);
    }

    /// <summary>
    ///     Validates that null arguments are rejected.
    /// </summary>
    [Fact]
    public void TexParser_Parse_NullArguments_AreRejected()
    {
        // Act and Assert
        Assert.Throws<ArgumentNullException>(() => TexParser.Parse(null!, MathMlDisplay.Inline, null, MathMlLimits.Default));
        Assert.Throws<ArgumentNullException>(() => TexParser.Parse("x", MathMlDisplay.Inline, null, null!));
    }
}
