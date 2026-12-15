### ImagePipeline

#### Verification Approach

`ImagePipeline` is verified with unit tests in two files. `ImagePipelineApplyTests.cs` (in the Viewer test project,
`DemaConsulting.CanvasNet.Viewer.Tests`) drives `Apply` directly with operation records, and covers the filter names and
the mapping of the anchors. `ImagePipelineTests.cs` (in the Tool test project, `DemaConsulting.CanvasNet.Tool.Tests`,
folder `Imaging/`; it stayed there when the unit moved to the Viewer) is text-driven: it reads the operations from the
text of a command line with the `ImagePipelineParser` of the tool and applies them with `ImagePipeline.Apply`, so it
verifies the parser and the pipeline together, which is how the tool uses them. The operations are applied to tiny
surfaces built by the test, whose pixels are numbered in reading order (the letters `a`, `b`, `c`, and so on), so that
the expected result of every transformation is a short literal such as `da/eb/fc` for a rotation, written by hand from
the definition of the operation and not computed by the code under test. Parsing is tested with an `ArgumentReader`
built against the option table of `RenderCommand`, so the options the parser reads are the ones the command declares.
The resampling filters are checked on flat colors (which every filter must keep) and on a hard edge (where they must
differ); exact filter arithmetic belongs to the core library. The photo operations are checked on one-row surfaces with
hand-computed pixels (grayscale, invert, threshold, and the tables), on the generated picture of a tilted sketch
(`FixtureFactory.SketchPhoto`, drawn with plain arithmetic independent of the rotation code) for deskew, and on small
solid or two-tone images for rotation and trim; the arithmetic of each unit it calls is verified with that unit.

The mapping of feature positions is verified in `ImagePipelinePositionTests.cs` (in the Viewer test project, folder
`Imaging/`), which drives `MapPositions` directly with step reports built by the test and one position whose box
(100, 50, 40, 20) and pixel (120, 60) are mapped through them, the expected boxes and pixels worked out by hand from the
reported fields of each step.

#### Test Environment

N/A - standard test environment; the tests use only in-memory surfaces.

#### Acceptance Criteria

- All unit tests pass with zero failures.
- Rotations, flips, pads, and crops give exactly the hand-written pixels, for a non-square image.
- Operations are applied in the order written: crop then resize differs from resize then crop (and crop then deskew from
  deskew then crop); a verb's operation comes first.
- A crop past an edge is cut off and reported, a crop outside the image or smaller than a pixel is a usage error.
- Fit shrinks, never enlarges unless allowed; every filter gives the exact size.
- Any angle is accepted: a multiple of 90 is an exact move (0 and full turns are copies), another angle expands the
  canvas, fills the corners by the documented rule, and uses the nearest or the bilinear kernel; a canvas above 8192
  pixels is `size-limit`; a value that is not an angle is a usage error.
- The tone adjustments, deskew, trim, and grid give the documented pixels and report their parameters, the level and
  points they chose, the angle and the confidence. Deskew skips an expanded canvas over 8192 pixels without failing,
  preserves the input pixels and size, reports `applied: false` with a reason, and emits a warning in text mode.
- Settings without their operation, and malformed or out-of-range values, are usage errors that name the option.
- A size, a box, or a border above 8192 pixels is `size-limit`, and exactly 8192 works.
- The input is never modified or disposed (also for in-place operations and failures), and the same operations give the
  same pixels; a chain of adjustments equals the steps run separately.
- The box and the pixel of a feature position follow the steps that move, scale, mirror, or turn the image, through
  one transform with the original corners enclosed once; color steps keep them, and a deskew that corrected the image
  or an unknown step that changed the size loses them.

#### Test Scenarios

