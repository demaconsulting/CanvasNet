### SceneSvgBuilder Unit Verification Design

This document describes the unit-level verification strategy for the `SceneSvgBuilder` unit in the
`DemaConsulting.CanvasNet.VegaLite.Scenegraph` namespace, with the internal entry points `VegaLiteDocument.RenderSvg`.

#### Verification Approach

The unit is verified in three ways. Small scenes are built by hand and exported, and the nodes of the typed document are
inspected for their kinds, order, geometry, paints, fonts, positions, clips, gradients, pictures, and sizes
(`Scenegraph/SceneSvgBuilderTests.cs`); the written SVG is parsed as XML and read back with the SVG reader of the Svg
package. Charts are exported through the internal `VegaLiteDocument.RenderSvg` (the test assembly has
`InternalsVisibleTo` access to the VegaLite project, and the VegaLite project to the typed model of the Svg project) and
compared with the render of the same options (`VegaLiteSvgExportTests.cs`). The parity of the pixels is checked by a
harness that renders each chart of the corpus the raster way and again from its SVG through `SvgCodec`, and compares the
pictures after compositing over white (`VegaLiteSvgParityTests.cs`). The limit and cancellation scenarios use a small
painted-pixel limit, a pre-canceled token, and a token canceled when the paint stage starts (the stage hook of the
document, a known point inside the work; no clock); the pictures of the charts come from a resolver that returns a solid
picture of the size asked for.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline, in Debug and Release
- **Mocking**: An image resolver that returns solid pictures and records its requests
- **Isolation**: In-memory scenes, documents, and surfaces; the corpus files are read from the test output folder; no
  threads or shared state

#### Acceptance Criteria

A unit-level test run passes when every scenario below passes. A node, a size, a text, or a pixel that differs from the
expected one by more than the stated tolerance constitutes a failure.

#### Parity Tolerance

The parity test compares the two pictures channel by channel after compositing over white. A pixel differs when a
channel differs by more than `ChannelTolerance` (2 levels of 255), and a picture passes when at most
`MaxDifferingFraction` (0.1%) of its pixels differ: the tolerance of the other SVG exports. The corpus is the 24
fixtures, the 18 charts of the documentation gallery, and the 14 charts that the harness adds for what they do not reach
(half-circle slices, a rounded and padded donut, a translucent stroked trail, corner radii of every kind, dashes, caps,
joins, and miter limits, every symbol shape rotated, a custom symbol path, rotated, spaced, and truncated text, serif
and monospace fonts, clips, translucent areas, rules, and ticks): 56 charts, each compared at the natural scale, at
scale 1.5 over a background, and fitted into a 320 by 240 box; the harness asserts the number of charts of every folder,
so an absent or emptied folder cannot pass. A scene built by hand (a gradient on a rectangle, an arc, and a symbol,
nested and fractional clips, a group with an opacity, paths of points and a closed one, text of several lines and every
alignment with a rotation, a limit, a stroke, and several families, and pictures that are smoothed and not) is compared
at scales 1 and 2.5 and fitted into a box, and a test asserts that the charts alone reach every kind of scene item and
paint that the theories are written for (and the hand-built scene the rest), so the corpus cannot pass without drawing
them.

The raster painter flattens curves at 0.02 pixel and the SVG renderer at 0.25 pixel (the default of the core filler), so
the two renderers fill the edge pixels of glyphs, rounded corners, and symbols differently by up to a few tens of levels
however exact the SVG is. The parity theories therefore draw the raster reference with the flattening tolerance of the
SVG renderer (an internal property of the painter that the production painter does not use). Both pictures are built
from one scene (`BuildScene`), so the comparison is of the two outputs and not of two layouts; a test asserts that the
SVG of the document is the SVG of that scene (`CanvasNetVegaLite_SvgExport_IsTheBuildOfTheLayoutScene`).

The SVG is drawn with the bundled fonts only (`SvgLoadOptions.UseSystemFonts` is off). The text of the SVG names
Liberation Sans first and the SVG renderer looks a named family up among the installed fonts before it uses the bundled
one, whereas the raster painter never uses installed fonts; a host that has another build of that family would draw
other glyphs and the comparison, which is of the geometry and the scene, would then depend on the machine.

Two kinds of difference are named, bounded, and not skipped:

