## PandocFilter

### Verification Approach

The `PandocFilter` subsystem is verified at two tiers. The unit tests of `PandocAst`, `FilterPaths`,
`PictureAttributes`, `DependencyHasher`, `FilterSettings`, `PictureCache`, `PandocFilterEngine`, and `PandocFilterShim`
(see the unit verification designs under `pandoc-filter/`) verify each unit in isolation; the engine is tested there
with a stub drawer. The subsystem tests in `PandocFilterSubsystemTests.cs` run the real engine with the real
`ToolPictureDrawer`, so every picture is drawn by the `render` and `flatten` commands and the libraries of the tool, in
a temporary document tree built by the `FilterTree` helper of `FilterTestSupport.cs` (a guide folder as the resource
path, the shim's path in `docs/filters`, and the cache in `docs/generated/canvasnet`), with Pandoc documents built by
the `PandocDoc` helper as `pandoc -t json` writes them. Nothing is mocked at the subsystem boundary except the
environment, which is a dictionary of the test. The Lua shim running inside real Pandoc is verified end to end by
`docs/filters/test-canvasnet.ps1` (see *PandocFilterShim*).

### Test Environment

N/A - standard test environment. The fixtures `cube.scad`, `baskets.vl.json`, `mermaid/flow.mmd`, and
`mathml/quadratic.mml` of the shared test support are copied into the temporary tree.

### Acceptance Criteria

- All subsystem tests pass with zero failures.
- A model, a chart, a diagram, a composite drawing, and a captioned diagram block are drawn into the cache and the
  document points at them; one job and four jobs give the same document and the same cache files.
- An unchanged document draws nothing on the second run, and a changed include draws its picture again.
- A `.mml` picture and a captioned `mathml` block are drawn at scale 2, the block becomes a figure, and both show at
  the natural width of the equation in em; the same picture in a sentence is also set inline on the text's baseline.
- A captioned `vega-lite` block becomes a figure, a `{.openscad .draw}` block a picture of the size asked for, and a
  plain `openscad` block stays code, with nothing reported and nothing drawn on a second run.
- A mistake in a picture stops the run with `pandoc-filter-error` and a message that names the picture; a picture the
  filter does not handle is left alone.
- A restrictive file-access mode denies a picture outside its folders with `file-access-denied`.
- The shim the tool writes speaks a protocol the tool accepts.

### Test Scenarios

**PandocFilter_Run_RealPictures_DrawnTheSameWithOneOrFourJobs**: a document with an OpenSCAD model (`size=32x24`), a
Vega-Lite chart, a Mermaid picture with `theme=forest`, an SVG drawing that links the diagram, and a captioned Mermaid
code block is run with one job and, over an empty cache, with four; both give the same document and cache files and no
warnings, five pictures are in the document, the chart is a PNG and the drawing a flattened SVG in the cache, the model
is 32x24 pixels, and the block became a `Figure`.

**PandocFilter_Run_UnchangedAndChangedSources_DrawOnlyWhatChanged**: a model that includes a second file is drawn once,
a second run draws nothing and gives the same document, and after the included file changes a third run draws once more
and points at a new picture, leaving two pictures in the cache.

**PandocFilter_Run_SvgLinkingLocalPhotos_CopyHasNoRelativeLinks** (the reported case): with the real drawer, a drawing
with the text `Board` and two PNG photos linked by relative paths in a subfolder points at
`../docs/generated/canvasnet/board-<40 hex>.svg`, whose text keeps the `text` element and holds each photo's bytes as a
`data:image/png` link, with no `href` left that is not a `data:` URI, and the run returns no warning.

**PandocFilter_Run_FramedFigureWithDiagrams_CopyKeepsDiagramsAsVector**: with the real drawer, a framed figure (a frame,
a callout line and its text, and a linked Mermaid and PlantUML diagram) points at a copy whose diagrams are vector
graphics spliced into it: it holds the callout's text and the diagrams' labels as `text` elements and paths, has no PNG
data URI, and the run returns no warning.

**PandocFilter_Run_SvgLinkedPngChanged_DrawsANewCopy**: with the real drawer, a drawing that links a PNG photo is
flattened, the photo is rewritten in another color, and a second run flattens again into a new copy that holds the new
photo's bytes.

**PandocFilter_Run_PlantUmlPictureAndBlock_DrawnAndRedrawnWhenAnIncludeChanges**: with the real drawer, a `.puml`
picture whose participants come from an `!include` file, a captioned `plantuml` block without `@startuml`, and a
`plantuml` legacy activity block are drawn three times (the legacy activity diagram is left as written with the one
warning
`plantuml block (@startuml): ... it is left as written and not drawn`, and the blocks become a `Figure` and stay a
`CodeBlock`); a second run draws nothing and gives the same document; after the included file changes, a third run
draws the picture once more with a new name while the block keeps its picture.

**PandocFilter_Run_MathMlBlockWithCaption_BecomesAFigure**: with the real drawer, the quadratic formula as a `.mml`
picture alone, as a captioned `mathml` block (`fig-roots`), and as a picture in the sentence `Roots <equation>` gives no
warning, a `Para`, a `Figure` with the identifier `fig-roots`, and a `Para`; the attribute `width` of the probe's
natural width in em (`<w/16>em`) on the three pictures, and on the sentence's picture also
`style=display:inline;margin:0;vertical-align:-<depth/16>em` before the width; and two PNG pictures in the cache, each
twice the natural size rounded out at that scale (at most 2 pixels smaller).

**PandocFilter_Run_VegaLiteAndOpenScadBlocks_DrawnWithTheirAttributes**: with the real drawer, a captioned `vega-lite`
block with a parameter (`param-cutoff=4`), a `{.openscad .draw}` block with `view=iso` and `size=32x24`, and a plain
`openscad` block give no warning and the blocks `Figure`, `Para`, and `CodeBlock`; the model is a 32x24 PNG
`scad-<key>.png` and the chart a `vegalite-<key>.png` in the cache; two pictures are drawn, a second run draws nothing,
and both runs give the same document.

**PandocFilter_Run_ChartFieldWithoutType_GivesNoWarning**: with the real drawer, the chart of issue #165 (a field
without a type, which the tool reports as the informational note `vega-lite-info`) is drawn into the cache and the run
returns no warning, so a build that treats Pandoc warnings as errors does not fail for a note.

