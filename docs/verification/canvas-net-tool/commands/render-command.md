### RenderCommand

#### Verification Approach

`RenderCommand` is verified with unit tests in `RenderCommandTests.cs`, `RenderCommandDocumentTests.cs` (pages,
resolution, and strict mode of the documents), `RenderCommandScadTests.cs` (the views and options of an OpenSCAD
model), `RenderCommandVegaLiteTests.cs` (the Vega-Lite charts), `RenderCommandMermaidTests.cs` (the Mermaid diagrams,
the `--theme` option, and the theme of `inspect`), `RenderCommandPlantUmlTests.cs` (the PlantUML diagrams),
`RenderCommandTexTests.cs` (the TeX math equations: the picture, the display that the delimiters and the fragment
choose, the SVG output, and the errors), `RenderCommandMathMlTests.cs` (the MathML equations: the natural size, the
scale, the background, the display
fragment, the refused options, strict mode, and an equation an SVG drawing links), `RenderCommandPositionTests.cs`
(the `--positions` option, the
`positions` array of the JSON result, and its refusal by `inspect`), and `RenderCommandPipelineTests.cs` (the image
pipeline options and the verb commands). The command is run
 in-process: the tests
create a `Context` (with `--json` when the JSON document is wanted), call `Run`, and capture the console with the
`ToolHost` helper; failures are asserted as the exception the command lets escape (the `ToolHost.ExpectFailure` helper
accepts a
`ViewerException` of the library or the tool's own `ToolException`, and returns the stable code and hint; the registry
would record the command name on it). Inputs are generated in a temporary directory (rasters with the codecs, an EXIF
segment injected
into a JPEG, a PNG that declares an oversized image, the PDF, presentation, and drawing that the shared test support
writes (`FixtureFactory`, which lives in the Viewer test project and is linked into this one), and
the models and charts the tests write as text) plus the original SVG, model, and chart fixtures, and the outputs are
decoded with the
codecs and compared with the generated pixels.

#### Test Environment

N/A - standard test environment. The tests belong to the "Sequential" collection because they redirect the console.

#### Acceptance Criteria

- All unit tests pass with zero failures.
- The command is registered as `render` and `convert` with the documented options.
- The text line and the JSON document have the documented content.
- Sizes, background, quality, format, orientation, and overwrite options take effect; contradictory or malformed
  options are usage errors and write nothing.
- The chosen page, or every page, of a document is rendered at the resolution given; every output is checked before
  any page is written; unsupported features are reported or, with strict mode, refused.
- An output problem is reported before the input is decoded; a bad input is an expected error and leaves no output.
- A model is rendered from the view chosen (a view that is not chosen is the library's to pick: iso for a model with 3D
  objects, top for a model that is entirely 2D, or the view the model sets itself, which the operation reports as
  `custom` unless its angles match a named view), with its variables, time, default color, and triangle limit; the
  options
  and the operation, diagnostics, and echo are in the result; a model option for another kind of input, an unknown
  view, and a malformed value are usage errors; an exceeded limit, a syntax error, and a strict-mode unsupported
  feature are expected errors and leave no output.
- A chart is rendered at its laid-out size or the size asked for, over its own background or the one given, with no
  option
  of its own; the operation, the natural size, and the diagnostics are in the result; an unsupported feature is a note
  or,
  in strict mode, an error; an invalid chart is a `vega-lite-error`; a page other than 1 and a model option are
  errors; no
  failure leaves an output.
- An equation is rendered at its natural size (a 16 pixel font size) over white, laid out again at `--scale`, drawn
  into the box `--width` asks for, transparent with `--background transparent`, and in inline display with the
  `display=inline` fragment; the operation, the natural size, the fragment, and the diagnostics are in the result; an
  element outside MathML Core is a located note or, in strict mode, an error that leaves no output; `--theme` and
  `--positions` are usage errors; an SVG drawing draws a linked equation at its placement and `flatten` replaces the
  link with a PNG of the placement size.
- A diagram (a flowchart, a sequence diagram, a class diagram, a state diagram, an entity relationship diagram, a pie
  chart, a gantt chart, a mindmap, a packet diagram, or a git graph) is
  rendered at the size Mermaid lays it out at over
  white, in the theme `--theme` names (the theme
  fragment of the input wins over the option, and a theme the text sets wins over both), with the operation, the natural
  size, and the diagnostics in the result; a type that is not drawn is the diagnostic `mermaid-diagram-unsupported`
  or, in strict mode, an error; invalid text is a `mermaid-error` with a hint; a theme that does not exist and
  `--theme` for another kind of input (`render` and `inspect`) are usage errors; no failure leaves an output.
- The pipeline operations are applied in the order written, after the source sizing and before the output is written,
  and each is reported with its parameters and result size; a failing operation writes nothing and leaves an
  existing output untouched; a vector source is not scaled twice; the border color default follows the background.
- Each verb command writes exactly the file of the equivalent render invocation, accepts every render option, applies
  options after its own operation, reports itself as the command, and reports a missing, extra, or malformed operand
  as a usage error.
- `--positions` of a diagram or a chart with `--json` adds the documented `positions` array and `positionsTruncated`
  after the other fields, in the pixels of the written image; a malformed selector, a missing `--json`, and another kind
  of input are usage errors; a selector that matches nothing is a warning, or with strict mode the error
  `positions-unmatched` with no output; without `--positions` the result is unchanged, and `inspect` does not take it.

#### Test Scenarios

**RenderCommand_Metadata_DescribesCommandAndOptions** and **RenderCommand_DefaultRegistry_RegistersRenderAndConvert**:
the name, the alias, the summary, the usage line with examples, the forty-four options in order (the short alias `-o`),
every option with a description and a value name exactly when it takes a value; the default registry resolves both
names to the one command.

**RenderCommand_ReadSourceOptions_SameAsBefore**: the source options read from an empty command line are the defaults
(page 1, no resolution, scale, size, or background, automatic orientation, not strict, the automatic filter, no model
options); a command line with a page, resolution, scale, background with alpha, `--no-auto-orient`, `--strict`, a
filter,
and a view gives exactly those settings; `--size` gives the width and height; `--size` with `--scale` and a width of 0
are usage errors, as they always were; without a file-access option the policy is `FileAccessPolicy.AllowAll`.

**RenderCommand_Run_PngToPng_WritesFileAndTextLine**: a PNG rendered to a PNG writes the same pixels and the one-line
text result.

**RenderCommand_Run_Json_HasDocumentedShape** and **RenderCommand_Run_SvgJson_ListsRenderAndFlattenOperations**: the
JSON document has the envelope, the tool, the input with its natural size, the operations (none for a PNG to BMP; the
render at 50x40 and the flatten over `#FFFFFF` for an SVG at width 50, as exact text), the output with its size and
byte count, and empty diagnostics and echo.

**RenderCommand_Run_TransparentToJpeg_FlattensOverBackground** and
**RenderCommand_Run_BackgroundTransparent_KeepsAlpha**: a JPEG of a transparent image is flattened over white or a
given color and reports the flatten; an SVG is white by default and keeps its alpha with a transparent background.

**RenderCommand_Run_SizeOption_ResizesRaster**, **RenderCommand_Run_WidthAndHeightWithEquals_AreExact**,
**RenderCommand_Run_InvalidSizeOrBackground_ThrowsUsageError**, and
**RenderCommand_Run_SizeBeyondMaximum_ThrowsSizeLimit**:
scale, width, height, and size resize; both sides and the `--name=value` form are exact; every contradictory
combination, zero, negative, and non-numeric values, a malformed size, and a bad color are usage errors that write no
output; sizes beyond 8192 are `size-limit`.

**RenderCommand_Run_Quality_ChangesJpegSizeAndIsValidated** and **RenderCommand_Run_FormatOption_OverridesExtension**: a
higher quality gives a larger JPEG; 0, 101, and a word are usage errors; the format option overrides the extension and
an unknown format, an unknown extension, and no extension are usage errors reported before the input is read.

**RenderCommand_Run_ExistingOutput_OverwrittenUnlessNoClobber**,
**RenderCommand_Run_OutputProblemWithHugeInput_ReportsOutputProblemFirst**,
**RenderCommand_Run_OutputIsInput_ThrowsSameInputOutput**,
and **RenderCommand_Run_OutputInNewDirectory_CreatesDirectory**: no-clobber refuses and keeps the file, the default
overwrites; with an oversized input and an existing output, the output problem is the one reported; the input as the
output is refused and untouched; a missing directory is created.

**RenderCommand_Run_JpegWithExif_AutoOrientUnlessDisabled**: a JPEG with the orientation 6 is written 8x12 with the
`auto-orient` operation reported, and 12x8 with `--no-auto-orient`.

