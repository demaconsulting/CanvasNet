### SvgFilterModel Unit Design

![Model Structure](CanvasNetSvgModelView.svg)

`SvgFilterModel` is the third unit of the `Model` subsystem: the `filter` element and one typed record per filter
primitive.

#### Purpose

Carry filters as typed data, not as attribute bags, so a producer can ask for a drop shadow without writing
`feGaussianBlur` attributes and the renderer can read `stdDeviation` as a number. The real-world filter fixture of
the test corpus (`InkscapeFilters.svg`, 59 filters) uses every primitive, so every primitive the renderer supports is
modeled now.

#### Data Model

- **SvgFilter.** `Units`, `PrimitiveUnits`, the region (`X`, `Y`, `Width`, `Height`), and the `Primitives` in order.
- **SvgFilterPrimitive.** The abstract base, an `SvgElement` (so a primitive has a `Style` for `flood-color`,
  `flood-opacity`, and `lighting-color`): `In` (an `SvgFilterInput`: previous result, `SourceGraphic`, `SourceAlpha`, or
  a named result), `Result`, and the subregion.
- **Primitives.** `SvgFeFlood`, `SvgFeGaussianBlur`, `SvgFeOffset`, `SvgFeComposite` (operator and `k1` to `k4`),
  `SvgFeMerge` (with `SvgFeMergeNode` children), `SvgFeBlend` (16 modes), `SvgFeColorMatrix`,
  `SvgFeComponentTransfer` (four optional `SvgFeFunc` functions), `SvgFeMorphology`, `SvgFeConvolveMatrix`,
  `SvgFeDisplacementMap`, `SvgFeTile`, `SvgFeDropShadow`, `SvgFeImage`, `SvgFeLighting` (diffuse or specular, with an
  `SvgLightSource`: `SvgDistantLight`, `SvgPointLight`, or `SvgSpotLight`), and `SvgFeTurbulence`.
- **Defaults.** A property that has a default in the specification carries it in the record (for example
  `SvgFeConvolveMatrix.OrderX` is 3, `SvgFeDropShadow.Dx` is 2), and the writer omits an attribute equal to its
  default.

#### Key Methods

`GetChildren()` of `SvgFilter`, `SvgFeMerge`, `SvgFeComponentTransfer`, and `SvgFeLighting` enumerates their typed
children for the document's id index and for walks. The records have no other behavior.

#### Error Handling

None: the unit holds data. A malformed filter attribute is dropped to its default by the reader with an
`svg-invalid-value` finding.

#### Dependencies

`SvgElement`, `SvgNode`, `SvgLength`, `SvgHref`, `SvgAspectRatio`, `SvgUnits`, and `EquatableArray<T>` of
`SvgDocumentModel`.

#### Callers

`SvgReader` (binds each `fe*` element to its record) and `SvgWriter` (writes each record back); the renderer in the
next step.

#### Thread Safety

All types are immutable and safe to share between threads.
