using DemaConsulting.CanvasNet.MathMl.Tex;

namespace DemaConsulting.CanvasNet.MathMl.Tests.Tex;

/// <summary>
///     Unit tests of <see cref="TexLexer"/>: the tokens of TeX math text, their positions, the raw readers and the cases
///     that must never throw.
/// </summary>
public class TexLexerTests
{
    /// <summary>
    ///     Reads every token of a text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The tokens, without the final end token.</returns>
    private static List<TexToken> Tokens(string text)
    {
        var lexer = new TexLexer(text);
        List<TexToken> tokens = [];
        for (var token = lexer.Next(); token.Kind != TexTokenKind.End; token = lexer.Next())
        {
            tokens.Add(token);
        }

        return tokens;
    }

    /// <summary>
    ///     Validates the kinds and texts of the basic tokens: letters, numbers, groups, scripts, separators and commands.
    /// </summary>
    [Fact]
    public void TexLexer_Next_BasicTokens_HaveKindsAndTexts()
    {
        // Act
        var tokens = Tokens("x^2_{a}&\\\\'~$+\\alpha\\,");

        // Assert
        Assert.Equal(
            [
                (TexTokenKind.Letter, "x"), (TexTokenKind.Superscript, "^"), (TexTokenKind.Number, "2"),
                (TexTokenKind.Subscript, "_"), (TexTokenKind.BeginGroup, "{"), (TexTokenKind.Letter, "a"),
                (TexTokenKind.EndGroup, "}"), (TexTokenKind.Ampersand, "&"), (TexTokenKind.RowEnd, "\\\\"),
                (TexTokenKind.Prime, "'"), (TexTokenKind.Tilde, "~"), (TexTokenKind.Dollar, "$"),
                (TexTokenKind.Character, "+"), (TexTokenKind.Command, "alpha"), (TexTokenKind.Command, ","),
            ],
            tokens.Select(token => (token.Kind, token.Text)));
    }

    /// <summary>
    ///     Validates that a control word takes only letters and a control symbol takes one character.
    /// </summary>
    [Fact]
    public void TexLexer_Next_ControlSequences_SplitAtTheFirstNonLetter()
    {
        // Act
        var tokens = Tokens("\\frac12\\{\\sqrt2\\ x");

        // Assert
        Assert.Equal(
            ["frac", "12", "{", "sqrt", "2", " ", "x"],
            tokens.Select(token => token.Text));
        Assert.Equal(TexTokenKind.Command, tokens[2].Kind);
        Assert.Equal(TexTokenKind.Command, tokens[5].Kind);
    }

    /// <summary>
    ///     Validates the numbers: digits with one decimal part, a leading point, and a point that ends a sentence.
    /// </summary>
    [Fact]
    public void TexLexer_Next_Numbers_TakeOneDecimalPart()
    {
        // Act
        var tokens = Tokens("12.5 .5 1.2.3 7.");

        // Assert
        Assert.Equal(["12.5", ".5", "1.2", ".3", "7", "."], tokens.Select(token => token.Text));
        Assert.Equal(
            [TexTokenKind.Number, TexTokenKind.Number, TexTokenKind.Number, TexTokenKind.Number, TexTokenKind.Number, TexTokenKind.Character],
            tokens.Select(token => token.Kind));
    }

    /// <summary>
    ///     Validates that white space and comments are skipped and a comment ends at the line end.
    /// </summary>
    [Fact]
    public void TexLexer_Next_WhiteSpaceAndComments_AreSkipped()
    {
        // Act
        var tokens = Tokens("a  % ignored \\frac {\n\tb\r\n% c\rc");

        // Assert
        Assert.Equal(["a", "b", "c"], tokens.Select(token => token.Text));
        Assert.Equal((1, 1), (tokens[0].Line, tokens[0].Column));
        Assert.Equal((2, 2), (tokens[1].Line, tokens[1].Column));
        Assert.Equal((4, 1), (tokens[2].Line, tokens[2].Column));
    }

