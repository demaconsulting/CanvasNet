### SvgModelRenderer Unit Design

![ModelRenderer Structure](CanvasNetSvgModelRendererView.svg)

`SvgModelRenderer` is the first unit of the `ModelRenderer` subsystem: it renders a typed `SvgDocument` onto a
`Surface`, for every feature area of SVG that the library draws, and is the one renderer behind every `SvgCodec` load.

#### Purpose

Draw the model without an XML tree, so that a document a producer built (or the reader loaded) is rasterized directly,
following SVG 2, CSS Cascade 4, CSS Values 4, CSS Color 4, CSS Masking 1, Filter Effects 1, and the URL Standard (the
places where the earlier XML-tree renderer differed are the compliance table of the verification document), with the
units, budgets, tolerance of bad references, and order of painting of the library.

#### Data Model

- **ModelState.** The computed presentation state that cascades down the walk: the typed `fill` and `stroke` paints
  (`currentColor` stays the keyword and is resolved against `Color` where it paints), `fill-opacity`, `stroke-opacity`,
  the accumulated `opacity` product, the fill rule, the inherited clip rule, the inherited `color`, the stroke width,
  cap, join, miter limit, dash array, and dash offset (lengths already in user units, resolved where they are declared),
  the inherited `marker-start`, `marker-mid`, and `marker-end` references, whether `image-rendering` selects
  nearest-neighbor sampling, whether `visibility` is visible and the `paint-order`, the `RenderState` basis that length
  resolution reads (viewport, root viewport, the font and its metrics, the line height, the text anchor, and the letter
  and word spacing), and the `FontEnvironment` that resolves the font of a family, weight, and style. The opacity not
  applied yet is the product of the opacities of the element and of its ancestors that did not make a layer (see
  *Effects pipeline*): it is 1 under a layer and folded into each paint otherwise. `ModelState.InitialWithin` starts the
  fresh cascade of clip, mask, marker, and pattern content, keeping the viewport and the root bases, and `ContentState`
  then applies the styles of the content's own ancestors (and of a pattern's or a mask's own element), found with
  `SvgDocument.ParentOf`; the same index resolves a marker's `overflow: inherit`, and the `color` of a gradient stop and
  a filter primitive.
- **Scope.** The `use` depth, the element depth, the `marker` depth, the shared `GeometryWorkBudget` (replaced by a
  scratch budget in the bounds pre-pass), whether the walk is inside content that never reports a hint (a `symbol`
  met in place, a mask, or a pattern), the viewport of the `symbol` a `use` instantiates, and the size a `use` gives the
  nested `svg` it instantiates.