**RenderCommand_Run_BadInput_ThrowsToolExceptionAndWritesNothing**,
**RenderCommand_Run_TruncatedDocument_ThrowsCorruptInputAndWritesNothing**,
**RenderCommand_Run_CommandLineMistakes_ThrowUsageError**, and
**RenderCommand_Run_NullArguments_ThrowsArgumentNullException**:
a missing file, a truncated PNG, a text file, and a directory are `input-not-found`, `corrupt-input`,
`unsupported-format`, and `input-unreadable` with no output; a PDF cut after 40 bytes (inside its header and first
objects, which PdfKit cannot repair; a longer PDF cut is repaired and still renders), and a presentation and a drawing
cut after 300 bytes, are `corrupt-input` with no output; a missing output, a missing or second input, an unknown
option with a suggestion, a flag with a value, and a missing value are usage errors; null arguments throw.

**RenderCommand_Run_MalformedSvg_ReportsTheLineAndColumn**: an SVG with `<!-- a -- b -->` on line 2 fails with
`corrupt-input` and writes no output; the text error names `(line 2, column 10)` and says that `--` is not allowed
inside an XML comment, and the JSON `error.message` names the same location.

**RenderCommand_Run_DocumentDefaults_WritesFirstPage** and
**RenderCommand_Run_DocumentJson_DescribesPageAndOperations**:
each document renders page 1 at its size at 96 dpi with a text line that ends with `page 1`; the JSON for page 2 of the
PDF at 120 dpi has the page, the page count, the natural size, the `render` operation (page, dpi, width, background),
the page in the output, and no diagnostics. **RenderCommand_Run_RasterJson_HasNoPageFields**: a PNG's result has no
`page` or `pageCount`.

**RenderCommand_Run_AllPagesWithPlaceholder_WritesOneFilePerPage**,
**RenderCommand_Run_AllPagesToDirectory_NamesFilesAfterInputAndPage**,
**RenderCommand_Run_AllPagesWithoutPlaceholder_ThrowsUsageError**,
**RenderCommand_Run_AllPagesOfSingleImage_WritesTheOutputAsGiven**,
**RenderCommand_Run_PlaceholderWithPage_IsReplacedByThatPage**,
**RenderCommand_Run_AllPagesWithOneExistingOutputAndNoClobber_WritesNothing**, and
**RenderCommand_Run_BadPageOptions_ThrowExpectedErrors**: every page is written to `page-{page}.png` in a new
directory with its own size and colors and the JSON lists both outputs and a page on every operation; an existing
directory and a new one named with a trailing separator receive `source-1` and `source-2` with the format's
extension; an output without `{page}` for two pages is a usage error with a hint and no file; a PNG accepts
`--all-pages` and is written as given; `{page}` is replaced for `--page 2` too; an existing second output with
`--no-clobber` is `output-exists` before page 1 is written and is left unchanged; page 3 is `page-out-of-range`,
`--page` with `--all-pages`, page 0, and `first` are usage errors.

**RenderCommand_Run_AllPagesWithLaterPageFailure_LeavesOutputsUntouched**,
**RenderCommand_Run_AllPagesWithLaterPageFailureToNewFolder_WritesNoFile**, and
**RenderCommand_Run_AllPagesSucceeding_PublishesAllAndReplacesExisting**: a crop that is inside page 1 but outside
page 2 fails the run with a `usage-error` after page 1 was encoded (a render failure, so no target is touched); the
existing page 1 output keeps its content, no
other file (and no temporary file) is in the folder, and a new folder holds no file; when every page succeeds both
outputs are published (an existing one replaced) as complete images and no temporary file remains. A failure of the
final
per-target move is covered by **ImageWriter_PublishAll_FailureOnStep_RestoresEverything** (see the ImageWriter
verification).

**RenderCommand_Run_DpiAndSizeOptions_SizeThePage** and
**RenderCommand_Run_TransparentBackground_KeepsAlphaInPngAndFlattensJpeg**: `--dpi 192`, `--width 96`, `--scale 0.5`,
and `--size 200x200` (fitted and centered over a green background) give the documented sizes and pixels; a
fractional resolution for a drawing and a resolution of 0 are usage errors, one above 2400 is a usage error, and a
page that would exceed 8192 pixels is `size-limit`; a transparent background keeps the alpha of the PNG and is
flattened for the JPEG.

**RenderCommand_Run_UnsupportedFeature_IsReportedOrFailsWhenStrict**: a presentation with an EMF picture and a
drawing with an unknown geometry row produce one diagnostic each (source, `unsupported`, a code that starts with the
format, page 1, a message) and, with `--strict`, an `unsupported-feature` error and no file.

**RenderCommand_Run_DocumentDiagnosticsInTextMode_NameTheInputAndPage**: the same presentation and drawing rendered
without `--json` give exit code 0 and one `Unsupported: <format>-...` line on standard error that ends with
`(<input>, page 1)`.

**RenderCommand_Run_AllPagesTwice_WritesIdenticalBytes**: every page of each document rendered twice to PNG and JPEG
gives identical bytes.

**RenderCommand_Run_ScadDefaults_Writes800SquareImage**, **RenderCommand_Run_EachView_WritesItsOwnImage**, and
**RenderCommand_Run_ViewAzimuthElevationProjection_AreReportedInTheOperation**: the model fixture renders to an
800x800 PNG with the one-line text result (no page), white in the corner and covered in the middle; a model that looks
different from every side renders from each of the seven views to seven different files; `--view=TOP` (the equals form,
in capitals) with `--azimuth 30`, `--elevation=-20` (a negative value after an equals sign), and `--projection
perspective` is reported as the `render` operation with the view `top`, the angles 30 and -20, the projection, the
size, and `#FFFFFF`, and without `defines`.

**RenderCommand_Run_ViewDefaultsDependOnTheDimensionsOfTheModel** (a theory of seven cases): with a 20 by 10 square
(entirely 2D) and a 20 by 10 by 5 cube, the `render` operation reports what the library drew. No view option on the
square gives `top`, azimuth 0, elevation 90, `orthographic`; `--view iso` on the square gives `iso`, 45, and
35.264389682754654 (so `--view iso` is an explicit view); `--view front` gives `front`, 0, 0; `--azimuth 30` gives
`iso`, 30, 35.264389682754654; `--elevation 20` gives `iso`, 45, 20; `--projection perspective` alone on the square
still gives `top`, 0, 90 and reports `perspective`; no view option on the cube gives `iso`, 45, 35.264389682754654,
`orthographic` (unchanged for a model with 3D objects).

**RenderCommand_Run_FlatModelWithoutView_IsDrawnFlatFromTheTop**: a centered 20 by 20 square rendered at 40x40 with no
view option has the exact flat gray (180, 180, 180, 255) at the center pixel, and its file differs from the file of the
same model rendered with `--view iso`.

**RenderCommand_Run_ModelSettingTheViewport_IsReportedAsACustomView** and
**RenderCommand_Run_ViewOption_WinsOverTheModelViewport**: a model that assigns `$vpr = [60, 0, 30]` and draws a cube is
reported with the view `custom`, azimuth 30, and elevation 30 when no view option is given; with `--view right` the
operation reports `right`, 90, and 0, because an option on the command line wins over the model's own viewport.

**RenderCommand_Run_Defines_ChangeTheImageAndAreReported** and
**RenderCommand_Run_TimeDefaultColorAndMaxTriangles_AreReported**: `-D width=5`, `--define width=40`, and the attached
form `-Dlabel=a b` give a different picture from the default, and the operation lists `label="a b"` and `width=40` (the
later definition of a name wins, one entry per name, in name order); `--time 0.5`, `--default-color #336699`, and
`--max-triangles 100000` are reported with their values.

**RenderCommand_Run_ScadDiagnosticsAndEcho_AreInTheJsonResult**,
**RenderCommand_Run_StrictWithUnsupportedFeature_FailsWithoutOutput**, and
**RenderCommand_Run_MaxTrianglesExceeded_FailsWithBudgetExceeded**: the JSON result of a model that echoes, warns, and
uses `surface` has the echo line and two diagnostics (source `scad`; severity `warning` with code `scad-warning`, then
`unsupported` with `scad-module-surface`; no page); with `--strict` the same model is an `unsupported-feature` error and
no file; `--max-triangles 1` is a `budget-exceeded` error of one line with the limit and a hint that names the option,
and no file.

**RenderCommand_Run_ScadDiagnosticsAndEcho_AreWrittenToStandardErrorInTextMode**: the same model without `--json`
writes the result line to standard output and exactly three lines to standard error (`ECHO: "hello"`, then a
`Warning: scad-warning: ...` line, then an `Unsupported: scad-module-surface: ...` line) with exit code 0; with
`--silent` nothing is written at all; with `--json` standard error is empty.

