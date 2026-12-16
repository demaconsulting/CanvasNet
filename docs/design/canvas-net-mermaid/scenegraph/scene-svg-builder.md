### SceneSvgBuilder

![Scenegraph Structure](MermaidScenegraphView.svg)

The `SceneSvgBuilder` unit is the fourth software unit in the `Scenegraph` subsystem. It consists of four source files
in the `DemaConsulting.CanvasNet.Mermaid.Scenegraph` namespace that make up the internal sealed partial class
`SceneSvgBuilder`: `SceneSvgBuilder.cs` (the entry point, the document, groups, paths, strokes, font-family chains, and
the XML-safe text), `SceneSvgBuilder.Text.cs` (text lines), `SceneSvgBuilder.Shadow.cs` (drop shadows), and
`SceneSvgBuilder.Images.cs` (pictures); the internal entry points `MermaidDocument.RenderSvg` and the record
`MermaidSvgPicture` are in `MermaidDocument.Svg.cs` (the *MermaidDocument Unit Design*). The SysML2 model names the unit
`MermaidSceneSvgBuilder`.

#### Purpose

`SceneSvgBuilder` is the producer of the typed SVG document of a diagram, the third producer of the internal typed model
of the `DemaConsulting.CanvasNet.Svg` package after `MathMlSvgBuilder` and the PlantUML `SceneSvgBuilder`: it writes a
scene as the nodes of an `SvgDocument` instead of pixels, so a diagram can leave the library as scalable, searchable
SVG. Mermaid has one scene model for every diagram type it draws (flowchart, sequence, class, state, entity
relationship, pie, gantt, mindmap, packet, and git graph), so this one builder is the SVG export of all of them. It
draws exactly what `ScenePainter` paints, with the same placement and the same rules for what is drawn, so the two
outputs are one scene drawn twice. The unit's behavior is specified by the
`CanvasNetMermaid-Scenegraph-SceneSvgBuilder-*` requirements in
`docs/reqstream/canvas-net-mermaid/scenegraph/scene-svg-builder.yaml`.

#### Data Model

- The input is the `Scene` (its items in paint order and its picture loader), the `ScenePlacement` that the raster
  painter would use, the picture size in pixels, the optional background, the title, the font resolver of the call, the
  limit of embedded picture pixels, the report sink of the call, and a cancellation token. The builder is created for
  one build (`Build` is the static entry point) and holds the style pool, the filters, the pixels embedded so far, and
  the call's resources.
- The output is an `SvgDocument` whose root `svg` is `width` by `height` user units (device pixels of the picture) with
  a matching `viewBox` and an optional `title`; its children are a `defs` with the shadow filters (when there are any),
  the background `rect` of the call (when the background is not fully transparent), and one `g` that holds the nodes of
  the items in the units of the scene, with the placement as its `transform` (omitted when it is the identity).
