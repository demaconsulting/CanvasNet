## Validation

![CanvasNetTool Structure](CanvasNetToolView.svg)

### Purpose

`Validation` orchestrates the self-validation test suite behind `--validate`. Its single responsibility is to
run a fixed set of internal tests that exercise the tool's own functionality, print a summary to the provided
`Context`, and optionally serialize the results to a TRX or JUnit XML file. It does not define the tool's
requirements; it produces the qualification evidence that the tool behaves correctly in the deployment
environment, and the per-platform and per-runtime evidence that the platform requirements rely on.

### Data Model

`Validation` holds no instance state. The class is `internal static`; all state is local to `Run` and the private test
methods. The names of the self-tests are a contract with the platform requirements and are never changed:
`CanvasNetTool_VersionDisplay`, `CanvasNetTool_HelpDisplay`, `CanvasNetTool_Formats`, `CanvasNetTool_RenderPng`,
`CanvasNetTool_ConvertFormats`, `CanvasNetTool_RenderSvg`, `CanvasNetTool_PdfMinimal`, `CanvasNetTool_RenderScad`,
`CanvasNetTool_RenderVegaLite`, `CanvasNetTool_RenderMermaid`, `CanvasNetTool_RenderPlantUml`,
`CanvasNetTool_RenderMathMl`, and `CanvasNetTool_PandocFilter` (the thirteen platform-evidence tests that every platform
and runtime requirement cites), and the imaging self-tests `CanvasNetTool_RenderPng`, `CanvasNetTool_ConvertFormats`,
`CanvasNetTool_Info`, `CanvasNetTool_RenderSvg`, `CanvasNetTool_PdfMinimal`, `CanvasNetTool_RenderScad`,
`CanvasNetTool_CropResize`, and `CanvasNetTool_RotateFlipPad`, and the comparison self-tests `CanvasNetTool_Compare` and
`CanvasNetTool_Montage`, and the photo self-test `CanvasNetTool_Adjustments`, and the chart self-test
`CanvasNetTool_RenderVegaLite`, and the diagram self-tests `CanvasNetTool_RenderMermaid` and
`CanvasNetTool_RenderPlantUml`, and the equation self-test `CanvasNetTool_RenderMathMl`, and the Pandoc filter self-test
`CanvasNetTool_PandocFilter`, and the help self-test `CanvasNetTool_HelpExamples` (twenty in total; the suite is
deliberately kept small, so further coverage belongs in the unit and subsystem tests). They run in a fixed, documented
order: `VersionDisplay`, `HelpDisplay`, `Formats`, `RenderPng`, `ConvertFormats`, `Info`, `RenderSvg`, `PdfMinimal`,
`RenderScad`, `RenderVegaLite`, `RenderMermaid`, `RenderPlantUml`, `RenderMathMl`, `PandocFilter`, `CropResize`,
`RotateFlipPad`, `Compare`, `Montage`, `Adjustments`, and `HelpExamples` (each with the prefix `CanvasNetTool_`). Each
is recorded as a `TestResult` with `ClassName` "Validation" and `CodeBase` "CanvasNetTool".

### Key Methods

**Run**: Entry point for the self-validation suite.

- *Parameters*: `Context context` - the output channel and results configuration.
- *Preconditions*: `context` is not null.
- *Postconditions*: a summary has been printed; if `context.ResultsFile` was set, a results file has been
  written or an error has been recorded for an unsupported extension.

Prints the header (a markdown heading at `context.HeadingDepth` and a table of tool version, machine name, OS, runtime,
and time stamp, whose header, separator, and rows are padded to the same name and value widths: at least 19 and 50
characters, or the longest name and value), constructs a `TestResults` object named "CanvasNet Tool Self-Validation",
runs the self-tests, prints the totals (using `WriteError` for the failed count when any test failed), and calls
`WriteResultsFile` if `context.ResultsFile` is set.

**RunVersionTest** and **RunHelpTest**: each creates a `TemporaryDirectory`, builds a log path with
`PathHelpers.SafePathCombine`, runs the tool in-process (`Context.Create` and `Program.Run`) with
`--silent --log {path} --version` or `--help`, reads the log, and checks it: the version log must contain a
dotted version number; the help log must contain both "Usage:" and "Options:". Any exception is recorded as a
test failure by `HandleTestException`.

**RunFormatsTest**: the same pattern for the `formats` command: it runs the tool in-process with
`--silent --log {path} formats --json`, then `CheckFormatsDocument` (internal, so that it is tested directly) parses the
log as JSON and checks the schema version, the success flag, the command name, that every input format of a bundled
library (`png`, `svg`, `pdf`, `pptx`, `vsdx`, `scad`, `vega-lite`, `mermaid`, `plantuml`, and `mathml`) is listed as an
input, and that `png` is listed as an output format. This exercises command dispatch, `ArgumentReader`, and
`ResultWriter` together in the deployment environment.

