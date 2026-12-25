### FontChain Unit Verification Design

This document describes the unit-level verification strategy for the internal `FontChain` class.

#### Verification Approach

`FontChainTests.cs` uses the real Liberation, Noto Sans, Noto Sans Math, Noto Sans Symbols, Noto Emoji, and Montserrat
fonts of the `DemaConsulting.Fonts` packages, so the tests prove the behavior that users see. The code points
are chosen from a coverage measurement of the packaged faces (`FontFace.Covers`): U+1F600, U+1F680, and U+2705
are covered only by Noto Emoji; U+2318 and U+2764 first by Noto Sans Symbols 2 (U+2764 also by Noto Emoji, after
it); U+20E2 first by Noto Sans Symbols; U+221D and U+1D400 by Noto Sans Math; U+0915 and U+0370 by Noto Sans;
and U+10FFFD, U+E000, and U+0E01 by none. Liberation Sans or Liberation Serif Bold is the primary font of the
cache. A font that a caller parsed itself is a small synthetic TrueType font (`SyntheticFontBuilder`) that maps
only `A`, with a chosen `head.macStyle` (bold, italic) and `post` fixed-pitch flag, so that the candidates it
takes can be told from the style it declares. A face that can no longer be read is made by reading a font file
with `FontFace.FromFile` and deleting the file before the face is opened.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None; the fonts come from the font packages
- **Isolation**: The chain and the shared cache are process-wide, read-mostly, and thread-safe; the tests assert
  facts about the faces (their family and style, or identity with the cache's own instance) that do not depend on
  what else has been loaded

#### Acceptance Criteria

A unit test run passes when every scenario below passes, and when every named test method listed for each
requirement ID passes across every target framework and every operating system in this repository's CI matrix.

#### Test Scenarios

##### CanvasNet-Fonts-FontChain-StandardChain: The Chain And Its Order

**Tests**: `FontChain_Standard_HasPackageFacesInChainOrder`

Asserts 26 faces, twelve of them Liberation and six of them Montserrat, and the family order Liberation Sans, Serif,
Mono, Noto Sans, Noto Sans Math, Noto Sans Symbols, Noto Sans Symbols 2, Noto Emoji, Montserrat.

##### CanvasNet-Fonts-FontChain-MontserratFamily: The Montserrat Family

**Tests**: `FontChain_CreateResolver_MontserratFamily_ResolvesToMontserratFaceWithoutSystemFonts`

With the default resolver options (no installed font), asserts that `Montserrat` resolves to the Montserrat Regular
face, that `Montserrat, sans-serif` bold resolves to the Montserrat Bold face, that neither reports a failure, and that
the glyph for U+221D that a Liberation Sans primary lacks still comes from Noto Sans Math, not from Montserrat.

##### CanvasNet-Fonts-FontChain-LoadDefault: The Always-Available Default Fonts

**Tests**: `FontChain_LoadDefault_DesignAndStyle_ReturnsLiberationFaceOfThatFamilyAndStyle`,
`FontChain_LoadDefault_Weight_ReturnsLiberationFaceOfNearestWeight`

For all 16 combinations of serif, fixed-pitch, bold, and italic, asserts that the font comes from the
Liberation face of the expected family (Mono when fixed-pitch, else Serif when serif, else Sans) and style,
that the font itself reports the style and the fixed-pitch flag, that it maps `A`, and that it is the cached
font of its face. A second theory asserts that the font of a CSS weight is the cached font of the Liberation face of
the nearest weight: weights 1 to 500 give the regular faces and 600 to 1000 the bold faces, for the three designs,
upright and italic, and equal to what the bold-flag overload gives.

##### CanvasNet-Fonts-FontChain-LoadResolved: Resolver Results And Unreadable Faces

**Tests**: `FontChain_LoadResolved_UnreadableFace_FallsBackToDefaultOfSameWeightAndStyle`,
`FontChain_LoadResolved_UnreadableFaceOfAnyWeight_FallsBackToDefaultOfNearestWeight`,
`FontChain_Load_NullFace_ThrowsArgumentNullException`

Asserts that a resolver result whose face was read and whose file was then removed is replaced by the default
Liberation Sans face of its weight and style (bold italic), that a face restyled to the weights 300, 550 and 800 and
then removed is replaced by the regular, bold and bold default face (the nearest weight, which for 550 is not what the
bold flag would give), that a readable result is loaded as it is, and that
a `null` face or result is rejected.

##### CanvasNet-Fonts-FontChain-CreateResolver: The Resolver Over The Chain

**Tests**: `FontChain_CreateResolver_DefaultOptions_ResolvesGenericFamilyFromChain`,
`CanvasNet_SystemIntegration_ResolveFontFamilyList_ReturnsChainFontsAndFailureReason`

Asserts that `monospace` in italic resolves to the Liberation Mono Italic face from the chain with no failure,
and (system level) that an unknown family followed by `serif` resolves to Liberation Serif Bold with no failure
and an unknown family alone resolves to Liberation Sans with the failure `no such font family was found`. The selection
of a face by a CSS weight, and by the nearest weight, is verified through the shared requirements that this
requirement has as children (`FontsPackage_Resolve_WeightRequest_SelectsFaceOfThatWeight` and
`FontsPackage_Resolve_WeightMissingFromFamily_SelectsNearestWeightByCss`).

##### CanvasNet-Fonts-FontChain-InstalledFonts: The Installed Font That Matches A Family Hint

**Tests**: `FontChain_TryLoadInstalled_InstalledFamily_LoadsTheMatchedInstalledFace`,
`FontChain_LoadInstalledOrDefault_MadeUpFamily_GivesUsableFont`,
`FontChain_LoadInstalledOrDefault_NoInstalledMatch_IsTheStandardDefaultFace`,
`FontChain_Load_InstalledCollectionMember_LoadsThroughFaceIndex`,
`FontChain_TryLoadInstalled_WeightOverload_AgreesWithBoldFlagAtRegularAndBold`,
`FontChain_LoadInstalledOrDefault_WeightOverload_NoInstalledMatch_IsTheDefaultFaceOfTheNearestWeight`

The tests run on every runner and strengthen their assertions with what the machine has: when a platform-typical
family (Arial, Helvetica, Liberation Sans, DejaVu Sans, Nimbus Sans, Segoe UI) is installed, its own family name loads
the matched face (identified through the cache's face of the font); when none is, a made-up name has no match. A
made-up family always gives a usable font, the default Liberation face when no installed font matches, and a member of
an installed collection (a face index above zero), when the machine has one, loads and is shared by the cache. The
weight overloads give the same font as the bold flag at the weights 400 and 700, and, with no installed match, the
default face of the nearest weight (800 bold, 300 regular).

##### CanvasNet-Fonts-FontChain-ResolvePrimary: The Primary Font Where It Has The Glyph

**Tests**: `FontChain_Resolve_PrimaryCoversCodePoint_ReturnsPrimaryAndItsGlyph`,
`TextRenderer_DrawText_LiberationOnlyText_IsBitIdenticalToPreFallbackDigest`

Asserts that `A` resolves to the primary font and its own glyph, and (through `TextRenderer`) that text that
Liberation Sans covers is measured and drawn bit-identically to the digest taken before any fallback existed.

##### CanvasNet-Fonts-FontChain-ResolveFallback: The Chain Supplies What The Primary Font Lacks

**Tests**: `FontChain_Resolve_LiberationPrimaryAndEmoji_ResolvesToNotoEmoji`,
`FontChain_Resolve_LiberationPrimaryAndSymbol_ResolvesThroughSymbolsFonts`,
`FontChain_Resolve_LiberationPrimaryAndMathOrScript_ResolvesToCoveringStage`,
`FontChain_Resolve_ExplicitChain_UsesThatChain`

Asserts, after checking that the primary has no glyph, that emoji resolve to the Noto Emoji font with a
non-zero glyph, that symbols resolve to Noto Sans Symbols 2 (U+2318, U+2764) or Noto Sans Symbols (U+20E2), that
mathematical characters resolve to Noto Sans Math and a Devanagari and a Greek and Coptic character to Noto Sans,
and that an explicit empty chain finds nothing where the standard chain finds the emoji.

##### CanvasNet-Fonts-FontChain-ResolveUncovered: What Nothing Covers Stays Missing

**Tests**: `FontChain_Resolve_CodePointNobodyCovers_ReturnsPrimaryWithGlyphZero`

Asserts that U+10FFFD, U+E000, and U+0E01 resolve to the primary font with glyph 0, both for a cache font and
for a font that a caller parsed itself.

##### CanvasNet-Fonts-FontChain-ResolveInvisible: Invisible Characters Never Fall Back

**Tests**: `FontChain_Resolve_WhitespaceOrIgnorable_NeverFallsBack`

With a font that maps only `A`, asserts that the space, the no-break space, the zero-width space and joiner, and
a variation selector (all covered by fonts of the chain) resolve to that font with glyph 0.

##### CanvasNet-Fonts-FontChain-ResolveCandidates: Candidates Follow The Primary Font

**Tests**: `FontChain_Resolve_FontOfCache_TakesCandidatesOfItsFace`,
`FontChain_Resolve_UserParsedFont_TakesStyleBasedCandidates`

Asserts that for Noto Sans Symbols 2 loaded from the cache the font chosen for a Devanagari character is the
first covering face of `GetCandidates` of that face; and that for caller-parsed fonts that declare bold,
italic, bold italic, or fixed-pitch, a letter that they lack resolves to the Liberation Sans face of that
style (or Liberation Mono for a fixed-pitch font).

##### CanvasNet-Fonts-FontChain-FindMissing: Reporting What Stays Missing

**Tests**: `FontChain_FindMissing_TextWithUncoveredCharacters_ListsDistinctAscendingCodePoints`

Asserts that text with Latin letters, a mathematical sign, a symbol, an emoji, and a Devanagari letter reports
nothing; that the same text with U+E001, U+10FFFD, U+E001, and U+E000 added reports exactly
`[U+E000, U+E001, U+10FFFD]`; that a text of invisible characters and `A` reports nothing for the synthetic
font; and that empty text reports nothing.

##### CanvasNet-Fonts-FontChain-ArgumentValidation: Null Arguments Are Rejected

**Tests**: `FontChain_Resolve_NullArguments_ThrowArgumentNullException`,
`FontChain_Load_NullFace_ThrowsArgumentNullException`,
`FontChain_LoadResolved_UnreadableFace_FallsBackToDefaultOfSameWeightAndStyle`

Asserts the exception type and parameter name for a `null` primary font, chain, text, face, and resolver
result.

#### Requirements Coverage

The requirements state the behavior that a user or a sibling package sees (the same fallback fonts in the same
fixed order on every machine, a usable font for every design and style, text that is still drawn when a face cannot
be read, text the chosen font lacks drawn with a font that has the glyph); the exact values that the tests above
assert are stated in the scenarios and in the unit design: the standard chain has 26 faces in the order Liberation
Sans, Serif, Mono (twelve faces), Noto Sans (four), Noto Sans Math, Noto Sans Symbols, Noto Sans Symbols 2, Noto
Emoji, Montserrat (six);
the default fonts cover 16 combinations of serif, fixed-pitch, bold, and italic; and the candidates are tried in
chain order. The twelve unit requirements are verified by the scenarios above; the subsystem requirements
`CanvasNet-Fonts-FontResolution` and `CanvasNet-Fonts-GlyphFallback` are verified through them and through the
`TextRenderer` scenarios (`CanvasNet-Rendering-TextRenderer-GlyphFallback`,
`CanvasNet-Rendering-TextRenderer-IgnorableCharacters`) that use the chain.
