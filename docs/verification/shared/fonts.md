## Fonts Verification

This document provides the verification evidence for the Fonts Shared Package (`DemaConsulting.Fonts` and the data
packages `DemaConsulting.Fonts.Liberation`, `.NotoSans`, `.NotoMath`, `.NotoSymbols`, `.NotoEmoji` and `.Montserrat`).
Its requirements are in `docs/reqstream/shared/fonts.yaml`; its integration design is in `docs/design/shared/fonts.md`.

### Required Functionality

CanvasNet draws all of its text with fonts that come from the Fonts packages: the font data, the resolution of a CSS
family list to a face, the default fallback chain, the per-character glyph fallback, the coverage of a face, the
identity of a face as a cache key and the license text that ships with the fonts. Each of these advertised features
must work as stated for the text paths of every CanvasNet package to produce the same output on every machine.

### Verification Approach

The internal test suite of Fonts belongs to the repository that produces it. In this repository Fonts is verified
through downstream tests in `DemaConsulting.CanvasNet.Tests` (`Fonts/FontsPackageTests.cs`). Each test uses the
package API the way CanvasNet does and, where practical, goes through CanvasNet's own use of it:
`TrueTypeFont.Load(FontFace)` for the parsed font, the internal `FontChain` bridge for the chain, the resolver and the
glyph lookup, and `TextRenderer.MeasureText` for the layout of fallback text. The expected values are derived
independently of the package: the face of each combination is named from the documented family order, advances
are read from the parsed font of the expected face, and the coverage of the package is compared with CanvasNet's own
character-map reader (`TrueTypeFont.GetGlyphIndex`), which is a separate implementation.

Each requirement names the tests that evidence it; every test below is an executable test that exists in
`DemaConsulting.CanvasNet.Tests`, and no behavior is evidenced by reasoning alone. The tests do not depend on the
fonts installed on the machine, except the two system-font tests, whose assertions adapt to the machine: they use
`SystemFontCatalog.Faces` of the package as their reference, and on a machine without a usable installed font they
prove the failure and default path instead.

### Test Scenarios

#### CanvasNet-Shared-Fonts-FontSelectionFirstFamily

**Tests**: `FontsPackage_Resolve_CssFamilyList_FirstResolvableFamilyWins`

**Scenario**: A resolver over the standard chain resolves a list whose first family does not exist and whose second
is Liberation Serif.

**Expected**: The face of the second family (the same parsed font as `TrueTypeFont.Load` of Liberation Serif
Regular) with no failure.

#### CanvasNet-Shared-Fonts-FontSelectionStyle

**Tests**: `FontsPackage_Resolve_BoldItalicRequest_SelectsStyledFace`

**Scenario**: A bold italic request for Liberation Mono is resolved.

**Expected**: The bold italic face of Liberation Mono whose parsed font reports bold, italic and fixed pitch.

#### CanvasNet-Shared-Fonts-FontSelectionWeight

**Tests**: `FontsPackage_Resolve_WeightRequest_SelectsFaceOfThatWeight`

**Scenario**: A resolver over the standard chain with the default options resolves the family Montserrat at the
weights 300, 400, 700 and 800 (and 700 italic), and with the bold flag false and true.

**Expected**: The Light, Regular, Bold, ExtraBold and Bold Italic faces, no failure, `ResolvedFont.Weight` 300 and 800
for the first and last, and the faces of weights 400 and 700 equal to the faces that the flags give.

#### CanvasNet-Shared-Fonts-FontSelectionNearestWeight

**Tests**: `FontsPackage_Resolve_WeightMissingFromFamily_SelectsNearestWeightByCss`

**Scenario**: Weights that the family lacks are resolved for Montserrat (300, 400, 700, 800; italic at 400 and 700) and
for Liberation Sans (400, 700).

**Expected**: By the CSS Fonts Level 4 rule: Montserrat 100, 200 and 350 give Light, 450 and 500 give Regular, 600 gives
Bold and 900 gives ExtraBold; italic 300 gives Italic and italic 800 gives Bold Italic; Liberation Sans 300 and 500 give
Regular, and 550, 600 and 900 give Bold.

#### CanvasNet-Shared-Fonts-FontSelectionGenericFamilies

**Tests**: `FontsPackage_Resolve_GenericKeyword_MapsToLiberationFace`

**Scenario**: The keywords `sans-serif`, `serif` and `monospace` are resolved with the default options.

**Expected**: Liberation Sans, Liberation Serif and Liberation Mono, source bundled, no failure.

