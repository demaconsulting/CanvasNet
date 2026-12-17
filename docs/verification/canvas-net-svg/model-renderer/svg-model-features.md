### SvgModelFeatures Unit Verification Design

This document describes the unit-level verification strategy for the `SvgModelFeatures` unit.

#### Verification Approach

`SvgModelFeaturesTests.cs` loads small inline documents with `SvgReader` and asserts the exact list of feature codes
`SvgModelFeatures.FindPending` returns: one document per element family, per kind of reference, per compliance
difference, plus documents that must report nothing (ported features only, text, filters, position bindings,
font-relative lengths, dangling references, the keyword `none`). Ordering, distinctness, the null argument, and a
98-level tree complete the unit.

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
`SvgModelFeatures_FindPending_TextFiltersAndSkippedContent_AreNotReported`,
`SvgModelFeatures_FindPending_PositionBinding_IsNotReported`

Asserts no finding for shapes, a gradient, a pattern, a clip path, a mask, a marker, an image, a nested svg, a use of a
group, a switch, units without a font, dangling references, and an unknown element without text; asserts no finding for
text (also nested), for a `foreignObject` and an unknown element holding text, and for a position binding.

##### CanvasNetSvg-ModelRenderer-SvgModelFeatures-ResolvedReferences: No Reference Is Reported

**Test**: `SvgModelFeatures_FindPending_TextFiltersAndSkippedContent_AreNotReported`

Asserts no finding for a filter, a clip path, a mask, a marker, or a pattern that resolves, and none for a dangling
reference or a reference to the wrong kind.

##### CanvasNetSvg-ModelRenderer-SvgModelFeatures-PatternTemplateChain: A Chain That Cannot Be Followed Is Reported

**Test**: `SvgModelFeatures_FindPending_PatternTemplateChain_IsReportedOnlyWhenItCannotBeFollowed`

Asserts no finding for a chain of patterns and for a pattern that only has a title (which the model keeps and counts),
and `pattern-template-chain` for a template that names a group and for a pattern without children that itself had a
dropped element (a `style` or a `metadata`), but none when the dropped element is elsewhere in the document or the
pattern has content or a title.

##### CanvasNetSvg-ModelRenderer-SvgModelFeatures-FontRelativeLengths: Font-Relative Lengths Are Not Reported

**Test**: `SvgModelFeatures_FindPending_FontRelativeLengths_AreNotReported`

Asserts no finding for `em`, `rem`, `ex`, and `ch` with and without a font property, also inside `calc()`.

##### CanvasNetSvg-ModelRenderer-SvgModelFeatures-DifferencesOfMeaning: Differences Of Meaning Are Kept Apart

**Test**: `SvgModelFeatures_FindPending_KeywordsAndInvalidValues_AreReportedApart`,
`SvgModelFeatures_FindPending_DifferingSemantics_AreReportedApart`,
`SvgModelFeatures_FindPending_InvalidValueAfterDiagnosticsCap_StillReportsInvalidValues`,
`SvgModelFeatures_FindPending_ManyOtherFindingsWithoutInvalidValue_ReportsNothing`

Asserts `css-wide-keywords` for `inherit` and for `unset` on opacity, for a `marker-end` that inherits, and for
`initial` on `image-rendering` and `text-anchor`, `invalid-values` for an unparsable paint, and nothing for `none`,
`initial` on a reference, `initial` and `inherit` on the `overflow` of a marker (both renderers agree), `inherit` on the
`overflow` of a group and a rectangle, and the markers' `none`. Asserts `differing-semantics` for the children a filter
drops, a flood or lighting color set by a style sheet, and a fractional font-weight, and nothing for a line-height
attribute. Loads a document with more unknown elements than the findings cap keeps followed by one invalid value,
asserts the report is truncated and holds no invalid-value finding, and asserts the flag and the `invalid-values` code
are still present; a document with the same number of other findings and no invalid value reports nothing.

##### CanvasNetSvg-ModelRenderer-SvgModelFeatures-ComplianceDifferences: Compliance Differences Have Their Own Codes

**Test**: `SvgModelFeatures_FindPending_ComplianceDifferences_AreReportedUnderTheirOwnCode`

Asserts one code per case of the compliance table and a neighbor that is no difference: `current-color` for a paint
keyword, for the `color` property, for a fallback, and for a stop color; `display`; `content-inheritance` for a marker
under a styled group and for a pattern with a style of its own, but not for a marker with a style of its own;
`clip-rule-inheritance`; `orient-units` for `1rad` but not for `45`; `image-href-url` for a data URI with a leading
space; `image-rendering-keywords`; `symbol-instance` for a `symbol`; and `template-attributes` for a gradient
and a pattern whose template specifies an attribute, but not for a template that specifies none or for a cycle of
templates with none.

##### CanvasNetSvg-ModelRenderer-SvgModelFeatures-Occurrences: A Finding Is Tied To Its Owner

**Test**: `SvgModelFeatures_FindPending_UnrelatedFindings_DoNotFlagOtherNodes`

Asserts that an invalid value elsewhere does not flag an empty pattern whose chain is followed, that a dropped element
elsewhere does not flag it while one inside the pattern does, that a clean document counts no occurrence, that three
owners count three, and that a null document is refused.

##### CanvasNetSvg-ModelRenderer-SvgModelFeatures-Report: The Report Is Stable

**Tests**: `SvgModelFeatures_FindPending_Findings_AreDistinctAndSorted`,
`SvgModelFeatures_FindPending_DeepTree_IsWalkedIteratively`

Asserts that two texts and a filtered rectangle give two sorted codes, a null document is refused, and a text under 98
nested groups is found.
