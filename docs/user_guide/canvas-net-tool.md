# The canvasnet Command-Line Tool

The `DemaConsulting.CanvasNet.Tool` package is a .NET tool whose command, `canvasnet`, exposes the CanvasNet libraries
on the command line. It inspects, renders, converts, transforms, compares, and composes images, drawings, document
pages, OpenSCAD models, Vega-Lite charts, Mermaid and PlantUML diagrams, and MathML equations, cleans up photographs of
sketches
(contrast, tilt, borders, and a coordinate grid), and measures their colors and pixels. It is built to be driven by
programs as well as by people: a command's standard output holds only its own result, every result can be written as one
JSON document, a failure is reported with a stable error code, and the exit code is always 0 or 1. This chapter
describes the whole contract, so that a script or an AI agent can use the tool without reading its source.

The tool is a thin command-line shell over the `DemaConsulting.CanvasNet.Viewer` library: it parses a command line into
the requests of the library's `Imaging` operations (`SourceLoader`, `ImageRenderer`, `ImageInspector`, `ImageComparer`,
and `MontageBuilder`) and prints their results. Every command in this chapter is therefore also available as a library
call, with the same behavior and the same stable error codes - see the Viewer chapter of this guide, *Doing what the
canvasnet commands do, from code*.

## Installing the Tool

The tool needs the .NET 10 or 11 runtime (the `dotnet tool` commands need the SDK). It bundles every CanvasNet
library it uses, so no other CanvasNet package has to be installed.

```bash
# Install for the current user (the canvasnet command is then on the PATH)
dotnet tool install --global DemaConsulting.CanvasNet.Tool

# Or install in a folder, or in the tool manifest of a repository
dotnet tool install DemaConsulting.CanvasNet.Tool --tool-path ./tools
dotnet new tool-manifest
dotnet tool install DemaConsulting.CanvasNet.Tool

# Check the installation
canvasnet --version
canvasnet --help
canvasnet --validate
```

Use `dotnet tool update --global DemaConsulting.CanvasNet.Tool` to update the tool and
`dotnet tool uninstall --global DemaConsulting.CanvasNet.Tool` to remove it. In a repository that uses a tool
manifest, run it as `dotnet tool run canvasnet ...`.

## Command Line Conventions

A command line has the form `canvasnet [global options] <command> [arguments and options]`. The first word that is
not an option (or the value of an option) is the command name.

- **Option forms.** A value may follow its option after a space (`--width 800`) or an equals sign (`--width=800`).
  A short alias is written the same way (`-o out.png`). Options may be placed before or after the positional
  arguments. An option that takes a value may be given **once**: giving it again (`-o a.png -o b.png`, or `-o` with
  `--output`, which are the same option) is a `usage-error` (`Option '--output' was given more than once`), so a
  mistake in a script is not hidden by the last value winning. Only an option marked repeatable (`-D`, `--param`,
  `--allow-root`, `--positions`, `--threshold` of `compare`, and the pipeline steps such as `--crop`, `--resize`, and
  `--rotate`) may be given more than once. A value may start with a dash
  (`--rotate -90`), but the name of an option is never taken as a value: in `-o --scale 2` the `-o` has no value,
  which is a `usage-error`. To use a value that is the name of an option, join it with an equals sign
  (`--output=--scale`).
- **Global options** are accepted in any position, before or after the command, but not in the place of a value:
  `-o --json out.png` is a missing value. A global option that takes a value (`--depth`, `--log`, `--results`) may
  be given once.
- **Mistakes.** An unknown option or command is an error that names the closest valid one (`Did you mean '--fit'?`).
- **Help.** `canvasnet --help` lists the commands and the help topics, `canvasnet help <command>` and
  `canvasnet <command> --help` show the usage, examples, and every option of a command, and
  `canvasnet help <topic> [<card> ...]` explains an input format or a cross-cutting subject, one short card at a time,
  and `canvasnet help --search <word>` finds the cards about a word (see *Help Topics*).
- **Files.** Paths are relative to the current directory. Wildcards are not expanded by the tool. The files a document
  references (pictures, includes, data files) are read relative to the file that names them, like Pandoc reads
  images; `--file-access` and `--allow-root` confine them (see *File Access*).

### Global Options

| Option | Meaning |
| --- | --- |
| `-v`, `--version` | Print the version (only the version) and exit (with `--json`, as a `version` document) |
| `-?`, `-h`, `--help` | Print the help of the tool or of the named command (with `--json`, as a JSON document) |
| `--json` | Write the result of the command as one JSON document on standard output |
| `--silent` | Suppress human-readable output (`--json` and files are still written; `--log` still records) |
| `--log <file>` | Also write everything that is printed, errors included, to this file (replaced if it exists) |
| `--validate` | Run the self-validation (see *Self-Validation*) |
| `--results <file>` | With `--validate`: write the results as a `.trx` (TRX) or `.xml` (JUnit) file; alias `--result` |
| `--depth <1-6>` | With `--validate`: the markdown heading depth of the report (default 1) |

### Fragments on Input Paths

An input path of `render` (and its verbs), `inspect`, `info`, `compare`, and `montage` may end in a **URL fragment**,
the same syntax as the `href` of an `<image>` in an SVG file: a `#`, then `name=value` parameters joined by `&`. It
chooses what to draw from the file, for that input only, so one file can be several inputs:

```bash
canvasnet render "report.pdf#page=3" -o page3.png
canvasnet render "chart.vl.json#param.t=5" -o chart.png
canvasnet render "flow.mmd#theme=dark" -o flow-dark.png
canvasnet render "part.scad#view=top&def.width=20" -o part-top.png
canvasnet compare "a.scad#view=top" "b.scad#view=top" --diff diff.png
canvasnet montage "assembly.scad#def.explode=0" "assembly.scad#def.explode=0.5" "assembly.scad#def.explode=1" \
  -D '$vpd=360' -D '$vpt=[0,0,50]' --labels -o explode.png
```

| Parameter | Applies to | Meaning |
| --- | --- | --- |
| `page=N` (`slide=N` for `.pptx`) | `.pdf`, `.pptx`, `.vsdx`, `.vsdm` | The page or slide from 1; replaces `--page` |
| `view=NAME` | `.scad` | `iso`, `front`, `back`, `left`, `right`, `top`, or `bottom`; replaces `--view` |
| `azimuth=DEGREES` | `.scad` | Turns the view about the Z axis, like `--azimuth`; replaces `--azimuth` |
| `elevation=DEGREES` | `.scad` | -90 to 90, like `--elevation`; replaces `--elevation` |
| `projection=TYPE` | `.scad` | `ortho`, `orthographic`, or `perspective`; replaces `--projection` |
| `def.NAME=VALUE` | `.scad` | Sets the variable `NAME` like `-D`; a vector is a JSON array (`def.$vpt=[0,0,2]`) |
| `param.NAME=VALUE` | `.vl.json`, `.vl` | Sets the chart parameter `NAME` like `--param` |
| `theme=NAME` | `.mmd`, `.mermaid` | `default`, `base`, `dark`, `forest`, or `neutral`; replaces `--theme` |

The grammar of the values is the one of the options (`-D` and `--param`) and of a link in an SVG file (see *Embedding
Images, Charts, and Models in an SVG*): the names of the parameters are not case sensitive (the name after `def.` or
`param.` is), a value is percent-decoded after the fragment is split (`%26` is an `&` inside a value, `%22` a double
quote), and a name that is given twice keeps its last value. The fragment is at most 2,048 characters and 32 parameters.

**When is a `#` a fragment?** Only when no file has the name as written. A real file called `chart#2.png` keeps working
(and wins over a file `chart` with the fragment `2.png`); otherwise the longest start of the text, up to a `#`, that
names an existing file is the file, and the rest after that `#` is the fragment. When no such file exists the
error names the file before the first `#`, and says that a file of the whole name does not exist either.

**The fragment overrides the options of the command** for its input: its page replaces `--page` (and `--all-pages`: the
input then gives that one page), its view, azimuth, elevation, and projection replace `--view`, `--azimuth`,
`--elevation`, and `--projection` (each only when the fragment sets it), its theme replaces `--theme`, and its variables
and chart parameters are merged with `-D` and `--param` by name, the fragment winning. For `compare` it wins over the
options of one side (`--a-page`, `--a-view`, `--a-define`) too. Other inputs are
not affected: `canvasnet montage "a.scad#view=top" b.scad --view front` draws `a.scad` from the top and `b.scad` from
the front.

**Quote the input in a shell.** An `&` ends a command in `bash` and `zsh` and is reserved in PowerShell, so put an
input with more than one parameter in quotes (`"part.scad#view=top&def.width=20"`); and a `$` (as in `$vpd`) in single
quotes, as in `-D '$vpd=300'`. A `#` in the middle of a word is not a comment, but one at the start of a word is.

**Mistakes and warnings.** They have the codes of an SVG link. A value that cannot be used is an **error** with the
code `image-fragment-invalid`: a vector or a JSON value that is cut short, a `def.` name that is not an identifier, an
unknown `view`, `projection`, or `theme`, an `azimuth` or `elevation` that is not a number, an elevation outside -90 to
90, a page
that is not a whole number, or a fragment over its limits. A page the file does not have is `page-out-of-range`.
Nothing is written for either. A parameter that the kind of the file does not use (`pag=2`, `page=2`
on a PNG, `def.x=1` on a chart) is the **warning** `image-fragment-unknown-parameter`, a parameter given twice with
different values is `image-fragment-duplicate-parameter`, and a `param.` name that the chart does not declare is
`vl-param-unknown` (the chart is drawn without it): they are warnings, never errors, **also with `--strict`**, so a typo
does not lose the picture, and they are in `diagnostics` of the JSON result and on standard error as
`Warning: <code>: <message>`. (`--param nope=1` on the command line is still a `vega-lite-error`, because a typo in an
option should be loud.)

**What the result says.** The text result names the input with its fragment
(`wrote out.png (...) from part.scad#def.width=20`), the `input` object of the JSON result of `render`, `inspect`,
`info`, and `compare` (and the cell of `montage`) has a `fragment` member (`path` stays the file), and
`montage --labels` writes the file name, a `#`, and the fragment under each cell (`assembly.scad#def.explode=0.5`; a
page of a document that the fragment names has no `p2` after it), so the cells of one file can be told apart. A label
wider than the cell is cut with `...`.

**A fixed camera for a montage.** The camera of a model is fitted to the geometry of each picture, so a model that grows
(an assembly that is pulled apart) is drawn smaller as it grows. To compare several versions at one scale, fix the
camera with the viewport variables: `$vpd` is the distance of the camera (for an orthographic picture the visible
height is about 0.4 times the distance, so a larger distance is a smaller picture), `$vpt` the point it looks at (the
origin by default), `$vpr` its rotation, and `$vpf` its field of view. They are variables like any other, so
`-D '$vpd=360' -D '$vpt=[0,0,50]'` (for every input of the command) or `def.$vpd=360&def.$vpt=[0,0,50]` (in a fragment)
set them. `azimuth=` and `elevation=` set the view angles in a fragment
(`'part.scad#azimuth=45&elevation=20'` is `--azimuth 45 --elevation 20`); `def.$vpr=[90-elevation,0,azimuth]` does the
same through the viewport variable:
`'part.scad#def.$vpr=[70,0,45]'` is `--azimuth 45 --elevation 20`, with the framing still automatic (quote it with
single quotes in a shell, where `$` expands inside double quotes). With `--view`, `--azimuth`, or `--elevation` (or
`view=`, `azimuth=`, or `elevation=` in the fragment) the view is explicit and `$vpr` does not set the angles: an angle
that is given is used, and the named view (`iso` without one) supplies only the angles that were not given. The picture
below is the `montage` command above, for the assembly `docs/images/showcase/explode.scad` of this repository (the
plate is as large in all three cells because the camera is fixed).

![An assembly at three explode levels, drawn by canvasnet montage with one fixed camera](../images/montage-explode.png){width=80%}

## Output, Errors, and Exit Codes

- **Standard output** carries only the result: the lines a command prints, or, with `--json`, one JSON document on one
  line. The banner (`CanvasNet Tool version ...`) is printed only for `--help` (and not with `--json`), `--validate`,
  and an empty command line, so a command's output can be piped and parsed.
- **Standard error** carries diagnostics: `Error: <code>: <message>` and an optional `Hint: <advice>` line for an
  expected failure. There is never a stack trace for an expected failure. A mistake in the global options that is
  found before the command is known (for example `canvasnet --nope`) is reported without a code, as
  `Error: <message>`; its `--json` failure document uses the code `usage-error`. With `--silent` the report is not
  printed (the exit code 1 still tells that the command failed), and with `--log` it is also written to the log
  file. The exceptions are a failure of the global options themselves, such as a malformed option or a log file that
  cannot be opened: no log or silent setting is in force yet, so it is always printed.
- **Diagnostics of a successful command** are also written to standard error, one line each, when the command is not run
  with `--json`. A feature the picture was drawn without is `Unsupported: <code>: <message>`, a questionable construct
  is `Warning: <code>: <message>`, a note for information only (severity `info`, such as `vega-lite-info` for a chart
  field without a `type`) is `Info: <code>: <message>`, and a line a SCAD model printed with `echo` is written as
  OpenSCAD prints it, `ECHO: <text>`. A note ends with where it came from in parentheses: the input, and the page of a
  document, such as `(chart.vl.json)` or `(deck.pptx, page 2)`, or for `compare` the side, `(input b)`. At most 20
  notes, and 20 echo lines, are written; the rest are counted in one line,
  `... and N more diagnostics (use --json for all)`. Control characters (such as ESC or NUL) in a line are written
  escaped (`\u001b`), so a model cannot inject terminal sequences; the `--json` values are unchanged. They do not change
  the exit code, which stays 0 (`--strict` turns an unsupported feature into an error instead; an `Info` note never
  fails, also with `--strict`), and standard output keeps only the result. `--silent` suppresses them like all other
  console output (`--log` still records them). With `--json` none are written to standard error, because the same notes
  are in the `diagnostics` and `echo` of the JSON document, and standard output stays that one document.
- **Exit codes** are the same for every command: **0** for success and **1** for any failure. The finer distinction
  is the stable error code, which is available only in the `Error:` line on standard error and in the `--json`
  failure document (see *Error Codes*); there is no other exit code to interpret.
- **Unexpected exceptions** are bugs, not user errors: a failure the tool did not anticipate (for example a defect in
  a library) is reported as `Unexpected error: <message>` on standard error and then re-thrown. The process then ends
  with the .NET unhandled-exception output (and an event log entry on Windows) and the runtime's own non-zero exit
  code. No JSON document is written for it. Please report it as a bug at
  <https://github.com/demaconsulting/CanvasNet/issues> with the command line and, if you can share it, the input file.

An example of an expected failure, in text and with `--json`:

```text
$ canvasnet render missing.png -o out.png
Error: input-not-found: 'missing.png' does not exist.
Hint: Check the path.
$ echo $?
1
```

With `--json` the same failure is also written to standard output, so that a program can
parse standard output alone in both cases; the text report on standard error is unchanged. `--silent` silences only
the human-readable report on standard error: the JSON failure document is data, not chatter, and is still written:

```json
{"schemaVersion":2,"ok":false,"command":"render","error":{"code":"input-not-found","message":"'missing.png' does not exist.","hint":"Check the path."}}
```

## Commands

| Command | Purpose |
| --- | --- |
| `formats` | List the formats the tool reads and writes, and its limits |
| `info` | Show the format, size, and properties of a file without rendering it |
| `render` (alias `convert`) | Render or convert a file to PNG, JPEG, BMP, TIFF, or SVG, with optional transformations |
| `crop` | Cut a rectangle out of an image |
| `resize` | Resample an image to an exact size |
| `rotate` | Rotate an image clockwise by any angle |
| `flip` | Mirror an image |
| `pad` | Add a border around an image |
| `compare` | Measure how much two images differ, write pictures of the differences, and check thresholds |
| `montage` | Compose images and document pages into one contact sheet |
| `inspect` | Report the dominant colors and luma statistics (`colors`), or the value of a pixel (`pixel`) |
| `flatten` | Copy an SVG drawing, its pictures as vector graphics or PNG pictures, for any SVG reader |
| `pandoc-filter` | Draw the pictures of a Pandoc document for the Lua shim of the Pandoc filter, or write the shim |

`crop`, `resize`, `rotate`, `flip`, and `pad` are `render` with one transformation placed first, so each of them takes
every option of `render` and works on every input that `render` reads (an SVG, a PDF page, an OpenSCAD model, a
Vega-Lite chart, a Mermaid or PlantUML diagram, a MathML equation, and so on, not only rasters). The photo operations
(`--grayscale`, `--deskew`, `--trim`, `--grid`, and so on; see *Photos and Sketches*) are options of `render`, so they
are available to all of these commands too, and `inspect` accepts them as well.

### Formats Read and Written

| Input | Extensions | Notes |
| --- | --- | --- |
| PNG | `.png` | Non-interlaced and Adam7-interlaced; every color type and bit depth |
| JPEG | `.jpg`, `.jpeg` | Baseline and progressive; gray, YCbCr, RGB, CMYK, YCCK; arithmetic-coded is refused |
| BMP | `.bmp` | Uncompressed 24-bit and 32-bit |
| TIFF | `.tif`, `.tiff` | 8-bit RGB, RGBA, and gray; tiled files, palettes, and CMYK are refused |
| GIF | `.gif` | The first frame only (`info` reports the frame count) |
| JPEG 2000 | `.jp2`, `.j2k`, `.j2c` | Decoding only |
| SVG | `.svg` | A common subset of SVG; the size is the intrinsic size of the drawing; `image` can embed files |
| PDF | `.pdf` | Multi-page; text uses the embedded font or a substituted font |
| PowerPoint | `.pptx` | Multi-page (slides) |
| Visio | `.vsdx`, `.vsdm` | Multi-page (drawing pages); `.vsdm` is read as `.vsdx` |
| OpenSCAD | `.scad` | A model, drawn from one viewpoint |
| Vega-Lite | `.vl.json`, `.vl` | A chart, drawn at its laid-out size (also a `.json` file with a Vega-Lite `$schema`) |
| Mermaid | `.mmd`, `.mermaid` | A flowchart, sequence, class, state, ER, pie, gantt, mindmap, packet, or git graph |
| PlantUML | `.puml`, `.plantuml`, `.pu` | Sequence, activity, class, object, state, use case, component, deployment |
| MathML | `.mml`, `.tex` | An equation of MathML Core or TeX math (`#display=inline` or `block` chooses the display) |

| Output | Extensions | Notes |
| --- | --- | --- |
| PNG | `.png` | 8-bit RGBA |
| JPEG | `.jpg`, `.jpeg` | Baseline, no alpha (flattened), quality 1-100 (default 90) |
| BMP | `.bmp` | 32-bit with alpha |
| TIFF | `.tif`, `.tiff` | Uncompressed, with alpha |

The format of an input is recognized from its content (signature bytes, or the document structure inside a ZIP package),
and the extension is used only when the content is not conclusive. A model, a chart, and a diagram are text without a
signature: a model is recognized by `.scad`, a Mermaid diagram by `.mmd` or `.mermaid`, a PlantUML diagram by `.puml`,
`.plantuml`, or `.pu`, a MathML equation by `.mml`, an equation written in TeX math by `.tex`, and a chart by the file
name suffix `.vl.json` or `.vl`, or, for a `.json` file, by a top-level Vega-Lite `$schema` property (an address under
`vega.github.io/schema/vega-lite/`) in the first 4 KiB of the file; the address in any other property does not count. A
`.json` file with the schema of plain Vega is refused as `unsupported-format` (Vega is not supported), and so is any
other `.json` file; name a chart `chart.vl.json` to have it recognized without a schema. The output format is selected
by the output extension, or by `--format png|jpeg|jpg|bmp|tiff|tif|svg`, which overrides the extension. The extension
`.svg` selects SVG output (see *Writing SVG*), as does `--format svg`. An output with neither a known extension nor
`--format` is a `usage-error`. The largest image side the tool reads or writes is **8192 pixels**; a larger size is
refused with `size-limit` before any pixels are allocated.

### formats

```text
canvasnet formats [--json]
```

Lists the input formats (with their kind, extensions, whether they have several pages, whether they are
scalable, and the help topic that describes each), the output formats, the limits, and the versions of the tool and
of the library. Use it to discover what the installed version supports; the last line points to the help topics
(`canvasnet help <topic>`), which say what each format supports, with examples and known differences.

```text
$ canvasnet formats
Input formats:
  Format     Kind      Extensions           Pages     Scalable  Help
  png        raster    .png                 single    no        help raster
  ...
  scad       model     .scad                single    yes       help scad
  vega-lite  chart     .vl.json .vl         single    yes       help vega-lite
  mermaid    diagram   .mmd .mermaid        single    yes       help mermaid
  plantuml   diagram   .puml .plantuml .pu  single    yes       help plantuml
  mathml     equation  .mml .tex            single    yes       help mathml

Output formats:
  Format  Extensions  Alpha  Quality
  png     .png        yes    no
  jpeg    .jpg .jpeg  no     yes
  ...

Limits:
  Maximum image dimension: 8192 pixels
  JPEG quality: 1-100 (default 90)

Versions:
  canvasnet tool: <version>
  CanvasNet library: <version>

Run 'canvasnet help <topic>' for supported features, examples, and known differences (for example 'canvasnet help vega-lite'). An SVG drawing can embed files of these formats with <image href>, and #page=N chooses a page of a document; see 'canvasnet help svg'. 'canvasnet flatten' writes a copy of such a drawing that any SVG reader can show.
```

The `--help` of every command (for example `canvasnet render --help` and `canvasnet formats --help`) ends with a
*See also* line that names `canvasnet help <topic>`, the topics, and `canvasnet help topics`.

### info

```text
canvasnet info <input> [--page N | --all-pages] [--json]
```

Reads only the header of a file (a model is parsed but not evaluated, and a chart or a diagram is parsed and laid out
but not drawn) and reports its properties without rendering
it, which is cheap even for a large file. The input may end in a fragment (`report.pdf#page=2`): only its page is used
(it replaces `--page` and `--all-pages`), the other parameters are checked (a value that cannot be used is an error) and
otherwise ignored, and the `input` object of the
result has a `fragment` member (see *Fragments on Input Paths*).

- A **raster image or SVG** reports its format, size in pixels (the intrinsic size for an SVG), number of channels,
  whether it has transparency, whether the tool can decode it, the frame count of a GIF, and the EXIF orientation of a
  JPEG.
- A **PDF, PPTX, or VSDX document** reports its page count and the size of a page: in pixels at 96 dpi and in points,
  plus the rotation of a PDF page and the name of a VSDX page. `--page N` selects the page (default 1, counted from 1)
  and `--all-pages` lists every page.
- An **OpenSCAD model** reports the modules and functions it defines and its `include` and `use` directives.
- A **Vega-Lite chart** reports the size it is laid out at (its natural size, the size it is drawn at by default), 4
  channels with transparency, and what its specification declares: the mark types, the data sources (inline, a URL, a
  named data set, or a generated sequence, with the row count when the text gives it), the names of its parameters, its
  title, and its schema version. To report the laid-out size the chart is measured, which reads its local data files
  from
  the folder of the specification (see *Vega-Lite Charts* below; a missing file is a `vega-lite-error`) and uses no
  network.
