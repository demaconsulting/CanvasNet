# System Verification Design

This document describes the system-level verification strategy for CanvasNetTool.

## Verification Approach

System-level verification uses two kinds of tests in `CanvasNetToolTests.cs`, which treat the tool as a black
box and assert only on observable behavior.

- **Out-of-process tests** run the built tool as a real process through the `Runner.Run` helper
  (`dotnet DemaConsulting.CanvasNet.Tool.dll ...`), exercising the full stack - argument parsing, dispatch,
  execution, and output - and validating the exit code and the combined console output. `Runner.Run` merges
  standard output and standard error, so assertions about one stream alone cannot be made at this level.
- **In-process tests** run `Program.Execute` through the `ToolHost` helper with a command registry that holds
  a purpose-made `TestCommand` (or with the default registry). They cover behavior that needs the two streams
  examined separately, or a command that fails or misbehaves on demand: the clean-output rule, the concise error
  report, the JSON failure document, command dispatch with global options in any position, the option forms read
  through `ArgumentReader`, and the re-throw of an unexpected exception.

The tool is a thin shell over the `Imaging` subsystem of the CanvasNetViewer system, so the loading, the pipeline, the
writing, the comparison, and the contact sheet are verified with the tests of the Viewer (see *Imaging Subsystem
Verification Design*), and the tests of this project verify the command line, the dispatch, the printing, and the result
documents on top of them. The generated test inputs and assertions that both projects use (`FixtureFactory`,
`SurfaceAssert`, and the fixture files) live in the Viewer test project and are linked into this one; a change to them
needs both test projects to be run. Platform and runtime support is proven differently: the integration-test job of the
build workflow installs the packaged tool in each operating system and .NET runtime of its matrix and runs
`canvasnet --validate` with a results file; the results of thirteen self-tests (`CanvasNetTool_VersionDisplay`,
`CanvasNetTool_HelpDisplay`, `CanvasNetTool_Formats`, `CanvasNetTool_RenderPng`, `CanvasNetTool_ConvertFormats`,
`CanvasNetTool_RenderSvg`, `CanvasNetTool_PdfMinimal`, `CanvasNetTool_RenderScad`, `CanvasNetTool_RenderVegaLite`,
`CanvasNetTool_RenderMermaid`, `CanvasNetTool_RenderPlantUml`, `CanvasNetTool_RenderMathMl`, and
`CanvasNetTool_PandocFilter`) are the same evidence for each of the five platform requirements (Windows, Linux, macOS,
.NET 10, and .NET 11), selected by the source filters in the platform requirements file. They prove that the tool starts
and that every bundled library (raster codecs, SVG, PDF, OpenSCAD, Vega-Lite, Mermaid, PlantUML, and MathML) loads and
produces the expected pixels on that platform and runtime, not only that `--version` and `--help` answer. The job runs
no separate smoke steps: what they checked (the success document and the formats of `formats --json`, the `info` format,
type, and display fields, the strict renders, and the scaled equation render) is checked by those self-tests, which
write evidence, and the crop and render checks are covered by the `CropResize` and `RenderSvg` self-tests. The same run
records the other self-tests (`CanvasNetTool_Info`, `CanvasNetTool_CropResize`, `CanvasNetTool_RotateFlipPad`,
`CanvasNetTool_Compare`, `CanvasNetTool_Montage`, `CanvasNetTool_Adjustments`, and `CanvasNetTool_HelpExamples`), which
generate their own inputs and are evidence for the validation requirements. The self-validation suite is deliberately
kept small (twenty tests, in a documented order); the compare, montage, and adjustments self-tests are smoke tests (the
last runs every photo operation once on a generated sketch), the Vega-Lite self-test is a smoke test of one chart, the
Mermaid self-test a smoke test of one three-node flowchart, the MathML self-test a smoke test of one equation (the
quadratic formula), the help self-test renders every source example of the help cards with `--strict`, and the detailed
coverage of these commands and operations is in the unit, subsystem, and system tests. The same job guards the package
contents (no NuGet dependency at all, a `DotnetTool` package, and the tool, its start-up files, the library assemblies,
and the third-party libraries bundled for every target framework, with the Vega-Lite assembly and the licenses folder
that carries the third-party notices of the Vega-Lite library); the self-validation covers the library paths.

## Test Environment

System tests run on .NET 10.0 on Windows, Linux, and macOS in every CI build, and also on .NET 11.0 in the release
and weekly full-matrix builds (every other build runs only the Platform subset on .NET 11.0); all scenarios are
expected to produce identical results everywhere. Out-of-process tests need the tool assembly and its
libraries in the test output directory, which the test project's project references provide. Temporary files
are created in the system temporary directory and removed by each test. Tests that redirect the console
belong to the "Sequential" collection because console redirection is process-wide. Each self-validation test runs the
tool as its own process with the command line of the contract it covers (bare `--validate`, a TRX results file, a
JUnit XML results file, the legacy alias, an unsupported extension, and a heading depth), so a fault in any one
argument combination fails its own test.

## Acceptance Criteria

- All system tests pass with zero failures on every supported runtime and platform.
- Exit code 0 is returned for every valid invocation and exit code 1 for every invalid argument, unknown
  command, and expected failure.
- Expected failures are one-line messages on standard error with a stable error code and no stack trace; an
  unexpected exception is reported and re-thrown.
- A command's standard output contains only the command's own output.
- Results files are created at the requested paths when `--results` is used with `--validate`.
- Silent mode produces no human-readable console output.
- With `--json`, a command's standard output is exactly one JSON document, and an expected failure is also
  written as a failure document; both are still written with `--silent`, which silences only human-readable output;
  the formats command lists the formats as text or JSON.
- The shape of every `--json` document is pinned: each command's success document, the failure document, and each
  kind of help document has the required properties of the contract with the stated value kinds and nesting, a
  missing or wrongly typed property fails the test, and an added property does not.
- The tool describes itself: `help <topic>` gives a topic (a format, the JSON documents, the errors, or the limits) as
  text or JSON, `help <topic> --example <name>` prints only the source or command line of an example, and an unknown
  help subject is a usage error that lists the valid subjects.
- `render` and `convert` write PNG, JPEG, BMP, and TIFF files from every supported input (PNG, JPEG, BMP, TIFF, GIF,
  JPEG 2000, SVG, the pages of PDF, PPTX, and VSDX documents, OpenSCAD models, Vega-Lite charts, Mermaid diagrams,
  PlantUML diagrams, and MathML equations) with the documented defaults
  (overwrite, flatten
  over white, EXIF orientation, 96 dpi, 800x800 for a model, 8192-pixel limit), the same bytes for the same input, and
  a stable error for
  every bad input; a document page, or every page, is chosen with `--page` and `--all-pages`, and a model view with
  `--view`, `--azimuth`, `--elevation`, `--projection`, `-D`, `--time`, `--default-color`, and `--max-triangles`; a
  chart is recognized by its `.vl.json` or `.vl` file name or its Vega-Lite `$schema`, drawn at its laid-out size over
  its own background with UTC dates and the fonts of DemaConsulting.Fonts, and an invalid chart is a `vega-lite-error`
  (a chart that exceeds a limit while it is laid out or drawn is `budget-exceeded`, an overlong specification file
  `corrupt-input` as for a model, and only a chart that lays out larger than 8192 pixels is `size-limit`); a diagram is
  recognized by its `.mmd` or `.mermaid` file name, drawn at the size Mermaid lays it out at over white with the fonts
  of DemaConsulting.Fonts in the
  theme `--theme` names, its pictures resolved relative to its folder, a type that is not drawn (a user journey, for
  example) is the diagnostic
