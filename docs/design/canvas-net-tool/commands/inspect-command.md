### InspectCommand

![Commands Structure](CommandsView.svg)

#### Purpose

`InspectCommand` is the `inspect` command with its two subcommands: `inspect colors` reports the dominant colors and the
luma statistics of an image, `inspect pixel` reports the pixel at a point and, optionally, the pixels around it. Its
single responsibility is to turn a command line into one inspection and to report it; the loading, the transformation,
and the measuring are the `ImageInspector` of the Viewer library, which uses `SourceLoader`, `ImagePipeline`, and the
core `Surface` (`Analyze` and `Sample`). The command is **read-only**: it writes no file, so it has no output option, no
format, no overwrite policy, and no same-file check. The unit is the partial class `InspectCommand` in
`InspectCommand.cs` (the run and the results) and `InspectCommand.Options.cs` (the option table and the reading of the
settings). The command has no alias.

#### Why one command with subcommands

`CommandRegistry` is flat: a command is found by its name or an alias, and `Context` hands everything after the name to
the command. So `inspect` is registered once and takes the first positional argument as the subcommand (`colors` or
`pixel`, in any case). A missing or unknown subcommand is a `usage-error`; the hint of an unknown one suggests the
closest name with the edit distance of `CommandRegistry` (`Did you mean 'colors'?`, at a distance of at most 2) and
lists the subcommands. `inspect` is a top-level class in its own file, like `CompareCommand` and `MontageCommand`, and
not a member of `DiscoveryCommands`, which holds the two commands that never decode pixels.

#### Data Model

**OptionTable** (`IReadOnlyList<OptionSpec>`, also the `Options` of the command): every option of
`RenderCommand.OptionTable` except `--output`, `--format`, `--quality`, `--no-clobber`, `--all-pages`, and
`--positions` (the same declarations, so the grammar and the help text are those of `render`: the source options,
the options of an OpenSCAD model, `--param` of a Vega-Lite chart, `--theme` of a Mermaid diagram, and the image
pipeline with the photo tools), then `--count <N>` (the description starts `colors:`) and `--radius <R>`
(the description starts `pixel:`). An output option is therefore an unknown option.

**Settings** (record): the subcommand, the input path, the `SourceOptions` (with the `FileAccess` policy), the
`Operations` of the image pipeline, the
count (default `InspectCommand.DefaultColors`, 8), the radius (default 0), and the point (`null` for `colors`).

#### Key Methods

**ReadSettings(reader)**: reads the subcommand (the first positional argument), rejects `--radius` for `colors` and
`--count` for `pixel` (`The option --radius only applies to 'inspect pixel'.`), requires the operands that follow
(`colors`: one input file; `pixel`: an input file and a point, with an example in the hint), parses the point with
`ParsePoint` (`x,y`: two whole numbers separated by a comma; otherwise `Invalid value '...' for <x,y>`), reads `--count`
(1 to 32) and `--radius` (0 to 8), reads the source options with `RenderCommand.ReadSourceOptions` (with the input, so
the file-access options of
`render` apply with the same defaults), and parses the
pipeline with `ImagePipelineParser.Parse(reader, null, null)` (so a malformed operation is reported before anything is
decoded). The point is not checked against the image here; that needs the pixels.

**Run(context, args)**: parses the arguments with the table, reads the settings, then reports every mistake about the
input before decoding: `SourceLoader.Probe` (under the file-access policy of the source options) and the checks that
model options were given only for a model, `--param`
only for a chart, and `--theme` only for a Mermaid diagram (a PlantUML diagram and a MathML equation have no theme; the
messages of
`render`). It then calls
`ImageInspector.Execute(info, request)` of the Viewer library with an `InspectRequest` built
from the settings (the kind is the positional member; the `SourceOptions`, the operations, the count, the radius, and
the point are set explicitly as `init` properties), which checks the page, loads it (`SourceLoader.Load`, which honors
`--page`, the size options, the background,
and the EXIF orientation), runs the pipeline when there are operations (with the default border color of `render`: the
`--background`, else white for a vector source, else transparent, and the `--background` also as the fill of a
rotation), and analyzes the result (see *ImageInspector Unit Design*). The command reports the `InspectResult`. The
operations reported are those of the loader followed by those of the pipeline.

