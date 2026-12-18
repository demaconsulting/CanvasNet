## ModelRenderer Subsystem Verification Design

This document describes the subsystem-level verification strategy for the `ModelRenderer` subsystem (the
`SvgModelRenderer` and `SvgModelFeatures` units).

### Verification Approach

The subsystem is verified in three ways: spec-conformance tests, a dual-path parity harness that compares the one
renderer with the retired element-tree walker, and golden baselines.

**Spec-conformance tests** (`SvgSpecConformanceTests.cs`). Each test of the compliance table below renders a small
document through the public `SvgCodec` API and asserts pixels that follow from the specification (SVG 2, CSS Cascade 4,
CSS Values 4, CSS Color 4, CSS Masking 1, Filter Effects 1, the URL Standard) and from what Chromium and Firefox do,
never from what the element renderer did. `SvgSingleRendererGuardTests.cs` proves that production code cannot reach the
walker: it walks the IL of every method of the Svg assembly and fails when any method other than the test-only entry
point calls it.

**Parity harness** (`test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/`). `SvgParityHarness.cs` renders one
document twice: through the element-tree walker (`SvgCodec.LoadWithElementWalkerForParityTests`, with a hint handler and
a diagnostics sink) and through `SvgReader`, the typed model, and `SvgModelRenderer` (with the same hint handler and a
diagnostics sink). `SvgModelFeatures` is asked first: a document with a finding contains a place listed in the
compliance table, and is compared as follows. The harness removes the elements that own the difference from the document
text (children first; an element goes when removing it lowers `SvgModelFeatures.CountOccurrences`), renders the
remainder through both paths and compares it exactly (counted as identical or rejected by both with the owning elements
removed), and counts the document as not comparable as a whole only when the difference cannot be removed, such as one
on the root element. Every other document must either render to **exactly** the same pixels (byte for byte, no
tolerance), the same hints, and the same effects work counters, or be rejected with an `InvalidDataException` by both
paths, and must report the same unsupported-text features and the same position-binding outcomes; when both paths reject
a document, a deterministic limit message (magnitude, nesting, cycle, or budget) must be identical on both paths and
must not be paired with a different reason, while the free-form fault messages, which the reader and the renderer word
differently by design, are exempt. Anything else (different pixels, hints, or counters, only one path rejecting the
document, or rejections for different reasons) is a failure. `SvgParityCorpus.cs` supplies the documents: the fixture
files of the test project, the inline round-trip corpus documents, about a hundred focused documents (one feature each,
including malformed documents, documents that break each budget, and one document per compliance case), and a generated
matrix (eight shapes against seven stroke styles, every `preserveAspectRatio` alignment with `meet` and `slice` on three
raster shapes, the same alignments for a `symbol` viewport, and forty transforms). `SvgParityEffectsCorpus.cs` adds over
180 focused documents for patterns, clip paths, masks, markers, images, nested `svg`, group effects, and budgets;
`SvgParityTextCorpus.cs` and `SvgParityFilterCorpus.cs` add text, fonts, filters, and position bindings. Documents that
need the host's resolver are rendered with `ParityImageResolver`, which answers a few links with generated pictures and
records every request; the requests of the two paths must be equal. `ModelRendererTests.cs` runs the whole corpus once
and asserts the properties below. The unit tests of the two units (`SvgModelRendererTests`,
`SvgModelRendererEffectsTests`, `SvgModelRendererTextTests`, `SvgModelRendererFilterTests`, `SvgModelFeaturesTests`)
cover each unit in isolation, including every render budget against the element renderer.

**Golden baselines** (`SvgLegacyGoldenTests.cs`). Twenty documents rendered through the public API are hashed (raster,
hints, reports, and work counters) against the values recorded from the element renderer before the switch, because the
harness cannot see a change that alters both paths identically; none of them uses a case of the compliance table, so the
hashes did not change with the switch.

### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None; both render paths, the reader, and the rasterizer are the real in-house units
- **Fixtures**: the SVG files of `SvgFixtures/` and the inline strings of the corpus; the bundled fonts only: the system
  font catalog is disabled, so text is deterministic on every machine
- **Time**: no test asserts elapsed time or uses a timer; every budget is proved with a document sized to the budget
  and the exception message it produces

### Acceptance Criteria

The subsystem's verification passes when every requirement-tagged test named in this document and in the unit
verification designs (`model-renderer/svg-model-renderer.md`, `model-renderer/svg-model-features.md`) passes on every
target framework in the CI matrix, and the coverage assertions hold: at least 600 documents are compared, at least 25 of
them are rejected by both paths, no document is held out for a missing feature, and the number of documents at exact
parity, rejected by both paths, compared with the owning elements removed, not comparable as a whole, and mismatched
adds up to the size of the corpus with no mismatch.

### Current Coverage

The test prints the coverage on every run (the standard output of
`ModelRenderer_ParityCorpus_ReportsCoverageAndComparesEnough`). At the switch:

| Verdict | Documents |
| --- | --- |
| Corpus size | 769 |
| At exact parity | 665 |
| Rejected by both paths | 39 |
| Not comparable as a whole | 0 |
| A compliance difference, the rest compared with the owning elements removed | 65 (all identical) |
| Mismatches | 0 |

The 65 documents with a compliance difference are not excluded as a whole: the harness removes the elements that own the
difference from both paths and compares the remainder exactly, and all 65 remainders are identical. By code they are:
`symbol-instance` 22, `template-attributes` 9, `orient-units` 8, `content-inheritance` 7, `invalid-values` 5,
`css-wide-keywords` 5, `clip-rule-inheritance` 4, `image-href-url` 2, `current-color` 2, `display` 1,
`image-rendering-keywords` 1, and `pattern-template-chain` 1 (a document can carry more than one code). All twelve
fixture files are compared. The mismatch count is zero, and the pixels, hints, counters, unsupported-feature reports,
binding reports, and rejection messages of every compared document are equal.

### Compliance Table

Each entry is a place where the one renderer follows the specifications and the retired element renderer did something
else. The code is the finding of `SvgModelFeatures` that holds the documents with the case out of the exact comparison;
the test is the conformance test that checks the new behavior against pixels derived from the specification.

#### `currentColor` and `color`

- **Spec**: CSS Color 4 (`currentcolor`, the `color` property); SVG 1.1 and SVG 2, Painting.
- **Old**: the keyword was an unrecognized color that painted nothing; `color` was ignored.
- **New**: `color` is an inherited presentation attribute and style property (`color: currentColor` is `inherit`);
  `currentColor` is a valid `fill`, `stroke` (and fallback), `stop-color`, `flood-color` and `lighting-color`; a paint
  keyword inherits as the keyword and resolves against the color of the painted element, through `use` instances too; a
  stop, a flood or lighting color, and marker, pattern, mask, and clip path content resolve against the `color` of their
  own place in the document.
- **Code**: `current-color`. **Tests**: `Conformance_CurrentColor_*`, `Conformance_ColorProperty_*`.

#### `display`

- **Spec**: CSS Display 3; SVG 2, Rendering Model 3.2.3 and 3.2.4, Structure 5.9 (`symbol`).
- **Old**: the property was unknown; the element was drawn.
- **New**: `none` removes the element and its subtree from rendering, and a descendant cannot undo it; it has its normal
  effect on the shadow instance of a `use` ("the display property has its normal effect on shadow elements"), so an
  element that says `none` is not drawn through a `use`, and neither is a `use` that says it or sits under such an
  element, and on the children of a clip path, mask, marker, or pattern; `none` on an ancestor of the element a `use`
  references does not reach the instance (a sprite sheet in a hidden `svg`, `defs`, or `g` draws), and `none` on the
  `symbol`, `clipPath`, `mask`, `marker`, or `pattern` element or on its ancestors changes nothing, as the property does
  not apply to them; `none` on the root element renders nothing, before any position binding is resolved. The value is
  read by the whole grammar of CSS Display 3 (one keyword, the two-value syntax in either order, the list item forms,
  the internal and legacy keywords, in any case): every valid value other than `none` and `contents` renders, so
  `display: none; display: table-row-group` shows the element, and a value the grammar does not allow (`block block`,
  `table flex`, `none block`, an unknown keyword) is dropped like any invalid declaration, so the declaration below it
  stays.
