### TexParser

![Tex Structure](MathMlTexView.svg)

The `TexParser` unit is a processing unit of the `Tex` subsystem. Its source files are `TexParser.cs` (the grammar:
rows, atoms, scripts, arguments, the construction of elements, the errors), `TexParser.Commands.cs` (the commands), and
`TexParser.Environments.cs` (the environments and their tables).

#### Purpose

`TexParser` reads TeX math text into the equation tree of the `Syntax` subsystem, as the MathML reader reads MathML
text, and returns the same `MathReadResult`. The unit's behavior is specified by the `CanvasNetMathMl-Tex-TexParser-*`
requirements in `docs/reqstream/canvas-net-math-ml/tex/tex-parser.yaml`.

#### Data Model

- `TexParser` - an instance reads one text on one thread: the lexer in use, the pending reports, the depths of the
  elements made (by reference, for the nesting limit), the element and cell counts, the nesting depth, and the current
  `mathvariant`.
- `Atom(Nucleus, Class, Apply, Location)` - a nucleus with how its scripts attach (as sub- and superscripts, or as
  under- and overscripts) and whether the invisible function application follows it.
- `TableBody(Rows, LinesBefore, MaxColumns)` - the rows of an environment with the rows that an `\hline` precedes.

#### Key Methods

- `Parse(tex, display, sourceName, limits)` - the entry point; stateless.
- `ParseRow` - atoms up to a token that ends a row (`}`, `&`, `\\`, `\right`, `\middle`, `\end`, or the end); the
  commands that apply to the rest of the row (`\over`, `\atop`, `\choose`, the style commands, the font switches) read
  the rest of the row themselves.
- `ParseItem`, `ApplyScripts` - one atom with its scripts and primes (a prime run merges into one operator; a script
  without a base takes an empty base; a double script is an error).
- `ParseArgument` - a group, a single digit, or a single token or command.
- `ParseAtom`, `ParseCommand`, `ParseStructural`, `ParseSymbol` - the dispatch of tokens and commands to the tables and
  to the constructs (fractions, radicals, accents, braces, delimiters, fonts, text, spaces, sizes, stacking, extensible
  arrows, phantoms, negation, `\pmod`, `\operatorname`).
- `ParseLeftRight`, `ParseSized` - delimiters; `ParseText`, `AddTextPiece` and `TextPieces` - text with the escapes of
  text mode and math between dollar signs (the math is read with a lexer over its range, so its locations are in the TeX
  text); a space at either end of a run of text is an `mspace` of one third of an em, as texmath writes it, so that the
  width of the space of TeX text does not depend on the space character of the math font.
- `ParseEnvironment`, `ParseTableBody`, `BuildTable`, `ParseSubstack` - the environments and their tables.
- `Element`, `Token`, `Enter` - the construction of nodes charged to the element and nesting limits, and the entering of
  a nesting level charged to the nesting limit and to the remaining stack.
- `RawGroup`, `OptionalBracket`, `ChargeRawDepth` - every raw argument (the text of a text command, a label, an operator
  name, the name and specification of an environment, an optional argument) is read through these, which charge the
  braces inside it (`TexRawText.MaxDepth`) to the nesting limit on top of the groups that enclose it and throw the
  located `mathml-limit-exceeded` at its opening brace, because such an argument is not parsed as groups and would
  otherwise nest without limit.

#### Error Handling

Malformed text throws a `MathMlSyntaxException` with `mathml-tex-syntax-error`, the line and column of the offending
token or of the construct that was left open, and a hint. A limit throws the same exception type with
`mathml-limit-exceeded`. An unknown command or environment, a negation with no negated symbol, a command inside text
that is not known, an edge `\hline` or array rule that cannot be drawn, and the negative space `\!` are not errors: they
are drawn visibly (an `merror` that shows the command, or the text as written) and recorded as pending reports with
`mathml-tex-command-unsupported`, at most `MaxDiagnostics` of them followed by one suppression notice.

#### Dependencies

`TexLexer`, `TexSymbols`, the `MathElement`, `MathText`, `MathAttribute`, and `MathReadResult` types of the `Syntax`
subsystem, `MathMlPendingReport`, and the public limits, location, annotation, exception, and code types of the root
namespace.

#### Callers

`MathMlDocument.ParseTex`.
