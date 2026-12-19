### SvgReader Unit Design

![Serialization Structure](CanvasNetSvgSerializationView.svg)

`SvgReader` is the first unit of the `Serialization` subsystem: it loads an SVG document into the typed model.

#### Purpose

Be the one place that turns untrusted SVG text into the model, with the same hardening and budgets whoever calls it,
and with the CSS cascade resolved so that nothing downstream parses a string or matches a selector.

#### Data Model

- **Arena.** `SvgRawDocument` is a flat list of `RawNode` values (an element with its parent, first child, last child,
  next sibling, attribute range, and line, or a text node) and a flat list of `RawAttribute` values. Adjacent text and
  CDATA are merged into one node. Attribute names are the local name, or `xlink:`, `xml:`, or `cn:` plus the local name;
  attributes in any other namespace are kept under the name `{namespace}local`, which no lookup matches, and namespace
  declarations are not kept. The binder records which attributes it read and which elements it bound, so that the load
  lists the attributes it did not use on the elements it kept, grouped by namespace and by element name (the document's
  `Diagnostics.DroppedAttributes`: at most 100 groups, the rest counted together; not part of equality, and no finding,
  so a render does not report them). It implements `ICssElementSource`.
- **Limits.** `SvgLimits` holds the budgets: 5,000,000 characters in the document that are not embedded image data, and
  a separate budget of 67,108,864 (64 MiB) characters of embedded image data; 100,000 elements, nesting depth 100,
  1,000,000 characters in one attribute that is not a data URI, 100,000 characters in one text run, 10,000 numbers in
  one list (a points list has no list limit of its own, as for the renderer: only the geometry budget bounds it),
  1,000,000 path commands and points in the document, and the style budgets listed in the `SvgCssCascade` design. The
  six main budgets (document characters, image data characters, elements, depth, attribute length, and geometry work)
  are the ceilings: a caller may tighten them through the public `SvgReadOptions` but never raise them, and the rest are
  constants, so a limit error is deterministic. **Embedded image data.** The value of every
  attribute that is a `data:` URI (`SvgLimits.IsDataUri`: after leading controls and spaces, `data:` in any case; in
  practice the `href` of an `image` or `feImage`) is charged to the image-data budget instead of the document budget and
  of the attribute limit; every other character of the document (markup, names, text, other values) is charged to the
  document budget. `SvgReadLimits` (internal; defaults from `SvgLimits`, built from a caller's `SvgReadOptions` by
  `SvgReadLimits.From`) carries the budgets; the raw document and the binder read them from it, not from the constants.
  The reader counts characters through `BoundedReadStream`, which also bounds the bytes a stream may deliver to four per
  document character plus one per image-data character (`SvgLimits.MaxDocumentInputBytes`), and the XML reader is capped
  at the sum of both budgets (so no more than about 72 million characters are ever read). The document budget is checked
  as the content is kept (a lower bound: the attribute values and text that are not image data) and exactly when the
  document has been read (all its characters, less the image data); the image budget is checked before a data value is
  kept. Both fail the load with an `InvalidDataException` that names the budget.
- **Binder.** `SvgBinder` (partial classes for attributes, elements, style, and filters) holds the arena, the
  cascade, the style pool, the findings, the side table of the nodes, and the geometry work count of one load (the
  budgets charge the path commands and the points a document holds).
