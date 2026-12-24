using System.Text;
using DemaConsulting.CanvasNet.MathMl.Syntax;

namespace DemaConsulting.CanvasNet.MathMl.Tex;

/// <content>
///     The commands: symbols, accents, fractions, radicals, delimiters, fonts, text, spaces and the other constructs that
///     are not environments.
/// </content>
internal sealed partial class TexParser
{
    /// <summary>
    ///     How the limits of an operator were asked for.
    /// </summary>
    private enum LimitsRequest
    {
        /// <summary>No request: the default of the operator.</summary>
        Default,

        /// <summary><c>\limits</c>: limits above and below in every style.</summary>
        Limits,

        /// <summary><c>\nolimits</c>: scripts beside the operator.</summary>
        NoLimits,
    }

    /// <summary>
    ///     A piece of the text of <c>\text</c>: plain text, or a range of math between dollar signs.
    /// </summary>
    /// <param name="Text">The text of a plain piece, or empty.</param>
    /// <param name="Location">The location of the piece.</param>
    /// <param name="Math">The range of math, or null for a plain piece.</param>
    private readonly record struct TextPiece(string Text, MathMlLocation Location, TexRawText? Math);

    /// <summary>
    ///     Reads the atom a command starts (the command token is consumed).
    /// </summary>
    /// <param name="token">The command token.</param>
    /// <returns>The atom, or null when the command draws nothing.</returns>
    private Atom? ParseCommand(TexToken token)
    {
        var name = token.Text;
        var location = Loc(token);
        if (TexSymbols.TryGetSymbol(name, out var symbol))
        {
            return ParseSymbol(token, symbol);
        }

        if (TexSymbols.TryGetAccent(name, out var accent))
        {
            var accented = ParseArgument(token, "\\" + name);
            var mark = Token("mo", accent.Mark, location, ("stretchy", accent.Wide ? "true" : "false"));
            return Plain(Element(accent.Under ? "munder" : "mover", location, [accented, mark], (accent.Under ? "accentunder" : "accent", "true")), location);
        }

        if (TexSymbols.TryGetBrace(name, out var brace))
        {
            var braced = ParseArgument(token, "\\" + name);
            var mark = Token("mo", brace.Mark, location);
            return new Atom(Element(brace.Under ? "munder" : "mover", location, [braced, mark]), AtomClass.UnderOver, false, location);
        }

        if (TexSymbols.TryGetSpace(name, out var width))
        {
            return Plain(Token("mspace", string.Empty, location, ("width", width)), location);
        }

        if (TexSymbols.TryGetFont(name, out var variant))
        {
            var saved = _variant;
            _variant = variant;
            var styled = ParseArgument(token, "\\" + name);
            _variant = saved;
            return Plain(styled, location);
        }

        if (TexSymbols.TryGetText(name, out var textVariant))
        {
            return Plain(ParseText(token, textVariant), location);
        }

        if (TexSymbols.TryGetSize(name, out var size, out var side))
        {
            return Plain(ParseSized(token, size, side), location);
        }

        return ParseStructural(token);
    }

    /// <summary>
    ///     Makes a plain atom (scripts are subscripts and superscripts).
    /// </summary>
    /// <param name="node">The nucleus.</param>
    /// <param name="location">The location.</param>
    /// <returns>The atom.</returns>
    private static Atom Plain(MathNode node, MathMlLocation location) => new(node, AtomClass.Plain, false, location);

