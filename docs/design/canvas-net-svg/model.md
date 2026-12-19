## Model

![Model Structure](CanvasNetSvgModelView.svg)

The `Model` subsystem is the typed, immutable object model of an SVG document: the shared data every
SVG-producing or SVG-consuming part of CanvasNet uses instead of an XML tree (issue #184). It holds no rendering or
parsing logic of its own: it has equality, an id index, style interning, the construction helpers, and the thin entry
points of `SvgDocument` that call the reader, the writer, and the renderer; reading and writing are in the
`Serialization` subsystem and drawing is in `ModelRenderer`.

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

- **SvgDocumentModel** - the value types (`SvgLength`, `SvgViewBox`, `SvgAspectRatio`, `SvgRef<T>`, `SvgHref`), the
  typed path data (`SvgPathData` and its command records), the keyword tables, the node records (structure, shapes,
  text, image, paint servers, clip path, mask, marker), `SvgDocument` with its diagnostics, id index, and the
  entry points (`Parse`, `Load`, `ToSvgString`, `Save`, `Render`, `RenderOnto`), and the construction helpers
  `SvgFactory` and `SvgPathBuilder`; see *SvgDocumentModel Unit Design* (`model/svg-document-model.md`).
- **SvgStyleModel** - `SvgStyle` (the specified presentation properties, a flat immutable record), `SvgValue<T>`, the
  paints and property enumerations; the pool of the reader is internal; see *SvgStyleModel Unit Design*
  (`model/svg-style-model.md`).
- **SvgFilterModel** - `SvgFilter`, one sealed record per filter primitive, the light sources, and the filter input
  type; see *SvgFilterModel Unit Design* (`model/svg-filter-model.md`).

### Interfaces

The subsystem exposes the node records, styles, values, `SvgDocument`, `SvgFactory`, `SvgPathBuilder`, and
`SvgReadOptions` as public types (the entry points of `SvgDocument` are `Parse`, `Load` (both with optional read
budgets), `ToSvgString`, `Save`, `Render`, `RenderOnto`, and `Descendants`) and keeps the plumbing `internal`; it is
consumed by the `Serialization` subsystem (which builds and walks it), by the renderer, and by the producers. It
consumes the core `Geometry.Path` (path geometry), `Canvas.Rgba32` (colors), and `System.Numerics.Matrix3x2` and
`Vector2`.

### Design

Dependencies run from `SvgDocumentModel` to `SvgStyleModel` and `SvgFilterModel`: a node carries an `SvgStyle`,
and `SvgFilter` is a node found by the document's id index, while the style and filter units reference the node
base type only as the target of an `SvgRef<T>`. References between nodes are by id, never by object pointer, because
cycles are legal input (a `use` of itself, a marker in a marker); the document resolves a reference tolerantly to
`null` when it dangles or names the wrong kind of element, as the renderer does today.

Equality is structural. The three things the language does not give structural equality for are handled
explicitly: child lists and number lists are normalized by their `init` accessors into the internal `SvgList<T>`
(sequence equality, because arrays and `ImmutableArray<T>` compare by reference), `Geometry.Path` is represented by
`SvgPathData`, a typed command list that compares command by command and converts to `Geometry.Path` on demand, and
the load side table (deferred faults, source lines, position bindings) is kept beside the tree by node identity, not on
the nodes, so it can never change a node's value.

Unknown content is not preserved. A node the model cannot represent (`foreignObject`, an unknown element, metadata,
script, animation) is dropped by the reader with a finding on the document's diagnostics, and the writer therefore
never writes it.

The public API is guarded by the baseline described in *SvgDocumentModel Unit Design*: `PublicAPI.Unshipped.txt` lists
every public member, and the build fails when the surface and the baseline differ.