- **Edges of pictures.** One chart of the gallery has pictures (`Gallery/14-image-marks.vl.json`, five of 32 by 32
  pixels). The painter draws the box of a picture on fractional pixels with anti-aliased edges; the SVG renderer draws
  an `image` into the whole pixels of its box, so the pixels at the edge differ by up to the share of the picture they
  cover (128 levels measured). The comparison leaves out the ring one pixel wide at each side of the boundary of every
  drawn picture and nothing else (`InEdgeBand`: the layer of pixels the boundary cuts, and only where it cuts them; a
  side on a whole pixel has no ring, and a picture under three pixels on a side has none);
  `CanvasNetVegaLite_ParityHarness_ImageEdgeExceptionIsOnlyTheRingOfThePictures` asserts that a chart without pictures
  has no ring, that the chart with pictures has five rings of the expected size, and that a pixel inside a picture is
  compared and has the color of the picture in both outputs; `..._RingIsExactlyTheCutBoundaryLayer` pins the ring pixel
  by pixel (the pixel one step outside or inside it is not in it), and `..._DifferenceOutsideTheRingIsCounted` proves
  that a difference one pixel outside the ring, inside it, beside an adjacent picture, or in a tiny picture fails the
  comparison while one in the ring does not.
- **The production painter.** A second test compares the production picture with the SVG picture at the natural scale
  and bounds the difference that the flattening tolerances cause: no channel differs by more than
  `ProductionChannelBound` (128: a hairline stroke has two edges that each move by up to a quarter of a pixel) and at
  most `ProductionMaxDifferingFraction` (5%) of the pixels differ by more than the tolerance.

A line feed inside a line of text is not in the corpus: the painter draws a missing-glyph box for it and the SVG carries
the character, a difference of the characters that cannot be drawn, which both outputs report.

A misplaced shape or glyph (one pixel off) changes far more than the allowed fraction, which
`CanvasNetVegaLite_ParityHarness_DetectsAPictureShiftedByOnePixel` proves.

#### Unit-Level Test Scenarios

##### CanvasNetVegaLite-Scenegraph-SceneSvgBuilder-Items: The Items

**Tests**: `SceneSvgBuilderTests.VegaLiteSceneSvgBuilder_Build_Rectangles_AreRectsWithCornersAndPaints`,
`SceneSvgBuilderTests.VegaLiteSceneSvgBuilder_Build_Rules_AreStrokedLines`,
`SceneSvgBuilderTests.VegaLiteSceneSvgBuilder_Build_Paths_ArePolylinesPolygonsAndCommandPaths`,
`SceneSvgBuilderTests.VegaLiteSceneSvgBuilder_Build_ArcsTrailsAndSymbols_AreOutlinesWithTheirPlacement`,
`SceneSvgBuilderTests.VegaLiteSceneSvgBuilder_Build_NumbersThatCannotBeWritten_AreNotWritten`

Asserts that a rectangle is a `rect` with its position, size, fill, stroke, and a radius clamped to half the smaller
side, and that per-corner radii are the outline of the painter; that a rule is a stroked `line` with no fill and a rule
with no stroke, no length, or no opacity is not written; that points are a `polyline` (a `polygon` when closed),
commands are the path the painter builds (a command after a close continues at the start, a command before a move is
skipped), and a path with one point, a coordinate that is not finite, or no opacity is not written; that an arc is the
arc geometry translated to its center, a trail one path of three capsules, a circle symbol a `circle`, and another
symbol its outline with the rotation and translation as its transform, while a radius beyond the bound, a size that
cannot be written, and a run of one point are not written; and that a coordinate that does not fit a single drops the
item.

##### CanvasNetVegaLite-Scenegraph-SceneSvgBuilder-Paints: Fills, Gradients, And Strokes

**Tests**: `SceneSvgBuilderTests.VegaLiteSceneSvgBuilder_Build_Paints_FoldOpacityAndWriteTheStroke`,
`SceneSvgBuilderTests.VegaLiteSceneSvgBuilder_Build_DashesUnderPlacement_AreInSceneUnitsAndSolidWhenTooFine`,
`SceneSvgBuilderTests.VegaLiteSceneSvgBuilder_Build_Gradients_AreLinearGradientsOnTheBoundingBox`

