## MathMlSvgBuilder

![CanvasNetMathMl Structure](CanvasNetMathMlView.svg)

The `MathMlSvgBuilder` unit is a direct unit of CanvasNetMathMl in the root namespace `DemaConsulting.CanvasNet.MathMl`.
Its source file is `MathMlSvgBuilder.cs`, which defines the internal static class `MathMlSvgBuilder`; the public entry
points `MathMlDocument.RenderSvg` and the public record `MathMlSvgPicture` are in `MathMlDocument.Svg.cs` and
`MathMlSvgPicture.cs` (the *MathMlDocument Unit Design*).

### Purpose

`MathMlSvgBuilder` is the producer of the typed SVG document of an equation, the first producer of the public SVG
document model of the `DemaConsulting.CanvasNet.Svg` package: it writes a laid-out equation (a `MathBox` tree) as the
nodes of an `SvgDocument` instead of pixels, so the equation can leave the library as scalable, searchable SVG. It draws
exactly what `MathMlPainter` paints, at the same device positions, so the two outputs are one layout drawn twice. The
unit's behavior is specified by the `CanvasNetMathMl-MathMlSvgBuilder-*` requirements in
`docs/reqstream/canvas-net-math-ml/math-ml-svg-builder.yaml`.

### Data Model

- The input is the plan of `MathMlPainter` (`Plan`): the paint items of the visible boxes in the order of the passes
  (backgrounds, glyphs, rules, borders), each with the position of its box, and the `MathPlacement` (scale and device
  origin) that the raster painter would use, the picture size in pixels, the optional background, the glyph limit, and
  the text alternative.
- The output is an `SvgDocument` whose root `svg` is `width` by `height` user units (device pixels of the picture) with
  a `viewBox` of the same size, an optional `title` (the `alttext`), and as children, in paint order: the background
  rectangle of the call, then one node per item.
- `BundledFontFamily` - `Noto Sans Math`, the family the equation is laid out with; every `text` names it first, then
  `STIX Two Math`, `Cambria Math`, `Latin Modern Math`, the CSS generic family `math`, and `serif`. The text is real
  text in these fonts, so its appearance in another viewer depends on the fonts installed there.
- Styles are shared through `SvgFactory.Share`, so equal fills and equal text styles share one instance.

### Key Methods

- `Build(root, placement, width, height, background, maxPaintedGlyphs, title, token)` - checks the token; takes the plan
  (so too many glyphs fail with the located `mathml-limit-exceeded` before anything is built); adds the background
  rectangle when a background is given; then maps each item and checks the token every 64 items:
  - a glyph item that `IsTextGlyph` accepts becomes an `SvgText` at `x`, `y` = the translation of the glyph transform
    (the pen position on the baseline), holding the character, with `font-family`, `font-size` (the glyph size times the
    scale), `font-weight` 400, `font-style` normal, and the `fill` color of the glyph;
  - any other glyph item becomes an `SvgPath` of its outline transformed by `MathMlPainter.GlyphTransform` (a glyph
    without contours is skipped, as the raster painter skips it), filled with its color;
  - a rule item, a background item, and each of the four sides of a border item (`MathMlPainter.BorderSides`) become an
    `SvgRect` at `MathMlPainter.DeviceRect` filled with the color of the item (an empty rectangle is skipped).
- `IsTextGlyph` - a glyph is text only when the layout recorded the character it was chosen for (`GlyphItem.CodePoint`),
  the glyph is not the missing-glyph box (glyph 0), XML can carry the character, and the math font of
  DemaConsulting.Fonts with its fallback chain resolves the character to this very font and glyph, so a renderer that
  has these fonts draws the glyph that was laid out. The glyphs of size variants and of the pieces of an assembly have
  no character and become paths; this is how stretched fences, braces, integrals, and radicals travel as exact outlines.
- Characters outside the Basic Multilingual Plane (the mathematical italic letters of `mi`) are one `text` holding the
  surrogate pair and one position, so a renderer that addresses UTF-16 code units draws them as one run.
- The unit positions every glyph itself (one `text` per glyph, one position each), so no kerning, ligature, or shaping
  of the consumer changes the layout; the math layout places glyphs by their advances without kerning.

### Error Handling

More glyphs than the limit throws the located `MathMlRenderException` `mathml-limit-exceeded` of the plan, before
anything is built; a canceled token throws `OperationCanceledException`; a null root throws `ArgumentNullException`. The
document writer rejects a non-finite number with `InvalidOperationException`, which cannot happen for a finite layout
(the frame checks the size first). The method builds a new document and shares no state, so a failure leaves nothing
behind.

### Dependencies

The `MathMlPainter` unit (the plan, the glyph transform, the border sides, the device rectangles, the cancellation
interval), the `MathBox` unit (the items), the `MathFont` unit (the character-to-glyph resolution that proves a glyph is
text), and, of the Svg package, the `SvgDocumentModel` unit (the document, `SvgRoot`, `SvgText`, `SvgPath`, `SvgRect`,
`SvgViewBox`, and `SvgLength`) and the `SvgStyleModel` unit (`SvgStyle`, shared through `SvgFactory.Share`), plus the
core `Canvas` (`Rgba32`) and `Geometry` (`Path`) subsystems, all through the public API of the Svg package.
`MathMlSvgPicture.ToSvgText` uses `SvgDocument.ToSvgString`.

### Callers

`MathMlDocument.RenderSvg` builds the SVG of every export with it. The export is public: a host (a document or PDF
generator) calls `MathMlDocument.RenderSvg` and places the picture by its baseline, and the viewer uses it for the
`.svg` output of the tool.