- **Parsers.** `SvgValueParser` has a total, non-throwing `Try` parser for each grammar: numbers (finite only; a
  number beyond 1,000,000 in magnitude is malformed in a number list, a points list, path data, and a transform,
  as it is for the renderer's own parser),
  lengths with units and symbolic expressions, number and length lists, points, `viewBox`, `preserveAspectRatio`,
  transform lists (composed into one matrix, first function outermost), colors (through core `CssColor`), `url(#id)`
  references, paints, font families and weights, marker `orient`, and path data (all commands kept as written,
  relative and shorthand forms included, as typed `SvgPathCommand` records; arc flags written without separators, an
  implicit subpath after a close). `SvgPathData.TryParse` of the model is this parser.

#### Key Methods

##### Read(stream) and Read(xml)

Phase A: `SvgRawDocument.Read` builds a `SafeXml` reader (no DTD, no resolver, a character cap), reads it once, and
charges the element, depth, attribute, and text budgets as it goes (the stream is read through a byte counter, a text
over the character cap is refused before it is encoded, a path stops parsing before it builds geometry the remaining
budget cannot afford, and a points list is validated and counted without storing any point, charged to the budget, and
only then read into one array of exactly its size, scanning in place without a trimmed copy); an `XmlException` becomes
`InvalidDataException` with the line and column. Phase B: `SvgBinder.Bind` builds the cascade from the style sheets,
then binds the root and, recursively, its children by element name.

##### ReadRoot(stream)

The size query of `SvgCodec.GetInfo`: `SvgRawDocument.ReadHeader` reads only the root start tag into a one-node arena
(with the same reader, character cap, and attribute limit), binds it, and, only when the root has no `viewBox` and a
`width` or `height` in a font-relative unit, reads the rest of the document, because a style sheet may set the root
font; a body that cannot be read (malformed, or over a budget) leaves the arena with the root alone, so the size still
comes from the start tag. The root is bound by the same binder, so its `viewBox` fault, its lengths, and its style are
those of a full load.

##### Element binding

A known element becomes its record. `foreignObject` and an unknown element are dropped with an
`svg-unsupported-element` or `svg-unknown-element` finding (the model has no placeholder for them, and the text they
hold is not reported to the unsupported-feature handler any more); an element in another namespace is dropped with
`svg-foreign-namespace`; a known element in the wrong parent (a `stop` outside a gradient, an `fe*` outside a filter,
anything but `tspan` and `textPath` inside text) is dropped with `svg-unexpected-element`; `metadata`, `script`,
`view`, `cursor`, `discard`, and the animation elements are dropped wherever they occur with an
`svg-unsupported-element` finding (the model keeps no active or machine-readable content); `title` and `desc` (the
first of each is kept as the element's `Title` and `Description`) and `style` (resolved by the cascade into
presentation attributes) are dropped without a finding because nothing is lost. A `switch` skips an unknown element,
as a browser does, so its next child is the one drawn.

##### Side information

What the load knows about a node that SVG does not define goes into the per-document side table (`SvgNotes`), never
onto a node: the deferred fault of a strict attribute (with an `svg-deferred-error` finding), the source line of an
`image`, and the position-binding attributes (`cn:x1y1`, `cn:x2y2`, `cn:center`, `cn:xy`). The binder builds the table
while it binds and hands it to the document with the findings.

##### Style resolution

For each element the binder gathers declarations in ascending precedence (presentation attributes, then the matching
style sheet rules by specificity and source order, then the inline `style`) and applies them to an `SvgStyleBuilder`
(the mutable twin of the immutable `SvgStyle`, turned into the style once);
a later valid value overrides an earlier one and an invalid value is dropped, so a lower tier applies. CSS-wide
keywords are kept as kinds (`unset` becomes `inherit` for an inherited property, otherwise `initial`). `revert` and
`revert-layer` roll back past the whole author origin, presentation attributes included, to the user-agent value; the
user-agent style sheet sets none of the properties of the model except `overflow`, so they read as `unset`, and a
reverted `overflow` is left unspecified so the renderer finds the element's user-agent value; `font: revert` reverts
each font longhand. The finished style is interned.

##### textPath

`textPath` is modeled (reference, `startOffset`, content) so it round-trips; the renderer still reports it unsupported
until it is implemented (issue #267).

#### Error Handling

`ArgumentNullException` for a null stream or string, `ArgumentException` for an unreadable stream. Everything wrong
with the document is `InvalidDataException`: not well-formed (with line and column and the reader's exception
inside), a DTD, a root that is not `svg` in the SVG namespace or no namespace, or a budget message naming the limit
(for example "The document contains more than 100000 elements."). Anything else is a finding or a deferred fault, as
described in the subsystem design.

#### Dependencies

`Packaging.SafeXml` and `Canvas.CssColor` and `Geometry.PathBuilder` of the core package, `SvgCssCascade`, and the
`Model` subsystem.

#### Callers

`SvgReader.Read` is called by `SvgDocument.Parse` and `SvgDocument.Load`, by `SvgCodec` (every load, and the size query
through `ReadRoot`), and, through friend access, by the `Viewer` package; the four producers call it only through the
public entry points of `SvgDocument`.

#### Thread Safety

The static entry points are stateless and safe from any number of threads; each call owns its arena and binder.
