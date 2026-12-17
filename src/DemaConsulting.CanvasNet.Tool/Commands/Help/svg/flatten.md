---
extends: svg/flatten
summary: 'canvasnet flatten: a copy of a drawing that browsers and other SVG readers can show.'
examples:
  - name: flatten
    kind: command
    language: shell
    content: 'canvasnet flatten dashboard.svg -o dashboard-flat.svg --scale 2 --json'
    description: Write a copy of a drawing whose linked diagrams and equations are spliced in as vector graphics, and whose models, charts, and document pages are PNG pictures twice their placement size, for an SVG reader that cannot draw them.
  - name: self-contained
    kind: command
    language: shell
    content: 'canvasnet flatten board.svg -o board-standalone.svg --self-contained'
    description: Write a copy of a drawing that also embeds the photos (PNG, JPEG, GIF, and WebP, which is checked by its signature only) it links and splices in the SVG files it links, so it needs no other file.
---

## Command line

- command: Run `canvasnet flatten page.svg -o page.flat.svg` to write the copy;
  `--scale` multiplies the size of every picture, and `--self-contained` also
  embeds the local files the drawing links (see self-contained), for example
  when a document embeds the copy as a `data:` URI.
- JSON: The JSON document counts bindings.resolved and bindings.unresolved, and
  `flattened` is false when nothing was flattened; each `replaced` entry ends
  with `mode` (vector, raster, or mixed); with `--self-contained`, `inlined`
  lists each embedded file (href, format, mediaType, elements, bytes).
- exit code: When there is nothing to flatten, nothing is written and the exit
  code is 0; the text says nothing to flatten.
- `--strict`: Strict mode, as above.
