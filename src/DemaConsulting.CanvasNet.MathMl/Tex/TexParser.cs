using System.Globalization;
using System.Runtime.CompilerServices;
using DemaConsulting.CanvasNet.MathMl.Syntax;

namespace DemaConsulting.CanvasNet.MathMl.Tex;

/// <summary>
///     Reads TeX math text into the equation tree: the front end of the package for TeX, the counterpart of the MathML
///     reader.
/// </summary>
/// <remarks>
///     <para>
///         <b>Grammar.</b> The parser is a recursive-descent parser over the tokens of <see cref="TexLexer"/>: a row is a
///         sequence of atoms; an atom is a nucleus (a symbol, a group, a fraction, a radical, an accent, a delimiter pair,
///         an environment, ...) followed by any number of scripts (<c>^</c>, <c>_</c>, primes). The equation tree is built
///         directly (the same <see cref="MathElement"/> tree the MathML reader builds), so every feature of measuring and
///         rendering applies to TeX unchanged. A group with one child collapses to the child, so that no needless
///         <c>mrow</c> is made.
///     </para>
///     <para>
///         <b>Diagnostics.</b> Malformed text (an unbalanced brace, a missing argument, a <c>\left</c> without
///         <c>\right</c>, a mismatched environment, a double script) throws a <see cref="MathMlSyntaxException"/> located
///         in the TeX text. A command or an environment that is not supported is drawn as an <c>merror</c> that shows it
///         and is recorded as a pending <see cref="MathMlDiagnosticCodes.TexCommandUnsupported"/> report (which strict mode
///         turns into an exception when the equation is measured or rendered); nothing is dropped silently.
///     </para>
///     <para>
///         <b>Limits.</b> The element count, the nesting depth (of the groups and of the resulting tree), the length of a
///         token, the number of cells of the tables and the number of reports are bounded by <see cref="MathMlLimits"/>,
///         and the recursion is bounded by the nesting limit and by a check of the remaining stack, so hostile text fails
///         with <see cref="MathMlDiagnosticCodes.LimitExceeded"/> and never overflows the stack. There are no macros, so
///         nothing expands. An instance reads one text on one thread; <see cref="Parse"/> is stateless and thread-safe.
///     </para>
/// </remarks>
internal sealed partial class TexParser
{
    /// <summary>The hint of an unsupported command.</summary>
    private const string UnsupportedHint = "use a supported command (see the TeX section of the MathML user guide), or write the equation in MathML";

    /// <summary>The source name placed in every location.</summary>
    private readonly string? _sourceName;

    /// <summary>The limits of reading.</summary>
    private readonly MathMlLimits _limits;

    /// <summary>The pending reports.</summary>
    private readonly List<MathMlPendingReport> _reports = [];

    /// <summary>The depth of the tree below each element made so far (the element counts as one), by reference.</summary>
    private readonly Dictionary<MathElement, int> _depths = new(ReferenceEqualityComparer.Instance);

    /// <summary>The whole TeX text.</summary>
    private readonly string _text;

    /// <summary>The lexer in use (replaced while the math inside a piece of text or an optional argument is read).</summary>
    private TexLexer _lexer;

    /// <summary>The number of elements made.</summary>
    private int _elementCount;

    /// <summary>The number of table cells made.</summary>
    private int _cellCount;

    /// <summary>The current nesting depth of groups and arguments.</summary>
    private int _depth;

    /// <summary>The <c>mathvariant</c> that the letters and digits take, or null.</summary>
    private string? _variant;

    /// <summary>Whether the suppression notice of the reports was recorded.</summary>
    private bool _reportsSuppressed;

    /// <summary>
    ///     Initializes a parser over a text.
    /// </summary>
    /// <param name="text">The TeX text.</param>
    /// <param name="sourceName">The source name placed in every location.</param>
    /// <param name="limits">The limits.</param>
    private TexParser(string text, string? sourceName, MathMlLimits limits)
    {
        _text = text;
        _sourceName = sourceName;
        _limits = limits;
        _lexer = new TexLexer(text);
    }

