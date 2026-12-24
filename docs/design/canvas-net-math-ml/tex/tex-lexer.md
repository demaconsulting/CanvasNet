### TexLexer

![Tex Structure](MathMlTexView.svg)

The `TexLexer` unit is a processing unit of the `Tex` subsystem. Its source file is `TexLexer.cs`, which defines the
internal `TexLexer` class and the `TexTokenKind`, `TexToken`, and `TexRawText` types.

#### Purpose

`TexLexer` splits TeX math text into tokens, one at a time, with the line and column of each token in the original
text. It is the only unit that reads characters of the TeX text; the parser reads tokens. The unit's behavior is
specified by the `CanvasNetMathMl-Tex-TexLexer-*` requirements in
`docs/reqstream/canvas-net-math-ml/tex/tex-lexer.yaml`.

#### Data Model

- `TexTokenKind` - `End`, `Command` (a control word of ASCII letters, or a backslash and one other character, the text
  being the name without the backslash), `BeginGroup`, `EndGroup`, `Superscript`, `Subscript`, `Ampersand`, `RowEnd`
  (`\\`), `Prime`, `Tilde`, `Number`, `Letter`, `Character`, `Dollar`, and `Invalid`.
- `TexToken(Kind, Text, Index, Line, Column)` - one token; the index is the UTF-16 index of its first character.
- `TexRawText(Start, End, Line, Column, OpenLine, OpenColumn, IsClosed, MaxDepth)` - the raw content of a group or of an
  optional argument with its position, whether it was closed, and the deepest nesting of the braces inside it (the
  parser charges it to the nesting limit).

#### Key Methods

- `Peek()` and `Next()` - the next token without and with consuming it; `End` repeats at the end of the range.
- `Rewind(token, length)` - moves back to just after the first characters of a consumed token (a number that supplies
  one digit as an argument).
- `ReadRawGroup()` and `ReadOptionalBracket()` - the content of the next `{...}` or `[...]` as raw text, with nesting
  and backslash escapes; null (nothing consumed) when the next character does not open one; unclosed, the rest of the
  range is consumed and `IsClosed` is false.
- `Slice(start, end)` and the static `Step` (the line and column arithmetic shared with the parser).
- The constructor over a range of a text with a start line and column, for the math inside a piece of text or an
  optional argument.

#### Error Handling

The lexer never throws and never recurses. A control character, an unpaired surrogate, a non-character, or a backslash
at the end of the text is an `Invalid` token that the parser reports with its location.

#### Dependencies

None beyond the .NET base class library (`System.Text.Rune` for the letters outside the basic plane).

#### Callers

`TexParser` (through its current lexer, which it replaces by a lexer over a range while it reads the math inside a
piece of text, an optional argument, or a `\substack`).