    /// <summary>
    ///     Reads the atom of a symbol of the tables.
    /// </summary>
    /// <param name="token">The command token.</param>
    /// <param name="symbol">The symbol.</param>
    /// <returns>The atom.</returns>
    private Atom ParseSymbol(TexToken token, TexSymbol symbol)
    {
        var location = Loc(token);
        switch (symbol.Kind)
        {
            case TexSymbolKind.Letter:
                var letterVariant = _variant ?? (symbol.Upright ? "normal" : null);
                return Plain(Token("mi", symbol.Text, location, letterVariant is null ? [] : [("mathvariant", letterVariant)]), location);
            case TexSymbolKind.Ordinary:
                return Plain(Token("mi", symbol.Text, location, ("mathvariant", _variant ?? "normal")), location);
            case TexSymbolKind.Opening or TexSymbolKind.Closing:
                return Plain(Token("mo", symbol.Text, location, ("stretchy", "false")), location);
            case TexSymbolKind.LargeOperator or TexSymbolKind.Integral:
                var request = ReadLimitsRequest();
                var isLimits = symbol.Kind == TexSymbolKind.LargeOperator ? request != LimitsRequest.NoLimits : request == LimitsRequest.Limits;
                var movable = request == LimitsRequest.Limits ? "false" : "true";
                var op = Token("mo", symbol.Text, location, ("largeop", "true"), ("movablelimits", isLimits ? movable : "false"));
                return new Atom(op, isLimits ? AtomClass.UnderOver : AtomClass.Plain, false, location);
            case TexSymbolKind.Function:
                return new Atom(Token("mi", symbol.Text, location, ("mathvariant", "normal")), AtomClass.Plain, true, location);
            case TexSymbolKind.LimitFunction:
                return LimitFunction(symbol.Text, ReadLimitsRequest(), location);
            default:
                return Plain(Token("mo", symbol.Text, location), location);
        }
    }

    /// <summary>
    ///     Makes the atom of a named function with limits.
    /// </summary>
    /// <param name="text">The name.</param>
    /// <param name="request">The request of limits.</param>
    /// <param name="location">The location.</param>
    /// <returns>The atom.</returns>
    private Atom LimitFunction(string text, LimitsRequest request, MathMlLocation location)
    {
        var isLimits = request != LimitsRequest.NoLimits;
        var op = Token(
            "mo",
            text,
            location,
            ("lspace", "0em"),
            ("rspace", "0em"),
            ("movablelimits", isLimits && request != LimitsRequest.Limits ? "true" : "false"),
            ("mathvariant", "normal"));
        return new Atom(op, isLimits ? AtomClass.UnderOver : AtomClass.Plain, true, location);
    }

    /// <summary>
    ///     Reads the <c>\limits</c> or <c>\nolimits</c> that follows an operator, if any.
    /// </summary>
    /// <returns>The request.</returns>
    private LimitsRequest ReadLimitsRequest()
    {
        var request = LimitsRequest.Default;
        while (_lexer.Peek() is { Kind: TexTokenKind.Command, Text: "limits" or "nolimits" } next)
        {
            _lexer.Next();
            request = next.Text == "limits" ? LimitsRequest.Limits : LimitsRequest.NoLimits;
        }

        return request;
    }

    /// <summary>
    ///     Reads the atom of a command that is neither a symbol nor in a table of the simple commands.
    /// </summary>
    /// <param name="token">The command token.</param>
    /// <returns>The atom, or null when the command draws nothing.</returns>
    private Atom? ParseStructural(TexToken token)
    {
        var name = token.Text;
        var location = Loc(token);
        switch (name)
        {
            case "{" or "}":
                return Plain(Token("mo", name, location, ("stretchy", "false")), location);
            case "|":
                return Plain(Token("mo", "\u2016", location, ("stretchy", "false")), location);
            case "%" or "&" or "#" or "$" or "_":
                return Plain(Token("mi", name, location, ("mathvariant", "normal")), location);
            case "!":
                Unsupported("the negative thin space \\! cannot be drawn (the layout has no negative space); it is drawn as no space", location, "remove the \\! or use \\, for a thin space");
                return null;
            case "/" or "-" or "nonumber" or "notag":
                return null;
            case "label":
                return SkipRawGroup(token);
            case "frac" or "dfrac" or "tfrac" or "cfrac":
                return Plain(ParseFraction(token), location);
            case "binom" or "dbinom" or "tbinom":
                return Plain(ParseBinomial(token), location);
            case "sqrt":
                return Plain(ParseSquareRoot(token), location);
            case "left":
                return Plain(ParseLeftRight(token), location);
            case "begin":
                return Plain(ParseEnvironment(token), location);
            case "operatorname":
                return ParseOperatorName(token);
            case "overset" or "underset" or "stackrel":
                return Plain(ParseStacked(token), location);
            case "xrightarrow" or "xleftarrow":
                return Plain(ParseExtensibleArrow(token), location);
            case "phantom" or "hphantom" or "vphantom":
                return Plain(ParsePhantom(token), location);
            case "not":
                return Plain(ParseNegation(token), location);
            case "bmod":
                return Plain(Token("mo", "mod", location), location);
            case "pmod":
                return Plain(ParsePmod(token), location);
            case "substack":
                return Plain(ParseSubstack(token), location);
            case "limits" or "nolimits":
                throw Error($"\\{name} must follow a large operator such as \\sum, \\int or \\lim", location, "write the operator before \\" + name);
            case "hline":
                Unsupported("\\hline outside an environment has no meaning", location, "use \\hline inside \\begin{array}...\\end{array}");
                return null;
            case "over" or "atop" or "choose" or "displaystyle" or "textstyle" or "scriptstyle" or "scriptscriptstyle":
                throw Error($"misplaced \\{name}: it applies to the rest of its group and cannot be an argument", location, "put it inside braces");
            default:
                return Plain(UnknownCommand(token), location);
        }
    }

