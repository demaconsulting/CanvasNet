---
title: Flattening for other SVG readers
summary: Flattening - a copy of a drawing that browsers and other SVG readers can show.
tags:
  - svg
  - composition
  - hosting
see-also:
  - svg/embedding
  - svg/bindings
  - svg/diagnostics
---

A browser or WeasyPrint cannot draw a linked `.mmd`, `.puml`, `.mml`, `.scad`,
`.vl.json`, or document page. Flattening (`SvgFlattener.Execute` of the Imaging
namespace) writes a copy of the drawing that replaces each such link with the
picture: a diagram or an equation as vector graphics spliced into the drawing,
anything else as a PNG drawn at its placement.

## Reference

- replaced: An `image` whose link names a file only CanvasNet draws: a Mermaid
  or PlantUML diagram, a MathML equation, an OpenSCAD model, a Vega-Lite chart,
  or a page of a PDF, PPTX, or VSDX document, with or without a fragment
  (`#page=2`, `#def.width=20`, `#param.t=5`, `#theme=dark`, `#display=inline`),
  and an SVG file that links such a file directly or through further SVG files.
  A diagram or an equation (any kind that can be written as SVG) is spliced into
  the copy as vector graphics in place of the whole `image` element, its text
  staying text; every other kind has its `href` (or its `xlink:href` when it has
  no `href`) become a `data:image/png;base64` URI of the picture.
- vector: A spliced picture is written with the size, fragment, theme, and
  options its PNG picture would have, and put in a group that carries over the
  attributes of the `image` element (`opacity`, `transform`, `class`,
  `clip-path`, `mask`, `id`), clips to the placement box, maps the `viewBox`
  onto the box with the element's `preserveAspectRatio` (`xMidYMid meet` by
  default), resets the inherited paint and text properties, and has every `id`
  and reference prefixed (`cnv1-`, `cnv2-`) so that nothing collides. An element
  whose `x`, `y`, `width`, and `height` are not absolute numbers, and a picture
  that cannot be placed, keep the PNG picture with the warning
  `svg-flatten-vector-fallback`. `FlattenedImage.Mode` is `vector`, `raster`, or
  `mixed`.
- kept: Everything else, byte for byte: comments, formatting, line endings, a
  byte order mark, raster pictures and SVG files that link only rasters and SVG
  files (unless the copy is self-contained), `data:` URIs (never followed),
  same-document `#` links, and network links.
- size: Each picture is drawn at the size of its placement in the drawing at its
  natural size (through the `viewBox` and every transform, as a render draws
  it), times the scale factor (`FlattenRequest.Scale`, 1 by default); the SVG
  reader still fits it with `preserveAspectRatio`. A link used twice is drawn
  once, at the larger placement.
- other folder: When the copy is written to another folder, the relative links
  that are left are rewritten so they find their files from there; a drive
  letter or UNC path (`C:\x.png`, `\\server\share\x.png`) is left as written on
  every system. Links of other elements (an external `use`, a CSS `url()`) are
  not rewritten.
- self-contained: With `FlattenRequest.SelfContained`, every other local link
  (a relative or absolute path, or a `file:` URI without a host) is embedded
  too, so the copy needs no other file: a PNG, JPEG, GIF, or WebP file as a
  `data:` URI of its own bytes, not resampled (a PNG, JPEG, or GIF file is
  first decoded as render decodes it, to check it; CanvasNet cannot draw WebP,
  but browsers and WeasyPrint can, so a WebP file is checked by its signature
  only); a BMP, TIFF, or JPEG 2000 file as a `data:image/png` URI of its first
  picture at its own size; and an SVG file spliced into the copy as vector
  graphics, after its own local links are embedded the same way. The fragment and
  query of an embedded link are not kept (`scan.tif#page=2` embeds the whole
  file). A file that cannot be embedded (missing, denied, over a limit) keeps
  its link and is reported as for render; a linked file that is found but
  broken (a truncated PNG, say), or whose bytes are not of the format its name
  says, is an error naming both files.
  `FlattenResult.Inlined` lists what was embedded.
- bindings: A position binding (cn:x2y2 and the others, see
  [[svg/bindings]]) is baked with the numbers of the picture that replaces the
  link (its size and the positions recorded when its pixels were drawn); its
  `cn:` attribute is removed, and the namespace
  declaration too when nothing uses it. The result counts them
  (`FlattenResult.ResolvedBindings` and `UnresolvedBindings`); a binding that
  fails keeps its attribute and numbers.
- nothing to flatten: When the drawing links no such picture, or shows none,
  nothing is written and the result replaces no picture; it is not a failure.
  A self-contained copy has nothing to flatten only when the drawing links no
  local file at all.
- limits: The links are drawn by the resolver of a render, with its link rule,
  file-access mode, and limits (at most 64 pictures, nested ones included, 4
  levels, and the pixel budget). The copy is at most 64 MiB (`size-limit`), and
  the drawing must be UTF-8 (`unsupported-feature` for another declared encoding
  unless the file is plain ASCII). A self-contained copy reads the files it
  embeds under the same mode: at most 64 different files of at most 16 MiB, 4
  levels deep, no cycles, and a budget of 64,000,000 pixels for the pictures it
  decodes (to check them or to turn them into PNG).
- strict mode: With `FlattenRequest.Strict`, a link that is not drawn
  (`svg-image-unresolved`, `svg-image-too-large`, `image-fragment-invalid`, or
  `image-page-out-of-range`) or not embedded is an `unsupported-feature` error,
  as for render, and so is text that a linked SVG file does not draw or draws
  without a feature (`svg-text-not-drawn`, `svg-text-unsupported`); a link the
  file-access mode denies (`image-access-denied`) is the error
  `file-access-denied`; a position binding that fails is the error
  `svg-binding-failed`; `svg-flatten-image-not-drawn` stays a warning.
