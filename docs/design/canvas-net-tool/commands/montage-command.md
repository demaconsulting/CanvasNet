### MontageCommand

![Commands Structure](CommandsView.svg)

#### Purpose

`MontageCommand` is the `montage` command: it composes images, and the pages of documents, into one contact sheet. Its
single responsibility is to turn a command line into one montage and to report the result; the planning, the loading,
the composition, and the writing are the `MontageBuilder` of the Viewer library, which uses `ContactSheet` for the
layout and the composition and `SourceLoader` for the loading. The unit is the partial class `MontageCommand` in
`MontageCommand.cs` (the run, the planning of the cells, and the reporting) and `MontageCommand.Options.cs` (the option
table and the reading of the settings). The command has no alias.

#### Data Model

**OptionTable** (`IReadOnlyList<OptionSpec>`, also the `Options` of the command): `-o`/`--output <file>`,
`--columns <N>`, `--cell <WxH>`, `--fit <mode>`, `--spacing <N>`, `--padding <N>`, `--background <color>` (opaque; its
own declaration), `--labels`, the declaration of `--page` taken from `RenderCommand.OptionTable`, `--all-pages` (its own
declaration: the one of `render` talks about output names), the declarations of `--dpi`, `--no-auto-orient`,
`--strict`, `--file-access`, `--allow-root`, the options of an OpenSCAD model, `--filter`, `--format`, `--quality`, and
`--no-clobber` taken from
`RenderCommand.OptionTable` with `RenderCommand.SpecsFor`.

**Settings** (record): the input paths in the order given, the output path, the page, `AllPages`, the resolution, the
shared `ScadViewOptions`, strict, the `FileAccessPolicy` of every input, auto-orient, the `SheetOptions` (columns, cell
size, spacing, padding, background,
labels, fit, and filter), and the `WriteOptions`.

**PlannedCell** and **PlacedCell** (the planning is private to `MontageBuilder`; the placed cell is its public
`MontageCell` record): a cell after it was drawn - its index, the index of its input, position, the `SourceInfo`, the
size as loaded, the label, and the notes of the loader.

Defaults: cell 256x256, spacing 8, padding 8, a white background, `contain`, and the number of columns that
`ContactSheet` derives from the number of cells.

#### Key Methods

**ReadSettings(reader)**: requires at least one positional argument and `-o` (the hint shows an example); rejects
`--page` together with `--all-pages`; reads `--background` with `ParseColor` and rejects a color that is not opaque;
reads `--cell` with `ParseSize` and requires each side to be at least 16 (`ContactSheet.MinCell`); reads `--columns` (1
to 64), `--spacing` and `--padding` (0 to the maximum image size), `--fit` (with `CompareCommand.ParseFit`), `--filter`,
`--format` (validated at once with `ImageWriter.ResolveFormat`, so a typo is reported before anything is loaded),
`--quality`, `--page` (`ParsePage`), `--dpi` (`ParseDpi`), the shared options of a model
(`RenderCommand.ReadScadOptions`), and the file-access policy of every input (`RenderCommand.ReadFileAccess`; under
`roots` without `--allow-root`, the default folders cover the folder of every input).

**Run(context, args)**: reads the settings; without `--all-pages` the number of cells is the number of inputs, so
`ContactSheet.CalculateLayout` is called first and a sheet that is too large is refused with `size-limit` before any
input is opened (the refusal mentions the options of the tool, which is why the call is made here); then probes every
input (`SourceLoader.Probe` under the policy), checks that model options were given only when an input is a model, and
calls `MontageBuilder.Execute(infos, request)` of the Viewer library with a `MontageRequest` built from the settings
(the output is the positional member; every other value, with the `SheetOptions`, the `WriteOptions`, and `FileAccess`,
is set explicitly, so the defaults of the records do not matter to the command). The library plans the cells, calculates
the layout (again, with the real count, so that with `--all-pages` the check happens after the page counts were read
from the headers), checks the output against every input, composes the sheet one input at a time, and publishes it (see
*MontageBuilder Unit Design*). The command reports the `MontageResult`.

**Planning, options, and labels** (performed by `MontageBuilder`): one cell for an input that is a single image or a
model; for a document, the page chosen with `--page`
(the first by default, checked with `SourceLoader.CheckPage`, whose `page-out-of-range` names the file) or, with
`--all-pages`, every page in ascending order. The cells keep the order of the inputs on the command line. The options of
one input are the resolution only for a document, the model options only for a
model, the strict and auto-orient switches, the filter, and the sheet background as the background of the loader (so
the margin of a document page that is fitted into the cell is the background of the sheet). The label is the file name
of the input (`Path.GetFileName`), followed by a space, `p`, and the page number for a
page of a document, for example `deck.pptx p2`; `ContactSheet` cuts it to the width of the cell.

