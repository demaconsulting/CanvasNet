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
- **Isolation**: Each test builds its own document and surface; no files or shared state; text uses the bundled fonts
  only
- **Time**: no timing is asserted; the budget tests prove the limit error and the work charged

#### Acceptance Criteria

A unit test run passes when every scenario below passes on every target framework in the CI matrix.

#### Test Scenarios

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-ViewportAndStructure: The Viewport And Structure Match

**Tests**: `SvgModelRenderer_Render_ViewBoxAspectRatio_MeetLetterboxesAndSliceCrops`,
`SvgModelRenderer_Render_UseOfSymbol_FitsTheSymbolViewBox`, `SvgModelRenderer_Render_SymbolInPlace_IsNotDrawn`,
`SvgModelRenderer_Render_Switch_DrawsTheFirstAcceptableChild`,
`SvgModelRenderer_Render_SwitchSkipsDescriptiveAndConditionalUnknownChildren_LikeTheElementRenderer`,
`SvgModelRenderer_Render_NestedTransforms_PositionTheShape`,
`SvgModelRenderer_Render_MalformedRootViewBox_IsRejectedLikeTheElementRenderer`

Renders a square viewBox into a 40 by 20 raster with `meet` and `slice` and asserts the bars and the fill; draws a
symbol at 40 by 40 and asserts its edges; draws a symbol in place, which the element renderer draws and the model
renderer does not (SVG 2); asserts that a `switch` skips a `foreignObject` and a child that needs an extension, and (in
both paths) a leading `title`, `desc`, `metadata`, and an unknown element that requires an extension or
`#Extensibility`; the parity corpus adds empty and all-failing switches, `systemLanguage` match and mismatch, and a
nested switch; composes two translations and a scale and asserts the rectangle's position; asserts that a malformed
viewBox is rejected by both paths.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-ShapesAndPaint: Shapes And Paint Draw As Expected

**Tests**: `SvgModelRenderer_Render_ShapesDocument_PaintsExpectedColors`,
`SvgModelRenderer_Render_Gradients_InterpolateAndFallBack`,
`SvgModelRenderer_Render_NestedOpacity_MultipliesIntoTheAlpha`,
`SvgModelRenderer_Render_InheritAndUnset_MatchTheElementRenderer`,
`SvgModelRenderer_Render_UnresolvedImageAndNestedSvg_AreSkippedWithoutFailing`,
`SvgModelRenderer_PathData_WorkCountsTheExecutedCommands`