#### CanvasNet-Shared-Fonts-FontSelectionCommonAliasesEnabled

**Tests**: `FontsPackage_Resolve_CommonAliasWithOptionSet_MapsToLiberationFace`

**Scenario**: Arial, Helvetica, Times New Roman and Courier New are resolved by a resolver with
`MapCommonAliasesToBundled`.

**Expected**: The Liberation face of the design of the alias (Sans, Sans, Serif and Mono) and no failure.

#### CanvasNet-Shared-Fonts-FontSelectionCommonAliasesDisabled

**Tests**: `FontsPackage_Resolve_CommonAliasWithOptionNotSet_ReportsFailureAndGivesDefaultFace`

**Scenario**: The same four aliases are resolved by a resolver with the default options.

**Expected**: A failure for each alias and the default face (Liberation Sans Regular).

#### CanvasNet-Shared-Fonts-FontSelectionUnknownFamilyFailure

**Tests**: `FontsPackage_Resolve_UnknownFamily_ReportsFailureText`

**Scenario**: A family that exists nowhere is resolved regular and bold.

**Expected**: A non-empty failure text for both.

#### CanvasNet-Shared-Fonts-FontSelectionUnknownFamilyDefaultFace

**Tests**: `FontsPackage_Resolve_UnknownFamily_GivesDefaultFaceOfRequestedStyle`

**Scenario**: A family that exists nowhere is resolved regular and bold.

**Expected**: Liberation Sans Regular or Bold, the regular one being the same parsed font as `FontChain.LoadResolved`
gives.

#### CanvasNet-Shared-Fonts-FontSelectionEmptyFamilyList

**Tests**: `FontsPackage_Resolve_EmptyFamilyList_GivesDefaultFace`

**Scenario**: A null and an empty list are resolved.

**Expected**: Liberation Sans Regular without a failure for both.

#### CanvasNet-Shared-Fonts-FontSelectionSystemFontsOptIn

**Tests**: `FontsPackage_Resolve_SystemFontsNotRequested_NeverUsesInstalledFont`

**Scenario**: The families of up to 25 installed fonts are resolved with the default options.

**Expected**: No result has the source system.

#### CanvasNet-Shared-Fonts-FontSelectionSystemFontsByFamily

**Tests**: `FontsPackage_Resolve_SystemFontsRequested_FindsInstalledFontByFamily`

**Scenario**: An installed family that is no chain family, generic family or alias is resolved with `UseSystemFonts`.

**Expected**: A system face of that family and no failure (or, on a machine with no such font, the default face with a
failure).

#### CanvasNet-Shared-Fonts-ChainFamilyOrder

**Tests**: `FontsPackage_CreateStandard_Collections_GivesDocumentedFamilyOrder`

**Scenario**: The chain is created from the six collections in the documented order and compared with
`FontChain.Standard`.

**Expected**: The families in stage order are Liberation Sans, Serif, Mono, Noto Sans, Noto Sans Math, Noto Sans
Symbols, Noto Sans Symbols 2 and Noto Emoji, then Montserrat, which is not a standard stage (seven stages, 26
faces), identical to CanvasNet's chain.

#### CanvasNet-Shared-Fonts-ChainArgumentOrderIndependent

**Tests**: `FontsPackage_CreateStandard_ReversedCollections_GivesSameChain`

**Scenario**: The chain is created from the six collections in the documented and in the reverse order.

**Expected**: The same faces in the same order.

#### CanvasNet-Shared-Fonts-ChainEarlierStageWins

**Tests**: `FontsPackage_CreateStandard_CharacterCoveredByTwoStages_EarlierStageWins`

**Scenario**: The check mark U+2713, covered by Noto Sans Math and Noto Sans Symbols 2, is resolved for a Liberation
primary.

**Expected**: The glyph comes from Noto Sans Math, through the package and through `FontChain.Resolve`.

#### CanvasNet-Shared-Fonts-DefaultFace

**Tests**: `FontsPackage_FindDefault_DesignAndStyle_GivesLiberationFace`

**Scenario**: A theory over the 16 combinations of serif, fixed pitch, bold and italic.

**Expected**: The Liberation Sans, Serif or Mono face of the style (fixed pitch winning over serif), identical to
`FontChain.LoadDefault` and `TrueTypeFont.Load` of that face, with the bold, italic and fixed-pitch flags of the
combination.

#### CanvasNet-Shared-Fonts-DefaultFaceByWeight

**Tests**: `FontsPackage_FindDefault_Weight_GivesNearestLiberationFace`