    /// <summary>
    ///     Draws an unknown command visibly and records it as unsupported.
    /// </summary>
    /// <param name="token">The command token.</param>
    /// <returns>The <c>merror</c> that shows the command.</returns>
    private MathNode UnknownCommand(TexToken token)
    {
        var location = Loc(token);
        Unsupported($"the TeX command \\{token.Text} is not supported; it is drawn as an error marker", location);
        return Element("merror", location, [Token("mtext", "\\" + token.Text, location)]);
    }

    /// <summary>
    ///     Reads and discards a group argument (the label of an equation, which has no meaning in a picture).
    /// </summary>
    /// <param name="token">The command token.</param>
    /// <returns>Null.</returns>
    private Atom? SkipRawGroup(TexToken token)
    {
        var raw = RawGroup();
        if (raw is not { IsClosed: true })
        {
            throw Error($"missing argument: \\{token.Text} must be followed by a group {{...}}", Loc(token), "write the argument in braces");
        }

        return null;
    }

    // ----- fractions, radicals, stacking -----

    /// <summary>
    ///     Reads <c>\frac</c> and its relatives.
    /// </summary>
    /// <param name="token">The command token.</param>
    /// <returns>The node.</returns>
    private MathNode ParseFraction(TexToken token)
    {
        var location = Loc(token);
        var numerator = ParseArgument(token, "\\" + token.Text);
        var denominator = ParseArgument(token, "\\" + token.Text);
        var fraction = Element("mfrac", location, [numerator, denominator]);
        return token.Text switch
        {
            "dfrac" or "cfrac" => Element("mstyle", location, [fraction], ("displaystyle", "true")),
            "tfrac" => Element("mstyle", location, [fraction], ("displaystyle", "false")),
            _ => fraction,
        };
    }

    /// <summary>
    ///     Reads <c>\binom</c> and its relatives: a fraction with no rule between parentheses.
    /// </summary>
    /// <param name="token">The command token.</param>
    /// <returns>The node.</returns>
    private MathNode ParseBinomial(TexToken token)
    {
        var location = Loc(token);
        var top = ParseArgument(token, "\\" + token.Text);
        var bottom = ParseArgument(token, "\\" + token.Text);
        MathNode fraction = Element("mfrac", location, [top, bottom], ("linethickness", "0"));
        if (token.Text != "binom")
        {
            fraction = Element("mstyle", location, [fraction], ("displaystyle", token.Text == "dbinom" ? "true" : "false"));
        }

        return Fenced("(", fraction, ")", location);
    }

    /// <summary>
    ///     Reads <c>\sqrt</c> with its optional index.
    /// </summary>
    /// <param name="token">The command token.</param>
    /// <returns>The <c>msqrt</c> or <c>mroot</c>.</returns>
    private MathNode ParseSquareRoot(TexToken token)
    {
        var location = Loc(token);
        MathNode? index = null;
        if (OptionalBracket() is { } raw)
        {
            if (!raw.IsClosed)
            {
                throw Error("missing ]: the index of \\sqrt is never closed", At(raw.OpenLine, raw.OpenColumn), "add the closing ]");
            }

            index = ParseRaw(raw);
        }

        var radicand = ParseArgument(token, "\\sqrt");
        return index is null
            ? Element("msqrt", location, [radicand])
            : Element("mroot", location, [radicand, index]);
    }

