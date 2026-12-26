## SvgCodec Unit Verification Design

This document describes the unit-level verification strategy for the `SvgCodec` class.

`SvgCodec` is distributed as the separate `DemaConsulting.CanvasNet.Svg` NuGet package (namespace
`DemaConsulting.CanvasNet.Svg`), which references the core `DemaConsulting.CanvasNet` package;
its unit tests live in the sibling `DemaConsulting.CanvasNet.Svg.Tests` project.

### Verification Approach

The `SvgCodec` unit is verified through unit tests that exercise `Load` and `GetInfo` in
isolation, using hand-authored SVG string/stream fixtures (`SvgCodecTests.cs`) for controlled,
targeted coverage of every in-scope construct, malformed-input rejection path, and tolerant
unsupported-construct case, plus a real-file fixture corpus (`SvgFixtureTests.cs`, backed by
`SvgFixtures/*.svg`) for broader, whole-document coverage including a real-font
(`FontFixtures/OpenSans-Regular.ttf`) text-rendering integration test and two real-world,
third-party, Wikimedia-Commons-sourced fixtures (`SvgFixtures/SvgGradient.svg` and
`SvgFixtures/InkscapeFilters.svg`; see `SvgFixtures/WikimediaCommons.LICENSE` for provenance). `Path.GetTempFileName()`
is used for the file-path overload tests. Because `SvgCodec`'s dependencies (`Canvas.Surface`,
`Geometry`, `Drawing`, and `Fonts`) are all sibling in-house units, not external services, no
mocking or stubbing is required. Tests supply an SVG string/stream (and, for text tests, a
synthetic or real `TrueTypeFont`) and assert on rasterized pixel colors/alpha at specific,
hand-computed positions, on `ImageInfo` field values, and on thrown exception types — never on
"no exception thrown" alone, so every test can actually fail if the implementation is wrong.

Every public load of `SvgCodec` reads the document into the typed model and renders it with the model renderer (the one
render path), so these tests verify the reader and the model renderer through the public API. Where a test or this
document names a helper that no longer exists (`ParseCoordinate`, `TryReadNumber`, `RenderElement`,
`ResolveStyledValue`, and the like, the names the rules had in the earlier XML-tree renderer), it names the origin of
the scenario; the behavior asserted is that of the single path, and the places where it follows the specifications and
not the earlier renderer are listed in the compliance table of the *ModelRenderer Subsystem Verification Design*.

Unit tests reside in `SvgCodecTests.cs`, `SvgFixtureTests.cs`, and `SvgDefaultFontTests.cs` (the
default font resolution tests) within the `DemaConsulting.CanvasNet.Svg.Tests` project.

### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None required; `SvgCodec`'s dependencies are all in-house units
  (`Canvas.Surface`, `Geometry`, `Drawing`, `Fonts`)
- **Isolation**: Each test method builds its own SVG string/stream (and, where needed, its own
  synthetic `TrueTypeFont` via `SyntheticFontBuilder`); file-path tests use a uniquely generated
  temporary file deleted in a `finally` block; no shared state between tests

### Unit-Level Test Scenarios

#### CanvasNetSvg-SvgCodec-SvgImageSource: The Image Source For `.svg` Files

**Tests**: `SvgImageSource_Render_NoRequestedSize_DrawsNaturalSizeOnTransparentBackground`,
`SvgImageSource_Render_RequestedSize_DrawsAtThatSize`,
`SvgImageSource_Render_SizeBeyondRemainingPixels_IsRefusedBeforeDrawing`,
`SvgImageSource_Render_DirectNaturalSize_NestedPictureBeyondLiveRemaining_IsRefusedBeforeItsSource`,
`SvgImageSource_Render_DirectNaturalSize_NestedPictureWithinLiveRemaining_IsDrawnAndCharged`,
`SvgImageSource_Render_NestedImage_UsesResolverOfRequest`,
`SvgImageSource_Render_NestedImageWithoutResolver_DrawsNothing`,
`SvgImageSource_Render_TwiceForSameRequest_ReturnsDistinctSurfaces`,
`SvgImageSource_Render_InvalidInput_Throws`, `SvgImageSource_Properties_NameExtensionAndNoSchemes`,
`SvgImageSource_Properties_ExtensionsAndSchemesAreReadOnly`

`SvgImageSourceTests.cs` calls `SvgImageSource.Render` with requests built by hand over a 40 by 30 document. Asserts the
natural size
and a transparent background, that a requested 80 by 60 box and a requested width of 80 both give 80 by 60, that the
`image` element of
the document is resolved through the resolver of the request (a recording resolver sees the link and the 20 by 10
placement and its
green surface is drawn), that a 4000 by 4000 size against an `ImageBudget` of 1000 pixels is refused with
`ImageSourceBudgetException` before the document is drawn (16,000,000 and 1000 on the exception, an allocation far below
the 64 MB of the picture) while a budget of exactly 80 by 60 draws; that a natural-size direct render through a real
`FolderImageResolver` of a 100 by 100 SVG file that embeds a 50 by 50 picture charges its own canvas (10,000 pixels)
before the nested picture is resolved, so with a budget of 10,100 the nested picture (2,500) is refused with
`svg-image-too-large` and its counting source is never called (100 pixels remain live) while the outer file is still
drawn, and with a budget of 12,500 the nested picture is drawn through its source and both are charged; that without a
resolver the nested link draws
nothing, that two calls return two surfaces, that
text that is
not an SVG document is `InvalidDataException`, a request without a file `InvalidOperationException`, a null request
`ArgumentNullException`, a canceled request `OperationCanceledException`, the name, extension, and absence of
schemes, and that the extension and scheme lists are read-only (not a `string[]`; `Add` through `IList<string>` throws
`NotSupportedException`).

#### CanvasNetSvg-SvgCodec-LoadBasicShapes: Basic Shapes Rasterize Correctly

**Tests**: `SvgCodec_Load_Rect_RendersFilledRectangle`,
`SvgCodec_Load_RectWithRoundedCorners_CutsCornerButFillsCenter`,
`SvgCodec_Load_RoundedRect_FillMatchesAnalyticRoundedRectangle`,
`SvgCodec_Load_RoundedRect_ZeroRadius_RendersSharpRectangle`,
`SvgCodec_Load_RoundedRect_Stroke_TracesRoundedOutline`,
`SvgCodec_Load_RoundedRect_FillAndStroke_RendersBothFollowingRoundedOutline`,
`SvgCodec_Load_Circle_RendersFilledCircle`, `SvgCodec_Load_Ellipse_RendersElongatedFill`,
`SvgCodec_Load_CircleAndEllipse_FillMatchesAnalyticArea`,
`SvgCodec_Load_Line_RendersStrokedLine`,
`SvgCodec_Load_Polyline_DoesNotCloseBetweenLastAndFirstPoint`,
`SvgCodec_Load_Polygon_RendersClosedFilledShape`,
`SvgCodec_Load_ShapesFixture_RendersExpectedShapeColors`,
`SvgCodec_Load_FromFilePath_ReturnsExpectedPixels`

Renders each basic shape and asserts real pixel colors/alpha at hand-computed positions inside
and outside the shape (for example, a rounded rect's cut corner remains unfilled while its
center is filled; a polyline's implicit-closing edge is absent while a polygon's is present).
The rounded-rect tests use a non-square 200x80 rect (a square rect hides corner-arc endpoint
errors by symmetry) and compare against the analytic rounded rectangle: total antialiased area
(`w*h - (4 - pi)*rx*ry`), ink bounds equal to the rect's bounds, straight-edge positions, and
points just inside and just outside each quarter-ellipse corner, across `rx` only, `ry` only,
both, `auto`, percentage, clamped, and zero radii, plus stroked and fill-plus-stroke forms. The
circle/ellipse area test guards the shared arc helper.
`SvgCodec_Load_ShapesFixture_RendersExpectedShapeColors` exercises the same shapes from a real
file under `SvgFixtures/`; `SvgCodec_Load_FromFilePath_ReturnsExpectedPixels` exercises the
`Load(string, int, int, ...)` file-path overload.

#### CanvasNetSvg-SvgCodec-LoadPathCommands: Path "d" Mini-Language Commands Rasterize Correctly

**Tests**: `SvgCodec_Load_PathWithAbsoluteMoveLineClose_RendersFilledTriangle`,
`SvgCodec_Load_PathWithRelativeMoveLineClose_RendersSameShapeAsAbsolute`,
`SvgCodec_Load_PathWithHorizontalAndVerticalLines_RendersRectangle`,
`SvgCodec_Load_PathWithCubicBezier_RendersFilledCurvedShape`,
`SvgCodec_Load_PathWithSmoothCubicBezier_RendersFilledShape`,
`SvgCodec_Load_PathWithQuadraticBezier_RendersFilledShape`,
`SvgCodec_Load_PathWithSmoothQuadraticBezier_RendersFilledShape`,
`SvgCodec_Load_PathWithArc_RendersFilledHalfDisc`,
`SvgCodec_Load_PathDrawAfterCloseWithoutMoveTo_StartsNewSubpathAtCloseStart`

Exercises `M`/`m`, `L`/`l`, `H`/`h`, `V`/`v`, `C`/`c`, `S`/`s`, `Q`/`q`, `T`/`t`, `A`/`a`, and
`Z`/`z`, in both absolute and relative forms, asserting the resulting filled region matches the
hand-derived geometry (including that the relative-command variant renders the identical shape
as its absolute-command equivalent, and that an elliptical arc command renders a recognizable
half-disc via `Geometry.SvgArcConverter`). Also asserts that a line drawn after `Z` without a
moveto (`M10,10 L80,10 L80,60 Z L150,90`, and the relative `z l140,80`) renders from the closed
subpath's start point (10,10) instead of failing, with the relative form measured from that point.

#### CanvasNetSvg-SvgCodec-GroupTransformInheritance: Group Attribute/Transform Inheritance

**Tests**: `SvgCodec_Load_GroupFillInheritance_AppliesToChildWithoutOwnFill`,
`SvgCodec_Load_ChildOwnFill_OverridesGroupFill`,
`SvgCodec_Load_NestedGroupOpacity_MultipliesIntoFillAlpha`,
`SvgCodec_Load_GroupsAndTransformsFixture_RendersAtTransformedPositions`

Asserts a child element with no own `fill` inherits its group's; a child with its own `fill`
overrides the group's; nested groups' `opacity` values multiply together into the resulting
alpha (checked with an `InRange` tolerance rather than an exact value, since alpha compositing
is a floating-point computation); and a real fixture file combining nested groups and transforms
renders shapes at their correctly composed positions.

#### CanvasNetSvg-SvgCodec-TransformFunctions: Transform Function Parsing and Composition Order

**Tests**: `SvgCodec_Load_TranslateTransform_MovesShapeByOffset`,
`SvgCodec_Load_ScaleTransform_EnlargesShapeAboutOrigin`,
`SvgCodec_Load_RotateTransform_RotatesShapeAboutOrigin`,
`SvgCodec_Load_MatrixTransform_AppliesRawComponents`,
`SvgCodec_Load_SkewXTransform_ShearsShapeAlongX`,
`SvgCodec_Load_CombinedTransformFunctions_AppliesRightmostFunctionFirst`

Each single-function test hand-derives the expected transformed pixel position (including the
SVG rotation formula `x' = x*cos(θ) - y*sin(θ), y' = x*sin(θ) + y*cos(θ)` and the skewX shear
`x' = x + y*tan(a)`) and asserts a shape rendered there. The combined-function test is a
regression test for a genuine composition-order bug found and fixed during this unit's
implementation: it asserts a `"translate(...) rotate(...)"` transform list applies `rotate`
first and `translate` second (the rightmost-listed function applies to a point first, per the
SVG specification), and would fail under the opposite (naive left-to-right) composition order.

#### CanvasNetSvg-SvgCodec-PresentationAttributes: Fill/Stroke Presentation Attributes

**Tests**: `SvgCodec_Load_FillRuleEvenOdd_PunchesHoleInOverlappingSubpaths`,
`SvgCodec_Load_FillRuleNonzeroDefault_FillsUnionOfOverlappingSubpaths`,
`SvgCodec_Load_FillNoneWithStroke_RendersOnlyOutline`,
`SvgCodec_Load_StrokeDasharray_RendersGapsAlongLine`,
`SvgCodec_Load_Opacity_MultipliesIntoFillAlpha`

Asserts `fill-rule="evenodd"` punches a hole where two overlapping same-direction subpaths'
windings cancel, while the default `nonzero` rule fills their union; `fill="none"` paired with a
`stroke` renders only the outline; `stroke-dasharray` produces at least one genuinely unstroked
gap along a line (not merely "some pixels are stroked"); and `opacity` multiplies into a solid
fill's alpha to a value distinguishably between fully transparent and fully opaque.

#### CanvasNetSvg-SvgCodec-ColorGrammar: Shared CSS Color Grammar

**Tests**: `SvgCodec_Load_FillSharedCssGrammar_ResolvesExtendedColorForms`,
`SvgCodec_Load_FillRgbPercentHalfwayChannel_RoundsHalfAwayFromZero`,
`SvgCodec_Load_RgbaAlphaInfinity_IsAnInvalidColorThatInheritsTheParentPaint`

