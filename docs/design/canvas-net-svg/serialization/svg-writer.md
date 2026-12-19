### SvgWriter Unit Design

![Serialization Structure](CanvasNetSvgSerializationView.svg)

`SvgWriter` is the third unit of the `Serialization` subsystem: it writes the typed model as standard SVG text. It is
internal; callers reach it through `SvgDocument.ToSvgString` and `SvgDocument.Save`, which take the public
`SvgWriterOptions`.

#### Purpose

Produce an SVG document any consumer can read, from a model that a reader or a producer built, deterministically, so
that output can be diffed, cached, and proved lossless by reading it back.

#### Data Model

- **Options.** `SvgWriterOptions`: `Indent` (two spaces per level, never inside `text`, whose white space is
  content; default off) and `XlinkHref` (write `xlink:href` on `use`, `image`, and `feImage`, the widest consumer
  support, rather than SVG 2 `href`; default on). Gradient and pattern templates always use `href`.
- **Emitter.** `SvgEmitter` (partial classes for structure, style, and filters) walks the tree once, writing through a
  single `XmlWriter` configured with no XML declaration, UTF-8 without a byte order mark, and every line break written
  as a line feed so output does not depend on the platform.
- **Formatter.** `SvgValueFormatter` is the inverse of the value parsers: numbers as the shortest text that reads back
  to the same `float` (and `0` for negative zero), lengths, lists, `viewBox`, `preserveAspectRatio`, transforms
  (`translate()`, `scale()`, or `matrix()`), colors (core `CssColor.ToCss`), paints, font families (generic keywords and
  plain identifiers unquoted, other names single-quoted with escapes, so every name reads back; a quoted name equal to a
  generic keyword is not told apart from it), and path data (the commands as kept by `SvgPathData`, absolute and
  relative as written; this is `SvgPathData.ToString`).

Output order of attributes is fixed: `id`, `class`, element-specific attributes in specification order, `transform`,
`xml:space`, the presentation properties in the order of the style model, the conditional attributes, and the
position bindings. The position bindings come from the document's side table (a producer that builds a document has
none). An attribute equal to what a reader assumes when it is absent is omitted. The `cn` namespace is
declared once on the root when any binding exists. The `title` and `desc` of an element are its first children.

#### Key Methods

##### Write(document, stream, options) and WriteToString(document, options)

Write the root and everything below it. The stream stays open. A model written and read back is equal to the
original; the text is not the original text.

##### What is not written

The deferred faults of the side table (the malformed attribute is not reproduced), the source lines, and the
diagnostics. There is no `style` attribute and no `style` element, and a model has no node for what the reader dropped.

#### Error Handling

`ArgumentNullException` for a null document or stream. `InvalidOperationException` when the document holds a number
that is not finite, which SVG cannot express. `ArgumentException` from the XML writer when text holds a character XML
cannot carry.

#### Dependencies

The `Model` subsystem, `Canvas.CssColor` and `Geometry.Path` of the core package, and `System.Xml`.

#### Callers

`SvgDocument.ToSvgString`, `Save(Stream)`, and `Save(string)`; `SvgCodec` is not a caller (it reads and draws). The
four diagram producers write through the document, and the `Viewer` package (flatten, splice, montage) through the
document and its friend access.

#### Thread Safety

Stateless and safe from any number of threads; each call owns its emitter.
