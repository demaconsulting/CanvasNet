## MathMlSvgBuilder Unit Verification Design

This document describes the unit-level verification strategy for the `MathMlSvgBuilder` unit in the
`DemaConsulting.CanvasNet.MathMl` namespace, with the public entry points `MathMlDocument.RenderSvg`.

### Verification Approach

The unit is verified through the public `MathMlDocument.RenderSvg` (the test assembly also has `InternalsVisibleTo`
access to the MathMl project, and the MathMl project uses the public document model of the Svg project): small equations
are exported and the nodes of the typed document are inspected for their kinds, order, text, fonts, sizes, and fills.
The written SVG is parsed as XML and read back with the SVG reader of the Svg package. The parity of the pixels is
checked by a harness that renders each equation of the corpus the raster way and again from its SVG through `SvgCodec`,
with the with the math font also registered under the family name of the SVG (the name resolves through the standard
chain as well), and compares the pictures after compositing over white. The limit and cancellation scenarios use a small
glyph limit and a pre-canceled token (no clock). Unit tests reside in `MathMlSvgBuilderTests.cs` and
`MathMlSvgParityTests.cs`.

### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None required
- **Isolation**: In-memory equations, documents, and surfaces; the corpus files are read from the test output folder; no
  threads or shared state

### Acceptance Criteria

A unit-level test run passes when every scenario below passes. A node, a size, a text, or a pixel that differs from the
expected one by more than the stated tolerance constitutes a failure.

### Parity Tolerance

The parity test compares the two pictures channel by channel after compositing over white. A pixel differs when a
channel differs by more than `ChannelTolerance` (2 levels of 255), and a picture passes when at most
`MaxDifferingFraction` (0.1%) of its pixels differ. Over the corpus (219 cases: every equation at three placements) the
largest channel difference measured is 1, on one or two pixels of three pictures, and no pixel exceeds the tolerance:
the two renderers fill the same outlines with single-precision arithmetic that is not bit-identical. A misplaced glyph
(one pixel off) changes far more than the allowed fraction, which
`CanvasNetMathMl_ParityHarness_DetectsAPictureShiftedByOnePixel` proves.

### Unit-Level Test Scenarios

#### CanvasNetMathMl-MathMlSvgBuilder-Text: Characters Are Text

**Tests**: `MathMlSvgBuilderTests.CanvasNetMathMl_SvgBuilder_Tokens_AreTextWithFontAndPosition`,
`MathMlSvgBuilderTests.CanvasNetMathMl_SvgBuilder_SupplementaryCharacter_IsOneTextWithSurrogatePair`,
`MathMlSvgBuilderTests.CanvasNetMathMl_SvgBuilder_Scripts_AreTextAtSmallerSizes`,
`MathMlSvgBuilderTests.CanvasNetMathMl_SvgBuilder_FontFamily_IsTheBundledFontThenFallbacksThenGenerics`,
`MathMlSvgBuilderTests.CanvasNetMathMl_SvgBuilder_WithoutTheNamedFont_DrawsOtherGlyphs`

Exports `x + 12` at scale 2 in a color and asserts the four texts (the mathematical italic x, the plus, and the digits),
each with the bundled family first, weight 400, normal style, font size 32, the fill, and one x and one y, the x growing
along one shared baseline; asserts that the italic x is one text of a surrogate pair and that the document has the size
of the raster picture; and asserts that the scripts of a subscript-superscript pair are text at smaller sizes than the
base; asserts that every text, in the model and in the written SVG, names the chain `Noto Sans Math`, `STIX Two Math`,
`Cambria Math`, `Latin Modern Math`, `math`, `serif` in that order; and asserts that drawn by `SvgCodec` with the family
name of the math font replaced by a family that no font has, the text does not have the pixels of the raster render
(the name `Noto Sans Math` itself resolves to the real font in the standard chain, so it needs no registration, but the
parity harness registers it all the same).

#### CanvasNetMathMl-MathMlSvgBuilder-Paths: Other Glyphs Are Paths

