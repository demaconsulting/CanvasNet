### SvgDocumentModel Unit Design

![Model Structure](CanvasNetSvgModelView.svg)

`SvgDocumentModel` is the first unit of the `Model` subsystem: the public, spec-shaped document object model of SVG
(the node records, the value types they use, the path data, and the document that owns a tree) and the construction
helpers that go with it.

#### Purpose

Give every consumer of SVG one typed, immutable, value-comparable representation of a document, a public DOM, so
that a caller or a producer can build a document without writing XML, the renderer can walk typed nodes without
parsing strings, the writer's output can be proved lossless by comparing models, and a caller can load, save, and
render a document through the document itself (`SvgDocument.Parse`, `Load`, `ToSvgString`, `Save`, `Render`). A node
holds what SVG defines for the element and nothing else: what a load adds is kept beside the tree. `SvgCodec` is a
facade over the same reader and the same renderer, so there is one render path.

#### Data Model

- **Public surface.** The unit publishes the types of the `DemaConsulting.CanvasNet.Svg.Model` namespace (about 130):
  `SvgDocument` and its findings (`SvgDiagnostics`, `SvgDiagnostic`, `SvgDroppedAttributes`); the node records; the
  values (`SvgLength`, `SvgUnit`, `SvgViewBox`, `SvgAspectRatio`, `SvgAlign`, `SvgUnits`, `SvgXmlSpace`, `SvgRef<T>`,
  `SvgHref`, `SvgHrefKind`, `SvgOrient`, `SvgConditions`); the path data (`SvgPathData`, the path command records,
  `SvgPathCommandKind`); and the helpers `SvgFactory` and `SvgPathBuilder`. `SvgWriterOptions` and `SvgReadOptions` are
  in the `DemaConsulting.CanvasNet.Svg` namespace because they belong to the write and read calls. The model is
  spec-shaped (the records and their properties follow the SVG elements and attributes, named as SVG names them) and not
  experimental: it is the API that `MathMl`, `PlantUml`, `Mermaid`, and `VegaLite` build their SVG export with, using
  the public surface only.
