## ModelRenderer Subsystem Verification Design

This document describes the subsystem-level verification strategy for the `ModelRenderer` subsystem (the
`SvgModelRenderer` and `SvgModelFeatures` units).

### Verification Approach

The subsystem is verified by the dual-path parity harness in `test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/`.
`SvgParityHarness.cs` renders one document twice: through `SvgCodec` (the XML tree, with a hint handler and a
diagnostics sink) and through `SvgReader`, the typed model, and `SvgModelRenderer` (with the same hint handler and a
diagnostics sink). `SvgModelFeatures` is asked first: a document with a finding is a difference of meaning the model
keeps on purpose when every finding is one (CSS-wide keywords, invalid values, a pattern template chain, differing
semantics), and otherwise not yet ported, with its features; a not yet ported document is not compared; for a difference
of meaning the harness removes the elements that own it from the document text (children first; an element goes when
removing it lowers `SvgModelFeatures.CountOccurrences`), renders the remainder through both paths and compares it
exactly (counted as identical or rejected by both with the owning elements removed), and counts the document as not
comparable as a whole only when the difference cannot be removed, such as one on the root element; every other document
must either render to **exactly** the same pixels (byte for byte, no tolerance), the same hints, and the same effects
work counters, or be rejected with an `InvalidDataException` by both paths, and must report the same unsupported-text
features and the same position-binding outcomes; when both paths reject a document, a deterministic limit message
(magnitude, nesting, cycle, or budget) must be identical on both paths and must not be paired with a different reason,
while the free-form fault messages, which the reader and the renderer word differently by design, are exempt. Anything
else (different pixels, hints, or counters, only one path rejecting the document, or rejections for different reasons)
is a failure. A separate set of legacy golden baselines (`SvgLegacyGoldenTests.cs`) pins the output of `SvgCodec` alone
to hashes recorded before the helper refactoring, because the harness cannot see a change that alters both paths
identically. `SvgParityCorpus.cs` supplies the documents: the fixture files of the test project, the inline round-trip
corpus documents, about a hundred focused documents (one feature each, including malformed documents, documents that
break each budget, and documents that must be classified as not comparable by design), and a generated matrix (eight
shapes against seven stroke styles, every `preserveAspectRatio` alignment with `meet` and `slice` on three raster
shapes, the same alignments for a `symbol` viewport, and forty transforms). `SvgParityEffectsCorpus.cs` adds the focused
documents of the second part of the port, over 180 of them: patterns (units, transform, `viewBox`, `href` chains and
cycles, strokes, fallbacks, scale), clip paths (every child kind, units, `clip-rule`, the 256 shape cap, groups, `use`,
`symbol`, `switch`), masks (units, luminance, nested effects, cycles), markers (placement, orientation, units, fit,
`overflow`, clipping at the surface edge, cascade, hints), images (PNG and BMP data URIs, placement, rendering hints,
unsupported references, and the resolver with its request sizes and budgets), nested `svg`, group effects, and budgets
(the bounds pre-pass geometry budget, mask depth, the effects and pattern budgets that decline tolerantly with equal
counters, a fan-out that exceeds the element budget). `SvgParityTextCorpus.cs` and `SvgParityFilterCorpus.cs` add the
documents of the third part: text (position lists, anchors, baselines, decorations, spacing, white space, tspan and `a`,
fonts and the font cascade, font-relative lengths, the unsupported properties that are reported, text in clip paths,
masks, patterns, markers, filters, `use`, `symbol`, and `switch`), filters (every primitive, region and primitive units,
subregions, chaining by result names, the work guards, and out-of-range values) and position bindings (resolved and
every failure). Documents that need the host's resolver are rendered with `ParityImageResolver`, which answers a few
links with generated pictures and records every request; the requests of the two paths must be equal.
`ModelRendererTests.cs` runs the whole corpus once and asserts the properties below. The unit tests of the two units
(`SvgModelRendererTests`, `SvgModelRendererEffectsTests`, `SvgModelRendererTextTests`, `SvgModelRendererFilterTests`,
`SvgModelFeaturesTests`) cover each unit in isolation, including every render budget against the element renderer.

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
them are rejected by both paths, no document is not yet ported, and the number of documents at exact parity, rejected by
both paths, not yet ported, not comparable by design, and mismatched adds up to the size of the corpus with no mismatch.

### Current Coverage

The test prints the coverage on every run (the standard output of
`ModelRenderer_ParityCorpus_ReportsCoverageAndComparesEnough`). At the end of the third part of the port (the second
part ended at 435 of 488 documents at exact parity and 20 not yet ported):

| Verdict | Documents |
| --- | --- |
| Corpus size | 731 |
| At exact parity | 680 |
| Rejected by both paths | 40 |
| Not yet ported | 0 |
| Not comparable as a whole (by design) | 0 |
| By design, the rest compared with the owning elements removed | 11 (all identical) |
| Mismatches | 0 |