    /// <summary>
    ///     Reads TeX math text into the equation tree.
    /// </summary>
    /// <param name="tex">The TeX text (at most <see cref="MathMlLimits.MaxTextSize"/> characters; the caller checks).</param>
    /// <param name="display">The display mode, written to the <c>display</c> attribute of the <c>math</c> element.</param>
    /// <param name="sourceName">The source name placed in every location.</param>
    /// <param name="limits">The limits of reading.</param>
    /// <returns>The root element, the element count, the pending reports and the annotation holding the TeX text.</returns>
    /// <exception cref="MathMlSyntaxException">Thrown, located, when the text is malformed or a limit is exceeded.</exception>
    public static MathReadResult Parse(string tex, MathMlDisplay display, string? sourceName, MathMlLimits limits)
    {
        ArgumentNullException.ThrowIfNull(tex);
        ArgumentNullException.ThrowIfNull(limits);
        return new TexParser(tex, sourceName, limits).Run(display);
    }

    /// <summary>
    ///     Reads the whole text.
    /// </summary>
    /// <param name="display">The display mode.</param>
    /// <returns>The result.</returns>
    private MathReadResult Run(MathMlDisplay display)
    {
        var start = At(1, 1);
        var children = ParseRow();
        var stop = _lexer.Peek();
        if (stop.Kind != TexTokenKind.End)
        {
            throw Unexpected(stop);
        }

        var root = Element(
            "math",
            start,
            children,
            ("display", display == MathMlDisplay.Block ? "block" : "inline"));
        return new MathReadResult(root, _elementCount, [.. _reports], [new MathMlAnnotation("application/x-tex", _text)]);
    }

    // ----- rows, atoms and scripts -----

    /// <summary>
    ///     The class of the nucleus of an atom: how its scripts attach.
    /// </summary>
    private enum AtomClass
    {
        /// <summary>Scripts are subscripts and superscripts.</summary>
        Plain,

        /// <summary>Scripts are under- and overscripts (limits).</summary>
        UnderOver,
    }

    /// <summary>
    ///     An atom: its nucleus, how it takes scripts, and whether it is followed by the invisible function application.
    /// </summary>
    /// <param name="Nucleus">The nucleus.</param>
    /// <param name="Class">How scripts attach.</param>
    /// <param name="Apply">Whether the invisible function application follows the atom (a named function).</param>
    /// <param name="Location">The location of the atom.</param>
    private readonly record struct Atom(MathNode Nucleus, AtomClass Class, bool Apply, MathMlLocation Location);

    /// <summary>
    ///     Reads a row: atoms up to a token that ends it (the end, a <c>}</c>, a <c>&amp;</c>, a <c>\\</c>, <c>\right</c>,
    ///     <c>\middle</c> or <c>\end</c>), which is left for the caller to check.
    /// </summary>
    /// <param name="infix">Whether the row is the denominator of an infix fraction (a second <c>\over</c> is ambiguous).</param>
    /// <returns>The nodes of the row.</returns>
    private List<MathNode> ParseRow(bool infix = false)
    {
        var start = _lexer.Peek();
        Enter(start);
        var items = new List<MathNode>();
        while (true)
        {
            var token = _lexer.Peek();
            if (EndsRow(token))
            {
                break;
            }

            if (token.Kind == TexTokenKind.Command && IsRowCommand(token.Text))
            {
                // The command applies to the rest of the row, so the row ends with it
                ParseRowCommand(token, items, infix);
                break;
            }

            ParseItem(items);
        }

        _depth--;
        return items;
    }

    /// <summary>
    ///     Decides whether a token ends a row.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>True for the end, <c>}</c>, <c>&amp;</c>, <c>\\</c>, <c>\right</c>, <c>\middle</c> and <c>\end</c>.</returns>
    private static bool EndsRow(TexToken token) =>
        token.Kind is TexTokenKind.End or TexTokenKind.EndGroup or TexTokenKind.Ampersand or TexTokenKind.RowEnd
        || (token.Kind == TexTokenKind.Command && token.Text is "right" or "middle" or "end");

    /// <summary>
    ///     Decides whether a command is one that the row itself handles (it applies to the rest of the row).
    /// </summary>
    /// <param name="name">The command name.</param>
    /// <returns>True for the infix fractions, the style commands and the font switches.</returns>
    private static bool IsRowCommand(string name) =>
        name is "over" or "atop" or "choose" or "displaystyle" or "textstyle" or "scriptstyle" or "scriptscriptstyle"
        || TexSymbols.TryGetSwitch(name, out _);