**RenderCommand_Run_ScadSizeOptions_FollowTheNaturalSize**,
**RenderCommand_Run_ScadBackground_IsAppliedAndFlattenedForJpeg**,
**RenderCommand_Run_ScadToEachOutputFormat_WritesDecodableFile**, and
**RenderCommand_Run_ScadTwice_WritesIdenticalBytes**:
a scale of 0.25, a width of 100, a height of 60, and `--size 90x50` give 200x200, 100x100, 60x60, and 90x50; a blue
background fills the corner, a transparent one leaves a PNG clear there and gives a white corner in a JPEG that
reports the flatten after the render; the model is written as PNG, JPEG, BMP, and TIFF with the model in the middle;
two runs with a view, a perspective projection, and a definition give identical bytes.

**RenderCommand_Run_BadModelOption_ThrowsUsageError**, **RenderCommand_Run_UnknownView_ListsTheViews**,
**RenderCommand_Run_ModelOptionOnAnotherKind_ThrowsUsageError**,
**RenderCommand_Run_PageTwoOfAModel_ThrowsPageOutOfRange**,
and **RenderCommand_Run_ModelWithSyntaxError_ThrowsScadError**: an unknown view or projection, an azimuth or time that
is not a number, an elevation of 95, -91, or `up`, a time of 1e12, a bad color, a triangle limit of 0, `many`, or three
billion, a definition without `=`, with a name that starts with a digit, or with a vector value that is cut short are
usage errors that
mention the option and write nothing; the unknown view names the views in its hint; `-D x=1` with a PNG, an SVG, and a
PDF is a usage error that names the kind; page 2 of a model is `page-out-of-range`; a model with a syntax error is a
`scad-error` that names the line and leaves no output.

**RenderCommand_Run_SvgEmbeddingModelChartAndPicture_DrawsAllAndListsEmbeds** (`RenderCommandSvgEmbedTests.cs`): a
120 by 80
red diagram that embeds the model fixture, the chart fixture, and a green PNG beside it renders with exit code 0, no
diagnostics, and three `embed` operations (`href` and `format`: `scad`, `vega-lite`, `png`) in document order; the chart
placement is white, the picture is green, and the rest of the diagram is red.

**RenderCommand_Run_SvgEmbeddingOutsideFolder_IsDrawnUnderTheDefaultPolicy**,
**RenderCommand_Run_SvgEmbeddingMissingFile_WritesWarningLineToStandardError**,
**RenderCommand_Run_SvgEmbeddingStrictUnresolved_FailsWithUnsupportedFeature**, and
**RenderCommand_Run_SvgEmbeddingModelWithUnsupportedFeature_IsNoteThenStrictError**: under the default file-access
policy a valid picture above the folder of the SVG named with `../` is drawn (green in the output), with exit code 0, no
diagnostic in the JSON result, and nothing on standard error; without `--json` a missing file is one
`Warning: svg-image-unresolved: image 'missing.png' was not drawn` line on standard error; with `--strict` an `https`
reference is exit code 1 with `unsupported-feature` and no file; an embedded model that uses `offset` gives the
`scad-module-offset` note with the message starting `part.scad:`, and `unsupported-feature` and no file with `--strict`.

**RenderCommand_Run_SvgEmbeddingOutsideFolder_WarnsAndDrawsTheRest**: the same diagram with the picture named `../`,
rendered with `--file-access roots --allow-root <site>` and again with `--file-access roots` alone (the default
folders): exit code 0, one `image-access-denied` warning with the source `svg` in the JSON result (no `fileAccess`
member in the document) and nothing on standard error, one `Warning: image-access-denied:` line on standard error
without `--json`, and the picture is not drawn (red in the output) in both runs.

**RenderCommand_Run_SvgEmbeddingBrokenModel_FailsWithScadErrorNamingBothFiles** and
**RenderCommand_Run_SvgWithoutEmbeddedFiles_IsUnchangedAndStrictSafe**: an embedded model with a syntax error is exit
code
1 with `scad-error`, a message that names `diagram.svg` and `broken.scad`, and no file; the SVG fixture renders with
`--strict` with no diagnostics and no `embed` operation.

**RenderCommand_Run_SvgEmbeddingTooLargePicture_WarnsWithTooLargeCodeAndDrawsTheRest** and
**RenderCommand_Run_SvgEmbeddingStrictTooLargePicture_FailsWithUnsupportedFeature**: a 33-byte PNG that only declares
9000 by 9000 pixels, placed in 20 by 20 beside a normal green picture, is exit code 0 with the one warning
`svg-image-too-large` (source `svg`, severity `warning`, the message naming `huge.png`), the normal picture drawn and
the placement of the huge one red; with `--strict` it is exit code 1 with `unsupported-feature`, a message naming
`huge.png`, a hint naming `svg-image-too-large`, and no file.

**RenderCommand_Run_SvgEmbeddingHrefWithQuery_DrawsTheFile**: `logo.png?v=2` draws the green picture
with `--strict` and no diagnostics, and the `embed` operation lists the link as written (before the fragment support the
test also linked `#top`; a fragment on a raster is now an `image-fragment-unknown-parameter` warning).

**RenderCommand_Run_SvgEmbeddingPageFragments_DrawsTheChosenPages**: `report.pdf#page=2`, `deck.pptx#slide=2`, and
`drawing.vsdx#page=2` side by side render with `--strict`, no diagnostics, the three links as written in the `embed`
operations, and the pixels of page 2 of each document of the shared fixtures.

**RenderCommand_Run_SvgEmbeddingPageBeyondTheLast_IsUnsupportedNoteAndDrawsTheRest**,
**RenderCommand_Run_SvgEmbeddingStrictPageProblem_FailsWithUnsupportedFeature**, and
**RenderCommand_Run_SvgEmbeddingUnknownAndDuplicateParameters_AreWarningsEvenWhenStrict**: `#page=9` of a 2-page PDF is
exit code 0 with one `image-page-out-of-range` diagnostic (severity `unsupported`, the message `page 9 does not exist`)
and the rest of the diagram drawn; with `--strict`, `#page=9` and `#page=zero` are exit code 1 with
`unsupported-feature`,
a message naming the link, a hint naming the code, and no file; `logo.png#top` and `#page=1&amp;page=2` are one warning
each (`image-fragment-unknown-parameter`, `image-fragment-duplicate-parameter`) and `--strict` still succeeds.

**RenderCommand_Run_ScadWarning_WritesDetailAndLocation**,
**RenderCommand_Run_ScadUnsupportedFeature_WritesLocationWithoutDetail**,
**RenderCommand_Run_VegaLiteWarning_WritesDetail**,
**RenderCommand_Run_VegaLiteFieldWithoutType_StrictReportsInfoNote**,
**RenderCommand_Run_SvgEmbeddingNotes_WriteOriginAndOnlyWhatIsKnown**,
and **RenderCommand_Run_PlainNote_HasNoExtraMembers** (`RenderCommandDiagnosticDetailTests.cs`): a malformed anchor is a
`scad-warning` with `detail` `scad-anchor-invalid` and a `location` of the model file and line 2; an unsupported
`offset`
has a location and no detail; an unknown chart property has `detail` `vl-unknown-property`; a chart field without a
type rendered with `--strict` succeeds (exit code 0) with one diagnostic of severity `info`, code `vega-lite-info`,
`detail` `vl-type-inferred`, and the location pointer `/encoding/x`, and without `--json` writes it as a line that
starts with `Info: vega-lite-info: `; for an SVG file that embeds
a model with a bad anchor, a nested SVG file with a missing picture, and a missing picture of its own, the model note
has
the detail, the location, and the origin `["part.scad"]`, the nested note the origin `["inner.svg"]`, and the note of
the
SVG file's own link no extra member; a note without extras has exactly `source`, `severity`, `code`, and `message`.

**InspectCommand_Run_ScadWarning_WritesDetailAndLocation**, **CompareCommand_Run_ScadWarning_WritesDetailAndLocation**,
and **MontageCommand_Run_ScadWarning_WritesDetailAndLocation** (`RenderCommandDiagnosticDetailTests.cs`): the
`inspect colors` command on a model with a malformed anchor, the `compare` command of that model against a plain
`cube(5);`, and the `montage` command with that model as its one cell each succeed with exactly one diagnostic in the
JSON result, with the `detail` `scad-anchor-invalid` and the `location` line 2, so every command writes the same extra
members for the notes of the files it reads.

**RenderCommand_Run_VegaLite_WritesPngAndReportsFormat**: the two-bar chart renders to a PNG whose size is the natural
size in the JSON result, which names the `vega-lite` format and has one `render` operation with the `UTC` time zone
and no
diagnostics; the corner is white and a point of the second bar, computed from the layout, has the default mark color.

**RenderCommand_Run_VegaLiteSizeOptions_FollowTheNaturalSize**,
**RenderCommand_Run_VegaLiteToEachOutputFormat_WritesDecodableFile**, and
**RenderCommand_Run_VegaLiteTwice_WritesIdenticalBytes**: a scale of 2, a width of 100, and `--size 90x50` give twice
the
natural size, a height that keeps the aspect ratio, and 90x50; the chart is written as PNG, JPEG, BMP, and TIFF (a
transparent
background leaves the corner clear in the formats that keep it and white in the JPEG); two runs with a scale of 1.5 give
identical bytes.

