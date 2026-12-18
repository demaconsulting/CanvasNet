### SvgModelFeatures Unit Design

![ModelRenderer Structure](CanvasNetSvgModelRendererView.svg)

`SvgModelFeatures` is the second unit of the `ModelRenderer` subsystem: the list of places where a typed document is
rendered as the specifications say and the retired element-tree walker, which the parity harness still compares against,
does something else.

#### Purpose

Make each difference explicit and checkable. A document with no finding is rendered exactly alike by both renderers and
the parity harness compares it as a whole; a document with findings contains a place of the compliance table (see the
*ModelRenderer Subsystem Verification Design*), and the harness compares the rest of it with the owning elements
removed. The unit exists for the parity harness and is deleted with the walker.

#### Data Model

The feature codes are constants, and `ByDesign` lists them all (every one is a difference the renderer keeps for
compliance, never a missing renderer): `css-wide-keywords` (`inherit`, `unset`, `revert`, `revert-layer`, and `initial`
on the properties the renderer reads other than the font properties, whose keywords both renderers interpret, including
`text-anchor` and `clip-rule`; an inherited `marker-start`, `marker-mid`, or `marker-end`, which the walker reads as a
reference that names nothing; and `image-rendering`; the walker takes `inherit` and `unset` as the renderer does, so
only `initial` differs, but the keywords are kept apart), `invalid-values` (an invalid value the reader dropped, CSS
Syntax 3, or a keyword such as `clip-rule`, `fill-rule`, or `stroke-linecap` that the reader accepts in capitals or, in
an attribute, with white space around it, which the walker matches exactly), `pattern-template-chain` (a pattern whose
template names an element that is not a pattern, which the walker follows through any `href`, or a pattern without model
children, title, or description that had a child element the reader dropped, which the walker counts as a child; the
reader records that on the pattern itself), `differing-semantics` (a filter whose child elements the reader dropped,
which the walker counts as primitives; a flood or lighting color that a style sheet or a `style` attribute sets, which
the walker does not read; and a fractional `font-weight`, which the walker drops), `current-color` (`currentColor` in a
paint or a color property, or the `color` property), `display` (the property specified), `content-inheritance` (a marker
or clip path with a styled ancestor, or a pattern or mask with a style of its own or a styled ancestor),
`clip-rule-inheritance` (a clip path that specifies `clip-rule`), `orient-units` (a marker `orient` with an angle unit),
`image-href-url` (a data URI whose text the URL Standard changes), `image-rendering-keywords` (`smooth` or
`high-quality`), `symbol-instance` (any `symbol`: drawn only through a `use`, in a clipped viewport with its own `x` and
`y`), and `template-attributes` (a gradient or a pattern whose `href` chain has a template that specifies an attribute).
A marker `overflow: inherit` and a `line-height` attribute are no findings any more: both renderers agree on them.

#### Key Methods

##### FindPending(document)

Returns the distinct feature codes in alphabetical order. It reports `invalid-values` when the load dropped an invalid
value (the independent `SvgDiagnostics.HasInvalidValue` flag, which stays true when the capped findings list was full
and the finding itself was discarded; the list is checked as well for a hand-built report), walks every node (referenced
or not) with an explicit stack so that a deep tree cannot overflow the call stack, inspects each node's type and
specified style (and, for the content owners, the ancestors through `SvgDocument.ParentOf`), and reads the load findings
for the differences that only the reader sees (a truncated findings list is conservative when the document has a
filter). A CSS-wide keyword is reported for `inherit` on any property the renderer reads, and for `initial` on those
that are not references (`none` is the initial value of a reference).

##### CountOccurrences(document)

Walks the document like `FindPending` and returns the number of places that contribute a finding: each element whose
specified style or type holds a difference, each pattern that cannot follow its template chain, and each load finding of
the kinds above (one for a flag or a truncated report with no such item). A pattern without content is flagged only when
the reader dropped a child element of that very pattern (which the walker still counts as a child; the reader records it
per pattern), not for a dropped element elsewhere or any other finding. The count lets the parity harness localize a
difference: removing the element that owns a finding lowers the count, removing an unrelated element does not.

#### Error Handling

`ArgumentNullException` for a null document. The walk never throws for a well-formed model.

#### Dependencies

`Model` (the node types, `SvgStyle`, `SvgValue`, `SvgDocument.Resolve`, `SvgDocument.ParentOf`).

#### Callers

The parity harness and the unit tests.

#### Thread Safety

Stateless and thread-safe.