Asserts, by sampling the interior pixel of a rect that covers the whole viewBox, that the forms the core `CssColor`
grammar adds to the codec's original grammar resolve to the straight-alpha color CSS defines for them: `#0f08` (green
with alpha `0x88`), `#00ff0080`, `hsl(120, 100%, 50%)`, `hsla(120 100% 50% / 50%)`, the space-and-slash
`rgb(0 255 0 / 50%)`, and a mixed-case named color (`RebeccaPurple`); that `rgb(30%, 0, 0)` resolves the exact-half
channel 76.5 to 77 (half away from zero, where the codec's former half-to-even rule gave 76); and that an `rgba()` color
whose alpha is the non-finite text `Infinity` is an invalid color (it is not a CSS number): the declaration is dropped
(CSS Syntax 3), so the element inherits the paint of its parent group instead of saturating to opaque black. The grammar
itself is verified exhaustively by the `CssColor` unit tests in the core library.

#### CanvasNetSvg-SvgCodec-Gradients: Gradient Fill/Stroke Resolution

**Tests**: `SvgCodec_Load_LinearGradientUserSpaceOnUse_VariesAlongUserSpaceAxis`,
`SvgCodec_Load_LinearGradientUserSpaceOnUseOmittedX2_SpansViewportWidth`,
`SvgCodec_Load_RadialGradientUserSpaceOnUseOmittedCenterAndRadius_UsesHalfViewport`,
`SvgCodec_Load_RadialGradient_VariesFromCenterToEdge`,
`SvgCodec_Load_GradientSpreadMethodRepeat_TilesPastBaseRange`,
`SvgCodec_Load_StrokeGradient_PaintsVaryingColorAlongStroke`,
`SvgCodec_Load_GradientFixture_RendersVaryingGradientColors`,
`SvgCodec_Load_SvgGradientFixture_RendersVaryingGradientAndPinkBackground`,
`SvgCodec_Load_RadialGradientRNegative_FallsBackToDefaultRadiusWithoutThrowing`,
`SvgCodec_Load_RadialGradientFrNegative_FallsBackToDefaultFocalRadiusWithoutThrowing`,
`SvgCodec_Load_RadialGradientRFrValid_RendersNormally`,
`SvgCodec_Load_UrlWithRgbFallback_ResolvesTheReference`,
`SvgCodec_Load_ObjectBoundingBoxGradientOnHorizontalLine_PaintsNothing`,
`SvgCodec_Load_ObjectBoundingBoxGradientOnVerticalLine_PaintsTheFallbackColor`

Asserts a `userSpaceOnUse` linear gradient varies along the document's user-space axis;
`SvgCodec_Load_LinearGradientUserSpaceOnUseOmittedX2_SpansViewportWidth` asserts that, on a 200x100
viewport, an omitted `x2` under `userSpaceOnUse` is the viewport width (black, mid-gray and
near-white samples at a quarter, a half and three quarters of the width, and pixel-identical to an
explicit `x2="100%"`) while the default `objectBoundingBox` mode renders identically to an explicit
`x2="1"`; `SvgCodec_Load_RadialGradientUserSpaceOnUseOmittedCenterAndRadius_UsesHalfViewport`
asserts that omitted `cx`, `cy` and `r` under `userSpaceOnUse` render pixel-identically to
`50%` each (the center at the viewport's middle) and that an omitted `fx`/`fy` equals an explicit
`cx`/`cy`; a radial
gradient is brighter at its center than near its edge; `spreadMethod="repeat"` tiles a gradient's
base range (asserting two positions at the same fractional offset in successive tiles render
nearly the same color, and that the tiled color is distinguishably different from what a
"pad"/clamped default spread would produce at the same position); and a `stroke="url(#id)"`
gradient reference paints the stroke itself with varying color, not just a fill.
`SvgCodec_Load_SvgGradientFixture_RendersVaryingGradientAndPinkBackground` corroborates this with
a real, unmodified, third-party Wikimedia Commons fixture (`SvgFixtures/SvgGradient.svg`) whose
`userSpaceOnUse` gradient bar and `stop-color` percentage offsets are unlike this unit's other
hand-authored gradient tests. `SvgCodec_Load_RadialGradientRNegative_FallsBackToDefaultRadiusWithoutThrowing`
and `SvgCodec_Load_RadialGradientFrNegative_FallsBackToDefaultFocalRadiusWithoutThrowing` are
regression tests proving a `radialGradient`'s `r`/`fr` attribute - below
`Drawing.RadialGradient`'s documented contract of "finite and greater than or equal to zero" when
negative - falls back to the same default used for an absent attribute rather than reaching that
constructor and throwing an uncaught `ArgumentOutOfRangeException`, matching this codec's existing
tolerant handling of every other gradient coordinate;
`SvgCodec_Load_RadialGradientRFrValid_RendersNormally` confirms a valid, non-negative `r`/`fr`
still renders the gradient normally after this validation was added.

`SvgCodec_Load_UrlWithRgbFallback_ResolvesTheReference` asserts that `fill="url(#g) rgb(0,128,0)"` on a rect still
draws the referenced black-to-white gradient (dark on the left, light on the right, gray in the middle), because the
reference ends at its own closing parenthesis. `SvgCodec_Load_ObjectBoundingBoxGradientOnHorizontalLine_PaintsNothing`
asserts that a gradient in the default `objectBoundingBox` units stroked along a horizontal line (a bounding box with
no height) is ignored and the surface stays fully transparent, and
`SvgCodec_Load_ObjectBoundingBoxGradientOnVerticalLine_PaintsTheFallbackColor` asserts that the same kind of gradient
written `url(#g) red` on a vertical line paints the solid fallback red at both ends, as Edge does.

#### CanvasNetSvg-SvgCodec-GradientHrefInheritance: Gradient Href Template Inheritance and Cycle Rejection

**Tests**: `SvgCodec_Load_GradientHrefInheritance_InheritsStopsFromTemplate`,
`SvgCodec_Load_GradientHrefChainOfTwoHops_ResolvesToEventualStops`,
`SvgCodec_Load_GradientHrefCycle_ThrowsInvalidDataException`

Asserts a gradient with no `stop` children of its own inherits its stops from the gradient it
references via `href`, that a two-hop `href` chain (through an intermediate stop-less link)
still resolves to the eventual stop-bearing template, and that a cyclical `href` chain (`a`
referencing `b` referencing back to `a`) is rejected with `InvalidDataException` rather than
looping indefinitely.

#### CanvasNetSvg-SvgCodec-PaintReferenceFallback: Fallback Color of an Invalid Paint Reference

**Tests**: `SvgCodec_Load_MissingPaintServerWithFallback_PaintsTheFallbackColor`,
`SvgCodec_Load_MissingPaintServerWithoutFallback_PaintsNothing`,
`SvgCodec_Load_NonPaintServerReferenceWithFallback_PaintsTheFallbackColor`,
`SvgCodec_Load_GradientWithoutStopsAndFallback_PaintsNothing`, `SvgCodec_Load_DanglingPatternReference_RendersUnfilled`,
`SvgCodec_Load_FillReferencesNonPatternElement_RendersUnfilled`; (`SvgArrowTests.cs`):
`SvgArrow_HintHandler_DanglingPaintReferences_FollowTheResolvedPaint`

Asserts that a fill referencing a missing id or another document (`url(other.svg#g)`) paints the fallback color written
after it, with the fill opacity folded into its alpha, and that a stroke does the same; that without a fallback, or
with `none`, nothing is painted; that a reference to a `rect` paints its fallback color, or nothing without one; that a
gradient without stops, or whose `href` dangles, paints nothing even with a fallback, as Edge does; and that the
arrowhead hint follows the fallback: a connector stroked `url(#missing) #000000` is visible, so the head at its end is
reported.

#### CanvasNetSvg-SvgCodec-UseElement: Use Element Resolution, Recursion Guard, and Dangling References

**Tests**: `SvgCodec_Load_UseElement_RendersCopyAtOffsetIndependentOfDocumentOrder`,
`SvgCodec_Load_UseElementDanglingReference_IsSilentNoOp`,
`SvgCodec_Load_UseElementReferencingGroup_RendersAllGroupChildren`,
`SvgCodec_Load_UseElementMutualRecursionCycle_ThrowsInvalidDataException`,
`SvgCodec_Load_UseReferenceFixture_RendersAtOffsetPositionOnly`

Asserts a `use` element referencing an element defined *after* it in document order still
resolves correctly (proving the id index is document-order independent) while the original
element also still renders in place; a `use` referencing a nonexistent id renders nothing and
does not throw; a `use` referencing a `g` group renders every one of the group's children; and a
mutually-recursive `use`/`use` reference chain that would otherwise recurse indefinitely is
rejected with `InvalidDataException` once the bounded recursion guard is exceeded.

#### CanvasNetSvg-SvgCodec-MarkerRendering: Marker Vertex Placement, Orientation, and Units

**Tests**: `SvgCodec_Load_MarkerEndOnLine_RendersArrowheadPastLineEnd`,
`SvgCodec_Load_MarkerStartMidEndOnPolyline_RendersDistinctMarkersAtEachVertex`,
`SvgCodec_Load_MarkerOrientAutoOnHorizontalLine_OrientsAlongPositiveX`,
`SvgCodec_Load_MarkerOrientAutoOnVerticalLine_OrientsAlongPositiveY`,
`SvgCodec_Load_MarkerOrientAutoOnDiagonalLine_OrientsAlong45Degrees`,
`SvgCodec_Load_MarkerOrientOmittedOnDiagonalLine_UsesFixedZeroDegreeDefaultNotTangent`,
`SvgCodec_Load_MarkerStartOrientAuto_PointsIntoLine`,
`SvgCodec_Load_MarkerStartOrientAutoStartReverse_PointsAwayFromLine`,
`SvgCodec_Load_MarkerUnitsUserSpaceOnUseVsStrokeWidthDefault_ScalesDifferently`,
`SvgCodec_Load_MarkerWithViewBox_FitsContentToMarkerWidthHeight`,
`SvgCodec_Load_MarkerContentBeyondViewport_IsClippedByDefault`,
`SvgCodec_Load_MarkerOverflowVisible_IsNotClipped`,
`SvgCodec_Load_MarkerWithViewBoxOverflowHidden_ClipsToTheFittedViewport`,
`SvgCodec_Load_MarkerContentInsideViewport_DrawsTheSamePixelsClippedOrNot`,
`SvgCodec_Load_MarkerOnMultiSubpathPath_AppliesStartEndOnlyAtWholePathEnds`,
`SvgCodec_Load_MarkerOnRectCircleEllipse_NeverRendersMarker`,
`SvgCodec_Load_MarkerContent_DoesNotInheritReferencingShapeFillOrStroke`,
`SvgCodec_Load_ArrowMarkersFixture_RendersArrowheadPastLineEnd`,
`SvgCodec_Load_MarkerEndOnClosedPolygon_PlacesEndAtClosingVertex`,
`SvgArrow_BuildMarkerVertices_OpenPath_EndsAtLastPoint`,
`SvgArrow_BuildMarkerVertices_ClosedTriangle_EndsAtClosingVertex`,
`SvgArrow_BuildMarkerVertices_ZeroLengthClose_UsesTheFirstSegment`,
`SvgArrow_BuildMarkerVertices_TwoClosedSubpaths_CloseEachSubpath`,
`SvgArrow_Load_ClosedTriangleMarkers_MatchTheBrowserPlacement`,
`SvgArrow_BuildMarkerVertices_DrawAfterCloseWithoutMoveTo_SharesTheClosingVertex`,
`SvgArrow_Load_DrawAfterCloseWithoutMoveTo_PlacesMarkerEndAtTheLastPoint`,
`SvgCodec_Load_MarkerStrokeWidthUnitsOnScaledDocument_ScalesOnceNotTwice`,
`SvgCodec_Load_MarkerContentWithFilterAttribute_FilterHasNoEffect`

Asserts a `marker-end` reference renders its `marker` element's content past a `line`'s own end point, sized in
user-space units; asserts `marker-start`/`marker-mid`/`marker-end` each independently resolve and render their own
distinct marker at the correct vertex of a multi-vertex `polyline`, with each marker's own reference point
(`refX`/`refY`) landing exactly on its vertex regardless of rotation; asserts `orient="auto"` orients a marker along a
horizontal, vertical, and 45-degree diagonal segment's own direction of travel (the diagonal case uses an alpha
threshold rather than exact full opacity, tolerating this rasterizer's edge anti-aliasing on a thin, diagonally rotated
shape); asserts an omitted `orient` attribute uses the fixed 0-degree default rather than following the vertex tangent
like an explicit `orient="auto"` (a regression test for a defect where an absent/blank `orient` was incorrectly routed
into the same tangent-following branch as an explicit `auto`); asserts a plain `orient="auto"` `marker-start` points
into the line's own body while `orient="auto-start-reverse"` reverses it by 180 degrees to point away from the line
instead; asserts `markerUnits="userSpaceOnUse"` keeps a marker's size independent of the referencing shape's effective
stroke width while the default `markerUnits="strokeWidth"` scales it proportionally; asserts a marker's own `viewBox` is
fitted ("meet" scale-down) into `markerWidth`/`markerHeight` rather than rendering at its raw, unfitted size; asserts a
multi-subpath `path`'s `marker-start`/`marker-end` apply only to the very first/last vertex of the whole path, not to
each subpath's own start/end, with the interior subpath-boundary vertices correctly classified as "mid" instead; asserts
`rect`/`circle`/`ellipse` never render a marker even when a `marker-end` attribute is present, since these shapes have
no natural vertices to orient one along; and asserts a marker's own content renders with a fresh presentation-attribute
cascade from the SVG/CSS initial defaults, not inheriting the referencing shape's own `fill`/`stroke`. A real fixture
file (`SvgFixtures/arrow-markers.svg`) exercises the common `marker-end` arrowhead scenario end-to-end. Asserts a closed
`polygon`'s `marker-end` is drawn at its closing vertex (back at its first point, as in SVG 2 and browsers), oriented by
bisecting the closing and the first segment, and nothing at its last explicit point. The `SvgArrowTests.cs` geometry
tests call `BuildMarkerVertices` and `ComputeVertexAngleDegrees` directly: an open path has no closing vertex; the
closed triangle `M30,420 L190,420 L110,520 Z` (case 9 of the arrow reference drawing, checked against a browser
rendering) has four vertices with the end at (30,420) at -64.33 degrees, mids at 64.33 and 180 degrees, and
`auto-start-reverse` at 115.67 degrees; a zero-length closing segment takes the first segment's direction, as Edge draws
it; and each closed subpath of a two-subpath path gets its own closing vertex, the first one a mid vertex. A render test
of case 9 checks the end head, the reversed start head, and the absence of a head at the old place. A line drawn after
`Z` without a moveto shares the closing vertex (five vertices, the shared one arriving along the closing segment and
leaving along the new segment), and its render strokes the new segment from the closed subpath's start with the
`marker-end` dot at the last point. Asserts a default `markerUnits="strokeWidth"` marker on a document with a
non-identity root `viewBox` fit (a uniform 2x scale from local units to pixels) scales by exactly
`stroke-width * root-scale` once, not twice (a regression test for a defect where the already-pixel-scaled effective
stroke width was passed into the marker's own `strokeWidth`-units sizing, and then the root scale was re-applied a
second time via the shared `shapeTransform`, making the marker four times too large instead of two times). Asserts a
shape inside a `marker` element's own content with a `filter="url(#id)"` attribute referencing a real (`feFlood`) filter
renders exactly as if that `filter` attribute were absent - the marker's own fill color, not the flood's - a regression
test for a defect where marker-content rendering re-entered the same shape/text dispatch used everywhere else, which
unconditionally resolved and evaluated a shape's own `filter` attribute, contradicting this codec's documented "filters
on marker content have no effect" scope decision. The orientation tests whose bar extends past its 6 by 2 viewport set
`overflow="visible"`, so they test orientation alone. Asserts a marker whose 12 by 12 content overflows its 4 by 4
viewport on every side is clipped to the viewport by default and with `overflow="hidden"`, `overflow: scroll` or
`overflow: revert` (inside painted, outside transparent), and is drawn whole with `overflow="visible"`,
`style="overflow:visible"`, `overflow="auto"`, `overflow: initial`, `overflow: unset` or `overflow="inherit"` (the
`defs` parent's `visible`); asserts a marker with a `viewBox` (10 by 10 into 4 by 4, anchored at its center) clips to
the fitted viewport, not to the unscaled content; and asserts an oriented, stroke-scaled arrowhead that fits its
viewport draws exactly the same pixels with clipping and with `overflow="visible"`. The expected pixels of the clipping
tests were checked against Edge headless renders of the same documents at ten times the size.

#### CanvasNetSvg-SvgCodec-MarkerPreserveAspectRatio: Marker Explicit preserveAspectRatio Fitting

**Tests**: `SvgCodec_Load_MarkerWithViewBox_FitsContentToMarkerWidthHeight`,
`SvgCodec_Load_MarkerWithExplicitPreserveAspectRatioSlice_UsesLargerUniformScale`

`SvgCodec_Load_MarkerWithViewBox_FitsContentToMarkerWidthHeight` proves a marker with a `viewBox` but no
explicit `preserveAspectRatio` keeps the unchanged default fit.
`SvgCodec_Load_MarkerWithExplicitPreserveAspectRatioSlice_UsesLargerUniformScale` is a new-capability
test proving an explicit `preserveAspectRatio="... slice"` attribute on a marker with
its own `viewBox` selects `slice`'s larger uniform scale (`max(...)`) rather than the pre-existing
default path's `meet`-equivalent (`min(...)`) scale, exercised via a canvas point covered only by
the wider `slice` fit. The marker sets `overflow="visible"`. It deliberately does not exercise `<align>`/origin
variation: because an unclipped marker's content is always anchored by its own `refX`/`refY`, an `<align>`'s
`Min`/`Mid`/`Max` offset and the viewBox's own
origin both algebraically cancel out of the final rendered position once that ref-anchoring is
applied, regardless of their value - only the uniform scale factor itself is ever visibly
different between the default (no attribute) path and an explicit `preserveAspectRatio`, making
`meet` versus `slice` the only genuinely pixel-distinguishable part of this new capability for
unclipped content (the clipped viewport honors the origin and alignment; see the marker rendering tests above).

#### CanvasNetSvg-SvgCodec-MarkerReferenceCycle: Marker Reference Dangling and Cycle Rejection

**Tests**: `SvgCodec_Load_MarkerDanglingReference_IsSilentNoOp`,
`SvgCodec_Load_MarkerSelfReferenceCycle_ThrowsInvalidDataException`,
`SvgCodec_Load_MarkerTwoElementReferenceCycle_ThrowsInvalidDataException`

Asserts a `marker-end` reference to a nonexistent id is tolerated as a silent no-op (the
referencing shape still renders normally, and no marker content appears), matching this codec's
general dangling-reference convention; asserts a `marker` element whose own content directly
references itself (via `marker-start` on a child shape) is rejected with `InvalidDataException`
once the bounded `marker`-reference recursion depth guard is exceeded, rather than recursing
indefinitely; and asserts a two-marker reference chain (`m1` referencing `m2` referencing `m1`) is
likewise rejected, not only a direct self-reference. This mirrors
`CanvasNetSvg-SvgCodec-UseElement`'s identical `InvalidDataException` cycle-rejection
behavior for `use`, applied to `marker`'s own independent recursion-depth counter.

#### CanvasNetSvg-SvgCodec-ElementNestingDepthLimit: Element/Group Nesting Depth Limit

**Tests**: `SvgCodec_Load_DeeplyNestedGroups_ThrowsInvalidDataException`

Asserts a document consisting of many levels of plain nested `g` elements (no `use` involved)
that exceeds the codec's fixed maximum element-tree recursion depth is rejected with
`InvalidDataException`, rather than being allowed to recurse without bound and risk a
`StackOverflowException`, which cannot be caught. This proves the recursion-depth guard applies to ordinary
group nesting, not only to `use` reference chains covered by
`CanvasNetSvg-SvgCodec-UseElement` above.

#### CanvasNetSvg-SvgCodec-TotalElementBudget: Total Rendered Element Budget

**Tests**: `SvgCodec_Load_UseFanOutExceedingTotalElementBudget_ThrowsInvalidDataException`

Asserts a document built from nested groups each containing several sibling `use` elements that
all reference the same further-nested group - so every individual reference chain stays well
within both the `use`-nesting and element-tree depth limits, but the total number of elements
resolved across the whole fan-out grows exponentially with nesting depth - is rejected with
`InvalidDataException` once the codec's fixed total-rendered-element budget is exceeded. This
proves the codec bounds total rendering work, not merely the depth of any single reference chain,
guarding against the same class of non-cyclic exponential amplification the Fonts subsystem's
`GlyfLocaReader` unit guards against with its total-resolved-component budget. The test's
fan-out/depth parameters are chosen so the budget check fires almost immediately, keeping the
test itself fast regardless of how the underlying bug would otherwise behave.

#### CanvasNetSvg-SvgCodec-TotalGeometryWorkBudget: Total Geometry-Parsing Work Budget

**Tests**: `SvgCodec_Load_PathDataExceedingGeometryWorkBudget_ThrowsInvalidDataException`,
`SvgCodec_Load_PointListExceedingGeometryWorkBudget_ThrowsInvalidDataException`,
`SvgCodec_Load_TextExceedingGeometryWorkBudget_ThrowsInvalidDataException`,
`SvgCodec_Load_PointsListLargeExceedingBudget_ThrowsWithoutLargeAllocation`

Asserts a single `path` element whose `d` attribute contains just over the codec's fixed
combined geometry-parsing work budget worth of implicit-repeat `L` commands, a single `polyline`
whose `points` attribute contains just over that many coordinate pairs, and a single `text`
element whose content is just over that many characters, are each rejected with
`InvalidDataException`. This proves the codec bounds a single element's own parsing cost - a
dimension `CanvasNetSvg-SvgCodec-TotalElementBudget` above does not cover, since that budget
counts elements visited, not the size of any one element's content - guarding against the same
class of single-pathological-structure amplification the Fonts subsystem's `GlyfLocaReader` unit
guards against with its own total-resolved-point budget. Each fixture is generated
programmatically (via `string.Concat`/`Enumerable.Repeat`/`new string(...)`) rather than committed
as a literal giant string, and the budget is charged incrementally as each command/coordinate/
character is parsed, so every test throws quickly rather than only after its entire (otherwise
unbounded) content has already been scanned.
`SvgCodec_Load_PointsListLargeExceedingBudget_ThrowsWithoutLargeAllocation` further proves, by
measuring actual bytes allocated via `GC.GetAllocatedBytesForCurrentThread()` (never wall-clock
time, matching the `PngCodecTests`/`TiffCodecTests` allocation-bound precedent), that a `points`
attribute far larger than the budget is rejected without `ParsePointList` ever fully
materializing the whole resolved coordinate list into memory first - closing a regression where
the budget was previously charged only once, in one batch, after the entire attribute had already
been parsed into two full-sized lists.

#### CanvasNetSvg-SvgCodec-NumberListLengthBudget: Number-List Attribute Length Budget

**Tests**: `SvgCodec_Load_StrokeDasharrayExceedingNumberListLengthCap_ThrowsWithoutLargeAllocation`,
`SvgCodec_Load_TransformArgumentListExceedingLengthCap_ThrowsInvalidDataException`,
`SvgCodec_Load_ViewBoxNumberListExceedingLengthCap_ThrowsInvalidDataException`

Asserts `ParseNumberList` - the shared parser behind `viewBox`, every transform function's
argument list (`transform`/`gradientTransform`), and `stroke-dasharray` - rejects a single
attribute value containing more than its fixed maximum number of numbers with
`InvalidDataException`, independent of both `TotalElementBudget` (a single attribute, not
multiple elements) and `TotalGeometryWorkBudget` (this attribute family is not charged against
it, so an oversized `stroke-dasharray`/`transform`/`viewBox` would otherwise bypass every existing
budget entirely).
`SvgCodec_Load_StrokeDasharrayExceedingNumberListLengthCap_ThrowsWithoutLargeAllocation` proves,
via `GC.GetAllocatedBytesForCurrentThread()` (matching the `TotalGeometryWorkBudget` allocation-bound
precedent above), that an oversized `stroke-dasharray` is rejected before the cap's
incremental per-number charge lets the backing list grow far beyond the cap, not only after the
whole (otherwise unbounded) list has already been materialized.
`SvgCodec_Load_TransformArgumentListExceedingLengthCap_ThrowsInvalidDataException` and
`SvgCodec_Load_ViewBoxNumberListExceedingLengthCap_ThrowsInvalidDataException` prove the same cap
is reached identically via the two other call sites that share `ParseNumberList`.

#### CanvasNetSvg-SvgCodec-TotalDocumentElementBudget: Total Whole-Document Element Budget

**Tests**: `SvgCodec_Load_UnrenderedDefsElementCountExceedingDocumentElementBudget_ThrowsInvalidDataException`,
`SvgCodec_Load_GradientStopCountExceedingDocumentElementBudget_ThrowsWithoutLargeAllocation`

Asserts that `Load`'s `BuildIdIndex` call - which walks every element in the whole parsed
document (`root.DescendantsAndSelf()`) to build the id index used to resolve `href`/`url(#id)`
references, independent of and before `RenderElement`'s own `TotalElementBudget` ever runs -
is itself bounded, reusing the same `MaxTotalRenderedElements`-style budget.
`SvgCodec_Load_UnrenderedDefsElementCountExceedingDocumentElementBudget_ThrowsInvalidDataException`
proves a `<defs>` subtree containing more than the budget's worth of never-rendered elements
(elements `RenderElement` would never visit at all, since nothing references or renders them) is
still rejected with `InvalidDataException`, closing the gap where `TotalElementBudget` alone would
never see them.
`SvgCodec_Load_GradientStopCountExceedingDocumentElementBudget_ThrowsWithoutLargeAllocation`
proves the same guard closes the related `ParseStops` gap: a `linearGradient`/`radialGradient` -
a non-rendering element `RenderElement` charges only once for itself and never recurses into - can
otherwise carry an unbounded number of `<stop>` children, each allocating a `GradientStop`; this
test measures actual bytes allocated (matching the `TotalGeometryWorkBudget`/
`NumberListLengthBudget` allocation-bound precedent above) to prove the oversized `<stop>` list is
rejected before `ParseStops` fully materializes it.

#### CanvasNetSvg-SvgCodec-TextRendering: Text Glyph Rendering and Kerning

**Tests**: `SvgCodec_Load_TextWithMatchingFont_RendersGlyphAtExpectedPosition`,
`SvgCodec_Load_TextWithKerningPair_AppliesKerningBetweenGlyphs`,
`SvgCodec_Load_TextFixtureWithRealFont_RendersVisibleGlyphInk`

Uses a synthetic test font (`BuildTestFont`, built via `SyntheticFontBuilder`) with a known,
predictable 50x50-unit square glyph shape, 100-unit advance width, and a single -10-unit kerning
pair, so glyph pixel positions can be hand-computed exactly. Asserts a single glyph renders at
its expected pixel square and nowhere else, and that a two-character run's second glyph is
shifted by the expected kerning amount (asserting a pixel position that is filled only under the
correctly-kerned layout, and would remain unfilled if kerning were ignored). Separately,
`SvgCodec_Load_TextFixtureWithRealFont_RendersVisibleGlyphInk` loads the real
`FontFixtures/OpenSans-Regular.ttf` font and asserts real, non-vacuous ink was painted in the
expected text region while far corners of the canvas remain transparent, mirroring
`TrueTypeFontRealFontIntegrationTests`'s real-font integration pattern.

#### Non-Positive Font-Size Renders No Text (Regression)

**Tests**: `SvgCodec_Load_ZeroFontSize_RendersNoText`, `SvgCodec_Load_NegativeFontSize_RendersNoText`

Both tests load a one-glyph `text` element using the synthetic test font with `font-size='0'`
(characterization of behavior that predates the shared text-to-path method) and `font-size='-100'`
(a deliberate change: negative sizes used to draw point-mirrored glyphs), and assert that `Load`
does not throw and that every pixel of the surface stays transparent. The glyph-run layout itself is
verified by the `TextRenderer_CreateTextPath_*` unit tests of the core library, including an
equivalence test against the algorithm this codec used before the method existed.

#### CanvasNetSvg-SvgCodec-TextFontDefaultFallback: Unregistered Font Families Render With a Default Font

**Tests**: `SvgCodec_Load_TextWithoutFontsDictionary_RendersWithDefaultFont`,
`SvgCodec_Load_TextFontFamilyNoMatch_RendersDefaultFontNotUnrelatedRegisteredFont`,
`SvgCodec_Load_TextGenericFamilyWithoutRegisteredFonts_RendersBundledLiberationFont`,
`SvgCodec_Load_TextGenericFamilies_SansSerifAndMonospaceRenderDifferently`,
`SvgCodec_Load_TextGenericFamilyWithWeightAndStyle_RendersBundledStyleVariant`,
`SvgCodec_Load_TextGenericSerifAndMonospaceBoldItalic_RendersBundledStyleVariants`,
`SvgCodec_Load_TextBundledFamilyNameSystemFontsDisabled_RendersThatBundledFamily`,
`SvgCodec_Load_TextUnknownFamilySystemFontsDisabled_RendersBundledLiberationSans`,
`SvgCodec_Load_TextWithoutFontFamilyAttribute_RendersBundledLiberationSans`,
`SvgCodec_Load_TextFamilyList_UsesFirstResolvableFamilyInOrder`,
`SvgCodec_Load_TextMixedWeightsInOneDocument_ResolvesEachToItsOwnBundledVariant`,
`SvgCodec_Load_TextInstalledFamily_UsesInstalledFontOnlyWhenSystemFontsEnabled`,
`SvgCodec_Load_ClipPathTextWithoutRegisteredFonts_ClipsToDefaultFontGlyphs`,
`SvgCodec_Load_ClipPathTextExceedingGeometryWorkBudget_ThrowsInvalidDataException`,
`SvgCodec_Load_FilteredGroupTextWithoutRegisteredFonts_RendersDefaultFontGlyphs`,
`SvgCodec_Load_ExplicitNullFontsLiteral_CompilesUnambiguouslyAndFallsBackToBuiltInFont`,
`SvgFontWeight_Montserrat_WeightNumberOrKeyword_DrawsFaceOfNearestWeight`,
`SvgFontWeight_Montserrat_WeightFromTheCascade_DrawsFaceOfThatWeight`,
`SvgFontWeight_Montserrat_WeightWithItalic_DrawsItalicFaceOfNearestWeight`,
`SvgFontWeight_Montserrat_FacesOfDifferentWeights_DrawDifferently`,
`SvgFontWeight_Liberation_RegularAndBold_AreUnchanged`,
`SvgFontWeight_Liberation_WeightMissingFromFamily_DrawsNearestFace`,
`SvgFontWeight_ResolveFontCore_WeightOutsideRange_IsClampedAndSelectsExtremeFace`,
`SvgFontWeight_InvalidWeight_IsIgnoredAndKeepsTheInheritedWeight`,
`SvgFontWeight_TryParseFontWeight_InvalidValue_ReturnsFalse`

The face by weight is verified in `SvgFontWeightTests.cs` (no installed font is consulted: every document is loaded with
`UseSystemFonts = false`), again against an oracle, the same text with the expected face registered by the caller.
Montserrat (Light 300, Regular 400, Bold 700, ExtraBold 800, Italic 400, Bold Italic 700) has more weights than
Liberation, so the tests tell them apart. `WeightNumberOrKeyword` asserts, for 19 values, the face that CSS Fonts 4
gives: 1, 100, 200, 300, 350, 399 and 300.5 draw Light; 400, 450, 500 and `normal` draw Regular; 550, 600, 700 and
`bold` draw Bold; 750, 800, 900 and 1000 draw ExtraBold. `WeightFromTheCascade` asserts the weight from a `style`
attribute, a style sheet type rule and class rule, the `font` shorthand, and a group, and `inherit`/`initial`.
`WeightWithItalic` asserts that the italic faces (400 and 700) are chosen by the nearest weight (300 to 500 Italic, 600
to 800 Bold Italic). `FacesOfDifferentWeights_DrawDifferently` asserts that the four weights draw four different
pictures, so the oracle comparisons cannot pass vacuously. `Liberation_RegularAndBold_AreUnchanged` asserts, for
sans-serif, serif and monospace, upright and italic, that 400, `normal` and no weight draw the regular face and 700 and
`bold` the bold face, exactly the faces of the bold flag that the weight replaced. `Liberation_WeightMissingFromFamily`
asserts that Liberation Sans (400 and 700 only) draws Regular for 1 to 500 and Bold for 501 to 1000, 501 to 599 being
the weights that drew Regular before. `ResolveFontCore_WeightOutsideRange` asserts that a computed weight that a model
built in code can state (0, negative, 1001, and the extremes of `int`) never throws and gives the lightest or the
heaviest face. `InvalidWeight_IsIgnoredAndKeepsTheInheritedWeight` and `TryParseFontWeight_InvalidValue` assert that a
`font-weight` of `NaN`, `Infinity`, `-Infinity`, `1e309`, `0`, `1001`, `-5`, or nothing is dropped from the attribute,
the `style` attribute, and a style sheet rule without throwing, so a group's Light weight (300) is still drawn, and that
the typed parser rejects each. `CanvasNetSvg_SystemIntegration_SvgFontWeight_SelectsFaceByWeight` repeats the Montserrat
300, 400 and 800 and the Liberation 400 and 700 results through the public API.

The new `SvgDefaultFontTests.cs` class compares each rendering pixel-for-pixel against an oracle:
the same text rendered with the expected Liberation font of the standard chain (obtained from
`FontChain.LoadDefault`) registered by the caller as an ordinary family, so no
expectation depends on glyph geometry being hand-computed or on the host's installed fonts. It
asserts: each generic keyword (case-insensitive, quoted or not) renders the matching Sans/Serif/Mono
font with no registered font; the three families render differently from one another (so the
equality checks cannot pass vacuously); a `font-weight` of 600 or more selects the bold variant, 500
and `normal` do not, and `italic`/`oblique` select the italic variant; an unknown family, and a
`text` with no `font-family`, render Liberation Sans in the requested weight/style when
installed fonts are disabled; a family list is walked in order, an unknown name being skipped and
the first generic keyword deciding the font; two elements of one family in different weights each
get their own variant in a single render; a family installed on the host (chosen from
`SystemFontCatalog.Faces` of `DemaConsulting.Fonts`) renders with that installed font, degrading to the unknown-family
expectation on a host where nothing installed differs from the Liberation font; the Liberation family names
`Liberation Sans`, `Liberation Serif` and `Liberation Mono` (any case, quoted, or after an unknown family) render the
bundled Sans/Serif/Mono with installed fonts disabled, and a quoted family containing a comma is one family; and
`clipPath` text
children and filtered-group text bounds, which share the same resolution, render with the default
font, and an oversized `clipPath` text run is rejected by the shared geometry work budget. The three
previously "silently skipped" unit tests now assert ink: the no-dictionary case
renders non-empty output, and an unrelated registered family (`OtherFont`) is not used for an
unmatched request - the result equals the default font's rendering and differs from the registered
font's.

#### CanvasNetSvg-SvgCodec-TextFontRegisteredPrecedence: Caller-Registered Fonts Win

**Tests**: `SvgCodec_Load_TextFontFamilyCommaSeparatedList_MatchesFirstAvailableFont`,
`SvgCodec_Load_FontFamilyQuotedComma_MatchesWholeName`,
`SvgCodec_Load_TextRegisteredFontLaterInList_TakesPrecedenceOverEarlierGenericKeyword`,
`SvgCodec_Load_TextRegisteredFontNamedLikeGenericKeyword_TakesPrecedenceOverBundledFont`,
`SvgCodec_Load_TextLegacyFontsOverload_RegisteredFontWinsAndUnmatchedFamilyFallsThrough`,
`SvgCodec_Load_TextRegisteredFamilyWithEmptyFaceList_FallsThroughToLaterRegisteredFamily`,
`SvgFontWeight_RegisteredFace_StillChosenByRegisteredFacePolicy`

Asserts a comma-separated `font-family` fallback list (`"Nonexistent, TestFont"`) matches the
first family actually present in the caller's dictionary; that the list is split only at commas
outside quotes, so a registered family named `Acme, Sans` matches when it is written quoted with
double or single quotes or with an escaped comma (`Acme\, Sans`) while an unquoted `Acme, Sans`
splits into two unregistered names and falls through to the next family; that a registered family later in a list
still beats an earlier generic keyword (`"serif, Mine"` renders `Mine`); that a font registered
under a generic keyword's own name (`sans-serif`) is used instead of the bundled substitute; and
that the legacy single-font `Load` overload (with options) uses its registered font for a matching
family while an unmatched family falls through to the default font; and that a registered family
whose face list is empty counts as unavailable (`"Empty, Mine"` renders `Mine`); and that a family the caller registered
with only its Regular face keeps that face for the weight 800, which the default resolution would draw as ExtraBold
(the registered-face policy is unchanged by the weight selection).

#### CanvasNetSvg-SvgCodec-TextSystemFontsOption: Reproducible Text With UseSystemFonts Disabled

**Tests**: `SvgCodec_Load_TextUnknownFamilySystemFontsDisabled_RendersBundledLiberationSans`,
`SvgCodec_Load_TextInstalledFamily_UsesInstalledFontOnlyWhenSystemFontsEnabled`,
`SvgCodec_Load_DefaultOptionsOverloads_MatchOptionsFreeOverloads`,
`SvgCodec_Load_NullOptions_ThrowsArgumentNullException`,
`SvgLoadOptions_Default_UsesSystemFonts`

Asserts that, with `UseSystemFonts = false`, a family that is installed on the host still renders
bundled Liberation Sans (identical to the oracle), while with the option enabled or defaulted the
installed font is used; that the options overloads with a default `SvgLoadOptions` produce exactly
the options-free output (stream and file-path forms of both `Load` and `LoadWithFontFaces`); that a
null `options` throws `ArgumentNullException` from all four options overloads; and that
`SvgLoadOptions.UseSystemFonts` defaults to `true`.

#### CanvasNetSvg-SvgCodec-TextAnchor: Text-Anchor Alignment

**Tests**: `SvgCodec_Load_TextAnchorMiddle_CentersTextHorizontally`,
`SvgCodec_Load_TextAnchorEnd_RightAlignsText`, `SvgCodec_Load_TextAnchorMiddleAndEnd_AnchorEachChunk`,
`SvgCodec_Load_TextAnchorOfAChunk_IsThatOfItsFirstCharacter`, `SvgCodec_Load_PlainText_IsUnchangedByTheRunLayout`

Asserts `text-anchor="middle"` centers the glyph run on the given `x` (checked against both the
correctly-centered position and the position a start-anchored run would have used instead), and
`text-anchor="end"` right-aligns the run so it ends at the given `x` (checked the same way).
`SvgTextLayoutTests.cs` (the square synthetic font, so positions are exact) asserts that a chunk of two runs (the second
a red `tspan`) is centered or end-aligned as a whole at x = 100; that a `tspan` with its own `x`/`y` and
`text-anchor="end"` starts a chunk that ends at its `x` while the text's own chunk stays start-anchored; and that a
plain middle-anchored text with a `dx` keeps the single-run layout (40 px of advance centered on x + dx).

#### CanvasNetSvg-SvgCodec-TextSpans: Styled `tspan` and `a` Runs

**Tests** (`SvgTextLayoutTests.cs`): `SvgCodec_Load_TspanFill_PaintsItsRunInItsOwnColor`,
`SvgCodec_Load_TspanFontSize_ScalesItsRunAndAdvancesThePen`, `SvgCodec_Load_TspanFontWeightBold_UsesTheBoldFace`,
`SvgCodec_Load_TspanFontStyleItalic_UsesTheItalicFace`, `SvgCodec_Load_TspanClassAndStyle_AreStyledByTheCascade`,
`SvgCodec_Load_NestedTspans_InheritAndOverride`, `SvgCodec_Load_TspanGradientFill_UsesTheTextBoundingBox`,
`SvgCodec_Load_FilteredTextWithTspans_KeepsEachRunsPaint`, `SvgCodec_Load_ClipPathTextWithTspans_ClipsToEveryRun`,
`SvgCodec_Load_TextOpacityWithOverlappingTspans_AppliesOnceToTheWholeText`, `SvgCodec_Load_TextTitleAndDesc_AreNotDrawn`

Asserts, with exact ink columns of the square synthetic font, that a `tspan` paints its glyph in its own `fill` while
the text after it keeps the text's color; that a 40 px `tspan` draws a 20 px square and advances the pen by 40; that
`font-weight="bold"` and `font-style="italic"` select the bold (16 px) and italic (13 px) faces; that a class rule, a
`text tspan.b` descendant rule and an inline `style` each color their `tspan`; that a nested `tspan` inherits its
parent's size and overrides its color; that a gradient on a `tspan` uses the bounding box of the whole text (its first
glyph is in the blue half); that a filtered text keeps each run's color and `dy` position; that a `clipPath` text with a
shifted 40 px `tspan` clips to both runs where they draw; that a text at half opacity with a `tspan` moved back over its
first glyph shows the red run over the blue one where they overlap and each run at half opacity elsewhere; and that
`title` and `desc` inside a text draw nothing.

#### CanvasNetSvg-SvgCodec-TextPositioning: Position Lists, Chunks, and Baseline Shift

**Tests** (`SvgTextLayoutTests.cs`): `SvgCodec_Load_TspanDxDy_ShiftsTheRunAndTheFollowingText`,
`SvgCodec_Load_TspanAbsoluteXY_StartsANewChunk`, `SvgCodec_Load_TextPositionLists_PlaceEachCharacter`,
`SvgCodec_Load_TextPositionListMalformed_IsIgnoredAsAWhole`, `SvgCodec_Load_TspanBaselineShift_ShiftsOnlyItsRun`,
`SvgCodec_Load_LongPositionedText_Renders`; (`SvgPositionBindingTests.cs`):
`SvgCodec_Binding_TextCoordinateList_IsUnsupported`

Asserts that `dx="10" dy="20"` on a `tspan` moves its glyph and that the text after it stays on the new baseline; that a
`tspan` with `x`/`y` starts a chunk at that position; that `x="10 50 100"` places the first three characters and the
fourth follows the third, and `dx="0 5 5"` shifts the second and third; that a position list (`x`, `dx`) with a
malformed entry is ignored as a whole, as an invalid attribute value (as if the attribute were absent, SVG 2 error
handling), where a malformed geometry attribute of a shape is an `InvalidDataException`; that `baseline-shift` of 10,
50%, and `super` move only the `tspan` glyph up 10 px (half the synthetic font's ascent plus descent at 20 px), `sub`
moves it down as -10 does, and `baseline` changes nothing; that a text of 5000 characters with 5000 `x` entries renders;
and that a text with an `x` list now draws (its position binding is still reported as unsupported).

#### CanvasNetSvg-SvgCodec-TextWhiteSpace: Browser White-Space Processing

**Tests** (`SvgTextLayoutTests.cs`): `SvgCodec_Load_TextWhiteSpace_CollapsesAndTrimsUnlessPreserved`

With the bundled sans-serif font, asserts that leading tabs and spaces, a line feed, and spaces on both sides of a
`tspan` boundary draw the same as one space between the glyphs (which differs from no space), that trailing spaces do
not move an end-anchored text, that `xml:space="preserve"` keeps leading spaces, and that it maps a tab to one space.

#### CanvasNetSvg-SvgCodec-TextSpacing: Letter and Word Spacing

**Tests** (`SvgTextLayoutTests.cs`): `SvgCodec_Load_LetterSpacing_AddsSpaceAfterEveryCharacter`,
`SvgCodec_Load_NegativeLetterSpacing_PullsCharactersCloser`,
`SvgCodec_Load_LetterSpacingUnits_ResolveEmPercentAndInheritance`,
`SvgCodec_Load_LetterSpacingAnchorMiddleAndEnd_IncludesTheTrailingSpacing`,
`SvgCodec_Load_TspanLetterSpacing_SpacesOnlyItsCharacters`, `SvgCodec_Load_WordSpacing_WidensSpacesAndNoBreakSpaces`,
`SvgCodec_Load_LetterSpacingWithCombiningMark_SpacesTheClusterOnce`, `SvgCodec_Load_LetterSpacingWithDx_AddsToTheShift`,
`SvgCodec_Load_LetterSpacingInClipPathText_ClipsToTheSpacedGlyphs`, `SvgCodec_Load_ZeroSpacing_DrawsExactlyAsPlainText`,
`SvgCodec_Load_LongSpacedText_Renders`; (`SvgCodecTests.cs`):
`SvgCodec_Load_LetterSpacingWithKerningPair_KeepsTheKerning`

With the synthetic square font, asserts that `letter-spacing` follows every glyph and a negative value pulls the
glyphs closer; that `0.5em`, `50%`, a CSS
`10px`, an `em` inherited from a group of another font size (fixed at the group), a percentage inherited from such a
group (resolved with the text's own size), and an invalid value on a `tspan` or in CSS (ignored) all space by the
expected 10 px, while `normal`, `0` and `initial` add nothing; that a middle or end anchor uses a width that includes
the spacing after the last glyph, as Edge does; that a `tspan`'s spacing applies only to its own characters and each
text chunk is anchored by its own spaced width; that `word-spacing` (a length or a percentage) widens a space and a
no-break space and adds to the letter spacing, but not an en space; that a base character and its combining mark take
the spacing once; that a `dx` shift adds to it; that a clip path's text clips to the spaced glyphs; that a zero
spacing draws pixel-identically to no spacing; that a long spaced text renders; and, with a font that kerns `AB` by
-10 units, that the spacing adds to the kerned advance. The layouts were cross-checked against Edge with Arial.

#### CanvasNetSvg-SvgCodec-AnchorAndSwitchElements: `a` and `switch`

**Tests** (`SvgTextLayoutTests.cs`): `SvgCodec_Load_AnchorElement_DrawsItsContent`,
`SvgCodec_Load_Switch_DrawsTheFirstSupportedChild`

Asserts that an `a` around a `rect` draws it in the `a`'s fill and that an `a` inside a `text` colors its glyph; that a
`switch` whose first child is a `foreignObject` draws its `text` fallback; and that a `switch` whose first child is a
group requiring the `Extensibility` feature draws the next child only, not the one after it.

#### CanvasNetSvg-SvgCodec-UnsupportedFeatureReports: Text That Is Not Drawn Is Reported

**Tests** (`SvgUnsupportedFeatureTests.cs`): `SvgCodec_UnsupportedFeatureHandler_TextPath_ReportsTextNotDrawn`,
`SvgCodec_UnsupportedFeatureHandler_RotateTextLengthAndWritingMode_ReportsOneUnsupportedWithEveryFeature`,
`SvgCodec_UnsupportedFeatureHandler_TextInDroppedElements_ReportsNothing`,
`SvgCodec_UnsupportedFeatureHandler_NegativeFontSizeAndHugeTransform_ReportsTextNotDrawn`,
`SvgCodec_UnsupportedFeatureHandler_MissingGlyph_ReportsUnsupportedWithTheCodePoint`,
`SvgCodec_UnsupportedFeatureHandler_SeveralElements_ReportsOnceWithTheCount`,
`SvgCodec_UnsupportedFeatureHandler_PlainAndStyledText_ReportsNothing`,
`SvgCodec_UnsupportedFeatureHandler_DoesNotChangeThePixels`, `SvgCodec_UnsupportedFeatureHandler_DefaultIsNull`,
`SvgCodec_UnsupportedFeatureHandler_FilterPrimitiveUnitsObjectBoundingBox_ReportsNothing`,
`SvgCodec_UnsupportedFeatureHandler_FilterPrimitiveSubregion_ReportsNothing`

Asserts that a `textPath` is one `svg-text-not-drawn` report naming `textPath` and the text; that `rotate`,
`textLength`, a vertical `writing-mode`, `dominant-baseline`, `text-decoration`, an unknown `baseline-shift` and
`alignment-baseline`, plus `direction: rtl` inherited from a group, are one `svg-text-unsupported` report naming each,
and that the `word-spacing` and inherited `letter-spacing` of the same text are not named (they are drawn); that the
text of a `foreignObject`, of an unknown element, and of an unknown element inside a `text` (which the load drops, with
a finding of its own) is not reported, and neither is the text of a nested `svg`, which is drawn; that a negative
`font-size`, a non-finite composed transform, and coordinates beyond the supported range are reported, and a zero
`font-size` is not; that a private-use character no font covers is reported with its code point; that several texts give
one report per code, the not-drawn one first, with the count (a text drawn twice through `use` counts once) and the
first text named; that plain and styled text, letter and word spacing, an `x` list, a `switch` fallback, `title`, `defs`
content and white-space-only text report nothing; that a render with a handler draws the same pixels as one without; and
that the handler is `null` by default. A filter in `primitiveUnits="objectBoundingBox"` applied by two rects, which is
drawn as specified, reports nothing, with the same pixels as a render without a handler; a filter with a primitive
subregion and a `filterUnits="userSpaceOnUse"` filter without either report nothing too.

#### CanvasNetSvg-SvgCodec-ImageSourceUnsupportedNotes: Unsupported Notes Of A Linked SVG File

**Tests** (`SvgUnsupportedFeatureTests.cs`): `SvgImageSource_Render_TextPath_IsAnUnsupportedNoteOfTheResult`,
`SvgImageSource_Render_TextPathWithThrowOnUnsupportedFeature_ThrowsUnsupportedImageFeatureException`

Asserts that `SvgImageSource` returns the `textPath` of a linked file as one `svg` note of severity `Unsupported` with
the code `svg-text-not-drawn`, and that a request with `ThrowOnUnsupportedFeature` fails with
`UnsupportedImageFeatureException` whose feature is that code.

#### CanvasNetSvg-SvgCodec-FontWeightStyleCascade: Font-Weight/Font-Style Attribute Parsing and Cascade

**Tests**: `SvgCodec_Load_GroupFontWeightInheritance_AppliesToChildTextWithoutOwnFontWeight`,
`SvgCodec_Load_GroupFontStyleInheritance_AppliesToChildTextWithoutOwnFontStyle`,
`SvgCodec_Load_FontWeightAndStyleKeywords_AreCaseInsensitive`,
`SvgFontWeight_Montserrat_BolderAndLighter_ComputeFromInheritedWeightByCssTable`,
`SvgFontWeight_Montserrat_RelativeWeightInTspanAndStyleSheet_ComputesFromParentWeight` (`BuildBoldTestFont`, an 80-wide
square glyph; and `BuildItalicTestFont`, a 50-wide square glyph shifted right by 20 units), each distinguishable from
`BuildTestFont`'s original 50-wide square by which canvas pixels are/are not filled, so a test can prove *which*
registered face actually rendered. Asserts a `g` element's own `font-weight="bold"` cascades to a child `text` element
with no own `font-weight` (the child selects the bold face), and likewise for a `g` element's own `font-style="italic"`
cascading to a child `text` element with no own `font-style` (the child selects the italic face) - mirroring
`SvgCodec_Load_GroupFillInheritance_AppliesToChildWithoutOwnFill`'s inheritance pattern for `font-family`/`font-size`'s
other presentation-attribute siblings. `SvgCodec_Load_FontWeightAndStyleKeywords_AreCaseInsensitive` uses a four-face
family (regular, bold, italic and bold italic, of different ink areas) to assert the keywords match ASCII
case-insensitively (`BOLD`, `Bold`, `bOlD`, `NORMAL`, `ITALIC`, `Oblique`, `OBLIQUE 10DEG`) from a presentation
attribute, an inline style and a stylesheet rule, including `NORMAL` overriding a bold or italic parent.

The relative keywords are verified in `SvgFontWeightTests.cs` with Montserrat (Light 300, Regular, Bold, ExtraBold),
whose four weights tell the results of the table of CSS Fonts 4 apart; each expectation is the same text drawn with the
expected face registered by the caller. `BolderAndLighter_ComputeFromInheritedWeightByCssTable` asserts, in chains of
groups, that `bolder` is Regular below 350 (349 and 349.9, whose fraction is dropped), Bold from 350 to 549 (350, 400,
549), and ExtraBold from 550 (550, 749, 750, 899, 900, 1000 and bold; `bolder` of 1000 stays 1000, which the test
`BolderAtOrAbove900_KeepsInheritedWeight` tells from 900 with faces registered at 900 and 1000), that `bolder` twice
from 400 is ExtraBold, that `lighter` is Light below 550 (1, 100, 349, 350, 549, 400, with the root default 400),
Regular from 550 to 749 (550, 700, 749), and Bold from 750 (750, 800, 899, 900, 1000), that `lighter` three times from
900 is Light, that the keyword works from the `style` attribute and from the `font` shorthand, and that it needs the
inherited weight (`bolder` of `300` is Regular). `RelativeWeightInTspanAndStyleSheet_ComputesFromParentWeight` asserts
that a `tspan` of `bolder` inside a text of 300 is Regular and a rule of `lighter` on a text inside a group of 800 is
Bold, so the base is the weight of the parent element and not the initial weight.

#### CanvasNetSvg-SvgCodec-FontFaceMatching: Closest-Face Selection Algorithm

**Tests**: `SvgCodec_Load_TextFontWeightBold_SelectsBoldFaceOverNormalFace`,
`SvgCodec_Load_TextFontStyleItalic_SelectsItalicFaceOverNormalFace`,
`SvgCodec_Load_TextFontWeightNumeric_SelectsClosestRegisteredFaceByDistance`,
`SvgCodec_Load_TextFontWeightTie_PrefersMatchingBoldnessSide`,
`SvgCodec_Load_TextFontStyleNoItalicRegistered_FallsBackToOnlyAvailableFace`,
`SvgCodec_Load_TextFontWeightAndStyleCombined_SelectsExactMatchAmongThreeFaces`,
`SvgCodec_Load_TextFontWeightExtremeValue_DoesNotOverflowAndSelectsClosestFace`

Exercises every branch of `SelectClosestFace`'s three-part priority order using the
`LoadWithFontFaces(..., IReadOnlyDictionary<string, IReadOnlyList<SvgFontFace>>?)` overload: a two-face family
(400/Normal narrow, 700/Normal wide) selects the bold face for `font-weight="bold"` and the
normal face for a sibling with no own `font-weight`; a two-face family (400/Normal narrow,
400/Italic shifted) selects the italic face for `font-style="italic"`; faces registered at 400
and 900 with a requested weight of 600 select the closer 400 face (distance 200 versus 300); faces
registered at 300 and 500 with a requested weight of 400 (an equidistant tie) select the 500 face,
proving the boldness-side tie-break; a family with only a 400/Normal face still renders it when
`font-style="italic"` is requested (graceful fallback, not silent skipping); and three faces
(400/Normal, 700/Normal, 700/Italic) with a combined `font-weight="bold" font-style="italic"`
request select the 700/Italic face specifically - proven by asserting both a pixel unique to the
italic face's glyph (proving it is not the normal face) and a pixel unique to the wide/bold face's
glyph is *not* filled (proving it is not merely the weight-matched bold/normal face). Asserts an
extreme, out-of-range `font-weight="-2147483648"` request (still parsed, not rejected, by
`ParseFontWeight`) does not throw an `OverflowException` from `SelectClosestFace`'s
weight-distance computation and still deterministically selects the closer-by-magnitude
registered face - a regression test for a defect where the weight-distance computation used `int`
arithmetic, which can overflow for such extreme caller-supplied weight values.

#### CanvasNetSvg-SvgCodec-LegacySingleFontCompatibility: Legacy Single-Font-Per-Family Overload Regression

**Tests**: `SvgCodec_Load_TextLegacySingleFontOverload_IgnoresRequestedWeightAndStyle`,
`SvgCodec_Load_ExplicitNullFontsLiteral_CompilesUnambiguouslyAndFallsBackToBuiltInFont`

Proves the pre-existing `Load(..., IReadOnlyDictionary<string, TrueTypeFont>?)` overload's
behavior is unchanged by the additive `SvgFontFace`-based overload: with only one plain
`TrueTypeFont` registered for a family, a `text` element requesting both `font-weight="bold"` and
`font-style="italic"` still renders that single registered font at its known pixel position,
proving the legacy overload's internal `ToFontFaces` wrapping (one normal-weight/normal-style
face per family) makes weight/style irrelevant to face selection, exactly as before this feature
existed. Also proves a regression for a source-breaking ambiguous-overload defect: prior to the
richer, `SvgFontFace`-based overload being renamed to `LoadWithFontFaces`, a caller passing an
explicit `null` literal (rather than omitting the argument) to `SvgCodec.Load(stream, width,
height, null)` failed to compile with "the call is ambiguous", because `null` matched both the
legacy `IReadOnlyDictionary<string, TrueTypeFont>?` overload and the richer overload equally
well; now that the richer overload has its own distinct name, this call is unambiguous and falls
back to this legacy overload's own documented "no font registered" behavior (the text is drawn with
the default font, asserted as non-empty output).

#### CanvasNetSvg-SvgCodec-ViewBoxFitting: ViewBox `preserveAspectRatio` Fitting

**Tests**: `SvgCodec_Load_WideViewBoxIntoSquareRaster_LetterboxesTopAndBottom`,
`SvgCodec_Load_TallViewBoxIntoSquareRaster_LetterboxesLeftAndRight`,
`SvgCodec_Load_RootPreserveAspectRatio_AppliesAlignAndMeetOrSlice`,
`SvgCodec_Load_RootPreserveAspectRatioNone_StretchesNonUniformly`,
`SvgCodec_Load_NoPreserveAspectRatioAttribute_MatchesExplicitXMidYMidMeet`

Asserts a wide (landscape) viewBox fit into a square raster is centered with transparent
letterbox bars above and below its content, and a tall (portrait) viewBox fit into a square
raster is centered with transparent letterbox bars to the left and right, in each case also
asserting the content band itself is filled - these two pre-existing tests continue to prove the
default (no explicit `preserveAspectRatio` attribute) "xMidYMid meet" fit is unchanged.
`SvgCodec_Load_RootPreserveAspectRatio_AppliesAlignAndMeetOrSlice` is a data-driven `[Theory]`
covering all 9 non-`none` `<align>` values combined with both `meet` and `slice` (18 rows total),
rendering a single 200x100 viewBox with 4 marker stripes into a mismatched 100x200 raster and
sampling pixels whose expected color was independently hand-verified via matrix composition, to
prove every align/meetOrSlice combination is honored.
`SvgCodec_Load_RootPreserveAspectRatioNone_StretchesNonUniformly` proves the new `align="none"`
capability stretches the intrinsic viewBox independently on each axis with no uniform-scale
constraint and no letterboxing, filling the raster completely.
`SvgCodec_Load_NoPreserveAspectRatioAttribute_MatchesExplicitXMidYMidMeet` is a dedicated,
explicitly-named regression test (not merely relying on other tests happening to still pass)
that loops over every pixel of a document with no `preserveAspectRatio` attribute at all and
asserts it is pixel-for-pixel identical to the same document with an explicit
`preserveAspectRatio="xMidYMid meet"` attribute added - proving Finding #1 from this phase's
planning report (the pre-existing default was already spec-conformant "meet, centered", not the
non-uniform stretch a naive reading of the original feature request might assume) holds, and that
adding `preserveAspectRatio` parsing introduced no default-behavior regression.

#### CanvasNetSvg-SvgCodec-SymbolViewBoxFitting: `symbol`/`use` ViewBox Fitting

**Tests**: `SvgCodec_Load_UseReferencingSymbolWithViewBox_FitsContentToResolvedWidthHeight`,
`SvgCodec_Load_UseReferencingSymbolWithPreserveAspectRatio_HonorsAlign`

Asserts a `use` element referencing a `symbol` element with its own `viewBox` fits that viewBox's
content into the `use`/`symbol` element's resolved `width`/`height`, positioned by the `use`
element's own `x`/`y` translation applied in the outer, already-fitted coordinate space.
`SvgCodec_Load_UseReferencingSymbolWithPreserveAspectRatio_HonorsAlign` further asserts a
`symbol`'s own `preserveAspectRatio` attribute (a portrait viewBox fitted into a square box,
`xMinYMin` align) is honored, positioning content flush to the top-left rather than centered, and
that the slack area a centered default would otherwise fill is left transparent - unlike a
marker's ref-anchored content (see `CanvasNetSvg-SvgCodec-MarkerRendering` below), a
`symbol`/`use`'s align offset is a plain, non-anchored translation, so it remains visibly
distinguishable in rendered output.

