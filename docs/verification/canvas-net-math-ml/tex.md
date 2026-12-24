## Tex Subsystem Verification Design

This document describes the subsystem-level verification strategy for the `Tex` subsystem of CanvasNetMathMl (namespace
`DemaConsulting.CanvasNet.MathMl.Tex`): the `TexLexer`, `TexSymbols`, and `TexParser` units working together as
`MathMlDocument.ParseTex` uses them, followed by the layout.

### Verification Approach

The subsystem is verified through the public API, from TeX text to the picture: the golden corpus draws each of more
than one hundred TeX equations (`Fixtures/tex/corpus.txt`) and the MathML that is written beside it by hand and requires
the same SVG text, size, and baseline, with no report in strict mode; the Pandoc oracle
(`Fixtures/tex/pandoc/oracle.txt`, see below) compares the structure and the size of the equations with the MathML that
Pandoc's texmath writes for the same text; API tests measure, render, and export TeX documents;
error tests assert the code, the line and column, and the hint of malformed text and the reports of unsupported
constructs; limit tests feed hostile text; and a seeded mutation fuzzer and a random-text fuzzer prove that only the
documented exceptions ever occur. The hand-written MathML is never generated from the parser, and the corpus is parity
evidence with the MathML reader only: parity with Pandoc is shown by the oracle. All units are used as is;
no mocking is required. Subsystem tests reside in `MathMlTexTests.cs`, `MathMlTexTests.Corpus.cs`,
`MathMlTexTests.Oracle.cs`, and `MathMlTexHardeningTests.cs` within the `DemaConsulting.CanvasNet.MathMl.Tests` project.

### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None required
- **Isolation**: Pure functions of in-memory text; the corpus file is copied beside the test assembly; the tests never
  use the clock (the fuzzers use fixed seeds)

### Acceptance Criteria

A subsystem-level test run passes when every scenario below passes without an exception beyond those explicitly
asserted. An SVG text, a size, a baseline, a code, a location, a report, or an exception type that differs from the
expected one constitutes a failure.

### Subsystem-Level Test Scenarios

#### CanvasNetMathMl-Tex-Reading And Constructs: The Golden Corpus

**Tests**: `MathMlTexTests.MathMlTex_Corpus_DrawsTheSameAsHandWrittenMathMl`,
`MathMlTexTests.MathMlTex_Corpus_CoversTheRequestedConstructs`

For every entry of the corpus, parses the TeX text with its display mode and the MathML written by hand, and asserts the
same SVG text, the same size and baseline, the size of the raster render, the same display mode, and no warning and no
unsupported report in strict mode. A second test asserts that the corpus holds at least one hundred entries and that it
covers the matrix of constructs of the requirement: the explicit commands (fractions, radicals, scripts, limits and
nolimits, accents, delimiters, escapes) and every member of the families that the symbol tables declare (each
environment, accent, brace, space, font command, font switch, text command, delimiter size, and named function, found
as the command in the TeX text of some entry), so that a construct cannot lose its coverage while the test stays green.

#### CanvasNetMathMl-Tex-PandocParity: The Pandoc Oracle

**Tests**: `MathMlTexTests.MathMlTex_PandocOracle_TreeEqualsTheTreeOfPandoc`,
`MathMlTexTests.MathMlTex_PandocOracle_RenderedSize_IsTheSizeOfThePandocMathMl`,
`MathMlTexTests.MathMlTex_PandocOracle_Fixture_RecordsTheGeneratorAndCoversTheAreas`

`Fixtures/tex/pandoc/oracle.txt` holds the TeX text of seventy-five equations (fractions, radicals, scripts, named
functions, large operators with limits in both display modes, relations and operators, the spaces and the text spacing,
delimiters, accents, and the matrix, cases, and aligned environments) with the MathML that real Pandoc wrote for each. It
is generated at authoring time by `Fixtures/tex/pandoc/generate-oracle.ps1` (the Pandoc version is in the header of the
file) and is never produced by CanvasNet or by the tests; the README beside it records the normalization. The first test
reads the Pandoc MathML with the MathML reader and the TeX text with the TeX reader and requires the two trees to be
equal once normalized (the `semantics` wrapper, the function application sign, single rows, the style of cells, the
spelling of the form and spacing attributes, the mathematical alphanumeric characters, the choice of an accent glyph, and
the limits that follow the display mode); the second requires the same size and baseline at a font size of 20. The
differences that remain are listed in the test with the reason and the exact tree or size of both sides (the width of the
control space, the thin space after a function name, the accent attribute, the column spacing of matrices and aligned
equations, and an upright partial differential), so that a difference cannot appear or change without the table
changing with it. The third test asserts that the oracle names its generator, covers the areas above, and has no table
entry for an equation that is not in it.

