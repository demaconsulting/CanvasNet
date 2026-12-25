### SceneSvgBuilder Unit Verification Design

This document describes the unit-level verification strategy for the `SceneSvgBuilder` unit in the
`DemaConsulting.CanvasNet.Mermaid.Scenegraph` namespace, with the internal entry points `MermaidDocument.RenderSvg`.

#### Verification Approach

The unit is verified in three ways. Small scenes are built by hand and exported, and the nodes of the typed document are
inspected for their kinds, order, geometry, paints, fonts, positions, filters, pictures, and sizes
(`Scenegraph/SceneSvgBuilderTests.cs`); the written SVG is parsed as XML and read back with the SVG reader of the Svg
package. Small diagrams of every drawn type and the diagrams of the documentation gallery are exported through the
internal `MermaidDocument.RenderSvg` (the test assembly has `InternalsVisibleTo` access to the Mermaid project, and the
Mermaid project to the typed model of the Svg project) and compared with the render of the same options
(`MermaidSvgExportTests.cs`). The parity of the pixels is checked by a harness that renders each diagram of the corpus
the raster way and again from its SVG through `SvgCodec`, and compares the pictures after compositing over white
(`MermaidSvgParityTests.cs`). The limit and cancellation scenarios use a small painted-pixel limit and a pre-canceled
token (no clock); the pictures of the diagrams come from a resolver that returns a solid picture of the size asked for.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: A picture loader and an image resolver that return solid pictures and record their requests
- **Isolation**: In-memory scenes, documents, and surfaces; the corpus files are read from the test output folder; no
  threads or shared state

#### Acceptance Criteria

A unit-level test run passes when every scenario below passes. A node, a size, a text, or a pixel that differs from the
expected one by more than the stated tolerance constitutes a failure.

#### Parity Tolerance

The parity test compares the two pictures channel by channel after compositing over white. A pixel differs when a
channel differs by more than `ChannelTolerance` (2 levels of 255), and a picture passes when at most
`MaxDifferingFraction` (0.1%) of its pixels differ: the tolerance of the MathML and PlantUML exports. The corpus is the
203 diagrams of the fixtures of the ten drawn diagram types (flowchart 42, sequence 24, class 16, state 14, entity
relationship 12, pie 8, gantt 18, mindmap 14, packet 13, and git graph 18) and the 24 diagrams of the documentation
gallery; each is compared at the natural scale, at scale 2.5 over a background, and fitted into a 320 by 240 box, and
the harness asserts the number of diagrams of every folder, so an absent or emptied folder cannot pass.

The raster painter flattens the curves of its paths at 0.1 pixel and the SVG renderer at 0.25 pixel (the default of the
core filler), so the two renderers fill the edge pixels of glyphs and rounded corners differently by up to a few tens of
levels however exact the SVG is. The parity tests therefore draw the raster reference with the flattening tolerance of
the SVG renderer (an internal property of the painter that the production painter does not use). Both pictures are built
from one scene (`LayoutScene`), so the comparison is of the two outputs and not of two layouts; a test asserts that the
SVG of the document is the SVG of that scene (`CanvasNetMermaid_SvgExport_IsTheBuildOfTheLayoutScene`).

The SVG is drawn with the standard fonts only (`SvgLoadOptions.UseSystemFonts` is off), as in the other SVG tests of the
repository. The text of the SVG names Liberation Sans first and the SVG renderer looks a named family up among the
installed fonts before it uses the Liberation one, whereas the raster painter never uses installed fonts; a host that
has another build of that family would draw other glyphs and the comparison, which is of the geometry and the scene,
would then depend on the machine (a macOS runner reported 146 pixels of `Fixtures/flowchart/06-decision.mmd` in the
fitted box that differed by up to 21 levels, which no run on the development machines reproduced; the font lookup is the
one input of the comparison that depends on the host).

Three kinds of difference are named, bounded, and not skipped:

