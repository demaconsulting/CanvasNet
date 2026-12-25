## Fonts

### Purpose

Fonts (`DemaConsulting.Fonts`, MIT licensed, produced by a sibling repository of the same program) is the font
foundation of CanvasNet. The core package `DemaConsulting.Fonts` holds no font data: it describes font faces and
collections of them, selects fonts (a deterministic fallback chain, the face that draws a character, and the
resolution of a CSS `font-family` list) and, opt-in, finds the fonts installed on the machine. Six data packages
embed the fonts and their licenses (`DemaConsulting.Fonts.Liberation`, `.NotoSans`, `.NotoMath`, `.NotoSymbols`,
`.NotoEmoji` and `.Montserrat`; the Liberation, Noto and Montserrat fonts under the SIL Open Font License 1.1).
CanvasNet is rendering only: it
bundles no font, discovers no font and selects no font itself, so that the font handling is implemented and
maintained once, in Fonts, while CanvasNet keeps the TrueType, OpenType and Type 1 readers, the glyph outlines and the
text layout.

### Features Used

- **Font selection** (`CanvasNet-Shared-Fonts-FontSelectionFirstFamily`, `-FontSelectionStyle`,
  `-FontSelectionGenericFamilies`, `-FontSelectionCommonAliasesEnabled`, `-FontSelectionCommonAliasesDisabled`,
  `-FontSelectionUnknownFamilyFailure`, `-FontSelectionUnknownFamilyDefaultFace`, `-FontSelectionEmptyFamilyList`,
  `-FontSelectionSystemFontsOptIn`, `-FontSelectionSystemFontsByFamily`, `-FontSelectionWeight`,
  `-FontSelectionNearestWeight`): `FontResolver.Resolve`
  turns a CSS family list and the bold and italic flags, or a CSS weight (1 to 1000) and the italic flag, into a
  `ResolvedFont` (the face, the family, its `FontSource`, the style and the `Weight`): the weight overload selects the
  face of the family that has that weight and, for a weight the family lacks, the face of the nearest weight by the
  CSS Fonts Level 4 rule (the bold-flag overload stands for 700 and 400, and shares its cache entries); the first
  family that resolves wins; the generic keywords and, when
  `FontResolverOptions.MapCommonAliasesToBundled` is set, common names such as Arial or Times New Roman map to the
  Liberation faces; a family found nowhere gives the default face and a failure text; the installed fonts are
  consulted only when `FontResolverOptions.UseSystemFonts` is set.
- **The default fallback chain** (`CanvasNet-Shared-Fonts-ChainFamilyOrder`, `-ChainArgumentOrderIndependent`,
  `-ChainEarlierStageWins`, `-DefaultFace`, `-CandidatesForFaceBestPerStage`, `-CandidatesFollowPrimaryStyle`,
  `-CandidatesForDesign`, `-DefaultFaceByWeight`): `FontFallbackChain.CreateStandard` over the six collections gives
  Liberation, Noto Sans, Noto Sans Math, Noto Sans Symbols, Noto Sans Symbols 2 and Noto Emoji, in that order, and the
  collection of a family that is not one of those stages (Montserrat) after them, so a family list naming `Montserrat`
  finds its faces by name in the chain without any installed font and the glyph fallback of the standard stages is
  unchanged; `FindDefault` gives the Liberation face of each of the 16 design and style combinations;
  `GetCandidates(FontFace)` and `GetCandidates(serif, fixedPitch, bold, italic)` give the best face of each stage for a
  face or for the flags of a font that has no face.
- **Glyph fallback** (`CanvasNet-Shared-Fonts-GlyphFallbackKeepsPrimary`, `-GlyphFallbackUsesChainFace`,
  `-GlyphFallbackUncovered`, `-GlyphFallbackRunsContiguous`, `-GlyphFallbackRunFaces`,
  `-GlyphFallbackRunSurrogatePair`, `-GlyphFallbackRunCombiningMark`, `-GlyphFallbackRunJoiner`,
  `-GlyphFallbackRunWhiteSpace`, `-GlyphFallbackRunsEmptyText`, `-GlyphFallbackFindMissingUncovered`,
  `-GlyphFallbackFindMissingInvisible`, `-GlyphClassificationIgnorable`, `-GlyphClassificationWhiteSpace`,
  `-GlyphClassificationVisible`, `-GlyphIgnorableNotReplaced`, `-GlyphIgnorableNoAdvance`):
  `GlyphFallback.Resolve`, `SplitRuns`, `FindMissing`, `NeedsGlyph` and `IsIgnorable`, with the rules of ignorable and
  joined characters.
- **Coverage** (`CanvasNet-Shared-Fonts-CoverageAgreesWithGlyphMapping`, `-CoverageDesignedRanges`):
  `FontFace.Covers` reads the character map of a face without parsing the whole font.
- **Face identity and data** (`CanvasNet-Shared-Fonts-FaceEquality`, `-FaceInequality`, `-FaceDataParses`,
  `-FaceDataIndexAndLength`, `-FaceDataFileName`, `-FaceDataChecksum`): the value equality of
  `FontFace`, and `Open()`, `FaceIndex`, `Length`, `FileName` and `Sha256`.
- **License text** (`CanvasNet-Shared-Fonts-LicenseText`, `-Provenance`, `-LicenseIdentifierLiberation`,
  `-LicenseIdentifierNoto`, `-LicenseIdentifierMontserrat`): `FontCollection.LicenseText` and `Provenance` of each data
  package, and the SPDX identifier in `FontFace.License`.
