### SourceLoader

![Imaging Structure](ImagingView.svg)

#### Purpose

`SourceLoader` turns a path into facts (`Probe`) or into pixels (`Load`) for the files the tool reads. Its single
responsibility is to know how to read each source format: it recognizes the format, reads the header, applies the
size policy and the options that belong to reading (page, resolution, orientation, background, strictness), and
reports a bad file as an expected error. The unit consists of the static class `SourceLoader` (partial files
`SourceLoader.cs`, `SourceLoader.Detect.cs`, `SourceLoader.Raster.cs`, `SourceLoader.Svg.cs`,
`SourceLoader.Documents.cs`, `SourceLoader.Pdf.cs`, `SourceLoader.Pptx.cs`, `SourceLoader.Vsdx.cs`,
`SourceLoader.Scad.cs`, `SourceLoader.VegaLite.cs`, `SourceLoader.Mermaid.cs`, `SourceLoader.PlantUml.cs`,
`SourceLoader.MathMl.cs`,
`SourceLoader.Tex.cs`,
`SourceLoader.SvgOutput.cs`,
`SourceLoader.SvgImages.cs`,
`SourceLoader.Positions.cs`, and
`SourceLoader.Input.cs`),
the input types `InputReference` and `InputSelection` (`InputReference.cs`, `InputSelection.cs`),
and the supporting types in `SourceModels.cs`. The EXIF orientation is read by the core `JpegCodec.ReadExifOrientation`
and applied by the core `Surface.ApplyExifOrientation`. The pixel helpers that used to be part of this unit
(`FlattenOver`, `HasTransparency`, `FitInside`, and `FitInto`, with the `FitMode` enum) are methods of the core
`Surface` class (the `SurfaceTransforms` unit of the `Canvas` subsystem).

#### Data Model

**SourceKind** (enum): `Png`, `Jpeg`, `Bmp`, `Tiff`, `Gif`, `Jpeg2000`, `Svg`, `Pdf`, `Pptx`, `Vsdx`, `Scad`,
`VegaLite`, `Mermaid`, `PlantUml`, `MathMl`, in the order the `formats` command lists them; `ToFormatName` gives the
lower-case member name used in output and JSON (`vega-lite` for `VegaLite`, the one name that is not the lower-case
member name). `IsChart(kind)` is true for `VegaLite`, and `IsDiagram(kind)` is true for `Mermaid` and `PlantUml` (a
PlantUML diagram is described by the same `DiagramFacts`: the type `sequence`, `activity`, or a recognized type that is
not drawn; the participants, messages, and boxes of a sequence diagram, or the nodes, arrows, and swimlanes plus
partitions of an activity diagram, as the nodes, edges, and subgraphs; no direction and no accessible title).
`IsEquation(kind)` is true for `MathMl`, which is described by an `EquationFacts` (`SourceInfo.Equation`): the display
mode it was laid out in (`block` or `inline`), the element count, the text alternative, the encodings of the
annotations, and the row of the baseline. The display mode is an option of the load, `SourceOptions.MathMl` (an
`EquationOptions` with a nullable `MathMlDisplay Display`), which `InputSelection.MathMl` sets from the `display=`
fragment of an input. **OutputFormat** (enum): `Png`, `Jpeg`, `Bmp`, `Tiff`, `Svg`. `Svg` writes SVG text for a MathML
equation, a Mermaid or PlantUML diagram, a Vega-Lite chart, or an SVG drawing (see `LoadSvgOutput`); the pixel writers
(`ImageWriter.Write`, `MontageBuilder`, `ImageComparer`) refuse it with `usage-error`.

**SourceInfo** (record): `Path`, `Format`, `Bytes`, `Width`, `Height` (stored size; for a document the size of page 1
at 96 dots per inch; for a model 800 by 800, the natural size of a view; for a chart or a diagram the size the library
lays it out at), `Channels`, `HasAlpha`, `CanDecode`,
`FrameCount`, `PageCount` (1 for a single image or a model),
`ExifOrientation` (JPEG only), and the lists `Pages` (the pages of a document; empty for a single image or a model),
`Modules`, and `Functions` (the names a model defines at file scope, in source order; empty for every other kind),
`Directives` (an `init` property: the `include` and `use` directives of a model as `SourceDirective` records of
kind, path, and line; empty for every other kind), and `Chart` (an `init` property: a `ChartFacts` record - the `Marks`
as written, the `DataReferences` as `ChartDataReference` records of `Kind` (`inline`, `url`, `name`, or `sequence`),
`Url`, `Rows`, and `Line`, the `Parameters` names, the `Title`, and the `SchemaMajorVersion` - for a Vega-Lite chart;
`null` for every other kind), `Diagram` (an `init` property: a `DiagramFacts` record - the `Type` such as `flowchart`,
`sequence`, or `mindmap`, `Supported` (whether this version draws the type), the `Direction`, the `Title` and the
`AccTitle` when the diagram has them, and the `NodeCount`, `EdgeCount`, and `SubgraphCount` (for a mindmap its nodes,
one edge fewer than its nodes, and no subgraphs; for a packet diagram its blocks, no edges, and no subgraphs; for a git
graph its commits, the links to their parents as edges, and no subgraphs), which are
0 for a type that is not drawn - for a Mermaid diagram; `null` for every other kind), `Selection` (an `init` property:
what the fragment of the input chose, an `InputSelection`; `null` for an input without a fragment) and `Specifier`
(computed: the path, and `#` and the fragment when there is a selection).

**SourceOptions** (record, all properties `init`): `Page` (1-based, default 1), `Dpi` (nullable, 96 when absent),
`Strict`, `Scale`, `Width`, `Height` (the size options), `Background` (a nullable `Rgba32`; `null` is the default the
tool and `CanvasNetViewer.Render` share: `DefaultVectorBackground`, opaque white, for a vector source, which the SVG,
document, model, and Mermaid loads and the pad default of `ImageRenderer` and `ImageInspector` all read from that one
constant, the own background of a PlantUML diagram and a Vega-Lite chart, and no flattening for a raster), `AutoOrient`
(default `true`), `Scad` (a nullable `ScadViewOptions`; the defaults when absent), `VegaLite` (a nullable
`ChartOptions`, see *Chart parameters* below), `Mermaid` (a nullable `DiagramOptions`), and `FileAccess` (the
`FileAccessPolicy` of every file the source reads beside it: the pictures of an SVG file, a chart or a diagram, the
includes of a model, the data of a chart, and the files those read in turn; `FileAccessPolicy.AllowAll` by default,
like Pandoc; `null` refused with `ArgumentNullException`; the source file itself is the caller's choice and is not
judged), and `Positions` (a nullable core `PositionSelection`: the selectors of the feature positions a Mermaid diagram
or a Vega-Lite chart reports, the `--positions` option of the tool; `null`, the default, reports none, and every other
kind of source ignores it).

**DiagramOptions** (record, `init`): `Theme`, the site-level theme of a Mermaid diagram - `default`, `base`, `dark`,
`forest`, or `neutral` (`MermaidRenderOptions.ThemeNames`) - or `null` for `default`; it is what the `--theme` option of
the tool and the `theme=` fragment of a link or an input set, and a theme the text of the diagram sets itself (in its
frontmatter or a directive) still wins, as with the Mermaid command line.