Asserts that the alpha of a fill and of a stroke is the rounded product of the opacities, a fill that is not a color is
none, the cap, join, and miter limit are written only where they are not the defaults (a limit below 1 is 1, above 1,000
is 1,000), an odd dash pattern is repeated with its offset, a pattern that is not lengths is solid, and a pattern of a
period of 0.2 is solid at scale 1 and dashed, in scene units, at scale 4; and that a gradient is a user-space linear
gradient whose vector is placed on the bounding box (0,1 to 0.5,0 on a box at 10,20 of 100 by 40 is 10,60 to 60,20),
whose stops drop the unusable ones, clamp the offsets, and carry the fill opacity as stop opacity, that equal gradients
share one element, a gradient with no usable stop is the solid fill, and a gradient with no opacity and no fill draws
nothing.

##### CanvasNetVegaLite-Scenegraph-SceneSvgBuilder-Groups: Groups And Clips

**Tests**: `SceneSvgBuilderTests.VegaLiteSceneSvgBuilder_Build_Groups_AreTranslatedGroupsWithTheirBackgroundFirst`,
`SceneSvgBuilderTests.VegaLiteSceneSvgBuilder_Build_Clips_AreClipPathsOfTheClipRectangle`

Asserts that a group is a `g` with its translation and class, its background (a stroked box offset by half a pixel with
its corner radius) before its children, that a group with nothing to draw and a group beyond the bound are not written,
that a clip is a `clipPath` of its rectangle referred to by a group around the children, that groups with the same
rectangle share one `clipPath`, that the corner radius of a clip is not applied, that a clip with no area or that is not
a number hides the children and keeps the background, and that a clip beyond the bound is held within it.

##### CanvasNetVegaLite-Scenegraph-SceneSvgBuilder-Text: Text

**Tests**: `SceneSvgBuilderTests.VegaLiteSceneSvgBuilder_Build_Text_IsTextOnItsBaselineWithTheAnchorOfTheScene`,
`SceneSvgBuilderTests.VegaLiteSceneSvgBuilder_Build_TextWeight_IsTheWeightOfTheFaceThatWasDrawn`,
`SceneSvgBuilderTests.VegaLiteSceneSvgBuilder_Build_TextThePainterSkips_IsNotWritten`,
`SceneSvgBuilderTests.VegaLiteSceneSvgBuilder_Build_ExtremeAngles_AreTheRotationOfThePainter`,
`SceneSvgBuilderTests.VegaLiteSceneSvgBuilder_Build_ZeroAngleIsNotRotated_AndAnAngleThePainterRejectsIsNotWritten`,
`ScenePainterTests.ScenePainter_Rotation_IsTheRotationOfTheAngleInSinglePrecisionRadians`,
`ScenePainterTests.ScenePainter_Paint_ZeroOfEitherSignDoesNotTurn_AndAFullTurnsDrawsTheSameShape`,
`VegaLiteSvgParityTests.CanvasNetVegaLite_SvgExport_MatchesRasterAtExtremeAngles`

Asserts that the lines of an item are separate `text` elements on the baselines of Vega's text mark (trimmed, empty
lines skipped), at the offset position, bold and italic with the alpha of the fill and the anchor of the scene,
truncated with the ellipsis the measurer gives, in the serif family for a serif request, and that a rotated item is a
group turning about its position; and that text with no fill, a transparent fill, no size, a position beyond the bound,
only white space, no opacity, or an angle that is not a number is not written. The angle is one definition shared with
the painter (`ScenePainter.Rotation`: the angle itself as single-precision radians): the extreme angles (plus and minus
720, 89.999, 30000.5) are written as the rotation the painter turns by and drawn the same by both outputs, a zero of
either sign turns nothing, and an angle that is infinite or not a number (or a text angle beyond the bound) writes
nothing, as the painter draws nothing. `VegaLiteSceneSvgBuilder_Build_TextWeight_IsTheWeightOfTheFaceThatWasDrawn`
asserts the weight that is written for a text: Montserrat 300 and 800 are written as 300 and 800 (200 and 900, which it
lacks, as 300 and 800, `lighter` as 300, `bold` and `bolder` as 700, no weight as 400) with its own family first in the
chain, and Liberation writes the weight of the face it drew (600 and 800 write 700; 500 and 300 write 400; `bold` 700;
`normal` 400), as the two-weight reading wrote them.

##### CanvasNetVegaLite-Scenegraph-SceneSvgBuilder-Fonts: Font Chains

