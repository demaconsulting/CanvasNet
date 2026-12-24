### TexLexer Unit Verification Design

This document describes the unit-level verification strategy for the `TexLexer` unit in the
`DemaConsulting.CanvasNet.MathMl.Tex` namespace.

#### Verification Approach

The unit is verified by constructing a `TexLexer` over small texts, reading its tokens, and asserting their kinds,
texts, indexes, lines, and columns, with the test assembly's `InternalsVisibleTo` access. Nothing is mocked; the lexer
has no dependency to replace. Unit tests reside in `Tex/TexLexerTests.cs`.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None required
- **Isolation**: In-memory text; no files, threads, or shared state; the robustness test uses a fixed seed

#### Acceptance Criteria

A unit-level test run passes when every scenario below passes. A token, a position, or a raw range that differs from the
expected one constitutes a failure.

#### Unit-Level Test Scenarios

##### CanvasNetMathMl-Tex-TexLexer-Tokens: The Tokens

**Tests**: `TexLexerTests.TexLexer_Next_BasicTokens_HaveKindsAndTexts`,
`TexLexerTests.TexLexer_Next_ControlSequences_SplitAtTheFirstNonLetter`,
`TexLexerTests.TexLexer_Next_Numbers_TakeOneDecimalPart`,
`TexLexerTests.TexLexer_Next_WhiteSpaceAndComments_AreSkipped`,
`TexLexerTests.TexLexer_Next_SurrogatePairs_AreOneToken`,
`TexLexerTests.TexLexer_Next_InvalidCharacters_AreInvalidTokens`,
`TexLexerTests.TexLexer_Peek_DoesNotConsumeAndEndRepeats`

Asserts the kinds and texts of letters, digits, groups, scripts, separators, primes, the tilde, the dollar sign, control
words, and control symbols; that a control word ends at the first non-letter; that a number takes one decimal part and a
leading point; that white space and comments (to the three kinds of line end) are skipped; that a surrogate pair is one
token and a letter outside the basic plane is a letter; that control characters, unpaired surrogates, and a final
backslash are invalid tokens; and that a peek does not consume and the end token repeats.

##### CanvasNetMathMl-Tex-TexLexer-Positions: Lines And Columns

**Tests**: `TexLexerTests.TexLexer_Next_Positions_CountLinesAndColumns`,
`TexLexerTests.TexLexer_Range_ReadsOnlyTheRangeWithItsPosition`,
`TexLexerTests.TexLexer_Rewind_KeepsTheFirstCharactersConsumed`

Asserts the line and column after a line feed, a carriage return and line feed, a lone carriage return, a tab, and two
line feeds; that a lexer over a range reads only the range and starts at the position it is given; and that rewinding a
number keeps its first digit consumed at the right column.

##### CanvasNetMathMl-Tex-TexLexer-RawText: Raw Groups And Brackets

**Tests**: `TexLexerTests.TexLexer_ReadRawGroup_ReadsNestedContentVerbatim`,
`TexLexerTests.TexLexer_ReadRawGroup_ReportsTheDeepestNesting`,
`TexLexerTests.TexLexer_ReadRawGroup_MissingOrUnclosed_IsReported`,
`TexLexerTests.TexLexer_ReadOptionalBracket_SkipsBracketsInsideGroups`

Asserts the content, the position, and the opening position of a nested group with an escaped brace; that the deepest
nesting of the braces inside a closed group, an unclosed group, and a bracket argument is reported (an escaped brace
does not count); that a missing group consumes nothing and an unclosed group takes the rest and reports it; and that a
bracket argument skips brackets inside groups and reports a missing or unclosed one.

##### CanvasNetMathMl-Tex-TexLexer-NeverThrows: Any Text

**Tests**: `TexLexerTests.TexLexer_Next_AnyCharacter_NeverThrows`

Reads five hundred seeded random texts over an alphabet of TeX characters, controls, surrogates, and non-ASCII
characters, and asserts that no exception occurs and the token indexes are inside the text and strictly increasing.