**ScadViewOptions** (record, all properties `init`): `View` (a name from `ScadViews`, `iso` by default), `ViewGiven`
(`true` when `--view` was written, even `--view iso`, which is how the command line asks for the isometric view of a
model that is entirely 2D; for `compare` the per-input views set it too), `Azimuth`
and `Elevation` (nullable; they replace the angles of the view), `IsViewExplicit` (computed: `ViewGiven`, or an
`Azimuth` or an `Elevation` was given, or `View` is a name other than `iso`), `Perspective` (default `false`),
`Defines` (the
variables as a dictionary of `double`, `bool`, `string` and vector (`List<object?>`) values; by default one shared
empty read-only dictionary),
`Time` (nullable, the value of `$t`),
`MaxTriangles` (nullable, the library default of 5,000,000 when absent), and `DefaultColor` (nullable). **ScadView**
(record): a view's `Name`, `Azimuth`, and `Elevation`. **SourceLoader.ScadViews** is the read-only table of the views
(it
cannot be changed, not even through a cast), in the
order the help lists them: `iso` (45 and the library's isometric elevation, about 35.26), `front` (0, 0), `back`
(180, 0), `left` (270, 0), `right` (90, 0), `top` (0, 90), and `bottom` (0, -90). The camera convention is the
library's: the eye is at `(sin az cos el, -cos az cos el, sin el)` looking at the model, Z up, so azimuth 0 looks
from the -Y side (the front) and positive azimuth moves the eye toward +X.

**LoadedSource** (record, `IDisposable`): the `Surface` (disposed with the record), the `Info` (for a document page,
sized at the natural size of that page at the requested resolution), the 1-based `Page`, `IsVector`, `Diagnostics`
(`ImageDiagnostic` records: source, severity, code, message, and the page, with the optional `Detail`, `Location`, and
the `Origin`: the embedded files,
outermost first, that the note is about, empty by default and compared entry by entry), `Echo` (text printed by a
model),
`Anchors` (`SourceAnchor` records, an init property that is empty for every kind but a model: the name, the world
point `X`, `Y`, `Z`, and the nullable continuous pixel position `PixelX` and `PixelY` in the loaded surface),
`Positions` (core `ImagePosition` values, an init property: the feature positions that `SourceOptions.Positions`
selected, in delivery order, in the pixels of the loaded surface; empty when none were asked for and for every kind but
a diagram or a chart) and `PositionsTruncated` (whether matching positions were left out because of the cap of
`PositionCollector.MaxPositions`), and
`Operations` (`AppliedOperation` records: an operation name and its parameters in order; a parameter is a string, a
number, a flag, or a list of strings).

**PageSource** (abstract, `IDisposable`): a source opened for loading its pages; `ReadPage(page)` loads one. It is
what `OpenPages` returns.

**ExtensionKinds**: the read-only table (it cannot be changed, not even through a cast) of file name extensions (lower
case, with the dot) and their kinds (`.vl` is the chart extension, `.mmd` and `.mermaid` are the Mermaid diagram
extensions, `.puml`, `.plantuml`, and `.pu` are the PlantUML diagram extensions, and `.mml` is the MathML equation
extension); the `formats` command lists the same extensions and a test keeps the two consistent. The two-part suffix of
a chart, `.vl.json` (`VegaLiteJsonSuffix`), cannot be an extension (the extension of such a file is `.json`), so it is
checked on the file name and the `formats` listing adds it to the extensions of the `vega-lite` row.

The extensions an SVG `image` `href` may link are not a table of the tool: they are `CanvasNetViewer.Extensions`, the
union of what the image sources of the core and format libraries claim (the raster extensions, `.svg`, `.pdf`,
`.pptx`, `.vsdx`, `.scad`, `.vl`, `.vl.json`, `.mmd`, `.mermaid`, `.puml`, `.plantuml`, `.pu`, and `.mml`; a plain
`.json` is
not
linkable). The list is
documented in the `svg` help topic, and a unit test compares it with the topic in both directions (and with the
`formats` table). The resolver decides by the file name, not by the content, unlike `Detect`, which is what the tool's
own commands use for the file they are given.

#### Key Methods

**Detect(path)**: throws `input-unreadable` for a directory and `input-not-found` for a missing file. Reads the
first 4096 bytes and decides in this order: the signature bytes of PNG, JPEG, GIF, TIFF (either byte order),
JPEG 2000 (a JP2 signature box or a raw codestream), and BMP (the `BM` letters alone would also match text, so
the reserved fields and the size of the bitmap header that follows are checked too) - all recognized by the core
`ImageFormats.Detect` and mapped to the matching kind - and then PDF (the one signature this tool adds itself);
for a ZIP signature, the
entries of the archive (`ppt/presentation.xml` is a presentation, `visio/document.xml` is a drawing, and any other
readable archive, such as a Word or Excel file, is `unsupported-format` whatever its extension), while an archive
that cannot be read falls back to the extension `.pptx` or `.vsdx` so that the load reports it as corrupt; SVG text
(a header without NUL bytes that contains `<svg`, unless the extension is `.scad`, because a model is text and
only a model's extension identifies it, whatever its comments mention); and finally the extension. A Vega-Lite chart
is text without a signature as well, so it is recognized before the SVG sniff, by the file name and the header: a
file name ending in `.vl.json` (checked on the whole name, in any case, because `Path.GetExtension` of it is only
`.json`) is a chart; a file with the extension `.json` is a chart when its header contains
`vega.github.io/schema/vega-lite/` (the address every version of the schema is under); and the extension `.vl` is a
chart by the extension table. A `.json` file, a `.vl` file, and a `.vl.json` file are never taken for an SVG, whatever
their text mentions (the title of a chart can contain `<svg`). A signature still wins: a PNG named `x.vl.json` is a PNG.
A `.json` file whose top-level `$schema` string property names `vega.github.io/schema/vega/` is a plain Vega
specification,
which the tool does not read, and any other `.json` file is not a chart; both are `unsupported-format`, the first with
the
message "is a Vega specification; only Vega-Lite charts are supported" and the hint "Vega is not supported", the second
with a hint that a chart is recognized by the suffix `.vl.json` (or `.vl`) or by its top-level `$schema` in the first
4 KiB, so that the file can be renamed. The `$schema` is read with a `Utf8JsonReader` over the 4 KiB header (a document
cut off by the end of the header is not an error; nested values are skipped; comments, trailing commas, and a byte order
mark are tolerated), so the schema address in another property, in a nested object, or in an array element never
makes a chart.
A Mermaid diagram has no signature either and is recognized by its extension only: `.mmd` and `.mermaid` (in any case)
are a diagram by the extension table, and such a file is never taken for an SVG, whatever its text mentions (a label can
hold SVG markup); the extensions of the text formats that the SVG sniff skips are one list, `NamedTextExtensions`
(`.scad`, `.vl`, `.mmd`, and `.mermaid`). There is no content sniffing for a diagram, because the first keyword of
Mermaid text (`flowchart`, `graph`) is too common: a Markdown or text file that holds a diagram stays
`unsupported-format`. A PlantUML diagram is recognized the same way, by `.puml`, `.plantuml`, and `.pu` only (all three
are in `NamedTextExtensions`); `@startuml` is optional in a Pandoc block and so cannot be sniffed, and an include
fragment named `.iuml` is not a diagram of its own and stays `unsupported-format`. A MathML equation is recognized by
`.mml` only (in `NamedTextExtensions` too): MathML is XML that HTML and other documents hold among other markup, so
there is no content sniffing, and `.mathml` is not recognized. The content wins over the extension,
but a file whose content says nothing keeps its extension's
kind, so that an empty or truncated `.png` is reported as corrupt by the load instead of as an unknown format. Otherwise
throws `unsupported-format` with a hint to run `canvasnet formats`.

**Probe(path)** and **Probe(path, fileAccess)**: `Detect`, then reads the header with the codec's `GetInfo` (and, for a
JPEG, the EXIF orientation
with `JpegCodec.ReadExifOrientation`) or, for an SVG, the intrinsic size with `SvgCodec.GetInfo`. A PDF, PPTX, or VSDX
document is opened with its library and every page is listed in `Pages` (`SourcePage`: the 1-based number, the size
in points and in pixels at 96 dots per inch, the rotation of a PDF page, the name of a VSDX page); the page count
is `PageCount`, and `Width` and `Height` are those of page 1. A PDF page's size is the library's displayed
(rotation-applied) size in points; a slide or a page of a drawing is converted from EMU (12,700 EMU per point). A
document with no pages is `corrupt-input`. An OpenSCAD model is parsed from its bytes (`OpenScad`, with the folder of
the path as the base directory and the
policy of the probe as `FileAccess`; the parse
reads no other file and evaluates nothing): its `ModuleNames` and `FunctionNames` become `Modules` and `Functions`,
its `Directives` become `SourceDirective` records, and a syntax error is a `scad-error`. A Vega-Lite chart is parsed
from its bytes with the folder of the path as the base directory of its data files and `FileAccess` set to the policy of
the probe (the parse reads no other file and draws nothing) and
measured with `Measure()` (the library lays the chart out, which reads its data files under that policy, but draws no
pixel; `Probe(path)` uses `FileAccessPolicy.AllowAll`, and `Load(path, options)` probes with `options.FileAccess`, so
the probe never reads a data file the load would refuse, and a denial is `file-access-denied`): the size is
`Width` and `Height`, there are 4 channels with transparency, one page, and no `Pages`, and the `ChartFacts` come from
the document (`MarkTypes`, `DataReferences`, `ParameterNames`, `Title`, `SchemaMajorVersion`). A chart that lays out
larger than `Surface.MaxDimension` makes the library throw `ArgumentOutOfRangeException`, which is `size-limit`. A
Mermaid diagram is parsed with `MermaidDocument.Open(stream, options)` (`SourceName` is the name of the input, so the
locations of the library start with it) and measured with `Measure` (`ProbeMermaid`, `MeasureDiagram`): the library lays
the diagram out with the default theme and **without a picture resolver or report handlers**, so the probe reads no
other file (a fresh resolver in the probe could also recurse into a diagram that shows itself) and draws no pixel. The
size is the library's view box rounded up to whole pixels, there are 4 channels with transparency, one page, and no
`Pages`, and the `DiagramFacts` come from the document (`DiagramType`, `IsSupported`, `Direction`, `Title`, `AccTitle`,
`NodeCount`, `EdgeCount`, `SubgraphCount`). Unlike a chart, a diagram whose natural size is larger than
`Surface.MaxDimension` is **not** a probe error: the library refuses such a measure with an
`ArgumentOutOfRangeException` for the parameter `scale` whose message gives the size ("gives a size of W by H;"), and
`MeasureDiagram` reads the natural size from that message (`MermaidOversizeMessage`; a test pins the text), so that
`info` reports it and a smaller scale, width, or height can still draw the diagram, while a load without a size option
gets the standard `size-limit` of `ComputeTargetSize`. A message that does not match is `size-limit` itself, and any
other `ArgumentException` of the measure is `mermaid-error` ("Mermaid measure error: ..."). A node that shows a picture
without its own `w` and `h` takes the size of the picture when it is drawn, so the drawn diagram can be a little larger
or smaller than the probed size; the `mermaid` help topic documents this, and a load at the natural size charges and
reports the size it drew (see the Mermaid load). A PlantUML diagram (`ProbePlantUml`) is opened with
`PlantUmlDocument.Open(stream, options)` (`SourceName` is the name of the input, `BaseDirectory` its folder, and
`FileAccess` the policy of the probe, so its `!include` files are read under that policy, as a model's includes are) and
measured with `Measure` without report handlers (`MeasurePlantUml`, which reads an oversized natural size from the same
"gives a size of W by H;" message as `MeasureDiagram`); the facts come from `DiagramType`, `IsSupported`, `Title`,
`NodeCount`, `EdgeCount`, and `SubgraphCount`, with a null direction and accessible title. A MathML equation
(`ProbeMathMl`) is opened with `MathMlDocument.Open(stream, options)` (`SourceName` is the name of the input; it reads
no other file) and measured with `Measure` at scale 1 without report handlers (`MeasureMathMl`), in the display mode
asked for or its own; the facts come from `Display`, `ElementCount`, `AltText`, `Annotations`, and the `Baseline` of
the measure. `Probe(InputReference)` probes an equation again (`ReprobeMathMl`) when the `display=` fragment of the
input names another display mode, so the facts and the size are those of the render. An equation larger than
`Surface.MaxDimension` at its natural size is refused by the measure (`mathml-limit-exceeded`, so `budget-exceeded`).
No pixels
are decoded (a GIF's `GetInfo` does decode the first frame's data, as the library documents).

**Load(path, options)** and **Load(info, options)**: open the source with `OpenPages` and read the page
`options.Page`; `Load(path, options)` validates the options and probes the file with `Probe(path, options.FileAccess)`
first. **OpenPages(info, options)** returns a `PageSource` (`IDisposable`) whose `ReadPage(page)` loads
one page; for a document it holds the parsed document, so that loading every page parses it once. `CheckPage`
throws `page-out-of-range` (message naming the page and the file, hint that pages count from 1) for a page that
is not in `1..PageCount`; a single image has the one page 1.

A *raster* load (`LoadRaster`)
refuses an image whose stored size exceeds the maximum, applies the EXIF orientation when `AutoOrient` is set and
the orientation is 2 to 8, computes the target size from the *oriented* size, checks it against the maximum, all
before decoding; then decodes, orients (`Surface.ApplyExifOrientation`), resizes when the size differs, and flattens
over
the background when one was given with some opacity. The decode itself is the internal `DecodeRaster(input, kind)`,
the one codec choice (`PngCodec`, `JpegCodec`, `BmpCodec`, `TiffCodec`, `GifCodec`, `Jpeg2000Codec`) of every raster
decode of the unit; the self-contained copies of `SvgFlattener` call it too, so a linked raster is checked there exactly
as a raster load decodes it. An *SVG* load (`LoadSvg`) computes the target size from the
intrinsic size, checks it, renders with `SvgCodec.LoadWithFontFaces(path, width, height, null, options)` whose
`SvgLoadOptions.ImageResolver` is the image resolver described below, and flattens over the background
(white when none was given; none when the background has zero alpha). An SVG rendered at a size with another aspect
ratio than the drawing is fitted by the SVG codec's rule (preserve the aspect ratio, centered), so the drawing is
letterboxed. The notes, echo lines, and `embed` operations that the resolver collected are the diagnostics, echo,
and operations of the loaded source.

**SVG embedding** (`SourceLoader.SvgImages.cs`, the internal class `SvgImages`). The SVG library never reads a file
for an `image` reference; it calls the `IImageResolver` of `SvgLoadOptions.ImageResolver`. For every SVG load the tool
creates the resolver with `CanvasNetViewer.CreateImageResolver(folder, options)`, where the folder is the folder of the
SVG file the user named (the base of its relative links, the same rule as for `include` in a model and for the data
files of a chart: there is no option for another folder), `ThrowOnUnsupportedFeature` carries `--strict` to the
sources, and `FileAccess` carries `SourceOptions.FileAccess`. The whole of
the embedding behavior belongs to the libraries: the file-access policy, the extension dispatch, the sizes (a vector
file at the
size of the placement over a transparent background, a chart keeping its own background, a raster at its natural size),
the nesting depth (4), the cycle check, the count limit (64), the diagnostics with the `href` in front, and the
no-caching rule are specified and tested in the core `ImageSources` subsystem and the format packages. The tool has no
plug-in mechanism: it never passes extra sources, so the supported types are exactly `CanvasNetViewer.Extensions`.

`SvgImages` is the thin wiring around that resolver and keeps only the tool's own policy:

- **Mapping.** After the render, `Notes()` maps each `ImageSourceDiagnostic` to an `ImageDiagnostic` (the severity
  `Info`, `Warning`, and `Unsupported` become `info`, `warning`, and `unsupported`; the `Origin` chain of the core
  diagnostic is carried over unchanged, and the message and the code are not touched, so the output of the tool does
  not change), the printed text becomes the echo,
  and `Operations()` maps each `EmbeddedImage` with `Depth == 0` (a file the SVG file itself embeds; files that an
  embedded SVG file embeds are not listed, as before) to an `embed` operation (`href`, `format`, `width`, `height`).
  The outer sizing, page, resolution, and model options are not passed on: the resolver draws an embedded file from
  its own defaults.
- **Strict.** With `--strict`, `ThrowForUnresolved()` turns the first `svg-image-unresolved`, `image-access-denied`,
  `svg-image-too-large`, `image-fragment-invalid`, or `image-page-out-of-range` diagnostic into a `ViewerException`
  with code `unsupported-feature` (`file-access-denied` for `image-access-denied`), message
  `'<svg>' embeds '<href>', which was not drawn: <reason>.` and the hint that without strict mode the image is reported
  as the warning with that code. The check runs after the render, so the surface
  is disposed and the work of the rest of the picture is spent first.
- **Errors.** A file that is found but cannot be drawn reaches the tool as an `ImageSourceException` (the resolver
  wraps whatever the source threw; the original is the inner exception with its type intact). `Map` calls
  `MapPicture`, which runs the inner exception through the shared mapping `MapFailure` (a `ViewerException` of the
  loader is taken as it is), so every code, location, and detail code is the one the same failure has when the file is
  rendered alone (`corrupt-input`, `scad-error`, `vega-lite-error`, `unsupported-feature`, `budget-exceeded`), and
  re-wraps it with the message `'<embedder>' embeds '<href>': <original message>`, where the embedder is the file
  that contains the `href` (the SVG file itself, or the nested SVG file when the failure is deeper), keeping the
  location and the detail code. An inner exception that the mapping does not know is a defect and is rethrown as
  itself. `CanvasNetViewer.Render` uses `MapPicture` too, for a picture of the rendered file that failed.

An unresolved reference is the warning `svg-image-unresolved` (source `svg`, message
`image '<href>' was not drawn: <reason>`) and nothing is drawn; a reference the file-access policy denies is the warning
`image-access-denied` (message
`image '<href>' was not drawn: access denied by the file-access policy '<name>': <reason>. Hint: <hint>`, the paths only
in `Detail`) and nothing is read or drawn; a picture that is too large for the pixel budget of the render (64 million
pixels in all, charged by the resolver before anything is decoded) is the warning `svg-image-too-large` in the same
form; in strict mode each is the error above (`file-access-denied` for a denial, `unsupported-feature` otherwise) (the
same rule as a skipped picture of a PPTX slide). A query or fragment after the file name of an `href` is not part of the
name (the resolver cuts it off), and `KindOfName` ignores it when it words an error.

A *document page* load (`DocumentPageSource`, shared by the PDF, PPTX, and VSDX page sources) sizes the page at the
resolution (`options.Dpi`, 96 by default; a resolution that is not finite and greater than zero is `usage-error`, and a
VSDX page needs a whole number of dots per inch) as `round(points * dpi / 72)` pixels per side, at least 1; applies the
size policy to that natural size (`ComputeTargetSize`, so `--scale` multiplies the size at the resolution); when both a
width and a height are given the page is fitted inside that box (largest size with the aspect ratio of the page, never
stretched) and centered over the background (a `fit` operation); renders the page with the library's
`Render(index, width, height, options)`, whose background color is the background option (white by default, zero alpha
for transparent), so no separate flatten step is needed; and returns the page with `IsVector` set, the `Info` sized at
the natural size of that page, and the notes the render reported. The PPTX source passes `StrictUnsupportedElements` and
collects each skipped element (`OnElementSkipped`) as an `ImageDiagnostic` (`pptx`, `unsupported`, the
feature code such as `pptx-image-metafile` or `pptx-preset-geometry`, one line naming the slide, the element and the
reason, the page); the VSDX source passes
`ThrowOnUnsupportedFeature` and collects each approximated construct (`UnsupportedFeatureHandler`) the same way (`vsdx`,
for example `vsdx-geometry-row-FutureRowKind`). The PDF source reads the internal render notes of the page it drew
(`PdfDocument.RenderNotes`, visible to the viewer assembly) and reports each as an `ImageDiagnostic` (`pdf`,
`unsupported` or `warning`, the note's code such as `pdf-font-fontfile3-unrecognized-shape`, its one-line message, the
page), exactly the notes `PdfImageSource` reports for a PDF embedded by a link; with `Strict` the first
unsupported-feature note fails the load as `unsupported-feature`, as it does there.

An *OpenSCAD model* load (`ScadPageSource`) opens the model once and draws it with `ScadDocument.Render(width, height,
options)`. The target size is `ComputeTargetSize` of the natural size 800 by 800 (`DefaultScadSize`), so a scale
multiplies it, one side keeps the picture square, and two sides are exact; the renderer fits the camera to the
model and to the aspect ratio, so nothing is stretched. The view is the named viewpoint of `ScadViews` with
`Azimuth` and `Elevation` replacing its angles; an unknown name is a `usage-error` listing the views. Only an
**explicit** view (`IsViewExplicit`) is passed to the library as `ViewAzimuthDegrees` and `ViewElevationDegrees`;
otherwise the loader leaves the angles unset and the library decides: the isometric view for a model that is
3D, a flat top view for a model whose whole result is 2D (for example a `projection()` drawing sheet), or the view
that the model sets with its viewport variables `$vpr`, `$vpt`, `$vpd`, and `$vpf`. An explicit view wins over the
viewport variables of the model. The projection is orthographic unless `Perspective` is set, and is always passed. The
`ScadRenderOptions` carry the evaluation options (the
`Defines` as the variables, `Time` as `$t`, the limits with `MaxTriangles` when given, `ThrowOnUnsupportedFeature`
from `Strict`, and handlers that collect the `echo` lines, the warnings, and the unsupported features), a
`ResolvedViewHandler` that receives the view the library used, an `AnchorHandler` that adds a `SourceAnchor` (the name,
the world point, and the pixel the library projected with the camera of this very render, or none) to the list that
becomes `LoadedSource.Anchors` for every anchor the model declares with `echo("anchor", "name", [x, y, z])` (both
option constructions, with and without an explicit view, install it), and a
`SceneRenderOptions` whose `BackgroundColor` is the background option (white by default; zero alpha is a
transparent picture) and whose `DefaultColor` is the default color when one is given, so no flatten step is needed.
A warning becomes a note (`scad`, `warning`, `scad-warning`, the library's `file:line:column: message`); an
unsupported feature becomes a note (`scad`, `unsupported`, the feature identifier such as `scad-module-surface`, the
position and message); the echo lines are returned as the library prints them, with their `ECHO:` prefix. A name
the library does not accept as a variable (it is an `ArgumentException` from constructing the options) is a
`usage-error`. The picture is the same for the same model and options: the library's render is deterministic.
The operation recorded is `render` with the `view`, the resolved `azimuth` and `elevation`, the `projection`
(`orthographic` or `perspective`), the size, the `background`, and, when they were given, `defines` (a list of
`name=value` in name order, text in quotes), `time`, `maxTriangles`, and `defaultColor`. For an explicit view the
`view`, `azimuth`, and `elevation` are those that were asked for, so they are unchanged from earlier releases; for a
view the library chose they report what it used (`ScadResolvedView`): `iso`, 45, and about 35.26 with
`orthographic` for a 3D model, `top`, 0, and 90 for a flat model, and `custom` with the angles for a view that
the model set itself (the name of a view is the viewpoint of `ScadViews` whose angles match, otherwise `custom`).

A *Vega-Lite chart* load (`VegaLitePageSource`) opens the chart once and draws it with
`VegaLiteDocument.Render(width, height, options)`. The target size is `ComputeTargetSize` of the natural size from the
probe,
so a scale multiplies it, one side keeps the aspect ratio, and two sides are exact; when the target has another aspect
ratio than the chart, the library scales the chart uniformly to fit and centers it over the background, so nothing is
stretched. The `VegaLiteRenderOptions` are fixed except for what the tool options say, so that the picture does not
depend
on the machine: `TimeZone` is UTC, `Fonts` use only the bundled fonts (`UseSystemFonts` is false), `Background` is the
background option (`null` when none was given, so the chart keeps its own background, white by default; zero alpha is a
transparent picture), `ThrowOnUnsupportedFeature` is `Strict`, and the handlers collect the notes. A warning becomes a
note (`vega-lite`, `warning`, `vega-lite-warning`, the library's `file:line:column /pointer: vl-id: message`); an
unsupported
feature becomes a note (`vega-lite`, `unsupported`, the feature identifier such as `vl-mark-geoshape` as the code, and
`file:line:column /pointer: message`); an informational note of the library (`InfoHandler`: `vl-type-inferred`, a field
without a type that is drawn with the type Vega-Lite infers) becomes a note (`vega-lite`, `info`, `vega-lite-info`, the
library's `file:line:column /pointer: vl-id: message`, with the `vl-*` identifier as the `Detail` and the channel as the
`Location`), which never fails `Strict`. The only option of the chart is `SourceOptions.VegaLite` (`ChartOptions`, see
*Chart parameters* below): no datasets,
configuration, or data folders are passed, and there is **no data-folder option** (the shared option grammar of the
render, inspect, compare, and montage commands has no place for one, and the library's `DataPaths` stay unused). A
chart's local data files (CSV, TSV, DSV, or JSON named by a local `url`) are therefore read by the library relative to
the folder of the specification - the base directory, never the current directory - under `SourceOptions.FileAccess`
(`OpenVegaLite(input, fileAccess, limits)`); a file that is missing or not valid is a `VegaLiteRenderException`
(`vega-lite-error`, in strict mode too), a file the policy denies is `file-access-denied`, and a remote URL is only a
diagnostic that
is never fetched (an `unsupported-feature` error with the strict switch). The
picture is the same for the same chart and options: the library's render is deterministic. The operation recorded
is `render` with the `width`, the `height`, the `timeZone` (`UTC`), and, when it was given, the `background`.

*Chart parameters.* `SourceOptions.VegaLite` (`ChartOptions`: `Parameters`, a read-only dictionary of null, boolean,
number,
string, list and dictionary values, and `WarnOnUnknownParameters`) is the option behind `--param` of the tool, the
`param.`
fragment of a link and `ViewerRenderOptions.VegaLite`. `VegaLitePageSource.SelectParameters` compares the names with the
document's `ParameterNames`: a name the chart does not declare is, by default, a `ViewerException` with the code
`vega-lite-error`
that names the parameter and lists the declared names (a mistake of a command line must be loud), and with
`WarnOnUnknownParameters` (what an embedding link sets) a note (`vega-lite`, `warning`, code `vl-param-unknown`) and the
value is
dropped. When there are parameters the page source **measures the chart again with them** (a parameter can change the
layout,
for example a filter that changes the number of bands, and the probe measured the defaults) and works out the target
size from
that natural size, and the `SourceInfo` of the result carries it, so the natural size reported by the tool is that of
the
parameterized chart; the probe itself is unchanged. The values go to `VegaLiteRenderOptions.Parameters` for both the
measure and
the render. The `render` operation lists them in a `params` field (name order, `name=value` with the value as JSON, so a
selection reads `brush={"x":[2,6]}`). The tests are in `CanvasNetViewerParameterFragmentTests.cs`.

*Chart pictures* (phase 13). The `image` marks of a chart show files relative to it, through the same wiring as the
pictures of an SVG file: unless the caller supplied the resolver of an embedding document
(`LoadContext.UseScopedResolver`,
then that one is used and it, not the result, collects what the nested pictures report), the loader creates
`SvgImages(path, options)` (the `CanvasNetViewer.CreateImageResolver` of the folder of the chart, with
`ThrowOnUnsupportedFeature` set from `Strict` and the file-access policy of the options) and gives it to the library as
`VegaLiteRenderOptions.ImageResolver`. The
resolver is **only** given to `Render`; the probe measures the chart without one, so `info` and the natural size never
read
a picture. A `url` may therefore name a raster, an SVG file, a model, a page of a document (`report.pdf#page=2`), or
another chart that the file-access policy allows: a remote URL is the resolver's warning `svg-image-unresolved`, a file
the policy denies the warning `image-access-denied`, and neither draws anything. After the render the
notes of the resolver become the notes of the result, in the order they were reported, after the library's; the
library's
own warning `vl-mark-image-unresolved` for a link that the resolver reported itself (`DropDuplicateUnresolved`: the
resolver's message names the reason, the library's only says that nothing came back) is left out, and one for a link the
resolver did not report stays. The files that were drawn are `embed` operations (`href` as written, `format`, `width`,
`height`) after the `render` operation, and the printed text of a model is the `Echo` of the result. With the strict
option
the first link that was not drawn is an `unsupported-feature` error that names the chart and the link
(`SvgImages.ThrowForUnresolved`: `svg-image-unresolved`, `svg-image-too-large`, `image-fragment-invalid`,
`image-page-out-of-range`; an unknown or repeated fragment parameter stays a warning), exactly as for an SVG file. A
file
that is found but cannot be loaded is the error of its own failure naming both files (`SvgImages.Map`), and a chart that
asks for more pictures than `VegaLiteLimits.MaxImages` (256) is `budget-exceeded` (the library's message names the
limit).
The tests are in `SourceLoaderVegaLiteImageTests.cs`.

A *Mermaid diagram* load (`MermaidPageSource`, `SourceLoader.Mermaid.cs`) opens the diagram once. When
`SourceOptions.Mermaid` names a theme, the page source **measures the diagram again in that theme** (a theme can change
the font or the spacing, and the probe measured the default one) and the `SourceInfo` of the result carries that size.
The target size is `ComputeTargetSize` of the natural size. The placement depends on the size options:

- **Exact.** Without `Width` and `Height` the diagram is drawn with `MermaidDocument.Render(options)` at the natural
  size times `Scale` (`MermaidRenderOptions.Scale`), so every node, edge, and label is placed exactly where Mermaid
  places it (the library rounds the size the same way as `ComputeTargetSize`); this is what keeps a picture comparable
  with one drawn by Mermaid itself.
- **Fitted.** With a width, a height, or both, it is drawn with `MermaidDocument.Render(width, height, options)`:
  sharply at the target size, scaled uniformly and centered when both sides are given, never stretched.

The `MermaidRenderOptions` (`CreateMermaidOptions`) are fixed except for what the options say: the `Theme`, the
`Background` (the background option, white when none was given, because Mermaid's own SVG is transparent; a background
with zero alpha is passed as `null` and keeps the transparency), the `ImageResolver` of the pictures (below),
`ThrowOnUnsupportedFeature` from `Strict`, and the handlers that collect the notes. No clock (`Now`) is set, so a gantt
chart is drawn without a today line and reports, as a warning, what needs today. The library uses only its bundled fonts
and reads nothing from the network, so the picture is the same for the same diagram and options. A warning becomes a
note (`mermaid`, `warning`, the generic code `mermaid-warning` (`MermaidImageSource.WarningCode`), the library's
one-line text, with the specific `mermaid-*` code as `Detail` and the file, line, and column as `Location`); a construct
the library recognizes but does not draw becomes a note (`mermaid`, `unsupported`, the feature identifier as the code,
such as `mermaid-icon-unsupported`, and `file:line:column: message (hint)`, `DescribeUnsupported`). A diagram type that
is recognized but not drawn (a user journey, for example) is one such note, `mermaid-diagram-unsupported`, whose hint
says that the type is not supported and which types are drawn (flowchart, graph, sequenceDiagram, classDiagram,
stateDiagram, erDiagram, pie, gantt, mindmap, packet, and gitGraph), and the picture is the background alone; in strict
mode the library throws instead (see *Error Handling*). The surface is charged to the `LoadContext` before the library
draws it.
Without a size option the pictures of the nodes can enlarge the drawn diagram (a picture node without its `w` and `h`
takes the size of its picture, and the probe measured the diagram without them), and that size is known only after the
draw: a surface larger than the charge is charged the rest (as one row of the excess pixels, through the same `Charge`
hook) before it is returned, and is disposed and refused when the rest does not fit. The surface is therefore allocated
before the excess is validated, bounded by `Surface.MaxDimension` squared, as the resolver already accepts for a source
that under-charges; measuring with the pictures first would resolve every picture a third time and lay the diagram out
once more. A refusal reports the pixels of the whole surface and the budget left once the charge before the draw is
refunded. When the pictures make the diagram smaller than the probe, the larger probed size stays charged: `LoadContext`
has no way to give pixels back, and that over-charge, bounded by the probed size, only makes the budget stricter. The
`SourceInfo` of the result then carries the natural size of the drawn diagram (the drawn size over the scale, rounded,
at least one pixel; exact at a scale of 1 or more), so the loaded picture's size and charge are the drawn size while
`info` still reports the size without the pictures. The operation recorded is `render` with the `width` and the `height`
of the surface that was drawn, the `background`, and, when one is set, the `theme`.

*Diagram pictures.* A node written `@{ img: "part.png", ... }` shows a file relative to the diagram, through the
same wiring as the pictures of a chart: unless the caller supplied the resolver of an embedding document
(`LoadContext.UseScopedResolver`, then that one is used and it collects what the nested pictures report), the loader
creates `SvgImages(path, options)` for the folder of the diagram, under the file-access policy of the options, and gives
its resolver to the library as
`MermaidRenderOptions.ImageResolver`. A link may therefore name a raster, an SVG file, a model, a chart, a page of a
document, or another diagram that the policy allows; a remote URL, a missing file, and a diagram that shows itself are
the resolver's warning `svg-image-unresolved`, a file the policy denies is the warning `image-access-denied`, and
none of them draws anything. The resolver is only given to the render: the probe measures without one. The
library measures every picture once, at a probe size, through the internal probe of the resolver
(`FolderImageResolver.IImageProbe`), which lists only the load that draws it; a link shown by several nodes is still
drawn once per node, and a link that is not drawn may be reported by both loads, so the loader
keeps one `embed` operation per link (`LastPerLink`: the last request, at the size that was drawn, in the order of those
last requests) and each note of the resolver once (`Distinct`), and drops the library's own warning
`mermaid-image-unresolved` for a link the resolver reported itself (`DropDuplicateUnresolved` with that detail, shared
with the chart path, which passes `vl-mark-image-unresolved`). With the strict option the first link that was not drawn
is an `unsupported-feature` error (`file-access-denied` for a denied one) that names the diagram and the link
(`SvgImages.ThrowForUnresolved`), a file that is
found but cannot be loaded is the error of its own failure naming both files (`SvgImages.Map`), and a diagram with more
pictures than `MermaidLimits.MaxImages` is `budget-exceeded`. A raster that the resolver returns at its own size is
stretched to the box of its node by the Mermaid library's painter (Mermaid sets `preserveAspectRatio="none"` on the
picture of a node). The tests are in `SourceLoaderMermaidImageTests.cs`; the other tests of the diagram source are in
`SourceLoaderMermaidTests.cs`.

A *PlantUML diagram* load (`PlantUmlPageSource`, `SourceLoader.PlantUml.cs`) opens the diagram once, with its folder and
the file-access policy of the load for its includes. Without `Width` and `Height` it is drawn with
`PlantUmlDocument.Render(options)` at the natural size times `Scale` (`PlantUmlRenderOptions.Scale`); with a width, a
height, or both it is drawn sharply into the target size with `PlantUmlDocument.Render(width, height, options)`, fitted
and centered. The `Background` of the `PlantUmlRenderOptions` (`CreatePlantUmlOptions`) is the background option as
given, and `null` without one, so the diagram keeps its own background (white, as PlantUML draws it, unless its
`skinparam backgroundColor` says otherwise); the render operation lists the width and the height, and the background
only when one was given (as for a chart). `ThrowOnUnsupportedFeature` is `Strict`; a warning becomes the note
(`plantuml`, `warning`, `plantuml-warning` (`PlantUmlImageSource.WarningCode`), the one-line text, the specific
`plantuml-*` code as `Detail`, the location as `Location`), and an unsupported construct a note (`plantuml`,
`unsupported`, the feature code, `file:line:column: message (hint)`, `DescribePlantUmlUnsupported`); a diagram type that
is recognized but not drawn (a legacy activity diagram, for example) is one such note, `plantuml-diagram-unsupported`,
and an empty 20 by 20 picture. There is no theme (a `#theme=` fragment is the unknown-parameter warning of the input
selection, because the PlantUML source declares no fragment parameter), no picture resolver (PlantUML phase 1 draws no
linked picture), and no feature positions (the tool refuses `--theme` and `--positions` for a PlantUML diagram). An
`ArgumentException` of the render (the target size was validated before) is `plantuml-error`. The tests are in
`SourceLoaderPlantUmlTests.cs`.

A *MathML equation* load (`MathMlPageSource`, `SourceLoader.MathMl.cs`) opens the equation once. The display mode is
`SourceOptions.MathMl.Display` or, without one, the equation's own; when the probe measured it in another mode (an
equation embedded by a link is probed before the fragment of the link is read), it is measured again in that mode and
the size and facts of the load are those of the new measure. Without `Width` and `Height` it is drawn with
`MathMlDocument.Render(options)` at the natural size times `Scale` (`MathMlRenderOptions.Scale`; with a scale the
equation is measured at that scale first, because the library rounds the picture at the scale it lays out at); with a
width, a height, or both it is drawn sharply into the target size with `MathMlDocument.Render(width, height, options)`,
fitted and centered. The `Background` of the `MathMlRenderOptions` (`CreateMathMlOptions`) is the background option, or
`DefaultVectorBackground` (opaque white) without one, as for an SVG; a color with zero alpha leaves the equation
transparent, which is what a link of a document asks for. The surface is charged before the equation is drawn. The
render operation lists the width, the height, the display mode when one was chosen, and the background when one was
given. `ThrowOnUnsupportedFeature` is `Strict`; a warning becomes the note (`mathml`, `warning`, `mathml-warning`
(`MathMlImageSource.WarningCode`), the one-line text), and an unsupported construct a note (`mathml`, `unsupported`,
the feature code, `file:line:column: message (hint)`, `DescribeMathMlUnsupported`). There is no theme, no picture
resolver (an equation links no file), and no feature positions (the tool refuses `--theme` and `--positions` for an
equation). The tests are in `SourceLoaderMathMlTests.cs`.

*TeX math equation* (`SourceLoader.Tex.cs`). A file named `.tex` (any case) is an equation of the `MathMl` kind:
`ExtensionKinds` and `NamedTextExtensions` list the extension, so the file is never taken for an SVG drawing, and the
three entry points of an equation (`ProbeMathMl`, `MathMlPageSource.Open`, and the SVG export) all open it through the
one private function `OpenMathMl`, which hands a `.tex` name to `OpenTex`. `OpenTex` reads the text as UTF-8 through
`ReadBounded` (at most one character more than `MathMlLimits.MaxTextSize`, so a larger file is refused by the library
and is never read whole), calls `StripMathDelimiters`, and parses the result with `MathMlDocument.ParseTex` (the display
mode of the delimiters, the source name of the input, and the limits of the load); everything after that (measure,
render, notes, strict mode, SVG, error mapping) is the code of a MathML equation. `StripMathDelimiters` looks, after the
white space, for one pair of `$$...$$`, `\[...\]`, `\(...\)`, or `$...$` around the whole text (a closing `$` that a
backslash escapes is no delimiter) and replaces both delimiters by spaces, so every position of the text is its position
in the file and a syntax error of the library is located in the TeX file; the display mode is `Block` for `$$` and `\[`,
`Inline` for `$` and `\(`, and `Block` when there is no delimiter, because a file of its own is a display equation. The
fragment `display=` replaces it through `SourceOptions.MathMl` as for MathML. A `.tex` file is an input only:
`KindOfFile` (the rule by which a link names a kind, shared with `SvgFlattener`) returns no kind for it, because no
image source draws a link to it. The tests are in `SourceLoaderTexTests.cs`.

*Feature positions* (`SourceLoader.Positions.cs`, for a diagram and a chart alike). When `SourceOptions.Positions` is
set, the load creates one core `PositionCollector` of the selection (`CreatePositionCollector`, with the default cap of
`PositionCollector.MaxPositions`) and passes its `Offer` as the `PositionHandler` and its `IncludesKind` as the
`PositionKindFilter` of the `MermaidRenderOptions` (`CreateMermaidOptions`) or `VegaLiteRenderOptions`
(`CreateVegaLiteOptions`), so the library builds only the kinds a selector can match and the selection is applied before
the cap. After the render, in strict mode, a selector that matched nothing disposes the drawn surface and throws
`ViewerException` with the code `positions-unmatched` naming the first such selector (`ThrowForUnmatchedPositions`, with
the hint to list the ids with the selector `all` and to check the case of ids and values), before the loaded page
exists; otherwise `WithPositions` adds to the loaded page the kept positions (`LoadedSource.Positions`, in the pixels of
the loaded surface), `PositionsTruncated`, and one warning note per unmatched selector, in selection order (`mermaid` or
`vega-lite`, `warning`, code `positions-unmatched`, "The position selector '\<selector>' matched nothing."), a message
that names no option of the command-line tool. Without the option nothing is collected and the page is unchanged. The
tests are in `SourceLoaderPositionTests.cs`.

*Include and use.* The library resolves the `include` and `use` directives of a model: a relative path is looked up
from the folder of the file that names it (the base directory is the folder of the file that was opened; no library
path or file resolver is configured), and the file is read under `SourceOptions.FileAccess` (`OpenScad(input,
fileAccess)`; every regular local file by default, like OpenSCAD). A file the policy denies is the error
`file-access-denied` ("SCAD include denied: ...", hint "Allow the file in the file-access policy, or reference a file it
allows."); an include cycle, nesting that is too deep, and a syntax error in an included file are errors of the
library. A directive whose file does not exist is only a *warning* in the library (as in OpenSCAD itself);
the loader treats that warning as an error, because a picture drawn without a file the model asked for would be
wrong without saying so: after the render the picture is discarded and a `scad-error` ("SCAD include not found: ...")
with the hint "A file named by include or use is looked up relative to the folder of the file that names it." is
thrown. The loader recognizes that warning by its code
(`ScadDiagnosticCodes.IncludeNotFound`, `scad-include-not-found`), not by its text, which a test pins.

Each step that changed the pixels is recorded in `Operations` (`auto-orient` with the orientation,
`resize` with the size, `render` with the size - and for a document the page, the dots per inch, and the
background - `fit` with the box, `flatten` with the background as `#RRGGBB`). Surfaces replaced along the way are
disposed, including when a step throws.

**Input fragments** (`InputReference.cs`, `InputSelection.cs`; the types are public). An input path of the command line
may end in a URL fragment, the syntax of a link of an SVG image (`assembly.scad#def.explode=0.5`, `report.pdf#page=3`).
`InputReference.Parse(text)` splits it: a text without a `#`, or one that names a file as written (`File.Exists`), is
the path (so a real file `chart#2.png` keeps working and wins over `chart` with the fragment `2.png`); otherwise the
path is the longest start of the text, ending before a `#`, that names an existing file (the last such `#` is tried
first, so a `#` in a folder name or in the file name is not a problem, and the fragment may itself hold a `#`), and when
no start names a file the first `#` splits, so that the missing file reported is the one before it.
`Probe(InputReference)` and `Probe(InputReference, fileAccess)` are `Probe(path)` and `Probe(path, fileAccess)` plus,
when there is a fragment, `InputSelection.Create`, which parses the fragment with the core `ImageFragment` (over its
limits: `image-fragment-invalid`) and reads it with the **built-in image source of the kind** of the file
(`CanvasNetViewer.FindBuiltIn(kind)`, the `LoaderImageSource` that draws a link of that kind): its `ReadPage` (`page`,
and `slide` for a presentation), `ReadScad` (`view`, `azimuth`, `elevation`, `projection`, and the `def.` variables with
`ImageParameterValues.ReadVariables`, vectors included, checked by constructing `ScadEvaluationOptions`) and `ReadChart`
(the `param.` parameters) and `ReadDiagram` (the `theme` of a diagram, compared with the Mermaid themes without regard
to case and kept by its canonical name) and `ReadEquation` (the `display` of an equation, `block` or `inline` without
regard to case), so a link and an input accept exactly the same parameters with the same values; a value that cannot be
used is a `ViewerException` with the code `image-fragment-invalid` (`ErrorCodes.ImageFragmentInvalid`) whose message
names the input, and a page the file does not have is `page-out-of-range` (`CheckPage`, at probe time). The notes are
the `ReviewParameters` notes of the core `ImageFragment` (`image-fragment-unknown-parameter`,
`image-fragment-duplicate-parameter`; the same code that reports them for a link) and, for a chart, one
`vl-param-unknown` warning for each `param.` name the chart does not declare (the names are compared with
`SourceInfo.Chart.Parameters`; the unknown names are dropped from the selection, so the loader never sees them and the
`--param` error of an unknown name stays an error); they are warnings of the source `input`, never errors, not even in
strict mode. The result is `SourceInfo.Selection` (an `InputSelection`: `Fragment`, `Page`, `Scad`, `VegaLite`,
`Mermaid`, `MathMl`, `Diagnostics`, and the internal `ProjectionGiven`, set when the fragment of a model has
`projection`) and `SourceInfo.Specifier` (the path, `#` and the fragment). **`InputSelection.ApplyTo(options)`** lays it
over the options of a command: the page replaces the page, the view, the azimuth, the elevation, and the projection of
the fragment each replace those of the command (only the ones the fragment sets; the others still apply; the projection
is replaced only when `ProjectionGiven` is set, because `ScadViewOptions.Perspective` cannot tell an orthographic choice
from no choice), the variables and the chart parameters are merged by name with the fragment winning, the theme of the
fragment replaces the theme of the options, the display mode of the fragment replaces that of the options, and applying
it twice gives the same options; `Probe(InputReference)` probes an equation again in the display mode of the fragment
(`ReprobeMathMl`), so its size and facts are those of the render. `Load(info, options)`, `OpenPages`, and so every
operation, apply it (`ApplySelection`), `PageSource.ReadPage` adds the `Diagnostics` to the notes of the first page that
is loaded from the source (once, not for every page), and the operations take the page from it (see the units of the
operations). Embedded links never go through this path: `LoaderImageSource` is given the link's own fragment by the
resolver. The tests are in `InputSelectionTests.cs`.

**Viewport variables.** The camera of a model is `$vpt` (the target, a vector), `$vpr` (the rotation, a vector), `$vpd`
(the distance) and `$vpf` (the field of view). `ScadEvaluationOptions.Variables` overrides them (an explicit view or
view angles still replace `$vpr`), so `-D '$vpd=300' -D '$vpt=[0,0,55]'` and `def.$vpd=300&def.$vpt=[0,0,55]` fix the
camera; for an orthographic picture the scale is `size / (2 * $vpd * tan($vpf / 2))`, so one distance gives every
picture of the model one scale. Without them the camera is fitted to the geometry of each picture, and the scale
differs between two versions of a model. `FormatDefine` lists a vector as `[a, b, c]` in the `defines` of the `render`
operation.

**ComputeTargetSize(path, naturalWidth, naturalHeight, options)**: a scale multiplies both sides; a width and a
height are exact; a width alone derives the height from the aspect ratio, and a height alone derives the width;
with none, the natural size. The result is rounded to the nearest pixel (half away from zero) and is at least 1.
A side larger than `Surface.MaxDimension` throws `size-limit`. With a width or a height option the message names the
requested size and the hint is `Use a smaller scale, width, or height.` Otherwise the size follows the natural
size, and the message names that size (`'<path>' is <W>x<H> pixels, which is larger than the maximum of 8192 pixels
per side; a scale of <fit> or less fits.`, or `The requested size of <W>x<H> pixels ...` with a scale) with the hint
`Use a scale of <fit> or less, or a smaller width or height.`; the exception's `Data` holds `<fit>`
under `FitScaleDataKey` (`DemaConsulting.CanvasNet.Viewer.FitScale`), so a caller with options of its own, the Pandoc
filter, can name its own `scale` attribute.

**FitScale(naturalWidth, naturalHeight)**: `Surface.MaxDimension` divided by the larger side, rounded down to two
significant digits (14374 pixels gives `0.56`, 20000 pixels `0.4`), written with invariant digits and without trailing
zeros, so the size at that scale always fits.

**Read(path, kind, action)**: runs a read and maps its failure with `MapFailure`; a failure the mapping does not know is
rethrown with its own stack (see *Error Handling*).

**MapFailure(exception, path, kind)**: the one mapping of the failures of a source to a `ViewerException`, shared by
`Read` (every load of the command-line tool and of `CanvasNetViewer.Render`), `SvgImages.MapPicture`, and the direct
render of `CanvasNetViewer`. It returns the mapped exception, or `null` for an exception that is not on the allow-list
(see *Error Handling*). It builds a failure of a source with `SourceFailure(code, message, hint, failure, path)`, which
reads the location and the detail code with `DescribeSourceFailure`.

**DescribeSourceFailure(failure, path)**: the `Location` and `DetailCode` of a failure: for a Mermaid, PlantUML, MathML,
or OpenSCAD exception its location (`ToMermaidLocation`, `ToPlantUmlLocation`, `ToMathMlLocation`, `ToScadLocation`)
and its `Code`; for a
Vega-Lite specification or render exception its location with the JSON pointer (`ToVegaLiteLocation`) and no detail
code, because the library gives such a failure none; for an unsupported-feature exception its location (none for the
Office and raster libraries) and its `Feature` (a `vl-*` id for a chart); for any other failure whose chain holds an
`XmlException` with a line (malformed SVG markup) the given path with that line and column and no detail code; otherwise
neither.

**The EXIF orientation**: `JpegCodec.ReadExifOrientation(path)` (core; it finds the orientation without throwing for
malformed data, see *JpegCodec Unit Design*, `codecs/jpeg-codec.md`) runs inside `Read`, so a file that cannot be
opened is mapped like any other read failure, and `Surface.ApplyExifOrientation(orientation)` (core;
*SurfaceTransforms Unit Design*) turns the decoded surface upright, an exact move of the pixels that swaps the width and
height for 5 to 8.

**Surface.FlattenOver(background)** (core) composites a surface over a solid color into a new surface, and
**Surface.HasTransparency()** (core) says whether any pixel is not opaque; the loader flattens with the first when a
background was given, and `ImageWriter` uses both for JPEG output.

**SourceKindExtensions.IsVector(kind)** is true for SVG, PDF, PPTX, VSDX, SCAD, Vega-Lite, Mermaid, PlantUML, and
MathML, the
kinds that
are rendered at the size they are asked for. **SourceLoader.BoxOptions(info, options, width, height)** gives the options
that load a source into a box: for a vector kind a copy of the options with `Width` and `Height` set to the box and
`Scale` cleared, so the source is rendered sharply at the box (a document page, a chart, and a diagram are fitted inside
it and centered over the background, an SVG follows its own `preserveAspectRatio`, and a model fills it); for a raster
kind the options unchanged, because the caller fits the decoded pixels with the core `Surface.FitInto`. The loader keeps
its own private center helper for documents (a page rendered smaller than the box is centered over the background); the
fitted size comes from the core `Surface.FitInside` (the smaller of the two box ratios scales both sides, so a small
image is enlarged, and each side is rounded half away from zero and limited to 1 and the box; the algorithm is
documented in *SurfaceTransforms Unit Design*, `canvas/surface-transforms.md`).

**SourceInput and LoadContext** (`SourceLoader.Input.cs`): the loader reads a file through a `SourceInput`, not a path.
`SourceInput.FromFile(path)` opens a new `FileStream` for every use, and
`SourceInput.FromMemory(bytes, name, directory)` serves bytes; both expose `Name` (the path as given, used in every
message), `Directory` (the folder that the files a format names itself are looked up in), `Length`, and `Open()`. Every
`ProbeX` and page source reads through it and calls the library by its **stream** overload with
`BaseDirectory = input.Directory` and `SourceName = input.Name`, which is what the path overloads of the libraries do,
so a file loaded from disk and the same bytes loaded from memory give the same kind, size, pixels, and notes. The public
`Probe(path)`, `Load`, and `OpenPages` use `FromFile` and the default `LoadContext`, so the command line behaves as
before (it probes once for `info` and opens once for `render`, as before). The internal entry points
`ProbeInput(input, kind, fileAccess, limits)`, `OpenInput(input, kind, fileAccess, limits)` (the policy of the files
the source reads beside it; `ProbeScad`, `ProbeVegaLite`, `OpenScad`, and `OpenVegaLite` take it too; `limits` is an
optional `SourceLimits`, see below) and
`OpenInputPages(input, info, options, context, opened)` serve `LoaderImageSource` of the `CanvasNetViewer` unit:
`OpenInput` returns an `OpenedSource` that keeps the parsed PDF, presentation or drawing open after reading its pages,
and `OpenInputPages` takes the document from it (`TakeDocument`, which transfers ownership to the page source), so a
render parses a document once. A per-thread counter (`DocumentParseCount`) counts the parses, for the tests.
`LoadContext` carries the hooks of a render that embeds the file: a `CancellationToken` (checked before each load, and
passed to the model and chart renderers), `Charge(width, height)` (called once for every surface before it is allocated,
so the pixel budget of the render is charged first - a raster from its declared size, before the stored-size check, so a
huge picture stays a `svg-image-too-large` warning and not a `size-limit` error; a Mermaid diagram that its pictures
enlarge is charged the rest right after the draw, before it is returned), `ScopedResolver` (used instead of building an
`SvgImages` resolver for the nested pictures of an SVG file, so the depth, cycle, and budget limits of the embedding
render apply and the resolver's notes are not duplicated), `ReturnFittedPage` (a document page comes back at its
fitted size without the margin, as a linked page is drawn), and `Limits`. The default context has no hook.

**SourceLimits** (`SourceLoader.Input.cs`, internal record): the `VegaLiteLimits`, `MermaidLimits`, `PlantUmlLimits`,
and `MathMlLimits` a caller sets, each `null` for the library default (`SourceLimits.Default` has all four `null`).
`ProbeInput` and `OpenInput` take them for the probe (`ProbeVegaLite`, `ProbeMermaid`, `ProbePlantUml`, and
`ProbeMathMl` give them to `OpenVegaLite`, `OpenMermaid`, `OpenPlantUml`, `OpenMathMl`, and to the measure,
`MeasureChart`, `MeasureDiagram`, `MeasurePlantUml`, and `MeasureMathMl`), and `LoadContext.Limits` carries them to the
page sources, which give them to the open and render options of the library (`VegaLiteOpenOptions.Limits` and
`VegaLiteRenderOptions.Limits`, and the same for Mermaid, PlantUML, and MathML; a measure after a parameter or a theme
uses them too). The probe and the load of one source must use the same limits: a raised limit that only the render used
would be refused by the probe, and a lowered one that only the probe used would not hold for the render. The public
entry points and the command line use the default context and the default limits; `LoaderImageSource` of the
`CanvasNetViewer` unit gives the limits of `ViewerRenderOptions`.

**Option validation** (`FindOptionProblem`): `Load(path, options)`, `Load(info, options)`, and `OpenPages` check the
`SourceOptions` first, before any file is touched, with the ranges of the command-line readers: `Width` and `Height`
at least 1 (above `Surface.MaxDimension` stays `size-limit` when the file is loaded), `Scale` finite and from 0.001 to
8192, `Dpi` finite, above 0 and at most `MaxDpi` (2400, the constant the tool's `ArgumentReader` shares), a `Filter`
that
is a defined value, and for a model a known `View`, a finite `Azimuth`, a finite `Elevation` from -90 to 90, a finite
`Time` within 1e9, `MaxTriangles` at least 1, and `Defines` that the model library accepts, and for a chart `VegaLite`
parameters that
`VegaLiteRenderOptions.Parameters` accepts (an empty name, a value nested too deeply or holding too many values;
`FindChartProblem`), and for a diagram a `Mermaid.Theme` that is one of
`MermaidRenderOptions.ThemeNames` as written (the canonical name; the tool canonicalizes what the user typed), and for
an equation a `MathMl.Display` that is a defined `MathMlDisplay`.
A violation is a
`ViewerException` with the code `usage-error`; `CanvasNetViewer.Render` calls the same validator and reports the problem
as
an `ArgumentOutOfRangeException`. A page below 1 or beyond the last keeps its `page-out-of-range` from `CheckPage`,
and the
whole-number rule of the Visio `Dpi` stays in `ValidateDpi` because it depends on the kind of file.

**Diagnostic detail** (`ImageDiagnostic.Detail` and `.Location`): the generic `Code` of a note is unchanged
(`scad-warning`, `vega-lite-warning`, `vega-lite-info`, `mermaid-warning`, the feature of an unsupported construct).
`Detail` is the finer identifier of the library: for a model warning the `ScadDiagnostic.Code` when it differs from
`scad-warning` (`scad-anchor-invalid`), for a chart warning or informational note the documented `vl-*` prefix of the
message, and for a diagram warning the `mermaid-*` code of the library. `Location` is `(File, Line, Column)` of a model
(left out when the line is 0) and `(File, Pointer, Line, Column)` of a chart when the position is known, and
`(File, Line, Column)` of a diagram (no column when the library gives none); a note about a page of a document has the
`Page` and no location. For the notes of embedded files `SvgImages` copies `Detail`, `Location`, `Page`, and `Origin`
unchanged. `SvgImages.ThrowForUnresolved` also treats `image-fragment-invalid` and `image-page-out-of-range` (besides
`svg-image-unresolved` and `svg-image-too-large`) as an image that was not drawn, so `Strict` fails with
`unsupported-feature`; the warnings `image-fragment-unknown-parameter` and `image-fragment-duplicate-parameter` stay
warnings.

#### SVG Position Bindings

`SourceLoader.SvgBindings.cs` maps what the SVG library reports for the position bindings of a file
(`SvgLoadOptions.BindingHandler`, see *SvgCodec Design*, *Position Bindings*). `LoadSvg` and `LoadScopedSvg` collect
the reports; `BindOperations` turns each resolved one into the operation `bind` with the fields `element`, `id` (when
the element has one), `attribute`, `image`, `selector`, `x`, and `y` (the written numbers), and `BindingNotes` each
other one into an `svg` warning with its `svg-binding-*` code and message. The embedded pictures report positions
through the resolver of the viewer: `LoaderImageSource` passes `ImageSourceRequest.Positions` into
`SourceOptions.Positions` (a direct render keeps its own selection), returns `loaded.Positions` of a Mermaid diagram or
a Vega-Lite chart, and the anchors of an OpenSCAD model as positions of the kind `anchor` (id the anchor name, pixel
the anchor pixel, a zero-size box; `AnchorPositions` filters them through a `PositionCollector`), and `null` for every
other kind. `LoadContext.WarnUnmatchedPositions` (`true` by default) is `false` for an embedded picture, so its
selectors that match nothing are neither `positions-unmatched` warnings nor strict errors: whether each binding matched
is the binding's own outcome.

Under `SourceOptions.Strict`, `LoadSvg` calls `SvgImages.ThrowForUnresolved` first and `ThrowForFailedBindings` second,
so a picture the file-access policy denied is `file-access-denied` and its bindings (only `svg-binding-unavailable`)
never hide it; `ThrowForUnresolved` itself also fails, after the pictures, on an `svg-binding-*` note of a nested SVG
file (which `LoadScopedSvg` returns as a note through the resolver), naming the nested file from the origin of the
note. The error is `svg-binding-failed` with a message that names the warning code, the element, and the value, and a
hint that without strict mode the numbers in the file are kept. Requirement:
`CanvasNetViewer-Imaging-SourceLoader-SvgBindings`.

#### SVG Authoring Hints

`LoadSvg` also sets `SvgLoadOptions.HintHandler` and `HintNotes` turns each `SvgHint` the library reports into an
`svg` warning with the hint code; an `svg-arrowhead-shape` message ends with `(see 'canvasnet help svg arrows')`. A
hint is never part of a strict check, so it never fails a load, even under `SourceOptions.Strict`: the picture was
drawn as written. `LoadScopedSvg` (a nested SVG file) sets no hint handler; only the file being rendered reports
hints. Requirement: `CanvasNetViewer-Imaging-SourceLoader-SvgArrowheadHint`.

#### SVG Unsupported Text

`LoadSvg` and `LoadScopedSvg` (a nested SVG file) both set `SvgLoadOptions.UnsupportedFeatureHandler`, and
`UnsupportedNotes` turns each `SvgUnsupportedFeature` into an `svg` note of severity `unsupported` with its code
(`svg-text-not-drawn` or `svg-text-unsupported`), so the CLI prints it as `Unsupported: <code>: <message>`. Under
`SourceOptions.Strict`, `ThrowForUnsupported` throws `unsupported-feature` for the first report ("'\<file>' uses an SVG
feature that is not supported (\<code>): \<message>", hint "Without strict mode the file is drawn as far as possible and
the feature is reported in the diagnostics."), after the picture and binding checks of `LoadSvg`; its inner exception is
an `UnsupportedImageFeatureException`, so the resolver of an embedding document reports a nested file's failure as an
unsupported image. Requirement: `CanvasNetViewer-Imaging-SourceLoader-SvgUnsupportedText`.

#### SVG Output

`SourceLoader.SvgOutput.cs` produces SVG text instead of pixels for the render operation's `.svg` output.
`CanWriteSvg(kind)` is true for `MathMl`, `Mermaid`, `PlantUml`, `VegaLite`, and `Svg`; `SvgOutputUnsupported(info)` is
the `unsupported-format` `ViewerException` of every other kind (its message names the kind and the hint says which
inputs and outputs work). `LoadSvgOutput(info, options)` applies the selection of the input, validates the options and
the probe policy exactly as `OpenPages` does, and then:

- **MathML** (`ExportMathMl`) opens the equation with `OpenMathMl`, re-measures it when the fragment names another
  display mode (carrying the new display and baseline into the facts of the result, as `MathMlPageSource` does), takes
  the same target size as `MathMlPageSource` (the natural size times the scale, or the box of the width and height),
  builds the render options with `CreateMathMlOptions` (the strictness, the limits, the handlers that turn the reports
  of the library into notes, and the background only when the options give one, so the picture is transparent by
  default), and calls `MathMlDocument.RenderSvg` (the internal export, the sized overload for a box) inside `Read`, so
  its failures map as for pixels (`mathml-error`, `budget-exceeded`, `unsupported-feature`). The operation is `render`
  with the size, the display, the background, and `format` = `svg`.
- **PlantUML** (`ExportPlantUml`) opens the diagram with `OpenPlantUml` (the file-access policy for its includes), takes
  the same target size as `PlantUmlPageSource` (the natural size times the scale, or the box of the width and height),
  builds the render options with `CreatePlantUmlOptions` (the strictness, the limits, the handlers that turn the reports
  of the library into notes, and the background of the options, which replaces the diagram's own; without one the
  diagram keeps its own background, as for pixels), and calls `PlantUmlDocument.RenderSvg` (the internal export, the
  sized overload for a box) inside `Read`, so its failures map as for pixels (`plantuml-error`, `budget-exceeded`,
  `unsupported-feature`); an argument failure of the library is a `plantuml-error` too. The operation is `render` with
  the size, the background, and `format` = `svg`. No surface is allocated, so no pixel budget is charged.
- **Mermaid** (`ExportMermaid`) refuses `SourceOptions.Positions` with a `usage-error` first (positions are positions in
  the pixels of a picture, which an SVG has not got), opens the diagram with `OpenMermaid`, re-measures it with the
  theme of the options when there is one (as `MermaidPageSource` does), takes the same target size as
  `MermaidPageSource` (the natural size times the scale, or the box of the width and height), builds the render options
  with `CreateMermaidOptions` (the theme, the strictness, the limits, the handlers that turn the reports of the library
  into notes, the background of the options, none by default so the picture is transparent as Mermaid's own SVG is, and
  the resolver of the `SvgImages` of the file for the pictures of the nodes), and calls `MermaidDocument.RenderSvg` (the
  internal export, the sized overload for a box) through `RenderDiagramCore`, so its failures map as for pixels
  (`mermaid-error`, `budget-exceeded`, `size-limit`, `unsupported-feature`); a failure of the picture resolver maps as
  for pixels (`SvgImages.Map`). Under `--strict` a picture that was not drawn is an error
  (`SvgImages.ThrowForUnresolved`). The operation is `render` with the size, the background, the theme, and `format` =
  `svg`, followed by one `embed` operation for each picture that was drawn, and the notes are those of the pixels (the
  library's duplicate `mermaid-image-unresolved` notes are dropped where the resolver reported the same link).
- **Vega-Lite** (`ExportVegaLite`) refuses `SourceOptions.Positions` with a `usage-error` first, opens the chart with
  `OpenVegaLite`, chooses the parameters with `SelectVegaLiteParameters` (shared with `VegaLitePageSource`; an unknown
  parameter is a `vega-lite-error`, or the warning `vl-param-unknown` for a fragment) and re-measures the chart with
  them when there are any, takes the same target size as `VegaLitePageSource`, builds the render options with
  `CreateVegaLiteOptions` (UTC, the bundled fonts, the strictness, the limits, the handlers that turn the reports into
  notes, the background of the options, none by default so the chart keeps its own, the scale of a chart drawn at its
  natural size, and the resolver of the `SvgImages` of the file for the pictures of the image marks), and calls
  `VegaLiteDocument.RenderSvg` (the internal export, the sized overload for a box) through `RenderChartCore`, so its
  failures map as for pixels (`vega-lite-error`, `file-access-denied`, `budget-exceeded`, `size-limit`,
  `unsupported-feature`); a failure of the picture resolver maps as for pixels (`SvgImages.Map`). Under `--strict` a
  picture that was not drawn is an error (`SvgImages.ThrowForUnresolved`). The operation is `render` with the size, the
  time zone, the background, the parameters, and `format` = `svg`, followed by one `embed` operation for each picture
  that was drawn, and the notes are those of the pixels (the library's duplicate `vl-mark-image-unresolved` notes are
  dropped where the resolver reported the same link).
- **SVG** (`RewriteSvg`) reads the file with the `SvgReader` of the Svg package (bounded by its load budgets; malformed
  markup is `corrupt-input` through `Read`) and writes the document with the `SvgWriter`. Each finding of the load
  (`SvgDiagnostic`: an unknown or unsupported element such as `foreignObject`, a script, metadata, or animation, foreign
  content, an invalid value, an unsupported link) is an `svg` note of severity `unsupported` with its `svg-*` code and
  line (and one `svg-more-findings` note when the reader capped the list); under `SourceOptions.Strict` the first
  finding is an `unsupported-feature` failure and nothing is written. `title` and `desc` are kept by the model and
  `style` is resolved into presentation attributes, so they are not findings. The operation is `sanitize`.

The result is an internal `SvgOutputPage(Svg, Width, Height, Info, Diagnostics, Operations)`. No surface is allocated,
so no pixel budget is charged. Requirement: `CanvasNetViewer-Imaging-SourceLoader-SvgOutput`.

#### Error Handling

`MapFailure` (through `Read`) maps these library exceptions (an explicit list, not a catch-all) to a `ViewerException`
with the file path in a one-line message, the cause attached, and the location and detail code of
`DescribeSourceFailure` (the SVG codec's `InvalidDataException` around an `XmlException` gets the line and column of the
XML error): `FileNotFoundException` and `DirectoryNotFoundException` to `input-not-found`; `UnauthorizedAccessException`
and any other `IOException` to `input-unreadable`; `UnsupportedImageFeatureException`,
`PptxUnsupportedFeatureException`, and `VsdxUnsupportedFeatureException` (each an `IOException`, so caught first) to
`unsupported-feature`, with the feature token in the message; and `InvalidDataException`, `XmlException`,
`EndOfStreamException`, and `FormatException` to `corrupt-input`. The SCAD library adds three:
`ScadUnsupportedFeatureException` (an `IOException`, so caught early, thrown in strict mode) to `unsupported-feature`
naming the feature and the position; `ScadSyntaxException` (a `FormatException`, so caught before it) to `scad-error`
("SCAD syntax error: file:line:column: ..."); and `ScadEvaluationException` (an `InvalidOperationException`) to
`budget-exceeded` when it reports a limit - the library words every limit as `(limit N)`, for example "Triangle limit
exceeded (limit 5)" or "Recursion too deep (limit 5000)", and reports a renderer budget failure with
`RenderBudgetExceededException` as the cause, which `MapScadEvaluation` recognizes - and otherwise to `scad-error` (a
failed `assert`, an include problem, and so on); a `ScadEvaluationException` whose inner exception is a
`FileReferenceException` of kind `AccessDenied` or `RealPathUnavailable` is `file-access-denied` (`IsFileAccessDenial`),
checked first. The hint of a triangle-limit failure names `ScadViewOptions.MaxTriangles` and the default; the other
limits cannot be raised and the hint says to simplify the model. No hint names an option of the command-line tool
(strict mode is "strict mode", a size is "a smaller scale, width, or height", a resolution "a whole number of dots per
inch"), because the same failure reaches a host through `CanvasNetViewer.Render`; the tool's `CommandRegistry` words the
hints in the terms of its options. A model longer than the library reads is an `InvalidDataException`, so
`corrupt-input`. The Vega-Lite library adds three, caught before the generic list (its unsupported-feature exception is
an `IOException` and its specification exception a `FormatException`): `VegaLiteUnsupportedFeatureException` (thrown in
strict mode) to `unsupported-feature` naming the feature and the position; `VegaLiteSpecException` (malformed JSON, a
property of the wrong type, plain Vega, nesting deeper than the parser limit, a string longer than the string limit, an
invalid axis or format) to `vega-lite-error` ("Vega-Lite specification error: file:line:column /pointer: ..."); and
`VegaLiteRenderException` (an `InvalidOperationException`: a local data file that is missing, not valid UTF-8, or not
valid JSON or delimited text, an undefined dataset name, a data limit, or a chart that cannot be laid out) to
`budget-exceeded` when it reports a limit and otherwise to `vega-lite-error` ("Vega-Lite render error: ..."), except
that a denial of the file-access policy (`IsFileAccessDenial`, checked first) is `file-access-denied` ("Vega-Lite data
file denied: ..."). The limits of the specification parser are deliberately `vega-lite-error`, as the nesting limit of
the SCAD parser is a `scad-error`: only the limits applied while the chart is laid out or drawn (data rows, data files,
data bytes, ticks, scene items, painted pixels, and so on) are `budget-exceeded`. The library names every limit in the
message, either as "the limit of N", as "the limit (MaxViews)", or with the name of the limit
("VegaLiteLimits.MaxSceneItems", "VegaLiteLimits.MaxPaintedPixels"), which `MapVegaLiteRender` recognizes; the library
gives no other way to tell a limit from another failure, so a test pins the texts by provoking real limit failures with
small limits. A chart longer than the library reads is an `InvalidDataException`, so `corrupt-input`, as for a model.
The Mermaid library adds three more, also caught before the generic list: `MermaidUnsupportedFeatureException` (an
`IOException`, thrown in strict mode) to `unsupported-feature` ("The Mermaid diagram uses a feature that is not
supported (feature): file:line:column: ...", with the hint of the library followed by "Without strict mode the feature
is left out and reported in the diagnostics."); `MermaidSyntaxException` (a `FormatException`: text that is not a valid
diagram, an unknown diagram keyword, a shape that does not exist, invalid YAML) and `MermaidRenderException` (a diagram
that cannot be laid out or drawn) to `MapMermaid`, which maps the stable code of the library: `mermaid-limit-exceeded`
(a limit on nodes, edges, nesting, label length, layout work, pictures, or painted pixels) is `budget-exceeded` ("The
Mermaid diagram exceeds a limit: ..."), and every other code is `mermaid-error` ("Mermaid syntax error: ..." or "Mermaid
render error: ..."), each keeping the hint of the library (the suggested fix, for example the nearest diagram keyword or
shape name). A message of the library starts with its location, and so with the file name; a message without a location
is prefixed with the quoted path and a colon (`Named`), so every message names the file. A diagram text longer than
`MermaidLimits.MaxTextSize` is an `InvalidDataException`, so `corrupt-input`. `RenderDiagram` maps an
`ArgumentOutOfRangeException` for the parameter `scale` of a render (the pictures of the nodes made the scaled diagram
larger than the largest image) to `size-limit` and any other `ArgumentException` of a render to `mermaid-error`
("Mermaid render error: ..."), and `MeasureDiagram` maps the measure as described under *Probe*; neither is ever a usage
error. The PlantUML library adds three more in the same place: `PlantUmlUnsupportedFeatureException` (an `IOException`,
strict mode) is `unsupported-feature` ("The PlantUML diagram uses a feature that is not supported (feature): ..."), and
`PlantUmlSyntaxException` (a `FormatException`: text that is not a valid diagram, an unknown `@start` tag, an include
that cannot be read) and `PlantUmlRenderException` (a diagram that cannot be laid out or drawn) go to `MapPlantUml`: an
include the file-access policy refused (the `FileReferenceException` inner exception, `IsFileAccessDenial`) is
`file-access-denied` ("PlantUML include denied: ..."), `plantuml-limit-exceeded` is `budget-exceeded`, and every other
code is `plantuml-error` ("PlantUML syntax error: ..." or "PlantUML render error: ..."), keeping the hint of the
library; a text longer than the text limit is an `InvalidDataException`, so `corrupt-input`. The MathML library adds
three more, before the general cases: `MathMlUnsupportedFeatureException` (an `IOException`, strict mode) is
`unsupported-feature` ("The MathML equation uses a feature that is not supported (feature): ..."), and
`MathMlSyntaxException` (a `FormatException`: text that is not well-formed or not MathML, a DTD, an unknown entity) and
`MathMlRenderException` (an equation that cannot be laid out or drawn) go to `MapMathMl`: `mathml-limit-exceeded` is
`budget-exceeded`, and every other code is `mathml-error` ("MathML syntax error: ..." or "MathML render error: ..."),
keeping the hint of the library; `DescribeSourceFailure` adds the line and column and the specific `mathml-*` code. An
`ArgumentException` of
the library is not on the allow-list of `Read`, because the library throws it for arguments that the caller chose; the
two places that call the library with arguments the tool chose handle it themselves: `RenderChart` maps any
`ArgumentException` of a render (the target size was validated by `ComputeTargetSize` before) to `vega-lite-error`
("Vega-Lite render error: ..."), and `MeasureChart` maps an `ArgumentOutOfRangeException` for the parameter `options`
(the library's check that the laid-out size is between 1 and 8192 pixels on a side) to `size-limit` with a hint and
every other `ArgumentException` to `vega-lite-error` ("Vega-Lite measure error: ..."). Neither is ever reported as a
usage error or as an unexpected exception. Every other exception - a null reference, an index out of range, an
out-of-memory failure - is a defect and propagates to the entry point, which reports it as an unexpected error and
re-throws it. The tests feed every supported format truncated and garbage files to prove that the allow-list covers the
failures the libraries actually raise (for the documents also every byte-prefix length of a sample, overwritten and
zeroed middles, a valid archive with a broken part, malformed PDF content, and an unsupported PDF encryption handler;
for a chart a cut after every kind of damage of the shared sweep (the garbage and truncated files of a chart are
`vega-lite-error`, and a cut that leaves valid JSON may still load); for diagrams a cut after every character of a
diagram with frontmatter, an accessible title, a subgraph, and a class (the first cut is the empty file) (each a
`mermaid-error`, `corrupt-input`, or a shorter diagram that still loads; the garbage file of the shared sweep is a
`mermaid-error`); for models a cut after every seventh character of a model with several kinds of statement, garbage of
several sizes, and some forty stress models - huge numbers, degenerate or empty shapes, unsupported constructs, runaway
recursion and loops, bad arguments, a deep nest of parentheses, and unusual text); a gap found that way is closed by
extending the list, and none was found for any format. Size problems are `size-limit`; a page that does not exist is
`page-out-of-range`. A source kind that the loader has no case for - which cannot happen while every kind of
`SourceKind` is handled - is an `InvalidOperationException`, a defect, not a `ViewerException`. Null arguments throw
`ArgumentNullException`. A position selector that matched nothing is the warning `positions-unmatched`, and in
strict mode the `ViewerException` `positions-unmatched` (see *Feature positions*); an exception of the libraries'
position handler cannot occur, because the handler only offers the position to the collector.

#### Dependencies

- **ViewerException** and **ErrorCodes** - the expected-error contract.
- **CanvasNet core library** - `Surface`, `Rgba32`, the PNG, JPEG, BMP, TIFF, GIF, and JPEG 2000 codecs, and
  `ImageFormats.Detect` (the shared signature recognizer behind `DetectSignature`).
- **CanvasNet SVG system** - `SvgCodec` renders SVG and reports its intrinsic size; `SvgLoadOptions.ImageResolver` is
  the hook through which an SVG file embeds other files.
- **CanvasNet Viewer system** - `CanvasNetViewer.CreateImageResolver` creates the image resolver of an SVG render, and
  `CanvasNetViewer.Extensions` is the list of the types an `image` may link. The core `ImageSources` subsystem supplies
  the resolver, its diagnostics, the embedded images, and `ImageSourceException`.
- **CanvasNet PDF, PPTX, and VSDX systems** - `PdfDocument`, `PptxDocument`, and `VsdxDocument` list and render the
  pages of a document, and report the features they cannot draw.
- **CanvasNet SCAD and Render3D systems** - `ScadDocument` parses and draws a model, and
  `ScadRenderOptions.ResolvedViewHandler` with `ScadResolvedView` tells the loader which view it used; `Camera`,
  `CameraProjection`, and
  `SceneRenderOptions` give the camera convention, the projection, and the background and default colors.
- **CanvasNet Vega-Lite system** - `VegaLiteDocument` parses, measures, and draws a chart, with the render options,
  the diagnostics, and the exceptions that the loader maps.
- **CanvasNet Mermaid system** - `MermaidDocument` parses, measures, and draws a diagram, with `MermaidOpenOptions`,
  `MermaidRenderOptions` (and its `ThemeNames`), `MermaidLimits`, the warnings and unsupported features, the stable
  `MermaidDiagnosticCodes`, and the exceptions that the loader maps; `MermaidImageSource` names the theme fragment
  parameter and the generic warning code.
- **CanvasNet PlantUML system** - `PlantUmlDocument` parses (with its includes), measures, and draws a diagram, with
  `PlantUmlOpenOptions`, `PlantUmlRenderOptions`, `PlantUmlLimits`, the warnings and unsupported features, the stable
  `PlantUmlDiagnosticCodes`, and the exceptions that the loader maps; `PlantUmlImageSource` names the generic warning
  code.
- **CanvasNet MathML system** - `MathMlDocument` parses, measures, and draws an equation, with `MathMlOpenOptions`,
  `MathMlRenderOptions`, `MathMlDisplay`, `MathMlLimits`, `MathMlSize`, the warnings and unsupported features, the
  stable `MathMlDiagnosticCodes`, and the exceptions that the loader maps; `MathMlImageSource` names the generic warning
  code and the `display` fragment parameter.
- **CanvasNet core `Positions` subsystem** - `PositionSelection`, `PositionCollector`, `PositionSelector`, and
  `ImagePosition` for the feature positions of a diagram or a chart.

#### Callers

- **ImageRenderer**, **ImageInspector**, **ImageComparer**, and **MontageBuilder** - probe (or take the probed facts),
  load, and report the operations.
- **SvgFlattener** - draws the links of an SVG drawing with `SvgImages` (the resolver of render, its notes, the
  `--strict` policy, the error mapping, and `KindOfName`, which is `internal` for this use), and validates the scale
  with `FindOptionProblem`.
- **DiscoveryCommands** (of the tool) - the `info` command probes.
- **Library users** - call `Probe`, `Load`, and `OpenPages` directly.
- **ImageWriter** - uses the core `Surface.FlattenOver` and `Surface.HasTransparency` for JPEG output.
- **ContactSheet** and the compare operation - use `BoxOptions` and the core `Surface.FitInto` to load images into
  one size.

#### Rendering From Memory (SourceLoader.Picture.cs)

`SourceInput.FromResources(content, name, resources, referrer)` is the input of a source whose own references are read
through a FileScope resolver: `Resources` and `Referrer` replace `Directory` (null) and the file-access policy (the
default, so `RequireProbePolicy` still compares the same instance) at the three open sites that read files (`OpenScad`,
`OpenVegaLite`, `OpenPlantUml`); the pictures a diagram or a drawing links go through the scoped resolver of the render
(`LoadContext.UseScopedResolver`). `InputSelection.Create(fragmentText, path, text, info)` is the core of
`Create(InputReference, SourceInfo)` and serves both. `ResolvePictureSettings` maps the attributes and the brace
fragment of a caller (`ViewerRenderOptions`) onto typed options and the text of a fragment, and `RenderVectorFromMemory`
renders a Mermaid, PlantUML, Vega-Lite or MathML source to SVG: open the source (`OpenInput`), read the fragment against
its facts, re-probe an equation in the display mode the fragment names, check the page, and call `LoadSvgOutput` with
the scoped resolver. `ReprobeMathMl` takes the input and the limits so that it also serves a source in memory.

`RenderCompositionFromMemory` is the same for an SVG drawing: it probes the drawing and reads its fragment against the
facts, then calls `SvgFlattener.FlattenInMemory` (see the design of `SvgFlattener`) and returns the text, the natural
size and the notes. The extension `.vsdm`, the macro-enabled Visio package, is an alias of `.vsdx` in `ExtensionKinds`
(the content of a package is told apart by its entries, which are the same, so a file is detected whatever its name);
the claims of `VsdxImageSource` and the `formats` command list it with `.vsdx`.