- **Code**: `display`. **Tests**: `Conformance_Display_*`.

#### `display: contents`

- **Spec**: CSS Display 3, Appendix B (SVG elements).
- **Old**: not read, so the element was drawn as a plain box.
- **New**: on `g`, `a`, `switch`, and `use` the box is not made: the children (or the instance of the `use`) are drawn
  in its place with what they inherit from it, but without its transform, `x`, `y`, `width`, `height`, opacity, clip
  path, mask, or filter; on the root element, a shape, text, an image, and every other element it computes to `none`,
  also for a child of a clip path.
- **Code**: `display`. **Tests**: `Conformance_DisplayContents_*`, `Conformance_Display_NoneOrContentsOnTheRoot_*`.

#### Paint server templates (`href`)

- **Spec**: SVG 2, Paint Servers 14.1.1 (the template's children are cloned into a shadow tree hosted by the
  referencing paint server).
- **Old**: the stops and children were styled from the template element's own ancestors (the model) or not styled
  at all (the element renderer).
- **New**: the stops of a gradient and the children of a pattern taken through `href` inherit from the referenced paint
  server (the first element of the chain) and its ancestors: `currentColor`, `stop-color: inherit`, an inherited `fill`,
  and the like are the host's, whatever the template says, and a template used on its own keeps its own.
- **Code**: `current-color`, `css-wide-keywords`, `content-inheritance` (the documents that use the values).
  **Tests**: `Conformance_GradientStopsThroughHref_*`, `Conformance_PatternChildrenThroughHref_*`.

#### `symbol`

- **Spec**: SVG 2, Structure 5.5 (`symbol`) and 5.6 (`use`).
- **Old**: a `symbol` was drawn where it was written, as a group; an instance was not clipped to its viewport and the
  `x` and `y` of the symbol were not read.
- **New**: a `symbol` draws nothing in place and only a `use` draws it, in a viewport at the `x` and `y` of the `use`
  plus those of the symbol, with the `width` and `height` of the `use`, else of the symbol, else 100%; the `viewBox` is
  fitted with the `preserveAspectRatio` of the symbol, and the content is clipped to the viewport unless `overflow` is
  `visible` or `auto`; a viewport with no size draws nothing; a position binding reaches no element inside a `symbol`.
- **Code**: `symbol-instance`. **Tests**: `Conformance_Symbol_*`, `SvgModelRenderer_Render_SymbolInPlace_IsNotDrawn`.

#### Pattern content origin

