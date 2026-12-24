---
title: Rendering from memory
summary: Render bytes and a logical location through a resolver.
tags:
  - hosting
  - file-access
aliases:
  - in-memory
  - resolver
  - render-picture
see-also:
  - files
  - svg/fragments
  - svg/flatten
  - svg/composition
  - limits
examples:
  - name: figure
    kind: snippet
    language: xml
    file: memory.svg
    description: 'A drawing that a host renders from memory: its two links are read through the resolver and spliced in as vector graphics (a snippet: it needs those files, so it is not rendered alone).'
---

A host that holds its documents in memory renders them without a file system:
`CanvasNetViewer.RenderPicture` takes the bytes of a source and the logical
location it has in the document, and returns SVG text for a source that is
vector and pixels for every other. Every file the source names itself is read
through a FileScope resolver that the host chooses, so the host decides what
may be read.

## Entry points

- `RenderPicture`: Renders any format and returns a `ViewerPicture`:
  `Kind` is `Vector` (a Mermaid diagram, a PlantUML diagram, a Vega-Lite chart,
  a MathML equation, or an SVG drawing; `Svg` holds deterministic text with its
  text kept as text) or `Pixels` (a PDF page, a slide, a Visio page, an OpenSCAD
  model, or a raster; `Surface` holds them). The kind follows the format, never
  the options. `Width` and `Height` equal what `Render` gives for the same
  options.
- `RenderSvg`: The vector formats only, as `ViewerSvg` (the text, the size, the
  format, and the notes); any other format is unsupported-format.
- `Render`: The same stream and location, always as pixels (`ViewerImage`).

## Inputs

- `location`: A `ContentLocation` such as docs/figures/flow.mmd. Its extension
  chooses the format (the content is not sniffed), its path names the file in
  every message, and its folder is where the links of the file start. A file
  name that is not a valid location names the file and gives it the root.
- `Resources`: The `IResourceResolver` that reads the links of the file: the
  pictures of a drawing, an include of a model or a diagram, the data of a
  chart. Without it every link is a miss and the file system is never read. A
  `Scope.Contained` confines the reads to folders (`LinkMode.Within` follows a
  link whose target is inside, `LinkMode.Block` refuses every link);
  `MemoryResources` serves bytes the host holds. `Folder` and `FileAccess`
  cannot be combined with it.
- `Fragment`: The text after the hash of a link (page=2, slide=3, view=front,
  theme=dark, param.goal=180), or the Pandoc attribute form in braces
  ({page=2 view=front define-width=20}). See [[svg/fragments]].
- `Attributes`: The attributes of a picture in a Markdown document, already
  split into pairs: page, slide, dpi, view, azimuth, elevation, projection,
  theme, display, scale, size, background, define-NAME, and param-NAME. The
  host maps its own attribute syntax onto these pairs.
- `precedence`: The typed options come first, then `Attributes`, then
  `Fragment`; the last one that names a choice wins.
- `RasterScale`: How sharp the pictures that stay pixels are drawn inside a
  vector result, as a factor of their placement (1 by default).

## An SVG drawing

- `flattened`: An SVG drawing is flattened in memory: each image link is read
  through `Resources` relative to the file that holds it (a nested drawing
  relative to itself), a diagram, a chart, an equation, or another drawing is
  spliced in as vector graphics, and a document page, a model, or a raster is
  embedded as a PNG picture. The result is one vector picture that needs no
  other file; a link the resolver refuses or lacks stays as written and is a
  note. See [[svg/flatten]].
- `size`: The text has the size of the pixel render of the same options: the
  natural size without a size, a scale, or one dimension, otherwise the scaled
  size, the aspect-preserving size, or the box. The `viewBox` maps the drawing
  into it, `Width` and `Height` are that size, and the background applies to
  the pixels of `Render`, not to the SVG text.

## Safety

- `bounds`: The bytes of the stream are limited to 16 MiB before they are
  parsed, and the limits of the options (`MermaidLimits`, `VegaLiteLimits`, and
  the others) apply to every diagram and chart a drawing links. See
  [[limits]].
- `refusals`: A reference outside the roots and a rooted path are refused by
  the resolver: image-access-denied for a picture, file-access-denied for an
  include or a data file. A remote URL, a network path, and a file URI with a
  host are never loaded and are not a decision of the policy: the warning
  svg-image-unresolved for a picture. Under strict mode each is an error, and
  nothing behind it is read. See [[files]].
- `repeatable`: The same bytes and options give the same text and the same
  pixels, whatever the machine, the current directory, or the time, and from
  several threads.