`mermaid-diagram-unsupported` (an `unsupported-feature` error with `--strict`), invalid text is a `mermaid-error` with a
hint, and `--theme` on another kind of input is a `usage-error`; a PlantUML diagram is recognized by its `.puml`,
`.plantuml`, or `.pu` file name, drawn at the size PlantUML lays it out at over its own white background with the
fonts of DemaConsulting.Fonts, a type that is not drawn (a legacy activity diagram, for example) is the diagnostic
`plantuml-diagram-unsupported`, invalid text is a `plantuml-error` with the location, and `--theme` or `--positions`
on it is a `usage-error`; a MathML equation is recognized by its `.mml` file name, drawn at its natural size (a 16 pixel
font size) over white with the math font of DemaConsulting.Fonts, invalid text is a `mathml-error` with the location,
and `--theme` or
`--positions` on it is a `usage-error`;
  `info` describes a
  file, the pages of a document, the declarations of a model, and the marks, data, and parameters of a chart, and the
  type, direction, titles, and counts of a diagram (with `supported` false for a type that is not drawn), and the
  display, elements, baseline, text alternative, and annotations of an equation, without rendering it.
- `compare` reports exact metrics (MAE, RMSE, PSNR, SSIM, largest channel difference, differing-pixel ratio) and a
  grid of per-cell errors, writes the difference, side-by-side, and overlay pictures, refuses images of different sizes
  unless `--resize-to` is given (rendering a vector source at that size), and with `--threshold` exits 1 with
  `threshold-failed` after writing its result, pictures, and (with `--json`) a failure document that carries the
  metrics; `montage` writes a contact sheet of images and of every page of documents, with Liberation Sans labels, and
  refuses a sheet that is too large before loading any input; both write the same bytes and text for the same inputs.
- The photo operations (`--grayscale`, `--invert`, `--threshold`, `--levels`, `--brightness`, `--contrast`,
  `--auto-levels`, `--deskew`, `--trim`, `--grid`, and a rotation by any angle with `--rotate-fill`) write the pixels
  their formulas give, report what they chose (the level of an automatic threshold, the points of auto-levels, the
  angle, correction, and confidence of deskew, the box of trim) in the JSON result, apply in the order written, and
  write the same bytes for the same input; `inspect colors` and `inspect pixel` report the dominant colors, the luma
  statistics, and the value of a pixel and its window as text or as one JSON document, in the coordinates of the image
  after the pipeline, write no file, and refuse a bad subcommand or a point outside the image as a usage error.
  They are verified in `CanvasNetToolTests.PhotoTools.cs`, on generated sketches.
- With `--positions` and `--json`, `render` of a diagram or a chart adds the positions the selectors match, in the
  pixels of the written picture, and a strict render whose selector matches nothing fails with `positions-unmatched`
  and writes nothing. They are verified as a real process in `CanvasNetToolTests.Positions.cs`.
- A figure whose arrow is bound with `cn:x2y2` to a node of an embedded diagram is rendered with a `bind` operation and
  flattened with the binding baked, and a strict render of a binding that matches nothing fails with
  `svg-binding-failed` and writes nothing. They are verified as a real process in `CanvasNetToolTests.Bindings.cs`.
- `pandoc-filter`, run as a real process with a Pandoc JSON document on standard input, writes the document with its
  pictures drawn into `generated/canvasnet` to standard output as UTF-8, reuses the cache on a second run, writes the
  Lua shim with `--write-shim`, and reports an outdated shim (`usage-error`, with a hint that names `--write-shim`) and
  a mistake in a picture (`pandoc-filter-error`) as expected errors. They are verified in
  `CanvasNetToolTests.PandocFilter.cs`; the shim running inside real Pandoc is verified by
  `docs/filters/test-canvasnet.ps1` (see *PandocFilterShim*).

## Test Scenarios

**CanvasNetTool_VersionFlag_Provided_OutputsVersion**: `--version` is the sole argument; the output is a
version number with no banner, copyright, or error text, and the exit code is 0.

**CanvasNetTool_HelpFlag_Provided_OutputsUsageInformation**: `--help` is the sole argument; the output contains
"Usage:", "Options:", `--version`, and `--help`, and the exit code is 0.

**CanvasNetTool_NoArguments_Invoked_DisplaysBanner**: the tool is invoked with no arguments; the output
contains the banner, the copyright notice, and the usage hint, and the exit code is 0.

**CanvasNetTool_ValidateFlag_Provided_RunsValidation**: `--validate` is the sole argument; the output contains
the "Total Tests:" and "Passed:" summary and the exit code is 0; every self-test of the run builds its temporary file
paths under a private directory with `PathHelpers.SafePathCombine`, so a pass also shows that the path rule accepts
every path the self-tests need.

**CanvasNetTool_ValidateWithTrxResults_Requested_GeneratesTrxFile**: `--validate` with `--results <path>.trx`;
a TRX file containing a `TestRun` element is created and the exit code is 0.

**CanvasNetTool_ValidateWithXmlResults_Requested_GeneratesJUnitFile**: `--validate` with `--results <path>.xml`;
a JUnit XML file containing a `testsuites` element is created and the exit code is 0.

**CanvasNetTool_ResultAlias_LegacyFlag_WritesResultsFile**: `--validate` with the legacy `--result <path>.trx`;
the file is created and the exit code is 0.

**CanvasNetTool_ValidateWithBadExtension_ExtensionInvalid_ReturnsNonZero**: `--validate` with a results path
with an unsupported extension; the exit code is non-zero and no file is created.

**CanvasNetTool_ValidateWithDepth_DepthThree_OutputsCorrectHeadingLevel**: `--validate --depth 3`; the report
heading has three hashes and the exit code is 0.

**CanvasNetTool_SilentFlag_Provided_SuppressesOutput**: `--version --silent`; the output is empty and the exit
code is 0.

**CanvasNetTool_SilentWithoutJson_WritesNothing**: `formats --silent` (exit code 0) and `formats extra --silent`
(exit code 1) write nothing to either stream.

**CanvasNetTool_LogFlag_Provided_WritesOutputToFile**: `--log <path>`; the log file is created, contains the
banner, and the same text appears on the console.

**CanvasNetTool_LogFlag_MissingFolder_CreatesFolderAndWritesLog**: `--log` with a path two missing folder levels deep;
exit code 0, and the log file is written into the created folders.

**CanvasNetTool_LogFlag_FolderCannotBeCreated_ReportsError**: `--log` with a path whose folder is an existing file;
exit code 1, `Error: Failed to open log file` with a single `Error:` prefix, and no stack trace.

**CanvasNetTool_LogFlag_FollowedByOption_ReportsMissingValue**: `--log --silent`; exit code 1 and
`Error: --log requires a filename argument`, without a parameter name.

**CanvasNetTool_UnknownArgument_Provided_ReturnsError**: an unknown option (`--unknown`) before any command;
the exit code is non-zero and the output contains an error naming the option.