**Tests**: `SceneSvgBuilderTests.VegaLiteSceneSvgBuilder_Families_AreTheBundledFontThenEquivalentsThenAGeneric`,
`VegaLiteSvgExportTests.CanvasNetVegaLite_SvgExport_WrittenSvg_IsWellFormedAndDeterministic`

Asserts the three chains of the Liberation faces, the chain of any other face (its own family first, for a directory
font and for the Noto Sans face of the standard chain), and the chain in the written SVG.

##### CanvasNetVegaLite-Scenegraph-SceneSvgBuilder-Pictures: Pictures

**Tests**: `SceneSvgBuilderTests.VegaLiteSceneSvgBuilder_Build_Pictures_AreImagesInTheBoxOfThePainter`,
`SceneSvgBuilderTests.VegaLiteSceneSvgBuilder_Build_PictureThatCannotBeWritten_IsReportedOrNotDrawn`,
`SceneSvgBuilderTests.VegaLiteSceneSvgBuilder_Build_PicturesPastTheLimits_Fail`,
`SceneSvgBuilderTests.VegaLiteSceneSvgBuilder_Build_PictureTooLargeForAnAttribute_FailsWithTheLimit`,
`SceneSvgBuilderTests.VegaLiteSceneSvgBuilder_Build_RepeatedPicturesPastTheDocumentSize_FailWithTheLimit`,
`SceneSvgBuilderTests.VegaLiteSvgPicture_ToSvgText_DocumentPastTheLimit_FailsWithTheLimit`,
`VegaLiteSvgExportTests.CanvasNetVegaLite_SvgExport_ImageMarkPictures_AreEmbedded`,
`VegaLiteSvgExportTests.CanvasNetVegaLite_SvgExport_PicturesThatAreNotDrawn_AreReported`,
`VegaLiteSvgExportTests.CanvasNetVegaLite_SvgExport_Limits_AreThoseOfThePictures`

Asserts that a picture under a group at scale 2 is requested at its device size and written as an `image` of the box in
the units of the group, with the opacity, a PNG data URI that decodes to the picture at its own size, a picture of
another aspect fitted inside a wide box and centered, and `image-rendering: pixelated` for one that is not smoothed;
that a resolver that finds nothing gives the unresolved warning and no node and a chart without a resolver draws no
picture; that the picture that would pass the limit of pixels fails with the located error naming
`VegaLiteLimits.MaxPaintedPixels` and the limit of resolver calls is the loader's; and that the gallery's picture chart
embeds five PNG images of 32 by 32 units, asks the resolver once for each link, and fails under a small limit. The size
limits are tested with pictures of noise (a deterministic generator, so the PNG does not compress): one that is too
large for an attribute fails with the located error that names `SvgLimits.MaxAttributeLength`, a picture shown again
many times fails when the copies pass the size of an SVG document (and the copies that fit are written with their own
data and read back), and a document longer than the size limit is refused when it is written as text.

##### CanvasNetVegaLite-Scenegraph-SceneSvgBuilder-Document: The Document

**Tests**: `SceneSvgBuilderTests.VegaLiteSceneSvgBuilder_Build_Document_HasSizeBackgroundTitleAndPlacement`,
`SceneSvgBuilderTests.VegaLiteSceneSvgBuilder_Build_WrittenSvg_IsWellFormedAndRoundTrips`,
`VegaLiteSvgExportTests.CanvasNetVegaLite_SvgExport_Chart_HasTheRasterSizeAndItsShapesAndText`,
`VegaLiteSvgExportTests.CanvasNetVegaLite_SvgExport_Background_IsTheChartsUnlessTheOptionsGiveOne`,
`VegaLiteSvgExportTests.CanvasNetVegaLite_SvgExport_ExactSize_FitsTheBox`,
`VegaLiteSvgExportTests.CanvasNetVegaLite_SvgExport_WrittenSvg_IsWellFormedAndDeterministic`

Asserts the size and view box, the title, the background rectangle first (none when it is transparent or not a color),
the group transform of a placement and none for the identity; that the written text, with a clip, a gradient, a rotated
text, and a dashed arc, is well-formed XML in the SVG namespace, reads back as an equal document without findings, and
is the same every time; that a chart has the size of its render at two scales, its bars as `rect`s and its text, the
title of the chart as the document title, white as its background unless the options give another (a transparent one
leaves none); and that the exact-size overload gives a picture, view box, and placement of the fit and refuses a size
outside the limits.