    /// <summary>
    ///     Reads <c>\overset</c>, <c>\underset</c> and <c>\stackrel</c>.
    /// </summary>
    /// <param name="token">The command token.</param>
    /// <returns>The node.</returns>
    private MathNode ParseStacked(TexToken token)
    {
        var annotation = ParseArgument(token, "\\" + token.Text);
        var baseNode = ParseArgument(token, "\\" + token.Text);
        return Element(token.Text == "underset" ? "munder" : "mover", Loc(token), [baseNode, annotation]);
    }

    /// <summary>
    ///     Reads <c>\xrightarrow</c> and <c>\xleftarrow</c> with their optional text below and text above.
    /// </summary>
    /// <param name="token">The command token.</param>
    /// <returns>The node.</returns>
    private MathNode ParseExtensibleArrow(TexToken token)
    {
        var location = Loc(token);
        MathNode? below = null;
        if (OptionalBracket() is { } raw)
        {
            if (!raw.IsClosed)
            {
                throw Error($"missing ]: the optional argument of \\{token.Text} is never closed", At(raw.OpenLine, raw.OpenColumn), "add the closing ]");
            }

            below = ParseRaw(raw);
        }

        var above = ParseArgument(token, "\\" + token.Text);
        var arrow = Token("mo", token.Text == "xrightarrow" ? "\u2192" : "\u2190", location, ("stretchy", "true"));
        return below is null
            ? Element("mover", location, [arrow, above])
            : Element("munderover", location, [arrow, below, above]);
    }

    /// <summary>
    ///     Reads <c>\phantom</c>, <c>\hphantom</c> and <c>\vphantom</c>.
    /// </summary>
    /// <param name="token">The command token.</param>
    /// <returns>The node.</returns>
    private MathNode ParsePhantom(TexToken token)
    {
        var location = Loc(token);
        var phantom = Element("mphantom", location, [ParseArgument(token, "\\" + token.Text)]);
        return token.Text switch
        {
            "hphantom" => Element("mpadded", location, [phantom], ("height", "0em"), ("depth", "0em")),
            "vphantom" => Element("mpadded", location, [phantom], ("width", "0em")),
            _ => phantom,
        };
    }

    /// <summary>
    ///     Reads <c>\not</c> and the symbol it negates.
    /// </summary>
    /// <param name="token">The command token.</param>
    /// <returns>The node.</returns>
    private MathNode ParseNegation(TexToken token)
    {
        var location = Loc(token);
        var next = _lexer.Peek();
        if (next.Kind is TexTokenKind.Command or TexTokenKind.Character && TexSymbols.TryGetNegation(next.Text, out var negated))
        {
            _lexer.Next();
            return Token("mo", negated, location);
        }

        Unsupported("\\not has no negated form of the symbol that follows it; it is drawn as an error marker", location, "use a symbol that has a negated form (\\neq, \\notin, \\nleq, ...)");
        return Element("merror", location, [Token("mtext", "\\not", location)]);
    }

    /// <summary>
    ///     Reads <c>\pmod</c>: a space, <c>(mod n)</c>.
    /// </summary>
    /// <param name="token">The command token.</param>
    /// <returns>The node.</returns>
    private MathNode ParsePmod(TexToken token)
    {
        var location = Loc(token);
        var argument = ParseArgument(token, "\\pmod");
        return Element(
            "mrow",
            location,
            [
                Token("mspace", string.Empty, location, ("width", "1em")),
                Token("mo", "(", location, ("stretchy", "false")),
                Token("mi", "mod", location, ("mathvariant", "normal")),
                Token("mspace", string.Empty, location, ("width", "0.3333em")),
                argument,
                Token("mo", ")", location, ("stretchy", "false")),
            ]);
    }

