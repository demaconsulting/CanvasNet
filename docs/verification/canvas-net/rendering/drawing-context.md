### DrawingContext Unit Verification Design

The `DrawingContext` unit is verified by `test/DemaConsulting.CanvasNet.Tests/Rendering/DrawingContextTests.cs`.

### Verification Approach

- **Stack semantics**: `DrawingContext_Save_ThenRestore_RestoresPreviousTransform` and
  `DrawingContext_Save_NestedSaveRestore_UnwindsInLifoOrder` verify Save/Restore behavior;
  `DrawingContext_Restore_OnEmptyStack_ThrowsInvalidOperationException` verifies the empty-stack throw.
- **Transform-independent Clear**: `DrawingContext_Clear_DelegatesToSurfaceClear_ProducesByteIdenticalOutput`
  compares `DrawingContext.Clear`'s output byte-for-byte against calling `Surface.Clear` directly;
  `DrawingContext_Clear_WithNonIdentityTransform_StillFillsWholeSurfaceIdentically` proves a non-identity
  `CurrentTransform` has no effect on `Clear`'s result, unlike every fill/stroke member.
- **Composition order**: `DrawingContext_Translate_ThenTranslate_ComposesAdditively`,
  `DrawingContext_RotateDegrees_ThenTranslate_AppliesTranslationInRotatedFrame`, and
  `DrawingContext_Translate_ThenRotateDegrees_AppliesRotationInTranslatedFrame` verify prepend
  composition.
- **Byte-identical no-transform**: `DrawingContext_FillPath_NoTransform_ProducesByteIdenticalOutputToPathFillerFill`
  and `DrawingContext_StrokePath_NoTransform_ProducesByteIdenticalOutputToPathStrokerPlusPathFiller`
  compare the surface byte-for-byte against direct `PathFiller`/`PathStroker` output at identity.
- **Observable transform**: `DrawingContext_FillPath_WithTranslate_ShiftsOutputByExpectedPixels`
  verifies pixels shift by the translation applied.
- **Validation**: null-surface, null-path, null-gradient, null-style, and invalid fill-rule
  tests cover the validation contract.
- **Surface ownership (no requirement link)**:
  `DrawingContext_Surface_DisposedExternally_DrawingContextDoesNotThrowFromAccessingSurfaceProperty` is a
  design-intent regression test confirming `DrawingContext` holds a non-owning reference to its wrapped
  `Surface` — it disposes the `Surface` externally, then confirms accessing `DrawingContext.Surface`
  itself does not throw, proving `DrawingContext` adds no ownership check of its own.

### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None required; every test uses only in-process `Surface`/`Path`/`Gradient`/
  `StrokeStyle` public APIs
- **Isolation**: Each test constructs its own `Surface` and `DrawingContext` fixture, with no shared
  state between tests

### Acceptance Criteria

A unit test run passes when every scenario below passes without error or unexpected exception,
and when every named test method listed for each requirement ID passes across every target
framework.

### Test Scenarios

#### CanvasNet-Rendering-DrawingContext-Save: Save Pushes the Current Transform

**Test**: `DrawingContext_Save_ThenRestore_RestoresPreviousTransform`

Verifies `Save` pushes the current transform onto the transform stack.

#### CanvasNet-Rendering-DrawingContext-Clear: Clear Fills the Whole Surface Independent of the Current Transform

**Tests**: `DrawingContext_Clear_DelegatesToSurfaceClear_ProducesByteIdenticalOutput`,
`DrawingContext_Clear_WithNonIdentityTransform_StillFillsWholeSurfaceIdentically`

Compares `DrawingContext.Clear`'s output byte-for-byte against calling `Surface.Clear` directly, and
proves a non-identity `CurrentTransform` has no effect on `Clear`'s result, unlike every
fill/stroke member.

#### CanvasNet-Rendering-DrawingContext-Restore: Restore Pops the Transform Stack

**Tests**: `DrawingContext_Save_ThenRestore_RestoresPreviousTransform`,
`DrawingContext_Save_NestedSaveRestore_UnwindsInLifoOrder`

Verifies `Restore` pops the transform stack and replaces the current transform with the popped
value, including LIFO ordering across nested `Save`/`Restore` pairs.

#### CanvasNet-Rendering-DrawingContext-RestoreEmpty: Restore on an Empty Stack Throws

