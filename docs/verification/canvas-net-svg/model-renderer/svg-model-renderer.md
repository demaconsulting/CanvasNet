### SvgModelRenderer Unit Verification Design

This document describes the unit-level verification strategy for the `SvgModelRenderer` unit.

#### Verification Approach

`SvgModelRendererTests.cs` renders inline documents through `SvgReader` and `SvgModelRenderer` and asserts the pixels
of each feature area at known positions (a rectangle's interior, a circle's stroke but not its hollow, a letterboxed
viewport, a symbol's fitted box, the ends of a gradient and its fallback, a folded opacity). Each render budget is
proved by a document that breaks it, which must throw an `InvalidDataException` with the limit message (a chain of 34
uses, 17 levels of doubling use fan-out, element nesting reached through eight levels of use wrappers, and a path and a
point list that are within the reader's budget once and over the render budget when drawn twice), and a path that is
exactly at the geometry budget renders. The arrowhead hint is checked for its message, and shown absent for shapes
reached through a use. Faults are proved where reached and where not. The wider evidence is the golden corpus of the
subsystem verification design.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None
- **Isolation**: Each test builds its own document and surface; no files or shared state; text uses the bundled fonts
  only
- **Time**: no timing is asserted; the budget tests prove the limit error and the work charged

#### Acceptance Criteria

A unit test run passes when every scenario below passes on every target framework in the CI matrix.

#### Test Scenarios

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-ViewportAndStructure: The Viewport And Structure Position The Content

**Tests**: `SvgModelRenderer_Render_ViewBoxAspectRatio_MeetLetterboxesAndSliceCrops`,
`SvgModelRenderer_Render_UseOfSymbol_FitsTheSymbolViewBox`, `SvgModelRenderer_Render_SymbolInPlace_IsNotDrawn`,
`SvgModelRenderer_Render_Switch_DrawsTheFirstAcceptableChild`,
`SvgModelRenderer_Render_SwitchSkipsDescriptiveAndConditionalUnknownChildren`,
`SvgModelRenderer_Render_NestedTransforms_PositionTheShape`,
`SvgModelRenderer_Render_MalformedRootViewBox_IsRejected`, `SvgCodec_Load_RootTransform_IsAppliedToTheViewport`

Renders a square viewBox into a 40 by 20 raster with `meet` and `slice` and asserts the bars and the fill; draws a
symbol at 40 by 40 and asserts its edges; draws a symbol in place, which draws nothing (SVG 2); asserts that a `switch`
skips a `foreignObject` and a child that needs an extension, and a leading `title`, `desc`, `metadata`, and an unknown
element that requires an extension or `#Extensibility`; the golden corpus adds empty and all-failing switches,
`systemLanguage` match and mismatch, and a nested switch; draws a 40 by 40 square in a 100 by 100 document at twice the
size with a root `transform` of `translate(50 50)` and of `scale(.5)` and asserts the pixels where the transform puts it
(the units of the document, not of the pixels); composes two translations and a scale and asserts the rectangle's
position; asserts that a malformed viewBox is rejected.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-ShapesAndPaint: Shapes And Paint Draw As Expected

**Tests**: `SvgModelRenderer_Render_ShapesDocument_PaintsExpectedColors`,
`SvgModelRenderer_Render_Gradients_InterpolateAndFallBack`,
`SvgModelRenderer_Render_NestedOpacity_MultipliesIntoTheAlpha`,
`SvgModelRenderer_Render_InheritAndUnset_ResolveAsTheCascadeSays`,
`SvgModelRenderer_Render_UnresolvedImage_IsSkippedWithoutFailing`

Asserts the colors of a rect, a stroked circle, and a polygon and untouched transparency; asserts red at the left of a
gradient, blue at the right, a mix between, and a fallback color for a missing reference; asserts the alpha of
half-opacity red at half fill opacity; asserts that `inherit` and `unset` on the fill, stroke, and stroke width, and
`unset` and `inherit` on the opacity under a translucent parent (initial 1, and the parent's own), give the pixels of
CSS Cascade 4 (`unset` on the inherited `stroke` is `inherit`); asserts that an image with an external reference and no
resolver draws nothing without failing; asserts the command count the reader records
for path data.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-Patterns: Patterns Tile And Inherit Content

**Tests**: `SvgModelRenderer_Render_Pattern_RepeatsTheTileAndInheritsContentThroughHref`,
`SvgModelRenderer_Render_PatternOnFlatBox_PaintsTheFallbackColor`

Fills a rectangle with a 10 by 10 tile whose content comes through an `href` chain and asserts the red square repeating
every 10 units with clear space between; strokes a horizontal line with a bounding box pattern and asserts the fallback
color.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-ClipPathsAndMasks: Clips And Masks Attenuate The Buffer

**Tests**: `SvgModelRenderer_Render_ClipPath_ClipsToTheUnionOfItsShapes`,
`SvgModelRenderer_Render_ClipPath_IgnoresLinesGroupsAndUses`, `SvgModelRenderer_Render_Mask_ScalesAlphaByLuminance`,
`SvgModelRenderer_Render_ClippedGroupWithOpacity_AppliesTheOpacityOnce`

Clips a rectangle to a circle and another to the right half of its box (`objectBoundingBox`) and asserts inside,
outside, and the half; asserts that a clip of a line, a group, and a use clips everything while a rect after a use still
counts; masks with white, black, and half-opaque white and asserts opaque, clear, and about half alpha; asserts that two
overlapping rectangles in a half-opaque clipped group are exactly as transparent in the overlap as outside it.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-Markers: Markers Are Placed, Oriented, And Clipped

**Tests**: `SvgModelRenderer_Render_MarkerEnd_IsPlacedAndOrientedAtTheVertex`,
`SvgModelRenderer_Render_MarkerOverflow_ClipsUnlessVisible`,
`SvgModelRenderer_Render_MarkerAspectRatio_ExplicitValueChangesTheFit`

Asserts that a bar marker extends along the line direction from the end of a horizontal and of a vertical line; that a
marker content larger than its viewport is clipped unless `overflow` is visible; and that a marker without
`preserveAspectRatio` is fitted by the specification default (`xMidYMid meet`) while one asking to slice is twice as
large.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-Images: Images Decode Data URIs And Ask The Host

**Tests**: `SvgModelRenderer_Render_Image_DrawsDataUrisAndNothingElse`,
`SvgModelRenderer_Render_ImageResolver_IsAskedForTheDeviceSize`

Draws a 4 by 4 PNG and asserts its four quadrant colors, and that a file reference, a fragment, and a data URI of an SVG
draw nothing; asserts that the resolver of the golden tests receives exactly one request, at the device size (40 by 20
under `scale(2)`), for a painted image, none for an unpainted one or a data URI, and that the returned picture is drawn
one to one.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-NestedSvg: A Nested svg Is Drawn In Its Viewport

**Tests**: `SvgModelRenderer_Render_NestedSvg_IsDrawnAndItsContentCanBeUsed`,
`SvgModelRenderer_Render_NestedSvgNestedFiftyDeep_IsDrawn`,
`SvgModelRenderer_Render_NestedSvgFanOutThroughUse_ExceedsTheElementBudget`

Asserts that a nested svg draws its content in place and through a use of a rectangle inside it; that fifty nested
svg elements are all drawn, each in the viewport of its parent; and that twenty levels of nested svg elements with two
uses each, a million elements, are rejected by the element budget with its message. The viewport itself is verified
against the specification by the `Conformance_NestedSvg_*` tests of the subsystem.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-OpacityGroups: Opacity Layers Are Charged And Bounded

**Tests**: `SvgModelRenderer_Render_OpacityGroup_ChargesItsLayerBeforeAllocating`,
`SvgModelRenderer_Render_ManyOpacityGroupsOnALargeRaster_DeclineTheEffectsBudgetAndStillPaint`

Renders a half-transparent group of two overlapping rectangles and asserts that exactly one layer of the painted box
(100 by 40, 4,000 units) is charged and allocated, and that the overlap is the front rectangle at half alpha; renders
ninety such groups on an 800 by 800 raster (640,000 units a layer) and asserts that 78 layers are charged and allocated
(49,920,000 of the 50,000,000 units, the pixels allocated equal to the work charged), that the other 12 are declined
and recorded as rejections, and that the declined groups still paint.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-VisibilityAndPaintOrder: Hidden Elements And The Order Of Painting

**Tests**: `Conformance_Visibility_HiddenAndCollapse_PaintNothing`,
`Conformance_PaintOrder_MarkersAreOrderedWithTheFillAndTheStroke`

Asserts through the public API that a hidden rectangle paints neither its fill nor its stroke, and that the three paint
operations of a polygon with a disc marker are painted in the order of each of the fifteen values of `paint-order`
(the pixel where all three cover shows the one painted last). The geometry of a hidden shape is still built, so a
deferred fault and the budgets apply to it as to a visible one; the golden corpus document
`visibility-paint-order-nested-svg` records the output of a hidden rectangle, a stroked path with `paint-order: stroke`,
and a nested svg. The subsystem verification lists the other cases.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-EffectsBudgets: The Effects Budgets Bound The Work

**Tests**: `SvgModelRenderer_Render_NestedClippedGroupsAroundLongPath_ExceedsPrePassGeometryBudget`,
`SvgModelRenderer_Render_MaskChainAndMarkerCycle_ExceedTheirDepthLimits`,
`SvgModelRenderer_Render_ManyClippedMagnifiedUses_DeclineTheEffectsBudget`,
`SvgModelRenderer_Render_ManyMagnifiedPatternStrokes_ChargeEveryAllocatedSurfaceBeforeAllocating`

Asserts the limit message for 90 clipped groups around a path of 25,000 characters (the pre-pass geometry
budget), for a chain of
110 masks (element depth), and for a marker that references itself (marker depth); renders eight clipped uses of a
magnified line and asserts that charges were declined and that the rejected charges, the work charged, the surfaces and
pixels allocated are the recorded ones; renders fourteen pattern strokes of a magnified line and asserts the same, plus
that the pixels allocated equal the work charged (the tile and both region buffers are charged
before they are allocated, so a declined pattern allocates nothing) and stay within the 50,000,000 unit budget.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-UnitLengthPrecision: Unit Lengths Are Exact At The Magnitude Limit

**Test**: `SvgModelRenderer_Render_UnitLengthAtTheMagnitudeLimit_AcceptsAndRejectsExactly`

Renders a rectangle whose width is `10416in` (999,936 px), `999999.99px`, `1e6px`, and `264583mm` (all within the
1,000,000 px limit) and asserts that each renders; asserts that `10417in`, `1000001px`, and `264584mm` are rejected
with the magnitude message. The number the model holds is a float, so the boundary is exact for that number; a literal
of more than seven significant digits within one float step of the limit is not a case.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-Budgets: The Budgets Bound The Work

**Tests**: `SvgModelRenderer_Render_UseChainTooDeep_Throws`,
`SvgModelRenderer_Render_UseFanOut_ExceedsTotalElementBudget`,
`SvgModelRenderer_Render_NestingThroughUse_ExceedsElementDepth`,
`SvgModelRenderer_Render_PathUsedRepeatedly_ExceedsGeometryBudget`,
`SvgModelRenderer_Render_PolylineUsedRepeatedly_ExceedsGeometryBudget`,
`SvgModelRenderer_Render_PathJustInsideGeometryBudget_Renders`,
`SvgModelRenderer_Render_PortedDocument_ChargesNoEffectWork`

Asserts the limit message for each budget, a render at exactly the geometry budget, and that the effects work
counters (offscreen surfaces, work charged, rejected charges) are zero for a document without effects.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-DeferredFaults: Faults Are Thrown Where Reached

**Tests**: `SvgModelRenderer_Render_DeferredFault_IsThrownOnlyWhereReached`,
`SvgModelRenderer_Render_MalformedRadiusOnEmptyRect_ThrowsTheStoredFault`,
`SvgModelRenderer_Render_UnusableArguments_Throw`,
`SvgModelRenderer_Render_FaultsInEffectContent_AreThrownOnlyWhereTheContentIsUsed`

Asserts that a bad rectangle in an unreferenced `defs` is ignored and the same rectangle drawn through a use throws and
names the attribute; asserts that an empty rectangle with a malformed radius throws the stored fault; asserts the
argument exceptions; asserts that a malformed `line` child of a clip path is never read, a malformed drawn clip shape
and malformed mask content are rejected, and unused definitions never fault.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-ArrowheadHints: The Hint Names The Head

**Tests**: `SvgModelRenderer_Render_HandDrawnArrowhead_ReportsTheHint`,
`SvgModelRenderer_Render_Hints_FollowMarkersAndExcludeEffectContent`

Renders a connector with a hand-drawn head and asserts one hint naming the head by its id, and
that the same shapes reached through a use report nothing; asserts that a connector with a marker at its end reports no
hint, the same connector without one reports a hint, and the same shapes inside a pattern report nothing.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-FontCascade: The Font Cascade And Font-Relative Lengths Resolve

**Tests**: `SvgModelRenderer_Render_FontRelativeLengths_FollowTheFontCascade`,
`SvgReader_Read_FontShorthand_ExpandsBelowTheLonghands`,
`SvgFontWeight_Montserrat_BolderAndLighter_ComputeFromInheritedWeightByCssTable`

Renders a document whose `em` and `rem` lengths depend on a font size and a root size and asserts the pixels (the corpus
adds `ex`, `ch`, families, and the shorthand); asserts that the reader expands the `font` shorthand into longhands that
rank below the longhands written beside it; and asserts the relative `font-weight` keywords against the table of CSS
Fonts 4 (see the `FontWeightStyleCascade` scenario of the codec; the corpus document `font:weight-relative-css-table`
records a `lighter` and a `bolder` inside a bold group, which draw Regular and Bold, re-recorded when the keywords began
to be computed instead of keeping the inherited weight).

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-Text: Text Is Laid Out And Drawn

**Tests**: `SvgModelRenderer_Render_Text_DrawsTheRecordedPixels`,
`SvgModelRenderer_Render_InvalidTextPositionEntry_IsRejected`,
`SvgReader_Read_TextContent_KeepsAnchorsAndDropsUnexpectedElements`

Renders text with position lists, anchors, spacing, tspan, and an `a` element and asserts the recorded pixels (the
corpus adds white space and every other rule); asserts that an x or y entry beyond the supported magnitude is rejected;
asserts that the reader keeps an anchor as a span and drops an unexpected element inside text with a finding.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-UnsupportedText: Unsupported Text Is Reported

**Tests**: `SvgModelRenderer_Render_TextPath_IsReportedAsNotDrawn`,
`SvgModelRenderer_Render_UnsupportedPropertyOnAnAncestor_IsReportedForTheText`,
`SvgModelRenderer_Render_DroppedElementsHoldingText_ReportNothing`

Asserts the unsupported-feature codes, counts, and messages for a `textPath` and for an unsupported property on the
text or on an ancestor; asserts that the text of a foreignObject and of an unknown element, which the reader drops, is
not reported, and that the text of a nested svg is drawn and not reported.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-Filters: Filters Are Evaluated Primitive By Primitive

**Tests**: `SvgModelRenderer_Render_FilterFlood_FillsTheRegionAndChargesTheRecordedWork`,
`SvgModelRenderer_Render_FilterChain_NamedResultsAndSubregions_DrawTheMergedResult`,
`SvgModelRenderer_Render_FilterOverTheWorkBudget_IsNotApplied`,
`SvgModelRenderer_Render_FilterPrimitiveOutOfRange_IsRejected`,
`SvgReader_Read_FilterColorStyleAndLineHeightAttribute_AreReadAndIgnoredAsTheSpecSays`

Asserts that a flood fills the filter region and charges the recorded work counters; that a chain of named results and
subregions draws the shadow beside the source; that a filter over the work guard is not applied; that a convolution
order, a turbulence octave count, and a morphology radius out of range are rejected with their limit messages; and that
the reader reads a flood color set by a style sheet as it reads the attribute, without a finding, and ignores a
line-height attribute (`line-height` is not a presentation attribute, SVG 2).

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-PositionBindings: Position Bindings Place And Report

**Tests**: `SvgModelRenderer_Render_PositionBinding_PositionsTheElementAndReportsIt`,
`SvgModelRenderer_Render_UnresolvedPositionBinding_KeepsTheNumbersAndReportsTheCode`,
`SvgReader_Read_PositionBinding_IsKeptInTheNotesOfTheDocument`

Asserts that a bound element is painted at the matched point, rounded to three decimals, and reported; that a binding
that cannot be resolved keeps its written numbers and reports its code; and that the reader keeps the binding
attributes in the notes of the document, not on the node, so they take no part in model equality.
