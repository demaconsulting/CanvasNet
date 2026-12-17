### SvgModelFeatures Unit Verification Design

This document describes the unit-level verification strategy for the `SvgModelFeatures` unit.

#### Verification Approach

`SvgModelFeaturesTests.cs` loads small inline documents with `SvgReader` and asserts the exact list of feature codes
`SvgModelFeatures.FindPending` returns: one document per element family, per kind of reference, per font-relative
case, and per difference of meaning, plus documents that must report nothing (ported features only, dangling
references, a reference to the wrong kind, the keyword `none`, `em` without a font property, a math expression with no
font unit). Ordering, distinctness, the null argument, and a 98-level tree complete the unit.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None; the reader is the real unit
- **Isolation**: Each test loads its own documents; no files and no shared state

#### Acceptance Criteria

A unit test run passes when every scenario below passes on every target framework in the CI matrix.

#### Test Scenarios

##### CanvasNetSvg-ModelRenderer-SvgModelFeatures-ElementFamilies: Element Families Are Reported

**Tests**: `SvgModelFeatures_FindPending_PortedFeaturesOnly_ReportsNothing`,
`SvgModelFeatures_FindPending_ElementFamilies_AreReported`, `SvgModelFeatures_FindPending_PositionBinding_IsReported`

Asserts no finding for shapes, a gradient, a pattern, a clip path, a mask, a marker, an image, a nested svg, a symbol
instance, a switch, units without a font, dangling references, and an unknown element without text; asserts `text`
(also nested) and `skipped-text` for a `foreignObject` and an unknown element holding text; asserts `position-bindings`.

##### CanvasNetSvg-ModelRenderer-SvgModelFeatures-ResolvedReferences: Only Resolving Filters Count

**Test**: `SvgModelFeatures_FindPending_ReferencesThatResolve_AreReportedForFilters`

Asserts `filter` (through an inline style) when the reference resolves to a filter, no finding for a filter, a clip
path, or a fill that references an element of the wrong kind, and no finding for a resolving clip path, mask, marker,
or pattern (all ported).

##### CanvasNetSvg-ModelRenderer-SvgModelFeatures-PatternTemplateChain: A Chain That Cannot Be Followed Is Reported

**Test**: `SvgModelFeatures_FindPending_PatternTemplateChain_IsReportedOnlyWhenItCannotBeFollowed`

Asserts no finding for a chain of patterns and for a pattern that only has a title (which the model keeps and counts),
and `pattern-template-chain` for a template that names a group and for a pattern without children that itself had a
dropped element (a `style` or a `metadata`), but none when the dropped element is elsewhere in the document or the
pattern has content or a title.

##### CanvasNetSvg-ModelRenderer-SvgModelFeatures-FontRelativeLengths: Fonts Matter Only When They Can Change A Length

**Test**: `SvgModelFeatures_FindPending_FontRelativeLengths_DependOnTheFont`

Asserts no finding for `em` and `rem` without a font property and for a font property without a font unit, and
`font-relative-lengths` for `em` with `font-size`, for `ex`, for `ch` inside `calc()`, and for `em` with a font family,
and none for a math expression of absolute and viewport units.

##### CanvasNetSvg-ModelRenderer-SvgModelFeatures-DifferencesOfMeaning: Differences Of Meaning Are Kept Apart

**Test**: `SvgModelFeatures_FindPending_KeywordsAndInvalidValues_AreReportedApart`,
`SvgModelFeatures_FindPending_InvalidValueAfterDiagnosticsCap_StillReportsInvalidValues`,
`SvgModelFeatures_FindPending_ManyOtherFindingsWithoutInvalidValue_ReportsNothing`

Asserts `css-wide-keywords` for `inherit` and for `unset` on opacity, for a marker `overflow` and a `marker-end` that
inherit, and for `initial` on `image-rendering`, `invalid-values` for `currentColor`, and nothing for `none`, `initial`
on a reference, `initial` on a marker's `overflow`, `inherit` on the `overflow` of a group and a rectangle (only a
marker reads it), and the markers' `none`. Loads a document with more unknown elements than the findings cap keeps
followed by one invalid value, asserts the report is truncated and holds no invalid-value finding, and asserts the flag
and the `invalid-values` code are still present; a document with the same number of other findings and no invalid value
reports nothing.

##### CanvasNetSvg-ModelRenderer-SvgModelFeatures-Report: The Report Is Stable

**Tests**: `SvgModelFeatures_FindPending_Findings_AreDistinctAndSorted`,
`SvgModelFeatures_FindPending_DeepTree_IsWalkedIteratively`

Asserts that two texts and a filtered rectangle give two sorted codes, a null document is refused, and a text under 98
nested groups is found.
