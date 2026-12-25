### SceneSvgBuilder Unit Verification Design

This document describes the unit-level verification strategy for the `SceneSvgBuilder` unit in the
`DemaConsulting.CanvasNet.PlantUml.Scenegraph` namespace, with the internal entry points `PlantUmlDocument.RenderSvg`.

#### Verification Approach

The unit is verified in three ways. Small scenes are built by hand and exported, and the nodes of the typed document are
inspected for their kinds, order, geometry, paints, fonts, positions, and sizes (`Scenegraph/SceneSvgBuilderTests.cs`);
the written SVG is parsed as XML and read back with the SVG reader of the Svg package. Small diagrams are exported
through the internal `PlantUmlDocument.RenderSvg` (the test assembly has `InternalsVisibleTo` access to the PlantUml
project, and the PlantUml project to the typed model of the Svg project) and compared with the render of the same
options (`PlantUmlSvgExportTests.cs`). The parity of the pixels is checked by a harness that renders each diagram of the
corpus the raster way and again from its SVG through `SvgCodec`, and compares the pictures after compositing over white
(`PlantUmlSvgParityTests.cs`). The limit and cancellation scenarios use a small painted-pixel limit and a pre-canceled
token (no clock).

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None required
- **Isolation**: In-memory scenes, documents, and surfaces; the corpus files are read from the test output folder; no
  threads or shared state

#### Acceptance Criteria

A unit-level test run passes when every scenario below passes. A node, a size, a text, or a pixel that differs from the
expected one by more than the stated tolerance constitutes a failure.

#### Parity Tolerance

The parity test compares the two pictures channel by channel after compositing over white. A pixel differs when a
channel differs by more than `ChannelTolerance` (2 levels of 255), and a picture passes when at most
`MaxDifferingFraction` (0.1%) of its pixels differ: the tolerance of the MathML export.

The raster painter flattens the curves of its paths at 0.1 pixel and the SVG renderer at 0.25 pixel (the default of the
core filler), so the two renderers fill the edge pixels of glyphs and rounded corners differently by up to a few tens of
levels however exact the SVG is. The parity tests therefore draw the raster reference with the flattening tolerance of
the SVG renderer (an internal property of the painter that the production painter does not use); over the corpus (the
fixtures of every diagram type and the gallery, each at three placements) the largest channel difference measured is 0:
no pixel of any picture differs at all, because the SVG holds the same geometry, positions, colors, and order. A second
test compares the production picture with the SVG picture at the natural scale and bounds the difference that the
flattening tolerances cause: no channel differs by more than `ProductionChannelBound` (64; the largest measured is 53)
and at most `ProductionMaxDifferingFraction` (5%; the largest measured is 3.3%) of the pixels differ by more than the
tolerance. A misplaced shape or glyph (one pixel off) changes far more than the allowed fraction, which
`CanvasNetPlantUml_ParityHarness_DetectsAPictureShiftedByOnePixel` proves.

#### Unit-Level Test Scenarios

##### CanvasNetPlantUml-Scenegraph-SceneSvgBuilder-Paths: Paths

**Tests**: `SceneSvgBuilderTests.PlantUmlSceneSvgBuilder_Build_FilledAndStrokedPath_IsAPathWithPaints`,
`SceneSvgBuilderTests.PlantUmlSceneSvgBuilder_Build_StrokeOnlyFillOnlyAndDash_AreWrittenAsPaints`,
`SceneSvgBuilderTests.PlantUmlSceneSvgBuilder_Build_ItemsThePainterSkips_AreNotWritten`,
`SceneSvgBuilderTests.PlantUmlSceneSvgBuilder_Build_TooFineDash_IsSolid`,
`SceneSvgBuilderTests.PlantUmlSceneSvgBuilder_Build_DashUnderPlacement_IsInSceneUnitsAndDrawsLikeTheRaster`

Asserts that a rounded rectangle with a fill and a stroke is one path with the geometry of the scene, the fill and
stroke colors, the stroke width, the miter limit 10, no dash, and the class of its role; that a dashed line has no fill
and the dash lengths in scene units and a polygon has a fill and no stroke; that a transparent paint, a stroke of no
width, an empty path, and a path with a coordinate that is not finite are not written; and that a dash finer than a
quarter pixel is solid; and that under a placement of scale 2.5 the dash lengths are still the raw scene units (the
group transform scales them once) and the dashed line drawn by `SvgCodec` has the pixels of the raster picture.

##### CanvasNetPlantUml-Scenegraph-SceneSvgBuilder-Text: Text And Bars

**Tests**: `SceneSvgBuilderTests.PlantUmlSceneSvgBuilder_Build_SingleRunLine_IsTextAtTheBaseline`,
`SceneSvgBuilderTests.PlantUmlSceneSvgBuilder_Build_MultiRunLine_IsTspansAtMeasuredStarts`,
`SceneSvgBuilderTests.PlantUmlSceneSvgBuilder_Build_UnderlineStrikeAndInvisibleRun_AreBarsAndAnAdvance`

Asserts that a bold italic run is one text at the start of the line and the baseline with the size 14, weight 700, the
italic style, the fill, and preserved white space; that three runs are three tspans at the starts 10, 35.5, and 59.5
(the sums of the advances) on the baseline with their own fills and fonts; and that an underlined and struck run gives a
text and two bars of the geometry of the painter, the text starting after the advance of an invisible run before it.