#### CanvasNetMathMl-Tex-Reading: Sizes, Baselines, And Display Modes

**Tests**: `MathMlTexTests.MathMlTex_RenderSvg_SizeAndBaseline_EqualMeasureAndRaster`,
`MathMlTexTests.MathMlTex_Measure_BlockVersusInline_ChangesTheLimitsAndTheOptionOverrides`,
`MathMlTexTests.MathMlTex_Measure_Structure_HasTheExpectedSizes`

Asserts that the SVG picture of a TeX equation has the size and the baseline of its measure and the size of its raster
render, and that the ascent and the descent add up to the height; that a display equation lays out its limits above and
below (taller) and an inline one as scripts, and that the render option overrides the display mode; and that a
superscript, a fraction, a stretched delimiter, and a third column change the picture as TeX does.

#### CanvasNetMathMl-Tex-Reading: Determinism

**Tests**: `MathMlTexTests.MathMlTex_RenderSvg_IsDeterministicAcrossCultureAndThreads`

Draws one equation, under the Turkish culture, and from eight threads on one shared document, and asserts the same SVG
text each time.

#### CanvasNetMathMl-Tex-Symbols: The Math Font

**Tests**: `MathMlTexTests.MathMlTex_RenderSvg_DrawsTheEquationAsTextInTheMathFont`

Asserts that the SVG of a TeX equation names the Noto Sans Math font and holds the italic characters of its letters.

#### CanvasNetMathMl-Tex-Diagnostics: Malformed Text, Unsupported Commands, And Strict Mode

**Tests**: `MathMlTexTests.MathMlTex_ParseTex_MalformedText_ThrowsLocatedSyntaxException`,
`MathMlTexTests.MathMlTex_Measure_UnknownCommand_IsDrawnAndReportedOnce`,
`MathMlTexTests.MathMlTex_RenderSvg_StrictMode_ThrowsForUnsupportedCommands`,
`MathMlTexTests.MathMlTex_RenderSvg_AcceptedNoOps_DrawStrictly`,
`MathMlTexTests.MathMlTex_Measure_ManyUnsupportedCommands_AreCapped`

Asserts the code, the source name, the line, the column, and the hint of malformed text; that an unknown command is
drawn (wider than the text without it), delivered once per call to the unsupported handler at its location, and an
exception in strict mode for an unknown command, an unknown environment, `\!`, and an unknown command inside text; that
the labels, equation numbers, escapes, and spaces draw strictly with no report; and that the reports are capped by the
diagnostics limit with the standard notice.

#### CanvasNetMathMl-Tex-Limits: Hostile Text

**Tests**: `MathMlTexTests.MathMlTex_ParseTex_TextOverTheLimit_ThrowsInvalidData`,
`MathMlTexTests.MathMlTex_ParseTex_HostileInput_FailsWithTheLimitErrors`,
`TexParserTests.TexParser_Parse_RawArgumentBraces_AreChargedToTheNestingLimit`,
`MathMlTexHardeningTests.MathMlTexHardening_MutatedCorpus_ThrowsOnlyDocumentedExceptions`,
`MathMlTexHardeningTests.MathMlTexHardening_RandomText_ThrowsOnlyDocumentedExceptions`,
`MathMlTexHardeningTests.MathMlTexHardening_LargeInputs_StayWithinTheLimits`

Asserts the invalid-data exception for a text over the size limit, the located limit errors for deep nesting (also for
the braces inside the argument of `\text`, `\label`, and `\operatorname`, which are charged to the same limit), two
hundred thousand tokens, and a table over the cell limit; that a seeded mutation of every corpus entry (truncation,
deletion, insertion of TeX fragments, duplication, character flips) and seeded random text only ever produce a document
or the documented exceptions, each syntax error with the TeX or the limit code, a location in the TeX text, and a hint,
and that every readable text measures and exports with the same size; and that a table at the cell limit reads and one
beyond it does not, and a long equation exceeds a small layout budget with the documented limit error.
