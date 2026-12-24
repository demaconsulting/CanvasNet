using System.Globalization;
using System.Text;
using DemaConsulting.CanvasNet.MathMl.Syntax;
using DemaConsulting.CanvasNet.MathMl.Tex;

namespace DemaConsulting.CanvasNet.MathMl.Tests;

/// <content>
///     The Pandoc/texmath oracle: the MathML that real Pandoc writes for each equation of
///     <c>Fixtures/tex/pandoc/oracle.txt</c> (generated at authoring time, never at test time, see the README beside it)
///     is read by the MathML reader and compared, as a normalized tree, with the tree that the TeX reader builds from the
///     same TeX text. Nothing of the expectation comes from CanvasNet.
/// </content>
public partial class MathMlTexTests
{
    /// <summary>
    ///     An entry of the oracle.
    /// </summary>
    /// <param name="Name">The name.</param>
    /// <param name="Display">The display mode.</param>
    /// <param name="Tex">The TeX text.</param>
    /// <param name="Pandoc">The <c>math</c> element exactly as Pandoc wrote it.</param>
    public sealed record OracleEntry(string Name, MathMlDisplay Display, string Tex, string Pandoc);

    /// <summary>The entries of the oracle by name.</summary>
    internal static readonly Dictionary<string, OracleEntry> Oracle = LoadOracle();

    /// <summary>
    ///     The equations whose tree differs from the tree of Pandoc, each with the reason and the two normalized trees, so
    ///     that a difference cannot appear or change without this table changing with it. Every other entry of the oracle
    ///     must be equal.
    /// </summary>
    private static readonly Dictionary<string, (string Reason, string Ours, string Pandoc)> KnownDifferences = new(StringComparer.Ordinal)
    {
        ["text-control-space"] = (
            "TeX's control space is the space between words of the font, one third of an em; texmath writes two ninths",
            "math{display=inline}(mtext:if mspace{width=0.33em} mi:x)",
            "math{display=inline}(mtext:if mspace{width=0.22em} mi:x)"),
    };

    /// <summary>The reason of a difference of size that comes from the thin space after a function name.</summary>
    private const string FunctionSpace =
        "TeX puts a thin space (one sixth of an em) between a function name and its argument; texmath writes the function "
        + "application sign (or nothing, for a name with limits) without that space";

    /// <summary>The reason of a difference of size that comes from the accent attribute.</summary>
    private const string AccentOnOperator =
        "texmath writes accent=\"true\" on the operator, where it has no effect, so a renderer places the accent as an "
        + "ordinary over-script; the TeX reader sets it on the mover, as MathML defines it";

    /// <summary>
    ///     The equations whose size differs from the size at which CanvasNet draws the MathML of Pandoc, each with the reason
    ///     and the two sizes, so that a difference cannot appear or change without this table changing with it. Every other
    ///     entry of the oracle must have exactly the size of the MathML of Pandoc.
    /// </summary>
    private static readonly Dictionary<string, (string Reason, MathMlSize Ours, MathMlSize Pandoc)> SizeDifferences = new(StringComparer.Ordinal)
    {
        ["sin"] = (FunctionSpace, new(43, 18, 16), new(40, 18, 16)),
        ["log-base"] = (FunctionSpace, new(53, 26, 17), new(49, 26, 17)),
        ["operatorname"] = (FunctionSpace, new(50, 18, 12), new(47, 18, 12)),
        ["lim-block"] = (FunctionSpace, new(49, 32, 17), new(46, 32, 17)),
        ["lim-inline"] = (FunctionSpace, new(78, 23, 17), new(75, 23, 17)),
        ["max-block"] = (FunctionSpace, new(60, 27, 12), new(57, 27, 12)),
        ["max-inline"] = (FunctionSpace, new(64, 18, 12), new(60, 18, 12)),
        ["operatorname-star-block"] = (FunctionSpace, new(90, 34, 17), new(86, 34, 17)),
        ["text-control-space"] = (KnownDifferences["text-control-space"].Reason, new(31, 18, 17), new(29, 18, 17)),
        ["hat"] = (AccentOnOperator, new(14, 18, 17), new(17, 20, 19)),
        ["tilde"] = (AccentOnOperator, new(15, 17, 16), new(13, 19, 18)),
        ["vec"] = (AccentOnOperator, new(17, 20, 19), new(14, 23, 22)),
        ["overline"] = (AccentOnOperator, new(27, 20, 19), new(27, 21, 20)),
        ["pmatrix"] = (
            "TeX separates the columns of a matrix by two column paddings (one em); texmath leaves the MathML default (0.8 em)",
            new(88, 59, 35),
            new(84, 59, 35)),
        ["cases"] = (
            "TeX separates the columns of cases by two column paddings (one em); texmath leaves the MathML default (0.8 em)",
            new(101, 59, 35),
            new(97, 59, 35)),
        ["aligned"] = (
            "TeX sets no space between the right and the left column of aligned; texmath writes padding styles, which a "
            + "renderer without CSS does not apply, and leaves the MathML default column space (0.8 em)",
            new(62, 57, 34),
            new(78, 57, 34)),
        ["frac-partial"] = (
            "the TeX reader draws the partial differential upright (mathvariant normal); texmath leaves the default, which the "
            + "layout draws slanted and one pixel wider",
            new(33, 50, 35),
            new(34, 50, 35)),
    };