- **Context.** The document (for id resolution) and the surface of the walk, over state that every context of one render
  shares: the total-element counter, the hint collector, the collector of what is not drawn, the parent of each node
  (built on first use, for the ancestors of a text), the pictures and the rewritten elements of position bindings, the
  caches (each gradient's resolved stops, each pattern's content node, each marker's painted content bounds), the
  cumulative effects work budget with its `RenderDiagnostics` counters, the cumulative bounds pre-pass budget, and the
  host's image resolver. The effects pipeline renders into an offscreen surface through `WithSurface`, which keeps
  everything else shared.
- **Budgets.** Those of `SvgCodec`, shared as constants and classes: 100 levels of element nesting, 100,000 rendered
  elements, 32 levels of `use`, 32 levels of `marker`, 200,000 units of geometry work, 50,000,000 units of
  cumulative effects work (a declined charge is tolerated), and 1,000,000 visits and 2,000,000 characters of geometry
  text for the cumulative bounds pre-pass. A `path` is charged its command count (`SvgPathData.Work`, recorded by the
  reader) and a `polyline` or `polygon` its point count; every visit is charged what parsing
  costs it; the pre-pass charges the length of the `points` or `d` text the reader recorded.

#### Key Methods

##### Render(document, width, height, options, diagnostics)

Creates the surface, then: throws the root's deferred fault (a malformed `viewBox`); resolves the intrinsic size
(`viewBox`, else `width` and `height` resolved leniently with no viewport or font basis, else 300 by 150); fits it onto
the surface with the shared `preserveAspectRatio` fit and rejects a non-finite fit; seeds the state with the root's own
cascade; renders each child; and reports the arrowhead hint. When the root has a `transform` (SVG 2) the fit is composed
in three steps: the viewBox into the viewport (which is the size of the viewBox, as for the intrinsic size), the
transform, then the viewport onto the surface; without one the fit is the single `preserveAspectRatio` fit. The surface
is disposed on any exception.

##### RenderNode(node, state, transform, context, scope)

Checks the depth and total-element budgets, then draws by node type. A definition (`defs`, a paint server, `clipPath`,
`mask`, `marker`, `filter`) and anything that is not an element draws nothing and never throws its deferred fault; any
other node throws its deferred fault first, unless its own `display` is `none` (a `symbol` ignores `display`), in which
case it and its subtree draw nothing (so does `display: contents` on anything but `g`, `a`, `switch`, and `use`, which
are replaced by their contents without their transform, position, or effects: `IsUnboxed`/`Unbox`; and the root with
either value draws nothing at all; also as the element a `use` instantiates, whose ancestors' `display` never reaches
it, in the bounds pre-pass, and as a clip path child). The node's style is applied to the state and its transform
composed with the parent's; a composed transform that is not finite skips the subtree. `g`, `a`, and `symbol` draw their
children one level deeper; `switch` draws its first child that is not a definition, requires no extension, and does
not require `#Extensibility` (the reader drops `foreignObject`, `title`, `desc`, `metadata`, and unknown elements, so a
`switch` skips an unknown element and draws the next child, as a browser does); `use` re-renders its target; a shape
is built and painted. A
`text` is laid out and painted as described under *Text*; the stops of a gradient draw nothing; an `image`, a shape, and
the containers are drawn as described below. A subtree under a transform that is not finite and a `switch` with no
drawable child are reported as text that is not drawn.

##### ApplyStyle(parent, element, isRoot)

The font properties are applied first (see *Fonts and font-relative lengths*), then the element's specified style: an
unspecified value and `inherit` take the parent's value, `initial` the property's initial value; opacity multiplies, and
since it is not inherited `inherit` takes the parent's own opacity (`ModelState.OwnOpacity`) and `initial` and `unset`
the initial 1; `stroke-width`, `stroke-dashoffset`, and each dash entry resolve against
the viewport basis (the diagonal percentage basis) and throw `InvalidDataException` when not finite or out of bounds; a
dash array with a negative entry or only zeros is no dashing; a line join the drawing subsystem does not know
(`miter-clip`, `arcs`) keeps the inherited join.

##### RenderUse(use, state, transform, context, scope)

Throws at 32 levels of `use`; a dangling or absent reference draws nothing; resolves `x` and `y`; for a `symbol` target
resolves the viewport (`TryResolveUseTarget`): the size is the `use`'s, else the symbol's, else the current viewport
(not positive or not finite skips the instance), the position is the `use`'s `x` and `y` plus the symbol's (SVG 2), the
symbol's `viewBox` is fitted with its `preserveAspectRatio`, and the state's viewport is replaced for the symbol's
content, to the size of the symbol's `viewBox` when it has one, else to that of the viewport (so a percentage in the
content is a share of the user coordinate system the `viewBox` makes, SVG 2, Coordinate Systems 8.3; a negative `use` or
symbol size is invalid and ignored). The target is then rendered one `use` level deeper with the instance in the scope
(`Scope.Symbol`): a `symbol` is drawn only when the scope carries its instance, so one met in place, or reached by a
`use` of an ancestor, draws nothing (SVG 2, Structure 5.5), and `RenderSymbolInstance` draws its content under the
`viewBox` fit and, unless `overflow` is `visible` or `auto` (the user-agent value is `hidden`; `MarkerClipsToViewport`
resolves it), clips it to the viewport through the layer helpers of the marker clip, skipping the layer when the content
bounds, measured once per symbol and viewport size, lie inside the viewport.

##### Shapes, paint, and stroke

The outline of each shape is built by the shared `SvgCodec` builders from lengths resolved with the element's own
state (`rect` reads its radii only when it has an area). A shape is transformed to pixel space once; one whose
geometry exceeds the magnitude bound is skipped. The fill resolves its paint and fills with the fill rule; the stroke
skips when its effective width is not finite, not positive, or beyond the bound, resolves its paint, builds the
outline with the shared `BuildStrokeOutline`, and fills it. A paint reference that names no paint server, or a
bounding-box server on a box with no extent, paints its fallback color or nothing; a pattern is handled before the
paint is resolved (see *Patterns*).

##### Gradients