    /// <summary>
    ///     Handles a command that applies to the rest of the row: an infix fraction, a style command or a font switch.
    /// </summary>
    /// <param name="token">The command token (not consumed yet).</param>
    /// <param name="items">The atoms of the row so far; the rest of the row is added to it.</param>
    /// <param name="infix">Whether the row is the denominator of an infix fraction.</param>
    private void ParseRowCommand(TexToken token, List<MathNode> items, bool infix)
    {
        _lexer.Next();
        var location = Loc(token);
        if (token.Text is "over" or "atop" or "choose")
        {
            if (infix)
            {
                throw Error($"ambiguous \\{token.Text}: a group may have only one infix fraction", location, "put each fraction in its own braces");
            }

            var numerator = MakeRow(items, location);
            var denominator = MakeRow(ParseRow(infix: true), location);
            items.Clear();
            var fraction = token.Text == "over"
                ? Element("mfrac", location, [numerator, denominator])
                : Element("mfrac", location, [numerator, denominator], ("linethickness", "0"));
            items.Add(token.Text == "choose" ? Fenced("(", fraction, ")", location) : fraction);
            return;
        }

        if (TexSymbols.TryGetSwitch(token.Text, out var variant))
        {
            var saved = _variant;
            _variant = variant;
            var rest = ParseRow(infix);
            _variant = saved;
            items.AddRange(rest);
            return;
        }

        var wrapped = ParseRow(infix);
        items.Add(Element("mstyle", location, [MakeRow(wrapped, location)], StyleAttributes(token.Text)));
    }

    /// <summary>
    ///     Gets the attributes of a style command.
    /// </summary>
    /// <param name="name">The command name.</param>
    /// <returns>The attributes of the <c>mstyle</c>.</returns>
    private static (string, string)[] StyleAttributes(string name) => name switch
    {
        "displaystyle" => [("displaystyle", "true")],
        "textstyle" => [("displaystyle", "false"), ("scriptlevel", "0")],
        "scriptstyle" => [("displaystyle", "false"), ("scriptlevel", "1")],
        _ => [("displaystyle", "false"), ("scriptlevel", "2")],
    };

    /// <summary>
    ///     Reads one atom with its scripts and adds it to a row.
    /// </summary>
    /// <param name="items">The row.</param>
    private void ParseItem(List<MathNode> items)
    {
        var token = _lexer.Peek();
        Atom? atom;
        if (token.Kind is TexTokenKind.Superscript or TexTokenKind.Subscript or TexTokenKind.Prime)
        {
            // A script with no base takes an empty base, as TeX does
            atom = new Atom(Element("mrow", Loc(token), []), AtomClass.Plain, false, Loc(token));
        }
        else
        {
            _lexer.Next();
            atom = ParseAtom(token);
        }

        if (atom is not { } value)
        {
            return;
        }

        items.Add(ApplyScripts(value));
        if (value.Apply)
        {
            items.Add(FunctionApplication(value.Location));
        }
    }

    /// <summary>
    ///     Makes the invisible function application that follows a named function, with the thin space TeX sets after a
    ///     function name unless an opening delimiter follows.
    /// </summary>
    /// <param name="location">The location.</param>
    /// <returns>The <c>mo</c>.</returns>
    private MathNode FunctionApplication(MathMlLocation location)
    {
        var next = _lexer.Peek();
        var opens = (next.Kind == TexTokenKind.Character && next.Text is "(" or "[")
            || (next.Kind == TexTokenKind.Command && next.Text is "left" or "{" or "langle" or "lfloor" or "lceil" or "lbrace" or "lbrack" or "lvert" or "lVert");
        return Token("mo", "\u2061", location, ("lspace", "0em"), ("rspace", opens ? "0em" : "0.1667em"));
    }