Every area of the element renderer is ported, so no document is held out for a missing feature
(`ModelRenderer_ParityCorpus_NoAreaIsPending` asserts that no document of the text, font, filter, binding, or effects
families is pending). The 11 documents with a difference of meaning that the model keeps on purpose are not excluded as
a whole: the harness removes the elements that own the difference (found by the occurrence count of `SvgModelFeatures`)
from both paths and compares the remainder exactly, and all 11 remainders are identical. They are CSS-wide keywords (4,
among them the marker `inherit` cases), invalid values (5), one pattern template chain the model cannot follow, and one
differing-semantics document (the model and the element renderer read the document differently on purpose, for example a
flood color set by a style sheet, which the element renderer ignores). All twelve fixture files are compared. The
mismatch count is zero, and the pixels, hints, counters, unsupported-feature reports, binding reports, and rejection
messages of every compared document are equal.

During development the inline documents of the existing `SvgCodecTests` and the other Svg test files (about 490 string
literals, each rendered at two raster sizes) were also run through the harness outside the checked-in corpus (they are
literals inside test methods and cannot be enumerated at run time). For the third part, 982 comparisons were made: 768
identical, 166 rejected by both paths (none for a different limit or reason), 48 not comparable by design, and no
mismatch. Differences between the reader and the element renderer that the earlier parts exposed were corrected in the
reader and are covered by the reader and cascade tests.

### Test Scenarios

#### CanvasNetSvg-ModelRenderer-PixelParity: Ported Documents Render Identically

**Test**: `ModelRenderer_ParityCorpus_PortedDocumentsRenderIdentically`

Compares the corpus and asserts that no document is a mismatch: the pixels (byte for byte), the arrowhead hints, and the
effects work counters of every ported document are equal.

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
that no document is still not yet ported, and that the verdicts add up to the corpus; asserts
that the fixture files and the round-trip documents are in the corpus and that at least one fixture is compared and
identical; asserts that no document is held out for a missing area and that each of the pattern, clip path, mask,
marker, image, text, font, filter, and binding families has compared documents.

#### CanvasNetSvg-ModelRenderer-LegacyBaseline: The Element Path Still Renders The Recorded Output

**Test**: `SvgCodec_LegacyBaseline_RendersTheRecordedOutput`

`SvgLegacyGoldenTests.cs` renders twenty documents through `SvgCodec` alone (unit lengths including a length at the
magnitude limit, strokes with dashes, caps, joins, and a miter limit, rounded and even-odd shapes and an arc, linear and
radial gradients with a transform and a spread method, `use` of a symbol and a group with composed transforms and a
viewport with `slice`, a hand-drawn arrowhead hint, and, for the second part of the port, patterns with units, a
transform, an `href` chain, and a `viewBox`; clip paths and masks on groups and shapes with opacity; markers with
automatic and reversed orientation and a clipping viewport; data URI images with placement, rotation, and
`image-rendering`; and a nested `svg` skipped beside a marker and a hint; and, for the third part, text with anchors,
position lists, spacing, a decoration, and the bundled fonts, font-relative lengths, and filters with blur, offset,
merge, composite, color matrix, morphology, turbulence, and lighting, and a cumulative effects budget that declines
three filtered elements) and asserts the SHA-256 of the raster size, all pixel bytes, and the hint codes and counts, and
the work counters of the render (work charged, budget rejections, effects surfaces and pixels allocated). The hashes
were recorded from the code of `origin/main` before the helper refactoring of this port, in a separate checkout (the
documents of the second and third parts from temporary checkouts of the commits before the refactoring of each part), so
a refactor that changed both paths identically would fail here. The counters were recorded from `origin/main` as well;
only the pattern case differs, from the review fix of the second part that charges the tile and region surfaces of a
pattern (its counters are those of that commit). A deliberate change of the renderer's output must record new hashes and
say why.

#### CanvasNetSvg-ModelRenderer-ResourceSafety: The Budgets And Faults Are The Element Renderer's

**Test**: `ModelRenderer_ParityCorpus_PortedDocumentsRenderIdentically`

The corpus includes malformed geometry, a use cycle, a gradient template cycle, oversized coordinates, an overflowing
composed transform, a pattern `href` cycle and self reference, a mask that uses itself and a chain of 110 masks, a
marker that references itself, nested clipped groups around a path of 25,000 characters (the pre-pass geometry budget),
and clipped and patterned uses on a magnified raster that exhaust the effects budget (declined tolerantly, with equal
counters), each of which both paths must reject, decline, or skip alike; the unit verification names the budget tests.

#### CanvasNetSvg-ModelRenderer-FeatureGate: Differences Of Meaning Are Reported

**Tests**: `ModelRenderer_ParityCorpus_ReportsCoverageAndComparesEnough`,
`ModelRenderer_ParityHarness_LocalDifferencesOfMeaning_DoNotHideTheRestOfTheDocument`

The unit-level test renders visible shapes beside a keyword on one element and beside an invalid value in unused `defs`,
and asserts that both documents are compared with the owning element removed (identical), while a keyword on the root
element, which cannot be removed, keeps the whole document out.

The corpus includes one document per difference of meaning that must be held out (a CSS-wide keyword, a marker
`overflow` and a marker reference that inherit, a pattern template chain, an invalid value, and the cases of differing
semantics); the coverage listing names them, and they are neither compared nor counted as parity. The ported areas
(text, filters, font-relative lengths, and position bindings) are compared, not held out.
