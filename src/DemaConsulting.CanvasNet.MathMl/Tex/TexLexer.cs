using System.Text;

namespace DemaConsulting.CanvasNet.MathMl.Tex;

/// <summary>
///     The kind of a token of TeX math text.
/// </summary>
internal enum TexTokenKind
{
    /// <summary>The end of the text.</summary>
    End,

    /// <summary>A control sequence: <c>\name</c> of letters, or <c>\</c> and one other character (the text is the name without the backslash).</summary>
    Command,

    /// <summary>A <c>{</c>.</summary>
    BeginGroup,

    /// <summary>A <c>}</c>.</summary>
    EndGroup,

    /// <summary>A <c>^</c>.</summary>
    Superscript,

    /// <summary>A <c>_</c>.</summary>
    Subscript,

    /// <summary>A <c>&amp;</c>, the separator of the cells of a table row.</summary>
    Ampersand,

    /// <summary>A <c>\\</c>, the end of a table row.</summary>
    RowEnd,

    /// <summary>A <c>'</c>, a prime.</summary>
    Prime,

    /// <summary>A <c>~</c>, a non-breaking space.</summary>
    Tilde,

    /// <summary>A number: digits with an optional decimal part (<c>12</c>, <c>3.14</c>, <c>.5</c>).</summary>
    Number,

    /// <summary>A letter of any script (one character, a surrogate pair kept whole).</summary>
    Letter,

    /// <summary>Any other single character (a surrogate pair kept whole).</summary>
    Character,

    /// <summary>A <c>$</c>.</summary>
    Dollar,

    /// <summary>A character that cannot be part of an equation (a control character, an unpaired surrogate, or a backslash at the end of the text).</summary>
    Invalid,
}

/// <summary>
///     A token of TeX math text with its position.
/// </summary>
/// <param name="Kind">The kind of the token.</param>
/// <param name="Text">The text of the token: the name of a command (without the backslash), or the characters of any other token.</param>
/// <param name="Index">The index of the first character of the token in the text.</param>
/// <param name="Line">The one-based line of the token.</param>
/// <param name="Column">The one-based column of the token in UTF-16 code units.</param>
internal readonly record struct TexToken(TexTokenKind Kind, string Text, int Index, int Line, int Column);

/// <summary>
///     A raw piece of text read from the text of an equation: the content of a group or of an optional argument.
/// </summary>
/// <param name="Start">The index of the first character of the content.</param>
/// <param name="End">The index after the last character of the content.</param>
/// <param name="Line">The line of the first character of the content.</param>
/// <param name="Column">The column of the first character of the content.</param>
/// <param name="OpenLine">The line of the opening <c>{</c> or <c>[</c>.</param>
/// <param name="OpenColumn">The column of the opening <c>{</c> or <c>[</c>.</param>
/// <param name="IsClosed">Whether the closing <c>}</c> or <c>]</c> was found.</param>
/// <param name="MaxDepth">
///     The deepest nesting of braces inside the content, counted from zero for the content itself (so <c>a{b{c}}</c> has the
///     depth two), so that the parser can charge it to <see cref="MathMlLimits.MaxNestingDepth"/>.
/// </param>
internal readonly record struct TexRawText(int Start, int End, int Line, int Column, int OpenLine, int OpenColumn, bool IsClosed, int MaxDepth = 0);

/// <summary>
///     Splits TeX math text into tokens, one at a time, with the line and column of each token in the original text.
/// </summary>
/// <remarks>
///     <para>
///         The lexer works in math mode: white space between tokens is skipped, and a comment (<c>%</c> to the end of the
///         line) is skipped. It never throws and never recurses: a character that cannot be part of an equation is an
///         <see cref="TexTokenKind.Invalid"/> token, which the parser reports. Lines end at <c>\n</c>, at <c>\r\n</c> or at
///         a lone <c>\r</c>; a column counts UTF-16 code units and a tab counts as one column, as <see cref="MathMlLocation"/>
///         does.
///     </para>
///     <para>
///         The raw readers (<see cref="ReadRawGroup"/>, <see cref="ReadOptionalBracket"/>) read the text of a group without
///         tokenizing it, for the commands whose argument is text. An instance reads one range of one text on one thread.
///     </para>
/// </remarks>
internal sealed class TexLexer
{
    /// <summary>The text.</summary>
    private readonly string _text;

    /// <summary>The index after the last character of the range.</summary>
    private readonly int _end;

    /// <summary>The current index.</summary>
    private int _index;

    /// <summary>The line of the current index.</summary>
    private int _line;

    /// <summary>The column of the current index.</summary>
    private int _column;

    /// <summary>The token read ahead by <see cref="Peek"/>, with the state after it, or null.</summary>
    private (TexToken Token, int Index, int Line, int Column)? _ahead;

    /// <summary>
    ///     Initializes a lexer over a whole text.
    /// </summary>
    /// <param name="text">The text.</param>
    public TexLexer(string text)
        : this(text, 0, text.Length, 1, 1)
    {
    }