A gradient builds from its effective attributes (`ResolveGradientAttributes`): each of the units, the transform, the
spread method, and the coordinates that the referenced gradient does not specify comes from the first gradient on its
`href` chain that specifies it (a linear and a radial gradient share only the first three; a template that is not a
gradient, or a gradient met twice, ends the chain; the result is cached). The stops are inherited through the first
gradient on the chain that has any (a cycle is an
`InvalidDataException`; the result is cached). The stops taken through the chain are children of the referenced
gradient, the host of the shadow tree (SVG 2, Paint Servers 14.1.1), so their `currentColor` and `inherit` resolve from
that gradient and its ancestors, not from the gradient they are written in (`ParseStops` passes the host to
`ResolveColorProperty`). Offsets are clamped and made non-decreasing; stop alpha is scaled by the
combined paint opacity; a gradient with no stops paints nothing; a coordinate that does not resolve falls back to the
specification's percentage default.

##### Arrowhead hints

For a `line`, `polyline`, `polygon`, or `path` drawn directly (no `use`, not marker content, not inside a `symbol`,
a mask, or a pattern), the unit reports facts about the shape to the shared analysis of `SvgCodec` (visible fill and
stroke, open ends, head shape), which collects connector ends and head candidates by reference and reports one
`SvgHint`. An end counts as marked when its reference names an existing `marker`.

##### Effects pipeline

`ResolveEffects` reads the `filter`, `clip-path`, and `mask` of an element's own style (they are not inherited; a
missing, dangling, or wrongly typed reference does not apply, and marker content never resolves them). A shape with an
effect is painted fully opaque into a buffer of its region (the mask region when there is a mask, else the
stroke-expanded painted bounds; the filter region when there is a filter), after the shared work formula was charged to
the cumulative budget (a declined charge paints the shape directly; a filter that has no primitive or does not fit the
per-filter work guard never applies, but a clip or mask still does); the filter evaluates its primitives against the
content first, then the clip and the mask attenuate the alpha of that result; and the outcome is composited with the
element opacity applied once. A bounding box effect on a box with no extent draws nothing. `ApplyClipPath` rasterizes
the rect, circle, ellipse, polyline, polygon, path, and text children of the clip path (at most 256) as opaque white
with their own `clip-rule`, in a fresh cascade seeded from the clip path itself; a `line`, a group, a `use`, and a clip
of its own on a child have no effect. `ApplyMask` renders the children of the mask through the ordinary walk into a
fresh buffer (a fresh cascade; the element depth is the only guard against a mask that uses itself) and scales the alpha
by luminance times alpha. A group, `switch`, `symbol`, or `use` with an effect renders its children as one unit through
`RenderGroupWithEffects`, whose region comes from the bounds pre-pass `ComputeSubtreeLocalBounds`: a mirror of the walk
with a scratch element counter and geometry budget (so it does not charge the real pass twice) and the shared cumulative
pre-pass budget, which unions the stroke-expanded bounds of the shapes and of the markers they place, and the fill
geometry of the shapes for the box that `objectBoundingBox` units map onto; only content that can paint is measured (a
`defs`, a `symbol` where it is written, the content of a `clipPath`, `mask`, `marker`, and `pattern`, a node with
`display: none`, a dangling `use`, and a hidden leaf are not), an `image` adds its placement rectangle, a `text` adds
the bounds of its laid-out runs, a stroke adds the reach of its miter joins (up to the miter limit) and square caps
(`ExpandBoundsForStroke`), and an element that carries a filter of its own is measured by the region of that filter (a
group or `use` with a filter has its children measured in its own frame). A deferred fault of a visited node is thrown
by the pre-pass as well.

The effects of an element apply in the order of CSS Filter Effects 1 and CSS Masking 1: the content (with the overflow
clip of a nested `svg` or `symbol`, which is part of it) is rendered into the buffer, then the filter chain runs, then
`ApplyClipPath` and `ApplyMask` attenuate its result, and the composite applies the opacity once
(`ApplyEffectsAndComposite`). The root `svg` goes through the same path: `RenderOnto` renders it with
`RenderGroupElement` in the content space of the fit transform, so its opacity, clip path, mask, and filter apply.