    /// <summary>
    ///     Gets the names of the oracle entries, for the theory.
    /// </summary>
    public static TheoryData<string> OracleNames
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (var name in Oracle.Keys)
            {
                data.Add(name);
            }

            return data;
        }
    }

    /// <summary>
    ///     Reads the oracle file.
    /// </summary>
    /// <returns>The entries by name.</returns>
    private static Dictionary<string, OracleEntry> LoadOracle()
    {
        var entries = new Dictionary<string, OracleEntry>(StringComparer.Ordinal);
        var lines = File.ReadAllLines(Path.Join(AppContext.BaseDirectory, "Fixtures", "tex", "pandoc", "oracle.txt"), Encoding.UTF8);
        string? name = null;
        var display = MathMlDisplay.Inline;
        var tex = string.Empty;
        var step = 0;
        foreach (var line in lines)
        {
            if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                var parts = line[4..].Split('|', StringSplitOptions.TrimEntries);
                (name, display, step) = (parts[0], parts[1] == "block" ? MathMlDisplay.Block : MathMlDisplay.Inline, 1);
            }
            else if (name is null || line.StartsWith('#') || line.Length == 0)
            {
                // Comments and blank lines separate the entries
            }
            else if (step == 1)
            {
                tex = line;
                step = 2;
            }
            else if (step == 2 && line == "---")
            {
                step = 3;
            }
            else if (step == 3)
            {
                entries.Add(name, new OracleEntry(name, display, tex, line));
                name = null;
            }
        }

        return entries;
    }

    /// <summary>
    ///     A node of the normalized tree.
    /// </summary>
    private sealed class OracleNode
    {
        /// <summary>Gets or sets the element name.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Gets or sets the text of a token.</summary>
        public string Text { get; set; } = string.Empty;

        /// <summary>Gets the attributes that survive the normalization.</summary>
        public SortedDictionary<string, string> Attributes { get; } = new(StringComparer.Ordinal);

        /// <summary>Gets the children.</summary>
        public List<OracleNode> Children { get; } = [];
    }

    /// <summary>The elements whose children are an implicit row, so that a child <c>mrow</c> adds nothing.</summary>
    private static readonly HashSet<string> RowContainers = new(StringComparer.Ordinal) { "math", "mrow", "mtd", "msqrt", "mstyle", "mphantom" };

    /// <summary>
    ///     The characters that a front end may choose between for one accent or delimiter, folded to one name, so that the
    ///     choice of a glyph is not a difference of structure.
    /// </summary>
    private static readonly Dictionary<string, string> EquivalentGlyphs = new(StringComparer.Ordinal)
    {
        ["\u203E"] = "[overbar]",
        ["\u00AF"] = "[overbar]",
        ["\u0305"] = "[overbar]",
        ["\u0304"] = "[overbar]",
        ["\u2192"] = "[vector-arrow]",
        ["\u20D7"] = "[vector-arrow]",
        ["_"] = "[underbar]",
        ["\u0332"] = "[underbar]",
        ["\u2223"] = "|",
        ["\u2212"] = "-",
    };

    /// <summary>The characters that are delimiters, the only tokens whose <c>stretchy</c> says anything about the structure.</summary>
    private const string Delimiters = "()[]{}|";

    /// <summary>
    ///     The attributes that are not part of the structure: how a front end spells the form and the spacing of an
    ///     operator, the class of an operator, and the styling that a table carries beside its alignment.
    /// </summary>
    private static readonly HashSet<string> IgnoredAttributes = new(StringComparer.Ordinal)
    {
        "form", "fence", "symmetric", "lspace", "rspace", "largeop", "accent", "accentunder", "style", "xmlns", "columnspacing",
        "columnlines", "rowspacing",
    };

    /// <summary>
    ///     Builds the normalized tree of an equation: the rules are those of <c>Fixtures/tex/pandoc/README.md</c>.
    /// </summary>
    /// <param name="root">The <c>math</c> element.</param>
    /// <returns>The normalized text of the equation.</returns>
    private static string Normalize(MathElement root)
    {
        var inline = root.GetAttribute("display") != "block";
        var top = Build(Unwrap(root));
        Simplify(top, inline);
        Flatten(top);
        Tables(top);
        return Print(top);
    }

    /// <summary>
    ///     Drops the <c>semantics</c> wrapper and its annotations, which only Pandoc writes.
    /// </summary>
    /// <param name="root">The <c>math</c> element.</param>
    /// <returns>The element whose children are the equation.</returns>
    private static MathElement Unwrap(MathElement root)
    {
        var only = root.ElementChildren.ToList();
        return only.Count == 1 && only[0].Name == "semantics" ? only[0] with { Name = "math", Attributes = root.Attributes } : root;
    }

    /// <summary>
    ///     Builds the first form of a node from an element.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <returns>The node.</returns>
    private static OracleNode Build(MathElement element)
    {
        var node = new OracleNode { Name = element.Name };
        if (MathElement.IsTextTokenName(element.Name))
        {
            BuildToken(node, element);
            return node;
        }

        if (element.Name == "mspace")
        {
            node.Attributes["width"] = Em(element.GetAttribute("width"));
            return node;
        }

        foreach (var (key, attribute) in element.Attributes)
        {
            if (!IgnoredAttributes.Contains(key) && key != "display")
            {
                node.Attributes[key] = key is "linethickness" ? Em(attribute.Value) : attribute.Value;
            }
        }

        if (element.Name == "math" && element.GetAttribute("display") is { } display)
        {
            node.Attributes["display"] = display;
        }

        foreach (var child in element.ElementChildren.Where(child => child.Name != "annotation"))
        {
            node.Children.Add(Build(child));
        }

        return node;
    }

    /// <summary>
    ///     Fills a token: the text with the mathematical alphanumerics folded to a letter and a style, and the attributes
    ///     that change what is drawn.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="element">The token element.</param>
    private static void BuildToken(OracleNode node, MathElement element)
    {
        var (text, variant) = FoldAlphanumerics(element.TextContent);
        node.Text = text;
        variant = element.GetAttribute("mathvariant") ?? variant;

        // The default of a single character that is not a letter is upright (the math-auto rule of MathML Core), so the
        // variant normal says nothing there; on a letter or on mtext it does (mtext is upright by default)
        var redundant = variant == "normal"
            && (element.Name == "mtext" || (text.Length == 1 && !char.IsLetter(text[0]) && element.Name == "mi"));
        if (variant is not null && !redundant)
        {
            node.Attributes["mathvariant"] = variant;
        }

        // The operators that move their limits are an operator for one front end and an identifier for the other
        if (element.GetAttribute("movablelimits") == "true")
        {
            node.Attributes["movablelimits"] = "true";
        }

        foreach (var key in new[] { "minsize", "maxsize" })
        {
            if (element.GetAttribute(key) is { } value)
            {
                node.Attributes[key] = Em(value);
            }
        }

        if (element.GetAttribute("stretchy") is { } stretchy && text.Length == 1 && Delimiters.Contains(text[0], StringComparison.Ordinal))
        {
            node.Attributes["stretchy"] = stretchy;
        }
    }

    /// <summary>
    ///     Rewrites a length in <c>em</c> or in percent to em with two decimals.
    /// </summary>
    /// <param name="length">The attribute value, or <see langword="null"/>.</param>
    /// <returns>The normalized length, or the value as it is when it has another form.</returns>
    private static string Em(string? length)
    {
        if (length is null)
        {
            return string.Empty;
        }

        double value;
        if (length.EndsWith("em", StringComparison.Ordinal) && double.TryParse(length[..^2], CultureInfo.InvariantCulture, out value))
        {
            return value.ToString("0.##", CultureInfo.InvariantCulture) + "em";
        }

        if (length.EndsWith('%') && double.TryParse(length[..^1], CultureInfo.InvariantCulture, out value))
        {
            return (value / 100).ToString("0.##", CultureInfo.InvariantCulture) + "em";
        }

        return length;
    }

    /// <summary>
    ///     Applies the rules that need the whole tree: function names, the function application sign, and the limits that
    ///     follow the display mode.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="inline">Whether the equation is inline.</param>
    private static void Simplify(OracleNode node, bool inline)
    {
        foreach (var child in node.Children)
        {
            Simplify(child, inline);
        }

        // The function application sign has no width of its own: its place and spacing are the layout's
        node.Children.RemoveAll(child => child.Name == "mo" && child.Text == "\u2061");

        foreach (var child in node.Children.Where(IsFunctionName))
        {
            child.Name = "fn";
            child.Attributes.Remove("mathvariant");
        }

        foreach (var child in node.Children.Where(child => child.Text.Length > 0))
        {
            child.Text = EquivalentGlyphs.GetValueOrDefault(child.Text, child.Text);
        }

        // A function name that Pandoc wraps with the application sign in a row is the name
        foreach (var child in node.Children.ToList())
        {
            if (child.Name == "mrow" && child.Children.Count == 1 && child.Children[0].Name == "fn")
            {
                node.Children[node.Children.IndexOf(child)] = child.Children[0];
            }
        }

        // Limits above and below follow the display mode of the equation: movable limits are scripts in an inline one
        if (inline && node.Children.Count > 0 && node.Children[0].Attributes.ContainsKey("movablelimits"))
        {
            node.Name = node.Name switch { "munder" => "msub", "mover" => "msup", "munderover" => "msubsup", _ => node.Name };
        }

        foreach (var child in node.Children)
        {
            child.Attributes.Remove("movablelimits");
        }
    }

    /// <summary>
    ///     Decides whether a token is the name of a function (<c>sin</c>, <c>lim</c>): letters only, more than one.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>True for a function name.</returns>
    private static bool IsFunctionName(OracleNode node) =>
        node.Name is "mi" or "mo" && node.Text.Length > 1 && node.Text.All(char.IsAsciiLetter)
        && (node.Name == "mo" || node.Attributes.GetValueOrDefault("mathvariant") == "normal");

    /// <summary>
    ///     Removes the rows that add no structure: a row of one child is the child, and a row inside a row, a table cell, a
    ///     root, or a style is its children.
    /// </summary>
    /// <param name="node">The node.</param>
    private static void Flatten(OracleNode node)
    {
        foreach (var child in node.Children)
        {
            Flatten(child);
        }

        var result = new List<OracleNode>();
        foreach (var child in node.Children)
        {
            if (child.Name == "mrow" && child.Attributes.Count == 0 && RowContainers.Contains(node.Name))
            {
                result.AddRange(child.Children);
            }
            else if (child.Name == "mrow" && child.Attributes.Count == 0 && child.Children.Count == 1)
            {
                result.Add(child.Children[0]);
            }
            else
            {
                result.Add(child);
            }
        }

        node.Children.Clear();
        node.Children.AddRange(result);
    }

    /// <summary>
    ///     Moves the alignment of each cell to the table as one list of columns, the way MathML offers it, and gives every
    ///     column its default.
    /// </summary>
    /// <param name="node">The node.</param>
    private static void Tables(OracleNode node)
    {
        foreach (var child in node.Children)
        {
            Tables(child);
        }

        if (node.Name != "mtable")
        {
            return;
        }

        var first = node.Children.FirstOrDefault(row => row.Name == "mtr");
        var columns = first?.Children.Count ?? 0;
        var list = node.Attributes.GetValueOrDefault("columnalign")?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];
        var aligns = new List<string>();
        for (var column = 0; column < columns; column++)
        {
            var fallback = list.Length > 0 ? list[^1] : "center";
            aligns.Add(first!.Children[column].Attributes.GetValueOrDefault("columnalign") ?? (column < list.Length ? list[column] : fallback));
        }

        node.Attributes["columnalign"] = string.Join(' ', aligns);
        foreach (var cell in node.Children.SelectMany(row => row.Children))
        {
            cell.Attributes.Remove("columnalign");
        }
    }

    /// <summary>
    ///     Writes a normalized node as text.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The text.</returns>
    private static string Print(OracleNode node)
    {
        var text = new StringBuilder(node.Name);
        if (node.Attributes.Count > 0)
        {
            text.Append('{').AppendJoin(',', node.Attributes.Select(pair => $"{pair.Key}={pair.Value}")).Append('}');
        }

        if (node.Text.Length > 0)
        {
            text.Append(':').Append(node.Text);
        }

        if (node.Children.Count > 0)
        {
            text.Append('(').AppendJoin(' ', node.Children.Select(Print)).Append(')');
        }

        return text.ToString();
    }

    /// <summary>
    ///     Folds the mathematical alphanumeric characters of a text to the plain letters and the style that they stand for.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The folded text and the style when every character has the same one; otherwise the text unchanged.</returns>
    private static (string Text, string? Variant) FoldAlphanumerics(string text)
    {
        var folded = new StringBuilder();
        string? variant = null;
        var found = false;
        foreach (var rune in text.EnumerateRunes())
        {
            var (plain, style) = FoldRune(rune.Value);
            folded.Append(plain);
            if (style is not null)
            {
                found = true;
                variant = variant is null || variant == style ? style : "mixed";
            }
        }

        return found && variant != "mixed" ? (folded.ToString(), variant) : (text, null);
    }

    /// <summary>The first code point and style of each block of letters, in the order of the Unicode block.</summary>
    private static readonly (int Start, string Style)[] LetterBlocks =
    [
        (0x1D400, "bold"), (0x1D434, "italic"), (0x1D468, "bold-italic"), (0x1D49C, "script"), (0x1D4D0, "bold-script"),
        (0x1D504, "fraktur"), (0x1D538, "double-struck"), (0x1D56C, "bold-fraktur"), (0x1D5A0, "sans-serif"),
        (0x1D5D4, "bold-sans-serif"), (0x1D608, "sans-serif-italic"), (0x1D63C, "sans-serif-bold-italic"), (0x1D670, "monospace"),
    ];

    /// <summary>The first code point and style of each block of digits.</summary>
    private static readonly (int Start, string Style)[] DigitBlocks =
    [
        (0x1D7CE, "bold"), (0x1D7D8, "double-struck"), (0x1D7E2, "sans-serif"), (0x1D7EC, "bold-sans-serif"), (0x1D7F6, "monospace"),
    ];

    /// <summary>The letters of the Letterlike Symbols block that stand in for a hole of a block of letters.</summary>
    private static readonly Dictionary<int, (char Plain, string Style)> Letterlike = new()
    {
        [0x210E] = ('h', "italic"),
        [0x212C] = ('B', "script"),
        [0x2130] = ('E', "script"),
        [0x2131] = ('F', "script"),
        [0x210B] = ('H', "script"),
        [0x2110] = ('I', "script"),
        [0x2112] = ('L', "script"),
        [0x2133] = ('M', "script"),
        [0x211B] = ('R', "script"),
        [0x212F] = ('e', "script"),
        [0x210A] = ('g', "script"),
        [0x2134] = ('o', "script"),
        [0x212D] = ('C', "fraktur"),
        [0x210C] = ('H', "fraktur"),
        [0x2111] = ('I', "fraktur"),
        [0x211C] = ('R', "fraktur"),
        [0x2128] = ('Z', "fraktur"),
        [0x2102] = ('C', "double-struck"),
        [0x210D] = ('H', "double-struck"),
        [0x2115] = ('N', "double-struck"),
        [0x2119] = ('P', "double-struck"),
        [0x211A] = ('Q', "double-struck"),
        [0x211D] = ('R', "double-struck"),
        [0x2124] = ('Z', "double-struck"),
    };

    /// <summary>
    ///     Folds one code point.
    /// </summary>
    /// <param name="code">The code point.</param>
    /// <returns>The plain character and the style, or the code point and <see langword="null"/> for any other.</returns>
    private static (string Plain, string? Style) FoldRune(int code)
    {
        if (Letterlike.TryGetValue(code, out var like))
        {
            return (like.Plain.ToString(), like.Style);
        }

        foreach (var (start, style) in LetterBlocks)
        {
            if (code >= start && code < start + 52)
            {
                var index = code - start;
                return (((char)(index < 26 ? 'A' + index : 'a' + index - 26)).ToString(), style);
            }
        }

        foreach (var (start, style) in DigitBlocks)
        {
            if (code >= start && code < start + 10)
            {
                return (((char)('0' + code - start)).ToString(), style);
            }
        }

        return (char.ConvertFromUtf32(code), null);
    }

    /// <summary>
    ///     Validates that CanvasNet draws the TeX equation at the size, and with the baseline, at which it draws the MathML
    ///     that Pandoc writes for it, apart from the differences that are listed with their reason (and pinned to the pixel).
    /// </summary>
    /// <param name="name">The name of the entry.</param>
    [Theory]
    [MemberData(nameof(OracleNames))]
    public void MathMlTex_PandocOracle_RenderedSize_IsTheSizeOfThePandocMathMl(string name)
    {
        // Arrange
        var entry = Oracle[name];
        var options = new MathMlRenderOptions { FontSize = 20 };

        // Act
        var ours = MathMlDocument.ParseTex(entry.Tex, entry.Display).Measure(options, TestContext.Current.CancellationToken);
        var theirs = MathMlDocument.Parse(entry.Pandoc).Measure(options, TestContext.Current.CancellationToken);

        // Assert
        if (SizeDifferences.TryGetValue(name, out var difference))
        {
            Assert.NotEqual(theirs, ours);
            Assert.Equal(difference.Ours, ours);
            Assert.Equal(difference.Pandoc, theirs);
        }
        else
        {
            Assert.Equal(theirs, ours);
        }
    }

    /// <summary>
    ///     Validates the oracle itself: it comes from Pandoc and records the generator, it covers fractions, functions,
    ///     operators, limits in both display modes, and the spacing of text, and every difference that is listed is of an
    ///     entry that exists.
    /// </summary>
    [Fact]
    public void MathMlTex_PandocOracle_Fixture_RecordsTheGeneratorAndCoversTheAreas()
    {
        // Arrange
        var header = File.ReadLines(Path.Join(AppContext.BaseDirectory, "Fixtures", "tex", "pandoc", "oracle.txt")).Take(3).ToList();
        string[] areas =
        [
            "frac", "dfrac", "binom", "sqrt", "sin", "log-base", "operatorname", "lim-block", "lim-inline", "sum-block", "sum-inline",
            "int-block", "int-inline", "bigcup-block", "bigcup-inline", "relations", "binary-operators", "text-control-space",
            "text-in-math", "text-around-math", "space-thin", "space-quad",
        ];

        // Act
        var missing = areas.Where(area => !Oracle.ContainsKey(area)).ToList();
        var orphans = KnownDifferences.Keys.Concat(SizeDifferences.Keys).Where(name => !Oracle.ContainsKey(name)).ToList();

        // Assert
        Assert.Matches(@"^# Generator: pandoc \d+\.\d+", header[1]);
        Assert.Empty(missing);
        Assert.Empty(orphans);
        Assert.True(Oracle.Count >= 70, $"the oracle has {Oracle.Count} entries");
        Assert.All(Oracle.Values, entry => Assert.StartsWith("<math ", entry.Pandoc, StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the tree of the TeX reader is, once normalized, the tree of the MathML that Pandoc writes for the
    ///     same TeX text, apart from the differences that are listed with their reason.
    /// </summary>
    /// <param name="name">The name of the entry.</param>
    [Theory]
    [MemberData(nameof(OracleNames))]
    public void MathMlTex_PandocOracle_TreeEqualsTheTreeOfPandoc(string name)
    {
        // Arrange
        var entry = Oracle[name];
        var ours = Normalize(TexParser.Parse(entry.Tex, entry.Display, null, MathMlLimits.Default).Root);
        var theirs = Normalize(MathMlReader.Read(entry.Pandoc, null, MathMlLimits.Default).Root);

        // Act
        var known = KnownDifferences.TryGetValue(name, out var difference);

        // Assert
        if (known)
        {
            Assert.NotEqual(theirs, ours);
            Assert.Equal(difference.Ours, ours);
            Assert.Equal(difference.Pandoc, theirs);
        }
        else
        {
            Assert.Equal(theirs, ours);
        }
    }
}
