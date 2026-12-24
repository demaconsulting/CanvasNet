### TexSymbols

![Tex Structure](MathMlTexView.svg)

The `TexSymbols` unit is a data unit of the `Tex` subsystem. Its source files are `TexSymbols.cs`, which defines the
internal static `TexSymbols` class with the `TexSymbolKind`, `TexSymbol`, `TexAccent`, `TexEnvironmentKind`, and
`TexEnvironment` types, and `TexSymbols.Data.cs`, which defines the data class `TexSymbolData`.

#### Purpose

`TexSymbols` holds the commands of TeX math as immutable tables and answers lookups on them; it decides nothing. The
parser decides what a command means. The unit's behavior is specified by the `CanvasNetMathMl-Tex-TexSymbols-*`
requirements in `docs/reqstream/canvas-net-math-ml/tex/tex-symbols.yaml`.

#### Data Model

- `TexSymbolData` - the arrays of the data: the Greek letters, the ordinary symbols, binary operators, relations,
  arrows, other operators and dots, opening and closing delimiters, large operators, integrals, named functions, the
  accents, braces, spaces, font commands, font switches, text commands, delimiter sizes, delimiters, negations, and
  the tight characters, each as a command name and a code point (or a width, or a variant). It is a class of its own so
  that its arrays exist whichever static initializer runs first.
- `TexSymbolKind` and `TexSymbol(Kind, Text, Upright)` - the class of a symbol (letter, ordinary, binary, relation,
  opening, closing, operator, large operator, integral, function, function with limits) and its text.
- `TexAccent(Mark, Wide, Under)` - an accent or a brace: the mark (a combining mark of the math font, which the layout
  centers over the base), whether it stretches over a wide base, and whether it goes under.
- `TexEnvironmentKind` and `TexEnvironment(Kind, Open, Close)` - the shape of an environment and its fences.
- The tables are `FrozenDictionary` instances built once; the unit is immutable and safe for concurrent use.

#### Key Methods

`TryGetSymbol`, `TryGetAccent`, `TryGetBrace`, `TryGetSpace`, `TryGetFont`, `TryGetSwitch`, `TryGetText`, `TryGetSize`
(a size command with an optional `l`, `r`, or `m` side), `TryGetDelimiter` (a character, a command, or the null
delimiter `.`), `TryGetNegation`, `TryGetEnvironment`, `IsTightCharacter`, and the enumerations `SymbolNames`,
`AccentNames`, `EnvironmentNames`, `FontNames`, `TextNames`, `FunctionNames`, and `CodePoints` (every code point the
tables can draw, which the tests check against the math font).

#### Error Handling

N/A - a name that is not in a table is answered with false; the parser reports it.

#### Dependencies

The .NET base class library (`System.Collections.Frozen`). Every code point is one that the Noto Sans Math font of
DemaConsulting.Fonts draws, which a test proves.

#### Callers

`TexParser` (every command it reads) and the unit tests.
