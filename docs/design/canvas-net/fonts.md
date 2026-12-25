## Fonts

![Fonts Structure](FontsView.svg)

The `Fonts` subsystem is the fifth software subsystem in CanvasNet. It groups the `TrueTypeFont`
unit that loads glyph-based TrueType SFNT fonts as well as CFF/OpenType (`OTTO`-flavored) fonts
and individual faces of a TrueType Collection (`ttcf`) container, maps Unicode codepoints to
glyph indices, extracts glyph outlines as `Geometry.Path` geometry, reports horizontal metrics
and basic kerning, and exposes each font's derived bold/italic/fixed-pitch style metadata.
`TrueTypeFont` additionally loads standalone classic PostScript
Type 1 and Type 1C font programs (`LoadType1`/`LoadType1C`), decrypting and decoding their
`eexec`-encrypted Type 1 charstrings (PFB segmented binary or PFA hex-encoded ASCII source) the
same way it decodes `glyf`/CFF outlines, so a caller can load any of the three classic font
program flavors through one unit. Font data and font selection are not part of this subsystem:
they come from the `DemaConsulting.Fonts` Shared Package (the font faces of the Liberation, Noto
Sans, Noto Sans Math, Noto Sans Symbols, Noto Emoji, and Montserrat data packages, the CSS family resolver,
the optional system-font scan, and the glyph-fallback chain; see the Shared Package design). The
subsystem meets that package in two small internal-and-public units: `FontFaceCache` (a bounded,
thread-safe, least-recently-used cache that turns a `FontFace` into a parsed `TrueTypeFont`, and
that stands behind the public `TrueTypeFont.Load(FontFace)`) and `FontChain` (the standard
fallback chain of the six font packages, the default fonts, the resolver over that chain, and the
glyph lookup that every text layout uses). Internally, `TrueTypeFont` fronts `SfntContainer`,
`CmapTable`, `GlyfLocaReader`, `CffTable`, `CffCharstringInterpreter`, `HmtxHheaReader`,
`KernTable`, and `StyleTable` exactly as `PathFiller` fronts `EdgeFlattener` and
`ScanlineRasterizer`: one public entry point coordinating several independently testable helpers.
`TrueTypeFont` also captures a font's OpenType `MATH` table and parses it on first use with the
internal `MathTable` and `OpenTypeCoverage` helpers, so the MathML package reads math layout data
from the core instead of parsing the font a second time.
`GlyfLocaReader` and `CffTable` both implement a small internal `IGlyphOutlineSource` abstraction
so `TrueTypeFont` dispatches `GetGlyphOutline` to whichever outline flavor the loaded font
actually uses without any type-checking of its own. `FontFaceCache` and `FontChain` are much
shallower units by comparison: they call `TrueTypeFont` as clients, not as internal helpers, and
have no supporting internal types of their own.

### Purpose

The `Fonts` subsystem provides dependency-free parsing and querying of TrueType (`glyf`-based)
and CFF/OpenType (`OTTO`-flavored, Type 2 charstring-based) SFNT font files, including selecting
an individual face out of a TrueType Collection (`ttcf`) container, as well as standalone classic
PostScript Type 1 and Type 1C font programs (PFB/PFA source, `eexec`-encrypted Type 1
charstrings). Its responsibility ends at
vector geometry and scalar metrics: it loads font structure, resolves codepoints to glyph
indices, decodes glyph contours into `DemaConsulting.CanvasNet.Geometry.Path`, reports advance
widths, returns pairwise kerning adjustments from classic `kern` format-0 subtables when present,
and resolves the font's bold/italic/fixed-pitch style classification from its `OS/2`, `head`, and
`post` tables. The subsystem also answers "which parsed font is this face of DemaConsulting.Fonts,
and which font of the standard chain draws a character that the chosen font lacks": `FontFaceCache`
parses each face once into a bounded shared cache, and `FontChain` selects the font and glyph for a
code point, the always-available default fonts, and the resolver over the standard chain, as a
format-agnostic capability any document-format consumer can call. Which fonts exist (the font data),
the CSS family resolution policy, and system-font discovery are the Shared Package's responsibility.
Text layout, shaping, hint execution, point-size scaling, and pixel rendering remain outside this
subsystem's boundary.

### Units

