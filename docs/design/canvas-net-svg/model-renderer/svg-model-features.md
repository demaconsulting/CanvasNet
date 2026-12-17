### SvgModelFeatures Unit Design

![ModelRenderer Structure](CanvasNetSvgModelRendererView.svg)

`SvgModelFeatures` is the second unit of the `ModelRenderer` subsystem: the gate that tells a caller which features of
a document `SvgModelRenderer` does not draw yet, or draws differently on purpose.

#### Purpose

Make the state of the port explicit and checkable. A document with no finding is fully ported and must render exactly
as `SvgCodec` renders it; the parity harness compares exactly those documents and counts the others, with their
features, as not yet ported. When an area is ported its code is removed from here, so the gate and the renderer cannot
drift apart. The last part removed the codes of text, filters, position bindings, and font-relative lengths: the gate
now reports only differences of meaning.

#### Data Model

The feature codes, as constants, are all differences of meaning that the model keeps on purpose; `ByDesign` lists them
so a harness can tell them from a missing renderer: `css-wide-keywords` (`inherit`, `unset`, and `initial` on the
properties the renderer reads other than the font properties, whose keywords both renderers interpret, an inherited
`marker-start`, `marker-mid`, or `marker-end`, which the element renderer reads as a reference that names nothing, an
inherited marker `overflow`, which needs a parent the model does not keep, and `image-rendering`, which the element
renderer reads as an unknown value; the element renderer takes `inherit` and `unset` as the model does, so only
`initial` differs, but the keywords are still kept apart), `invalid-values` (an invalid value the reader dropped, or a
keyword such as `clip-rule`, `fill-rule`, or `stroke-linecap` that the reader accepts in capitals or, in an attribute,
with white space around it, and the element renderer matches exactly), `pattern-template-chain` (a pattern whose
template names an element that is not a pattern, which the element renderer follows through any `href`, or a pattern
without model children, title, or description that had a child element the reader dropped, which the element renderer
counts as a child; the reader records that on the pattern itself), and `differing-semantics` (a filter whose child
elements the reader dropped, which the element renderer counts as primitives; a flood or lighting color that a style
sheet or a `style` attribute sets, which the element renderer does not read; a `line-height` attribute, which the
element renderer does not read; and a fractional `font-weight`, which the element renderer drops). Patterns, clip paths,
masks, markers, images, the nested `svg`, text, filters, position bindings, and font-relative lengths are ported and
never reported.

#### Key Methods

##### FindPending(document)

Returns the distinct feature codes in alphabetical order. It reports `invalid-values` when the load dropped an invalid
value (the independent `SvgDiagnostics.HasInvalidValue` flag, which stays true when the capped findings list was full
and the finding itself was discarded; the list is checked as well for a hand-built report), walks every node (referenced
or not) with an explicit stack so that a deep tree cannot overflow the call stack, inspects each node's type and
specified style, and reads the load findings for the differences of meaning that only the reader sees (a truncated
findings list is conservative when the document has a filter or a line height). A CSS-wide keyword is reported for
`inherit` on any property the renderer reads, and for `initial` on those that are not references (`none` is the initial
value of a reference).

##### CountOccurrences(document)

Walks the document like `FindPending` and returns the number of places that contribute a finding: each element whose
specified style holds a CSS-wide keyword or a fractional font weight, each pattern that cannot follow its template
chain, and each load finding of the kinds above (one for a flag or a truncated report with no such item). A pattern
without content is flagged only when the reader dropped a child element of that very pattern (which the element renderer
still counts as a child; the reader records it per pattern), not for a dropped element elsewhere or any other finding.
The count lets the parity harness localize a difference: removing the element that owns a finding lowers the count,
removing an unrelated element does not.

#### Error Handling

`ArgumentNullException` for a null document. The walk never throws for a well-formed model.

#### Dependencies

`Model` (the node types, `SvgStyle`, `SvgValue`, `SvgDocument.Resolve`).

#### Callers

The parity harness and the unit tests; any caller of the model renderer that must know whether the
render is complete.

#### Thread Safety

Stateless and thread-safe.
