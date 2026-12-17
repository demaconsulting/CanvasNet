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
  `fill-opacity`, `stroke-opacity`, the accumulated `opacity` product, the fill rule, the stroke width, cap, join, miter
  limit, dash array, and dash offset (lengths already in user units, resolved where they are declared), the inherited
  `marker-start`, `marker-mid`, and `marker-end` references, whether `image-rendering` selects nearest-neighbor
  sampling, and the `RenderState` basis that length resolution reads (viewport, root viewport, font bases). Opacity is
  multiplied down the tree and folded into each paint, as in the element renderer. `ModelState.InitialWithin` starts the
  fresh cascade of clip, mask, marker, and pattern content, keeping the viewport and the root bases.
- **Scope.** The `use` depth, the element depth, the `marker` depth, the shared `GeometryWorkBudget` (replaced by a
  scratch budget in the bounds pre-pass), and whether the walk is inside content that never reports a hint (a `symbol`
  met in place, a mask, or a pattern).
- **Context.** The document (for id resolution) and the surface of the walk, over state that every context of one
  render shares: the total-element counter, the hint collector, the caches (each gradient's resolved stops, each
  pattern's content node, each marker's painted content bounds), the cumulative effects work budget with its
  `RenderDiagnostics` counters, the cumulative bounds pre-pass budget, and the host's image resolver. The effects
  pipeline renders into an offscreen surface through `WithSurface`, which keeps everything else shared, as the
  element renderer's `with` copies of its context do.
- **Budgets.** Those of `SvgCodec`, shared as constants and classes: 100 levels of element nesting, 100,000 rendered
  elements, 32 levels of `use`, 32 levels of `marker`, 200,000 units of geometry work, 50,000,000 units of
  cumulative effects work (a declined charge is tolerated), and 1,000,000 visits and 2,000,000 characters of geometry
  text for the cumulative bounds pre-pass. A `path` is charged its command count (`SvgPathData.Work`, recorded by the
  reader) and a `polyline` or `polygon` its point count, on every visit, as the element renderer charges what parsing
  costs it; the pre-pass charges the length of the `points` or `d` text the reader recorded.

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
Text and the stops of a gradient draw nothing; an `image`, a shape, and the containers are drawn as described below.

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
bounding-box server on a box with no extent, paints its fallback color or nothing; a pattern is handled before the
paint is resolved (see *Patterns*).

##### Gradients

A gradient builds from the referenced element alone (units, transform, spread, and coordinates are not inherited
through the template chain); only the stops are, through the first gradient on the chain that has any (a cycle is an
`InvalidDataException`; the result is cached). Offsets are clamped and made non-decreasing; stop alpha is scaled by the
combined paint opacity; a gradient with no stops paints nothing; a coordinate that does not resolve falls back to the
specification's percentage default.

##### Arrowhead hints

For a `line`, `polyline`, `polygon`, or `path` drawn directly (no `use`, not marker content, not inside a `symbol`,
a mask, or a pattern), the unit reports facts about the shape to the shared analysis of `SvgCodec` (visible fill and
stroke, open ends, head shape), which collects connector ends and head candidates by reference and reports one
`SvgHint`. An end counts as marked when its reference names an existing `marker`.

##### Effects pipeline

`ResolveEffects` reads the `clip-path` and `mask` of an element's own style (they are not inherited; a missing,
dangling, or wrongly typed reference does not apply, and marker content never resolves them). A shape with an effect is
painted fully opaque into a buffer of its region (the mask region when there is a mask, else the stroke-expanded
painted bounds), after the shared work formula was charged to the cumulative budget (a declined charge paints the shape
directly); the clip then the mask attenuate the buffer's alpha; and the result is composited with the element opacity
applied once. A bounding box effect on a box with no extent draws nothing. `ApplyClipPath` rasterizes the rect,
circle, ellipse, polyline, polygon, path, and text children of the clip path (at most 256) as opaque white with their
own `clip-rule`, in a fresh cascade seeded from the clip path itself; a `line`, a group, a `use`, and a clip of its own
on a child have no effect. `ApplyMask` renders the children of the mask through the ordinary walk into a fresh buffer
(a fresh cascade; the element depth is the only guard against a mask that uses itself) and scales the alpha by
luminance times alpha. A group, `switch`, `symbol`, or `use` with an effect renders its children as one unit through
`RenderGroupWithEffects`, whose region comes from the bounds pre-pass `ComputeSubtreeLocalBounds`: a mirror of the walk
with a scratch element counter and geometry budget (so it does not charge the real pass twice) and the shared
cumulative pre-pass budget, which unions the stroke-expanded bounds of the shapes and of the markers they place, and the
fill geometry of the shapes for the box that `objectBoundingBox` units map onto; an `image` and a `text` add nothing
to it. A deferred fault of a visited node is thrown by the pre-pass as well.