**CanvasNetTool_UnknownCommand_Provided_ReturnsConciseUsageError**: an unknown command name; the exit code is 1
and the output contains `Error: usage-error: Unknown command 'bogus'` with no stack trace.

**CanvasNetTool_CommandOutput_CommandRuns_HasNoBanner**: a command that writes one line runs in-process;
standard output is exactly that line and standard error is empty.

**CanvasNetTool_CommandDispatch_GlobalFlagsAnywhere_RunsCommandWithItsArguments**: `--silent` precedes the
command name and the command arguments include an option the global parser does not know; the command receives
exactly its own tokens and the global flag is honored.

**CanvasNetTool_ExpectedFailure_CommandThrowsToolException_ReportsConciseError**: a command throws a
`ToolException` with a hint; the exit code is 1, standard output is empty, standard error carries the code,
message, and hint, and no stack trace.

**CanvasNetTool_UnexpectedError_CommandThrowsUnexpectedException_IsReThrown**: a command throws an exception
that is not an expected failure; the same exception escapes the entry point and `Unexpected error:` was
written to standard error first.

**CanvasNetTool_Formats_Requested_ListsFormats**: `formats` is run as a real process; the output starts with the
input formats listing, names PNG and PDF, lists the output formats and the maximum image dimension, and has no
banner; exit code 0.

**CanvasNetTool_Formats_JsonRequested_WritesJsonDocument**: `formats --json` is run as a real process; the whole
output is one line that parses as a JSON document with schema version 2, `ok` true, the command name, PDF among
the inputs, PNG among the outputs, and the maximum dimension 8192.

**CanvasNetTool_Json_ExpectedFailure_WritesErrorDocumentAndStderrMessage**: a command fails with a `ToolException`
and `--json` is given; exit code 1, standard output is the failure document (schema version, `ok` false, command,
code, message, hint, no exit-code field), and standard error still carries the text report.

**CanvasNetTool_Json_BadGlobalOption_WritesErrorDocument**: `--json --bogus` fails before any command is known;
standard output is a `usage-error` document with a null command.

**CanvasNetTool_Json_SilentFlag_StillWritesErrorDocument**: a failing `formats extra --json --silent` returns exit
code 1; standard output is the `usage-error` failure document of the command `formats` and standard error is empty.

**CanvasNetTool_Json_SilentFlag_StillWritesResultDocument**: `formats --json --silent` returns exit code 0 and writes
the result document to standard output, with standard error empty.

**CanvasNetTool_Json_SilentFlag_HelpIsWrittenOnlyAsJson**: `help formats --silent` writes nothing, while
`help formats --json --silent` and `help formats --format json --silent` each write one JSON document.

**CanvasNetTool_JsonShape_SuccessDocument_HasThePinnedShape**: the success documents are run in process, with the
fixtures each needs in a new folder: `formats`, `info` and `render` of every kind of source (raster, SVG, PDF, PPTX,
VSDX, SCAD, Vega-Lite, Mermaid, PlantUML, MathML), the render variants that add `diagnostics`, `echo`, `anchors`,
`positions`, a `page`, and a `fragment`, the verbs `crop`, `resize`, `rotate`, `flip`, and `pad`, `compare` (identical,
different, with thresholds met), `montage`, `inspect colors` and `inspect pixel`, `flatten` (nothing to do, a replaced
link, and `--self-contained`), and `pandoc-filter --write-shim`. Each exits with 0, writes exactly one line, and parses
into a document that has the envelope (integer `schemaVersion` of the current version, boolean `ok` true, the
canonical `command`) and the required properties of the command with their value kinds and nesting; a variant also
carries the properties it exists to exercise, with items in its arrays. Properties the shape does not name are
tolerated, a missing or wrongly typed one fails the test (the helper itself is covered by `JsonShapeTests`).

**CanvasNetTool_JsonShape_SuccessCases_CoverEveryCommand**: the commands of the success cases are exactly the commands
of the registry, so a command added to the tool cannot be shipped without a pinned document.

**CanvasNetTool_JsonShape_EveryObjectShape_IsExercised**: after clearing every earlier match, the test itself produces
every success case, the threshold failure, the unknown command and bad global option failures, and every
help document, and then every object shape of the pinned documents (the nested ones included: pages,
directives, chart data references, operations such as `bind` and `embed`, thresholds, positions, anchors) was matched
by at least one document, so no shape pins nothing; a threshold value that is not finite (the PSNR of identical
pictures) is `null`.

**CanvasNetTool_JsonShape_ConvertAlias_WritesTheRenderDocument** and
**CanvasNetTool_JsonShape_Silent_StillWritesTheDocument**: the alias `convert` writes the `render` document under the
canonical name, and `info --json --silent` writes its document with nothing on standard error.

**CanvasNetTool_JsonShape_UnknownOption_IsAUsageErrorDocument**,
**CanvasNetTool_JsonShape_MissingInput_IsAnInputNotFoundDocument**,
**CanvasNetTool_JsonShape_MissingOperand_IsAUsageErrorDocument**,
**CanvasNetTool_JsonShape_ExistingOutput_IsAnOutputExistsDocument**,
**CanvasNetTool_JsonShape_PandocFilterProtocolMismatch_IsAUsageErrorDocument**, and
**CanvasNetTool_JsonShape_UnknownCommandAndBadGlobalOption_AreUsageErrorDocuments**: for every command, an unknown
option, a file that does not exist, a missing operand, an output that exists with `--no-clobber`, a shim of another
protocol, an unknown command, and a bad global option each exit with 1 and write one failure document: integer
`schemaVersion`, `ok` false, the command (the canonical name, the name as typed for an unknown command, or `null` for a
bad global option), and an `error` object with the stable `code` and `message` strings and the `hint` string when there
is one.

**CanvasNetTool_JsonShape_CompareThresholdFailed_CarriesTheComparison**: a `compare` that misses `--threshold` exits
with 1 and writes the failure document with `threshold-failed` and, after it, the fields of the comparison (`metrics`,
`grid`, `thresholds` with `passed` false and its `checks`).

**CanvasNetTool_JsonShape_FailureDocument_HasNoExitCodeAndNoKind**: a failure document has no exit-code property and
no `kind`.

**CanvasNetTool_JsonShape_HelpDocument_HasThePinnedShapeOfItsKind**,
**CanvasNetTool_JsonShape_HelpOfEveryCommand_IsACommandDocument**,
**CanvasNetTool_JsonShape_HelpIndex_ListsEveryCommand**, and
**CanvasNetTool_JsonShape_HelpFailure_IsAUsageErrorDocument**: every kind of help document (`index`, `command`,
`topics`, `card`, `examples`, `example`, `search`, and `cards`), from each way of asking for it, has the envelope with
the command `help`, its `kind`, and the required properties of that kind; the help of every command is the same
`command` document by `help <command>` and by `<command> --help`; the index lists the commands of the registry; and an
unknown subject, card, example, tag, or option is a failure document of `help` with `usage-error` and no `kind`.

**CanvasNetTool_JsonShape_Version_IsAVersionDocument** and
**CanvasNetTool_JsonShape_VersionSilent_StillWritesTheDocument**: `--version --json` and `-v --json` (and with
`--silent`) exit 0 (the exit code of the text form), write nothing to standard error, and write one `version` document:
the envelope with the command `version` and `tool` `{name, version}`, whose version is the one `--version` prints.