    /// <summary>
    ///     Validates the line and column of tokens after every kind of line end and a tab.
    /// </summary>
    [Theory]
    [InlineData("a\nb", 2, 1)]
    [InlineData("a\r\nb", 2, 1)]
    [InlineData("a\rb", 2, 1)]
    [InlineData("a\tb", 1, 3)]
    [InlineData("a\n\nb", 3, 1)]
    [InlineData("ab", 1, 2)]
    public void TexLexer_Next_Positions_CountLinesAndColumns(string text, int line, int column)
    {
        // Act
        var last = Tokens(text)[^1];

        // Assert
        Assert.Equal((line, column), (last.Line, last.Column));
    }

    /// <summary>
    ///     Validates that a surrogate pair is one token (a letter when it is one), and that the index is the UTF-16 index.
    /// </summary>
    [Fact]
    public void TexLexer_Next_SurrogatePairs_AreOneToken()
    {
        // Act
        var tokens = Tokens("a\U0001D4D0\U0001F600b");

        // Assert
        Assert.Equal(["a", "\U0001D4D0", "\U0001F600", "b"], tokens.Select(token => token.Text));
        Assert.Equal(TexTokenKind.Letter, tokens[1].Kind);
        Assert.Equal(TexTokenKind.Character, tokens[2].Kind);
        Assert.Equal(5, tokens[3].Index);
        Assert.Equal(6, tokens[3].Column);
    }

    /// <summary>
    ///     Validates that characters that cannot be part of an equation are invalid tokens and the lexer goes on.
    /// </summary>
    [Fact]
    public void TexLexer_Next_InvalidCharacters_AreInvalidTokens()
    {
        // Act
        var tokens = Tokens("a\u0001\uD800b\\");

        // Assert
        Assert.Equal(
            [TexTokenKind.Letter, TexTokenKind.Invalid, TexTokenKind.Invalid, TexTokenKind.Letter, TexTokenKind.Invalid],
            tokens.Select(token => token.Kind));
        Assert.Equal("\\", tokens[^1].Text);
    }

    /// <summary>
    ///     Validates that the end token repeats and that a peek does not consume.
    /// </summary>
    [Fact]
    public void TexLexer_Peek_DoesNotConsumeAndEndRepeats()
    {
        // Arrange
        var lexer = new TexLexer("x");

        // Act
        var first = lexer.Peek();
        var second = lexer.Peek();
        var consumed = lexer.Next();
        var end1 = lexer.Next();
        var end2 = lexer.Next();

        // Assert
        Assert.Equal(first, second);
        Assert.Equal(first, consumed);
        Assert.Equal(TexTokenKind.End, end1.Kind);
        Assert.Equal(TexTokenKind.End, end2.Kind);
    }

    /// <summary>
    ///     Validates that the raw group reports the deepest nesting of the braces inside it (escaped braces do not count), for
    ///     a closed group, an unclosed group, and a bracket argument.
    /// </summary>
    [Fact]
    public void TexLexer_ReadRawGroup_ReportsTheDeepestNesting()
    {
        // Arrange
        var closed = new TexLexer("{a{b{c}}{d}} {e}");
        var escaped = new TexLexer("{a\\{\\{b\\}}");
        var unclosed = new TexLexer("{a{b{c");
        var bracket = new TexLexer("[a{b{c}}]");

        // Act
        var closedDepth = closed.ReadRawGroup()!.Value.MaxDepth;
        var escapedDepth = escaped.ReadRawGroup()!.Value.MaxDepth;
        var unclosedGroup = unclosed.ReadRawGroup()!.Value;
        var bracketDepth = bracket.ReadOptionalBracket()!.Value.MaxDepth;

        // Assert
        Assert.Equal(2, closedDepth);
        Assert.Equal(0, escapedDepth);
        Assert.False(unclosedGroup.IsClosed);
        Assert.Equal(2, unclosedGroup.MaxDepth);
        Assert.Equal(2, bracketDepth);
    }

    /// <summary>
    ///     Validates the raw group: its content, nesting, escaped braces, and its position.
    /// </summary>
    [Fact]
    public void TexLexer_ReadRawGroup_ReadsNestedContentVerbatim()
    {
        // Arrange
        var lexer = new TexLexer("  {a {b} \\} c} d");

        // Act
        var raw = lexer.ReadRawGroup();
        var next = lexer.Next();

        // Assert
        Assert.NotNull(raw);
        Assert.True(raw.Value.IsClosed);
        Assert.Equal("a {b} \\} c", lexer.Slice(raw.Value.Start, raw.Value.End));
        Assert.Equal((1, 4), (raw.Value.Line, raw.Value.Column));
        Assert.Equal((1, 3), (raw.Value.OpenLine, raw.Value.OpenColumn));
        Assert.Equal("d", next.Text);
    }

