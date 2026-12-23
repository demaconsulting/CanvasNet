### MathFont Unit Verification Design

This document describes the unit-level verification strategy for the `MathFont` unit in the
`DemaConsulting.CanvasNet.MathMl.Layout` namespace.

#### Verification Approach

The unit is verified against the Noto Sans Math of DemaConsulting.Fonts, whose `MATH` constants and glyph data are known
facts of the font file (read independently with fontTools when the tests were written), through the test assembly's
`InternalsVisibleTo` access. The font without a `MATH` table is the Noto Sans of DemaConsulting.Fonts. Nothing is
mocked: the point of the unit is the real font. Unit tests reside in `Layout/MathFontTests.cs`.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None required
- **Isolation**: The bundled fonts; no files of the machine, no installed fonts

#### Acceptance Criteria

A unit-level test run passes when every scenario below passes. A constant, a resolved font or glyph, a bound, or a
metric that differs from the expected value constitutes a failure.

#### Unit-Level Test Scenarios

##### CanvasNetMathMl-Layout-MathFont-Constants: The MATH Constants

**Tests**: `MathFontTests.MathFont_Default_HasMathConstants`,
`MathFontTests.MathFont_RawConstant_FractionAndRadicalConstants_MatchTheFont`,
`MathFontTests.MathFont_RawConstant_ScriptAndLimitConstants_MatchTheFont`,
`MathFontTests.MathFont_Constructor_FontWithoutMathTable_ThrowsInvalidDataException`

Asserts the raw constants of the font (for example AxisHeight 278 and ScriptPercentScaleDown 60) and their scaled
values; for each of the 21 fraction, stack, and radical constants its value in Noto Sans Math (for example
FractionNumeratorShiftUp 529, StackGapMin 178, RadicalKernAfterDegree -450, and RadicalDegreeBottomRaisePercent 56);
for each of the 23 script, limit, stretch stack, overbar, underbar, and accent constants its value and its scaling to
100 px (for example SubscriptShiftDown 210, SpaceAfterScript 40, LowerLimitBaselineDropMin 630, and AccentBaseHeight
556); and that a font without a `MATH` table throws `InvalidDataException`.

##### CanvasNetMathMl-Layout-MathFont-Fallback: Deterministic Fallback

**Tests**: `MathFontTests.MathFont_Resolve_FallsBackDeterministically`

Asserts that a mathematical character resolves to the math font, an accented letter to the first font of the standard
chain that has it (Liberation Sans, the same face that `FontChain.Load` returns), and a character no font of the chain
has to glyph 0 of the math font.

##### CanvasNetMathMl-Layout-MathFont-Metrics: Ink, Italic Correction, And Top Accent

**Tests**: `MathFontTests.MathFont_InkBounds_ScaleTheOutlineBounds`,
`MathFontTests.MathFont_ItalicCorrectionAndTopAccent_ComeFromTheMathTable`

Asserts the ink bounds of the italic x (0, 0, 547, 536 of 1000 units) scaled, the empty bounds of a space, the same
bounds on a repeated lookup, the italic correction of the italic f (145 units) and the top accent attachment of a (281
units), and that a fallback glyph has neither.

##### CanvasNetMathMl-Layout-MathFont-Constructions: Variants And Assemblies

**Tests**: `MathFontTests.MathFont_TryGetConstruction_ScalesVariantsAndParts`

Asserts at 100 px the 13 vertical variants of the parenthesis (the first is the base glyph, 942 units), its three-part
assembly (bottom, extender, top) with the connectors and full advance of the bottom part (0, 627, 1069 units), the
horizontal assembly of the right arrow without variants, no construction for a fallback glyph or a letter, the minimum
connector overlap of 100 units, and a positive overbar thickness.
