## Model

![Model Structure](CanvasNetSvgModelView.svg)

The `Model` subsystem is the typed, immutable object model of an SVG document: the shared data every
SVG-producing or SVG-consuming part of CanvasNet will use instead of an XML tree (issue #184). It holds no behavior
beyond equality, an id index, and style interning; reading and writing are in the `Serialization` subsystem.

### Overview

An SVG document is modeled as a tree of sealed records. The model is closed (every node type derives from
`SvgNode` through a constructor only this assembly can call), immutable (rewriting uses a `with` copy), and
value-comparable (two models with the same content are equal), which is what a load, write, load round trip needs
in order to prove that the writer loses nothing. Style is stored once per element as the winning *specified* value of
each presentation property, with the CSS cascade already resolved by the reader; the model keeps no style sheet and no
`style` attribute, so a document is self-contained and can be spliced into another. Inheritance, percentages, and
every unit that needs render context are resolved by the renderer, never stored.

The subsystem is public API: `SvgDocument` (with its `SvgFactory` and `SvgPathBuilder` helpers), the node records, the
styles, and the values are the document model that callers build, load, save, and render, and that the producers
(`MathMl`, `PlantUml`, `Mermaid`, `VegaLite`) make. Only the plumbing stays `internal`: the immutable list behind the
list properties (`SvgList<T>`), the keyword tables (`SvgKeywords`), and the load side table (`SvgNotes`, `SvgNodeNotes`,
`SvgPositionBindings`). Every number of the model is a `float`, the type of the canvas pipeline (`Vector2`, `Matrix3x2`,
`Geometry.Path`); the helpers take `double` and narrow once. The public API is guarded by a baseline
(`PublicAPI.Unshipped.txt`), so a change of it is a deliberate edit.

### Units

- **SvgDocumentModel** - the value types (`EquatableArray<T>`, `SvgLength`, `SvgViewBox`, `SvgAspectRatio`, `SvgRef<T>`,
  `SvgHref`, `SvgPathData`, `SvgTag`), the keyword tables, the node records (structure, shapes, text, image, paint
  servers, clip path, mask, marker), and `SvgDocument` with its diagnostics and id index; see *SvgDocumentModel Unit
  Design* (`model/svg-document-model.md`).
- **SvgStyleModel** - `SvgStyle` (the specified presentation properties), `SvgValue<T>`, the paints and property
  enumerations, and the `SvgStylePool`; see *SvgStyleModel Unit Design* (`model/svg-style-model.md`).
- **SvgFilterModel** - `SvgFilter`, one sealed record per filter primitive, the light sources, and the filter input
  type; see *SvgFilterModel Unit Design* (`model/svg-filter-model.md`).

### Interfaces

The subsystem exposes the node records, styles, values, `SvgDocument`, `SvgFactory`, `SvgPathBuilder`, and
`SvgStylePool` as public types (the entry points of `SvgDocument` are `Parse`, `Load`, `ToSvgString`, `Save`, `Render`,
`RenderOnto`, and `Descendants`) and keeps the plumbing `internal`; it is consumed by the `Serialization` subsystem
(which builds and walks it), by the renderer, and by the producers. It consumes the core `Geometry.Path` (path
geometry), `Canvas.Rgba32` (colors), and `System.Numerics.Matrix3x2` and `Vector2`.

### Design

Dependencies run from `SvgDocumentModel` to `SvgStyleModel` and `SvgFilterModel`: a node carries an `SvgStyle`,
and `SvgFilter` is a node found by the document's id index, while the style and filter units reference the node
base type only as the target of an `SvgRef<T>`. References between nodes are by id, never by object pointer, because
cycles are legal input (a `use` of itself, a marker in a marker); the document resolves a reference tolerantly to
`null` when it dangles or names the wrong kind of element, as the renderer does today.

Equality is structural. The three things the language does not give structural equality for are handled
explicitly: child lists and number lists use `EquatableArray<T>` (sequence equality, because `ImmutableArray<T>`
compares by array reference), `Geometry.Path` is wrapped by `SvgPathData` (compares subpaths command by command),
and the producer annotation `SvgTag` is deliberately always equal so it never changes a node's value.

Unknown content is not preserved. A node the model cannot represent becomes an `SvgOpaqueElement` tombstone (name and
text length only), so unsupported-text reports can still count what a dropped element held; the writer omits it.