**RenderCommand_Run_VegaLiteDiagnosticsAndStrict_AreReportedOrFail** and
**RenderCommand_Run_VegaLiteError_UsesStableErrorCode**: a chart with an unknown property and a `geoshape` mark with a
`longitude` channel has three
diagnostics in the JSON result (source `vega-lite`; the `vega-lite-warning` warning, then the `vl-mark-geoshape` and
`vl-channel-geo` unsupported notes, with no page); with `--strict` it is an `unsupported-feature` error and no file; a
malformed chart is a `vega-lite-error` of one line that names the file, and plain Vega named like a chart is a
`vega-lite-error` with exit code 1 and the code in the failure document, through the entry point, with no output.

**RenderCommand_Run_VegaLiteDiagnostics_AreWrittenToStandardErrorInTextMode**: a line chart with a `shape` channel
and an unknown property, rendered without `--json` through the entry point, writes the result line to standard output
and a `Warning: vega-lite-warning: ...` line and an `Unsupported: vl-channel-shape: ...` line to standard error with
exit code 0; with `--silent` nothing is written; with `--json` standard error is empty and the JSON result lists
`vl-channel-shape`.

**RenderCommand_Run_VegaLiteWithPageTwoOrModelOption_Fails** and **RenderCommand_Usage_NamesVegaLite**: page 2 of a
chart is
`page-out-of-range`; `-D x=1` with a chart is a usage error that names the kind; the usage text names Vega-Lite
charts and has
a chart example, and says that the local CSV, TSV, DSV (`format.delimiter`), and JSON data files of a chart are read
relative to the folder of the specification, that delimited text is not type-inferred unless `format.parse` is `"auto"`,
that a missing file is an error, that
there is no data-folder option, and that nothing is read from the network.

**RenderCommand_Run_VegaLiteLocalDataResolvesRelativeToSpecFolder**: a chart whose rows are in a CSV file in a sub
folder
beside its specification renders, whatever the current directory is, to the same PNG bytes as the chart with the rows
inline; a chart that names a missing file is a one-line `vega-lite-error` ("was not found") and writes no output; a
chart
with a remote URL renders with the `vl-data-remote-url` diagnostic in the JSON result and nothing fetched, and with
`--strict` is an `unsupported-feature` error with no output; and `--data-dir` is a `usage-error`, because the command
has
no option for another data folder.

**RenderCommand_Usage_DescribesModelOptionsAndIncludeRule**: the help of the command lists the nine model options (and
`-D`), the 800x800 default size, the rule that include and use directives are read relative to the file that names
them, and that `--file-access` (with `canvasnet help files`) confines the files a document references.

**RenderCommand_Help_ListsPipelineOptionsAndVerbs**: the help of `render` lists the pipeline options (the nine of the
geometry pipeline and the thirteen photo options and settings), and the
registry lists each verb in the command list, has a usage line for it, and resolves its name in any case.

**RenderCommand_Run_PhotoOptions_AppearInHelpAndRunInOrder**: every photo option is declared exactly once in the table
and in the options of a verb, the usage of `render` and of `rotate` mention the photo tools, and a chain of grayscale,
invert, brightness, contrast, automatic threshold, and grid on the 12x8 gradient reports its six operations in the order
written, writes a black and white picture, and tints the pixels on a grid line.

**RenderCommand_Run_RotateVerbAnyAngle_MatchesRenderEquivalent**: `rotate` with 30, -3.5, `45deg`, 0, and -90 and a fill
writes the bytes `render --rotate` writes.

**RenderCommand_Run_DeskewJson_ReportsAngleAndConfidence**: ruled lines tilted by 5 degrees give a `deskew` operation
in the
JSON with `skewDegrees` between 4.8 and 5.2, `rotateDegrees` equal to its negative, a confidence of at least 0.4,
`applied` true, and the size of the grown canvas that equals the size of the written file.

**RenderCommand_Run_RotateFillAndBackground_ChooseFill**: the corner exposed by a 45-degree rotation is white for an
opaque
image, the color of `--rotate-fill`, the `--background` color when only that is given, the fill when both are given,
and transparent for an image with a transparent pixel.

**RenderCommand_Run_AutoLevelsAfterRotate_IgnoresTheFilledCorners**: a 60x40 image of two grays (100 and 150) rotated by
30 degrees onto a white `--rotate-fill` and then `--auto-levels --auto-levels-clip 0` reports black 100 and white 150,
not 255 from the corners, and the corner of the file is still white.

**RenderCommand_Run_MultiOpJson_ListsOperationsInOrder**: a translucent PNG enlarged to 24 wide by `--width`, then
cropped, flipped, rotated, and padded, and written as JPEG, reports as exact text the loader's `resize`, the four
pipeline operations with their parameters and sizes (the border is `#00000000`, transparent, because a raster has no
background), and the JPEG's `flatten` last.

**RenderCommand_Run_OperationOrder_CropThenResizeDiffersFromResizeThenCrop**: the same two options in the two orders
are reported in those orders and give 12x8 and 6x4 images.

**RenderCommand_Run_RasterWithWidthAndCrop_LoaderResizesFirst** and
**RenderCommand_Run_FilterWithRasterWidth_IsReportedWhenChosen**: `--width 24 --crop 0,0,12,8` crops the enlarged
image (the same bytes as `--resize 24x16 --crop 0,0,12,8` with the same filter, and the pixels are the enlarged corner);
the `filter` of the loader's resize is reported only when `--filter` was given, and changes the file.

**RenderCommand_Run_VectorWithWidthAndCrop_SizesOnceThenCrops**: an SVG of 100x80 at `--width 50` is rendered at 50x40
once and then cropped to 10x10; the operations are `render`, `flatten`, `crop`.

**RenderCommand_Run_PadOnRaster_DefaultsToTransparentThenBackground** and
**RenderCommand_Run_PadOnVector_DefaultsToTheBackgroundOfThePage**: the border of a raster is transparent, takes the
background when one is given, and `--pad-color` wins over it; the border of an SVG is white, or transparent with
`--background transparent`.

**RenderCommand_Run_Fit_ShrinksOnlyUnlessUpscaleAllowed**, **RenderCommand_Run_IdentityOperations_KeepThePixels**, and
**RenderCommand_Run_ExifJpegThenRotate_RotatesTheUprightImage**: `--fit 6x6` of 12x8 gives 6x4, a box larger than the
image leaves the pixels unchanged, `--allow-upscale` enlarges to 24x16; a full-size crop, a border of 0, and two flips
about both axes keep every pixel; a JPEG stored with the EXIF orientation 6 is turned upright (8x12) and then rotated
by 90 degrees, which equals rotating the stored image by 180 degrees, with `auto-orient` then `rotate` reported.

**RenderCommand_Run_MultiOpChain_EveryInputKind_WritesExpectedSize**,
**RenderCommand_Run_AllPagesWithPipeline_AppliesToEveryPage**, and **RenderCommand_Run_MultiOp_IsDeterministic**: a
chain
of crop (left half, as percent), flip, resize, and pad gives a 12x12 PNG for every one of the eleven input kinds; the
top-left quarter of both pages of the PDF is 96x64 and 64x96 with a `crop` operation naming each page; the same chain
written twice is byte-identical as PNG, JPEG, BMP, and TIFF.

**RenderCommand_Run_BadPipeline_IsExpectedErrorAndWritesNothing**,
**RenderCommand_Run_FailingStep_LeavesExistingOutputUntouched**,
and **RenderCommand_Run_PadBeyondMaxDimension_IsRefusedWithSizeLimit**: malformed operands (an angle that is not a
number)
and options, a crop outside the image (also after an earlier crop), a size or border beyond the maximum, a border color
without a pad, a rotation fill without a rotation, a clip without auto-levels, a trim tolerance without trim, an upscale
switch without a fit, a grid spacing or levels out of range, and an unknown option are usage or size errors with the
documented messages and no output; a crop that fails after a pad leaves an existing output file as it was; a border that
makes 8193 pixels is `size-limit` naming `8193x8188`.

**RenderCommand_Verb_Metadata_DescribesVerbAndSharesRenderOptions** and
**RenderCommand_Verb_UnknownVerb_ThrowsArgumentException**:
each verb has its own name, no alias, a summary, the usage line with its operand and examples, and the options of
`render`; a name that is not a verb cannot be constructed.

**RenderCommand_Verb_EqualsRenderEquivalent_WritesIdenticalFiles**: twelve verb invocations (both geometry forms and
percentages, resize with and without a filter, the three angles, the three flips, and one and four border widths with a
color) write the same bytes as PNG and as JPEG, and print the same result line, as `render` with the equivalent option.

