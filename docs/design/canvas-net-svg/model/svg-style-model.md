### SvgStyleModel Unit Design

![Model Structure](CanvasNetSvgModelView.svg)

`SvgStyleModel` is the second unit of the `Model` subsystem: the cascade-resolved, specified presentation properties
of one element, and the pool that makes equal styles share one instance.

#### Purpose

Hold, per element, the winning specified value of each presentation property, so that a document needs no style
sheet and no `style` attribute, selector matching never runs at render time, and a document with 100,000 marks costs a
handful of style objects instead of 100,000.

#### Data Model

- **SvgValue&lt;T&gt;.** A specified property value: `Unspecified` (the default), `Inherit`, `Initial`, or `Value`
  with the payload. `Initial` also stands for a property's own initial keyword: `none` for `clip-path`, `mask`,
  `filter`, and the markers, `normal` for `line-height`, `letter-spacing`, and `word-spacing`; the writer spells it
  back per property.
- **SvgStyle.** A sealed record of 43 properties: paint (`fill`, `fill-opacity`, `fill-rule`, `stroke`,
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
  attribute. The record has value equality.
- **Paints.** `SvgPaintNone`, `SvgPaintCurrentColor`, `SvgPaintColor` (an `Rgba32`), and `SvgPaintReference` (an
  `SvgRef<SvgPaintServer>` with an optional fallback paint, and, for a `url()` that names another document, that
  address, so the reference never resolves and the fallback is used).
- **SvgStylePool.** A per-load dictionary from style to its canonical instance.

Invariant: a style is mutable only through its `internal` setters, and only while the reader is filling it in; once
interned it is never changed. `SvgStyle.Empty` is the shared style of an element with no specified property.

#### Key Methods

##### SvgStylePool.Intern(style)

Returns `SvgStyle.Empty` for an empty style, otherwise the instance already stored for an equal style or the given
one after storing it. Not thread-safe; One pool serves one load.

##### SvgStyle.Duplicate()

Returns an independent copy that can still be filled in.

#### Error Handling

None: the unit holds data and throws nothing. Validation of values is the reader's.

#### Dependencies

`Canvas.Rgba32` of the core package, the `EquatableArray<T>` and `SvgLength` types of `SvgDocumentModel`, and the
node types of `SvgDocumentModel` and `SvgFilterModel` as the targets of `SvgRef<T>`.

#### Callers

`SvgReader` (fills and interns styles), `SvgWriter` (writes each specified property as an attribute), and every
`SvgElement` (holds one).

#### Thread Safety

Interned styles are effectively immutable and safe to share. `SvgStylePool` is not thread-safe.
