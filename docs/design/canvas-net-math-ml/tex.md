## Tex

![Tex Structure](MathMlTexView.svg)

### Overview

The `Tex` subsystem (namespace `DemaConsulting.CanvasNet.MathMl.Tex`, folder `src/DemaConsulting.CanvasNet.MathMl/Tex/`)
is the second front end of the pipeline, beside the MathML reader of the `Syntax` subsystem: it turns TeX math text into
the same equation tree, with every element located in the TeX text, so that everything after the reading (measuring,
rendering to a surface, the SVG export, the reports, strict mode, the limits) applies to TeX unchanged. It is
**internal**: its types are visible only to the other parts of the system and, through `InternalsVisibleTo`, to the test
assembly; the public entry point is `MathMlDocument.ParseTex`. It contains three units:

- **TexLexer** - the internal `TexLexer` with the `TexTokenKind`, `TexToken`, and `TexRawText` types
  (`TexLexer.cs`): the tokens of the text with their positions; see *TexLexer Unit Design*
- **TexSymbols** - the internal static `TexSymbols` with its record types (`TexSymbols.cs`) and the data class
  `TexSymbolData` (`TexSymbols.Data.cs`): the tables of the commands; see *TexSymbols Unit Design*
- **TexParser** - the internal `TexParser` (`TexParser.cs`, `TexParser.Commands.cs`, `TexParser.Environments.cs`): the
  recursive-descent parser; see *TexParser Unit Design*

The subsystem's namespace documentation is in `Tex/NamespaceDoc.cs`. Its behavior is specified by the
`CanvasNetMathMl-Tex-*` requirements in `docs/reqstream/canvas-net-math-ml/tex.yaml`. The SysML2 model names the
subsystem `MathMlTex` (see *CanvasNetMathMl System Design*).

### Interfaces

**Exposed** (internal only): `TexParser.Parse(string, MathMlDisplay, string?, MathMlLimits)` with the result
`MathReadResult` of the `Syntax` subsystem; the `TexLexer` members (`Peek`, `Next`, `Rewind`, `ReadRawGroup`,
`ReadOptionalBracket`, `Slice`, and the static `Step`); and the `TexSymbols` lookups (`TryGetSymbol`, `TryGetAccent`,
`TryGetBrace`, `TryGetSpace`, `TryGetFont`, `TryGetSwitch`, `TryGetText`, `TryGetSize`, `TryGetDelimiter`,
`TryGetNegation`, `TryGetEnvironment`, `IsTightCharacter`) with the enumerations of its names and code points.

**Consumed**: the `MathElement`, `MathText`, `MathAttribute`, and `MathReadResult` types of the `Syntax` subsystem; the
public `MathMlLimits`, `MathMlLocation`, `MathMlAnnotation`, `MathMlSyntaxException`, `MathMlDiagnosticCodes`, and
`MathMlDisplay` of the root namespace and the internal `MathMlPendingReport`; and the .NET base class library. The
subsystem uses no other subsystem of the system.

**Consumers**: `MathMlDocument.ParseTex` reads every TeX text with `TexParser.Parse` and keeps the tree and the reports
exactly as it keeps those of the MathML reader; the Layout subsystem then reads the tree.

### Design

`TexParser` pulls tokens from `TexLexer` and builds the tree directly, with no MathML text and no XML round trip. The
lexer never throws; the parser decides what a token means with the help of the `TexSymbols` tables. Malformed text is a
located `MathMlSyntaxException` with the TeX code; an unknown command or environment is drawn as an `merror` that shows
it and recorded as a pending unsupported report, which is replayed into every measure and render exactly as the reports
of the MathML reader are. Every element is charged to the element limit and the nesting limit when it is made, the
groups and arguments are charged to the nesting limit and to the remaining stack when they are entered, and the tables
are charged per cell, so hostile text fails with `mathml-limit-exceeded`, never with a stack overflow. There are no
macros, so nothing expands. All units are stateless functions of their input (the parser state lives for one call), so
the subsystem is safe for concurrent use.
