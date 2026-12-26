### SceneSvgBuilder

![Scenegraph Structure](VegaLiteScenegraphView.svg)

The `SceneSvgBuilder` unit is the seventh software unit in the `Scenegraph` subsystem. It consists of four source files
in the `DemaConsulting.CanvasNet.VegaLite.Scenegraph` namespace that make up the internal sealed partial class
`SceneSvgBuilder`: `SceneSvgBuilder.cs` (the entry point, the document, groups, clips, rectangles, rules, paths, arcs,
trails, symbols, font-family chains, and the XML-safe text), `SceneSvgBuilder.Paint.cs` (fills, gradients, and strokes),
`SceneSvgBuilder.Text.cs` (text), and `SceneSvgBuilder.Images.cs` (pictures); the internal entry points
`VegaLiteDocument.RenderSvg` and the record `VegaLiteSvgPicture` are in `VegaLiteDocument.Svg.cs` (the *VegaLiteDocument
Unit Design*). The SysML2 model names the unit `VegaLiteSceneSvgBuilder`.

#### Purpose

`SceneSvgBuilder` is the producer of the typed SVG document of a chart, the fourth producer of the public SVG document
model
of the `DemaConsulting.CanvasNet.Svg` package after the MathML, PlantUML, and Mermaid ones: it writes a scene as the
nodes of an `SvgDocument` instead of pixels, so a chart can leave the library as scalable, searchable SVG. It draws
exactly what `ScenePainter` paints, with the same placement and the same rules for what is drawn, and the geometry is
made by the code of the painter (`ScenePainter.SegmentsPath`, `SymbolPath`, `ArcGeometry.Build`, `TrailPath`,
`RectanglePath`), so the two outputs are one scene drawn twice. The unit's behavior is specified by the
`CanvasNetVegaLite-Scenegraph-SceneSvgBuilder-*` requirements in
`docs/reqstream/canvas-net-vega-lite/scenegraph/scene-svg-builder.yaml`.

#### Data Model

- The input is the `Scene`, the `ScenePlacement` that the raster painter would use, the picture size in pixels, the
  title, the `TextMeasurer` of the render (it resolves the fonts and truncates the lines as the painter does), the
  `SceneImageSource` of the render (or null), the limit of embedded picture pixels, the report sink, and a cancellation
  token. The builder is created for one build (`Build` is the static entry point) and holds the clip
  paths, the gradients, the pixels embedded so far, and the encoded pictures.
- The output is an `SvgDocument` whose root `svg` is `width` by `height` user units (device pixels of the picture) with
  a matching `viewBox` and an optional `title`; its children are a `defs` with the clip paths and gradients (when there
  are any), the background `rect` of the scene (when it is a color with alpha), and one `g` that holds the nodes of the
  root group in the units of the scene, with the placement as its `transform` (omitted when it is the identity).
- `SansFamilies`, `SerifFamilies`, and `MonospaceFamilies` - the font-family chains (Liberation first, its installed
  equivalents, the CSS generic family last); `Families(face)` chooses the chain from the face the measurer resolved the
  text to, and puts the family of any face that is not Liberation (a directory or installed font, or a Noto face of the
  standard chain) first.
- Clip paths are keyed by their rectangle (`vl-clip-{n}`), gradients by their vector and stops (`vl-gradient-{n}`), both
  numbered in the order they were first needed; styles are interned per document.

#### Key Methods

