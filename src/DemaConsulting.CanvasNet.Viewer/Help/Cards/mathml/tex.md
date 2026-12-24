---
title: TeX math (.tex)
summary: An equation written in TeX math (.tex).
tags:
  - mathml
  - authoring
aliases:
  - latex
children:
  - symbols
  - markup
see-also:
  - mathml/basics
  - mathml/symbols
  - mathml/diagnostics
examples:
  - name: tex-quadratic
    kind: source
    language: latex
    file: tex-quadratic.tex
    description: The quadratic formula in TeX, a display equation.
  - name: tex-inline-sum
    kind: source
    language: latex
    file: tex-inline-sum.tex
    description: A sum between dollar signs, an inline equation.
  - name: tex-matrix
    kind: source
    language: latex
    file: tex-matrix.tex
    description: A matrix and its determinant, with pmatrix and vmatrix.
  - name: tex-aligned
    kind: source
    language: latex
    file: tex-aligned.tex
    description: Two aligned lines between $$, equals signs under each other.
---

A file named .tex holds the text of one equation in TeX math, the text you write
between dollar signs in a TeX document. It is drawn like a MathML equation:
the same fonts, layout, options, and SVG output. The text is read into the
equation tree, so a TeX file and a MathML file draw the same picture for the
same equation. The commands are listed here and on the cards tex/symbols and
tex/markup below this one.

## Display

- A file without delimiters is a display (block) equation.
- One pair of delimiters around the whole text is allowed and is not part of
  the equation: `$$...$$` and `\[...\]` give a display equation, `$...$` and
  `\(...\)` an inline one (the example tex-inline-sum).
- The `#display=inline` or `#display=block` fragment of the input, and the
  display option of the host, replace both.
- An inline equation draws the limits of a sum as scripts and its fractions
  small; a display equation draws the limits above and below.

## Supported

- Characters: A letter is an identifier (one letter is italic), a run of digits
  with a decimal point is a number, and the signs `+ - * / = < > ! | , ; : . ?`
  and the plain brackets `( ) [ ]` are operators or punctuation spaced as
  MathML Core spaces them; a plain parenthesis or bracket keeps its size, `'`
  is a prime, `~` is a space, and white space and `%` comments are ignored.
- Groups and escapes: `{...}` groups, and `\{ \} \| \% \$ \& \# \_` write the
  special characters.
- Scripts: `x^2`, `x_i`, `x_i^2`, nested scripts such as `x^{y^z}`, and primes
  such as `f'`; `\limits` and `\nolimits` put the limits of an operator above
  and below, or beside it.
- Fractions: `\frac`, `\dfrac`, `\tfrac`, `\cfrac`, `\binom`, `\dbinom`,
  `\tbinom`, and the infix `\over`, `\atop`, and `\choose`.
- Radicals: `\sqrt{x}` and `\sqrt[n]{x}`.

## Diagnostics

- Malformed text is a syntax error, code `mathml-tex-syntax-error`, with the
  line and column in the TeX text: an unbalanced brace, a missing argument, a
  `\left` without a `\right`, a mismatched `\begin` and `\end`, a double
  superscript, or a stray `&`.
- A command or environment that is not supported is never dropped: it is drawn
  as an error marker that shows it and reported as the unsupported feature
  `mathml-tex-command-unsupported`; strict mode makes it an error.
- `\!` cannot be drawn, because the layout has no negative space: it draws no
  space and is reported the same way.
- The limits of the equation apply to the TeX text like to MathML.

There are no macros (`\def`, `\newcommand`), packages, or document structure:
a file is one equation. Write MathML for what TeX math has no command for.
