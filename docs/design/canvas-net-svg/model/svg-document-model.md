### SvgDocumentModel Unit Design

![Model Structure](CanvasNetSvgModelView.svg)

`SvgDocumentModel` is the first unit of the `Model` subsystem: the node records, the value types they use, and the
document that owns a tree.

#### Purpose

Give every consumer of SVG one typed, immutable, value-comparable representation of a document, so that producers
can build documents without writing XML, the renderer can walk typed nodes without parsing strings, and the writer's
output can be proved lossless by comparing models. It replaces nothing in this step: `SvgCodec` still walks an
`XElement` tree.

#### Data Model

- **Nodes.** `SvgNode` (`Id`, `Class`, `Extras`) is the closed base; `SvgElement` adds `Style`, `Transform`
  (`Matrix3x2?`, one composed matrix) and `Space` (`xml:space`); `SvgContainer` adds `Children`. Sealed records:
  `SvgRoot` (the viewport: `Width`, `Height`, `ViewBox`, `AspectRatio`), `SvgGroup`, `SvgAnchor`, `SvgSwitch`,
  `SvgDefs`, `SvgSymbol` (with its `x`, `y`, `width`, `height`, `viewBox`, and `preserveAspectRatio`), `SvgNestedSvg`,
  `SvgUse` (un-expanded, with an `SvgRef<SvgNode>`), the shapes `SvgRect`, `SvgCircle`, `SvgEllipse`, `SvgLine`,
  `SvgPolyline`, `SvgPolygon`, `SvgPath` (`SvgPathData`), the text nodes `SvgText`, `SvgTspan`, `SvgTextPath`,
  `SvgTextRun` (raw characters, white space untouched), `SvgImage`, the paint servers `SvgLinearGradient`,
  `SvgRadialGradient` (with `SvgStop` children and an optional template reference) and `SvgPattern`, `SvgClipPath`,
  `SvgMask`, `SvgMarker`, and the tombstone `SvgOpaqueElement`.
- **Extras.** `SvgExtras` holds what is rare, behind one reference: the `title` and `desc` text, the conditional
  processing attributes, the raw position bindings, the producer `Tag`, and `Fault`, the deferred load error of the
  node (the renderer throws it only when it reaches the node).
- **Values.** `SvgLength` is a number with an `SvgUnit` or, for what needs render context to resolve, a verbatim
  `Expression` (`calc()`, `min()`, `max()`, `clamp()`, or a keyword such as `medium`). A unit-bearing number also
  carries `Literal`, the double the text was written with, because the `float` Value rounds a literal near the
  1,000,000 user unit limit (`10416.6666in`) over it; `Literal` feeds only the unit conversion and is not part of
  equality. `SvgViewBox`,
  `SvgAspectRatio`, and the `SvgUnits`, `SvgSpread`, `SvgMarkerUnits`, and `SvgOrient` values are small records and
  enumerations. `SvgRef<T>` is a typed id. `SvgHref` keeps the raw string and a Fragment, Data, or External
  classification; the model never loads anything. `SvgPathData` wraps the core path, in absolute `L`, `Q`, `C`, `A`
  and close commands, and records `Work`, the number of commands its `d` text executed, which the renderer charges
  against the geometry budget on every visit, and `SourceLength`, the length of that text (neither is part of
  equality). A `polyline` and a `polygon` record the length of their `points` text the same way (`SvgSourceLength`),
  which the bounds pre-pass of a group with effects charges to its cumulative geometry budget. A marker's
  `preserveAspectRatio` is `null` when it was not written, because an omitted one is fitted by a plain
  scale and a written one (even `xMidYMid meet`) with the full fit. An `image` keeps the `defer` keyword of its
  `preserveAspectRatio` in `DeferAspect` (the aspect ratio value has no place for it, and only an image has it: for a
  picture that is an SVG document with an aspect ratio of its own, that one applies, which a flatten that splices the
  picture honors; the renderer does not use it) and the line it was read from in `SourceLine` (`SvgSourceLine`, always
  equal like `SvgSourceLength`, which a report about a link names). `SvgDocument.DroppedAttributes` lists the attributes
  of the load that the model does not use (`SvgDroppedAttributes`: namespace or element name, count, some names, first
  line); like the diagnostics it is not part of equality.
- **Document.** `SvgDocument` holds the `Root`, the `SvgDiagnostics` of its load (`SvgDiagnostic` code, message,
  element, line; at most 1,000, with a truncation flag and an independent `HasInvalidValue` flag that stays true when
  the finding of a dropped value no longer fit), an id index built once at construction (the first node of
  an id wins), and a parent index built on first use (`ParentOf`, matched by reference), which resolves a property
  that inherits through the document tree for content reached by a reference. `Find` and `Resolve<T>` look nodes up;
  `Resolve<T>` returns `null` for a dangling or wrongly typed
  reference.
- **Keywords.** `SvgKeywords` maps every enumeration to its SVG spelling for the reader and the writer, so the two
  can never disagree.

Invariants: every node is immutable; equality is structural and ignores the `Tag` and, for the document, the
diagnostics.

#### Key Methods

##### SvgDocument(root, diagnostics)

Indexes the tree with an explicit stack (so a deep hand-built tree cannot overflow the call stack), in document order
so the first node of an id wins. Throws `ArgumentNullException` for a null root.

##### SvgDocument.Find(id) and Resolve(reference)

Dictionary lookups; `Resolve` casts the result and returns `null` when it is absent or not a `T`.

##### SvgNode.GetChildren()

Enumerates the child nodes of a node (children, text content, stops, primitives, merge nodes, transfer functions, a
light), so a walk needs no knowledge of the node kinds.

#### Error Handling

The unit throws only `ArgumentNullException` for a null argument. Everything else is data: a dangling reference
resolves to `null`; a malformed attribute never reaches the model (it is a `Fault` or a diagnostic of the reader).

#### Dependencies

`Geometry.Path` and `Subpath` of the core package (path geometry), `System.Numerics.Matrix3x2`, and the
`SvgStyleModel` and `SvgFilterModel` units (a node's `Style`; `SvgFilter` and `SvgClipPath` as reference targets).

#### Callers

The `SvgReader` and `SvgWriter` units of the `Serialization` subsystem. The renderer and the diagram producers are
the callers of later steps.

#### Thread Safety

All types are immutable and safe to share between threads. The id index is read-only after construction.