**ImagePipeline_Apply_Rotate90_TurnsClockwiseAndSwapsSize**, **ImagePipeline_Apply_Rotate180_ReversesBothAxes**,
**ImagePipeline_Apply_Rotate270_TurnsCounterClockwiseAndSwapsSize**, and
**ImagePipeline_Apply_NegativeAngleAndFullTurn_AreEquivalentRotations**: the 3x2 image `abc/def` becomes `da/eb/fc`
(2x3), `fed/cba`, and `cf/be/ad` (2x3); `-90` equals 270, and four quarter turns restore the image.

**ImagePipeline_Apply_ZeroAndFullTurn_AreCopies**: rotating by 0, 360, -360, 720, and 0.0 gives a different surface with
the same pixels `abc/def` and reports a rotation by 0.

**ImagePipeline_Apply_ArbitraryAngle_ExpandsCanvasAndReports**: a solid red 100x50 image rotated by 30 degrees is
112x94 with white corners and a red middle, and the step reports the angle 30, the fill `#FFFFFF`, the filter
`bilinear`, and the size.

**ImagePipeline_Apply_NegativeObliqueAngle_EqualsComplement**: -30 equals 330, 390 equals 30, and `30deg` equals 30,
pixel for pixel.

**ImagePipeline_Apply_RotateFill_DefaultRuleOpaqueWhiteTransparentOrBackground**: the corner of a rotated opaque image
is white, that of an image with one transparent pixel is transparent, the user's background wins over both,
`--rotate-fill` wins over the background, and `transparent` gives a transparent corner.

**ImagePipeline_Apply_RotateFilterNearest_UsesNearest**: a black and white image rotated by 20 degrees has only black
and white pixels with the nearest filter and more than 20 blended pixels with another filter, and the reported filter is
`nearest` or `bilinear`.

**ImagePipeline_Apply_RotateTooLarge_ThrowsSizeLimit**: an 8192x100 image rotated by 1 degree would be 8193 pixels
wide and
is a `size-limit` error that names the size and hints at `--fit`.

**ImagePipeline_Parse_AdjustmentOptions_KeepCommandLineOrder**: the photo options parse into their operations in the
order written with the settings of the whole line (clip, trim tolerance, fill, filter) and, when a setting is absent,
the defaults: clip 1, tolerance 8, the default grid color, and the normalized angle 270 for -90.

**ImagePipeline_Apply_GrayscaleInvertThreshold_ProduceExpectedPixels**: a red, a translucent green, and a dark pixel
become the grays 77, 149, and 18 with their alphas, the complements, and, with the threshold 100 (luma over white 77,
202, and 18), black, white, and black; the steps report their size and the level.

**ImagePipeline_Apply_ThresholdAuto_ReportsLevel**: five pixels at level 20 and five at 200 give the automatic level
109, reported with `auto` true, and split into black and white.

**ImagePipeline_Apply_LevelsBrightnessContrast_ApplyTablesInOrder**: the level 100 through levels 50..150 (128),
brightness +10 (138), and contrast 0 (138) keeps its alpha, while brightness before levels gives 153.

**ImagePipeline_Apply_AutoLevels_ReportsPointsAndFlatImageIsUnchanged**: levels 100 to 145 become 0 to 255 and are
reported (clip 1, black 100, white 145, applied); a flat image is unchanged and reported as not applied, without points.

**ImagePipeline_Apply_RotateThenAutoLevels_IgnoresTheFilledCorners**: a 60x40 image of two grays (100 and 150) rotated
by 30 degrees onto a white fill and then auto-levels (clip 0) reports black 100 and white 150 (the plain operation on
the same pixels would report white 255), the result holds only black and white, and the corner stays white.

**ImagePipeline_Apply_RotateMoveThenAutoLevels_FollowsTheCornersThroughTheMoves**: after a rotation, a crop, a
horizontal flip, a resize, and a quarter turn, the points are the lowest and highest gray left in the picture (100 and
150), not the white corners that are still in it.

**ImagePipeline_Apply_RotatePadThenAutoLevels_CountsTheBorder**: a border of gray 20 added after the rotation is
counted (black 20), the corners are not (white 150).