Opacity is a group effect, as CSS Color 4 and SVG 2 say: an element whose opacity (with the opacity of ancestors that
could not be applied by a layer) is strictly between 0 and 1 and that paints more than once is rendered into a layer and
composited once with the opacity, through the same pipeline and with the same charge before the allocation as an effect.
`NeedsGroupOpacityLayer` asks it of a `g`, `a`, `switch`, `symbol` instance, nested `svg`, and `use` instance that has
two or more children that render (a container with one passes the opacity to it, which is identical, and that child
decides for itself), and `NeedsOpacityLayer` of a shape with at least two of a fill, a stroke (a `line` has no fill),
and placed markers, and of a text of several runs or with a fill and a stroke. A layer for the opacity alone is limited
to the surface (`ClampRegionToSurface`); a declined charge, or a region that cannot be established, paints directly with
the opacity folded into each paint, as the effects pipeline does for any effect. The markers of a `line`, `polyline`,
`polygon`, or `path` are part of its painting: `RenderShapeAndMarkers` paints the fill, the stroke, and the markers in
the order of `paint-order` onto the surface of the pipeline's buffer, so the opacity, clip, mask, and filter of the
element apply to the markers too, and the painted bounds of the buffer include the content of the markers.

##### Patterns

`RenderPatternFill` resolves the content node (the pattern itself when it has child elements, else the first node on its
`href` chain that has; a title or description counts, a cycle is an `InvalidDataException`; cached per pattern),
converts the outline being painted to a pixel region, resolves the effective attributes of the pattern
(`ResolvePatternAttributes`: each of `x`, `y`, `width`, `height`, `patternUnits`, `patternContentUnits`,
`patternTransform`, `viewBox`, and `preserveAspectRatio` that the referenced pattern does not specify comes from the
first pattern on its `href` chain that specifies it; a template that is not a pattern, or a pattern met twice, ends the
chain), reads the tile with the same percentage rules as a gradient,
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
shared `TryComputeMarkerInstanceTransform` (an omitted `preserveAspectRatio` is the specification default,
`xMidYMid meet`, so the content is fitted like any other viewBox), starts the content cascade from the marker element
(the content takes the opacity of the shape that is not applied by a layer yet), and draws the children directly when
`overflow` is `visible` or `auto` (or `initial`) or when the content bounds fit the viewport (measured once per marker
and viewport size), else through the shared clip plan: a layer covering the viewport, the antialiased viewport coverage,
and a composite.

##### Images

