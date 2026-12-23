---
extends: plantuml/options
summary: Size, background, --strict, file access, and what info reports for a PlantUML diagram.
examples:
  - name: render
    kind: command
    language: shell
    content: 'canvasnet render sequence.puml -o sequence.png --json'
    description: Draw sequence.puml and print the JSON result.
  - name: info
    kind: command
    language: shell
    content: 'canvasnet info sequence.puml --json'
    description: Report the type, title, and counts without drawing.
---

## Command line

- `--scale`: Draws the diagram sharply at another size, as do --width and
  --height.
- `--background`: The color under the diagram; transparent gives a transparent
  PNG.
- `.svg output`: canvasnet render sequence.puml -o sequence.svg writes the
  diagram as SVG instead of pixels, at the size of its picture (--scale,
  --width, and --height apply). Shapes, lines, and arrowheads are paths, text
  is text in the Liberation fonts of DemaConsulting.Fonts first (then Arial,
  Helvetica, Times, Courier, and the CSS generic family), and the diagram keeps
  its own
  background unless --background is given; --format svg selects it for any
  output name, and the image operations (--crop, --rotate, and so on) do not
  apply.
- `--strict`: Strict mode: every unsupported construct, and a type that is not
  drawn, becomes an unsupported-feature error.
- `--file-access`: The mode the !include files are read under, with --allow-root
  (see [[files]]).
- `--theme`: Not for a PlantUML diagram: --theme and --positions are a
  usage-error on a .puml input.
- info reports what a probe reports (direction and accTitle are absent).
