## Fonts Subsystem Verification Design

This document describes the subsystem-level verification strategy for the `Fonts` subsystem (the
`TrueTypeFont` unit, including its CFF/OpenType outline decoding and TrueType Collection support,
and, added this phase, the `SystemFontCatalog` unit's OS font discovery, best-effort matching,
and bundled-fallback loading).

### Verification Approach

The `Fonts` subsystem is verified through the `TrueTypeFont` unit tests under
`test/DemaConsulting.CanvasNet.Tests/Fonts/`, through the real-font integration tests in
`TrueTypeFontRealFontIntegrationTests.cs`, through the two system-integration tests in `CanvasNetTests.cs`, and, added
this phase, through the `SystemFontCatalog` unit tests (`SystemFontCatalogTests.cs`), the gated real-filesystem
discovery tests (`SystemFontCatalogRealDiscoveryIntegrationTests.cs`), the bundled-Liberation-font loading tests
(`BundledLiberationFontsTests.cs`), and the bundled-Noto-font loading tests (`BundledNotoFontsTests.cs`, covering all
four bundled Noto fonts, including Noto Sans Symbols). No dedicated subsystem test file exists. Instead, subsystem-level
requirements reuse the unit tests for parser/decoding/discovery/matching behavior, reuse the real-font integration tests
for end-to-end behavior against genuine production font files (`.ttf`, `.otf`, and `.ttc`), and reuse the system tests
for the integrated collaboration between `Fonts`, `Geometry`, `Drawing`, and `Canvas`.

### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None required; the subsystem uses only in-house byte-array fixtures and in-process
  calls to other CanvasNet public APIs