#### CanvasNetSvg-SvgCodec-GetInfo: GetInfo Reports Resolved Intrinsic Size

**Tests**: `SvgCodec_GetInfo_ViewBoxPresent_ReturnsViewBoxDimensions`,
`SvgCodec_GetInfo_FromFilePath_ReturnsExpectedInfo`

Asserts `GetInfo` reports a document's `viewBox` dimensions (even when conflicting `width`/
`height` attributes are also present, proving `viewBox` takes precedence), always reports
`Channels = 4` and `HasAlpha = true`, and that the `GetInfo(string)` file-path overload returns
the same information as the stream overload.

#### CanvasNetSvg-SvgCodec-GetInfoFallback: GetInfo Three-Tier Fallback Policy

**Tests**: `SvgCodec_GetInfo_NoViewBoxWidthHeightPresent_ReturnsWidthHeight`,
`SvgCodec_GetInfo_NoViewBoxNoWidthHeight_ReturnsCssDefault300x150`,
`SvgCodec_GetInfo_WidthExceedsInt32Range_ClampsToInt32MaxValueWithoutThrowing`

Asserts `GetInfo` falls back to a document's `width`/`height` attributes when no `viewBox` is
present, and to the CSS/UA default replaced-element intrinsic size (300x150) when neither a
`viewBox` nor `width`/`height` are present.
`SvgCodec_GetInfo_WidthExceedsInt32Range_ClampsToInt32MaxValueWithoutThrowing` is a regression
test for the width/height-cast-overflow finding: a `width`/`height` resolved dimension large
enough to overflow `Int32` on a naive cast is clamped to `int.MaxValue` rather than reaching
undefined `float`-to-`int` cast behavior (since `int.MaxValue` is not exactly representable as a
`float`). This is sourced from the `width`/`height` fallback tier (`ParseLength`, a tolerant
parser not gated by the coordinate-magnitude bound described below) rather than `viewBox`: a
`viewBox` width/height large enough to overflow `Int32` necessarily also exceeds the new
`MaxCoordinateMagnitude` bound, so it is now rejected earlier instead (see
`SvgCodec_GetInfo_ViewBoxWidthExceedsInt32Range_ClampsToInt32MaxValueWithoutThrowing`'s updated
description under the "Coordinate Magnitude Bound" unlinked scenario below).

#### CanvasNetSvg-SvgCodec-MalformedXmlRejected: Malformed XML/ViewBox/Transform Rejected

**Tests**: `SvgCodec_Load_MalformedXml_ThrowsInvalidDataException`,
`SvgCodec_Load_MalformedViewBoxWrongNumberCount_ThrowsInvalidDataException`,
`SvgCodec_Load_ViewBoxNonPositiveWidth_ThrowsInvalidDataException`,
`SvgCodec_Load_MalformedTransformUnrecognizedFunction_ThrowsInvalidDataException`,
`SvgCodec_Load_DocumentExceedingCharacterBudget_ThrowsInvalidDataException`,
`SvgCodec_Load_DocumentWithinCharacterBudget_LoadsSuccessfully`,
`SvgCodec_Load_ViewBoxWidthExtremelySmallCausesNonFiniteFitScale_ThrowsInvalidDataException`

Asserts `Load` throws `InvalidDataException` for non-well-formed XML (an unclosed tag), a
`viewBox` with the wrong number of components, a `viewBox` with a non-positive width, and a
`transform` attribute naming an unrecognized function.
`SvgCodec_Load_DocumentExceedingCharacterBudget_ThrowsInvalidDataException` further asserts a
generated, well-formed document whose total character count exceeds the codec's fixed
`MaxCharactersInDocument` bound is rejected with `InvalidDataException` (surfaced through the
already-existing `XmlException` catch) rather than being fully materialized into an unbounded
in-memory DOM, and `SvgCodec_Load_DocumentWithinCharacterBudget_LoadsSuccessfully` proves a
document sized just under that same bound still loads successfully, so the new bound does not
false-positive-reject an ordinary document.
`SvgCodec_Load_ViewBoxWidthExtremelySmallCausesNonFiniteFitScale_ThrowsInvalidDataException` is a
regression test for the degenerate-fit-transform finding: a `viewBox` width/height that is
positive and finite (passing `ParseViewBox`'s existing checks) but small enough (a subnormal
float) that `ComputeFitTransform`'s own division overflows the resulting scale to a non-finite
value is now rejected with `InvalidDataException` immediately after the fit transform is
computed, rather than silently proceeding to render a blank, fully-transparent surface with no
error at all.
`SvgCodec_GetInfo_OversizedRootAttributeValueExceedingCharacterBudget_ThrowsInvalidDataException`
is a regression test for the unbounded `GetInfo` header-only parse finding: a single root-element
attribute value padded well past the codec's fixed `MaxCharactersInDocument` bound is now rejected
with `InvalidDataException`, since the reader used by `LoadRootElementForInfo` is now
bounded by the same character cap `LoadRootElement` already enforces — even though it never reads
past the root start-tag, it still advances character-by-character through the tag's own attribute
values.

#### CanvasNetSvg-SvgCodec-MalformedXmlLocation: Malformed XML Location

**Tests**: `SvgCodec_Load_MalformedXml_MessageNamesLineAndColumn`,
`SvgCodec_Load_DoubleHyphenInComment_MessageExplainsTheComment`,
`SvgCodec_GetInfo_MalformedXmlBeforeRoot_MessageNamesLineAndColumn`

`SvgCodec_Load_MalformedXml_MessageNamesLineAndColumn` loads a drawing whose `</svg>` end tag on
line 3 does not match the open `g` element of line 2, and asserts the message contains
`(line 3, column 3)`, has no `'--'` comment hint, and keeps the `XmlException` as the inner
exception. `SvgCodec_Load_DoubleHyphenInComment_MessageExplainsTheComment` loads a drawing with
`<!-- a -- b -->` on line 2 and asserts the whole message: `The stream does not contain well-formed XML`,
then `(line 2, column 10)`, then `: '--' is not allowed inside an XML comment.`
`SvgCodec_GetInfo_MalformedXmlBeforeRoot_MessageNamesLineAndColumn` puts the same comment before the
root element, where `GetInfo` reads, and asserts the message contains
`(line 1, column 8): '--' is not allowed inside an XML comment`.

#### CanvasNetSvg-SvgCodec-XxeHardening: DOCTYPE-Bearing Documents Rejected via Both Load and GetInfo

**Tests**: `SvgCodec_Load_DocumentWithDoctypeDeclaration_ThrowsInvalidDataException`,
`SvgCodec_Load_DocumentWithExternalEntityDoctype_ThrowsInvalidDataException`,
`SvgCodec_GetInfo_DocumentWithExternalEntityDoctype_ThrowsInvalidDataException`

Asserts `Load` throws `InvalidDataException` for a well-formed-XML document that nonetheless
declares a bare `DOCTYPE` (no entities involved), proving `DtdProcessing.Prohibit` rejects DTD
processing outright rather than merely limiting what an entity can resolve to. Separately, asserts
`Load` throws `InvalidDataException` for a document whose `DOCTYPE` declares and references an
external general entity (a `file:///etc/passwd` SYSTEM URI - the canonical XXE payload shape). Per
.NET's documented `DtdProcessing.Prohibit` behavior, the reader raises `XmlException` as soon as it
encounters the `DOCTYPE` node itself, before any entity resolution is ever attempted, so the
referenced resource is never read or requested - the tests prove the document is rejected, not
(via a resolver spy or similar) that no fetch attempt occurs; that guarantee rests on the
documented framework behavior of `DtdProcessing.Prohibit` combined with the `null` `XmlResolver`.
This coverage is for external *general* entities only; external *parameter* entities are not
separately tested, though the same `DtdProcessing.Prohibit` rejection applies equally to both.
Separately, asserts `GetInfo` throws `InvalidDataException` for the same external-entity-declaring
document, proving the hardening applies equally to `LoadRootElementForInfo`'s
bounded `XmlReaderSettings`, not only to `LoadRootElement`'s full-document
`XmlReaderSettings`.

#### CanvasNetSvg-SvgCodec-MalformedPathDataRejected: Malformed Path "d" Data Rejected

**Tests**: `SvgCodec_Load_MalformedPathDataUnknownCommand_ThrowsInvalidDataException`,
`SvgCodec_Load_MalformedPathDataMissingArguments_ThrowsInvalidDataException`

Asserts `Load` throws `InvalidDataException` for a `path` `d` attribute containing an
unrecognized command letter and, separately, a command missing its required numeric arguments.

A further, independent case is relative-coordinate accumulation (or an `S`/`T` smooth-curve
reflection) overflowing an individually-finite pair of literals to a non-finite value:
`SvgCodec_Load_PathRelativeAccumulationOverflowsToInfinity_TerminatesPromptlyWithoutHanging` and
`SvgCodec_Load_PathSmoothCubicReflectionOverflowsToInfinity_SkipsPathWithoutThrowing` originally
proved (respectively) that this was tolerated - by relative-coordinate `RequireFinite`/
`OverflowException` skipping, and by the `S`/`T` reflection's identical mechanism - rather than
hanging or throwing uncaught. **Superseded by the coordinate-magnitude bound (see "Coordinate
Magnitude Bound" under Additional Regression Test Scenarios below)**: both tests' original inputs
(`3e38`) now exceed the codec's fixed `MaxCoordinateMagnitude` bound and are rejected by
`TryReadNumber` before path-data parsing even begins - both tests are retained under their
original names, repurposed to prove this new, earlier rejection point (`InvalidDataException`)
instead. The underlying `RequireFinite`/`OverflowException` tolerant-skip mechanisms remain in the
source as defense-in-depth, now unreachable through any input `Load` can be given.

A distinct, non-overflow case is a path spanning coordinates that are huge but individually
entirely finite (no `Infinity`/`NaN` anywhere), combined with a fine `stroke-dasharray`:
`SvgCodec_Load_HugeFinitePathWithFineDashPattern_TerminatesPromptlyWithoutHanging` originally
proved that `Drawing.DashSplitter.BuildOnIntervals`'s cheap pre-flight iteration estimate detects
this input's cost up front and short-circuits directly to the solid-stroke fallback rather than
running its traversal loop at all. **Superseded by the coordinate-magnitude bound**: this test's
original input (`1e20`) likewise now exceeds `MaxCoordinateMagnitude` and is rejected before
`DashSplitter` is ever reached - retained under its original name, repurposed identically to the
two tests above.

#### CanvasNetSvg-SvgCodec-PercentageGeometryResolved: Percentage Geometry Resolved Against Viewport

**Tests**: `SvgCodec_Load_RectXPercentage_ResolvesAgainstViewportWidth`,
`SvgCodec_Load_RectWidthPercentage_ResolvesAgainstViewportWidth`,
`SvgCodec_Load_RectYHeightPercentage_ResolvesAgainstViewportHeight`,
`SvgCodec_Load_CircleCxCyRPercentage_ResolvesAgainstHorizontalVerticalAndDiagonalBases`,
`SvgCodec_Load_LineCoordinatePercentage_ResolvesAgainstViewport`,
`SvgCodec_Load_GradientCoordinatePercentage_UnaffectedByViewportPercentageResolution`,
`SvgCodec_Load_StrokeWidthPercentage_ResolvesAgainstDiagonalBasis`,
`SvgCodec_Load_FontSizePercentage_ResolvesAgainstParentFontSize`,
`SvgCodec_Load_StrokeDasharrayPercentage_ResolvesAgainstDiagonalBasis`,
`SvgCodec_Load_PercentWidth_ResolvesAgainstViewportWidth`,
`SvgCodec_Load_PaintServerCoordinateMath_AgreesWithPlainPercentage`,
`SvgCodec_Load_PatternTileMath_AgreesWithPlainPercentage`,
`SvgCodec_Load_MaskRegionUserSpacePercentage_ResolvesAgainstViewport`

Asserts a `rect`'s `x`/`width` percentages resolve against the current viewport's width (
`SvgCodec_Load_RectXPercentage_ResolvesAgainstViewportWidth`/
`SvgCodec_Load_RectWidthPercentage_ResolvesAgainstViewportWidth` - repurposed, rather than
silently deleted, from this codec's original percentage-*rejection* `Fact`s covering this exact
attribute/markup, now proving successful resolution instead of `InvalidDataException`), and its
`y`/`height` percentages resolve against the current viewport's height on a non-square viewBox
(`SvgCodec_Load_RectYHeightPercentage_ResolvesAgainstViewportHeight`). Asserts a `circle`'s
`cx`/`cy` percentages resolve against the horizontal/vertical bases respectively, and its `r`
percentage resolves against the diagonal basis `sqrt(w^2 + h^2) / sqrt(2)` - an axis-agnostic
length per the SVG specification
(`SvgCodec_Load_CircleCxCyRPercentage_ResolvesAgainstHorizontalVerticalAndDiagonalBases`). Asserts
a `line`'s `x1`/`y1`/`x2`/`y2` percentages resolve against the viewport
(`SvgCodec_Load_LineCoordinatePercentage_ResolvesAgainstViewport`), and separately, that a
`linearGradient`'s own `x1`/`x2` coordinates continue to resolve as basis-1 fractions of the
gradient's own `objectBoundingBox` coordinate space, unaffected by this phase's new viewport-relative
percentage resolution
(`SvgCodec_Load_GradientCoordinatePercentage_UnaffectedByViewportPercentageResolution` - uses a
`rect` fill rather than a `line` stroke, since a horizontal/vertical `line`'s own fill-geometry
bounding box is degenerate on one axis and always falls back to an identity object-bounding-box
map regardless of this change). Asserts `stroke-width`'s and each `stroke-dasharray` entry's
percentage resolves against the diagonal basis, exactly like `r` above
(`SvgCodec_Load_StrokeWidthPercentage_ResolvesAgainstDiagonalBasis`,
`SvgCodec_Load_StrokeDasharrayPercentage_ResolvesAgainstDiagonalBasis`). Asserts `font-size`'s
percentage resolves against the parent element's own already-cascaded `font-size` (the CSS/SVG-defined
basis), not any viewport dimension
(`SvgCodec_Load_FontSizePercentage_ResolvesAgainstParentFontSize`). Percentage resolution happens
inside the existing `ParseGeometryCoordinate`/`ParseCoordinate` choke point, so the existing
finite/magnitude guards those methods already apply still run *after* percentage resolution
rather than being bypassed - `stroke-miterlimit` remains the sole documented exception (a
unitless ratio, not a length), continuing to tolerantly fall back to the inherited value for a
percentage there, unchanged. Separately confirms (no dedicated regression test needed, since both
already exist and are unaffected) that
`SvgCodec_Load_NegativeScientificAndPercentageValues_RendersWithoutThrowing` (which only exercises
`opacity="50%"`) and `SvgCodec_Load_GradientStopOffsetPercentage_RendersGradientCorrectly` (which
exercises gradient `stop` `offset` percentages) continue to pass unmodified, proving
opacity-family attributes and gradient `stop` `offset` remain correctly unaffected by this
capability. The unit-bearing and math forms of the same attributes are verified under
`CanvasNetSvg-SvgCodec-LengthUnitsResolved` below; `SvgCodec_Load_PercentWidth_ResolvesAgainstViewportWidth`
re-asserts here that the percentage path is unchanged by the shared length resolver.
`SvgCodec_Load_PaintServerCoordinateMath_AgreesWithPlainPercentage` asserts, for every gradient
coordinate (`x1`, `y1`, `x2`, `y2`, `cx`, `cy`, `r`, `fx`, `fy`, `fr`) in both units modes on a
non-square document, that a plain `25%`, `calc(25% + 0px)` and the literal number render
pixel-identically: `0.25` under `objectBoundingBox` and the quarter of the viewport width, height
or diagonal basis under `userSpaceOnUse` (a quarter is exact in binary, so the three forms are
bit-identical), and that the tested attribute genuinely changes the image.
`SvgCodec_Load_PatternTileMath_AgreesWithPlainPercentage` asserts the same for a pattern's `x`,
`y`, `width` and `height`, and `SvgCodec_Load_MaskRegionUserSpacePercentage_ResolvesAgainstViewport`
for a `userSpaceOnUse` mask region whose shape is smaller than the viewport (so a bounds-relative
reading would differ). These replace the earlier documented simplification in which a plain `%` was
a basis-1 fraction (or a fraction of the shape's bounds) under `userSpaceOnUse`.

#### CanvasNetSvg-SvgCodec-LengthUnitsResolved: CSS Length Units Converted to User Units

**Tests**: `SvgCodec_Load_AbsoluteUnit_ConvertsToUserUnits`,
`SvgCodec_Load_EquivalentInch_RendersPixelIdentical`,
`SvgCodec_Load_PxAndUnitless_RenderPixelIdentical`,
`SvgCodec_Load_StrokeLengths_AcceptUnits`,
`SvgCodec_Load_OtherGeometryAttributes_AcceptUnits`,
`SvgCodec_Load_EmLength_UsesElementFontSize`,
`SvgCodec_Load_EmOnElementWithOwnFontSize_UsesItsOwnSize`,
`SvgCodec_Load_EmWithoutFontSize_Uses16`,
`SvgCodec_Load_NestedEmFontSize_ResolvesAgainstParent`,
`SvgCodec_Load_RemLength_UsesRootFontSize`,
`SvgCodec_Load_RemWithoutRootFontSize_Uses16`,
`SvgCodec_Load_RemInsideMaskContent_UsesRootFontSize`,
`SvgCodec_Load_ExAndChWithoutGlyph_FallBackToHalfEm`,
`SvgCodec_Load_ExAndChWithRealFont_MeasureTheFont`,
`SvgCodec_Load_LhUnit_FollowsLineHeight`,
`SvgCodec_Load_LineHeightInheritance_NumberVersusLength`,
`SvgCodec_Load_RlhUnit_UsesRootLineHeight`,
`SvgCodec_Load_ViewportUnit_ResolvesAgainstRootViewport`,
`SvgCodec_Load_ViewportUnitInsideSymbol_StillUsesRootViewport`,
`SvgCodec_Load_GradientCoordinateWithUnit_ConvertsToUserUnits`,
`SvgCodec_Load_PatternTileWithUnits_MatchesUserUnits`,
`SvgCodec_Load_MaskRegionWithUnits_ConvertsAndMalformedFallsBack`,
`SvgCodec_GetInfo_RootSize_ConvertsUnitsOrFallsBack`,
`SvgCodec_Load_RootSizeInInches_FitsContentToConvertedSize`,
`SvgCodec_GetInfo_RootSizeInLineHeightUnits_UsesRootLineHeight`,
`SvgCodec_Load_RootSizeInLineHeightUnits_FitsContentToReportedSize`,
`SvgCodec_GetInfo_RootSizeInLineHeightUnitsFromStylesheet_UsesRule`,
`SvgCodec_GetInfoAndLoad_RootFontSizeFromStylesheet_Agree`,
`SvgCodec_Load_LineHeightInLineHeightUnits_ResolvesAgainstParent`,
`SvgCodec_Load_LegacyNumberForms_StillParse`

Every test in `SvgLengthUnitTests` renders a bar (or shape) and measures its coverage with
`SvgLengthTestSupport`, so an assertion states the length the attribute produced rather than a
magic pixel. The absolute units are asserted against the CSS reference ratio (`1in` = 96 =
`72pt` = `6pc` = `2.54cm` = `25.4mm` = `101.6Q`, case-insensitively), the equivalent inch forms are
asserted pixel-identical to each other, and a unit-less document is asserted pixel-identical to
its `px` spelling, proving the legacy number path is unchanged. Font-relative units are asserted
against the element's own font size (including the element that sets both `font-size` and a
length, and nested compounding), `rem` against the root font size (also inside restarted-cascade
mask content), `ex`/`ch` against the 0.5 em fallback with the glyph-less synthetic font and against
the measured `x` height and `0` advance of the bundled Liberation Sans, and `lh`/`rlh` against
`normal` (1.2 em), a number, a length, a percentage and the `font` shorthand, with a number
re-multiplying by a descendant's font size and a length fixed at its declaring element. Viewport
units are asserted against the root viewport and shown unchanged inside a `symbol` whose viewport
changes what `%` means. The tolerant call sites (gradient coordinate, pattern tile, user-space
mask region) and the root size (`GetInfo` for `1in`, `210mm`, `10rem`, `em` with a root
`font-size`, and the fallback for a percentage, viewport unit or unknown unit) are asserted, as is
`Load` agreeing with `GetInfo`. A root `width`/`height` in `lh`/`rlh` is asserted against the
root's own `line-height` - a number, `px`, `em`, `rem`, `%`, a number-typed `calc()`, `normal`,
the `font` shorthand in the inline style and the `font` attribute - resolved with the root's own
font size (`2lh` by `3rlh` at `font-size='10'` and `line-height:2` is 40x60), and `Load` is asserted
to fill exactly that size. `lh` and `rlh` inside `line-height` are asserted to resolve against the
parent's line height (a `1lh` line height under a parent with `line-height:2` at size 10 is 20,
even when the element's own size is 50) and, on the root, against the initial 1.2 x 16 = 19.2
(`line-height:5lh` and `5rlh` both give 96, in `GetInfo` and in `Load`) without a cycle; a root
`line-height` (`10vw`) or `font-size` (`5vw`) in a viewport unit leaves a size that depends on it
absent, so `GetInfo` reports 300x150. A stylesheet rule sizes the root as it draws it: `svg { line-height: 2 }`
makes `10lh` x `5lh` at `font-size='10'` 200x100, and `svg { font-size: 20px }` makes `10em` x `5em`
200x100 in `GetInfo`, with a `5em` rect drawn 100 wide by `Load` at that size, while `width`/`height`
rules in the same stylesheet do not change the size. Edge headless reports the same natural size for each
of these as an `<img>` and draws the same pixels; for the viewport-unit roots it reports no natural size.

