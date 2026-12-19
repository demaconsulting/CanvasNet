### MontageBuilder

![Imaging Structure](ImagingView.svg)

#### Purpose

`MontageBuilder` is the montage operation of the library: it composes images, and pages of documents, into one contact
sheet. Its single responsibility is the order of the plan, the one-at-a-time loading, and the all-or-nothing write; the
geometry and the pixels of the sheet are those of `ContactSheet`, the loading is `SourceLoader`, the writing
`ImageWriter`. It is the library form of the `montage` command of the `canvasnet` tool. The unit is the static partial
class `MontageBuilder` (`MontageBuilder.cs`, the plan, the pixel sheet, and the records; `MontageBuilder.Svg.cs`, the
SVG sheet) with the request and result records.

#### Data Model

**MontageRequest** (record): the required `Output` (positional) and the `init` properties `Page` (of each document,
counted from 1; `null` for the first), `AllPages` (off), `Dpi` (none), `Scad` (`ScadViewOptions?`; none), `Strict`
(off), `FileAccess` (the `FileAccessPolicy` of the files every cell's input reads beside it, passed to each cell as
`SourceOptions.FileAccess`; `FileAccessPolicy.AllowAll` by default, `null` refused with `ArgumentNullException`),
`AutoOrient` (on), `Sheet` (the `SheetOptions`; default), `Write` (`WriteOptions.Default`), and `MaxOutputBytes` (the
largest size of an SVG sheet; `MaxSvgBytes`, 64 MiB, which is the default of `FlattenRequest`; more than zero, else
`ArgumentOutOfRangeException`; it does not apply to pixels).

