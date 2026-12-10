## Fonts

![Fonts Structure](FontsView.svg)

The `Fonts` subsystem is the fifth software subsystem in CanvasNet. It groups the `TrueTypeFont`
unit that loads glyph-based TrueType SFNT fonts as well as CFF/OpenType (`OTTO`-flavored) fonts
and individual faces of a TrueType Collection (`ttcf`) container, maps Unicode codepoints to
glyph indices, extracts glyph outlines as `Geometry.Path` geometry, reports horizontal metrics
and basic kerning, and exposes each font's name (`name` table) and derived bold/italic/
fixed-pitch style metadata. `TrueTypeFont` additionally loads standalone classic PostScript
Type 1 and Type 1C font programs (`LoadType1`/`LoadType1C`), decrypting and decoding their
`eexec`-encrypted Type 1 charstrings (PFB segmented binary or PFA hex-encoded ASCII source) the
same way it decodes `glyf`/CFF outlines, so a caller can load any of the three classic font
program flavors through one unit; and (added this phase, `TrueTypeFont` itself unchanged) the
`SystemFontCatalog` unit, which discovers fonts installed on the host operating system by
directory scan, best-effort matches a requested family name/style against that catalog, and
provides a bundled, always-available Liberation Sans/Serif/Mono last-resort fallback font shipped
as an embedded resource of this assembly. Internally, `TrueTypeFont` fronts `SfntContainer`,
`CmapTable`, `GlyfLocaReader`, `CffTable`, `CffCharstringInterpreter`, `HmtxHheaReader`,
`KernTable`, `NameTable`, and `StyleTable` exactly as `PathFiller` fronts `EdgeFlattener` and
`ScanlineRasterizer`: one public entry point coordinating several independently testable helpers.
`TrueTypeFont` also captures a font's OpenType `MATH` table and parses it on first use with the
internal `MathTable` and `OpenTypeCoverage` helpers, so the MathML package reads math layout data
from the core instead of parsing the font a second time.
`GlyfLocaReader` and `CffTable` both implement a small internal `IGlyphOutlineSource` abstraction
so `TrueTypeFont` dispatches `GetGlyphOutline` to whichever outline flavor the loaded font
actually uses without any type-checking of its own. `SystemFontCatalog` is a much shallower unit
by comparison: it calls `TrueTypeFont` as a client, not as an internal helper, and has no
supporting internal types of its own.

### Purpose

The `Fonts` subsystem provides dependency-free parsing and querying of TrueType (`glyf`-based)
and CFF/OpenType (`OTTO`-flavored, Type 2 charstring-based) SFNT font files, including selecting
an individual face out of a TrueType Collection (`ttcf`) container, as well as standalone classic
PostScript Type 1 and Type 1C font programs (PFB/PFA source, `eexec`-encrypted Type 1
charstrings). Its responsibility ends at
vector geometry and scalar metrics: it loads font structure, resolves codepoints to glyph
indices, decodes glyph contours into `DemaConsulting.CanvasNet.Geometry.Path`, reports advance
widths, returns pairwise kerning adjustments from classic `kern` format-0 subtables when present,
and resolves the font's own name (family/subfamily/full/PostScript name) and bold/italic/
fixed-pitch style classification from its `name`, `OS/2`, `head`, and `post` tables. Since this
phase, the subsystem also answers "what fonts does this process consider installed, and which
one is the best available substitute for an unavailable font" - `SystemFontCatalog`'s directory
scan, `FindBestMatch` scoring, and bundled-fallback loading - as a format-agnostic capability any
document-format consumer can call. Text layout, shaping, hint execution, point-size scaling, and
pixel rendering remain outside this subsystem's boundary.

### Units

- **TrueTypeFont** — the first public unit of the subsystem. It exposes `Load(Stream)` /
  `Load(string)`, the explicit-face-selection overloads `Load(Stream, int)` / `Load(string, int)`,
  `LoadType1`/`LoadType1C` for standalone classic PostScript Type 1/Type 1C font programs,
  `GetFaceCount(Stream)` / `GetFaceCount(string)`, query methods for codepoint mapping, glyph
  outlines, advance widths, and kerning, `GetNameInfo()` for the font's name-table strings, and
  `IsBold`/`IsItalic`/`IsFixedPitch` for its derived style classification. Its unit design
  documents the internal helpers inline because none has an independent public contract beyond
  supporting `TrueTypeFont`; see *TrueTypeFont Unit Design* (`fonts/true-type-font.md`). For math
  layout it also reads a font's OpenType `MATH` table lazily through the internal
  `TryGetMathTable` (helpers `MathTable` and `OpenTypeCoverage`), which only the MathMl package
  uses, through friend access
- **SystemFontCatalog** — the second public unit of the subsystem, added this phase. It exposes
  `Fonts` (the lazily-built, process-lifetime-cached OS font catalog), `FindBestMatch` (best-effort
  family-name/style matching against that catalog), `FindInFamily` (exact-family, closest-style
  matching over any list of faces), `Load` (a process-wide cached, failure-tolerant font load for a
  catalog entry), and `LoadBundledFallback` (the bundled Liberation Sans/Serif/Mono last resort);
  see *SystemFontCatalog Unit Design* (`fonts/system-font-catalog.md`)