    /// <summary>
    ///     Reads <c>\operatorname</c> (and <c>\operatorname*</c>).
    /// </summary>
    /// <param name="token">The command token.</param>
    /// <returns>The atom.</returns>
    private Atom ParseOperatorName(TexToken token)
    {
        var location = Loc(token);
        var star = _lexer.Peek() is { Kind: TexTokenKind.Character, Text: "*" };
        if (star)
        {
            _lexer.Next();
        }

        var raw = RawGroup();
        if (raw is not { IsClosed: true } group)
        {
            throw Error("missing argument: \\operatorname must be followed by a group {...} holding the name", location, "write the name in braces");
        }

        var name = string.Concat(TextPieces(group, allowMath: false).Select(piece => piece.Text)).Trim();
        var request = ReadLimitsRequest();
        if (star || request != LimitsRequest.Default)
        {
            return LimitFunction(name, request, location);
        }

        return new Atom(Token("mi", name, location, ("mathvariant", "normal")), AtomClass.Plain, true, location);
    }

    // ----- delimiters -----

    /// <summary>
    ///     Makes an <c>mo</c> of a delimiter.
    /// </summary>
    /// <param name="text">The delimiter.</param>
    /// <param name="location">The location.</param>
    /// <param name="attributes">The extra attributes.</param>
    /// <returns>The <c>mo</c>.</returns>
    private MathElement DelimiterNode(string text, MathMlLocation location, params (string Name, string Value)[] attributes) =>
        Token("mo", text, location, [("fence", "true"), ("stretchy", "true"), ("symmetric", "true"), .. attributes]);

    /// <summary>
    ///     Makes a row of an opening fence, a node and a closing fence.
    /// </summary>
    /// <param name="open">The opening fence, or null.</param>
    /// <param name="node">The node.</param>
    /// <param name="close">The closing fence, or null.</param>
    /// <param name="location">The location.</param>
    /// <returns>The <c>mrow</c>.</returns>
    private MathNode Fenced(string? open, MathNode node, string? close, MathMlLocation location)
    {
        List<MathNode> children = [];
        if (open is not null)
        {
            children.Add(DelimiterNode(open, location));
        }

        children.Add(node);
        if (close is not null)
        {
            children.Add(DelimiterNode(close, location));
        }

        return Element("mrow", location, children);
    }

    /// <summary>
    ///     Reads the delimiter after <c>\left</c>, <c>\right</c>, <c>\middle</c> or <c>\big</c>.
    /// </summary>
    /// <param name="owner">The command token.</param>
    /// <returns>The delimiter, or empty for the null delimiter.</returns>
    private string ReadDelimiter(TexToken owner)
    {
        var token = _lexer.Peek();
        if (!TexSymbols.TryGetDelimiter(token, out var delimiter))
        {
            var shown = token.Kind == TexTokenKind.Command ? "\\" + token.Text : token.Text;
            var hint = "use ( ) [ ] \\{ \\} | \\| \\langle \\rangle \\lfloor \\rfloor \\lceil \\rceil or . for no delimiter";
            throw token.Kind == TexTokenKind.End
                ? Error($"missing delimiter after \\{owner.Text}", Loc(owner), hint)
                : Error($"'{shown}' is not a delimiter after \\{owner.Text}", Loc(token), hint);
        }

        _lexer.Next();
        return delimiter;
    }

    /// <summary>
    ///     Reads <c>\left</c> ... <c>\middle</c> ... <c>\right</c>.
    /// </summary>
    /// <param name="token">The <c>\left</c> token.</param>
    /// <returns>The <c>mrow</c> of the delimiters and the content.</returns>
    private MathNode ParseLeftRight(TexToken token)
    {
        var location = Loc(token);
        Enter(token);
        List<MathNode> children = [];
        var open = ReadDelimiter(token);
        if (open.Length > 0)
        {
            children.Add(DelimiterNode(open, location));
        }

        while (true)
        {
            children.AddRange(ParseRow());
            var stop = _lexer.Peek();
            if (stop.Kind == TexTokenKind.Command && stop.Text is "middle" or "right")
            {
                _lexer.Next();
                var delimiter = ReadDelimiter(stop);
                if (delimiter.Length > 0)
                {
                    children.Add(DelimiterNode(delimiter, Loc(stop)));
                }

                if (stop.Text == "right")
                {
                    break;
                }

                continue;
            }

            throw stop.Kind == TexTokenKind.End || stop.Kind == TexTokenKind.EndGroup
                ? Error("\\left without a matching \\right", location, "add the \\right with its delimiter")
                : Unexpected(stop);
        }

        _depth--;
        return Element("mrow", location, children);
    }