**MontageCell** (record): `Index` and `InputIndex` (positions in a list, from 0), `Info`, `Page` (from 1), `X` and `Y`
(of the cell's image area), `LoadedWidth` and `LoadedHeight`, `Label`, `Diagnostics`, `Echo`, and the `init` property
`Mode` (`raster` by default, the names of `FlattenedImage.Mode`: `vector` for a cell that is the SVG of its input in an
SVG sheet, `raster` for every cell of a sheet of pixels and for a PNG cell of an SVG sheet). **MontageResult**
(record): `Layout` (the `SheetLayout`), `Written` (the `WriteResult`), and `Cells`.

#### Key Methods

**Execute(infos, request)**: refuses an empty list as a defect of the caller, and a request with a missing member
(`Output`, `Sheet`, or `Write`) or a missing input in the list as `ArgumentNullException`. It plans one cell for each
input (with every page, one for each page of a document), calculates the layout with `ContactSheet.CalculateLayout` (a
sheet larger than the maximum is `size-limit`, found before any input is decoded), resolves the output format (the
format of the write options when set, else the extension of the output) and checks the output against every input
(`same-input-output`, `output-exists`). A format that cannot be told is a `usage-error` (`ImageWriter.ResolveFormat`);
SVG selects the SVG sheet below. It then opens each input in turn, loads its page into a cell at the cell size (a vector
input rendered at that size, a raster input fitted), adds it to the sheet with the label (the file name, and `p` and the
page number for a document page, when labels are on), and disposes it before the next, so the memory in use is the sheet
and one input. The finished sheet is staged and published with `ImageWriter`.

**SVG sheet** (`ExecuteSvg`, `MontageBuilder.Svg.cs`): when the format is SVG the same plan and the same layout (the
cell origins are those of `SheetLayout.CellOrigin`, so the cell rectangles are equal to those of the pixel sheet) are
written as one SVG through the public document model of the Svg package and `SvgDocument.Save`: a root of the layout
size with a matching `viewBox`, a `rect` of the background, and for each cell its picture and, with labels, its label.
Each input is opened once, and only when one of its cells needs pixels.

- *Vector cells.* For a MathML equation, a Mermaid or PlantUML diagram, or a Vega-Lite chart
  (`SourceLoader.CanWriteSvg`) `TryPicture` calls `SourceLoader.LoadSvgOutput` with the options the pixels of the cell
  would be drawn with (`BoxOptions`, so the same box, the sheet background, and the fragment of the input) and checks
  the model with `SvgPictureSplicer.Validate`. For an SVG file it calls `SvgFlattener.FlattenFile`, the flatten of a
  self-contained copy (its local links are embedded, the pictures it links that only CanvasNet draws are spliced), makes
  the file fill the box by its own `viewBox` and `preserveAspectRatio` as its pixels do (`FitRootToBox`: the root
  becomes the size of the cell, with the natural size as the `viewBox` when it has none), and checks that nothing it
  refers to is outside the document (`SvgPictureSplicer.Validate`: `CheckSelfContained`). `SvgSheet.TrySplice` then
  places the picture in the image area of the cell with `SvgPictureSplicer.Splice`, as an `image` element with
  `preserveAspectRatio` `xMidYMid meet` (for `Contain`) or `none` (`Stretch`) and the box of the cell would place it:
  the ids of the picture and every reference to one are prefixed `cell{n}-` (so two copies of one diagram never share an
  id), the picture is clipped to what it shows in its cell, and the sheet cannot restyle it. The cell is `vector`.
- *Raster cells.* Every other input, and a picture that cannot be spliced, is the pixels of the cell of the pixel sheet,
  `ContactSheet.FitCell` (the same fit, filter, and flattening over the background), as a PNG `image` element of the
  size of the cell with a `data:image/png;base64` link: its device resolution is the one of the pixel sheet. A picture
  is not spliced when its SVG has no usable size, refers to something outside itself, or would nest the sheet deeper
  than `SvgLimits.MaxDepth` or give it more than `SvgLimits.MaxElements` elements; the cell is then `raster` and has the
  warning `svg-montage-vector-fallback` (`MontageBuilder.VectorFallbackCode`) with the reason. A document page, a raster
  image, and an OpenSCAD model are always `raster`.
- *Labels.* `ContactSheet.PlaceLabel` (shared with the pixel sheet's `DrawLabel`) gives the text cut to the cell, the
  center, the baseline, and the color; the label is a `text` with `text-anchor` `middle`, the font size 14, and the
  family chain `Liberation Sans, Arial, Helvetica, sans-serif` (the one the diagram producers write), `xml:space`
  `preserve`, and the characters XML cannot carry replaced by U+FFFD; the SVG writer escapes the rest. Every cell also
  has its full label as a `title`.
- *Limits.* The size of the sheet is charged as it grows, in the two parts the SVG reader charges separately (the bytes
  of the SVG of each spliced picture, less the characters of the data URIs it holds, which `SvgPictureSplicer.Measure`
  counts; and the length of the data URI of each PNG and of each embedded picture), against `MaxOutputBytes` in all, the
  5,000,000 characters of the reader's document budget for the part that is not image data, and the 64 MiB of characters
  of its image-data budget (`SvgReadBudget`); the written text is checked again with the model's exact count (its
  characters, and the characters of its data URI links, as the reader counts them), so every sheet that is written is
  readable. Over a limit is `size-limit` and nothing is written. The elements and the depth are counted from the
  `SvgPictureSplicer.Measure` of each picture, and every cell, vector or raster, is checked against the element budget
  (`SvgLimits.MaxElements`, lowered by the internal `MontageRequest.MaxElements` in tests) before it is added: a vector
  picture that does not fit falls back to a PNG picture, and a PNG picture that does not fit is `size-limit`, so a
  written sheet can always be read back. The options that only concern pixels are honored for the PNG cells (`--filter`,
  `--dpi`, `--page`, `--no-auto-orient`, the model options) and ignored for the vector ones, which have no pixels;
  `--quality` is for JPEG only. Every option of the sheet is represented.

**Input fragment.** `PlanCells` makes a page that the `SourceInfo.Selection` of an input names the one cell of that
input, whatever `Page` and `AllPages` of the request say (the page is checked there); the other parts of the selection
(variables, view, chart parameters) are applied by `SourceLoader.OpenPages` when the input is opened, so one file named
several times is several cells. `CreateLabel` writes the file name, `#` and the fragment of the selection, and the
`p<page>` suffix only for a page of a document that the fragment does not name, so the cells of one file are
told apart on the sheet (the label strip cuts a text that is wider than the cell, with an ellipsis).

#### Error Handling

`ViewerException` with `page-out-of-range`, `size-limit` (the layout, or the size of an SVG sheet), `usage-error` (the
output format), `same-input-output`, `output-exists`, `output-write-failed`, `corrupt-input` (a sheet that cannot be
written as SVG), and the codes of `SourceLoader`. A null argument, a request with a missing
member, a
missing input in the list, an empty list of inputs, or a `MaxOutputBytes` that is not more than zero is a
defect. Any other exception propagates; the sheet and the staged file are disposed on every path.

#### Dependencies

- **ContactSheet** - the layout and the composition (`CalculateLayout`, `FitCell`, `PlaceLabel`).
- **SourceLoader** - `OpenPages`, `BoxOptions`, `CheckPage`, `CanWriteSvg`, and `LoadSvgOutput`.
- **ImageWriter** - the format, the checks, and the write (`StageSvg` for an SVG sheet).
- **SvgFlattener** - the splicer (`SvgPictureSplicer`) and `FlattenFile`, the self-contained flatten of an SVG file.
- **Svg package** (the public document model and `SvgDocument.Save`, plus the side table through friend access) - the
  model of the sheet and its writing; the sheet carries over the notes of the pictures it holds.
- **ViewerException** and **ErrorCodes** - the expected-error contract.
- **CanvasNet core library** - `Surface`, `Rgba32`, and `PngCodec`.

#### Callers

- **MontageCommand** (of the tool) - for `montage`.
- **Library users** - build a contact sheet of files of any supported kind.