- `Build(scene, placement, width, height, title, measurer, images, maxEmbeddedPixels, sink, token)` - checks the
  arguments and the token, then maps each item in order and checks the token before each; the class of every node is
  `vl-{role}` (white space and characters XML cannot carry replaced):
  - a `SceneGroup` is a `g` with the `translate` of its offset (omitted for zero) holding its background and then its
    children; with a clip the children are inside a `g` whose `clip-path` is the `clipPath` of the rectangle (held
    within the painter's magnitude bound); a clip with no area or that is not a number hides the children, not the
    background; a group beyond the bound, or with nothing to draw, is not written;
  - a `SceneRect` is an `SvgRect` (corner radius clamped to half the smaller side), or an `SvgPath` of
    `ScenePainter.RectanglePath` for per-corner radii; a `SceneRule` an `SvgLine` (stroked, never filled); a `ScenePath`
    of points an `SvgPolyline` or, closed, an `SvgPolygon`, and one of commands an `SvgPath` of
    `ScenePainter.SegmentsPath`; a `SceneArc` an `SvgPath` of `ArcGeometry.Build` with the translation to its center; a
    `SceneTrail` one `SvgPath` of `ScenePainter.TrailPath` (a single path, as Vega's trail, so a translucent trail
    composites once); a `SceneSymbol` an `SvgCircle` (a circle without a gradient) or an `SvgPath` of
    `ScenePainter.SymbolPath` with the rotation and translation as its transform;
  - the fill is the color with the opacities folded into the alpha, the stroke the width, cap, join, miter limit (when
    not 4), and the dash pattern and offset in scene units when `ScenePainter.DashArray` would draw dashes; a gradient
    is an `SvgLinearGradient` in user space with the vector the painter places on the bounding box of the geometry,
    stops with the fill opacity as `stop-opacity`, equal gradients shared; an unusable gradient is the solid fill;
  - a `SceneText` is one `SvgText` for each line the measurer draws (trimmed, truncated, not empty) at its baseline,
    with `xml:space="preserve"`, the anchor, the font family chain, size, weight (the weight of the face that was
    drawn: `ResolvedFont.Weight`, so the SVG says 300 for the Light face of Montserrat and 700 for the Bold face that a
    Liberation weight of 600 selects, as the raster picture draws them), style, and fill; a rotated item is an
    `SvgGroup` that turns about the position, by `ScenePainter.Rotation` (the angle itself, as the painter turns, not
    reduced modulo a turn; a symbol turns by the same definition, and an angle of zero of either sign does not turn);
    text the painter does not draw (`ScenePainter.IsDrawable`) is not written;
  - a `SceneImage` is asked of the `SceneImageSource` as the painter asks (once for each link and device size, limited
    by `MaxImages`), placed by `ScenePainter.TryPlace`, and written as an `SvgImage` of that box with
    `preserveAspectRatio` none, the opacity, `image-rendering: pixelated` when not smoothed, and a PNG `data:` URI of
    the picture at its own size (encoded once for a picture shown again); the pixels of the picture count against the
    limit before it is written and the picture that would pass it fails with the located `VegaLiteRenderException`
    naming `MaxPaintedPixels`; the size of the document is bounded as well, by the limits of the SVG reader of this
    library: a picture as a data URI may have at most `SvgLimits.MaxAttributeLength` (1,000,000) characters, and all the
    written copies of all pictures together at most `SvgLimits.MaxDocumentCharacters` (5,000,000), each failing with a
    located `VegaLiteRenderException` that names the limit and the item before the document is built, and
    `VegaLiteSvgPicture.ToSvgText` refuses a whole document longer than the same total; a picture the resolver does not
    give is reported by the loader (`vl-mark-image-unresolved`); a chart without a resolver draws no picture, as for
    pixels;
  - any other kind of item throws a located `VegaLiteRenderException` naming the kind.
- Characters that XML cannot carry are replaced by U+FFFD and reported as `vl-text-missing-glyph`, in a line of text and
  in the title alike; a valid surrogate pair is kept. A number that is not finite as a single is never written: the item
  that holds it is not written.

#### Error Handling

An item of an unknown kind fails with the located render exception, also inside a group; embedded pictures past the
limit fail with the render exception that names `VegaLiteLimits.MaxPaintedPixels`; a canceled token throws
`OperationCanceledException`; null arguments throw `ArgumentNullException`. The document writer rejects a non-finite
number, which cannot happen because every number is checked before it is written. A build creates a new document and
shares no state, so a failure leaves nothing behind.

#### Known Differences From The Raster Picture

- **Edges of pictures.** The painter draws the box of a picture, on fractional pixels, with anti-aliased edges; the SVG
  renderer of `CanvasNetSvg` draws an `image` into the whole pixels of its box. The SVG holds the exact box, which a
  browser draws as the painter does; the parity harness leaves out the one pixel ring around each picture and compares
  everything else.
- **Pictures** are embedded in each `image` that shows them, at the size the resolver gave, so a chart with a picture
  for every row grows with the number of rows (bounded by the limit of painted pixels and by the size limits above,
  which every copy counts against); sharing one embedded picture by reference (a shared `image` in `defs` that `use`
  shows) is deferred (the box of each picture differs, so a shared image needs more than a plain `use`).
- **Control characters.** The painter draws a missing-glyph box for a line feed inside a line; the SVG carries the
  character, which a reader shows as white space. Both are reported as `vl-text-missing-glyph` by the render.
- **Fonts.** The text is real text in the named fonts, so its appearance in another viewer depends on the fonts
  installed there; the position of every line is kept.
- **Positions** are positions in the pixels of a surface and are not reported by the export.

#### Dependencies

The `SceneModel` unit (the items), the `ScenePainter` unit (the placement, the bounds check, the stroke width, the dash
rule, the geometry builders, the picture placement, and the flattening tolerance of the default painter, shared so that
the two outputs draw the same things), the `ArcGeometry`, `CssPaint`, and `SymbolPathParser` units (through the
painter), the `TextMeasurer` unit of the `Guides` subsystem (the fonts and the truncation), the report sink and the
exceptions of the package, `PngCodec` of the core `Codecs` subsystem (the pictures), and, of the Svg package, the
`SvgDocumentModel` unit (the document, `SvgRoot`, `SvgGroup`, `SvgDefs`, `SvgText`, `SvgPath`, `SvgRect`, `SvgLine`,
`SvgCircle`, `SvgPolyline`, `SvgPolygon`, `SvgImage`, `SvgClipPath`, `SvgLinearGradient`, `SvgViewBox`, and `SvgLength`)
and the `SvgStyleModel` unit (`SvgStyle`, shared through `SvgFactory.Share`), plus the core `Canvas` (`Rgba32`,
`Surface`, `CssColor`) and `Geometry` (`Path`) subsystems, all through the public API of the Svg package.
`VegaLiteSvgPicture.ToSvgText` uses `SvgDocument.ToSvgString`.

#### Callers

`VegaLiteDocument.RenderSvg` builds the SVG of every export with it. The viewer reaches the export through
`VegaLiteDocument.RenderSvg` for the `.svg` output of the tool.