##### Patterns

`RenderPatternFill` resolves the content node (the pattern itself when it has child elements, else the first node on its
`href` chain that has; a title or description counts, a cycle is an `InvalidDataException`; cached per pattern),
converts the outline being painted to a pixel region, reads the tile with the same percentage rules as a gradient,
composes `patternTransform`, the units map, and the element transform (not finite or not invertible paints nothing),
sizes the tile buffer, charges the tile buffer and two region buffers (the coverage and the sampled result) to the
shared effects budget before allocating any of them and records each allocation, computes the content transform through
the shared `TryComputePatternContentTransform` (a `viewBox` wins over `patternContentUnits`), renders the content
children with a fresh cascade one element level deeper, builds the antialiased coverage of the outline, and samples the
tile into the region with the shared `SampleTileIntoRegion` before compositing with the paint opacity.

##### Markers

`RenderMarkers` builds the vertices with the shared `BuildMarkerVertices`, picks the start, mid, or end reference per
vertex, and calls `RenderOneMarker`, which throws at 32 levels of `marker`, resolves the marker's lengths (`markerWidth`
and `markerHeight` default to 3), skips a degenerate instance, computes the content transform and the viewport with the
shared `TryComputeMarkerInstanceTransform` (an omitted `preserveAspectRatio` is a plain scale, a written one the full
fit), starts the content cascade from the marker element, and draws the children directly when `overflow` is `visible`
or `auto` (or `initial`) or when the content bounds fit the viewport (measured once per marker and viewport size), else
through the shared clip plan: a layer covering the viewport, the antialiased viewport coverage, and a composite.

##### Images

`RenderImage` resolves `x`, `y`, `width`, and `height` (an absent size is 0), draws nothing for a placement that is not
positive and finite or a transform that is not finite, resolves the effects region with the placement standing for the
box and the painted bounds, classifies the reference (a data URI is decoded here, a reference that is neither a data
URI nor a fragment goes to the host's resolver when there is one, anything else draws nothing), charges the effects
formula plus the payload length or the requested pixels and the fixed resolver overhead before decoding or calling,
fits the picture per `preserveAspectRatio`, samples it into the region buffer with the shared resampler (nearest
neighbor for `pixelated`, `crisp-edges`, and `optimizeSpeed`), and applies the effects.

##### Nested svg

A nested `svg` is skipped before its fault or style is read, as the element renderer skips it, so an element inside it
is drawn only through a `use`.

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
transform, a stroke that cannot be sized, geometry beyond the magnitude bound, a region that cannot be sized, and a
declined effects budget skip or simplify only the affected shape.
`ArgumentNullException` for a null document and `ArgumentOutOfRangeException` for an unusable surface size. The host's
resolver is called only for an `image` as described above (an exception of the resolver propagates, a `FormatException`
wrapped), and the hint handler is the only other handler invoked.

#### Dependencies

`Model` (nodes, styles, `SvgDocument.Find` and `Resolve`), the internal helpers of `SvgCodec` (see the subsystem
design), and the core `Canvas`, `Geometry`, and `Drawing` subsystems.

#### Callers

Tests only in this step (the parity harness and the unit tests); `SvgCodec` becomes its caller when the port is
complete.

#### Thread Safety

Stateless; every render owns its context. Safe for concurrent renders of the same immutable document.