**ImagePipeline_Apply_NoFillExposed_CountsEveryPixel**: a quarter turn, and an auto-levels before a rotation, report the
points of every pixel (100 and 150).

**ImagePipeline_Apply_DeskewThenAutoLevels_IgnoresTheFilledCorners**: dark lines (50) on gray paper (200) skewed by 4
degrees are straightened (applied), and the points are 50 and 200, not 255 from the white corners, which stay white.

**ImagePipeline_Apply_Deskew_RotatesByNegativeSkewAndReportsAngle**: ruled lines tilted by 5 degrees are found within
0.2 degrees, the correction is exactly the negative of the skew, the confidence is at least 0.4, the canvas grows, and
the estimate of the result is within 0.3 degrees of level.

**ImagePipeline_Apply_DeskewTooLarge_LeavesImageUnchangedAndReportsReason**: an 8192x400 image with ruled lines tilted
by 2 degrees is estimated successfully, but its expanded correction would be 8201 pixels wide; deskew returns a copy
of the original 8192x400 pixels, reports `applied: false`, and gives the reason that the rotated image would exceed
the maximum size.

**ImagePipeline_Apply_DeskewNoStructure_LeavesImageUnchanged**: a blank image and lines that are already level are
copied unchanged, `applied` is false, the correction is 0, and no fill is reported.

**ImagePipeline_Apply_Trim_CropsToContentAndReportsBox**: a 6x4 black block in a white 20x20 image with a speck 10
levels off white is cropped to the speck and block (10x10) at the default tolerance of 8 and to the block (6x4 at 5,7)
with a tolerance of 12, and the steps report the tolerance and the box.

**ImagePipeline_Apply_TrimAllBackground_IsUnchangedAndReportsEmpty**: an all-white image is copied unchanged and
reported as
empty and not trimmed.

**ImagePipeline_Apply_Grid_DrawsOverCopyAndNeverModifiesInput**: a grid of spacing 50 draws red lines on the result and
none on the input, the default color is `#FF00FFA0`, and the step reports the spacing, color, 2 and 2 lines, and the
labels.

**ImagePipeline_Apply_InPlaceOperations_NeverModifyTheInputAndDisposeIntermediates** and
**ImagePipeline_Apply_ChainedAdjustments_MatchSeparateRuns**: a single in-place operation, a chain of five, an operation
after a crop, and a chain that ends in a failure all leave the input as it was and give other surfaces; a chain of
grayscale, levels, contrast, and an automatic threshold equals the four steps run one after the other.

**ImagePipeline_Apply_OperationOrder_CropThenDeskewDiffersFromDeskewThenCrop**: cropping half of a tilted sketch and
then deskewing grows the canvas beyond the crop, while deskewing and then cropping gives exactly the crop.

**ImagePipeline_Apply_Flip_MirrorsAboutTheAxis**: `h` and `horizontal` give `cba/fed`, `v` and `vertical` give
`def/abc`, and `both` gives `fed/cba`, all 3x2.

**ImagePipeline_Apply_PadOneValue_AddsBorderOnEverySide**, **ImagePipeline_Apply_PadFourValues_UsesLeftTopRightBottom**,
**ImagePipeline_Apply_PadColor_DefaultComesFromCallerAndOptionOverridesIt**,
**ImagePipeline_Apply_PadTransparent_LeavesBorderTransparent**, and
**ImagePipeline_Apply_PadSemiTransparentColor_KeepsStraightAlpha**: a border of 1 in red surrounds the image
(`zzzzz/zabcz/zdefz/zzzzz`); `1,0,2,3` puts 1 pixel on the left, none on top, 2 on the right, and 3 below; without
`--pad-color` the border has the default the caller passes (and the result reports it), with it the option wins; a
transparent border is `(0,0,0,0)`; `#11223380` is stored as given.