##### CanvasNetVegaLite-Scenegraph-SceneSvgBuilder-Reports: Reports, Failures, And Cancellation

**Tests**: `SceneSvgBuilderTests.VegaLiteSceneSvgBuilder_Build_CharacterXmlCannotCarry_IsReplacedAndReported`,
`SceneSvgBuilderTests.VegaLiteSceneSvgBuilder_Build_UnknownItemAndCanceledToken_Fail`,
`VegaLiteSvgExportTests.CanvasNetVegaLite_SvgExport_TextXmlCannotCarry_IsReplacedAndReported`,
`VegaLiteSvgExportTests.CanvasNetVegaLite_SvgExport_Reports_AreThoseOfTheRender`,
`VegaLiteSvgExportTests.CanvasNetVegaLite_SvgExport_Positions_AreNotReported`,
`VegaLiteSvgExportTests.CanvasNetVegaLite_SvgExport_Cancellation_StopsTheWork`,
`VegaLiteSvgExportTests.CanvasNetVegaLite_SvgExport_Gallery_ExportsEveryChartStrict`

Asserts that a control character and an unpaired surrogate, in a line of text and in the title, are written as U+FFFD
with the missing-glyph warning while a surrogate pair is kept and the document reads back; that an item of an unknown
kind, also inside a group, fails with the render exception located at the nearest group that has a location, and a
pre-canceled token throws; that the warnings, the information, and the unsupported features of a chart are those of its
render in the same order, strict mode stops at the same first feature, an unknown parameter, a scale beyond the limits,
and a scene limit fail as the render does, the position handler is not called, and a token canceled when the paint stage
starts stops the export with the stage never finished; and that every chart of the gallery exports under the strict
policy with no warning, the size of its measure, and marks and text.

##### CanvasNetVegaLite-Scenegraph-SceneSvgBuilder-Parity: The Pixels Agree

**Tests**: `VegaLiteSvgParityTests.CanvasNetVegaLite_SvgExport_MatchesRasterAtNaturalScale`,
`VegaLiteSvgParityTests.CanvasNetVegaLite_SvgExport_MatchesRasterAtLargerScaleOverBackground`,
`VegaLiteSvgParityTests.CanvasNetVegaLite_SvgExport_MatchesRasterInAFittedBox`,
`VegaLiteSvgParityTests.CanvasNetVegaLite_SvgExport_MatchesRasterForAHandBuiltScene`,
`VegaLiteSvgParityTests.CanvasNetVegaLite_SvgExport_ProductionRasterDiffersOnlyByCurveFlattening`,
`VegaLiteSvgParityTests.CanvasNetVegaLite_SvgExport_IsTheBuildOfTheLayoutScene`,
`VegaLiteSvgParityTests.CanvasNetVegaLite_ParityHarness_DetectsAPictureShiftedByOnePixel`,
`VegaLiteSvgParityTests.CanvasNetVegaLite_ParityHarness_CorpusHasEveryExpectedChart`,
`VegaLiteSvgParityTests.CanvasNetVegaLite_ParityHarness_CorpusReachesEveryKindOfSceneItemAndPaint`,
`VegaLiteSvgParityTests.CanvasNetVegaLite_ParityHarness_ImageEdgeExceptionIsOnlyTheRingOfThePictures`,
`VegaLiteSvgParityTests.CanvasNetVegaLite_ParityHarness_RingIsExactlyTheCutBoundaryLayer`,
`VegaLiteSvgParityTests.CanvasNetVegaLite_ParityHarness_DifferenceOutsideTheRingIsCounted`

Asserts, for every chart of the corpus and the scene built by hand, that the picture drawn from the SVG has the size of
the raster picture and differs from the raster picture at the same flattening within the tolerance above (the ring of
the pictures left out) at the natural scale, at scale 1.5 over a background, and fitted into a box; that it differs from
the production picture only within the flattening bound; that the SVG of the document is the SVG of the scene at two
sizes; that the same picture moved by one pixel is far outside the tolerance; that every corpus folder holds exactly the
expected number of charts; that the charts reach every kind of item and paint; and that the exception for pictures is
only the ring around them. Every chart of the corpus is at parity: none is skipped and none needs another exception.
