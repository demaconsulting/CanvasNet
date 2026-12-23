### TexSymbols Unit Verification Design

This document describes the unit-level verification strategy for the `TexSymbols` unit in the
`DemaConsulting.CanvasNet.MathMl.Tex` namespace.

#### Verification Approach

The unit is verified by calling its lookups and enumerations with the test assembly's `InternalsVisibleTo` access and
asserting the tables, and by checking every code point the tables can draw against the Noto Sans Math font through the
internal math font, and every command through a real measure of the equations the parser makes of them. Nothing is
mocked. Unit tests reside in `Tex/TexSymbolsTests.cs`.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None required
- **Isolation**: Immutable tables and the bundled font; no files, threads, or shared state

#### Acceptance Criteria

A unit-level test run passes when every scenario below passes. A missing command, a wrong class or text, or a code point
without a glyph in the math font constitutes a failure.

#### Unit-Level Test Scenarios

##### CanvasNetMathMl-Tex-TexSymbols-Tables: Completeness And Integrity

**Tests**: `TexSymbolsTests.TexSymbols_TryGetSymbol_Greek_IsComplete`,
`TexSymbolsTests.TexSymbols_TryGetSymbol_PromisedCommands_ArePresent`,
`TexSymbolsTests.TexSymbols_TryGetSymbol_Classes_AreAsTexSetsThem`,
`TexSymbolsTests.TexSymbols_TryGetSymbol_Functions_AreTheirNames`,
`TexSymbolsTests.TexSymbols_Tables_AreWellFormedAndDisjoint`

Asserts every lower- and upper-case Greek command with the upper-case ones upright, every promised command of the
feature in its table, the class of representative symbols (large operators, integrals, functions, binary operators,
relations, arrows, delimiters, ordinary symbols, dots), the text of the functions (with the spaced names of the limit
functions), and that every symbol name is ASCII letters with a non-empty text and appears in no other table that the
parser looks up first.

##### CanvasNetMathMl-Tex-TexSymbols-GlyphCoverage: The Math Font

**Tests**: `TexSymbolsTests.TexSymbols_CodePoints_AllHaveAGlyphInTheMathFont`,
`TexSymbolsTests.TexSymbols_AllCommands_DrawWithoutMissingGlyphs`

Asserts that every code point of the tables resolves to a glyph of the math font itself, and that equations of every
symbol, accent, brace, and font command measure with no missing-glyph report.

##### CanvasNetMathMl-Tex-TexSymbols-Lookups: Sizes, Delimiters, Accents, Environments

**Tests**: `TexSymbolsTests.TexSymbols_TryGetSize_Sizes_AreRecognized`,
`TexSymbolsTests.TexSymbols_TryGetDelimiter_RecognizesDelimitersOnly`,
`TexSymbolsTests.TexSymbols_TryGetAccent_WideAndUnderFlags_AreSet`,
`TexSymbolsTests.TexSymbols_TryGetEnvironment_FencesAndKinds_AreSet`,
`TexSymbolsTests.TexSymbols_TightCharactersAndNegations_AreRecognized`

Asserts the sizes and sides of the big commands and that a longer command or a bare side letter is not one; the
delimiters as characters, commands, and the null delimiter and that a letter, another command, and the end are not; the
wide and under flags of the accents and braces; the fences and kinds of the environments and an unknown name; and the
tight characters and the negations.
