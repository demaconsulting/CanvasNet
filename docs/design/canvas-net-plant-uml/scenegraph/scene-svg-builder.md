### SceneSvgBuilder

![Scenegraph Structure](PlantUmlScenegraphView.svg)

The `SceneSvgBuilder` unit is the fourth software unit in the `Scenegraph` subsystem. Its source file is
`Scenegraph/SceneSvgBuilder.cs`, which defines the internal static class `SceneSvgBuilder`; the internal entry points
`PlantUmlDocument.RenderSvg` and the record `PlantUmlSvgPicture` are in `PlantUmlDocument.Svg.cs` (the *PlantUmlDocument
Unit Design*).

#### Purpose

`SceneSvgBuilder` is the producer of the typed SVG document of a diagram, the second producer of the public SVG document
model of the `DemaConsulting.CanvasNet.Svg` package after `MathMlSvgBuilder`: it writes a scene as the nodes of an
`SvgDocument` instead of pixels, so a diagram can leave the library as scalable, searchable SVG. It draws exactly what
`ScenePainter` paints, with the same placement and the same rules for what is drawn, so the two outputs are one scene
drawn twice. The unit's behavior is specified by the `CanvasNetPlantUml-Scenegraph-SceneSvgBuilder-*` requirements in
`docs/reqstream/canvas-net-plant-uml/scenegraph/scene-svg-builder.yaml`.

#### Data Model

- The input is the `Scene` (its items in paint order), the `ScenePlacement` that the raster painter would use, the
  picture size in pixels, the optional background, the title, the report sink of the call, and a cancellation token.
- The output is an `SvgDocument` whose root `svg` is `width` by `height` user units (device pixels of the picture) with
  a matching `viewBox` and an optional `title`; its children are the background `rect` of the call (when the background
  is not fully transparent) and one `g` that holds the nodes of the items in the units of the scene, with the
  placement as its `transform` (omitted when it is the identity).
- `SansFamilies`, `SerifFamilies`, `MonospaceFamilies`, and `MontserratFamilies` - the font-family chains: the
  Liberation family (or Montserrat) first, its installed equivalents (Arial and Helvetica, Times New Roman and Times,
  Courier New and Courier), and the CSS generic family last. `Families(family)` chooses the chain with
  `TextLayout.CssFamily`, so the face that was measured is the first family named.
- Styles are shared through `SvgFactory.Share`, so equal fills, strokes, and text styles share one instance.

#### Key Methods

- `Build(scene, placement, width, height, background, title, sink, token)` - checks the token, then maps each item in
  order and checks the token before each:
  - a `ScenePath` becomes an `SvgPath` of `Scene.ToPath` in scene units, with the fill color or `none`, and, when the
    painter would draw a stroke (`ScenePainter.DeviceStrokeWidth` above zero), the stroke color, the width, the miter
    limit 10 of the painter (the SVG default is 4), and the dash pattern when the painter would not draw it solid
    (`ScenePainter.DashFor`); its role is the class `plantuml-{role}`. A path the painter skips (empty, a coordinate
    that is not bounded, nothing to fill or stroke) is not written;
  - a `SceneText` becomes an `SvgText` at the start of the line on its baseline with `xml:space="preserve"`; a line with
    one drawn run holds the characters with the font, size, weight (700 for bold), style, and fill of the run; a line of
    several runs holds one `SvgTspan` per drawn run with an explicit `x` (the start of the line plus the advances of
    the runs before it, drawn or not, as the painter advances) and its own style. A run the painter does not draw
    (empty, transparent, a size or advance that is not bounded) is skipped but still takes its advance;
  - an underlined or struck run adds an `SvgRect` bar after the text, `Width` its advance, centered 0.1 of the size
    below the baseline or 0.3 above it, as thick as the larger of 0.07 of the size and half a device pixel (the
    constants of the painter);
  - any other kind of item throws a `PlantUmlRenderException` `plantuml-render-failed` naming the kind.
- Characters that XML cannot carry (a control character, an unpaired surrogate) are replaced by U+FFFD and reported once
  per line as the warning `plantuml-text-missing-glyph`, in a text line and in the title of the document alike; a valid
  surrogate pair is kept.
- The dash pattern is written in scene units (the group transform scales it with the stroke, as the painter scales
  both); `ScenePainter.DashFor` only decides whether the painter would draw it solid.
- The unit positions every run itself, so no kerning or shaping of the consumer changes the layout of a line.

#### Error Handling

A scene item of an unknown kind fails with the located `plantuml-render-failed` (the scene model is closed, so this
guards a future record); a canceled token throws `OperationCanceledException`; null arguments throw
`ArgumentNullException`. The document writer rejects a non-finite number with `InvalidOperationException`, which cannot
happen because every coordinate is checked to be finite and within the painter's magnitude before it is written. The
method builds a new document and shares no state, so a failure leaves nothing behind. The painted-pixel limit does not
apply to the export: nothing is painted.

#### Dependencies

The `SceneModel` unit (the items and `Scene.ToPath`), the `ScenePainter` unit (the placement, the bounds check, the
stroke width, the dash rule, and the bar constants, shared so that the two outputs draw the same things), the
`TextLayout` unit (`CssFamily`), the report sink of the package, and, of the Svg package, the `SvgDocumentModel` unit
(the document, `SvgRoot`, `SvgGroup`, `SvgText`, `SvgTspan`, `SvgPath`, `SvgRect`, `SvgViewBox`, and `SvgLength`) and
the `SvgStyleModel` unit (`SvgStyle`, shared through `SvgFactory.Share`), plus the core `Canvas` (`Rgba32`) and
`Geometry` (`Path`) subsystems, all through the public API of the Svg package. `PlantUmlSvgPicture.ToSvgText` uses
`SvgDocument.ToSvgString`.

#### Callers

`PlantUmlDocument.RenderSvg` builds the SVG of every export with it. The viewer reaches the export through
`PlantUmlDocument.RenderSvg` for the `.svg` output of the tool.