**Tests**: `MathMlSvgBuilderTests.CanvasNetMathMl_SvgBuilder_StretchyFences_ArePaths`,
`MathMlSvgBuilderTests.CanvasNetMathMl_SvgBuilder_Root_IsPathAndRule`,
`MathMlSvgBuilderTests.CanvasNetMathMl_SvgBuilder_Matrix_IsTextEntriesAndPathBrackets`,
`MathMlSvgBuilderTests.CanvasNetMathMl_SvgBuilder_MissingGlyph_IsAPath`

Asserts that stretched parentheses are paths while the letters between them are text, that a square root is a path (the
surd) and a rectangle (the overbar) with the glyphs before the rules, that a fenced matrix is four text entries and path
brackets, and that the missing-glyph box is one path and no text.

#### CanvasNetMathMl-MathMlSvgBuilder-Rectangles: Rules, Backgrounds, and Borders Are Rectangles

**Tests**: `MathMlSvgBuilderTests.CanvasNetMathMl_SvgBuilder_Fraction_IsRuleAndText`,
`MathMlSvgBuilderTests.CanvasNetMathMl_SvgBuilder_BackgroundAndBorder_AreRectangles`,
`MathMlSvgBuilderTests.CanvasNetMathMl_SvgBuilder_Background_IsTheFirstRectangleOfThePicture`,
`MathMlSvgBuilderTests.CanvasNetMathMl_SvgBuilder_Phantom_DrawsNothing`

Asserts that a fraction is one wide rectangle and two texts with the alternative text as the title, that an `merror` is
its background rectangle, its text, and the four sides of its border in that order, that the background of the call is
the first rectangle with the size of the picture and is absent without one, and that a phantom contributes nothing.

#### CanvasNetMathMl-MathMlSvgBuilder-Document: The Document

**Tests**: `MathMlSvgBuilderTests.CanvasNetMathMl_SvgBuilder_WrittenSvg_IsWellFormedAndRoundTrips`,
`MathMlSvgBuilderTests.CanvasNetMathMl_SvgBuilder_ExactSize_FitsTheBox`,
`MathMlSvgBuilderTests.CanvasNetMathMl_SvgBuilder_SameEquation_GivesTheSameText`

Asserts that the written text is well-formed XML in the SVG namespace with the size of the picture, a title with the
decoded alternative text, no `style` or `script` element, that reading it back gives an equal document without findings,
that the exact-size overload gives a picture and view box of the requested size and refuses a size outside the limits,
and that two exports of one equation are the same text.

#### CanvasNetMathMl-MathMlSvgBuilder-Limits: Limits, Cancellation, and Reports

**Tests**: `MathMlSvgBuilderTests.CanvasNetMathMl_SvgBuilder_GlyphLimit_FailsAsTheRasterRenderDoes`,
`MathMlSvgBuilderTests.CanvasNetMathMl_SvgBuilder_CanceledToken_StopsAndReportsAreDelivered`

Asserts that a limit of three glyphs fails the export and the render with the same `mathml-limit-exceeded` code, that a
pre-canceled token throws `OperationCanceledException`, and that the warning for a missing glyph reaches the handler of
an export.

#### CanvasNetMathMl-MathMlSvgBuilder-Parity: The Pixels Agree

**Tests**: `MathMlSvgParityTests.CanvasNetMathMl_SvgExport_MatchesRasterAtNaturalScale`,
`MathMlSvgParityTests.CanvasNetMathMl_SvgExport_MatchesRasterAtLargerScaleOverBackground`,
`MathMlSvgParityTests.CanvasNetMathMl_SvgExport_MatchesRasterInAFittedBox`,
`MathMlSvgParityTests.CanvasNetMathMl_ParityHarness_DetectsAPictureShiftedByOnePixel`

Asserts, for every equation of the corpus, that the picture drawn from its SVG has the size of the raster picture and
differs from it within the tolerance above at scale 1, at scale 2.5 over a background, and fitted into a 320 by 120 box,
and that the same picture moved by one pixel is far outside the tolerance.
