### SvgModelRenderer Unit Design

![ModelRenderer Structure](CanvasNetSvgModelRendererView.svg)

`SvgModelRenderer` is the first unit of the `ModelRenderer` subsystem: it renders a typed `SvgDocument` onto a
`Surface` with the semantics and the pixels of `SvgCodec`.

#### Purpose

Draw the model without an XML tree, so that a document a producer built (or the reader loaded) is rasterized
directly, and keep the render semantics (units, budgets, tolerance of bad references, the order of painting) exactly
those of the element renderer until the element renderer is retired.

#### Data Model

- **ModelState.** The computed presentation state that cascades down the walk: the typed `fill` and `stroke` paints,
  `fill-opacity`, `stroke-opacity`, the accumulated `opacity` product, the fill rule, the stroke width, cap, join,
  miter limit, dash array, and dash offset (lengths already in user units, resolved where they are declared), and the
  `RenderState` basis that length resolution reads (viewport, root viewport, font bases). Opacity is multiplied down
  the tree and folded into each paint, as in the element renderer.
- **Scope.** The `use` depth, the element depth, the shared `GeometryWorkBudget`, and whether the walk is inside a
  `symbol` met in place (whose shapes never report a hint).
- **Context.** The document (for id resolution), the surface, the total-element counter, the hint collector, and a
  cache of each gradient's resolved stops. One context serves one render.
- **Budgets.** Those of `SvgCodec`, shared as constants and classes: 100 levels of element nesting, 100,000 rendered
  elements, 32 levels of `use`, and 200,000 units of geometry work. A `path` is charged its command count
  (`SvgPathData.Work`, recorded by the reader) and a `polyline` or `polygon` its point count, on every visit, as the
  element renderer charges what parsing costs it.

#### Key Methods

##### Render(document, width, height, options, diagnostics)

Creates the surface, then: throws the root's deferred fault (a malformed `viewBox`); resolves the intrinsic size
(`viewBox`, else `width` and `height` resolved leniently with no viewport or font basis, else 300 by 150); fits it
onto the surface with the shared `preserveAspectRatio` fit and rejects a non-finite fit; seeds the state with the
root's own cascade (the root's transform is not applied); renders each child; and reports the arrowhead hint. The
surface is disposed on any exception.

##### RenderNode(node, state, transform, context, scope)

Checks the depth and total-element budgets, then draws by node type. A definition (`defs`, a paint server, `clipPath`,
`mask`, `marker`, `filter`) and anything that is not an element draws nothing and never throws its deferred fault;
any other node throws its deferred fault first. The node's style is applied to the state and its transform composed
with the parent's; a composed transform that is not finite skips the subtree. `g`, `a`, and `symbol` draw their
children one level deeper; `switch` draws its first child that is not a `foreignObject`, `title`, `desc`, or
`metadata` (kept by the reader as opaque tombstones), not a definition, requires no extension, and does not require
`#Extensibility` (a tombstone keeps its conditional-processing attributes for this test, so an unknown element that
requires an extension is skipped as it is by `SvgCodec`); `use` re-renders its target; a shape is built and painted.
Text, images, nested `svg`, and the stops of a gradient draw nothing yet.

##### ApplyStyle(parent, element)

Applies the element's specified style: an unspecified value and `inherit` take the parent's value, `initial` the
property's initial value; opacity multiplies, and since it is not inherited `inherit` takes the parent's own opacity
(`ModelState.OwnOpacity`) and `initial` and `unset` the initial 1, as the element renderer does; `stroke-width`,
`stroke-dashoffset`, and each dash entry resolve against the viewport basis (the diagonal percentage basis) and throw
`InvalidDataException` when not finite or out of bounds; a dash array with a negative entry or only zeros is no dashing;
a line join the element renderer does not know (`miter-clip`, `arcs`) keeps the inherited join.

##### RenderUse(use, state, transform, context, scope)

Throws at 32 levels of `use`; a dangling or absent reference draws nothing; resolves `x` and `y`; for a `symbol`
target resolves the viewport (the `use`'s size, else the symbol's, else the current viewport; not positive or not
finite skips the instance), fits the symbol's `viewBox` with the symbol's `preserveAspectRatio`, and replaces the
viewport of the state for the symbol's content; then renders the target one `use` level deeper.

##### Shapes, paint, and stroke

The outline of each shape is built by the shared `SvgCodec` builders from lengths resolved with the element's own
state (`rect` reads its radii only when it has an area). A shape is transformed to pixel space once; one whose
geometry exceeds the magnitude bound is skipped. The fill resolves its paint and fills with the fill rule; the stroke
skips when its effective width is not finite, not positive, or beyond the bound, resolves its paint, builds the
outline with the shared `BuildStrokeOutline`, and fills it. A paint reference that names no paint server, or a
bounding-box server on a box with no extent, paints its fallback color or nothing; a pattern paints nothing yet.

##### Gradients

A gradient builds from the referenced element alone (units, transform, spread, and coordinates are not inherited
through the template chain); only the stops are, through the first gradient on the chain that has any (a cycle is an
`InvalidDataException`; the result is cached). Offsets are clamped and made non-decreasing; stop alpha is scaled by the
combined paint opacity; a gradient with no stops paints nothing; a coordinate that does not resolve falls back to the
specification's percentage default.

##### Arrowhead hints

For a `line`, `polyline`, `polygon`, or `path` drawn directly (no `use`, not inside a `symbol`), the unit reports
facts about the shape to the shared analysis of `SvgCodec` (visible fill and stroke, open ends, head shape), which
collects connector ends and head candidates by reference and reports one `SvgHint`. Markers are not ported, so no end
counts as marked.

##### Unit-bearing lengths

A length with a unit is converted in double precision by the shared `SvgCodec` resolver, from the double the literal
was written with. The model stores the number as a `float` for the producers' sake, which rounds a valid literal near
the 1,000,000 user unit magnitude limit over it (`10416.6666in` is 999,999.9936 px, but its float is `10416.667in`),
so the reader keeps the literal's double in `SvgLength.Literal`, which feeds only this conversion and the wording of an
error message and takes no part in equality. A length built in code without it falls back to the double recovered from
the float's shortest round-trip text, which is the literal itself whenever it has at most seven significant digits.

#### Error Handling

`InvalidDataException` for: a deferred fault reached by the walk; a length that is not finite or beyond the
magnitude bound; a viewport whose fit is not finite; a gradient template cycle; and each budget (with the messages
of `SvgCodec`). A tolerated condition never throws: a dangling reference, an empty shape, an overflowing composed
transform, a stroke that cannot be sized, and geometry beyond the magnitude bound skip only the affected shape.
`ArgumentNullException` for a null document and `ArgumentOutOfRangeException` for an unusable surface size. A resolver
or handler is never invoked by this unit except the hint handler.

#### Dependencies

`Model` (nodes, styles, `SvgDocument.Find` and `Resolve`), the internal helpers of `SvgCodec` (see the subsystem
design), and the core `Canvas`, `Geometry`, and `Drawing` subsystems.

#### Callers

Tests only in this step (the parity harness and the unit tests); `SvgCodec` becomes its caller when the port is
complete.

#### Thread Safety

Stateless; every render owns its context. Safe for concurrent renders of the same immutable document.