- **The Montserrat family** (`CanvasNet-Shared-Fonts-MontserratFaces`): the `.Montserrat` package offers the Light
  (300), Regular, Bold, ExtraBold (800), Italic and Bold Italic faces of one family, so a diagram can use the font of a
  document theme.

### Integration Pattern

The seven packages are ordinary `PackageReference`s of `DemaConsulting.CanvasNet` (pinned exactly in
`src/DemaConsulting.CanvasNet/DemaConsulting.CanvasNet.csproj`) and flow to every consumer as transitive
dependencies; the core package embeds no font. The package that carries the fonts is the one that carries their
license: each data package ships the license text, the provenance document and its own SBOM, so the core package
needs no decoration file and no notice of its own for the fonts.

**License notices.** The notice mechanism for the fonts is complete without a copy in a CanvasNet package: each data
package's `licenses/` folder and its `FontCollection.LicenseText` carry the SIL Open Font License text, and the SBOM
embedded in each CanvasNet package lists the seven Fonts packages as components with the reviewed concluded licenses
(`SbomMarkConclude` in `src/Directory.Build.props`: `MIT` for the core, `MIT AND OFL-1.1-RFN` for Liberation and
`MIT AND OFL-1.1-no-RFN` for the Noto and Montserrat packages). `.fileassert.yaml` asserts that every package carries
both SBOM formats and that the build notes list the font components; the license text itself is verified by the
requirements `CanvasNet-Shared-Fonts-LicenseText` and
`-LicenseIdentifierLiberation`/`-LicenseIdentifierNoto`/`-LicenseIdentifierMontserrat`. These files
(`src/Directory.Build.props`, the `sbom-decoration*.yaml` files and `.fileassert.yaml`) are reviewed in the
`CanvasNet-Licensing` ReviewMark set.

The Pdf, Pptx, and Vsdx packages also match the name of a font that a document names but does not embed against the
installed fonts through `SystemFontCatalog` of Fonts (`FindBestMatch` and `Faces`), as in 0.3.0; Fonts discovers the
fonts, CanvasNet only loads the matched face.

The Fonts types are internal to CanvasNet except in one place: `TrueTypeFont.Load(FontFace)` (public) takes a Fonts
`FontFace` and returns the parsed font. The internal `FontChain` unit is the only place where CanvasNet builds the
chain (`FontChain.Standard`), creates a `FontResolver` (`FontChain.CreateResolver`) and resolves the glyph of a
`TrueTypeFont` primary through the chain (`FontChain.Resolve`, `FindMissing`), so that no text path loads a font or
builds a fallback chain of its own. The internal `FontFaceCache` parses a `FontFace` into a `TrueTypeFont` once, in a
bounded, thread-safe, least-recently-used cache keyed by the value equality of the face; it also remembers the face of
each font it parsed, so that the fallback of a font that came from the cache uses `GetCandidates(face)` and the
fallback of a font that a caller parsed itself (a user-supplied font or one embedded in a document) uses
`GetCandidates(serif, fixedPitch, bold, italic)` with the flags of the font. The packages that expose a font option
(`SvgLoadOptions.UseSystemFonts`, `VegaLiteFontOptions.UseSystemFonts`, `ScadFontResolutionOptions`) map it onto
`FontResolverOptions`; the options of the
packages are otherwise unchanged. The Fonts types `FontResolver`, `FontResolverOptions`, `GlyphFallback` and the
others are not re-exported: a consumer that needs them references `DemaConsulting.Fonts`, which it already receives
transitively. The Fonts SFNT readers (`CmapTable`, `NameTable`, `StyleTable`) are the package's own and are not used;
CanvasNet parses the font data with its own readers.

### Assumptions

CanvasNet makes these assumptions about Fonts; each is verified downstream (see
`../../verification/shared/fonts.md`):

- **Advertised behavior only.** CanvasNet relies only on the features stated in
  `docs/reqstream/shared/fonts.yaml`; the repository carries no second font selector, glyph fallback or font file.
- **Machine independence.** Without `UseSystemFonts` the result of the selection and of the fallback depends only on
  the packages (the chain and its faces), never on the fonts installed on the machine; the order of the chain is part
  of the contract of `CreateStandard`.
- **Coverage agrees with parsing.** A face that `Covers` a code point has a non-zero glyph for it in CanvasNet's
  parsed font of that face, and a face that does not cover it has none; the glyph fallback relies on this to choose
  the face without parsing every candidate.
- **Equal faces share data.** Two faces that are equal (same index, family, style and data) are the same cache key,
  so a face reached by two routes is parsed once.
- **Font data is plain SFNT data.** `FontFace.Open()` and `FaceIndex` give the data and the face index that
  `TrueTypeFont.Load(Stream, int)` expects; every face of the six data packages is TrueType.
- **Accepted differences from the earlier bundled fonts.** Noto Sans is now the real Noto Sans; Noto Sans Symbols
  and Noto Emoji (monochrome) are part of the chain; U+20E2 and U+20E3 resolve to Noto Sans Symbols before Noto Sans
  Symbols 2; and the fallback follows the weight and style of the primary face where the chain has them (Liberation)
  instead of always using a regular face.
- **Package stability.** The version pinned in the project file is the one verified; an upgrade is re-verified by the
  downstream tests before it is adopted.