- **Fixtures**: Synthetic fonts (including synthetic CFF/OTTO fonts and a synthetic multi-face
  `ttcf` container, built by `TestSupport/SyntheticFontBuilder`) are constructed in memory for
  every `TrueTypeFont`/`CffTable`/`CffCharstringInterpreter`/`SfntContainer` unit test. Three
  additional real-fixture integration tests in `TrueTypeFontRealFontIntegrationTests.cs` prove
  end-to-end composition between `Fonts` and the `Drawing` pipeline on real-world glyph data:
  - `TrueTypeFont_RealOpenSansFont_RendersGlyphOutlineAsVisibleInk` loads the real, licensed (SIL
    OFL 1.1) "Open Sans" glyf-flavored production font fixture
    (`test/DemaConsulting.CanvasNet.Tests/FontFixtures/OpenSans-Regular.ttf`, attributed per the
    accompanying `OpenSans.LICENSE`)
  - `TrueTypeFont_RealSourceSans3OtfFont_RendersCffGlyphOutlineAsVisibleInk` loads the real,
    licensed (SIL OFL 1.1) "Source Sans 3" CFF/OpenType production font fixture
    (`test/DemaConsulting.CanvasNet.Tests/FontFixtures/SourceSans3-Regular.otf`, attributed per
    the accompanying `SourceSans3.LICENSE`)
  - `TrueTypeFont_RealTtcContainer_FaceOne_RendersCffGlyphOutlineAsVisibleInk` and
    `TrueTypeFont_RealTtcContainer_FaceZero_RendersGlyfGlyphOutlineAsVisibleInk` load the two
    faces of the locally-assembled `OpenSans-SourceSans3.ttc` TrueType Collection fixture (see
    `FontFixtures/README.md` for its assembly provenance)
  - `TrueTypeFont_RealOpenSansFont_ExposesExpectedNameAndStyleMetadata`,
    `TrueTypeFont_RealSourceSans3OtfFont_ExposesExpectedNameAndStyleMetadata`, and
    `TrueTypeFont_RealTtcContainer_BothFaces_ExposeExpectedNameAndStyleMetadataIndependently`
    assert the exact `GetNameInfo()`/`IsBold`/`IsItalic`/`IsFixedPitch` values against each real
    fixture, confirmed directly against these same fixture files with a throwaway `fonttools`
    inspection script (see `TrueTypeFontRealFontIntegrationTests.cs`'s class remarks) rather than
    guessed

  Every other `Fonts` test remains synthetic-fixture-based

### Acceptance Criteria

The `Fonts` subsystem's verification passes when every `Fonts` unit test named in the
`TrueTypeFont` and `SystemFontCatalog` unit verification designs passes, when all seven
real-fixture integration tests in `TrueTypeFontRealFontIntegrationTests.cs` pass, when all three
`CanvasNet_SystemIntegration_*` font scenarios (`LoadFontAndQueryMetrics`,
`LoadFontAndFillGlyphOutline`, and `LoadType1FontAndFillGlyphOutline`) pass without error or
unexpected exception, and
when the `SystemFontCatalog`-specific test files (`SystemFontCatalogTests.cs`,
`SystemFontCatalogRealDiscoveryIntegrationTests.cs`, `BundledLiberationFontsTests.cs`,
`BundledNotoFontsTests.cs`) pass on
every operating system in this repository's CI matrix.

### Test Scenarios

#### CanvasNet-Fonts-Load: Loading a TrueType Font Exposes Metrics and Enforces the Declared Exception Contract

**Test**: `CanvasNet_SystemIntegration_LoadFontAndQueryMetrics_ReturnsExpectedValues`

Loads a synthetic font through `TrueTypeFont.Load`, asserts the top-level metrics exposed by the
public API, and proves the subsystem's load/query path is operational end to end.

#### CanvasNet-Fonts-GlyphMapping: Unicode Codepoints Resolve to Glyph Indices with Predictable Fallback

**Test**: `CanvasNet_SystemIntegration_LoadFontAndFillGlyphOutline_ReturnsExpectedPixels`

Loads a synthetic font, maps codepoint `'A'` to a glyph index, and proves the mapped glyph can
be used immediately for outline extraction and rendering.

#### CanvasNet-Fonts-GlyphOutlineExtraction: Decoded Glyph Geometry Interoperates with Geometry and Drawing

**Test**: `CanvasNet_SystemIntegration_LoadFontAndFillGlyphOutline_ReturnsExpectedPixels`

Extracts a glyph outline as `Geometry.Path`, scales and flips that path into canvas coordinates,
and fills it through `PathFiller` onto a `Surface`, confirming the subsystem returns renderable
vector geometry rather than opaque internal data.

#### CanvasNet-Fonts-Metrics: Advance Width and Kerning Remain Queryable Through the Public API

**Test**: `CanvasNet_SystemIntegration_LoadFontAndQueryMetrics_ReturnsExpectedValues`

After loading the same synthetic font, queries `GetAdvanceWidth` and `GetKerning` and asserts
the returned values match the font's declared metric data.

#### CanvasNet-Fonts-CffOutlineDecoding: CFF/OpenType Fonts Decode Through the Same Public API

**Test**: `TrueTypeFont_RealSourceSans3OtfFont_RendersCffGlyphOutlineAsVisibleInk`

Loads the real "Source Sans 3" CFF/OpenType production font fixture, resolves a flex-operator-free
glyph (capital `H`), decodes its outline through the CFF/Type 2 charstring backend, and fills it
through `PathFiller` onto a `Surface`, confirming actual visible ink is produced from real-world
CFF outline data end to end (not merely that structural parsing succeeded without exception).

#### CanvasNet-Fonts-Type1OutlineDecoding: Classic PostScript Type 1 Font Programs Decode Through the Same Public API

**Test**: `CanvasNet_SystemIntegration_LoadType1FontAndFillGlyphOutline_ReturnsExpectedPixels`

Loads a hand-authored synthetic classic PostScript Type 1 font program through
`TrueTypeFont.LoadType1`, decodes one of its glyphs from Type 1 charstring bytecode, and fills it
through `PathFiller` onto a `Surface`, confirming the subsystem integrates Type 1 outline decoding
with vector rasterization end to end, alongside the glyf and CFF outline flavors. The full
unit-level Type 1/Type1C charstring-interpretation behavior - including caller-supplied
byte-segment loading, standalone `.pfb`/`.pfa` file auto-detection through `Load`, and the
dedicated bare-Type1C/CFF loading entry point - is verified by the `TrueTypeFont` unit's own
verification design (`fonts/true-type-font.md`, requirement IDs
`CanvasNet-Fonts-TrueTypeFont-LoadType1FromSegments`,
`CanvasNet-Fonts-TrueTypeFont-LoadType1Outlines`, and
`CanvasNet-Fonts-TrueTypeFont-LoadType1C`).

#### CanvasNet-Fonts-TtcSupport: TrueType Collection Faces Are Independently Selectable and Renderable

**Tests**: `TrueTypeFont_RealTtcContainer_FaceOne_RendersCffGlyphOutlineAsVisibleInk`,
`TrueTypeFont_RealTtcContainer_FaceZero_RendersGlyfGlyphOutlineAsVisibleInk`

Loads both faces of the locally-assembled `OpenSans-SourceSans3.ttc` fixture via
`TrueTypeFont.Load(string, int)`, confirms `GetFaceCount` reports the container's true face
count, and decodes/renders a glyph from each face, proving both the glyf-flavored face-0 font and
the CFF-flavored face-1 font remain independently usable once selected out of the shared
container.

#### CanvasNet-Fonts-NameStyleMetadata: Fonts Expose Their Own Name and Derived Style Metadata

**Tests**: `TrueTypeFont_RealOpenSansFont_ExposesExpectedNameAndStyleMetadata`,
`TrueTypeFont_RealSourceSans3OtfFont_ExposesExpectedNameAndStyleMetadata`,
`TrueTypeFont_RealTtcContainer_BothFaces_ExposeExpectedNameAndStyleMetadataIndependently`

Loads each real font fixture (the standalone Open Sans `.ttf`, the standalone Source Sans 3
`.otf`, and both faces of the `.ttc` container independently) and asserts `GetNameInfo()`'s
`FamilyName`/`SubfamilyName`/`FullName`/`PostScriptName` and the `IsBold`/`IsItalic`/
`IsFixedPitch` properties against the exact real values confirmed against those fixture files via
`fonttools`, proving the subsystem's platform-preference and style-derivation rules resolve
correctly against genuine production font data (not merely synthetic fixtures), and that each
`.ttc` face resolves its own metadata independently of the other. The full unit-level behavior of
`GetNameInfo`/`IsBold`/`IsItalic`/`IsFixedPitch` (platform preference, typographic-name
preference, missing/malformed-record tolerance, OS/2-absent and post-absent fallback) is verified
by the `TrueTypeFont` unit's own verification design (`fonts/true-type-font.md`).

#### CanvasNet-Fonts-SystemFontDiscovery: OS Font Discovery, Best-Effort Matching, and Bundled Fallback

**Tests**: `SystemFontCatalog_RealFilesystem_ScanKnownOsDirectories_DiscoversFontsOrIsGracefullyEmpty`,
`SystemFontCatalog_RealFilesystem_KnownPlatformFontFamily_ResolvesToRealFontWhenInstalled`, plus
every test named in the `SystemFontCatalog` unit's own verification design
(`fonts/system-font-catalog.md`)

Proves, against the real host filesystem, that scanning this operating system's well-known font
directories either discovers at least one real font or gracefully returns an empty catalog (never
throwing), and that a well-known platform font family (for example Arial on Windows, or a common
Linux/macOS default) resolves to a real, loadable font when it happens to be installed. The full
unit-level scoring algorithm, tolerance behavior, laziness/caching, and bundled-fallback
resolution are verified by the `SystemFontCatalog` unit's own verification design.

#### CanvasNet-Fonts-FontResolution: CSS Font-Family Lists Resolve To A Loaded Font

**Test**: `FontResolver_Resolve_NamedFamily_SearchesDirectoriesThenSystemThenBundledNames`

Resolves named families through a `FontResolver` composed of the real `FontDirectoryScanner`
(over temporary directories holding copies of the bundled fonts), `SystemFontCatalog.FindInFamily`
and `SystemFontCatalog.Load` (over an injected installed-face list), and the bundled fonts, and
asserts the order of the sources and the style choice end to end. The unit-level behavior
(generic keywords and aliases, failure reporting, scan bounds and cancellation, options and
concurrency, family classification and list splitting) is verified by the `FontResolver` and
`GenericFontFamilies` units' own verification designs (`fonts/font-resolver.md` and
`fonts/generic-font-families.md`).