**CanvasNetTool_JsonShape_NoCommand_IsTheHelpIndexDocument**: `--json` with no command exits 0 (the exit code of the
text form), writes nothing to standard error, and writes the `index` document of `help`, with the commands listed.

**CanvasNetTool_JsonShape_WithoutJson_VersionAndNoCommandStayText**: without `--json`, `--version` prints the bare
version and no command prints the banner and the usage line, as before.

**CanvasNetTool_CommandLineGrammar_OptionForms_ReadByCommand**: a command reads options in the separate, equals,
short, and attached forms plus a repeated option and positional arguments through `ArgumentReader`; the options
are in command-line order under their canonical names and the positionals are in order.

**CanvasNetTool_CommandLineGrammar_UnknownOption_ReportsUsageError**: `formats --bogus` is run as a real process;
exit code 1 and a concise `usage-error` naming the option and the command, with no stack trace.

**CanvasNetTool_OptionFollowedByOption_ReportsMissingValue** and
**CanvasNetTool_OptionFollowedByOption_Json_ReportsUsageError**: for `render` (`-o --scale 2`), `compare`
(`--diff --tolerance 5`), `montage` (`-o --columns 2`), `inspect` (`colors --count --page 1`), `flatten`
(`-o --scale 2`), and a verb (`resize ... -o --no-clobber`), run in-process: exit code 1 and one `usage-error` that
names the option that lacks its value (on standard error, with nothing on standard output; with `--json`, the failure
document with the code `usage-error`).

**CanvasNetTool_RepeatedSingleValueOption_ReportsUsageError** and
**CanvasNetTool_RepeatedSingleValueOption_Json_ReportsUsageError**: `render` (`-o` twice, `-o` with `--output`,
`--scale` twice, `--filter` twice), `compare` (`--tolerance`), `montage` (`--columns`), `inspect colors` (`--count`),
and `flatten` (`-o` with `--output`), run in-process: exit code 1 and one `usage-error`
`Option '<name>' was given more than once.` (on standard error, with nothing on standard output; with `--json`, the
failure document with the code `usage-error`).

**CanvasNetTool_GlobalOptionInPlaceOfValue_ReportsMissingValue**: `render in.png -o --json out.png`, `-o --depth 2
out.png`, `-o --silent out.png`, `compare ... --diff --json --tolerance 5`, and `montage ... -o --results x.trx ...`,
run in-process: exit code 1 and a `usage-error` that names the global option found in the value's place (as the failure
document when the line has `--json`, otherwise on standard error), although `Context` removed the global option.

**CanvasNetTool_RepeatedGlobalValueOption_ReportsUsageError**: `--depth`, `--log`, and `--results` with `--result`
given twice fail with `Option '<name>' was given more than once.`.

**CanvasNetTool_GlobalOptionsAnywhere_StillWork**: `--json` before the command, `--json` and `--silent` between the
arguments with `--depth 2` after the last value, and `--json` at the end all run `render` successfully.

**CanvasNetTool_RepeatableOptions_MayBeGivenMoreThanOnce**: `render in.png --crop 3x3 --crop 2x2 --allow-root a
--allow-root b -o out.png` succeeds and the 4 x 4 image is cropped twice, to 2 x 2.

**CanvasNetTool_NegativeNumberValues_AreAccepted**: `render in.png --rotate -90 --brightness -10 -o out.png` succeeds;
the quarter turn swaps the sides of a 3 x 2 image and the brightness lowers each level by 10.

**CanvasNetTool_Render_SvgToPng_WritesImageAndResultLine**: the SVG fixture is rendered as a real process at twice
its natural size; exit code 0, the one-line result names the output, `200x160 png`, its byte count, and the input;
the image has the red square where the drawing puts it and white where the drawing is empty.

**CanvasNetTool_Render_SvgWithText_DrawsTextWithDefaultFont**: an SVG whose only content is black text in the
family list `Arial, sans-serif` is rendered as a real process (the tool registers no font); exit code 0 and the
image has dark pixels on the white background, proving the text is drawn rather than silently dropped.

**CanvasNetTool_Render_JsonRequested_WritesJsonDocument**: a PNG is rendered to a JPEG with `--quality 80 --json` as
a real process; the whole output is one line that parses as a success document for `render` describing the PNG input
and the JPEG output with its byte count.

**CanvasNetTool_Convert_EachOutputFormat_WritesDecodableFile**: a PNG is converted through the `convert` alias to PNG,
BMP, TIFF, and JPEG as real processes; each file decodes with the codec of its format to the source pixels (on
average, for JPEG).

**CanvasNetTool_Info_Requested_DescribesFile**: `info` on a BMP as a real process, as text and as JSON; the line starts
with the path, format, and size, and the document has the same facts.

**CanvasNetTool_Info_DocumentPages_DescribesPages**: `info` on the two-page PDF as a real process with `--all-pages`
as text (the page count, and both pages with their size in pixels and points and the rotation of the second) and
with `--page 2 --json` (the `document` object with the page count and the one page, with its rotation).

**CanvasNetTool_InputFormats_EveryFormat_AreReadable**: a source of every kind is rendered to a PNG in-process;
each succeeds with a result line, nothing on standard error, and an image of the size the source has.

**CanvasNetTool_Documents_EveryFormat_WritesDecodableFile**: page 2 of the PDF, the presentation, and the drawing is
rendered at 72 dpi to PNG, JPEG, BMP, and TIFF in-process; each succeeds with a result line that names the page, and
the file decodes to the size of the page in points.

**CanvasNetTool_Documents_RenderPageAndDpi_WritesPageAtSize**: page 1 of the PDF is rendered at 192 dpi as a real
process; the one-line result names the page and `384x256 png`, and the image has the red and blue rectangles where
the document puts them and white elsewhere.

**CanvasNetTool_Documents_AllPages_WritesEveryPage**: every page of each document is rendered with `--all-pages` to
`{page}.png` in a directory; the result lists one output per page, and each file decodes to the size of its page.

**CanvasNetTool_Documents_UnsupportedFeature_ReportedAndStrictFails**: a presentation with an EMF picture and a
drawing with a geometry row of an unknown kind render with one diagnostic naming the source; with `--strict` the exit
code is 1 with an `unsupported-feature` document and message and no output.

**CanvasNetTool_OutputFormats_ExtensionAndFormatOption_SelectFormat**: the six extensions select their formats in the
JSON result, and `--format bmp` on an output named `.png` writes a BMP.

**CanvasNetTool_Defaults_ExistingOutputAndSameFile_FollowPolicy**: `--no-clobber` refuses an existing output with
`output-exists` and keeps it; by default it is overwritten; the input as the output is refused with
`same-input-output`.

**CanvasNetTool_Defaults_Transparency_FlattenedOverWhiteForSvgAndJpeg**: an SVG renders over white; a PNG with a
transparent edge keeps its transparency as a PNG and is white there as a JPEG.

**CanvasNetTool_Defaults_DocumentBackground_WhiteUnlessTransparent**: a page the document does not paint is white
by default, transparent in a PNG with `--background transparent`, and white again in a JPEG, for each document.

**CanvasNetTool_Defaults_ModelAndDiagramBackground_WhiteUnlessTransparent**: the corner of a model, a Mermaid diagram,
and a PlantUML diagram is opaque white by default (the default `CanvasNetViewer.Render` shares) and transparent with
`--background transparent`.

