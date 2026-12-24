# The Pandoc/texmath oracle

`oracle.txt` is the independent expectation of the TeX reader: for each equation of `oracle-cases.txt` it holds the
MathML that real Pandoc (its `texmath` library) writes. The tests of CanvasNet never run Pandoc; they read this file, so a
test run needs no tool and no network.

## Provenance

- **Generator**: `generate-oracle.ps1` runs `pandoc -f markdown -t html --math-method=mathml` on `$tex$` (inline) or
  `$$tex$$` (block) for each entry and stores the `<math>` element exactly as Pandoc wrote it.
- **Version**: the header of `oracle.txt` names the Pandoc version that wrote it (Pandoc 3.15, with the `texmath` library
  that this release bundles).
- **Regenerating**: add an equation to `oracle-cases.txt`, run `pwsh ./generate-oracle.ps1` with Pandoc on the path (or
  `-Pandoc <path>`), and commit both files. Never edit `oracle.txt` by hand.

## Comparison

`MathMlTexTests.Oracle.cs` reads the Pandoc MathML with the MathML reader and the TeX text with the TeX reader, and
compares the two trees after the same normalization on both sides. The rules remove spelling that is not structure; they do
not remove a difference of structure:

1. The `semantics` wrapper and the `annotation` elements (only Pandoc writes them) are dropped.
2. A row of one child is the child, and a row inside a row, a cell, a root, a style, or a phantom is its children.
3. The function application sign (U+2061) is dropped, a name of letters (`sin`, `lim`, `max`) is one function token
   whether it is an operator or an identifier, and a row that holds only a function name is the name.
4. Limits above and below an operator whose limits move are scripts in an inline equation and stay limits in a display
   equation (CanvasNet decides this when it lays out; texmath decides when it writes).
5. The mathematical alphanumeric characters (U+1D400 and the letterlike symbols) are folded to the plain letter and its
   `mathvariant`; `mathvariant="normal"` is dropped where it is the default (on `mtext` and on a single character that is
   not a letter).
6. The glyph of an accent or a delimiter that has two spellings (a combining and a spacing overbar, the vector arrow, the
   underbar, the divides sign) is one name.
7. Lengths are compared in em with two decimals (`120%` is `1.2em`), and the alignment of the cells of a table is one list
   of columns on the table.
8. The attributes that only say how an operator is spelled or spaced (`form`, `fence`, `symmetric`, `lspace`, `rspace`,
   `largeop`, `accent`, `accentunder`, `style`, `columnspacing`, `columnlines`, `rowspacing`) are dropped; `stretchy` is
   kept for a delimiter only.

The second test draws both with CanvasNet at a font size of 20 and requires the same width, height, and baseline.

## Differences

A difference that remains is listed in `MathMlTexTests.Oracle.cs` (`KnownDifferences` for the tree and `SizeDifferences`
for the size) with its reason and the exact tree or size of both sides, so a new difference, or a change of an old one,
fails a test until the table is changed with it. The reasons are that the TeX reader follows TeX where texmath follows
MathML defaults: the control space is one third of an em (texmath: two ninths), a thin space follows a function name, a
matrix has one em between its columns and aligned equations none, and the accent attribute is on the `mover`.
