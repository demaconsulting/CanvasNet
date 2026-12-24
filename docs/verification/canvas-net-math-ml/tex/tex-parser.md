### TexParser Unit Verification Design

This document describes the unit-level verification strategy for the `TexParser` unit in the
`DemaConsulting.CanvasNet.MathMl.Tex` namespace.

#### Verification Approach

The unit is verified by calling `TexParser.Parse` with the test assembly's `InternalsVisibleTo` access and asserting the
equation tree it returns (written as a compact tree of names, texts, and attributes), its root, its locations, its
pending reports, and the exceptions it throws, for one construct per case. The drawings of the same constructs are
verified against hand-written MathML at the subsystem level. Nothing is mocked. Unit tests reside in
`Tex/TexParserTests.cs`.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None required
- **Isolation**: Pure functions of in-memory text; one test runs the parser on a thread of a small stack

#### Acceptance Criteria

A unit-level test run passes when every scenario below passes. A tree, an attribute, a location, a report, a code, or an
exception that differs from the expected one constitutes a failure.

#### Unit-Level Test Scenarios

##### CanvasNetMathMl-Tex-TexParser-Structure And Symbols And Delimiters And Environments: The Shape Of Each Construct

**Tests**: `TexParserTests.TexParser_Parse_Constructs_HaveTheShape`

Asserts the tree of about one hundred and thirty texts: scripts, primes, fractions, radicals, limits, accents, symbols
and operators, named functions with the invisible application, delimiters and their sizes, the style commands, the
no-op commands, and the environments (matrices with their fences, cases, aligned, ragged and empty rows, a nested
environment, and substack).

##### CanvasNetMathMl-Tex-TexParser-FontsAndText: Variants And Text

**Tests**: `TexParserTests.TexParser_Parse_FontsAndText_HaveTheAttributedShape`,
`MathMlTexTests.MathMlTex_PandocOracle_TreeEqualsTheTreeOfPandoc`,
`MathMlTexTests.MathMlTex_PandocOracle_RenderedSize_IsTheSizeOfThePandocMathMl`

Asserts the mathvariant of the letters, digits, and symbols inside a font command, a nested font command, and a font
switch (and not outside), the text with its escapes, spaces, braces, math between dollar signs, and the styled text
commands; that a space at either end of a run of text is an `mspace` of one third of an em (and not a space character of
the token); and, against the MathML that Pandoc writes (see the Tex subsystem verification), the same structure and the
same size for text between and around math.

##### CanvasNetMathMl-Tex-TexParser-Environments: The Attributes Of The Tables

**Tests**: `TexParserTests.TexParser_Parse_TableAttributes_AreSet`

Asserts the column alignment of cases, aligned equations, and arrays, the column spacing of aligned equations, the
column rules and the frame of arrays, the row lines of an array, and the display style of gathered equations.

##### CanvasNetMathMl-Tex-TexParser-Root: The Root

**Tests**: `TexParserTests.TexParser_Parse_Root_HasDisplayAnnotationCountAndLocations`

Asserts the display attribute for both modes, the annotation holding the TeX text, the element count, and the locations
(line, column, and source name) of the root and of a fraction on the second line.

##### CanvasNetMathMl-Tex-TexParser-SyntaxErrors: Malformed Text

**Tests**: `TexParserTests.TexParser_Parse_MalformedText_ThrowsLocatedSyntaxException`,
`TexParserTests.TexParser_Parse_InvalidCharacters_ThrowLocatedSyntaxException`

Asserts, for about forty malformed texts and five invalid characters, the exception type, the TeX code, the exact line
and column, a fragment of the message, a hint, and the message prefix with the source name, line, and column.

##### CanvasNetMathMl-Tex-TexParser-Unsupported: Unknown Commands And Environments

**Tests**: `TexParserTests.TexParser_Parse_UnknownCommand_IsAnErrorMarkerAndAPendingReport`,
`TexParserTests.TexParser_Parse_UnsupportedConstructs_AreReported`,
`TexParserTests.TexParser_Parse_UnknownEnvironment_IsSkippedToItsEnd`,
`TexParserTests.TexParser_Parse_ManyReports_AreCappedWithOneNotice`

Asserts the error marker that shows the command, the single pending report with its code, location, message, and hint,
the number of reports for each unsupported construct and none for the accepted no-ops, the skipping of an unknown
environment to its own end across a nested one of the same name, and the cap of the reports with one suppression notice.

##### CanvasNetMathMl-Tex-TexParser-Limits: Limits And The Stack

**Tests**: `TexParserTests.TexParser_Parse_Limits_AreLocatedLimitErrors`,
`TexParserTests.TexParser_Parse_RawArgumentBraces_AreChargedToTheNestingLimit`,
`TexParserTests.TexParser_Parse_VeryDeepNesting_FailsWithTheLimitError`,
`TexParserTests.TexParser_Parse_SmallStack_NeverOverflows`

Asserts the located limit error naming each property for the nesting of groups, of arguments, of delimiters, and of
scripts, the elements, a token, a run of primes, and the table cells; that the braces inside the raw argument of a text
command, a label, an operator name, an environment name or column specification, and an optional argument are charged to
the nesting limit (a small configured limit refuses them, and with the default limit the deepest nesting that is allowed
parses while one level more is the located error at the opening brace); the error for a nesting at the highest allowed
limit; and that a nesting on a thread of a small stack ends in the limit error or a result, never in a crash.

##### CanvasNetMathMl-Tex-TexParser-Determinism: Purity

**Tests**: `TexParserTests.TexParser_Parse_SameText_GivesTheSameTree`,
`TexParserTests.TexParser_Parse_NullArguments_AreRejected`

Asserts the same tree, element count, and reports for the same text, and the rejection of a null text and null limits.