**Test**: `DrawingContext_Restore_OnEmptyStack_ThrowsInvalidOperationException`

Verifies `Restore` throws `InvalidOperationException` when called with an empty transform stack.

#### CanvasNet-Rendering-DrawingContext-Translate: Translate Prepends a Translation to the Current Transform

**Tests**: `DrawingContext_Translate_ThenTranslate_ComposesAdditively`,
`DrawingContext_FillPath_WithTranslate_ShiftsOutputByExpectedPixels`

Verifies repeated `Translate` calls compose additively, and that a translated `DrawingContext` shifts
filled output by the expected number of pixels.

#### CanvasNet-Rendering-DrawingContext-RotateDegrees: RotateDegrees Prepends a Degree-Specified Rotation

**Tests**: `DrawingContext_RotateDegrees_ThenTranslate_AppliesTranslationInRotatedFrame`,
`DrawingContext_Translate_ThenRotateDegrees_AppliesRotationInTranslatedFrame`

Verifies `RotateDegrees` composes with `Translate` in prepend order, matching HTML5 Canvas/Skia
composition semantics regardless of call order.

#### CanvasNet-Rendering-DrawingContext-FillPath: FillPath Bakes the Current Transform Into the Filled Path

**Tests**: `DrawingContext_FillPath_NoTransform_ProducesByteIdenticalOutputToPathFillerFill`,
`DrawingContext_FillPath_WithTranslate_ShiftsOutputByExpectedPixels`

Verifies the solid-color `FillPath` overload bakes the current transform into the path before
delegating to `Drawing.PathFiller.Fill`.

#### CanvasNet-Rendering-DrawingContext-FillPathGradient: Gradient FillPath Bakes the Transform Into Path and Gradient Mapping

**Test**: `DrawingContext_FillPath_GradientWithRotateAndTranslate_MatchesPreTransformedGradientFill`

Verifies the gradient-paint `FillPath` overload bakes the current transform into both the path
and the gradient's own coordinate mapping (via `Gradient.WithTransform`), so the gradient
continues to visually follow the filled shape under a translated or rotated `DrawingContext`.

#### CanvasNet-Rendering-DrawingContext-StrokePath: StrokePath Bakes the Current Transform Into the Stroked Path

**Test**: `DrawingContext_StrokePath_NoTransform_ProducesByteIdenticalOutputToPathStrokerPlusPathFiller`

Verifies `StrokePath` bakes the current transform into the path before delegating to
`Drawing.PathStroker.Stroke` plus `Drawing.PathFiller.Fill`.

#### CanvasNet-Rendering-DrawingContext-Identity: Identity Transform Matches Direct PathFiller/Stroker Calls Byte-for-Byte

**Tests**: `DrawingContext_FillPath_NoTransform_ProducesByteIdenticalOutputToPathFillerFill`,
`DrawingContext_StrokePath_NoTransform_ProducesByteIdenticalOutputToPathStrokerPlusPathFiller`,
`DrawingContext_Constructor_WithSurface_HasIdentityTransform`

Verifies a newly constructed `DrawingContext` starts at the identity transform, and that filling/stroking
at identity produces byte-identical output to calling `PathFiller`/`PathStroker` directly.

#### CanvasNet-Rendering-DrawingContext-Validation: Invalid Arguments Are Rejected

**Tests**: `DrawingContext_Constructor_WithNullSurface_ThrowsArgumentNullException`,
`DrawingContext_FillPath_NullPath_ThrowsArgumentNullException`,
`DrawingContext_FillPath_NullGradient_ThrowsArgumentNullException`,
`DrawingContext_StrokePath_NullStyle_ThrowsArgumentNullException`,
`DrawingContext_FillPath_InvalidFillRule_ThrowsArgumentOutOfRangeException`

Verifies a `null` `Surface` constructor argument, a `null` `Path` argument to fill or stroke, a
`null` `Gradient` argument to the gradient-paint `FillPath` overload, and a `null` `StrokeStyle`
argument to stroke are all rejected with `ArgumentNullException`, and an invalid fill rule is
rejected with `ArgumentOutOfRangeException`.

### Traceability

Every requirement in `docs/reqstream/canvas-net/rendering/drawing-context.yaml` links to one or more of
these tests.