**RenderCommand_Verb_ExtraPipelineOptions_AreAppliedAfterTheVerbOperation**,
**RenderCommand_Verb_SameOptionAlsoGiven_VerbOperationIsFirst**, and
**RenderCommand_Verb_Json_NamesTheVerbAndListsItsOperation**:
`crop` with `--resize` and `--pad` options applies them after the crop whether they stand before or after the operand,
and writes the file of the equivalent `render`; a `--crop` option after the verb's crop is relative to the first
result; the JSON of `rotate` names the command `rotate` and lists the one `rotate` operation with its size.

**RenderCommand_Verb_EveryInputKind_RotatesNaturalSize** and **RenderCommand_Verb_DocumentPageAndDpi_AreHonored**:
`rotate 90` of each of the eleven input kinds writes the natural size with its sides swapped; `crop` with `--page 2
--dpi 192` crops the 256x384 page to its left half.

**RenderCommand_Verb_MissingOrExtraArguments_AreUsageErrors**: a verb without its operand, with two operands, or
without an input, and without `-o`, are usage errors that name the verb and the operand and show an example, and write
nothing.

**RenderCommand_Run_ScadAnchors_JsonListsAnchorsThatMatchTheWrittenImage**: a box with anchors on two corners and its
center is rendered from the top at 400 by 200 with `--json`; the `anchors` array lists them in order with their world
points and `inside` true, and the pixels of the corners and the center are the corners and the center of the
non-white rectangle of the **written PNG** (within one pixel).

**RenderCommand_Run_ScadWithoutAnchorsAndOtherSources_EmptyArrayOrNoMember**: a model without anchors has an empty
array and a PNG input has no `anchors` member.

**RenderCommand_Run_ScadMalformedAnchor_IsADiagnosticAndNotInTheArray**: a malformed declaration is one `scad-warning`
diagnostic whose message contains `scad-anchor-invalid:`, the valid one is in the array, and both echo lines are
reported.

**RenderCommand_Run_ScadAnchorsInTextMode_StdOutIsUnchangedAndEchoGoesToStdErr**: the standard output is exactly the one
`wrote` line and the three `ECHO:` lines are on standard error.

**RenderCommand_Run_ScadAnchorsWithLargerSize_ScalePixels**: twice the `--size` and half the `--scale` give twice and
half the pixel position.

**RenderCommand_Run_ScadAnchorsThroughPipelineSteps_MoveWithThePixels**: for `--resize` (also to another aspect ratio),
`--fit`, `--crop`, `--pad` (one and four values), `--flip` (three axes), `--grayscale`, `--invert` with `--brightness`,
a crop followed by a resize, and a pad followed by a flip, the written size is the expected one and every anchor is at
the position the same arithmetic gives from the unprocessed render, with `inside` true exactly when that position is
in the written image.

**RenderCommand_Run_ScadAnchorsThroughRightAngleRotation_MoveWithThePixels** and
**RenderCommand_Run_ScadAnchorsThroughArbitraryRotation_StayOnTheExpandedCanvas**: a right-angle rotation sends
`(x, y)` to the position of the clockwise convention; a rotation by 30 degrees puts the center anchor at the center of
the larger canvas.

**RenderCommand_Run_ScadAnchorOutsideTheCrop_IsNotInside** and
**RenderCommand_Run_ScadAnchorBehindThePerspectiveEye_HasNullPixel**: a corner that a crop cuts away keeps its position
and has `inside` false, and a point behind a perspective eye has a `null` pixel, `inside` false, and its world point.

**RenderCommand_Run_Mermaid_WritesTheDiagramAndDescribesIt**: a two-node flowchart rendered with `--strict` and
`--json` writes a PNG whose size is the `natural` size of the `input` object, which names the `mermaid` format, with a
white corner and more than 500 pixels of the default node fill; the first operation is `render` with the background
`#FFFFFF` and no `theme` member, and there is no diagnostic.

**RenderCommand_Run_MermaidTheme_OptionFragmentAndTextPrecedence**: `--theme Forest` (another case) draws the flowchart
in the forest theme and lists `theme` `forest` in the operation; `flow.mmd#theme=forest` with `--theme dark` draws
and lists `forest` (the fragment wins); and a flowchart whose frontmatter sets `theme: forest` is drawn in the forest
theme with `--theme dark` (the text wins, and the operation lists the option, `dark`).

