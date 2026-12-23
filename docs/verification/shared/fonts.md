## Fonts Verification

This document provides the verification evidence for the Fonts Shared Package (`DemaConsulting.Fonts` and the data
packages `DemaConsulting.Fonts.Liberation`, `.NotoSans`, `.NotoMath`, `.NotoSymbols` and `.NotoEmoji`). Its
requirements are in `docs/reqstream/shared/fonts.yaml`; its integration design is in `docs/design/shared/fonts.md`.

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

#### CanvasNet-Shared-Fonts-FontSelection

**Tests**: `FontsPackage_Resolve_CssFamilyList_FirstResolvableFamilyWins`,
`FontsPackage_Resolve_BoldItalicRequest_SelectsStyledFace`

**Scenario**: A resolver over the standard chain resolves a list whose first family does not exist and whose second
is Liberation Serif, and a bold italic request for Liberation Mono.

**Expected**: The face of the second family (the same parsed font as `TrueTypeFont.Load` of Liberation Serif
Regular) with no failure, and the bold italic face of Liberation Mono whose parsed font reports bold, italic and fixed
pitch.

#### CanvasNet-Shared-Fonts-FontSelectionGenericFamilies

**Tests**: `FontsPackage_Resolve_GenericKeyword_MapsToLiberationFace`

**Scenario**: The keywords `sans-serif`, `serif` and `monospace` are resolved with the default options.

**Expected**: Liberation Sans, Liberation Serif and Liberation Mono, source bundled, no failure.

#### CanvasNet-Shared-Fonts-FontSelectionCommonAliases

**Tests**: `FontsPackage_Resolve_CommonAlias_MapsToLiberationFaceOnlyWhenEnabled`

**Scenario**: Arial, Helvetica, Times New Roman and Courier New are resolved by a resolver with
`MapCommonAliasesToBundled` and by one without.

**Expected**: With the option, the Liberation face of the design of the alias and no failure; without it, a failure
and the default face.

#### CanvasNet-Shared-Fonts-FontSelectionUnknownFamily

**Tests**: `FontsPackage_Resolve_UnknownFamily_ReportsFailureAndGivesDefaultFace`,
`FontsPackage_Resolve_EmptyFamilyList_GivesDefaultFace`

**Scenario**: A family that exists nowhere is resolved regular and bold; a null and an empty list are resolved.

**Expected**: A non-empty failure text and Liberation Sans Regular or Bold for the unknown family; Liberation Sans
Regular without a failure for the null and the empty list.

#### CanvasNet-Shared-Fonts-FontSelectionSystemFonts

**Tests**: `FontsPackage_Resolve_SystemFontsNotRequested_NeverUsesInstalledFont`,
`FontsPackage_Resolve_SystemFontsRequested_FindsInstalledFontByFamily`

**Scenario**: The families of up to 25 installed fonts are resolved with the default options; then an installed family
that is no chain family, generic family or alias is resolved with `UseSystemFonts`.

**Expected**: No result has the source system without the option; with it the installed family resolves to a system
face of that family (or, on a machine with no such font, to the default face with a failure).

#### CanvasNet-Shared-Fonts-ChainOrder

**Tests**: `FontsPackage_CreateStandard_Collections_GivesDocumentedFamilyOrder`,
`FontsPackage_CreateStandard_CharacterCoveredByTwoStages_EarlierStageWins`

**Scenario**: The chain is created from the five collections in the documented and in the reverse order and compared
with `FontChain.Standard`; the check mark U+2713, covered by Noto Sans Math and Noto Sans Symbols 2, is resolved for a
Liberation primary.

**Expected**: The families in stage order are Liberation Sans, Serif, Mono, Noto Sans, Noto Sans Math, Noto Sans
Symbols, Noto Sans Symbols 2 and Noto Emoji (six stages, 17 faces) for both argument orders and for CanvasNet's chain;
the glyph comes from Noto Sans Math.

#### CanvasNet-Shared-Fonts-DefaultFace

**Tests**: `FontsPackage_FindDefault_DesignAndStyle_GivesLiberationFace`

**Scenario**: A theory over the 16 combinations of serif, fixed pitch, bold and italic.

**Expected**: The Liberation Sans, Serif or Mono face of the style (fixed pitch winning over serif), identical to
`FontChain.LoadDefault` and `TrueTypeFont.Load` of that face, with the bold, italic and fixed-pitch flags of the
combination.

#### CanvasNet-Shared-Fonts-CandidatesForFace

**Tests**: `FontsPackage_GetCandidates_Face_GivesBestFacePerStageWithoutTheFace`,
`FontsPackage_Resolve_StyledPrimary_FallbackFollowsPrimaryStyleInLiberation`

**Scenario**: The candidates of Liberation Serif Bold and of Noto Sans are listed; a letter that a regular and a bold
italic emoji primary lack is resolved.

**Expected**: For the Liberation face its own stage offers nothing and the Noto stages follow in order; Noto Sans gets
Liberation Sans Regular first and never itself; the Liberation face of the fallback is the regular one for the regular
primary and Liberation Sans Bold Italic for the bold italic primary.

#### CanvasNet-Shared-Fonts-CandidatesForDesign

**Tests**: `FontsPackage_GetCandidates_DesignAndStyleFlags_GivesLiberationFaceFirst`,
`FontsPackage_GetCandidates_FontWithoutFace_FallsBackToLiberationByItsFlags`

**Scenario**: The candidates for bold monospace, italic serif and plain sans flags are listed; an emoji font that
CanvasNet parsed from a stream (no face) is asked for a letter it lacks.