- **Shadows.** Four diagrams have a drop shadow (`Fixtures/sequence/16-boxes.mmd`,
  `Fixtures/sequence/24-menus-forced-properties.mmd`, `Fixtures/gitgraph/17-neutral-neo.mmd`, and the gallery's
  `mermaid-sequence-participants.mmd`). The SVG renderer blurs an `feDropShadow` about twice as wide as the painter does
  (its box blur takes the box size of the SVG specification as a radius), so a shadow falls off more slowly in the SVG
  picture; the shadow differs by up to 53 levels on up to 4% of the pixels. The tight comparison of these diagrams
  leaves the shadows out of both pictures (everything else is compared at the same tolerance as the other diagrams); the
  test `CanvasNetMermaid_ParityHarness_ShadowFixturesAreTheExpectedOnes` asserts that exactly these diagrams have
  shadows and that every shadowed path has, one to one in paint order, its own filter of the scene's offset, blur, and
  color that the path refers to (and that no filter is left unused), and
  `CanvasNetMermaid_ParityHarness_AnOmittedShadow_IsDetected` proves the check fails when one shadow is left out; and
  the comparison with the production picture below includes the shadows.
- **The production painter.** A second test compares the production picture with the SVG picture at the natural scale
  and bounds the difference that the flattening tolerances (and the shadows) cause: no channel differs by more than
  `ProductionChannelBound` (128: a hairline stroke has two edges that each move by up to a quarter of a pixel; the
  largest measured is 75) and at most `ProductionMaxDifferingFraction` (5%; the largest measured is 3.9%) of the pixels
  differ by more than the tolerance.

A misplaced shape or glyph (one pixel off) changes far more than the allowed fraction, which
`CanvasNetMermaid_ParityHarness_DetectsAPictureShiftedByOnePixel` proves.

#### Unit-Level Test Scenarios

##### CanvasNetMermaid-Scenegraph-SceneSvgBuilder-Paths: Paths And Groups

**Tests**: `SceneSvgBuilderTests.MermaidSceneSvgBuilder_Build_FilledAndStrokedPath_IsAPathWithPaints`,
`SceneSvgBuilderTests.MermaidSceneSvgBuilder_Build_RuleCapJoinAndDash_AreWrittenAsPaints`,
`SceneSvgBuilderTests.MermaidSceneSvgBuilder_Build_ItemsThePainterSkips_AreNotWritten`,
`SceneSvgBuilderTests.MermaidSceneSvgBuilder_Build_TooFineDash_IsSolid`,
`SceneSvgBuilderTests.MermaidSceneSvgBuilder_Build_DashUnderPlacement_IsInSceneUnitsAndDrawsLikeTheRaster`,
`SceneSvgBuilderTests.MermaidSceneSvgBuilder_Build_Groups_AreTranslatedGroupsOfTheirChildren`

Asserts that a path of lines, a quadratic, and a cubic with a fill and a stroke is one path with the geometry of the
scene, the fill and stroke colors, the stroke width, no rule, cap, join, miter limit, or dash (the defaults of SVG are
the defaults of the scene), and the class of its role; that the even-odd rule, a round cap, a bevel join, and a dash
pattern with its offset are written, in scene units, and a stroke-only path has no fill; that a transparent paint, a
stroke of no width, an empty path, and a path with a coordinate that is not finite are not written; that a dash finer
than a quarter pixel is solid; that under a placement of scale 2.5 the dash lengths are still the raw scene units (the
group transform scales them once) and the dashed line drawn by `SvgCodec` has the pixels of the raster picture; and that
nested groups are groups with their translations around their children in order, a group without drawn children and a
group whose offset is not finite are not written, and a zero offset has no transform.

##### CanvasNetMermaid-Scenegraph-SceneSvgBuilder-Text: Text, Bars, Strokes, And Rotation

