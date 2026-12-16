### SvgWriter Unit Design

![Serialization Structure](CanvasNetSvgSerializationView.svg)

`SvgWriter` is the third unit of the `Serialization` subsystem: it writes the typed model as standard SVG text.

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
  generic keyword is not told apart from it), and path data (absolute commands).

Output order of attributes is fixed: `id`, `class`, element-specific attributes in specification order, `transform`,
`xml:space`, the presentation properties in the order of the style model, the conditional attributes, and the
position bindings. An attribute equal to what a reader assumes when it is absent is omitted. The `cn` namespace is
declared once on the root when any binding exists. The `title` and `desc` of an element are its first children.

#### Key Methods

##### Write(document, stream, options) and WriteToString(document, options)

Write the root and everything below it. The stream stays open. A model written and read back is equal to the
original; the text is not the original text.

##### What is not written

`SvgOpaqueElement` tombstones, deferred faults (the malformed attribute is not reproduced), the producer `Tag`, and
the diagnostics. There is no `style` attribute and no `style` element.

#### Error Handling

`ArgumentNullException` for a null document or stream. `InvalidOperationException` when the document holds a number
that is not finite, which SVG cannot express. `ArgumentException` from the XML writer when text holds a character XML
cannot carry.

#### Dependencies

The `Model` subsystem, `Canvas.CssColor` and `Geometry.Path` of the core package, and `System.Xml`.

#### Callers

The tests in this step; the diagram producers and the flattening of composed documents in later steps.

#### Thread Safety

Stateless and safe from any number of threads; each call owns its emitter.