**CanvasNetTool_Defaults_JpegWithExif_IsTurnedUpright**: a JPEG with the EXIF orientation 8 is written upright (8x12)
by default, as stored (12x8) with `--no-auto-orient`, and the upright pixels are the stored pixels turned.

**CanvasNetTool_Defaults_OversizedInput_IsRefusedBeforeDecoding**: a PNG declaring 9000x9000 pixels is refused with
exit code 1, a `size-limit` document and message, and no output.

**CanvasNetTool_Pipeline_MultiOpRender_AppliesOperationsInOrder**: the gradient PNG is rendered as a real process with
`--crop 2,1,8,6 --rotate 90 --flip h --fit 3x3 --pad 1 --pad-color #ff0000 --json`; the document lists the five
operations in that order with the sizes after the rotation (6x8) and the fit (2x3), and the file is 4x5 with the red
border at its corners.

**CanvasNetTool_TransformCommands_EachVerb_MatchesRenderEquivalent**: `crop`, `resize`, `rotate`, `flip`, and `pad` are
run as real processes, each with its operand after the input; each writes one result line and the same bytes as the
equivalent `render` invocation.

**CanvasNetTool_TransformCommands_Help_ListsVerbsAndTheirUsage**: the top-level help lists the five verbs and
`crop --help` shows its usage line with the operand and the options of `render`.

**CanvasNetTool_Pipeline_UnsupportedOrImpossibleOperations_AreReportedAsExpectedErrors**: an angle that is not a number,
a grid spacing of 3, levels with equal black and white points, a crop that starts outside the image, a border of 9000
pixels, and a size of 10000x10 are run in-process; each returns exit code 1 with `usage-error` (the value and the option
are named in the message, the crop names the image size) or `size-limit` in the message and in the JSON document,
without a stack trace and with no output.

**CanvasNetTool_Determinism_SameInputTwice_WritesIdenticalBytes**: a PNG, a JPEG, an SVG, a PDF, a presentation, a
drawing, and a model are rendered twice to every output format at a given width; the two files are byte-identical.

**CanvasNetTool_InputErrors_BadInputs_AreReportedAsExpectedErrors**: a missing file, a text file, and a truncated file
and garbage of every supported format (a model is only given garbage, because a truncated model is usually still a
valid one, and its code is `scad-error`; a Mermaid or PlantUML diagram likewise, with `mermaid-error` or
`plantuml-error`; a truncated or garbage chart has the code `vega-lite-error`, and a truncated or garbage MathML
equation `mathml-error`) are rendered
in-process; each returns exit code 1 (an unexpected exception
would escape and fail the test) with the stable error code in the message and in the JSON document, and no output
exists.

**CanvasNetTool_InputErrors_DocumentMistakes_AreReportedAsExpectedErrors**: a page that does not exist, a Word-like
archive named `.pptx`, a presentation and a drawing with a broken part, a PDF with an unsupported encryption handler,
a presentation with a shape that does not exist, and `--page` with `--all-pages` are rendered in-process; each returns
exit code 1 with its stable error code in the message and in the JSON document, and no output exists.

**CanvasNetTool_Scad_RenderAsProcess_WritesImageAndReportsOptions**: the model fixture is rendered as a real process
from the top view with `-D width=30` at 120x120 with `--json`; exit code 0, the document names the view `top`, the
definition `width=30`, and the `scad` format, and the image has the block with its hole (white in the hole, covered in
the block beside it).

**CanvasNetTool_Scad_NamedViews_WriteDistinctDeterministicImages**: a model that looks different from every side is
rendered from each of the seven named views twice in-process; the two files of a view are byte-identical, and no two
views give the same file.

**CanvasNetTool_Scad_OutputFormats_WriteDecodableFiles**: the model fixture is rendered to PNG, JPEG, BMP, and TIFF
in-process; each succeeds with a result line and nothing on standard error, and the file decodes to the size asked for
with the model in the middle.

**CanvasNetTool_Scad_Info_DescribesModel**: `info` on the model fixture as a real process, as text and as JSON; the
text line gives one module, one function, and no directives and lists them; the document has a `model` object with the
module `block`, the function `half`, and no directives.

**CanvasNetTool_Scad_Diagnostics_AreReportedInJson**: a model that echoes, calls a module that does not exist, and uses
an unsupported module renders with exit code 0; the JSON result has the echo line and, in order, the `scad-warning` and
`scad-module-surface` diagnostics.

**CanvasNetTool_Scad_Anchors_AreReportedInJsonAndFollowThePixelSteps**: a model with an anchor on the upper left corner
of
a box (and a malformed declaration) is rendered in-process from the top at 400 by 200 with `--json`, again with
`--flip h --pad 10`, and once in text mode; the first document has the one anchor `corner` and the
`scad-anchor-invalid` diagnostic, the second has the pixel at `(400 - x + 10, y + 10)` of the first with `inside` true,
and the text mode writes no anchor on standard output.

**CanvasNetTool_Scad_Includes_AreReadRelativeToTheModelFolder**: a model that includes and uses files in a subfolder
and a model that includes a file in its parent folder (read under the default file-access policy, like OpenSCAD) each
render without notes and write their output; a model that includes a file that does not exist returns exit code 1 with
a `scad-error` message and document and writes no output.

**CanvasNetTool_Scad_Includes_AreReadFromTheModelFolderOnly**: the same fixture rendered with `--file-access roots`
(the default folders: the working directory and the folder of the model): the model with its parts below its folder
renders without notes, and the model that includes `../secret.scad` returns exit code 1 with a `file-access-denied`
message and document and writes no output.

**CanvasNetTool_Scad_ModelMistakes_AreReportedAsExpectedErrors**: a syntax error, a missing include, a failed `assert`,
garbage, a triangle limit of 1, runaway recursion, an unsupported feature with `--strict`, an unknown view, an elevation
of 100, a definition without `=`, and a triangle limit of 0 are rendered in-process; each returns exit code 1 with a
one-line message that starts with its stable error code (`scad-error`, `budget-exceeded`, `unsupported-feature`, or
`usage-error`), no stack trace, the code in the JSON document, and no output.

**CanvasNetTool_VegaLite_RenderAsProcess_DescribesAndWritesImage**: the two-bar chart is described with `info --json`
and rendered to a PNG with `render --json`, each as a real process (so the Vega-Lite assembly bundled next to the tool
is loaded); exit code 0, `info` names the `vega-lite` format and the `bar` mark, `render` names the format and the
`render` operation, and the image has the size `info` reported, a white corner, and the default mark color `#4c78a8` at
a point of the second bar computed from the layout (5 pixels of padding at the right, 50 pixels from the right edge of
the data rectangle, 15 pixels from the top).

**CanvasNetTool_SvgEmbed_RenderAsProcess_DrawsModelAndChartAndWarnsOutsideFolder**: a 240 by 120 red diagram in a
sub folder that embeds the model fixture and the chart fixture beside it, and a green `../outside.png` in the folder
above it, is rendered as a real process with `--file-access roots` (so the SVG, SCAD, and Vega-Lite assemblies bundled
next to the tool work together); exit code 0, one `image-access-denied` diagnostic in the JSON result, an image of 240
by 120, red at the corner of the diagram, white inside the chart placement (a chart keeps its own background), and red
where the denied picture would have been drawn.