**RunRenderPngTest**, **RunConvertFormatsTest**, **RunInfoTest**, **RunRenderSvgTest**, **RunPdfMinimalTest**,
**RunRenderScadTest**, **RunCropResizeTest**, and **RunRotateFlipPadTest**: the imaging self-tests. Each runs through
`RunSelfTest`, which creates a `TemporaryDirectory`, calls the test body with the directory (the body returns `null` for
a pass or a description of the failure), records the outcome, and records an exception as a failure. The bodies generate
their own inputs - a small opaque gradient PNG written with `PngCodec`, a small SVG text file, a hand-written one-page
PDF (72x48 points with a red rectangle over its left half, built with a correct cross-reference table by
`CreateMinimalPdf`), and a three-line OpenSCAD model (a variable, a module that makes a block, and a call) - and run the
`render`, `convert`, and `info` commands in-process through `RunCommand` (`--silent --log {path} {command ...}`,
returning the log text and throwing when the exit code is not 0; `RunProgram` discards standard output for the run,
because a `--json` document is written to standard output even with `--silent`, and the tests read the log instead).
`CanvasNetTool_RenderPng` renders the PNG to a PNG and requires every pixel unchanged and a PNG output in the JSON
result; `CanvasNetTool_ConvertFormats` converts it to BMP, TIFF, JPEG, and PNG through the `convert` alias and requires
the right size from each codec and every pixel of the lossless outputs; `CanvasNetTool_Info` requires the format and
size in the JSON document; `CanvasNetTool_RenderSvg` renders an 8x8 SVG with a red square at width 16 and requires a
16x16 image with the red square and white (flattened) background; `CanvasNetTool_PdfMinimal` describes the PDF with
`info` (one page of 96x64 pixels), renders it at the default resolution (a 96x64 image with the red half and a white
rest) and at `--dpi 192` (192x128); `CanvasNetTool_RenderScad` describes the model with `info` (one module, no
function), renders the front view at 40x40 (the block fills the middle and the top of the picture, the corner is white),
then renders it again with `-D w=40` and requires that the longer block no longer reaches the top;
`CanvasNetTool_CropResize` crops the 8x6 gradient PNG to the 4x3 rectangle at 2,1 with the `crop` command and with
`render --crop` (requiring the right pixels and byte-identical files), resizes it with `resize` to 4x3, and runs
`render --crop --resize` with `--json`, requiring the operations `crop` then `resize` and an 8x6 result;
`CanvasNetTool_RotateFlipPad` rotates the gradient by 90 degrees (a 6x8 image whose right column is the original top
row), flips it horizontally and vertically, and pads it with `2,1,0,3` in red, requiring the exact pixels and sizes.
These exercise the codecs, the SVG, PDF, and SCAD renderers, the source loader, the image pipeline, the image writer,
and the commands together.

**RunCompareTest** and **RunMontageTest**: the comparison self-tests, run
through `RunSelfTest` and `RunCommand` like the imaging self-tests, on the 8x6 gradient PNG that the other self-tests
generate. `CanvasNetTool_Compare` compares the PNG with an identical copy using `--json` and two thresholds
that only identical images meet (`rmse=0`, `ssim=1`), requiring success, `identical`, an MAE of 0, a similarity of 1, a
null PSNR, no differing pixel, and passing thresholds. It then compares the PNG with a copy whose
4x3 region at 2,1 has a blue channel 50 higher, with `--diff`, `--side-by-side`, and a threshold that is not met
(`ssim=1`). That run goes through `Program.Main` directly, because `RunCommand` throws on a non-zero exit code and
`Program.Run` lets the expected error escape. It requires exit code 1, a failure document with `ok` false, the
`threshold-failed` code, and the metrics (a largest channel difference of 50, 12 differing pixels, the exact MAE, a
similarity below 1), a difference picture that is black at (0,0) and not at (3,2), and a side-by-side picture that is
40x6. `CanvasNetTool_Montage`
composes two copies of the PNG into 32x32 cells in two columns with labels and requires an 88x70 sheet in the result
and in the file, white padding at the corner, the image fitted and centered in the first cell, and text pixels in its
label strip. These exercise the comparison, the
contact sheet with its bundled-font labels, the picture creators, and the commands together.

