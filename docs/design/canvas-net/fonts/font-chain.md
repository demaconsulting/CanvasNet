### FontChain

`FontChain` is an internal static software unit in the `Fonts` subsystem. It is the single place
where CanvasNet meets the font selection of the `DemaConsulting.Fonts` Shared Package: it owns the
standard fallback chain, the always-available default fonts, the resolver over that chain, and the
glyph lookup that every text layout uses to draw a character that the chosen font has no glyph for.
No text path loads a font or builds a fallback chain of its own.

#### Purpose

The Liberation fonts cover Latin, Greek, Cyrillic, and common punctuation, but not mathematical
operators, most arrows, symbols, or emoji. A character such as U+221D (proportional to) or U+1F600
(a smiling face) would otherwise be drawn as the font's missing-glyph box (`.notdef`) with no
diagnostic. The unit supplies the per-character fallback that every text path of the library
shares, so that the box becomes a real glyph where a font of the chain has one, and a caller can
report the remaining cases. It also gives callers one machine-independent way to obtain a usable
font at all (the default Liberation fonts) and one resolver for CSS font-family lists.

#### The Standard Chain

`FontChain.Standard` is `FontFallbackChain.CreateStandard` of the six font packages that CanvasNet
references, in this order:

1. **Liberation** (`DemaConsulting.Fonts.Liberation`) - Sans, Serif, and Mono in four styles each
   (12 faces): the default fonts.
2. **Noto Sans** (`DemaConsulting.Fonts.NotoSans`) - Regular, Bold, Italic, and Bold Italic (4 faces):
   Greek, Cyrillic, Latin extensions, and other scripts the Liberation fonts lack.
3. **Noto Sans Math** (`DemaConsulting.Fonts.NotoMath`) - mathematical operators, arrows,
   supplemental mathematical symbols.
4. **Noto Sans Symbols and Symbols 2** (`DemaConsulting.Fonts.NotoSymbols`) - symbols, geometric
   shapes, and rare symbols.
5. **Noto Emoji** (`DemaConsulting.Fonts.NotoEmoji`) - monochrome emoji.
6. **Montserrat** (`DemaConsulting.Fonts.Montserrat`) - Light (300), Regular, Bold, ExtraBold (800),
   Italic, and Bold Italic (6 faces). It is not one of the standard stages, so `CreateStandard` places
   it after them: it never changes which font supplies a glyph that an earlier stage covers, and a
   `font-family` of `Montserrat` finds its faces in the chain by name without any installed font. It
   lets a diagram match a document theme that uses Montserrat.

That is 26 faces. The chain is machine independent: no installed font is consulted unless a caller
turns system fonts on in its resolver options, so a result does not depend on the machine. The
fallback follows the weight and style of the primary font where the chain has it (the Liberation
faces). The Noto fonts have 1000 units per em (Liberation: 2048), so a caller must scale a fallback
glyph with the units per em of the font that supplies it, which `Resolve` makes possible by returning
that font.

#### Key Methods

- **`Standard`** - the chain described above.
- **`Load(face)`** - the parsed font of a face from `FontFaceCache.Shared`.
- **`LoadResolved(resolved)`** - the parsed font of a `ResolvedFont` that the resolver returned. A face
  whose data this library cannot parse or read (an installed file that is damaged, was removed after
  the scan, or is in a format that CanvasNet does not read) is replaced by the default face of the
  nearest weight (`ResolvedFont.Weight`) and the same style, so a text path never fails for an unusable
  installed font.
- **`LoadDefault(serif, fixedPitch, bold, italic)`** and **`LoadDefault(serif, fixedPitch, weight, italic)`** -
  the always-available default font: the chain's default face for each of the 16 combinations of design
  and style (Liberation Sans, Serif, or Mono; a fixed-pitch design wins over serif), parsed through the
  cache. The weight overload takes a CSS weight (1 to 1000) and gives the Liberation face of the nearest
  weight by the CSS Fonts Level 4 rule (`FontFallbackChain.FindDefault` with a weight): regular up to 500,
  bold from 600, and the faces of the bold flag at 400 and 700.