    /// <summary>
    ///     Reads the scripts that follow a nucleus and builds the node.
    /// </summary>
    /// <param name="atom">The atom.</param>
    /// <returns>The nucleus with its scripts.</returns>
    private MathNode ApplyScripts(Atom atom)
    {
        MathNode? sub = null;
        MathNode? sup = null;
        var supIsPrime = false;
        while (true)
        {
            var token = _lexer.Peek();
            if (token.Kind == TexTokenKind.Subscript)
            {
                _lexer.Next();
                sub = sub is null ? ParseArgument(token, "_") : throw Error("double subscript: a base takes one _", Loc(token), "group the subscripts: x_{a_b}");
            }
            else if (token.Kind == TexTokenKind.Superscript)
            {
                _lexer.Next();
                var argument = ParseArgument(token, "^");
                if (sup is null)
                {
                    sup = argument;
                }
                else if (supIsPrime)
                {
                    sup = Element("mrow", Loc(token), [sup, argument]);
                    supIsPrime = false;
                }
                else
                {
                    throw Error("double superscript: a base takes one ^", Loc(token), "group the superscripts: x^{a^b}");
                }
            }
            else if (token.Kind == TexTokenKind.Prime)
            {
                if (sup is not null)
                {
                    throw Error("double superscript: a prime after a superscript", Loc(token), "group the superscripts: x^{a\\prime}");
                }

                sup = ReadPrimes();
                supIsPrime = true;
            }
            else
            {
                break;
            }
        }

        if (sub is null && sup is null)
        {
            return atom.Nucleus;
        }

        var under = atom.Class == AtomClass.UnderOver;
        var name = (under ? "under" : "sub", sub is not null, sup is not null) switch
        {
            ("under", true, true) => "munderover",
            ("under", true, false) => "munder",
            ("under", false, _) => "mover",
            (_, true, true) => "msubsup",
            (_, true, false) => "msub",
            _ => "msup",
        };
        List<MathNode> children = [atom.Nucleus];
        if (sub is not null)
        {
            children.Add(sub);
        }

        if (sup is not null)
        {
            children.Add(sup);
        }

        return Element(name, atom.Location, children);
    }

    /// <summary>
    ///     Reads a run of primes (<c>'</c>) and makes the operator they stand for.
    /// </summary>
    /// <returns>The <c>mo</c> of the primes.</returns>
    private MathNode ReadPrimes()
    {
        var first = _lexer.Peek();
        var count = 0;
        while (_lexer.Peek().Kind == TexTokenKind.Prime)
        {
            _lexer.Next();
            count++;
            if (count > _limits.MaxTokenLength)
            {
                throw Limit($"more than {_limits.MaxTokenLength} primes in a row (MathMlLimits.MaxTokenLength)", Loc(first));
            }
        }

        var text = count switch
        {
            1 => "\u2032",
            2 => "\u2033",
            3 => "\u2034",
            4 => "\u2057",
            _ => new string('\u2032', count),
        };
        return Token("mo", text, Loc(first));
    }

    /// <summary>
    ///     Reads the argument of a command or a script: a group, a single digit, or a single token.
    /// </summary>
    /// <param name="owner">The token of the command or script that takes the argument.</param>
    /// <param name="name">The name of the command or script, for the message.</param>
    /// <returns>The node of the argument.</returns>
    private MathNode ParseArgument(TexToken owner, string name)
    {
        var token = _lexer.Peek();
        if (token.Kind == TexTokenKind.BeginGroup)
        {
            _lexer.Next();
            return ParseGroupBody(token);
        }

        if (EndsRow(token) || token.Kind is TexTokenKind.Superscript or TexTokenKind.Subscript or TexTokenKind.Prime)
        {
            throw Error(
                $"missing argument: {(name.StartsWith('\\') ? name : "'" + name + "'")} must be followed by a group {{...}} or a single token",
                token.Kind == TexTokenKind.End ? Loc(owner) : Loc(token),
                "write the argument in braces");
        }

        _lexer.Next();
        if (token.Kind == TexTokenKind.Number)
        {
            // TeX takes one digit as the argument: x^23 is x^2 followed by 3
            _lexer.Rewind(token, 1);
            return Token("mn", token.Text[..1], Loc(token), VariantAttributes());
        }

        Enter(token);
        var atom = ParseAtom(token) ?? throw Error($"missing argument: {(name.StartsWith('\\') ? name : "'" + name + "'")} must be followed by a group {{...}} or a single token", Loc(token), "write the argument in braces");
        var node = atom.Nucleus;
        _depth--;
        return atom.Apply ? Element("mrow", Loc(token), [node, FunctionApplication(atom.Location)]) : node;
    }