##### CanvasNetPlantUml-Scenegraph-SceneSvgBuilder-Fonts: Font Chains

**Tests**: `SceneSvgBuilderTests.PlantUmlSceneSvgBuilder_Families_AreTheBundledFontThenEquivalentsThenAGeneric`

Asserts that `SansSerif`, `Arial`, and an unknown family name `Liberation Sans, Arial, Helvetica, sans-serif`, that
`Serif` and `Times New Roman` name `Liberation Serif, Times New Roman, Times, serif`, and that `Monospaced` and
`Courier` name `Liberation Mono, Courier New, Courier, monospace`, in the model and in the written SVG. A diagram whose
`defaultFontName` is `Montserrat`
(`PlantUmlSvgExportTests.CanvasNetPlantUml_SvgExport_MontserratFontName_IsDrawnAndWrittenInMontserrat`) is written with
`Montserrat` first in the chain, the weights 400 and 700 only, a picture drawn from the SVG that agrees with the raster
picture, and pixels that differ from the same diagram in the default font.

##### CanvasNetPlantUml-Scenegraph-SceneSvgBuilder-Document: The Document

**Tests**: `SceneSvgBuilderTests.PlantUmlSceneSvgBuilder_Build_Document_HasSizeBackgroundTitleAndPlacement`,
`SceneSvgBuilderTests.PlantUmlSceneSvgBuilder_Build_WrittenSvg_IsWellFormedAndRoundTrips`,
`PlantUmlSvgExportTests.CanvasNetPlantUml_SvgExport_Sequence_HasTheRasterSizeAndItsShapesAndText`,
`PlantUmlSvgExportTests.CanvasNetPlantUml_SvgExport_Background_IsTheDiagramsOwnUnlessTheOptionsReplaceIt`,
`PlantUmlSvgExportTests.CanvasNetPlantUml_SvgExport_ExactSize_FitsTheBox`,
`PlantUmlSvgExportTests.CanvasNetPlantUml_SvgExport_WrittenSvg_IsWellFormedAndDeterministic`

Asserts the size and view box, the title, the background rectangle first (none when absent or transparent), the group
transform of a placement and none for the identity; that the written text is well-formed XML in the SVG namespace, reads
back as an equal document without findings, and is the same text every time; that a sequence diagram has the size of
its render at two scales, its lifeline and message paths and the text of its messages, and its title; that the diagram's
own background, a background of the options, and a transparent one give the first rectangle, the replacement, and none;
and that the exact-size overload gives a picture and view box of the requested size and refuses a size outside the
limits.

##### CanvasNetPlantUml-Scenegraph-SceneSvgBuilder-Reports: Reports, Failures, And Cancellation

**Tests**: `SceneSvgBuilderTests.PlantUmlSceneSvgBuilder_Build_CharacterXmlCannotCarry_IsReplacedAndReported`,
`SceneSvgBuilderTests.PlantUmlSceneSvgBuilder_Build_TitleXmlCannotCarry_IsReplacedAndReported`,
`SceneSvgBuilderTests.PlantUmlSceneSvgBuilder_Build_UnknownItemAndCanceledToken_Fail`,
`PlantUmlSvgExportTests.CanvasNetPlantUml_SvgExport_Reports_AreThoseOfTheRender`,
`PlantUmlSvgExportTests.CanvasNetPlantUml_SvgExport_Limits_AreThoseOfTheLayoutNotThePainting`,
`PlantUmlSvgExportTests.CanvasNetPlantUml_SvgExport_Gallery_ExportsEveryDrawnTypeStrict`

Asserts that a control character and an unpaired surrogate, in a line of text and in the title (which the writer then
writes), are written as U+FFFD with one missing-glyph warning each while a
surrogate pair is kept; that an item of an unknown kind fails with `plantuml-render-failed` and a pre-canceled token
throws `OperationCanceledException`; that a diagram of a type that is not drawn gives the 20 by 20 empty picture and its
report (and an exception under the strict policy); that a painted-pixel limit of one fails the render but not the export
and a canceled token stops the export; and that every diagram of the gallery, one of each drawn type, exports under the
strict policy with no report, the size of its measure, and paths and text.

##### CanvasNetPlantUml-Scenegraph-SceneSvgBuilder-Parity: The Pixels Agree

**Tests**: `PlantUmlSvgParityTests.CanvasNetPlantUml_SvgExport_MatchesRasterAtNaturalScale`,
`PlantUmlSvgParityTests.CanvasNetPlantUml_SvgExport_MatchesRasterAtLargerScaleOverBackground`,
`PlantUmlSvgParityTests.CanvasNetPlantUml_SvgExport_MatchesRasterInAFittedBox`,
`PlantUmlSvgParityTests.CanvasNetPlantUml_SvgExport_ProductionRasterDiffersOnlyByCurveFlattening`,
`PlantUmlSvgParityTests.CanvasNetPlantUml_ParityHarness_DetectsAPictureShiftedByOnePixel`,
`PlantUmlSvgParityTests.CanvasNetPlantUml_ParityHarness_CorpusHasEveryExpectedDiagram`

Asserts, for every diagram of the corpus, that the picture drawn from its SVG has the size of the raster picture and
differs from the raster picture at the same flattening within the tolerance above at scale 1, at scale 2.5 over a
background, and fitted into a 320 by 240 box; that it differs from the production picture only within the flattening
bound; and that the same picture moved by one pixel is far outside the tolerance.
