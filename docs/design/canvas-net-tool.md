# System Design

This document provides the system-level design for CanvasNetTool.

![CanvasNetTool Structure](CanvasNetToolView.svg)

## Architecture

CanvasNetTool is the `canvasnet` command-line tool, distributed as its own dotnet tool package
(`DemaConsulting.CanvasNet.Tool`, root namespace `DemaConsulting.CanvasNet.Tool`, command name
`canvasnet`). It lets people, scripts, and AI agents inspect, render, and transform images and
documents using the CanvasNet libraries, and it is designed to be driven by programs: its error
contract (exit codes, error text, stable error codes) is small, fixed, and documented.

The tool follows the DEMA Consulting tool template (a `Program` entry point, a `Context` that owns the
command line and the output channels, a self-validation mode, and safe path helpers) and adds a
`Commands` subsystem that dispatches the first non-option argument to a registered command. It is a thin command-line
shell over the `DemaConsulting.CanvasNet.Viewer` library: everything that touches an image (loading every format,
the pipeline of transformations, writing, comparing, composing a contact sheet) is done by the `Imaging` subsystem of
the `CanvasNetViewer` system, which the commands call with request records built from the command line; the tool reads
the arguments, runs the library call, and prints the result as text or as one JSON document. Its commands inspect
(`formats`, `info`), render and
transform (`render`, `convert`, `crop`, `resize`, `rotate`, `flip`, `pad`), clean up photographs and sketches (the
tone, deskew, trim, and grid operations of `render`, and `rotate` by any angle), measure (`inspect colors` and
`inspect pixel`), compare (`compare`), and compose
(`montage`) images, and draw the pictures of a Pandoc document for a documentation build (`pandoc-filter`). The system
consists of six direct units and two subsystems:

- **Program** (unit; `Program.cs` and `ToolException.cs`): the entry point. `Main` delegates to `Execute`,
  which creates the `Context`, runs the program logic, and applies the error policy. `Run` dispatches in
  priority order: version query, help, self-validation, then the selected command. `ToolException.cs` holds the
  `ToolException` of the tool, which derives from the `ViewerException` of the Viewer library and adds the command
  name, the result fields, and `FormatHint` (the `Hint:` lines of standard error). See *Program Unit
  Design* (`canvas-net-tool/program.md`).
- **Context** (unit; `Context.cs`): parses the global options in any position, captures the command name
  and the command arguments, owns standard output, standard error, and the optional log file, and derives
  the exit code. See *Context Unit Design* (`canvas-net-tool/context.md`).
- **ArgumentReader** (unit; `ArgumentReader.cs` and `ArgumentReader.Values.cs`): the command-line grammar of
  a command: reads its options and positional arguments from its option table, and parses the typed values
  (sizes, rectangles, colors, angles, flip axes, border widths, resolutions, pages, and definitions). See
  *ArgumentReader Unit Design* (`canvas-net-tool/argument-reader.md`).
- **ResultWriter** (unit; `ResultWriter.cs`): the machine contract: writes the deterministic JSON success and
  failure documents with the schema version. See *ResultWriter Unit Design* (`canvas-net-tool/result-writer.md`).
- **Validation** (unit; `Validation.cs`): the self-validation framework behind `--validate`, with the
  contractual platform-evidence self-tests and TRX/JUnit results output. See *Validation Unit Design*
  (`canvas-net-tool/validation.md`).
- **PathHelpers** (unit; `PathHelpers.cs`): the safe path combination used for temporary files. See
  *PathHelpers Unit Design* (`canvas-net-tool/path-helpers.md`).
