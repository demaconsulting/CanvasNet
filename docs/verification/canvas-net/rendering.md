## Rendering Subsystem Verification Design

This document describes the subsystem-level verification strategy for the `Rendering` subsystem
(the `DrawingContext`, `TextRenderer`, `Shapes`, and `WordWrap` units).

### Verification Approach

The `Rendering` subsystem is verified through unit tests under
`test/DemaConsulting.CanvasNet.Tests/Rendering/`: `DrawingContextTests`, `TextRendererTests`,
`ShapesTests`, and `WordWrapTests`. No dedicated subsystem test file exists; subsystem-level
requirements reuse the unit tests, particularly the byte-identical no-transform regression in
`DrawingContextTests` that establishes composition with `Drawing.PathFiller` and `Drawing.PathStroker`.

### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK.
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline.
- **Mocking**: None required; the subsystem uses only in-process CanvasNet public APIs.
- **Fixtures**: Synthetic fonts constructed via `TestSupport/SyntheticFontBuilder` are used
  for `TextRenderer` tests; `DrawingContext` and `Shapes` tests use in-memory `Surface` instances.

### Coverage Summary

- **DrawingContext transform stack**: Save/Restore round-trip and LIFO nesting, empty-stack throw,
  Translate/RotateDegrees prepend composition, and byte-identical output against direct
  PathFiller/PathStroker at identity are all covered in `DrawingContextTests`.
- **TextRenderer**: measurement advance-plus-kerning summation, ascent/descent from font
  metrics, all three alignments, and transform composition under a translated drawing context are
  covered in `TextRendererTests`.
- **Shapes**: fill and stroke output, radius clamping in `FillRoundRect`, and DrawingContext
  current-transform propagation are covered in `ShapesTests`.
- **WordWrap**: greedy packing without splitting a word group, line breaks, position-dependent
  widths, both precisions, and argument validation are covered in `WordWrapTests`.

### Acceptance Criteria

The `Rendering` subsystem's verification passes when every requirement-tagged test named in the
`DrawingContext`, `Shapes`, `TextRenderer`, and `WordWrap` unit verification designs (`rendering/drawing-context.md`,
`rendering/shapes.md`, `rendering/text-renderer.md`, `rendering/word-wrap.md`) passes without error
or unexpected exception, on every target framework in this repository's CI matrix.

### Test Scenarios

This subsystem has no dedicated subsystem-level test scenarios of its own beyond the unit-level
scenarios it is composed from; subsystem-level requirements reuse the `DrawingContext`, `TextRenderer`,
`Shapes`, and `WordWrap` unit tests directly:

- **DrawingContext** — transform-stack semantics (Save/Restore/RotateDegrees/Translate), transform-independent
  `Clear`, byte-identical no-transform output against direct `Drawing.PathFiller`/
  `Drawing.PathStroker` calls, and observable output under a non-identity transform; see
  `rendering/drawing-context.md` for the complete named-scenario list
- **TextRenderer** — measurement (advance-plus-kerning summation, ascent/descent from font
  metrics), all three text alignments, and transform composition under a translated or rotated
  drawing context; see `rendering/text-renderer.md` for the complete named-scenario list
- **Shapes** — `Rect`/`RoundRect`/`Circle` fill and stroke helpers, radius clamping, and
  `DrawingContext` current-transform propagation; see `rendering/shapes.md` for the complete
  named-scenario list
- **WordWrap** — greedy packing that never splits a word group, explicit line breaks,
  position-dependent token widths in single and double precision, and argument validation; see
  `rendering/word-wrap.md` for the complete named-scenario list

### Traceability

Every requirement in `docs/reqstream/canvas-net/rendering.yaml` and in the four unit
requirement documents `rendering/drawing-context.yaml`, `rendering/text-renderer.yaml`,
`rendering/shapes.yaml`, and `rendering/word-wrap.yaml` links to one or more of these tests.