**Analysis background** (performed by `ImageInspector`): translucent pixels are flattened over the `--background` before
they are counted (over white when there is none). The loader has already composited the picture over an opaque
`--background` (a raster source is flattened over it, a drawing or a model is rendered onto it), so a pixel of the
source is never composited twice; what is still translucent was introduced by the pipeline (for example `--rotate` with
`--rotate-fill transparent`) and is flattened over the `--background`. A translucent `--background` leaves the pixels of
the loader translucent, so they are flattened over white, once, as the reported background is. The reported `background`
is the color a fully transparent pixel counts as: the `--background` when it is opaque, white when there is none, and a
translucent `--background` flattened over white (`(c * a + 255 * (255 - a) + 127) / 255` per channel;
`--background transparent` is white).

**inspect colors**: `surface.Analyze(background, count)`. Text, two lines:

```text
colors of napkin.jpg (4032x3024): #F2EFE6 71.23%, #2B2A2A 9.10%, #8A7F6B 4.00%
luma: mean 201.31, min 3, max 255, p1 24, p50 232, p99 255, otsu 118
```

(the size is that of the image after the pipeline; a share is the fraction times 100 with two decimals, in the invariant
culture). JSON (one line, this key order): `schemaVersion`, `ok`, `command`, `subcommand` (`colors`), `tool`
(`name`, `version`), `input` (`path`, `format`, `natural` with `width` and `height`, and for a document `page` and
`pageCount`), `operations` (the loader's and the pipeline's, as in the result of `render`), `image` (`width`, `height`,
`pixels`), `background` (the color used), `colors` (an array of `hex`, `r`, `g`, `b`, `pixels`, `fraction`), `luma`
(`mean`, `min`, `max`, `p1`, `p50`, `p99`, `otsu`, `histogram` with 16 counts), `diagnostics`, and `echo`.

**inspect pixel**: a point outside the image is the `usage-error` of the command, naming the point and the image size
(checked before the core `Surface.Sample` would refuse it with an `ArgumentOutOfRangeException`), then
`surface.Sample(x, y, radius)`. Text, one line, and a second line with a radius:

```text
pixel 10,20 of napkin.jpg (4032x3024): #A1B2C3 rgb(161,178,195) alpha 255 luma 176
mean of 5x5 at 8,18: #A0B1C2
```

(the hex color has the alpha pair when the pixel is not opaque; the window is the clipped rectangle that was actually
read). JSON, in this order: `schemaVersion`, `ok`, `command`, `subcommand` (`pixel`), `tool`, `input`, `operations`,
`image`, `point` (`x`, `y`), `pixel` (`r`, `g`, `b`, `a`, `hex`, `luma`), `neighborhood` only with a radius above 0
(`x`, `y`, `width`, `height` of the clipped window, `mean` as a hex color, and `pixels` as an array of rows of hex
colors), `diagnostics`, and `echo`. The pixel is reported as stored (not flattened); its luma is the luma over white.
For both subcommands, without `--json` the loader's notes and the echo are written to standard error by
`context.WriteDiagnostics` after the text lines, each note ending with the input path (and the page of a document).

**Input fragment.** The input is probed with `SourceLoader.Probe(InputReference.Parse(input))` like the input of
`render` (see *RenderCommand Unit Design*): the fragment overrides the options of the command for the input, the text
result names the input with it, and `WriteCommonFields` writes the `fragment` member of `input`.

#### Error Handling

`ToolException` with `usage-error` (subcommand, operands, options of the other subcommand, an unknown option, a
malformed value, a point that is malformed or outside the image, a setting without its operation, a model option,
`--param`, or `--theme` for another kind of input), the input codes of `SourceLoader` (`input-not-found`,
`input-unreadable`, `unsupported-format`, `corrupt-input`, `unsupported-feature` with `--strict`, `page-out-of-range`,
`size-limit`, `scad-error`, `file-access-denied`, `budget-exceeded`), and `size-limit` from the pipeline; a picture the
file-access mode denies is left out and reported as the warning `image-access-denied`. No new error code and no new exit
code. Null arguments throw `ArgumentNullException`. The registry records the command name on every `ToolException`.

#### Dependencies

- **ArgumentReader** - parsing and the value grammars.
- **ResultWriter** - the JSON document.
- **Context** - the `Json` flag and `WriteLine`.
- **Program** - the tool version for the JSON result.
- **RenderCommand** - the option table, `ReadSourceOptions`, `ScadOptionNames`, `ChartOptionNames`,
  `DiagramOptionNames`, and `WriteField`.
- **ImageInspector**, **SourceLoader**, and **ImagePipeline** (Imaging, of the Viewer library) and the core **Surface**
  (`Analyze`, `Sample`) - loading,
  transforming, and measuring.
- **CommandRegistry** - the edit distance that suggests a subcommand.

#### Callers

- **CommandRegistry** - `CreateDefault` registers the command under `inspect`.