**CanvasNetTool_SvgEmbed_RenderAsProcess_DrawsAnOutsidePictureUnderTheDefaultPolicy**: the same diagram rendered as a
real process without a file-access option; exit code 0, no diagnostic, and the outside picture is drawn (green).

**CanvasNetTool_Flatten_CompositeSvg_WritesFlattenedCopy**: a drawing that links the model fixture and a PNG is
flattened as a real process with `--json`; exit code 0, `flattened` true with one replaced link of format `scad`, and a
copy whose model link is a PNG data URI while the PNG link is kept.

**CanvasNetTool_Flatten_PlainSvg_ExitsZeroWithoutOutput**: a drawing without links is flattened as a real process; exit
code 0, the text starts with `nothing to flatten`, and no file is written.

**CanvasNetTool_Flatten_Errors_AreReportedAsExpectedErrors**: a drawing that links a missing model, flattened with
`--strict --json`, and the same drawing without an output, each exit with code 1 and the failure document carries
`unsupported-feature` and `usage-error`.

**CanvasNetTool_Flatten_SelfContained_CopyNeedsNoOtherFile**: a drawing with text that links a PNG photo and an SVG
panel that links the same photo is flattened into another folder as a real process with `--self-contained --json`;
exit code 0, `inlined` lists `image/png` and `image/svg+xml`, `rebased` is empty, and the copy keeps the text and names
neither the photo nor the panel (the requirement `CanvasNetTool-System-SelfContainedFlatten`).

**CanvasNetTool_PandocFilter_DocumentOnStandardInput_DrawsThePicturesInOneRun**: a Pandoc JSON document with a Mermaid
picture, a PNG picture, the text `Grüße`, and a captioned Mermaid code block is piped as raw bytes to `pandoc-filter
--json --protocol 1` run as a real process; exit code 0, nothing on standard error, the text is unchanged, the two
diagrams point at PNG files that exist and the PNG picture is unchanged, and the block is a `Figure`; a second run
writes the same bytes and the cache still holds two pictures.

**CanvasNetTool_PandocFilter_ShimProtocolAndMistakes_AreReportedAsExpectedErrors**: `pandoc-filter --write-shim` writes
the shim with `local PROTOCOL = "1"` and the line `wrote <file> (protocol 1)`; `--protocol 0` exits with code 1, the
failure document has `usage-error` and the hint `Write the shim again: dotnet canvasnet pandoc-filter --write-shim
<file>`, and standard error has the error; a model with `size=0x10` exits with code 1 and the failure document has
`pandoc-filter-error` and a message that starts with `'part.scad' has size=0x10`.

**CanvasNetTool_PandocFilter_SvgLinkingLocalPhotos_PointsAtSelfContainedCopy**: a Pandoc JSON document whose one picture
is an SVG drawing with text that links a PNG photo in a subfolder is piped to `pandoc-filter --json --protocol 1` run as
a real process; exit code 0, nothing on standard error, and the picture points at a copy in the cache that holds a
`data:image/png` link and no link to the photo.

**CanvasNetTool_PandocFilter_ChartAndModelBlocks_DrawnOnlyWhenAsked**: a Pandoc JSON document with a `vega-lite` code
block, an `{.openscad .draw}` code block with `size=40x30`, and a plain `openscad` code block is piped to
`pandoc-filter --json --protocol 1` run as a real process; exit code 0, nothing on standard error, the blocks become
`Para`, `Para`, and `CodeBlock`, and both pictures exist. A `vegalite` block `#sales` whose data URL is `sales.csv`
exits with code 1, and the failure document has `pandoc-filter-error` and a message that starts with
`'vegalite block #sales' reads the data file 'sales.csv' at line 1, but a code block has no folder to find it in`.
**CanvasNetTool_FileAccess_AllowRootAsProcess_ConfinesEveryReadingCommand**: a drawing in `site` that links a Mermaid
diagram in `site/parts` and one in `other` is given to `render`, `inspect colors`, `compare`, `montage`, and `flatten`
as real processes with `--allow-root site --json`; each exits with code 0 and reports exactly one `image-access-denied`
note, for the diagram in `other`, and the flattened copy has the allowed diagram as a PNG data URI.

