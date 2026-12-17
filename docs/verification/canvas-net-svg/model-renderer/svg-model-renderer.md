### SvgModelRenderer Unit Verification Design

This document describes the unit-level verification strategy for the `SvgModelRenderer` unit.

#### Verification Approach

`SvgModelRendererTests.cs` renders inline documents through `SvgReader` and `SvgModelRenderer` and asserts the pixels
of each feature area at known positions (a rectangle's interior, a circle's stroke but not its hollow, a letterboxed
viewport, a symbol's fitted box, the ends of a gradient and its fallback, a folded opacity). Each render budget is
proved against the element renderer: the same document is rendered through `SvgCodec` and through the model renderer
and both must throw an `InvalidDataException` with the **same message** (a chain of 34 uses, 17 levels of doubling use
fan-out, element nesting reached through eight levels of use wrappers, and a path and a point list that are within the
reader's budget once and over the render budget when drawn twice), and a path that is exactly at the geometry budget
renders in both. The arrowhead hint is compared with the element renderer's, and shown absent for shapes reached
through a use. Faults are proved where reached and where not. The wider evidence is the parity harness of the subsystem
verification design.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None
- **Isolation**: Each test builds its own document and surface; no files, fonts, or shared state
- **Time**: no timing is asserted; the budget tests prove the limit error and the work charged

#### Acceptance Criteria

A unit test run passes when every scenario below passes on every target framework in the CI matrix.

#### Test Scenarios

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-ViewportAndStructure: The Viewport And Structure Match

**Tests**: `SvgModelRenderer_Render_ViewBoxAspectRatio_MeetLetterboxesAndSliceCrops`,
`SvgModelRenderer_Render_UseOfSymbol_FitsTheSymbolViewBox`, `SvgModelRenderer_Render_SymbolInPlace_IsDrawnAsAGroup`,
`SvgModelRenderer_Render_Switch_DrawsTheFirstAcceptableChild`,
`SvgModelRenderer_Render_SwitchSkipsDescriptiveAndConditionalUnknownChildren_LikeTheElementRenderer`,
`SvgModelRenderer_Render_NestedTransforms_PositionTheShape`,
`SvgModelRenderer_Render_MalformedRootViewBox_IsRejectedLikeTheElementRenderer`

Renders a square viewBox into a 40 by 20 raster with `meet` and `slice` and asserts the bars and the fill; draws a
symbol at 40 by 40 and asserts its edges; draws a symbol in place in both paths; asserts that a `switch` skips a
`foreignObject` and a child that needs an extension, and (in both paths) a leading `title`, `desc`, `metadata`, and an
unknown element that requires an extension or `#Extensibility`; the parity corpus adds empty and all-failing switches,
`systemLanguage` match and mismatch, and a nested switch; composes two translations and a scale and asserts the
rectangle's position; asserts that a malformed viewBox is rejected by both paths.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-ShapesAndPaint: Shapes And Paint Draw As Expected

**Tests**: `SvgModelRenderer_Render_ShapesDocument_PaintsExpectedColors`,
`SvgModelRenderer_Render_Gradients_InterpolateAndFallBack`,
`SvgModelRenderer_Render_NestedOpacity_MultipliesIntoTheAlpha`,
`SvgModelRenderer_Render_InheritAndUnset_MatchTheElementRenderer`,
`SvgModelRenderer_Render_NotYetPortedContent_IsSkippedWithoutFailing`,
`SvgModelRenderer_PathData_WorkCountsTheExecutedCommands`

Asserts the colors of a rect, a stroked circle, and a polygon and untouched transparency; asserts red at the left of a
gradient, blue at the right, a mix between, and a fallback color for a missing reference; asserts the alpha of
half-opacity red at half fill opacity; asserts that `inherit` and `unset` on the fill, stroke, and stroke width, and
`unset` and `inherit` on the opacity under a translucent parent (initial 1, and the parent's own), give the same pixels
through the model renderer and the element renderer; asserts that text, an image, and a nested svg draw nothing and do
not fail;
asserts the command count the reader records for path data.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-UnitLengthPrecision: Unit Lengths Match At The Magnitude Limit

**Test**: `SvgModelRenderer_Render_UnitLengthAtTheMagnitudeLimit_MatchesElementRenderer`

Renders a rectangle whose width is `10416.6666in`, `10416.66666666in`, `10416in`, `999999.99px`, `1e6px`, and
`264583.3333mm` (all within the 1,000,000 px limit; the first is 999,999.9936 px, which a float would round over it)
through the parity harness and asserts exact parity for each; asserts that `10416.6667in`, `10417in`, `1000000.01px`,
and `264583.3334mm` are rejected by both paths with the same magnitude message.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-Budgets: The Budgets Are The Element Renderer's

**Tests**: `SvgModelRenderer_Render_UseChainTooDeep_ThrowsLikeTheElementRenderer`,
`SvgModelRenderer_Render_UseFanOut_ExceedsTotalElementBudgetLikeTheElementRenderer`,
`SvgModelRenderer_Render_NestingThroughUse_ExceedsElementDepthLikeTheElementRenderer`,
`SvgModelRenderer_Render_PathUsedRepeatedly_ExceedsGeometryBudgetLikeTheElementRenderer`,
`SvgModelRenderer_Render_PolylineUsedRepeatedly_ExceedsGeometryBudgetLikeTheElementRenderer`,
`SvgModelRenderer_Render_PathJustInsideGeometryBudget_Renders`,
`SvgModelRenderer_Render_PortedDocument_ChargesNoEffectWork`

Asserts equal exception messages in both paths for each budget, a render at exactly the geometry budget, and that the
effects work counters (offscreen surfaces, work charged, rejected charges) are equal and zero for a document without
effects.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-DeferredFaults: Faults Are Thrown Where Reached

**Tests**: `SvgModelRenderer_Render_DeferredFault_IsThrownOnlyWhereReached`,
`SvgModelRenderer_Render_MalformedRadiusOnEmptyRect_ThrowsWhereTheElementRendererDoesNot`,
`SvgModelRenderer_Render_UnusableArguments_Throw`

Asserts that a bad rectangle in an unreferenced `defs` is ignored and the same rectangle drawn through a use throws and
names the attribute; asserts the documented difference (an empty rectangle with a malformed radius draws nothing in
the element renderer and throws in the model renderer); asserts the argument exceptions.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-ArrowheadHints: The Hint Matches

**Test**: `SvgModelRenderer_Render_HandDrawnArrowhead_ReportsTheSameHint`

Renders a connector with a hand-drawn head in both paths and asserts one identical hint naming the head by its id, and
that the same shapes reached through a use report nothing.