**Expected**: The first candidate is Liberation Mono Bold, Serif Italic and Sans Regular, then the five later stages in
order; the letter comes from the parsed font of Liberation Sans Regular.

#### CanvasNet-Shared-Fonts-GlyphFallbackResolve

**Tests**: `FontsPackage_Resolve_CharacterCoveredByPrimary_KeepsPrimaryFace`,
`FontsPackage_Resolve_CharacterMissingFromPrimary_UsesCoveringChainFaceInTextRenderer`,
`FontsPackage_Resolve_CharacterNoFaceCovers_StaysUncoveredWithPrimary`

**Scenario**: A letter is resolved for a Liberation Serif Bold primary; U+221D for a Liberation Sans primary, which is
then measured with `TextRenderer.MeasureText`; U+10FFFD, which no face covers.

**Expected**: The primary face, covered; Noto Sans Math, covered, and a measured width equal to the advance of that
glyph at the size; the primary face, not covered, with glyph index 0 in CanvasNet.

#### CanvasNet-Shared-Fonts-GlyphFallbackSplitRuns

**Tests**: `FontsPackage_SplitRuns_MixedText_RunsCoverTextWithResolvedFaces`,
`FontsPackage_SplitRuns_CombiningMarkAndJoiner_StayWithPreviousRun`,
`FontsPackage_SplitRuns_EmptyTextAndWhiteSpace_FollowThePrimaryFace`

**Scenario**: A text with Latin, a math operator and an emoji (a surrogate pair); an operator followed by a combining
mark and a joiner; an empty text and a space between two fallback characters.

**Expected**: Contiguous runs whose lengths add up to the text, each with the face that CanvasNet's own resolution
chooses for its characters; the mark and the joiner stay in the operator run; no run for an empty text, and the space
in a run of the primary face.

#### CanvasNet-Shared-Fonts-GlyphFallbackFindMissing

**Tests**: `FontsPackage_FindMissing_TextWithUncoveredCharacter_ListsOnlyUncoveredVisibleCharacters`

**Scenario**: A text with a fallback-covered operator, a joiner and an uncovered character is checked by the package
and by `FontChain.FindMissing`.

**Expected**: Only the uncovered code point is listed, by both.

#### CanvasNet-Shared-Fonts-GlyphClassification

**Tests**: `FontsPackage_NeedsGlyph_IsIgnorable_ClassifyCodePoints`,
`FontsPackage_Resolve_IgnorableCharacter_IsNeverReplacedByFallback`,
`FontsPackage_IsIgnorable_JoinerAndVariationSelector_TakeNoAdvanceInTextRenderer`

**Scenario**: A theory classifies visible, white space, format, variation selector, soft hyphen, BOM, surrogate and
out-of-range values; ignorable characters are resolved for a primary that lacks them; a text with invisible
characters is measured.

**Expected**: The flags are as documented; the primary face, not covered, is kept for an ignorable character; the
width of the text with the invisible characters equals that of the text without them.

#### CanvasNet-Shared-Fonts-Coverage

**Tests**: `FontsPackage_Covers_EveryChainFace_AgreesWithParsedFontGlyphMapping`,
`FontsPackage_Covers_DocumentedRanges_ReportedByTheOwningFaces`

**Scenario**: For each of the 17 faces of the chain, `Covers` is compared with `TrueTypeFont.GetGlyphIndex != 0` for
about 24,000 code points (U+0020 to U+2FFF, U+E000 to U+FFFF and U+1F000 to U+1FFFF); one character of each designed
range is checked against its owning face.

**Expected**: No disagreement; Latin is covered by Liberation, the proportional-to sign by Noto Sans Math, the check
mark by Noto Sans Symbols 2 and the grinning face by Noto Emoji (and not by Liberation).

#### CanvasNet-Shared-Fonts-FaceIdentity

**Tests**: `FontsPackage_FontFace_EqualFaces_AreEqualAndShareParsedFont`

**Scenario**: The same face is reached directly and through `FontCollection.Find`; a restyled copy, a renamed copy and
other faces are compared.

**Expected**: Equal faces are equal with equal hash codes and `TrueTypeFont.Load` returns the same instance; the
other faces differ.

#### CanvasNet-Shared-Fonts-FaceData

**Tests**: `FontsPackage_Open_EveryChainFace_ParsesIntoTrueTypeFont`,
`FontsPackage_FaceData_EmbeddedFace_HasFaceIndexLengthAndChecksum`

**Scenario**: Every face of the chain is parsed from its `Open()` stream and `FaceIndex`; the identity and data of
the Noto Sans Math face are read.

**Expected**: A usable font with the bold, italic and fixed-pitch flags of the face and the same glyph mapping as the
cached font; face index 0, a length equal to the bytes read, a 64-character checksum and the file name.

#### CanvasNet-Shared-Fonts-LicenseText

**Tests**: `FontsPackage_Collection_EachOfFivePackages_ExposesLicenseTextAndProvenance`

**Scenario**: The five collections are read.

**Expected**: Each `LicenseText` contains the SIL Open Font License, each `Provenance` is not empty and each
collection has faces.

#### CanvasNet-Shared-Fonts-LicenseIdentifier

**Tests**: `FontsPackage_License_EveryChainFace_ReportsOpenFontLicenseSpdxIdentifier`

**Scenario**: The `License` of the 17 faces of the chain is read.

**Expected**: `OFL-1.1-RFN` for the Liberation faces and `OFL-1.1-no-RFN` for the Noto faces.