**Text result**: `wrote {path} ({w}x{h} {format}, {bytes} bytes): {n} image(s) in {c} column(s)`, for example
`wrote sheet.png (1048x552 png, 52000 bytes): 6 images in 3 columns`; for an SVG sheet it ends with the modes of the
cells, `wrote sheet.svg (1048x552 svg, 52000 bytes): 6 images in 3 columns (4 vector, 2 raster)`.

**SVG output.** An output named `.svg`, or `--format svg`, writes the sheet as one SVG (see *MontageBuilder Unit
Design*): the inputs that can be written as SVG (MathML, Mermaid, PlantUML, Vega-Lite, SVG files) stay vector in their
cells and every other input is a PNG picture of its cell, with the layout, background, labels, fit, and filter of the
pixel sheet. Every option of the command is represented: the ones that concern pixels (`--filter`, `--dpi`, `--page`,
`--no-auto-orient`, the model options) apply to the PNG cells and are skipped for a vector cell, and `--quality` is for
JPEG only. The command adds nothing: it passes the format in the write options and reports the `Mode` of each cell.

**JSON result**: `ResultWriter.Success(Name, ...)` with these fields after the envelope, in this order: `tool` (`name`,
`version`); `sheet` (`width`, `height`, `columns`, `rows`, `cellWidth`, `cellHeight`, `labelHeight`, `spacing`,
`padding`, `fit`, `labels`, `background`); `cells` (for each cell `index`, `column`, `row`, `x`, `y` - the top-left
corner of its image area -, `input`, `format`, for a document `page` and `pageCount`, `loadedWidth`, `loadedHeight`,
`label` only with `--labels`, and `mode`, `vector` or `raster`: the way the cell is in an SVG sheet, `raster` for every
cell of a sheet of pixels); `outputs` (one object: `path`, `format`, `width`, `height`, `bytes`); `diagnostics` (the
notes of the loader, each with its `input`, for a document its `page`, `source`, `severity`, `code`, and `message`); and
`echo`. Without `--json` the same notes and the echo are written to standard error by `context.WriteDiagnostics`, each
note ending with its input and, for a document, its page.

**Input fragments.** Each input is probed with `SourceLoader.Probe(InputReference.Parse(path))`, so `montage
"part.scad#def.explode=0" "part.scad#def.explode=1" --labels -o m.png` draws two cells of one file, each with the
variables, view, page, or chart parameters of its own fragment over the shared options; the fragment is in the label
and in the `fragment` member of the cell of the JSON result (`input` is the file), and the warnings of a fragment are
written with the input as its origin (`part.scad#...`). The cells share a scale only when a camera is fixed
(`-D '$vpd=300'` for all, or `def.$vpd=300` in each fragment, with `$vpt` to center it); without it each cell is fitted
to its own geometry, which the help topic and the user guide say.

#### Error Handling

Command-line mistakes (no input, no output, an unknown option, a malformed or out-of-range value, a cell side below 16,
a background that is not opaque, `--page` with `--all-pages`, and a model option when no input is a model) are
`ToolException` with `usage-error`; a sheet or a size beyond the maximum is `size-limit`, found before any input is
loaded (with `--all-pages`, after the page counts were read); a page beyond the end of a document is
`page-out-of-range`; an output that is one of the inputs is `same-input-output`, an existing output with
`--no-clobber` is `output-exists`, and a path that cannot be written is `output-write-failed`; input failures come from
`SourceLoader` (`input-not-found`, `input-unreadable`, `unsupported-format`, `corrupt-input`, `unsupported-feature`,
`scad-error`, `file-access-denied`, and `budget-exceeded`; the mistakes of `--file-access` and `--allow-root` are
`usage-error` as for `render`). Every one is an expected error with exit code 1 and leaves no output. An
exception that is not a `ToolException` is a defect and propagates. Null arguments throw `ArgumentNullException`.

#### Dependencies

- **ArgumentReader** - parsing and the value grammars.
- **ResultWriter** - the JSON document.
- **Context** - the `Json` flag and `WriteLine`.
- **Program** - the tool version for the JSON result.
- **RenderCommand** and **CompareCommand** - the shared option declarations and the reading of the model options, of
  the file-access options (`ReadFileAccess`), and of `--fit`.
- **MontageBuilder**, **SourceLoader**, **ContactSheet**, and **ImageWriter** (Imaging, of the Viewer library) -
  everything that touches files and pixels.
- **SvgFlattener** (Imaging) - the names of the modes of a cell (`VectorMode`, `RasterMode`) that the text result
  counts.

#### Callers

- **CommandRegistry** - `CreateDefault` registers the command under `montage`.