**Scenario**: `FindDefault` is asked for the weights 300, 400, 700 and 800 for the three designs, upright and italic.

**Expected**: The faces that the bold flag gives: weights 300 and 400 the regular faces, 700 and 800 the bold faces.

#### CanvasNet-Shared-Fonts-CandidatesForFaceBestPerStage

**Tests**: `FontsPackage_GetCandidates_Face_GivesBestFacePerStageWithoutTheFace`

**Scenario**: The candidates of Liberation Serif Bold and of Noto Sans are listed.

**Expected**: For the Liberation face its own stage offers nothing and the later stages follow in order (Noto Sans
Bold, the Noto Math, Symbols, Symbols 2 and Emoji faces, then Montserrat Bold); Noto Sans gets Liberation Sans Regular
first and never itself, six candidates in all.

#### CanvasNet-Shared-Fonts-CandidatesFollowPrimaryStyle

**Tests**: `FontsPackage_Resolve_StyledPrimary_FallbackFollowsPrimaryStyleInLiberation`

**Scenario**: A letter that a regular and a bold italic emoji primary lack is resolved.

**Expected**: The Liberation face of the fallback is the regular one for the regular primary and Liberation Sans Bold
Italic for the bold italic primary.

#### CanvasNet-Shared-Fonts-CandidatesForDesign

**Tests**: `FontsPackage_GetCandidates_DesignAndStyleFlags_GivesLiberationFaceFirst`,
`FontsPackage_GetCandidates_FontWithoutFace_FallsBackToLiberationByItsFlags`

**Scenario**: The candidates for bold monospace, italic serif and plain sans flags are listed; an emoji font that
CanvasNet parsed from a stream (no face) is asked for a letter it lacks.

**Expected**: The first candidate is Liberation Mono Bold, Serif Italic and Sans Regular, then the six later stages in
order; the letter comes from the parsed font of Liberation Sans Regular.

#### CanvasNet-Shared-Fonts-GlyphFallbackKeepsPrimary

**Tests**: `FontsPackage_Resolve_CharacterCoveredByPrimary_KeepsPrimaryFace`

**Scenario**: A letter is resolved for a Liberation Serif Bold primary through the package and `FontChain.Resolve`.

**Expected**: The primary face (and the parsed font of it), covered, with a non-zero glyph.

#### CanvasNet-Shared-Fonts-GlyphFallbackUsesChainFace

**Tests**: `FontsPackage_Resolve_CharacterMissingFromPrimary_UsesCoveringChainFaceInTextRenderer`

**Scenario**: U+221D is resolved for a Liberation Sans primary, which does not cover it, and then measured with
`TextRenderer.MeasureText`.

**Expected**: Noto Sans Math, covered, and a measured width equal to the advance of that glyph at the size.

#### CanvasNet-Shared-Fonts-GlyphFallbackUncovered

**Tests**: `FontsPackage_Resolve_CharacterNoFaceCovers_StaysUncoveredWithPrimary`

**Scenario**: U+10FFFD, which no face covers, is resolved for a Liberation Sans primary.

**Expected**: The primary face, not covered, with glyph index 0 in CanvasNet.

#### CanvasNet-Shared-Fonts-GlyphFallbackRunsContiguous

**Tests**: `FontsPackage_SplitRuns_MixedText_RunsAreContiguousAndCoverText`

**Scenario**: A text with Latin, a math operator and an emoji (a surrogate pair) is split.

**Expected**: Non-empty runs, each starting where the one before ended, whose lengths add up to the text length; the
first three runs hold `ab`, the operator and `cd`.

#### CanvasNet-Shared-Fonts-GlyphFallbackRunFaces

**Tests**: `FontsPackage_SplitRuns_MixedText_RunsHaveResolvedFaces`

**Scenario**: The same text is split and the face of each run is compared with CanvasNet's own resolution.

**Expected**: Liberation Sans, Noto Sans Math and Liberation Sans for the first three runs, one Noto Emoji run for the
emoji, every run covered, and for every run the parsed font of its face is the font that `FontChain.Resolve` gives
for its first code point.

#### CanvasNet-Shared-Fonts-GlyphFallbackRunSurrogatePair

**Tests**: `FontsPackage_SplitRuns_SurrogatePairEmoji_StaysInOneRun`

**Scenario**: An emoji (a surrogate pair) between two Latin letters is split.

**Expected**: Three runs; the middle one holds both UTF-16 units of the emoji and has the Noto Emoji face.

