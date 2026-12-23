---
extends: mathml/tex
examples:
  - name: tex-render
    kind: command
    language: shell
    content: 'canvasnet render tex-quadratic.tex --scale 3 -o quadratic.png --strict'
    description: Draw the TeX equation at three times its natural size and fail on a command that is not drawn.
  - name: tex-inline
    kind: command
    language: shell
    content: 'canvasnet render "tex-quadratic.tex#display=inline" -o quadratic-inline.svg'
    description: Lay the same equation out inline and write it as SVG.
---

## Command line

- `render`: canvasnet render eq.tex -o eq.png draws the equation like a .mml
  file; --scale, --width, --height, --size, --background, --strict, and the SVG
  output apply as for MathML ([[mathml/options]]).
- `info`: canvasnet info eq.tex --json reports the natural size, the display
  (block unless the delimiters or the fragment say inline), the number of
  elements, and the row of the baseline.
- `display`: An input path takes the fragment: canvasnet render
  "eq.tex#display=inline" -o eq.png lays the equation out inline.
- `errors`: A syntax error ends the command with 'Error: mathml-error: MathML
  syntax error: eq.tex:1:12: mathml-tex-syntax-error: ...' (the position is in
  the TeX file) and a 'Hint:' line; a command that is not supported is a
  diagnostics[] entry mathml-tex-command-unsupported, an error with --strict.