Asserts the colors of a rect, a stroked circle, and a polygon and untouched transparency; asserts red at the left of a
gradient, blue at the right, a mix between, and a fallback color for a missing reference; asserts the alpha of
half-opacity red at half fill opacity; asserts that `inherit` and `unset` on the fill, stroke, and stroke width, and
`unset` and `inherit` on the opacity under a translucent parent (initial 1, and the parent's own), give the same pixels
through the model renderer and the element renderer; asserts that an image with an external reference and no resolver
draws nothing without failing, and that a nested svg is not drawn; asserts the command count the reader records for path
data.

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
`preserveAspectRatio` is fitted by the plain scale (matching the element renderer) while one asking to slice is twice
as large.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-Images: Images Decode Data URIs And Ask The Host

**Tests**: `SvgModelRenderer_Render_Image_DrawsDataUrisAndNothingElse`,
`SvgModelRenderer_Render_ImageResolver_IsAskedForTheDeviceSize`

Draws a 4 by 4 PNG and asserts its four quadrant colors, and that a file reference, a fragment, and a data URI of an SVG
draw nothing; asserts that the resolver of the harness receives exactly one request, at the device size (40 by 20
under `scale(2)`), for a painted image, none for an unpainted one or a data URI, and the same pixels and requests as the
element renderer.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-NestedSvg: A Nested svg Is Skipped

**Test**: `SvgModelRenderer_Render_NestedSvg_IsSkippedButItsContentCanBeUsed`

Asserts that a nested svg draws nothing while a use of a rectangle inside it draws the rectangle, with pixels equal to
the element renderer's.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-EffectsBudgets: The Effects Budgets Are The Element Renderer's

**Tests**: `SvgModelRenderer_Render_NestedClippedGroupsAroundLongPath_ExceedsPrePassGeometryBudget`,
`SvgModelRenderer_Render_MaskChainAndMarkerCycle_ExceedTheirDepthLimits`,
`SvgModelRenderer_Render_ManyClippedMagnifiedUses_DeclineTheEffectsBudgetLikeTheElementRenderer`,
`SvgModelRenderer_Render_NestedClippedGroupsAroundBlankPathData_ChargeItsLengthToThePrePass`,
`SvgModelRenderer_Render_ManyMagnifiedPatternStrokes_ChargeEveryAllocatedSurfaceBeforeAllocating`

Asserts the same message in both paths for 90 clipped groups around a path of 25,000 characters (the pre-pass geometry
budget) and around a path whose `d` holds 25,000 blanks (drawn as nothing, yet charged by its length), for a chain of
110 masks (element depth), and for a marker that references itself (marker depth); renders eight clipped uses of a
magnified line and asserts that charges were declined and that the rejected charges, the work charged, the surfaces and
pixels allocated, and the raster equal the element renderer's; renders fourteen pattern strokes of a magnified line and
asserts the same, plus that the pixels allocated equal the work charged (the tile and both region buffers are charged
before they are allocated, so a declined pattern allocates nothing) and stay within the 50,000,000 unit budget.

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
`SvgModelRenderer_Render_UnusableArguments_Throw`,
`SvgModelRenderer_Render_FaultsInEffectContent_AreThrownOnlyWhereTheContentIsUsed`

Asserts that a bad rectangle in an unreferenced `defs` is ignored and the same rectangle drawn through a use throws and
names the attribute; asserts the documented difference (an empty rectangle with a malformed radius draws nothing in
the element renderer and throws in the model renderer); asserts the argument exceptions; asserts that a malformed `line`
child of a clip path is never read, a malformed drawn clip shape and malformed mask content are rejected by both paths,
and unused definitions never fault.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-ArrowheadHints: The Hint Matches

**Tests**: `SvgModelRenderer_Render_HandDrawnArrowhead_ReportsTheSameHint`,
`SvgModelRenderer_Render_Hints_FollowMarkersAndExcludeEffectContent`

Renders a connector with a hand-drawn head in both paths and asserts one identical hint naming the head by its id, and
that the same shapes reached through a use report nothing; asserts that a connector with a marker at its end reports no
hint, the same connector without one reports a hint, and the same shapes inside a pattern report nothing.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-FontCascade: The Font Cascade And Font-Relative Lengths Match

**Tests**: `SvgModelRenderer_Render_FontRelativeLengths_FollowTheFontCascade`,
`SvgReader_Read_FontShorthand_ExpandsBelowTheLonghands`

Renders documents whose `em`, `ex`, `rem`, and `ch` lengths depend on a font size, a family, a shorthand, and a root
size in both paths and asserts identical pixels; asserts that the reader expands the `font` shorthand into longhands
that rank below the longhands written beside it.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-Text: Text Is Laid Out And Drawn Like The Element Renderer

**Tests**: `SvgModelRenderer_Render_Text_DrawsTheSamePixelsAsTheElementRenderer`,
`SvgModelRenderer_Render_InvalidTextPositionEntry_IsRejectedLikeTheElementRenderer`,
`SvgReader_Read_TextContent_KeepsAnchorsAndTombstonesWithTheirText`

Renders text with position lists, anchors, spacing, tspan, an `a` element, and white space in both paths and asserts
identical pixels and identical reports; asserts that an x or y entry that is not a length is rejected with the message
of the element renderer; asserts that the reader keeps an anchor as a span and keeps the text of a dropped element on
its tombstone.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-UnsupportedText: Unsupported Text Is Reported Alike

**Tests**: `SvgModelRenderer_Render_TextPath_IsReportedAsNotDrawnLikeTheElementRenderer`,
`SvgModelRenderer_Render_UnsupportedPropertyOnAnAncestor_IsReportedForTheText`,
`SvgModelRenderer_Render_SkippedContentHoldingText_IsReported`

Asserts the same unsupported-feature codes, counts, and messages as the element renderer for a `textPath`, for an
unsupported property on the text or on an ancestor, and for text inside a foreignObject, an unknown element, a nested
svg, and a switch with no drawable child.

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-Filters: Filters Match Primitive By Primitive

**Tests**: `SvgModelRenderer_Render_FilterFlood_FillsTheRegionAndChargesTheSameWork`,
`SvgModelRenderer_Render_FilterChain_NamedResultsAndSubregions_MatchTheElementRenderer`,
`SvgModelRenderer_Render_FilterOverTheWorkBudget_IsNotApplied`,
`SvgModelRenderer_Render_FilterPrimitiveOutOfRange_IsRejectedLikeTheElementRenderer`,
`SvgReader_Read_FilterColorStyleAndLineHeightAttribute_AreReportedAndIgnoredAsTheSpecSays`

Asserts that a flood fills the filter region and charges the work counters the element renderer charges; that a chain of
named results and subregions gives the same pixels; that a filter over the work guard is not applied; that a convolution
order out of range is rejected with the same message; and that the reader reports a flood color set by a style sheet and
ignores a line-height attribute (`line-height` is not a presentation attribute, SVG 2).

##### CanvasNetSvg-ModelRenderer-SvgModelRenderer-PositionBindings: Position Bindings Place And Report

**Tests**: `SvgModelRenderer_Render_PositionBinding_PositionsTheElementAndReportsIt`,
`SvgModelRenderer_Render_UnresolvedPositionBinding_KeepsTheNumbersAndReportsTheCode`,
`SvgReader_Read_PositionBinding_KeepsItsSourceOutOfEquality`

Asserts that a bound element is painted at the matched point, rounded to three decimals, and reported; that a binding
that cannot be resolved keeps its written numbers and reports its code; and that the source of a binding takes no part
in model equality.
