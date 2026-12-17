## ModelRenderer Subsystem Verification Design

This document describes the subsystem-level verification strategy for the `ModelRenderer` subsystem (the
`SvgModelRenderer` and `SvgModelFeatures` units).

### Verification Approach

The subsystem is verified by the dual-path parity harness in `test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/`.
`SvgParityHarness.cs` renders one document twice: through `SvgCodec` (the XML tree, with a hint handler and a
diagnostics sink) and through `SvgReader`, the typed model, and `SvgModelRenderer` (with the same hint handler and a
diagnostics sink). `SvgModelFeatures` is asked first: a document with any finding is counted as not yet ported, with its
features, and is not compared; every other document must either render to **exactly** the same pixels (byte for byte,
no tolerance), the same hints, and the same effects work counters, or be rejected with an `InvalidDataException` by
both paths; when both paths reject a document, a deterministic limit message (magnitude, nesting, cycle, or budget)
must be identical on both paths and must not be paired with a different reason, while the free-form fault messages,
which the reader and the renderer word differently by design, are exempt. Anything else (different pixels, hints, or
counters, only one path rejecting the document, or rejections for different reasons) is a failure. A separate set of
legacy golden baselines (`SvgLegacyGoldenTests.cs`) pins the output of `SvgCodec` alone to hashes recorded before the
helper refactoring, because the harness cannot see a change that alters both paths identically.
`SvgParityCorpus.cs` supplies the documents: the fixture files of the test project, the inline round-trip
corpus documents, about a hundred focused documents (one feature each, including malformed documents, documents that
break each budget, and documents that must be classified as not yet ported), and a generated matrix (eight shapes
against seven stroke styles, every `preserveAspectRatio` alignment with `meet` and `slice` on three raster shapes,
the same alignments for a `symbol` viewport, and forty transforms). `ModelRendererTests.cs` runs the whole corpus once
and asserts the three properties below. The unit tests of the two units (`SvgModelRendererTests`,
`SvgModelFeaturesTests`) cover each unit in isolation, including every render budget against the element renderer.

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
target framework in the CI matrix, and the coverage assertions hold: at least 150 documents are compared, at least 10
of them are rejected by both paths, and the number of documents at exact parity, rejected by both paths, not yet
ported, and mismatched adds up to the size of the corpus with no mismatch.

### Current Coverage

The test prints the coverage on every run (the standard output of
`ModelRenderer_ParityCorpus_ReportsCoverageAndComparesEnough`). At the end of the first part of the port:

| Verdict | Documents |
| --- | --- |
| Corpus size | 316 |
| At exact parity | 277 |
| Rejected by both paths | 15 |
| Not yet ported | 24 |
| Mismatches | 0 |

The 24 documents not yet ported are held out by text (6), filter (4), markers (3), clip-path (2), mask (2), image (2),
nested svg (2), position bindings (2), font-relative lengths (2), CSS-wide keywords (2), and one each of pattern, text
held by a dropped element, and an invalid value; five of the twelve fixture files are among them
(`InkscapeFilters.svg`, `arrow-markers.svg`, `label-halo.svg`, `text.svg`, `vega-px-font-size.svg`), so seven fixtures
are compared. Remaining areas are listed in the subsystem design (*Porting plan*).

During development the inline documents of the existing `SvgCodecTests` and the other Svg test files (about 475
string literals, each rendered at two raster sizes) were also run through the harness once, outside the checked-in
corpus (they are literals inside test methods and cannot be enumerated at run time): every one that the gate
accepted rendered identically or was rejected by both paths. Two differences between the reader and the element
renderer that this exposed were corrected in the reader (the coordinate magnitude bound and the style sheet
recovery) and a third (the length of a points list) was aligned; they are covered by the reader and cascade tests.

### Test Scenarios

#### CanvasNetSvg-ModelRenderer-PixelParity: Ported Documents Render Identically

**Test**: `ModelRenderer_ParityCorpus_PortedDocumentsRenderIdentically`

Compares the corpus and asserts that no document is a mismatch: the pixels (byte for byte), the arrowhead hints, and the
effects work counters of every ported document are equal.

#### CanvasNetSvg-ModelRenderer-RejectionParity: Rejections Agree On Their Limits

**Tests**: `ModelRenderer_ParityCorpus_PortedDocumentsRenderIdentically`,
`SvgParityHarness_Judge_BothRejected_ComparesTheLimitMessages`

When both paths reject a document, the harness compares the rejection: a deterministic limit message (a magnitude, a
nesting depth, a cycle, or a budget; recognized by its fixed wording) must be identical on both paths, a limit on one
path against any other reason on the other is a mismatch, and two free-form fault messages (which the reader and the
renderer word differently by design) agree. The unit test feeds the judge each combination. The corpus documents
`shape-coordinate-too-large-throws`, `stroke-width-too-large-throws`, `structure-use-cycle-throws`,
`gradient-template-cycle-throws`, and the near-limit length documents exercise the real paths.

#### CanvasNetSvg-ModelRenderer-CorpusCoverage: The Corpus Is Compared And Counted

**Tests**: `ModelRenderer_ParityCorpus_ReportsCoverageAndComparesEnough`,
`ModelRenderer_ParityCorpus_ContainsFixturesAndRoundTripDocuments`

Asserts that enough documents were compared and enough were rejected by both paths that the test cannot pass empty,
and that the verdicts add up to the corpus; asserts that the fixture files and the round-trip documents are in the
corpus and that at least one fixture is compared and identical.

#### CanvasNetSvg-ModelRenderer-LegacyBaseline: The Element Path Still Renders The Recorded Output

**Test**: `SvgCodec_LegacyBaseline_RendersTheRecordedOutput`

`SvgLegacyGoldenTests.cs` renders six text-free documents through `SvgCodec` alone (unit lengths including a length at
the magnitude limit, strokes with dashes, caps, joins, and a miter limit, rounded and even-odd shapes and an arc,
linear and radial gradients with a transform and a spread method, `use` of a symbol and a group with composed
transforms and a viewport with `slice`, and a hand-drawn arrowhead hint) and asserts the SHA-256 of the raster size,
all pixel bytes, and the hint codes and counts. The hashes were recorded from the code of `origin/main` before the
helper refactoring of this port, in a separate checkout, so a refactor that changed both paths identically would fail
here. A deliberate change of the renderer's output must record new hashes and say why.

#### CanvasNetSvg-ModelRenderer-ResourceSafety: The Budgets And Faults Are The Element Renderer's

**Test**: `ModelRenderer_ParityCorpus_PortedDocumentsRenderIdentically`

The corpus includes malformed geometry, a use cycle, a gradient template cycle, oversized coordinates, and an
overflowing composed transform, each of which both paths must reject or skip alike; the unit verification names the
budget tests.

#### CanvasNetSvg-ModelRenderer-FeatureGate: Pending Features Are Reported

**Test**: `ModelRenderer_ParityCorpus_ReportsCoverageAndComparesEnough`

The corpus includes one document per feature that must be held out (text, marker, clip path, mask, filter, pattern,
image, nested svg, text held by a dropped element, a font-relative length, a CSS-wide keyword, an invalid value, and a
position binding); the coverage listing names them, and they are neither compared nor counted as parity.
