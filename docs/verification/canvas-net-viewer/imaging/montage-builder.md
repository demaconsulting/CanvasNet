### MontageBuilder

#### Verification Approach

`MontageBuilder` is verified with unit tests in `MontageBuilderTests.cs` in the Viewer test project. The tests write
small PNG files and the PDF of the fixture factory to a temporary directory, probe them, and call
`MontageBuilder.Execute` with a request of small cells; the expected layout is hand-computed (three cells of 32 pixels
in two columns with spacing and padding of 4). Nothing is mocked; the geometry and pixels of the sheet are verified with
the `ContactSheet` unit.

#### Test Environment

N/A - standard test environment; the tests write only to temporary directories that each test deletes.

#### Acceptance Criteria

- All unit tests pass with zero failures.
- The cells are placed row by row at the positions of the layout, and the file has the size of the layout.
- A label is the file name, and the page number for a document page; labels make the cells taller.
- A sheet larger than the maximum is `size-limit`, an output that is an input is `same-input-output`, and no inputs are
  a
  defect of the caller.
- The file-access policy of the request applies to every cell.
- An SVG sheet has the layout of the sheet of pixels, keeps the sources that can be written as SVG as vector with their
  text as text, writes every other source (and every source that cannot be spliced, with a warning) as a PNG picture
  with the pixels of the sheet of pixels, reports each cell as `vector` or `raster`, has unique ids, labels as escaped
  text where the pixel labels are, and stays within its limits; drawn by the SVG renderer it matches the sheet of pixels
  within the stated tolerances.

#### Test Scenarios

**MontageBuilder_Execute_ThreeImages_LaysOutRowByRowAndWritesTheSheet**: three images give 2 columns and 2 rows with the
width and height 76, the written file has that size, and the second cell is to the right of the first and the third is
below it.

**MontageBuilder_Execute_Labels_AreTheFileNames**: with labels the cells are labeled with the file names and the sheet
is taller than without labels.

**MontageBuilder_Execute_DocumentPage_IsLabeledWithThePageNumber**: the first page of the PDF is labeled `source.pdf p1`
and reports page 1 and input 0.

**MontageBuilder_Execute_SheetTooLarge_ThrowsSizeLimit**: 64 columns of 200 pixel cells are `size-limit` and no sheet is
written.

**MontageBuilder_Execute_OutputIsAnInput_ThrowsSameInputOutput**: a sheet whose path is an input is `same-input-output`.

**MontageBuilder_Execute_NoInputs_ThrowsArgumentException**: an empty list of inputs throws `ArgumentException`.

**MontageBuilder_Execute_ExplicitFormatAndExtensionlessOutput_WritesThatFormat** and
**MontageBuilder_Execute_NoFormatAndNoExtension_ThrowsUsageError**: with JPEG in the write options a sheet named `sheet`
is written as a JPEG (it starts with FF D8); without a format a sheet named `sheet` is a `usage-error` and nothing is
written.

**MontageBuilder_Build_FileAccess_AppliesToEveryCell**: with a picture and a model in the cells folder whose include
lies in the parent folder, a request with `FileAccess = UnderRoots(cells)` fails the sheet with `file-access-denied`
and writes nothing when the inputs are probed with that policy, inputs probed under the default policy are refused
with `usage-error`, and the default policy builds both cells.

**MontageBuilder_Execute_NullRequestMember_ThrowsArgumentNullException** and
**MontageBuilder_Execute_NullInfoElement_ThrowsArgumentNullException**: a request without the output, the sheet options,
or the write options throws `ArgumentNullException` that names the member; a missing input in the list throws it for
`infos` with the position; nothing is written.

**Operations_InputWithPageFragment_UseThePageAndTheLabel** (`InputSelectionTests.cs`): the montage of
`source.pdf#page=2` and `source.pdf` has the labels `source.pdf#page=2` (no page number after it) and `source.pdf p1`,
and the pages 2 and 1; a fragment page is the one cell of its input.

#### SVG Sheet Verification

The SVG sheet is verified in `MontageBuilderSvgTests.cs` (unit) and `MontageBuilderSvgParityTests.cs` (parity). The
tests copy fixtures of the Viewer test project (a Mermaid flow chart, a PlantUML sequence diagram, the MathML quadratic
formula, a Vega-Lite chart, an SVG drawing, a PDF, an OpenSCAD cube) and generated PNG files to a temporary directory,
call `MontageBuilder.Execute` for a `.png` and a `.svg` output of the same inputs and request, and read the SVG back
with `XDocument`. Nothing is mocked. The parity tests draw the SVG sheet with the SVG renderer and the bundled fonts
only (`UseSystemFonts = false`), decode the sheet of pixels, and compare the two cell by cell.

**MontageBuilder_Execute_SvgSheet_HasTheLayoutOfTheSheetOfPixels**: five inputs in two columns with labels give equal
`Layout`, cell positions, and labels for the two outputs; the root of the SVG is the size of the layout with a matching
`viewBox`; and the rectangle of every cell (the clip path of a spliced picture, the `image` element of a PNG cell) is
the image area of the layout (the drawing of the fourth cell, whose aspect ratio is not the cell's, is clipped to what
it shows inside its cell).

**MontageBuilder_Execute_SvgSheet_VectorInputs_StayVector**: a diagram, a sequence diagram, an equation, a chart, and a
drawing are all `vector`, the text of the file has no `data:image`, no `image` element, and more `text` elements than
labels.

**MontageBuilder_Execute_SvgSheet_RasterInputs_ArePngPicturesOfTheCell**: for `Contain` and `Stretch`, a picture, a PDF
page, and a model on a colored background are three `image` elements with a PNG link whose decoded size is the cell and
whose every pixel equals the pixel of the sheet of pixels at the cell; each is `raster`.