#### CanvasNetSvg-SvgCodec-FontSizeSourcesAndKeywords: font-size Sources, Keywords and the font Shorthand

**Tests**: `SvgCodec_Load_FontSizePx_RendersSameAsUnitless`,
`SvgCodec_Load_FontSizeLength_ResolvesAgainstParent`,
`SvgCodec_Load_FontSizeEm_UsesParentNotSelf`,
`SvgCodec_Load_FontSizeRem_UsesRootFontSize`,
`SvgCodec_Load_FontSizeExAndCh_UseParentFontFallback`,
`SvgCodec_Load_FontSizeLh_UsesParentLineHeight`,
`SvgCodec_Load_AbsoluteSizeKeyword_MapsToBrowserTable`,
`SvgCodec_Load_RelativeAndCssWideKeyword_ResolvesAgainstParent`,
`SvgCodec_Load_NestedLarger_Compounds`,
`SvgCodec_Load_FontSizeSources_AreHonored`,
`SvgCodec_Load_FontSizePrecedence_InlineBeatsRuleBeatsAttribute`,
`SvgCodec_Load_FontShorthand_SetsSize`,
`SvgCodec_Load_FontShorthandPrecedence_FollowsDeclarationOrderAndTier`,
`SvgCodec_Load_FontShorthand_ResetsAndSetsWeight`,
`SvgCodec_Load_InvalidFontShorthand_IsDropped`,
`SvgCodec_Load_FontShorthandCssWideKeyword_AppliesToFontSize`,
`SvgCodec_Load_CssWideKeywordOnFontProperties_ResetsWithCorrectSemantics`,
`SvgCodec_Load_FontShorthandObliqueAngle_SelectsItalicFace`,
`SvgCodec_Load_InvalidObliqueAngle_DropsShorthand`,
`SvgCodec_Load_FontStyleLonghandObliqueAngle_SelectsFaceOrIsIgnored`,
`SvgCodec_Load_FontWeightAndStyleKeywords_AreCaseInsensitive`,
`SvgCodec_Load_InvalidFontSizeDeclaration_FallsThroughToNextSource`,
`SvgCodec_Load_InvalidFontWeightStyleFamily_FallsThroughToNextSource`,
`SvgCodec_Load_InvalidLineHeightDeclaration_FallsThroughToNextSource`,
`SvgCodec_Load_InvalidNonFontDeclaration_IsDroppedSoLowerSourcesShowThrough`,
`SvgCodec_GetInfoAndLoad_RootInvalidInlineFontSize_FallsThroughToAttribute`,
`SvgCodec_Load_FontShorthandDuplicateComponent_IsDropped`,
`SvgCodec_Load_FontShorthandRepeatedNormal_IsAccepted`,
`SvgCodec_Load_FontShorthandUnitlessSize_IsDropped`,
`SvgCodec_Load_FontShorthandZeroSize_IsAccepted`,
`SvgCodec_Load_FontFamilyBackslashNewline_JoinsLinesInStringAndDropsInIdent`,
`SvgCodec_Load_TextDxDy_OffsetsOrigin`,
`SvgCodec_Load_VegaPxFontSizeFixture_RendersSameAsStrippedPx`,
`SvgCodec_Load_VegaPxFontSizeFixture_RendersTenUnitLabelsBelowAxis`

`SvgFontSizeTests` measures the effective font size from the ink area of a synthetic glyph that is
a square of half the font size (area S squared over 4), so the size is recovered regardless of how
it was written. The reported defect (`font-size="10px"`) is asserted to render pixel-identically to
`font-size="10"`. Every length form, every absolute keyword (9/10/13/16/18/24/32/48, ignoring the
parent), `larger`/`smaller` (1.2 times), and `inherit`/`initial`/`unset`/`revert` are asserted
against the PARENT's size. Each source is asserted - attribute, inline style, type and class
rules, the `font` shorthand (style, weight, size, line height, family, a quoted family with a
comma, `oblique` with an angle, `calc()` size, CSS-wide keywords) and the `font` presentation
attribute - together with the precedence rules (inline beats rule beats attribute; later of
shorthand and longhand in one block wins; the `font` attribute ranks lowest), the reset of omitted
longhands (a bold attribute is reset by a later shorthand, a bold keyword in the shorthand selects
the bold face), and the whole-declaration drop of an invalid shorthand. The first `dx`/`dy` value
is asserted to offset the origin (user units, `em`, `%`, `in`, `pt`, `calc()`). The Vega-style
fixture `vega-px-font-size.svg` is asserted pixel-identical to the same document with every `px`
stripped, and its axis labels are asserted to be about 7 pixels high with the baseline at the
anchor plus `0.71em`, which also fails if a dropped size fell back to 16.

The fall-through tests assert that an invalid declaration is dropped so the next lower source applies instead of masking
it: for `font-size`, nine cases under a parent of 40 (an invalid inline style over a valid attribute, an invalid inline
style over a valid rule, an invalid rule over a valid attribute, `font-size: 20px; font-size: bad` in one block, an
invalid `#id` rule over a valid type rule, an invalid attribute over a valid `font` attribute, an invalid `font`
shorthand over a valid attribute, both invalid so the parent's 40 is inherited, and a CSS number-typed `calc()` that
falls to the attribute where it is user units); for `font-weight`, `font-style` and `font-family` (`abc`, `tilted`, an
out-of-range oblique angle and an empty quoted name fall to the lower source, while a valid relative keyword still masks
a lower `bold` or `100`: `lighter` against a lower `bold` draws the regular face (lighter of the inherited 400 is 100)
and `bolder` against a lower `100` draws the bold face (bolder of 400 is 700)); for `line-height` (an invalid inline
value lets the stylesheet's `20px` apply, measured as `2lh` = 40); that an invalid declaration of any other property
(`fill: not-a-paint`) is dropped the same way (CSS Syntax 3), so the stylesheet's `fill` shows through; and that the
root `font-size` falls through in both `GetInfo` and `Load`. The shorthand tests assert that repeating a style, variant,
weight or stretch component (nine forms, including `bold 700`, `italic oblique`, `oblique 10deg italic` and five
components) drops the whole declaration, that `normal` fills free slots (four valid forms), that a unitless non-zero
size (`0.5`, `bold 0.5`, `12`, `400 12`, `bold 12.5`) is invalid while a bare `0` is accepted (it masks the attribute
and draws nothing). The backslash-newline test registers a `FooBar` face and asserts a quoted `"Foo\<newline>Bar"` joins
the lines and selects it, while an unquoted one drops the declaration so the `font-family` attribute applies.

`SvgCodec_Load_FontShorthandCssWideKeyword_AppliesToFontSize` asserts `font: inherit` takes the
parent's size and family and `font: initial` renders pixel-identically to a text element with no
font properties (default family, 16); it was changed from the earlier version, which kept the
child's own `font-family` under `font: inherit`/`font: initial`, because the shorthand keyword now
resets `font-family` too. `SvgCodec_Load_CssWideKeywordOnFontProperties_ResetsWithCorrectSemantics`
renders a bold italic four-face `TestFont` parent and a child carrying `inherit`, `unset` or
`initial` (including upper-case spellings and the `FONT` property name) through the `font`
shorthand and through the `font-family`, `font-weight` and `font-style` longhands, and asserts the
child is pixel-identical to the equivalent keyword-free document - `inherit`/`unset` take the
parent's value, `initial` the property's initial value (and `font: initial` also the size 16) - and
that a quoted `"inherit"` stays a family name. The oblique tests assert that `oblique` followed by
`deg`, `grad`, `rad` or `turn` angles (signs, upper-case units and the +-90deg boundaries `90deg`,
`100grad` and `0.25turn`) selects the italic face from the `font` shorthand, that an out-of-range
angle, an unknown unit, a space before the unit, an angle before `oblique` or a bare number makes the
whole shorthand invalid so it is dropped, and that the `font-style` longhand accepts `oblique` with
a valid angle but ignores extra tokens and bad angles. The keyword-case test asserts `BOLD`,
`Bold`, `bOlD`, `NORMAL`, `ITALIC`, `Oblique` and `OBLIQUE 10DEG` select the right face from a
presentation attribute, an inline style and a stylesheet rule.

#### CanvasNetSvg-SvgCodec-CssWideKeywordsOnPaintAndStroke: inherit and unset on paint and stroke

**SvgCodec_Load_InheritAndUnsetOnPaintAndStroke_TakeTheParentValue** draws a `rect` with a lime fill inside a `g` that
sets a blue fill and a red stroke 2 units wide, and gives the `rect` `inherit` (as attributes), `inherit`, or `unset`
(as an inline style) for the fill, the stroke, and the stroke width: the center of the `rect` is the parent's blue, the
stroke is the parent's red on both sides of the edge (pixels 3 and 4 of the row), and the pixel outside it is
transparent. Before the keywords were handled, `stroke-width: inherit` made the load fail.

**SvgCodec_Load_OpacityKeywordUnderTranslucentParent_FollowsNonInheritedSemantics** draws a black `rect` inside a `g` of
opacity .5: `unset`, `revert`, and `initial` give the `rect` the initial opacity 1 (alpha 128 overall), `inherit` gives
it the parent's own .5 (alpha 64), and `0.8` gives alpha 102.

#### CanvasNetSvg-SvgCodec-LengthMath: calc(), min(), max() and clamp()

**Tests**: `SvgCodec_Load_MathFunction_Evaluates`,
`SvgCodec_Load_DashArrayEntryMathFunction_IsOneEntry`,
`SvgCodec_Load_OverComplexMathExpression_ThrowsInvalidDataException`,
`SvgCodec_Load_StrokeNumberMath_IsUserUnits`,
`SvgCodec_Load_AttributeNumberMath_GeometryIsUserUnits`,
`SvgCodec_Load_MathTypeMix_StillThrowsInvalidDataException`,
`SvgCodec_Load_MathResultIsLengthOrLiteralNumber_StillAccepted`,
`SvgCodec_Load_LineHeightNumberMath_IsMultiplier`,
`SvgCodec_Load_LineHeightLengthMathAndTypeMix_FollowsType`,
`SvgCodec_Load_NegativeLineHeightMath_ClampsToZero`,
`SvgCodec_Load_MaskRegionBoundingBoxMath_UsesFractionBasis`,
`SvgCodec_Load_MaskRegionBoundingBoxMixedPercentAndNumber_FallsBackToDefault`,
`SvgCodec_Load_GradientBoundingBoxNumberMath_IsAccepted`,
`SvgCodec_Load_FontSizeAttributeNumberMath_IsUserUnits`

Asserts the evaluator on `calc()` with mixed units, percentages and font-relative operands,
precedence and parentheses, nesting, case-insensitive function names, and `min()`/`max()`/
`clamp()`; asserts a math function with spaces and commas is one `stroke-dasharray` entry; and
asserts that an expression nested beyond the depth cap or longer than the length cap is rejected
(the invalid-expression cases themselves are listed under the malformed-value requirement).
The result type is asserted to be kept (SVG 2 Painting `<length-percentage> | <number>` for the
stroke trio, and SVG 2 Types 4.2 "Attribute syntax" for presentation attributes; browser behavior
has not been verified). `calc(1 + 1)` (2), `min(1, 2)` (1), `max(1, 2)` (2), `clamp(1, 2, 3)` (2),
`calc(2 * 3)` (6) and `calc(0)` (0) are numbers, so each is user units, rendering pixel-identical
to the literal number, as `stroke-width`, a `stroke-dasharray` entry and `stroke-dashoffset` - from a
presentation attribute, an inline style and a `<style>` rule - and (attribute only) as a `rect`
`width`, a `circle` `r`, a `line` `x2`, a `use` `width`, a `marker` `markerWidth` and a `text` `x`; a
value that differs from the property's initial value is also asserted to differ from the render
with the property absent. A mixed expression (`calc(1 + 1px)`, `calc(10% + 1)`, `calc(1px * 1px)`,
`min(1, 1px)`) still throws `InvalidDataException` as a `rect` width, a `stroke-width`, a dash entry
and a dash offset, while a literal `10`, `calc(2 * 10px)` and `max(10px, 2em)` still render. A number-typed
`font-size` attribute (`calc(5 + 5)`, `min(10, 20)`, `max(10, 20)`, `clamp(10, 15, 20)`) measures
10, 10, 20 and 15 under a parent size of 40. For `line-height` the number-typed results (`calc(1 + 1)`,
`min(2, 3)`, `max(1, 2)` and `font: 10px/calc(1 + 1) serif`) are asserted to be multipliers
re-multiplied by a descendant's font size (`1lh` is 100 under a child `font-size` of 50, not a fixed
2), a length result (`calc(1px + 1px)`, `calc(20% + 1px)`) stays a fixed length, and the invalid mix
`calc(10% + 1)` is ignored. A negative math result (`calc(10px - 20px)`, `calc(1 - 2)`,
`min(-1px, 2px)` and `font: 10px/calc(1px - 5px) serif`) is asserted to be clamped to 0, so a
`calc(1lh + 30px)` bar under a child `font-size` of 50 measures 30 (Edge headless measures 30 too).
For an `objectBoundingBox` mask region on a non-square document,
`calc(10% + 5%)`, `calc(100% / 4)`, `min(10%, 20%)`, `calc(50% + 0px)` and `calc(0.1 + 0.2)` are
asserted pixel-identical to `15%`, `25%`, `10%`, `50%` and `0.3` (and different from the default
region), while `calc(10% + 0.1)` - a percentage mixed with a number - is asserted identical to the
default region; a number-typed `calc(0.5 + 0.25)` is accepted as a gradient's `x2`.

#### CanvasNetSvg-SvgCodec-LengthMalformedPolicy: Malformed Lengths by Class

**Tests**: `SvgCodec_Load_MalformedGeometryLength_ThrowsInvalidDataException`,
`SvgCodec_Load_MalformedStrokeLength_IsIgnoredAsIfAbsent`,
`SvgCodec_Load_OverComplexMathExpression_ThrowsInvalidDataException`,
`SvgCodec_Load_GradientCoordinateMalformed_FallsBackToDefault`,
`SvgCodec_Load_MaskRegionWithUnits_ConvertsAndMalformedFallsBack`,
`SvgCodec_GetInfo_RootSize_ConvertsUnitsOrFallsBack`,
`SvgCodec_Load_MalformedFontSize_IsIgnoredAndInherited`,
`SvgCodec_Load_MalformedLineHeight_IsIgnored`,
`SvgCodec_Load_NegativeLiteralLineHeight_IsIgnored`,
`SvgCodec_Load_NonPositiveFontSize_RendersNoText`,
`SvgCodec_Load_MalformedTextDxDy_IsIgnored`,
`SvgCodec_Load_InvalidFontShorthand_IsDropped`,
`SvgCodec_Load_FontShorthandNegativeLineHeight_DropsTheWholeDeclaration`,
`SvgCodec_Load_MathTypeMix_StillThrowsInvalidDataException`,
`SvgCodec_GetInfo_RootSizeNumberMath_ResolvesToUserUnits`,
`SvgCodec_GetInfo_RootSizeMixedTypeMath_FallsBackTo300x150`,
`SvgCodec_Load_TextDxDyNumberMath_IsUserUnits`,
`SvgCodec_Load_GradientUserSpaceNumberMath_IsUserUnits`,
`SvgCodec_Load_GradientUserSpaceMixedTypeMath_FallsBackToDefault`,
`SvgCodec_Load_PatternUserSpaceNumberMath_IsUserUnits`,
`SvgCodec_Load_MaskRegionUserSpaceNumberMath_IsUserUnits`,
`SvgCodec_Load_FontSizeNumberMathFromCss_IsIgnoredAndInherited`,
`SvgCodec_GetInfoAndLoad_RootFontSizeAttributeNumberMath_Agree`,
`SvgCodec_Load_InvalidObliqueAngle_DropsShorthand`

Class S: thirty malformed geometry values (unknown units, a space before the unit, a bare unit,
a dangling exponent, `NaN`/`Infinity`, an over-magnitude `1e6in`, mismatched or unbalanced
`calc()` forms, division by zero, a product of lengths) are each asserted to throw exactly
`InvalidDataException` (`Assert.Throws` rejects any other type, so a raw `FormatException` fails
the test), and an invalid `stroke-width`, `stroke-dashoffset` or `stroke-dasharray` is not in this class: it is a
property value, so it is ignored as if absent (CSS Syntax 3; SVG 2 error handling) and the stroke draws with the
initial value (`SvgCodec_Load_MalformedStrokeLength_IsIgnoredAsIfAbsent` compares each with the same line without
the attribute).
Class T: a malformed gradient coordinate falls back to the default as if absent, a malformed
mask-region value falls back to the default region, and a root size with an unknown unit or no
basis counts as absent. Class F: a malformed `font-size` (attribute and inline style) is dropped
and the next lower source applies, else the parent's size is inherited (see the fall-through tests
under the font-size requirement); a malformed `line-height` and `dx`/`dy` are ignored (a negative
literal `line-height` of `-5px` or `-2` leaves the `calc(1lh + 30px)` bar at the normal 90), an invalid
shorthand is dropped whole (a negative literal line height such as `font: 10px/-5px serif` included: the group's
`font-size` of 20 stays in effect, so a `calc(1em + 30px)` bar is 50 wide, as Edge draws it, against 40 for the valid
`font: 10px/5px serif`), and a zero or negative size still renders no text (existing behavior).
A number-typed math result is user units where SVG 2 allows a number, so only a mixed expression is
malformed there: `calc(1 + 1px)`, `calc(10% + 1)`, `calc(1px * 1px)` and `min(1, 1px)` are asserted to
throw `InvalidDataException` in a geometry length, `stroke-width`, a dash entry and a dash offset
(class S), a root `width`/`height` of `calc(1 + 1px)`/`calc(10% + 1)` counts as absent so `GetInfo`
reports 300x150 (class T), `font-size` `calc(1px + 2)`, `min(1, 1px)` and `calc(10% + 1)` are ignored
and inherited, and under `userSpaceOnUse` a gradient `x2='calc(1 + 1px)'` falls back to the default
like an absent value (class T). The number-typed results themselves are asserted as user units: a
root `width='calc(1 + 1)' height='min(1, 2)'` makes `GetInfo` report 2x1 and `Load` fill that surface,
a text `dx='calc(1 + 1)' dy='min(1, 2)'` renders identically to `dx='2' dy='1'`, and a
`userSpaceOnUse` gradient `x2`, pattern tile and mask region render identically to the literal
numbers. The one place a number-typed math result stays invalid is a `font-size` declared in CSS
(an inline style, a `<style>` rule, the `font` shorthand and the `font` attribute): `calc(1 + 1)`,
`min(1, 2)`, `max(1, 2)` and `clamp(1, 2, 3)` there are ignored and the parent's size inherited
(class F), whereas the root `font-size` attribute `calc(5 + 5)` makes `GetInfo` report 20 for
`width='2em'` and `Load` agree, and the same value in the root's inline style is ignored by both
(the root sizes against 16, giving 32). An invalid oblique angle
drops the whole `font` shorthand.
The pre-existing tests that pin the strict behavior for `NaN`/`Infinity`/over-magnitude geometry
continue to pass unmodified.

#### CanvasNetSvg-SvgCodec-UnsupportedConstructsIgnored: Out-of-Scope Constructs Tolerated

**Tests**: `SvgCodec_Load_UnsupportedConstructs_StillRendersRestOfDocument`,
`SvgCodec_Load_ToleratesUnsupportedConstructFixture_StillRendersRemainingContent`

Builds a document containing `style`, `mask`, `clipPath`, `pattern`, and a nested `svg` (drawn in its viewport)
alongside an ordinary `rect`, and asserts the ordinary `rect` still renders — proving none of these elements aborts the
whole document. `mask`/`clipPath` are defined but never referenced by any element's own `mask`/`clip-path` attribute in
this particular fixture, so this test only exercises their (unchanged) "non-rendering element, tolerated as a defs-only
declaration" status - see `CanvasNetSvg-SvgCodec-ClipPathRendering`/ `CanvasNetSvg-SvgCodec-MaskRendering` below for
their own dedicated coverage once actually referenced; like `filter`, they are no longer an out-of-scope construct when
referenced. A real fixture file (`SvgFixtures/tolerant-unsupported.svg`, whose `filter` def is now genuinely supported
but simply never referenced by any element) exercises the same property end-to-end. See
`CanvasNetSvg-SvgCodec-FilterRendering`/`CanvasNetSvg-SvgCodec-FilterResourceSafety` below for `filter`'s own dedicated
coverage - it is no longer an out-of-scope construct.

#### CanvasNetSvg-SvgCodec-FilterRendering: Filter Primitive Chain Evaluation and Region Computation

**Tests**: `SvgCodec_Load_FeFloodFilter_RendersSolidColorBehindElement`,
`SvgCodec_Load_FeFloodFeMergeFilter_RendersFloodBehindSourceGraphic`,
`SvgCodec_Load_FeFloodFeGaussianBlurFeCompositeFilter_RendersBlurredHaloBehindContent`,
`SvgCodec_Load_FilterUnsupportedPrimitive_PassesThroughSourceGraphicUnchanged`,
`SvgCodec_Load_FilterDefaultRegion_ExpandsBoundingBoxByTenAndTwentyPercent`,
`SvgCodec_Load_FilterExplicitRegion_UsesDeclaredXYWidthHeight`,
`SvgCodec_Load_FilterUnitsUserSpaceOnUse_ReadsRegionAsAbsoluteCoordinates`,
`SvgCodec_Load_FilterUnitsUserSpaceOnUsePercentages_ResolveAgainstViewport`,
`SvgCodec_Load_FilterUnitsUserSpaceOnUseOnHorizontalLine_IsApplied`,
`SvgCodec_Load_FeOffsetFilter_ShiftsSourceGraphicByDxDy`,
`SvgCodec_Load_FeOffsetFilterWithHalfPixelDx_RoundsAwayFromZeroNotToEven`,
`SvgCodec_Load_LabelHaloFixture_RendersWhiteHaloBehindLineMidpointLabel`,
`SvgCodec_Load_InkscapeFiltersFixture_ToleratesFiltersAndRendersFlowerContent`,
`SvgCodec_Load_FeCompositeOperatorIn_KeepsForegroundWeightedByBackgroundAlpha`,
`SvgCodec_Load_FeCompositeOperatorAtop_BlendsBothInputsWeightedByBothAlphas`,
`SvgCodec_Load_FeCompositeOperatorXor_KeepsEachInputWhereTheOtherHasNoCoverage`,
`SvgCodec_Load_FeCompositeOperatorXorWithHalfChannelValue_RoundsAwayFromZeroNotToEven`,
`SvgCodec_Load_FilterRegionOnStrokedShape_UsesGeometryBoundsNotStroke`,
`SvgCodec_Load_ObjectBoundingBoxEffectsOnHorizontalLine_PaintNothing`,
`SvgCodec_Load_OpacityWithFeFloodFilter_AppliesOpacityToFilteredResultNotSource`,
`SvgCodec_Load_FePrimitiveSubregionUserSpace_ReadsUserLengths`,
`SvgCodec_Load_FePrimitiveSubregionOmittedAttributes_DefaultToTheInputUnion`,
`SvgCodec_Load_FilterPrimitiveUnitsObjectBoundingBox_ScalesOffsetByTheBox`,
`SvgCodec_Load_FilterPrimitiveUnitsObjectBoundingBox_ReadsSubregionFractions`,
`SvgCodec_Load_FilterPrimitiveUnitsObjectBoundingBox_BlurScalesPerAxis`,
`SvgCodec_Load_FeCompositeOperatorArithmetic_MatchesHandComputedFormula`,
`SvgCodec_Load_FeCompositeOperatorArithmeticAlpha_MatchesFormulaNotHardcodedOrDropped`,
`SvgCodec_Load_FeCompositeOperatorArithmeticOutOfRangeResult_ClampsToValidByteRange`,
`SvgCodec_Load_FeCompositeArithmeticWithDiffuseLighting_TracksSourceAlphaSilhouette`