- **Internal, and why.** The reader, the binder, the CSS cascade, the load limits, the emitter, the value parsers and
  formatter, and the renderer are `Serialization` and `ModelRenderer` internals: they are algorithms with budgets and
  tolerances that callers should not depend on, reached through the entry points of `SvgDocument`. Inside the model
  the plumbing is internal too: `SvgList<T>` (the list behind every list property), `SvgKeywords` (the enumeration
  spellings shared by the reader and the writer), the side table (`SvgNotes`, `SvgNodeNotes`, `SvgPositionBindings`),
  and `SvgStyleBuilder` (the reader's mutable style under construction). Friend access (`InternalsVisibleTo`) is
  granted to the test assembly and to the `Viewer` package and its tests, which rewrite loaded documents (flatten,
  splice, montage) and need the side table, the reader, and the load limits; the four producers have none.
- **Numbers.** Every number of the model is a `float` (`SvgLength.Value`, `SvgViewBox`, `SvgStop.Offset`, the path
  command arguments, `Vector2` points, `Matrix3x2`, the style's opacities). The decision: `float` is the type of the
  canvas pipeline (`Vector2`, `Matrix3x2`, `Geometry.Path`), so a document is drawn and a path is converted without
  widening or narrowing at each step; it is compact, which matters for a chart of 100,000 marks; and the writer emits
  the shortest text that reads back to the same `float`, so a save, load round trip is exact. Precision-sensitive
  work is done in `double` inside the renderer and narrowed once: unit conversion, comparison against the limits (a
  length is checked against 1,000,000 user units), and arc to curve conversion. A unit-bearing `SvgLength` is
  converted from the `double` recovered from the shortest round-trip text of the `float`, which is the literal the
  author wrote whenever it has at most seven significant digits. The helpers that take numbers (`SvgFactory`,
  `SvgPathBuilder`, and the implicit conversion of a `double` to an `SvgLength`) accept `double` and narrow once, so a
  caller that works in `double` needs no cast.
- **Nodes.** `SvgNode` (`Id`, `Class`) is the abstract base (its constructor is `private protected`, so only this
  assembly derives from it today, and the set of node kinds is open to growth, see *Additive evolution* below);
  `SvgElement` adds `Style`, `Transform` (`Matrix3x2?`, one composed matrix), `Space` (`xml:space`), `Title` and
  `Description` (the first `title` and `desc` children), and `Conditions` (`SvgConditions`: `requiredExtensions`,
  `requiredFeatures`, `systemLanguage`); `SvgContainer` adds `Children`. Sealed records: `SvgRoot` (the viewport:
  `Width`, `Height`, `ViewBox`, and an `AspectRatio` that is `null` when the root does not state one), `SvgGroup`,
  `SvgAnchor`, `SvgSwitch`, `SvgDefs`, `SvgSymbol` (with its `x`, `y`, `width`, `height`, `viewBox`, and
  `preserveAspectRatio`), `SvgNestedSvg`, `SvgUse` (un-expanded, with an `SvgRef<SvgNode>`), the shapes `SvgRect`,
  `SvgCircle`, `SvgEllipse`, `SvgLine`, `SvgPolyline`, `SvgPolygon`, `SvgPath` (`SvgPathData`), the text nodes
  `SvgText`, `SvgTspan`, `SvgTextPath`, `SvgTextRun` (raw characters, white space untouched), `SvgImage`, the paint
  servers `SvgLinearGradient`, `SvgRadialGradient` (with `SvgStop` children and an optional template reference) and
  `SvgPattern`, `SvgClipPath`, `SvgMask`, and `SvgMarker`; the filter nodes are the `SvgFilterModel` unit. A node is a
  record with `init` properties and collection-expression lists (`Children = [a, b]`); a change is a `with` copy.
- **Values.** `SvgLength` is a number with an `SvgUnit`, or an `Expression`: the text of a CSS math function
  (`calc()`, `min()`, `max()`, `clamp()`) or a keyword such as `medium`. The expression is kept as specified text and
  evaluated by the renderer at draw time; it is not parsed into an expression tree, because its value depends on the
  render context (percentages, font-relative and viewport units). `SvgViewBox`, `SvgAspectRatio` (`Align`, `Slice`,
  and `Defer`, the `defer` keyword of an `image`; a lone `defer` is invalid), `SvgUnits`, `SvgMarkerUnits`, and
  `SvgOrient` are small value records and enumerations. An omitted `preserveAspectRatio` is the specification
  default, `xMidYMid meet`, for every element, markers included.
- **Path data.** `SvgPathData` is an immutable list of typed commands (`SvgMoveTo`, `SvgLineTo`,
  `SvgHorizontalLineTo`, `SvgVerticalLineTo`, `SvgCurveTo`, `SvgSmoothCurveTo`, `SvgQuadraticCurveTo`,
  `SvgSmoothQuadraticCurveTo`, `SvgArcTo`, `SvgClosePath`, each with `IsRelative`) that keeps the commands as the
  author wrote them, so the data reads back and writes out the same (relative and shorthand forms are not normalized).
  `ToPath()` resolves them to the absolute `Geometry.Path` of the canvas (arcs preserved) once and caches the result;
  `FromPath` goes the other way; `Parse`, `TryParse` (with an error text), and `ToString` read and write the `d`
  grammar. Equality is by command. The load budgets charge the commands and points a document holds.
- **Lists and value equality.** Every list property is an `IReadOnlyList<T>` whose `init` accessor copies what the
  caller passes into the internal `SvgList<T>`, an immutable array wrapper with sequence equality and a hash of the
  elements in order. A record's generated equality therefore compares a list by content, and a caller can neither
  see nor mutate the storage (a list a caller keeps is copied, not shared). `SvgPathData` and the style's list values
  (dash arrays, font families) use the same mechanism. Two documents with the same content are equal.
- **Style.** An element's `Style` is an `SvgStyle`, a flat immutable record of `SvgValue<T>` specified values; see
  *SvgStyleModel Unit Design*. A style is plain data: public construction takes `SvgStyle` values. `SvgStylePool` is
  internal; the sharing of equal styles happens inside `SvgFactory.Style` and `SvgFactory.Share(style)` (a bounded,
  thread-safe, never-evicting cache of 4,096 distinct styles whose admission (the capacity check and the insert) is one
  step under a lock, after which a style is returned as given) and inside the
  reader (a per-load pool). Sharing is an optimization: it never changes equality or meaning.
- **References, ids, and hrefs.** A reference between nodes is an `SvgRef<T>` (a typed id, never a pointer, because
  cycles are legal input); `SvgDocument.Resolve<T>` returns the node, or `null` for a dangling reference or a node of
  another kind. `SvgHref` keeps the attribute text as the URL Standard's parser sees it (`Raw`: leading and trailing
  controls and spaces removed, tabs and newlines removed) and classifies it as a same-document fragment, a data URI,
  or an external reference; the model never loads anything.
- **Non-SVG data is off the nodes.** What a load knows that SVG does not define is not on a node. The findings are
  `SvgDocument.Diagnostics` (`SvgDiagnostic`: code, message, element, line; at most 1,000, with a `Truncated` flag; and
  the `SvgDroppedAttributes` groups of attributes the model does not use), public and not part of equality.
  Three more things are kept in an internal per-document side table, `SvgNotes`, keyed by node identity: the deferred
  strict-parse fault of a node (a malformed geometry attribute does not fail the load; the renderer throws it only
  when it reaches the node), the source line of an `image` (a report about a link names it), and CanvasNet's
  position-binding extension (`cn:x1y1`, `cn:x2y2`, `cn:center`, `cn:xy`, as `SvgPositionBindings`). A rewrite that
  replaces nodes (`with`) must carry the notes to the replacement (`Set`, `Clone`); the viewer's flatten, splice, and
  montage do. `title`, `desc`, and the conditional-processing attributes are element properties, not notes.
- **Document.** `SvgDocument` holds the `Root`, the `Diagnostics`, an id index built once at construction (the first
  node of an id wins), and a parent index built on first use (`ParentOf`, matched by reference), which resolves a
  property that inherits through the document tree for content reached by a reference.
- **Entry points.** `Parse(string, options)`, `Load(Stream, options)`, and `Load(string, options)` read a document with
  the hardened, budgeted reader. The optional `SvgReadOptions` carries the budgets (`MaxDocumentCharacters`,
  `MaxImageDataCharacters`, `MaxElements`, `MaxDepth`, `MaxAttributeLength`, `MaxGeometryWork`); each defaults to the
  safe ceiling and can only be tightened (a value below 1 or above the ceiling throws `ArgumentOutOfRangeException`), so
  an untrusted document is bounded whatever the caller passes and a limit error is deterministic.
  `SvgLoadOptions.ReadOptions` gives `SvgCodec` the same budgets. The reader never fetches a resource, so resolution
  policy (`ImageResolver`, `UseSystemFonts`) belongs to the render call. `ToSvgString`, `Save(Stream)`, and
  `Save(string)` write it, taking an optional `SvgWriterOptions`. `Render(width, height, options, fonts)` returns a new
  `Surface` and `RenderOnto(surface, options, fonts)` draws onto an existing one, both fitted to the whole surface with
  the options and budgets of `SvgCodec`, which calls the same render path. `Descendants`, `Find`, `Resolve<T>`, and
  `ParentOf` walk and look up nodes.
- **Construction helpers.** `SvgFactory` (`Document`, `Group`, `Rect`, `Circle`, `Ellipse`, `Line`, `Polyline`,
  `Polygon`, `Path`, `Text`, `Use`, `Style`, `Translate`, `Scale`, `Rotate`) builds the common nodes with `double`
  parameters; `SvgPathBuilder` builds `SvgPathData` with one fluent method per path command.
- **Keywords.** `SvgKeywords` maps every enumeration to its SVG spelling for the reader and the writer, so the two
  can never disagree.
- **API baseline.** The public API is listed in `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt` (a new,
  unreleased API is in the unshipped file until a release moves it) and checked by
  `Microsoft.CodeAnalysis.PublicApiAnalyzers`; with warnings as errors, a public change without the baseline edit
  fails the build, so every change of the surface is deliberate. The overload sets of `Load`, `Save`, and `Path`
  suppress `RS0026` and `RS0027` (the baseline already guards them). The analyzer was chosen because no sibling
  repository uses an API-baseline tool: their API documentation tool only generates documentation.
- **Not modeled.** `foreignObject`, metadata, script, animation, and unknown or foreign-namespace elements are
  dropped at load with the `svg-unsupported-element`, `svg-unknown-element`, and `svg-foreign-namespace` findings;
  the document model has no node for them, and the text inside such an element is no longer reported through the
  unsupported-feature handler. Producers cannot write them either.
- **Additive evolution.** Preserving unknown content can be added without a breaking change, so the public surface
  commits to nothing that would block it: every child list is typed as the abstract `SvgNode` (never a closed union),
  `GetChildren()` enumerates `SvgNode`, and the model offers no exhaustive-switch, visitor, or `Accept` helper that a
  new kind would break. A later version may add `SvgUnknownElement : SvgNode` (the element's namespace, local name,
  attributes, and children) and keep the content a load now drops; the findings would stay, and a consumer that follows
  the documented rule (skip or report a kind it does not know, keep a default case) is unaffected. The same rule covers
  the enumerations that mirror a specification keyword set (`SvgUnit`, `SvgBlendMode`, `SvgCompositeOperator`, and the
  others): new members may be added, and the XML documentation of each says so.

Invariants: every node is immutable; equality is structural and ignores the diagnostics (for the document) and the
side table; the node hierarchy is derived only in this assembly (and may gain kinds); the model holds no `style`
attribute, style sheet, source line, or load option.

#### Key Methods

##### SvgDocument(root, diagnostics)

Indexes the tree with an explicit stack (so a deep hand-built tree cannot overflow the call stack), in document order
so the first node of an id wins. Throws `ArgumentNullException` for a null root. An internal overload also takes the
side table.

##### SvgDocument.Parse(svg), Load(stream), and Load(path)

Read the text, stream, or file with `SvgReader` (the stream is left open; a file is read as a stream) and return the
document with its findings. Precondition: a non-null argument, and for `Load(string)` a path that is not blank.
Postcondition: the document is equal to what was loaded, less what the model does not carry, which is reported on
`Diagnostics`.

##### SvgDocument.ToSvgString(options), Save(stream, options), and Save(path, options)

Write the document with `SvgWriter`: deterministic, UTF-8 without a byte order mark and without an XML declaration,
semantically (not textually) equal to the document. `Save(string)` writes to memory first, so a document that cannot
be written leaves an existing file untouched.

##### SvgDocument.Render(width, height, options, fonts) and RenderOnto(surface, options, fonts)

Draw the document with `SvgModelRenderer`, fitting the root's `viewBox` (or its size) to the surface by its
`preserveAspectRatio`, under the options and limits of `SvgLoadOptions`. `Render` validates the size by allocating the
`Surface` and disposes it when the drawing fails; `RenderOnto` leaves the existing pixels under the drawing.

##### SvgDocument.Find(id), Resolve(reference), Descendants(), and ParentOf(node)

Dictionary lookups (`Resolve` casts the result and returns `null` when it is absent or not a `T`), the iterative
walk of the tree in document order, and the parent index.

##### SvgPathData.Parse(text), TryParse(text), ToPath(), FromPath(path), and ToString()

`Parse` throws `FormatException` for text that is not path data and `TryParse` returns the error; `ToPath` resolves
relative and shorthand commands (a smooth curve reflects the previous control point; an arc keeps its flags) to
absolute geometry; `FromPath` writes absolute commands; `ToString` writes the commands as `Parse` reads them back.

##### SvgFactory and SvgPathBuilder

Static builders that narrow each `double` to `float` once and return immutable records (`SvgFactory.Document` sizes
the root and its `viewBox`; `SvgFactory.Style` specifies only the properties it is given; the transform helpers return
`Matrix3x2` values that compose like an SVG transform list). `SvgPathBuilder.Build` returns path data with the
commands as added.

##### SvgNode.GetChildren()

Enumerates the child nodes of a node (children, text content, stops, primitives, merge nodes, transfer functions, a
light), so a walk needs no knowledge of the node kinds.

#### Error Handling

Construction throws `ArgumentNullException` for a null root, and `SvgPathData` throws for a null or null-holding command
list. A load throws `ArgumentNullException`, `ArgumentException` (an unreadable stream or a blank path), and
`InvalidDataException` for a document that is not well-formed, declares a DTD, has a root other than `svg`, or exceeds a
read budget (the message names the budget); `SvgReadOptions` throws `ArgumentOutOfRangeException` for a budget that is
not in 1 to its ceiling; everything else is a finding on `Diagnostics`. A write throws `InvalidOperationException` for a
number that is not finite and `ArgumentException` for text XML cannot carry. A render throws `InvalidDataException` for
a deferred fault it reaches, a limit, or a non-finite geometry, and `ArgumentOutOfRangeException` for an invalid surface
size. Everything else is data: a dangling reference resolves to `null`, and a malformed attribute never reaches the
model (it is a deferred fault in the side table or a finding of the reader).

#### Dependencies

`Geometry.Path`, `PathBuilder`, and `Subpath` of the core package (path geometry), `Canvas.Surface` and `Rgba32`,
`System.Numerics` (`Matrix3x2`, `Vector2`), the `SvgStyleModel` and `SvgFilterModel` units (a node's `Style`;
`SvgFilter` and `SvgClipPath` as reference targets), and, for its entry points, the `SvgReader`, `SvgWriter`, and
`SvgModelRenderer` units, which depend on the model in turn (the entry points are thin calls, so the model's own data
and logic do not depend on them).

#### Callers

Everything that handles SVG: library users, the four producers (`MathMl`, `Mermaid`, `PlantUml`, `VegaLite`) through
the public API, the `Viewer` package (flatten, splice, montage, and the source loader) through the public API and
its friend access, `SvgCodec`, and the `SvgReader`, `SvgWriter`, and `SvgModelRenderer` units.

#### Thread Safety

All types are immutable and safe to share between threads. The id index is read-only after construction; the parent
index is built on first use with an atomic publish, and the cached path of an `SvgPathData` is an immutable value
computed on first use (two threads may both compute it, with the same result). The shared-style cache of
`SvgFactory` is a concurrent dictionary, and the reader's internal `SvgStylePool` is private to one load.
