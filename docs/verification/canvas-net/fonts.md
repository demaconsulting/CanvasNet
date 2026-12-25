## Fonts Subsystem Verification Design

This document describes the subsystem-level verification strategy for the `Fonts` subsystem (the
`TrueTypeFont` unit, including its CFF/OpenType outline decoding and TrueType Collection support,
the `FontFaceCache` unit's bounded cache of parsed fonts, and the `FontChain` unit's standard
fallback chain, default fonts, resolver, and glyph fallback).

### Verification Approach

The `Fonts` subsystem is verified through the `TrueTypeFont` unit tests under
`test/DemaConsulting.CanvasNet.Tests/Fonts/`, through the real-font integration tests in
`TrueTypeFontRealFontIntegrationTests.cs`, through the system-integration tests in `CanvasNetTests.cs`, and
through the `FontFaceCache` unit tests (`FontFaceCacheTests.cs`) and the `FontChain` unit tests
(`FontChainTests.cs`), which use the real Liberation and Noto fonts of the `DemaConsulting.Fonts`
packages. No dedicated subsystem test file exists. Instead, subsystem-level
requirements reuse the unit tests for parser/decoding/cache/fallback behavior, reuse the real-font integration tests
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
  - `TrueTypeFont_RealOpenSansFont_ExposesExpectedStyleMetadata`,
    `TrueTypeFont_RealSourceSans3OtfFont_ExposesExpectedStyleMetadata`, and
    `TrueTypeFont_RealTtcContainer_BothFaces_ExposeExpectedStyleMetadataIndependently`
    assert the exact `IsBold`/`IsItalic`/`IsFixedPitch` values against each real
    fixture, confirmed directly against these same fixture files with a throwaway `fonttools`
    inspection script (see `TrueTypeFontRealFontIntegrationTests.cs`'s class remarks) rather than
    guessed

  Every other `Fonts` test remains synthetic-fixture-based, except the `FontFaceCache` and `FontChain`
  tests, which use the real fonts of the `DemaConsulting.Fonts` packages (the Liberation and Noto
  faces)

### Acceptance Criteria

The `Fonts` subsystem's verification passes when every `Fonts` unit test named in the
`TrueTypeFont`, `FontFaceCache`, and `FontChain` unit verification designs passes, when all
real-fixture integration tests in `TrueTypeFontRealFontIntegrationTests.cs` pass, when all
`CanvasNet_SystemIntegration_*` font scenarios pass without error or
unexpected exception, on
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

#### CanvasNet-Fonts-StyleMetadata: Fonts Expose Their Derived Style Metadata

**Tests**: `TrueTypeFont_RealOpenSansFont_ExposesExpectedStyleMetadata`,
`TrueTypeFont_RealSourceSans3OtfFont_ExposesExpectedStyleMetadata`,
`TrueTypeFont_RealTtcContainer_BothFaces_ExposeExpectedStyleMetadataIndependently`

Loads each real font fixture (the standalone Open Sans `.ttf`, the standalone Source Sans 3
`.otf`, and both faces of the `.ttc` container independently) and asserts the `IsBold`/`IsItalic`/
`IsFixedPitch` properties against the exact real values confirmed against those fixture files via
`fonttools`, proving the subsystem's style-derivation rules resolve
correctly against genuine production font data (not merely synthetic fixtures), and that each
`.ttc` face resolves its own metadata independently of the other (the two faces are different fonts
with different glyph counts). The full unit-level behavior of
`IsBold`/`IsItalic`/`IsFixedPitch` (OS/2-absent and post-absent fallback) is verified
by the `TrueTypeFont` unit's own verification design (`fonts/true-type-font.md`).

#### CanvasNet-Fonts-FaceLoading: Faces Of DemaConsulting.Fonts Load Into A Bounded Shared Cache

**Test**: `CanvasNet_SystemIntegration_LoadFontFace_ReturnsSharedUsableFont`

Loads the Liberation Sans Regular face through the public `TrueTypeFont.Load(FontFace)` twice and
asserts that one usable font (real glyph data, regular style) is returned for both, with no installed
font involved. The unit-level behavior (the bound of 48 retained fonts, which holds the 26 faces of the standard
chain at once, least-recently-used eviction, shared instances, parse once per face, failed parses, concurrency,
and the face of a font) is verified by the `FontFaceCache` unit's own
verification design (`fonts/font-face-cache.md`).

#### CanvasNet-Fonts-FontResolution: CSS Font-Family Lists Resolve To A Loaded Font

**Test**: `CanvasNet_SystemIntegration_ResolveFontFamilyList_ReturnsChainFontsAndFailureReason`

Resolves `'No Such Family', serif` in bold and an unknown family through the resolver over the standard
chain (default options, so the result never depends on the host) and asserts the Liberation Serif Bold
face with no failure, and the Liberation Sans face with the failure `no such font family was found`,
each loaded into a usable font. The unit-level behavior (standard chain, default fonts, resolver
creation, unreadable faces) is verified by the `FontChain` unit's own verification design
(`fonts/font-chain.md`); the resolution policy itself is verified by the Shared Package's tests.

#### CanvasNet-Fonts-GlyphFallback: Characters The Font Lacks Resolve Through The Standard Chain

**Test**: `FontChain_Resolve_LiberationPrimaryAndEmoji_ResolvesToNotoEmoji`

Resolves emoji against the real Liberation Sans and asserts that Noto Emoji supplies a non-zero glyph,
and (in the other unit scenarios) that symbols, mathematical characters, and scripts resolve to the
covering stage of the chain, that covered characters are not replaced, that characters nothing covers
keep the primary font's missing glyph, that invisible characters never fall back, and that
`FindMissing` lists the missing characters. The unit-level behavior is verified by the `FontChain` unit's
own verification design (`fonts/font-chain.md`).

#### CanvasNet-Fonts-MathTable: The Math Font's MATH Table Is Read for Math Layout

**Tests**: `TrueTypeFont_RealNotoSansMath_ReadsMathConstants`,
`TrueTypeFont_RealNotoSansMath_ReadsParenthesisConstruction`,
`TrueTypeFont_RealNotoSansMath_ReadsHorizontalConstruction`,
`TrueTypeFont_RealNotoSansMath_ReadsItalicCorrectionAndTopAccent`,
`TrueTypeFont_RealOpenSans_HasNoMathTable`,
`TrueTypeFont_RealNotoSansMathWithDamagedMathTable_LoadsAndRejectsTheTable`

Loads Noto Sans Math (the `NotoMathFonts.Math` face of `DemaConsulting.Fonts.NotoMath`) through
`TrueTypeFont.Load(FontFace)` and reads
its `MATH` table through `TrueTypeFont`. Asserts its constants, `MinConnectorOverlap`, the vertical
constructions of `(`, U+221A, and U+222B, the horizontal construction of U+2192, an italic
correction, a top-accent attachment, and extended shapes against values confirmed with `fonttools`,
and that the real Open Sans text font reports no `MATH` table. A copy of Noto Sans Math whose `MATH` table claims
major version 2 loads with the same glyph index, advance, and outline bounds of `+` as the original, while reading its
table throws `InvalidDataException`. The unit-level behavior (every
constant, both coverage formats, absent parts, malformed-table rejection, the work budget, and
concurrent access) is verified by the `TrueTypeFont` unit's own verification design
(`fonts/true-type-font.md`).