**RunAdjustmentsTest**: the photo self-test, one smoke test for every photo operation (the 19th self-test).
It generates a 160x100 PNG sketch with `CreateSketchSurface` (light-gray paper `#C8C8C8` with four dark two-pixel lines
tilted 3 degrees clockwise, drawn with plain arithmetic, so that the pixel at 80,19 is ink and the pixel at 0,0 is
paper) and runs the checks of four helpers in turn, stopping at the first failure. `CheckToneOperations` runs
`render --grayscale --threshold auto --json` and requires an automatic level from 1 to 254, only black and white pixels,
black ink and white paper, then `render --auto-levels` and requires the ink at most 5 and the paper at least 250.
`CheckDeskewAndRotate` runs `render --deskew --json` and requires `applied` and a reported skew within 0.7 degrees of 3,
then `rotate 30 --rotate-fill #ff0000` and requires a 189x167 image (the canvas that holds a 160x100 image turned 30
degrees) with a red corner. `CheckTrimAndGrid` pads the sketch with a white border of 10 pixels and trims it, requiring
the `trim` operation to report the 160x100 content box, then renders `--grid 20` and requires that the pixel at 20,50
differs from the sketch and that the input file still equals the generated sketch. `CheckInspect` runs `inspect colors`
and `inspect pixel 0,0` with `--json` and requires that the first dominant color and the pixel are both `#C8C8C8`.
This exercises the tone operations, the skew estimation, the arbitrary-angle rotation, the trim, the grid with its
bundled-font labels, the analysis, and the commands together.

**RunRenderVegaLiteTest**: the chart self-test (the 10th self-test, `CanvasNetTool_RenderVegaLite`), run
through `RunSelfTest` and `RunCommand`. It writes an original bar chart to `chart.vl.json` in its temporary directory: a
schema, a 200x100 data rectangle, two inline rows (`a` is 3 and `b` is 5), a `bar` mark, a nominal x field and a
quantitative y field. It runs `info --json` and requires the `vega-lite` format, one `bar` mark, one data reference, and
a laid-out size larger than the data rectangle (the axes and the padding add to it); then it renders the chart to a PNG
and requires that the file has exactly the size `info` reported, that the corner is white, and, at positions computed
from the layout (the padding is 5 pixels at the top and the right, the two bands are 100 pixels wide with a 90-pixel bar
in each), that the second bar (the full height) and the first bar (three fifths of it) have the default mark color
`#4c78a8` and that the pixel above the first bar is white. This exercises the bundled Vega-Lite library, the detection
of a chart by its file name, the source loader, the `chart` object of `info`, and the `render` command together; it
needs no data file, no network, and no installed font.

**RunRenderMermaidTest**: the diagram self-test (the 11th self-test, right after the chart self-test,
`CanvasNetTool_RenderMermaid`), run through `RunSelfTest` and `RunCommand`. It writes an original three-node flowchart
to `flow.mmd` in its temporary directory (`flowchart LR` with the nodes `One`, `Two`, and `Three` linked in a row). It
runs `info --json` and requires the `mermaid` format of the `input` object and, in the `diagram` object, the type
`flowchart`, `supported` true, three `nodes`, and two `edges`, and reads the laid-out size of the `image` object; then
it renders the diagram to a PNG and requires that the file has exactly the size `info` reported, that it is wider than
it is high (the nodes are in a row), that the corner pixel (0, 0) is white (the default background), and that the pixel
at (14, h/2), a few pixels inside the border of the first node (which starts at the diagram padding of 8 pixels) and
left of its label, has the node fill `#ECECFF` of Mermaid's default theme. This exercises the bundled Mermaid library
and its fonts, the detection of a diagram by its file name, the source loader, the `diagram` object of `info`, and the
`render` command together; it needs no other file, no network, and no installed font.

