---
extends: mermaid/options
summary: Theme, size, background, and --strict for a diagram, and what info reports.
examples:
  - name: render
    kind: command
    language: shell
    content: 'canvasnet render flowchart.mmd -o flowchart.png --json'
    description: Draw flowchart.mmd and print the JSON result.
  - name: info
    kind: command
    language: shell
    content: 'canvasnet info flowchart.mmd --json'
    description: Report the type, direction, and counts without drawing.
---

## Command line

- `--theme`: The theme: default, base, dark, forest, or neutral. On any other
  kind of input --theme is a usage-error.
- `--scale`: Draws the diagram sharply at another size, as do --width and
  --height.
- `--background`: The color under the diagram: white by default, transparent
  keeps the transparency of Mermaid's own SVG.
- `.svg output`: canvasnet render flowchart.mmd -o flowchart.svg writes the
  diagram as SVG instead of pixels, at the size of its picture (--scale,
  --width, --height, and --theme apply). Shapes, lines, and arrowheads are
  paths, text is text in the Liberation fonts of DemaConsulting.Fonts first
  (then Arial, Helvetica, Times, Courier, and the CSS generic family), the
  pictures of its
  nodes are embedded as PNG, and the picture is transparent unless --background
  is given; --format svg selects it for any output name, and the image
  operations (--crop, --rotate, and so on) and --positions do not apply.
- `--strict`: Strict mode: every unsupported construct, and a picture that is
  not drawn, becomes an unsupported-feature error.
- info reports what a probe reports, without drawing the diagram.