- **Commands** (subsystem; namespace `DemaConsulting.CanvasNet.Tool.Commands`, folder `Commands/`): the
  command contract, the command registry, and the commands themselves. It is a subsystem, not a unit, because
  each family of commands is its own unit behind the shared command contract; it holds
  `CommandRegistry` (which also owns the built-in `help` command), `HelpTopics` (the tree of help cards with their
  tiny examples: the help cards of the Viewer library - the formats, style and composition, the feature positions,
  the errors, the limits, and file access - with the tool's own cards, the JSON documents and the Pandoc filter, and
  the command-line sections it adds to the library cards, embedded in the tool assembly),
  `DiscoveryCommands` (the `formats` and `info` commands), `RenderCommand` (the `render`
  command and its alias `convert`, and the verb commands `crop`, `resize`, `rotate`, `flip`, and `pad`; with
  `--positions` and `--json`, `render` reports where the features of a Mermaid diagram or a Vega-Lite chart land in the
  written image),
  `CompareCommand` (the `compare` command: exact metrics, a grid of per-cell errors, difference pictures, and
  threshold gating), `MontageCommand` (the `montage` command: a labeled contact sheet of images and document
  pages), `InspectCommand` (the read-only `inspect colors` and `inspect pixel` commands), and `FlattenCommand` (the
  `flatten` command: a copy of an SVG drawing whose links to models, charts, diagrams, and document pages are PNG
  pictures, with its SVG position bindings baked; `render` of an SVG file reports each resolved binding as a `bind`
  operation). Each of the
  five image commands (`RenderCommand`, `CompareCommand`, `MontageCommand`, `InspectCommand`, and `FlattenCommand`)
  reads its options, probes its inputs, checks the options against the kind of each input, calls the matching operation
  of the Viewer library (`ImageRenderer`, `ImageComparer`, `MontageBuilder`, `ImageInspector`, or `SvgFlattener`), and
  prints the result;
  the `ImagePipelineParser` type (in `RenderCommand`'s unit) reads the pipeline operations from the command line.
  The `PandocFilterCommand` unit (the `pandoc-filter` command) is the front end of the `PandocFilter` subsystem.
  See *Commands Subsystem Design* (`canvas-net-tool/commands.md`).
- **PandocFilter** (subsystem; namespace `DemaConsulting.CanvasNet.Tool.PandocFilter`, folder `PandocFilter/`): the
  Pandoc filter of the tool, a literal port of the former Lua filter. The Lua shim `docs/filters/canvasnet.lua` sends
  the whole Pandoc document to `pandoc-filter` once per Pandoc run; the subsystem draws its models, charts, diagrams,
  drawings, and document pages into the cache folder `generated/canvasnet` (up to a number of jobs at once, with a
  content-addressed key), rewrites the pictures and the code blocks it draws (`mermaid`, `plantuml`, `mathml`,
  `vega-lite`, and `openscad` marked `draw`), and returns the document. It holds
  `PandocAst`, `FilterPaths`, `PictureAttributes`, `DependencyHasher`, `FilterSettings`, `PictureCache`,
  `PandocFilterEngine`, and `PandocFilterShim` (the shim embedded in the tool, written with `--write-shim`, and its
  protocol). It draws each picture in-process with `RenderCommand.Execute` and `FlattenCommand.Execute`, so a picture is
  drawn exactly as `render` and `flatten` draw it. See *PandocFilter Subsystem Design*
  (`canvas-net-tool/pandoc-filter.md`).

The `Imaging` subsystem that the commands use is part of the `CanvasNetViewer` system (namespace
`DemaConsulting.CanvasNet.Viewer.Imaging`); see *Imaging Subsystem Design* (`canvas-net-viewer/imaging.md`). The tool
references the Viewer assembly (and the other library assemblies) as private assets, so the tool package bundles
them and has no package dependencies.

Dependencies inside the system are one-directional except for self-validation: `Program` calls `Context`,
`Commands`, `ResultWriter`, and `Validation`; `Validation` calls back into `Program.Run` (to exercise the tool
in-process) and uses `PathHelpers`; `Commands` uses `Context` for output, `ArgumentReader` for the command line,
`ResultWriter` for JSON results, the `Imaging` operations of the Viewer for everything that touches an image, and
`ToolException` (and the Viewer's `ViewerException`) for failures, and never calls `Program`; the `pandoc-filter`
command of `Commands` runs `PandocFilter`, which in turn calls the `Execute` routines of `RenderCommand` and
`FlattenCommand`; the Viewer knows nothing of `Commands` or `Context` and nothing of the command line.
`ArgumentReader` uses the `OptionSpec` type of `Commands` and `ViewerException`; `ResultWriter` uses
`ToolException`, `ViewerException`, and `ErrorCodes`.

### Deliberate Deviations From The Template

The template's `Program` runs one demo action. CanvasNetTool differs in these respects, each on purpose:

- **Command capture.** `Context` captures the command name and the command arguments; the template has no
  commands. Global options are honored anywhere; unknown options are rejected only before the command name,
  and after it are passed to the command, which parses its own options with `ArgumentReader`.
- **Banner policy.** The template prints the banner for every action except the version query. The banner
  here is printed only for help (without `--json`), self-validation, and an empty command line, so that a command's
  standard
  output is exactly the command's own output and can be piped or parsed.
- **Error report format.** An expected failure is reported as `Error: {code}: {message}` (plus an optional
  `Hint:` line) when it is a `ViewerException` (the tool's `ToolException` or one of the library), and as the template's
  `Error: {message}` otherwise.
- **Errors, `--silent`, and `--log`.** Errors in the global options (an unknown option before the command name, a
  missing or invalid option value) and a log file that cannot be opened are found before the `Context` exists, so they
  are always printed on standard error and never logged. Every later error goes through the `Context`, so `--silent`
  hides it and `--log` records it. The exit code is 1 either way.
- **Expected failures.** `Program.IsExpectedError` lists the exception types that are reported as an expected failure:
  `ArgumentException` and `InvalidOperationException` (which include `ViewerException` and `ToolException`), the file
  failures `IOException`, `UnauthorizedAccessException`, and `FileReferenceException`, and the data failures
  `FormatException`, `InvalidDataException`, and `JsonException`. The tool uses no network, so no HTTP exception is
  listed.
- **Output folders.** FileScope creates the missing folders of every output file the tool writes itself (the log file
  with `Scope.CreateOrReplace`, the output file of `pandoc-filter` with `Scope.WriteFile`, and the Pandoc shim); the
  results file, whose folder `PathHelpers.CreateParentDirectory` creates, is the one exception. A folder that cannot be
  created is an expected failure. The image outputs of the commands are written by the Viewer library, whose staged
  files FileScope creates with their folders.
- **JSON results.** The global `--json` option makes a command write its result as one JSON document on
  standard output (the template has no machine-readable output). With `--json` an
  expected failure is additionally written to standard output as a failure document in the same envelope, so
  that one parser handles both outcomes; the text report on standard error is unchanged. A JSON document is data,
  not chatter, so `--silent`, which silences only human-readable output, does not suppress it. The failure document is
  emitted by `Program.Execute`, which scans the raw arguments, so it also covers failures that happen before a
  `Context` exists. An unexpected exception produces no document.
- **Exit codes.** As in the template: 0 for success and 1 for any failure; there is no finer table. The
  stable error code in the message (and in the failure document) distinguishes failure kinds. A threshold that
  `compare` is asked to check and does not meet is such a failure (`threshold-failed`, exit code 1), raised only
  after the result and the requested pictures were written; with `--json` the failure document then carries the
  command's result fields (the metrics, the checks, and the outputs) after the `error` object, through
  `ToolException.ResultFields`, so that a caller needs one parse to see both the failure and the measures.
- **Unexpected exceptions.** As in the template, an unexpected exception is reported on standard error
  and re-thrown. Library and I/O exceptions that mean "bad or unsupported user input" are mapped to
  `ViewerException` at the boundary where the input is read, using an explicit list of exception types;
  everything else is a defect and escapes.

## External Interfaces

Each interface, with its direction and format, and its constraints:

- **Command line** (Inbound; `canvasnet [global options] <command> [command arguments]`): Global options are
  `-v`/`--version`, `-?`/`-h`/`--help`, `--silent`, `--validate`, `--json`, `--results <file>` (alias `--result`),
  `--depth <1-6>`, and `--log <file>`, valid in any position; the first token that is not an option or an option value
  is the command name; unknown options before the command name are an error. A command's own options are written
  `--name value`, `--name=value`, or `-a value`, and may be repeated; see *ArgumentReader Unit Design*.
- **Exit code** (Outbound; Integer): 0 for success; 1 for any failure; an unexpected exception terminates the process
  through the runtime's unhandled-exception path.
- **Standard output** (Outbound; UTF-8 text, or one single-line JSON document): The version, banner, help,
  self-validation report, or the selected command's own output; the human-readable forms are suppressed by `--silent`,
  the JSON documents are not; clean of decoration when a
  command runs. With `--json` a command writes one JSON document: `{"schemaVersion":2,"ok":true,"command":"...", ...}`,
  and so does `help` (a `kind` of `index`, `command`, `topics`, `card`, `examples`, or `example`, without the banner;
  `help <topic> [<card> ...] --example <name>` writes the raw example text only); an expected failure is written as
  `{"schemaVersion":2,"ok":false,"command":"...","error":{"code":"...","message":"...","hint":"..."}}` (`command` is
  null when no command was selected; `hint` only when there is one; no exit-code field; the failure of an unmet
  `compare` threshold appends the result fields of the command after `error`); the document is ASCII-only and
  deterministic; see *ResultWriter Unit Design*.
- **Standard error** (Outbound; UTF-8 text): `Error: {code}: {message}` and optional `Hint: {hint}` lines for expected
  failures; `Error: {message}` for argument and operation failures; `Unexpected error: {message}` before an unexpected
  exception is re-thrown; no stack trace for expected failures; red only when standard error is an interactive console;
  suppressed by `--silent` (the runtime's own report of an unexpected exception is not) except when no context could be
  created (a malformed global option, or a log file that cannot be opened), when the report is always written.
- **Log file** (Outbound; Text file): Written when `--log <file>` is given, with every line written to standard output
  or standard error whether or not `--silent` is set, including the report of an expected or unexpected failure;
  truncated at open; its missing folders are created first; failure to create a folder or to open the file is an
  expected failure.
- **Results file** (Outbound; TRX (`.trx`) or JUnit XML (`.xml`)): Written by `--validate --results <file>`, after its
  missing folders are created; any other extension, or a folder that cannot be created, is an error and no file is
  written.
- **Pandoc filter** (Inbound and outbound; Pandoc JSON document (UTF-8) on standard input and standard output):
  `pandoc-filter` is run by the Lua shim `docs/filters/canvasnet.lua` (protocol 1) with `--protocol`, `--filter-path`,
  `--format`, `--pandoc-version`, `--resource-path`, `--pandoc-output`, and `--embed-resources`; the document is read
  and written as raw UTF-8 bytes (not ASCII-only), written only on success, with the warnings in the metadata key
  `canvasnet-warnings`; a failure is the JSON failure document; the pictures are written to `generated/canvasnet` beside
  the folder of the shim; the variables `CANVASNET_TOOL`, `CANVASNET_FILE_ACCESS`, `CANVASNET_ROOTS`, and
  `CANVASNET_JOBS` apply; see *PandocFilter Subsystem Design*.

The stable error codes are `usage-error`, `operation-failed`, `input-not-found`, `input-unreadable`,
`unsupported-format`, `corrupt-input`, `unsupported-feature`, `page-out-of-range`, `image-fragment-invalid`,
`size-limit`, `same-input-output`, `output-exists`, `output-write-failed`, `scad-error`, `vega-lite-error`,
`mermaid-error`, `plantuml-error`, `mathml-error`, `budget-exceeded`, `file-access-denied`, `size-mismatch`,
`threshold-failed`,
`positions-unmatched`,
`svg-binding-failed`, and `pandoc-filter-error`
(the `ErrorCodes` type of the `ViewerException` unit of the Viewer library; see also *Program Unit Design*). A code is
never changed once
released. For a Vega-Lite chart the codes are exact: `vega-lite-error` is an invalid specification (including a
nesting or string longer than the parser limit, as the SCAD nesting limit is a `scad-error`) or a chart the library
cannot lay out or draw (including any argument failure of the library, and a local data file that is missing or not
valid; a data file the file-access mode denies is `file-access-denied`); `budget-exceeded` is a limit applied while the
chart is laid out or drawn (including the data row, data file, and data byte limits); `corrupt-input` is a
specification file longer than the limit of the library, as for an
overlong SCAD model; and `size-limit` is only a chart that lays out larger than the maximum image size. For a Mermaid
diagram `mermaid-error` is text that is not a valid diagram or a diagram the library cannot lay out or draw (with the
hint of the library); `budget-exceeded` is a limit of the library (nodes, edges, nesting, label length, layout work,
pictures, painted pixels); `corrupt-input` is a text longer than the text limit of the library; `size-limit` is a
target size larger than the maximum image size (a diagram whose natural size is larger is still drawn with a smaller
`--scale`, `--width`, or `--height`); `unsupported-feature` is a construct or a diagram type that is not drawn, with
`--strict` (without it the diagnostic `mermaid-diagram-unsupported` and an empty picture); and `usage-error` is a
`--theme` that is not a Mermaid theme or that is given for another kind of input. For a PlantUML diagram
`plantuml-error` is text that is not a valid diagram, an unknown `@start` tag, an `!include` file that is missing or
cannot be read, or a diagram the library cannot lay out (with the location and the hint of the library);
`file-access-denied` is an include the file-access mode denies; `budget-exceeded`, `corrupt-input`, `size-limit`, and
`unsupported-feature` are as for a Mermaid diagram (without `--strict` a type that is not drawn is the diagnostic
`plantuml-diagram-unsupported` and an empty picture); and `usage-error` is `--theme` or `--positions` on a PlantUML
diagram, which take no theme and report no positions. For a MathML equation `mathml-error` is text that is not a
valid equation (not well-formed XML, a document type, an unknown named reference, a root that is not `math`; an empty
file is located at line 1, column 1) or an equation the library cannot lay out, with the location, the specific
`mathml-*` code, and the hint of the library; `budget-exceeded`, `corrupt-input`, `size-limit`, and
`unsupported-feature` are as for a Mermaid diagram (without `--strict` an element, attribute, or style that is not drawn
is a diagnostic named by its `mathml-*-unsupported` code); and `usage-error` is `--theme` or `--positions` on an
equation. For `--positions` (a diagram or a
chart) `usage-error` is a malformed selector, more than the selectors allowed, the option without `--json`, or the
option for another kind of input, and `positions-unmatched` is a selector that matched nothing, with `--strict`
(without it a warning of the same code). See *SourceLoader Unit Design* for the
mapping.

## Dependencies

- **DemaConsulting.TestResults** (OTS, runtime): records the self-validation results and, through its
  `TestResults.IO` serializers, writes the TRX and JUnit files. See *DemaConsulting.TestResults OTS
  Integration Design* (`ots/test-results.md`).
- **DemaConsulting.HelpCards** (OTS, runtime): reads, composes, validates, and renders the help cards (the library
  cards of the Viewer and the tool's own cards and overlays), embeds the tool's cards at build time, and runs the
  `help` command (`HelpCli`) with the tool's JSON envelope, error object, and exit codes. See *DemaConsulting.HelpCards
  Integration Design* (`ots/help-cards.md`).
- **DemaConsulting.FileScope** (OTS, runtime; it arrives through the core package): writes and reads the files the
  tool itself touches. The log file is created with `Scope.CreateOrReplace`; the self-validation temporary folder is a
  `ScratchDirectory`; the Pandoc filter writes its shim, its `--output` file, and the text files of its cache with
  `Scope.WriteFile` (an atomic replacement that creates missing folders), deletes with `Scope.TryDelete`, and reads
  files with `Scope.TryOpenRead` and `Scope.TryReadAllBytes`. FileScope has no atomic no-clobber publish, so the
  picture cache still publishes a picture with its own rename without overwrite. See *DemaConsulting.FileScope
  Integration Design* (`ots/file-scope.md`).
- **The CanvasNet libraries** (same repository): the tool references the core `CanvasNet` package and the
  `CanvasNetSvg`, `CanvasNetPdf`, `CanvasNetPptx`, `CanvasNetVsdx`, `CanvasNetRender3D`, `CanvasNetScad`,
  `CanvasNetVegaLite`, `CanvasNetMermaid`, `CanvasNetPlantUml`, `CanvasNetMathMl`, and `CanvasNetViewer` systems. The
  tool calls the operations of the `Imaging` subsystem of `CanvasNetViewer` for everything that touches an image; that
  subsystem calls `CanvasNetViewer.CreateImageResolver` to let an SVG file embed the files beside it (the tool passes no
  extra sources: it has no plug-in mechanism), the core `Surface` and `Rgba32` types and the PNG, JPEG, BMP, TIFF, GIF,
  and JPEG 2000 codecs, the `CanvasNetSvg` system's `SvgCodec`, the `PdfDocument`, `PptxDocument`, and `VsdxDocument`
  types of the `CanvasNetPdf`, `CanvasNetPptx`, and `CanvasNetVsdx` systems, and the `ScadDocument` type of the
  `CanvasNetScad` system (with the `Camera` and `SceneRenderOptions` types of the `CanvasNetRender3D` system, which
  draws the model), and the `VegaLiteDocument` type of the `CanvasNetVegaLite` system, which parses, measures, and draws
  a chart (only its public API is used, with the options that make a render static and deterministic: UTC dates, only
  the fonts of DemaConsulting.Fonts, and no network; the data files of a chart are read by the library relative to the
  folder of the specification under the `FileAccessPolicy` the command builds from `--file-access` and `--allow-root`,
  because the chart is opened by its path and no other data folder is passed, so there is no `--data-dir` option), and
  the `MermaidDocument` type of the `CanvasNetMermaid` system, which parses, measures, and draws a diagram with only the
  fonts of DemaConsulting.Fonts and no network (the tool also reads `MermaidRenderOptions.ThemeNames` to check `--theme`
  and `MermaidLimits` for the limits it quotes in its help), and the `PlantUmlLimits` type of the `CanvasNetPlantUml`
  system for the limits it quotes in its help (the `PlantUmlDocument` that parses, measures, and draws a PlantUML
  diagram is called by the `Imaging` subsystem), and the `CanvasNetMathMl` system, whose `MathMlDocument` parses,
  measures, and draws an equation with the math font of DemaConsulting.Fonts (it is called by the `Imaging` subsystem;
  the tool uses no type of it directly and reports the `EquationFacts` of a probe, which the Viewer library fills from
  it). The core `Positions` subsystem parses the `--positions` selectors (`PositionSelection`) and supplies the
  positions the `render` command writes and the limits its help quotes. The core `Fonts` and `Rendering` subsystems also
  supply the Liberation Sans font of DemaConsulting.Fonts (through the internal `FontChain`) and the text renderer with
  which `ContactSheet` draws the labels of a contact sheet, so that labels never depend on the fonts installed on a
  machine. Each reference is a private asset of the tool project: the library assemblies are bundled into the tool
  package, and the package declares no NuGet dependency on them. The reasons are that a tool install must not require
  sibling packages (which may not be published at the same time) and that the tool and the libraries it uses are always
  released together. The integration-test job of the build workflow guards both properties: it fails if the package's
  nuspec declares any dependency (a tool package must carry everything it needs, including the third-party
  `DemaConsulting.TestResults`, `DemaConsulting.HelpCards`, `DemaConsulting.FileScope`, and `System.Numerics.Tensors`
  libraries and the transitively used `CanvasNetCharts` and `CanvasNetLayout` assemblies), if it is not a `DotnetTool`
  package, or if a library assembly (the `CanvasNetVegaLite`, `CanvasNetLayout`, `CanvasNetMermaid`,
  `CanvasNetPlantUml`, and `CanvasNetMathMl` assemblies included), the tool's dependency manifest (`.deps.json`) or
  runtime configuration file, or `DotnetToolSettings.xml` is missing from the package for any target framework. The
  package also carries the third-party license notices of the `CanvasNetVegaLite` system (the BSD-3-Clause texts of Vega
  and Vega-Lite and the ISC text of d3, with the notice README) and of the `CanvasNetMermaid` system (the notices of
  Mermaid and of the libraries it was ported from, with its notice README; its d3 text is packed as
  `Mermaid-LICENSE-d3.txt` because the chart notices already use `LICENSE-d3.txt`), of the `CanvasNetLayout` system (its
  provenance README as `Layout-third-party-README.md`; its dagre and lodash texts are the same files as Mermaid's
  `LICENSE-dagre.txt` and `LICENSE-lodash.txt`, so they are packed once) and of the `CanvasNetPlantUml` system (the MIT
  notice of PlantUML as `LICENSE-plantuml.txt`, with its provenance README as `PlantUml-third-party-README.md`) and of
  the `CanvasNetMathMl` system (the W3C Software and Document License as `LICENSE-w3c.txt` and the Unicode License v3 as
  `LICENSE-unicode.txt`, for the operator dictionary, the mapping tables, and the entity names, with its provenance
  README as `MathMl-third-party-README.md`) in its `licenses` folder, because binary distributions must reproduce them,
  and the same job checks that they are present. The test project references the libraries directly, which is what
  places their assemblies next to the tool assembly for the out-of-process system tests.

## Risk Control Measures

N/A - not a safety-classified software item. The path-traversal guard in `PathHelpers` protects the
self-validation temporary files. Commands that write user-named output files do so through the `ImageWriter` of the
Viewer library, which
refuses an output that is the input (by file identity, so also through a link or a hard link, and by real path for two
new outputs), writes through a temporary file so that a failure
while encoding never leaves a partial
output, and overwrites an existing output only when overwriting is allowed. A command that writes several outputs
touches no target until every one is encoded and then publishes them all or nothing
(`ImageWriter.PublishAll`, with rollback). The maximum image size
(`Surface.MaxDimension`, 8192 pixels per side) is enforced by the `SourceLoader` of the library before a file is decoded
or a
drawing is rendered, which bounds memory use. `compare` holds the two loaded images and one picture at a time, and
`montage` holds the sheet plus one source at a time; a sheet larger than the limit is refused before any input is
loaded.

The files a document references (SVG images, Mermaid pictures, Vega-Lite image marks and data files, OpenSCAD
includes, linked pages) are a disclosure risk: by default (`--file-access any`) the tool reads every regular local file
the user can read, as Pandoc reads images, so a document can make a picture of a file elsewhere on the machine. The
threat model is the user's own documents; for a document that is not trusted,
`--file-access roots,no-symlinks --allow-root <the document's folder>` (one more `--allow-root` for each other folder
it may use) confines every reference of every reading command. Without `--allow-root`, `roots` also allows everything
under the working directory (`DefaultRoots`), so it is not a confinement to the document's folder. The policy is one
`FileAccessPolicy` per invocation that `RenderCommand.ReadFileAccess` builds and every probe and load receives (a test
scans the source so that no probe or request is built without it). In every mode the tool never reads the network, a UNC
path, a `file:` URI with a host, or a device path, and every size and count limit holds; the inputs named on the command
line are never judged, and `info` measures under `any`. The policy is never written into the JSON result, but the
`detail` of an `image-access-denied` note holds host paths, which a service that shows notes to untrusted authors must
remove.

## Data Flow

1. The host starts the process; `Program.Main` calls `Program.Execute` with the arguments and the default
   command registry.
2. `Execute` calls `Context.Create(args)`, which parses the global options and captures the command name and
   arguments, and opens the log file when `--log` was given (creating its missing folders). An `ArgumentException` or
   `InvalidOperationException` here is an expected failure.
3. `Program.Run(context, registry)` performs the first matching action: version query (prints the bare
   version); help (the banner unless `--json` was given, then the index, or the help of the named command or topic);
   self-validation (banner,
   then `Validation.Run`); the named command (`CommandRegistry.Run`); otherwise the banner and a usage hint.
4. A command reads its arguments with `ArgumentReader` (against its option table), builds one `FileAccessPolicy` from
   `--file-access` and `--allow-root` when it reads inputs, reads its inputs under it, writes its
   results through the `Context` (as text, or through `ResultWriter` as one JSON document when `--json` was
   given), and reports an expected failure by throwing `ToolException` (or by letting the `ViewerException` of a library
   call escape, which the registry wraps in a `ToolException` with the same code, message, and hint); the registry
   records the command name on it.
5. `Execute` catches the expected failures of `Program.IsExpectedError` (`ArgumentException`,
   `InvalidOperationException` including `ViewerException` and `ToolException`, and the file and data failures), writes
   the concise report through the `Context` (so `--silent` suppresses it and `--log` records it; to standard error only
   when no context could be created) and, when `--json` was given (also with `--silent`), the failure document to
   standard output, and returns 1. Any other exception is written as an unexpected error and re-thrown. On normal
   completion `Execute` returns the context's exit code.

For the Pandoc filter, Pandoc runs the Lua shim `docs/filters/canvasnet.lua`, which starts the tool once with
`pandoc-filter` and the document on standard input; `PandocFilterCommand` checks the protocol, builds the settings of
the run, and hands the bytes to `PandocFilterEngine`, which plans every picture, draws the pictures that are not in the
cache through `RenderCommand.Execute` and `FlattenCommand.Execute`, and returns the rewritten document, which the
command writes to standard output and the shim gives back to Pandoc.

## Design Constraints

- Platform: multi-targets `net10.0` and `net11.0` (with `RollForward` set to `LatestMajor`, so a newer runtime
  also runs it; the end-of-support .NET 8 and 9 runtimes are not supported) on Windows, Linux, and macOS; the platform
  requirements are proven by the self-validation results that the installed tool writes in each job of the
  integration-test matrix. Each platform and runtime requirement cites thirteen self-tests (the version and help
  display, the formats listing, and the rendering of a raster, SVG, PDF, OpenSCAD, Vega-Lite, Mermaid, PlantUML, and
  MathML input and of a Pandoc document), so the bundled libraries are proven to load and work on every platform
  and runtime; the job runs no separate smoke steps, because their checks are part of those self-tests and
  a smoke step would leave no evidence.
- Packaging: packed as a dotnet tool with the command name `canvasnet`; the sibling libraries are
  bundled (see *Dependencies*). The help cards and their examples are embedded resources of the Viewer assembly
  (the library cards) and of the tool assembly (the tool's cards and command-line sections), so
  `canvasnet help <topic> [<card> ...]` needs no file beside the installed tool. The package readme is the repository
  README, so README links must be absolute URLs.
- Threading: a console application with no shared mutable state between invocations. The pixel operations of the photo
  tools may use row-partitioned parallel loops whose outputs are disjoint, and reduce histograms in fixed blocks that
  are merged in order, so a result never depends on the number of cores. `pandoc-filter` draws up to a number of
  pictures at once (`--jobs`, `CANVASNET_JOBS`, at most 4 by default) with stateless calls of `RenderCommand.Execute`
  and `FlattenCommand.Execute`, and writes the document, the warnings, and the cache files in document order, so they
  never depend on the scheduling. Tests that redirect the console run sequentially.
- Resource lifecycle: `Context` is `IDisposable`; callers dispose it to flush and close the log file.
- Output contract: standard output carries results and standard error carries diagnostics, so a caller may
  redirect each independently. Expected-failure messages never contain a stack trace.
- Determinism: for the same inputs, tool version, and machine, command output is deterministic; JSON documents are
  additionally independent of the current culture and the console code page (numbers use the invariant culture and
  non-ASCII characters are escaped); the metrics of `compare` are computed from exact integer sums with one final
  division, so they do not vary from run to run, the tone operations, the skew estimation, the trim, and the analysis
  use integer arithmetic (the rotation uses `double` sampling), and the labels of `montage` and `--grid` use the
  Liberation Sans of DemaConsulting.Fonts font; output that depends on installed fonts (text in SVG, PDF, PowerPoint,
  and Visio documents) may differ between machines.
- Fill and defaults of the photo operations: the corners that a rotation (and `--deskew`) exposes are filled with
  `--rotate-fill`, else with `--background` when it is given, else with opaque white when every pixel of the image is
  opaque (a photograph, a scan, or a flattened drawing, whose corners then look like paper), else transparent; the
  canvas grows to the bounding box of the rotated image. An explicitly requested rotation larger than 8192 pixels on
  a side is refused as `size-limit`; automatic deskew instead leaves an oversized correction unchanged, reports a
  reason, and emits a warning. `--trim-tolerance` defaults to 8, `--auto-levels-clip` to 1 percent, and the `--grid`
  color to `#FF00FFA0`. The `deskew` quantities: a tilt is corrected only when it is at least 0.05 degrees and its
  confidence is at least 0.4.
- Path safety: caller-supplied path components used for temporary files are validated by
  `PathHelpers.SafePathCombine`.