    /// <summary>
    ///     Reads the body of a group after its <c>{</c> up to the <c>}</c>.
    /// </summary>
    /// <param name="open">The <c>{</c> token.</param>
    /// <returns>The node of the group: the single child, or an <c>mrow</c>.</returns>
    private MathNode ParseGroupBody(TexToken open)
    {
        var items = ParseRow();
        var close = _lexer.Peek();
        if (close.Kind != TexTokenKind.EndGroup)
        {
            throw close.Kind == TexTokenKind.End
                ? Error("missing }: the group opened here is never closed", Loc(open), "add the closing }")
                : Unexpected(close);
        }

        _lexer.Next();
        return MakeRow(items, Loc(open));
    }

    /// <summary>
    ///     Reads a raw range (an optional argument) as a row of its own.
    /// </summary>
    /// <param name="raw">The raw text.</param>
    /// <returns>The node of the row.</returns>
    private MathNode ParseRaw(TexRawText raw)
    {
        var saved = _lexer;
        _lexer = new TexLexer(_text, raw.Start, raw.End, raw.Line, raw.Column);
        var items = ParseRow();
        var stop = _lexer.Peek();
        _lexer = saved;
        if (stop.Kind != TexTokenKind.End)
        {
            throw Unexpected(stop);
        }

        return MakeRow(items, At(raw.Line, raw.Column));
    }

    /// <summary>
    ///     Makes the node of a row: the single child, or an <c>mrow</c> of the children.
    /// </summary>
    /// <param name="items">The children.</param>
    /// <param name="location">The location of the row.</param>
    /// <returns>The node.</returns>
    private MathNode MakeRow(List<MathNode> items, MathMlLocation location) =>
        items.Count == 1 ? items[0] : Element("mrow", location, items);

    // ----- tokens that are not commands -----

    /// <summary>
    ///     Reads the atom a token starts (the token is consumed).
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>The atom, or null when the token draws nothing (a label, an accepted no-op).</returns>
    private Atom? ParseAtom(TexToken token)
    {
        var location = Loc(token);
        MathNode node;
        switch (token.Kind)
        {
            case TexTokenKind.Command:
                return ParseCommand(token);
            case TexTokenKind.BeginGroup:
                node = ParseGroupBody(token);
                break;
            case TexTokenKind.Number:
                node = Token("mn", token.Text, location, VariantAttributes());
                break;
            case TexTokenKind.Letter:
                node = Token("mi", token.Text, location, VariantAttributes());
                break;
            case TexTokenKind.Tilde:
                node = Token("mspace", string.Empty, location, ("width", "0.3333em"));
                break;
            case TexTokenKind.Character:
                node = CharacterNode(token);
                break;
            case TexTokenKind.Dollar:
                throw Error("a $ inside the equation: the math delimiters are not part of the equation", location, "write the equation without the $ signs, and give the display mode to ParseTex");
            case TexTokenKind.Invalid:
                throw Error(token.Text == "\\" ? "a backslash at the end of the text" : $"the character U+{(int)token.Text[0]:X4} cannot be part of an equation", location, "remove the character");
            default:
                throw Unexpected(token);
        }

        return new Atom(node, AtomClass.Plain, false, location);
    }

    /// <summary>
    ///     Makes the node of an ordinary character.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>The node.</returns>
    private MathNode CharacterNode(TexToken token)
    {
        var location = Loc(token);
        var text = token.Text;
        if (text.Length == 1)
        {
            var c = text[0];
            switch (c)
            {
                case '(' or ')' or '[' or ']':
                    return Token("mo", text, location, ("stretchy", "false"));
                case '-':
                    return Token("mo", "\u2212", location);
                case '*':
                    return Token("mo", "\u2217", location);
                case '#':
                    throw Error("a # inside the equation: macro parameters are not supported", location, "write \\# for a number sign");
                case ',' or ';' or '!' or '+' or '=' or '<' or '>' or ':':
                    return Token("mo", text, location);
                default:
                    if (TexSymbols.IsTightCharacter(c))
                    {
                        return Token("mo", text, location, ("lspace", "0em"), ("rspace", "0em"), ("stretchy", "false"));
                    }

                    break;
            }
        }

        return Token("mo", text, location);
    }

    /// <summary>
    ///     Gets the <c>mathvariant</c> attribute that letters and digits take in the current font state.
    /// </summary>
    /// <returns>The attributes: one <c>mathvariant</c>, or none.</returns>
    private (string, string)[] VariantAttributes() => _variant is null ? [] : [("mathvariant", _variant)];

