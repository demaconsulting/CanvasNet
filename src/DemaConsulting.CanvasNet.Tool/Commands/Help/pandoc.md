---
title: The Pandoc filter (pandoc-filter)
summary: Pictures in Pandoc documents (docs/filters/canvasnet.lua).
tags:
  - hosting
  - composition
  - file-access
aliases:
  - filter
see-also:
  - files
  - mermaid
  - plantuml
  - mathml
  - vega-lite
  - scad
  - svg
examples:
  - name: write-shim
    kind: command
    language: shell
    content: 'canvasnet pandoc-filter --write-shim docs/filters/canvasnet.lua'
    description: Write the Lua shim, then list it under filters in the Pandoc defaults file.
  - name: run
    kind: command
    language: shell
    content: 'canvasnet pandoc-filter --protocol 1 --filter-path docs/filters/canvasnet.lua --format html5 --input doc.json -o out.json'
    description: Run the filter without Pandoc on a document written by pandoc -t json.
---

The pictures of a Pandoc document are drawn by the canvasnet tool through the
Lua shim docs/filters/canvasnet.lua, which sends the whole document to
`canvasnet pandoc-filter` once and applies what comes back.

## Setup

- `shim`: Pin DemaConsulting.CanvasNet.Tool in .config/dotnet-tools.json, run
  'dotnet canvasnet pandoc-filter --write-shim docs/filters/canvasnet.lua', and
  list the file under filters in the Pandoc defaults file. Write it again after
  each update of the tool: the shim lists what that tool draws (see fast path),
  so an old shim keeps working but may start the tool when it is not needed or
  miss a newer format: a document whose only pictures are of such a format
  (mathml, vega-lite, or openscad .draw blocks) never starts the tool.
- `fast path`: The shim starts the tool only for a code block of class mermaid,
  plantuml, mathml, vega-lite, vegalite, or openscad with draw (exact), or a
  local picture whose name ends in .svg, .vl.json, .vl, .scad, .vsdx, .vsdm,
  .pptx, .pdf, .mmd, .mermaid, .puml, .plantuml, .pu, or .mml in any letter case
  (a name with a #fragment or ?query does not).
  Any other document is left as it is without starting the tool, so code-only
  documents build without it.
- `pictures`: A picture of a .scad model, a .vl.json or .vl chart, a .vsdx (or
  .vsdm), .pptx, or .pdf page, a .mmd or .mermaid diagram, a .puml,
  .plantuml, or .pu
  diagram, or a .mml equation is drawn as a PNG picture, for example
  ![Part](part.scad){view=iso}. An .svg drawing that links a local file gets
  a self-contained copy (photos and .svg files embedded). Other pictures are
  left alone.

## Attributes

- `size`: WIDTHxHEIGHT in pixels, each 1 to 8192 (not for .svg). A model is
  1600x1200 unless size or scale is given.
- `scale`: A number from 0.001 up to 8192, not together with size. For .svg it
  sizes the pictures that replace the links. An equation is drawn at scale 2
  unless size or scale is given.
- `background`: #RRGGBB, #RRGGBBAA, a color name, or transparent (not for .svg).
  A model is white unless one is given.
- `page, dpi`: .vsdx, .pptx, and .pdf: the page counted from 1 (default 1), and
  the resolution above 0 up to 2400 (a whole number for .vsdx).
- `view, azimuth, elevation, projection`: .scad: iso, front, back, left, right,
  top, or bottom; degrees about the Z axis; degrees from -90 to 90; ortho or
  perspective.
- `define-NAME`: .scad: sets a variable of the model.
- `param-NAME`: .vl.json and .vl: sets a parameter of the chart.
- `theme`: .mmd and .mermaid: default, base, dark, forest, or neutral.
- `others`: Every other attribute (width, an id, a class) stays on the picture.
  An attribute of another input type is an error, not ignored.

## Code blocks

- `code block`: A fenced code block of class mermaid is drawn like a .mmd
  picture, one of class plantuml like a .puml picture (@startuml is optional),
  mathml like a .mml picture, and vega-lite or vegalite like a .vl.json chart.
  An openscad block stays code unless it also has the class draw:
  {.openscad .draw view=iso} is drawn like a .scad model. With caption="..." it
  becomes a figure whose caption is read as Markdown and which takes the id;
  otherwise a paragraph holds the picture.
- `not drawn`: A diagram type the tool does not draw
  (mermaid-diagram-unsupported, plantuml-diagram-unsupported) is left as
  written, with a warning.
- `natural width`: A .mml picture or mathml block without a size, width, or
  height (attribute or style) gets width="Nem" (natural width / 16 px): text
  size. In a sentence a style also sets it on the baseline; the author's wins.
- `LaTeX math`: $...$ and $$...$$ become equation pictures like a mathml
  block (Pandoc writes the MathML). On by default, so a document with math is
  now drawn; set canvasnet-math: false in the metadata to leave math to Pandoc.
- `includes`: A changed !include file draws its .puml picture again. A code
  block has no folder: a plantuml block finds no relative include, and a
  vega-lite block naming a local file or an openscad block with include or use
  stops the build; link a picture.

## Cache

- `folder`: The pictures are written to generated/canvasnet beside the folder
  of the shim, named by a SHA-1 of the source, every file it reads or links
  (missing ones too), the attributes, the tool, and the file-access arguments,
  so a changed file draws it again and an unchanged one is never drawn twice.
- `markers`: A diagram left as written and a drawing with nothing to flatten
  leave a marker, and an .svg copy its warnings (a missing photo, say), so
  later builds repeat them without drawing again.

## Variables

- `CANVASNET_TOOL`: The command instead of dotnet canvasnet, for example dotnet
  path/DemaConsulting.CanvasNet.Tool.dll. White space separates, double quotes
  group, and there are no escapes.
- `CANVASNET_FILE_ACCESS`: roots, no-symlinks, or roots,no-symlinks; a picture
  the mode denies stops the build. The files a picture references are read
  for its cache name under the same mode, so a file the mode denies (a link
  included) is never read. See [[files]].
- `CANVASNET_ROOTS`: Folders separated like PATH, each passed as --allow-root.
- `CANVASNET_JOBS`: How many pictures are drawn at once, 1 to 64 (default: the
  number of processors, at most 4). --jobs wins over it.

## Errors

- `pandoc-filter-error`: An attribute, a source that is not in the resource
  path, a limit (64 levels, 512 files), a variable, or the cache. The build
  stops with the message, which names the picture.
- `usage-error`: The shim speaks a protocol this tool does not. Write the shim
  again with --write-shim, or update the tool.
- `drawing failed`: A picture the tool cannot draw stops the build with the
  code and the message of the tool.
- `size-limit`: A picture larger than 8192 pixels on a side stops the build
  with its laid-out size, the limit, and the scale that fits, with a hint
  such as {.mermaid scale=0.56}.

## Reserved names

- `canvasnet-warnings`: The metadata key the warnings come back in.
- `canvasnet-markdown`: The class of the placeholder span of a caption.
