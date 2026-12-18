### MontageCommand

#### Verification Approach

`MontageCommand` is verified with unit tests in `MontageCommandTests.cs` (the sheet geometry, the fit, the labels, the
result, and the errors) and `MontageCommandSourceTests.cs` (the pages of documents, mixed kinds, vector cells, models,
and notes). The command is run in-process: the tests create a `Context` (with `--json` when the JSON document is
wanted), call `Run`, and capture the console with the `ToolHost` helper; failures are asserted with the
`ToolHost.ExpectFailure` helper as the exception
the command lets escape (a `ViewerException` of the library or the tool's own `ToolException`). Inputs are generated in
a temporary directory: flat-colored PNG images, so that the color at a known
position of the sheet says which input is there, the presentation and the PDF of the test project, and the SVG and the
model fixtures. The sheet is decoded with the PNG codec and its pixels are examined at the positions that the layout
formulas give.

#### Test Environment

N/A - standard test environment. The tests belong to the "Sequential" collection because they redirect the console.

#### Acceptance Criteria

- All unit tests pass with zero failures.
- The command is registered under `montage` with the documented options, the shared ones being the render command's.
- The geometry of the sheet follows the layout formulas; the spacing, padding, and background are where the options put
  them; `contain` and `stretch` place the image of a cell as documented; labels add the strip and draw text in it, and
  the rest of the sheet is the same with and without labels.
- Documents contribute their chosen page or every page in order after the inputs that precede them; a single image
  ignores the page options; images, drawings, documents, and models can be mixed; vector cells are rendered at the cell
  size; the notes of the loader are listed with their input and page.
- The text line and the JSON document have the documented content.
- A sheet that is too large is refused before any input is opened; every mistake is an expected error that leaves no
  output; an output that is an input is refused.
- The same montage twice is identical.

#### Test Scenarios

**MontageCommand_Metadata_DeclaresNameSummaryUsageAndOptions**: the name, no alias, the summary, the usage line with
examples, every option declared once with a description (`--file-access` and `--allow-root` among them), and `-o` as
the alias of `--output`.

**MontageCommand_Run_TwoImages_WritesSheetWithBothCellsAndOneLine**: a red 8x6 and a blue 6x8 image make a 536x272 sheet
in two columns; the text line names the size, the number of images, and the columns; the middle of each cell has the
color of its image and the margin is white.

**MontageCommand_Run_ColumnsAndCell_SetGeometry** and **MontageCommand_Run_SpacingPaddingBackground_ArePlaced**: five
images in three columns of 32x24 cells with spacing 4 and padding 2 make a 108x56 sheet whose fifth cell is in the
second row at (38, 30); two red squares in 20x20 cells with spacing 6, padding 3, and the background `#336699` have red
at 3 to 22 and 29 to 48 and the background everywhere else.

**MontageCommand_Run_FitContainAndStretch_PlaceCellContent**: a 20x10 image in a 40x40 cell is 40x20 with white rows
above and below with `contain`, and fills every row with `stretch`.

**MontageCommand_Run_Labels_DrawLabelStripsAndWithoutThemNone**: with labels the sheet is 22 rows taller, every row
above the strip equals the sheet without labels, the strip below the cell has text pixels, and the sheet without labels
has only padding below its cells.

**MontageCommand_Run_Json_ListsSheetCellsAndOutput**: the top-level fields and the fields of the sheet and of a cell in
order, the geometry of two 64x64 labeled cells (152x102), the position of the second cell, its loaded size, the output
with its size on disk, and empty diagnostics.

**MontageCommand_Run_SheetTooLarge_ThrowsSizeLimitBeforeLoading**: three columns of 4000 pixels are `size-limit` even
though the second input is corrupt and would fail if it were opened, and no output exists.

**MontageCommand_Run_NoInputs_ThrowsUsageError**, **MontageCommand_Run_MissingOutput_ThrowsUsageError**,
**MontageCommand_Run_InvalidValues_ThrowUsageError**, and
**MontageCommand_Run_NullArguments_ThrowsArgumentNullException**: no input, no output (with a hint), `--columns` 0, 65,
and a word, `--cell` 8x8 and 100, a negative spacing and padding, an unknown fit, a background that is not opaque, a
quality of 0, and null arguments.

**MontageCommand_Run_OutputIsAnInput_ThrowsSameInputOutput** and
**MontageCommand_Run_NoClobberAndExistingOutput_ThrowsOutputExistsAndKeepsFile**: the output named as the first, a
middle, or the last of three inputs is `same-input-output` and the input is untouched; with `--no-clobber` an existing
output is kept, and without it the output is overwritten by a sheet.

**MontageCommand_Run_CorruptInput_ThrowsCorruptInputAndWritesNothing** and
**MontageCommand_Run_MissingInput_ThrowsInputNotFound**: a PNG cut after 30 bytes and a missing file are expected
errors, and no output or temporary file remains.

**MontageCommand_Run_SameInputsTwice_WriteIdenticalBytes**: two runs give the same JSON and the same sheet bytes.

**MontageCommand_Run_AllPages_AddsEveryPageInOrderAfterPrecedingInputs**: a PNG and the two-slide presentation with
`--all-pages` give three cells (the PNG, slide 1, slide 2) in two columns; the document cells name their page and page
count; slide 1 has its red left half and slide 2 its blue top half at the positions of their cells.

**MontageCommand_Run_PageOption_UsesThatPageOfEachDocument**, **MontageCommand_Run_PageAndAllPages_ThrowUsageError**,
**MontageCommand_Run_PageBeyondDocument_ThrowsPageOutOfRangeNamingTheFile**, and
**MontageCommand_Run_PageForSingleImage_IsIgnored**: `--page 2` gives page 2 of a presentation and of a PDF and no page
for a PNG; `--page` with `--all-pages` is a usage error; page 3 of a two-slide deck is `page-out-of-range` naming the
file and writing nothing; `--page 3` and `--dpi 300` with a PNG are ignored.

**MontageCommand_Run_MixedKinds_PngSvgPdfPptxScad_EachCellDrawn** and
**MontageCommand_Run_VectorCell_IsRenderedNativelyAtCellSize**: one input of each of five kinds gives five cells with
their formats, each with pixels other than the background; the SVG and the presentation are loaded at the 96x72 cell
size and the small PNG at its own size.

**MontageCommand_Run_ScadOptionsWithoutModel_ThrowsUsageError**: `--view` with only a PNG is a usage error, and with a
PNG and a model it is applied to the model.

**MontageCommand_Run_Diagnostics_AreListedWithTheirInputAndPage**,
**MontageCommand_Run_DiagnosticsInTextMode_AreWrittenToStandardError**, and
**MontageCommand_Run_AllPagesWithLabels_LabelsNamePages**: the skipped picture of slide 1 is listed with its input,
page, source `pptx`, and severity `unsupported`; without `--json` it is one `Unsupported: ...` line on standard error
that ends with `(<input>, page 1)` and exit code 0, and with `--json` standard error is empty; the labels are `a.png`,
`deck.pptx p1`, and `deck.pptx p2`.

**InputFragment_Montage_ExplodeLevelsWithFixedCamera_DifferButShareScale**,
**InputFragment_Montage_WithoutFixedCamera_FitsEachCell**, and
**InputFragment_Montage_CameraByCommandOrByFragment_DrawTheSameCells** (`InputFragmentTests.cs`): a model of three cubes
that move apart with `explode` is the input three times, `#def.explode=0`, `0.5` and `1`, each with
`def.$vpd=500&def.$vpt=[0,0,55]`, in three cells of 192 pixels without spacing or padding. The cells differ, the
bounds of the non-white pixels have the same width and the same bottom edge in every cell (one scale, the lowest cube
does not move) and the stack is taller in each cell than in the one before it, and the JSON cells list the same
`input` and the three fragments. Without the camera the cubes of the exploded cell are narrower than those of the
compact one (each cell is fitted). The camera given by `-D '$vpd=500' -D '$vpt=[0,0,55]'` and by the fragments draws
the same sheet, pixel for pixel.

**InputFragment_Montage_Labels_ShowTheFragment** and
**InputFragment_Montage_DocumentPage_LabelHasNoRedundantPageNumber**: the labels are `assembly.scad#def.explode=0` and
`assembly.scad#def.explode=1` (and the label strips under the two cells hold text and are drawn differently), and
`source.pdf#page=2` and `source.pdf p1` for a PDF named with and without a page fragment, with `page` 2 and 1.

**MontageCommand_Run_FileAccessRoots_CoverTheFolderOfEveryInput**: three drawings in three folders, the first two
linking a picture beside them and the third a picture in the folder above it, are composed with `--file-access roots`;
the JSON result has exactly one `image-access-denied` note, for the third input.

#### SVG Output Verification

The SVG output is verified in the system tests of `CanvasNetToolTests.MontageSvg.cs` (the tool run as a real process and
in process through the whole command line), in the JSON shape tests (`ToolJsonShapes.cs`, with the case `montage-svg`
that `EveryObjectShape_IsExercised` requires), and in `MontageCommandTests.cs` (the option table and the key order of a
cell) and `CommandsSubsystemTests.cs`.

**CanvasNetTool_MontageSvg_AsProcess_WritesVectorAndRasterCells**: a diagram, an equation, and a picture with
`-o sheet.svg --labels --json` give the same `sheet` object and the same cell positions and labels as the `.png` sheet,
the modes `vector`, `vector`, `raster` (every cell of the `.png` sheet is `raster`), an `outputs` entry with the format
`svg` and the size on disk, no diagnostics, and a file that is an SVG of the width of the sheet with one `image` element
and `text` elements.

**CanvasNetTool_MontageSvg_FormatOption_SelectsTheFormat**: `--format svg` writes SVG to `sheet.out` and the text line
ends with `(0 vector, 1 raster)`; `--format png` wins over the extension `.svg`; `--format nope` fails and writes
nothing.

**CanvasNetTool_MontageSvg_SheetOptions_AreMirrored**: `--columns`, `--cell`, `--spacing`, `--padding`, `--background`,
`--fit stretch`, `--labels`, and `--filter` give the same `sheet` object for both outputs, and the first element of the
SVG is a `rect` filled with the background.

**CommandsSubsystem_Montage_SvgOutput_WritesVectorSheetAndCountsTheModes**: through the default registry, a PNG and a
drawing with `-o sheet.svg` print `... (88x48 svg, N bytes): 2 images in 2 columns (1 vector, 1 raster)` and write an
SVG, while `compare` still refuses an `.svg` output.
