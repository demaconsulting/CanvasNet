## ModelRenderer Subsystem Verification Design

This document describes the subsystem-level verification strategy for the `ModelRenderer` subsystem (the
`SvgModelRenderer` and `SvgModelFeatures` units).

### Verification Approach

The subsystem is verified by the dual-path parity harness in `test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/`.
`SvgParityHarness.cs` renders one document twice: through `SvgCodec` (the XML tree, with a hint handler and a
diagnostics sink) and through `SvgReader`, the typed model, and `SvgModelRenderer` (with the same hint handler and a
diagnostics sink). `SvgModelFeatures` is asked first: a document with any finding is counted as not yet ported, with its
features, and is not compared; every other document must either render to **exactly** the same pixels (byte for byte, no
tolerance), the same hints, and the same effects work counters, or be rejected with an `InvalidDataException` by both
paths; when both paths reject a document, a deterministic limit message (magnitude, nesting, cycle, or budget) must be
identical on both paths and must not be paired with a different reason, while the free-form fault messages, which the
reader and the renderer word differently by design, are exempt. Anything else (different pixels, hints, or counters,
only one path rejecting the document, or rejections for different reasons) is a failure. A separate set of legacy golden
baselines (`SvgLegacyGoldenTests.cs`) pins the output of `SvgCodec` alone to hashes recorded before the helper
refactoring, because the harness cannot see a change that alters both paths identically. `SvgParityCorpus.cs` supplies
the documents: the fixture files of the test project, the inline round-trip corpus documents, about a hundred focused
documents (one feature each, including malformed documents, documents that break each budget, and documents that must be
classified as not yet ported), and a generated matrix (eight shapes against seven stroke styles, every
`preserveAspectRatio` alignment with `meet` and `slice` on three raster shapes, the same alignments for a `symbol`
viewport, and forty transforms). `SvgParityEffectsCorpus.cs` adds the focused documents of the second part of the port,
over 180 of them: patterns (units, transform, `viewBox`, `href` chains and cycles, strokes, fallbacks, scale), clip
paths (every child kind, units, `clip-rule`, the 256 shape cap, groups, `use`, `symbol`, `switch`), masks (units,
luminance, nested effects, cycles), markers (placement, orientation, units, fit, `overflow`, clipping at the surface
edge, cascade, hints), images (PNG and BMP data URIs, placement, rendering hints, unsupported references, and the
resolver with its request sizes and budgets), nested `svg`, group effects, and budgets (the bounds pre-pass geometry
budget, mask depth, the effects and pattern budgets that decline tolerantly with equal counters, a fan-out that exceeds
the element budget). Documents that need the host's resolver are rendered with `ParityImageResolver`, which answers a
few links with generated pictures and records every request; the requests of the two paths must be equal.
`ModelRendererTests.cs` runs the whole corpus once and asserts the properties below. The unit tests of the two units
(`SvgModelRendererTests`, `SvgModelRendererEffectsTests`, `SvgModelFeaturesTests`) cover each unit in isolation,
including every render budget against the element renderer.

### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None; both render paths, the reader, and the rasterizer are the real in-house units
- **Fixtures**: the SVG files of `SvgFixtures/` and the inline strings of the corpus; fonts are not used (every
  compared document is free of text) and the system font catalog is disabled
- **Time**: no test asserts elapsed time or uses a timer; every budget is proved with a document sized to the budget
  and the exception message it produces

### Acceptance Criteria

The subsystem's verification passes when every requirement-tagged test named in this document and in the unit
verification designs (`model-renderer/svg-model-renderer.md`, `model-renderer/svg-model-features.md`) passes on every
target framework in the CI matrix, and the coverage assertions hold: at least 400 documents are compared, at least 25
of them are rejected by both paths, at most 25 documents are not yet ported, and the number of documents at exact
parity, rejected by both paths, not yet ported, and mismatched adds up to the size of the corpus with no mismatch.

### Current Coverage

The test prints the coverage on every run (the standard output of
`ModelRenderer_ParityCorpus_ReportsCoverageAndComparesEnough`). At the end of the second part of the port (the first
part ended at 264 of 303 documents at exact parity and 24 not yet ported):

| Verdict | Documents |
| --- | --- |
| Corpus size | 488 |
| At exact parity | 435 |
| Rejected by both paths | 33 |
| Not yet ported | 20 |
| Mismatches | 0 |