**RunRenderPlantUmlTest**: the PlantUML self-test (the 12th self-test, right after the Mermaid self-test,
`CanvasNetTool_RenderPlantUml`), run through `RunSelfTest` and `RunCommand`. It writes an original two-participant
sequence diagram to `talk.puml` in its temporary directory (`Alice -> Bob : Hello` and `Bob --> Alice : Hi`). It runs
`info --json` and requires the `plantuml` format of the `input` object and, in the `diagram` object, the type
`sequence`, `supported` true, two `nodes`, and two `edges`, and reads the laid-out size of the `image` object; then it
renders the diagram with `--strict` to a PNG and requires that the file has exactly the size `info` reported, that the
corner pixel (0, 0) is white (PlantUML's own background), and that more than 200 pixels have the participant fill
`#E2E2F0` of PlantUML's default look. This exercises the bundled PlantUML library and its fonts, the detection of a
diagram by its file name, the source loader, the `diagram` object of `info`, and the `render` command together; it
needs no other file, no Java, no network, and no installed font.

**RunRenderMathMlTest**: the MathML self-test (the 13th self-test, right after the PlantUML self-test,
`CanvasNetTool_RenderMathMl`), run through `RunSelfTest` and `RunCommand`. It writes the quadratic formula, an original
MathML Core equation in block display (the constant `QuadraticMathMl`, with numeric character references only), to
`quadratic.mml` in its temporary directory. It runs `info --json` and requires the `mathml` format of the `input`
object and, in the `equation` object, the display `block`, more than ten elements, and a baseline inside the picture,
and reads the natural size of the `image` object; then it renders the equation with `--strict` to a PNG and requires
that the file has exactly the size `info` reported, that it is wider than it is tall, that the corner pixel (0, 0) is
white, and that a row of dark ink across at least half the picture (the fraction bar on the math axis) lies within 12
pixels above the baseline. Finally it renders the equation again with `--scale 2 --strict` and requires, through
`IsScaledSize` (internal, so that it is tested directly), a picture that
is twice the size `info` reported, give or take four pixels (the text metrics round to whole pixels). This exercises
the bundled MathML library and its math font, the detection of an equation
by its file name, the source loader, the `equation` object of `info`, and the `render` command together; it needs no
other file, no network, and no installed font.

**RunHelpExamplesTest**: the help self-test (the 20th and last self-test, `CanvasNetTool_HelpExamples`), run through
`RunSelfTest` and `RunCommand`, with three checks in turn that stop at the first failure. `CheckHelpExamplesRender`
writes every source example of the help cards (the `source` examples of `HelpTopics.Catalog`, the library cards: the
OpenSCAD models, the Vega-Lite charts, the Mermaid and PlantUML diagrams, the MathML equations, and the SVG drawings) to
a file named `<root>-<file name>` and runs `render <file> --strict --json -o <root>-<example>.png` (with `--size 64x64`
for a model, which only needs to render), requiring `ok` true and no diagnostic: the documented examples are accepted by
the shipped renderers even under `--strict`. `CheckHelpExamplePrint` runs `help scad --example plate` and requires that
the output, apart from its final line feed, equals the embedded source of the example, so that a printed example can be
saved and run as it is. `CheckHelpTree` runs `help topics --json` and requires the `topics` document to list exactly the
cards of `HelpTopics.Catalog`, depth first. This exercises the embedded help resources, the `help` command, and the
`render` command together in the deployment environment.

**WriteResultsFile**: serializes the results to `context.ResultsFile`: `.trx` uses `TrxSerializer`, `.xml`
uses `JUnitSerializer`; any other extension calls `context.WriteError` and writes nothing.

**TemporaryDirectory** (nested class): wraps FileScope's `ScratchDirectory.Create("canvasnet_validation_")`: a uniquely
named directory in the system temporary area (owner-only on Linux and macOS, never in the working directory); its path
is `DirectoryPath`. `Dispose` deletes the directory and everything in it without following a link and without throwing.
A directory that cannot be created is reported as an `InvalidOperationException`.

### Error Handling

`Run` throws `ArgumentNullException` if `context` is null. Each self-test wraps its body in a broad
`catch (Exception)` - justified because this is a test framework in which any failure, including an unexpected one, must
be recorded as a failed test so the remaining tests still run and the evidence is complete. `WriteResultsFile` creates
the missing folders of the results file (`PathHelpers.CreateParentDirectory`) and writes it; it catches the exceptions
of both and reports them through `context.WriteError` (`Error: Failed to write results file:` `{message}`), so the exit
code becomes 1. An unsupported results extension is a user error: `WriteError` is called ("Unsupported results file
format") and the exit code becomes 1.

### Dependencies

- **Context** - output channel and results configuration.
- **Program** - `Program.Run` is called in-process to exercise the tool.
- **PathHelpers** - `SafePathCombine` builds log paths inside temporary directories.
- **DemaConsulting.FileScope** (OTS) - `ScratchDirectory`, the temporary directory of a self-test.
- **HelpTopics** (Commands) - the source examples and the cards checked by `CanvasNetTool_HelpExamples`.
- **DemaConsulting.TestResults** (OTS) - `TestResults`, `TestResult`, `TestOutcome`, and the
  `TrxSerializer` and `JUnitSerializer` of `TestResults.IO`. See *DemaConsulting.TestResults OTS Integration
  Design* (`ots/test-results.md`).

### Callers

- **Program** - calls `Validation.Run(context)` when the `--validate` flag is set.