- A **Mermaid diagram** reports the size it is laid out at (the size of Mermaid's SVG), 4 channels with transparency,
  and what the text declares: the diagram type, whether this version draws it (`journey (not drawn by this
  version)` otherwise), the direction, the title and the accessible title, and the numbers of nodes, edges, and
  subgraphs (participants, messages, and boxes for a sequence diagram; classes, relations, and namespaces for a class
  diagram; states, transitions, and composite states for a state diagram; entities, relationships, and subgraphs for an
  entity relationship diagram; the slices of a pie chart as nodes; the tasks and sections of a gantt chart as nodes and
  subgraphs; the nodes of a mindmap and its edges, one fewer; the blocks of a packet diagram as nodes; the commits of a
  git graph as nodes and the links to their parents as edges). The diagram is laid out without the pictures of its
  nodes, so no other file is read (see *Mermaid Diagrams* below).
- A **PlantUML diagram** reports the size it is laid out at (the size of PlantUML's SVG), 4 channels with transparency,
  and what the text declares: the diagram type (`sequence`, `activity`, `class`, `object`, `state`, `usecase`,
  `component`, `deployment`, or a type that is not drawn, such as `timing`), whether this version draws it, the title,
  and the numbers of nodes, edges, and subgraphs (participants, messages, and boxes for a sequence diagram; actions,
  start, stop, end, connector, and decision nodes, arrows, and swimlanes and partitions for an activity diagram;
  classes, objects, and maps, relationships, and packages for a class or object diagram; states and pseudo-states,
  transitions, and composite states for a state diagram; elements, links, and containers for a use case, component, or
  deployment diagram). Its `!include` files are read to lay it out (see *PlantUML Diagrams* below).
- A **MathML equation** reports its natural size (laid out at the 16 pixel font size of a browser and scale 1), 4
  channels with transparency, and what the markup declares: the display it is laid out in (`block` or `inline`: the one
  `eq.mml#display=inline` names, or else the `display` attribute of its `math` element), the number of MathML elements,
  the baseline (the row of the alphabetic baseline in the natural picture, for placing it in a line of text), the text
  alternative (`alttext`), and the encodings of its annotations. No other file is read (see *MathML Equations* below). A
  TeX math file (`.tex`) is read the same way: it is `block` unless its delimiters or the fragment say `inline`, and its
  annotation is `application/x-tex`.

```text
$ canvasnet info shapes.svg
shapes.svg: svg, 100x80 px (intrinsic size), 4 channels with alpha, 303 bytes
$ canvasnet info report.pdf --all-pages
report.pdf: pdf, 2 pages, 675 bytes
  page 1: 96x64 px at 96 dpi (72x48 pt), rotation 0
  page 2: 96x64 px at 96 dpi (72x48 pt), rotation 0
$ canvasnet info part.scad
part.scad: scad, 1 module, 1 function, 0 include/use directives, 376 bytes
  module block
  function half
$ canvasnet info chart.vl.json
chart.vl.json: vega-lite, 289x264 px (laid out), 1 mark, 1 data reference, 0 parameters, title "Crates sold per stall", schema v5, 562 bytes
$ canvasnet info flow.mmd
flow.mmd: mermaid, 674x286 px (laid out), flowchart LR, 5 nodes, 5 edges, 1 subgraph, title "Order flow", 313 bytes
$ canvasnet info checkout.mmd
checkout.mmd: mermaid, 650x622 px (laid out), sequence, 3 participants, 6 messages, 0 boxes, title "Checkout", 470 bytes
$ canvasnet info library.mmd
library.mmd: mermaid, 454x957 px (laid out), class TB, 4 nodes, 3 edges, 0 subgraphs, title "Library", 563 bytes
$ canvasnet info order.mmd
order.mmd: mermaid, 558x969 px (laid out), state TB, 10 nodes, 10 edges, 1 subgraph, title "Order", 358 bytes
$ canvasnet info lending.mmd
lending.mmd: mermaid, 762x691 px (laid out), er TB, 4 nodes, 3 edges, 0 subgraphs, title "Lending", 386 bytes
$ canvasnet info pets.mmd
pets.mmd: mermaid, 595x450 px (laid out), pie, 3 nodes, 0 edges, 0 subgraphs, title "Pets adopted by volunteers", 101 bytes
$ canvasnet info plan.mmd
plan.mmd: mermaid, 784x220 px (laid out), gantt, 5 nodes, 0 edges, 2 subgraphs, title "Release plan", 365 bytes
$ canvasnet info checkout.puml
checkout.puml: plantuml, 254x354 px (laid out), sequence, 3 participants, 4 messages, 0 boxes, title "Checkout", 200 bytes
$ canvasnet info ticket.puml
ticket.puml: plantuml, 272x419 px (laid out), activity, 8 nodes, 9 edges, 0 subgraphs, title "Handling a ticket", 233 bytes
$ canvasnet info quadratic.mml
quadratic.mml: mathml, 138x44 px (laid out), equation, block, 22 elements, baseline 32, alttext "x equals minus b plus or minus the square root of b squared minus 4 a c, all over 2 a", 648 bytes
```

### render and convert

```text
canvasnet render <input> -o <output> [options]
canvasnet convert <input> -o <output> [options]
```

`render` loads one input, optionally sizes it, applies the transformations in the order written, and writes one
output file (or one per page). `convert` is another name for the same command. The input path may end in a fragment
that chooses the page, view, projection, variables, chart parameters, or diagram theme for it (`"report.pdf#page=3"`,
`"part.scad#view=top&def.width=20"`, `"chart.vl.json#param.t=5"`, `"flow.mmd#theme=dark"`), which overrides the
matching options; see *Fragments
on Input Paths*. The processing order is always:

1. **Load and size the source**: decode or draw it at its natural size, at the size set by `--dpi`, `--scale`,
   `--width`, `--height`, or `--size`, turn a JPEG upright by its EXIF orientation, and flatten a drawing over the
   background.
2. **Apply the pipeline operations** `--crop`, `--resize`, `--fit`, `--rotate`, `--flip`, `--pad`, and the photo
   operations `--grayscale`, `--invert`, `--threshold`, `--levels`, `--brightness`, `--contrast`, `--auto-levels`,
   `--deskew`, `--trim`, and `--grid`, in the order they are written on the command line. The same operation may be
   repeated.
3. **Write** the output atomically (through a temporary file in the same folder).

The options of `render` are listed below.

| Source option | Meaning |
| --- | --- |
| `--page <N>` | The page or slide of a document to draw, counted from 1 (default 1) |
| `--all-pages` | Draw every page or slide (see *Several Pages*) |
| `--dpi <D>` | Resolution of a PDF, PPTX, or VSDX page (default 96, above 0 and at most 2400; whole numbers for VSDX) |
| `--scale <factor>` | Multiply the natural size by a factor (0.001 to 8192), for example `2` or `0.5` |
| `--width <px>`, `--height <px>` | Target width or height; the other side keeps the aspect ratio unless both given |
| `--size <WxH>` | Exact target size, for example `800x600` (shorthand for both `--width` and `--height`) |
| `--background <color>` | The color that transparency is flattened over (see *Colors* and *Defaults*) |
| `--no-auto-orient` | Do not turn a JPEG upright by its EXIF orientation |
| `--strict` | Fail with `unsupported-feature` instead of skipping a picture or shape that cannot be drawn |
| `--file-access <mode>` | Which local files a document may reference: `any` (default), or see *File Access* |
| `--allow-root <folder>` | A folder the referenced files may be in; repeatable; implies `--file-access roots` |
| `--theme <name>` | The theme of a Mermaid diagram: `default`, `base`, `dark`, `forest`, or `neutral` |
| `--positions <selector>` | List where the features of a diagram or chart land (needs `--json`; repeatable) |

`--scale`, `--width`, `--height`, and `--size` conflict with one another where they overlap (`--scale` with any other,
`--size` with `--width` or `--height`); a conflict is a `usage-error`. For a vector source (SVG, document page,
model) the size is applied when drawing, so the drawing is sharp, never enlarged afterwards. For a raster source it
is a resampling, using `--filter`. When `--width` and `--height` are both given for an SVG, a document page, or a
model, the drawing is fitted inside that box, centered, and never stretched; the rest of the box is filled with the
background. With both `--width` and `--height` (or `--size`) a raster is resampled to exactly that size, so a picture
with another aspect ratio is stretched; use `--fit` to keep the aspect ratio.

| Pipeline option | Meaning |
| --- | --- |
| `--crop <geometry>` | Cut out a rectangle (see *Geometry*); repeatable |
| `--resize <WxH>` | Resample to exactly this size; repeatable |
| `--fit <WxH>` | Shrink to fit inside the box, keeping the aspect ratio; an image that already fits is unchanged |
| `--allow-upscale` | Let `--fit` also enlarge an image that is smaller than the box |
| `--rotate <degrees>` | Rotate clockwise by any angle (-90 is 270); other than a multiple of 90 grows the canvas |
| `--rotate-fill <color>` | The color of the corners that `--rotate` or `--deskew` exposes (see *Photos and Sketches*) |
| `--flip <h\|v\|both>` | Mirror left to right (`h`), top to bottom (`v`), or both |
| `--pad <N\|l,t,r,b>` | Add a border of N pixels on every side, or `l,t,r,b` pixels on the left, top, right, bottom |
| `--pad-color <color>` | The color of the border added by `--pad` (see *Defaults*) |
| `--filter <name>` | Resampling filter: `auto` (default), `nearest`, `bilinear`, `bicubic`, `lanczos3`, or `area` |

`--filter`, `--pad-color`, `--rotate-fill`, and `--allow-upscale` are settings of the whole command (each may be given
once), not steps. `--allow-upscale` without `--fit`, `--pad-color` without `--pad`, and `--rotate-fill` without
`--rotate` or `--deskew` are a `usage-error`, because they would do nothing. `--filter` also chooses how a rotation by
an oblique angle samples the image: `nearest` copies the nearest pixel, and every other value (including the
default) uses bilinear interpolation. A result larger than 8192 pixels on a side (for example by padding) is refused
with `size-limit`.

The photo operations have options of their own:

- **`--grayscale`**: Turn every pixel gray (its luma); transparency is kept.
- **`--invert`**: Invert the colors; transparency is kept.
- **`--threshold <0-255|auto>`**: Turn the image black and white: a pixel whose luma is above the level becomes white,
  the others black; `auto` chooses the level with Otsu's method.
- **`--levels <black,white[,gamma]>`**: Map the levels `black`..`white` to 0..255, with an optional gamma (0.1 to 10;
  above 1 brightens the midtones), for example `20,230` or `20,230,1.2`.
- **`--brightness <-255..255>`**: Add an amount to every color level.
- **`--contrast <-100..100>`**: Change the contrast around mid-gray by a percentage.
- **`--auto-levels`**: Stretch the levels so that the darkest and lightest pixels become black and white (ignoring 1% of
  the pixels at each end, and the corners that `--rotate` or `--deskew` filled in).
- **`--auto-levels-clip <percent>`**: The percentage of the pixels `--auto-levels` ignores at each end, 0 to 20 (default
  1); needs `--auto-levels`.
- **`--deskew`**: Find the tilt of the near-horizontal lines (within 15 degrees) and rotate the image level.
- **`--trim`**: Crop away the uniform border around the content.
- **`--trim-tolerance <0-255>`**: How far a pixel may differ from the border color and still count as border (default
  8); needs `--trim`.
- **`--grid <N[,color]>`**: Draw a labeled coordinate grid with a line every N pixels (8 to 4096) in a color (default
  `#FF00FFA0`).

These options are explained in *Photos and Sketches*. `--threshold` and `--grid` of `render` are unrelated to the
`--threshold` and `--grid` of `compare` (a metric limit and a number of cells): each command has its own.

| Output option | Meaning |
| --- | --- |
| `-o`, `--output <file>` | The output file (required); its extension selects the format, `.svg` for SVG |
| `--format <format>` | Output format `png`, `jpeg`/`jpg`, `bmp`, `tiff`/`tif`, or `svg`; wins over the extension |
| `--quality <1-100>` | JPEG quality (default 90) |
| `--no-clobber` | Fail with `output-exists` instead of replacing an existing output file |

An existing output file is replaced unless `--no-clobber` is given. The output may never be the input file
(`same-input-output`). The folder of the output is created when it does not exist.

On success `render` prints one line per output, for example
`wrote shapes.png (100x80 png, 309 bytes) from shapes.svg`, or the JSON document described in *JSON Output*.

#### Writing SVG

An output whose extension is `.svg` (in any case), or any output with `--format svg`, writes **SVG text instead of
pixels**. `--format` wins over the extension, as for the other formats: `--format svg` with an `out.png` name writes SVG
text into `out.png`, and `--format png` with an `.svg` name writes a PNG. Five kinds of input have an SVG
producer; every other input is refused with `unsupported-format` (the message names the kind of the input), and
nothing is written:

- **A MathML equation** is written as SVG at the size its picture would have as pixels (`--scale`, `--width`,
  `--height`, `--size`, and `#display=` apply, and `info` reports the natural size). The glyph of each character is a
  `text` element at its exact pen position, with `font-family` (the Noto Sans Math of DemaConsulting.Fonts first, then
  STIX Two Math, Cambria Math, Latin Modern Math, the CSS generic family `math`, and `serif`), `font-size`,
  `font-weight`, `font-style`, and `fill`; a glyph that no character stands for (a size variant or a piece of an
  assembled fence, brace, or radical, the missing-glyph box) is a `path` of its outline; fraction bars, the overbar of a
  root, table lines, backgrounds, and borders are `rect` elements. The coordinates are pixels of the picture (`width`,
  `height`, and a matching `viewBox`), the `alttext` of the equation is the `title`, and the picture is transparent
  unless `--background` gives a color (an SVG is not flattened over white). The text is real text in the named fonts, so
  its appearance in another viewer depends on the fonts installed there (the layout keeps the position of every glyph,
  but another font has other shapes and widths); turning the text into outlines is future work. The glyphs the math font
  lacks come from the standard fallback chain of DemaConsulting.Fonts, as for pixels. The warnings, the
  unsupported-feature notes, and `--strict` are those of the pixels, and the equation is drawn from the same layout, so
  the SVG and the PNG agree to within the rounding of the rasterizer when the fonts are those of DemaConsulting.Fonts.
- **A Mermaid diagram** (`.mmd` or `.mermaid`, of any drawn type) is written as SVG at the size its picture would have
  as pixels (`--scale`, `--width`, `--height`, `--size`, and `--theme` apply, and `info` reports the natural size).
  Every shape, edge, and marker of the diagram is a `path` with its `fill`, `stroke`, `stroke-width`, and
  `stroke-dasharray` (the diagram's own coordinates inside one group whose `transform` is the placement of the picture,
  and a `g` with a `translate` for each group of the diagram), the drop shadow of a box is an `feDropShadow` filter,
  every line of text is a `text` element on its baseline (the anchor of the diagram as `text-anchor`, or one `tspan` and
  an explicit `x` for each run of a line that has several, so no consumer shaping moves a run), and the pictures of its
  nodes are embedded as PNG images. The `font-family` names the Liberation face the text was measured with first
  and then its usual installed equivalents and a CSS generic family (`'Liberation Sans', Arial, Helvetica, sans-serif`,
  `'Liberation Serif', 'Times New Roman', Times, serif`, or `'Liberation Mono', 'Courier New', Courier, monospace`),
  with the size, the weight (700 for bold), the style, and the fill of the run; an underline is a thin `path` bar where
  the raster painter draws it, and a rotated line is a `g` that turns. The coordinates are pixels of the picture
  (`width`, `height`, and a matching `viewBox`), the accessibility title of the diagram (else its title) is the `title`
  of the SVG, and the role of each item is its class (`mermaid-node`, `mermaid-edge`, and so on). Like an equation, and
  as Mermaid's own SVG is, the picture is transparent unless `--background` gives a color. The warnings, the
  unsupported-feature notes, the limits of the layout, and `--strict` are those of the pixels (a picture that is not
  drawn is an error under `--strict`); the limit on painted pixels counts only the embedded pictures. `--positions` is a
  `usage-error`, because positions are positions in the pixels of a picture. The text is real text, so its appearance in
  another viewer depends on the fonts installed there (the position of every run of a line of several runs is kept); the
  SVG drawn by CanvasNet matches the raster picture to within the rounding of the rasterizer, except for the blur of the
  drop shadows, which CanvasNet's SVG renderer makes about twice as wide as the specification's.
- **A PlantUML diagram** is written as SVG at the size its picture would have as pixels (`--scale`, `--width`,
  `--height`, and `--size` apply, and `info` reports the natural size). Every shape, line, arrowhead, and decoration of
  the diagram is a `path` with its `fill`, `stroke`, `stroke-width`, and `stroke-dasharray` (the diagram's own
  coordinates inside one group whose `transform` is the placement of the picture), and every line of text is a `text`
  element on its baseline, with one `tspan` and an explicit `x` for each run of a line that has several, so no consumer
  shaping moves a run. The `font-family` names the Liberation face the text was measured with first and then its
  usual installed equivalents and a CSS generic family (`'Liberation Sans', Arial, Helvetica, sans-serif`,
  `'Liberation Serif', 'Times New Roman', Times, serif`, or `'Liberation Mono', 'Courier New', Courier, monospace`),
  with the size, the weight (700 for bold), the style, and the fill of the run; an underline or a strike is a thin
  `rect` where the raster painter draws it. The coordinates are pixels of the picture (`width`, `height`, and a matching
  `viewBox`), the `title` of the diagram is the `title` of the SVG, and the role of each item is its class
  (`plantuml-lifeline`, `plantuml-message`, and so on). Unlike an equation, the picture keeps the background of the
  diagram (white unless `skinparam backgroundColor` says otherwise) unless `--background` replaces it (`transparent`
  writes none), as for pixels. The warnings, the unsupported-feature notes, the limits of the layout, and `--strict` are
  those of the pixels; the limit on painted pixels does not apply, because nothing is painted. The text is real text, so
  its appearance in another viewer depends on the fonts installed there (the position of every run is kept); the SVG
  drawn by CanvasNet matches the raster picture to within the rounding of the rasterizer.
- **A Vega-Lite chart** (`.vl.json` or `.vl`) is written as SVG at the size its picture would have as pixels (`--scale`,
  `--width`, `--height`, `--size`, and `--param` apply, and `info` reports the natural size). Every mark of the chart is
  an element in the units of the chart inside one group whose `transform` is the placement of the picture: bars and
  backgrounds are `rect` elements (`rx` and `ry`, or a `path`, for rounded corners), rules are `line` elements, and
  lines, areas, arcs, symbols, and trails are `path` elements with their `fill`, `stroke`, `stroke-width`, and
  `stroke-dasharray`; a gradient is a `linearGradient`, a clip is a `clipPath`, and the pictures of image marks are
  embedded as PNG images. Every line of text (axis labels, titles, and legends) is a `text` element on its baseline with
  `text-anchor`, and a rotated line is a `g` that turns; the `font-family` names the Liberation face the text
  was measured with first and then its usual installed equivalents and a CSS generic family. The coordinates are pixels
  of the picture (`width`, `height`, and a matching `viewBox`), the title of the chart is the `title` of the SVG, and
  the role of each item is its class (`vl-mark-rect`, `vl-axis-label`, and so on). Like the chart as pixels, the picture
  keeps the background of the chart (white unless the specification declares another) unless `--background` replaces it
  (`transparent` writes none). The warnings, the unsupported-feature notes, the limits, and `--strict` are those of the
  pixels (the limit on painted pixels counts only the embedded pictures); `--positions` is a `usage-error`, because
  positions are positions in the pixels of a picture. The text is real text, so its appearance in another viewer depends
  on the fonts installed there; the SVG drawn by CanvasNet matches the raster picture to within the rounding of the
  rasterizer (the edge of a picture is the one exception, see *Vega-Lite SVG Export* in the Vega-Lite guide).
- **An SVG drawing** is read
  into the typed SVG model and written back as standard SVG: the style sheet is resolved into presentation attributes,
  `title` and `desc` are kept, and everything else the model does not represent is dropped and reported as an
  `unsupported` note (`svg-unsupported-element` for `foreignObject`, scripts, metadata, and animation,
  `svg-unknown-element` and `svg-foreign-namespace` for unknown and foreign elements; an `unsupported-feature` failure
  with `--strict`), and a link to another file is kept as written, not embedded (`flatten` embeds it). Malformed XML is
  `corrupt-input`.

The image operations (`--crop`, `--resize`, `--rotate`, the photo tools, and the verbs `crop`, `resize`, `rotate`,
`flip`, and `pad`) work on pixels and are a `usage-error` with an SVG output, as is `compare` with an `.svg` output
(`montage` does write an SVG contact sheet, see *montage*). The result line and the JSON `outputs` entry name the format
`svg` (`wrote eq.svg (162x26 svg, 3018 bytes) from eq.mml`), the size is that of the picture, and `canvasnet formats`
lists the output with the other formats.

```bash
canvasnet render quadratic.mml -o quadratic.svg
canvasnet render quadratic.mml --scale 2 --background white -o quadratic-2x.svg --json
canvasnet render checkout.puml -o checkout.svg
canvasnet render flow.mmd -o flow.svg
canvasnet render chart.vl.json -o chart.svg
canvasnet render drawing.svg -o clean.svg --strict
```

```bash
# Rasterize a drawing (an SVG is drawn at its intrinsic size by default)
canvasnet render drawing.svg -o drawing.png
canvasnet render drawing.svg --width 1200 -o drawing.png

# Convert between raster formats (the JPEG is flattened over white)
canvasnet convert scan.tif -o scan.png --no-clobber
canvasnet render shot.png -o shot.jpg --quality 85

# Crop a region by percent, then shrink the result to at most 800x600
canvasnet render photo.jpg --crop 10%,10%,80%,80% --fit 800x600 -o small.png

# A transparent icon: shrink into 256x256, then add an 8 pixel white border
canvasnet render logo.png --fit 256x256 --pad 8 --pad-color white -o icon.png

# A photo of a sketch: shrink, stretch the contrast, level it, crop to the drawing
canvasnet render napkin.jpg --fit 2048x2048 --auto-levels --deskew --trim -o sketch.png --json
```

#### Several Pages

A PDF, PPTX, or VSDX document draws one page at a time: the page selected with `--page` (default 1). `--all-pages`
draws every page; the output must then either contain `{page}`, which is replaced by the page number (1, 2, ...,
without zero padding), or be a directory (an existing folder, or a path that ends with `/`), in which case the files
are named `<input name>-<page>.<extension>`. Any other output name is a `usage-error`, because every page would be
written to the same file. `{page}` is also replaced when a single `--page` is given. All the outputs are checked
before the first page is drawn, so a mistake in one of them is reported before any file is written. The pages are
drawn and encoded to temporary files first, and no output is touched until every page has been drawn and encoded: if a
page fails to draw or encode (for example an unsupported feature with `--strict`), no new output is written and
existing outputs are left untouched. The outputs are then published all or nothing: each existing output is first
renamed to a temporary backup and then replaced, and if any move fails (for example an output is no longer
writable), the outputs already published are removed, every previous output is restored, and the error is reported.
The backups are deleted once all the outputs are published. In the rare case that restoring a previous output itself
fails, the error names the backup file that still holds its content. The JSON result lists one entry per
page in `outputs`. An input that is not a document accepts `--all-pages` and writes its one output as given.

```bash
canvasnet render report.pdf --page 2 --dpi 150 -o page2.png
canvasnet render slides.pptx --all-pages -o 'out/slide-{page}.png'
canvasnet render slides.pptx --all-pages -o out/
```

The quotes around `{page}` keep a shell from expanding the braces. The size of a document page is its size in points
times the resolution divided by 72 (a 72 by 48 point PDF page is 96 by 64 pixels at 96 dpi and 192 by 128 at 192 dpi).

#### OpenSCAD Models

An OpenSCAD model (`.scad`) is evaluated and drawn from one viewpoint as a still image, at **800 by 800 pixels**
unless `--scale`, `--width`, `--height`, or `--size` is given (the picture is never stretched: the camera fits the
aspect ratio). Only a single view is drawn per command; run the command once per view to get several. A model can also
be drawn inside an SVG diagram with `<image href="part.scad" .../>` (see *Embedding Images, Charts, and Models in an
SVG* and `canvasnet help svg`).

| Model option | Meaning |
| --- | --- |
| `--view <name>` | `iso`, `front`, `back`, `left`, `right`, `top`, or `bottom` (see below for the default) |
| `--azimuth <degrees>` | Replace the azimuth of the view: degrees about the Z axis, 0 from the front |
| `--elevation <degrees>` | Replace the elevation of the view: degrees above the XY plane, -90 to 90 |
| `--projection <type>` | `ortho` (default) or `perspective`; it changes only the projection, not the view |
| `-D <name=value>`, `--define` | Set a variable of the model, as `-D width=20`; repeatable (see below) |
| `--time <T>` | The value of `$t`, the animation time (default 0) |
| `--default-color <color>` | The color of surfaces the model does not color (default gray) |
| `--max-triangles <N>` | The most triangles the model may produce (default 5,000,000) |

The named views are orthographic and look at the model from the stated side with Z pointing up:

| View | Azimuth | Elevation | Looks at the model from |
| --- | --- | --- | --- |
| `iso` | 45 | 35.264 | A front corner, above (isometric) |
| `front` | 0 | 0 | The front |
| `back` | 180 | 0 | The back |
| `right` | 90 | 0 | The right |
| `left` | 270 | 0 | The left |
| `top` | 0 | 90 | Above |
| `bottom` | 0 | -90 | Below |

`--azimuth` and `--elevation` replace the angles of the selected view (or of `iso`), so `--azimuth 30 --elevation 20`
gives a free viewpoint. Model options given for an input that is not a model are a `usage-error`.

**Who chooses the view.** Without `--view`, `--azimuth`, and `--elevation`, the library chooses: the isometric view
(`iso`) for a 3D model, a flat top-down picture for a model that is entirely 2D (for example a drawing sheet made of
`projection()` shapes: orthographic, fitted with a margin, one flat gray unless the model uses `color()`), or the
view that the model itself sets with its own `$vpr`, `$vpt`, `$vpd`, or `$vpf` assignment. Any of the three options
(also `--view iso`) makes the view explicit, and then it wins over the model and over the flat default.
`--projection` alone does not make the view explicit. The `render` entry of the `operations` in the JSON result
reports what was used (see *JSON Output*).

**Viewport variables.** A model sees the camera of its picture in `$vpt` (target), `$vpr` (rotation in degrees),
`$vpd` (distance), and `$vpf` (vertical field of view in degrees), so `translate($vpt) rotate($vpr)` places an object
facing the camera. An explicit `--view`, `--azimuth`, or `--elevation` sets `$vpr` for the model; otherwise the
model's own assignment at the top level of the file wins over the default. `-D` can define vectors, so `$vpr` and
`$vpt` can be set from the command line too (`-D '$vpt=[0,0,20]'`, see *Fragments on Input Paths* for a fixed
camera), and so can a scalar such as `-D '$vpd=200'`. The camera is chosen after
the model is built, so the model sees the defaults of the variables it does not assign.

The value of `-D name=value` is a **number** (`-D width=20`, `-D ratio=0.5`), a **boolean** (`-D debug=true`),
**text** (`-D label=hello`; the text may be put in quotes), or a **vector** written as a JSON array of numbers,
booleans, `null`, double-quoted text, and vectors (`-D 'origin=[0,0,20]'`; an object is refused). Other expressions are
not accepted. If a name
is given twice, the later definition wins. A name that is not a valid variable name is a `usage-error`. A model that an
SVG
diagram embeds takes its variables from the link instead, with the same grammar: `<image href="part.scad#def.width=20"
.../>`
(see *Embedding Images, Charts, and Models in an SVG*), and so does a model on the command line:
`canvasnet render "part.scad#def.width=20" -o part.png` (see *Fragments on Input Paths*).

The `include <file>` and `use <file>` directives of a model are read relative to the file that names them. Any local
file can be named, as in OpenSCAD, unless `--file-access` says otherwise (see *File Access*); an include the mode denies
is the error `file-access-denied`, which names the include as written. An include that names a missing file, or a
circular include, is an error (`scad-error`) rather than being skipped, because
a picture drawn without a file it asked for would be silently wrong. The same holds for a model that an SVG file embeds
with an `<image>` element: its missing include fails the render naming the link, where earlier versions only warned
and drew the model without the file (a deliberate change). A syntax error is also a `scad-error`, with the
file, line, and column of the mistake. A model that would produce more triangles than `--max-triangles` fails with
`budget-exceeded`.

A construct the model uses but the renderer does not support (for example `import`, `surface`, or `offset`) is left
out and reported in the `diagnostics` of the JSON result (and, without `--json`, as an `Unsupported:` line on standard
error). With `--strict` it is a failure instead
(`unsupported-feature`). The `echo` output of a model is returned in the `echo` list of the JSON result (and, without
`--json`, written to standard error as `ECHO: <text>`).

A model's `text()` is drawn with the Liberation Sans font of DemaConsulting.Fonts, so lettering looks the same on every
machine; a model that names another font with `font = "..."` finds it among the fonts installed on the machine that runs
the tool (then among the families of the standard font chain; a family that is nowhere gives a warning), so such a
drawing can differ from machine to machine. The tool has no option for font folders. A character that the font lacks
(`∝`, `≫`, arrows, math signs) is taken from the standard fallback fonts of DemaConsulting.Fonts, so it does not depend
on the machine; a character that no font of the chain covers draws the missing-glyph box and gives one warning for that
`text()` (and, in a Vega-Lite chart, the warning `vl-text-missing-glyph`, which never fails the render).

```bash
canvasnet render part.scad --view top -D width=30 -o part-top.png --json
canvasnet render part.scad --azimuth 30 --elevation 20 --projection perspective -o part.png
canvasnet render part.scad --view front --size 400x400 --background transparent -o front.png
```

A drawing sheet that a model builds from `projection()` shapes is entirely 2D, so it needs no view option: the
library draws it flat from above.

```bash
canvasnet render sheet.scad -o sheet.png
```

**Contrast of a drawing.** The shapes of a flat drawing are a neutral gray on a white background unless the model
colors them. There are three ways to get a stronger drawing, and they can be combined:

- `--default-color <color>` colors every shape the model does not color, for example `--default-color black`. Its alpha
  is ignored.
- `color("black")` in the model colors a shape itself and wins over `--default-color`; the alpha of a `color()` is
  honored. Put it **outside** the projection, as in `color("black") projection() block();`, because `projection()`
  drops the colors that are inside it (and warns).
- `--background <color>` chooses the color the picture is flattened over: white by default for a model, `black`,
  `#RRGGBB`, `#RRGGBBAA`, or `transparent`, which keeps the alpha channel (use a format that has one, such as PNG).

```bash
canvasnet render sheet.scad --default-color black --background white -o sheet.png
canvasnet render sheet.scad --default-color black --background transparent -o sheet.png
```

**Anchors: where are the named points in the picture?** A model can name points with
`echo("anchor", "name", [x, y, z]);` (see the Scad user guide for the rules). With `--json`, the result of rendering a
model has an `anchors` array (no other kind of input has one, and the text output is unchanged: the declarations are
ordinary `ECHO:` lines on standard error):

```json
"anchors": [
  { "name": "corner", "point": [0, 0, 5], "pixel": [96.5, 304], "inside": true },
  { "name": "hole-center", "point": [15, 10, 5], "pixel": [300, 200.25], "inside": true }
]
```

`point` is the world point (the enclosing transforms of the model applied). `pixel` is the position in the **written**
image in pixels from its top-left corner, projected with the camera that drew the picture (perspective included),
rounded to three decimals; it is continuous: pixel `i` spans `[i, i + 1)`, so the center of the first pixel is
`[0.5, 0.5]` and the lower right corner of a 600 by 400 image is `[600, 400]`. `inside` is true when `pixel` lies in the
written image. The anchors are in echo order and duplicate names are kept; a malformed declaration is not in the array
but a `scad-warning` diagnostic whose message starts with `scad-anchor-invalid`.

The pixel follows the pixel steps of the command line, so it stays on the same spot of the processed picture:
`--crop`, `--trim`, `--resize`, `--fit`, `--pad`, `--flip`, and `--rotate` (an angle that is not a multiple of 90
rotates about the center onto the larger canvas), and `--scale`, `--size`, `--width`, and `--height` change the size
of the render itself. A crop can leave an anchor outside the picture: its `pixel` is still given, with `inside` false.
`pixel` is `null` (and `inside` false) for a point behind a perspective camera, and after a `--deskew` that corrected
the
image, because the correction moved the pixels in a way that is not followed. `pixel` says where a point projects, not
whether it is visible: a point behind other geometry still has one.

A callout workflow: render the model with `--json`, read the `anchors`, and draw leader lines and labels in an SVG that
embeds the PNG (or draw them with the pixel positions in any drawing tool), for example a text at `pixel + [20, -20]`
connected to `pixel` with a line.

```bash
canvasnet render part.scad --view top --size 600x400 -o part.png --json
```

A Mermaid diagram or a Vega-Lite chart has no anchors; it reports the features that `--positions` selects instead (see
*Feature Positions*).

#### Vega-Lite Charts

A Vega-Lite chart (`.vl.json` or `.vl`, or a `.json` file with a Vega-Lite `$schema`) is drawn as a still image at the
size the specification lays out (its `width` and `height` plus its axes, title, and padding; `info` reports it), or at
the
size the size options ask for: `--scale` multiplies the layout, `--width` or `--height` fits the chart (keeping its
aspect
ratio), and `--size WxH` fits it inside that box and centers it. The chart is always drawn sharply at the final size,
not
enlarged afterwards, so text and lines stay crisp. The one option of a chart is `--param` (below): there is no option to
set
data or configuration, and the model options (`-D`, `--view`, ...) given with a chart are a `usage-error`. A
chart has one page, so `--page` beyond 1 is `page-out-of-range`. A chart can also be drawn inside an SVG diagram with
`<image href="chart.vl.json" .../>` (see *Embedding Images, Charts, and Models in an SVG* and `canvasnet help svg`).

**Parameters.** `--param <name=value>` replaces the default value of a parameter (`params`) of the specification; it is
repeatable and the later value of a name wins. The value is read as follows: a **number** (`--param cutoff=50`),
`true`, `false`, or `null`, **text** (`--param region=EU`, in single quotes when it has spaces), or **JSON** when it
starts with
`{`, `[`, or `"` - a JSON array or object is how a **selection** parameter takes its initial state, exactly as in the
specification (`--param brush={"x":[2,6]}` for an interval selection; quote it for your shell, for example
`--param 'brush={"x":[2,6]}'` in bash, zsh, and PowerShell). The value replaces the
whole definition of the parameter (its `value` and its `expr`). A name the specification does not declare is a
`vega-lite-error`
that names it and lists the declared ones, a value that starts like JSON and is not valid JSON is a `usage-error`, and
the
option on an input that is not a chart is a `usage-error`. The chart is laid out again with the values, so its natural
size
(the `natural` of the JSON result, and the base of `--scale`, `--width`, and `--height`) is that of the parameterized
chart, and
the `render` operation of the JSON result lists them as `params` (`["brush={\"x\":[2,6]}","cutoff=50"]`, in name order).
`render`, its verbs (`resize`, ...), and `inspect` take the option; `compare` and `montage` do not.

```bash
canvasnet render chart.vl.json --param cutoff=50 -o chart.png
canvasnet render chart.vl.json --param 'brush={"x":[2,6]}' --param region=EU -o brushed.png --json
```

The background is the one the chart declares (white when it declares none); `--background <color>` replaces it, and
`--background transparent` gives a transparent picture. The picture is static and the same on every machine: dates are
in
UTC, only the fonts of DemaConsulting.Fonts are used (so the lettering does not depend on the installed fonts), and
nothing
is read from the network.

**Data files.** A chart's rows can be inline (`data.values`), generated (`data.sequence`), or in a file next to the
specification. A `data.url` that is a **relative path** (`"data": {"url": "stalls.csv"}`) is read **relative to the
folder of the specification**, whatever the current directory is, so a chart and its data can be moved together; an
absolute path, a drive path, and a `file:` URI without a host are local files too. The
format
is chosen by `format.type` (`json`, `csv`, `tsv`, or `dsv`, a DSV naming its one-character `format.delimiter`) or else
by
the extension (`.csv`, `.tsv`; anything else is JSON), as in Vega-Lite, and the
files are read as UTF-8 text. As in Vega, delimited text is **not type-inferred**: every cell stays a string unless the
chart's `format.parse` is `"auto"` or names fields (quantitative encodings still read numeric text as numbers when they
draw it). The tool has **no option to name another data folder** (there is no `--data-dir`; such an
option is a `usage-error`), and the library's extra data paths and named datasets are not available from the command
line. Which local files may be read is chosen with `--file-access` (every regular local file by default; see *File
Access*): a data file the mode denies is the error `file-access-denied`. A local data
file that is missing, unreadable, not valid UTF-8, or not valid JSON or delimited text is a `vega-lite-error`
that names the file, line,
and column of the `url` (also with `--strict`), never an empty chart. A **remote** `url` (a scheme such as `https:`, a
network path that starts with two slashes, or a `file:` URI with a host) is **never fetched or opened**: it is
reported as the diagnostic `vl-data-remote-url` and the
chart is
drawn with an empty dataset (`--strict` makes it an `unsupported-feature` failure). `info` measures the chart, so it
reads
the same data files. See *Vega-Lite Data* in the CanvasNet User Guide for the CSV, TSV, DSV, and JSON rules, the
`format.parse` rules, and the limits (at most 64 files, 64 MiB per file, and 1,000,000 rows).

**Pictures.** The `image` mark draws pictures that lie **next to the specification**: `"url": "icon.png"` (a field, a
datum, or a value of the `url` channel, or the `url` of the mark). The tool wires the same folder resolver that draws
the pictures of an SVG, relative to the folder of the specification, so the link can name a PNG or JPEG, an
SVG file, an OpenSCAD model (`"url": "part.scad"`), a page of a document (`"url": "report.pdf#page=2"`), a Mermaid
diagram (`"url": "flow.mmd#theme=dark"`), or another chart. A network URL is **never fetched**: the picture is not
drawn and the diagnostic `svg-image-unresolved` names the link (`--strict` makes it an `unsupported-feature` failure).
A local file the file-access mode denies is the warning `image-access-denied` (`file-access-denied` with `--strict`). A
picture that is found but is broken is the error of its own format, naming
the chart and the picture; more than 256 different pictures (`MaxImages`) in one chart is `budget-exceeded`. The
pictures that were
drawn are listed as operations and notes (`(chart.vl.json)`), as for an SVG. `info` measures the chart without loading
any picture.
See *Vega-Lite Image Marks* in the CanvasNet User Guide.

The library draws a defined subset of Vega-Lite. A construct it recognizes but cannot draw yet (for example a mark or
channel it has not implemented) is left out and reported in the `diagnostics` of the JSON result (without `--json`, as a
line on standard error such as `Unsupported: vl-channel-shape: <message>`), with the stable `vl-*`
identifier of the feature as the `code` and the file, line, column, and JSON pointer of the construct in the message;
`--strict` makes the first such construct a failure (`unsupported-feature`) instead. Questionable but harmless input (a
property Vega-Lite does not define, a `$schema` of another version) is a `vega-lite-warning` diagnostic.

A specification that is not valid JSON, has a property of the wrong type, is nested deeper than the parser allows, has
a string longer than the parser allows, or is plain Vega named like a chart is a
`vega-lite-error` that names the file, line, and column; so is a chart that cannot be laid out or drawn (for example
data
that does not fit the encoding). A chart that exceeds a limit of the library while it is laid out or drawn (too many
data rows, data files, or data bytes, scene items, painted pixels, or ticks) fails with `budget-exceeded`; a
specification file
longer than the library reads
(4,194,304 characters) is `corrupt-input`, as an overlong OpenSCAD model is; and a chart that lays out larger
than 8192 pixels on a side is `size-limit` (nothing else is).

```bash
canvasnet info chart.vl.json --json
canvasnet render chart.vl.json -o chart.png
canvasnet render charts/stalls.vl.json -o stalls.png   # reads charts/stalls.csv (the url "stalls.csv") beside the specification
canvasnet render chart.vl.json --scale 2 --background "#f4f4f4" -o chart-large.png --json
canvasnet render chart.vl.json --strict -o chart.png
```

#### Mermaid Diagrams

A Mermaid diagram (`.mmd` or `.mermaid`) is drawn as a still image with Mermaid's own layout (a port of the dagre
layout Mermaid uses), at the size of the SVG that Mermaid would make for it (`info` reports it), or at the size the
size options ask for: `--scale` multiplies it, `--width` or `--height` fits the diagram (keeping its aspect ratio), and
`--size WxH` fits it inside that box and centers it. The diagram is drawn sharply at the final size. A diagram has one
page, and the model and chart options (`-D`, `--view`, `--param`, ...) given with a diagram are a `usage-error`. A
diagram can also be drawn inside an SVG drawing with `<image href="flow.mmd" .../>`.