The 20 documents not yet ported are held out by text (6), filter (5), CSS-wide keywords (4, two of them the marker
`inherit` cases that the gate keeps apart), position bindings (2), font-relative lengths (2), and one each of text held
by a dropped element, an invalid value, and a pattern template chain the model cannot follow (two documents carry two
reasons); four of the twelve fixture files are among them (`InkscapeFilters.svg`, `label-halo.svg`, `text.svg`,
`vega-px-font-size.svg`), so eight fixtures are compared, `arrow-markers.svg` among them. No document is held out for a
pattern, clip path, mask, marker, image, or nested svg any more, which the test
`ModelRenderer_ParityCorpus_PortedAreasAreNeverPending` asserts. Remaining areas are listed in the subsystem design
(*Porting plan*): filters, `image` position bindings, and text.

During development the inline documents of the existing `SvgCodecTests` and the other Svg test files (about 475
string literals, each rendered at two raster sizes) were also run through the harness outside the checked-in corpus
(they are literals inside test methods and cannot be enumerated at run time). For the second part, 954 comparisons
were made: 410 identical, 222 rejected by both paths (none for a different limit or reason), 322 not yet ported
(filter 208, text 64, invalid values 34, font-relative lengths 16, text held by dropped elements 4, CSS-wide keywords 2,
position bindings 2), and one difference, a document whose root element is in another namespace, which the reader
rejects and the element renderer accepts by local name (a reader decision of an earlier step, not of the renderer).
Differences between the reader and the element renderer that the first part exposed were corrected in the reader and
are covered by the reader and cascade tests.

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
that no more than a ceiling of documents is still not yet ported, and that the verdicts add up to the corpus; asserts
that the fixture files and the round-trip documents are in the corpus and that at least one fixture is compared and
identical; asserts that no document is held out for a ported area and that each of the pattern, clip path, mask,
marker, and image families has compared documents.

#### CanvasNetSvg-ModelRenderer-LegacyBaseline: The Element Path Still Renders The Recorded Output

**Test**: `SvgCodec_LegacyBaseline_RendersTheRecordedOutput`

`SvgLegacyGoldenTests.cs` renders eleven text-free documents through `SvgCodec` alone (unit lengths including a length
at the magnitude limit, strokes with dashes, caps, joins, and a miter limit, rounded and even-odd shapes and an arc,
linear and radial gradients with a transform and a spread method, `use` of a symbol and a group with composed transforms
and a viewport with `slice`, a hand-drawn arrowhead hint, and, for the second part of the port, patterns with units, a
transform, an `href` chain, and a `viewBox`; clip paths and masks on groups and shapes with opacity; markers with
automatic and reversed orientation and a clipping viewport; data URI images with placement, rotation, and
`image-rendering`; and a nested `svg` skipped beside a marker and a hint) and asserts the SHA-256 of the raster size,
all pixel bytes, and the hint codes and counts. The hashes were recorded from the code of `origin/main` before the
helper refactoring of this port, in a separate checkout (the five documents of the second part from a temporary worktree
of `origin/main`), so a refactor that changed both paths identically would fail here. A deliberate change of the
renderer's output must record new hashes and say why.

#### CanvasNetSvg-ModelRenderer-ResourceSafety: The Budgets And Faults Are The Element Renderer's

**Test**: `ModelRenderer_ParityCorpus_PortedDocumentsRenderIdentically`

The corpus includes malformed geometry, a use cycle, a gradient template cycle, oversized coordinates, an overflowing
composed transform, a pattern `href` cycle and self reference, a mask that uses itself and a chain of 110 masks, a
marker that references itself, nested clipped groups around a path of 25,000 characters (the pre-pass geometry budget),
and clipped and patterned uses on a magnified raster that exhaust the effects budget (declined tolerantly, with equal
counters), each of which both paths must reject, decline, or skip alike; the unit verification names the budget tests.

#### CanvasNetSvg-ModelRenderer-FeatureGate: Pending Features Are Reported

**Test**: `ModelRenderer_ParityCorpus_ReportsCoverageAndComparesEnough`

The corpus includes one document per feature that must be held out (text, filter, text held by a dropped element, a
font-relative length, a CSS-wide keyword, a marker `overflow` and a marker reference that inherit, a pattern template
chain, an invalid value, and a position binding); the coverage listing names them, and they are neither compared nor
counted as parity.