**ImagePipeline_Apply_CropPixels_CutsOutTheRectangle**, **ImagePipeline_Apply_CropPercent_IsRelativeToTheImage**,
**ImagePipeline_Apply_CropPercentHalfPixel_RoundsEdgesAwayFromZero**, and
**ImagePipeline_Apply_CropPastEdge_IsClampedAndReported**: both geometry forms and the `px` unit cut out the expected
pixels; percentages are of the image at that point (the second crop of two is of the first result); the edge at 1.5
pixels rounds to 2 so two halves have 2 and 1 pixels; a region past the edge is cut off and the operation reports
the real rectangle and `clamped`.

**ImagePipeline_Apply_CropOutside_ThrowsUsageError** and **ImagePipeline_Apply_CropRoundsToNothing_ThrowsUsageError**:
regions that start at or beyond an edge are usage errors naming the 3x2 image and leaving the input intact; 0.1 percent
of 3 pixels is smaller than a pixel.

**ImagePipeline_Apply_ResizeNearest_ReplicatesPixels**, **ImagePipeline_Apply_ResizeArea_AveragesPixels**,
**ImagePipeline_Apply_ResizeEveryFilter_GivesExactSizeAndKeepsFlatColor**, and
**ImagePipeline_Apply_ResizeFilters_DifferOnAHardEdge**: doubling `ab/cd` with the nearest filter gives
`aabb/aabb/ccdd/ccdd`; shrinking to one pixel averages (and the default is the area filter when shrinking); each of
the six filter names (and one in capitals) gives the exact size when shrinking and enlarging and keeps a flat color;
nearest keeps a hard edge hard while bilinear blends it and lanczos3 differs from bilinear.

**ImagePipeline_Apply_FitLargerImage_ShrinksIntoBox**,
**ImagePipeline_Apply_FitSmallerImage_IsUnchangedUnlessUpscaleAllowed**, and
**ImagePipeline_ParseFilter_NamesAnyCase_RoundTripThroughFilterName**: images of 100x50, 40x10, and 10x80 fit a 20x20
box as 20x10, 20x5, and 3x20; a small image is a copy with `scaled` false, and 20x8 with upscaling; the filter names
parse in any case and round-trip.

**ImagePipeline_Apply_OperationOrder_CropThenResizeDiffersFromResizeThenCrop**,
**ImagePipeline_Parse_KeepsCommandLineOrderAndPutsVerbFirst**, **ImagePipeline_Parse_EachVerb_ParsesItsOperand**, and
**ImagePipeline_Apply_Chain_ReportsEachStepInOrderWithSizes**: the same two operations in the two orders give
4x4 `aabb/aabb/eeff/eeff` and 2x2 `aa/aa`; the parse order equals the command-line order with the verb first (the
same option twice stays twice); each verb parses its operand into its operation, with the shared filter and border
color; a chain of five operations is reported in order with the size after each and its parameters.

**ImagePipeline_Parse_BadValue_ThrowsUsageError** and
**ImagePipeline_Parse_ModifierWithoutItsOperation_ThrowsUsageError**: a word, `NaN`, or infinity as an angle, a bad
axis, a three-value rectangle or border, a zero width, a negative border, a bad color, an unknown filter, a threshold of
256, -1, or a word, levels with the black level not below the white level or with one, four, or out-of-range values, a
brightness or contrast out of range, a clip of 21 or -1, a trim tolerance of 256, a grid spacing of 4 or 5000, and a bad
grid color are usage errors that name the option; each setting (upscale, border color, rotation fill, auto-levels clip,
trim tolerance) without its operation is a usage error, and is accepted with it (the rotation fill also with deskew).

**ImagePipeline_Parse_BeyondMaxDimension_ThrowsSizeLimit**,
**ImagePipeline_Apply_PadBeyondMaxDimension_ThrowsSizeLimit**, and **ImagePipeline_Apply_PadToMaxDimension_Succeeds**:
sizes, boxes, and borders above 8192 are `size-limit` at parse time; a border that makes 8200 pixels is `size-limit`
naming `8200x201`; one that makes exactly 8192 works.