**Tests**: `SceneSvgBuilderTests.MermaidSceneSvgBuilder_Build_SingleRunLine_IsTextWithTheAnchorOfTheScene`,
`SceneSvgBuilderTests.MermaidSceneSvgBuilder_Build_MultiRunLine_IsTspansAtMeasuredStarts`,
`SceneSvgBuilderTests.MermaidSceneSvgBuilder_Build_UnderlineAndInvisibleRun_AreABarAndAnAdvance`,
`SceneSvgBuilderTests.MermaidSceneSvgBuilder_Build_StrokedLine_StrokesItsRuns`,
`SceneSvgBuilderTests.MermaidSceneSvgBuilder_Build_RotatedLine_IsAGroupThatTurnsAboutThePivot`,
`SceneSvgBuilderTests.MermaidSceneSvgBuilder_Build_RunsThePainterSkips_AreNotWritten`

Asserts that a bold italic run is one text at the anchor and the baseline with the size 14, weight 700, the italic
style, the fill, the `text-anchor` of the scene (middle and end, none for start), and preserved white space; that three
runs are three tspans at the starts the measured advances give for the start, middle, and end anchors, on the baseline,
with their own fills and fonts (the starts are computed in the test with the same font resolver and text measure); that
an underlined run gives a text and a bar path that is the geometry of the painter's underline, the text starting after
the advance of an invisible run before it; that the stroke of a line is the stroke (width, cap, and join) of its runs,
also of a run with no fill, and a stroke of no width is not written; that a rotated line is a group whose transform is
the rotation by the angle about the pivot, around the text and its bar, and an angle that is not finite ends the line;
and that an empty run, a run of no size, and a line at a coordinate that is not finite are not written.

##### CanvasNetMermaid-Scenegraph-SceneSvgBuilder-Fonts: Font Chains

**Tests**: `SceneSvgBuilderTests.MermaidSceneSvgBuilder_Families_AreTheBundledFontThenEquivalentsThenAGeneric`,
`SceneSvgBuilderTests.MermaidSceneSvgBuilder_Build_RunWeight_IsTheWeightOfTheFaceThatWasDrawn`,
`MermaidSvgExportTests.CanvasNetMermaid_SvgExport_NodeFontWeight_SelectsTheFaceOfTheWeight`

Asserts that Mermaid's default family stack, `sans-serif`, and an unknown family name
`Liberation Sans, Arial, Helvetica, sans-serif`, that `serif` and `Times New Roman` name
`Liberation Serif, Times New Roman, Times, serif`, and that `monospace` and `Courier New` name
`Liberation Mono, Courier New, Courier, monospace`, and that `Noto Sans` names
`Noto Sans, Liberation Sans, Arial, Helvetica, sans-serif`, in the model and in the written SVG. The weight written for
a run is the weight of the face that was drawn: Montserrat at 300, 800, 100, 900, 400, and 700 is written as 300, 800,
300, 800, 400, and 700 with `Montserrat` first in the chain, and Liberation (`sans-serif`) at 700, 400, 600, 500, 300,
and 900 as 700, 400, 700, 400, 400, and 700. The system test renders a flowchart in Montserrat whose node style says
`font-weight` of 100, 300, 400, 700, 800, and 900 and asserts that the pixels of 300 and 100 are the same and differ
from Regular, that those of 800 and 900 are the same and differ from Regular and from Bold, that the SVG writes 300,
300, 800, 800, 400, and 700, that it names Montserrat first, and that the picture drawn from the SVG with no installed
font agrees with the raster picture to the tolerance of the parity harness.

##### CanvasNetMermaid-Scenegraph-SceneSvgBuilder-Shadows: Drop Shadows

**Tests**: `SceneSvgBuilderTests.MermaidSceneSvgBuilder_Build_DropShadow_IsAFilterOverARegionThatHoldsIt`,
`SceneSvgBuilderTests.MermaidSceneSvgBuilder_Build_ShadowsThePainterSkips_AreNotWritten`,
`MermaidSvgParityTests.CanvasNetMermaid_ParityHarness_ShadowFixturesAreTheExpectedOnes`,
`MermaidSvgParityTests.CanvasNetMermaid_ParityHarness_AnOmittedShadow_IsDetected`