    /// <summary>
    ///     Reads <c>\big</c> and its relatives with their delimiter.
    /// </summary>
    /// <param name="token">The command token.</param>
    /// <param name="size">The size in em.</param>
    /// <param name="side">The side: <c>l</c>, <c>r</c>, <c>m</c> or empty.</param>
    /// <returns>The <c>mo</c>.</returns>
    private MathNode ParseSized(TexToken token, string size, string side)
    {
        var delimiter = ReadDelimiter(token);
        if (delimiter.Length == 0)
        {
            throw Error($"\\{token.Text} needs a delimiter, not '.'", Loc(token), "write the delimiter after the command");
        }

        List<(string, string)> attributes = [("minsize", size), ("maxsize", size)];
        if (side == "l")
        {
            attributes.Add(("form", "prefix"));
        }
        else if (side == "r")
        {
            attributes.Add(("form", "postfix"));
        }

        return DelimiterNode(delimiter, Loc(token), [.. attributes]);
    }

    // ----- text -----

    /// <summary>
    ///     Reads <c>\text</c> and its relatives: text, with math between dollar signs.
    /// </summary>
    /// <param name="token">The command token.</param>
    /// <param name="variant">The <c>mathvariant</c> of the text, or empty.</param>
    /// <returns>The node.</returns>
    private MathNode ParseText(TexToken token, string variant)
    {
        var location = Loc(token);
        var raw = RawGroup();
        if (raw is null)
        {
            throw Error($"missing argument: \\{token.Text} must be followed by a group {{...}}", location, "write the text in braces");
        }

        if (!raw.Value.IsClosed)
        {
            throw Error($"missing }}: the text of \\{token.Text} is never closed", At(raw.Value.OpenLine, raw.Value.OpenColumn), "add the closing }");
        }

        List<MathNode> nodes = [];
        foreach (var piece in TextPieces(raw.Value, allowMath: true))
        {
            if (piece.Math is { } math)
            {
                nodes.Add(ParseRaw(math));
            }
            else if (piece.Text.Length > 0)
            {
                AddTextPiece(nodes, piece, variant);
            }
        }

        return nodes.Count == 1 ? nodes[0] : Element("mrow", location, nodes);
    }

    /// <summary>
    ///     Adds a run of plain text: the words as an <c>mtext</c>, and a space at either end of the run as an
    ///     <c>mspace</c> of the width of the space of TeX text (one third of an em), as texmath writes it, so that the space
    ///     does not depend on the width of the space character of the font.
    /// </summary>
    /// <param name="nodes">The nodes of the text so far.</param>
    /// <param name="piece">The run, whose white space is already collapsed to single spaces.</param>
    /// <param name="variant">The <c>mathvariant</c> of the text, or empty.</param>
    private void AddTextPiece(List<MathNode> nodes, TextPiece piece, string variant)
    {
        var text = piece.Text;
        var leading = text.StartsWith(' ');
        var trailing = text.Length > 1 && text.EndsWith(' ');
        if (leading)
        {
            nodes.Add(Token("mspace", string.Empty, piece.Location, ("width", "0.3333em")));
        }

        var words = text.Trim(' ');
        if (words.Length > 0)
        {
            nodes.Add(variant.Length == 0
                ? Token("mtext", words, piece.Location)
                : Token("mtext", words, piece.Location, ("mathvariant", variant)));
        }

        if (trailing)
        {
            nodes.Add(Token("mspace", string.Empty, piece.Location, ("width", "0.3333em")));
        }
    }