**MontageBuilder_Execute_PixelSheet_ReportsEveryCellAsRaster**,
**MontageBuilder_Execute_FormatSvg_WritesSvgWhateverTheExtension**, and
**MontageBuilder_Execute_SvgSheet_DocumentPage_IsLabeledAndRaster**: a sheet of pixels reports `raster` for a diagram
too; the format `Svg` of the write options writes SVG to a `sheet.out`; a document page of an SVG sheet is `raster`, is
labeled `... p1`, and its label is the one `text` of the sheet.

**MontageBuilder_Execute_SvgSheet_Labels_AreEscapedTextAtTheLabelPosition**: for a white and a black background, the
file `a&b'c.png` is `a&amp;b` in the text of the file and reads back as the name; the `text` has the `x` and `y` of
`ContactSheet.PlaceLabel`, `text-anchor` `middle`, size 14, the black or white fill, and the family chain that begins
with Liberation Sans and ends with `sans-serif`; the cell has the name as the `title`.
**MontageBuilder_Execute_SvgSheet_Labels_AreCutToTheCellAndAbsentWithoutLabels**: a long name is cut with `...` and a
sheet without labels has no `text`.

**MontageBuilder_Execute_SvgSheet_TwoCopiesOfOneDiagram_HaveUniqueIds**: two cells of one diagram and two of one chart
have no id used twice, ids with the prefixes `cell1-`, `cell2-`, and `cell4-`, and every `url(#...)` finds an id.

**MontageBuilder_Execute_SvgSheet_LinkingDrawing_IsSelfContainedOrFallsBack**: a drawing that links a diagram and a PNG
is `vector` with neither link left in the file; a drawing that links a missing file is `raster` with the warning
`svg-montage-vector-fallback`.

**MontageBuilder_Execute_SvgSheet_OverTheOutputLimit_FailsWithSizeLimitAndWritesNothing**: limits of 500 bytes for a
diagram, 50 for a picture, and 330 for a picture with a label are `size-limit` (the first names its limit), a limit of 0
is an `ArgumentOutOfRangeException`, and no output or temporary file remains.
**MontageBuilder_Execute_SvgSheet_RasterCellsOverTheElementLimit_FailSizeLimitAndWriteNothing**: with the element limit
lowered to 12 (17 with labels) five raster cells fill it exactly (12 or 17 elements read back) and a sixth is
`size-limit` naming the limit, with nothing written.
**MontageBuilder_Execute_SvgSheet_PictureOverTheDocumentBudget_IsWrittenAndReadBack**: a cell of noise whose data URI is
about 7.7 million characters is written (the file is over 5,000,000 bytes) and read and drawn by the codec.
**MontageBuilder_Execute_SvgSheet_ContentOverTheDocumentBudget_FailsSizeLimitAndWritesNothing**: two drawings of about 3
million characters of ids each fail the second cell with `size-limit` naming 5000000 characters that are not embedded
image data, although the limit of the request is 64 MiB, and nothing is written. **SvgReadBudget** is verified by
`SvgReadBudgetTests.cs`: the characters of embedded image data are those of the data URIs of `image` (as written, white
space included) and `feImage` (trimmed) elements at any depth and of no other link (and equal to
`SvgPictureSplicer.Measure(...).DataCharacters`), and `Violation` accepts each budget at its limit and names the one
that is over. **MontageBuilder_Execute_SvgSheet_PictureThatIsTooDeep_FallsBackToPng**: a drawing of 97 nested groups is
`raster` with the warning (naming the file and the depth) and a PNG picture, while the next drawing stays `vector` with
no note. **MontageBuilder_Execute_SvgSheet_OutputIsAnInputOrExists_IsRefused**: an SVG sheet whose path is an input is
`same-input-output`, an existing output with no-clobber is `output-exists` and is kept.
**MontageBuilder_Execute_SvgSheet_Strict_FailsOnLossInADrawingOrALinkedDrawing**: a drawing with an unknown element is a
`vector` cell with the note `svg-unknown-element` without `Strict`, and `unsupported-feature` with it, as is a drawing
that links it; nothing is written. **MontageBuilder_Execute_SvgSheet_RootTransform_IsDrawnAsOnPixels**: a drawing whose
root has `transform="translate(24 12)"` is a `vector` cell whose square is shifted as in the sheet of pixels, and the
two agree.

**MontageBuilder_Execute_SvgSheet_DrawnBySvgRenderer_MatchesTheSheetOfPixels**: the parity theory, with 15 inputs (every
diagram fixture of the flatten parity harness, the equation, the chart, the drawing, and a PNG) in cells of 200x150,
120x200, and 180x180 over a background that is not white: every case draws ink in both pictures; no pixel of a cell of a
diagram, chart, or drawing differs by more than 64 levels and at most 0.6% by more than 16 (the worst measured is
0.31%); an equation has at most 2.5% of its pixels over 64 levels (the worst is 1.16%); a PNG cell and every label do
not differ at all; and everything outside the cells is the background.
**MontageBuilder_Execute_SvgSheet_PngCell_DrawnBySvgRenderer_IsThePixelsOfTheSheet**: a PNG cell drawn by the SVG
renderer equals the pixels of the sheet within 2 levels for both fits.
**MontageBuilder_SvgParityHarness_DetectsACellShiftedByOnePixel**: moving the cell of a diagram by one pixel is outside
both tolerances.

**Imaging_Montage_SvgSheetKeepsVectorInputs_AndWritesOneSvg** (`ImagingSubsystemTests.cs`): a drawing, a PDF page, and a
PNG give an SVG sheet with the layout of the sheet of pixels, the modes `vector`, `raster`, `raster`, and two PNG
pictures.