This version draws **flowcharts** (`flowchart` and `graph`): every shape, link, subgraph, label, style, and theme of the
Mermaid 11 flowchart language. It also draws **sequence diagrams** (`sequenceDiagram`), laid out with a port of
Mermaid's sequence renderer: participants and their eight types, boxes, every arrow, activations, notes, the blocks
(`loop`, `alt`, `opt`, `par`, `critical`, `break`, and `rect`), `autonumber`, and the sequence settings. **Class
diagrams** (`classDiagram`) are laid out with the same dagre layout as a flowchart: classes with their
annotations, attributes, and methods, generics, every kind of relation with its markers, cardinalities, and labels,
lollipop interfaces, namespaces, notes, styles, and the class settings. **State diagrams** (`stateDiagram-v2` and
`stateDiagram`) are laid out the same way: states with descriptions, transitions with labels, start and end states,
composite states with their own direction, concurrent regions, fork, join, and choice states, notes, styles, and the
state settings. **Entity relationship diagrams** (`erDiagram`) are too: entities with their tables of attributes,
keys, and comments, aliases, relationships with every cardinality marker, identifying and non-identifying lines,
subgraphs, styles, and the entity relationship settings. **Pie charts** (`pie`) are drawn with a port of Mermaid's pie
renderer: slices with their percentages, `showData`, the title, the legend in its five positions, a donut hole, a
highlighted slice, and the pie colors of the theme. **Gantt charts** (`gantt`) are drawn with a port of Mermaid's gantt
renderer and d3's time axis: sections, tasks with dates, durations, `after` and `until`, the `done`, `active`,
`crit`, `milestone`, and `vert` tags, `dateFormat`, `axisFormat`, `tickInterval`, excluded days, compact mode,
and a top axis, with every date in UTC. The tool sets no clock, so a gantt chart has no today line, and a chart that
needs today (a `todayMarker` style, an `after` id that no task has) takes 1970-01-01 with the warning
`mermaid-gantt-today-unavailable`. **Mindmaps** (`mindmap`) are laid out with a port of cose-bilkent, Mermaid's own
mindmap layout: every node shape, Markdown texts, and the section colors; an `::icon(...)` is reported, as Mermaid does
not draw it either. **Packet diagrams** (`packet` and `packet-beta`) are drawn with a port of Mermaid's packet
renderer: blocks of bit ranges split into rows, the bit numbers, the title, and the packet colors of the theme.
**Git graphs** (`gitGraph`) are drawn with a port of Mermaid's git graph renderer: commits, branches, checkouts,
merges, and cherry-picks from left to right, top to bottom, or bottom to top, the commit ids (a commit without one is
given the same id in every render), tags, rerouted arrows, and the git colors of the theme.
`canvasnet help mermaid` lists a card for each diagram type, with its syntax (`canvasnet help mermaid gantt`) and its
settings (`canvasnet help mermaid gantt settings`). Every other diagram type is recognized:
`info` reports it with `"supported": false`, and `render` writes an empty picture of 16 by 16 pixels with the diagnostic
`mermaid-diagram-unsupported` (`--strict` makes it an `unsupported-feature` failure).

**Theme.** `--theme <name>` chooses one of Mermaid's five themes, `default`, `base`, `dark`, `forest`, or `neutral`
(any letter case), exactly like `mmdc -t`: a theme that the diagram sets itself, in its frontmatter or an
`%%{init: ...}%%` directive, still wins. The fragment `flow.mmd#theme=dark` does the same for one input and wins over
`--theme`. Another name is a `usage-error` that lists the themes (`image-fragment-invalid` in a fragment), and the
option on an input that is not a diagram is a `usage-error`. `render`, its verbs (`resize`, ...), and `inspect` take
the option, and the `render` operation of the JSON result reports it as `theme`.

```bash
canvasnet render flow.mmd --theme dark --scale 2 --background transparent -o flow-dark.png
```

