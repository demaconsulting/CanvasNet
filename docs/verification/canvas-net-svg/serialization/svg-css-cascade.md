### SvgCssCascade Unit Verification Design

This document describes the unit-level verification strategy for the `SvgCssCascade` unit.

#### Verification Approach

`SvgCssCascadeTests.cs` loads short documents that carry a `style` element and asserts the resolved fills, strokes, and
opacities of the elements (the cascade is exercised through the reader, which feeds it the arena), and calls the static
`ParseDeclarations` directly. The budget tests build style sheets of 2,001 rules, 65 selectors, 16 and 17 segment
chains, and a selector that forces the exhaustive ancestor search, and assert on the limit error or on which element is
styled. No test measures time.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None
- **Isolation**: Each test builds its own document

#### Acceptance Criteria

A unit test run passes when every scenario below passes on every target framework in the CI matrix.

#### Test Scenarios

##### CanvasNetSvg-Serialization-SvgCssCascade-CascadePrecedence: The Right Declaration Wins

**Tests**: `SvgCssCascade_Cascade_AttributeThenSheetThenInline`, `SvgCssCascade_Cascade_SpecificityThenSourceOrder`,
`SvgCssCascade_Cascade_SheetAfterContentAndSeveralSheets_Apply`

Asserts that a sheet beats an attribute and an inline style beats a sheet; that an id beats a class, a class beats a
type, and the later of two classes wins; that a sheet placed after the content, and a second sheet, both apply.

##### CanvasNetSvg-Serialization-SvgCssCascade-SelectorDialect: The Supported Dialect Matches

**Tests**: `SvgCssCascade_Selectors_CombinatorsCompoundsAndLists_Match`,
`SvgCssCascade_Selectors_Unsupported_AreDroppedIndividually`,
`SvgCssCascade_Stylesheet_AtRulesCommentsImportantAndType`, `SvgCssCascade_Stylesheet_UnterminatedRule_EndsSheet`,
`SvgCssCascade_Stylesheet_UnterminatedRule_ResumesAtNextSelector`,
`SvgCssCascade_Stylesheet_NestedBlock_EndsAtTheBalancingBrace`,
`SvgReader_Read_MediaRule_IsEvaluatedForTheStaticRendering`, `SvgReader_Read_MediaRule_UsesTheSizeOfTheDocument`,
`SvgReader_Read_NestedMediaRules_ApplyInSourceOrder`, `SvgReader_Read_MediaQueryThatIsNotEvaluated_IsReported`,
`SvgReader_Read_AtRulesThatAreNotApplied_AreReportedOncePerKind`

Asserts descendant and child combinators match and do not match as CSS defines, compounds, lists, and the universal
selector; asserts a pseudo-class, an attribute test, and a sibling combinator drop only their selector; asserts an
`@import`, an `@media` block, comments, an important flag, a non-CSS `type`, and an unterminated rule are handled; and,
in `SvgRootAndStyleRuleTests`, that an `@media` rule applies exactly when its query matches the static rendering, with
the sizes, nesting, and findings of the reader verification.

##### CanvasNetSvg-Serialization-SvgCssCascade-Declarations: Declaration Text Degrades

**Test**: `SvgCssCascade_ParseDeclarations_NormalizesAndSkipsMalformed`

Parses a declaration list with mixed case, an important flag, a semicolon inside `url()`, a comment, and entries
without a name or a value, and asserts the four surviving declarations.

##### CanvasNetSvg-Serialization-SvgCssCascade-Budgets: Style Limits Are Exact

**Tests**: `SvgCssCascade_Budgets_RuleCount_AcceptsLimitAndRejectsOneMore`,
`SvgCssCascade_Budgets_SelectorAndSegmentCaps_DropTheExcess`,
`SvgCssCascade_Budgets_MatchWork_ExceededThrowsInvalidData`, `SvgCssCascade_ParseDeclarations_OverCap_KeepsFirstOnes`

Asserts 2,000 rules load and 2,001 fail with the rule message; asserts the 64th selector applies and the 65th does not,
and a 16-segment chain matches and a 17-segment chain does not; asserts the work message for a failing 16-segment
selector over 90 nested groups; asserts a body of 296 declarations keeps the first 256.