**ImagePipeline_Apply_Input_IsNeverModifiedOrDisposed**, **ImagePipeline_Apply_SameInputTwice_GivesIdenticalPixels**,
and **ImagePipeline_Parse_UnknownVerb_ThrowsArgumentException**: an empty list gives an independent copy, a failing
chain leaves the input usable, the same chain twice gives equal pixels, and a verb that does not exist or has no
operand is a defect of the caller.

**ImagePipeline_MapAnchors_CropTrimResizeFitPad_FollowTheirReports**,
**ImagePipeline_MapAnchors_Flip_MirrorsTheNamedAxis**, **ImagePipeline_MapAnchors_RightAngleRotate_IsAnExactMove**, and
**ImagePipeline_MapAnchors_ColorOnlyStepsAndNoSteps_KeepThePosition**: the arithmetic of the mapping from the reports of
each step on a 400 by 200 image: a crop of `20,10` and a trim of `7,3` subtract their origin, a resize and a fit scale
by the size ratio (`(100, 50)` becomes `(50, 100)` and `(25, 12.5)`), a pad adds `left` and `top`, the three flips
mirror the named axis, the right-angle rotations give `(150, 100)`, `(300, 150)`, and `(50, 300)` exactly, and
grayscale, grid, a deskew that did not correct, and an empty list leave the position (and the world point and name)
untouched.

**ImagePipeline_MapAnchors_StepsNotFollowed_LoseThePositionForGood** and
**ImagePipeline_MapAnchors_ManyAnchors_KeepsOrderAndInput**: a deskew that corrected the image and a step of unknown
name that changed the size give a `null` position that stays `null` through a later crop, a `null` position stays
`null`, and several anchors keep their order and names, are mapped each, and leave the input list unmodified; null
arguments throw.

**ImagePipeline_MapAnchors_FollowsAMarkedBlockInARealImage** and
**ImagePipeline_MapAnchors_RealReports_CarryTheFieldsTheMappingReads**: the mapping is checked against **real
pixels**: a 7 by 7 red block in a 100 by 60 white image is run through the real pipeline (nearest filters, white fill
and border) for each of three flips, a pad, two resizes, a fit, the three right angles, rotations by 30, -30, 45, 100,
and 215.5 degrees, and two chains of five steps, and the center of the red pixels of the result is within one pixel of
the mapped position of the block's center; the second scenario runs a trim, a pad, a flip, a rotate, and a resize
and requires that every step's real report gives a known position inside the final image, which pins the field names
the mapping reads.

**ImagePipeline_Apply_CropThenResize_DiffersFromResizeThenCrop**,
**ImagePipeline_Apply_RotateRecord_TurnsClockwiseAndReportsTheStep**, and
**ImagePipeline_Apply_PadRecord_UsesDefaultColorUnlessGiven** (`ImagePipelineApplyTests.cs`): the operation records are
applied directly, without any text: the order of a crop and a resize gives different pixels, a rotation record turns the
picture clockwise and the step is reported with its angle and size, and a pad record without a color takes the default
of the caller while one with a color keeps it.

**ImagePipeline_Apply_EmptyList_GivesIndependentCopyAndNeverTouchesInput** and
**ImagePipeline_Apply_CropOutsideImage_ThrowsViewerExceptionAndKeepsInput** (`ImagePipelineApplyTests.cs`): an empty
list gives a different surface with the same pixels, and a crop outside the image is a `ViewerException` with the code
`usage-error` that leaves the input unchanged.

**ImagePipeline_TryParseFilter_NamesAnyCase_RoundTripThroughFilterName** and
**ImagePipeline_MapAnchors_AfterCrop_SubtractsTheOrigin** (`ImagePipelineApplyTests.cs`): every filter name is accepted
in
any case and round-trips through `FilterName`, an unknown name is refused without an exception, and an anchor after a
crop loses the origin of the crop.