    /// <summary>
    ///     Initializes a lexer over a range of a text, for the math inside a piece of text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The index of the first character of the range.</param>
    /// <param name="end">The index after the last character of the range.</param>
    /// <param name="line">The line of the first character.</param>
    /// <param name="column">The column of the first character.</param>
    public TexLexer(string text, int start, int end, int line, int column)
    {
        _text = text;
        _index = start;
        _end = end;
        _line = line;
        _column = column;
    }

    /// <summary>
    ///     Gets the next token without consuming it.
    /// </summary>
    /// <returns>The token.</returns>
    public TexToken Peek()
    {
        if (_ahead is null)
        {
            var (index, line, column) = (_index, _line, _column);
            var token = Scan();
            _ahead = (token, _index, _line, _column);
            (_index, _line, _column) = (index, line, column);
        }

        return _ahead.Value.Token;
    }

    /// <summary>
    ///     Consumes and returns the next token.
    /// </summary>
    /// <returns>The token; <see cref="TexTokenKind.End"/> at the end of the range, again and again.</returns>
    public TexToken Next()
    {
        var token = Peek();
        var (_, index, line, column) = _ahead!.Value;
        (_index, _line, _column) = (index, line, column);
        _ahead = null;
        return token;
    }

    /// <summary>
    ///     Moves back to just after the first characters of a token, so that a number that is an argument supplies one digit.
    /// </summary>
    /// <param name="token">The token that was consumed.</param>
    /// <param name="length">The number of characters of the token to keep consumed.</param>
    public void Rewind(TexToken token, int length)
    {
        _index = token.Index + length;
        _line = token.Line;
        _column = token.Column + length;
        _ahead = null;
    }

    /// <summary>
    ///     Reads the next group <c>{...}</c> as raw text, if the next character is a <c>{</c>.
    /// </summary>
    /// <returns>The raw text, or null when the next character is not a <c>{</c> (nothing is consumed). When the group is not closed the rest of the range is consumed and <see cref="TexRawText.IsClosed"/> is false.</returns>
    public TexRawText? ReadRawGroup() => ReadRaw('{', '}', nested: true);

    /// <summary>
    ///     Reads an optional argument <c>[...]</c> as raw text, if the next character is a <c>[</c>.
    /// </summary>
    /// <returns>The raw text, or null when there is no argument (nothing is consumed). When it is not closed the rest of the range is consumed and <see cref="TexRawText.IsClosed"/> is false.</returns>
    public TexRawText? ReadOptionalBracket() => ReadRaw('[', ']', nested: false);

    /// <summary>
    ///     Gets the text of a range.
    /// </summary>
    /// <param name="start">The first index.</param>
    /// <param name="end">The index after the last character.</param>
    /// <returns>The text.</returns>
    public string Slice(int start, int end) => _text[start..end];

    /// <summary>
    ///     Reads a delimited piece of raw text.
    /// </summary>
    /// <param name="open">The opening character.</param>
    /// <param name="close">The closing character.</param>
    /// <param name="nested">Whether the opening character nests (a group); a bracket only skips inner groups.</param>
    /// <returns>The raw text, or null when the next character is not the opening character.</returns>
    private TexRawText? ReadRaw(char open, char close, bool nested)
    {
        SkipSpace();
        _ahead = null;
        if (_index >= _end || _text[_index] != open)
        {
            return null;
        }

        var (openLine, openColumn) = (_line, _column);
        Advance();
        var (start, line, column) = (_index, _line, _column);
        var depth = 0;
        var deepest = 0;
        while (_index < _end)
        {
            var c = _text[_index];
            if (c == '\\' && _index + 1 < _end)
            {
                Advance();
                Advance();
                continue;
            }

            if (c == close && depth == 0)
            {
                var end = _index;
                Advance();
                return new TexRawText(start, end, line, column, openLine, openColumn, IsClosed: true, deepest);
            }

            if (c == '{' || (nested && c == open))
            {
                depth++;
                deepest = Math.Max(deepest, depth);
            }
            else if (c == '}' && depth > 0)
            {
                depth--;
            }

            Advance();
        }

        return new TexRawText(start, _end, line, column, openLine, openColumn, IsClosed: false, deepest);
    }