**PandocFilter_Run_PictureMistakes_StopTheRunNamingThePicture**: a model with `view=sideways` fails with
`pandoc-filter-error` and a message that starts with `'cube.scad' has view=sideways`; a diagram that is not in the
resource path fails with `cannot find 'gone.mmd' in the document's resource path`; a PNG picture is left unchanged and
nothing is written to the cache.

**PandocFilter_Run_OversizedMermaidBlock_SuggestsTheScaleAttribute**: with the real drawer, a Mermaid block of a
151-node chain (`flowchart LR`) fails with `size-limit`, a message that starts with `drawing 'mermaid block (flowchart
LR)' failed: ` and gives the laid-out size, `larger than the maximum of 8192 pixels per side; a scale of <fit> or less
fits.`, and the hint `(Set the block's scale attribute to <fit> or less, for example {.mermaid scale=<fit>}.)`; the
same block with `scale=<fit>` is drawn.

**PandocFilter_Run_FileAccessVariables_ConfineWhatAPictureReads**: a diagram whose node shows a picture in the folder
above the guide fails with `file-access-denied` and `drawing 'flow.mmd' failed: ...` under `CANVASNET_FILE_ACCESS=roots`
with `CANVASNET_ROOTS` set to the guide folder, and is drawn without warnings when `CANVASNET_ROOTS` is the folder
above.

**PandocFilter_Shim_WrittenShimSpeaksTheProtocolTheToolAccepts**: the shim written by `PandocFilterShim.Write` passes
`--protocol` with its `PROTOCOL`, the tool accepts that protocol, and the protocol before it is a `usage-error` whose
hint is `Write the shim again: dotnet canvasnet pandoc-filter --write-shim <path>` for the path of the shim.