- `SansFamilies`, `SerifFamilies`, and `MonospaceFamilies` - the font-family chains: the bundled Liberation family
  first, its installed equivalents (Arial and Helvetica, Times New Roman and Times, Courier New and Courier), and the
  CSS generic family last. `Families(family)` chooses the chain from the family of the face the font resolver of the
  call resolved the run to, so the face that was measured is the first family named, whatever the CSS family list of the
  run (Mermaid's `"trebuchet ms", verdana, arial` resolves to Liberation Sans).
- Styles are interned in an `SvgStylePool` per document, so equal fills, strokes, and text styles share one instance.
- Shadows are keyed by their region, offset, standard deviation, and color, so equal shadows of equal shapes share one
  filter with the id `mermaid-shadow-{n}`, numbered in the order they were first needed.

#### Key Methods

- `Build(scene, placement, width, height, background, title, fonts, maxEmbeddedPixels, sink, token)` - checks the
  arguments and the token, then maps each item in order and checks the token before each; a `SceneGroup` is a `g`
  with the `translate` of its offset (omitted for a zero offset) around the nodes of its children, not written when it
  has none or when the painter would not draw it (an accumulated offset that is not bounded); the class of every node is
  `mermaid-{role}` (white space replaced, characters XML cannot carry replaced):
  - a `ScenePath` becomes an `SvgPath` of `Scene.ToPath` in scene units, with the fill color or `none`, the even-odd
    rule when the scene says so, and, when the painter would draw a stroke (`ScenePainter.DeviceStrokeWidth` above
    zero), the stroke color and width, the cap and the join where they are not the defaults of SVG, and the dash pattern
    and offset in scene units when the painter would not draw it solid (`ScenePainter.DashFor`); the miter limit 4 of
    the painter is the default of SVG. A path the painter skips (empty, a coordinate that is not bounded, a geometry
    without a box, nothing to fill or stroke) is not written;
  - a `SceneText` becomes an `SvgText` on its baseline with `xml:space="preserve"`: a line of one run holds the
    characters with the anchor of the scene as `text-anchor` and the font, size, weight (700 for bold), style, and fill
    of the run; a line of several runs holds one `SvgTspan` per drawn run with an explicit `x`, the start of the line
    (from the anchor and the total measured advance) plus the advances of the runs before it, drawn or not, as the
    painter advances. Each run is measured with the font resolver of the call at its scene size (the advance is
    proportional to the size), the same resolver that measured the labels. A run the painter does not draw (empty, a
    size that is not positive and bounded, or neither a fill nor a stroke) is skipped but still takes its advance. The
    stroke of a line is the stroke of its runs (width, cap, and join); an underlined run adds an `SvgPath` bar after the
    text, the geometry of `ScenePainter.UnderlineBar` across the advance of the run; a rotated line is an `SvgGroup`
    whose transform is the rotation about the pivot, around the text and its bars, and a line whose angle, pivot, or
    turned box the painter would not draw is not written;
  - a `ScenePath` with a drop shadow gets the `filter` reference of an `SvgFilter` in the `defs` of the document with
    one `SvgFeDropShadow` of the offset, the blur (kept to the painter's 64 device pixels), and the shadow color (its
    RGB as the flood color, its alpha as the flood opacity), over a region in the user space of the shape that holds the
    shape grown by its stroke and the moved shadow grown by the reach of the painter's three box blurs; a shadow the
    painter would not draw (a transparent color, an offset that is not bounded, a negative or non-finite blur) is not
    written;
  - a `SceneImage` becomes an `SvgImage` of the box the painter fills (the device box snapped outward to whole pixels,
    in the units of the enclosing group), with `preserveAspectRatio` none, the opacity of the item, and the `href` of a
    PNG `data:` URI of the picture that the loader of the scene gives for that device size (stretched to it when it
    comes back at another size). The pixels of the pictures are charged to the limit before each is loaded, and the
    picture that would pass it fails with the located `mermaid-limit-exceeded`; a picture the loader cannot give, a
    scene without a loader, and a box larger than the largest picture are reported as `mermaid-image-unresolved` and not
    written;
  - any other kind of item throws a `MermaidRenderException` `mermaid-render-failed` naming the kind.
- Characters that XML cannot carry (a control character, an unpaired surrogate) are replaced by U+FFFD and reported once
  per line as the warning `mermaid-text-missing-glyph`, in a text line and in the title of the document alike; a valid
  surrogate pair is kept.
- The title is the accessibility title of the diagram, else its title (chosen by `MermaidDocument.RenderSvg`), written
  sanitized.
- The dash pattern and its offset are written in scene units (the group transform scales them with the stroke, as the
  painter scales both).

#### Error Handling

A scene item of an unknown kind fails with the located `mermaid-render-failed` (the scene model is open to new records,
so this guards a future one), also inside a group; embedded pictures past the limit fail with `mermaid-limit-exceeded`;
a canceled token throws `OperationCanceledException`; null arguments throw `ArgumentNullException`. The document writer
rejects a non-finite number with `InvalidOperationException`, which cannot happen because every coordinate is checked to
be finite and within the painter's magnitude before it is written. A build creates a new document and shares no state,
so a failure leaves nothing behind. The painted-pixel limit counts only the embedded pictures: nothing else is painted.

#### Known Differences From The Raster Picture

- **Shadows.** The painter blurs a shadow with the three box blurs of the SVG specification's approximation and the SVG
  renderer of `CanvasNetSvg` with the same three passes but takes the box size as a radius, so its blur is about twice
  as wide: the shadow of the SVG falls off more slowly. A browser draws the filter as the specification says, as the
  painter does. The parity harness therefore compares the diagrams that have a shadow without it (and compares the full
  export with the production picture within a bound).
- **Semicircle arcs.** A circle drawn as two semicircle arcs (the outer circle of a pie chart, the bullets of a git
  graph) has a chord that is the diameter, so the center of each arc is only as well defined as the float rounding of
  its end points and radius; at a fitted scale the painter and the SVG renderer round them a few millionths of a pixel
  apart, which moves the arc by some hundredths of a pixel. Three fixtures differ for that reason in a fitted box (see
  *Parity Tolerance* in the verification design).
- **Pictures** are embedded at the device size of the picture of the export, not as the file they came from, so another
  size of the same SVG scales the raster.
- **Fonts.** The text is real text in the named fonts, so its appearance in another viewer depends on the fonts
  installed there; the position of every run of a line of several runs is kept.

#### Dependencies

The `SceneModel` unit (the items and `Scene.ToPath`), the `ScenePainter` unit (the placement, the bounds check, the
stroke width, the dash rule, the underline bar, the turned box, and the shadow blur limit, shared so that the two
outputs draw the same things), the font resolver and `TextRenderer.MeasureText` of the core `Fonts` and `Rendering`
subsystems (the advances of the runs), `PngCodec` of the core `Codecs` subsystem (the pictures), the report sink and the
codes of the package, and, of the Svg package, the `SvgDocumentModel` unit (the document, `SvgRoot`, `SvgGroup`,
`SvgDefs`, `SvgText`, `SvgTspan`, `SvgPath`, `SvgRect`, `SvgImage`, `SvgViewBox`, `SvgLength`, and `EquatableArray`),
the `SvgFilterModel` unit (`SvgFilter` and `SvgFeDropShadow`), and the `SvgStyleModel` unit (`SvgStyle` and
`SvgStylePool`), plus the core `Canvas` (`Rgba32`, `Surface`) and `Geometry` (`Path`) subsystems.
`MermaidSvgPicture.ToSvgText` uses the `SvgWriter` unit.

#### Callers

`MermaidDocument.RenderSvg` builds the SVG of every export with it. The viewer reaches the export through
`MermaidDocument.RenderSvg` for the `.svg` output of the tool.