    /// <summary>
    ///     Reads the token at the current index, skipping white space and comments first.
    /// </summary>
    /// <returns>The token.</returns>
    private TexToken Scan()
    {
        SkipSpace();
        if (_index >= _end)
        {
            return new TexToken(TexTokenKind.End, string.Empty, _index, _line, _column);
        }

        var c = _text[_index];
        if (c == '\\')
        {
            return ScanCommand();
        }

        var kind = c switch
        {
            '{' => TexTokenKind.BeginGroup,
            '}' => TexTokenKind.EndGroup,
            '^' => TexTokenKind.Superscript,
            '_' => TexTokenKind.Subscript,
            '&' => TexTokenKind.Ampersand,
            '\'' => TexTokenKind.Prime,
            '~' => TexTokenKind.Tilde,
            '$' => TexTokenKind.Dollar,
            _ => TexTokenKind.Character,
        };
        if (kind != TexTokenKind.Character)
        {
            return Take(kind, 1);
        }

        if (c is >= '0' and <= '9' || (c == '.' && Digit(_index + 1)))
        {
            return Take(TexTokenKind.Number, NumberLength());
        }

        if (char.IsHighSurrogate(c) && _index + 1 < _end && char.IsLowSurrogate(_text[_index + 1]))
        {
            return Take(Rune.IsLetter(new Rune(c, _text[_index + 1])) ? TexTokenKind.Letter : TexTokenKind.Character, 2);
        }

        if (char.IsSurrogate(c) || (char.IsControl(c) && c is not '\t') || c is '\uFFFE' or '\uFFFF')
        {
            return Take(TexTokenKind.Invalid, 1);
        }

        return Take(char.IsLetter(c) ? TexTokenKind.Letter : TexTokenKind.Character, 1);
    }

    /// <summary>
    ///     Takes a token of a length at the current index.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="length">The number of characters.</param>
    /// <returns>The token.</returns>
    private TexToken Take(TexTokenKind kind, int length)
    {
        var (index, line, column) = (_index, _line, _column);
        for (var i = 0; i < length; i++)
        {
            Advance();
        }

        return new TexToken(kind, _text.Substring(index, length), index, line, column);
    }

    /// <summary>
    ///     Reads a control sequence at the current index (a backslash).
    /// </summary>
    /// <returns>The token.</returns>
    private TexToken ScanCommand()
    {
        var (index, line, column) = (_index, _line, _column);
        Advance();
        if (_index >= _end)
        {
            return new TexToken(TexTokenKind.Invalid, "\\", index, line, column);
        }

        var first = _text[_index];
        if (first == '\\')
        {
            Advance();
            return new TexToken(TexTokenKind.RowEnd, "\\\\", index, line, column);
        }

        if (IsAsciiLetter(first))
        {
            var start = _index;
            while (_index < _end && IsAsciiLetter(_text[_index]))
            {
                Advance();
            }

            return new TexToken(TexTokenKind.Command, _text[start.._index], index, line, column);
        }

        // A control symbol: the backslash and one character (a surrogate pair kept whole)
        var length = char.IsHighSurrogate(first) && _index + 1 < _end && char.IsLowSurrogate(_text[_index + 1]) ? 2 : 1;
        var symbol = _text.Substring(_index, length);
        for (var i = 0; i < length; i++)
        {
            Advance();
        }

        return new TexToken(TexTokenKind.Command, symbol, index, line, column);
    }

    /// <summary>
    ///     Measures the number at the current index.
    /// </summary>
    /// <returns>The length of the digits and the optional decimal part.</returns>
    private int NumberLength()
    {
        var i = _index;
        while (Digit(i))
        {
            i++;
        }

        if (i < _end && _text[i] == '.' && Digit(i + 1))
        {
            i++;
            while (Digit(i))
            {
                i++;
            }
        }

        return i - _index;
    }

    /// <summary>
    ///     Decides whether the character at an index is an ASCII digit.
    /// </summary>
    /// <param name="index">The index.</param>
    /// <returns>True for a digit inside the range.</returns>
    private bool Digit(int index) => index < _end && _text[index] is >= '0' and <= '9';

    /// <summary>
    ///     Decides whether a character is an ASCII letter (the letters of a command name).
    /// </summary>
    /// <param name="c">The character.</param>
    /// <returns>True for A to Z and a to z.</returns>
    private static bool IsAsciiLetter(char c) => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z';

    /// <summary>
    ///     Skips white space and comments.
    /// </summary>
    private void SkipSpace()
    {
        while (_index < _end)
        {
            var c = _text[_index];
            if (c is ' ' or '\t' or '\n' or '\r' or '\f')
            {
                Advance();
            }
            else if (c == '%')
            {
                while (_index < _end && _text[_index] is not ('\n' or '\r'))
                {
                    Advance();
                }
            }
            else
            {
                return;
            }
        }
    }

    /// <summary>
    ///     Moves one UTF-16 code unit forward, tracking the line and the column.
    /// </summary>
    private void Advance()
    {
        var c = _text[_index++];
        Step(ref _line, ref _column, c, _index < _end && _text[_index] == '\n');
    }

    /// <summary>
    ///     Moves a line and column position past one character, as <see cref="MathMlLocation"/> counts them.
    /// </summary>
    /// <param name="line">The line, moved when the character ends a line.</param>
    /// <param name="column">The column, moved or reset.</param>
    /// <param name="c">The character that is passed.</param>
    /// <param name="nextIsLineFeed">Whether the next character is a <c>\n</c> (a <c>\r</c> before it is part of its line end).</param>
    public static void Step(ref int line, ref int column, char c, bool nextIsLineFeed)
    {
        if (c == '\n' || (c == '\r' && !nextIsLineFeed))
        {
            line++;
            column = 1;
        }
        else
        {
            column++;
        }
    }
}