`RenderImage` resolves `x`, `y`, `width`, and `height` (an absent size is 0), draws nothing for a placement that is not
positive and finite or a transform that is not finite, resolves the effects region with the placement standing for the
box and the painted bounds, classifies the reference (a data URI is decoded here, a reference that is neither a data
URI nor a fragment goes to the host's resolver when there is one, anything else draws nothing), charges the effects
formula plus the payload length or the requested pixels and the fixed resolver overhead before decoding or calling,
fits the picture per `preserveAspectRatio`, samples it into the region buffer with the shared resampler (nearest
neighbor for `pixelated`, `crisp-edges`, and `optimizeSpeed`), and applies the effects.

##### Fonts and font-relative lengths

The font properties are handed to the shared helpers as text, the form the shared helpers read (a length is written back
from its literal): `ResolveFontSize` (keywords, `larger`, `smaller`, percentages, expressions),
`ResolveComputedLineHeight`, and `ResolveTextSpacing`. The family list is formatted back to the text the shared font
resolution splits; a relative `font-weight` (`bolder`, `lighter`) is computed from the weight of the parent by the table
of CSS Fonts 4 (`ComputeFontWeight`: bolder is 400 below 350, 700 below 550, 900 below 900, else unchanged; lighter is
100 below 550 (a weight below 100 stays), 400 below 750, else 700) and a number keeps its integer part, and `oblique` is
`italic`, as there; `text-anchor` ignores `inherit` and `initial`. The metrics behind `ex` and `ch` are created once per
font and measured on first use, the root's font size and line height are the `rem` and `rlh` basis, and the root's own
`width` and `height` resolve against a root-size state whose font size and line height are probed with two viewport
sizes (one that depends on the viewport is NaN). The reader expands the `font` shorthand (attribute and style) into the
longhands. `FontEnvironment` holds the caller's faces and the default resolver and resolves through the shared
`ResolveFontCore`, which hands the computed weight (an integer from 1 to 1000) and the style to the default resolver of
DemaConsulting.Fonts, so a family with more than two weights (Montserrat) draws the face of the weight, and the face of
the nearest weight by the CSS rule when it has none.

##### Text

`RenderText` counts the characters (the characters of a dropped element inside the text included), charges them to the
geometry budget, lays the text out, and paints it. The layout collects the characters and the content elements with the
shared white-space processing (collapsing, `xml:space` from the text and its ancestors), reads the baseline shift and
the position lists (strict for `x` and `y`, tolerant for `dx` and `dy`) of each element, reports what is not drawn, and
places the runs with the shared `PlaceTextRunsCore` (chunks, anchoring, spacing, the font of each run, the glyph
outlines). One run of the text itself paints as a plain shape; several runs paint one by one with the whole text as the
box of their paint servers. A text in a `clipPath` clips with the union of its runs. A `textPath` is not drawn and is
reported with the same message (issue #267).

##### Unsupported-text reports

The shared collector records, per code, the first element, the distinct elements, and up to 16 features. The model
reports `textPath`, an element dropped inside the text, `rotate`, `textLength`, a vertical writing mode,
`direction: rtl`, `dominant-baseline`, `alignment-baseline`, `text-decoration`, `baseline-shift` it cannot use, a
negative font size, a glyph no font has, coordinates beyond the supported range, and the skipped content listed under
*RenderNode*. The properties of the ancestors of the text are read from the parent map. An element the reader dropped
(a `foreignObject`, an unknown element, an element inside text) is not in the model, so its text is not reported here;
the reader's finding on the document's diagnostics is the record of it.

##### Filters

`EvaluateFilterChain` builds the shared `FilterChain` (primitive units, the transform, the scales), and for each
primitive resolves its default subregion (the union of its inputs' subregions, or the whole region for a generator),
reads a declared subregion in the primitive units, resolves its input by name (previous result, `SourceGraphic`,
`SourceAlpha`, a named result, else the source graphic), applies it with the shared plain-value primitive, and finishes
it with the shared `FinishPrimitive` (the surfaces it allocated are recorded, an explicit subregion clips a copy, the
result is stored by name). The region of a filter is laid out on the object bounding box (fractions or percentages,
anything else taking the initial value) or in user space; the work formula and the per-filter guard are the element
renderer's, so the surfaces are charged before they are allocated, and `feImage` charges the region before it renders a
referenced element. A convolution order or a turbulence octave count out of range is an `InvalidDataException` at the
count of the primitives, as there. The flood, lighting, and drop shadow colors are read from the style of the primitive.

##### Position bindings

When any element carries a binding, the document is laid out without painting (the state and transform of every element
painted in place), each binding is checked (the supported attribute and element, the value, the image, both ends painted
directly and not referenced, a single text position, an external image, a resolver that reports positions), each image
is loaded once through the resolver for the union of its selectors and kept for the painter, and each selector is
matched by the shared `MatchBindingPoint`. A resolved binding records a copy of the element with the rounded coordinates
(read back from their three-decimal text), which the walk and the
pre-pass use in its place; every binding is reported through the handler with the shared report builder. The bindings
are read from the side table of the document; a binding's element index is the 0-based index of the node in the model's
document order (the root is 0), and its attribute prefix is always `cn`.

##### Nested svg

`RenderNestedSvg` draws a nested `svg` in the viewport it establishes. `TryResolveNestedViewport` resolves the `x` and
`y` (default 0) and the `width` and `height`: the `width` and `height` of the `use` that instantiates the element
(carried by `Scope.UseViewport` for exactly that one walk, as the symbol instance is) win over the element's own, and a
size that is absent, `auto`, or negative is 100% of the parent viewport (`ResolveViewportSize`, shared with the symbol
instance); a zero size, a `viewBox` fit that is not finite, or a transform that is not finite draws nothing. The
`viewBox` is fitted with `ComputePreserveAspectRatioFit` into the viewport, and the state of the content
(`NestedContentState`) carries the size of the `viewBox`, or else of the viewport, as the viewport that percentages
resolve against; the `vw` and `vh` bases stay the root's. The content transform is `fit * translate(x, y) * transform`,
where `transform` (read by the binder for the element, SVG 2) already includes the element's own `transform`.

`DrawNestedContent` draws the children clipped to the viewport the way a symbol instance is: directly when
`MarkerClipsToViewport` says `overflow` does not clip (`visible` and `auto`; `hidden` is the user-agent value of an
inner `svg`, `scroll` clips, `inherit` takes the computed value of the parent) or when the painted bounds of the
content, measured once per element and viewport size, lie inside the viewport; otherwise into a layer that covers the
viewport, which is cut to the antialiased viewport rectangle and composited (`PlanMarkerClip`, `AllocateMarkerLayer`,
`FinishClippedMarker`, charged to the effects budget; a viewport that cannot be represented draws the content unclipped,
one off the surface draws nothing). The `opacity` of the element makes a layer of its own when its content has two or
more children that render (`NeedsGroupOpacityLayer`), as the one of a group does; a `clip-path`, `mask`, or `filter` of
the element goes through `RenderGroupWithEffects` with a `GroupFrame`, which draws the content through
`DrawNestedContent` inside the effects buffer (the viewport clip is part of what the element paints, so a filter blurs
the clipped content) and limits the painted box of the region to the viewport; the effects are laid out in the user
space of the content (Chromium). The bounds pre-pass measures the element through `ComputeNestedSvgBounds`: the bounds
of its children in the frame of the caller, limited to the viewport when it clips. A nested `svg` is not entered by the
position-binding layout, so a binding on an element inside it is reported unsupported. The element counts as one node of
the element budgets and its children as one level deeper, so nested viewports and a `use` fan-out through them are
bounded by the same ceilings as groups.

##### Visibility and paint order

`ModelState.Visible` is the inherited `visibility` (`hidden` and `collapse` are false) and `ModelState.PaintOrder` the
inherited `paint-order`, both taken by `ApplyStyle` like any inherited property (`inherit`, `unset`, and an unspecified
value inherit, `initial` gives visible and `normal`). `RenderShape` paints nothing for a state that is not visible and
paints the stroke before the fill when `paint-order` lists it first, so a text run (each run has the state of its
`tspan`) is hidden and ordered on its own. A shape is still built before the check, so its geometry is validated and
charged; `RenderShapeNode` then returns without painting fills, strokes, markers, or a hint for a hidden shape, and
`RenderShapeWithEffects` returns before it allocates an effects buffer for a hidden shape or a text whose runs are all
hidden, and `RenderImage` after its placement is validated. The bounds pre-pass does not look at `visibility`, so a
hidden element stays in the bounding boxes of its group. `ApplyClipPath` adds nothing for a hidden child (a shape's
outline is built and discarded, a text contributes its visible runs), and the marker content, the pattern, and the mask
inherit the `visibility` of their own ancestors through `ContentState`. `RenderShapeAndMarkers` orders the markers: for
a shape with markers the fill and the stroke are one `RenderShapeWithEffects` call, put after or before `RenderMarkers`,
or, when the markers go between the two, two calls (one with the stroke paint `none`, one with the fill `none`) around
it.

##### Unit-bearing lengths

A length with a unit is converted in double precision by the shared `SvgCodec` resolver. The model stores the number as
a `float` (the type of the canvas pipeline), which can round a valid literal near the 1,000,000 user unit magnitude
limit over it (`10416.6666in` is 999,999.9936 px, but its float is `10416.667in`), so the renderer widens the float
through its shortest round-trip text, which is the literal itself whenever it has at most seven significant digits,
converts and compares against the limit in `double`, and narrows once. There is no second number on the model for the
original literal, so a literal of more than seven significant digits that lies within one float step of the limit can
be refused.

#### Error Handling

`InvalidDataException` for: a deferred fault reached by the walk; a length that is not finite or beyond the magnitude
bound; a viewport whose fit is not finite; a gradient template cycle; and each budget (with the messages of `SvgCodec`).
A tolerated condition never throws: a dangling reference, an empty shape, an overflowing composed transform, a stroke
that cannot be sized, geometry beyond the magnitude bound, a region that cannot be sized, and a declined effects budget
skip or simplify only the affected shape. `ArgumentNullException` for a null document and `ArgumentOutOfRangeException`
for an unusable surface size. The host's resolver is called for an `image`, an `feImage` data URI is decoded here, and a
bound image goes to the resolver once as described above (an exception of the resolver propagates, a `FormatException`
wrapped); the hint, unsupported-feature, and binding handlers are the only other handlers invoked.

#### Dependencies

`Model` (nodes, styles, `SvgDocument.Find` and `Resolve`), the internal helpers of `SvgCodec` (see the subsystem
design), and the core `Canvas`, `Geometry`, `Drawing`, `Fonts`, `Positions`, and `ImageSources` subsystems.

#### Callers

`SvgDocument.Render` and `SvgDocument.RenderOnto` (the public entry points), `SvgCodec` (every load, through the same
`RenderOnto` path), and the tests.

#### Thread Safety

Stateless; every render owns its context. Safe for concurrent renders of the same immutable document.