Asserts a bare `feFlood` primitive's flood color entirely replaces the referencing element's own content, filling the
(default, bounding-box-relative) filter region including the area behind the element's own shape, since a lone `feFlood`
never references `SourceGraphic`; asserts `feMerge` layers a `feFlood` result behind a `SourceGraphic` layer in document
order, so the flood is visible outside the element's own bounds while the element's own fill remains visible on top at
its own location; asserts a conventional `feFlood` → `feComposite(operator="out")` → `feGaussianBlur` → `feMerge`
halo/glow recipe produces a genuinely softened (partially transparent, not hard-edged) flood color just outside the
element's own edge - proving the blur actually ran - while the element's own fill remains fully opaque and unaffected at
its center; asserts a genuinely unrecognized filter child (`feBogusPrimitive`) is not a filter primitive (Filter Effects
1): the reader drops it, so it is neither thrown on nor does it blank the element's content; asserts the filter region's
default computation expands the referencing element's own bounding box by exactly -10%/-10%/120%/120%, verified at
pixels just inside and just outside each computed edge; asserts an explicit `filter` `x`/`y`/`width`/`height` overrides
the default region computation; asserts `filterUnits="userSpaceOnUse"` reads the region as absolute user-space
coordinates (a 0,0 30x30 region floods only that corner, not the rect at 40,40), resolves a percentage against the
viewport (10%/10%/20%/20% of 200x100 is 20,10 40x20) and an omitted attribute as its initial value of the viewport (the
whole canvas), and applies on a stroked horizontal `line` because the region does not need the object bounding box -
each matching Edge headless; asserts the region on a stroked `rect` is laid out on its fill geometry box, so the stroke
outside that box is not flooded, and that a filter on a stroked horizontal `line` (an object bounding box with no
height) draws nothing, as in Edge; and asserts `feOffset` shifts its input by `dx`/`dy` prior to compositing back onto
the canvas. Primitive units and subregions: under the default `primitiveUnits="userSpaceOnUse"` a flood subregion
`x="5" width="5"` (or `50%` of the viewport) on a 10-unit user space drawn at 20 pixels floods pixel columns 10 to 19;
an `feOffset` with no subregion of a flood confined to x 2 to 8 is clipped to that span (the shifted flood shows from 6
to 8), and with `width="8"` alone its x still defaults to 2; under `primitiveUnits="objectBoundingBox"` an `feOffset`
`dx="0.5"` shifts a 10-unit box by 5 units, a flood subregion `x="0.5" width="0.5"` (or `50%`) floods the right half of
a 20x10 box, and `stdDeviation="0.1"` on a 40x10 box blurs 4 units across but 1 unit down (the blur shows 6 units beside
the box and not 6 units above it). Every expected pixel of these tests was checked against an Edge headless render of
the same document. Two real fixture files corroborate this end to end: `SvgFixtures/label-halo.svg` mirrors the reported
real-world bug (a `filter="url(#label-bg)"` white halo behind a line's own midpoint label, previously invisible while
`filter` was ignored), and the large, real, third-party `SvgFixtures/InkscapeFilters.svg` (see
`CanvasNetSvg-SvgCodec-UnsupportedConstructsIgnored`'s predecessor coverage of this same fixture) proves this
genuinely-evaluated filter-chain support, including its own `feSpecularLighting`/`feDiffuseLighting`/arithmetic-mode
`feComposite` chains (all fully implemented and separately covered by their own dedicated requirements below), holds at
real-world scale and complexity, not only for small synthetic documents. `feComposite`'s `in`, `atop`, and `xor`
Porter-Duff operators (`over`/`out` were already covered above) are each additionally verified deterministically and
synthetically, against two full-region, semi-transparent `feFlood` inputs that isolate the operator's own per-pixel
formula from any shape-geometry/filter-region overlap concern: `in` keeps the "in" input's own color weighted by the
"in2" input's own alpha; `atop` blends both inputs' own colors weighted by (`in2`'s alpha, `1 - in`'s alpha); and `xor`
keeps each input only where the other has no coverage - each asserting the exact expected pixel value the documented
formula produces. `feOffset`'s own `dx`/`dy`-to-pixel conversion and `feComposite`'s own per-channel output are each
additionally verified to round away-from-zero (matching `Surface.CompositeOverSpanCore`'s established convention), not
the `MathF.Round` default of banker's/round-to-even rounding: a `dx` that scales to exactly 0.5 pixels rounds up to a
full 1-pixel shift, and an `xor` composite chosen to produce a computed channel value of exactly 126.5 rounds up to 127,
not down to 126. Asserts a `rect` with `opacity="0.5"` and a filter whose entire chain is a single, fully-opaque
`feFlood` renders the flood at approximately 50% alpha, not fully opaque - a regression test for a defect where
`opacity` was applied while painting the pre-filter `SourceGraphic` (so the filter chain, and the final compositing
step, both then operated on already-attenuated content with no further opacity ever applied) instead of being applied
exactly once, afterward, to the filter's own final output, per SVG's "opacity applies to the filtered result as a whole"
semantics. `feComposite`'s `arithmetic` operator - the one Porter-Duff-family operator defined by the spec to operate on
premultiplied color values rather than straight ones - is verified against its own `k1*i1*i2 + k2*i1 + k3*i2 + k4`
formula (applied identically to color and alpha), computed by hand: a plain color-formula test with non-trivial
`k1`/`k2`/`k3` values and fully-opaque inputs; a second test isolating the alpha channel specifically (using only `k1`
and `k3`, both non-zero, against two different flood opacities) to prove alpha is computed via the same formula rather
than being hardcoded to `1` or silently dropped; and a third test verifying results outside `[0,1]` are clamped rather
than wrapping or throwing. A fourth, regression test reproduces the exact structural pattern of `InkscapeFilters.svg`'s
`filter50` (`feGaussianBlur` → `feDiffuseLighting` - whose output alpha is always fully opaque per spec, regardless of
its input's own alpha - → `feComposite operator="arithmetic"` combining the always-opaque lighting result with itself,
then again with `SourceGraphic`) against a simple circle: prior to this operator being implemented, the
previously-unimplemented `arithmetic` case fell through to a no-op passthrough of its first input, so the always-opaque
`feDiffuseLighting` alpha propagated unchanged through the entire chain, producing an opaque rectangular blob covering
the whole filter region regardless of the source shape's own silhouette; with `arithmetic` correctly implemented, the
final composite's alpha algebraically reduces (for `filter50`'s own `k1`/`k3` values) to `min(2 * sourceAlpha, 1)`, so
the test asserts a point outside the circle's geometry (but inside the oversized filter region) renders fully
transparent, while a point well inside the circle renders fully opaque - proving the fix restores the source shape's own
silhouette rather than a filter-region-shaped blob. This same fix is additionally corroborated end to end by
`SvgCodec_Load_InkscapeFiltersFixture_...`'s own hand-recomputed pixel expectations, since `InkscapeFilters.svg`'s
`filter48` also relies on this operator.

#### CanvasNetSvg-SvgCodec-FilterResourceSafety: Filter Dangling Reference and Resource-Bound Tolerance

**Tests**: `SvgCodec_Load_FilterDanglingReference_RendersElementNormally`,
`SvgCodec_Load_FilterPathologicallyLargeRegion_SkipsFilterRatherThanUnboundedAllocation`,
`SvgCodec_Load_FilterWithZeroPrimitivesAndHugeRegion_SkipsFilterRatherThanAllocatingSurface`,
`SvgCodec_Load_FilterPathologicallyLargeBlurStdDeviation_ClampsRatherThanUnboundedWork`,
`SvgCodec_Load_FilterExcessivePrimitiveCount_SkipsFilterRatherThanUnboundedWork`,
`SvgCodec_Load_FeMergeExcessiveNodeCount_SkipsFilterRatherThanUnboundedWork`,
`SvgCodec_Load_FilterReferencedByManyShapesExceedingCumulativeBudget_FallsBackToUnfilteredForExcessShapes`,
`SvgCodec_Load_ClipMaskAndFilter_CountsEveryEffectSurface`,
`SvgCodec_Load_SubregionPrimitiveChain_ChargesClipCopies`,
`SvgCodec_Load_FilterCharge_IncludesContentBufferUnit`,
`SvgCodec_Load_SourceAlphaViaMergeNodeOrIn2_IsCountedAndCharged`

Asserts a `filter="url(#id)"` reference to a nonexistent id renders the element normally, exactly
as if no `filter` attribute were present, matching this codec's general dangling-reference
convention (`ResolvePaint`/`ResolveMarkerElement`); asserts a filter region large enough to require
an unreasonably large temporary surface (`width`/`height` of `100000%`) is tolerantly skipped
entirely, rather than attempting an allocation exceeding `Surface.MaxDimension`, with the element
still rendering its own normal content; asserts a `filter` element with zero primitive children,
paired with that same pathologically large region, is likewise tolerantly skipped before any
temporary surface is allocated - a regression test for a defect where a zero primitive/work-unit
count trivially passed the upfront work-budget check, letting the code allocate a potentially
enormous `SourceGraphic` surface for a filter that, having no primitives, could never change the
rendered output; asserts an `feGaussianBlur` `stdDeviation` many orders
of magnitude larger than the fixed `MaxFilterBlurStdDeviationPixels` bound is clamped rather than
causing unbounded work - the box-blur implementation's own cost does not scale with the requested
radius, so the work stays bounded and a heavily diluted (rather than crashing or
hanging) result is produced; and asserts a filter chain with an excessive number of primitives (5,000 chained
`feGaussianBlur` primitives, mirroring a reported repro that took ~26 seconds prior to this bound)
is tolerantly skipped entirely rather than evaluated - the internal `RenderDiagnostics` counters
(no timing assertions) show zero effects surfaces allocated and zero work charged, instead of
5,000 region-sized blur passes - bounding the primitive-count × region-area cost dimension that
`MaxTotalRenderedElements`/`GeometryWorkBudget` do not cover, since neither tracks a single
filter's own per-primitive, region-sized buffer cost. Also asserts a `feMerge` primitive with an
excessive number (5,000) of `feMergeNode` children is likewise tolerantly skipped, rather than
bypassing the primitive-count work budget - a regression test for a defect where the budget check
counted a `feMerge` as a single primitive regardless of its own `feMergeNode` child count, even
though `ApplyFeMerge` performs one full-surface composite per child, letting a pathological
`feMerge` node count bypass the budget while still performing unbounded work. Finally, asserts a
regression test for a code-review finding that the per-filter `MaxFilterPrimitiveWorkUnits`
ceiling is enforced independently for every individual filtered element, so a single `filter`
definition referenced by many shapes could be charged that same ceiling once per reference with no
bound on the total number of references: 13 shapes reference one filter chain that individually
charges exactly the per-filter ceiling (499 primitive units plus the content buffer, against a 100×100
region) every time - the
first 10 references' cumulative total stays within the new `FilterWorkBudget`'s
`MaxCumulativeFilterWorkUnits` ceiling (50,000,000) and are genuinely filtered (rendering the
chain's trailing `feFlood` solid color), while the 11th through 13th references would push the
cumulative total over that ceiling and tolerantly fall back to unfiltered rendering (their own
plain fill color) instead of throwing - proving the new cumulative, per-`Load`-call budget bounds
total filter-evaluation work across the whole document, a dimension neither
`MaxFilterPrimitiveWorkUnits` (per-filter-application only) nor `MaxTotalRenderedElements`
(counts a filtered shape identically to an unfiltered one) previously covered. The
`RenderDiagnostics.EffectSurfacesAllocated` counter means "all effects-pipeline surfaces
allocated" (the content buffer, the clip-path coverage buffer, the mask source buffer,
`SourceAlpha`, and each primitive's or subregion clip's output buffer; scratch buffers inside one
primitive are not counted), so each filtered shape in these tests contributes two (content plus
the `feFlood` output); the separate `SvgCodec_Load_ClipMaskAndFilter_CountsEveryEffectSurface`
test asserts a clipped, masked and filtered element counts four. A primitive with an explicit
subregion allocates one further region-sized clip copy, which is both counted and charged:
`SvgCodec_Load_SubregionPrimitiveChain_ChargesClipCopies` compares a three-primitive chain with and
without subregions and asserts the surface count rises from four to seven and the charged work
rises in the same 4:7 ratio. `WorkCharged` is tracked independently. The charge for a filter is
(primitive units + 1 content unit [+ 1 for `SourceAlpha`]) region areas, so a one-`feFlood` filter is
charged two areas and a two-`feFlood` filter three (`SvgCodec_Load_FilterCharge_IncludesContentBufferUnit`);
`SvgCodec_Load_SourceAlphaViaMergeNodeOrIn2_IsCountedAndCharged` shows a `SourceAlpha` reached only through
an `feMergeNode` or an `in2` adds one counted surface and one charged area;
the cumulative-budget tests use 498 no-op primitives plus a flood so each application is exactly five
million units, and the subregion chain test compares the 4-to-7 unit ratio.

#### CanvasNetSvg-SvgCodec-GroupFilterRendering: Group-Level Filter Rendering on g/symbol/use

**Tests**: `SvgCodec_Load_GroupFilter_FeFloodOnGWithTwoChildren_FillsCombinedBoundsIncludingGap`,
`SvgCodec_Load_GroupFilter_UseReferencingSymbolWithFilter_FillsCombinedBounds`,
`SvgCodec_Load_GroupFilter_FilterOnUseTargetingPlainG_FillsCombinedBounds`,
`SvgCodec_Load_GroupFilterWithOpacity_AppliesOpacityToFilteredResultNotChildren`,
`SvgCodec_Load_GroupFilterWithTransform_EvaluatesFilterInGroupsLocalSpace`,
`SvgCodec_Load_GroupFilterWithDanglingReference_RendersChildrenNormally`,
`SvgCodec_Load_GroupFilterOnEmptyGroup_RendersNothingWithoutThrowing`,
`SvgCodec_Load_GroupFilterInsideMarkerContent_FilterHasNoEffect`,
`SvgCodec_Load_GroupFilterReferencedByManyUsesExceedingCumulativeBudget_FallsBackToUnfilteredForExcessUses`,
`SvgCodec_Load_InkscapeFiltersFixture_ToleratesFiltersAndRendersFlowerContent`,
`SvgCodec_Load_FilteredGroupNearTotalElementBudget_RendersWithoutThrowing`,
`SvgCodec_Load_ClippedGroupWithLineMarkerExtendingBeyondLineBounds_MarkerPixelsSurviveClip`,
`SvgCodec_Load_ClippedGroupWithNestedFilteredChildExpandingBeyondOwnBounds_PreservesFullNestedFilterOutput`,
`SvgCodec_Load_GroupFilterWithNestedFilteredChild_RegionUsesGroupGeometryBounds`,
`SvgCodec_Load_EffectsOnStrokedGroup_UseGeometryBoundsNotStroke`,
`SvgCodec_Load_DeeplyNestedFilteredGroupsExceedingCumulativeBoundsPrePassBudget_ThrowsInvalidDataException`,
`SvgCodec_Load_ModestlyNestedFilteredGroups_RenderCorrectlyWithoutFalsePositiveFallback`,
`SvgCodec_Load_OuterGroupFilterWithPathologicallyOversizedDescendantFilter_StillAppliesOuterFilter`,
`SvgCodec_Load_DeeplyNestedFilteredGroupsWithEnormousInnerPath_ThrowsInvalidDataException`,
`SvgCodec_Load_ModestlyNestedFilteredGroupsWithNormalPath_RenderCorrectlyWithoutFalsePositiveFallback`

Asserts a `filter` on a `<g>` wrapping two non-overlapping `rect` elements is evaluated once
against the group's own *combined* subtree bounds, not per-child: a bare `feFlood` fills its
whole region solid, so the gap between the two `rect`s - which neither child's own individual
bounds cover - being filled proves the filter region was computed from the group's combined
bounds. Asserts a
`filter` on a `<use>` element referencing a `<symbol>` renders the resolved subtree offscreen and
filters the combined result the same way, and a further test proves the same holds when the
`<use>`'s referenced target is a plain `<g>` rather than a `<symbol>`, since those two target
kinds are dispatched through separate code paths (`RenderElement`'s `"g"`/`"symbol"` case versus
`RenderUse`). Asserts a group's own `opacity` attenuates the filtered result exactly once, the
same convention already established for single filtered shapes
(`CanvasNetSvg-SvgCodec-FilterRendering`'s own
`SvgCodec_Load_OpacityWithFeFloodFilter_AppliesOpacityToFilteredResultNotSource`). Asserts a
group's own `transform` establishes the coordinate space both the filter region and an
`feOffset` primitive's `dx`/`dy` shift are computed in, by reproducing the same on-canvas
geometry as `SvgCodec_Load_FeOffsetFilter_ShiftsSourceGraphicByDxDy`'s single-shape case through a
combination of the group's own `transform` and the child rect's own local position. Asserts a
group `filter` attribute referencing a nonexistent id is tolerated as a silent no-op, mirroring
this codec's general dangling-reference convention, and that an empty, filtered `<g>` (no
children at all, so the bounds pre-pass has nothing to compute a region from) is likewise
tolerated without throwing rather than requiring special-case handling. Asserts a `filter`
attribute on a `<g>` nested *inside* a `<marker>`'s own content continues to have no effect - the
group-level counterpart of
`CanvasNetSvg-SvgCodec-FilterRendering`'s predecessor marker-content coverage - since
`marker` content is never recursed into by the ordinary element walk regardless of any nested
`filter` attribute. Asserts the same cumulative, per-`Load`-call `FilterWorkBudget` also caps
group-level filter work: the group-level counterpart of
`SvgCodec_Load_FilterReferencedByManyShapesExceedingCumulativeBudget_FallsBackToUnfilteredForExcessShapes`
above, using 13 `<use>` elements referencing a shared filtered `<g>` target instead of 13
directly-filtered `rect` elements, with the same first-10-filtered/last-3-fallback split. Finally,
the large, real, third-party `SvgFixtures/InkscapeFilters.svg` fixture (already exercised by
`CanvasNetSvg-SvgCodec-FilterRendering` above) corroborates group-level filtering at real-world
scale: its flower template places most flower instances via `<use filter="url(#...)"
xlink:href="#b"/>`, where `#b` is itself a `<g>` containing several petal `<use>` references - a
filter on the outermost `<use>` therefore now genuinely evaluates against the whole resolved
flower subtree, rather than having no effect. The fixture test asserts a genuinely altered pixel
color at a previously-asserted interior pixel (proving the filter chain, including its
`feGaussianBlur`/`feSpecularLighting` steps, now actually runs), and asserts a "blur bleed"
pixel pair - one offset position relative to a filtered flower shows nonzero alpha from blur
spread, while the identical offset relative to the one unfiltered flower remains exactly zero -
directly proving the filter is genuinely evaluated rather than merely tolerated without error.

Two further regression tests close a code-review finding pair in this same bounds pre-pass
(`ComputeSubtreeLocalBounds`). First,
`SvgCodec_Load_FilteredGroupNearTotalElementBudget_RendersWithoutThrowing` proves the pre-pass no
longer double-charges the real, per-`Load`-call `MaxTotalRenderedElements` counter/
`GeometryWorkBudget`: a filtered `<g>` containing 60,000 elements - comfortably under the fixed
100,000-element ceiling for a single charge, but enough to have exceeded it under the old
double-charge (once from the bounds pre-pass, once again from the real render pass that follows
it) - now renders successfully (its `feFlood` fills the whole canvas red) instead of throwing
`InvalidDataException`, matching what an equivalent *unfiltered* document of the same size would
have done all along. Second,
`SvgCodec_Load_ClippedGroupWithLineMarkerExtendingBeyondLineBounds_MarkerPixelsSurviveClip`
proves the pre-pass now folds a `line`'s own placed marker content into the group's combined
painted bounds: a 20x20 arrowhead-style marker centered on the line's end vertex extends far beyond the
line's own tiny stroke-expanded outline, and a point deep inside the marker's own painted square
(but well outside the line's own bounds) shows the marker's fill color surviving a group clip that
covers the whole canvas - proving the offscreen buffer (sized from the painted box when only a clip
applies) was sized large enough to avoid silently clipping the marker's pixels before the
clip/composite step ever saw them. A filter or mask region on a group is laid out on the group's
geometry box instead (the union of its children's fill geometry, without stroke, markers or nested
filter regions): `SvgCodec_Load_EffectsOnStrokedGroup_UseGeometryBoundsNotStroke` asserts that a
mask, a filter and an objectBoundingBox clip on a group around a stroked `rect` all keep the left
half of the fill box and nothing outside it, and
`SvgCodec_Load_GroupFilterWithNestedFilteredChild_RegionUsesGroupGeometryBounds` asserts a child's
own, much larger filter region does not enlarge the group's region, so the group filter clips it.
Edge headless draws all of these the same way.

A third regression test closes a further code-review finding in the same bounds pre-pass: a
descendant that itself carries its own `filter` attribute whose own filter region extends beyond
its raw geometry (an `feFlood` combined with a deliberately enlarged filter
`x`/`y`/`width`/`height` region, in
`SvgCodec_Load_ClippedGroupWithNestedFilteredChildExpandingBeyondOwnBounds_PreservesFullNestedFilterOutput`)
used to have only its raw geometry bounds folded into the pre-pass, not its own filter's actual
(larger) output extent. A tiny 4x4 rect carries an `innerFlood` filter whose region is expanded to
roughly cover the whole 100x100 canvas, wrapped in an outer `<g>` with a user-space clip covering
the whole canvas; points far outside the rect's own raw bounds but
inside the inner filter's actual expanded region now show the inner `feFlood`'s red output
surviving the outer group's own offscreen round-trip, proving the outer group's buffer is sized
from the inner filter's own expanded output rather than merely the inner shape's raw geometry -
while a point outside even that generously-expanded region remains untouched, confirming the fix
is a genuine bounds correction rather than an unconditional expand-to-fill-the-canvas regression.

A fourth pair of regression tests closes a further code-review finding in this same bounds
pre-pass: the local-scratch counter/budget fix above means each individual
`RenderFilteredGroup` invocation's own pre-pass gets a fresh, full-sized ceiling every time, so a
document with many levels of nested filtered groups, each wrapping a large subtree, could force
total pre-pass work proportional to `depth * subtree-size` - unbounded by
`MaxTotalRenderedElements`/`GeometryWorkBudget`, since every nesting level "resets" those
per-invocation limits.
`SvgCodec_Load_DeeplyNestedFilteredGroupsExceedingCumulativeBoundsPrePassBudget_ThrowsInvalidDataException`
constructs a chain of nested filtered `<g>` elements deep enough (comfortably within
`MaxElementDepth`) wrapping a leaf `<rect>` count chosen so their combined, per-nesting-level
bounds pre-pass work exceeds the new cumulative `BoundsPrePassWorkBudget` ceiling, while the
document's own *real* total rendered-element count stays comfortably under the separate
`MaxTotalRenderedElements` ceiling - isolating the assertion to the new cumulative pre-pass
budget specifically, rather than incidentally tripping a pre-existing guard - and asserts `Load`
throws `InvalidDataException` rather than performing unbounded pre-pass work.
`SvgCodec_Load_ModestlyNestedFilteredGroups_RenderCorrectlyWithoutFalsePositiveFallback` is the
companion non-regression test: a modest, realistic few levels of nested filtered groups (each
wrapping a small number of shapes) renders its innermost filter's effect correctly, proving the
new cumulative ceiling is generous enough that ordinary real-world nested-filtered-group
documents are never spuriously rejected.

A fifth regression test closes a further code-review finding in `ApplyOwnFilterToLocalBounds`: it
used to always substitute a descendant's filter-expanded local region for its raw geometry bounds
whenever that descendant's filter had at least one primitive, even when the descendant's own
filter region was so pathologically oversized that the real render pass would later reject it via
`ComputeFilterRegionPixelBounds`'s `MaxCoordinateMagnitude` check and fall back to unfiltered
rendering at the descendant's own raw bounds - by which point the pre-pass had already used the
doomed, much larger expanded region to compute the *ancestor's* own combined bounds, which could
itself then trip the ancestor's own real pixel-space rejection checks, incorrectly skipping a
perfectly reasonable outer filter.
`SvgCodec_Load_OuterGroupFilterWithPathologicallyOversizedDescendantFilter_StillAppliesOuterFilter`
wraps a tiny rect - whose own `innerHuge` filter's region is deliberately expanded to roughly
4,000,000 local-space units square, far beyond `MaxCoordinateMagnitude`'s 1,000,000, guaranteeing
real-render-time rejection - inside an outer `<g>` with its own plain `feFlood` filter, and asserts
the outer `feFlood`'s own color still paints its own (correctly, modestly sized) filter region:
proving the new local-space "is this descendant filter obviously doomed" check keeps the doomed
inner filter's region from poisoning the outer filter's own bounds and causing it to be
tolerantly skipped, while a point outside the outer filter's own region remains untouched,
confirming the fix does not merely disable region expansion altogether.

A sixth pair of regression tests closes a final code-review finding in this same bounds pre-pass:
the cumulative `BoundsPrePassWorkBudget` added above only charged once per element visit, never
accounting for the actual geometry-parsing work each visit performs, so a single element with an
enormous `d`/`points`/text value, nested under many levels of filtered groups, would still have
that same enormous geometry fully re-parsed once per nesting level - a `depth * geometry-size` CPU
cost neither that per-visit charge nor any individual invocation's own fresh `GeometryWorkBudget`
bounds. `SvgCodec_Load_DeeplyNestedFilteredGroupsWithEnormousInnerPath_ThrowsInvalidDataException`
constructs 20 nested filtered `<g>` levels wrapping a single `<path>` whose `d` attribute has
30,000 commands - comfortably under the 200,000-command per-invocation `GeometryWorkBudget`
ceiling on its own, isolating the assertion to the new geometry-weighted cumulative charge
specifically - and asserts `Load` throws `InvalidDataException` rather than performing 20 full
re-parses of that same path.
`SvgCodec_Load_ModestlyNestedFilteredGroupsWithNormalPath_RenderCorrectlyWithoutFalsePositiveFallback`
is the companion non-regression test: 5 levels of nested filtered groups wrapping one small,
ordinary path renders its fill color correctly, proving the new geometry-weighted ceiling is
generous enough that ordinary real-world documents are never spuriously rejected.

#### CanvasNetSvg-SvgCodec-FeColorMatrix: `feColorMatrix` Type Evaluation

**Tests**: `SvgCodec_Load_FeColorMatrixTypeMatrix_AppliesFullAffineTransform`,
`SvgCodec_Load_FeColorMatrixTypeSaturate_DesaturatesTowardGray`,
`SvgCodec_Load_FeColorMatrixTypeHueRotate_RotatesHueByAngle`,
`SvgCodec_Load_FeColorMatrixTypeLuminanceToAlpha_ConvertsLuminanceToAlphaChannel`,
`SvgCodec_Load_FeColorMatrixMissingValuesAttribute_FallsBackToTypeDefault`

Asserts the `matrix` form applies a full 4x5 affine color transform to the input pixel values;
asserts `saturate` moves a colored source toward gray without changing its coverage; asserts
`hueRotate` rotates a known source hue into the expected target channel ordering; asserts
`luminanceToAlpha` zeros color while deriving alpha from luminance; and asserts omitted `values`
fall back to the SVG-defined default for the chosen type instead of rejecting the filter.

#### CanvasNetSvg-SvgCodec-FeComponentTransfer: `feComponentTransfer` Per-Channel Remapping

**Tests**: `SvgCodec_Load_FeFuncRTypeTable_RemapsRedChannel`,
`SvgCodec_Load_FeFuncGTypeDiscrete_StepsGreenChannel`,
`SvgCodec_Load_FeFuncBTypeLinear_ScalesAndOffsetsBlueChannel`,
`SvgCodec_Load_FeFuncATypeGamma_AppliesGammaCurveToAlpha`,
`SvgCodec_Load_MissingFeFuncChild_ChannelUnchanged`

Asserts each supported transfer-function form is evaluated on its matching channel: table lookup
interpolates red from an authored table, discrete transfer steps green into authored buckets,
linear transfer scales and offsets blue, and gamma transfer reshapes alpha through amplitude,
exponent, and offset. The missing-child regression test proves an omitted `feFunc*` element
leaves that channel unchanged rather than clearing or corrupting it.

#### CanvasNetSvg-SvgCodec-FeMorphology: `feMorphology` Erode/Dilate Support

**Tests**: `SvgCodec_Load_FeMorphologyOperatorErode_ShrinksOpaqueRegion`,
`SvgCodec_Load_FeMorphologyOperatorDilate_GrowsOpaqueRegion`,
`SvgCodec_Load_FeMorphologyRadiusExceedingCap_ThrowsInvalidDataException`,
`SvgCodec_Load_FeMorphologyNegativeRadius_TreatedAsIdentity`

Asserts `operator="erode"` contracts an opaque source region, `operator="dilate"` expands it,
negative radii are treated as identity rather than malformed input, and a radius that resolves
above the fixed pixel cap is rejected with `InvalidDataException` before any large-neighborhood
processing is attempted.

#### CanvasNetSvg-SvgCodec-FeConvolveMatrix: `feConvolveMatrix` Kernel Evaluation

**Tests**: `SvgCodec_Load_FeConvolveMatrixIdentityKernel_LeavesInputUnchanged`,
`SvgCodec_Load_FeConvolveMatrixEdgeDetectKernel_ProducesExpectedEdgeResponse`,
`SvgCodec_Load_FeConvolveMatrixEdgeModeWrap_SamplesAcrossOppositeEdge`,
`SvgCodec_Load_FeConvolveMatrixPreserveAlphaTrue_LeavesAlphaChannelUnchanged`,
`SvgCodec_Load_FeConvolveMatrixOrderExceedingCap_ThrowsInvalidDataException`,
`SvgCodec_Load_FeConvolveMatrixKernelMatrixCountMismatchOrder_TolerantlyPassesThrough`

Asserts an identity kernel preserves the source exactly, a hand-authored edge-detect kernel
produces the expected response at known pixels, `edgeMode="wrap"` samples from the opposite edge,
`preserveAlpha="true"` keeps the original alpha channel unchanged while still filtering color, an
oversized `order` is rejected with `InvalidDataException`, and a malformed `kernelMatrix` count
falls back to a tolerant passthrough instead of throwing or corrupting later primitive inputs.

#### CanvasNetSvg-SvgCodec-FeDisplacementMap: `feDisplacementMap` Channel-Based Sampling

**Tests**: `SvgCodec_Load_FeDisplacementMapPositiveScaleWithRedChannelSelector_DisplacesSourcePixels`,
`SvgCodec_Load_FeDisplacementMapZeroScale_LeavesInputUnchanged`

Asserts a positive `scale` together with a red-channel selector actually displaces the sampled
source pixel into a new location, proving the primitive consults the second input and moves the
first input accordingly; and asserts a zero scale leaves the source unchanged, proving the effect
reduces cleanly to identity when authored to do so.

#### CanvasNetSvg-SvgCodec-FeTile: Primitive Subregion Tiling

**Tests**: `SvgCodec_Load_FeTileTilesUpstreamPrimitiveSubregionAcrossFilterRegion`,
`SvgCodec_Load_FeTileNoUpstreamSubregion_TilesWholeRegionAsIdentity`,
`SvgCodec_Load_FePrimitiveWithSubregion_ClipsOutputToDeclaredXYWidthHeight`,
`SvgCodec_Load_FePrimitiveWithoutSubregion_UnaffectedByNewMechanism`

Asserts a primitive that declares its own `x`/`y`/`width`/`height` is clipped to that subregion, read in user units
(a flood at `x="5" width="5"` of a 10-unit box fills its right half, as Edge draws it), and that a downstream `feTile`
repeats exactly that clipped tile (a 2-unit square) across the broader filter region. The companion regressions prove
that when no primitive subregion is declared and the inputs are standard inputs, existing whole-region behavior remains
unchanged and `feTile` degenerates to an identity repeat of the full input.

#### CanvasNetSvg-SvgCodec-FeDropShadow: `feDropShadow` Expansion of Existing Primitives

**Tests**: `SvgCodec_Load_FeDropShadow_MatchesManualBlurOffsetFloodCompositeChainEquivalent`,
`SvgCodec_Load_FeDropShadowDefaultDxDyStdDeviation_OffsetsShadowBy2Pixels`

Asserts `feDropShadow` renders byte-identically to the hand-authored blur/offset/flood/composite
chain SVG defines as its semantic equivalent, proving it reuses the existing primitive behavior
correctly; and asserts omitted `dx`, `dy`, and `stdDeviation` fall back to SVG's default 2-pixel
shadow offset behavior rather than leaving the shadow without that shift.

#### CanvasNetSvg-SvgCodec-FeImage: `feImage` Raster and Element Reference Inputs

**Tests**: `SvgCodec_Load_FeImageDataUriRasterHref_RendersDecodedRasterIntoSubregion`,
`SvgCodec_Load_FeImageElementReferenceHref_RendersReferencedElementOffscreen`,
`SvgCodec_Load_FeImageElementReferenceHrefExceedingMaxUseDepth_TolerantlyRendersEmpty`,
`SvgCodec_Load_FeImageDanglingElementReference_RendersEmptyWithoutThrowing`

Asserts a raster/data-URI `href` is decoded and sampled into the primitive subregion (`x="5" width="5"` in user units,
the right half of a 10-unit box, as Edge draws it) with the expected fitted output; asserts an `href="#id"` reference
renders the resolved SVG element into an offscreen primitive surface and exposes that result to later primitives;
asserts the reused `MaxUseDepth` recursion guard tolerantly produces no nested output once reached; and asserts a
reference to a missing id is ignored without throwing.

#### CanvasNetSvg-SvgCodec-FeDiffuseLighting: `feDiffuseLighting` Lambertian Surface Lighting

**Tests**: `SvgCodec_Load_FeDiffuseLightingFlatAlphaDistantLightAt90DegreesElevation_ProducesUniformLitColor`,
`SvgCodec_Load_FeDiffuseLightingOutputAlpha_IsAlwaysFullyOpaque`,
`SvgCodec_Load_FeDiffuseLightingDiffuseConstant_ScalesOutputLinearly`,
`SvgCodec_Load_FeDiffuseLightingPointLightDirectlyAbove_ProducesBrighterCenterThanEdge`

Asserts a flat-alpha surface lit by a `feDistantLight` at 90-degree elevation (`N=L=(0,0,1)`)
produces the exact hand-computable `diffuseConstant * lighting-color` result; asserts the output
alpha channel is always fully opaque regardless of the computed color, per the Lambertian
formula's own specification; asserts `diffuseConstant` scales the output linearly; and asserts a
`fePointLight` positioned directly above a bump's center lights that center more brightly than a
point near the bump's tilted rim, proving the light's own position (not just a constant direction)
genuinely drives the per-pixel light vector.

#### CanvasNetSvg-SvgCodec-FeSpecularLighting: `feSpecularLighting` Blinn-Phong Surface Lighting

**Tests**: `SvgCodec_Load_FeSpecularLightingSpotLightOutsideLimitingConeAngle_ProducesNoLight`,
`SvgCodec_Load_FeSpecularLightingFlatAlphaDistantLightAt90DegreesElevation_ProducesUniformSpecularHighlight`,
`SvgCodec_Load_FeSpecularLightingOutputAlpha_EqualsMaxOfRgbNotOne`,
`SvgCodec_Load_FeSpecularLightingSpecularExponent_IncreasesFocusOfHighlight`

Asserts a point well outside a `feSpotLight`'s own `limitingConeAngle` receives exactly zero
light, even though the un-cutoff spot attenuation formula alone would otherwise still contribute a
small positive amount there; asserts a flat-alpha surface lit by a `feDistantLight` at 90-degree
elevation produces the exact hand-computable Blinn-Phong result (`N.H = 1` regardless of
`specularExponent`); asserts the output alpha channel equals the maximum of its own computed
R/G/B channels - deliberately proven against a color whose largest channel is green, not red, to
rule out either channel being hard-coded or alpha being forced to `255`; and asserts increasing
`specularExponent` at a fixed off-axis angle reduces the specular contribution, the mathematical
basis for a sharper, more focused highlight.

#### CanvasNetSvg-SvgCodec-FeTurbulence: `feTurbulence` Reference Perlin Noise

**Tests**: `SvgCodec_TurbulenceTablesRandom_10000thValueFromSeedOne_MatchesSpecPublishedTestVector`,
`SvgCodec_Load_FeTurbulenceSameSeedTwoLoadCalls_ProducesIdenticalOutput`,
`SvgCodec_Load_FeTurbulenceDifferentSeeds_ProducesDifferentOutput`,
`SvgCodec_Load_FeTurbulenceTypeTurbulenceVsFractalNoise_ProduceDifferentRemapping`,
`SvgCodec_Load_FeTurbulenceNumOctavesVariation_ProducesDifferentOutputThanSingleOctave`,
`SvgCodec_Load_FeTurbulenceOutput_ValuesSpanNonDegenerateRangeAcrossPixels`,
`SvgCodec_Load_FeTurbulenceStitchTilesStitch_TolerantlyFallsBackToNoStitchBehavior`

Asserts the specification's own published Park-Miller PRNG conformance test vector (the
10,000th value generated from seed `1` equals exactly `1043618065`) via reflection against the
private permutation-table PRNG helper directly - the strongest available spec-fidelity proof for
this primitive's reference-algorithm transcription. Asserts two independent `Load` calls against
an identical document produce byte-for-byte identical output (determinism); asserts different
`seed` values produce different output, proving `seed` genuinely feeds the permutation-table
initialization rather than being tolerantly ignored; asserts `type="turbulence"` and
`type="fractalNoise"` apply distinct color-conversion formulas against the same underlying noise
field; asserts varying `numOctaves` changes the output, proving each additional octave's
contribution is genuinely summed rather than the parameter being ignored; asserts the generated
noise field spans a non-degenerate range of values across pixels rather than collapsing to a
constant; and asserts `stitchTiles="stitch"` tolerantly falls back to `noStitch` behavior rather
than throwing.