Asserts that a shadow is an `feDropShadow` of the offset, blur, and color (the RGB as the flood color, the alpha as the
flood opacity) in a `defs` filter of a region in user space that holds the shape (and its stroke) and the moved shadow
with the reach of the blur, that two equal shadows of equal shapes share one filter and a stroked shape has another,
that a transparent shadow is not written, that a negative or non-finite blur and an offset beyond the bounds are not
written either (the shape is), and that, over the corpus, the diagrams with a shadow are exactly the four named above
and each of their filters is the shadow of one path of the scene.

##### CanvasNetMermaid-Scenegraph-SceneSvgBuilder-Pictures: Pictures

**Tests**: `SceneSvgBuilderTests.MermaidSceneSvgBuilder_Build_Picture_IsAnImageWithAnEmbeddedPng`,
`SceneSvgBuilderTests.MermaidSceneSvgBuilder_Build_PictureThatCannotBeWritten_IsReported`,
`SceneSvgBuilderTests.MermaidSceneSvgBuilder_Build_PicturesPastTheLimit_FailBeforeTheyAreLoaded`,
`MermaidSvgExportTests.CanvasNetMermaid_SvgExport_NodePictures_AreEmbedded`,
`MermaidSvgExportTests.CanvasNetMermaid_SvgExport_UnresolvedPicture_IsReported`

Asserts that a picture at fractional coordinates under a group at scale 2 is requested from the loader at the whole
pixel size of its device box and written as an `image` of the snapped box in the units of the group, with the aspect
ratio not preserved, the opacity of the item, and a PNG data URI that decodes to a picture of that size even when the
loader returned another size; that a loader that finds nothing, a scene without a loader, and a box larger than the
largest picture each give the `mermaid-image-unresolved` warning and no node; that the picture that would pass the limit
of pixels fails with the located `mermaid-limit-exceeded` naming `MaxPaintedPixels` before it is requested, and the
pictures within the limit are written; that the gallery's picture diagram embeds PNG images and asks the resolver for
its links, fails with the limit error under a limit of 100 pixels, and without a resolver reports the pictures as
unresolved and writes none.

##### CanvasNetMermaid-Scenegraph-SceneSvgBuilder-Document: The Document

**Tests**: `SceneSvgBuilderTests.MermaidSceneSvgBuilder_Build_Document_HasSizeBackgroundTitleAndPlacement`,
`SceneSvgBuilderTests.MermaidSceneSvgBuilder_Build_WrittenSvg_IsWellFormedAndRoundTrips`,
`MermaidSvgExportTests.CanvasNetMermaid_SvgExport_Flowchart_HasTheRasterSizeAndItsShapesAndText`,
`MermaidSvgExportTests.CanvasNetMermaid_SvgExport_EveryDrawnType_IsExported`,
`MermaidSvgExportTests.CanvasNetMermaid_SvgExport_Background_IsTransparentUnlessTheOptionsGiveOne`,
`MermaidSvgExportTests.CanvasNetMermaid_SvgExport_Theme_ChangesTheColors`,
`MermaidSvgExportTests.CanvasNetMermaid_SvgExport_ExactSize_FitsTheBox`,
`MermaidSvgExportTests.CanvasNetMermaid_SvgExport_WrittenSvg_IsWellFormedAndDeterministic`

Asserts the size and view box, the title, the background rectangle first (none when absent or transparent), the group
transform of a placement and none for the identity; that the written text, with a shadow, an arc path, and a two-run
line, is well-formed XML in the SVG namespace, reads back as an equal document without findings, and is the same text
every time; that a flowchart has the size of its render at two scales, its paths and the text of its nodes, its title
(the accessibility title when the text has one); that a small diagram of each of the ten drawn types has the size of its
measure, paths, and text; that the picture is transparent unless the options give a background; that the dark theme
changes the SVG; and that the exact-size overload gives a picture and view box of the requested size and refuses a size
outside the limits.