#### CanvasNet-Shared-Fonts-GlyphFallbackRunCombiningMark

**Tests**: `FontsPackage_SplitRuns_CombiningMark_StaysWithPreviousRun`

**Scenario**: A math operator followed by the combining enclosing key cap U+20E3 and a Latin letter are split.

**Expected**: Three runs; the middle one holds the operator and the mark, and the last has the primary face.

#### CanvasNet-Shared-Fonts-GlyphFallbackRunJoiner

**Tests**: `FontsPackage_SplitRuns_Joiner_StaysWithPreviousRun`

**Scenario**: A math operator followed by a zero width joiner and a Latin letter are split.

**Expected**: Three runs; the middle one holds the operator and the joiner, and the last has the primary face.

#### CanvasNet-Shared-Fonts-GlyphFallbackRunWhiteSpace

**Tests**: `FontsPackage_SplitRuns_WhiteSpace_FollowsThePrimaryFace`

**Scenario**: A space between two math operators is split.

**Expected**: Three runs: Noto Sans Math, the space with the Liberation Sans primary face, and Noto Sans Math.

#### CanvasNet-Shared-Fonts-GlyphFallbackRunsEmptyText

**Tests**: `FontsPackage_SplitRuns_EmptyText_GivesNoRuns`

**Scenario**: An empty text is split.

**Expected**: No run.

#### CanvasNet-Shared-Fonts-GlyphFallbackFindMissingUncovered

**Tests**: `FontsPackage_FindMissing_UncoveredCharacter_IsListed`

**Scenario**: A text with a fallback-covered operator and an uncovered character is checked by the package and by
`FontChain.FindMissing`.

**Expected**: Only the uncovered code point is listed, by both.

#### CanvasNet-Shared-Fonts-GlyphFallbackFindMissingInvisible

**Tests**: `FontsPackage_FindMissing_InvisibleCharacter_IsNotListed`

**Scenario**: A text with a fallback-covered operator, a joiner, a variation selector and a bidirectional mark is
checked by the package and by `FontChain.FindMissing`.

**Expected**: Nothing is listed, by both.

#### CanvasNet-Shared-Fonts-GlyphClassificationIgnorable

**Tests**: `FontsPackage_IsIgnorable_InvisibleCodePoint_IsIgnorableAndNeedsNoGlyph`

**Scenario**: A theory classifies the zero width space, the joiner, a variation selector, the soft hyphen, the BOM, a
control character, a surrogate, an out-of-range value and a negative value.

**Expected**: Each is ignorable and needs no glyph.

#### CanvasNet-Shared-Fonts-GlyphClassificationWhiteSpace

**Tests**: `FontsPackage_NeedsGlyph_WhiteSpace_NeedsNoGlyphAndIsNotIgnorable`

**Scenario**: A theory classifies a space, a tab and a no-break space.

**Expected**: Each needs no glyph and is not ignorable.

#### CanvasNet-Shared-Fonts-GlyphClassificationVisible

**Tests**: `FontsPackage_NeedsGlyph_VisibleCharacter_NeedsGlyphAndIsNotIgnorable`

**Scenario**: A theory classifies a Latin letter, a math operator and an emoji.

**Expected**: Each needs a glyph and is not ignorable.

#### CanvasNet-Shared-Fonts-GlyphIgnorableNotReplaced

**Tests**: `FontsPackage_Resolve_IgnorableCharacter_IsNeverReplacedByFallback`

**Scenario**: A joiner, a variation selector, a bidirectional mark and a control character are resolved for a primary
that does not map them.

**Expected**: The primary face, not covered, for each.

#### CanvasNet-Shared-Fonts-GlyphIgnorableNoAdvance

**Tests**: `FontsPackage_IsIgnorable_JoinerAndVariationSelector_TakeNoAdvanceInTextRenderer`

**Scenario**: A text with invisible characters and the same text without them are measured with
`TextRenderer.MeasureText`.

**Expected**: The two widths are equal.

#### CanvasNet-Shared-Fonts-CoverageAgreesWithGlyphMapping

**Tests**: `FontsPackage_Covers_EveryChainFace_AgreesWithParsedFontGlyphMapping`

**Scenario**: For each of the 26 faces of the chain, `Covers` is compared with `TrueTypeFont.GetGlyphIndex != 0` for
about 24,000 code points (U+0020 to U+2FFF, U+E000 to U+FFFF and U+1F000 to U+1FFFF).

**Expected**: No disagreement.

