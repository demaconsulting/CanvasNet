---
title: TeX operators, functions, accents, and environments
summary: The TeX commands for operators, markup, and tables.
tags:
  - mathml
  - authoring
see-also:
  - mathml/tex
  - mathml/tex/symbols
  - mathml/matrices
---

The commands of an equation written in TeX math, see the card tex, that change
how its parts look and are arranged. Delimiters stretch with `\left` and
`\right`; the plain `( )` of TeX keeps its size.

## Supported

- Large operators: `\sum \prod \coprod \bigcup \bigcap \bigvee \bigwedge
  \bigoplus \bigotimes \bigodot \biguplus \bigsqcup` take their limits above
  and below in a display equation and beside them in an inline one.
- Integrals: `\int \iint \iiint \iiiint \oint \oiint \oiiint \smallint \intop`
  take their limits as scripts beside them.
- Functions: `\arccos \arcsin \arctan \arg \cos \cosh \cot \coth \csc \deg
  \dim \exp \hom \ker \lg \ln \log \sec \sin \sinh \tan \tanh` are upright
  names; `\det \gcd \inf \lim \liminf \limsup \max \min \Pr \sup \injlim
  \projlim` are upright names with limits; `\operatorname{name}` and
  `\operatorname*{name}` make a name of your own (the star gives it limits),
  and `\bmod` and `\pmod{n}` write the remainder.
- Accents: `\hat \check \tilde \acute \grave \dot \ddot \breve \bar \vec
  \mathring` over one character, `\widehat \widetilde \overline \underline
  \overrightarrow \overleftarrow \overleftrightarrow \underrightarrow
  \underleftarrow \underleftrightarrow` stretched over the base.
- Braces and stacks: `\overbrace{x}^{n}`, `\underbrace{x}_{n}`, `\overparen`,
  `\underparen`, `\overset{a}{x}`, `\underset{a}{x}`, `\stackrel{a}{x}`,
  `\xrightarrow[below]{above}`, `\xleftarrow[below]{above}`, and
  `\substack{a \\ b}`.
- Fonts: `\mathrm \mathbf \mathit \mathsf \mathtt \mathcal \mathscr \mathbb
  \mathfrak \boldsymbol \bm \mathnormal \mathbfit` change the letters and
  digits of their argument, and `\rm \bf \it \sf \tt \cal` change the rest of
  the group.
- Text: `\text \textrm \mbox \hbox \textnormal \textbf \textit \textsf
  \texttt` write text; a `$...$` inside is an equation again, and `\%`, `\$`,
  `\&`, `\#`, `\_`, `\{`, `\}`, and `\textbackslash` write the special
  characters.
- Delimiters: `\left`, `\right`, and `\middle` stretch a delimiter to its
  content (`\left.` and `\right.` have none), and `\big \Big \bigg \Bigg`,
  each with `l`, `r`, or `m` added (`\bigl`, `\Bigr`), draw it at a fixed
  size; the delimiters are `( ) [ ] < > | / \{ \} \| \langle \rangle \lfloor
  \rfloor \lceil \rceil \lbrace \rbrace \lbrack \rbrack \vert \Vert \lvert
  \rvert \lVert \rVert \backslash \uparrow \downarrow \Uparrow \Downarrow
  \updownarrow \Updownarrow \ulcorner \urcorner \llcorner \lrcorner`.
- Spaces: `\, \thinspace \: \> \medspace \; \thickspace \quad \qquad \enspace`
  and a backslash followed by a space draw a space of a fixed width, `~` draws
  a space, and `\phantom`, `\hphantom`, and `\vphantom` take the room of their
  argument without drawing it.
- Styles: `\displaystyle`, `\textstyle`, `\scriptstyle`, and
  `\scriptscriptstyle` set the style of the rest of the group.
- Environments: `matrix`, `pmatrix`, `bmatrix`, `Bmatrix`, `vmatrix`,
  `Vmatrix`, `smallmatrix`, `cases`, `aligned`, `align`, `align*`, `split`,
  `gathered`, `gather`, `gather*`, and `array{lcr|c}`, with `&` between cells,
  `\\` between rows (an optional `[length]` after it is ignored), and `\hline`
  in an `array`.
- Accepted and ignored: `\nonumber`, `\notag`, `\label{...}`, `\/`, and `\-`
  have no meaning in a picture and are skipped.