- **FontDirectoryScanner** — the third public unit of the subsystem. It exposes `Scan`, a
  deterministic, bounded (`FontScanLimits`), link-safe, header-only scan of directory trees that
  returns a `SystemFontInfo` per well-formed face; `SystemFontCatalog.Fonts` is built with it and a
  caller may use it directly for its own font directories; see *FontDirectoryScanner Unit Design*
  (`fonts/font-directory-scanner.md`)
- **GenericFontFamilies** — the fourth public unit. It holds the one table of CSS generic font
  families and well-known aliases that classify a family name as sans-serif, serif or monospace
  (`TryClassify`), and the one quote-aware CSS `font-family` list splitter (`SplitFamilyList`); see
  *GenericFontFamilies Unit Design* (`fonts/generic-font-families.md`)
- **FontResolver** — the fifth public unit. `FontResolver.Resolve` resolves a CSS family list, a
  bold flag and an italic flag to a loaded `ResolvedFont` without ever failing: a generic keyword
  (optionally a well-known alias) maps to the bundled Liberation fonts, any other family is looked
  up by exact name in additional directories (scanned with `FontDirectoryScanner`), then optionally
  in the installed fonts (`SystemFontCatalog`), then among the bundled family names, and the
  reason for a fallback is reported. It is configured by `FontResolverOptions`; see
  *FontResolver Unit Design* (`fonts/font-resolver.md`)
- **GlyphFallback** — the sixth public unit, a static class. `GlyphFallback.Resolve` gives a
  character that a chosen font has no glyph for the glyph of the first bundled font that has one
  (Noto Sans, Noto Sans Math, Noto Sans Symbols 2 - three of the four Noto fonts embedded in the assembly; the fourth,
  Noto Sans Symbols, is used only by the PDF `Symbol`/`ZapfDingbats` substitute and is not part of this chain - never an
  installed font, so the result is the same on every machine), and
  `FindMissing` lists the characters that even that chain does not cover so a caller can report
  them; see *GlyphFallback Unit Design* (`fonts/glyph-fallback.md`)

### Dependencies

The `Fonts` subsystem depends only on the `Geometry` subsystem, specifically its `Path`,
`PathBuilder`, and `PathCommand` abstractions (used by `TrueTypeFont`), and, for
`SystemFontCatalog`, on `System.Runtime.InteropServices.RuntimeInformation` to select this
process's per-operating-system font-directory scan roots, and on this assembly's own embedded
`Fonts/BundledFonts/*.ttf` resources. `TrueTypeFont.GetGlyphOutline` returns raw vector
geometry in font design units: the `glyf`-flavored glyph decoder issues only `MoveTo`, `LineTo`,
`QuadraticBezierTo`, and `Close` commands, while the CFF/Type 2 charstring decoder issues only
`MoveTo`, `LineTo`, `CubicBezierTo`, and `Close` commands, both through `PathBuilder`. The
subsystem does **not** depend on `Canvas` or `Drawing` directly: it neither allocates surfaces
nor rasterizes pixels. The system-integration test that fills a glyph outline proves callers can
combine `Fonts` output with `Drawing.PathFiller` and `Canvas.Surface`, but that collaboration
happens outside the subsystem itself.

### Callers

`TrueTypeFont`, `SystemFontCatalog`, `FontDirectoryScanner`, `GenericFontFamilies`, `FontResolver` and
`GlyphFallback` are public API
entry points, called directly by
consumers of the CanvasNet package. Within this repository, the subsystem is exercised by
dedicated `Fonts` unit tests, by real-font integration tests in
`TrueTypeFontRealFontIntegrationTests.cs` (covering real `.ttf`, `.otf`, and locally-assembled
`.ttc` fixtures), by `BundledLiberationFontsTests.cs` (exercising all 12 bundled Liberation
files through `TrueTypeFont.Load` itself), by `BundledNotoFontsTests.cs` (exercising all 4 bundled Noto
files the same way), by `SystemFontCatalogRealDiscoveryIntegrationTests.cs`
(gated real-filesystem discovery), and by the two system-integration tests in `CanvasNetTests.cs`
that load a synthetic font, query metrics, obtain an outline, and render that outline through
`PathFiller` onto a `Surface`. `SystemFontCatalog` is additionally called by
`DemaConsulting.CanvasNet.Pdf`'s `PdfDocument` when resolving a non-embedded font. `FontResolver`
resolves the default font of the Svg codec's `text` elements, the fonts of the Vega-Lite text
measurer and the `font` argument of the OpenSCAD `text()` module. `GlyphFallback` is called by
`TextRenderer` for every character of every run (and so by Svg, Charts, Vega-Lite and the tool), by
OpenSCAD `text()`, by the Vega-Lite missing-glyph diagnostic, and by the Pdf, Pptx and Vsdx font fallbacks.