    // ----- element construction and errors -----

    /// <summary>
    ///     Makes a location in the TeX text.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <param name="column">The column.</param>
    /// <returns>The location.</returns>
    private MathMlLocation At(int line, int column) => new(_sourceName, line, column);

    /// <summary>
    ///     Gets the location of a token.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>The location.</returns>
    private MathMlLocation Loc(TexToken token) => At(token.Line, token.Column);

    /// <summary>
    ///     Makes an element, charging it to the element limit and the nesting limit.
    /// </summary>
    /// <param name="name">The element name.</param>
    /// <param name="location">The location.</param>
    /// <param name="children">The children.</param>
    /// <param name="attributes">The attributes as name and value pairs.</param>
    /// <returns>The element.</returns>
    /// <exception cref="MathMlSyntaxException">Thrown when a limit is exceeded.</exception>
    private MathElement Element(string name, MathMlLocation location, IReadOnlyList<MathNode> children, params (string Name, string Value)[] attributes)
    {
        if (++_elementCount > _limits.MaxElements)
        {
            throw Limit($"the equation has more than {_limits.MaxElements} elements (MathMlLimits.MaxElements)", location);
        }

        var depth = 1;
        foreach (var child in children)
        {
            if (child is MathElement element && _depths[element] >= depth)
            {
                depth = _depths[element] + 1;
            }
        }

        if (depth > _limits.MaxNestingDepth)
        {
            throw Limit($"the elements are nested deeper than {_limits.MaxNestingDepth} (MathMlLimits.MaxNestingDepth)", location);
        }

        var dictionary = new Dictionary<string, MathAttribute>(attributes.Length, StringComparer.Ordinal);
        foreach (var (key, value) in attributes)
        {
            dictionary[key] = new MathAttribute(value, location);
        }

        // The children are copied: a caller may go on using (and clearing) the list it passed
        var result = new MathElement(name, dictionary, [.. children], location);
        _depths[result] = depth;
        return result;
    }

    /// <summary>
    ///     Makes a token element with its text.
    /// </summary>
    /// <param name="name">The element name (<c>mi</c>, <c>mn</c>, <c>mo</c>, <c>mtext</c>, <c>mspace</c>).</param>
    /// <param name="text">The text, or empty.</param>
    /// <param name="location">The location.</param>
    /// <param name="attributes">The attributes.</param>
    /// <returns>The element.</returns>
    private MathElement Token(string name, string text, MathMlLocation location, params (string Name, string Value)[] attributes)
    {
        if (text.Length > _limits.MaxTokenLength)
        {
            throw Limit($"the text of <{name}> is longer than {_limits.MaxTokenLength} characters (MathMlLimits.MaxTokenLength)", location);
        }

        return Element(name, location, text.Length == 0 ? [] : [new MathText(text, location)], attributes);
    }