**CanvasNetTool_FileAccess_MistakesAsProcess_AreUsageErrors**: `render` of an input that does not exist, as a real
process, with `--file-access everything`, with `--file-access any --allow-root <folder>`, and with an `--allow-root`
folder that does not exist; each exits with code 1 and writes the exact `usage-error` message ("'everything' is not a
value of --file-access.", "The options --file-access any and --allow-root cannot be used together.", "The folder '...'
of --allow-root does not exist."), so every mistake is reported before the input is opened.

**CanvasNetTool_VegaLite_DetectionDiagnosticsAndErrors_FollowTheContract**: in-process, a chart saved as `.json` is
described as `vega-lite` (found by its `$schema`); a chart with an unsupported mark (a `geoshape` with a `longitude`
channel) renders with exit code 0 and the `vl-mark-geoshape` diagnostic in the JSON result, and with `--strict`
returns exit code 1 with an `unsupported-feature` message
and writes no output; a malformed chart returns exit code 1 with a `vega-lite-error` message and document and writes no
output; and a plain Vega specification saved as `.json` returns exit code 1 with an `unsupported-format` message.

**RenderCommand_Run_VegaLiteLocalDataResolvesRelativeToSpecFolder** (the end-to-end evidence for the local chart data of
the system requirement, run in-process through the real command, loader, and library): a chart whose rows are in a CSV
file in a sub folder beside its specification renders, whatever the current directory is, to the same PNG bytes as the
chart with the rows inline; a chart that names a missing file returns exit code 1 with a one-line `vega-lite-error`
("was not found") and writes no output; a chart with a remote URL renders with exit code 0 and the `vl-data-remote-url`
diagnostic in the JSON result (nothing is fetched), and with `--strict` returns an `unsupported-feature` error and
writes no output; and `--data-dir` is a `usage-error`, because this release has no option for another data folder. The
self-validation suite had fifteen tests when chart data was added: no self-test was added for chart data, and the
existing `CanvasNetTool_RenderVegaLite` self-test still renders an inline chart.

**CanvasNetTool_Mermaid_RenderAsProcess_DescribesAndWritesImage**: a three-node flowchart (`flowchart LR` with `One`,
`Two`, and `Three` in a row) is listed, described, rendered, and explained by real processes (so the Mermaid assembly
bundled next to the tool is loaded): `formats --json` lists the `mermaid` format; `info --json` names the `mermaid`
format and has the `diagram` object with the type `flowchart`, `supported` true, three `nodes`, and two `edges`;
`render --json` names the format, and the PNG has exactly the size `info` reported, a white corner, and the node fill
`#ECECFF` of the default theme at (14, h/2) inside the first node; and `help mmd` (the alias) prints the topic that
starts with `Topic: Mermaid diagrams`; every process exits with 0.

**CanvasNetTool_Mermaid_PieAndGanttAsProcess_AreDrawn**: a pie chart (`Pets` with two sections) and a gantt chart (one
section with a dated task and a task `after` it, so no date needs today) are each described and rendered by real
processes: `info --json` gives the `diagram` object with the type `pie` or `gantt`, `supported` true, and two `nodes`;
`render --strict --json` exits with 0 without a diagnostic and writes a PNG of exactly the size `info` reported with a
white corner.

**CanvasNetTool_Mermaid_MindmapAsProcess_IsDrawn**: a mindmap of three nodes (the circle root `Garden` with the
children `Soil` and `Plants`) is described and rendered by real processes: `info --json` gives the `diagram` object
with the type `mindmap`, `supported` true, three `nodes`, and two `edges`; `render --strict --json` exits with 0 without
a diagnostic and writes a PNG of exactly the size `info` reported with a white corner.

**CanvasNetTool_Mermaid_PacketAsProcess_IsDrawn**: a packet diagram of three blocks over two rows (`0-15`, `+16`, and
`+8`) is described and rendered by real processes: `info --json` gives the `diagram` object with the type `packet`,
`supported` true, three `nodes`, and no `edges`, and the size 1026 by 109 pixels; `render --strict --json` exits with 0
without a diagnostic and writes a PNG of exactly that size with a white corner.

**CanvasNetTool_Mermaid_GitGraphAsProcess_IsDrawn**: a git graph of the commit `A`, the branch `dev` with the commit
`B`, and a merge of `dev` into `main` is described and rendered by real processes: `info --json` gives the `diagram`
object with the type `gitGraph`, `supported` true, the direction `LR`, three `nodes` (the commits, the merge
included), and three `edges` (the links to their parents), and the size 254 by 146 pixels; `render --strict --json`
exits with 0 without a diagnostic and writes a PNG of exactly that size with a white corner.

**CanvasNetTool_Mermaid_ErrorsAndDiagnostics_FollowTheContract**: in-process through the entry point, a diagram whose
first keyword is not a Mermaid keyword (`drawing LR`) returns exit code 1 with an `Error: mermaid-error:` line that
names `mermaid-unknown-diagram` and a `Hint:` line; a user journey diagram (`journey` titled `Ducks`, not supported)
renders with exit code 0 and an
`Unsupported: mermaid-diagram-unsupported:` line on standard error, and with `--strict` returns exit code 1 with an
`Error: unsupported-feature:` line; and `--theme dark` on an SVG file returns exit code 1 with an
`Error: usage-error:` line.

**CanvasNetTool_PlantUml_RenderAsProcess_DescribesAndWritesImage**: a two-participant sequence diagram is listed,
described, rendered, and explained by real processes (so the PlantUML assembly bundled next to the tool is loaded):
`formats --json` lists the `plantuml` format; `info --json` names the `plantuml` format and the `diagram` object
`sequence`, supported, with two nodes and two edges; `render --strict --json` writes a PNG of the size `info` reported
with a white corner and the participant fill `#E2E2F0`; and `help puml` starts with `# PlantUML diagrams`; every
process exits with 0.

**CanvasNetTool_MathMl_RenderAsProcess_DescribesAndWritesImage**: the quadratic formula is listed, described,
rendered, and explained by real processes (so the MathML assembly bundled next to the tool is loaded): `formats --json`
lists the `mathml` format; `info --json` names the `mathml` format and the `equation` object with the display `block`
and more than ten elements; `render --strict --json` reports no diagnostic and writes a PNG of the size `info` reported
with a white corner and dark ink; and `help equation` starts with `# MathML equations`; every process exits with 0.

**CanvasNetTool_MathMl_SyntaxError_IsMathMlErrorWithLocation**: an equation whose third line closes the wrong element
is rendered by a real process: it returns exit code 1 with an `Error: mathml-error: MathML syntax error:` line that
names `broken.mml:3:` and a `Hint:` line, with `--json` a failure document with the code `mathml-error`, and no output
file is written.

**CanvasNetTool_MathMl_ToolGuideBlocks_RenderStrictWithoutDiagnostics**: every equation that the tool guide writes in
a Pandoc code block of class `mathml` (the copy shown inside a `markdown` block included; there is at least one) is
rendered by a real process with `render --strict --json`: it exits with 0, reports no diagnostic, and writes the PNG.

**CanvasNetTool_Compare_IdenticalImages_ReportsZeroDifference**: two identical gray PNGs are compared as real
processes, as text with `--threshold rmse=0` (one `identical` line and the passed check) and as JSON (`identical`
true, RMSE 0, SSIM 1, PSNR null); exit code 0.

**CanvasNetTool_Compare_DifferentImages_ReportsMetricsAndGridAsJson**: two gray PNGs whose blue channels differ by 10
are compared with `--grid 2x2 --json` as a real process; one document with `ok` true, MAE 3.3333, RMSE 5.7735, a
largest channel difference of 10, 48 differing pixels, four grid cells, and three worst cells.

**CanvasNetTool_Compare_VectorAgainstReference_RendersVectorAtReferenceSize**: the SVG fixture is compared with its own
200x160 rendering with `--resize-to a`; the SVG side is loaded at 200x160 (not resampled) and the images are identical.

**CanvasNetTool_Compare_ImageOutputs_WriteDiffSideBySideAndOverlay**: `--diff`, `--side-by-side`, and `--overlay` (a
JPEG) are written together; each is listed in the output, decodes, and has the documented size (8x6, 40x6, and 8x6),
and a difference of 10 at the default gain is the heat color (120, 0, 0).

**CanvasNetTool_Compare_ThresholdMet_ExitsZero**: `--threshold rmse=10` and `ssim=0.99` are met; both checks are
printed as passed and the exit code is 0.

**CanvasNetTool_Compare_ThresholdNotMet_ExitsOneAfterWritingResultAndImages**: `--threshold rmse=1` is not met as a
real process; exit code 1, the result lines and the failed check are printed, the `threshold-failed` error and its hint
follow without a stack trace, and the `--diff` picture was written.

**CanvasNetTool_Compare_ThresholdNotMetWithJson_WritesFailureDocumentWithMetrics**: two unmet thresholds with `--json`
and `--overlay` in-process; exit code 1, the error on standard error, and on standard output one document with `ok`
false, the `threshold-failed` code, the metrics, both failed checks, and the overlay output, which exists.

**CanvasNetTool_Compare_Errors_AreReportedAsExpectedErrors**: images of two sizes without `--resize-to`, a threshold
without a value, an unknown threshold metric, an output that is an input, a missing input, and one file for two
outputs are run in-process; each returns exit code 1 with its stable code (`size-mismatch`, `usage-error`,
`same-input-output`, `input-not-found`) in the message and in the document, no stack trace, and no output.

**CanvasNetTool_Compare_SameInputsTwice_WriteIdenticalBytes**: the same comparison with all three pictures and `--json`
is run twice as a real process; the output text and the bytes of every picture are identical.

**CanvasNetTool_Montage_Images_WritesContactSheet**: a red and a blue PNG are composed as a real process; the one line
names the sheet (536x272), and each cell holds its image fitted and centered.

**CanvasNetTool_Montage_DocumentAllPagesWithLabels_WritesCellPerPage**: the two-slide presentation is composed with
`--all-pages --labels`; the JSON lists two cells labeled `source.pptx p1` and `source.pptx p2` with pages 1 and 2, a
label strip of 22 pixels, and a sheet of the size the file has.

**CanvasNetTool_Montage_Errors_AreReportedAsExpectedErrors**: an output that is an input, a corrupt input, a missing
input, a cell that is too small, a sheet that is too large (refused before the corrupt input is opened), and a missing
output are run in-process; each returns exit code 1 with its stable code in the message and in the document, and no
sheet is written.

**CanvasNetTool_Montage_SameInputsTwice_WriteIdenticalBytes**: the same labeled montage is run twice as a real process;
the output text and the bytes of the sheet are identical.

**CanvasNetTool_Help_ListsCompareAndMontage**: the top-level help lists both commands and `compare --help` and
`montage --help` show their usage lines.

**CanvasNetTool_Photo_GrayscaleThresholdLevels_WriteExpectedPixels**: a row of six pixels (red, green, blue, and the
grays 200, 100, and 50) is rendered as real processes with `--grayscale` (the luma 77, 149, 29, and the grays
unchanged), `--threshold 100` (white only for the luma above 100), `--levels 50,150` (the grays become 255, 128, 0), and
`--brightness 20` (220, 120, 70).

**CanvasNetTool_Photo_AutoLevels_StretchesContrastAndReportsPoints**: a sketch with paper at 200 and ink at 100 is
rendered with `--auto-levels --json`; the operation reports `applied`, black 100, and white 200, and the ink is black
and the paper white in the file.

**CanvasNetTool_Photo_RotateObliqueAngle_ExpandsCanvasAndFillsCorners**: a 160x100 sketch is rotated by 30 degrees with
`--rotate-fill #ff0000` and with the default; the operation reports 30 degrees and 189x167, the corners are red (and
white by default for an opaque image), and the center is still paper.

**CanvasNetTool_Photo_RotateVerbWithFill_MatchesRenderEquivalent**: `rotate <input> 30` and `rotate <input> -12.5` with
`--rotate-fill #00ff00` are run as real processes; each writes one result line and the same bytes as `render --rotate`.

**CanvasNetTool_Photo_Deskew_StraightensTiltedLinesAndReportsAngleInJson**: a sketch with six lines tilted 4 degrees is
rendered with `--deskew --rotate-fill #C8C8C8 --json`; the operation is applied with a skew between 3.5 and 4.5, the
opposite correction, and a confidence of at least 0.4; deskewing the result finds a remaining skew of at most 0.5.

**RenderCommand_Run_DeskewTooLarge_SucceedsWithReasonAndWarning**: an 8192x400 image with a two-degree skew is
rendered with `--deskew`; the command succeeds, the output remains 8192x400, JSON reports `applied:false` with the
size-limit reason, and normal output includes a non-fatal warning.

**CanvasNetTool_Photo_Trim_CropsUniformBorder**: a 100x80 block on a white image with a near-white ring around it is
trimmed with the default tolerance (the box 30,20 100x80, the file 100x80) and with `--trim-tolerance 2` (the ring is
kept, 102x82).

**CanvasNetTool_Photo_Grid_DrawsLabeledLinesAtSpacing**: a 160x100 sketch gets `--grid 20,#FF0000`; the operation
reports 8 vertical and 5 horizontal lines and labels, the pixels on a vertical and a horizontal line are red, a pixel
between the lines is unchanged, the label box at the origin changes the pixels under it, and the input file is not
modified.

**CanvasNetTool_Inspect_Colors_ReportsDominantColorsAndLumaAsJson**: `inspect colors --json` on 70 red and 30 blue
pixels as a real process; one document with the colors `#FF0000` (70 pixels, 0.7) and `#0000FF` (30), the luma minimum
29, maximum 77, mean 62.6, a histogram of 16 counts, one color with `--count 1`, and no file written.

**CanvasNetTool_Inspect_Pixel_ReportsValueAndNeighborhood**: `inspect pixel` on the gradient at `3,2 --radius 1` as a
real process; the JSON document has the point, the color and hex of the pixel, and the clipped 3x3 window at 2,1; the
text line starts `pixel 3,2 of`; after `--crop 2,1,4,4` the point `1,1` is the same pixel.

**CanvasNetTool_Inspect_Errors_AreReportedAsExpectedErrors**: a missing subcommand, a misspelled subcommand, an option
of the other subcommand, a point outside the image, a point that is not numbers, `--count` for `pixel`, and a missing
input are run in-process; each returns exit code 1 with `usage-error` (or `input-not-found`) in the message and in the
document and no stack trace.

**CanvasNetTool_Help_ListsInspectAndPhotoOptions**: the top-level help lists `inspect`, `inspect --help` shows both
usage lines, and `render --help` lists the photo options.

**CanvasNetTool_Photo_NapkinWorkflow_ChainedOperationsApplyInOrderAndReport**: the workflow of the user guide on a
400x300 tilted, low-contrast sketch: `--fit 300x300 --auto-levels --deskew --trim` reports the four operations in order
(300x225 after the fit, both corrections applied, a skew between 2.4 and 3.6, a trim box that matches the file);
`--grid 50` on the result reports the final size; and `inspect colors --auto-levels` reports `#FFFFFF` as the dominant
color.

**CanvasNetTool_Photo_SameInputsTwice_WriteIdenticalBytes**: three option sets that use the photo operations (including
Otsu, deskew, an oblique rotation, gamma, and the grid) are rendered twice in-process; the two files of each are
byte-identical.

**CanvasNetTool_HelpTopics_RunAsProcess_PrintTopicJsonAndRawExample**: as real processes, `help scad --json` exits 0 and
writes one `help` document of the kind `card` for `scad` with a body and the cards below it;
`help vega-lite --example bar` exits 0 and writes only the chart source, which parses as JSON with the mark `bar`;
`help mmd gantt` exits 0 and prints the gantt card with the command of its settings card; and `help nope` exits 1
with `Error: usage-error: Unknown help subject 'nope'.` and the list of valid subjects. This proves that the card
files and the example sources (the library's in the Viewer assembly and the tool's in the tool assembly) ship with the
tool.

**CanvasNetTool_Positions_RenderAsProcess_ReportsFeaturePixels** (`CanvasNetToolTests.Positions.cs`; the requirement
`CanvasNetTool-System-DiagramChartPositions`): as real processes, a flowchart with a filled node is rendered with
`--positions node:B --scale 2 --json` and a two-bar chart with `--positions mark:x=B --json`; each reports one
position; the written PNG has the node's fill `#CCFFCC` in the column of the node's pixel a fifth of the box height
below its top (above the label), and the bar color `#4C78A8` at the bar's pixel; the flowchart rendered with
`--positions node:Zed --strict` exits non-zero with `positions-unmatched` and writes no file. The JSON shape, the usage
errors, the mapping through the pixel steps, and the help topic are verified in the _RenderCommand_ and _HelpTopics_
unit verification designs and the _CanvasNetHelp_ unit verification design of the Viewer.

**CanvasNetTool_Bindings_RenderAndFlattenAsProcess_ResolveTheBinding** (`CanvasNetToolTests.Bindings.cs`; the
requirement `CanvasNetTool-System-SvgPositionBindings`): as real processes, a 400 by 200 figure that places a two-node
flowchart at 20,30 in a 300 by 120 box and binds a line to `node:B` renders with `--strict --json` and one `bind`
operation inside the box; `flatten --strict --json` counts one resolved binding, and the copy has no CanvasNet attribute
and the `x2` of the render; the figure bound to `node:Zed` rendered with `--strict` exits non-zero with
`svg-binding-failed` and writes no file. The card and the example are verified in the _CanvasNetHelp_ unit verification
design of the Viewer, and the JSON shape in the _FlattenCommand_ unit verification design.
