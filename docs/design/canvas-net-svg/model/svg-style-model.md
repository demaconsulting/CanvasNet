### SvgStyleModel Unit Design

![Model Structure](CanvasNetSvgModelView.svg)

`SvgStyleModel` is the second unit of the `Model` subsystem: the cascade-resolved, specified presentation properties
of one element as a public immutable record, and the shared-instance helper that makes equal styles share one instance.

#### Purpose

Hold, per element, the winning specified value of each presentation property, so that a document needs no style
sheet and no `style` attribute, selector matching never runs at render time, and a document with 100,000 marks costs a
handful of style objects instead of 100,000.

#### Data Model

- **SvgValue&lt;T&gt;.** A specified property value, a public value record of a `Kind` and a `Value`: `Unspecified` (the
  default, and what an element that does not set the property has), `Inherit`, `Initial`, `CurrentColor`, or `Value`
  with the payload. A `T` converts implicitly to a value (`Fill = paint`), and `SvgValue<T>.Of`, `Inherit`, `Initial`,
  and `CurrentColor` build the others. `Initial` also stands for a property's own initial keyword: `none` for
  `clip-path`, `mask`, `filter`, and the markers, `normal` for `line-height`, `letter-spacing`, and `word-spacing`; the
  writer spells it back per property. The kinds are what the document says: inheritance, initial values, and
  percentage resolution are the renderer's.
- **SvgStyle.** A sealed record, flat and immutable, with one `SvgValue<T>` property per supported presentation
  property, each set with an `init` accessor (`new SvgStyle { Fill = paint }`) and changed with `with`: paint
  (`fill`, `fill-opacity`, `fill-rule`, `stroke`,
  `stroke-opacity`, `clip-rule`, `image-rendering`, `visibility`, `paint-order`), stroke (`stroke-width`, `-linecap`,
  `-linejoin`, `-miterlimit`, `-dasharray`, `-dashoffset`), font (`font-family`, `-size`, `-weight`, `-style`,
  `line-height`, `letter-spacing`, `word-spacing`), text (`text-anchor`, `baseline-shift`, `dominant-baseline`,
  `alignment-baseline`, `text-decoration`, `writing-mode`, `direction`, `white-space`), effects (`opacity`, `clip-path`,
  `mask`, `filter`, `marker-start`, `-mid`, `-end`, `overflow`, `display`), and colors (`color`, `stop-color`,
  `stop-opacity`, `flood-color`, `flood-opacity`, `lighting-color`). `visibility` is an `SvgVisibility` (`visible`,
  `hidden`, `collapse`) and `paint-order` an `SvgPaintOrder`, one of the six orders the keywords it lists complete in
  the default order. Not modeled yet, by decision: `color-interpolation-filters`, and the `font` shorthand, which is not
  expanded yet. `currentColor` is a paint (`SvgPaintCurrentColor`) and, for the other color properties, a value kind
  (`SvgValueKind.CurrentColor`). `line-height` is a property of the style and a CSS declaration only: it is not a
  presentation attribute, so the reader does not read it from an attribute and the writer writes it into a `style`
  attribute. The record has value equality: list-valued properties (`stroke-dasharray`, `font-family`) are normalized
  into the internal immutable list on `init`, so equal styles compare equal and hash equally.
- **Typed values.** `font-size` is an `SvgFontSize` (an `SvgLength` or an `SvgFontSizeKeyword`), `baseline-shift` an
  `SvgBaselineShift` (an `SvgLength` or an `SvgBaselineShiftKeyword`), `font-weight` an `SvgFontWeight` (a number or a
  relative keyword), and the other keyword properties enumerations (`SvgFillRule`, `SvgLineCap`, `SvgLineJoin`,
  `SvgTextAnchor`, `SvgFontSlant`, `SvgOverflow`, `SvgDisplay`, `SvgVisibility`, `SvgPaintOrder`,
  `SvgImageRendering`). A `SvgLength` converts to `SvgFontSize` and `SvgBaselineShift` implicitly. Every number is a
  `float`, as everywhere in the model (see *SvgDocumentModel Unit Design*).
- **Paints.** `SvgPaint` is a closed abstract record; `SvgPaint.None`, `SvgPaint.CurrentColor`,
  `SvgPaint.FromColor(Rgba32)`, `SvgPaint.FromServer(id, fallback)`, and `SvgPaint.Parse` / `TryParse` (CSS paint
  text) make the values. The records are `SvgPaintNone`, `SvgPaintCurrentColor`, `SvgPaintColor` (an `Rgba32`), and
  `SvgPaintReference` (an `SvgRef<SvgPaintServer>` with an optional fallback paint, and, for a `url()` that names
  another document, that address, so the reference never resolves and the fallback is used).
- **SvgStylePool (internal).** A per-load dictionary from style to its canonical instance, used by the reader, which
  interns every element's style. It is internal so that public construction takes plain `SvgStyle` values and no
  caller has to carry a pool: the producers build documents of 100,000 marks that have a handful of distinct styles, and
  they share instances through `SvgFactory.Style` and `SvgFactory.Share(style)`, which use a bounded, thread-safe,
  never-evicting process-wide cache (`SvgSharedStyles`, which holds one `SvgStyleShareCache` of 4,096 distinct styles).
  The cache class carries the admission logic (the capacity check and the insert are one step under a lock, so
  concurrent callers cannot exceed the capacity) and takes its capacity as a constructor argument, so tests exercise a
  private small instance and never fill the process-wide one. When the process-wide cache is full, `Share` returns the
  given instance unshared: that is behavior, not an error. Sharing is only an optimization: equal styles are equal
  either way.
- **SvgStyleBuilder.** Internal to the `Serialization` subsystem: the mutable twin of `SvgStyle` that the reader fills
  in while it resolves the cascade of one element and turns into an immutable `SvgStyle` once (`Build`), because a
  record's properties can only be set when it is created.

Invariant: a style is immutable; `SvgStyle.Empty` is the shared style of an element with no specified property.

#### Key Methods

##### SvgStylePool.Intern(style) and SvgFactory.Share(style)

`SvgStylePool.Intern` (internal) returns `SvgStyle.Empty` for an empty style, otherwise the instance already stored for
an equal style or the given one after storing it; not thread-safe, one pool serves one load. `SvgFactory.Share` does
the same against the process-wide bounded cache and is thread-safe; it throws `ArgumentNullException` for a null style.

##### SvgFactory.Style(...)

Builds an `SvgStyle` from named `double`, string, and enumeration arguments, specifying only the properties it is
given (fill, stroke, widths, opacities, font family, size and weight, text anchor, dash array, markers, line cap and
join); a producer starts from it or from an object initializer.

#### Error Handling

None: the unit holds data and throws nothing except `FormatException` from `SvgPaint.Parse` for
text that is not a paint (`TryParse` returns `false` instead). Validation of values read from a document is the
reader's.

#### Dependencies

`Canvas.Rgba32` of the core package, the `SvgLength` and `SvgRef<T>` types and the internal `SvgList<T>` of
`SvgDocumentModel`, and the node types of `SvgDocumentModel` and `SvgFilterModel` as the targets of `SvgRef<T>`.

#### Callers

`SvgReader` (fills a style through `SvgStyleBuilder` and interns it), `SvgWriter` (writes each specified property as
an attribute), every `SvgElement` (holds one), and the producers and library users (build them and share them).

#### Thread Safety

A style is immutable and safe to share. The internal `SvgStylePool` is not thread-safe (one load uses it); the
`SvgFactory.Share` cache is.