#### CanvasNetSvg-SvgCodec-FeBlend: `feBlend` CSS Compositing Blend Modes

**Tests**: `SvgCodec_Load_FeBlendSeparableMode_MatchesHandComputedFormula`,
`SvgCodec_Load_FeBlendModeOverlay_MatchesHardLightWithSwappedArguments`,
`SvgCodec_Load_FeBlendModeNormal_MatchesFeCompositeOperatorOver`,
`SvgCodec_Load_FeBlendPartiallyTransparentSource_CompositesAlphaCorrectly`,
`SvgCodec_Load_FeBlendModeLuminosity_MatchesSpecFormulaWithoutClipping`,
`SvgCodec_Load_FeBlendModeLuminosity_ClipColorClampsOutOfRangeChannel`,
`SvgCodec_Load_FeBlendModeUnrecognizedOrAbsent_BothFallBackToNormal`

Asserts each of `feBlend`'s twelve separable modes (`normal`, `multiply`, `screen`, `overlay`,
`darken`, `lighten`, `color-dodge`, `color-burn`, `hard-light`, `soft-light`, `difference`,
`exclusion`)
produces the exact byte value the CSS Compositing Level 1 formula for that mode computes by hand
against a fixed, partially-different backdrop/source gray pair, run as a single `[Theory]` covering
all modes rather than one test per mode; additionally asserts, with a second, dedicated
backdrop/source pair chosen so the swapped- and non-swapped-argument results differ, that `overlay`
matches `HardLight(Cs, Cb)` (its own backdrop/source arguments swapped relative to `hard-light`'s
own `HardLight(Cb, Cs)`) rather than `hard-light`'s own non-swapped formula - proving the
implementation did not simply delegate to the existing `hard-light` helper with its arguments in
their original order; asserts `mode="normal"` produces byte-identical output to
the equivalent `feComposite operator="over"` composite, proving the "blend function returns the
source color unchanged" special case for `normal` is wired correctly; asserts two differently,
partially-transparent inputs (a semi-transparent source over a semi-transparent backdrop) composite
via the CSS Compositing simple-alpha formula (`Co = Cs x (1 - ab / ar) + ...`, applied on straight,
un-premultiplied colors, matching the specification precisely rather than any premultiplied
shortcut) to the exact hand-computed color and alpha; and, for the four non-separable modes
(`hue`, `saturation`, `color`, `luminosity`, which the spec requires be evaluated via the whole-RGB
`Lum`/`ClipColor`/`SetLum`/`Sat`/`SetSat` reference algorithm rather than any per-channel
approximation) asserts `luminosity` twice: once against a backdrop/source pair whose `SetLum`-shifted
result already lies within `[0,1]` on every channel (no `ClipColor` correction needed), and once
against a pair specifically chosen so the shifted result exceeds `1` on one channel, forcing
`ClipColor`'s own rescale-toward-luminosity branch to execute, both verified against the spec's
formula worked through step by step by hand; and asserts an absent `mode` attribute and an
unrecognized `mode` value both fall back to `normal`, per the specification's own default and
tolerant-unknown-value handling.

#### CanvasNetSvg-SvgCodec-FilterPrimitiveResourceSafety: Primitive-Specific Filter Caps

**Tests**: `SvgCodec_Load_FeConvolveMatrixOrderExceedingCap_ThrowsInvalidDataException`,
`SvgCodec_Load_FeMorphologyRadiusExceedingCap_ThrowsInvalidDataException`,
`SvgCodec_Load_FeTurbulenceNumOctavesExceedingCap_ThrowsInvalidDataException`,
`SvgCodec_Load_FilterExcessivePrimitiveCount_SkipsFilterRatherThanUnboundedWork`,
`SvgCodec_Load_FilterReferencedByManyShapesExceedingCumulativeBudget_FallsBackToUnfilteredForExcessShapes`

Asserts the three primitive-specific attribute sanity caps reject absurd convolution order,
morphology radius, and turbulence octave-count values with `InvalidDataException`, distinguishing
malformed single-attribute input from the codec's tolerant aggregate-work fallback path. The
existing filter-budget regressions remain listed here as supporting evidence that these
primitive-specific checks plug into the same broader bounded-work model rather than bypassing it.

#### CanvasNetSvg-SvgCodec-ClipPathRendering: `clipPath` Union-of-Children Hard Clipping

**Tests**: `SvgCodec_Load_ClipPathUserSpaceOnUse_ClipsToAbsoluteCircle`,
`SvgCodec_Load_ClipPathObjectBoundingBox_ScalesClipContentToReferenceBounds`,
`SvgCodec_Load_ClipPathMultipleChildren_ClipsToUnionOfAllShapes`,
`SvgCodec_Load_DanglingClipPathReference_RendersUnclipped`,
`SvgCodec_Load_ClipPathChildClipRuleEvenOdd_ProducesHoleAtOverlap`,
`SvgCodec_Load_ClipPathOnGroup_ClipsCombinedGroupContent`,
`SvgCodec_Load_ClipPathReferencesNonClipPathElement_RendersUnclipped`,
`SvgCodec_Load_ClipPathObjectBoundingBoxOnStrokedShape_UsesGeometryBoundsNotStroke`,
`SvgCodec_Load_EffectsOnStrokedGroup_UseGeometryBoundsNotStroke`,
`SvgCodec_Load_ObjectBoundingBoxEffectsOnHorizontalLine_PaintNothing`,
`SvgCodec_Load_UserSpaceOnUseEffectsOnHorizontalLine_AreDrawn`

Asserts a `clip-path="url(#id)"` referencing a `clipPath` with the default (`userSpaceOnUse`)
`clipPathUnits` clips a rect's own fill to a circle positioned in the referencing element's own
local space, verified at points inside and outside the circle; asserts
`clipPathUnits="objectBoundingBox"` instead resolves the clip child's own coordinates as
fractions of the referencing element's own bounding box, verified by comparing against the
same-shaped `userSpaceOnUse` case scaled to a different reference rect's own bounds; asserts a
`clipPath` with two non-overlapping children (a rect and a circle) clips to their combined union
rather than only the last child or their intersection, verified at a point inside each child
individually; asserts a `clip-path` reference to a nonexistent id renders the element fully
unclipped, matching this codec's general dangling-reference convention; asserts a `clipPath`
child's own `clip-rule="evenodd"` produces a hole where two overlapping shapes coincide (an
outer square minus an inner, evenodd-ruled square), distinguishing it from the `nonzero` default
which would instead produce their union with no hole; asserts `clip-path` on a `<g>` clips the
combined rendered content of all of its children as a single unit, the same
"whole-subtree-as-one-unit" convention `CanvasNetSvg-SvgCodec-GroupFilterRendering` already
establishes for group-level `filter`; and asserts a `clip-path` reference that resolves to a
well-formed element which is not literally a `clipPath` (a plain `rect`) is tolerated as a no-op,
rendering unclipped, mirroring this codec's existing `filter`/marker wrong-element-type tolerance.
The object bounding box is the fill geometry without stroke: an `objectBoundingBox` clip of the
left half on a stroked `rect` (alone or inside a `g`) keeps the fill and the inner half of the
stroke and removes the stroke outside the fill box; on a stroked horizontal `line`, whose box has
no height, it draws nothing, while a `userSpaceOnUse` clip still draws the line. Edge headless
draws each of these cases the same way.

#### CanvasNetSvg-SvgCodec-MaskRendering: `mask` Luminance Semantics and Independent Unit Attributes

**Tests**: `SvgCodec_Load_MaskDefaultLuminance_WhiteRevealsBlackHides`,
`SvgCodec_Load_MaskGrayShape_AttenuatesAlphaProportionallyToLuminance`,
`SvgCodec_Load_MaskUnitsUserSpaceOnUse_ReadsRegionAsAbsoluteCoordinates`,
`SvgCodec_Load_MaskContentUnitsObjectBoundingBox_ScalesMaskContentToReferenceBounds`,
`SvgCodec_Load_MaskOnUseElement_MasksResolvedTarget`,
`SvgCodec_Load_MaskRegionUserSpaceOmittedAttribute_DefaultsAgainstViewport`,
`SvgCodec_Load_MaskObjectBoundingBoxOnStrokedShape_UsesGeometryBoundsNotStroke`,
`SvgCodec_Load_EffectsOnStrokedGroup_UseGeometryBoundsNotStroke`,
`SvgCodec_Load_ObjectBoundingBoxEffectsOnHorizontalLine_PaintNothing`,
`SvgCodec_Load_UserSpaceOnUseEffectsOnHorizontalLine_AreDrawn`

Asserts a `mask="url(#id)"` referencing a `mask` element with a white rect over half the
referencing element's own bounds and a black rect over the other half fully reveals the element
under the white region and fully hides it under the black region, proving the default luminance
mask semantics; asserts a mid-gray mask shape attenuates the referencing element's own alpha
proportionally to that gray's own computed luminance (the standard sRGB coefficients
`0.2125*R + 0.7154*G + 0.0721*B`), verified against the exact expected alpha value rather than
merely "some partial value"; asserts `maskUnits="userSpaceOnUse"` reads the mask's own
`x`/`y`/`width`/`height` region box as literal absolute local-space coordinates rather than
fractions of the referencing element's own bounding box; asserts `maskContentUnits="objectBoundingBox"`
independently scales the mask's own *content* coordinates as fractions of the referencing
element's own bounding box while the mask's own region box (`maskUnits`, left at its default)
is unaffected - proving the two attributes are resolved independently rather than one being
mistakenly conflated with (or overriding) the other; and asserts `mask` on a `<use>` element
masks the whole resolved target subtree as a single unit, the same convention
`CanvasNetSvg-SvgCodec-GroupFilterRendering` already establishes for group-level `filter`
and `CanvasNetSvg-SvgCodec-ClipPathRendering` establishes for group-level `clip-path`.
`SvgCodec_Load_MaskRegionUserSpaceOmittedAttribute_DefaultsAgainstViewport` omits each of `x`,
`y`, `width` and `height` in turn from a `userSpaceOnUse` region over a shape in the bottom-right
quarter of a 200x100 document, and asserts the render is pixel-identical to the literal viewport
value of the initial percentage (`-20`, `-10`, `240` and `120`: `-10%` or `120%` of the viewport
width or height) and differs from the bounding-box reading (`90`, `45`, `120` and `60`), which
clips the shape differently (CSS Masking 1: the initial values are percentages in both modes).
`SvgCodec_Load_MaskObjectBoundingBoxOnStrokedShape_UsesGeometryBoundsNotStroke` asserts that both an
`objectBoundingBox` region and `objectBoundingBox` content on a stroked `rect` are laid out on its
fill geometry box, so the stroke outside that box is masked away (the group form is covered by
`SvgCodec_Load_EffectsOnStrokedGroup_UseGeometryBoundsNotStroke`); a mask on a stroked horizontal
`line` draws nothing, unless both its region and its content are in `userSpaceOnUse`. Edge headless
draws each of these cases the same way.

#### CanvasNetSvg-SvgCodec-EffectOrdering: Clip/Mask-Before-Filter Ordering and Regression Coverage

**Tests**: `SvgCodec_Load_ClipPathWithFilter_AppliesClipBeforeFilter`,
`SvgCodec_Load_MaskWithFilter_AppliesMaskBeforeFilter`,
`SvgCodec_Load_FilterOnlyNoClipOrMask_RendersUnaffected`,
`SvgCodec_Load_PlainShapeNoEffects_RendersUnaffected`

