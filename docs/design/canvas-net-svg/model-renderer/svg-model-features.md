### SvgModelFeatures Unit Design

![ModelRenderer Structure](CanvasNetSvgModelRendererView.svg)

`SvgModelFeatures` is the second unit of the `ModelRenderer` subsystem: the gate that tells a caller which features of
a document `SvgModelRenderer` does not draw yet.

#### Purpose

Make the state of the port explicit and checkable. A document with no finding is fully ported and must render exactly
as `SvgCodec` renders it; the parity harness compares exactly those documents and counts the others, with their
features, as not yet ported. When an area is ported its code is removed from here, so the gate and the renderer cannot
drift apart.

#### Data Model

The feature codes, as constants: `text` (a `text`, `tspan`, or `textPath`), `skipped-text` (an unknown element or a
`foreignObject` that holds text, which the element renderer reports as not drawn), `filter` (only when the reference
resolves to a `filter`; a dangling reference or one to the wrong kind is ignored by both renderers),
`font-relative-lengths`, `position-bindings`, and three differences of meaning: `css-wide-keywords` (`inherit` and
`initial` on the properties the renderer reads, an inherited `marker-start`, `marker-mid`, or `marker-end`, which the
element renderer reads as a reference that names nothing, an inherited marker `overflow`, which needs a parent the model
does not keep, and `image-rendering`, which the element renderer reads as an unknown value), `invalid-values` (an
invalid value the reader dropped, or a keyword such as `clip-rule`, `fill-rule`, or `stroke-linecap` that the reader
accepts in capitals or, in an attribute, with white space around it, and the element renderer matches exactly), and
`pattern-template-chain` (a pattern whose template names an element that is not a pattern, which the element renderer
follows through any `href`, or a pattern without model children, title, or description that had a child element the
reader dropped, which the element renderer counts as a child; the reader records that on the pattern itself). Patterns,
clip paths, masks, markers, images, and the nested `svg` were reported in the first part and are ported now. The
renderer keeps a font state of the initial values, so a length is font-relative in a way that matters only when the font
can differ: `ex` or `ch` anywhere (the font must be measured), or `em`, `rem`, `lh`, or `rlh` in a document that also
specifies a `font-family`, `font-size`, `font-weight`, `font-style`, `line-height`, `letter-spacing`, or `word-spacing`;
units inside `calc()`, `min()`, `max()`, and `clamp()` count the same way. The lengths of an `image`, `pattern`, `mask`,
and `marker` are scanned as well.

#### Key Methods

##### FindPending(document)

Returns the distinct feature codes in alphabetical order. It reports `invalid-values` when the load dropped an invalid
value (the independent `SvgDiagnostics.HasInvalidValue` flag, which stays true when the capped findings list was full
and the finding itself was discarded; the list is checked as well for a hand-built report), walks every node
(referenced or not) with an explicit stack so that a deep tree cannot
overflow the call stack, inspects each node's type, position bindings, lengths, and specified style, and adds
`font-relative-lengths` once the whole document is seen. A CSS-wide keyword is reported for `inherit` on any property
the renderer reads, and for `initial` on those that are not references (`none` is the initial value of a reference).

#### Error Handling

`ArgumentNullException` for a null document. The walk never throws for a well-formed model.

#### Dependencies

`Model` (the node types, `SvgStyle`, `SvgValue`, `SvgDocument.Resolve`).

#### Callers

The parity harness and the unit tests in this step; any caller of the model renderer that must know whether the
render is complete.

#### Thread Safety

Stateless and thread-safe.