##### CanvasNetMermaid-Scenegraph-SceneSvgBuilder-Reports: Reports, Failures, And Cancellation

**Tests**: `SceneSvgBuilderTests.MermaidSceneSvgBuilder_Build_CharacterXmlCannotCarry_IsReplacedAndReported`,
`SceneSvgBuilderTests.MermaidSceneSvgBuilder_Build_TitleXmlCannotCarry_IsReplacedAndReported`,
`SceneSvgBuilderTests.MermaidSceneSvgBuilder_Build_UnknownItemAndCanceledToken_Fail`,
`MermaidSvgExportTests.CanvasNetMermaid_SvgExport_Reports_AreThoseOfTheRender`,
`MermaidSvgExportTests.CanvasNetMermaid_SvgExport_Limits_AreThoseOfTheLayoutNotThePainting`,
`MermaidSvgExportTests.CanvasNetMermaid_SvgExport_Gallery_ExportsEveryDrawnTypeStrict`

Asserts that a control character and an unpaired surrogate, in a line of text and in the title (which the writer then
writes), are written as U+FFFD with one missing-glyph warning each while a surrogate pair is kept; that an item of an
unknown kind, also inside a group, fails with `mermaid-render-failed` and a pre-canceled token throws
`OperationCanceledException`; that a diagram of a type that is not drawn gives the 16 by 16 empty picture and its report
(and an exception under the strict policy); that a painted-pixel limit of one fails the render but not the export of a
diagram without pictures, a layout limit fails both, and a canceled token stops the export; and that every diagram of
the gallery, which holds every drawn type, exports under the strict policy with no report, the size of its measure, and
paths and text.

##### CanvasNetMermaid-Scenegraph-SceneSvgBuilder-Parity: The Pixels Agree

**Tests**: `MermaidSvgParityTests.CanvasNetMermaid_SvgExport_MatchesRasterAtNaturalScale`,
`MermaidSvgParityTests.CanvasNetMermaid_SvgExport_MatchesRasterAtLargerScaleOverBackground`,
`MermaidSvgParityTests.CanvasNetMermaid_SvgExport_MatchesRasterInAFittedBox`,
`MermaidSvgParityTests.CanvasNetMermaid_SvgExport_ProductionRasterDiffersOnlyByCurveFlattening`,
`MermaidSvgParityTests.CanvasNetMermaid_SvgExport_IsTheBuildOfTheLayoutScene`,
`MermaidSvgParityTests.CanvasNetMermaid_ParityHarness_DetectsAPictureShiftedByOnePixel`,
`MermaidSvgParityTests.CanvasNetMermaid_ParityHarness_CorpusHasEveryExpectedDiagram`

Asserts, for every diagram of the corpus, that the picture drawn from its SVG has the size of the raster picture and
differs from the raster picture at the same flattening (the shadows left out of both) within the tolerance above at
scale 1, at scale 2.5 over a background, and fitted into a 320 by 240 box; that it differs from the production picture
only within the flattening bound; that the SVG of the document is the SVG of the scene at the natural size and fitted
into a box; that the same picture moved by one pixel is far outside the tolerance; and that every corpus folder holds
exactly the expected number of diagrams and the named shadow diagrams exist. The circles of two semicircle arcs (the
outer circle of a pie chart, the bullets of a git graph) are compared at the same tolerance: the arc conversion of the
core library computes the center of a half ellipse in double precision and treats a lambda within a millionth below one
as exactly one, so the two renderers, which round the end points of such an arc differently, and every processor give
the same center (the test `SvgArcConverter_ToBeziers_HalfEllipseWithRoundedRadii_HasItsCenterOnTheChord` of the core
library proves that).