- **`TryLoadInstalled(hint, bold, italic, serif, fixedPitch)`** and **`LoadInstalledOrDefault(...)`** - the
  0.3.0 matching of a family-name hint against the installed fonts, for the Pdf, Pptx, and Vsdx text paths: the
  `SystemFontCatalog.FindBestMatch` of DemaConsulting.Fonts (an exact family match, else the well-known generic
  families), loaded through `Load` by the face and its face index (so a member of a `.ttc` works). The installed
  fonts are consulted unconditionally by these two methods; a caller that must not use them does not call them.
  `TryLoadInstalled` gives `null` when nothing matches or the file cannot be read; `LoadInstalledOrDefault` then
  gives `LoadDefault` of the design and style. Both have an overload that takes a CSS weight instead of the bold
  flag (the weight overload of `SystemFontCatalog.FindBestMatch` and of `LoadDefault`); the Pdf, Pptx, and Vsdx
  callers carry only a bold flag and keep the flag overloads.
- **`CreateResolver(options, cancellationToken)`** - a `FontResolver` over the standard chain, with the
  Liberation Sans face as the last resort. The default options consult no installed font. Callers that
  know a CSS weight (the Svg, Vega-Lite, and Mermaid packages) call `FontResolver.Resolve(families, weight,
  italic, out failure)`, which selects the face of the family by weight, taking the face of the nearest
  weight when the family has none of that weight (a family such as Montserrat has Light, Regular, Bold,
  and ExtraBold); the bold-flag overload stands for the weights 700 and 400.
- **`Resolve(primary, codePoint)`** and **`Resolve(primary, codePoint, chain)`** - the primary font and
  its glyph when it maps the code point (the fast path: nothing is read from the chain and no category
  lookup is made, so text the primary font covers is unaffected); otherwise, when
  `GlyphFallback.NeedsGlyph` of the Shared Package accepts the code point, the first candidate font of
  the chain that covers it (skipping the primary by reference) with that font's glyph; otherwise the
  primary font and glyph 0. A candidate is checked with `FontFace.Covers`, which reads only the
  character map of the face, so a font that cannot help is never parsed. The candidates are those of
  `FontFallbackChain.GetCandidates(face)` when the primary font came from `Load` (the cache knows its
  face, so the design, serif or not, and style are the face's), and those of
  `GetCandidates(serif: false, primary.IsFixedPitch, primary.IsBold, primary.IsItalic)` for any font
  that a caller parsed itself (a user-supplied font or one embedded in a document); such a font carries a
  bold flag but no weight class, so its candidates are chosen by the flag.
- **`FindMissing(primary, text)`** - the distinct code points of the text, in ascending order, for which
  `Resolve` ends at glyph 0 and `NeedsGlyph` is true. A lone surrogate is judged as U+FFFD, because the
  text is enumerated as Unicode scalars exactly as the renderers do. White space and invisible
  characters (variation selectors, joiners, bidirectional marks, other format and control characters)
  need no glyph and are never listed.

#### Error Handling

`Load`, `LoadResolved`, `Resolve`, and `FindMissing` throw `ArgumentNullException` for a `null`
argument. `Load` lets the exceptions of the cache through (`InvalidDataException`, `IOException`);
`LoadResolved` catches them and substitutes the default face. `LoadDefault` throws
`InvalidOperationException` only if the standard chain had no default face, which would be a
packaging defect.

#### Dependencies

`FontFaceCache`, `TrueTypeFont`, and the `DemaConsulting.Fonts` Shared Package (`FontFallbackChain`,
`FontResolver`, `FontResolverOptions`, `ResolvedFont`, `GlyphFallback`, `FontFace`) with its six data
packages.

#### Callers

- `TextRenderer` (`MeasureText`, `DrawText`, `CreateTextPath`, `TruncateToWidth`) - and through it
  Svg, Charts, Vega-Lite, and the tool's contact sheet and grid overlay.
- `ScadTextGeometry` (OpenSCAD `text()`), which warns for the characters that stay missing.
- Vega-Lite's `TextMeasurer.FindMissingGlyphs`, behind the `vl-text-missing-glyph` warning.
- The Pdf, Pptx, and Vsdx renderers, for their default fonts and font fallbacks.
- The `MathFont` unit of `DemaConsulting.CanvasNet.MathMl`, which resolves every character of a
  MathML token against Noto Sans Math first.

#### Thread Safety

Stateless apart from the read-only standard chain and the thread-safe `FontFaceCache.Shared`; safe
for concurrent use.