- **TrueTypeFont** — the first public unit of the subsystem. It exposes `Load(Stream)` /
  `Load(string)`, the explicit-face-selection overloads `Load(Stream, int)` / `Load(string, int)`,
  `Load(FontFace)` (the parsed font of a face of DemaConsulting.Fonts, from the shared bounded
  cache; equal faces share one instance),
  `LoadType1`/`LoadType1C` for standalone classic PostScript Type 1/Type 1C font programs,
  `GetFaceCount(Stream)` / `GetFaceCount(string)`, query methods for codepoint mapping, glyph
  outlines, advance widths, and kerning, and
  `IsBold`/`IsItalic`/`IsFixedPitch` for its derived style classification. Its unit design
  documents the internal helpers inline because none has an independent public contract beyond
  supporting `TrueTypeFont`; see *TrueTypeFont Unit Design* (`fonts/true-type-font.md`). For math
  layout it also reads a font's OpenType `MATH` table lazily through the internal
  `TryGetMathTable` (helpers `MathTable` and `OpenTypeCoverage`), which only the MathMl package
  uses, through friend access
- **FontFaceCache** — the second unit of the subsystem, internal. It turns a `FontFace` into the
  parsed `TrueTypeFont` through a thread-safe cache that holds at most 48 faces (the 26 faces of
  the standard chain and many more), evicts the least recently used face first, shares one parsed
  font between equal faces, parses each face once even under concurrent requests, never keeps a
  face that failed to parse, and remembers which face each font it parsed came from; see
  *FontFaceCache Unit Design* (`fonts/font-face-cache.md`)
- **FontChain** — the third unit of the subsystem, internal. It holds the standard fallback chain
  (`FontFallbackChain.CreateStandard` of the Liberation, Noto Sans, Noto Sans Math, Noto Sans
  Symbols, Noto Emoji, and Montserrat collections: 26 faces), loads the always-available default font of a
  design and style (`LoadDefault`), loads the font of a face or of a resolver result (`Load`,
  `LoadResolved`), creates the resolver over the standard chain (`CreateResolver`), and gives every
  text layout the font and glyph for a code point that the chosen font lacks (`Resolve`) and the list
  of the characters that nothing covers (`FindMissing`); see *FontChain Unit Design*
  (`fonts/font-chain.md`)

### Dependencies

The `Fonts` subsystem depends on the `Geometry` subsystem, specifically its `Path`,
`PathBuilder`, and `PathCommand` abstractions (used by `TrueTypeFont`), and, for
`FontFaceCache` and `FontChain`, on the `DemaConsulting.Fonts` Shared Package and its six data
packages (`FontFace`, `FontFallbackChain`, `FontResolver`, `GlyphFallback`, and the font
collections), which provide the font data and the selection policy; this assembly embeds no font.
`TrueTypeFont.GetGlyphOutline` returns raw vector
geometry in font design units: the `glyf`-flavored glyph decoder issues only `MoveTo`, `LineTo`,
`QuadraticBezierTo`, and `Close` commands, while the CFF/Type 2 charstring decoder issues only
`MoveTo`, `LineTo`, `CubicBezierTo`, and `Close` commands, both through `PathBuilder`. The
subsystem does **not** depend on `Canvas` or `Drawing` directly: it neither allocates surfaces
nor rasterizes pixels. The system-integration test that fills a glyph outline proves callers can
combine `Fonts` output with `Drawing.PathFiller` and `Canvas.Surface`, but that collaboration
happens outside the subsystem itself.

### Callers

`TrueTypeFont` is public API, called directly by consumers of the CanvasNet package (including
`TrueTypeFont.Load(FontFace)` for a face of DemaConsulting.Fonts); `FontFaceCache` and `FontChain`
are internal and are called by the CanvasNet packages that are granted friend access. Within this
repository, the subsystem is exercised by
dedicated `Fonts` unit tests, by real-font integration tests in
`TrueTypeFontRealFontIntegrationTests.cs` (covering real `.ttf`, `.otf`, and locally-assembled
`.ttc` fixtures, and the Noto Sans Math `MATH` table), by `FontFaceCacheTests.cs` and
`FontChainTests.cs`, and by the system-integration tests in `CanvasNetTests.cs`
that load a synthetic font, query metrics, obtain an outline, and render that outline through
`PathFiller` onto a `Surface`, and that load faces and resolve font-family lists through the
Shared Package. `FontChain.LoadResolved` and `FontChain.CreateResolver` resolve the default font of
the Svg codec's `text` elements, the fonts of the Vega-Lite text measurer, the `font` argument of the
OpenSCAD `text()` module, and the non-embedded fonts of the Pdf, Pptx, and Vsdx renderers.
`FontChain.Resolve` is called by `TextRenderer` for every character of every run (and so by Svg,
Charts, Vega-Lite and the tool), by OpenSCAD `text()`, by the Vega-Lite missing-glyph diagnostic
(`FindMissing`), and by the Pdf, Pptx and Vsdx font fallbacks.