The background is white (Mermaid's own SVG is transparent; `--background transparent` keeps that). The picture is
static and the same on every machine: only the fonts of DemaConsulting.Fonts are used (Mermaid's default fonts map to
Liberation Sans), nothing is read from the network, and `click` links and tooltips are ignored.

**SVG.** An output named `.svg` writes the diagram as paths, text, and embedded pictures instead of pixels, transparent
unless `--background` gives a color (see *Writing SVG*).

**Pictures.** A node can show a picture that lies **next to the diagram**: `A@{ img: "part.scad", w: 120, h: 120 }`
or `<img src="logo.png">` in a label. The tool wires the same folder resolver that draws the pictures of an SVG,
relative to the folder of the diagram, so the link can name a raster, an SVG file, an OpenSCAD model, a Vega-Lite
chart, a page of a document, or another diagram, under the mode of `--file-access` (see *File Access*). A link that is
not drawn (a missing file, a network URL) is the warning `svg-image-unresolved` with the reason, a link the mode denies
is `image-access-denied`, and `--strict` makes either a failure. The pictures that were drawn are listed as `embed`
operations. `info` lays the diagram
out without loading any picture, so give a picture node its `w` and `h`: otherwise the drawn diagram can be a little
larger or smaller than the size `info` reports. A render without `--width` and `--height` reports the natural size of
the diagram it drew (`natural` in `render --json`); a library render of the diagram file without a size
(`CanvasNetViewer.Render`) also charges its pixel budget for that drawn size, while a document that embeds the diagram
always gives it a size.

**Diagnostics and errors.** A construct the library recognizes but cannot draw (an icon, the `handDrawn` look, the
`elk` layout, a `themeCSS` rule with an arbitrary selector, `$$` math in a sequence diagram) is left out and reported
in `diagnostics` with its stable `mermaid-*` code (for example
`Unsupported: mermaid-icon-unsupported: icon.mmd:2:3: ...`); `--strict` makes the first one an `unsupported-feature`
failure. A warning (an unknown configuration key, an ignored style declaration or HTML tag, a character the standard
fonts lack, an unknown participant type) has the code `mermaid-warning`, with the specific `mermaid-*` code in
`detail` and the line and column in `location`. Text that is not a Mermaid diagram, does not follow the grammar, or
has invalid frontmatter is the error `mermaid-error`, which names the file, line, and column and gives a hint:

```text
Error: mermaid-error: Mermaid syntax error: bad.mmd:2:7: mermaid-syntax-error: expected 'SQE', ... or 'TAGSTART',
found 'SQS' ('[')
Hint: close the label with the bracket that matches its opening bracket, or quote text that contains brackets:
A["a [b] c"]
```

A diagram that exceeds a limit of the library (nodes, edges, nesting, label length, layout work, pictures, painted
pixels; see `canvasnet help limits`) fails with `budget-exceeded`, a text longer than 50,000 characters is
`corrupt-input`, and a diagram that lays out larger than 8192 pixels on a side is `size-limit` unless a size option
makes it fit. The message gives the laid-out size, the limit, and the scale that fits, for example
`'flow.mmd' is 14374x1797 pixels, which is larger than the maximum of 8192 pixels per side; a scale of 0.56 or less
fits.`, with the hint `Use --scale 0.56 or less, or a smaller --width or --height.`

```bash
canvasnet info flow.mmd --json
canvasnet render flow.mmd -o flow.png --json
canvasnet render flow.mmd --strict --width 1200 -o flow-wide.png
canvasnet help mermaid --example flowchart > flowchart.mmd
canvasnet help mermaid --example sequence > checkout.mmd
canvasnet help mermaid --example class > library.mmd
canvasnet help mermaid --example state > order.mmd
canvasnet help mermaid --example er > lending.mmd
canvasnet help mermaid --example pie > pets.mmd
canvasnet help mermaid --example gantt > plan.mmd
```

#### PlantUML Diagrams

A PlantUML diagram (`.puml`, `.plantuml`, or `.pu`) is drawn as a still image with PlantUML's own layout and its
default look, at the size of the SVG that the supported PlantUML release would make for it (`info` reports it; a
`scale` statement of the diagram multiplies it), or at the size the size options ask for, exactly as a Mermaid diagram.
A diagram has one page, and the model and chart options given with it are a `usage-error`. No Java, no Graphviz, and
no network are used: the `DemaConsulting.CanvasNet.PlantUml` library that the tool bundles reimplements the layouts
in .NET.

This version draws **sequence diagrams** (laid out like PlantUML's teoz engine: the eight participant kinds, every
arrow, activations, notes, groups, boxes, dividers, delays, `autonumber`, and the page texts) and **activity
diagrams** in the new syntax (laid out like PlantUML's tile composition: actions, decisions, `while` and `repeat`
loops, forks, merges, and splits, swimlanes, partitions, notes, styled arrows, and connectors), and **class and object
diagrams** (PlantUML's class boxes with their circled characters, members, visibility icons, and separators, objects,
maps, relationships with their decorations and labels, packages, and notes, laid out with the dagre layered layout
instead of Graphviz), and **state diagrams** (PlantUML's rounded states with their descriptions, composite states with
their concurrent regions, the start, end, choice, fork, join, and history pseudo-states, transitions, and notes, laid
out the same way), and **use case, component, and deployment diagrams** (PlantUML's actors, use cases, components,
interfaces, nodes, databases, artifacts, clouds, and the other symbols, as elements and as containers, with their
links and notes, laid out the same way). `canvasnet help plantuml` lists a card for each (`canvasnet help plantuml
sequence`, `canvasnet help plantuml activity`, `canvasnet help plantuml class`, `canvasnet help plantuml object`,
`canvasnet help plantuml state`, `canvasnet help plantuml usecase`, `canvasnet help plantuml component`, `canvasnet
help plantuml deployment`) and for the preprocessor, the styles, composition, the options, the diagnostics, and the
known differences.
Every other PlantUML diagram type (timing, a mindmap, a gantt chart, ...) is recognized: `info` reports it
with `"supported": false`, and `render` writes an empty picture of 20 by 20 pixels with the diagnostic
`plantuml-diagram-unsupported` (`--strict` makes it an `unsupported-feature` failure).

**Look.** The background is white, as PlantUML draws it (`skinparam backgroundColor transparent` or
`--background transparent` keeps it clear), and the colors and fonts change with the supported `skinparam` settings
(`canvasnet help plantuml style`). Themes are not supported: a `!theme` line is reported as `plantuml-theme-unsupported`
and the default look is drawn, `--theme` on a `.puml` input is a `usage-error`, and a `#theme=` fragment is the warning
`image-fragment-unknown-parameter`. `--positions` is a `usage-error` too, because a PlantUML diagram reports no feature
positions. Only the fonts of DemaConsulting.Fonts are used (PlantUML's default sans-serif maps to Liberation Sans, which
has Arial's advances), so the picture is the same on every machine.

**SVG.** An output named `.svg` writes the diagram as paths and text instead of pixels (see *Writing SVG*).

**Includes.** `!include`, `!include_once`, and `!include_many` read a local file relative to the file that names it,
under the mode of `--file-access` and `--allow-root` (see *File Access*): a file the mode denies is the error
`file-access-denied`, and a missing file is `plantuml-error` (`plantuml-include-failed`). A URL, the standard library
(`!include <name>`), `!includeurl`, and `!includesub` are never fetched; they are reported as
`plantuml-include-unsupported` and the rest of the diagram is drawn.

**Diagnostics and errors.** A construct that PlantUML defines but this version does not draw (a `ref over`, a `switch`
block, a `<style>` block, an `!if` directive, ...) is left out and reported in `diagnostics` with its stable
`plantuml-*` code (for example `Unsupported: plantuml-theme-unsupported: theme.puml:2:1: ...`); `--strict` makes the
first one an `unsupported-feature` failure. A warning (a `skinparam` setting outside the subset, a `!pragma`, a
character the standard fonts lack) has the code `plantuml-warning`, with the specific `plantuml-*` code in `detail` and
the line and column in `location`. Text that is not a PlantUML diagram, has an unknown `@start` tag, or has a statement
the diagram type does not accept is the error `plantuml-error`, which names the file, line, and column and gives a hint:

```text
Error: plantuml-error: PlantUML syntax error: bad.puml:3:1: plantuml-syntax-error: 'Alice ~~ Bob' is not a statement
of a sequence diagram
Hint: write a message as 'A -> B : text' and declare participants with 'participant', 'actor', ...
```

A diagram that exceeds a limit of the library (nodes, edges, includes, nesting, label length, layout work, painted
pixels; see `canvasnet help limits`) fails with `budget-exceeded`, a text longer than 50,000 characters is
`corrupt-input`, and a diagram that lays out larger than 8192 pixels on a side is `size-limit` unless a size option
makes it fit.

```bash
canvasnet info checkout.puml --json
canvasnet render checkout.puml -o checkout.png --json
canvasnet render ticket.puml --strict --scale 2 -o ticket.png
canvasnet render checkout.puml -o checkout.svg
canvasnet render docs/order.puml --file-access roots --allow-root docs -o order.png --json
canvasnet help plantuml --example sequence > sequence.puml
canvasnet help plantuml --example activity > activity.puml
```

#### MathML Equations

A MathML equation (`.mml`, one `<math>` element of MathML Core in the namespace `http://www.w3.org/1998/Math/MathML`,
saved as UTF-8) is drawn as one still picture, laid out as a browser lays it out with the Noto Sans Math font of
DemaConsulting.Fonts: fractions, roots, scripts, sums and integrals with their limits, stretchy fences, matrices,
aligned derivations, accents, and colors (`canvasnet help mathml` lists a card for each authoring task, with worked
examples). The library `DemaConsulting.CanvasNet.MathMl` that the tool bundles reads and draws MathML Core in .NET, with
no browser, no TeX installation, and nothing read from the network or from another file.

**Size.** Without a size option the equation is drawn at its **natural size**, the size a browser shows it at with its
default font size of 16 pixels (`info` reports it, and the baseline). `--scale` lays the equation out again at that
multiple, so a larger scale gives a sharper picture with the same proportions, not a magnified one (`--scale 3` suits
print); `--width`, `--height`, and `--size` draw it into that box, scaled uniformly and centered. To give every equation
of a document the same text size, size each one by the same factor of its natural size.

**Display.** An equation is laid out in the display of its `math` element (`display="block"` for a stand-alone
equation, with the limits of a sum below and above it, or inline, the default, more compact). The fragment
`eq.mml#display=inline` or `#display=block` of the input path (or of an `<image href>` link) chooses the display
instead; any other value is `image-fragment-invalid`.

**Look.** The background is white (`--background transparent` gives a transparent PNG; an equation an SVG drawing links
is transparent, so the drawing shows through). The colors are those of the markup (`mathcolor`, `mathbackground`), black
by default. An equation has no theme and no feature positions: `--theme` and `--positions` on a `.mml` input are a
`usage-error`.

**Diagnostics and errors.** An element, attribute, or style that MathML Core does not define or this version does not
draw (`mfenced`, `menclose`, a `linebreak` attribute, a `border` style, ...) is reported in `diagnostics` with its
stable code (`mathml-element-unsupported`, `mathml-attribute-unsupported`, or `mathml-css-unsupported`) and its line and
column, and the element is drawn as a row of its children; `--strict` makes the first one an `unsupported-feature`
failure. A warning (an attribute value its attribute cannot use, an element without the children it needs, a character
no font of the standard chain has, an operator that cannot stretch) has the code `mathml-warning`, with the specific
`mathml-*` code in `detail` and the line and column in `location`. Text that is not a valid equation (not well-formed
XML, a document type, an unknown named reference, a root that is not `math`) is the error `mathml-error`, which names
the file, line, and column and gives a hint:

```text
Error: mathml-error: MathML syntax error: eq.mml:3:10: mathml-syntax-error: the text is not well-formed XML: The 'mo'
start tag on line 3 position 4 does not match the end tag of 'mi'.
Hint: check that every element is closed and that a literal '&' or '<' in text is written as &amp; or &lt;
```

An equation that exceeds a limit of the library (elements, nesting, table cells, layout work, painted glyphs; see
`canvasnet help limits`) fails with `budget-exceeded`, a text longer than 1,048,576 characters is `corrupt-input`, and
a target size larger than 8192 pixels on a side is `size-limit`.

**TeX math.** An equation can also be written in TeX math: a file named `.tex` holds the text of one equation, as
written between dollar signs in a TeX document, and is drawn like a MathML equation (the same size, look, SVG output,
and `--strict` rules; `canvasnet help mathml tex` lists the commands that are read, and the MathML user guide has the
tables). One pair of delimiters around the whole text is allowed and is not part of the equation: `$...$` and `\(...\)`
make it inline, `$$...$$` and `\[...\]` a display (block) equation, and a file without delimiters is **block**, because
a file of its own is a formula of its own; the `#display=inline` or `#display=block` fragment of the input path replaces
the display mode either way. Malformed TeX is the error `mathml-error` with the code `mathml-tex-syntax-error` and the
line and column in the TeX file; a command that is not supported is drawn as an error marker and reported in
`diagnostics` as `mathml-tex-command-unsupported` (an `unsupported-feature` failure with `--strict`). A `.tex` file can
be the input of `render`, `info`, and `montage`; it cannot be linked from an SVG drawing (`<image href>` links a
`.mml`), and the Pandoc filter draws the math of a document from the MathML that Pandoc writes for it (see *Equations*
below).

```bash
canvasnet info quadratic.mml --json
canvasnet info euler.tex --json
canvasnet render quadratic.mml --scale 3 -o quadratic.png
canvasnet render euler.tex --scale 3 -o euler.png
canvasnet render "sum.mml#display=inline" --strict -o sum.png --json
canvasnet help mathml fractions --example quadratic > quadratic.mml
```

#### Feature Positions

A Mermaid diagram or a Vega-Lite chart reports where its features land (the nodes, edges, and notes of a diagram, the
views, axes, legends, and marks of a chart), for callouts and leader lines drawn over the picture, as the anchors of a
model do; a PlantUML diagram and a MathML equation report none. `--positions <selector>` asks for the features a
selector matches; repeat it to ask for more. It needs `--json`, because the positions are a field of the JSON result,
and a diagram or a chart as the input: without `--json`, or with another kind of input, it is a `usage-error` (a model
reports anchors instead). `render`, `convert`, and the verbs take the option; `inspect` does not.

```bash
canvasnet render flowchart.mmd --size 430x280 --positions node:send --positions edge -o slot.png --json
canvasnet render bar.vl.json --positions mark:x=B --positions axis -o bar.png --json
```

The result has a `positions` array after `echo` and a `positionsTruncated` flag, with this shape (`?` marks a member
that is written only when the item has it):

```text
"positions": [
  { "kind", "id", "text"?, "line"?, "view"?, "name"?, "mark"?, "from"?, "to"?, "index"?, "values"?,
    "box": { "x", "y", "width", "height" } or null, "pixel": [x, y] or null, "inside" }
],
"positionsTruncated": false
```

For the flowchart example, the `send` node has `kind`, `id`, `text`, `line`, `box`, `pixel`, and `inside`, and the edge
`L_pack_send_0` has `kind`, `id`, `line`, `from` (`pack`), `to` (`send`), `index` (0), `box`, `pixel`, and `inside`.

- Each item is `{kind, id}`, then the facts it has: `text` (a label), `line` (the source line), `view` (the view path
  of a chart, `""` for a single chart), `name` (the name of the view), `mark` (the mark type), `from`, `to`, and
  `index` (an edge or message), `values` (the channel values of a mark or the `value` of a pie slice), and `data`
  (the fields of the source row of a chart mark, as the data gives them), then `box` (`{x, y, width, height}`),
  `pixel` (`[x, y]`), and `inside`.
- `box` is the bounds of the geometry of the feature (the stroke is not included) and `pixel` its attach point: the
  center of a box, the middle of an edge or message by length, the middle angle of a slice, the point of a line.
  Both are in pixels of the **written** image from its top-left corner, rounded to three decimals; pixel `i` spans
  `[i, i + 1)`. `inside` is true when `pixel` lies within the written image; it does not mean that the feature is
  visible, and `pixel` is not a promise that the feature is painted there.
- The positions follow the size and the pixel steps as the anchors do: `--scale`, `--size`, `--width`, and `--height`
  draw the picture at that size, and `--crop`, `--trim`, `--resize`, `--fit`, `--pad`, `--flip`, and `--rotate` move
  them with the pixels (a rotated box is the smallest upright box around its corners; a crop moves a box but does not
  cut it). The color steps and `--grid` change nothing. After a `--deskew` that corrected the image, `box` and `pixel`
  are `null` and `inside` is false.
- Each item is listed once, in the order of the picture (titles and other structural items first), whatever the order
  of the selectors. At most 1000 items are returned; `positionsTruncated` is true when more matched, and narrower
  selectors show the rest.
- A selector that matches nothing is the warning `positions-unmatched`, which names it; with `--strict` it is the error
  `positions-unmatched` and nothing is written.

**Selectors.** Start with `all` to see the ids, then narrow it. A kind alone (`node`, `edge`, `mark`, `axis`, ...)
selects every item of that kind; `kind:pattern` globs the whole id (`*` is any run of characters, `?` one character:
`node:s*`, `commit:*fix*`); a quoted id is exact (`node:"my*odd id"`); and `name=value` predicates joined with `+` must
all hold: a channel of the `values` of a mark or slice (`mark:x=B+color=Shipped`), any other name a field of the
`data` of a mark (`mark:month=2025-11-01+region=Americas`; a field named like a channel is matched through that
channel), `@id`, `@view`, `@from`, `@to`, and `@index` (`edge:@from=pack+@to=send+@index=0`,
`axis:@id=y+@view="hconcat[1]"`). A bare value reads as `--param` reads one, so `mark:x=3` is the number 3 (equal to
3.0) and `mark:x="3"` the text; a date in `values` is UTC ISO text such as `"2025-01-01T00:00:00.000Z"` (a month time
unit puts it in the year 2012), while a date in `data` is the text the data gave, so prefer data fields for marks. The
keywords (`all`, the kind, the `@` names) ignore case; ids, channel and field names, and values do not. At most 32
selectors are accepted, each at most 256 characters with at most 16 predicates; a malformed selector is a
`usage-error` whose hint names `canvasnet help positions selectors`.

Quote a selector that has `*`, `?`, `"`, a space, or `&`:

- bash and zsh: single quotes, `'node:"my*odd id"'`.
- PowerShell: single quotes, as in bash. Windows PowerShell 5.1 drops the inner double quotes, so use PowerShell
  (`pwsh`) instead.
- cmd: no single quotes; double quotes with `\"` inside, `"node:\"my*odd id\""`.

`canvasnet help positions` explains the selectors (`help positions selectors`), the kinds, ids, and attach points of
each format (`help positions mermaid`, `help positions vega-lite`), and the geometry (`help positions geometry`); the
`svg framed-figure` card shows how to draw callouts on a diagram with them, and the `svg arrows` card shows how to
draw arrowheads with a `marker` that follows the connector, with a tip-anchored `refX="10"` that lands the tip on the
end of the path.

#### SVG Position Bindings

In an SVG figure, bind a callout to a feature instead of copying numbers: give the `<image>` an id, declare
`xmlns:cn="https://demaconsulting.com/canvasnet"`, and put `cn:x2y2="#id selector"` on the `<line>` that ends the arrow
(`cn:x1y1` for its start, `cn:center` on a `<circle>` or `<ellipse>`, `cn:xy` on a `<text>`). The selector is one
`--positions` selector that must match exactly one feature; a model binds its anchors as the kind `anchor`
(`anchor:tip`). `render` draws each bound picture once and writes the tip where the feature lands in that picture, at
any `--width`; each resolved binding is an operation `bind` (`element`, `id`, `attribute`, `image`, `selector`, `x`,
`y`) of the JSON result. Other SVG readers ignore the attribute and show the numbers written in the file, which are
also what a binding that fails keeps.

```bash
canvasnet help svg framed-figure --example framed-flow > framed-flow.svg
canvasnet render framed-flow.svg --width 1200 -o framed.png --strict --json
```

A binding that fails is a warning with its code: `svg-binding-malformed` (the value is not `#id selector`),
`svg-binding-image-missing`, `svg-binding-unsupported` (the wrong element, content in `defs`, a pattern, marker, mask,
clip path, nested `<svg>` or a `<use>`, a text with a list of x or y, a `data:` image, or a file without features),
`svg-binding-unmatched`, `svg-binding-ambiguous`, `svg-binding-unavailable` (the picture was not drawn, for example a
denied file, or the feature has no pixel), or `svg-binding-singular` (a transform that cannot be inverted). With
`--strict` it is the error `svg-binding-failed` and nothing is written; a picture that was not drawn is reported
first, so a denied file stays `file-access-denied`. `flatten` bakes the bindings (see *flatten*), and
`canvasnet help svg bindings` is the reference.

#### Embedding Images, Charts, and Models in an SVG

An `<image>` element of an SVG file can name another file by a **relative `href`**, and the tool draws that file in the
element's rectangle. This turns an SVG into a diagram that puts a 3D part and a chart beside boxes and arrows. The
shortest form is `<image href="part.scad" x="10" y="10" width="120" height="120"/>`;
`canvasnet help svg embedding` lists the rules below, and `canvasnet help svg --example embed` prints a whole
diagram. The file types an `href` may link (the list in the help is checked by a test against the extensions the tool
accepts):

| File type | Extensions |
| --- | --- |
| Raster picture | `.png`, `.jpg`, `.jpeg`, `.bmp`, `.tif`, `.tiff`, `.gif`, `.jp2`, `.j2k`, `.j2c` |
| Another SVG file | `.svg` |
| OpenSCAD model | `.scad` |
| Vega-Lite chart | `.vl.json`, `.vl` |
| Mermaid diagram (`#theme=NAME` chooses the theme) | `.mmd`, `.mermaid` |
| PlantUML diagram (no fragment parameters) | `.puml`, `.plantuml`, `.pu` |
| MathML equation (`#display=inline` or `block` chooses the display mode) | `.mml` |
| A document page (page 1, or `#page=N`; PDF, PowerPoint, Visio) | `.pdf`, `.pptx`, `.vsdx`, `.vsdm` |

The format is decided by the **file name** (its extension), not by the content: a Vega-Lite chart must be named
`.vl.json`
or `.vl` (a chart in a plain `.json` file is not linked), and a file with another name is not drawn (the warning
`svg-image-unresolved`, below). A raster file is still decoded by its content, so a PNG named `.jpg` loads. (The tool's
own commands, which are given a file to read, still recognize its format from the content first and its name second.)
The embedding is done by the `CanvasNetViewer` package of the library, so a program that uses the library gets the same
behavior; the tool itself has no way to add file types. For example, with these three files in one folder:

```xml
<!-- diagram.svg -->
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 400 160" width="400" height="160">
  <rect x="0" y="0" width="400" height="160" fill="#f4f7fb"/>
  <rect x="10" y="10" width="170" height="140" rx="8" fill="#fff3cd" stroke="#1d3557" stroke-width="2"/>
  <image href="part.scad" x="15" y="15" width="160" height="130"/>
  <path d="M180 80 L220 80" stroke="#1d3557" stroke-width="2"/>
  <image href="sales.vl.json" x="220" y="20" width="170" height="120"/>
</svg>
```

```text
// part.scad
difference() { cylinder(h = 20, r = 10, $fn = 48); translate([0, 0, -1]) cylinder(h = 22, r = 5, $fn = 32); }
```

```json
{
  "$schema": "https://vega.github.io/schema/vega-lite/v5.json",
  "width": 120, "height": 70,
  "data": { "values": [ { "q": "Q1", "n": 12 }, { "q": "Q2", "n": 19 }, { "q": "Q3", "n": 15 } ] },
  "mark": "bar",
  "encoding": { "x": { "field": "q", "type": "nominal" }, "y": { "field": "n", "type": "quantitative" } }
}
```

(save the chart as `sales.vl.json`), the command

```bash
canvasnet render diagram.svg -o diagram.png
```

draws the model and the chart into their rectangles. The result lists each embedded file as an `embed` operation.

- **Which files.** A link is read **relative to the folder of the SVG file** that holds it, like the `include` files
  of a model and the data files of a chart. As in Pandoc, any regular local file can be linked by default: a `..` that
  leaves the folder, an absolute or drive path, a local `file:` URI, and a symbolic link are followed; `--file-access`
  and `--allow-root` confine them (see *File Access*). A network URL (`http:`, `https:`, `ftp:`, ...), a UNC path, and
  a `file:` URI with a host are **never** read or fetched. A percent-encoded path such as `my%20picture.png` is
  accepted, and a query after the file name (`logo.png?v=2`) is ignored (an encoded `%23` or
  `%3F` is a literal `#` or `?` in the name). A fragment after the file name chooses a page, slide, or view (see
  **Choosing a page** below). An embedded SVG file looks for its own images beside itself, so a diagram can be
  split into folders. (Files that an embedded SVG file embeds are not listed as `embed` operations of the result; the
  `embed` list names the files the SVG file you named embeds itself.)
- **Size and background.** A model, chart, SVG file, or document page is drawn at the **device size of its rectangle**
  (after `--scale`, `--width`, and any transform in the SVG), so it is sharp; the rectangle is filled by a model, and a
  chart, page, or SVG file is fitted inside it by the `preserveAspectRatio` of the element. Under a skew or a
  non-uniform scale the picture is laid out in its rectangle first and then transformed with it, as in a browser, so
  it fills the skewed or stretched rectangle. A raster is decoded at its
  own size and resampled once. A model, an SVG file, and a diagram are drawn over a **transparent** background, so the
  diagram shows through; a chart keeps **its own background** (white unless it declares another), because a chart is
  meant to carry its own paper. An embedded model is drawn with the view the library chooses for it (isometric for a 3D
  model, top-down for a flat 2D model, or the view of its own `$vpr`, `$vpt`, `$vpd`, and `$vpf` variables;
  `#view=front` in the link chooses a named view, `#azimuth=30&amp;elevation=20` turns it, and `#projection=perspective`
  chooses the projection) and default settings: the
  options of the command (`--view`, `-D`, `--param`, `--page`, `--dpi`, ...) apply to the SVG file only; the link sets
  the variables of an embedded model and the parameters of an embedded chart (see *Variables and parameters in the
  link*).
- **Choosing a page.** A link to a document draws **page 1 unless its fragment says otherwise**:
  `<image href="report.pdf#page=3" .../>` draws page 3 of a PDF, `deck.pptx#slide=2` (or `#page=2`) slide 2 of a
  presentation, `drawing.vsdx#page=2` page 2 of a Visio drawing, and `part.scad#view=front` draws a model from a named
  view (`iso`, `front`, `back`, `left`, `right`, `top`, `bottom`), turned with `#azimuth=30&amp;elevation=20` like
  `--azimuth` and `--elevation`, and projected with `#projection=ortho|orthographic|perspective` like `--projection`.
  The fragment is a list of `name=value` parameters
  separated by `&` (written `&amp;` inside an XML attribute); `%XX` escapes are decoded after the split; names are not
  case sensitive; a page counts from 1. A fragment is at most 2048 characters and 32 parameters. An embedded file never
  takes the options of the command: `--page` chooses the page of the SVG file only, and the page of an embedded document
  is the one in its link. `canvasnet help svg fragments` prints the grammar and
  `canvasnet help svg --example embed-pages` a diagram that places pages side by side. **Behavior change:** a fragment
  on a file that takes no parameter
  (`logo.png#anything`, `other.svg#top`) used to be ignored and is now the warning `image-fragment-unknown-parameter`
  (the picture is still drawn); `part.scad#view` without a value is `image-fragment-invalid`.
- **Variables and parameters in the link.** The variables of a model and the parameters of a chart are set from the
  fragment of
  the link, with a prefix so that they never collide with `view=` or `page=`: `def.<name>=<value>` sets the variable
  `<name>` of a model exactly like `-D name=value` (the same value grammar, and the same precedence: the assignment in
  the
  file is replaced, and a name the model does not assign is created), and `param.<name>=<value>` sets the parameter
  `<name>` of a chart exactly like `--param name=value` (a number, `true`, `false`, `null`, text, or JSON, so a
  selection takes
  its initial state). For example
  `<image href="part.scad#view=front&amp;def.width=20&amp;def.label=%22A%22" .../>` and
  `<image href="chart.vl.json#param.threshold=5&amp;param.brush={%22x%22:[2,6]}" .../>` (`%22` is a double quote; the
  value is decoded after the fragment is split, so an encoded `%26` or `%3D` stays inside the value). The prefix is not
  case
  sensitive, the name after it is, and the last value of a name wins. A value that is not usable (a vector for `def.`, a
  name
  that is not an identifier, malformed JSON for `param.`) is `image-fragment-invalid` and the picture is not drawn; a
  `param.` name that the chart does not declare is the warning **`vl-param-unknown`** (the chart is drawn without it;
  `--strict` does not fail on it, unlike `--param`, which is a `vega-lite-error`); `def.` on anything but a model and
  `param.`
  on anything but a chart is `image-fragment-unknown-parameter`. An embedded file never takes `-D` or `--param` of the
  command.
- **A reference that is not drawn** (the file is missing, of an unknown format, a network URL, or over a limit) is the
  warning **`svg-image-unresolved`** in `diagnostics` (and on standard error); the rest of the diagram is drawn. With
  `--strict` it is an `unsupported-feature` failure instead. A link the file-access mode denies is the warning
  **`image-access-denied`** in the same way, and with `--strict` the failure `file-access-denied`. A picture that would
  take more pixels than the render may use (**`svg-image-too-large`**: the pictures of one render may use 64 million
  pixels in all, counted before anything is decoded, so a huge raster in a small rectangle is refused and not decoded)
  is a warning in the same way, and with `--strict` the same failure. The same holds for a link whose fragment has a
  value that is not allowed (**`image-fragment-invalid`**, for example `#page=0`, or a fragment over its limits) and for
  a page or slide that does not exist (**`image-page-out-of-range`**, `#page=9` of a 2-page PDF): a warning-level
  `unsupported` report and nothing drawn, and with `--strict` the failure. The warnings
  **`image-fragment-unknown-parameter`** and **`image-fragment-duplicate-parameter`** (the last value wins) do not fail
  `--strict`, because the picture was drawn (and so does **`vl-param-unknown`**). Neither does
  **`svg-arrowhead-shape`**, a warning about the file itself: a filled triangle drawn by hand on the end of a line or
  path that has no marker there, which does not follow the connector (see `canvasnet help svg arrows`). The notes of an
  embedded model or chart, and the lines a model prints with `echo`, are reported too, with the file in front of each
  message.
- **Text that is not drawn.** Text the SVG file (or an embedded SVG file) has but the library does not draw is the
  `unsupported` report **`svg-text-not-drawn`** (text on a `textPath`, the HTML of a `foreignObject`, a `text` inside
  an unknown element, a negative `font-size`), and text drawn without a feature it uses is
  **`svg-text-unsupported`** (`rotate`, `textLength`, vertical writing,
  right-to-left `direction`, `dominant-baseline`, `text-decoration`, or a character no font has); each is reported
  once per file with the number of elements, and `--strict` fails on both with `unsupported-feature`.
- **A file that is found but broken** (a corrupt picture, a model with a syntax error, a chart with an invalid
  specification) fails the render with its own error code (`corrupt-input`, `scad-error`, `vega-lite-error`, ...), and
  the message names both the embedding file (the SVG file you named, or the embedded SVG file that contains the link)
  and
  the embedded file.
- **Limits.** At most 64 files are embedded in one render, the pictures of one render may use at most 64 million
  pixels in all, SVG files nest at most 4 levels deep, and an SVG file that
  embeds itself (or two that embed each other) stops with a warning.
- **`feImage` and `data:`.** A `data:` URI is drawn as always (an SVG given as a `data:` URI is not drawn). The
  `feImage`
  filter primitive still reads only a `data:` URI, never a file.

An SVG file that has no such reference renders exactly as before.

#### Diagnostics and --strict

PPTX and VSDX documents, OpenSCAD models, Vega-Lite charts, Mermaid and PlantUML diagrams, MathML equations, and SVG
files that embed other files report every picture, shape, or feature the library recognizes but cannot draw. By default
the page is drawn without it and the report is returned in `diagnostics` in the JSON result and, without `--json`,
written to standard error as `Unsupported: <code>: <message>` and `Warning: <code>: <message>` lines (see *Output,
Errors, and Exit Codes*), so a feature that was left out is never silent. `--strict` turns the report into a failure
(`unsupported-feature`) and writes no output. PDF and raster images have no such report: whatever the library cannot
draw is simply not drawn, and `--strict` has no effect on them. An SVG file reports only its `image` references that
were not drawn (`svg-image-unresolved`, `svg-image-too-large` for a picture over the pixel budget,
`image-fragment-invalid` for a fragment that cannot be used, or `image-page-out-of-range` for a page that does not
exist, which `--strict` fails on; the fragment warnings do not; and `image-access-denied` for a link the file-access
mode denies, which `--strict` turns into the error `file-access-denied`), a hand-drawn arrowhead (`svg-arrowhead-shape`,
a warning `--strict` never fails on), text it does not draw or draws without a feature (`svg-text-not-drawn` and
`svg-text-unsupported`, which `--strict` fails on), and the notes of the files it embeds; what else the SVG library
cannot draw in the file itself (animation, an unknown filter primitive) is simply not drawn.

A PPTX element that the library does not implement (an unknown preset shape, a radial or path gradient, an EMF or WMF
picture, a linked image, an unsupported chart feature, an OLE object with no preview picture, a SmartArt diagram with
no cached drawing) or cannot read (a malformed image, guide reference, or element) is skipped like any other: the rest
of the slide
is drawn and the element is reported as `Unsupported: pptx-...: slide N, <kind> '<name>': <reason>`; `--strict` turns
the first such report into a failure (`unsupported-feature`), as it does for the approximated constructs of a VSDX. An
OLE object that carries a preview picture and a SmartArt diagram that carries its cached drawing are drawn, not
reported. A
slide that cannot be read at all (a broken slide part, a missing layout, master, or theme) is a failure with or without
`--strict`.

### crop, resize, rotate, flip, and pad

```text
canvasnet crop   <input> <geometry>      -o <output> [options]
canvasnet resize <input> <WxH>           -o <output> [options]
canvasnet rotate <input> <degrees>       -o <output> [options]
canvasnet flip   <input> <h|v|both>      -o <output> [options]
canvasnet pad    <input> <N|l,t,r,b>     -o <output> [options]
```

The input comes first, then the operand of the command. Each command is `render` with its operation placed first,
followed by any operations written as options, so `canvasnet crop in.png 10,10,100,100 -o out.png` and
`canvasnet render in.png --crop 10,10,100,100 -o out.png` write identical files. The JSON `command` of the result is
the name of the command that was used.

```bash
canvasnet crop photo.png 10,10,200,100 -o part.png
canvasnet crop photo.png 200x100+10+10 -o part.png
canvasnet crop slide.pdf 0,0,50%,100% --page 2 --dpi 150 -o left-half.png
canvasnet resize photo.png 800x600 --filter lanczos3 -o photo-small.png
canvasnet rotate scan.png 90 -o scan-upright.png
canvasnet rotate scan.png 3.5 --rotate-fill white -o scan-level.png
canvasnet flip logo.png h -o logo-mirrored.png
canvasnet pad icon.png 16 --pad-color '#336699' -o icon-framed.png
canvasnet pad icon.png 0,0,32,32 -o icon-padded.png
```

The semantics of the operations are:

- **crop** keeps the rectangle. The edges (x, y, x+w, y+h) are rounded to whole pixels (halves away from zero). A part
  of the rectangle outside the image is cut off, which is reported by `"clamped":true` in the JSON result; a rectangle
  that starts at or beyond the right or bottom edge, or is smaller than one pixel, is a `usage-error`. A percentage
  is a percentage of the image at that point of the pipeline.
- **resize** produces exactly the given size (the aspect ratio is not kept). Use `--fit` on `render` to keep it.
- **rotate** turns the image clockwise by the angle in degrees; a negative angle turns it counterclockwise (`-90` is
  `270`). A multiple of 90 degrees is an exact move of the pixels (and 0 or 360 changes nothing). Any other angle grows
  the canvas to the bounding box of the turned image, so that no corner is cut off, and fills the new corners with
  `--rotate-fill` (see *Photos and Sketches* for the rule); a 160x100 image turned by 30 degrees becomes 189x167. An
  angle that is not a number, or a result larger than 8192 pixels on a side (`size-limit`), is refused.
- **flip** mirrors the image: `h` left to right, `v` top to bottom, `both` is a rotation by 180 degrees.
- **pad** adds a border of the given widths, in pixels. The color is `--pad-color`, which defaults as described in
  *Defaults*.

### Photos and Sketches

The photo operations prepare a photograph or a scan of a drawing for reading and measuring. They are options of
`render` (and of the verb commands and `inspect`), they run in the order written like every other operation, and they
work on every input that `render` reads. They never change the input file.

```bash
canvasnet render napkin.jpg --fit 2048x2048 --auto-levels --deskew --trim -o sketch.png --json
canvasnet render sketch.png --grayscale --threshold auto -o sketch-bw.png --json
canvasnet render sketch.png --grid 100 -o sketch-grid.png
```

**Order.** Put `--fit` first: shrinking a 12-megapixel photo before the other steps makes every step faster and keeps a
rotation within the 8192-pixel limit. Then adjust the tone (`--auto-levels`, `--levels`, `--contrast`), straighten
(`--deskew`), crop (`--trim`), make it black and white (`--threshold`, `--invert`), and put `--grid` **last**, because
the
grid labels are the coordinates of the picture at the point where the grid is drawn.

**Tone: `--grayscale`, `--invert`, `--levels`, `--brightness`, `--contrast`.** These change the color channels and keep
the alpha channel.

- `--grayscale` sets red, green, and blue to the luma of the pixel, `(77 R + 150 G + 29 B + 128) >> 8` (integer
  arithmetic).
- `--invert` replaces each channel `c` by `255 - c`.
- `--levels black,white[,gamma]` maps `black` (0 to 254) to 0 and `white` (1 to 255, above `black`) to 255, with levels
  outside the range clamped. The result is `255 * t^(1/gamma)` where `t = (v - black) / (white - black)` clamped to
  0..1;
  a gamma above 1 brightens the midtones, and the default gamma is 1.
- `--brightness n` adds `n` (an integer from -255 to 255) to every channel, clamped to 0..255.
- `--contrast c` (-100 to 100) scales the distance from mid-gray: with `C = c * 255 / 100` the factor is
  `259 (C + 255) / (255 (259 - C))`, and a channel `v` becomes `factor * (v - 128) + 128`, clamped. 0 changes nothing.

**`--threshold <0-255|auto>`.** Every pixel becomes opaque white when its luma is above the level and opaque black
otherwise (transparent pixels count as their color over white). With `auto` the level is chosen by Otsu's method over
the
histogram of the whole image: the level that best separates dark ink from light paper. When several levels separate
equally well, the one in the middle of the gap is used. The method is global: a photo with strongly uneven lighting may
need `--auto-levels` or `--contrast` first, or a manual level taken from `inspect colors`. The JSON result reports
`{"op":"threshold","auto":true,"level":109,...}`.

**`--auto-levels`.** It looks at the histogram of the luma and finds the black point (the level below which
`--auto-levels-clip` percent of the pixels, 1 by default, lie) and the white point (the same from the top), then applies
`--levels black,white` to the color channels. Because the points come from the luma, hue is kept; a color cast (a yellow
cast from lamp light) is **not** removed. A flat image, one whose points are less than one level apart, is left
unchanged. The corners that `--rotate` (by an angle that is not a multiple of 90 degrees) or `--deskew` exposes are
fill, not picture, so `--auto-levels` leaves them out when it looks for the points, however the image is cropped,
resized, flipped, or turned in between (a border added by `--pad` is counted: you chose its color); the stretch is still
applied to every pixel, so the corners stay white. The order of the options therefore does not skew the levels. The JSON
result reports `{"op":"auto-levels","clip":1,"black":42,"white":233,"applied":true,...}` (`black` and `white` are
omitted when `applied` is false). A sparse line drawing can have less ink than the clip (a thin pen on a big sheet is
often under 1% of the pixels): then the black point is the paper level and the image is not stretched
(`"applied":false`); lower the clip, for example `--auto-levels-clip 0.1`, or `0` to use the darkest pixel.

**`--deskew`.** It estimates the tilt of the dominant near-horizontal structure (text lines, ruled lines, the baseline
of
a sketch, a table edge) and turns the image by the opposite angle, so that those lines become level.

- The search covers -15 to +15 degrees. A positive tilt means the lines descend to the right; the image is rotated by
  the negative of the tilt.
- It assumes **dark marks on a lighter ground**; use `--invert` before `--deskew` for light marks on a dark ground.
  Marks are the pixels that are clearly darker than their surroundings, so uneven lighting does not matter. An image
  larger than 1024 pixels is analyzed at reduced size.
- It corrects the tilt only when the tilt is at least 0.05 degrees and the confidence is at least 0.4. When the image
  has
  no clear structure (a blank picture, noise, a photo of a landscape) the confidence is low and the image is **copied
  unchanged**: check `applied` in the JSON result instead of assuming the picture was straightened.
- The corners that the rotation exposes are filled with the color described under *Rotation by any angle*, and the
  canvas
  grows to hold the whole image. Tell the tool to use the paper color with `--rotate-fill` when the border should not
  show.
- Deskew is best effort. If the automatic correction would make either side larger than 8192 pixels, the image is
  left unchanged, the JSON operation reports `applied:false` and `reason:"rotated image would exceed the maximum size"`,
  and normal output prints a non-fatal warning. An explicit `--rotate` of the same image still fails with `size-limit`.
- The JSON result reports the tilt, the correction, and the confidence:
  `{"op":"deskew","skewDegrees":3.95,"rotateDegrees":-3.95,"confidence":0.915,"applied":true,"fill":"#FFFFFF","filter":"bilinear","width":334,"height":222}`
  (`fill` and `filter` only when it was applied; `rotateDegrees` is 0 when it was not). `confidence` runs from 0 to 1;
  a result below 0.4 is never applied, so report it to the user rather than trusting it.

**`--trim` and `--trim-tolerance`.** The border color is the most common color of the four corner pixels. `--trim` crops
the image to the smallest rectangle that holds every pixel that differs from the border color by more than the tolerance
(the largest difference of any channel, alpha included; default 8, and all fully transparent pixels count as equal).
This removes the table around a sheet of paper (after `--deskew`, whose corners are filled with the paper color) or a
white margin. If nothing differs from the border color, the image is left as it is and the JSON result reports
`"empty":true`; if the content reaches all four edges nothing is cut and it reports `"trimmed":false`. The JSON
result also gives the box that was kept (`x`, `y`, `width`, `height`). There is no margin option: add one afterwards
with `--pad`.

**`--grid <N[,color]>`.** It draws one-pixel lines at every multiple of N pixels (8 to 4096) from the left and top
edges, blended over the picture in the color (default `#FF00FFA0`, a translucent magenta), and writes the pixel
coordinate of each vertical line along the top and of each horizontal line along the left edge, in the Liberation Sans
font of DemaConsulting.Fonts and on a small backing box so that the numbers can be read on any picture. Labels that
would overlap are drawn only on every second or third line. Use it to read positions and sizes off a picture in pixels.
The JSON result reports the spacing, the color, the numbers of `verticalLines`, `horizontalLines`, and `labels`, and the
size.

**Rotation by any angle.** `--rotate` and the `rotate` command take any angle in degrees, clockwise. The canvas grows to
the bounding box of the turned image. The pixels are sampled with bilinear interpolation (an edge between the image and
the fill is smoothed), or by copying the nearest pixel with `--filter nearest`. The corners are filled with, in this
order: `--rotate-fill`; the `--background` when it is given; opaque white when every pixel of the image is opaque (a
photo, a scan, or a flattened drawing, so that the corners look like paper); otherwise transparent. A result larger than
8192 pixels on a side is a `size-limit` error, with the advice to shrink the image first (`--fit 4096x4096` before
`--rotate` or `--deskew`).

The JSON result of an oblique `rotate` has `degrees` (the angle normalized to 0 to 360), `fill`, and `filter` besides
the size; a right-angle `rotate` reports `degrees` and the size only.

### inspect

```text
canvasnet inspect colors <input> [--count N] [options]
canvasnet inspect pixel  <input> <x,y> [--radius R] [options]
```

`inspect` reads what the pixels of an image contain, without writing a file. It loads the input like `render` and
accepts every source and pipeline option of `render` (`--page`, `--dpi`, `--background`, `-D` of a model, `--param` of
a chart, `--theme` of a Mermaid diagram, `--file-access` and `--allow-root`, `--crop`, `--fit`, `--deskew`,
`--auto-levels`, and so on; not the output options, `--all-pages`, or `--positions`), so the numbers are those of the
picture after the
pipeline: `inspect colors photo.jpg --crop 100,100,50,50` answers "what color is this region", and the point of
`inspect pixel` is a coordinate of the processed picture. The subcommand comes first; a missing or misspelled one is a
`usage-error` that names the closest (`Did you mean 'colors'?`), and an option of the other subcommand is a
`usage-error` too. The input may end in a fragment (`"report.pdf#page=2"`, `"part.scad#view=top"`) like the input of
`render` (see *Fragments on Input Paths*).

| Option | Meaning |
| --- | --- |
| `--count <N>` | `colors`: the number of dominant colors to report, 1 to 32 (default 8) |
| `--radius <R>` | `pixel`: also report the pixels within R of the point and their mean, 0 to 8 (default 0) |

**`inspect colors`.** Every pixel is flattened over the background (white unless `--background` says otherwise; this
includes the transparency that `--rotate` with `--rotate-fill transparent` adds) and sorted into a color bucket of 16
levels per channel; buckets whose colors lie within about 32 levels of a more common one are merged, so the shades of a
paper in uneven light are one color. For each reported color the tool gives the color, the number of pixels, and the
fraction of the image, most common first. It also reports the luma statistics: the mean, the lowest and highest level,
the 1st, 50th, and 99th percentile, the level `--threshold auto` would choose (`otsu`), and a histogram of 16 counts
(levels 0 to 15, 16 to 31, ...). Use them to choose `--levels` and `--threshold` values.

```text
$ canvasnet inspect colors napkin.jpg --count 3
colors of napkin.jpg (4032x3024): #F2EFE6 71.23%, #2B2A2A 9.10%, #8A7F6B 4.00%
luma: mean 201.31, min 3, max 255, p1 24, p50 232, p99 255, otsu 118
```

**`inspect pixel`.** The point is `x,y` in pixels, counted from 0,0 at the top left of the processed image; a point
outside it is a `usage-error`. The result is the color as hex, as red, green, blue, and alpha, and its luma. With
`--radius R` the window of `(2R+1)` by `(2R+1)` pixels around the point (cut off at the image edge) is reported as well,
with its mean color.

```text
$ canvasnet inspect pixel sketch.png 412,230 --radius 2
pixel 412,230 of sketch.png (1204x802): #1B1B1B rgb(27,27,27) alpha 255 luma 27
mean of 5x5 at 410,228: #4A4A4A
```

With `--json`, `inspect` writes one document (`command` is `inspect` and `subcommand` is `colors` or `pixel`) that has
the envelope of `render` (`tool`, `input`, `operations`, `image`, `diagnostics`, `echo`) followed by, for `colors`,
`background`, `colors` (a list of `{"hex","r","g","b","pixels","fraction"}`), and `luma`
(`{"mean","min","max","p1","p50","p99","otsu","histogram"}`), and for `pixel`, `point` (`{"x","y"}`), `pixel`
(`{"r","g","b","a","hex","luma"}`), and, only with `--radius` above 0, `neighborhood`
(`{"x","y","width","height","mean",
"pixels"}`, the pixels as rows of hex colors).

### compare

```text
canvasnet compare <a> <b> [options]
```

`compare` loads two inputs, measures how much they differ, and reports the measures, a grid of per-cell errors, and
optionally pictures of the differences. Either input may be anything `render` reads: a raster, an SVG, a page of a
PDF, PPTX, or VSDX document, or an OpenSCAD model. `a` is the **reference** (by convention) and `b` the candidate;
the measures are symmetric, but `--resize-to a` and `--resize-to b` treat the two differently. Both inputs are
flattened over an opaque background (white by default) before they are compared, so the measures are defined on RGB
and the alpha channel is ignored. Either input path may end in a fragment (`"a.scad#view=top"`, `"report.pdf#page=2"`),
which wins over `--page` and the options of its side (`--a-page`, `--a-view`, `--a-define`, and the rest) for that
input, so two versions of one file are compared by naming it twice (see *Fragments on Input Paths*).

```bash
# How close is the redraw to the reference? Draw the SVG at the size of the reference and show where they differ
canvasnet compare ref.png redraw.svg --resize-to a --grid 4x4 --side-by-side cmp.png --json

# A gate for a script or an agent: exit code 1 (threshold-failed) unless the redraw is at least 90% similar
canvasnet compare ref.png redraw.svg --resize-to a --threshold ssim=0.9 --threshold rmse=25 --diff diff.png

# Page 2 of one document against page 1 of another, at 150 dpi
canvasnet compare old.pdf new.pdf --a-page 2 --b-page 1 --dpi 150 --diff changes.png
```

#### Sizes: --resize-to and --fit

The two inputs must have the same size in pixels. When they do not, the command fails with `size-mismatch` (and the
hint `Use --resize-to a (or b, or WxH) to bring them to one size`), because silently resampling would hide a mistake
of aspect ratio. Choose the size with `--resize-to`:

| `--resize-to` | The size that is compared |
| --- | --- |
| `a` | The size of input `a` as it loads; `b` is loaded into that size |
| `b` | The size of input `b` as it loads; `a` is loaded into that size |
| `WxH` | Exactly this size (each side 1 to 8192, else `size-limit`); both inputs are loaded into it |

"Loaded into a size" depends on the kind of input. A **vector** input (an SVG, a page of a document, an OpenSCAD
model) is drawn directly at that size, so it is sharp and is never resampled: a drawing is fitted inside the box and
centered over the background without stretching (an SVG follows its own `preserveAspectRatio`, and a model fills the
box with its fit-to-model camera). A **raster** input is loaded at its natural size and then fitted by `--fit`:

| `--fit` | Raster input that is not the target size |
| --- | --- |
| `contain` (default) | Scaled to fit inside the size, keeping its aspect ratio, and centered over the background |
| `stretch` | Resampled to exactly the size, whatever its aspect ratio |

`contain` enlarges a smaller input as well as shrinking a larger one. Note that `--fit contain|stretch` of `compare` is
not the `--fit WxH` of `render`. The resampling filter is `--filter` (default `auto`). The JSON result reports what was
done to each input in its `operations`.

#### Options

Options that are shared by both inputs, with the grammar of the same options of `render`:

- **`--page <N>`, `--dpi <D>`**: The page and the resolution of a document input (defaults 1 and 96).
- **`--view`, `--azimuth`, `--elevation`, `--projection`, `-D`/`--define`, `--time`, `--default-color`,
  `--max-triangles`**: The view and variables of an OpenSCAD model input (see *OpenSCAD Models*); given when no input is
  a model they are a `usage-error`.
- **`--background <color>`**: The **opaque** color that transparency is flattened over (default white); `transparent` or
  a color with alpha below 255 is a `usage-error`.
- **`--no-auto-orient`, `--strict`, `--filter`**: As for `render`.
- **`--file-access <mode>`, `--allow-root <folder>`**: As for `render`, for both inputs; without `--allow-root`, `roots`
  allows the current folder and the folders of both inputs (see *File Access*).
- **`--quality <1-100>`, `--no-clobber`**: For the pictures that are written (a JPEG picture is flattened over the
  background).

A shared option that does not concern an input is skipped silently for that input (`--page` is ignored for a PNG).
Per-side options override the shared ones for one input, and are a `usage-error` when that input is of the wrong kind
(they state an intent):

| Option | Meaning |
| --- | --- |
| `--a-page`, `--b-page` | The page of input `a` or `b` (a document) |
| `--a-dpi`, `--b-dpi` | The resolution of input `a` or `b` (a document) |
| `--a-view`, `--b-view` | The named view of input `a` or `b` (a model) |
| `--a-define`, `--b-define` | A variable (`name=value`, repeatable) of input `a` or `b` (a model) |

A per-side definition replaces a shared one of the same name. `--all-pages`, `--scale`, `--width`, `--height`, and
`--size` are not options of `compare` (`--resize-to` sets the
size).

The measure options:

- **`--tolerance <0-255>`**: A pixel counts as differing when its largest channel difference is **above** this (default
  8; 0 counts any change).
- **`--grid <CxR>`**: The grid of cells for the per-cell errors: columns by rows, each 1 to 64 and not more than the
  pixels of the image (default `4x4`).
- **`--threshold <metric>=<value>`**: A limit to check; repeatable (see *Thresholds*).

| Picture option | Meaning |
| --- | --- |
| `--diff <file>` | Write the difference picture |
| `--diff-style <heat\|abs>` | `heat` (default): a color ramp of the largest channel difference; `abs`: see below |
| `--gain <factor>` | The amplification of the differences (0.1 to 255, default 4); see below |
| `--side-by-side <file>` | Write the two images and the `heat` picture of the differences side by side |
| `--overlay <file>` | Write a blend of the two images |
| `--overlay-weight <0-1>` | The weight of `b` in the blend (default 0.5) |

The `abs` style draws the difference of each channel, and `--gain` amplifies the differences in `--diff` and in the
third panel of `--side-by-side`. The format of each picture comes from its extension (PNG, JPEG, BMP, TIFF). A picture
may not be one of the inputs, even through a link or a hard link (`same-input-output`; the files are compared by file
identity), two pictures may not be the same file (`usage-error`), an existing
picture is replaced unless `--no-clobber` is given, and every picture is created and encoded before any is moved into
place: if any picture cannot be created or encoded, none is written, and the pictures are published all or nothing (if
one cannot be moved into place, the others are rolled back and every previous picture is restored).

#### The Measures

Both images are `W`x`H` pixels, `N = W*H`. For every pixel and every channel `c` of R, G, and B, `d = |a_c - b_c|`
(whole numbers 0 to 255). All sums are exact integers; the only floating-point steps are single divisions, a square
root, and a logarithm at the end, so the same inputs give the same numbers on every run.

| JSON key | Definition |
| --- | --- |
| `mae` | Mean absolute error: `sum(d) / (3N)` (0 to 255) |
| `rmse` | Root mean square error: `sqrt( sum(d^2) / (3N) )` (0 to 255); `rmseNormalized = rmse / 255` |
| `psnrDb` | Peak signal-to-noise ratio: `20 * log10(255 / rmse)`; `null` (`inf` in the text form) when `rmse` is 0 |
| `maxChannelDiff` | The largest `d` over all pixels and channels (0 to 255) |
| `diffPixels` | The number of pixels whose largest channel difference is above `--tolerance` |
| `diffPixelRatio` | `diffPixels` divided by `N` |
| `identical` | `maxChannelDiff == 0` (it does not depend on the tolerance) |
| `ssim` | The structural similarity, defined below (-1 to 1; 1 for identical images) |

**SSIM.** The luma of a pixel is `Y = (77*R + 150*G + 29*B + 128) >> 8` (integer arithmetic). The image is covered
by windows of `min(8, W)` by `min(8, H)` pixels whose origins are every 4 pixels in x and in y (`0, 4, 8, ...` while
the window fits), plus a final window flush with the right and the bottom edge when the stride does not reach it, so
that every pixel is in at least one window. For a window of `n` pixels with the exact sums `sA = sum(Ya)`,
`sB = sum(Yb)`, `sAA = sum(Ya^2)`, `sBB = sum(Yb^2)`, and `sAB = sum(Ya*Yb)`:

```text
SSIM_window = ( (2*sA*sB + C1*n^2) * (2*(n*sAB - sA*sB) + C2*n^2) )
            / ( (sA^2 + sB^2 + C1*n^2) * (n*(sAA + sBB) - sA^2 - sB^2 + C2*n^2) )

C1 = (0.01 * 255)^2 = 6.5025        C2 = (0.03 * 255)^2 = 58.5225
```

This is the usual `(2*ma*mb + C1)(2*cov + C2) / ((ma^2 + mb^2 + C1)(va + vb + C2))` with uniform windows and
population variance, multiplied through by `n^2`. `ssim` is the arithmetic mean of the window values in row-major
window order. It is a deliberately simple "SSIM-lite": it does not use the Gaussian window of the original paper, so
compare it with other tools' values only roughly, but use it to compare two runs of this tool.

**Grid.** With `--grid CxR` the cell boundaries are `x_i = floor(i*W/C)` and `y_j = floor(j*H/R)` (integer division),
so the cells partition the image exactly. Each cell reports `mae`, `rmse`, and `diffPixelRatio` with the formulas
above restricted to the cell, and its 0-based `column` and `row` and `x`, `y`, `width`, `height`. `worstCells` lists up
to the three cells with the largest `rmse` (only cells whose `rmse` is above 0; ties in row-major order).

**Pictures.** For `--diff`, `delta = max_c d` per pixel and `v = min(255, round(delta * gain))`. In the `heat` style
(integer arithmetic) `R = min(255, 3v)`, `G = min(255, max(0, 3v - 255))`, and `B = min(255, max(0, 3v - 510))`, a
ramp from black through red and yellow to white, so identical pixels are pure black. In the `abs` style each channel
is `min(255, round(d_c * gain))`. `--side-by-side` is `a | b | heat difference` from left to right, with 8 pixel
gaps of `#808080` and no labels; when `3W + 16` exceeds 8192 (or `H` does) the three panels are scaled down uniformly
(the `area` filter) so that the picture fits, and the reported picture size says so. `--overlay` is the blend
`out = (a*(255 - bw) + b*bw + 127) / 255` per channel in integer arithmetic, with `bw = round(weight*255)`.

#### Thresholds

`--threshold <metric>=<value>` checks one measure against a limit; give the option once per metric (a metric given twice
is a `usage-error`). All checks are evaluated with the unrounded values.

| Metric | Passes when | Allowed values |
| --- | --- | --- |
| `mae`, `rmse`, `max-diff` (`maxChannelDiff`), `cell-rmse` (the largest cell `rmse`) | measure `<=` value | 0 to 255 |
| `diff-ratio` (`diffPixelRatio`) | measure `<=` value | 0 to 1 |
| `psnr` | measure `>=` value (identical images, with an infinite PSNR, pass) | 0 to 1000 |
| `ssim` | measure `>=` value | -1 to 1 |

Whether or not a check fails, the command writes the whole result and every picture that was asked for. When a check
fails it then **fails with exit code 1** and the error code `threshold-failed`: standard error has
`Error: threshold-failed: rmse 23.91 is above the limit 10; ssim 0.8123 is below the limit 0.9` and a hint, and with
`--json` the failure document carries the measures too (see below), so that one parse gives the failure and the
numbers. There is no extra exit code: a script that needs to tell a failed gate from another failure checks the
`error.code`.

#### Result

The text result (invariant culture; MAE, RMSE, and PSNR with two decimals, SSIM with four, the ratio as a percentage
with two) is one block on standard output:

```text
compared ref.png with redraw.svg (900x600): MAE 11.20, RMSE 23.91, PSNR 20.55 dB, SSIM 0.8123, 7.04% of pixels differ (tolerance 8)
RMSE per cell (4x4):
   3.1   9.8  61.3   4.0
   ...
wrote cmp.png (2716x600 png, 88211 bytes) [side-by-side]
threshold rmse <= 10: failed (23.91)
```

Identical inputs print only `compared a with b (WxH): identical` (and, with thresholds, their lines); a document
input is named `report.pdf page 2`. One line `wrote ... [diff|side-by-side|overlay]` follows for each picture and
one `threshold ...` line for each threshold.

With `--json` the document is below (shown wrapped here; it is one line). `a` and `b` add `page` and `pageCount` for a
document; `resize` is present only when `--resize-to` was given; `psnrDb` is `null` for identical images; MAE, RMSE,
and PSNR are rounded to 4 decimals and the other fractions to 6.

```json
{"schemaVersion":2,"ok":true,"command":"compare","tool":{"name":"canvasnet","version":"<version>"},
 "a":{"path":"ref.png","format":"png","loadedWidth":900,"loadedHeight":600,"width":900,"height":600,"operations":[]},
 "b":{"path":"redraw.svg","format":"svg","loadedWidth":900,"loadedHeight":600,"width":900,"height":600,"operations":[{"op":"render","width":900,"height":600,"background":"#FFFFFF"}]},
 "size":{"width":900,"height":600},
 "resize":{"to":"a","fit":"contain"},
 "options":{"tolerance":8,"background":"#FFFFFF","gridColumns":4,"gridRows":4},
 "metrics":{"identical":false,"mae":11.2,"rmse":23.9,"rmseNormalized":0.0937,"psnrDb":20.6,"ssim":0.8123,"maxChannelDiff":255,"diffPixels":38016,"diffPixelRatio":0.0704},
 "grid":{"columns":4,"rows":4,"cells":[{"column":0,"row":0,"x":0,"y":0,"width":225,"height":150,"mae":2.1,"rmse":3.1,"diffPixelRatio":0.01}]},
 "worstCells":[{"column":2,"row":1,"rmse":61.3}],
 "thresholds":{"passed":true,"checks":[{"metric":"rmse","comparison":"<=","limit":30,"value":23.9,"passed":true}]},
 "outputs":[{"kind":"sideBySide","path":"cmp.png","format":"png","width":2716,"height":600,"bytes":88211}],
 "diagnostics":[],"echo":[]}
```

`outputs[].kind` is `diff`, `sideBySide`, or `overlay`; `diagnostics` entries are the loader's notes with the `side`
(`a` or `b`) they concern. When a threshold fails, the document is the failure envelope followed by the same fields:
`{"schemaVersion":2,"ok":false,"command":"compare","error":{"code":"threshold-failed",...},"tool":...,"a":...,
"metrics":...,"grid":...,"thresholds":{"passed":false,...},"outputs":[...]}`. A value of `null` in a check is an
infinite PSNR.

### montage

```text
canvasnet montage <inputs...> -o <output> [options]
```

`montage` composes one cell for each input into a contact sheet, in the order given, row by row. A document input
contributes its `--page` (default 1) or, with `--all-pages`, **every page** in ascending order; a model contributes one
view. The tool does not expand wildcards, so name the files (or let the shell expand them).

```bash
canvasnet montage a.png b.svg c.jpg -o sheet.png --labels
canvasnet montage deck.pptx --all-pages --columns 4 --cell 320x180 --labels -o deck-overview.png
canvasnet montage flow.mmd quadratic.mml chart.vl.json logo.png --labels -o overview.svg
```

The options of `montage`:

- **`-o`, `--output <file>`**: The output (required); its extension selects the format (`--quality` applies to a JPEG;
  `.svg` writes an SVG sheet, see *SVG output*).
- **`--format <name>`**: The output format, `png`, `jpeg`, `bmp`, `tiff`, or `svg` (it overrides the extension).
- **`--columns <N>`**: The number of columns, 1 to 64 (default: the square root of the number of cells, rounded up).
- **`--cell <WxH>`**: The image area of each cell (default `256x256`; each side at least 16).
- **`--fit <contain|stretch>`**: How an image is fitted into its cell (default `contain`: scaled to fill the limiting
  side, keeping the aspect ratio, centered; `stretch`: resampled to the exact cell).
- **`--spacing <N>`**: Pixels between cells (default 8).
- **`--padding <N>`**: Pixels around the sheet (default 8).
- **`--background <color>`**: The opaque color of the sheet (default white).
- **`--labels`**: Draw the name of each input under its cell.
- **`--page <N>`, `--all-pages`**: The page of each document, or every page (together they are a `usage-error`).
- **`--dpi`, the model options, `--no-auto-orient`, `--strict`, `--filter`, `--quality`, `--no-clobber`**: As for
  `render`; options that do not concern an input are skipped for it.
- **`--file-access <mode>`, `--allow-root <folder>`**: As for `render`, for every input; without `--allow-root`, `roots`
  allows the current folder and the folder of every input (see *File Access*).

A vector input (SVG, document page, model) is drawn directly at the cell size, so it is sharp; a raster is fitted with
`--fit`. A cell is always scaled to fill the limiting side, because a contact sheet is a preview (there is no
`--allow-upscale`). An input path may end in a fragment (`"assembly.scad#def.explode=0.5"`, `"report.pdf#page=3"`,
`"flow.mmd#theme=dark"`) that overrides the shared options for that input, so one file named several times is several
cells; a fragment is the only way to set a chart parameter or a Mermaid theme in a montage (it has no `--param` or
`--theme`). See *Fragments on Input
Paths*, which also shows how to fix the camera of a model so that its cells share a scale.

**Layout.** With `count` cells and `columns` columns, `rows = ceil(count / columns)`, the label strip is
`labelHeight = 22` pixels with `--labels` and 0 without, and

```text
width  = 2*padding + columns*cellW + (columns - 1)*spacing
height = 2*padding + rows*(cellH + labelHeight) + (rows - 1)*spacing
```

Cell `i` is in column `i % columns` and row `i / columns`, and its image area starts at
`x = padding + column*(cellW + spacing)`, `y = padding + row*(cellH + labelHeight + spacing)`. A sheet larger than 8192
pixels on a side is refused with `size-limit` (hint: a smaller `--cell` or more `--columns`) before any input is loaded
(with `--all-pages`, after the page counts were read from the file headers).

**Labels.** The label is the file name of the input (`report.pdf`), then `#` and the fragment when the input path has
one (`assembly.scad#def.explode=0.5`), then `p<N>` for a page of a document that the fragment does not name
(`report.pdf p2`), centered in the 22-pixel strip under the cell, 14 pixels high, in the Liberation Sans font of
DemaConsulting.Fonts (never an installed font, so a sheet is the same on every machine). The text is black on a light
background and white on a dark one, and a name wider than the cell is cut with `...`.

The text result is `wrote sheet.png (1048x552 png, 52000 bytes): 6 images in 3 columns` (for an SVG sheet it ends with
the modes of the cells, `... 6 images in 3 columns (4 vector, 2 raster)`). With `--json`:

```json
{"schemaVersion":2,"ok":true,"command":"montage","tool":{"name":"canvasnet","version":"<version>"},
 "sheet":{"width":1048,"height":552,"columns":3,"rows":2,"cellWidth":256,"cellHeight":256,"labelHeight":22,"spacing":8,"padding":8,"fit":"contain","labels":true,"background":"#FFFFFF"},
 "cells":[{"index":0,"column":0,"row":0,"x":8,"y":8,"input":"a.png","format":"png","loadedWidth":900,"loadedHeight":600,"label":"a.png","mode":"raster"},
          {"index":1,"column":1,"row":0,"x":272,"y":8,"input":"deck.pptx","format":"pptx","page":2,"pageCount":6,"loadedWidth":960,"loadedHeight":540,"label":"deck.pptx p2","mode":"raster"}],
 "outputs":[{"path":"sheet.png","format":"png","width":1048,"height":552,"bytes":52000}],
 "diagnostics":[{"input":"deck.pptx","page":2,"source":"pptx","severity":"unsupported","code":"...","message":"..."}],"echo":[]}
```

`x` and `y` are the top-left corner of the image area of the cell (the label strip is below it); `page` and `pageCount`
are present only for a document, `label` only with `--labels`, and `mode` ends every cell: `raster` for every cell of a
sheet of pixels, and `vector` or `raster` for the cell of an SVG sheet (see *SVG output*).

**SVG output.** An output named `.svg` (or `--format svg`) writes the sheet as one SVG with exactly the layout above
(the same size, the same image area of every cell, the same background, labels, and fit):

```bash
canvasnet montage flow.mmd quadratic.mml chart.vl.json logo.png --labels -o overview.svg
```

- A MathML equation, a Mermaid or PlantUML diagram, a Vega-Lite chart, and an SVG drawing **stay vector**: they are
  spliced into their cell as graphics, with their text as `text`, as `flatten` splices a link (the ids of each cell are
  prefixed `cell1-`, `cell2-`, ..., so two copies of one diagram never clash, and the picture is clipped to its cell).
  An SVG drawing is first flattened self-contained, so the pictures it links (rasters, other SVG files, diagrams) are
  part of its cell and the sheet needs no other file; the cell has `mode` `vector`.
- Every other input (a raster image, a page of a PDF, PowerPoint, or Visio file, an OpenSCAD model) is a **PNG picture**
  of its cell, with exactly the pixels the sheet of pixels has there, at the size of the cell (`mode` `raster`). A
  vector input that cannot be spliced (it refers to a file the policy denies or that is not there, it has no usable
  size, or it would give the sheet more than the 100,000 elements or 100 levels an SVG reader accepts) is a PNG picture
  too, with the warning `svg-montage-vector-fallback`.
- A label is a `text` element at the position, size (14 pixels), and color of the label of the sheet of pixels, cut to
  the cell with `...`, in the family chain `Liberation Sans, Arial, Helvetica, sans-serif` (the Liberation Sans of
  DemaConsulting.Fonts first, as the diagrams are written); every cell also has its full name as a `title`.
- Every option of `montage` is represented: the options that concern pixels (`--filter`, `--dpi`, `--page`,
  `--no-auto-orient`, and the model options) apply to the PNG cells and are skipped for a vector cell; `--quality`
  applies to a JPEG only. A vector picture is drawn at the size of its cell, so `--fit` changes only the PNG cells.
- The sheet is at most 64 MiB (the limit of `flatten`), counted as it grows, and it must be a file the SVG reader of the
  library accepts: at most 5,000,000 characters that are not embedded image data (the markup, the text, the vector
  cells), at most 64 MiB of characters of embedded image data (the PNG cells and the pictures inside vector cells, which
  have a budget of their own, so a sheet with big photos is written and read back), and at most 100,000 elements. A
  sheet over one fails with `size-limit` and writes nothing. The SVG is standard SVG, drawn by the SVG renderer of the
  library within a small tolerance of the sheet of pixels.

### flatten

```text
canvasnet flatten <input.svg> -o <output.svg> [--scale <factor>] [--self-contained] [--strict]
                  [--file-access <mode>] [--allow-root <folder>] [--no-clobber]
```

An SVG drawing that links a Mermaid or PlantUML diagram, a MathML equation, an OpenSCAD model, a Vega-Lite chart, or a
page of a PDF, PowerPoint, or Visio file with `<image href>` (see *Embedding Images, Charts, and Models in an SVG*) is
drawn completely only by CanvasNet: a browser or another SVG reader, such as WeasyPrint, shows nothing where those
pictures belong. `flatten` writes a copy of the drawing in which each of those links is replaced by the picture, so that
any SVG reader shows the drawing as `canvasnet render` draws it. A Mermaid diagram, a PlantUML diagram, or a MathML
equation (and every other kind that gains an SVG output) is **spliced into the copy as vector graphics**: its shapes
and text become `path` and `text` elements of the drawing, crisp at any size, with selectable text, and the copy is one
SVG with no raster picture for it. Every other kind (an OpenSCAD model, a chart, a document page) is a PNG picture,
embedded as a `data:` URI. Everything else stays: the shapes and the text remain vectors, and raster pictures and SVG
files that link only rasters keep their links (unless the copy is self-contained, see below).

```bash
canvasnet flatten dashboard.svg -o dashboard-flat.svg
canvasnet flatten dashboard.svg -o print/dashboard.svg --scale 2 --json
canvasnet flatten board.svg -o board-standalone.svg --self-contained
```

| Option | Meaning |
| --- | --- |
| `-o`, `--output <file>` | The copy (required); it may not be the input, and a missing folder is created |
| `--scale <factor>` | Multiplies the size of each picture, 0.001 to 8192 (default 1); 2 is sharper in print |
| `--self-contained` | Also embed the local rasters and SVG files the drawing links, so the copy needs no other file |
| `--strict` | A link that is not drawn is an `unsupported-feature` error (a denied link: `file-access-denied`) |
| `--file-access <mode>`, `--allow-root <folder>` | Which local files the links may read (see *File Access*) |
| `--no-clobber` | Fail instead of replacing an existing copy |

The drawing is drawn once, as `render` draws it at its natural size, and every link the drawing shows is drawn at the
size of its placement (through the `viewBox` and every transform) times `--scale`; a vector picture is written at that
size and mapped onto its box, a PNG picture is drawn at it. The links are followed by the
resolver of `render`, so the link rule, the file-access mode (`--file-access`), the fragments (`#page=2`,
`#def.width=20`, `#param.t=5`, `#theme=dark`), the
limits, and the notes are the same. When the drawing links no such picture, or shows none, nothing is written and the
exit code is 0, so a script can run `flatten` on every SVG file and use the copy only when there is one.

**Vector pictures.** A spliced picture replaces the whole `image` element by a group (`g`) that carries over the
attributes of the element (`opacity`, `transform`, `class`, `clip-path`, `mask`, `id`, and the like), clips to the
placement box, and maps the picture's `viewBox` onto the box with the `preserveAspectRatio` of the element
(`xMidYMid meet` by default). Every `id` of the picture, and every reference to one, is prefixed (`cnv1-`, `cnv2-`, and
so on, chosen so no id of the drawing starts with it), so nothing collides, also when a picture is linked twice. The
group sets the inherited paint, stroke, and text properties to their separate-document values, so a `fill="none"` around
the `image` does not reach the picture. The picture's classes are renamed with the prefix, and its styles are written as
explicit values on its elements, and the style sheets of the drawing are resolved onto the drawing's own elements and
not written, so no rule of the drawing can restyle the picture (in a browser either, `!important` rules included). An
`image` element whose `x`, `y`, `width`, and `height` are not absolute numbers (a percentage, say), a picture that
cannot be placed, and a picture that would make the copy deeper than the SVG reader accepts (100 levels) keep the PNG
picture, with the warning `svg-flatten-vector-fallback`. The text of a vector picture is `text` in the font families the
diagram names (a fallback chain), so a reader that lacks them uses the next. The copy counts against the 64 MiB limit as
it grows. An SVG file that links a diagram, or any linked SVG file in a self-contained copy, is spliced the same way,
after its own links are flattened (and, in a self-contained copy, embedded); it is read through the typed SVG model and
written back, which drops what the model does not carry (a `script`, an event handler, a `foreignObject`), each reported
as an `svg-unsupported-element` or `svg-unknown-element` note. A picture or linked SVG file that refers to anything
outside itself (a link to a network or to a file that is not a fragment or a `data:` PNG, JPEG, GIF, or WebP URI, or a
`url()` that is not a fragment) is not spliced: it is embedded as a PNG picture with the warning
`svg-flatten-vector-fallback`, so the copy never loads what it was not shown. A `preserveAspectRatio` of `defer` on the
`image` yields to the one the file's root declares.

**The copy is standard SVG.** The drawing is read into the same SVG model the renderer draws and written again, so the
copy is compact, well-formed SVG that renders as the drawing does. Standard content (shapes, text, gradients, patterns,
clip paths, masks, markers, filters, titles, descriptions) survives; what the model does not carry is dropped, each
dropped element with a warning that names its line (an error with `--strict`): comments and formatting, `metadata`,
`script`, `foreignObject`, and the elements of editors' own namespaces (`inkscape:`, `sodipodi:`). The attributes the
model does not use on the elements it keeps (those of editors' namespaces, `data-*`, `role`, and the like) are reported
too, as one warning for each namespace and each kind of element with the count, some names, and the first line; the
`xmlns` declarations and the `version` of the root are not. A
`style` element is resolved onto the elements it styles and not written, so the copy has none (its `@media` rules are
evaluated for a light screen the size of the drawing; `@font-face`, `@import`, and the other at-rules are reported
as warnings, as is a media query that cannot be evaluated), and the link of an `a` element is not kept. The same holds
for a linked SVG file that is spliced: with `--strict` what it loses fails the flatten.

**Self-contained copies.** A drawing whose photos are linked by relative paths (`<image href="photos/front.png">`) shows
them only next to those files. When the drawing is itself embedded as a `data:` URI (Pandoc does this for a picture of
an HTML or PDF document), a relative link has nothing to be relative to, and WeasyPrint reports `Not an absolute URI`.
With `--self-contained`, the copy also embeds every local file the drawing links: a PNG, JPEG, GIF, or WebP file as a
`data:` URI of its own bytes, unchanged; a BMP, TIFF, or JPEG 2000 file (which SVG readers seldom draw) as a PNG of its
first picture at its own size; and an SVG file by splicing it into the copy as vector graphics, after its own local
links are embedded the same way, at any depth, so the copy is one SVG. The pictures only CanvasNet draws as pixels are
still PNG pictures. A PNG, JPEG, or GIF file is decoded first, as `render` decodes it, so a file that is cut off or
broken after a valid signature fails as it does in `render`; the decoded picture counts toward the budget of 64,000,000
pixels but is not used. CanvasNet cannot draw a WebP file, but browsers and WeasyPrint can, so it is embedded as
`image/webp` after a check of its signature only (`render` of the original drawing still reports it as
`svg-image-unresolved`). The fragment and query of an embedded link are not kept: the whole file is embedded, so
`scan.tif#page=2` shows the first page. `data:` URIs, same-document `#` links, and network links never change. A file
that is missing, denied by the file-access mode, or over a limit keeps its link with the note `render` gives it (with
`--strict`, an error), and a linked file that is broken (a `.png` that is not a PNG, a PNG that is cut off, or a PNG
named `.jpg`) is the error `corrupt-input` naming both files. With the option, the copy is written whenever the drawing
links a local file, and nothing is written only when it links none. An SVG file that cannot be spliced (a cycle, a
limit, a size that needs a context) is embedded as a `data:image/svg+xml;base64` URI of a copy of it, which CanvasNet's
own SVG library does not draw, or, when it links a picture only CanvasNet draws, is a PNG picture of its placement, with
the warning `svg-flatten-vector-fallback`.

The text result is `wrote dashboard-flat.svg (61234 bytes): 2 pictures replaced (flow.mmd 640x360 mermaid vector,
part.scad 400x400 scad raster)`, or `nothing to flatten: dashboard.svg links no picture that only CanvasNet draws;
dashboard-flat.svg was not written`; the notes are written to standard error as for `render`. A self-contained copy
lists the parts that are not empty, for example `wrote board-standalone.svg (40960 bytes): 1 picture replaced (panel.svg
80x80 svg vector), 1 file embedded (photos/front.png png)`, and says `nothing to flatten: board.svg links no local file;
board-standalone.svg was not written` when the drawing links no local file. With `--json`:

```json
{"schemaVersion":2,"ok":true,"command":"flatten","tool":{"name":"canvasnet","version":"<version>"},
 "input":{"path":"dashboard.svg","format":"svg","natural":{"width":800,"height":600}},"scale":2,"flattened":true,
 "replaced":[{"href":"flow.mmd","format":"mermaid","width":1280,"height":720,"elements":1,"bytes":34567,"mode":"vector"}],
 "rebased":[{"href":"logo.png","newHref":"../logo.png"}],
 "outputs":[{"path":"print/dashboard.svg","format":"svg","bytes":61234}],"diagnostics":[],"echo":[]}
```

`replaced` lists each link that became a picture, with the size of the picture, the number of `image` elements that use
the link (`elements`), the size of the picture (`bytes`: the SVG text of a vector picture, the PNG of a raster one), and
its `mode`: `vector` when every element was replaced by the SVG of the picture, `raster` when every one holds a PNG
picture, and `mixed` for both; `rebased` lists the relative links that were rewritten for the
folder of the copy. With nothing to flatten, `flattened` is `false` and `replaced`, `rebased`, and `outputs` are empty.
With `--self-contained`, the array `inlined` follows `rebased` and lists each embedded file, with its format, the media
type of its `data:` URI, the number of `image` elements that use the link, and the size of what was embedded (an SVG
file is spliced and is in `replaced`, not in `inlined`):

```text
"inlined":[{"href":"photos/front.png","format":"png","mediaType":"image/png","elements":1,"bytes":20480}]
```

The diagnostics have the shape of those of `render`, with `page` for a report about a page of a linked document.
When the drawing has SVG position bindings, the object `"bindings":{"resolved":3,"unresolved":0}` follows `rebased`, and
the text result ends with `, 3 bindings resolved`: each resolved binding is written with the numbers of the picture
that replaces its link (its size and the positions recorded when its pixels were drawn; no linked file is drawn twice
for them), its `cn:` attribute is removed, and so is the namespace declaration
when nothing uses it any more; a binding that fails keeps its attribute and numbers and is a warning (with
`--strict` the error `svg-binding-failed`, and nothing is written).

#### Flatten Reference

This list is also the *Reference* and *Command line* sections of `canvasnet help svg flatten`; a test keeps the two the
same.

- **replaced**: An `image` whose link names a file only CanvasNet draws: a Mermaid or PlantUML diagram, a MathML
  equation, an OpenSCAD model, a Vega-Lite chart, or a page of a PDF, PPTX, or VSDX document, with or without a fragment
  (`#page=2`, `#def.width=20`, `#param.t=5`, `#theme=dark`, `#display=inline`), and an SVG file that links such a file
  directly or through further SVG files. A diagram, a chart, or an equation (any kind that can be written as SVG) is
  spliced into the copy as vector graphics in place of the whole `image` element, its text staying text; every other
  kind has its `href` (or its `xlink:href` when it has no `href`) become a `data:image/png;base64` URI of the picture.
- **vector**: A spliced picture is a group that carries over the attributes of the `image` element, clips to the
  placement box, maps the `viewBox` onto it with the element's `preserveAspectRatio`, and has every `id` and reference
  prefixed (`cnv1-`) so that nothing collides. An element whose box is not absolute numbers, and a picture that cannot
  be placed, keep the PNG picture with the warning `svg-flatten-vector-fallback`.
- **kept**: Everything else the SVG model carries, as standard SVG (style sheets resolved onto the elements), a byte
  order mark, raster pictures and SVG files that link only rasters and SVG files (unless the copy is self-contained),
  `data:` URIs (never followed), same-document `#` links, and network links.
- **dropped**: Comments, formatting, `metadata`, `script`, `foreignObject`, and elements or attributes of other
  namespaces (`inkscape:`) are not carried: a warning each (one per namespace or element kind for attributes), and an
  `unsupported-feature` error with `FlattenRequest.Strict`.
- **size**: Each picture is drawn at the size of its placement in the drawing at its natural size (through the `viewBox`
  and every transform), times the scale factor (`FlattenRequest.Scale`, 1 by default); the SVG
  reader still fits it with `preserveAspectRatio`.
- **other folder**: When the copy is written to another folder, the relative links that are left are rewritten so they
  find their files from there; a drive letter or UNC path is left as written.
- **self-contained**: With `FlattenRequest.SelfContained`, every other local link (a relative or absolute path, or a
  `file:` URI without a host) is embedded too, so the copy needs no other file: a PNG, JPEG, GIF, or WebP file as a
  `data:` URI of its own bytes, not resampled (a PNG, JPEG, or GIF file is first decoded as render decodes it, to check
  it; CanvasNet cannot draw WebP, but browsers and WeasyPrint can, so a WebP file is checked by its signature only); a
  BMP, TIFF, or JPEG 2000 file as a `data:image/png` URI of its first picture at its own size; and an SVG file spliced
  into the copy as vector graphics, after its own local links are embedded the same way. The fragment and query of
  an embedded link are not kept. A file that cannot be embedded (missing,
  denied, over a limit) keeps its link and is reported as for render; a linked file that is found but broken (a
  truncated PNG, say), or whose bytes are not of the format its name says, is an error naming both files.
  `FlattenResult.Inlined` lists what was embedded.
- **bindings**: A position binding (cn:x2y2 and the others, see `canvasnet help svg bindings`) is baked with the numbers
  of the picture that replaces the link (its size and recorded positions); its `cn:`
  attribute is removed, and the namespace declaration too when nothing uses it. The result counts them
  (`FlattenResult.ResolvedBindings` and `UnresolvedBindings`); a binding that fails keeps its attribute and numbers.
- **nothing to flatten**: When the drawing links no such picture, or shows none, nothing is written and the result
  replaces no picture.
- **limits**: The links are drawn by the resolver of a render, with its link rule, file-access mode, and limits (at most
  64 pictures, nested ones included, 4 levels, and the pixel budget). The copy is at most 64 MiB (`size-limit`), and
  within the SVG reader's budgets (5,000,000 characters, and 64 MiB of embedded pictures; `size-limit`), and the
  drawing must be UTF-8 (`unsupported-feature` for another declared encoding unless the file is plain ASCII). A
  self-contained copy reads the files it embeds under the same mode: at most 64 different files of at most 16 MiB, 4
  levels deep, no cycles, and 64,000,000 pixels for the pictures it decodes (to check them or to turn them into PNG).
- **strict mode**: With `FlattenRequest.Strict`, a link that is not drawn (`svg-image-unresolved`,
  `svg-image-too-large`, `image-fragment-invalid`, or `image-page-out-of-range`) or not embedded is an
  `unsupported-feature` error, as for render, and so is text that a linked SVG file does not draw or draws without a
  feature (`svg-text-not-drawn`, `svg-text-unsupported`); a link the file-access mode denies (`image-access-denied`) is
  the error `file-access-denied`; a position binding that fails is the error `svg-binding-failed`;
  `svg-flatten-image-not-drawn` stays a warning.
- **command**: Run `canvasnet flatten page.svg -o page.flat.svg` to write the copy; `--scale` multiplies the size of
  every picture, and `--self-contained` also embeds the local files the drawing links (see self-contained), for example
  when a document embeds the copy as a `data:` URI.
- **JSON**: The JSON document counts bindings.resolved and bindings.unresolved, and `flattened` is false when nothing
  was flattened; each `replaced` entry ends with `mode` (vector, raster, or mixed); with `--self-contained`, `inlined`
  lists each embedded file (href, format, mediaType, elements, bytes).
- **exit code**: When there is nothing to flatten, nothing is written and the exit code is 0; the text says nothing to
  flatten.
- **`--strict`**: Strict mode, as above.

### pandoc-filter

`pandoc-filter` is the command that the Lua shim `docs/filters/canvasnet.lua` runs once per Pandoc run (see *Using the
Tool in Pandoc Documents*). It reads a Pandoc JSON document from standard input, draws its pictures, and writes the
transformed document to standard output; `--write-shim <file>` writes the shim. `--input` and `--output` read and
write files instead, which helps to try the filter on a document written by `pandoc -t json`:

```bash
canvasnet pandoc-filter --write-shim docs/filters/canvasnet.lua
pandoc guide.md -t json -o doc.json
canvasnet pandoc-filter --protocol 1 --filter-path docs/filters/canvasnet.lua --format html5 --input doc.json -o out.json
```

The shim passes `--protocol`, `--filter-path`, `--format`, `--pandoc-version`, `--resource-path` (repeatable; `.` when
none is given), `--pandoc-output`, and `--embed-resources`; `--jobs` (1 to 64) sets how many pictures are drawn at
once, instead of `CANVASNET_JOBS`. `canvasnet help pandoc` is the reference.

### Values: Sizes, Geometry, and Colors

Each kind of value, its grammar, and examples:

- **Size**: `WxH`, both whole pixels, 1 to 8192. Examples: `800x600`.
- **Geometry**: `x,y,w,h` or `WxH+X+Y`; each value in pixels (`10`, `10px`) or percent (`10%`); `WxH` alone is at 0,0.
  Examples: `10,10,200,100`, `200x100+10+10`, `10%,10%,80%,80%`.
- **Color**: `#RGB`, `#RGBA`, `#RRGGBB`, `#RRGGBBAA` (alpha **last**), the same without `#`, a CSS color name, or
  `transparent`. Examples: `#336699`, `#33669980`, `white`, `steelblue`, `transparent`.
- **Border**: One number for every side, or `l,t,r,b`. Examples: `8`, `0,0,32,32`.
- **Degrees**: A number, clockwise; negative turns counterclockwise. Examples: `90`, `-90`, `3.5`.

Any of the 148 CSS color names is accepted in any letter case (for example `black`, `white`, `gray` or `grey`, `red`,
`orange`, `steelblue`, `rebeccapurple`). The `rgb()` and `hsl()` function forms are not accepted. In a shell,
quote
a color that starts with `#` (`'#336699'`) or use the form without `#`, because many shells treat `#` as a comment.
A value that does not match its grammar is a `usage-error` that quotes the value and shows an example.

### File Access

> **Breaking change.** Earlier versions read the files a document references only from the folder of the input and
> below it, and never through a symbolic link. The tool now reads them as Pandoc reads images: any regular local
> file, relative to the file that names it. Exactly the old confinement is
> `--file-access roots,no-symlinks --allow-root <folder of the input>`. Without `--allow-root`, `roots` also allows
> everything under the current folder. See *Migrating from the Folder Sandbox* in the CanvasNet User Guide.

A document can reference other files: the `<image href>` of an SVG drawing, the pictures of a Mermaid diagram, the image
marks and the data files of a Vega-Lite chart, the `include` and `use` files of an OpenSCAD model, the `!include` files
of a PlantUML diagram, and the pages of a linked document. The **file-access mode** decides which of those local files
may be read, for `render` and its verbs, `inspect`, `compare`, `montage`, and `flatten`:

- **`any`** (the default) reads every regular local file, as Pandoc does: a relative path (with `..`), an absolute or
  drive path, a local `file:` URI, and a symbolic link or junction.
- **`roots`** reads only files inside the allowed folders. `--allow-root <folder>` names them (repeatable; a relative
  folder is taken from the current folder); without it, the folders are the **current folder and the folder of each
  input**, so `roots` alone also allows everything under the current folder. Both the path as written and the real
  path of the opened file must be inside; the real path is compared exactly, letter case included, in the case stored
  on disk, so a folder that differs from an allowed folder only in letter case is outside it, while on a
  case-insensitive volume a folder or reference written in another letter case still works. For a document you do not
  trust, name its folder with `--allow-root`.
- **`no-symlinks`** refuses a reference that passes through a symbolic link or junction below the folder of the input.
- **`roots,no-symlinks`** applies both rules (in either order, in any letter case). With
  `--allow-root <folder of the input>` it is exactly the confinement of earlier versions.

`--allow-root` alone implies `roots`. `--allow-root` with `--file-access any` or `--file-access no-symlinks` is a
`usage-error` that names the conflict, and so is an unknown mode or an `--allow-root` folder that does not exist: the
mistake is reported before any input is opened. In every mode, the **inputs named on the command line are never
judged** (only the files they reference), a network URL, a UNC path, a `file:` URI with a host, and a device path are
never read, and every limit holds (a mode decides which files may be read, never how much). `info` has no file-access
option: it measures a chart under `any`.

A picture the mode denies is the warning **`image-access-denied`** (the rest is drawn; `--strict` makes it the error
`file-access-denied`), and an OpenSCAD include, a PlantUML `!include` file, or a Vega-Lite data file the mode denies is
the error **`file-access-denied`**, which names the file as written and where it is referenced; no output is written.
The JSON result never reports the mode itself. The `detail` of an `image-access-denied` note holds host paths, so a
service that shows notes to untrusted authors should remove it.

A folder on a **network share** (or a file system the system does not know to be local) is read only under `roots`,
because naming the folder with `--allow-root` is the consent: the files are still confined to the allowed folders, but
the checks that need a local file system (the refusal of a hard link, and of a link swapped in during the open) may not
hold, so each file read that way is used and reported as a warning of its kind (**`image-reduced-guarantees`** for a
picture, **`scad-include-reduced-guarantees`** for an OpenSCAD include or use file,
**`plantuml-include-reduced-guarantees`** for a PlantUML `!include` file, and **`vl-data-reduced-guarantees`** for a
Vega-Lite data file; `--strict` does not fail on them). A local folder keeps every guarantee. `no-symlinks` alone
refuses a share, with a hint to use `--file-access roots,no-symlinks --allow-root <share folder>` or
`--file-access any`, and `any` reads it like any file. The Pandoc filter passes the working directory and the picture's
folder as roots when it confines pictures, so a document on a share is read with the same warning; with its default mode
(`any`) nothing changes. `canvasnet help shares` summarizes this.

```bash
# Links must stay in the docs and assets folders
canvasnet render docs/diagram.svg --allow-root docs --allow-root assets -o diagram.png --json

# Exactly the confinement of earlier versions: the folder of the input and below it, and no symbolic links
canvasnet render docs/diagram.svg --file-access roots,no-symlinks --allow-root docs -o diagram.png

# Fail instead of leaving out a denied picture
canvasnet flatten diagram.svg -o flat.svg --file-access roots --strict --json
```

#### File Access Reference

This list is also the `canvasnet help files` card, bullet by bullet; a test keeps the two the same.

- **`any`**: The default (`FileAccessPolicy.AllowAll`). A document may reference every regular local file, as Pandoc
  reads them: a path relative to the file that holds the link, a path with .., an absolute or drive path, a local file:
  URI, and a symbolic link or junction.
- **`roots`**: Only a file inside one of the folders of the policy (`FileAccessPolicy.UnderRoots(folders)`). Both the
  path as written and the real path of the opened file must be inside, so a link that leads out is denied, and so is a
  path outside that links back in. A file with more than one hard link is refused.
- **`no-symlinks`**: A reference may not pass through a symbolic link or junction below the folder of the input it
  starts from (`FileAccessPolicy.NoSymlinks`); that folder and the folders above it are trusted. A file with more than
  one hard link is refused.
- **`roots,no-symlinks`**: Both rules (`FileAccessPolicy.Combine` of `UnderRoots(folder)` and `NoSymlinks`, named
  roots+no-symlinks). With the folder of the input as the root, it is exactly the confinement that earlier versions
  applied by default. For a document you do not trust, confine it to its folder.
- **`FileAccess`**: The policy of a render: `ViewerRenderOptions.FileAccess` for `CanvasNetViewer.Render`, or
  `SourceOptions.FileAccess` for the operations of the Imaging namespace (probe with the policy you will render with: an
  operation refuses the facts of a probe made under another one). The default is `AllowAll`.
- **`FromDelegate`**: A host can add its own rule with `FileAccessPolicy.FromDelegate(name, check)`, alone or combined
  with the built-in policies.
- **`inputs`**: The policy confines the files a document references (images, pictures, data files, includes, linked
  pages), at every level, with the hard-link refusal, link rules, and roots. The file named on the command line and the
  output path are used as given.
- **`equations`**: A MathML equation reads no other file: its links (href) are reported and never followed, in every
  mode.
- **`never read`**: A network URL (http:, https:, and other schemes), a UNC or network path, a file: URI with a host, a
  device path, an alternate data stream, and anything that is not a regular file are never read.
- **`letter case`**: The real path of an opened file is compared letter for letter, in the case its folders and its name
  have on disk, so a folder whose name differs from an allowed folder only in letter case is outside it. On a
  case-insensitive volume a reference or a root folder in any letter case still works. A file whose spelling on disk
  cannot be confirmed to name the opened file is denied.
- **`limits`**: Every size and count limit holds in every mode; a mode decides which files may be read, never how much.
  See `canvasnet help limits`.
- **`image-access-denied`**: Warning: a picture (an SVG image, a Mermaid picture, a Vega-Lite image mark, or a linked
  page) that the mode denies is not drawn, and the rest is; the message names the link, the mode, and why. In strict
  mode it is the error file-access-denied.
- **`file-access-denied`**: Error: an OpenSCAD include or use file, a PlantUML !include file, or a Vega-Lite data file
  that the mode denies, or a denied picture in strict mode; the message names the file as written and where it is
  referenced. No output is written.
- **`real path unavailable`**: A mode other than any needs the real path of every opened file. Where the system cannot
  tell it (Linux without /proc, for example), the file is denied, never read unchecked.
- **`detail`**: The detail of an image-access-denied note (`Detail` of the diagnostic) holds the reference, the
  requested and real paths, and the mode. These are host paths: a service that shows notes to untrusted authors should
  remove them.
- **`--file-access <mode>`**: Chooses the mode for render and its verbs, inspect, compare, montage, and flatten: any,
  roots, no-symlinks, or roots,no-symlinks, in any letter case. Anything else is a usage-error that lists the modes.
  info always measures under any. The files named on the command line are never judged by the mode.
- **`--allow-root <folder>`**: A folder that referenced files may be in; repeatable. It implies --file-access roots and
  replaces the default folders (without it, roots allows the current folder and the folder of an input). A relative
  folder is taken from the current folder, and a folder that does not exist is a usage-error; with --file-access any or
  no-symlinks it is a usage-error that names the conflict.
- **`earlier versions`**: Exactly the confinement that earlier versions applied by default is
  `--file-access roots,no-symlinks --allow-root <folder of the input>`. For a document you do not trust, name its
  folder with --allow-root.
- **`--strict`**: A denied picture is the error file-access-denied; the detail of an image-access-denied note is in the
  JSON result.
- **`default`**: The pandoc-filter command passes no mode, so a document reads its pictures, includes, and data as
  Pandoc reads its images.
- **`CANVASNET_FILE_ACCESS`**: Set it to roots, no-symlinks, or roots,no-symlinks to pass --file-access to every render
  and flatten of the filter; a picture the mode denies then stops the build.
- **`CANVASNET_ROOTS`**: Folders separated like PATH (; on Windows, : elsewhere), passed as one --allow-root each as an
  absolute path (a relative folder is taken from the working directory); it implies roots. Without it, roots gets the
  working directory and the folder of the picture as --allow-root. These arguments are part of the cache name of every
  picture, so a picture drawn without them, or from another working directory, is not reused.
- **`hashing`**: The filter reads the files a picture references to name it in the cache, and in a restrictive mode it
  judges them as the tool does, by the real path of the opened file: a file outside the folders, a link that leads
  outside them, and under no-symlinks any link are never read.

## Help Topics

`canvasnet help <subject>` explains the tool from the tool itself, offline and for the installed version. The subject
is a command (see *Commands*) or one of eighteen help topics, which cover the input formats, how to make pictures look
good and compose them, and the subjects that apply to every command. A subject is matched in any letter case, and a
topic may be named by an alias.

| Topic | Aliases | What it covers |
| --- | --- | --- |
| `scad` | `openscad` | OpenSCAD models, drawn as one still picture from a named viewpoint |
| `vega-lite` | `vegalite`, `vl` | Vega-Lite charts: the supported subset of Vega-Lite 5 and 6 |
| `mermaid` | `mmd` | Mermaid flowchart, sequence, class, state, ER, pie, gantt, mindmap, packet, git graphs, themes |
| `plantuml` | `puml` | PlantUML sequence, activity, class, object, state, use case, component, deployment diagrams |
| `mathml` | `mml`, `equation` | MathML Core equations: elements, attributes, worked formulas, and pitfalls |
| `svg` | | SVG drawings: the supported subset, drawn sharply at the target size, and embedding with `<image href>` |
| `pdf` | | PDF documents: a page is drawn as an image |
| `pptx` | `powerpoint` | PowerPoint presentations: each slide is a page |
| `vsdx` | `visio` | Visio drawings: each drawing page is a page |
| `raster` | `png`, `jpeg`, `jpg`, `bmp`, `tiff`, `tif`, `gif`, `jpeg2000`, `jp2` | The pixel images read and written |
| `style` | | Making pictures look good: palette, font sizes, spacing, backgrounds, resolution, and checking the PNG |
| `composition` | | Combining diagrams, charts, models, and pages in one figure |
| `positions` | `position` | Where the nodes, edges, marks, and axes of a diagram or chart land in the picture |
| `errors` | | Failures, the stable error codes, exit codes, and what `--strict` changes |
| `limits` | | The largest sizes and budgets accepted, and the error each one produces |
| `files` | `file-access`, `links` | Which files a document may reference, `--file-access`, and the Pandoc filter |
| `json` | | The `--json` result documents |
| `pandoc` | `filter` | The Pandoc filter: the Lua shim, the picture attributes, the cache, and the variables |

### Help Cards

Each topic is a tree of short help cards, so an agent reads only what it needs. A topic prints its index card: what
the format is, the cards below it with their summaries, and related topics. Further words name a card below it, by
name or alias, in any letter case; the words may also be joined with `/`:

```bash
canvasnet help mermaid             # the index of the Mermaid cards
canvasnet help mermaid gantt       # gantt chart syntax and tags
canvasnet help mmd gantt settings  # the gantt settings and known differences
canvasnet help svg composition     # SVG as the layout of a figure
canvasnet help topics              # every card, one line each, with its command and summary
canvasnet help --search gantt      # the cards about a word, best first
canvasnet help --tag mathml         # the cards that have a tag
```

A card is plain text in Markdown form: its title, its summary, and its body, wrapped at the output width, followed by a
generated footer. The footer lists the cards below it (`## Subtopics`), its examples (`## Examples`), and related cards
(`## See also`). Every entry of the footer is the exact command that prints the card, with that card's summary, so a
reader follows a link by running it; a link in the body to an example reads as the full command that prints it,
`canvasnet help <card> --example <name>`, naming the card that holds the example. For example, `help mermaid gantt`
leads to `help mermaid style`, which leads to `help mermaid composition` and the `style` and `composition` topics. Every
card is at most 7,000 characters, and an index card at most 4,000.

The tree of a format has the same parts every time: what is **supported**, what is **unsupported**, the **options** that
apply, the **diagnostics** it reports and how `--strict` treats them, and the **known differences** from the original
program. Each drawing format (`scad`, `vega-lite`, `mermaid`, `plantuml`, `mathml`, and `svg`) also has a `style` card
(how to make the picture look good) and a `composition` card (how to place it in, or combine it with, other pictures),
linked to the `style` and `composition` topics. The cards are embedded in the tool, so they work offline and always
describe the version that is installed.

The cards about the formats come from the CanvasNet Viewer library, which gives programs that use the library (for
example agent toolkits) the same help as data (see *Help for agents* in the CanvasNet Viewer guide). The library card
describes a subject in library terms, such as strict mode or the requested width, and the tool appends a
`## Command line` section with the options, commands, and command examples of the subject, so a card reads first what
holds for every host and then how to do it with `canvasnet`. The `json` and `pandoc` topics are the tool's own. Every
card also has **tags** from a closed vocabulary, which the JSON documents carry: the format it is about (`svg`,
`mermaid`, `plantuml`, `mathml`, `scad`, `vega-lite`, `pdf`, `pptx`, `vsdx`, or `raster`; none for a general card) and
at least one scope (`authoring`, `design`, `composition`, `diagnostics`, `limits`, `hosting`, or `file-access`). This
guide stays the narrative; the cards are the quick reference, and they are tested against the code (the options, the
error codes, the diagnostic identifiers, the limits, and every example) and, for the style advice, against the renderer.

The cards ship tiny examples. The source examples of `scad`, `vega-lite`, `mermaid`, `plantuml`, `mathml`, and `svg` are
files that render with `--strict` without a diagnostic, including a styled Mermaid flowchart
(`help mermaid style --example styled`), a styled Vega-Lite chart (`help vega-lite style --example styled`), an SVG
figure that embeds both (`help svg composition --example report`), and a framed figure of a model with a title band and
callout arrows that end on its anchors (`help svg framed-figure --example framed`), and two connectors whose arrowheads
land on the edges of their target boxes (`help svg arrows --example arrows`); the other examples are command lines:

```bash
# Read a card, print its examples in full, and print one alone: the output is only the source, so it can be saved
canvasnet help scad language
canvasnet help scad language --examples
canvasnet help scad --example plate > plate.scad
canvasnet render plate.scad --view top --size 400x400 -o plate-top.png --json
```

- `--example <name>` prints only the example: the source of a file (an `.scad`, `.vl.json`, `.mmd`, `.puml`, `.mml`, or
  `.svg` file) or, for a card whose example is a command, the command line. It finds the example on the card or on any
  card below it, so `help scad --example plate` and `help scad language --example plate` print the same file. Nothing
  else is written to standard output.
- `--examples` prints every example of the card in full: its name, kind (`source`, `command`, or `snippet`), file
  name, description, and content in a code block. It then lists the cards below it that have examples, each with its
  `--examples` command, so `help mermaid --examples` points at the cards of the diagram types. A `snippet` is not
  rendered alone, because it refers to other files (the `embed`
  example of `svg` is a diagram that links a model, a chart, and an SVG file beside it, the `pictures` example of
  `mermaid` a flowchart whose nodes show a model and a chart, and the `report` example of `svg` a figure that embeds the
  styled diagram and chart).
- `--examples` on a card without examples, of its own or below it, says so and lists nothing.
- `--search <text>` lists the cards whose title, summary, aliases, tags, or example names match the words, best first,
  each with the command that prints it (it also searches the headings and the text of the cards). `--tag <tag>`
  (repeatable) lists the cards that have any of the tags, `--all` lists every card in the index instead of the topics,
  and `--source <name>` (`canvasnet-viewer` for the cards about the formats, `canvasnet-tool` for the tool's) limits the
  index, a search, or a tag list to one source.
- `--format text`, `markdown`, or `json` (in any case) chooses the output (`json` is the same as `--json`, also for
  failures), and `--width <columns>` (20 to 500, or `auto`) wraps the generated text at another width than 78.
- `--json` writes any help output as one JSON document, without a banner or color codes (see *Help Documents*).
- An unknown subject is a `usage-error` that names the closest subject (`Did you mean 'scad'?`) when there is one and
  lists the valid subjects. An unknown card below a card is a `usage-error`
  (`Unknown help card 'giant' under 'mermaid'.`) whose hint names the closest card as its command
  (`Did you mean 'canvasnet help mermaid gantt'?`), lists up to ten of the cards at that level, and gives the commands
  that list and search them. `--example` and `--examples` need a card (a command, `topics`, or `help` has none:
  `'render' has no examples; only help cards do.`), the hint of an unknown example name lists up to ten of the examples
  and gives the command that lists them all, and an unknown option, an option without its value, and two of `--example`,
  `--examples`, and `--search` together are usage errors. Every mistake exits
  with 1 and prints `Error: usage-error: ...` and `Hint: ...` on standard error (with `--json` or `--format json`, the
  `hint` of the failure document). A mistake for which HelpCards has no hint of its own gets
  `Hint: Run 'canvasnet help' for the help options, or 'canvasnet help topics' to list the help cards.`
- A leading `help` is ignored: `canvasnet help help mermaid` prints the `mermaid` card.
- A topic name used as a command (`canvasnet scad`) is an unknown command whose hint says that it is a help topic and
  to run `canvasnet help scad`. `canvasnet scad --help` prints the `scad` index card.

### Changes in the Help Command

The help cards are now read and printed by the DemaConsulting.HelpCards library. The cards, their paths, the subjects,
and the JSON contract (the envelope, the `kind` of each document, the keys a reader uses, the failure document, and exit
code 1) are the same; these things differ from earlier versions:

- The `json` and `pandoc` topics are listed after `files`, in the index, in `help topics`, and in the JSON documents.
- `canvasnet help` lists the help topics by name under `Help topics (canvasnet help <topic>):`, after a `Help options:`
  section, and ends with an `Options:` line; the aliases of the topics are no longer listed there.
- A link to an example reads as the full command that names the card that holds the
  example. `help topics` lists every card as its command, indented by depth.
- The JSON documents have more keys (see *Added keys*), and the keys of a `card` document and of the entries of the
  `topics` document are written in another order (`title` and `summary` before `aliases` and `tags`).
- The new options `--search`, `--tag`, `--source`, `--all`, `--format`, and `--width`; `--examples` on a card without
  examples lists nothing instead of failing.
- The words of the errors below a topic (an unknown card or example, a wrong option) are those of HelpCards.
- An option without its value, `--example` or `--examples` without a card path, and two of `--example`, `--examples`,
  and `--search` together have HelpCards' words (for example `Option '--tag' needs a value.`). They share one hint,
  `Run 'canvasnet help' for the help options, or 'canvasnet help topics' to list the help cards.`, instead of a hint
  for each case.
- A leading `help` is ignored (`help help mermaid` prints the `mermaid` card), and a help path may have any number of
  words.

## JSON Output

With `--json` a command writes one JSON document on one line to standard output (and nothing else there). The
document is deterministic: fixed key order, invariant culture numbers, ASCII only (other characters are written as
`\uXXXX`), and a `schemaVersion` that is `2` and changes only when a document changes incompatibly. Every document
starts with the same envelope.

| Key | Meaning |
| --- | --- |
| `schemaVersion` | The version of the document layout (2) |
| `ok` | `true` for a result, `false` for a failure |
| `command` | The command that ran (see the next paragraph) |

`command` is the canonical name (`render` for `convert`); for an unknown command it is the name as typed, and it is
`null` only when the command line was rejected before a command was known (a bad global option). `--version --json`
writes the `version` document (`command` is `version`, with `tool` `{"name","version"}`, the version `--version`
prints), and `--json` with no command writes the `index` document of `help` (the same as `help --json`); both exit with
0, as the text forms do.

### Success Documents

`formats --json` adds `tool` and `library` (`{"name","version"}`), `inputs` (one `{"format","kind","extensions",
"multiPage","vector","helpTopic"}` per input format; `helpTopic` is the topic of `canvasnet help <topic>` that
describes the format), `outputs` (`{"format","extensions","alpha","lossy"}`), `quality`
(`{"min","max","default"}`), and `maxDimension`.

`info --json` adds `input` (`{"path","format","bytes"}`, and `fragment` when the input path had one, see *Fragments on
Input Paths*; the same `fragment` member is in the `input` object of `render`, the verbs, and `inspect`, in the `a` and
`b` objects of `compare`, and in each cell of `montage`, where `path` or `input` is always the file) and one of these
objects:

```json
{"schemaVersion":2,"ok":true,"command":"info","input":{"path":"shapes.svg","format":"svg","bytes":303},"image":{"width":100,"height":80,"channels":4,"hasAlpha":true,"canDecode":true,"frameCount":1}}
```

```json
{"schemaVersion":2,"ok":true,"command":"info","input":{"path":"report.pdf","format":"pdf","bytes":675},"document":{"pageCount":2,"pages":[{"page":1,"width":96,"height":64,"widthPt":72,"heightPt":48,"rotation":0},{"page":2,"width":96,"height":64,"widthPt":72,"heightPt":48,"rotation":0}]}}
```

```json
{"schemaVersion":2,"ok":true,"command":"info","input":{"path":"inc.scad","format":"scad","bytes":63},"model":{"modules":[],"functions":[],"directives":[{"kind":"include","path":"lib.scad","line":1}]}}
```

- `image` (raster, SVG): `width`, `height` in pixels, `channels`, `hasAlpha`, `canDecode`, `frameCount`, and
  `exifOrientation` (a JPEG that has one, 1-8).
- `document` (PDF, PPTX, VSDX): `pageCount` and `pages`, each with `page` (from 1), `width` and `height` in pixels at
  96 dpi, `widthPt` and `heightPt` in points, and, when there is one, `rotation` (PDF) and `name` (VSDX). Without
  `--page` or `--all-pages` only the first page is listed.
- `model` (SCAD): `modules` and `functions` (names) and `directives` (`kind` `include` or `use`, `path`, `line`).
- `chart` (Vega-Lite), after an `image` object that gives the laid-out `width` and `height`: `title` and
  `schemaMajorVersion` when the specification has them, `marks` (the mark types as written), `dataReferences` (each with
  `kind` `inline`, `url`, `name`, or `sequence`, `url` and `rows` when known, and the `line`), and `parameters` (names).
- `diagram` (Mermaid), after an `image` object that gives the laid-out `width` and `height`: `type` (`flowchart`,
  `sequence`, `class`, ...), `supported` (whether this version draws the type), `direction`, `title`, and `accTitle`
  when the diagram has them, and `nodes`, `edges`, and `subgraphs` (the counts; the participants, messages, and boxes
  of a sequence diagram; the classes, relations, and namespaces of a class diagram; the states, transitions, and
  composite states of a state diagram; the entities, relationships, and subgraphs of an entity relationship diagram;
  the slices of a pie chart as nodes; the tasks and sections of a gantt chart as nodes and subgraphs; the nodes and
  edges of a mindmap; the blocks of a packet diagram as nodes; the commits of a git graph and the links to their
  parents; zero for a type that is not drawn):

```json
{"schemaVersion":2,"ok":true,"command":"info","input":{"path":"flow.mmd","format":"mermaid","bytes":313},"image":{"width":674,"height":286,"channels":4,"hasAlpha":true,"canDecode":true,"frameCount":1},"diagram":{"type":"flowchart","supported":true,"direction":"LR","title":"Order flow","nodes":5,"edges":5,"subgraphs":1}}
```

For a PlantUML diagram the `diagram` object has the same members without `direction` and `accTitle`: `type` is
`sequence`, `activity`, `class`, `object`, `state`, `usecase`, `component`, `deployment`, or a type that is not drawn
(`timing`, `mindmap`, ..., with `supported` false and zero counts), `nodes` are the participants of a sequence diagram,
the actions, start, stop, end, connector, and decision nodes of an activity diagram, the classes, objects, and maps of a
class or object diagram, the states and pseudo-states of a state diagram, or the elements of a use case, component, or
deployment diagram, `edges` its messages, arrows, relationships, transitions, or links, and `subgraphs` its boxes, its
swimlanes and partitions, its packages, its composite states, or its containers:

```json
{"schemaVersion":2,"ok":true,"command":"info","input":{"path":"checkout.puml","format":"plantuml","bytes":200},"image":{"width":254,"height":354,"channels":4,"hasAlpha":true,"canDecode":true,"frameCount":1},"diagram":{"type":"sequence","supported":true,"title":"Checkout","nodes":3,"edges":4,"subgraphs":0}}
```

For a MathML equation `info` adds the `equation` object after `image` (which gives the natural size): `display` (`block`
or `inline`), `elements` (the number of MathML elements, the `math` element included), `baseline` (the row of the
alphabetic baseline in the natural picture, in pixels from the top), `altText` only when the `math` element has one,
and `annotations` (the `encoding` of each annotation in order, an empty string for one without; always present):

```json
{"schemaVersion":2,"ok":true,"command":"info","input":{"path":"quadratic.mml","format":"mathml","bytes":648},"image":{"width":138,"height":44,"channels":4,"hasAlpha":true,"canDecode":true,"frameCount":1},"equation":{"display":"block","elements":22,"baseline":32,"altText":"x equals minus b plus or minus the square root of b squared minus 4 a c, all over 2 a","annotations":[]}}
```

`render`, `convert`, and the transformation commands add:

```json
{"schemaVersion":2,"ok":true,"command":"crop","tool":{"name":"canvasnet","version":"<version>"},"input":{"path":"shapes.png","format":"png","natural":{"width":100,"height":80}},"operations":[{"op":"crop","x":0,"y":0,"width":50,"height":80,"clamped":false}],"outputs":[{"path":"left.png","format":"png","width":50,"height":80,"bytes":205}],"diagnostics":[],"echo":[]}
```

- `tool`: the name and version of the tool.
- `input`: `path`, `format`, and `natural` (the size of what was loaded: the size of the file, or of the first page
  drawn). For a document, `pageCount`, and `page` (the page drawn; omitted with `--all-pages`).
- `operations`: every step that was applied, in order (see the following list).
- `outputs`: one entry per file written: `path` (as given), `format`, `width`, `height`, `bytes`, and `page` for a
  document.
- `diagnostics`: the features that were skipped, each `{"source","severity","code","message"}`, `page` for a document,
  and, only when there is something to say, `detail`, `location`, and `origin` after them (`source` is `scad`, `pptx`,
  `vsdx`, `vega-lite`, `mermaid`, `plantuml`, `mathml`, or `svg`; `code` is the library's stable feature token, such as
  `scad-module-surface`, `vl-mark-geoshape`, `mermaid-icon-unsupported`, `plantuml-theme-unsupported`, or
  `mathml-element-unsupported`, `vega-lite-warning` for a warning of the chart library, `vega-lite-info` (severity
  `info`, detail `vl-type-inferred`, never a failure with `--strict`) for a chart field without a `type`, which is drawn
  with the type Vega-Lite infers, `mermaid-warning` or `plantuml-warning` for a warning of a diagram library,
  `mathml-warning` for a warning of the equation library, or `svg-image-unresolved`, `svg-image-too-large`,
  `image-fragment-invalid`, `image-page-out-of-range`, `image-fragment-unknown-parameter`, or
  `image-fragment-duplicate-parameter` for an SVG `image` link, `svg-arrowhead-shape` for an arrowhead drawn by hand
  instead of with a marker, or `svg-text-not-drawn` and `svg-text-unsupported` for SVG text that is not drawn or drawn
  without a feature). `detail` is the finer identifier when `code` is a generic one (`scad-anchor-invalid` for a
  `scad-warning`, `vl-unknown-property` for a `vega-lite-warning`, `mermaid-config-unknown-key` for a
  `mermaid-warning`); `location` is `{"file","line","column"}` (a chart adds `"pointer"`, and a member that is not known
  is left out) where the file gave a position; `origin` lists the files, outermost first, that lead to an embedded
  file's note (a link of the SVG file you named has none). The `code`s and the other members are unchanged; a note
  without the extras has exactly the shape it always had. The same members are in the `diagnostics` of `inspect`,
  `compare`, and `montage`.
- `echo`: the text a SCAD model printed with `echo`.
- `anchors`: only for a SCAD model, after `echo`: the points it declared with `echo("anchor", "name", [x, y, z])`, in
  echo order, each `{"name","point":[x,y,z],"pixel":[x,y] or null,"inside"}` (see *Anchors* under *OpenSCAD Models*).
- `positions`: only with `--positions` (a diagram or a chart), after `echo`: the features the selectors matched, in the
  order of the picture, each `{"kind","id"}`, then `"text"`, `"line"`, `"view"`, `"name"`, `"mark"`, `"from"`, `"to"`,
  `"index"`, and `"values"` when it has them, then `"box":{"x","y","width","height"} or null`,
  `"pixel":[x,y] or null`, and `"inside"` (see *Feature Positions*).
- `positionsTruncated`: only with `--positions`: true when more features matched than `positions` holds (1000).

The operations, by `op`, and their fields besides `op`:

- **`auto-orient`**: `orientation` (the EXIF orientation, 2-8, that was applied).
- **`render`**: `width`, `height`; a document adds `page`, `dpi`, `background`; a model adds `view`, `azimuth`,
  `elevation`, `projection`, `width`, `height`, `background`, and when given `defines`, `time`, `maxTriangles`,
  `defaultColor`; a chart adds `width`, `height`, `timeZone` (always `UTC`), and `background` when one was given; a
  diagram adds `width`, `height`, `background`, and `theme` when one was chosen. For a model, `view`, `azimuth`,
  `elevation`, and `projection` report the view that was **used**: `view` is `iso`, `top`, another named view whose
  angles match, or `custom` (for example a view set by the model's `$vpr`).
- **`resize`**: `width`, `height`, and `filter` when one was chosen (a raster sized by `--scale`, `--width`, `--height`,
  or `--size`, or `--resize`).
- **`embed`**: A file an SVG embedded and drew: `href` (as written), `format`, `width`, `height` (the size it was loaded
  at); listed after the `render` and `flatten` of the SVG.
- **`fit`**: The loader's fit of a drawing into a `--width` by `--height` box has `width`, `height` (the box); the
  `--fit` operation has `width`, `height` (the result), `boxWidth`, `boxHeight`, `filter`, `allowUpscale`, `scaled`.
- **`flatten`**: `background` (transparency flattened over a color: a drawing over its background, or the JPEG encoder).
- **`crop`**: `x`, `y`, `width`, `height`, `clamped`.
- **`rotate`**: `degrees`, `width`, `height` (the size after rotating); an angle that is not a multiple of 90 also has
  `fill` (the corner color) and `filter` (`nearest` or `bilinear`), and `degrees` is then the angle normalized to 0 up
  to 360.
- **`flip`**: `axis` (`horizontal`, `vertical`, or `both`), `width`, `height`.
- **`pad`**: `left`, `top`, `right`, `bottom`, `color`, `width`, `height`.
- **`grayscale`, `invert`**: `width`, `height`.
- **`threshold`**: `auto` (whether the level was chosen by Otsu's method), `level`, `width`, `height`.
- **`levels`**: `black`, `white`, `gamma`, `width`, `height`.
- **`brightness`, `contrast`**: `amount`, `width`, `height`.
- **`auto-levels`**: `clip`, `applied`, and when applied `black` and `white`; `width`, `height`.
- **`deskew`**: `skewDegrees` (the tilt that was found; positive when lines descend to the right), `rotateDegrees` (the
  correction, 0 when none), `confidence` (0 to 1), `applied`, and when applied `fill` and `filter`; `width`, `height`.
- **`trim`**: `tolerance`, `x`, `y`, `width`, `height` (the box that was kept), `trimmed`, `empty`.
- **`grid`**: `spacing`, `color`, `verticalLines`, `horizontalLines`, `labels`, `width`, `height`.

The order of `operations` is: the steps of loading and sizing, the pipeline steps in the order written, and finally
the `flatten` of a JPEG output. With `--all-pages` every operation also carries its `page`. The set of operations may
grow in later versions of the tool; a program should ignore an `op` or a key it does not know.

`compare --json` adds `a`, `b`, `size`, `options`, `metrics`, `grid`, `worstCells`, `thresholds`, and `outputs`, and
`montage --json` adds `sheet`, `cells`, and `outputs`; both documents are described in the sections of the commands
(*compare* and *montage*). `inspect --json` adds `subcommand` and the fields described in *inspect*, and
`flatten --json` adds `tool`, `input`, `scale`, `flattened`, `replaced`, `rebased`, `inlined` (only with
`--self-contained`), `outputs`, `diagnostics`, and `echo` (see *flatten*).

### Help Documents

`help --json` (also `--help --json` and `help help --json`), `help topics --json`, `help <command> --json` (also
`<command> --help --json`), and `help <topic> [<card> ...] --json` write the help as one document in the same envelope,
with no banner and no color codes, and a `kind` that tells which document it is. The cards are rendered by the
DemaConsulting.HelpCards library inside the envelope of the tool, so the documents carry the keys below, in the order
written (the keys that HelpCards adds are listed in their places and under *Added keys*):

- **`index`** (for the tool): `usage`, `commands`, `topics` (each `{"name","aliases","summary"}`), `globalOptions`, then
  `tool`, `version`, `sources`, `cards`.
- **`command`** (for a command): `topic` (the command), `aliases`, `summary`, `usage`, `options`, `globalOptions`.
- **`topics`** (for `help topics`): `tool`, `version`, `sources`, then `cards` (each
  `{"id","title","summary","aliases","tags","source","depth","command"}`, every card, depth first).
- **`card`** (for a help card): `id`, `title`, `summary`, `aliases`, `tags`, `source`, `culture`, `body`, `children`,
  `seeAlso`, `examples`, `links`.
- **`examples`** (for `help <topic> [<card> ...] --examples`): `id`, `examples` (the card's own, each
  `{"name","kind","language","fileName","description","content"}`), `cards` (each
  `{"id","summary","command","examples"}`, the cards below it that have examples).
- **`example`** (for `help <topic> [<card> ...] --example <name>`): `id` (the card that was asked for), `example`
  (`card`, the card that holds it, then the same fields).
- **`search`** (for `help --search <text>`): `query` and `results`
  (each `{"id","title","summary","source","score","matchedOn","command"}`).
- **`cards`** (for `help --tag <tag>`): `filter` (`{"tags","sources"}`) and `cards` (each
  `{"id","title","summary","tags","source","command"}`).

The `body` of a card is its Markdown text. Each entry of `children` and `seeAlso` is
`{"id","title","summary","command"}`, where `command` is the exact command that prints that card. The `tags` of a card
are its format tag, if any, and its scope tags (see *Help Cards*), in the order the card lists them; a program can keep
only the cards it needs, for example the `authoring` cards of one format. Each option is
`{"name","aliases","takesValue","valueName",
"description"}`, and an example of a card carries its `content`, which is the source of a file or a command line
(`fileName` only for a file). A mistake, such as an unknown subject, card, example, or option, is the failure document
of the `help` command, `{"schemaVersion":2,"ok":false,"command":"help","error":{"code":"usage-error",...}}`, with no
`kind`, and exits with 1.

**Added keys.** The `index` document continues with `tool`, `version`, `sources` (each `{"name","title","summary"}`),
and `cards` (the topics, or every card with `--all`); the `topics` document has `tool`, `version`, and `sources` before
`cards`, whose entries also have `title`, `source`, and `depth`; a `card` document has `source`, `culture`, and `links`
(the link targets of the body); and an entry of `children` or `seeAlso` has a `title`.
The `json` and `pandoc` topics are listed after the other topics. Adding a key is not a breaking change, so a reader
that ignores unknown keys and reads keys by name needs no change.

> **Schema version 2.** Version 2 replaced the help `topic` document (with its `topic` and `sections` keys) by the
> `card` and `topics` documents, and dropped the constant `topic` key of the `index` document. Every other document is
> unchanged; a reader of version 1 documents needs no change apart from the help documents. The `tags` key of the
> `card` and `topics` documents was added later in version 2; adding a key is not a breaking change, so a reader that
> ignores unknown keys needs no change.

### Failure Documents

```json
{"schemaVersion":2,"ok":false,"command":"render","error":{"code":"page-out-of-range","message":"Page 9 does not exist: 'report.pdf' has 2 pages.","hint":"Pages are numbered from 1."}}
```

`error.code` is one of the codes in the next section, `error.message` describes the problem, and `error.hint`
(omitted when there is none) says what to do about it. The document has no exit-code field, because the exit code of
every failure is 1. A failure document is written whenever `--json` is on the command line, also with `--silent`,
because `--silent` silences only human-readable output and a JSON document is data.

One failure carries more than the error. When `compare` is given `--threshold` and a limit is not met, the document is
the failure envelope followed by the fields of the comparison, so that a single parse gives the failure and the
numbers:

```json
{"schemaVersion":2,"ok":false,"command":"compare","error":{"code":"threshold-failed","message":"rmse 23.91 is above the limit 10","hint":"The result and the pictures were written. ..."},"tool":{"name":"canvasnet","version":"<version>"},"a":{"path":"ref.png",...},"b":{...},"metrics":{"identical":false,"rmse":23.9,...},"grid":{...},"worstCells":[...],"thresholds":{"passed":false,"checks":[{"metric":"rmse","comparison":"<=","limit":10,"value":23.9,"passed":false}]},"outputs":[...],"diagnostics":[],"echo":[]}
```

A program that reads `ok`, `error.code`, and `metrics` handles both outcomes of a gate in one parse.

## Error Codes

The codes are stable: a code is never renamed once released, so a program may branch on them. The text of a message
and hint may be improved at any time.

Each code, its cause, and what to do:

- **`usage-error`**: The command line is wrong: unknown command or option, missing or malformed value (including an
  option name where a value belongs, as in `-o --scale`), a single-value option given more than once, conflicting
  options, a mistake in the page, geometry, color, angle, or view, or a missing output. What to do: Read the hint and
  `canvasnet <command> --help`.
- **`operation-failed`**: A command could not complete for a reason that is not one of the others. What to do: Read the
  message.
- **`input-not-found`**: The input file or folder does not exist. What to do: Check the path.
- **`input-unreadable`**: The input exists but cannot be read (permissions, a folder, a locked file). What to do: Check
  the permissions.
- **`unsupported-format`**: The input is not a format the tool reads (for example a DOCX or an unknown extension). What
  to do: See `canvasnet formats`.
- **`corrupt-input`**: The content is damaged or is not what its extension says (a truncated or garbage file), or a
  model, chart, diagram, or equation file is longer than the library reads. An SVG file that is not well-formed XML is
  named with the line and column of the error. What to do: Repair or replace the file.
- **`unsupported-feature`**: The file is valid but uses a feature the library cannot draw or decode (an arithmetic-coded
  JPEG, a PPTX shape the library lacks, or any skipped feature with `--strict`). What to do: Remove the feature, or drop
  `--strict` if it is only a skipped picture.
- **`page-out-of-range`**: `--page`, or a `page=` or `slide=` fragment of the input, is beyond the last page of the
  document. What to do: Pages are counted from 1; use `info` for the count.
- **`image-fragment-invalid`**: The fragment of an input path (`part.scad#def.width=20`) cannot be used: a value that is
  not valid, a name that is not an identifier, an unknown view, a page that is not a whole number, or a fragment over
  its limits. What to do: Fix the value, and quote the input in a shell; see *Fragments on Input Paths*.
- **`size-limit`**: A requested, declared, or resulting size exceeds 8192 pixels on a side (for a chart, only its
  laid-out size). When the size follows the input's natural size (no size option, or only `--scale`), the message
  names the scale that fits (`a scale of 0.56 or less fits`). What to do: Use a smaller size, scale, dpi, or border.
- **`same-input-output`**: The output file is the input file (also reached through a symbolic link). What to do: Name a
  different output.
- **`output-exists`**: The output exists and `--no-clobber` was given. What to do: Remove `--no-clobber` or choose
  another output.
- **`output-write-failed`**: The output could not be written (an invalid path, a file where a folder should be,
  permissions, a full disk). What to do: Check the output path.
- **`file-access-denied`**: A file the document references (an OpenSCAD include, a Vega-Lite data file, or with
  `--strict` a linked picture) is denied by the file-access mode (`--file-access`, `--allow-root`). What to do: Allow
  its folder with `--allow-root`, or reference a file the mode allows; see *File Access*.
- **`scad-error`**: A model has a syntax error, an evaluation error, or an include that cannot be read. What to do: The
  message has the file, line, and column.
- **`vega-lite-error`**: A Vega-Lite chart has an invalid specification (malformed JSON, a property of the wrong type,
  nesting or a string beyond the parser limits, plain Vega) or cannot be laid out or drawn, including a local data file
  that is missing or not valid. What to do: The message has the file, line, column, and JSON pointer.
- **`mermaid-error`**: A Mermaid diagram is not valid (no diagram keyword, a grammar error, an unknown shape, invalid
  frontmatter or shape data) or cannot be laid out. What to do: The message has the file, line, column, and `mermaid-*`
  code; the hint suggests the fix.
- **`plantuml-error`**: A PlantUML diagram is not valid (a statement the diagram type does not accept, an unknown
  `@start` tag, an `!include` file that is missing or cannot be read) or cannot be laid out. What to do: The message has
  the file, line, column, and `plantuml-*` code; the hint suggests the fix.
- **`mathml-error`**: A MathML equation is not valid (not well-formed XML, a document type, an unknown named reference,
  a root that is not `math`; an empty file is line 1, column 1) or cannot be laid out. What to do: The message has the
  file, line, column, and `mathml-*` code; the hint suggests the fix.
- **`budget-exceeded`**: A model exceeds a rendering limit, such as `--max-triangles`, or a chart or diagram exceeds a
  limit of its library while it is laid out or drawn (data rows, data files, data bytes, ticks, scene items; nodes,
  edges, nesting, layout work, pictures, painted pixels). What to do: Raise the limit (a model) or simplify the model or
  chart.
- **`size-mismatch`**: `compare` was given two inputs of different pixel sizes and no `--resize-to`. What to do: Add
  `--resize-to a`, `b`, or `WxH`.
- **`threshold-failed`**: `compare` measured a value on the wrong side of a `--threshold` limit (the result and the
  pictures were still written). What to do: Look at the pictures and the grid, fix the image or relax the limit.
- **`pandoc-filter-error`**: The `pandoc-filter` command cannot draw a picture of a Pandoc document: an attribute that
  is not valid, a source that is not in the resource path, too many files or levels, a `CANVASNET_*` variable that is
  not valid, or a cache file that cannot be written. What to do: The message names the picture; see *Using the Tool in
  Pandoc Documents*.
- **`positions-unmatched`**: With `--strict`, a `--positions` selector matched no feature of the diagram or chart;
  nothing was written (without `--strict` it is a warning with the same code). What to do: List the ids with the
  selector `all`, and check the case of ids and values; see `canvasnet help positions selectors`.

## Defaults

Each default, and how to change it:

- **Existing output file**: Replaced. To change it: `--no-clobber` makes it an error.
- **Output the same as the input**: Refused (`same-input-output`). To change it: Choose another output.
- **Output format**: From the output extension. To change it: `--format`.
- **JPEG quality**: 90. To change it: `--quality`.
- **Transparency in a vector source (SVG, document page, model, chart, diagram, or equation)**: Flattened over white (a
  chart over its own background). To change it: `--background <color>`; `--background transparent` keeps it.
- **Transparency in a raster source**: Kept (PNG, BMP, TIFF); a JPEG output flattens over `--background` or white. To
  change it: `--background <color>` flattens a raster too.
- **JPEG orientation**: Turned upright by its EXIF orientation; `info` reports the raw value. To change it:
  `--no-auto-orient`.
- **Resolution of a document page**: 96 dpi. To change it: `--dpi` (at most 2400).
- **Size of a drawing**: Its natural size. To change it: `--scale`, `--width`, `--height`, `--size`, `--dpi`.
- **Size of an OpenSCAD model**: 800 by 800 pixels. To change it: The size options.
- **Size of a Vega-Lite chart**: The size its specification lays out. To change it: The size options.
- **Size of a Mermaid diagram**: The size of Mermaid's SVG for it. To change it: The size options.
- **Theme of a Mermaid diagram**: `default`, unless the diagram sets one. To change it: `--theme`, or `#theme=` on the
  input.
- **Size of a PlantUML diagram**: The size of PlantUML's SVG for it, times its `scale` statement. To change it: The size
  options.
- **Look of a PlantUML diagram**: PlantUML's default look on white. To change it: `skinparam` in the diagram,
  `--background`.
- **Size of a MathML equation**: Its natural size, at the 16 pixel font size of a browser. To change it: The size
  options (`--scale` lays it out again, so it stays sharp).
- **Look of a MathML equation**: Black on white with the Noto Sans Math of DemaConsulting.Fonts, in the display of its
  `math` element. To change it: `mathcolor` and `mathbackground` in the markup, `--background`, `#display=`.
- **Fonts of a diagram**: The fonts of DemaConsulting.Fonts only. To change it: Not adjustable.
- **Time zone and fonts of a chart**: UTC, the fonts of DemaConsulting.Fonts only. To change it: Not adjustable.
- **Referenced files (pictures, includes, data files)**: Every regular local file, relative to the file that names it;
  never the network. To change it: `--file-access`, `--allow-root`.
- **SCAD view and projection**: The library chooses: `iso` for a 3D model, a flat `top` view for a model that is
  entirely 2D (or the model's own `$vpr`); orthographic. To change it: `--view`, `--azimuth`, `--elevation` (any of them
  makes the view explicit), `--projection perspective`.
- **SCAD default surface color**: Gray. To change it: `--default-color`.
- **Maximum triangles of a model**: 5,000,000. To change it: `--max-triangles`.
- **Resampling filter**: `auto`. To change it: `--filter`.
- **`--fit`**: Shrinks only. To change it: `--allow-upscale`.
- **Pad color**: `--pad-color`, else `--background`, else white for a drawing or document page and transparent for a
  raster. To change it: `--pad-color`.
- **Rotation fill (`--rotate`, `--deskew`)**: `--rotate-fill`, else `--background`, else opaque white when every pixel
  is opaque, else transparent. To change it: `--rotate-fill`.
- **Rotation sampling**: Bilinear. To change it: `--filter nearest`.
- **Photo options: `--trim-tolerance`, `--auto-levels-clip`, `--levels` gamma, `--grid` color**: 8, 1 percent, 1,
  `#FF00FFA0`. To change it: The options.
- **Deskew**: Searches -15 to +15 degrees; corrects a tilt of at least 0.05 degrees found with a confidence of at least
  0.4. To change it: Not adjustable.
- **Largest result of a rotation**: 8192 pixels on a side (`size-limit`). To change it: Shrink first with `--fit`.
- **Inspect: number of colors, radius**: 8, 0. To change it: `--count`, `--radius`.
- **Page of a document**: 1. To change it: `--page`, `--all-pages`.
- **Compare: tolerance, grid, gain, overlay weight**: 8, `4x4`, 4, 0.5. To change it: `--tolerance`, `--grid`, `--gain`,
  `--overlay-weight`.
- **Compare: inputs of different sizes**: Refused (`size-mismatch`). To change it: `--resize-to a|b|WxH`, with
  `--fit contain|stretch`.
- **Compare and montage: background**: Opaque white. To change it: `--background <opaque color>`.
- **Montage: cell, spacing, padding, fit, labels**: `256x256`, 8, 8, `contain`, none. To change it: `--cell`,
  `--spacing`, `--padding`, `--fit`, `--labels`.
- **Montage: columns**: The square root of the number of cells, rounded up. To change it: `--columns`.
- **Flatten: size of a replaced picture**: The size of its placement in the drawing at its natural size. To change it:
  `--scale`.
- **Largest side of an image**: 8192 pixels. To change it: Not adjustable.
- **Banner**: Only for `--help` (not with `--json`), `--validate`, and an empty command line. To change it: Not
  adjustable.

The size and EXIF steps always run before the first pipeline operation: for example `canvasnet render photo.jpg
--rotate 90 -o out.png` rotates the already upright photo, and `render drawing.svg --width 800 --crop 0,0,50%,100%`
crops the 800-pixel drawing, not the natural-size one.

## Using the Tool in Pandoc Documents

The Pandoc filter draws models, charts, diagrams, equations, and document pages with the tool when a document is built,
so a Markdown file can refer to the source of a picture instead of a rendered copy. It has two parts: a short Lua shim,
`docs/filters/canvasnet.lua`, which each documentation repository keeps, and the `pandoc-filter` command of the tool,
which does all the work. Pin the tool, let it write the shim, and add the shim to the Pandoc defaults file of each
document (it needs no other library; install the latest Pandoc, and the filter reports an error if Pandoc is too
old):

```bash
dotnet new tool-manifest
dotnet tool install DemaConsulting.CanvasNet.Tool
dotnet canvasnet pandoc-filter --write-shim docs/filters/canvasnet.lua
```

```yaml
filters:
  - docs/filters/canvasnet.lua
```

For each Pandoc run, the shim sends the whole document to `dotnet canvasnet pandoc-filter` once, on standard input, and
Pandoc continues with the document the tool writes back, so a document of many pictures starts the tool once. The tool
is not started at all for a document without a code block of class `mermaid`, `plantuml`, `mathml`, `vega-lite`, or
`vegalite`, without a code block of class `openscad` that also has the class `draw`, and without a local picture whose
name ends in `.svg`, `.vl.json`, `.vl`, `.scad`, `.vsdx`, `.vsdm`, `.pptx`, `.pdf`, `.mmd`, `.mermaid`, `.puml`,
`.plantuml`,
`.pu`, or `.mml` (in any letter case; a name followed by a `#` fragment or a `?` query does not count, as the filter
leaves such a picture alone). Code blocks of other languages (`bash`, `yaml`, `csharp`, `json`, `openscad` without
`draw`, and so on), raster pictures (PNG, JPEG, BMP, TIFF, ICO, AVIF, and so on), and remote pictures therefore never
need the tool, and a code-only document builds without it. A fix of the filter ships with the tool, but the shim lists
the classes and file name ends that its tool draws (`--write-shim` writes them from the tool's own tables), so write the
shim again after each update of the tool: an older shim keeps working, but it may start the tool for a document that
does not need it, or miss a format the newer tool draws. A shim written before the tool drew MathML, for example, never
starts the tool for a document whose only pictures are equations (code blocks of class `mathml` and `.mml` pictures), so
their MathML is left as it is, while the same equations are drawn in a document that also has a diagram, and a shim
written before the tool drew Vega-Lite and OpenSCAD code blocks leaves a document whose only pictures are such blocks as
code; run `dotnet canvasnet pandoc-filter --write-shim` again after updating the tool. The tool also says when the
protocol of the shim changes (see *Shim protocol* below).

**LaTeX math.** A document with math (`$...$` or `$$...$$`) starts the tool unless its metadata sets
`canvasnet-math: false`: the shim asks Pandoc (texmath) to write the MathML of each formula and the tool draws it as an
equation picture, sized to the text like a `mathml` block (inline math sits on the baseline of its line) and described
by its LaTeX. This is on by default, a change of behavior: an existing document that contains math is now drawn as
pictures where Pandoc used to write the math itself. To keep Pandoc's own math handling, set `canvasnet-math: false` in
the document's metadata. Constructs that texmath writes as elements outside
MathML Core, such as `\boxed`, are drawn without them and with a warning; see *Equations* in the guide *Embedding
Pictures in Markdown* for the formulas that work. The shim reads the flag itself, so write it again with `--write-shim`
after updating the tool to get this feature.

A picture whose file name ends in `.scad`, `.vl.json`, `.vl`, `.mmd`, `.mermaid`, `.puml`, `.plantuml`, `.pu`, `.mml`,
`.vsdx`, `.vsdm`, `.pptx`, or `.pdf` is then
drawn as a PNG, and the attributes written after it choose how. An SVG picture whose `<image>` elements link a local
file (one of those files, a photo, or another `.svg` file) is shown through a self-contained copy, see below. Any other
picture (a PNG, a JPEG, an SVG that links no local file, an address on the internet) is left alone.

```markdown
![Pump mount](pump-mount.scad){view=top define-hole_radius=4 width=60%}
![Sales by region](sales.vl.json){scale=2}
![Order flow](order-flow.mmd){theme=forest}
![The wiring](wiring.vsdx){page=2 dpi=150}
![The roots of a quadratic](quadratic.mml)
```

| Attribute | Applies to | Meaning |
| --- | --- | --- |
| `size` | all but `.svg` | The picture in pixels, `WIDTHxHEIGHT` (a model is 1600x1200 unless `scale` is given) |
| `scale` | all | Multiplies the natural size, 0.001 to 8192 (not with `size`; an equation is drawn at 2 unless given) |
| `background` | all but `.svg` | `#RRGGBB`, `#RRGGBBAA`, a color name, or `transparent` (a model is drawn over white) |
| `page` | `.vsdx`, `.pptx`, `.pdf` | The page or slide, counted from 1 (default 1) |
| `dpi` | `.vsdx`, `.pptx`, `.pdf` | The resolution in dots per inch, above 0 up to 2400 (whole number for `.vsdx`) |
| `view` | `.scad` | `iso`, `front`, `back`, `left`, `right`, `top`, or `bottom` (see the model options) |
| `azimuth`, `elevation` | `.scad` | The viewpoint in degrees (elevation from -90 to 90) |
| `projection` | `.scad` | `ortho` (default) or `perspective` |
| `define-NAME` | `.scad` | Sets the model variable `NAME`, for example `define-wall_height=44` |
| `param-NAME` | `.vl.json`, `.vl` | Sets the chart parameter `NAME` like `--param`, for example `param-cutoff=50` |
| `theme` | `.mmd`, `.mermaid` | `default`, `base`, `dark`, `forest`, or `neutral`, like `--theme` |

A Mermaid diagram can also be written in the document itself, as a fenced code block of class `mermaid`. The block
reads the attributes of a `.mmd` picture (`size`, `scale`, `background`, and `theme`), a `caption` attribute makes it a
figure with that caption, and every other attribute and any other class stay on the picture. The identifier stays on the
picture of a block without a caption; with a caption it goes on the figure, where Pandoc puts the identifier of a
captioned image, so a cross-reference to the figure works the same way:

````markdown
```{.mermaid caption="Order flow" theme=forest width=80%}
flowchart LR
    A[Order] --> B{Paid?} --> C[Ship]
```
````

The text of a block is written to the cache folder and drawn from there, so a diagram whose nodes show pictures must be
a `.mmd` file of its own, used as a picture. A block or a `.mmd` picture of a diagram type that the tool does not draw
(the tool reports `mermaid-diagram-unsupported` for `journey`, `timeline`, and so on) is left exactly as written, so
the document shows its code, with the tool's message as a Pandoc warning (`...; it is left as written and not drawn`).
Pandoc runs the filters in the order of its command line, and the filters of a defaults file take the place of its
`--defaults` option, so a filter given after `--defaults` runs after this one and sees only the blocks left as written.
The CanvasNet build fails when a generated document still holds such a block or picture.

A PlantUML diagram can be written in the document the same way, as a fenced code block of class `plantuml`
(`@startuml` and `@enduml` are optional). It reads the attributes of a `.puml` picture (`size`, `scale`, and
`background`; a PlantUML diagram has no `theme`), and `caption` and the other attributes work as for a `mermaid`
block. A `.puml`, `.plantuml`, or `.pu` picture is named in the cache by its text and by every file its `!include`,
`!include_once`, and `!include_many` directives read (not a URL or the standard library), so a changed include draws
it again; a block has no folder for its includes, so a diagram that includes files must be a file of its own. A block
or a picture of a PlantUML type the tool does not draw (`plantuml-diagram-unsupported`: a timing diagram, a mindmap,
and so on) is left as written, with a warning, exactly as a Mermaid one.

````markdown
```{.plantuml caption="Order flow" width=60%}
Alice -> Shop : order
Shop --> Alice : receipt
```
````

A MathML equation is written in the document the same way, as a fenced code block of class `mathml` holding one
`<math>` element, or as a `.mml` picture. It reads the attributes of a `.mml` picture (`size`, `scale`, and
`background`; an equation has no `theme`, so `theme` is an error), and `caption` and the other attributes work as for a
`mermaid` block. An equation is drawn at **scale 2** unless `size` or `scale` is given, so it stays sharp in print, and
it is shown at the **size of the text** around it, with no style to write:

- **Width in em.** When the picture has no `size`, `width`, or `height` (as an attribute or as a declaration of its
  `style`), the filter adds `width="Nem"`, where N is the width of the equation at its natural size (the 16 pixel font
  size of a browser, as `canvasnet info` reports it) divided by 16. Pandoc writes it as `style="width:Nem"` in HTML,
  which browsers and WeasyPrint both honor, and LaTeX and Word read it too, so the equation is as tall as the text in a
  browser, a 10 point PDF, a caption, or a heading. No height is added, so the picture keeps its shape in a narrow
  column.
- **On the baseline in a sentence.** An equation in running text (an image with other text or pictures in its line,
  such as `the area ![A equals pi r squared](area.mml) of a circle`) also gets
  `style="display:inline;margin:0;vertical-align:-Dem"`, where D is its depth below the baseline, so it sits on the
  line of text even when the style sheet makes pictures blocks. An equation alone in its paragraph (a figure) or a
  `mathml` block is shown on its own and gets the width only.
- **The author's choice wins.** An author's own `size`, `width`, `height`, or a `style` that sets `width` or `height` is
  kept as written and nothing is added; a `scale` alone still gets the natural size. The author's other `style`
  declarations follow the filter's, so they win (`style="vertical-align:middle"` moves an inline equation).
- **Not in the hash.** The width and the style are added on every run and are not part of the hash, so they never draw
  a picture again.

````markdown
```{.mathml caption="The quadratic formula"}
<math xmlns="http://www.w3.org/1998/Math/MathML" display="block">
  <mi>x</mi><mo>=</mo>
  <mfrac>
    <mrow><mo>&minus;</mo><mi>b</mi><mo>&PlusMinus;</mo>
      <msqrt>
        <msup><mi>b</mi><mn>2</mn></msup><mo>&minus;</mo>
        <mn>4</mn><mo>&InvisibleTimes;</mo><mi>a</mi><mo>&InvisibleTimes;</mo><mi>c</mi>
      </msqrt></mrow>
    <mrow><mn>2</mn><mo>&InvisibleTimes;</mo><mi>a</mi></mrow>
  </mfrac>
</math>
```
````

A Vega-Lite chart is written in the document the same way, as a fenced code block of class `vega-lite` (or its alias
`vegalite`) holding the JSON specification. It reads the attributes of a `.vl.json` picture (`size`, `scale`,
`background`, and `param-NAME`), and `caption` and the other attributes work as for a `mermaid` block. The data of a
chart block must be written in the specification (`data.values`): the text of a block is drawn from the cache folder,
which has no data files beside it, so a block whose `data.url` names a local file (or whose image marks name a local
picture) stops the build with a message that says to put the chart in a `.vl.json` file beside its data and link it as
a picture. A remote `data.url` is never read by the tool (it reports `vl-data-remote-url`, shown as a warning). To show
a specification as code instead, use the class `json`.

````markdown
```{.vega-lite caption="Visits per day" scale=2 width=50%}
{
  "data": {"values": [{"day": "Mon", "visits": 120}, {"day": "Tue", "visits": 180}]},
  "mark": "bar",
  "encoding": {
    "x": {"field": "day", "type": "nominal"},
    "y": {"field": "visits", "type": "quantitative"}
  }
}
```
````

An OpenSCAD model is drawn from a code block only when the block asks for it with the class `draw` as well as
`openscad`, because documentation often shows OpenSCAD source as highlighted code: a plain ```` ```openscad ```` block
stays code and never starts the tool. A block of classes `openscad` and `draw` reads the attributes of a `.scad` picture
(`view`, `azimuth`, `elevation`, `projection`, `define-NAME`, `size`, `scale`, and `background`, with the defaults of a
model: 1600x1200 over white), `caption` and the other attributes work as for a `mermaid` block, and both classes are
removed from the picture. A model block has no folder either, so an `include` or `use` in it stops the build with a
message that names the line and says to put the model in a `.scad` file and link it as a picture.

````markdown
```{.openscad .draw caption="A washer" view=iso size=800x600 width=40%}
difference() {
  cylinder(h = 3, r = 12, $fn = 64);
  translate([0, 0, -1]) cylinder(h = 5, r = 5, $fn = 48);
}
```
````

The chapter *Embedding Pictures in Markdown* shows every format the filter draws, each as the Markdown that is written
and the picture it gives, side by side.

**SVG drawings.** WeasyPrint, which turns the HTML into the PDF, draws nothing for an `<image href="flow.mmd">` (or a
model, a chart, or a page of a document) inside an SVG picture, and Pandoc embeds an SVG picture as a `data:` URI, in
which a relative link such as `<image href="photos/front.png">` finds nothing (WeasyPrint reports
`Not an absolute URI`). For an `.svg` picture the filter reads the drawing and the `.svg` files it links the way the
tool does (the `href` of each `image` element, or its `xlink:href` when it has no `href`, under any prefix bound to the
XLink namespace; comments, CDATA sections, processing instructions, and a DOCTYPE hold no links, and a `>` inside a
quoted attribute value does not end a tag); when the drawing links no local file (only `data:` URIs, same-document `#`
links, or network links) the picture is left alone, so a plain SVG stays a vector picture as written. A link to a file
that does not exist counts too: the tool reports it (`svg-image-unresolved`) as a warning instead of the link being left
silently broken. Otherwise the filter flattens the drawing as `canvasnet flatten --self-contained` does, and the picture
points at the copy in `docs/generated/canvasnet/`, in which each link to a diagram, a chart, or an equation is vector
graphics spliced in (its text stays text) and each link to any other file only the tool draws is a PNG picture of its
placement size (`scale=2` for sharper pictures in print; every other attribute stays on the picture), each photo the
drawing links is embedded as a `data:` URI and each `.svg` file it links is spliced in (see *flatten*), and the few
links that cannot be embedded are rewritten to find their files from there. The copy is cached like the PNG pictures, by
a hash of the drawing, of its folder (which the rewritten links lead to), of every file it links, photos and nested
drawings included, and of each linked file that is missing (so changing a photo, or creating a missing one, flattens the
drawing again). The tool's warnings about a copy (a missing photo, for example) are kept in the cache beside it, so
every later build that uses the copy shows them again. A linked photo that is found but broken, or whose bytes are not
of the format its name says (a PNG file named `.jpg`, say), stops the build with `corrupt-input`, as `canvasnet render`
of the drawing does. A WebP photo is embedded as it is (`image/webp`) after a check of its signature only: CanvasNet
cannot draw it, but browsers and WeasyPrint can. A drawing that the tool finds nothing to flatten in is left alone, with
a marker in the cache so that it is not flattened again; the marker keeps the warnings, which every later build shows
again.

Every value is checked: an attribute that belongs to another input type, a malformed number, or a source that cannot be
found stops the build with a message that names the picture. All other attributes
(`width`, `height`, an identifier, a class) stay on the picture. The source is found the way Pandoc finds any picture:
an absolute name is used if the file opens, and a relative name is tried in each folder of the document's resource
path, taking the first file that opens. The filter is not a security boundary: it runs your own documents with your own
permissions, and Pandoc itself embeds pictures from any path, so it applies no containment rule. What a model, a chart,
or a drawing may read is decided by the tool's file-access mode when the picture is drawn: by default every regular
local file, as Pandoc reads images. A dependency the tool cannot read (a missing include, for example) stops the build
with the tool's message.

**File access.** Two environment variables opt in to a restrictive mode for a build of documents you do not fully
trust. `CANVASNET_FILE_ACCESS` (`roots`, `no-symlinks`, or `roots,no-symlinks`; `any` is the default) is passed as
`--file-access` to every `render` and `flatten` of the filter, and `CANVASNET_ROOTS` holds folders separated like
`PATH` (`;` on Windows, `:` elsewhere), each passed as `--allow-root` as an absolute path (a relative folder is taken
from the working directory); it implies `roots`. With `roots` and no `CANVASNET_ROOTS`, the filter passes the folders
the tool would take by default as `--allow-root`: the working directory, and the picture's folder when it is outside
it. Without `--allow-root`, `roots` allows everything under the working directory, so for documents you do not trust,
set `CANVASNET_ROOTS` to their folders. An unknown mode, or
`CANVASNET_ROOTS` with `CANVASNET_FILE_ACCESS` set to `any` or `no-symlinks`, stops the build at the first picture. In a
restrictive mode a picture the mode denies stops the build too (it is a warning of the tool, but a document should not
be published with a picture silently missing), and so does a denied include or data file. The filter reads the files a
picture references to name it in the cache, and in a restrictive mode it reads them under the same policy as the tool,
judged by the real path of the opened file: a file outside the folders, a link inside them that leads outside, and
under `no-symlinks` any link are never read, not even to be hashed. An SVG drawing that links such a file (a nested
drawing or a photo, say) is sent through `flatten` like every drawing that links a local file, so the denial stops the
build. The file-access
arguments are part of the hash of every picture, so a picture drawn without them, or from another working directory, is
not reused with them. A CI build can confine every picture to the documentation folders:

```bash
CANVASNET_FILE_ACCESS=roots CANVASNET_ROOTS="$PWD/docs:$PWD/assets" \
  dotnet pandoc --defaults docs/user_guide/definition.yaml --output docs/user_guide/generated/user_guide.html
```

In PowerShell, set `$env:CANVASNET_FILE_ACCESS = 'roots'` and `$env:CANVASNET_ROOTS = "$PWD\docs;$PWD\assets"` first.

The filter writes each PNG to `docs/generated/canvasnet/`, a build-output folder that is ignored by Git: draw the
pictures when you build, and never commit them. The file name is made from a hash of everything that decides the
picture, so an unchanged source is not drawn again and a changed one always is. The hash covers the source file,
the files a model pulls in with `include` and `use`, the local data files a chart names with `data.url` (each one
that exists, wherever it lies, an absolute path and a `file:` URI included; a remote URL is skipped, since the tool
never reads it) and the pictures its image marks
name (a
fragment such as `#def.width=20` of such a link is part of the specification, so changing it draws the chart again), the
pictures the nodes of a diagram name (`img:` and `<img src>`), the
attributes, the tool's version, the file-access arguments (with the folders the filter passes for `roots`), and the
version of the cache key. A picture used more than once in a document is drawn once. A picture is written under a
temporary name and then renamed, so builds that run at the same time are safe. The `src` of the picture is written
relative to the output HTML file, so a PDF made from that HTML by WeasyPrint finds it. The tool's failures stop the
build with the tool's own message, and what the tool leaves out of a picture, and a model's `echo()` lines, are shown
as Pandoc warnings.
A Markdown viewer that does not run Pandoc, such as GitHub, shows these pictures as broken images, so keep the images
of a README as committed PNG files (see `docs/images/render-images.ps1` in this repository).

**Pictures drawn at once.** The pictures that are not in the cache are drawn up to four at once (the number of
processors, if smaller). `CANVASNET_JOBS` sets the number, from 1 to 64, and `CANVASNET_JOBS=1` draws one picture at a
time. The document, the warnings, and the cache are the same whatever the number; when several pictures fail, the
build reports the first.

The shim runs `dotnet canvasnet`, the tool a repository pins in its `.config/dotnet-tools.json`. The environment
variable `CANVASNET_TOOL` replaces that command, for local development only, for example to try a build of the tool
that is not installed: its value is a program and optional leading arguments, separated by spaces, with double
quotes around a part that contains spaces and no backslash escapes.

```bash
CANVASNET_TOOL="dotnet src/DemaConsulting.CanvasNet.Tool/bin/Release/net10.0/DemaConsulting.CanvasNet.Tool.dll" \
  dotnet pandoc --defaults docs/user_guide/definition.yaml --output docs/user_guide/generated/user_guide.html
```

**Shim protocol.** The shim passes `--protocol 1` with every run, with what only Pandoc knows: the path of the shim (the
cache folder `generated/canvasnet` is beside its folder), the output format and file, the resource path, and whether the
pictures are embedded. The tool writes the document back with its warnings in the metadata key `canvasnet-warnings`
(the notes the tool reports for each picture; a note for information only, such as `vega-lite-info`, is left out),
which the shim removes and shows as Pandoc warnings, and a caption of a code block as a span of class
`canvasnet-markdown`, which the shim reads as Markdown; a document must not use these two names. A shim that speaks a
protocol the tool does not stops the build with a message such as
`docs/filters/canvasnet.lua speaks protocol 0; this tool needs protocol 1` and the command that fixes it,
`dotnet canvasnet pandoc-filter --write-shim docs/filters/canvasnet.lua`; a shim newer than the tool asks to update the
tool. A failure stops the build with the tool's message (the code `pandoc-filter-error` for a mistake in a picture),
after the warnings of the pictures before it. A picture larger than 8192 pixels on a side, such as a wide Mermaid
flowchart, stops the build with its laid-out size, the limit, and the `scale` attribute that fits, for example
`drawing 'mermaid block (flowchart TD)' failed: '...' is 14374x1797 pixels, which is larger than the maximum of 8192
pixels per side; a scale of 0.56 or less fits. (Set the block's scale attribute to 0.56 or less, for example
{.mermaid scale=0.56}.)`

The CanvasNet repository does not pin the tool in its manifest. Its build installs the package it has just built as a
local tool before the documents are built, and uses `CANVASNET_TOOL` only on a developer's machine.
`canvasnet help pandoc` is the full reference, and the examples in the chapters on the Scad, Vega-Lite, Mermaid,
PlantUML, MathML, VSDX, PPTX, and PDF packages are drawn this way.

### Migrating from the Full Lua Filter (Filter Version 16 and Earlier)

Before the `pandoc-filter` command, `docs/filters/canvasnet.lua` was the whole filter (about 1,840 lines, with a
`FILTER_VERSION` of 16 or earlier) and started the tool once per picture. That filter is deprecated: it still works
with a newer tool, because `render` and `flatten` are unchanged, but it gets no more fixes. To move a documentation
repository to the shim:

1. Update `demaconsulting.canvasnet.tool` in `.config/dotnet-tools.json` to the latest release; the shim reports
   an error if the tool is too old.
2. Run `dotnet tool restore`, then `dotnet canvasnet pandoc-filter --write-shim docs/filters/canvasnet.lua`, which
   replaces the old filter with the shim.
3. Optionally delete `docs/generated/canvasnet/`: the pictures are named by a new key version, so the old files are
   never reused (they are build output that Git ignores).

Nothing else changes: the `filters:` entry of the defaults files, the attributes, the `CANVASNET_*` variables, and the
cache folder stay the same.

## Using the Tool from an AI Agent

The tool is meant to be used by an agent that can look at images: it turns anything the agent cannot see directly (a PDF
page, a PowerPoint slide, a Visio drawing, an OpenSCAD model, a Vega-Lite chart, a Mermaid or PlantUML diagram, a MathML
equation) into a PNG the agent can inspect, and writes the agent's own drawings (an SVG, a SCAD model, a Mermaid or
PlantUML diagram, or a MathML equation)
as pictures it can compare with a reference. A few conventions make this reliable:

- Start with `canvasnet help topics`, then `canvasnet help <format>` for the index of a format (`scad`, `vega-lite`,
  `mermaid`, `plantuml`, `mathml`, `svg`, `pdf`, `pptx`, `vsdx`, `raster`), the card below it that answers the question
  (`canvasnet help mermaid gantt`), and `canvasnet help <format> --example <name>` for a tiny example that is known
  to render. Follow the *See also* commands at the end of a card; `canvasnet help style` and
  `canvasnet help composition` explain how to make a picture look good and how to combine pictures. Add `--json` to
  parse any of them. To put a model, a chart, or a picture inside a diagram, link it from an SVG with
  `<image href="part.scad" .../>`; `canvasnet help svg` lists the file types, the link rule, and the
  `svg-image-unresolved` warning, and `canvasnet help svg --example embed` prints a diagram. `canvasnet help --search`
  `<word> --json` finds the cards about a subject when the agent does not know where it is.
- For a document you did not write, add `--file-access roots,no-symlinks --allow-root <the document's folder>` (and
  one more `--allow-root` for each other folder its files may come from), so that it cannot make the tool read a file
  elsewhere on the machine. Without `--allow-root`, `roots` also allows everything under the current folder; see
  `canvasnet help files`.
- Always pass `--json` and parse the one line on standard output. Check `ok`, and on a failure branch on
  `error.code`. Read `diagnostics` even on success: they list what was left out of the picture.
- Ask before you render: `canvasnet info <file> --json` gives the size, the page count, or the modules of a model
  cheaply, so the agent can plan the sizes and the pages.
- Keep intermediate pictures at moderate sizes (an image the agent looks at rarely needs more than 1600 pixels on a
  side), and use `--crop` with `--resize` to zoom into a detail.
- Treat exit code 1 and a failure document as expected feedback to act on. An `Unexpected error` is a defect to report.
- Use `compare` to measure a redraw against its reference instead of judging by eye alone: `--threshold` turns it
  into a gate (`ok`, `error.code` `threshold-failed`), and the metrics are in the document whether it passed or not.
- The tool replaces an existing output file by default; use new names (or `--no-clobber`) to keep earlier attempts.

### Reading the JSON Output

This is the short guide to the one-line documents of `--json`, for a program or an agent that reads them. *JSON Output*
above has every field; this section is what to rely on. Every document is one line of ASCII JSON on standard output,
starting with the envelope, and then the properties of the command:

| Property | Kind | Meaning |
| --- | --- | --- |
| `schemaVersion` | integer | The version of the layout (2 in this release) |
| `ok` | boolean | `true` for a result, `false` for a failure |
| `command` | string or null | The canonical command; as typed if unknown; `null`: bad global option |

The properties after the envelope, by command (`[]` is an array, `{}` an object, `?` an optional property that is
present when it applies):

- **`formats`**: `tool{name,version}`, `library{name,version}`, `inputs[]`, `outputs[]`, `quality{min,max,default}`,
  `maxDimension`.
- **`info`**: `input{path,format,bytes}` and one of `image{width,height,channels,hasAlpha,canDecode,frameCount}`
  (raster and SVG), `document{pageCount,pages[]}` (PDF, PPTX, VSDX), or `model{modules[],functions[],directives[]}`
  (SCAD). A chart, a diagram, and an equation have the `image` and, after it, `chart{}`,
  `diagram{type,supported,nodes,edges,subgraphs}`, or `equation{display,elements,baseline,annotations[]}`.
- **`render`, `crop`, `resize`, `rotate`, `flip`, `pad`**: `tool{name,version}`,
  `input{path,format,natural{width,height}}` (and `pageCount?`, `page?`, `fragment?`), `operations[{op}]`,
  `outputs[{path,format,width,height,bytes}]`, `diagnostics[]`, `echo[]`, and `anchors[]?` (a SCAD model),
  `positions[]?` and `positionsTruncated?` (with `--positions`).
- **`compare`**: `tool`, `a{}`, `b{}`, `size{width,height}`, `options{}`, `metrics{identical,mae,rmse,ssim,...}`,
  `grid{columns,rows,cells[]}`, `worstCells[]`, `thresholds{passed,checks[]}`, `outputs[]`, `diagnostics[]`, `echo[]`.
- **`montage`**: `tool`, `sheet{width,height,columns,rows,...}`, `cells[]`, `outputs[]`, `diagnostics[]`, `echo[]`.
- **`inspect`**: `subcommand` (`colors` or `pixel`), `tool`, `input{}`, `operations[]`, `image{width,height,pixels}`,
  `diagnostics[]`, `echo[]`, then for `colors` `background`, `colors[{hex,r,g,b,pixels,fraction}]`, and `luma{}`, and
  for `pixel` `point{x,y}` and `pixel{r,g,b,a,hex,luma}`.
- **`flatten`**: `tool`, `input{}`, `scale`, `flattened`, `replaced[]`, `rebased[]`, `inlined[]?` (with
  `--self-contained`), `outputs[{path,format,bytes}]`, `diagnostics[]`, `echo[]`.
- **`pandoc-filter`** (with `--write-shim`): `tool`, `protocol`, `outputs[{path,format,bytes}]`.
- **`version`** (`--version --json`): `tool{name,version}`, the version that `--version` prints.
- **`help`**: `kind`, one of `index`, `command`, `topics`, `card`, `examples`, `example`, `search`, or `cards`, and the
  properties of that kind. `canvasnet --json` with no command writes the `index` document, with exit code 0.

Each entry of `diagnostics` is `{source, severity, code, message}` with `detail?`, `location?`, `origin?`, and `page?`;
`severity` is `unsupported`, `warning`, or `info`. A failure has `ok` false and no result fields, only
`error{code, message, hint?}`: `code` is a stable code (see *Error Codes*), `hint` is omitted when there is none, and
there is no exit code in the document, because the exit code of every failure is 1. A failed `compare` gate
(`threshold-failed`) also carries the fields of the comparison. A failed `help` has no `kind`.

**Stability.** The shape of every document is pinned by tests that fail on a missing or wrongly typed property. A
release may add properties to any object and may add values to an open list (`op`, `code`, `kind`); it does not remove
or rename a property, change its kind, or change its meaning without a breaking-change note in the release notes and a
new `schemaVersion`. So a program should:

- check `ok` first, then `schemaVersion`, and branch on `error.code` and `diagnostics[].code`, never on a `message`;
- read the properties it needs by name, and ignore the ones it does not know, in objects and in lists of `op`s;
- treat a property marked `?` as absent unless it is there, and `null` only where the table says so (`command` in a
  failure of a bad global option, `psnrDb` of identical pictures, the `value` of a threshold check that is not finite,
  `pixel` and `box` of a position that a pixel step lost).

### Quick Start for AI Agents

Give an agent eyes on documents and models by turning them into pictures it can inspect, and let it compare its own
drawings with a reference:

```bash
# 0. Learn formats, supported features, style, and tiny examples from the tool itself
canvasnet help topics
canvasnet help style
canvasnet help composition

# 1. Learn what the file is (pages and sizes) - parse the one JSON line on standard output
canvasnet info report.pdf --all-pages --json

# 2. Render a page to look at, then write an SVG redraw and render it at the same size to compare
canvasnet render report.pdf --page 2 --dpi 150 -o ref.png --json
canvasnet render redraw.svg --size 1250x1750 -o redraw.png --json

# 3. Zoom into the same detail of both pictures
canvasnet render ref.png --crop 200x120+100+80 --resize 1000x600 -o ref-detail.png

# 3b. Compare the redraw with the reference (the SVG is drawn at the reference size) and see where they differ
canvasnet compare ref.png redraw.svg --resize-to a --grid 4x4 --side-by-side cmp.png --threshold ssim=0.9 --json

# 3c. Review every slide of a deck in one picture
canvasnet montage deck.pptx --all-pages --labels -o overview.png --json

# 4. A napkin photo: clean it up (shrink, stretch contrast, level, crop to the drawing; the JSON result reports the angle)
canvasnet render napkin.jpg --fit 2048x2048 --auto-levels --deskew --trim -o sketch.png --json

# 4b. Read coordinates off the picture with a grid, probe a pixel, and see the dominant colors
canvasnet render sketch.png --grid 100 -o sketch-grid.png
canvasnet inspect pixel sketch.png 412,230 --radius 2 --json
canvasnet inspect colors sketch.png --count 5 --json

# 4c. Draw named views of the OpenSCAD model written from the sketch
canvasnet render bracket.scad --view front -o front.png --json
canvasnet render bracket.scad --view top -D width=55 -o top.png --json

# 4d. Draw a Vega-Lite chart; anything the library cannot draw yet is listed in the diagnostics
canvasnet info sales.vl.json --json
canvasnet render sales.vl.json --scale 2 -o sales.png --json

# 4e. Draw a Mermaid diagram (flowchart, sequence, gantt, mindmap, packet, git graph, ...) in the dark theme
canvasnet info flow.mmd --json
canvasnet render flow.mmd --theme dark --scale 2 -o flow.png --json

# 4f. Draw a PlantUML sequence, activity, class, object, state, use case, component, or deployment diagram
#     (local !include files only, never the network)
canvasnet info seq.puml --json
canvasnet render seq.puml --scale 2 -o seq.png --json

# 4g. Draw a MathML equation sharply for print (canvasnet help mathml pitfalls lists the markup that looks wrong)
canvasnet info quadratic.mml --json
canvasnet render quadratic.mml --scale 3 --strict -o quadratic.png --json
```

Check `ok` in each JSON document and branch on `error.code` on a failure (`usage-error`, `input-not-found`,
`corrupt-input`, `unsupported-feature`, `page-out-of-range`, `scad-error`, `vega-lite-error`, `mermaid-error`,
`plantuml-error`, `mathml-error`, `size-mismatch`, `threshold-failed`, and so on); read `diagnostics` even on
success, because they list what the renderer left out (see *Error Codes* and *JSON Output*).

### Recipe: Redraw a PDF Page as an SVG

1. Learn the pages and their sizes:

   ```bash
   canvasnet info report.pdf --all-pages --json
   ```

2. Render the page that is to be redrawn at a resolution good enough to read, and look at the PNG:

   ```bash
   canvasnet render report.pdf --page 2 --dpi 150 -o ref-page2.png --json
   ```

3. Write `redraw.svg` with the same aspect ratio as the page (a page of `widthPt` by `heightPt` points can be drawn
   with `viewBox="0 0 widthPt heightPt"`, so that SVG coordinates are points).
4. Render the SVG at the same pixel size as the reference and look at it. The `natural` size of the reference result
   tells the target size:

   ```bash
   canvasnet render redraw.svg --size 1250x1750 -o redraw-page2.png --json
   ```

5. Compare the two pictures, and let the tool say where they differ. `--resize-to a` draws the SVG directly at the size
   of the reference (sharp, not enlarged afterwards), `--side-by-side` writes the reference, the redraw, and the
   differences in one picture to look at, and `worstCells` in the JSON names the grid cells (0-based `column` and
   `row`) with the largest error:

   ```bash
   canvasnet compare ref-page2.png redraw.svg --resize-to a --grid 4x4 --side-by-side cmp.png --json
   ```

   To look closely at a detail, cut the same region out of both, enlarged by the same factor:

   ```bash
   canvasnet render ref-page2.png --crop 200x120+100+80 --resize 1000x600 -o ref-detail.png
   canvasnet render redraw.svg --size 1250x1750 --crop 200x120+100+80 --resize 1000x600 -o redraw-detail.png
   ```

6. Fix what differs in the SVG and repeat from step 4 (or use the loop of *Recipe: Iterate a Redraw Until It
   Matches*). A text-heavy SVG depends on the fonts of the machine, so compare layout rather than exact glyph shapes.

### Recipe: From a Napkin Sketch to an OpenSCAD Model

A photograph of a hand-drawn sketch is tilted, dim, and surrounded by a table. These steps clean it up, measure it, and
turn it into a model that can be checked against it. Every command accepts `--json`; the numbers it reports (the tilt
that
was found, the points of the auto-levels, the crop box) tell an agent what the tool did.

1. Inspect the photo; a phone JPEG is turned upright automatically by its EXIF orientation:

   ```bash
   canvasnet info napkin.jpg --json
   ```

2. Look at the lighting: the dominant colors and the luma statistics say how dark the ink is, how light the paper is,
   and what `--threshold auto` would pick:

   ```bash
   canvasnet inspect colors napkin.jpg --count 5 --json
   ```

3. Clean it up in one command (one decode, one encode). `--fit` goes first, so the following steps are fast and the
   rotation stays within the size limit; `--auto-levels` lifts the paper to white and the ink to black; `--deskew`
   levels the lines (the JSON `deskew` operation reports `skewDegrees`, `confidence`, and `applied`: if `applied` is
   false
   the picture had no clear lines, so level it by hand with `rotate <angle>`); `--trim` crops the picture to the drawing
   (the corners that the rotation exposed are white, like the paper):

   ```bash
   canvasnet render napkin.jpg --fit 2048x2048 --auto-levels --deskew --trim -o sketch.png --json
   ```

4. Make a high-contrast copy to read the ink strokes (and the level that was chosen, in the `threshold` operation of
   the result). Use `--threshold 140` instead of `auto` to set the level yourself, taken from `inspect colors`:

   ```bash
   canvasnet render sketch.png --grayscale --threshold auto -o sketch-bw.png --json
   ```

5. Put a grid over the picture, so that dimensions can be read off it in pixels. The grid is always the last operation,
   because its numbers are the coordinates of the picture at that point:

   ```bash
   canvasnet render sketch.png --grid 100 -o sketch-grid.png
   ```

6. Probe the end of a stroke or of a dimension arrow by its coordinates, with a few pixels around it to see the ink
   color; `inspect pixel` on `sketch.png` uses the same coordinates as the grid of step 5:

   ```bash
   canvasnet inspect pixel sketch.png 412,230 --radius 2 --json
   ```

7. Write `bracket.scad`, with the dimensions read from the sketch as variables (`width = 40;`, ...). A length in the
   model
   is the length in pixels times the scale (a known real dimension divided by its length in pixels).
8. Render named views of the model, and compare a view with the sketch (`--resize-to a` draws the model at the size of
   the sketch; the side-by-side picture shows both and where they differ):

   ```bash
   canvasnet render bracket.scad --view front -o bracket-front.png --json
   canvasnet render bracket.scad --view top -o bracket-top.png
   canvasnet render bracket.scad --view right -o bracket-right.png
   canvasnet render bracket.scad --view iso -o bracket-iso.png
   canvasnet compare sketch.png bracket-front.png --resize-to a --grid 4x4 --side-by-side cmp.png --json
   ```

9. Adjust the model, or try a dimension without editing it by overriding a variable:

   ```bash
   canvasnet render bracket.scad --view top -D width=55 -D hole=6 -o bracket-top-wide.png
   ```

10. Before finishing, render once with `--strict --json`: it fails if the model uses something the renderer cannot
    draw (so that the picture would be missing it), and `diagnostics` shows what.

Things to try when a step does not give the expected picture: a photo with a strong shadow across it needs
`--contrast` or `--levels` before `--threshold auto` (Otsu's method uses one level for the whole picture); a thin pen
line may cover less than 1% of the pixels, so check `applied` of `auto-levels` and lower `--auto-levels-clip` if it is
false; a sketch of
light lines on a dark ground needs `--invert` before `--deskew`; a `--trim` that removes nothing means the border is not
uniform (raise `--trim-tolerance`, or crop by hand with `--crop`).

### Recipe: Check an OpenSCAD Model Against a Sketch

`compare` accepts a model directly, so a view of the model can be measured against the sketch without a separate
render step. A sketch drawn from the front is compared with the front view; `--resize-to a` draws the model at the size
of the (prepared) sketch, and `--overlay` blends the two so that the agent can see where the outline drifts:

```bash
canvasnet render napkin.jpg --fit 1600x1600 --auto-levels --deskew --trim -o napkin-view.png
canvasnet compare napkin-view.png bracket.scad --b-view front --resize-to a --background white \
  --overlay overlay-front.png --side-by-side cmp-front.png --threshold ssim=0.6 --json
```

A sketch and a model rarely agree pixel for pixel, so use a loose threshold as a trend line (it should rise as the
model improves) and look at `overlay-front.png` for the real judgment. Try a dimension without editing the model by
adding `--b-define width=55`, and compare another view of the same model by changing `--b-view`. If `ok` is false and
`error.code` is `threshold-failed`, the numbers and the pictures were still written: read `worstCells` and the
overlay, adjust the model, and run the same command again.

### Recipe: Iterate a Redraw Until It Matches

An agent redrawing an image as an SVG can use `compare` as its loop condition. Each round is one command whose JSON
says whether to stop and where to work next:

```bash
canvasnet compare ref.png redraw.svg --resize-to a --grid 6x4 --threshold ssim=0.92 --threshold rmse=20 \
  --diff diff.png --side-by-side cmp.png --json
```

1. Parse the one line on standard output. If `ok` is true, every threshold is met: stop.
2. If `ok` is false and `error.code` is `threshold-failed`, the document still has `metrics`, `grid`, and `worstCells`
   (and the pictures were written). Look at `cmp.png`, concentrate on the cells in `worstCells` (the cell at column
   `c` and row `r` covers the pixels `x`, `y`, `width`, `height` given in `grid.cells`; zoom into it with
   `render ref.png --crop x,y,w,h`), edit the SVG, and run the command again. A falling `rmse` and a rising `ssim` mean
   the redraw is converging.
3. If `error.code` is `size-mismatch` you forgot `--resize-to`; for any other code (`corrupt-input` for an SVG that does
   not parse, `usage-error`) fix the command or the file, as the `message` and `hint` say.
4. Give the loop a limit (for example ten rounds), and keep the best attempt by writing each round's pictures to new
   names, because the pictures of a round replace the earlier ones of the same name.

### Recipe: Review Every Page at a Glance

To look at a whole document in one picture, compose a labeled contact sheet of its pages, then zoom into the page that
needs attention:

```bash
canvasnet info deck.pptx --json
canvasnet montage deck.pptx --all-pages --columns 4 --cell 320x180 --labels -o overview.png --json
canvasnet render deck.pptx --page 7 --dpi 150 -o slide7.png
```

The `cells` of the JSON result map each cell to its `input`, `page`, and position (`x`, `y`), and `diagnostics` lists
what was left out of a page (with its `page`). Several files can share one sheet (`montage a.pdf b.pdf --all-pages`):
the labels name each file and page. To review what changed between two versions of a document, compare the pages one
by one (`compare old.pdf new.pdf --a-page 3 --b-page 3 --diff changes-p3.png`) and use `montage` to lay the difference
pictures side by side.

## Limitations and Determinism

- **Determinism.** For the same input, command line, tool version, and machine, the output file is identical byte for
  byte, as is a JSON document. Different machines can differ where text is drawn from the host's fonts (text in SVG,
  PDF, PowerPoint, and Visio files that does not embed its font), so compare such pictures by eye rather than by
  checksum. Pictures made of shapes, rasters, and OpenSCAD models do not depend on fonts, and Vega-Lite charts and
  Mermaid and PlantUML diagrams and MathML equations use only the fonts of DemaConsulting.Fonts (and charts UTC dates),
  so they are the same on every machine. SVG text is always drawn: a family that is installed is used, the generic
  families (`sans-serif`, `serif`, `monospace`, ...) and any family that is not installed are drawn with the Liberation
  Sans, Serif, and Mono fonts.
- **Determinism of `compare` and `montage`.** The measures of `compare` are computed from exact integer sums with a
  single division, square root, or logarithm at the end, so two runs on the same pixels give the same numbers, and its
  pictures and the contact sheets of `montage` are the same bytes on the same machine. The labels of `montage` use the
  Liberation Sans font of DemaConsulting.Fonts, so they do not depend on installed fonts. What can differ between
  machines is the input pixels themselves where they come from resampling or from decoding (a JPEG, a raster fitted with
  `--fit`), so do not compare metrics of such inputs across machines with exact thresholds.
- **Memory.** `compare` holds both images and one picture at a time (an 8192 by 8192 image is about 256 MB per copy),
  and `montage` holds the sheet and one input at a time.
- **Quality of drawing.** The rendering libraries draw a defined subset of each format. Anything outside it is reported
  where the library can report it (PPTX, VSDX, SCAD, Vega-Lite, Mermaid, PlantUML, and MathML: `diagnostics`; SVG: the
  `image` references it could not draw). PDF has no such report, and a construct it (or the SVG library, inside an SVG
  file) cannot draw is simply absent from the picture.
- **SVG embedding.** Local references are followed relative to the folder of the SVG file, under the file-access mode
  (never the network), at most 64 files per render and 4 levels of SVG files; an embedded model is drawn with its
  default view; the `feImage` filter primitive reads only a `data:` URI.
- **SVG flatten.** `flatten` reads UTF-8 drawings only (a drawing that declares another encoding must be plain ASCII),
  replaces only `image` links (an external `use`, a CSS `url()`, or an `feImage` is neither replaced nor rewritten for
  another folder), and leaves a link the drawing never shows as it is; the copy is at most 64 MiB. A self-contained copy
  embeds a JPEG or GIF as it is (a reader may show its EXIF orientation or its animation, which `render` does not),
  embeds a WebP file as it is although CanvasNet cannot draw it (checking its signature only), drops the fragment and
  query of an embedded link, and embeds SVG files as `data:image/svg+xml`, which CanvasNet's own SVG library does not
  draw.
- **One frame.** A GIF is read as its first frame.
- **JPEG.** Gray, YCbCr, RGB, and CMYK or YCCK files can be decoded (CMYK is converted to RGB); 12-bit and
  arithmetic-coded JPEGs are refused. Output JPEG has no alpha: transparency is flattened.
- **Charts.** A static picture of one chart: no interaction (selections and bindings are reported as unsupported
  features), no network (a remote `url` is never fetched), data only inline, generated, or in local files read
  relative to the specification under the file-access mode (no option to name another data folder, to supply named
  datasets, or to change data from the command line),
  and only the part of the Vega-Lite language that the library implements, which grows over releases (what is missing is
  reported). Vega (as opposed to Vega-Lite) specifications are not read.
- **Diagrams.** A static picture of one Mermaid flowchart, sequence, class, state, or entity relationship diagram, pie
  chart, gantt chart, mindmap, packet diagram, or git graph: no interaction (`click`, tooltips, and menu links are
  ignored), no network, pictures read relative to the folder of the diagram under the file-access mode, no clock (a
  gantt chart has no today line, and its
  dates are in UTC), and the other diagram types (journey, timeline, and so on) are recognized but drawn as an empty
  picture with the diagnostic `mermaid-diagram-unsupported`. A PlantUML sequence, activity, class, object, state, use
  case, component, or deployment diagram is drawn with the default look only (no themes), a class, object, state, use
  case, component, or deployment diagram is laid out with the dagre layered layout instead of Graphviz, its includes
  are local files only, and the other PlantUML types are drawn as an empty picture with the diagnostic
  `plantuml-diagram-unsupported`.
- **Equations.** A static picture of one MathML Core equation: no line breaking (write a long equation as the rows of
  an `mtable`), no Content MathML, no LaTeX input, no links or actions, and the elements, attributes, and styles
  outside MathML Core (`mfenced`, `menclose`, ...) are reported and drawn as a row of their children.
- **Models.** Only one view per command, and no animation. A model that needs `surface`, `import`, or other unsupported
  constructs is drawn without them.
- **Rotation.** Any angle, clockwise, with nearest or bilinear sampling (the other `--filter` values mean bilinear
  here). Rotating, then rotating back, does not restore the original pixels. The canvas grows to hold the image, and a
  result larger than 8192 pixels on a side is refused (shrink first with `--fit`).
- **Photo tools.** `--deskew` assumes dark marks on a lighter ground and near-horizontal structure within 15 degrees;
  it leaves an image without a clear structure unchanged (`applied` is false). `--threshold auto` is a global method
  (Otsu), so uneven lighting needs a tone step first. `--auto-levels` works on the luma and does not remove a color
  cast. `inspect colors` merges shades within about 32 levels. These operations use whole-number arithmetic wherever a
  number decides a pixel (only the sampling of a rotation uses floating point), and the same input and command line
  give the same file on the same machine and tool version.
- **Size.** 8192 pixels on a side at most; an image that large uses about 256 MB of memory per copy, so large pipelines
  need memory.
- **Security.** The default file-access mode reads any regular local file the user running the tool can read, as
  Pandoc does: a document can name `/etc/passwd` or `..\..\secrets.txt`, and a picture of that file (or the error a
  model or chart reports about it) can show its content. For a document you do not trust, use
  `--file-access roots,no-symlinks --allow-root <the document's folder>`: without `--allow-root`, `roots` also allows
  everything under the current folder. In every mode the tool never reads
  the network, a UNC path, a `file:` URI with a host, or a device path, and every size and count limit holds; the inputs
  named on the command line are never judged, and `info` always measures under `any`. The `detail` of an
  `image-access-denied` note holds host paths: remove it before showing notes to an untrusted author.
- **Concurrency.** Each command is independent, so several may run in parallel as long as they write different files.

## Self-Validation

`canvasnet --validate` runs a set of built-in tests that exercise the installed tool: each test generates its own
input in a temporary folder, runs a command, and checks the output. It proves that the tool and the libraries it
bundles work on this machine and runtime, and it needs no files.

```text
$ canvasnet --validate
CanvasNet Tool version <version>
Copyright (c) DEMA Consulting

# DEMA Consulting CanvasNet Tool

| Information         | Value                                              |
| :------------------ | :------------------------------------------------- |
| Tool Version        | <version>                                          |
...
✓ CanvasNetTool_VersionDisplay - Passed
✓ CanvasNetTool_HelpDisplay - Passed
✓ CanvasNetTool_Formats - Passed
✓ CanvasNetTool_RenderPng - Passed
✓ CanvasNetTool_ConvertFormats - Passed
✓ CanvasNetTool_Info - Passed
✓ CanvasNetTool_RenderSvg - Passed
✓ CanvasNetTool_PdfMinimal - Passed
✓ CanvasNetTool_RenderScad - Passed
✓ CanvasNetTool_RenderVegaLite - Passed
✓ CanvasNetTool_RenderMermaid - Passed
✓ CanvasNetTool_RenderPlantUml - Passed
✓ CanvasNetTool_RenderMathMl - Passed
✓ CanvasNetTool_PandocFilter - Passed
✓ CanvasNetTool_CropResize - Passed
✓ CanvasNetTool_RotateFlipPad - Passed
✓ CanvasNetTool_Compare - Passed
✓ CanvasNetTool_Montage - Passed
✓ CanvasNetTool_Adjustments - Passed
✓ CanvasNetTool_HelpExamples - Passed

Total Tests: 20
Passed: 20
Failed: 0
```

| Self-test | What it proves |
| --- | --- |
| `CanvasNetTool_VersionDisplay` | `--version` prints the version |
| `CanvasNetTool_HelpDisplay` | `--help` prints the usage |
| `CanvasNetTool_Formats` | `formats` lists the formats, as text and as JSON |
| `CanvasNetTool_RenderPng` | An image is rendered to PNG with the right size and pixels |
| `CanvasNetTool_ConvertFormats` | An image converts between PNG, JPEG, BMP, and TIFF |
| `CanvasNetTool_Info` | `info` reports the size and format of an image |
| `CanvasNetTool_RenderSvg` | An SVG drawing is rasterized |
| `CanvasNetTool_PdfMinimal` | A one-page PDF is read and a page is rendered |
| `CanvasNetTool_RenderScad` | An OpenSCAD model is drawn, and `-D` changes the picture |
| `CanvasNetTool_RenderVegaLite` | A Vega-Lite chart is described by `info` and drawn with its bars correctly placed |
| `CanvasNetTool_RenderMermaid` | A Mermaid flowchart is described by `info` and drawn at that size, nodes in place |
| `CanvasNetTool_RenderPlantUml` | A PlantUML sequence diagram is described by `info` and drawn at that size |
| `CanvasNetTool_RenderMathMl` | A MathML equation is described by `info` and drawn at that size, its bar in place |
| `CanvasNetTool_PandocFilter` | `pandoc-filter` draws a Mermaid block of a Pandoc document as a figure |
| `CanvasNetTool_CropResize` | `crop` and `resize` produce the expected pixels |
| `CanvasNetTool_RotateFlipPad` | `rotate`, `flip`, and `pad` produce the expected pixels |
| `CanvasNetTool_Compare` | `compare` measures identical and different images exactly and exits 1 on a miss |
| `CanvasNetTool_Montage` | `montage` composes a labeled sheet of the expected size and layout |
| `CanvasNetTool_Adjustments` | The photo tools, `--deskew`, `--trim`, `--grid`, and `inspect` work on a tilted sketch |
| `CanvasNetTool_HelpExamples` | Every help example renders with `--strict`, and `help` prints and lists them |

The exit code is 0 when every test passed and 1 when any failed. Add `--results <file>` to record the outcome as a
TRX file (`.trx`) or a JUnit XML file (`.xml`), for example for a quality system that collects test evidence:

```bash
canvasnet --validate --results validation.trx
canvasnet --validate --results validation.xml --silent --log validation.log
```

A results file with any other extension is an error and no file is written. The first two tests,
`CanvasNetTool_VersionDisplay` and `CanvasNetTool_HelpDisplay`, are the evidence that the tool works on each supported
operating system and .NET runtime, which the CanvasNet build collects by installing the packaged tool on Windows,
Linux, and macOS with .NET 10 and 11 and running `canvasnet --validate`.