- **Spec**: SVG 2, Paint Servers 14.3.2 ("If there is no `viewBox` attribute, then the new coordinate system has its
  origin at (x, y)"; with a `viewBox` it is fitted into the tile).
- **Old**: the content was in the coordinates of the user space, so the `x` and `y` of the pattern, and for the default
  `objectBoundingBox` tile units the position of the shape, moved the tile but not its content (a pattern at `x="10"`
  with a square at the origin drew nothing).
- **New**: without a `viewBox` the content origin is the tile origin whatever the units; `patternContentUnits` only
  scales the content by the size of the box; a `viewBox` is fitted into the tile as before, so it moves with it;
  `patternTransform` applies to tile and content together. The element renderer shares the computation
  (`TryComputePatternContentTransform`), so the parity harness sees no difference, and the tests that held the old
  placement (`SvgCodec_Load_PatternDefaultUnits_TilesOnceAcrossShapeBoundingBox`,
  `SvgCodec_Load_PatternContentUnitsObjectBoundingBox_MapsContentThroughShapeBoundingBox`, and the system integration
  test of a tiled pattern) were corrected.
- **Code**: none (both agree). **Tests**: `Conformance_PatternContentOrigin_*`.

#### Paint server attributes (`href`)

- **Spec**: SVG 2, Paint Servers 14.1.1, 14.2 (gradients), 14.3 (patterns).
- **Old**: the coordinates, units, transform, spread method, tile, and `viewBox` were read from the referenced element
  alone; only the stops and the children were taken through `href`.
- **New**: each attribute the referenced gradient or pattern does not specify is taken from the first element along the
  `href` chain that specifies it, and the units given by a template apply to the lengths of the element itself; a
  `linearGradient` and a `radialGradient` share only `gradientUnits`, `gradientTransform`, and `spreadMethod`; a
  template that is not a gradient (or a pattern) ends the chain, and so does an element met twice, so a cycle does no
  harm.
- **Code**: `template-attributes`. **Tests**: `Conformance_GradientAttributes_*`, `Conformance_PatternAttributes_*`.

#### `revert` and `revert-layer`

- **Spec**: CSS Cascade 4, 7.3.2 (`revert`); CSS Cascade 5, 6.4.2 (`revert-layer`).
- **Old**: the reader dropped the declaration (the lower source, such as a presentation attribute, then applied); the
  element renderer took the parent's value.
- **New**: the declaration rolls back past the whole author origin, presentation attributes included, to the user-agent
  value; the user-agent style sheet sets none of the properties read except `overflow` (`hidden` for marker, pattern,
  symbol, image, nested `svg`), so an inherited property inherits, the others take the initial value, a reverted
  `overflow` is the element's user-agent value, and `font: revert` reverts each font longhand. There are no cascade
  layers, so `revert-layer` rolls back to the same place.
- **Code**: `css-wide-keywords`. **Tests**: `Conformance_Revert_*`, `SvgReader_Read_RevertKeywords_*`,
  `SvgReader_Read_FontShorthandRevert_*`, `SvgCodec_Load_FontShorthandRevert_*`.

#### `clip-rule`

- **Spec**: CSS Masking 1 (`clip-rule` is inherited).
- **Old**: only a child's own value was read.
- **New**: a child of a clip path takes the rule of the clip path; `initial` is `nonzero`.
- **Code**: `clip-rule-inheritance`. **Test**: `Conformance_ClipRule_IsInheritedFromTheClipPath`.

#### Marker `orient` units

- **Spec**: SVG 2, 11.6.2 (`<angle>`).
- **Old**: an angle with a unit was read as 0.
- **New**: `deg`, `grad`, `rad`, and `turn` give the angle, case-insensitively.
- **Code**: `orient-units`. **Test**: `Conformance_MarkerOrient_AcceptsAngleUnits`.

#### Image `href`

- **Spec**: URL Standard, basic URL parser.
- **Old**: leading and trailing white space defeated a data URI.
- **New**: leading and trailing C0 controls and spaces are stripped and tabs and newlines removed before the URL is
  classified and decoded.
- **Code**: `image-href-url`. **Test**: `Conformance_ImageHref_IsStrippedPerTheUrlStandard`.

#### Marker `overflow: inherit`

- **Spec**: CSS Cascade 4, 7.3.
- **Old**: the model clipped (it had no parent); the element renderer used the parent.
- **New**: the computed value of the DOM parent: `visible` above the root, the user-agent value (`hidden` for marker,
  pattern, symbol, image, nested `svg`) for a parent that sets nothing; both renderers agree.
- **Code**: none (both agree). **Test**: `Conformance_MarkerOverflowInherit_TakesTheParentsComputedValue`.

#### `line-height` attribute

- **Spec**: SVG 2, Styling (`line-height` is not a presentation attribute).
- **Old**: the model read it as an attribute, the element renderer did not.
- **New**: ignored as an attribute; a style sheet or `style` sets it; the writer writes it into `style`.
- **Code**: none (both agree). **Test**: `Conformance_LineHeight_IsNotAPresentationAttribute`.

#### `url()` to another document

- **Spec**: SVG 2, Painting (an invalid reference uses the fallback).
- **Old**: the model dropped the whole value.
- **New**: the reference never resolves, so the fallback color is used, and nothing without one.
- **Code**: none (both agree). **Test**: `Conformance_PaintServerInAnotherDocument_UsesTheFallbackAndOtherwiseNothing`.

#### Keyword and function case

- **Spec**: CSS Values 4, Keywords.
- **Old**: `fill-rule="EVENODD"` and the like were dropped by the element renderer.
- **New**: keywords, units, and `calc()`, `min()`, `max()`, `clamp()` match ASCII case-insensitively, also `auto`.
- **Code**: `invalid-values`. **Test**: `Conformance_Keywords_AreAsciiCaseInsensitive`.

#### CSS-wide `initial`

- **Spec**: CSS Cascade 4, 7.3.
- **Old**: the element renderer ignored it; the model took the parent's value for `fill-rule`, `stroke-linecap`,
  `stroke-linejoin`, `text-anchor`, and `image-rendering`.
- **New**: the initial value of the property.
- **Code**: `css-wide-keywords`. **Test**: `Conformance_Initial_GivesTheInitialValueOfTheProperty`.

#### Invalid declaration

- **Spec**: CSS Syntax 3 (a declaration with an invalid value is ignored); SVG 2, Styling.
- **Old**: an invalid non-font value masked a lower source; an invalid stroke length, a non-finite `stroke-width`, or a
  text position list was a fault of the document.
- **New**: the declaration is dropped, so the next source, or the inherited or initial value, applies; an invalid
  position list is ignored as a whole; a malformed shape geometry attribute stays a fault of the document.
- **Code**: `invalid-values`. **Tests**: `SvgCodec_Load_InvalidNonFontDeclaration_*`,
  `SvgCodec_Load_MalformedStrokeLength_*`, `SvgCodec_Load_StrokeWidthInfinity_*`, `SvgCodec_Load_RgbaAlphaInfinity_*`,
  `SvgCodec_Load_TextPositionListMalformed_*`.

#### Content of a marker, pattern, mask, or clip path

- **Spec**: SVG 2, Markers and Paint Servers (content inherits from its own ancestors).
- **Old**: a fresh cascade of initial values, with the style of a pattern or a mask never applied.
- **New**: the styles of the owner's ancestors (and of a pattern's or a mask's own element) apply first.
- **Code**: `content-inheritance`. **Test**: `Conformance_ReferencedContent_InheritsFromItsOwnAncestors`.

#### Fractional `font-weight`

- **Spec**: CSS Fonts 4 (a number from 1 to 1000).
- **Old**: dropped by the element renderer. **New**: used.
- **Code**: `differing-semantics`. **Tests**: `SvgFontSizeTests` weight cases, `SvgModelRendererTextTests`.

#### Flood and lighting color from a style

- **Spec**: CSS Cascade 4; Filter Effects 1.
- **Old**: the element renderer read the attribute alone. **New**: read through the cascade.
- **Code**: `differing-semantics`. **Test**:
  `SvgReader_Read_FilterColorStyleAndLineHeightAttribute_AreReportedAndIgnoredAsTheSpecSays`.

#### Unknown filter child

- **Spec**: Filter Effects 1 (only the filter primitive elements are primitives).
- **Old**: counted as a no-op primitive. **New**: not a primitive; the reader drops it.
- **Code**: `differing-semantics`. **Tests**: `SvgCodec_Load_FilterReferencedByManyShapesExceedingCumulativeBudget_*`
  (with real primitives).

#### Pattern `href`

- **Spec**: SVG 2, Paint Servers.
- **Old**: followed the `href` of any element, for the content as well as for the attributes. **New**: followed only to
  a `pattern`: a pattern that names a `g` has no template and, with no content of its own, paints nothing.
- **Code**: `pattern-template-chain`. **Tests**: `SvgModelFeatures_FindPending_PatternTemplateChain_*`,
  `Conformance_PatternContent_ATemplateThatIsNotAPatternIsNoTemplate`.

#### `font-style: oblique <angle>`

- **Spec**: CSS Fonts 4.
- **Old**: accepted by the element renderer, dropped by the model. **New**: accepted (drawn as italic) with `deg`,
  `grad`, `rad`, `turn`.
- **Code**: none (both agree). **Test**: `SvgCodec_Load_FontStyleLonghandObliqueAngle_SelectsFaceOrIsIgnored`.

#### `image-rendering: smooth`, `high-quality`

- **Spec**: CSS Images 3.
- **Old**: unknown to the element renderer, dropped by the model. **New**: accepted, not pixelated.
- **Code**: `image-rendering-keywords`. **Test**: `Image_RenderingSmoothKeyword_OverridesPixelatedParent`.

#### Number-typed math in a CSS `font-size`

- **Spec**: CSS Fonts 4 (`<length-percentage>`).
- **Old**: dropped by the element renderer, accepted by the model. **New**: dropped; a presentation attribute still
  takes a number.
- **Code**: none (both agree). **Test**: `SvgCodec_Load_FontSizeNumberMathFromCss_IsIgnoredAndInherited`.

#### Backslash and newline in `font-family`

- **Spec**: CSS Syntax 3.
- **Old**: joined in a string, invalid outside one (element renderer only). **New**: the same in the reader.
- **Code**: none (both agree). **Test**: `SvgCodec_Load_FontFamilyBackslashNewline_JoinsLinesInStringAndDropsInIdent`.

Known remaining limits (not differences between the two renderers): `visibility`, `paint-order`, and
`color-interpolation-filters` are not read, `display` on a `tspan` and on a position binding target is not read, and
nested `svg` viewports are not drawn (the element renderer did none of these either; the corpus document
`unsupported-visibility-paint-order-nested-svg` renders identically through both paths); the bounds a filter on a `use`
of a `symbol` is laid out on are those of the content before the viewport clip; `stop-color: inherit` and the like are
followed through the document parent only for a stop, a flood, and a lighting color.

### Budgets and Diagnostics

The render budgets (element depth, total elements, `use` and `marker` depth, geometry work, the cumulative effects and
bounds pre-pass work) and their messages are unchanged. Three load-time limits differ where the reader and the walker
counted differently: the style-sheet matching budget is 2,000,000 selector-matching steps, one for each selector tried
against an element, in place of the weighted per-element charge
(`SvgCodec_Load_CssSelectorListHeavyRule_ExceedsMatchWorkBudget`); an attribute longer than 1,000,000 characters is
rejected by its length with the message of the reader, in place of the number-list and geometry-work messages
(`SvgCodec_Load_PointsListLargeExceedingBudget_*`, `SvgCodec_Load_StrokeDasharrayExceedingNumberListLengthCap_*`); and
an unknown filter child no longer counts as a primitive. The codes of the unsupported-feature reports (`svg-text-*`) are
unchanged, and a text feature is reported only when it is specified with a valid value (an invalid `baseline-shift` is
dropped and so is not reported). `GetInfo` reads the root start tag (and the body only for a font-relative root size)
through the reader, with the same results; the message of a malformed document is the reader's, with the same location
and comment hint.

### Test Scenarios

#### CanvasNetSvg-ModelRenderer-PixelParity: Documents Outside The Table Render Identically

**Test**: `ModelRenderer_ParityCorpus_PortedDocumentsRenderIdentically`

Compares the corpus and asserts that no document is a mismatch: the pixels (byte for byte), the arrowhead hints, and the
effects work counters of every compared document are equal.

#### CanvasNetSvg-ModelRenderer-RejectionParity: Rejections Agree On Their Limits

**Tests**: `ModelRenderer_ParityCorpus_PortedDocumentsRenderIdentically`,
`SvgParityHarness_Judge_BothRejected_ComparesTheLimitMessages`,
`ModelRenderer_ParityHarness_ComparesEveryDeterministicLimitMessage`

When both paths reject a document, the harness compares the rejection: a deterministic limit message (a magnitude, a
nesting depth, a cycle, or any render budget: total elements, geometry work, bounds pre-pass work; recognized by its
fixed wording) must be identical on both paths, a limit on one
path against any other reason on the other is a mismatch, and two free-form fault messages (which the reader and the
renderer word differently by design) agree. The unit tests feed the judge each combination and every budget message of
the element renderer. The corpus documents
`shape-coordinate-too-large-throws`, `stroke-width-too-large-throws`, `structure-use-cycle-throws`,
`gradient-template-cycle-throws`, and the near-limit length documents exercise the real paths.

#### CanvasNetSvg-ModelRenderer-CorpusCoverage: The Corpus Is Compared And Counted

**Tests**: `ModelRenderer_ParityCorpus_ReportsCoverageAndComparesEnough`,
`ModelRenderer_ParityCorpus_ContainsFixturesAndRoundTripDocuments`

Asserts that enough documents were compared and enough were rejected by both paths that the test cannot pass empty,
that no document is held out for a missing feature, and that the verdicts add up to the corpus; asserts
that the fixture files and the round-trip documents are in the corpus and that at least one fixture is compared and
identical; asserts that each of the pattern, clip path, mask, marker, image, text, font, filter, and binding families
has compared documents (`ModelRenderer_ParityCorpus_NoAreaIsPending`).

#### CanvasNetSvg-ModelRenderer-LegacyBaseline: The Public API Still Renders The Recorded Output

**Test**: `SvgCodec_LegacyBaseline_RendersTheRecordedOutput`

`SvgLegacyGoldenTests.cs` renders twenty documents through the public `SvgCodec` API (unit lengths including a length at
the magnitude limit, strokes with dashes, caps, joins, and a miter limit, rounded and even-odd shapes and an arc, linear
and radial gradients with a transform and a spread method, `use` of a symbol and a group with composed transforms and a
viewport with `slice`, a hand-drawn arrowhead hint, patterns with units, a transform, an `href` chain, and a `viewBox`;
clip paths and masks on groups and shapes with opacity; markers with automatic and reversed orientation and a clipping
viewport; data URI images with placement, rotation, and `image-rendering`; a nested `svg` skipped beside a marker and a
hint; text with anchors, position lists, spacing, a decoration, and the bundled fonts, font-relative lengths, and
filters with blur, offset, merge, composite, color matrix, morphology, turbulence, and lighting, and a cumulative
effects budget that declines three filtered elements) and asserts the SHA-256 of the raster size, all pixel bytes, and
the hint codes and counts, and the work counters of the render (work charged, budget rejections, effects surfaces and
pixels allocated). The hashes and counters were recorded from the element renderer before the switch and did not change
with it. A deliberate change of the renderer's output must record new hashes and say why.

#### CanvasNetSvg-ModelRenderer-SpecCompliance: The Renderer Follows The Specifications

**Tests**: the `Conformance_*` tests of `SvgSpecConformanceTests.cs` and the quirk-conversion tests named in the table

Each test renders a small document through the public API and asserts pixels derived from the specification: an
`evenodd` `clip-rule` on a clip path leaves the hole in a ring of two same-wound squares, and the initial `nonzero`
fills it; a marker bar is rotated a quarter turn by `orient` written `90`, `90deg`, `0.25turn`, `100grad`,
`1.5707964rad`, and `0.25TURN`; an image `href` with white space and controls around it and tabs and newlines inside is
the same picture as the plain data URI; `currentColor` paints the inherited color, a child's own color, the initial
black, the fallback of a missing paint server, and a color from a `style`, a `use` instance takes the color inherited
through the `use`, and a gradient stop, a filter flood, and marker content take the lime color of their own ancestors
and not the red of the element that references them; `color: currentColor` inherits and an invalid color is ignored;
`display` set to `none`, `NONE`, or in `style` removes the element and its subtree whatever a descendant says, also as
the target of a `use`, and as a clip path child, while `inline`, `block`, and an invalid value render; `display: none`
on an ancestor of the element a `use` references, on a `symbol`, or on a mask, clip path, marker, or pattern and its
ancestors changes nothing, while on the element itself, on the `use`, on an ancestor of the `use`, and on a child of an
effect element it hides; a gradient and a pattern that take their stops and children through `href` (also through a
chain) use the `color` and `fill` of the referenced one (blue and lime), and the template used alone uses its own (red);
a symbol draws nothing in place, and through a use it fills the viewport of the use (the size of the use over that of
the symbol, the position of the use plus the symbol's), fitted by `viewBox` and `preserveAspectRatio`, and is clipped to
it unless `overflow` says otherwise; a gradient and a pattern take the coordinates, units, transform, spread method,
tile, and `viewBox` they do not specify from their template (nearest first, also across the two gradient kinds for the
common ones), and a cycle of templates ends where it closes; `revert`, `REVERT`, and `revert-layer` discard the
attribute below them (a lime inherited fill and an `evenodd` rule, an opaque rect, a clipped marker); a `1lh` root size
is 19 with a `line-height` attribute and 80 with `style="line-height: 5"`; a marker with `overflow="inherit"` draws past
its viewport under a plain parent and is clipped under a parent that sets `overflow="hidden"`; a paint with a `url()` to
another document paints its fallback and otherwise nothing; `EVENODD`, `CALC(1PX + 1PX)`, and `rx="AUTO"` are read;
`initial` gives `nonzero` where the group says `evenodd`; and marker and pattern content take the root's lime fill and
the pattern's own blue and not the red of the referencing shape.

#### CanvasNetSvg-ModelRenderer-SingleRenderPath: Production Cannot Reach The Walker

**Tests**: `SvgCodec_ElementWalker_IsNotReachableFromProductionCode`,
`SvgCodec_ElementWalkerGuard_FindsTheCallsOfAMethodThatIsKnownToCall`, `Conformance_Display_NoneRemovesTheSubtree`

The guard walks the IL of every method of the assembly for a call to the walker's entry point, its document loader, or
its root renderer, and fails when any method but the entry itself makes one; a second test proves the scan finds the
known calls of the entry point, so the guard cannot pass empty. The public API is shown to render through the model by
`display`, which the walker never knew.

#### CanvasNetSvg-ModelRenderer-ResourceSafety: The Budgets And Faults

**Test**: `ModelRenderer_ParityCorpus_PortedDocumentsRenderIdentically`

The corpus includes malformed geometry, a use cycle, a gradient template cycle, oversized coordinates, an overflowing
composed transform, a pattern `href` cycle and self reference, a mask that uses itself and a chain of 110 masks, a
marker that references itself, nested clipped groups around a path of 25,000 characters (the pre-pass geometry budget),
and clipped and patterned uses on a magnified raster that exhaust the effects budget (declined tolerantly, with equal
counters), each of which both paths must reject, decline, or skip alike; the unit verification names the budget tests.

#### CanvasNetSvg-ModelRenderer-FeatureGate: Differences Are Listed Under Their Codes

**Tests**: `ModelRenderer_ParityCorpus_ReportsCoverageAndComparesEnough`,
`ModelRenderer_ParityHarness_LocalDifferencesOfMeaning_DoNotHideTheRestOfTheDocument`

The unit-level test renders visible shapes beside a keyword on one element and beside an invalid value in unused `defs`,
and asserts that both documents are compared with the owning element removed (identical), while a keyword on the root
element, which cannot be removed, keeps the whole document out.

The corpus includes one document per difference that must be held out (a CSS-wide keyword, a marker reference that
inherits, a pattern template chain, an invalid value, and one document per compliance code); the coverage listing names
them, and they are neither compared as a whole nor counted as parity.