    /// <summary>
    ///     Enters a nesting level of groups and arguments.
    /// </summary>
    /// <param name="token">The token that opens the level, for the location of an error.</param>
    /// <exception cref="MathMlSyntaxException">Thrown when the nesting limit or the stack is exhausted.</exception>
    private void Enter(TexToken token)
    {
        if (++_depth > _limits.MaxNestingDepth)
        {
            throw Limit($"the groups are nested deeper than {_limits.MaxNestingDepth} (MathMlLimits.MaxNestingDepth)", Loc(token));
        }

        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            throw Limit("the groups are nested too deeply for the stack of this thread (MathMlLimits.MaxNestingDepth)", Loc(token));
        }
    }

    /// <summary>
    ///     Reads the next group <c>{...}</c> as raw text and charges the braces inside it to the nesting limit.
    /// </summary>
    /// <returns>The raw text, or null when the next character is not a <c>{</c>.</returns>
    /// <exception cref="MathMlSyntaxException">Thrown when the braces inside the group nest deeper than the limit allows.</exception>
    private TexRawText? RawGroup() => ChargeRawDepth(_lexer.ReadRawGroup());

    /// <summary>
    ///     Reads an optional argument <c>[...]</c> as raw text and charges the braces inside it to the nesting limit.
    /// </summary>
    /// <returns>The raw text, or null when there is no argument.</returns>
    /// <exception cref="MathMlSyntaxException">Thrown when the braces inside the argument nest deeper than the limit allows.</exception>
    private TexRawText? OptionalBracket() => ChargeRawDepth(_lexer.ReadOptionalBracket());

    /// <summary>
    ///     Charges the nesting of the braces of a raw piece of text to <see cref="MathMlLimits.MaxNestingDepth"/>: the text of
    ///     <c>\text</c>, a label, a name, or the specification of an environment is not parsed as groups, so its braces
    ///     would otherwise nest without limit.
    /// </summary>
    /// <param name="raw">The raw text, or null.</param>
    /// <returns>The raw text unchanged.</returns>
    /// <exception cref="MathMlSyntaxException">Thrown when the group and the braces inside it nest deeper than the limit.</exception>
    private TexRawText? ChargeRawDepth(TexRawText? raw)
    {
        if (raw is { } text && (long)_depth + 1 + text.MaxDepth > _limits.MaxNestingDepth)
        {
            throw Limit(
                $"the groups are nested deeper than {_limits.MaxNestingDepth} (MathMlLimits.MaxNestingDepth)",
                At(text.OpenLine, text.OpenColumn));
        }

        return raw;
    }

    /// <summary>
    ///     Creates the exception of malformed text.
    /// </summary>
    /// <param name="description">The description, without the location and the code.</param>
    /// <param name="location">The location.</param>
    /// <param name="hint">The suggested fix.</param>
    /// <returns>The exception.</returns>
    private static MathMlSyntaxException Error(string description, MathMlLocation location, string? hint) =>
        new(MathMlDiagnosticCodes.TexSyntaxError, description, location, hint);

    /// <summary>
    ///     Creates the exception of an exceeded limit.
    /// </summary>
    /// <param name="description">The description that names the property.</param>
    /// <param name="location">The location.</param>
    /// <returns>The exception.</returns>
    private static MathMlSyntaxException Limit(string description, MathMlLocation location) =>
        new(MathMlDiagnosticCodes.LimitExceeded, description, location, "simplify the equation, or raise the limit in MathMlOpenOptions.Limits");

    /// <summary>
    ///     Creates the exception of a token that is not allowed where it stands.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>The exception.</returns>
    private MathMlSyntaxException Unexpected(TexToken token)
    {
        var location = Loc(token);
        return token.Kind switch
        {
            TexTokenKind.EndGroup => Error("unmatched }: there is no { to close", location, "remove the } or add the { before it"),
            TexTokenKind.Ampersand => Error("a & outside a table: & separates the cells of an environment", location, "put the equation in \\begin{matrix}...\\end{matrix} or \\begin{aligned}...\\end{aligned}, or write \\& for an ampersand"),
            TexTokenKind.RowEnd => Error("a \\\\ outside a table: \\\\ ends a row of an environment", location, "put the equation in \\begin{aligned}...\\end{aligned}"),
            TexTokenKind.Command when token.Text == "right" => Error("\\right without a matching \\left", location, "add the \\left before it"),
            TexTokenKind.Command when token.Text == "middle" => Error("\\middle outside \\left ... \\right", location, "put the \\middle between a \\left and a \\right"),
            TexTokenKind.Command when token.Text == "end" => Error("\\end without a matching \\begin", location, "add the \\begin before it"),
            _ => Error($"unexpected '{token.Text}'", location, null),
        };
    }

    /// <summary>
    ///     Records an unsupported construct as a pending report, bounded by the diagnostics limit.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="location">The location.</param>
    /// <param name="hint">The hint.</param>
    private void Unsupported(string message, MathMlLocation location, string hint = UnsupportedHint)
    {
        if (_reports.Count < _limits.MaxDiagnostics)
        {
            _reports.Add(MathMlPendingReport.Unsupported(MathMlDiagnosticCodes.TexCommandUnsupported, message, location, hint));
        }
        else if (!_reportsSuppressed)
        {
            _reportsSuppressed = true;
            _reports.Add(MathMlPendingReport.Warning(
                MathMlDiagnosticCodes.DiagnosticsSuppressed,
                string.Create(CultureInfo.InvariantCulture, $"further reports of reading were suppressed after the limit of {_limits.MaxDiagnostics} (MathMlLimits.MaxDiagnostics of the open options)."),
                default));
        }
    }
}