    /// <summary>
    ///     Validates that a raw group that is not there consumes nothing, and one that is not closed takes the rest.
    /// </summary>
    [Fact]
    public void TexLexer_ReadRawGroup_MissingOrUnclosed_IsReported()
    {
        // Arrange
        var missing = new TexLexer("x{a}");
        var unclosed = new TexLexer("{abc");

        // Act
        var none = missing.ReadRawGroup();
        var open = unclosed.ReadRawGroup();

        // Assert
        Assert.Null(none);
        Assert.Equal("x", missing.Next().Text);
        Assert.NotNull(open);
        Assert.False(open.Value.IsClosed);
        Assert.Equal(TexTokenKind.End, unclosed.Next().Kind);
    }

    /// <summary>
    ///     Validates the optional bracket argument: groups inside it may hold a closing bracket.
    /// </summary>
    [Fact]
    public void TexLexer_ReadOptionalBracket_SkipsBracketsInsideGroups()
    {
        // Arrange
        var lexer = new TexLexer("[a{]}b] x");

        // Act
        var raw = lexer.ReadOptionalBracket();

        // Assert
        Assert.NotNull(raw);
        Assert.True(raw.Value.IsClosed);
        Assert.Equal("a{]}b", lexer.Slice(raw.Value.Start, raw.Value.End));
        Assert.Equal("x", lexer.Next().Text);
        Assert.Null(new TexLexer("x[").ReadOptionalBracket());
        Assert.False(new TexLexer("[a").ReadOptionalBracket()!.Value.IsClosed);
    }

    /// <summary>
    ///     Validates that rewinding a number leaves its first digit consumed.
    /// </summary>
    [Fact]
    public void TexLexer_Rewind_KeepsTheFirstCharactersConsumed()
    {
        // Arrange
        var lexer = new TexLexer("12x");
        var number = lexer.Next();

        // Act
        lexer.Rewind(number, 1);
        var next = lexer.Next();

        // Assert
        Assert.Equal("2", next.Text);
        Assert.Equal((1, 2), (next.Line, next.Column));
    }

    /// <summary>
    ///     Validates that a lexer over a range reads only the range, with the position it is given.
    /// </summary>
    [Fact]
    public void TexLexer_Range_ReadsOnlyTheRangeWithItsPosition()
    {
        // Arrange
        var lexer = new TexLexer("ab cd ef", 3, 5, 7, 20);

        // Act
        var tokens = new List<TexToken> { lexer.Next(), lexer.Next(), lexer.Next() };

        // Assert
        Assert.Equal(["c", "d"], tokens.Take(2).Select(token => token.Text));
        Assert.Equal((7, 20), (tokens[0].Line, tokens[0].Column));
        Assert.Equal((7, 21), (tokens[1].Line, tokens[1].Column));
        Assert.Equal(TexTokenKind.End, tokens[2].Kind);
    }

    /// <summary>
    ///     Validates that the lexer never throws on any character, whatever the text.
    /// </summary>
    [Fact]
    public void TexLexer_Next_AnyCharacter_NeverThrows()
    {
        // Arrange
        var random = new Random(20261223);
        var alphabet = "\\{}^_&'~$%#[]()abc xyz019.\n\r\t\u0000\u00E9\uD83D\uDE00\uD800\uDC00\u2211";

        // Act and Assert
        for (var round = 0; round < 500; round++)
        {
            var text = new string([.. Enumerable.Range(0, random.Next(0, 40)).Select(_ => alphabet[random.Next(alphabet.Length)])]);
            var tokens = Tokens(text);
            Assert.All(tokens, token => Assert.True(token.Index >= 0 && token.Index < text.Length));
            Assert.True(tokens.Zip(tokens.Skip(1)).All(pair => pair.First.Index < pair.Second.Index));
        }
    }
}
