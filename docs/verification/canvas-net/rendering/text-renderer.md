### TextRenderer Unit Verification Design

The `TextRenderer` unit is verified by
`test/DemaConsulting.CanvasNet.Tests/Rendering/TextRendererTests.cs`.

### Verification Approach

- **Measurement**: `TextRenderer_MeasureText_EmptyString_ReturnsZeroWidth`,
  `TextRenderer_MeasureText_SingleGlyph_ReturnsAdvanceWidthScaledBySize`,
  `TextRenderer_MeasureText_MultipleGlyphs_SumsAdvancesAndAppliesKerning`,
  `TextRenderer_MeasureText_ReturnsAscentAndDescentFromFontMetrics`, and
  `TextRenderer_MeasureText_PositiveRawDescender_ReturnsPositiveAbsoluteDescent` cover the
  advance + kerning summation and vertical metrics against a synthetic 2-glyph font (advance
  500, kerning -50, ascender 800, descender -200, unitsPerEm 1000), plus the absolute-value
  Descent contract against a font with a (non-conformant) POSITIVE raw descender.
- **Alignment**: `TextRenderer_DrawText_LeftAlign_RendersGlyphsWithoutThrowing`,
  `TextRenderer_DrawText_CenterAlign_CentersRunAroundGivenX`, and
  `TextRenderer_DrawText_RightAlign_PlacesLastGlyphEndAtGivenX` cover the three enum values.
- **Transform composition**: `TextRenderer_DrawText_UnderTranslatedDrawingContext_ShiftsGlyphsByTranslation`
  verifies text moves with the drawing-context transform, and
  `TextRenderer_DrawText_UnderRotatedDrawingContext_MatchesManuallyPreTransformedGlyphFill` verifies
  text under a rotated drawing context matches a manually pre-transformed glyph fill through the static
  `PathFiller`, catching transform-composition-order and y-flip/rotation sign errors that a
  translation-only test cannot.
- **Validation**: null-text, null-font, non-finite-size, and invalid-align tests cover the
  validation contract.
- **Text path**: the `TextRenderer_CreateTextPath_*` tests check the placement of each glyph
  outline against hand-computed pen positions (advance 500 units and kerning -50 units of the
  synthetic font at size 100), the center and right alignment shifts, the empty-path cases (a real
  Liberation font supplies a space glyph with an advance but no contour), and bit-for-bit equivalence
  with a test-local copy of the glyph-run algorithm that the SVG codec used before the method
  existed (the independent oracle), over the synthetic and a real Liberation font, several texts
  (kerning pairs, a surrogate pair, a missing glyph), sizes, alignments, and an offset anchor.
- **Truncation**: the `TextRenderer_TruncateToWidth_*` tests use the Liberation Sans font
  (real kerning, so the non-monotonic-width case is exercised). The fit and cut scenarios assert the
  defining properties directly: the result fits, is a whole-character beginning plus the ellipsis, and
  one more character would not fit. Exact-budget scenarios derive the budget from `MeasureText` of the
  expected result (so float equality is exact). A sweep compares the result with a test-local copy of the
  algorithm the chart renderer used before the method existed (the independent oracle for ASCII text,
  including zero and negative budgets and empty text); surrogate-pair and lone-surrogate scenarios check
  well-formedness with a strict UTF-8 encoder.

### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None required; synthetic fonts are constructed in memory via `TestSupport/
  SyntheticFontBuilder`, and the default Liberation Sans font (`FontChain.LoadDefault`)
  supplies realistic metrics, kerning, and a contour-less space glyph
- **Isolation**: Each test constructs its own `Surface`/`DrawingContext`/synthetic-font fixture, with no
  shared state between tests

### Acceptance Criteria

A unit test run passes when every scenario below passes without error or unexpected exception,
and when every named test method listed for each requirement ID passes across every target
framework.

### Test Scenarios

#### CanvasNet-Rendering-TextRenderer-Measure: MeasureText Returns Advance-Plus-Kerning Width and Vertical Metrics

**Tests**: `TextRenderer_MeasureText_EmptyString_ReturnsZeroWidth`,
`TextRenderer_MeasureText_SingleGlyph_ReturnsAdvanceWidthScaledBySize`,
`TextRenderer_MeasureText_MultipleGlyphs_SumsAdvancesAndAppliesKerning`,
`TextRenderer_MeasureText_ReturnsAscentAndDescentFromFontMetrics`,
`TextRenderer_MeasureText_PositiveRawDescender_ReturnsPositiveAbsoluteDescent`

Verifies width equals the sum of scaled advances plus scaled kerning against a synthetic 2-glyph
font (advance 500, kerning -50, ascender 800, descender -200, unitsPerEm 1000), that ascent/
descent are derived from the font's own metrics, and that descent is always the absolute value of
the raw descender even against a (non-conformant) font with a positive raw descender.

#### CanvasNet-Rendering-TextRenderer-Draw: DrawText Renders Each Glyph Outline at the Baseline Anchor

**Tests**: `TextRenderer_DrawText_LeftAlign_RendersGlyphsWithoutThrowing`,
`TextRenderer_DrawText_UnderTranslatedDrawingContext_ShiftsGlyphsByTranslation`

Verifies `DrawText` renders a string on a `DrawingContext` at a given `(x, y)` baseline anchor without
throwing, and that the rendered glyphs shift with a translated drawing context.

#### CanvasNet-Rendering-TextRenderer-Alignment: Left/Center/Right Alignment Position Glyphs Relative to the Anchor

**Tests**: `TextRenderer_DrawText_LeftAlign_RendersGlyphsWithoutThrowing`,
`TextRenderer_DrawText_CenterAlign_CentersRunAroundGivenX`,
`TextRenderer_DrawText_RightAlign_PlacesLastGlyphEndAtGivenX`

Verifies all three `TextAlign` values: a `Left` run starts at the anchor `x`, a `Center` run is
centered on `x`, and a `Right` run ends at `x`.

#### CanvasNet-Rendering-TextRenderer-TransformComposition: DrawText Composes DrawingContext and Per-Glyph Pen Transforms

**Tests**: `TextRenderer_DrawText_UnderTranslatedDrawingContext_ShiftsGlyphsByTranslation`,
`TextRenderer_DrawText_UnderRotatedDrawingContext_MatchesManuallyPreTransformedGlyphFill`

Verifies text moves with the drawing-context transform under translation, and that text drawn under a
rotated drawing context matches a manually pre-transformed glyph fill through the static `PathFiller`,
catching transform-composition-order and y-flip/rotation sign errors that a translation-only test
cannot.

#### CanvasNet-Rendering-TextRenderer-Validation: Invalid Arguments Are Rejected

**Tests**: `TextRenderer_MeasureText_NullText_ThrowsArgumentNullException`,
`TextRenderer_MeasureText_NullFont_ThrowsArgumentNullException`,
`TextRenderer_MeasureText_NonFiniteSize_ThrowsArgumentOutOfRangeException`,
`TextRenderer_DrawText_NullText_ThrowsArgumentNullException`,
`TextRenderer_DrawText_NullFont_ThrowsArgumentNullException`,
`TextRenderer_DrawText_InvalidAlign_ThrowsArgumentOutOfRangeException`

Verifies `null` text or `null` font arguments are rejected with `ArgumentNullException`, a
non-finite size argument is rejected with `ArgumentOutOfRangeException`, and an undefined
`TextAlign` value is rejected with `ArgumentOutOfRangeException`.

#### CanvasNet-Rendering-TextRenderer-TextPath: CreateTextPath Returns One Outline Path Matching Drawn and Measured Text

**Tests**: `TextRenderer_CreateTextPath_LeftAlign_MatchesGlyphOutlinesPlacedAtPenWithKerning`,
`TextRenderer_CreateTextPath_CenterAlign_ShiftsRunByHalfMeasuredWidth`,
`TextRenderer_CreateTextPath_RightAlign_ShiftsRunByFullMeasuredWidth`,
`TextRenderer_CreateTextPath_WhitespaceOnlyText_ReturnsEmptyPath`,
`TextRenderer_CreateTextPath_EmptyText_ReturnsEmptyPath`,
`TextRenderer_CreateTextPath_MatchesLegacyGlyphRunOracle`

Verifies the pen position (advance plus kerning), baseline placement, and y-flip of every glyph
outline against hand-computed values; that center and right alignment shift the run by half and by
the whole measured width; that text with no contours yields the empty path; and that the result is
bit-for-bit identical to the independent oracle described under Verification Approach.

#### CanvasNet-Rendering-TextRenderer-TextPathValidation: CreateTextPath Rejects Invalid Arguments

**Tests**: `TextRenderer_CreateTextPath_NullText_ThrowsArgumentNullException`,
`TextRenderer_CreateTextPath_NullFont_ThrowsArgumentNullException`,
`TextRenderer_CreateTextPath_NonPositiveOrNonFiniteSize_ThrowsArgumentOutOfRangeException`,
`TextRenderer_CreateTextPath_InvalidAlign_ThrowsArgumentOutOfRangeException`

Verifies a `null` text or font is rejected with `ArgumentNullException`, a size of zero, a
negative size, NaN, or infinity with `ArgumentOutOfRangeException`, and an undefined `TextAlign`
value with `ArgumentOutOfRangeException`.

#### CanvasNet-Rendering-TextRenderer-TruncateToWidth: TruncateToWidth Cuts at Whole Characters and Appends the Ellipsis

**Tests**: `TextRenderer_TruncateToWidth_TextFits_ReturnsTextUnchanged`,
`TextRenderer_TruncateToWidth_TextTooWide_ReturnsLongestPrefixPlusEllipsisThatFits`,
`TextRenderer_TruncateToWidth_AsciiEllipsis_MatchesLegacyChartsAlgorithmAcrossWidthSweep`,
`TextRenderer_TruncateToWidth_EllipsisAloneDoesNotFit_ReturnsEmptyString`,
`TextRenderer_TruncateToWidth_EmptyEllipsis_CutsWithoutSuffix`,
`TextRenderer_TruncateToWidth_SurrogatePair_IsNeverSplit`,
`TextRenderer_TruncateToWidth_LoneSurrogate_IsNormalizedToReplacementCharacter`,
`TextRenderer_TruncateToWidth_TrailingWhitespace_IsKeptInPrefix`,
`TextRenderer_TruncateToWidth_DefaultEllipsis_IsHorizontalEllipsisCharacter`,
`TextRenderer_TruncateToWidth_NaNMaxWidth_ReturnsEmptyString`,
`TextRenderer_TruncateToWidth_NegativeMaxWidth_ReturnsEmptyString`,
`TextRenderer_TruncateToWidth_EmptyText_ReturnsEmptyString`

Verifies that a text at or under the budget is returned as the same instance; that a too-wide text is
cut to the longest beginning that fits with the ellipsis; the equivalence with the previous chart algorithm
across a width sweep; the empty result when not even the ellipsis fits and for a `NaN` or negative budget;
the plain cut for an empty ellipsis; that a surrogate pair is never split, an unpaired surrogate becomes
U+FFFD, and trailing white space is kept; that the default ellipsis is U+2026; and that empty text stays empty.

#### CanvasNet-Rendering-TextRenderer-TruncateToWidthValidation: TruncateToWidth Rejects Invalid Arguments

**Tests**: `TextRenderer_TruncateToWidth_NullText_ThrowsArgumentNullException`,
`TextRenderer_TruncateToWidth_NullFont_ThrowsArgumentNullException`,
`TextRenderer_TruncateToWidth_NullEllipsis_ThrowsArgumentNullException`,
`TextRenderer_TruncateToWidth_NonPositiveSize_ThrowsArgumentOutOfRangeException`

Verifies that a `null` text, font, or ellipsis is rejected with `ArgumentNullException` naming the
parameter, and that a size of zero, a negative size, NaN, or infinity is rejected with
`ArgumentOutOfRangeException` even when the text would fit the budget.

#### CanvasNet-Rendering-TextRenderer-GlyphFallback: Measure, Draw, Path, And Truncation Agree On Fallback Glyphs

**Tests**: `TextRenderer_MeasureText_CharacterMissingInPrimary_UsesFallbackAdvance`,
`TextRenderer_MeasureText_MixedRun_IsSumOfPartsWithoutCrossFontKerning`,
`TextRenderer_DrawText_CharacterMissingInPrimary_DrawsFallbackGlyphNotNotdefBox`,
`TextRenderer_DrawText_EmojiOrSymbolMissingInLiberation_RendersGlyphFromChain`,
`TextRenderer_MeasureText_LatinEmojiAndSymbol_IsSumOfPartsFromTheChain`,
`TextRenderer_CreateTextPath_CharacterCoveredByNoFont_UsesPrimaryNotdefOutline`,
`TextRenderer_CreateTextPath_MixedText_AgreesWithMeasureAndDraw`,
`TextRenderer_TruncateToWidth_FallbackCharacters_UseFallbackAdvances`,
`TextRenderer_MeasureText_MixedText_IsDeterministicAcrossThreads`,
`TextRenderer_DrawText_LiberationOnlyText_IsBitIdenticalToPreFallbackDigest`

Verifies, with the real Liberation Sans and the Noto fonts of the standard chain, that U+221D and U+226B measure with
the Noto Sans Math advance scaled by that font's own 1000 units per em (not the missing glyph's); that a
mixed run measures as the sum of its parts (no kerning across fonts), also for a run of Latin letters, an
emoji, and a symbol; that the fallback glyph is drawn as
ink that differs from the missing-glyph box of a character nothing covers; that an emoji (U+1F600, U+2705, from
Noto Emoji) and a symbol (U+2318, U+2764, from Noto Sans Symbols 2), which Liberation lacks, now render through the
chain with the fallback font's advance, outlines in the text path, and non-empty ink that is not the missing-glyph
box; that a character nothing covers
creates the primary font's missing-glyph outline; that the text path of mixed text lies within the
measured width for every alignment and that drawing is pixel-identical to a left-aligned draw at the
computed start; that truncation keeps whole fallback characters using their advances; and that repeated
and concurrent runs give identical widths and paths. A frozen SHA-256 digest of the measured widths and
the drawn pixels of Liberation-only text (kerning pairs, accents, the euro sign), computed from the code
before the fallback existed, proves that text the font covers is bit-identical. The existing legacy-oracle
test compares only texts the oracle (which has no fallback) can reproduce: texts the font covers or
no font of the chain covers (private-use characters).

#### CanvasNet-Rendering-TextRenderer-IgnorableCharacters: Invisible Characters Take No Glyph, Advance, Or Kerning

**Tests**: `TextRenderer_MeasureText_VariationSelectorBetweenLetters_EqualsPlainText`,
`TextRenderer_MeasureText_RealKerningPairAcrossIgnorable_EqualsPlainText`,
`TextRenderer_MeasureText_OnlyIgnorableCharacters_IsZero`,
`TextRenderer_DrawText_VariationSelectorAndZwj_DrawNothing`,
`TextRenderer_TruncateToWidth_IgnorableCharacters_TakeNoWidth`

Verifies that `"A\uFE0FA"`, `"A\u200DA"`, `"A\u200EA"`, and a selector plus joiner measure exactly like `"AA"`
in the synthetic font (whose `(A, A)` kerning pair and zero-advance missing glyph would give a different
width if the invisible character were drawn or separated the pair); that `"A\uFE0FV"` and `"A\u200DV"` measure
bit-identically to `"AV"` with the real Liberation Sans kerning pair; that text of only ignorable characters has
zero width; that drawing `"A\uFE0FA"` and the emoji-range sequence `"\u2764\u200D\u2764"` is pixel-identical to
the text without the invisible characters and that their text paths have the same number of subpaths (no
missing-glyph box); and that truncation fits text with ignorable characters exactly as measurement does. The
Liberation-only digest test of the glyph-fallback scenario above passes unchanged.

### Traceability

Every requirement in `docs/reqstream/canvas-net/rendering/text-renderer.yaml` links to one or
more of these tests.