**RenderCommand_Run_MermaidThemeMistakes_AreUsageErrors**: `--theme sunset` is a `usage-error` ("'sunset' is not a
Mermaid theme") whose hint lists `default, base, dark, forest, neutral`; `--theme dark` on a model is a `usage-error`
that says that `--theme` only applies to a Mermaid diagram and names the `scad` kind, and writes no output; and
`inspect colors` of the model with `--theme dark` exits with 1 and the same usage error.

**RenderCommand_Run_MermaidJourney_IsUnsupportedDiagnosticThenStrictError**: a user journey renders with exactly one
diagnostic (source `mermaid`, severity `unsupported`, code `mermaid-diagram-unsupported`, a message that says journey
diagrams are not supported, location line 1), and with `--strict` it is `unsupported-feature` and writes no output.

**RenderCommand_Run_MermaidSequence_DrawsTheParticipants**: a two-message sequence diagram rendered with `--strict` and
`--json` writes a PNG whose size is the `natural` size of the `input` object, with a white corner and more than 2,000
pixels of the default participant fill, and there is no diagnostic.

**RenderCommand_Run_MermaidClass_DrawsTheClassBoxes**: a class diagram of the class `Animal` with the attribute
`+String name` and the method `+eat()` and the inheritance `Animal <|-- Duck`, rendered with `--strict` and `--json`,
writes a PNG whose size is the `natural` size of the `input` object, with a white corner and more than 2,000 pixels of
the default node fill (the class boxes), and there is no diagnostic.

**RenderCommand_Run_MermaidState_DrawsTheStates**: a state diagram of a lamp (`[*] --> Off`, `Off --> On : switch`,
`On --> Off : switch`, and `On --> [*]`), rendered with `--strict` and `--json`, writes a PNG whose size is the
`natural` size of the `input` object, with a white corner and more than 1,000 pixels of the default node fill (the
states), and there is no diagnostic.

**RenderCommand_Run_MermaidEr_DrawsTheEntities**: an entity relationship diagram of the relationship
`CUSTOMER ||--o{ ORDER : places` and the entity `ORDER` with the attributes `int id PK` and `string note`, rendered with
`--strict` and `--json`, writes a PNG whose size is the `natural` size of the `input` object, with a white corner and
more than 1,000 pixels of the default node fill (the entities), and there is no diagnostic.

**RenderCommand_Run_MermaidPie_DrawsTheSlices**: a pie chart titled `Pets` with three sections, rendered with `--strict`
and `--json`, writes a PNG whose size is the `natural` size of the `input` object, with a white corner, more than a
tenth of its pixels not white, and exactly the pixels the library draws for the text over white, and there is no
diagnostic.

**RenderCommand_Run_MermaidGantt_DrawsTheTasksWithoutATodayLine**: a gantt chart of one section with a dated task and a
critical task `after` it, rendered with `--strict` and `--json`, writes a PNG of the `natural` size with more than a
twentieth of its pixels not white, exactly the pixels the library draws without a clock, and not those it draws with a
clock inside the chart (no today line), and there is no diagnostic.

**RenderCommand_Run_MermaidGanttTodayAndInvalidDate_AreWarningThenError**: a gantt chart with `todayMarker stroke:#f00`
is drawn, also with `--strict`, with the one diagnostic `mermaid-warning` whose `detail`
is `mermaid-gantt-today-unavailable` at line 2 (the `todayMarker` statement); a gantt chart with the date `Jan 5 2024`
returns exit code 1 with an `Error: mermaid-error:` line on standard error that names `Invalid date` and
`invalid.mmd:2:`, a failure document with the code `mermaid-error`, and no output.

**RenderCommand_Run_MermaidMindmap_DrawsTheNodes**: a mindmap with the circle root `Garden`, the children `Soil` (with
`Compost`) and `Plants` (with the rectangle `Beans`), rendered with `--strict` and `--json`, writes a PNG of the
`natural` size with a white corner, more than a twentieth of its pixels not white, and exactly the pixels the library
draws for the text over white, and there is no diagnostic.

**RenderCommand_Run_MermaidMindmapIcon_IsUnsupportedDiagnosticThenStrictError**: a mindmap whose node `Novels` has
`::icon(fa fa-book)` is drawn with the one diagnostic of severity `unsupported` and code `mermaid-icon-unsupported`,
whose message names `fa fa-book`, located at line 4 (the icon), and the picture is written; with `--strict` the render
fails with the code `unsupported-feature` and writes no picture.

**RenderCommand_Run_MermaidPacket_DrawsTheBlocksInTheTheme**: a packet diagram titled `Frame` with the blocks `0-15`,
`+24`, and `+8`, rendered with `--strict` and `--json` and again with `--theme dark`, writes a PNG of the `natural` size
with a white corner and exactly the pixels the library draws for the text over white, more than a quarter of them in
the default block fill `#efefef`, and a dark PNG of exactly the pixels the library draws in the `dark` theme, more than
a quarter of them in the dark block fill `#333333`, and neither render has a diagnostic.

**RenderCommand_Run_MermaidGitGraph_DrawsTheCommitsInTheTheme**: a git graph of the commit `A`, the branch `dev` with
the commit `B`, and a merge of `dev` into `main` tagged `v1`, rendered with `--strict` and `--json` and again with
`--theme dark`, writes a PNG of the `natural` size with a white corner and exactly the pixels the library draws for the
text over white, more than 500 of them in the default theme's first git color `#0000EC` (the main branch), and a dark
PNG of exactly the pixels the library draws in the `dark` theme, none of them in `#0000EC`, and neither render has a
diagnostic.

**RenderCommand_Run_MermaidWarningAndSyntaxError_FollowTheContract**: a flowchart with a style declaration outside the
supported subset has the one diagnostic `mermaid-warning` with the `detail` `mermaid-style-ignored` and a `location`
line after 1; a flowchart with an unclosed bracket returns exit code 1 with the line
`Error: mermaid-error: Mermaid syntax error: ...` and a `Hint:` line on standard error, a failure document with the
code `mermaid-error`, and no output.

**RenderCommand_Run_PlantUml_WritesTheDiagramAndDescribesIt** (`RenderCommandPlantUmlTests.cs`): a sequence diagram
rendered with `--strict` names the `plantuml` format and its natural size, writes a PNG of that size with a white
corner and more than 200 pixels of the participant fill `#E2E2F0`, has a `render` operation without a theme, and has no
diagnostic; with `--scale 2 --background transparent` the PNG is twice the size with a transparent corner and the
operation lists the background `#00000000`.

**RenderCommand_Run_PlantUmlThemeAndPositions_AreUsageErrors** (`RenderCommandPlantUmlTests.cs`): `--theme dark` on a
`.puml` input is a `usage-error` whose message says that the option only applies to a Mermaid diagram and names the
`plantuml` kind; `--positions all --json` is a `usage-error` that says the option only applies to a Mermaid diagram or a
Vega-Lite chart; `inspect colors` with `--theme` returns exit code 1 with the same usage error; nothing is written.

**RenderCommand_Run_PlantUmlUnsupportedType_IsDiagnosticThenStrictError** (`RenderCommandPlantUmlTests.cs`): a class
diagram renders an empty 20 by 20 PNG with one located diagnostic (`plantuml`, `unsupported`,
`plantuml-diagram-unsupported`), and with `--strict` fails with `unsupported-feature` and writes nothing.

**RenderCommand_Run_PlantUmlWarningAndSyntaxError_FollowTheContract** (`RenderCommandPlantUmlTests.cs`): a diagram with
an ignored skin parameter has the one diagnostic `plantuml-warning` with the `detail` `plantuml-skinparam-ignored` at
line 2; a diagram with a statement no parser accepts returns exit code 1 with `Error: plantuml-error: PlantUML syntax
error:` naming `broken.puml:3:`, a failure document with the code `plantuml-error`, and no output.

**RenderCommand_Run_MathMlEquation_DrawsAtTheNaturalSizeOverWhite** (`RenderCommandMathMlTests.cs`): the quadratic
formula rendered with `--strict` names the `mathml` format and the natural size of a probe, writes a PNG of that size
with a white corner and more than 100 dark pixels, and has one `render` operation without `theme` or `display` and no
diagnostic; the usage text names `MathML (.mml)`, the `eq.mml#display=inline` fragment, and the example
`canvasnet render quadratic.mml --scale 3 -o quadratic.png`.

**RenderCommand_Run_TexEquation_DrawsAtTheNaturalSizeOverWhite** (`RenderCommandTexTests.cs`): a sum in a `.tex` file
rendered with `--strict` names the `mathml` format and the natural size of a probe, writes a PNG of that size over white
with ink, in block display, with one render operation and no diagnostic; the usage text names `TeX math (.tex)`, the
`eq.tex#display=inline` fragment, and the example `canvasnet render euler.tex --scale 3 -o euler.png`.

**RenderCommand_Run_TexDelimitersAndFragment_ChooseTheDisplay** (`RenderCommandTexTests.cs`): the same sum between
dollar signs, and the `display=inline` fragment of the file, give the same inline picture, lower than the block one, and
the fragment is named in the input of the result.

**RenderCommand_Run_TexToSvg_WritesTheEquation** (`RenderCommandTexTests.cs`): the output `sum.svg` is SVG text of the
probed width, and the output format of the result is `svg`.

**RenderCommand_Run_TexErrors_AreLocatedAndStrictFailsOnUnsupportedCommands** (`RenderCommandTexTests.cs`): a fraction
that is not closed on line 2 fails with `mathml-error` naming `broken.tex:2:`, `\color` fails with `unsupported-feature`
under `--strict` and leaves no file, is the note `mathml-tex-command-unsupported` without it, and `--theme` is a
`usage-error`.

**RenderCommand_Run_MathMlScaleAndBackground_FollowTheOptions** (`RenderCommandMathMlTests.cs`): `--scale 3` writes a
picture three times the natural size, rounded out at that scale (at most 3 pixels smaller), with more than 900 dark
pixels; `--width 400` writes a picture 400 pixels wide whose height keeps the aspect ratio (within 2 pixels); and
`--background transparent` gives a transparent corner and the operation background `#00000000`.

**RenderCommand_Run_MathMlDisplayFragment_ChangesTheSize** (`RenderCommandMathMlTests.cs`): a block sum with limits
rendered through `sum.mml#display=inline` is lower than the block picture, its natural width is the width written, the
`input` object holds the `fragment` `display=inline`, and the `render` operation the display `inline`; the block render
has no `fragment`.

**RenderCommand_Run_MathMlThemeOrPositions_IsUsageError** (`RenderCommandMathMlTests.cs`): `--theme dark` on the
equation is a `usage-error` that says the option only applies to a Mermaid diagram and names the `mathml` kind;
`--positions all --json` is a `usage-error` that says the option only applies to a Mermaid diagram or a Vega-Lite chart;
neither writes a file; and `inspect colors --theme dark` is the same `usage-error`.

**RenderCommand_Run_MathMlStrictUnsupportedElement_IsUnsupportedFeature** (`RenderCommandMathMlTests.cs`): an
equation with an `mfenced` on line 2 and an `mspace` whose width has no unit on line 3 renders with the diagnostic
(`mathml`, `unsupported`, `mathml-element-unsupported`) at line 2 and the warning `mathml-warning` with the `detail`
`mathml-attribute-invalid` at line 3, and writes its PNG; with `--strict` it fails with `unsupported-feature` and writes
nothing.

**RenderCommand_Run_SvgLinkingAnEquation_DrawsAndFlattensIt** (`RenderCommandMathMlTests.cs`): a light gray SVG
drawing that places the quadratic formula at twice its natural size renders with `--strict` with an `embed` operation
and no diagnostic, the gray of the drawing showing inside the equation's box (an embedded equation is transparent) and
more than 300 dark pixels; `flatten --json` replaces the one link `quadratic.mml` (format `mathml`) with a PNG of the
placement size, and the flattened copy no longer names the file.

**InspectCommand_Run_MermaidTheme_ReportsTheThemedColors**: `inspect pixel` of a point a few pixels inside the first
node (14 and half the height) reports the forest node fill `#CDE498` with `--theme forest` and the default fill
`#ECECFF` without it, so `inspect` reads a diagram in its theme as `render` does.

**RenderCommand_Run_ParamScalar_SetsTheParameterAndTheNaturalSize**,
**RenderCommand_Run_ParamSelectionAndRepeat_TakeJsonAndLastWins**,
**RenderCommand_Run_ParamUnknownName_IsVegaLiteErrorListingTheDeclaredNames**,
**RenderCommand_Run_ParamErrors_AreReported**,
**RenderCommand_Run_ParamOnAnotherKind_ThrowsUsageError**, **RenderCommand_Run_DefineOnAChart_StaysAUsageError**,
**ToolHost_Invoke_ParamOnVerbAndInspect_IsAccepted**, **RenderCommand_OptionTable_DeclaresParam**, and
**RenderCommand_Usage_MentionsParamAndItsExampleRuns**
(`RenderCommandParamTests.cs`): `--param cutoff=4` writes the picture of the chart whose own default is 4, the natural
size in the result is the narrower
size of the parameterized layout (not the default one), and the render operation has `params` `["cutoff=4"]` (absent
without the option); `--param cutoff=5 --param
brush={"y":[2,4]} --param cutoff=2` is the chart with `cutoff` 2 and that selection (the last of a name wins) and the
operation lists `brush={"y":[2,4]}` before
`cutoff=2`; `--param nope=1` is `vega-lite-error` naming `nope` and `declared: brush, cutoff` (a chart without
parameters says it declares none) and writes no file;
`brush={x`, a parameter without `=` and a value nested 33 levels deep are a `usage-error`; the option on a PNG, an SVG
file, a PDF and a model is a `usage-error`
(`is a png file`, `only applies to a Vega-Lite chart`) and `-D` on a chart stays the usage error of the model options;
`resize ... --param` and
`inspect colors ... --param` accept it (the second reads the picture of the parameterized chart, an unknown name fails
with `vega-lite-error` and a PNG with the
usage error); the option table declares `--param` once with a value `name=value`, shared by `inspect`; and the usage
text shows `--param name=value`, the example
`canvasnet render chart.vl.json --param cutoff=50 -o chart.png` and the `param.` fragment, and that example runs.

**RenderCommand_Run_SvgFragmentDefineAndParam_BehaveLikeTheOptions** and
**RenderCommand_Run_SvgFragmentInvalidValue_IsUnsupportedAndFailsWithStrict**: a diagram that
embeds `part.scad#view=front&amp;def.width=20` and `chart.vl.json#param.cutoff=4` renders to the pixels of the diagram
that embeds the files that have those values,
with no diagnostics; `chart-4.vl.json#param.nope=1` is one warning in `diagnostics` with the code `vl-param-unknown` and
the severity `warning`; `def.width=[1,2` (a vector that is cut short) and a
`param.brush={x` are `image-fragment-invalid` notes of severity `unsupported`, `--strict` fails the first with
`unsupported-feature` and succeeds with the unknown-name warning.

**InputFragment_RenderAndVerb_PageFragment_ChoosesThePage**, **InputFragment_TextResultAndInfo_NameTheFragment**
(`InputFragmentTests.cs`): through the entry point, `render` of `source.pdf#page=2` writes the pixels that `--page 2`
writes (and not those of page 1), the fragment wins over `--page 1`, makes `--all-pages` a single output, and a verb
(`crop`) takes it too; the JSON `input` has `page` 2 and `fragment` `page=2`, and the text line ends with
`from <path>#page=2 page 2`.

**InputFragment_OverridesTheCommandOptions_ForItsInput**, **InputFragment_VectorVariable_WorksByFragmentAndByOption**,
and **InputFragment_Render_VpdVariable_SetsTheScale**: `part.scad#def.width=20&view=top` with `-D width=5 -D depth=9
--view front` draws the pixels of `-D width=20 -D depth=9 --view top` and its `render` operation lists
`depth=9`, `width=20` and the view `top`; `chart.vl.json#param.cutoff=4` with `--param cutoff=1` draws the chart that
has the default 4; `def.$vpd=400&def.$vpt=[0,0,40]` and `-D '$vpd=400' -D '$vpt=[0,0,40]'` draw the same pixels and
list `$vpt=[0, 0, 40]`; a cube drawn with `$vpd` 200 is twice as wide as with 400 (the ratio of the bounds is between
1.8 and 2.2).

**InputFragment_Chart_ParamFragment_SetsParametersAndWarnsAboutUnknownNames** and
**InputFragment_UnknownAndDuplicateParameters_AreWarnings**: `param.nope=1` is the one warning `vl-param-unknown`
(the chart is drawn with the known `param.cutoff=3`, also with `--strict`) while `--param nope=1` is a
`vega-lite-error`; `pag=2` on a model, `page=2` on a PNG are `image-fragment-unknown-parameter` and two values of
`def.width` are `image-fragment-duplicate-parameter` (the last, 20, is drawn); all are `warning`, exit code 0, and
without `--json` the line `Warning: image-fragment-unknown-parameter: ...` is on standard error.

**InputFragment_RealFileWithHash_WinsAndLongestExistingFileIsThePath**,
**InputFragment_MissingFile_IsInputNotFoundWithAHint**, **InputFragment_Grammar_IsTheGrammarOfALink**: with the files
`x.png` (red) and `x.png#1.png` (blue), `x.png#1.png` is the blue file with no `fragment` in the result and
`x.png#page=1` is the red file with the fragment; `p#1.scad#def.width=9` is the file `p#1.scad` with that
fragment, and a `#` in a folder name is no problem; a missing file with a fragment is `input-not-found` that says a
file of that name does not exist either, with a hint about the `#`; `VIEW=Top&DEF.label=%22a%26b%22` draws the view
`top` and the model echoes `a&b`.

**InputFragment_Render_AzimuthAndElevation_DrawLikeTheOptions**: `render "part.scad#azimuth=30&elevation=20" --json`
reports the azimuth 30 and the elevation 20 with no diagnostics, and `compare` finds its image identical to the image of
`render part.scad --azimuth 30 --elevation 20`; `render "part.scad#azimuth=30" --elevation 10 --json` reports the
azimuth 30 and the elevation 10, so the command still sets an angle the fragment does not.

**InputFragment_Render_Projection_DrawsLikeTheOption**: `render "part.scad#projection=perspective" --json` reports the
projection `perspective` with no diagnostics, and `compare` finds its image identical to the image of
`render part.scad --projection perspective`; with `--projection ortho` on the command line the fragment still wins (the
projection `perspective` and the same image), and `render "part.scad#projection=ortho" --projection perspective`
reports `orthographic`.

**InputFragment_Render_InvalidProjection_IsImageFragmentInvalid**: `render "part.scad#projection=fisheye"` and
`render "part.scad#projection="` fail with `image-fragment-invalid` and write nothing.

**InputFragment_EveryCommand_MalformedFragment_FailsWithTheCode** and **InputFragment_OverTheLimits_IsInvalid**: for a
model, a chart, and a PDF, an unterminated vector or object, a name that is not an identifier, an unknown view, `view`
without a value, a malformed JSON object, `azimuth=abc`, `elevation=95`, `page=abc`, and `page=0` are
`image-fragment-invalid`, `page=9` is
`page-out-of-range`, for `render`, `crop`, `inspect`, `info`, `compare`, and `montage`, and no output is written; 33
parameters and a 2,100 character value are `image-fragment-invalid`.

**RenderCommand_ReadFileAccess_WithoutOptions_IsAllowAll** and **RenderCommand_ReadFileAccess_EachMode_BuildsItsPolicy**
(`RenderCommandFileAccessTests.cs`): without an option the policy is the shared `FileAccessPolicy.AllowAll`; `any`,
`roots`, `no-symlinks`, `roots,no-symlinks`, and `NO-SYMLINKS, roots` build the policies named `any` (the shared
instance), `roots`, `no-symlinks` (the shared instance), and `roots+no-symlinks`.

**RenderCommand_ReadFileAccess_InvalidMode_IsUsageErrorListingTheModes**: `all`, `any,roots`, an empty value,
`roots,,no-symlinks`, and `roots;no-symlinks` are each the `usage-error` "'{value}' is not a value of --file-access."
with the hint "Use any (the default), roots, no-symlinks, or roots,no-symlinks.".

**RenderCommand_ReadFileAccess_AllowRootAlone_ConfinesToTheNamedFolders**: `--allow-root a` (relative to the injected
working directory) and `--allow-root <full path of b>` build `roots`, which allows a file in `a` and in `b` and denies a
file in the folder of the input and in the working directory.

**RenderCommand_ReadFileAccess_AllowRootWithAnyOrNoSymlinks_IsUsageErrorNamingTheConflict**: `--file-access ANY` and
`--file-access no-symlinks` with `--allow-root` are each a `usage-error` with the exact message and hint that name the
conflict.

**RenderCommand_ReadFileAccess_AllowRootThatDoesNotExist_IsUsageError**: `--allow-root missing` and `--allow-root` of a
file are the `usage-error` "The folder '...' of --allow-root does not exist." with the hint about a relative folder.

**RenderCommand_DefaultRoots_AreTheWorkingDirectoryAndEachInputFolderOutsideIt**: for an injected working directory,
an input inside it, a relative input, two inputs in one other folder, and an input with a `#view=top` fragment, the
default roots are the working directory, the other folder once, and the folder of the fragment input.

**RenderCommand_DefaultRoots_InputFolderDifferingOnlyInLetterCase_IsItsOwnFolder**: an input in `WORK` next to the
working directory `work` (a lexical comparison, so the folders need not exist) gives both folders as default roots,
because the folders are compared exactly, letter case included.

**RenderCommand_ReadFileAccess_RootsWithoutAllowRoot_UsesTheDefaultRoots**: `--file-access roots` for an input outside
the working directory allows a file in the working directory and one beside the input, and denies a file elsewhere.

**RenderCommand_Run_ScadIncludeOutsideTheRoots_FailsWithFileAccessDenied** and
**RenderCommand_Run_VegaLiteDataOutsideTheRoots_FailsWithFileAccessDenied**: under `--file-access roots` (and under
`--allow-root` of the chart folder) a model that includes `../secret.scad` and a chart whose data url is `../bars.csv`
exit with code 1 and the error `file-access-denied` (the message of the model names the include), and write no output.

**RenderCommand_Run_SvgEmbeddingDeniedWithStrict_FailsWithFileAccessDenied**: a diagram that links a picture in the
folder above it, rendered with `--file-access roots --strict`, exits with code 1 and the error `file-access-denied`, and
writes no output.

**RenderCommand_Run_SvgHandDrawnArrowheadStrict_WarnsAndSucceeds**: a diagram with a filled triangle drawn by hand on
the end of a line, rendered with `--strict --json`, exits with code 0, writes the picture, reports `ok` true, and has
one `warning` diagnostic with the code `svg-arrowhead-shape` whose message points at `canvasnet help svg arrows`.

**RenderCommand_Run_SvgTextPath_IsUnsupportedAndStrictFails**: a diagram with a text on a `textPath`, rendered with
`--json`, exits with code 0 and has one `unsupported` diagnostic with the code `svg-text-not-drawn`; rendered with
`--strict --json`, it exits with code 1, reports the error `unsupported-feature`, and writes no output.

**RenderCommand_Verb_FileAccessOption_AppliesToTheVerbs**: `resize` of that diagram with `--file-access roots` exits
with code 0, reports one `image-access-denied` warning, and leaves the picture undrawn.

**RenderCommand_Run_AllowRootInAnotherLetterCase_DrawsThePictureInside** (Windows, macOS): in a temporary folder that
ignores letter case, a diagram in `site` that links a green picture beside it, rendered with `--allow-root` naming
`site` in upper case and `--strict`, exits with code 0 and draws the picture; the scenario probes the folder and skips
where it compares letter case.

**RenderCommand_Positions_Json_HasTheDocumentedShape**, **RenderCommand_Positions_ConvertCropAndPad_PixelOnTheNode**,
**RenderCommand_Positions_ChartWithGrid_ReportsMarkValues**,
**RenderCommand_Positions_MonthTimeUnitLine_DataFieldSelectsThePoint**, **RenderCommand_Positions_Misuse_IsUsageError**,
**RenderCommand_Positions_Unmatched_WarnsOrFailsStrict**, and **InspectCommand_Positions_IsNotAnOption**
(`RenderCommandPositionTests.cs`; the requirement `CanvasNetTool-Commands-RenderCommand-Positions`): a flowchart of two
filled nodes rendered with `--positions edge --positions node:B --json` reports the node before the edge whatever the
order of the selectors, the node with the members `kind`, `id`, `text`, `line`, `box`, `pixel`, and `inside` in that
order and the edge with `kind`, `id`, `line`, `from`, `to`, `index`, `box`, `pixel`, and `inside` (from `A` to `B`,
index 0), the pixel rounded to three decimals and inside the image, and `positionsTruncated` false; `convert` of the
flowchart with `--positions node:A --crop 4,2,80,60 --pad 10` reports one position, and the written PNG has the node's
fill `#CCFFCC` in the column of its pixel a fifth of the box height below the top of its box; a two-bar chart rendered
with `--positions mark:x=B` reports `bar-1` in the root view `""` with the mark `bar` and the value `y` 5, and the same
pixel with `--grid 50`; the user's line chart of `revenue` by a `month` time unit of `month` and `region` rendered with
`--positions mark:month=2025-11-01+region=Americas` reports exactly one item, with the members `kind`, `id`, `view`,
`mark`, `values`, `data`, `box`, `pixel`, and `inside` in that order, the `data`
`{"month":"2025-11-01","region":"Americas","revenue":6.8}`, and `values.x` `2012-11-01T00:00:00.000Z`, while the
selectors `mark:x=2025-11-01+color=Americas` and `mark:x=Nov+color=Americas` each give a `positions-unmatched`
warning; `--positions all` without `--json` is a `usage-error` on standard error with no file written,
with a PNG input it is a `usage-error` in the JSON document, and the malformed `all:x` is refused naming `'all:x'` with
the hint `help positions selectors`; the selector `node:Zed` gives exit code 0 with one `positions-unmatched` warning
and an empty `positions` array, and with `--strict` exits non-zero with `positions-unmatched` and writes no file, while
a render without `--positions` has neither `positions` nor `positionsTruncated`; and `inspect colors` with
`--positions all` fails naming `--positions`.

**CanvasNetTool_SvgOutput_MathMlAsProcess_WritesSvgOfThePictureSize**,
**CanvasNetTool_SvgOutput_SvgDrawingAndEquationOptions**,
**CanvasNetTool_SvgOutput_PlantUml_WritesPathsAndTextAtThePictureSize**, and
**CanvasNetTool_SvgOutput_UnsupportedInputsAndOperations_FailWithStableCodes** (`CanvasNetToolTests.SvgOutput.cs`; the
requirement `CanvasNetTool-Commands-RenderCommand-SvgOutput`): as a real process,
`render quadratic.mml -o quadratic.svg --strict --json` exits 0 with an `outputs` entry of the format `svg` whose size
is the `image` size `info` reported, no diagnostic, and the byte count of the file, which is SVG with text, and
`formats --json` lists the `svg` output; in process, an SVG drawing with an unknown element is written clean with an
`unsupported` diagnostic (exit 1 with `unsupported-feature` under `--strict`, nothing written), `--scale 2` doubles the
written size, and the fragment `#display=inline` narrows it; a PlantUML diagram is written as SVG of the size info
reports (with `--strict`, no diagnostic, paths, the text of its messages, and its title), at twice the size with
`--scale 2` and at 300 by 200 in a box, a legacy diagram is written empty with a `plantuml-diagram-unsupported`
diagnostic (exit 1 with `unsupported-feature` under `--strict`, nothing written); a PNG input gives exit 1 with
`unsupported-format` on standard error and in the JSON failure document, and `--rotate`, the verb `crop`, and `montage`
give `usage-error`, with no file written; `--format svg` with a `.txt` output writes SVG text, and `--format png` with
an `.svg` output writes a PNG.

**CanvasNetTool_SvgOutput_PlantUml_FormatOptionSelectsSvgLikeTheExtension** (the requirement
`CanvasNetTool-Commands-RenderCommand-SvgOutput`): `render talk.puml --format svg -o named.txt --json` reports an `svg`
output of the size and with the text of the `.svg` output, `--format png` with an `.svg` output writes a PNG, and
`--format svg` with `--rotate` is a `usage-error`, with nothing written.

**CanvasNetTool_SvgOutput_Mermaid_WritesPathsAndTextAtThePictureSize** (the requirement
`CanvasNetTool-Commands-RenderCommand-SvgOutput`): `render flow.mmd -o flow.svg --strict --json` writes SVG of the size
`info` reports, with its title, paths, and the text of its nodes and no diagnostic; `--scale 2` doubles the size and a
box of 300 by 200 sizes it exactly, the dark theme changes the file, a journey diagram is written empty with a
`mermaid-diagram-unsupported` diagnostic (exit 1 with `unsupported-feature` under `--strict`, nothing written), and
`--positions` is a `usage-error` with nothing written.

**CanvasNetTool_SvgOutput_Mermaid_FormatOptionSelectsSvgLikeTheExtension** (the requirement
`CanvasNetTool-Commands-RenderCommand-SvgOutput`): `render flow.mmd --format svg -o named.txt --json` reports an `svg`
output of the size and with the text of the `.svg` output, a `.mermaid` input gives the same SVG, `--format png` with an
`.svg` output writes a PNG, and `--format svg` with `--rotate` is a `usage-error`, with nothing written.

**CanvasNetTool_SvgOutput_VegaLite_WritesRectsAndTextAtThePictureSize** (the requirement
`CanvasNetTool-Commands-RenderCommand-SvgOutput`): `render bars.vl.json -o bars.svg --strict --json` writes SVG of the
size `info` reports, with its two bars as rectangles, the text of its axes, the white background of the chart as the
first rectangle, and no diagnostic; `--scale 2` doubles the size, a box of 300 by 200 sizes it exactly,
`--background transparent` leaves no rectangle of the picture's size, a geoshape chart is written with a
`vl-mark-geoshape` diagnostic (exit 1 with `unsupported-feature` under `--strict`, nothing written), `--positions` is a
`usage-error`, and `--param nope=1` is a `vega-lite-error`, with nothing written.

**CanvasNetTool_SvgOutput_VegaLite_FormatOptionSelectsSvgLikeTheExtension** (the requirement
`CanvasNetTool-Commands-RenderCommand-SvgOutput`): `render bars.vl.json --format svg -o named.txt --json` reports an
`svg` output of the size and with the text of the `.svg` output, two runs write the same file, `--format png` with an
`.svg` output writes a PNG, and `--format svg` with `--rotate` is a `usage-error`, with nothing written.

**CanvasNetTool_SvgOutput_FormatOption_SelectsSvgLikeTheExtension** (the requirement
`CanvasNetTool-Commands-RenderCommand-SvgOutput`): `render quadratic.mml --format svg -o named.txt --json` reports an
`svg` output and the file is SVG text, `--format png` with an `.svg` output writes a PNG, a PNG input with
`--format svg` is `unsupported-format`, and `--format svg` with `--rotate` is a `usage-error`, with nothing written.