    /// <summary>
    ///     Splits the content of a text group into plain text (with the escapes of text mode applied) and math ranges.
    /// </summary>
    /// <param name="raw">The content.</param>
    /// <param name="allowMath">Whether <c>$...$</c> starts a math range (otherwise a dollar sign is an error).</param>
    /// <returns>The pieces in order.</returns>
    private List<TextPiece> TextPieces(TexRawText raw, bool allowMath)
    {
        List<TextPiece> pieces = [];
        var text = new StringBuilder();
        var textLocation = At(raw.Line, raw.Column);
        var (line, column) = (raw.Line, raw.Column);
        var i = raw.Start;

        void Flush()
        {
            if (text.Length > 0)
            {
                pieces.Add(new TextPiece(text.ToString(), textLocation, null));
                text.Clear();
            }
        }

        void Append(string value)
        {
            if (text.Length == 0)
            {
                textLocation = At(line, column);
            }

            text.Append(value);
        }

        void Skip(int count)
        {
            for (var k = 0; k < count; k++)
            {
                TexLexer.Step(ref line, ref column, _text[i], i + 1 < _text.Length && _text[i + 1] == '\n');
                i++;
            }
        }

        while (i < raw.End)
        {
            var c = _text[i];
            if (c == '$')
            {
                if (!allowMath)
                {
                    throw Error("a $ in a name: math is not allowed here", At(line, column), "remove the $");
                }

                Flush();
                var close = FindClosingDollar(i + 1, raw.End);
                if (close < 0)
                {
                    throw Error("missing $: the math inside the text is never closed", At(line, column), "add the closing $");
                }

                Skip(1);
                pieces.Add(new TextPiece(string.Empty, At(line, column), new TexRawText(i, close, line, column, line, column, IsClosed: true)));
                Skip(close - i + 1);
            }
            else if (c == '\\')
            {
                var length = TextEscape(i, raw.End, text, At(line, column), Append);
                Skip(length);
            }
            else if (c is '{' or '}')
            {
                Skip(1);
            }
            else if (c is ' ' or '\t' or '\n' or '\r' or '~')
            {
                if (text.Length == 0 || text[^1] != ' ')
                {
                    Append(" ");
                }

                Skip(1);
            }
            else
            {
                Append(c.ToString());
                Skip(1);
            }
        }

        Flush();
        return pieces;
    }

    /// <summary>
    ///     Finds the <c>$</c> that closes a piece of math inside text.
    /// </summary>
    /// <param name="from">The index after the opening <c>$</c>.</param>
    /// <param name="end">The index after the last character of the text.</param>
    /// <returns>The index of the closing <c>$</c>, or -1.</returns>
    private int FindClosingDollar(int from, int end)
    {
        var j = from;
        while (j < end)
        {
            if (_text[j] == '$')
            {
                return j;
            }

            // A backslash escapes the character after it
            j += _text[j] == '\\' ? 2 : 1;
        }

        return -1;
    }

    /// <summary>
    ///     Applies one backslash escape of text mode.
    /// </summary>
    /// <param name="index">The index of the backslash.</param>
    /// <param name="end">The index after the last character of the text.</param>
    /// <param name="text">The text so far (for the collapsing of spaces).</param>
    /// <param name="location">The location of the backslash.</param>
    /// <param name="append">Appends to the text.</param>
    /// <returns>The number of characters of the escape.</returns>
    private int TextEscape(int index, int end, StringBuilder text, MathMlLocation location, Action<string> append)
    {
        if (index + 1 >= end)
        {
            throw Error("a backslash at the end of the text", location, "remove the backslash");
        }

        var next = _text[index + 1];
        if (next is '%' or '$' or '&' or '#' or '_' or '{' or '}')
        {
            append(next.ToString());
            return 2;
        }

        if (next is ' ' or ',' or ';' or ':' or '>' or '\\')
        {
            if (text.Length == 0 || text[^1] != ' ')
            {
                append(" ");
            }

            return 2;
        }

        if (next == '!')
        {
            return 2;
        }

        if (!(next is >= 'a' and <= 'z' or >= 'A' and <= 'Z'))
        {
            Unsupported($"the TeX command \\{next} is not supported inside text; it is kept as written", location);
            append("\\" + next);
            return 2;
        }

        var j = index + 1;
        while (j < end && _text[j] is >= 'a' and <= 'z' or >= 'A' and <= 'Z')
        {
            j++;
        }

        var name = _text[(index + 1)..j];
        switch (name)
        {
            case "textbackslash":
                append("\\");
                break;
            case "ldots" or "dots":
                append("\u2026");
                break;
            case "quad" or "qquad":
                append(name == "quad" ? " " : "  ");
                break;
            default:
                Unsupported($"the TeX command \\{name} is not supported inside text; it is kept as written", location);
                append("\\" + name);
                break;
        }

        return j - index;
    }
}