**ImagePipeline_Apply_InvalidOperationValue_ThrowsUsageError** (`ImagePipelineValidationTests.cs`): one row for each
kind of invalid value of a record built by hand: a size of 0 or less, a negative border side, an undefined filter or
flip axis, a rotation of NaN or infinity, a threshold, level, gamma, brightness, contrast, clip, tolerance, or grid
spacing outside its range, a black point not below the white point, and a crop region with a zero or negative size, a
negative or NaN origin, a percentage above 100, or the `default` region; each is a `usage-error` whose message starts
with the position and name of the operation and ends in a period, and whose hint is not empty.

**ImagePipeline_Apply_SizeBeyondMaxDimension_ThrowsSizeLimit** (`ImagePipelineValidationTests.cs`): a resize, a fit, and
a pad one pixel above 8192 are `size-limit`, and the message names 8192.

**ImagePipeline_Apply_InvalidOperationAfterValidOnes_FailsBeforeAnyWork** and
**ImagePipeline_Apply_NullOperationElement_ThrowsArgumentNullException** (`ImagePipelineValidationTests.cs`): an invert
followed by a resize to a width of 0 fails with the exact message `Operation 2 (resize): the width must be at least 1
pixel, not 0.` before any step runs, and the input is neither changed nor disposed; a null operation in the list throws
`ArgumentNullException` for the list and names the position.

**ImagePipeline_Apply_BoundaryValues_AreAccepted** (`ImagePipelineValidationTests.cs`): the smallest and the largest
valid value of every range (a size of 1, grid spacings of 8 and 4096, levels from 0 to 1 with a gamma of 0.1 and from
254 to 255 with a gamma of 10, brightness of 255 and -255, contrast of 100 and -100, clips of 0 and 20, tolerances of 0
and 255, every threshold, a pad of 0, rotations of -90, 450, and 1000000 degrees, a crop of the whole image in percent)
are applied, so the validation is not stricter than the command line.

**ImagePipeline_FilterNames_CannotBeChangedThroughACast** (`ImagePipelineApplyTests.cs`): the list of filter names is
neither an array nor a `List`, adding, replacing, removing, and clearing through `IList` throw `NotSupportedException`,
and the names and the lookups that use them are unchanged.

**ImagePipeline_MapPositions_CropTrimResizeFitPadFlip_FollowTheirReports**,
**ImagePipeline_MapPositions_RightAngleRotate_IsExact**, **ImagePipeline_MapPositions_RotateAndBack_EnclosesOnce**,
**ImagePipeline_MapPositions_ColorStepsKeep_UnfollowedStepsLose**, and
**ImagePipeline_MapPositions_ManyPositions_KeepsOrder** (`ImagePipelinePositionTests.cs`; the requirement
`CanvasNetViewer-Imaging-ImagePipeline-PositionMapping`): on a 400 by 200 image, a crop at (20, 10) moves the box to
(80, 40, 40, 20) and the pixel to (100, 50), a trim at (7, 3) moves the box to (93, 47), a resize to 200 by 400 makes it
(50, 100, 20, 40) with the pixel (60, 120), a fit into 100 by 50 makes it (25, 12.5, 10, 5), a pad of 10 left and 20 top
makes it (110, 70, 40, 20), and a horizontal flip makes it (260, 50, 40, 20) with the pixel (280, 60), the cropped
position keeping its data field and the same channel-name set; a quarter turn to 200 by 400 maps the pixel exactly to
(140, 120) and the box to (130, 100, 20, 40); a turn by 30 degrees and back on a 400 by 400 image gives the original box
and pixel within 1e-9, because the corners are enclosed once and not after each step; a grid step keeps the box, while
an applied deskew followed by a pad, and an unknown step that changed the width, lose the box and the pixel but keep the
id; and two positions mapped through a pad keep their order, the first pixel moved from (1, 1) to (6, 6) and the second
without a box, while a null list throws `ArgumentNullException`.