Asserts an element carrying both `clip-path` and `filter` clips the element's own content to the
clip region *before* the filter's own primitive chain runs, by using a filter whose `feFlood`
would otherwise flood the whole (unclipped) filter region: only the portion of that flooded
region inside the clip shape is visible, proving the filter operated on already-clipped content
rather than the clip being applied (or ignored) after the filter, or applied to the filter's own
final output instead of its input. Asserts the analogous ordering for `mask` combined with
`filter`: the mask's own white region reveals the filter's flood output while the mask's own
black region (still within the filter's own, larger, expanded region) hides it entirely, proving
the mask was applied to the filter's `SourceGraphic` input, not its output. Two regression tests
close the loop on the shared effects-pipeline generalization these two features required:
`SvgCodec_Load_FilterOnlyNoClipOrMask_RendersUnaffected` re-verifies a group-level, filter-only
`<g>` (no `clip-path`/`mask` attribute anywhere) still renders identically to
`CanvasNetSvg-SvgCodec-GroupFilterRendering`'s own pre-existing coverage, proving the
generalized `RenderGroupWithEffects` entry point did not alter pre-existing filter-only
behavior; and `SvgCodec_Load_PlainShapeNoEffects_RendersUnaffected` proves a plain shape with
none of `filter`/`clip-path`/`mask` present still renders through the ordinary fast path (no
offscreen buffer of any kind allocated) with its own plain fill color, unaffected by either
generalization.

#### CanvasNetSvg-SvgCodec-EffectResourceSafety: Clip/Mask Resource-Safety Bounds

**Tests**: `SvgCodec_Load_MaskReferenceCycle_ThrowsInvalidDataException`,
`SvgCodec_Load_ClipPathReferencedByManyShapesExceedingCumulativeBudget_FallsBackToUnclippedForExcessShapes`,
`SvgCodec_Load_MaskReferencedByManyShapesExceedingCumulativeBudget_FallsBackToUnmaskedForExcessShapes`,
`SvgCodec_Load_ClipPathAndMaskCombinedExceedingCumulativeBudget_FallsBackToUnclippedUnmaskedForExcessShape`,
`SvgCodec_Load_ClipPathExceedsMaxShapesPerClipPath_TruncatesToFirst256Shapes`,
`SvgCodec_Load_MaskRegionExceedsMaxDimension_FallsBackToUnmaskedRendering`

Asserts a `mask` whose own content transitively re-references an ancestor element's own `mask`
(forming a reference cycle solely through `mask` attribute resolution, not plain element nesting
or `use`/`marker` references) throws `InvalidDataException` rather than overflowing the call
stack or hanging - caught for free by the pre-existing `MaxElementDepth` guard, since mask
content is rendered through the ordinary `RenderElement` walk rather than a bespoke traversal (see
the design doc's discussion of why clip-path, by contrast, needs no analogous cycle guard).
Asserts the shared, cumulative `FilterWorkBudget` ceiling (the same budget class filter
application already charges, reused rather than duplicated for clip/mask offscreen-buffer sizing

- see the design doc's rationale) is genuinely exhausted by clip-path-only and mask-only
offscreen-buffer charges, not merely approached: five giant, staggered shapes share one empty
`clipPath` (respectively, one empty, explicitly-sized `mask`), each charging exactly
`pixelWidth * pixelHeight` work units per application; the first four shapes' cumulative charge
stays within the ceiling, so their (empty) clip/mask genuinely applies and hides them completely,
while the fifth shape's charge would exceed the ceiling, so it tolerantly falls back to
unclipped/unmasked rendering and remains fully visible in its own exclusive band. Regression test
for a code-review finding that combining `clip-path` *and* `mask` on the same element previously
charged only one region-area unit total (rather than one per offscreen buffer actually allocated):
two giant, staggered shapes each combine an empty `clip-path` and an empty, explicitly-sized
`mask`, so each application now correctly charges three region-area units (content + clip coverage
- mask source); the first shape's combined charge stays within the ceiling and both its clip-path
and mask genuinely apply (fully invisible), while the second shape's combined charge exceeds the
ceiling and falls back to fully unclipped/unmasked rendering (visible in its own plain fill
color) - proving the combined charge, not merely one of the two effects' own charge, is what
correctly exhausts the shared budget. Asserts
`MaxClipPathShapesPerClipPath` caps a single `clipPath` element to its first 256 recognized direct
children - a 257th, distinctly positioned child is silently truncated (never rasterized onto the
clip's coverage buffer), while the first 256 children's own union still clips correctly, proving
truncation rather than an exception is the enforcement mechanism. Asserts a `mask` region whose
explicit `maskUnits="userSpaceOnUse"` `x`/`y`/`width`/`height` spans a pathologically large
local-space area - large enough that, once transformed to pixel space, it would exceed
`Surface.MaxDimension` - is rejected by the same pixel-space magnitude/dimension guard already
enforced for filter regions, tolerantly falling back to unmasked rendering rather than attempting
an oversized offscreen buffer allocation.

#### CanvasNetSvg-SvgCodec-PatternRendering: `pattern` Tiled Paint-Server Fill/Stroke

**Tests**: `SvgCodec_Load_PatternDefaultUnits_TilesOnceAcrossShapeBoundingBox`,
`SvgCodec_Load_PatternUserSpaceOnUseUnits_TilesRepeatedlyAcrossUserSpace`,
`SvgCodec_Load_PatternContentUnitsObjectBoundingBox_MapsContentThroughShapeBoundingBox`,
`SvgCodec_Load_PatternObjectBoundingBoxUnitsAndContentUnits_TilesAndContentBothScaleToBoundingBox`,
`SvgCodec_Load_PatternTransformRotate180_RotatesTiledContentPlacement`,
`SvgCodec_Load_PatternViewBox_FitsContentIntoTileBuffer`,
`SvgCodec_Load_PatternStroke_PaintsStrokeOutlineWithTiledContent`,
`SvgCodec_Load_PatternFillAndStroke_RenderIndependentPatterns`,
`SvgCodec_Load_DanglingPatternReference_RendersUnfilled`,
`SvgCodec_Load_FillReferencesNonPatternElement_RendersUnfilled`,
`SvgCodec_Load_PatternZeroWidthOrHeight_RendersUnfilledWithoutThrowing`,
`SvgCodec_Load_PatternWithoutWidthHeight_PaintsNothing`,
`SvgCodec_Load_PatternContentWithGroupAndGradient_RendersViaRecursiveElementWalk`,
`SvgCodec_Load_ObjectBoundingBoxPatternOnHorizontalLine_PaintsNothingOrTheFallback`,
`SvgCodec_Load_UserSpacePatternOnHorizontalLine_StillPaints`

Asserts a `fill="url(#id)"` referencing a `pattern` with the default `patternUnits` (`objectBoundingBox`) and an
explicit `width="1" height="1"` (per SVG, `width`/`height` themselves default to `0`, so a tile only ever renders once
they are specified; `SvgCodec_Load_PatternWithoutWidthHeight_PaintsNothing` pins that an omitted `width`/`height` paints
nothing in either units mode, SVG 2 "A value of zero disables rendering") tiles exactly once across the referencing
shape's own bounding box, with the tile's own content - a literal (`patternContentUnits`'s own default `userSpaceOnUse`)
rect, relative to the tile's origin, the corner of the box - painting only that single tile's own sub-region that far
from the corner; asserts `patternUnits="userSpaceOnUse"` instead reads the tile's own `x`/`y`/`width`/`height` as
literal, small user-space units, repeating the same tile many times across the whole plane, verified at a point inside
one repeated tile's own content and a point (the bounding box's own center) that lands outside any tile's content;
asserts `patternContentUnits="objectBoundingBox"` maps a content child's own literal coordinates through the size of the
referencing shape's own bounding box independently of whatever `patternUnits`/tile size is in effect, from the tile's
origin, verified against a point where the same literal numbers would land if instead interpreted as absolute user-space
units or placed at the corner of the box; asserts the fourth unit combination - `patternUnits="objectBoundingBox"`
combined with `patternContentUnits="objectBoundingBox"` - composes correctly: because
`patternContentUnits="objectBoundingBox"` always maps a content coordinate through the *whole* referencing shape's own
bounding box (never re-normalized to a smaller repeated tile's own sub-division), the same rendered tile content
genuinely repeats at each tile's own absolute position, verified at two repeated tiles' own content positions and a
point between them that remains unpainted; asserts a `patternTransform="rotate(180)"` rotates the tiled content's own
visible placement, verified against the un-rotated baseline position; asserts a `viewBox`/`preserveAspectRatio` pair on
the `pattern` element itself fits its content into the tile buffer via the same `preserveAspectRatio` fitting logic
already used for `<svg>`/`<symbol>`/`<marker>`, taking precedence over `patternContentUnits` when both are present;
asserts a pattern referenced from a `stroke` attribute paints the stroke's own generated outline with tiled content,
independent of the shape's own fill; asserts a shape with independent `fill="url(#a)"` and `stroke="url(#b)"` references
renders each pattern into its own respective region without either interfering with the other; asserts
`fill="url(#nonexistent)"` referencing a dangling id without a fallback color renders the shape unfilled (fully
transparent, the same as a dangling gradient reference, see *PaintReferenceFallback*); asserts a `fill` reference
without a fallback that resolves to a well-formed element which is not literally a `pattern` (a plain `rect`) is
tolerated as a no-op, rendering unfilled, mirroring this codec's existing `clipPath`/`mask`/`filter`/marker
wrong-element-type tolerance; asserts a `pattern` with a zero `width` or `height` renders the referencing shape unfilled
without throwing, per SVG's own "a pattern with no positive tile area applies no paint" semantics; and asserts a
`pattern`'s own content containing a nested `<g>` wrapping a `linearGradient`-filled shape renders correctly via the
ordinary recursive `RenderElement` walk (not a bespoke, feature-limited content renderer), proving tile content may
freely use this codec's other rendering features.

`SvgCodec_Load_ObjectBoundingBoxPatternOnHorizontalLine_PaintsNothingOrTheFallback` asserts that a pattern in the
default `objectBoundingBox` units stroked along a horizontal line (a bounding box with no height) is ignored, as in
Edge: the line without a fallback stays transparent, and the line written `url(#p) lime` is the solid fallback lime
along its whole length. `SvgCodec_Load_UserSpacePatternOnHorizontalLine_StillPaints` asserts that a
`userSpaceOnUse` pattern on the same kind of line is still drawn (blue tile color, not the red fallback).

#### CanvasNetSvg-SvgCodec-PatternTileSmoothing: Pattern Tile Sampling Is Scale-Aware

**Tests**: `SampleTileIntoRegion_MagnifiedTile_IsSmooth`, `SampleTileIntoRegion_MinifiedTile_IsAreaAveraged`,
`SampleTileIntoRegion_OneToOneTile_IsExactCopy`

`SvgPatternTileSmoothingTests.cs` calls the internal `SampleTileIntoRegion` directly with a one-row tile.
A 2x1 black/white tile drawn 20x larger (a scaled `patternTransform`) yields a many-level, non-decreasing ramp
whose tile-pixel boundary is mid-gray. An 8x1 alternating black/white tile drawn at half size is area-averaged to
uniform mid-gray instead of aliasing to stripes. A 4x1 tile drawn at exactly 1:1 repeats as an exact, bit-for-bit copy.

#### CanvasNetSvg-SvgCodec-PatternHrefInheritance: `pattern` Href Template Inheritance and Cycle Rejection

**Tests**: `SvgCodec_Load_PatternHrefInheritance_InheritsContentFromTemplate`,
`SvgCodec_Load_PatternHrefChainOfTwoHops_ResolvesToEventualContent`,
`SvgCodec_Load_PatternHrefCycle_ThrowsInvalidDataException`

Asserts a `pattern` element with no children of its own (carrying only its own
`x`/`y`/`width`/`height`/`patternUnits` geometry) inherits its rendered content from the `pattern`
it references via `href`, proving content is inherited while geometry is always read from the
originally-referenced element itself, exactly mirroring
`CanvasNetSvg-SvgCodec-GradientHrefInheritance`'s identical "geometry attributes are never
inherited, only content is" simplification for gradients; asserts an `href` chain of more than one
hop (an intermediate, content-less link between the originally-referenced pattern and the
eventual content-bearing template) still resolves to that eventual content; and asserts a
cyclical `href` chain (a pattern that, directly or through intermediate links, references itself)
throws `InvalidDataException` rather than looping indefinitely, mirroring
`CanvasNetSvg-SvgCodec-GradientHrefInheritance`'s identical cycle-rejection test.

#### CanvasNetSvg-SvgCodec-PatternResourceSafety: Pattern Resource-Safety Bounds

**Tests**: `SvgCodec_Load_PatternSelfReferencingContent_ThrowsInvalidDataException`,
`SvgCodec_Load_PatternTileExceedsMaxDimension_FallsBackToUnfilledRendering`,
`SvgCodec_Load_PatternReferencedByManyShapesExceedingCumulativeBudget_FallsBackToUnfilledForExcessShapes`

Asserts a `pattern` whose own content transitively contains a shape referencing that same pattern
again (a reference cycle formed solely through pattern-content resolution, rendered through the
ordinary `RenderElement` walk with `elementDepth + 1`) throws `InvalidDataException` rather than
overflowing the call stack or hanging - caught for free by the pre-existing `MaxElementDepth`
guard, exactly mirroring `CanvasNetSvg-SvgCodec-EffectResourceSafety`'s identical reliance for
a mask-reference cycle, with no new, pattern-specific depth constant introduced. Asserts a tile
whose pixel-space dimensions would exceed `Surface.MaxDimension` on either axis is rejected by
the same pixel-space magnitude/dimension guard already enforced for filter/mask regions,
tolerantly falling back to unfilled rendering rather than attempting an oversized tile-buffer
allocation. Asserts the shared, cumulative `FilterWorkBudget` ceiling (the same budget class
filter/clip-path/mask application already charges, reused rather than duplicated for pattern
tile-buffer-plus-region-buffer sizing) is genuinely exhausted, not merely approached: four
non-overlapping, equally-sized pattern-filled rects (arranged in a 2x2 grid, rather than the
staggered/overlapping geometry `CanvasNetSvg-SvgCodec-EffectResourceSafety`'s own budget
tests use, since a pattern's own budget-decline fallback is fully transparent/no-paint rather
than clip-path/mask's "paint normally, ignoring the effect" fallback - overlapping shapes would
let an earlier, successfully tiled shape's own paint remain visible underneath a later, declined
shape, making success and failure indistinguishable) each charge their own tile-plus-region
allocation cost against the shared budget; the first three shapes' cumulative charge stays within
the ceiling, so each is genuinely pattern-filled, while the fourth shape's charge would exceed the
ceiling, so it tolerantly falls back to rendering fully unfilled, verified via each shape's own
exclusive assertion pixel (deterministic pixel/behavioral assertions only - no wall-clock timing
of any kind).

#### CanvasNetSvg-SvgCodec-ImageRendering: `image` Data-URI Decode, Placement, and Effects-Pipeline Integration

**Tests**: `SvgCodec_Load_ImageDataUriPng_RendersDecodedPixelsAtPlacementRect`,
`SvgCodec_Load_ImageDataUriJpeg_RendersDecodedPixelsAtPlacementRect`,
`SvgCodec_Load_ImagePreserveAspectRatioMeet_LettersOrPillarboxesNonMatchingAspect`,
`SvgCodec_Load_ImagePreserveAspectRatioNone_StretchesNonUniformly`,
`SvgCodec_Load_ImageWithClipPath_ClipsToClipPathShape`,
`SvgCodec_Load_ImageWithMask_AttenuatesByMaskLuminance`,
`SvgCodec_Load_ImageWithFilter_AppliesFilterToDecodedPixels`,
`SvgCodec_Load_ImageWithOpacity_AppliesUniformAlphaToCompositedResult`,
`SvgCodec_Load_ImageZeroWidthOrHeight_RendersNothingWithoutThrowing`,
`SvgCodec_Load_ImageNoWidthOrHeightAttribute_RendersNothingWithoutThrowing`

Asserts a `data:image/png;base64,...` href decodes through the existing `PngCodec` and draws the
decoded pixels into the element's own `x`/`y`/`width`/`height` placement rect (verified inside and
outside that rect), and asserts a `data:image/jpeg;base64,...` href likewise decodes through the
existing `JpegCodec`, with a color-tolerance assertion accounting for JPEG's own lossy
compression; asserts the default `xMidYMid meet` `preserveAspectRatio` fit uniformly scales a
non-matching-aspect source image and centers it, leaving a transparent letterboxed remainder
outside the fitted content, and asserts `preserveAspectRatio="none"` instead stretches the same
source non-uniformly to exactly fill the placement rect with no letterbox remainder; asserts
`clip-path` still hard-clips an `image` element's own decoded content to the referenced
`clipPath` shape, asserts `mask` still attenuates it by the referenced `mask` element's own
luminance, and asserts `filter` still evaluates against it (a bare `feFlood` filter's own output
fully replaces the decoded raster, exactly as it would for any other filtered element) - each
proving `image` is integrated through the same effects pipeline every other renderable element
uses, with no special-casing; asserts an `image` element's own cascaded `opacity` attenuates the
final composited alpha exactly once, mirroring every other effects-capable element's identical
semantics; and asserts a zero-width/zero-height placement rect, and an `image` element with
neither `width` nor `height` present at all (both default to `0`, per this codec's documented
"no auto-sizing from intrinsic raster dimensions" simplification), each tolerantly render nothing
rather than throwing or dividing by zero.

#### CanvasNetSvg-SvgCodec-ImageSmoothResample: `image` Is Resampled Smoothly, `image-rendering` Selects Nearest

**Tests**: `Image_Enlarged_IsSmooth`, `Image_RenderingAttribute_IsNearest`, `Image_RenderingStyle_IsNearest`,
`Image_RenderingStylesheet_IsNearest`, `Image_Shrunk_KeepsOnePixelLine`,
`Image_RenderingInheritedFromGroup_IsNearest`, `Image_RenderingBogus_InheritsPixelatedFromParent`,
`Image_RenderingSmoothKeyword_OverridesPixelatedParent`, `FeImage_Enlarged_IsSmooth`,
`FeImage_Shrunk_KeepsOnePixelLine`

`SvgImageResamplingTests.cs` enlarges a 2x1 black/white image to 40x4: by default the row has many
gray levels; with `image-rendering` `pixelated` or `crisp-edges` (attribute, style declaration or
stylesheet rule) it has only the two source levels. A 100x1 image with a one-pixel line shrunk to 17
pixels keeps its area-proportional ink. The same enlarged and shrunk rasters are also rendered through
an `feImage` primitive (`FeImage_Enlarged_IsSmooth`, `FeImage_Shrunk_KeepsOnePixelLine`) so a regression
to nearest-neighbor there is detected.

`image-rendering` is inherited from an ancestor `g` (`Image_RenderingInheritedFromGroup_IsNearest`).
An unrecognized value (for example `bogus`) is ignored, so the element keeps inheriting the parent's
value (`Image_RenderingBogus_InheritsPixelatedFromParent`), while a recognized smooth keyword on the
element overrides a `pixelated` parent (`Image_RenderingSmoothKeyword_OverridesPixelatedParent`).
An `feImage` filter primitive always resamples smoothly and ignores `image-rendering`.
Where the image tests above compare against smoothed output they use a small tolerance, because smoothing
only changes pixels at or beside a source-pixel boundary; interior pixels are still asserted to their expected colors.

#### CanvasNetSvg-SvgCodec-ImageExternalHrefScope: `image` External-Href and Nested-SVG Scope Boundaries

**Tests**: `SvgCodec_Load_ImageExternalFileHref_RendersNothingWithoutFileAccess`,
`SvgCodec_Load_ImageNestedSvgDataUri_RendersNothingWithoutRecursion`,
`SvgCodec_Load_ImageMalformedBase64_SkipsElementWithoutThrowing`,
`SvgCodec_Load_ImageTruncatedPngData_SkipsElementWithoutThrowing`,
`SvgCodec_Load_ImageInterlacedPngData_RendersSameAsNonInterlaced`,
`SvgCodec_Load_ImageResolverNullByDefault_ExternalHrefStillRendersNothing`

Asserts an `image` element whose `href` is a relative file path (never a `data:` URI) renders
nothing at all when the caller supplied no `ImageResolver` (the default) and - since this codec
never constructs a `File`/`FileStream` for anything but a
`data:` URI's own in-memory payload - throws no exception even though the referenced path does
not exist on disk, directly proving the external-href-as-no-op security decision;
`SvgCodec_Load_ImageResolverNullByDefault_ExternalHrefStillRendersNothing` proves the default
`SvgLoadOptions` has a `null` resolver and that default options render exactly the same pixels as
the overload without options; asserts an `image` element whose `href` is a
well-formed nested SVG document embedded as a `data:image/svg+xml;base64,...` URI likewise renders
nothing, proving the nested-SVG-out-of-scope decision (this codec never attempts to re-parse it
as a second document, mirroring the same recursive-parsing-complexity reasoning that already
excludes `feImage`); asserts a malformed base64 payload (containing characters that are never
valid base64) is a tolerant per-element no-op - `Load` completes normally and the rest of the
document still renders - rather than an uncaught `FormatException` propagating out of `Load`;
asserts a well-formed base64 payload encoding a truncated/corrupt PNG (valid base64, but an
undecodable raster payload - a distinct failure path from malformed base64 itself) is likewise a
tolerant per-element no-op; and asserts a well-formed base64 payload encoding PngSuite's own
Adam7-interlaced fixture (`basi0g01.png`) is decoded like any other PNG - the rendered result is
pixel-identical to rendering the non-interlaced `basn0g01.png` holding the same image, and it
really paints over the background (it is not skipped).

#### CanvasNetSvg-SvgCodec-ImageResolver: Opt-In `ImageResolver`

**Tests**: `SvgCodec_Load_ImageResolverSet_ReceivesRawHrefAndXlinkHref`,
`SvgCodec_Load_ImageResolverSet_ReceivesPixelSizeAfterTransform`,
`SvgCodec_Load_ImageResolverReturnsSurface_IsPlacedLikeADataUri`,
`SvgCodec_Load_ImageResolverReturnsSurface_HonorsPreserveAspectRatio`,
`SvgCodec_Load_ImageResolverReturnsSurface_AppliesOpacityAndClipPath`,
`SvgCodec_Load_ImageResolverReturnsSurface_ImageRenderingPixelatedUsesNearest`,
`SvgCodec_Load_ImageResolverReturnsNull_RendersNothingWithoutThrowing`,
`SvgCodec_Load_ImageResolverSet_DataUriAndFragmentAndEmptyHrefNeverCallResolver`,
`SvgCodec_Load_ImageResolverThrows_ExceptionPropagatesUnchanged`,
`SvgCodec_Load_ImageResolverThrows_PropagatesTheSameException`,
`SvgCodec_Load_ImageResolverThrowsFormatException_IsNotReportedAsInvalidSvgData`,
`SvgCodec_Load_ImageResolverReturnsSurface_IsDisposedByCodec`,
`SvgCodec_Load_ImageResolverSet_FeImageExternalHrefDoesNotCallResolver`,
`SvgCodec_Load_ImageResolverSet_SameHrefTwiceAndTwoRenders_CallsResolverEachTime`,
`SvgCodec_Load_ImageResolverSet_SkewOrNonUniformScale_RequestsThePlacementAspect`,
`SvgCodec_Load_ImageResolverReturnsRequestedSize_SkewX_FillsTheWholeParallelogram`,
`SvgCodec_Load_ImageResolverReturnsRequestedSize_NonUniformScale_FillsTheStretchedBox`,
`SvgCodec_Load_ImageResolverReturnsRequestedSize_RotateAndScale_FillsThePlacement`

`SvgImageResolverTests.cs` renders small documents (a 10 by 10 viewBox with a red background) with a resolver and
asserts: the request holds the raw `href` of both the `href` and the `xlink:href` forms, trimmed
(`ReceivesRawHrefAndXlinkHref`); the pixel size is the size of the placement after the composed transform,
rounded up and at least 1, for the viewBox scale, a group `scale`, a `rotate(90)`, a fractional size, and a tiny size
(`ReceivesPixelSizeAfterTransform`); under `skewX(30)`, `scale(2,1)`, and `rotate(30) scale(1,2)` a 40 by 20
placement is requested with its own 2:1 aspect at the largest stretch of the transform (54 x 27, 80 x 40, and 80 x 40;
`RequestsThePlacementAspect`), and a resolver that returns a solid green surface of exactly the requested size fills
the whole transformed placement under each of those transforms - green near the four corners and at the center, red
just outside each side, where a request with the transformed edge lengths would leave the picture letterboxed twice
with red bands along two sides (`SkewX_FillsTheWholeParallelogram`, `NonUniformScale_FillsTheStretchedBox`,
`RotateAndScale_FillsThePlacement`, on a 100 by 100 document at one pixel per unit); a returned surface is drawn
exactly like the same picture as a PNG data URI, pixel
for pixel (`IsPlacedLikeADataUri`, which proves the placement and the shared pipeline at once); `preserveAspectRatio`
meet, slice, and none fit a 2:1 picture into a square placement (the top edge is drawn only for slice and none);
`opacity` and a `clip-path` apply (the clipped half still shows the background and the other half is a blend);
`image-rendering='pixelated'` gives at most two gray levels and the default more; a `null` result and every `href` the
codec handles itself (a valid `data:` URI, a malformed one, an SVG one, a text one, one with leading whitespace, a
`#fragment`, an empty, a blank, and an absent `href`) never reach or silently pass through the resolver
(`NeverCallResolver` asserts zero calls); a resolver exception propagates as the same instance
(`PropagatesTheSameException` repeats this for an `ImageSourceException`, an `ImageSourceBudgetException`, an
`IOException`, an `OperationCanceledException`, and an `InvalidOperationException`; `Load` releases its output surface
on every such exit), and a `FormatException` becomes an `InvalidOperationException` that keeps it as the inner exception
(not an `InvalidDataException` about numeric data); the codec disposes a returned surface after drawing it (the surface
throws `ObjectDisposedException`); and an external `feImage` `href` does not call the resolver, documenting the scope
boundary. Two `image` elements with the same `href`, rendered twice, call the resolver four times (nothing is cached).

#### CanvasNetSvg-SvgCodec-ImageResolverBudget: Resolver Work Is Bounded

**Tests**: `SvgCodec_Load_ImageResolverBudget_ChargedBeforeCallAndFanOutDeclined`,
`SvgCodec_Load_ImageResolverReturnsOversizedSurface_ChargedAndDeclinedOverBudget`

Through the internal `LoadWithDiagnostics` seam, a thousand one-pixel `image` elements call a resolver
fewer than 500 times (50,000,000 units, at least 100,000 each): `BudgetRejections` is greater than zero,
`WorkCharged` covers every call and stays within the ceiling, and the remaining elements draw nothing.
Four one-pixel placements each answered with a 4000 by 4000 surface are charged for the extra 16 million
pixels: the first three are drawn, the fourth is declined (the background shows) and every returned
surface is disposed.

#### CanvasNetSvg-SvgCodec-ImageResourceSafety: Image Resource-Safety Bounds

**Tests**: `SvgCodec_Load_ImageOversizedDeclaredDimensionsExceedingBudget_FallsBackToUnrenderedWithoutThrowing`

Asserts the shared, cumulative `FilterWorkBudget` ceiling (the same budget class filter/
clip-path/mask/`pattern` application already charges, reused rather than duplicated for image
placement-region sizing) is genuinely exhausted, not merely approached, mirroring
`CanvasNetSvg-SvgCodec-PatternResourceSafety`'s own identical cumulative-budget-exhaustion
structure and deterministic, non-wall-clock-timing assertion style: four non-overlapping,
equally-sized `image` placements (arranged in a 2x2 grid, each stretching the same tiny
solid-color PNG across its own placement rect) each charge their own placement-region pixel-area
cost (plus a negligible base64-length term) against the shared budget; the first three
placements' cumulative charge stays within the ceiling, so each genuinely renders its decoded
raster, while the fourth placement's charge would exceed the ceiling, so it tolerantly falls back
to rendering nothing at all, verified via each placement's own exclusive assertion pixel
(deterministic pixel assertions only - no wall-clock timing of any kind, per the anti-flaky-test
finding from this codec's own filter-support formal review).

#### CanvasNetSvg-SvgCodec-ValidationNull: Null Stream/Path Rejected

**Tests**: `SvgCodec_Load_NullStream_ThrowsArgumentNullException`,
`SvgCodec_Load_NullPath_ThrowsArgumentNullException`,
`SvgCodec_GetInfo_NullStream_ThrowsArgumentNullException`,
`SvgCodec_GetInfo_NullPath_ThrowsArgumentNullException`

Calls each of `Load(Stream, ...)`, `Load(string, ...)`, `GetInfo(Stream)`, and `GetInfo(string)`
with a null stream/path argument and asserts `ArgumentNullException` is thrown in every case.

#### CanvasNetSvg-SvgCodec-ValidationEmptyPath: Empty/Whitespace Path Rejected

**Tests**: `SvgCodec_Load_EmptyPath_ThrowsArgumentException`,
`SvgCodec_Load_WhitespacePath_ThrowsArgumentException`,
`SvgCodec_GetInfo_EmptyPath_ThrowsArgumentException`

Calls `Load(string, ...)` with an empty path and, separately, a whitespace-only path, and
`GetInfo(string)` with an empty path, asserting `ArgumentException` is thrown in every case.

#### CanvasNetSvg-SvgCodec-ValidationOutputDimensions: Output Dimension Validation Delegates to Surface

**Test**: `SvgCodec_Load_NonPositiveWidth_PropagatesSurfaceArgumentOutOfRangeException`

Calls `Load` with a well-formed SVG document but a non-positive requested output width, and
asserts `Surface`'s own `ArgumentOutOfRangeException` propagates unwrapped (not the
`InvalidDataException` this codec uses for malformed *file* data), confirming the deliberate
design decision that caller-supplied raster dimensions are ordinary API parameters rather than
untrusted input.

#### CanvasNetSvg-SvgCodec-CssStyleElementParsing: Style Element Parsing, Type Gating, and Multi-Element Merge

**Tests**: `SvgCodec_Load_CssTypeSelector_AppliesToMatchingElementType`,
`SvgCodec_Load_CssMultipleStyleElements_MergeIntoOneCascadeInDocumentOrder`,
`SvgCodec_Load_CssStyleElementNonCssType_TreatedAsOpaqueAndSkipped`,
`SvgCodec_Load_CssStylingFixture_AppliesEverySelectorKindAndPrecedenceTier`

Loads a document with a single `style` element containing a type-selector rule and asserts the
rule's declared fill applies to a matching `rect` with no other source of color. Separately,
loads a document with two `style` elements each declaring an equal-specificity rule for the same
property against the same element, and asserts the second (later, document-order) element's
declaration wins - proving multiple `style` elements merge into a single cascade sharing one
document-order source-order counter. Separately, loads a document whose single `style` element
carries `type="text/plain"` and asserts its rule never applies at all (the element keeps its
default fill), proving the `type` attribute gates parsing rather than being ignored. The
fixture-integration test exercises `type`-absent style-element parsing end to end via a real file
on disk alongside every other selector kind.

#### CanvasNetSvg-SvgCodec-CssSelectorMatching: Type/Class/Id/Universal/Compound Selectors and Comma Lists

**Tests**: `SvgCodec_Load_CssTypeSelector_AppliesToMatchingElementType`,
`SvgCodec_Load_CssClassSelector_AppliesOnlyToMatchingClass`,
`SvgCodec_Load_CssIdSelector_AppliesOnlyToMatchingId`,
`SvgCodec_Load_CssUniversalSelector_AppliesToEveryElement`,
`SvgCodec_Load_CssCompoundSelector_RequiresEveryConditionToMatch`,
`SvgCodec_Load_CssCommaSeparatedSelectorList_AppliesToEverySelector`,
`SvgCodec_Load_CssMultiClassAttribute_MatchesEachClassToken`,
`SvgCodec_Load_CssStylingFixture_AppliesEverySelectorKindAndPrecedenceTier`

For each selector kind, loads a document with a stylesheet rule using that selector kind and
asserts it applies to a matching element and (where a natural negative case exists in the same
document) does not apply to a non-matching one: a type selector against every `rect`; a class
selector against only the classed rect, not an un-classed sibling; an id selector against only
the identified rect, not an un-identified sibling; a universal selector against every element
regardless of type; a compound selector (`rect.foo`) against only an element satisfying both its
type and class condition, not a same-classed element of a different type; a comma-separated
selector list applying its shared declaration to every listed selector; and a multi-class
`class` attribute value (`class="a b c"`) matched by any one of its space-separated tokens. The
fixture-integration test exercises every selector kind together, end to end, via a real file on
disk.

#### CanvasNetSvg-SvgCodec-CssCombinators: Descendant/Child Combinators and Sibling-Combinator Scope-Out

**Tests**: `SvgCodec_Load_CssDescendantCombinator_MatchesNestedElementOnly`,
`SvgCodec_Load_CssChildCombinator_MatchesDirectChildOnly`,
`SvgCodec_Load_CssDescendantCombinator_BacktracksToFartherMatchingAncestor`,
`SvgCodec_Load_CssChildCombinator_StillDoesNotBacktrackPastImmediateParent`,
`SvgCodec_Load_CssSiblingCombinator_DropsOnlyThatSelectorFromList`,
`SvgCodec_Load_CssStylingFixture_AppliesEverySelectorKindAndPrecedenceTier`

Loads a document with a descendant-combinator rule (`g rect`) and asserts it matches a `rect`
nested inside a `g` at any depth, but not a sibling `rect` that is not nested inside that `g` at
all. Loads a document with a child-combinator rule (`#id > .class`) and asserts it matches only
an element that is a *direct* child of the identified ancestor, not one nested one level further
(whose immediate parent is a different element), proving the child combinator is stricter than
the descendant combinator rather than a synonym for it. A further pair of tests proves the
descendant combinator's matching actually backtracks rather than committing to only the nearest
matching ancestor: `g > .a .target` is asserted to match an element whose *nearest* `.a` ancestor
is not itself a direct child of any `g` (so a non-backtracking match would incorrectly reject the
whole selector) but whose *farther* `.a` ancestor is a direct child of a `g` - the descendant
combinator must retry every matching ancestor for the remaining, further-left chain, not merely
the first one found; a companion test confirms the `Child` combinator, by contrast, still does
not and must not backtrack past a failed immediate-parent match (a farther ancestor satisfying
the compound selector is not a valid substitute for `>`'s own exact-parent requirement), so this
fix changes only `Descendant`-combinator semantics. Loads a document whose stylesheet
contains a comma-separated list with one sibling-combinator selector (`rect + circle`) alongside
one plain, supported selector (`rect`) in the same rule, and asserts the plain selector's
declaration still applies - proving only the unsupported sibling-combinator selector is dropped
from its list, not the whole rule.

#### CanvasNetSvg-SvgCodec-CssSpecificityCascade: Specificity Ordering and Document-Order Tiebreak

**Tests**: `SvgCodec_Load_CssSpecificity_HigherSpecificityWinsEvenIfEarlierInStylesheet`,
`SvgCodec_Load_CssCascadeTiebreak_EqualSpecificityLaterRuleWins`,
`SvgCodec_Load_CssMultipleStyleElements_MergeIntoOneCascadeInDocumentOrder`,
`SvgCodec_Load_CssStylingFixture_AppliesEverySelectorKindAndPrecedenceTier`

Loads a document whose stylesheet declares a higher-specificity id-selector rule *before* a
lower-specificity class-selector rule targeting the same element/property, and asserts the id
rule's declaration wins - proving specificity is compared before document order, not simply
"last rule wins" regardless of specificity. Separately, loads a document with two
equal-specificity type-selector rules for the same property, and asserts the later (in document
order) rule's declaration wins, confirming the document-order tie-break applies only once
specificity is already equal.

#### CanvasNetSvg-SvgCodec-CssThreeTierPrecedence: Presentation Attribute, Stylesheet, and Inline Style Tiers

**Tests**: `SvgCodec_Load_CssPrecedenceTier1_PresentationAttributeOnlyStillApplies`,
`SvgCodec_Load_CssPrecedenceTier2_StylesheetOverridesPresentationAttribute`,
`SvgCodec_Load_CssPrecedenceTier3_InlineStyleOverridesStylesheet`,
`SvgCodec_Load_CssStylingFixture_AppliesEverySelectorKindAndPrecedenceTier`,
`CanvasNetSvg_SystemIntegration_SvgLoadWithCssStyleElement_ReturnsExpectedPixel`

Verifies each precedence tier individually and in combination. With no stylesheet and no inline
`style` attribute at all, a plain presentation attribute applies exactly as it did before this
feature existed (tier 1 in isolation). With a matching stylesheet rule and a conflicting plain
presentation attribute on the same element, the stylesheet rule's declaration wins (tier 2 over
tier 1). With a matching stylesheet id-selector rule (the highest selector specificity) and a
conflicting inline `style="..."` declaration on the same element, the inline declaration wins
regardless of the stylesheet rule's own specificity (tier 3 over tier 2, unconditionally). The
system-integration test proves the same tier-2-over-tier-1 resolution end to end through the
public `SvgCodec.Load` API as part of the whole rendering pipeline, and the fixture-integration
test exercises all 3 tiers together via a real file on disk.

#### CanvasNetSvg-SvgCodec-CssResourceSafety: Malformed-Rule Tolerance and Bounded Resource Use

**Tests**: `SvgCodec_Load_CssMalformedRule_SkipsOnlyThatRuleAndStillLoads`,
`SvgCodec_Load_CssMalformedDeclaration_SkipsOnlyThatDeclaration`,
`SvgCodec_Load_CssSiblingCombinator_DropsOnlyThatSelectorFromList`

Loads a document whose stylesheet contains one syntactically malformed rule (an unterminated
declaration body missing its closing brace) immediately followed by a well-formed rule, and
asserts `Load` does not throw and the document still renders - proving the malformed rule is
skipped and parsing resynchronizes rather than aborting the whole stylesheet or document.
Separately, loads a document whose single rule body contains one malformed individual
declaration (missing its `:` separator) alongside one well-formed declaration, and asserts the
well-formed declaration's value still applies - proving a malformed declaration is skipped
without discarding the rest of that same rule's other declarations. The resource-bounding
constants themselves (`MaxCssRules`, `MaxCssSelectorsPerRule`,
`MaxCssCombinatorSegmentsPerSelector`, `MaxCssDeclarationsPerRule`, and the cumulative
`CssMatchWorkBudget` ceiling) are exercised only indirectly by every CSS test above staying well
within them - consistent with this codec's existing `GeometryWorkBudget`/`FilterWorkBudget`
precedent, where the budget ceilings themselves are sized generously enough that no realistic
test fixture is expected to approach them, and are documented via XML-doc rationale at their
declaration site rather than a dedicated ceiling-triggering regression test.

#### CanvasNetSvg-SvgCodec-PositionBindingSyntax: Namespace, Attributes, And Values

**Tests**: `SvgCodec_Binding_LineEndpoint_LandsOnThePosition`, `SvgCodec_Binding_OtherNamespaceOrUnprefixed_IsIgnored`,
`SvgCodec_Binding_UndeclaredPrefix_IsInvalidData`, `SvgCodec_Binding_EachElementAndAttribute_IsResolved`,
`SvgCodec_Binding_MalformedValue_IsReported`, `SvgCodec_Binding_MissingImage_IsReported` (`SvgPositionBindingTests.cs`)

A test resolver reports `node:a` at a quarter of the width and half the height of the picture it draws at the requested
size. A line bound with the prefix `cn` or `q` of the namespace lands at 20,30 (the pixel 10,10 of the 40 by 20 picture
plus its origin 10,20), with the element, id, attribute, image id, selector, target attributes, and element index 2 in
its report. An unprefixed `x2y2` and one in another namespace are not bindings, and the image is then resolved plainly;
an undeclared prefix is `InvalidDataException`. `x1y1`, `x2y2`, `center` on a circle and an ellipse, and `xy` on a text
with a `dx` all resolve. A value without `#`, without a selector, with an empty id, or with an invalid selector is
`svg-binding-malformed`; an id that names nothing or a `rect` is `svg-binding-image-missing`.

#### CanvasNetSvg-SvgCodec-PositionBindingResolution: Same Render, Exact Placement

**Tests**: `SvgCodec_Binding_Transforms_AreAppliedBothWays`,
`SvgCodec_Binding_PreserveAspectRatio_FitsTheActualSurface`, `SvgCodec_Binding_OutputSize_GivesTheSameUserCoordinates`,
`SvgCodec_Binding_BoundImage_IsLoadedOnceAndPainted`, `SvgCodec_Binding_WorkBudget_IsChargedOnce`,
`SvgCodec_Binding_ImageWithValidEffects_StillResolves`,
`SvgCodec_Binding_InsideGroupWithEffects_ResolvesInTheSpaceOfTheOutput`

A callout in a translated, rotated, and scaled group lands at the inverse of that group (computed by the test with
`Matrix3x2`) applied to 20,30; an image in a translated and halved group and an image rotated about 50,50 give 20,15 and
70,20. A 20 by 20 picture in a 40 by 20 box gives 25,30 for `xMidYMid meet`, 15,30 for `xMinYMin meet`, 20,20 for
`xMaxYMax slice`, and 20,30 for `none`. A binding before its image resolves to the same numbers at 100 and 300 pixels,
and the image is asked for at the size the painter asks for. A bound image with two bound elements is asked for once
with both selectors, its picture is painted, and a black line bound to it stops at the bound point; and the work charged
to the shared budget with a binding equals the work without it. A bound image with a filter or a mask whose region is
valid still resolves to 20,30 from one call, with the same work as without the binding. A bound image and a bound line
inside a group with a `clip-path`, an `opacity`, or both with a `transform` (whose content the painter draws on an
offscreen layer) resolve to the same 20,30 (the image and the line share the group's transform), since the numbers are
in the space of the output and not of the layer.

#### CanvasNetSvg-SvgCodec-PositionBindingBudgetOrder: Same Images With And Without A Binding

**Tests**: `SvgCodec_Binding_ExhaustedBudget_BoundImageThatPaintOrderDoesNotAdmit_ChangesNothing`,
`SvgCodec_Binding_ExhaustedBudget_BoundImageThatPaintOrderAdmits_ResolvesWithTheSameWork`,
`SvgCodec_Binding_ExhaustedBudget_ImageWhoseEffectsAreDeclined_IsUnavailable`,
`SvgCodec_Binding_ExhaustedBudget_BoundElementsOwnEffectsTakeTheImagesBudget_IsUnavailable`,
`SvgCodec_Binding_HiddenImage_IsNotLoadedAndIsUnavailable`, `SvgCodec_Binding_DryRun_ReportsNothingToTheHost`

The budget is exhausted with the deterministic work counters, never with time: an image of 300 by 300 units costs its
requested pixels, its effects region, and 100,000 units against the 50,000,000 of a render, and the tests add the number
of off-canvas filler images that leaves room for exactly one more (computed from the counters of a one-filler render).
With room for one image, `p.png` first and the bound `q.png` after it, the document with a binding to `q.png` draws
`p.png` and not `q.png`, asks the resolver for the same links at the same sizes in the same order, has the same four
counters (work, rejected charges, effect surfaces, effect pixels) and the same pixels as the document without the
binding, and its binding is `svg-binding-unavailable` (before the fix `q.png` was charged first and took the place of
`p.png`). A binding placed before the images and bound to `p.png`, which paint order admits, resolves to -175,150 with
the same requests, counters, and pixels as without it. A filtered `q.png` that the fillers leave room for its load but
not its effects is declined once, is never asked of the resolver, and its binding is unavailable (before the fix it
resolved). A filtered line whose end point is bound to `q.png` charges more at the bound coordinates than at the written
ones, so the final walk declines `q.png`, which the dry run drew: the resolver is asked for `q.png` once and the binding
is unavailable. A filtered line that is large where it is written and small where `p.png`'s `node:a` is, so cheaper once
bound, with fillers that exceed the budget by less than the saving: `q.png`, declined in the dry run, is still not asked
of the resolver, not charged, counted as one rejection, and not drawn, and the binding to `p.png` resolves. A hidden
image is not asked of the resolver and its binding is unavailable. A document with a binding, an unresolved text on a
path, and a binding handler reports the text once with count 1 and the binding once.

#### CanvasNetSvg-SvgCodec-PositionBindingFailures: Codes And Fallback

**Tests**: `SvgCodec_Binding_UnsupportedCases_AreReported`, `SvgCodec_Binding_TextCoordinateList_IsUnsupported`,
`SvgCodec_Binding_NoPositionsAvailable_IsUnsupported`, `SvgCodec_Binding_MatchFailures_AreReported`,
`SvgCodec_Binding_ImageNotPainted_IsUnavailableAndNotLoaded`,
`SvgImageSource_Render_UnresolvedBinding_IsAWarningOfTheResult`

`center` on a line, an unknown name, an image or a callout inside `defs`, an image or a group drawn by a `use`, and a
`data:` image are `svg-binding-unsupported`, as are a text with a list of x (the text still draws, each character at its
position), a plain resolver, and a source without positions. A selector that matches nothing, two positions, a match
without a pixel, and a callout in `scale(0)` are `svg-binding-unmatched`, `svg-binding-ambiguous`,
`svg-binding-unavailable`, and `svg-binding-singular`; a truncated list is ambiguous, and a picture that is not drawn or
has no width is unavailable; a failed binding has no coordinates. A bound image under `scale(0)` or a matrix with a zero
scale, or with a filter or mask region of zero or more than the maximum size, is unavailable, the resolver is never
called, and the work charged equals that of the document without the binding. `SvgImageSource` returns an unresolved
binding of the file as an `svg` warning with its code and still draws the file.

### Additional Regression Test Scenarios (Unlinked)

The tests below are defensive/regression tests added for a bug fix, not new observable features;
per `requirements-principles.md`, tests may exist without a linked requirement, so these entries
deliberately do not use the `CanvasNetSvg-SvgCodec-{Id}:` heading pattern above.

#### CSS Cascade Now Covers Element-Level and Gradient-Stop Properties

**Tests**: `SvgCodec_Load_CssStylesheetRuleSetsFilter_AppliesToElementWithNoFilterAttribute`,
`SvgCodec_Load_CssStylesheetRuleSetsClipPath_AppliesToElementWithNoClipPathAttribute`,
`SvgCodec_Load_CssStylesheetRuleSetsMask_AppliesToElementWithNoMaskAttribute`,
`SvgCodec_Load_CssStylesheetRuleSetsClipRule_AppliesToChildWithNoClipRuleAttribute`,
`SvgCodec_Load_CssStylesheetRuleSetsStopColorAndOpacity_AppliesToStopWithNoAttributes`

Before this fix, six properties - `filter`, `clip-path`, and `mask` (each resolved at the point a
shape/`text`/`g`/`symbol`/`use` element's own filter/clip/mask reference is resolved), a `clipPath` child's own
`clip-rule`, and a gradient `stop`'s own `stop-color`/`stop-opacity` - bypassed the three-tier cascade entirely, so a
stylesheet rule targeting any of these six had no observable effect. Each of the five tests above loads a document
whose `<style>` rule targets a class carrying no corresponding plain XML attribute for the
property under test, and asserts the stylesheet-only value is nonetheless applied to the rendered
output (a `filter="url(#blurFilter)"`-equivalent Gaussian blur softens hard edges, a
`clip-path`-equivalent hard-clips content to a shape, a `mask`-equivalent attenuates alpha by a
luminance mask, a `clip-rule="evenodd"`-equivalent produces a figure-eight's true center hole, and
a `stop-color`/`stop-opacity` pair renders the gradient's resolved color exactly) - each would
render as if the stylesheet rule were entirely absent without this fix. The reader now resolves all six properties
through the same precedence as every other property when it binds the element (`SvgCssCascade`), and the match work of
an element is charged once, however many of these properties are read.

#### Bounded GetInfo Header-Only Parsing

**Tests**: `SvgCodec_GetInfo_MalformedXmlAfterRootElement_DoesNotThrowAndReturnsViewBoxDimensions`,
`SvgCodec_GetInfo_FontRelativeRootSizeWithMalformedBody_UsesStartTagOnly`

Asserts `GetInfo`'s bounded, root-start-tag-only `XmlReader` parse still resolves and returns
`viewBox` dimensions for a document that is malformed only beyond the root element's own
attributes - the same markup the `MalformedXmlRejected` scenario above proves `Load`'s
full-document parse still correctly rejects. A root sized in `em` without a `viewBox` makes `GetInfo`
read the body for its stylesheet; when that body is not well-formed, `GetInfo` still returns the
start-tag-only size (`10em` x `5em` at the initial 16 is 160x80) instead of failing.

#### Non-Finite Numeric Attribute/Token Rejection or Tolerant Fallback

**Tests**: `SvgCodec_Load_WidthAttributeNaN_ThrowsInvalidDataException`,
`SvgCodec_Load_StrokeWidthInfinity_IsIgnoredAsIfAbsent`,
`SvgCodec_Load_PathDataNumberOverflowToInfinity_ThrowsInvalidDataException`,
`SvgCodec_Load_PointsListNumberOverflowToInfinity_ThrowsInvalidDataException`,
`SvgCodec_Load_NegativeScientificAndPercentageValues_RendersWithoutThrowing`,
`SvgCodec_Load_GradientStopOffsetNaN_DoesNotThrowAndRenders`,
`SvgCodec_Load_GradientX1Infinity_FallsBackToDefaultAndRenders`,
`SvgCodec_Load_RgbaAlphaInfinity_IsAnInvalidColorThatInheritsTheParentPaint`,
`SvgCodec_GetInfo_WidthHeightInfinity_FallsBackToDefaultSize`,
`SvgCodec_GetInfo_WidthHeightScientificNotation_ResolvesToBareValue`,
`SvgCodec_Load_GradientStopOffsetPercentage_RendersGradientCorrectly`

A non-finite (`NaN`/`Infinity`) numeric value reaching this codec's parsing is handled by one of
two distinct, deliberate failure modes depending on which private parsing method the attribute or
token flows through - not a single uniform "rejected everywhere" rule:

- **Throwing (`ParseCoordinate`/`TryReadNumber`)**: a shape attribute parsed by `ParseCoordinate`
  (the literal text `"NaN"`/`"Infinity"` reaches `float.Parse` unfiltered there), and a `path` `d`
  coordinate/`points` list entry parsed by `TryReadNumber` (which requires a legitimately-scanned,
  exponent-overflowing token such as `"1e400"`, since its character-class scan never matches
  literal `"NaN"`/`"Infinity"` text in the first place), both throw `InvalidDataException` when
  the parsed value is non-finite.
- **Tolerant null/fallback (`ParsePercentOrNumber`/`ParseLength`)**: a gradient `stop`'s `offset`,
  a gradient's `x1`/`y1`/`x2`/`y2`/`cx`/`cy`/`r`/`fx`/`fy`/`fr` coordinate, an `rgb()`/`rgba()`
  channel or alpha, and the root `<svg>` element's `width`/`height` fallback tier are each parsed
  by `ParsePercentOrNumber` or `ParseLength` - methods whose pre-existing, already-documented
  contract treats an unparseable value as "absent"/"unrecognized" rather than an error. A
  non-finite result is now rejected the same tolerant way (falling back to each attribute's
  documented default, or causing the enclosing color/gradient to be treated as unrecognized),
  rather than introducing a new throw site inconsistent with that pre-existing contract.

All eleven tests above, together, confirm both failure modes reject the exact malformed input
each is responsible for, while confirming legitimate finite values sharing similar syntax (a
negative number, scientific notation, a percentage) still parse and render correctly in both
code paths. (The two modes are named after the private parsers of the earlier XML-tree renderer; the reader
implements the same two modes for geometry attributes and, for a CSS property such as `stroke-width`, treats
a non-finite value as an invalid declaration that is dropped, `SvgCodec_Load_StrokeWidthInfinity_IsIgnoredAsIfAbsent`.)

A closely related but distinct case is a gradient radius (`r`/`fr`) that parses to a finite but
**negative** value: `GetGradientCoordinateOrDefault`'s existing tolerant fallback above already
guarantees finiteness, but a radius is the only gradient-geometry attribute with an additional
sign constraint (`Drawing.RadialGradient`'s constructor requires `startRadius`/`endRadius` to be
"finite and greater than or equal to zero").
`SvgCodec_Load_RadialGradientRNegative_FallsBackToDefaultRadiusWithoutThrowing`
and `SvgCodec_Load_RadialGradientFrNegative_FallsBackToDefaultFocalRadiusWithoutThrowing` prove a
negative `r`/`fr` falls back to the same default used for an absent attribute rather than
reaching that constructor and throwing an uncaught `ArgumentOutOfRangeException`, matching the
tolerant-fallback convention documented above for every other gradient coordinate;
`SvgCodec_Load_RadialGradientRFrValid_RendersNormally` confirms a valid, non-negative `r`/`fr`
still renders correctly.

A further, independent case is a composed transform overflowing to a non-finite value across
nested `transform="scale(...)"` groups, each individually finite but whose cross-element product
is not. `RenderElement` guards its own composed transform against this before rendering the
element at all, but that guard is deliberate defense-in-depth, not a closed crash repro: every
currently-known way a non-finite composed transform could otherwise reach a throwing
`Drawing`-namespace constructor is already independently guarded closer to that constructor -
a non-finite effective stroke width is caught by `RenderStroke`'s own check
(`SvgCodec_Load_NestedTransformScaleOverflowsStrokeWidthToInfinity_SkipsStrokeWithoutThrowing`
proves this), and a non-finite gradient transform is caught by `BuildGradient`'s own check (see
below) - and the rasterizer/stroker otherwise tolerate non-finite path coordinates without
throwing, including for a plain solid fill with no stroke or gradient at all. An earlier version
of this test suite included a solid-fill-only repro claiming to exercise `RenderElement`'s guard
independently of `BuildGradient`'s; that test was removed because it passed identically whether or
not `RenderElement`'s guard existed (a solid-fill shape never reaches any throwing constructor
regardless), so it could not actually detect regressions in that specific guard.
`SvgCodec_Load_NestedTransformScaleOverflowsGradientTransformToNonFinite_SkipsElementWithoutThrowing`
is the concrete crash-closing regression test: the same nested-`<g>` overflow around a
`fill="url(#id)"` shape referencing a `linearGradient` used to reach `Drawing.Gradient`'s
constructor and throw an uncaught `ArgumentOutOfRangeException`, and now loads successfully with
the affected element's rendering tolerantly skipped.
`SvgCodec_Load_GradientTransformComposedWithHugeBoundingBoxOverflowsToNonFinite_TreatsAsNoPaintWithoutThrowing`
proves `BuildGradient`'s own, independent composed-transform guard: an extreme-but-individually-finite
shape bounding box combined with the gradient's own `gradientTransform` overflows only inside
`BuildGradient`, with the shape's own `RenderElement`-composed transform staying finite throughout,
so this case is not covered by the gradient-transform test above.

A further, independent overflow site is `RenderStroke`'s own scaling of an already-finite,
already-parsed `stroke-dasharray`/`stroke-dashoffset` by the composed transform's scale factor
(the same scale `stroke-width` is already scaled by): the raw parsed dash values can be
individually finite yet overflow once scaled by an extreme-but-finite transform.
`SvgCodec_Load_ScaledDashArrayOverflowsToInfinity_FallsBackToSolidStrokeWithoutThrowing` proves a
`stroke-dasharray` combined with a `transform="scale(...)"` large enough to overflow the scaled
dash entry to non-finite falls back to "no dashing" (a solid stroke) rather than reaching
`Drawing.StrokeStyle`'s constructor and throwing an uncaught exception - the stroke itself still
renders, just without its dash pattern, matching `ParseDashArray`'s own existing tolerant
"malformed dash array -> no dashing" convention.

#### Arc-Conversion Overflow Tolerant Skip

**Tests**: `SvgCodec_Load_PathArcCommandRadiusOverflowsToNonFinite_SkipsPathWithoutThrowing`,
`SvgCodec_Load_RectRoundedCornerArcConversionOverflowsToNonFinite_SkipsShapeWithoutThrowing`

Regression tests for the unguarded `SvgArcConverter` output finding: an extreme-but-individually-finite
arc radius drives `Geometry.SvgArcConverter.ToBeziers`'s internal ellipse-center arithmetic
(which squares the radii) to overflow one of its emitted control points or endpoints to a
non-finite value, even though every raw literal token is itself finite. Both tests were originally
written to exercise this directly - one via an explicit `A` path-data command, proving
`PathDataParser.AppendArc`'s new `RequireFinite`-validated segment output causes the affected
`path` element to be tolerantly skipped; the other via `rect`'s rounded-corner construction
(`AppendArcTo`, also used by `circle`/`ellipse`), proving `BuildRectPath`'s new narrowly-scoped
`catch (OverflowException)` causes the affected `rect` element to be tolerantly skipped instead of
propagating a raw non-finite value into the rasterizer.

**Superseded by the coordinate-magnitude bound (see "Coordinate Magnitude Bound" below)**: both
tests' original radius/width/height literals (`1e18`/`2e18`) now exceed the codec's fixed
`MaxCoordinateMagnitude` bound (1,000,000) and are rejected by `TryReadNumber`/`ParseCoordinate`
before path-data/shape-attribute parsing even begins - squaring any radius within the new bound
(at most `1e12`) can no longer overflow `SvgArcConverter`'s own arithmetic (whose intermediate
products stay near `1e24`, far short of float's ~3.4e38 range). Both tests are retained under
their original names, repurposed to prove this new, earlier rejection point (`InvalidDataException`)
instead. The `RequireFinite`/`catch (OverflowException)` tolerant-skip mechanisms added by
Finding 4 remain in the source as defense-in-depth, now unreachable through any input `Load` can
be given, matching this class's other now-unreachable-but-retained guards (see the
"Budget/Counter Check-Before-Add Ordering" reachability note below).

#### Budget/Counter Check-Before-Add Ordering

**Tests**: `SvgCodec_Load_TextExceedingGeometryWorkBudget_ThrowsInvalidDataException`,
`SvgCodec_Load_UseFanOutExceedingTotalElementBudget_ThrowsInvalidDataException`,
`SvgCodec_Load_UnrenderedDefsElementCountExceedingDocumentElementBudget_ThrowsInvalidDataException`

Regression tests (already-existing, boundary-condition tests, not new ones) for the add-then-check
budget/counter ordering finding: `GeometryWorkBudget.Charge`, `BuildIdIndex`'s `totalElements`
counter, and `RenderElement`'s `totalElements` counter all previously added the new amount to the
running total *before* checking it against the fixed budget, an ordering that is not correct
defense-in-depth against a single call charging an amount large enough to make the addition itself
wrap `int` (a check that would then incorrectly pass). Every counter site was changed to
check-before-add (rejecting when the new amount would exceed the remaining budget, before ever
adding it), with no observable behavior change at the real, already-tested boundary — the tests
above (which already existed prior to this fix) continue to pass unchanged, confirming the
reordering is behavior-preserving for every realistically reachable input.

**Reachability note**: given today's fixed constants (`MaxDocumentCharacters = 5,000,000`,
`MaxTotalGeometryWork = 200,000`, `MaxTotalRenderedElements = 100,000`), no call site can charge
an `amount` anywhere near large enough to make `_total += amount`/`totalElements++` wrap `int`
(~2.147 billion) in one step - the very next charge past each budget already throws well before
`_total`/`totalElements` could climb anywhere near that range. This fix is therefore verified as
defense-in-depth against a future change to these constants, not as a closed repro of a presently
reachable overflow; no synthetic overflow-triggering test is included, since one is not
achievable through a realistic `Load()` call today, and fabricating one (for example, by calling
`Charge` directly with a contrived huge value) would not exercise any code path a real caller can
reach.

#### Coordinate Magnitude Bound

**Tests**: `SvgCodec_Load_PathDataCoordinateExceedingMaxMagnitude_ThrowsInvalidDataException`,
`SvgCodec_Load_PointsListCoordinateExceedingMaxMagnitude_ThrowsInvalidDataException`,
`SvgCodec_Load_CoordinateWithinMaxMagnitude_RendersSuccessfully`,
`SvgCodec_Load_ScaledDashArrayOverflowsToInfinity_FallsBackToSolidStrokeWithoutThrowing`,
`SvgCodec_GetInfo_ViewBoxWidthExceedsInt32Range_ClampsToInt32MaxValueWithoutThrowing`,
`SvgCodec_Load_PathRelativeAccumulationOverflowsToInfinity_TerminatesPromptlyWithoutHanging`,
`SvgCodec_Load_HugeFinitePathWithFineDashPattern_TerminatesPromptlyWithoutHanging`,
`SvgCodec_Load_PathSmoothCubicReflectionOverflowsToInfinity_SkipsPathWithoutThrowing`,
`SvgCodec_Load_PathArcCommandRadiusOverflowsToNonFinite_SkipsPathWithoutThrowing`,
`SvgCodec_Load_RectRoundedCornerArcConversionOverflowsToNonFinite_SkipsShapeWithoutThrowing`

Regression tests for the "budget counts parsed units, not real downstream cost" mismatch finding:
a document with only a handful of `path`/`points` commands using extreme-but-individually-finite
coordinate magnitudes (for example `3e38`) could previously drive `Geometry.BezierFlattening`'s
per-curve flattening cost far out of proportion to the command-count budget
(`GeometryWorkBudget`) that is supposed to bound total work, and could also feed
`Geometry.SvgArcConverter`'s arc-conversion arithmetic with near-`float.MaxValue` inputs.
`TryReadNumber` (the shared numeric-parsing choke point behind path `d` data, `points` lists,
`viewBox`, and transform-function arguments) and `ParseCoordinate` (the shared choke point behind
every single-value geometry/length/opacity attribute) now both additionally reject a
syntactically valid, finite value whose magnitude exceeds a new, generously-bounded
`MaxCoordinateMagnitude` constant, with the same `InvalidDataException`/"malformed token"
convention already used for a non-finite value at each site.
`SvgCodec_Load_PathDataCoordinateExceedingMaxMagnitude_ThrowsInvalidDataException` and
`SvgCodec_Load_PointsListCoordinateExceedingMaxMagnitude_ThrowsInvalidDataException` prove a
coordinate just over the new bound is rejected from each of `TryReadNumber`'s two call sites, and
`SvgCodec_Load_CoordinateWithinMaxMagnitude_RendersSuccessfully` proves an ordinary, real-world-sized
coordinate well under the bound is unaffected and still renders correctly.

**Ripple effect on prior rounds' overflow-tolerant-skip tests**: this new, low-magnitude parse-time
bound necessarily intercepts several inputs that six earlier regression tests (from this round and
prior rounds) relied on to reach their own, deeper tolerant-skip/hang-avoidance mechanisms - since
each of those tests' inputs used a coordinate/radius/dasharray-entry/viewBox-dimension literal
(`1e18`-`3e38`) now rejected by `MaxCoordinateMagnitude` before parsing ever reaches the mechanism
under test. In every one of these six cases, the underlying downstream mechanism (`RequireFinite`/
`OverflowException` tolerant-skip in `PathDataParser`, `RenderStroke`'s scaled-dasharray fallback,
`DashSplitter`'s pre-flight iteration-budget short-circuit, and `GetInfo`'s clamp-before-cast
logic) is now **provably unreachable** through any input `Load`/`GetInfo` can be given (verified by
direct calculation - see each test's own updated remarks for the specific bound), since any input
extreme enough to trigger the downstream mechanism is, by construction, also extreme enough to
already exceed `MaxCoordinateMagnitude`. Each of the six tests below is retained under its
original name (preserving its git history/traceability) and repurposed to instead prove this new,
earlier, and simpler rejection point; the downstream mechanisms themselves remain in the source as
defense-in-depth, following the same "retain as defense-in-depth even where unreachable given
today's constants" precedent already established for the check-before-add budget/counter fix
above:

- `SvgCodec_Load_ScaledDashArrayOverflowsToInfinity_FallsBackToSolidStrokeWithoutThrowing` - a
  dasharray entry over the bound is now rejected before `RenderStroke`'s own scaling runs (proven
  by direct calculation that the scaled-entry overflow this test originally repro'd cannot occur
  for any entry/transform-scale combination that stays within the bound, since
  `EstimateUniformScale`'s own determinant computation would itself overflow first for any scale
  large enough to still overflow a bound-compliant entry).
- `SvgCodec_GetInfo_ViewBoxWidthExceedsInt32Range_ClampsToInt32MaxValueWithoutThrowing` - a
  `viewBox` width/height large enough to overflow `Int32` also necessarily exceeds the bound - the
  `width`/`height`-fallback-tier sibling test remains the sole regression coverage for the
  clamp-before-cast logic itself (see "GetInfo Three-Tier Fallback Policy" above).
- `SvgCodec_Load_PathRelativeAccumulationOverflowsToInfinity_TerminatesPromptlyWithoutHanging`,
  `SvgCodec_Load_HugeFinitePathWithFineDashPattern_TerminatesPromptlyWithoutHanging`, and
  `SvgCodec_Load_PathSmoothCubicReflectionOverflowsToInfinity_SkipsPathWithoutThrowing` - each
  relied on a single coordinate/control-point literal at or beyond `1e18`, now rejected before the
  path-data command it appears in is even parsed (see "Malformed Path 'd' Data Rejected" above for
  each test's updated description).
- `SvgCodec_Load_PathArcCommandRadiusOverflowsToNonFinite_SkipsPathWithoutThrowing` and
  `SvgCodec_Load_RectRoundedCornerArcConversionOverflowsToNonFinite_SkipsShapeWithoutThrowing` -
  see "Arc-Conversion Overflow Tolerant Skip" above.

#### Post-Transform Coordinate/Stroke-Width Magnitude Bound

**Tests**: `SvgCodec_Load_TransformScaleAmplifiesCoordinatePastMagnitudeBound_SkipsShapeWithoutThrowing`,
`SvgCodec_Load_StrokeWidthScaledPastMagnitudeBound_SkipsStrokeWithoutThrowing`

Regression tests for a cloud-PR-review finding that the "Coordinate Magnitude Bound" section above
enforces `MaxCoordinateMagnitude` only at parse time, on a source-literal value - strictly
*before* any `transform` attribute has been applied. A `transform="scale(...)"` function's own
argument only needs to stay at or under `MaxCoordinateMagnitude` to pass its own parse-time check
(the comparison is strict `>`, so a literal of exactly `1,000,000` is not rejected), so an in-bound
local coordinate composed with an in-bound-but-large transform (for example `scale(1000000)`) can
still produce a final pixel-space magnitude the flattening/stroking pipeline was never meant to
see, even though neither individual literal involved is itself out of bounds.
`SvgCodec_Load_TransformScaleAmplifiesCoordinatePastMagnitudeBound_SkipsShapeWithoutThrowing`
proves the fix: a small, entirely in-bound closed-square path (built from `LineTo` commands and a
degenerate `CubicBezierTo` command, exercising the new check's `Control1`/`Control2` handling as
well as its `EndPoint` handling) combined with a `scale(1000000)` transform produces a final
magnitude of `10,000,000`, far past the bound; `RenderShape` now re-checks every point of the
transformed path immediately after `Path.Transform` and, on failure, tolerantly skips the whole
shape - proven by the sampled pixel (which the scaled square's huge bounding box would otherwise
cover if the shape were not skipped) staying unfilled, with `Load` not throwing.

A second, independent gap exists for stroke width: `RenderStroke` scales the already-validated,
locally-finite `stroke-width` by the same transform's estimated uniform scale, and its pre-existing
guard (`!float.IsFinite(strokeWidth) || strokeWidth <= 0f`) only catches an overflow-to-`Infinity`
composed scale (see `SvgCodec_Load_NestedTransformScaleOverflowsStrokeWidthToInfinity_SkipsStrokeWithoutThrowing`
in "Non-Finite Numeric Attribute/Token Rejection or Tolerant Fallback" above) - it says nothing
about a finite-but-extreme effective width.
`SvgCodec_Load_StrokeWidthScaledPastMagnitudeBound_SkipsStrokeWithoutThrowing` proves this second
fix: a tiny, near-origin rect (so its own transformed vertex coordinates, up to `90`, stay
comfortably under `MaxCoordinateMagnitude`, meaning the shape's coordinate-magnitude check above
passes and the fill still renders) combined with a small, compliant `stroke-width` of `2` and a
`scale(900000)` transform yields an effective width of `1,800,000` - finite, and therefore
invisible to the pre-existing guard, but still far past the bound. `RenderStroke`'s guard is
extended to also reject when the post-transform-scaled stroke width exceeds
`MaxCoordinateMagnitude`; the test proves the fill still renders (its own geometry stays in
bounds) while the stroke is skipped, by sampling the canvas's far corner - a location an
oversized, `1,800,000`-unit-wide stroke outline (if not skipped) would engulf, but which stays
unfilled once the stroke is tolerantly skipped instead.

Both fixes reuse the tolerant-skip convention already established by
`BuildRectPath`/`BuildEllipsePath`'s arc-conversion-overflow handling (skip the affected
shape/stroke, not the whole document) rather than the parse-time check's hard
`InvalidDataException` rejection, since a huge final magnitude here arises from perfectly valid,
independently-in-bound inputs composing to a multiplied extreme rather than from a single
malformed literal.

#### Post-Stroke Miter-Join Magnitude Bound

**Tests**: `SvgCodec_Load_ExtremeMiterLimitWithSpikeVertexSynthesizesOversizedMiterPoint_SkipsStrokeWithoutThrowing`,
`SvgCodec_Load_NormalMiterJoinWithDefaultMiterLimit_RendersNormally`

A regression test for a local-code-review finding that a third, independent gap survives the
"Post-Transform Coordinate/Stroke-Width Magnitude Bound" fix above: even when `pixelPath`'s
coordinates and the effective `strokeWidth` are both individually in-bound, `stroke-miterlimit`
(see `ParseValidMiterLimit`) is validated only against `Drawing.StrokeStyle`'s documented
lower-bound contract ("finite and at least `1`"), never against any upper bound.
`Drawing.StrokeOutliner`'s miter-join synthesis (`TryCreateMiter`) only rejects a candidate miter
point whose ratio to half the stroke width exceeds `StrokeStyle.MiterLimit` - a check about the
point's ratio to the stroke width, not about the point's own absolute magnitude. An
in-bound-but-large `strokeWidth`, composed with an in-bound-but-extreme `stroke-miterlimit` and a
near-straight/near-reversed "spike" vertex (an interior angle only a fraction of a degree from a
full reversal), can therefore still synthesize a miter point many orders of magnitude beyond
`MaxCoordinateMagnitude`, even though every individual literal involved - each `pixelPath`
coordinate, `strokeWidth`, and the miterlimit - independently passed its own check. Unlike the two
findings above, this one does not currently cause a hang, crash, or exception on its own (the
rasterizer's clip-bounds intersection with the canvas absorbs the resulting oversized fill
harmlessly), so it is a defense-in-depth/contract-completeness fix rather than an urgent one.

`SvgCodec_Load_ExtremeMiterLimitWithSpikeVertexSynthesizesOversizedMiterPoint_SkipsStrokeWithoutThrowing`
proves the fix: a three-point path (`(10,50)`, `(50,50)`, `(10.0000002,50.0034907)`) forms a
needle-thin spike whose interior angle is only ~`0.005` degrees from a full reversal, combined
with an in-bound `stroke-width` of `900000` and an in-bound `stroke-miterlimit` of `1e12`. The
resulting miter ratio (~`22,900`) stays comfortably under the extreme miterlimit, so
`TryCreateMiter`'s own ratio check does not reject it, but the synthesized point's distance from
the vertex (~`1.03e10`) is many orders of magnitude past `MaxCoordinateMagnitude`. Because the
900,000-unit stroke width alone already dwarfs the 100x100 canvas, an un-skipped stroke would
engulf the entire canvas in solid color; the test proves the whole stroke - not just the spike
vertex - was tolerantly skipped by sampling several canvas locations (including the canvas center
and far corner) and finding none of them filled. `RenderStroke` now re-checks the actual outline
`PathStroker.Stroke` synthesizes - not a guessed upper bound on `stroke-miterlimit` itself -
against `MaxCoordinateMagnitude` immediately after stroking, reusing the same
`IsWithinCoordinateMagnitudeBudget` helper `RenderShape` already uses for its own post-transform
check above (since `PathStroker.Stroke` only ever emits `LineTo` commands into its returned
outline, that helper directly applies without modification), and tolerantly skips the whole
stroke on failure, the same way an oversized post-transform stroke width already is above.

`SvgCodec_Load_NormalMiterJoinWithDefaultMiterLimit_RendersNormally` proves the new check has no
effect on an ordinary, legitimate miter join: a simple 90-degree corner with a small `stroke-width`
of `6` and the SVG spec's own default `stroke-miterlimit` of `4` (a miter ratio of `~1.41`, and a
synthesized miter point well within `MaxCoordinateMagnitude`) continues to render exactly as
before, both at the corner's miter tip and along each straight segment.

#### Gradient Stop Caching

**Test**: `SvgCodec_Load_GradientReferencedByManyShapes_CachesStopsAndRendersIdenticallyToUncached`

Regression test for the repeated-work amplification finding: a gradient referenced by many shapes (or by a `use`
fan-out that multiplies the references) must not cost a re-parse of its `stop` children for every reference. The reader
binds the stops of a gradient once into the immutable typed model, which every reference shares, so the work does not
grow with the number of references. The test loads a gradient referenced by 50 shapes and proves every row of the
raster shows the same left-to-right brightness ramp from the shared gradient.

#### CanvasNetSvg-SvgCodec-ArrowheadShapeHint: Hand-Drawn Arrowhead Hint

**Tests** (`SvgArrowTests.cs`):

- `SvgArrow_HintHandler_TriangleAtCurveEnd_ReportsArrowheadShape`
- `SvgArrow_HintHandler_NotchedHeadAtLineEnd_ReportsArrowheadShape`
- `SvgArrow_HintHandler_SeveralStyledHeads_ReportsOneHintWithTheCount`
- `SvgArrow_HintHandler_MarkerArrows_ReportNothing`
- `SvgArrow_HintHandler_TrianglesAwayFromConnectorEnds_ReportNothing`
- `SvgArrow_HintHandler_ChartSymbolsCenteredOnLineEnds_ReportNothing`
- `SvgArrow_HintHandler_TemplatesAndPatternContent_ReportNothing`
- `SvgArrow_HintHandler_DoesNotChangeThePixels`

Asserts that a filled triangle on the end of a cubic curve and a notched four-point head on the end of a line are each
reported once with the code `svg-arrowhead-shape`, naming the shape; that two heads styled by a CSS class inside a
transformed group are one hint with a count of 2 and the first head's device-pixel position; that marker arrows,
triangles away from a connector end, a square legend swatch on a sample line, a triangle too large for the stroke, and
arrows inside `defs` drawn through `use`, a `symbol`, or a `pattern` report nothing; that triangle symbols centered on
the ends of a chart's data line (centroid on the end) report nothing; and that rendering with a hint
handler produces the same pixels as rendering without one.

### Acceptance Criteria

A unit test run passes when every test method listed above, across `SvgCodecTests.cs`, `SvgFixtureTests.cs`,
`SvgArrowTests.cs`, `SvgTextLayoutTests.cs`, and `SvgUnsupportedFeatureTests.cs`, passes without error or unexpected
exception; any unexpected exception type or wrong pixel/return value constitutes a failure.