#### CanvasNet-Fonts-GlyphFallback: Characters The Font Lacks Resolve To The Bundled Noto Chain

**Test**: `GlyphFallback_Resolve_CharacterMissingInPrimary_UsesNotoSansMath`

Resolves U+221D and U+226B against the real bundled Liberation Sans and asserts that Noto Sans Math
supplies a non-zero glyph with contours, and (in the other unit scenarios) that covered characters are
not replaced, that characters nothing covers keep the primary font's missing glyph, and that
`FindMissing` lists them. The unit-level behavior is verified by the `GlyphFallback` unit's own
verification design (`fonts/glyph-fallback.md`).

#### CanvasNet-Fonts-MathTable: The Bundled Math Font's MATH Table Is Read for Math Layout

**Tests**: `TrueTypeFont_RealNotoSansMath_ReadsMathConstants`,
`TrueTypeFont_RealNotoSansMath_ReadsParenthesisConstruction`,
`TrueTypeFont_RealNotoSansMath_ReadsHorizontalConstruction`,
`TrueTypeFont_RealNotoSansMath_ReadsItalicCorrectionAndTopAccent`,
`TrueTypeFont_RealOpenSans_HasNoMathTable`,
`TrueTypeFont_RealNotoSansMathWithDamagedMathTable_LoadsAndRejectsTheTable`

Loads the bundled Noto Sans Math through `SystemFontCatalog`'s cached bundled-font loader and reads
its `MATH` table through `TrueTypeFont`. Asserts its constants, `MinConnectorOverlap`, the vertical
constructions of `(`, U+221A, and U+222B, the horizontal construction of U+2192, an italic
correction, a top-accent attachment, and extended shapes against values confirmed with `fonttools`,
and that the real Open Sans text font reports no `MATH` table. A copy of Noto Sans Math whose `MATH` table claims
major version 2 loads with the same glyph index, advance, and outline bounds of `+` as the original, while reading its
table throws `InvalidDataException`. The unit-level behavior (every
constant, both coverage formats, absent parts, malformed-table rejection, the work budget, and
concurrent access) is verified by the `TrueTypeFont` unit's own verification design
(`fonts/true-type-font.md`).