#### CanvasNet-Shared-Fonts-CoverageDesignedRanges

**Tests**: `FontsPackage_Covers_DocumentedRanges_ReportedByTheOwningFaces`

**Scenario**: One character of each designed range is checked against its owning face.

**Expected**: Latin is covered by Liberation, the proportional-to sign by Noto Sans Math, the check mark by Noto Sans
Symbols 2 and the grinning face by Noto Emoji (and not by Liberation).

#### CanvasNet-Shared-Fonts-FaceEquality

**Tests**: `FontsPackage_FontFace_EqualFaces_AreEqualAndShareParsedFont`

**Scenario**: The same face is reached directly and through `FontCollection.Find`.

**Expected**: The faces are equal with equal hash codes and `TrueTypeFont.Load` returns the same instance.

#### CanvasNet-Shared-Fonts-FaceInequality

**Tests**: `FontsPackage_FontFace_DifferentFaces_AreNotEqual`

**Scenario**: A restyled copy, a renamed copy and faces of other data are compared with a face.

**Expected**: All differ, and a face is not equal to null.

#### CanvasNet-Shared-Fonts-FaceDataParses

**Tests**: `FontsPackage_Open_EveryChainFace_ParsesIntoTrueTypeFont`

**Scenario**: Every face of the chain is parsed from its `Open()` stream and `FaceIndex`.

**Expected**: A usable font with the bold, italic and fixed-pitch flags of the face and the same glyph mapping as the
cached font.

#### CanvasNet-Shared-Fonts-FaceDataIndexAndLength

**Tests**: `FontsPackage_FaceData_EmbeddedFace_HasFaceIndexAndLength`

**Scenario**: The data of the Noto Sans Math face is read.

**Expected**: Face index 0 and a length equal to the number of bytes read.

#### CanvasNet-Shared-Fonts-FaceDataFileName

**Tests**: `FontsPackage_FaceData_EmbeddedFace_HasFileName`

**Scenario**: The file name of the Noto Sans Math face is read.

**Expected**: `NotoSansMath-Regular.ttf`.

#### CanvasNet-Shared-Fonts-FaceDataChecksum

**Tests**: `FontsPackage_FaceData_EmbeddedFace_HasChecksum`

**Scenario**: The checksum of the Noto Sans Math face is read.

**Expected**: A 64-character checksum.

#### CanvasNet-Shared-Fonts-LicenseText

**Tests**: `FontsPackage_Collection_EachDataPackage_ExposesLicenseText`

**Scenario**: The six collections are read.

**Expected**: Each `LicenseText` contains the SIL Open Font License and each collection has faces.

#### CanvasNet-Shared-Fonts-Provenance

**Tests**: `FontsPackage_Collection_EachDataPackage_ExposesProvenance`

**Scenario**: The six collections are read.

**Expected**: Each `Provenance` is not empty.

#### CanvasNet-Shared-Fonts-LicenseIdentifierLiberation

**Tests**: `FontsPackage_License_EveryLiberationFace_ReportsOpenFontLicenseWithReservedFontName`

**Scenario**: The `License` of the 12 Liberation faces of the chain is read.

**Expected**: `OFL-1.1-RFN` for each.

#### CanvasNet-Shared-Fonts-LicenseIdentifierNoto

**Tests**: `FontsPackage_License_EveryNotoFace_ReportsOpenFontLicenseWithoutReservedFontName`

**Scenario**: The `License` of the 8 Noto faces of the chain (the four Noto Sans faces, Math, Symbols, Symbols 2 and
Emoji) is read.

**Expected**: `OFL-1.1-no-RFN` for each.

#### CanvasNet-Shared-Fonts-LicenseIdentifierMontserrat

**Tests**: `FontsPackage_License_EveryMontserratFace_ReportsOpenFontLicenseWithoutReservedFontName`

**Scenario**: The `License` of the 6 Montserrat faces of the chain is read.

**Expected**: `OFL-1.1-no-RFN` for each.

#### CanvasNet-Shared-Fonts-MontserratFaces

**Tests**: `FontsPackage_Montserrat_Collection_OffersSixFacesWithTheirWeights`

**Scenario**: The Montserrat collection is asked for the family Montserrat at weights 300, 400, 700 and 800 upright
and at 400 and 700 italic, and every face is parsed by CanvasNet.

**Expected**: Six faces of the family, found as Light, Regular, Bold, ExtraBold, Italic and Bold Italic with the
weights 300, 400, 700, 800, 400 and 700, each with a glyph for `H`.
