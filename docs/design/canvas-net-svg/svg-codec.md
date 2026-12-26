## SvgCodec

![CanvasNetSvg Structure](CanvasNetSvgView.svg)

`SvgCodec` is distributed as the separate `DemaConsulting.CanvasNet.Svg` NuGet package (namespace
`DemaConsulting.CanvasNet.Svg`), which references the core `DemaConsulting.CanvasNet` package.

The `SvgCodec` class is the public face of the `CanvasNetSvg` system, over the typed model, its reader and writer,
and the one model renderer (see *CanvasNetSvg System Design*, `../canvas-net-svg.md`) - unlike the five
units of the `CanvasNet` system's `Codecs` subsystem, whose dependencies are limited to
`Canvas.Surface`, `SvgCodec`'s dependencies extend to `CanvasNet`'s `Geometry`, `Drawing`, and
`Fonts` subsystems as well (the `Fonts` dependency includes the internal `Fonts.FontChain` and the
`FontResolver` of the `DemaConsulting.Fonts` package, used to
resolve a `text` element's font when the caller registers none - see the Dependencies section of
*CanvasNetSvg System Design*,
`../canvas-net-svg.md`). It provides hand-rolled, decode/
rasterize-only support for a common real-world subset of SVG (Scalable Vector Graphics)
documents, rendering them directly into a `Surface` pixel buffer. Unlike `BmpCodec`, `PngCodec`,
`TiffCodec`, and `JpegCodec`, `SvgCodec` has no `Save` method: an SVG document is XML markup, not
pixel data, so there is no meaningful inverse operation that would turn an arbitrary `Surface`
back into equivalent vector markup.

### Purpose

`SvgCodec` lets callers rasterize an SVG document (from a stream or a file path) into a `Surface`
of a caller-requested pixel size, and lets callers inspect a document's intrinsic size and
channel layout via `GetInfo` without rasterizing it. The document is read by `SvgReader` (a hardened, budgeted
`XmlReader` from the core `SafeXml`, with no `XElement` tree) into the typed model, and `SvgModelRenderer` renders the
model: the one render path of the library, with no third-party SVG or XML package. `SvgCodec` is a `static` class, for
the same reason as the other codecs: rasterizing an SVG document has no instance state to carry, and it is a thin
facade whose public signatures did not change.

**Implementation note.** The unit also owns the internal `SvgRenderSupport` helpers
(`ModelRenderer/SvgRenderSupport.*.cs`): the code that takes plain values and is shared by the model renderer (the
length and font-size resolvers, the shape outlines, the stroke outliner, the marker, pattern, image, text, and filter
code, and the budgets). The rest of this document states the rules the library implements. Several paragraphs were
written when rendering walked an `XElement` tree and name the helper in which a rule lived (`RenderElement`,
`ResolveStyledValue`, `BuildIdIndex`, `ParseGeometryCoordinate`, `RenderContext`, `LoadRootElement`, and the like); the
names identify the rule, and the rule now lives in the reader (`SvgReader`, `SvgBinder`, `SvgCssCascade`,
`SvgValueParser`) or the model renderer (`SvgModelRenderer`): the element walk is `SvgModelRenderer.RenderNode`, the
cascade is resolved at load by the reader, the id index is `SvgDocument.Find`, and the render context is the renderer's
`Context`.

#### In-scope subset

- Root `svg` sizing: `viewBox`/`width`/`height` resolve the document's intrinsic user-space
  origin/size, fit into the caller-requested raster via an optional `preserveAspectRatio`
  (`[defer] <align> [<meetOrSlice>]` - all 10 aligns and both `meet`/`slice`; `defer` is parsed
and ignored - it only ever has an observable effect for a browser negotiating a *separately
fetched, cacheable* external image resource's own `preserveAspectRatio` against an embedding
`<img>`/CSS reference, a negotiation this codec has no equivalent for even now that `<image>`
is partially supported, since its own supported `data:` URI case is neither separately fetched
nor cacheable) - see *ViewBox Fitting Policy* below
- Shapes: `rect` (including `rx`/`ry` rounded corners - an unspecified or `auto` radius takes the
  other axis's value, each radius clamps to half the corresponding side, and the outline runs
  top edge, top-right arc, right edge, bottom-right arc, bottom edge, bottom-left arc, left
  edge, top-left arc, with every arc ending where its neighboring straight edge begins),
  `circle`, `ellipse`, `line`, `polyline`,
  `polygon`, and `path` (the full `d` mini-language: `M`/`m`, `L`/`l`, `H`/`h`, `V`/`v`, `C`/`c`,
  `S`/`s`, `Q`/`q`, `T`/`t`, `A`/`a`, `Z`/`z`, in both absolute and relative forms; as in SVG,
  a drawing command after `Z`/`z` without a moveto starts a new subpath at the closed subpath's
  start point - `PathDataParser` issues that implicit moveto to the builder, relative coordinates
  measure from that point, and a `Z` directly after another `Z` is a no-op)
- Grouping: `g`, with presentation-attribute inheritance (parent cascades to child, a child may
  override) and nested `transform` composition
- Transforms: `translate`, `scale`, `rotate`, `skewX`, `skewY`, `matrix`, and a
  space/comma-separated list of these, composed so the rightmost-listed function applies to a
  point first
- Presentation attributes: `fill` (a CSS color - see the shared color grammar below - `none`, or
  `url(#id)`), `fill-opacity`, `fill-rule` (`nonzero`/`evenodd`), `stroke` (same color forms),
  `stroke-width`, `stroke-opacity`, `stroke-linecap`, `stroke-linejoin`, `stroke-miterlimit`,
  `stroke-dasharray`, `stroke-dashoffset`, and `opacity`
- Lengths and fonts: every `<length>` accepts a CSS unit (`px`, `pt`, `pc`, `in`, `cm`, `mm`, `Q`,
  `em`, `ex`, `ch`, `rem`, `lh`, `rlh`, `vw`, `vh`, `vmin`, `vmax`), a percentage, or `calc()`/
  `min()`/`max()`/`clamp()`; `font-size` takes lengths, keywords (`xx-small` to `xxx-large`,
  `larger`, `smaller`) and the CSS-wide keywords from an attribute, an inline style, a stylesheet
  rule or the `font` shorthand; the `x`/`y`/`dx`/`dy` lists of `text` and `tspan` place each
  character - see *Length Units and font-size* and *Text Layout* below
- Colors: every color value (`fill`, `stroke`, `stop-color`, `flood-color`, `lighting-color`) is parsed by
  the core `Canvas.CssColor` unit: the 148 CSS color names and `transparent`, `#rgb`/`#rgba`/`#rrggbb`/
  `#rrggbbaa`, `rgb()`/`rgba()` and `hsl()`/`hsla()` in comma or space-and-slash syntax, with fractional
  channels rounded half away from zero (an opacity applied to a color's alpha rounds the same way); an
  unrecognized color is tolerated as no paint
- Gradients: `linearGradient`/`radialGradient` under `defs`, with `stop` children,
  `gradientUnits` (`objectBoundingBox`/`userSpaceOnUse`), `gradientTransform`, `spreadMethod`
  (`pad`/`reflect`/`repeat`), and a bounded, cycle-checked `href`/`xlink:href` template
  inheritance chain for color stops
- `use`, referencing any element by id via `href`/`xlink:href`, with `x`/`y` translation (each
  accepting a trailing `%`, resolved against the current viewport - see *Percentage-Based
  Geometry Resolution* below), and, when the referenced element is a `symbol` with its own
  `viewBox`, a `preserveAspectRatio`-driven fit of that `viewBox` into the `use`/`symbol`
  element's resolved `width`/`height` (see *ViewBox Fitting Policy* below)
- `marker`, referenced from `line`/`polyline`/`polygon`/`path` via the `marker-start`/
  `marker-mid`/`marker-end` presentation attributes (`url(#id)`), with `markerWidth`/
  `markerHeight`, `refX`/`refY`, `markerUnits` (`strokeWidth`/`userSpaceOnUse`), `orient`
  (`auto`/`auto-start-reverse`/a fixed angle in degrees), an optional `viewBox`, and an optional
  explicit `preserveAspectRatio` (see *ViewBox Fitting Policy* below)
- `filter`, referenced from any renderable shape or `text` element, or from a `g`/`symbol`
  reference/`use` element (applied to the whole referenced subtree as a single unit), via the
  `filter` presentation attribute (`url(#id)`), with `x`/`y`/`width`/`height` filter-region
  attributes (objectBoundingBox units) and `feBlend`, `feColorMatrix` (all types),
  `feComponentTransfer`, `feComposite`, `feConvolveMatrix`, `feDiffuseLighting`,
  `feDisplacementMap`, `feDropShadow`, `feFlood`, `feGaussianBlur`, `feImage`, `feMerge`,
  `feMorphology`, `feOffset`, `feSpecularLighting`, `feTile`, and `feTurbulence` primitive
  children
- `clipPath`, referenced from any renderable shape/text/`g`/`symbol`/`use` element via the
  `clip-path` presentation attribute (`url(#id)`), hard-clipping that element's own content to
  the union of the `clipPath` element's own direct `rect`/`circle`/`ellipse`/`polyline`/
  `polygon`/`path`/`text` children, honoring `clipPathUnits`
  (`userSpaceOnUse`/`objectBoundingBox`) and each child's own `clip-rule` - see *Clipping and
  Masking* below
- `mask`, referenced from any renderable shape/text/`g`/`symbol`/`use` element via the `mask`
  presentation attribute (`url(#id)`), attenuating that element's own alpha by the referenced
  `mask` element's own rendered content, evaluated as a luminance mask (the SVG-specification
  default), honoring `maskUnits`/`x`/`y`/`width`/`height` (the mask's own region box) and
  `maskContentUnits` (the mask content's own coordinate system) as independent attributes - see
  *Clipping and Masking* below
- `pattern`, referenced from any renderable shape/text element's own `fill`/`stroke`
  presentation attribute (`url(#id)`) as a tiled paint server, honoring `patternUnits`/
  `patternContentUnits` (`objectBoundingBox`/`userSpaceOnUse`, resolved as two independent
  attributes exactly as `clipPathUnits`/`maskContentUnits` already are), `patternTransform`, an
  optional `viewBox`/`preserveAspectRatio` pair, and a bounded, cycle-checked `href`/
  `xlink:href` template-inheritance chain for tile content - see *Pattern Paint-Server* below
- `image`, whose `href`/`xlink:href` is a base64-encoded `data:` URI with a supported raster MIME
  type (`image/png`, `image/jpeg`, `image/bmp`, `image/tiff`, or `image/gif`), decoded through
  that format's own existing codec and drawn into the element's own `x`/`y`/`width`/`height`
  placement rect, fitted per an optional `preserveAspectRatio` (see *ViewBox Fitting Policy*
  below) - integrated with the same `clip-path`/`mask`/`filter`/opacity effects pipeline every
  other renderable element already uses - see *Image* below
- `text`, with `x`/`y`, `font-family`, `font-size`, `fill`, `text-anchor`
  (`start`/`middle`/`end`), and `font-weight`/`font-style`, rendered through a caller-supplied
  dictionary of per-family `SvgFontFace` lists (or, via the legacy single-font-per-family
  overload, a plain `TrueTypeFont` dictionary) and, for any family the caller did not register,
  through installed fonts, the Liberation fonts of the standard `DemaConsulting.Fonts` chain for the generic families,
  and a Liberation Sans last resort (see *Text* below); `tspan` and `a` inside a `text` are drawn as runs
  in their own cascaded style, placed by `x`/`y`/`dx`/`dy` lists and `baseline-shift`, with text
  chunks anchored by `text-anchor` and white space collapsed as browsers do (see *Text Layout* below)
- `a`, drawn like a group, and `switch`, which draws its first direct child that does not need
  `foreignObject` (so a draw.io label draws its `text` fallback)

#### Out-of-scope subset (tolerated, skipped)

`animate`/other SMIL animation elements and `foreignObject` are both well-formed SVG constructs this codec does not
implement. Encountering one of these does not fail the whole document: `SvgCodec` skips just that element (and, for a
container element, everything nested inside it) and continues walking the rest of the tree; text inside it is reported
(see *Unsupported-Feature Reports* below). This is a deliberate, tolerant-parsing policy distinct from the codec's
malformed-input rejection policy (see *Error Handling* below) — a document using an out-of-scope construct is not itself
invalid SVG, only partially outside this codec's supported feature set. Within a `style` element's own CSS engine (see
*CSS `<style>` Element and Selector-Based Styling* below), sibling (`+`/`~`) combinators, pseudo-classes, at-rules other
than `@media`, and `!important` are explicitly out of scope - see that section for the per-construct rationale and
failure-mode. Within the supported `marker` feature itself, `markerContentUnits` (a rarely-used SVG 2 attribute) is
explicitly out of scope; marker content is clipped to its `markerWidth`/`markerHeight` viewport per `overflow` (see
*Marker viewport clipping* below). Within the supported `filter` feature itself, `primitiveUnits` and primitive
subregions are drawn as specified (see *Primitive units and subregions*), while a `filter` on a shape's own `marker`
content (has no effect - `marker` content is never recursed into by the ordinary element walk, so a group-level filter
on a `<g>` inside a `marker` is never reached) is explicitly out of scope. Encountering a genuinely unrecognized `fe*`
primitive name (any type this codec does not recognize by name) tolerantly passes through its resolved input rather than
rejecting or skipping the whole filter. `feImage` is now supported in both its raster-href and element-reference forms;
because the element-reference form can recurse back into the ordinary element walk, filter evaluation now reuses the
existing `MaxUseDepth` guard that already bounds `use`/marker reference depth, declining the nested render once that
limit is reached. Within the supported `text` feature itself, the `font-weight` relative keywords `bolder`/`lighter`
resolve against the inherited weight by the table of CSS Fonts Level 4 (bolder: 400 below 350, 700 up to 549, 900 up to
899, unchanged from 900; lighter: 100 below 550, 400 up to 749, 700 from 750; computed by the typed cascade of the model
renderer), the face of a default family is chosen by the weight itself (the nearest weight by the CSS rule when the
family lacks it; see *Default font resolution*), and the `font-style` keyword `oblique` is folded into the same
`SvgFontStyle.Italic` value as `italic` rather than being distinguished as a third style (see `SvgFontStyle`'s remarks
in the source for the rationale). Within the supported `clipPath`/`mask` features themselves, the following are
explicitly out of scope (see *Clipping and Masking* below for the full rationale behind each): a nested
`clip-path`/`mask`/`filter` applied to a `clipPath` element's own children (clip children are rasterized directly, not
walked through the ordinary element-rendering recursion that resolves those attributes elsewhere); a `clip-path`/`mask`/
`filter` attribute placed on the `clipPath`/`mask` element itself (both are `NonRenderingElements` never reached by the
top-down walk, so any such attribute is inert); `<use>`/`<g>`/`<line>` children of a `clipPath` (only
`rect`/`circle`/`ellipse`/`polyline`/`polygon`/`path`/`text` clip children are supported - `<line>` is excluded because
a zero-area centerline contributes nothing to a union clip, matching the SVG specification);
`mask-type`/`mask-mode: alpha` (only luminance mask semantics are implemented; an alpha-mode request tolerantly falls
back to luminance); and a `clipPath`/`mask` `href`/`xlink:href` template-inheritance chain (mirroring the gradient
chain-walk pattern) - an empty `clipPath`/`mask` with only an `href` resolves to "no children." Within the supported
`pattern` feature itself, the following are explicitly out of scope (see *Pattern Paint-Server* below for the full
rationale behind each): `href`/`xlink:href` inheritance of a pattern's own
`x`/`y`/`width`/`height`/`patternUnits`/`patternContentUnits`/ `patternTransform`/`viewBox`/`preserveAspectRatio`
geometry attributes (only tile *content* is inherited through the chain, mirroring the gradient `href` chain's identical
"geometry is never inherited, only stops/content are" simplification); a rendered tile-buffer cache (every pattern
fill/stroke re-renders its own tile from scratch, since a tile's own pixel size depends on the referencing shape's own
bounding box, not only the `pattern` element itself); a dedicated pattern-reference cycle-depth counter (a
pattern-content cycle is instead caught for free by the pre-existing `MaxElementDepth` guard, mirroring `mask`'s
identical reliance); and per-element control of tile resampling beyond the automatic magnified/minified smoothing
described below. Within the supported `image` feature itself, the following are explicitly out of scope (see *Image*
below for the full rationale behind each): an `href`/`xlink:href` that is not a base64-encoded `data:` URI - an external
file path or URL is tolerantly rendered as nothing unless the caller opts in with `SvgLoadOptions.ImageResolver` (an
`IImageResolver`; see *Image Resolver* below): the codec itself never opens a file or the network, since a base path
inferred from the document would be an arbitrary-file-read vector, and what a resolver may reach is the caller's
decision; a `data:image/svg+xml` payload (a nested SVG document, whether base64-encoded or not) - tolerantly rendered as
nothing, for the same recursive-parsing-complexity reasoning that already excludes `feImage`'s own referenced-element
case (an external `.svg` reference can be embedded only through a resolver); an external `feImage` `href`, which never
uses the resolver; auto-sizing from the decoded raster's own intrinsic dimensions when `width`/`height` are absent (both
default to `0`, rendering nothing, rather than inferring a size from the decoded content); and `image-rendering` values
other than the recognized keywords (`auto`, `optimizeQuality`, `smooth` and `high-quality` select smooth sampling;
`pixelated`, `crisp-edges` and `optimizeSpeed` select nearest-neighbor sampling), which are ignored.

A percentage value on a shape/text geometry attribute (`x`, `y`, `width`, `height`, `rx`, `ry`,
`cx`, `cy`, `r`, `x1`/`y1`/`x2`/`y2`, `font-size`, `stroke-width`, `stroke-dasharray`,
`stroke-dashoffset`, `use`'s `x`/`y`/`width`/`height`, and `text`'s `x`/`y`) is now a supported
new capability, resolved against the current viewport (see *Percentage-Based Geometry
Resolution* below) rather than rejected. `stroke-miterlimit` is the sole documented exception -
a unitless ratio, not a length, so a trailing `%` there continues to be treated as an
unparseable/unrecognized value and tolerantly falls back to the inherited miter limit (see
*Error Handling* below), matching this codec's existing tolerant handling of a malformed
`stroke-miterlimit`.

### Percentage-Based Geometry Resolution

Every geometry attribute listed above resolves a trailing `%` through one shared,
centralized choke point (`ParseGeometryCoordinate`, reached via `GetFloatAttribute`/
`GetOptionalFloat`) rather than each call site parsing percentages independently, so the
existing finite/magnitude guards each of those methods already apply still run **after**
percentage resolution rather than being bypassed for the percentage case. Percentage resolution
uses one of three bases, chosen per attribute by its own geometric axis:

- **Horizontal** (`x`, `width`, `cx`, `x1`/`x2`, `use`'s `x`/`width`, `text`'s `x`) - the current
  viewport's width
- **Vertical** (`y`, `height`, `cy`, `y1`/`y2`, `use`'s `y`/`height`, `text`'s `y`) - the current
  viewport's height
- **Diagonal/axis-agnostic** (`r`, `stroke-width`, `stroke-dasharray`, `font-size`'s basis is a
  further special case below) - `sqrt(viewportWidth^2 + viewportHeight^2) / sqrt(2)`, the SVG
  specification's defined basis for a length with no natural single axis

`font-size`'s percentage is a further special case, resolving against the **parent element's own
already-cascaded `font-size`** (the CSS/SVG-defined basis for a font-relative percentage), not
any viewport dimension. The "current viewport" a horizontal/vertical/diagonal percentage resolves
against is the nearest enclosing element that establishes one (the root `svg`, or a `symbol`
referenced via `use` with its own `viewBox`) - threaded through the existing per-element cascading
`RenderState` record (as two new `ViewportWidth`/`ViewportHeight` fields) rather than a second,
parallel mechanism. A `marker` element establishes no viewport of its own for this purpose: its
content cascade inherits `ViewportWidth`/`ViewportHeight` from the shape it decorates, so a
percentage inside marker content resolves against the referencing shape's own viewport.

**Gradient, pattern and mask-region coordinates.** These attributes (`x1`/`y1`/`x2`/`y2`/`cx`/`cy`/
`r`/`fx`/`fy`/`fr` on a gradient, `x`/`y`/`width`/`height` on a pattern or a mask region) resolve a
percentage through the same `TryResolveLength` funnel as every other length, with an axis chosen by
the units mode (`GetPaintServerAxis`), so a plain `%` and a `%` inside `calc()` always agree (SVG 2,
*Paint Servers*). Under the default `objectBoundingBox` units the axis is `Fraction`: a `%` is a
fraction of 1 (basis 1), and, because the grammar of these attributes is `<number> | <percentage>`,
a math expression may resolve to either a number or a length/percentage. Under `userSpaceOnUse` the axis is the
attribute's own viewport axis - Horizontal for the `x` family and `width`, Vertical for the `y`
family and `height`, Diagonal for `r`/`fr` - exactly like the shape and text geometry attributes
above, and the viewport is the referencing element's current one. (`ParsePercentOrNumber`, which is
always basis 1 and has no state, remains only for opacity-like and fraction-only values such as a
stop `offset` and the filter primitive fractions.) A plain `%` under `userSpaceOnUse` was previously a
basis-1 fraction (and, for a mask region, a fraction of the shape's bounds), so this is an intended
behavior change; unit-bearing coordinates are handled by the same funnel (see *Length Units and
font-size* below). The percentage **initial values** of an omitted attribute use the same basis
(`GetPaintServerDefault`): `x2` is `100%`, and `cx`, `cy` and `r` are `50%`, so under
`userSpaceOnUse` an omitted `x2` is the viewport width and an omitted `cx`/`cy`/`r` is half the
viewport width, height and diagonal basis, exactly like the explicit percentage (SVG 2, *Paint
Servers*); under `objectBoundingBox` the basis is 1 and they stay `1` and `0.5`. `fx`/`fy` default
to the resolved `cx`/`cy`, `fr` to 0, and a pattern's omitted `x`, `y`, `width` and `height` stay
their initial value `0` (SVG 2: a zero `width`/`height` disables rendering) in either mode. This
is an intended behavior change: a `userSpaceOnUse` gradient that omits those attributes used to be
one user unit wide. A mask region's omitted `x`, `y`, `width` and `height` follow the same rule
(`ReadEffectRegionValue`): their initial values `-10%`, `-10%`, `120%` and `120%` are percentages in
both units modes (CSS Masking 1), so under `maskUnits="userSpaceOnUse"` they are `-10%`/`120%` of
the viewport width or height, not of the shape's bounds as before.

### Length Units and font-size

Specification references: SVG 2 *Units* (`coords.html#Units`: a unit-less number is in user units,
and a unit is converted at the CSS reference pixel); CSS Values and Units Level 4 *Distance
Units* (`#lengths`, with `#absolute-lengths`, `#font-relative-lengths`,
`#viewport-relative-lengths`) and *Mathematical Expressions* (`#calc-func`); CSS Fonts Level 4
`font-size` (`#font-size-prop`, `<absolute-size>`, `<relative-size>`) and `font` (`#font-prop`);
SVG 2 *Presentation attributes* (`styling.html#PresentationAttributes`).

**Root cause that motivated this section.** The strict length parser (`ParseCoordinate`) knew only
a number or a `%`, so `font-size="10px"` (the form Vega emits) failed with "invalid numeric data".
The only unit-aware site was the root `width`/`height` (`ParseLength`), which stripped the unit
without converting it, so a `1in` root reported 1 pixel.

**One resolver.** All length parsing now funnels through `TryResolveLength` (file
`SvgRenderSupport.Lengths.cs`), which never throws and returns the user-unit value or a failure with a
short reason. `ParseGeometryCoordinate` (strict), `ParseLength` (root size), the gradient/pattern/
mask-region readers, the dash-array reader, `font-size` and the text `dx`/`dy` all call it, so the
grammar, the unit conversions and the safety bounds exist once.

- **Grammar.** `<number>` (user units), `<number><unit>` with no whitespace between them, a
  `<percentage>`, or a math function. A unit identifier is at most four ASCII letters, matched
  case-insensitively; an `e` is an exponent only when digits follow, so `1e3` is a number while
  `1em`/`1ex` are a number plus a unit.
- **Absolute units** are converted in double precision and rounded to float once: `px` 1, `pt` 96/72,
  `pc` 16, `in` 96, `cm` 96/2.54, `mm` 96/25.4, `Q` 96/101.6. Bare numbers and percentages keep the
  original single-precision arithmetic, so every pre-existing unit-less document renders
  bit-identically; `1in`, `96px` and `2.54cm` resolve to the same float.
- **Font-relative units** read the element's own cascaded state: `em` is the font size (the
  **parent's** for the `font-size` property itself); `ex` and `ch` come from `FontRelativeMetrics`,
  a lazily measured per-font object shared down the cascade while the family, weight and style are
  unchanged (`ex` = height of the `x` glyph outline bounds divided by units-per-em, because the core
  font reader does not expose the OS/2 `sxHeight`; `ch` = advance of `0` divided by units-per-em;
  each falls back to 0.5 em when the glyph is missing or unusable, which CSS Values 4 permits);
  `rem` is `RenderState.RootFontSize`; `lh` and `rlh` come from the cascaded `LineHeight`/
  `RootLineHeight` (a number is a multiplier re-applied by each descendant's font size, a length or
  percentage is resolved at the declaring element, and `normal` is 1.2 em).
- **Viewport units** `vw`, `vh`, `vmin`, `vmax` are percentages of `RootViewportWidth`/
  `RootViewportHeight` - the root's viewBox-derived size in user units, the same basis a `%` uses at
  the root, never replaced by a `symbol` viewport. This differs from a browser only when the root
  `width`/`height` and the `viewBox` disagree.
- **Math functions.** `LengthMathEvaluator` is a recursive-descent evaluator for `calc()` (`+ - * /`,
  parentheses, nested `calc()`), `min()`, `max()` and `clamp()`. Terms are numbers or lengths (a
  percentage is a length, resolved eagerly against the call site's axis, so `calc(100% - 2em)`
  works). `+`/`-` need matching kinds and surrounding whitespace, `*` needs a number operand, `/`
  needs a non-zero number divisor. Input length (1024 characters) and nesting depth (16) are
  bounded and the result must be finite and within `MaxCoordinateMagnitude`.
- **Result type.** The evaluator reports whether the result is a length (`TryEvaluate(out result,
  out isLength)`), and `TryResolveLengthCore` keeps that type (CSS Values 4 *Type Checking*:
  numbers never become lengths inside a math function, so `width: calc(0 + 5px)` and
  `calc(10% + 1)` are invalid). A math result that is a **number** is accepted wherever SVG 2
  allows a `<number>`, and is then user units, exactly like a literal unitless number
  (`allowNumberResult` defaults to `true` on `TryResolveLength`). Two SVG 2 rules make that
  everywhere the codec reads a length except one: (1) the property grammar of `stroke-width`,
  `stroke-dasharray` entries and `stroke-dashoffset` is `<length-percentage> | <number>` (SVG 2
  *Painting*, "A `<number>` value represents a value in user units"); (2) SVG 2 *Types* section 4.2
  "Attribute syntax" says a presentation attribute parsed from a CSS value-definition grammar
  replaces `<length>` with `[ <length> | <number> ]` and `<length-percentage>` with
  `[ <length-percentage> | <number> ]`, which covers every geometry attribute (the codec reads all
  geometry, text `x`/`y`/`dx`/`dy`, marker size and reference point, gradient/pattern/mask
  coordinates, the root `width`/`height` and the `font-size` attribute from presentation attributes
  only). A mixed expression (`calc(1 + 1px)`, `calc(10% + 1)`, `calc(1px * 1px)`, `min(1, 1px)`)
  is always invalid: class S throws `InvalidDataException`, class T treats it as absent and class F
  ignores it. The **one** length-percentage-only grammar left is a CSS-declared `font-size` (inline
  style, stylesheet rule, `font` shorthand, and the `font` attribute, which is a codec extension and
  not an SVG 2 presentation attribute): CSS Fonts 4 `font-size` is `<length-percentage [0,inf]>`
  with no `<number>`, so a number-typed math result there passes `allowNumberResult: false`
  (`ParseFontSizeValue(..., numberResultAllowed)`, `IsValidFontSizeSyntax`) and is ignored (class F),
  and `ReadRootFontSize` mirrors the source rule (it shares `ResolveFontSize` with the element
  cascade) so `GetInfo` and `Load` agree. A literal bare number
  in a CSS `font-size` longhand stays accepted (pre-existing leniency); the `font` shorthand is
  stricter (see *font shorthand* below). `line-height` is unchanged: a
  number-typed result is a multiplier via `TryResolveLengthOrNumber`. That the `font-size`
  *attribute* (a range-restricted `<length-percentage [0,inf]>`) is covered by the 4.2 rule is the
  one reading of the specification text that is likely rather than certain. This reverses the earlier
  decision that rejected number math wherever a length is required, which read only CSS Values 4 and
  not SVG 2 *Types* 4.2; it rests on the specification text alone, and browser behavior for a
  number-typed math function in an SVG attribute has not been verified. The optional CSS Values 4
  quirks-mode allowance is not what this rests on.

**Render-state additions.** `RenderState` gained `RootFontSize`, `RootViewportWidth/Height`,
`LineHeight`, `RootLineHeight` and `FontMetrics`. `ApplyPresentationAttributes` resolves the font
properties first (into an intermediate state) and then every other length against that state, so
`stroke-width="2em"` on an element that also sets `font-size` uses its own new size. The five places
that restart the presentation cascade (clip-path, mask, marker, pattern and feImage content) use
`RenderState.InitialWithin`, which keeps the viewport, root viewport, root font size and root line
height so `rem` and `vw` mean the same inside such content. The root element's own cascade is run
with `isRoot` so its own font size is the `rem` basis for the rest of its properties.

**Call sites by malformed-value class** (this table is the consistency contract; see also
*Error Handling*):

| Class | Call sites | Malformed value |
| --- | --- | --- |

| S, strict | rect/ellipse/circle/line/image/use/symbol/marker geometry (`x`, `y`, `width`, `height`, `rx`, `ry`, `cx`, `cy`, `r`, `x1`..`y2`, `refX`, `refY`, `markerWidth`, `markerHeight`), text `x`/`y`, `stroke-width`, `stroke-dashoffset`, each `stroke-dasharray` entry | `InvalidDataException` naming the attribute (never a raw `FormatException`) |
| T, tolerant | root `width`/`height`, gradient, pattern and mask-region coordinates | treated as absent; the default or fallback applies |
| F, font | `font-size`, `line-height`, `font-family`, `font-weight`, `font-style`, the `font` shorthand; text `dx`/`dy` | the declaration is dropped: the next lower source applies (inline style, then stylesheet, then the presentation attribute, then the `font` attribute), and the value is inherited only when none is valid (no offset for `dx`/`dy`) |

Not lengths, and unchanged: `viewBox`, `transform` arguments, path data, `points`,
`stroke-miterlimit`, filter primitive parameters, `stdDeviation`, and the filter region fractions. A primitive
subregion is a length under `primitiveUnits="userSpaceOnUse"` and a fraction under `objectBoundingBox` (see *Primitive
units and subregions*).

**Root width/height.** `ParseLength` resolves them with a throwaway state (`CreateRootSizeState`): a
percentage or a viewport unit resolves against NaN and so counts as absent, `ex`/`ch` use their
fallbacks, and `em`/`rem` use the root's own `font-size` from its CSS (inline `style`, then a
stylesheet rule, including the `font` shorthand), attribute or `font` attribute, else 16
(`ReadRootFontSize`). `lh`/`rlh` use the root's own `line-height` (`ReadRootLineHeight`) from its
CSS or `font` attribute, else `normal`, resolved with the root's own font size through the same
`ResolveComputedLineHeight` the element cascade uses. Both read the root's styling context
(`CssStylesheet.BuildElementContext`), so `RenderRoot` builds the stylesheet before it sizes the root,
and the root is sized with the font it is drawn with, as browsers do. CSS `width`/`height` are not
read: browsers ignore them for the natural size of an SVG image (Edge reports 300x150 for
`svg { width: 200px }` without attributes, and the attributes when present). A root `font-size` or
`line-height` that depends on the viewport (`5vw`, `20vw`) cannot size the viewport it depends on:
each is resolved against two very different probe viewports (`SmallProbeViewport`,
`LargeProbeViewport`), and one that differs is NaN, so a `width`/`height` that depends on it counts
as absent and the size falls back to the `viewBox` or 300x150 (decision D5; Edge gives such an image no
natural size). `Load` then resolves the viewport unit against that same size. `GetInfo` and `Load`
therefore agree. A number-typed math result
in the root `width`/`height` is user units (px), like a literal (SVG 2 *Types* 4.2; *Coordinates*
8.1); in the root's `font-size` it is accepted only from the `font-size` attribute, mirroring the
element cascade. Intended behavior changes:
`1in` now reports 96 (not 1), `210mm` 794, `10rem` 160; `12 px` (a space before the unit, invalid
CSS) is no longer accepted.

**font-size.** `ParseFontSizeValue` accepts the absolute keywords (browser table 9/10/13/16/18/24/ 32/48; the CSS Fonts
4 factors 3/5, 3/4, 8/9, 1, 6/5, 3/2, 2, 3 would give 9.6, 12, 14.22, 16, 19.2, 24, 32, 48 - the choice is one table,
`AbsoluteFontSizes`), `larger`/`smaller` (1.2 times and a fifth of the parent's), `inherit`/`unset` (parent), `initial`
(16), and any length, percentage or math function against the parent. An invalid value is dropped, so the next lower
source applies, else the size is inherited; `revert` is a valid declaration with no effect of its own, so it still masks
the lower sources and inherits. A zero or negative size still renders no text (existing behavior). `medium` is 16
regardless of the parent. A number-typed math result (`calc(5 + 5)`) is user units only when it comes from the
`font-size` presentation attribute; from an inline style, stylesheet rule, the `font` shorthand or the `font` attribute
it is ignored (class F), as described under *Result type*.

**Invalid font declarations never mask a lower source.** CSS drops a declaration whose value is invalid when it is
parsed, so the cascade never sees it (CSS Syntax 3; SVG 2 *Styling* 6.6 ranks presentation attributes below CSS). The
codec resolves each CSS property to one raw string, so this is done in two layers. (A) `ParseDeclarationBlock` - the
only producer of inline-style and stylesheet declarations - drops an invalid `font-size`, `font-family`, `font-weight`,
`font-style` or `line-height` (`IsValidFontLonghand`: a CSS-wide keyword is valid; `bolder`/`lighter` are valid weights,
whose value the typed cascade computes from the inherited weight; a family list needs at least one name; other
properties are never filtered), so `font-size: 20px; font-size: bad` keeps `20px` and an invalid higher-specificity rule
no longer hides a lower valid rule. (B) `ApplyPresentationAttributes` picks, per property, the first valid of CSS,
presentation attribute and `font` attribute (`ResolveFontSize` and `FirstValidFontValue`; the `font-size` attribute
alone allows a number-typed math result), which also covers a value that is only invalid against its parent.
`ReadRootFontSize` uses the same `ResolveFontSize`. Other properties (`fill`, `stroke-*`) still pick the highest raw
source before parsing, unchanged.

**font shorthand.** `ExpandFontShorthand` parses `[style || variant || weight || stretch]? size [/ line-height]? family`
and expands it into the longhands `font-style`, `font-weight`, `font-size`, `line-height` and `font-family`, omitted
components reset to `normal`. Each of the four optional components may appear at most once, in any order (`||`): a
repeated component (`bold bold`, `bold 700`, `italic oblique`, `condensed expanded`) drops the whole declaration, while
`normal` belongs to all four components and may fill any free slot, so it may repeat up to the number of unfilled slots
(`normal normal 12px F` is valid, five components are not). The size must carry a unit (a unitless non-zero number is
not a length, CSS Values 4; only `0` may be bare), so `font: 0.5 F` is invalid, and `font: 12 F` is invalid because the
`12` is read as the weight and leaves no size; the family list must contain at least one name. The expansion happens in
`ParseDeclarationBlock`, so inline styles and stylesheet rules see only longhands and the existing last-declaration-wins
and specificity rules apply unchanged; the `MaxCssDeclarationsPerRule` cap counts source declarations, not expansions. A
system-font keyword, a missing family or an invalid size drops the whole declaration (as does `revert`/`revert-layer`).
A CSS-wide keyword (`inherit`, `initial`, `unset`) as the whole value expands to that keyword for **every** longhand -
`font-style`, `font-weight`, `font-size`, `line-height` and `font-family` (CSS Fonts 4 and Values 4: the shorthand
resets all of its sub-properties) - and the keyword itself reaches the cascade. `ApplyPresentationAttributes` resolves
it through `ParseCssWideKeyword` (ASCII case-insensitive, whole unquoted value; `unset` and `revert` act as `inherit`
because every font property is inherited and the user-agent sheet sets none): `inherit` takes the parent's value and
`initial` the initial one (default family, weight 400, `normal`, 16, `normal` line height). The same handling applies to
the `font-family`, `font-weight` and `font-style` longhands, so `font-family: inherit` is no longer stored as a literal
family name (a quoted `"inherit"` still is a family name). The paint, stroke, marker, text-anchor and `image-rendering`
properties read through the same cascade (`Styled` in `ApplyPresentationAttributes`) treat `inherit`, `unset`, and
`revert` as having no value, so the parent's applies; before, `stroke-width: inherit` failed the load. `opacity`, which
is not inherited, takes the initial value 1 for `unset`, `revert`, and `initial`, and the parent's *own* opacity
(`RenderState.OwnOpacity`, not the accumulated one) for `inherit`. An embedding drawing relies on this to keep the style
sheets around a picture off its elements (`SvgPictureSplicer`). `oblique` may be followed by an angle:
`TryParseObliqueAngle` accepts `<number><unit>` (no space) with `deg`, `grad` (400 per turn), `rad` or `turn` (ASCII
case-insensitive, CSS Values 4 *Angle Units*) within `[-90deg, 90deg]` (CSS Fonts 4; a 1e-9 epsilon keeps `100grad` and
`0.25turn` exact), and a unitless number is rejected; the angle is consumed and ignored (the codec has no slant model),
and a bad or out-of-range angle falls through to the size slot, fails its syntax check and drops the shorthand. The same
validator backs `ParseFontStyle`, which now accepts only `normal`, `italic`, `oblique` or `oblique <angle>` (extra
tokens or a bad angle are an invalid declaration, ignored). `left`/`right` (CSS Fonts 4) are not added. The `font`
presentation attribute is expanded by `ExpandFontAttribute` as the lowest tier, below an explicit longhand attribute, an
inline style and a stylesheet rule. `font-variant` and `font-stretch` components are parsed and ignored.

**Text positions.** Every entry of the `x`/`y`/`dx`/`dy` lists of `text` and `tspan` accepts any
length, `em` and percentages included (Vega's `dy="0.71em"` is the canonical use of `em` in
generated SVG), resolved against its own element's font and the viewport; see *Text Layout*.
`textLength` and `rotate` remain unsupported and are reported; `letter-spacing` and `word-spacing` are laid out (see
*Text Layout*).

**Accepted simplifications.** `ex`/`ch`/`lh`/`em` in a gradient, pattern or mask-region coordinate
resolve against the referencing element's font rather than the paint server's own cascade; units are
converted (rather than rejected) under `objectBoundingBox`; the `vw`, `vh`, `vmin`, and `vmax` of a nested `svg`
are those of the root, as the units are relative to the viewport of the document; and `ex` uses the `x` glyph's outline
height rather than the font's declared x-height (a core-library follow-up). Keyword
ASCII-case-insensitivity is implemented for `font-weight` and `font-style` (and the CSS-wide
keywords on the font properties); other presentation keywords (`fill-rule`, `stroke-linecap`,
`text-anchor`, `spreadMethod`, the `*Units` attributes ...) are still matched case-sensitively, a
separate pre-existing limitation.

**Line height and `line-height` math.** `TryParseLineHeight` resolves through
`TryResolveLengthOrNumber`: a literal number or a number-typed math result (`calc(1 + 1)`) is a
multiplier re-applied by each descendant's font size, a length/percentage result is an absolute
length fixed at the declaring element, and a mixed expression (`calc(10% + 1)`) is invalid and
ignored. A negative literal (`-5px`, `-2`) is invalid and ignored, but a negative math result
(`calc(10px - 20px)`, `calc(1 - 2)`) is clamped to 0, because CSS Values 4 (Range Checking) clamps an
out-of-range math function instead of rejecting it, as Edge does.
`IsValidLineHeightSyntax` (the shorthand's `/ line-height` check) uses the same rule, so
`font: 10px/calc(1 + 1) Family` is accepted, `font: 10px/calc(1px - 5px) Family` sets a line height of 0, and a
negative literal (`font: 10px/-5px Family`, `font: 10px/-2 Family`) makes the whole shorthand invalid: the
declaration is ignored, its size and family included, as Edge does. `ResolveComputedLineHeight` picks the first valid of
CSS and the `font` attribute, else inherits, and is shared by the element cascade and
`ReadRootLineHeight`. Inside `line-height` itself `lh` resolves against the parent's line height and
font size, and `rlh` on the root against the initial values (CSS Values 4, font-relative lengths):
both bases are frozen as absolute lengths taken from the parent state before the value is parsed, so
`line-height: 2lh` is twice the parent's line height (twice 1.2 x 16 on the root) and can neither
refer to itself nor be re-multiplied by the element's own font size. `normal` is 1.2 times the font
size wherever the codec resolves it (`NormalLineHeightMultiplier`).

### Data Model

`SvgCodec` has three small public data types of its own, alongside the shared
`Codecs.ImageInfo` record struct (see *Codecs Subsystem Design*,
`docs/design/canvas-net/codecs.md`): `SvgFontFace`
(a `readonly record struct` pairing a `Fonts.TrueTypeFont` with the `Weight`/`Style` face it
represents, modeled directly on `ImageInfo`'s "plain immutable data carrier" style),
`SvgFontStyle` (a public two-value enum, `Normal`/`Italic`, deliberately narrowed from CSS's
three-way `normal`/`italic`/`oblique` keyword set — the reported use case, "bold titles and
italic keywords", never needs to distinguish a true italic face from a mechanically-slanted
`oblique` one, so the `font-style` parser maps both keywords onto `Italic`), and
`SvgLoadOptions` (a sealed record of optional, additive load settings: `UseSystemFonts`, default
`true`, which can be set to `false` for reproducible text output - see *Text* below - and
`ImageResolver`, default `null`, the opt-in `IImageResolver` of the core `ImageSources` subsystem that loads external
`image` references - see *Image Resolver* below), and `SvgImageSource` (the `IImageSource` for `.svg` files - see
*Image Source* below). The document itself is the typed `SvgDocument` of the Model subsystem. Internally the model
renderer cascades the presentation state (fill, stroke, fill-opacity, stroke-opacity, opacity, fill-rule,
stroke-width, stroke-linecap, stroke-linejoin, stroke-miterlimit, stroke-dasharray, stroke-dashoffset, font-family,
font-size, font-weight, font-style, text-anchor, letter-spacing, word-spacing, and the three
marker-start/marker-mid/marker-end specifications) down the node tree alongside an accumulated
`System.Numerics.Matrix3x2` transform, with a per-document context holding the id index of the document, the caller's
font-family-to-`SvgFontFace`-list dictionary, the `UseSystemFonts` setting, the optional `ImageResolver`, the per-render
resolved-font cache, and the resolved fit transform; the plain-value part of that state is the `RenderState` record of
`SvgRenderSupport`.

### XML Parsing Hardening (XXE)

`SvgReader` (the full-document read behind `Load`) and `SvgReader.ReadRoot` (the bounded read behind `GetInfo`) obtain
their XML reader from the core `Packaging` subsystem's `SafeXml`
(`SafeXml.CreateReader(stream, MaxDocumentCharacters + MaxImageDataCharacters)`; see *SafeXml Unit Design*,
`canvas-net/packaging/safe-xml.md`; the characters that are not embedded image data are held to `MaxDocumentCharacters`
by the reader's own count, see the `SvgReader` design), which sets `DtdProcessing = DtdProcessing.Prohibit`,
`XmlResolver = null` and the `MaxCharactersInDocument` budget (see *GetInfo Fallback Policy* and *Error Handling*
below), in one place, rather than in several settings constructions. A reader that processed a `DOCTYPE` declaration, or
resolved an external entity referenced from one, could otherwise be used to read arbitrary local files or trigger
unexpected network requests merely by parsing a maliciously crafted SVG document; sharing one hardened factory ensures
this hardening cannot be silently lost by an incomplete edit to only one of several settings-construction sites. A
`DOCTYPE`-bearing document - including one declaring an external or parameter entity - is rejected with
`InvalidDataException` via both `Load` and `GetInfo`, exactly as any other malformed-XML input is (see *Error Handling*
below).

### Key Methods

#### LoadWithFontFaces(Stream, int, int, IReadOnlyDictionary\<string, IReadOnlyList\<SvgFontFace\>\>?)

Named distinctly from `Load` (rather than overloaded onto it) because both `fonts` dictionary
value types share the same parameter arity, so an overload sharing the `Load` name would make an
explicit untyped `null` literal passed as the 4th positional argument ambiguous between the two
overloads — a source-breaking compile error for existing callers using that pattern. Reads an
SVG document from an open stream and rasterizes it into a new `width`x`height`
`Surface`. Reads the document with `SvgReader` into the typed model (the document indexes every id up front, so
`use`/`href`/gradient-template references resolve correctly regardless of document order), then `SvgModelRenderer`
resolves the root `viewBox`/`width`/`height` into an intrinsic size, computes
the `preserveAspectRatio`-driven fit transform into the requested raster (see *ViewBox Fitting
Policy* below), then recursively walks the node tree, baking every transform (the root fit transform composed
with every nested `g`/element `transform`) directly into the `Vector2` points fed into
`Geometry.PathBuilder` before calling `Drawing.PathFiller.Fill`/`Drawing.PathStroker.Stroke` —
neither of which has a transform parameter; they treat `Geometry.Path` coordinates as final
pixel-space. `fonts` is optional; when supplied, `text` elements are matched against it by family
name, then, when a family has more than one registered `SvgFontFace`, by closest
`font-weight`/`font-style` match (see *Text* under *Gradient, Use, and Text Support and Limits*
below); a family the caller did not register is resolved to an installed, generic, or standard-chain
default font instead (see the same section). This is the richer of the two `fonts`-accepting
overloads — the legacy single-font-per-family
overload below delegates to this one.

**Throws:**

- `ArgumentNullException` — `stream` is null
- `InvalidDataException` — the stream is not well-formed XML, or the document's `viewBox`,
  `transform`, gradient, or path `d` data is malformed (see *Error Handling* below)
- `ArgumentOutOfRangeException` — `width` or `height` is not positive (propagated, unwrapped,
  from `Surface`'s own constructor — see *Error Handling* below)

`fonts` is optional; a `null` dictionary, a dictionary with no entry matching a requested
`font-family`, or a matching entry whose face list is empty, all cause the affected `text`
element(s) to fall back to the default font resolution rather than being skipped or throwing —
see *Gradient, Use, and Text Support and Limits* below.

#### LoadWithFontFaces(Stream, int, int, IReadOnlyDictionary\<string, IReadOnlyList\<SvgFontFace\>\>?, SvgLoadOptions)

The same as the overload above, with explicit `SvgLoadOptions` - the additive way to disable
installed-font lookup (`UseSystemFonts = false`) for reproducible output. `options` must not be
null (`ArgumentNullException`); `new SvgLoadOptions()` reproduces the options-free overloads'
behavior exactly. A non-optional parameter (rather than a defaulted one) keeps every existing call
site binary- and source-compatible and avoids ambiguity with the options-free overload.

#### LoadWithFontFaces(string, int, int, IReadOnlyDictionary\<string, IReadOnlyList\<SvgFontFace\>\>?)

Opens `path` as a read-only `FileStream` and delegates to
`LoadWithFontFaces(Stream, int, int, IReadOnlyDictionary<string, IReadOnlyList<SvgFontFace>>?)`.

**Throws:**

- `ArgumentNullException` — `path` is null
- `ArgumentException` — `path` is empty or consists only of whitespace
- `InvalidDataException` / `ArgumentOutOfRangeException` — see the stream overload above
- Underlying file-system exceptions propagate uncaught

#### LoadWithFontFaces(string, int, int, IReadOnlyDictionary\<string, IReadOnlyList\<SvgFontFace\>\>?, SvgLoadOptions)

The path counterpart of the options overload above; it additionally throws `ArgumentNullException`
for a null `options`.

#### Load(Stream stream, int width, int height, IReadOnlyDictionary\<string, TrueTypeFont\>? fonts = null)

The legacy, pre-existing overload: accepts at most one `TrueTypeFont` per font-family. A thin
wrapper that delegates to `LoadWithFontFaces` above via a private `ToFontFaces` helper, which
wraps each dictionary entry as a single normal-weight (`400`)/normal-style `SvgFontFace` — so
every `text` element resolves to that single registered font regardless of its own
`font-weight`/`font-style`, preserving this overload's behavior exactly as it was before
`SvgFontFace` existed. Reads an SVG document from an open stream and rasterizes it into a new
`width`x`height` `Surface`. `fonts` is optional; when supplied, `text` elements are matched
against it by family name (see *Text* below).

**Throws:**

- `ArgumentNullException` — `stream` is null
- `InvalidDataException` — the stream is not well-formed XML, or the document's `viewBox`,
  `transform`, gradient, or path `d` data is malformed (see *Error Handling* below)
- `ArgumentOutOfRangeException` — `width` or `height` is not positive (propagated, unwrapped,
  from `Surface`'s own constructor — see *Error Handling* below)

`fonts` is optional (defaulting to `null`); a `null` dictionary, or a dictionary containing a
`null`-valued entry that happens to match a requested `font-family`, both cause the affected
`text` element(s) to fall back to the default font resolution rather than being skipped or
throwing — see *Gradient, Use, and Text Support and Limits* below.

#### Load(..., fonts, SvgLoadOptions) (Stream and string overloads, single-font dictionary)

The legacy single-font-per-family overloads with explicit `SvgLoadOptions`, delegating to the
`LoadWithFontFaces` options overloads via `ToFontFaces`. `options` is required and must not be null.

#### Load(string path, int width, int height, IReadOnlyDictionary\<string, TrueTypeFont\>? fonts = null)

Opens `path` as a read-only `FileStream` and delegates to `Load(Stream, int, int, ...)`, the
legacy single-font-per-family overload directly above.

**Throws:**

- `ArgumentNullException` — `path` is null
- `ArgumentException` — `path` is empty or consists only of whitespace
- `InvalidDataException` / `ArgumentOutOfRangeException` — see `Load(Stream, int, int, ...)`
- Underlying file-system exceptions propagate uncaught

#### GetInfo(Stream stream)

Reads the root `svg` start-tag's own attributes, using the forward-only `SvgReader.ReadRoot` that advances no
further than the root element's attributes and never walks into the document body - unless the root has no `viewBox`
and its `width` or `height` is in a font-relative unit (an `em`, `ex`, `ch`, `rem`, `lh` or `rlh` size, decision D4).
Only then does the same reader read the whole root element and its stylesheet, so the root size is resolved with the
stylesheet's `font-size` and `line-height`; a body that is not well-formed (or over the character cap) gives the
start-tag-only root instead, so such a document is still sized from its start tag (with the initial
font) rather than failing. This reader is still bounded by the same fixed `MaxCharactersInDocument` character cap
`Load`'s own parse enforces: even though the reader never advances into the document body, it
still advances character-by-character through the root start-tag's own attribute values, so an
oversized single attribute value alone could otherwise force an unbounded amount of data to be
materialized. Resolves the intrinsic size per the three-tier fallback policy described in *GetInfo
Fallback Policy* below. This is intentionally narrower than `Load`'s full parse
of the whole document: a document that is malformed only beyond the root `svg` element's own
attributes is accepted by `GetInfo` even though `Load` would reject it.
Always reports `Channels = 4` and `HasAlpha = true`, because every SVG document this codec
rasterizes produces an RGBA `Surface` regardless of what the source markup does or does not
paint.

**Throws:**

- `ArgumentNullException` — `stream` is null
- `InvalidDataException` — the stream is not well-formed XML up to and including the root
  start-tag, its root element is not named `svg`, its `viewBox` attribute is present but
  malformed, or the root start-tag alone (including an oversized attribute value) exceeds the
  fixed character budget

#### GetInfo(string path)

Opens `path` as a read-only `FileStream` and delegates to `GetInfo(Stream)`.

**Throws:**

- `ArgumentNullException` — `path` is null
- `ArgumentException` — `path` is empty or consists only of whitespace
- `InvalidDataException` — see `GetInfo(Stream)`
- Underlying file-system exceptions propagate uncaught

### ViewBox Fitting Policy

`SvgCodec` resolves the root element's intrinsic user-space origin/size from its `viewBox`
attribute when present; otherwise from its `width`/`height` attributes when both are present and
positive; otherwise it falls back to the CSS/UA default replaced-element intrinsic size of
300x150 (see *GetInfo Fallback Policy* below — `Load` and `GetInfo` share this resolution logic).
That intrinsic size is then fit into the caller-requested raster via the root `svg` element's own
`preserveAspectRatio` attribute, parsed as `[defer] <align> [<meetOrSlice>]`: `defer` is parsed
and ignored (it only matters when an `<image>` element also declares its own
`preserveAspectRatio`, which this codec does not implement); `<align>` is `none`, or one of the
9 combinations of `xMin`/`xMid`/`xMax` and `YMin`/`YMid`/`YMax`; `<meetOrSlice>` is `meet`
(default) or `slice`. An absent `preserveAspectRatio` attribute defaults to `xMidYMid meet` — the
equivalent of CSS `object-fit: contain` — scaling uniformly by the smaller of the width and
height ratios and centering the result in the raster, leaving transparent letterbox bars along
whichever axis the intrinsic aspect ratio does not fill: **this default behavior is unchanged
from before this codec parsed `preserveAspectRatio` at all**, since "meet, centered" already *is*
`xMidYMid meet`. An explicit `align="none"` instead stretches the intrinsic size independently on
each axis to exactly fill the raster (no letterboxing, no uniform-scale constraint); every other
explicit `<align>` scales uniformly (by the smaller ratio for `meet`, matching CSS
`object-fit: contain`, or the larger ratio for `slice`, matching CSS `object-fit: cover` and
overflowing the raster instead of letterboxing it) and positions the result along each axis per
its `Min`/`Mid`/`Max` component (flush to the start, centered, or flush to the end, respectively).

This same fit computation (`ComputePreserveAspectRatioFit`) is shared by two further reuse sites,
both new capabilities:

- **`symbol`/`use` viewBox-fit.** When a `use` element references a `symbol` element that has its
  own `viewBox`, the `symbol`'s intrinsic viewBox content is fit into the `use`/`symbol`
  element's own resolved `width`/`height` (falling back, in order, to the `use` element's own
  `width`/`height`, then the `symbol`'s own `width`/`height`, then the current viewport's own
  size), honoring the `symbol`'s own `preserveAspectRatio` attribute exactly like the root `svg`
  case above. The `symbol`'s own viewBox becomes the current viewport for its content's own
  percentage-geometry resolution (see *Percentage-Based Geometry Resolution* above).
- **`marker`'s own explicit `preserveAspectRatio`.** A `marker` element with both a `viewBox` and
  an *explicit* `preserveAspectRatio` attribute fits its `viewBox` into its own
  `markerWidth`/`markerHeight` through this same shared helper, honoring the viewBox's own origin
  and the requested `<align>`/`<meetOrSlice>`. A marker with a `viewBox` but **no** explicit
  `preserveAspectRatio` attribute instead keeps its original, simpler fit (a plain "meet"-
  equivalent uniform scale-down with no centering step) completely unchanged, for two reasons:
  first, to guarantee this default path's pre-existing pixel output never regresses; second,
  because a marker's content is always anchored by its own `refX`/`refY`, so once that anchoring is
  applied, a viewBox's own origin and an `<align>`'s `Min`/`Mid`/`Max` offset both algebraically
  cancel out of the final rendered position of the content regardless of their value - only the uniform scale
  factor itself (`meet`'s smaller ratio versus `slice`'s larger one) is ever visibly different
  between the default path and an explicit `preserveAspectRatio`. The content transform is therefore
  deliberately kept as a distinct code path instead of being unified, to avoid any incidental floating-point (ULP)
  difference in the default path's output. The origin and alignment do not cancel for the marker viewport that
  `overflow` clips to, so the viewport is always placed through the full SVG fit (see *Marker viewport clipping*).
- **Marker viewport clipping.** A marker's `overflow` (inline `style`, stylesheet rule, or attribute, read with
  `ResolveElementProperty` and resolved to its computed value by `ResolveComputedOverflow`: `initial` and `unset` give
  `visible`, `revert` gives the user-agent value, and `inherit` takes the parent's computed value) defaults to `hidden`
  (the SVG 2 user-agent style sheet sets it on `marker`); `visible` and `auto` leave the content unclipped, and
  `hidden`, `scroll`, `clip`, and any other value clip it to the viewport, the `markerWidth` by `markerHeight` box.
  `TryComputeMarkerContentTransform` returns the viewport with the content transform: its size, the fit from content
  (`viewBox`) space into viewport space (`ComputePreserveAspectRatioFit` with the explicit `preserveAspectRatio`, else
  the default `xMidYMid meet`, so the `viewBox` origin and alignment are honored), and the transform from viewport space
  into the shape's frame (the inverse fit composed with the content transform). `RenderOneMarker` draws the content
  directly, exactly as before, when the marker does not clip or when the content's painted bounds, mapped into viewport
  space, lie inside the viewport (within 1e-3), so an arrowhead that fits its box keeps its pixels. Those bounds come
  from `ComputeChildrenLocalBounds` once per marker element and viewport size and are cached on the render context
  (`MarkerContentBounds`), so a marker repeated along many shapes runs the bounds pre-pass once. Otherwise
  `RenderMarkerClipped` renders the content into an offscreen buffer covering the viewport's pixel bounds (cut to the
  target surface), multiplies its alpha by the antialiased coverage of the viewport rectangle (`PathFiller.Fill`,
  `ApplyCoverageClip`), and composites it onto the target (`CompositeFilterResultOntoCanvas`). The two buffers are
  charged to the shared `FilterWorkBudget`; when it is exhausted, or the viewport's pixel bounds cannot be represented,
  the content is drawn directly (unclipped), and a viewport entirely off the surface draws nothing.

An intrinsic size that is positive and finite (passing the checks above) can still be small
enough — a subnormal float, for example — that dividing the requested raster dimensions by it
overflows the computed scale to a non-finite value. `Load` validates the resulting fit transform
with the same finiteness check used for composed element transforms immediately after computing
it, and rejects it with `InvalidDataException` rather than silently proceeding: an unchecked
non-finite fit transform would otherwise cause every element in the document to fail that same
per-element finiteness check and render a blank, fully-transparent surface with no exception at
all — a worse "quiet" failure than the sibling non-positive-size case already throws for. The
`symbol`/`use` and `marker` reuse sites above apply the same non-finite-fit tolerance: a
non-finite fit at either site is treated as "no paint" for that `use`/marker instance (skipped
rather than propagating a non-finite value into the rasterizer), matching this codec's existing
tolerant-skip convention for other overflow cases (see *Error Handling* below).

### GetInfo Fallback Policy

`GetInfo` (and `Load`, internally, for the same purpose) resolves a document's size in three
tiers, in order: (1) the `viewBox` attribute, if present; (2) the `width`/`height` attributes, if
both are present and resolve to positive numbers - each converted from its CSS unit to user units
(see *Length Units and font-size* above; `1in` is 96, and a percentage or viewport unit counts as
absent, as does a font-relative size whose root `font-size` or `line-height` is in viewport units);
(3) the CSS/UA default replaced-element
intrinsic size of 300x150, if neither of the above is present. This mirrors how a web browser
sizes an `<img src="...svg">` element with no size and no viewBox, and ensures `GetInfo` always returns
a usable, positive size rather than failing on a document that omits explicit sizing information
entirely. The resolved floating-point size is clamped to the valid `[1, int.MaxValue]` pixel-dimension
range **before** it is cast to `int` — using a `double` intermediate for the clamp,
since `int.MaxValue` is not exactly representable as a `float` (it rounds up to `2147483648f`,
undefined behavior to cast to `int`) but **is** exactly representable as a `double`. This bounds a
`viewBox`/`width`/`height` value large enough to otherwise overflow `Int32` on cast to a
well-defined, valid `ImageInfo` dimension instead.

### Presentation-Attribute Inheritance Model

Every presentation attribute this codec understands (see *In-scope subset* above) cascades from
a `g` element (or the root `svg` element) to its descendants, exactly like CSS inheritance for
the same SVG properties: a child that does not specify its own value for an attribute inherits
its nearest ancestor's resolved value; a child that does specify its own value overrides the
inherited one for itself and its own descendants. `opacity` is the one attribute that does not
purely inherit as a resolved value — it **multiplies** down the tree (a `g` with `opacity="0.5"`
containing a child with its own `opacity="0.5"` renders that child at an effective 25% opacity).
`SvgCodec` folds `opacity` directly into the alpha channel of whatever `fill`/`stroke` color (or
gradient stop) it resolves to at the leaf, rather than modeling isolated group compositing
(rendering a group to an offscreen buffer and compositing it as a unit). This is a deliberate,
documented simplification: it produces visually identical results for the common case of
non-overlapping shapes within a semi-transparent group, but does not reproduce the subtly
different result SVG's isolated-group compositing model would produce for overlapping shapes
within the same semi-transparent group. A filtered element (see **Filters** below) is the one
exception to this per-pixel fold: because `opacity` applies to the filtered result as a whole,
not to the pre-filter source paint, its `SourceGraphic` is instead rendered fully opaque, and the
element's own `opacity` is applied exactly once, afterward, as a uniform coverage multiplier when
the filtered result is composited onto the canvas.

### CSS `<style>` Element and Selector-Based Styling

`SvgCodec` implements a small, purpose-built CSS engine for a `style` element's text content -
not a general-purpose CSS parser, only the subset needed to resolve the presentation properties
this codec already understands (see *In-scope subset* above). The engine is the `SvgCssCascade`
unit of the Serialization subsystem (`serialization/svg-css-cascade.md`), which the reader applies once, at load: the
stylesheet is parsed from the raw text of the `style` elements, and the selector matching and the three-tier precedence
described below resolve each element's specified style into the typed model, so no cascade is evaluated at render
time. The earlier XML-tree implementation was split into a parser, a selector, and a cascade file by the same concerns.

**Selector support.** Type (`rect`), class (`.foo`, including a space-separated multi-class
`class` attribute), id (`#foo`), universal (`*`), and compound (`rect.foo`) selectors are all
supported, as are comma-separated selector lists and the descendant (whitespace) and child
(`>`) combinators, matched via a backward walk from the selector's rightmost compound against the
target element through the parent links of the raw document for each preceding compound/combinator
pair - `Child` requires an exact parent match, `Descendant` searches every ancestor that
matches the compound selector and, on failure of the remaining (further-left) chain from one
candidate, backtracks to try the next farther matching ancestor rather than committing to only
the nearest match; this recursive backtracking is required for a chain like `g > .a .target` to
match correctly when the nearest `.a` ancestor is not itself a direct child of a `g` but a
farther `.a` ancestor is. Sibling
combinators (`+`/`~`) and pseudo-classes (for example `:hover`) are explicitly out of scope: SVG
rendering is a single static snapshot with no notion of interactive state, so a pseudo-class has
no meaningful target state to render, and a sibling combinator would require tracking
document-order sibling position/adjacency data this codec does not otherwise retain for its
existing ancestor-only cascade. Rather than discarding a whole rule over one unsupported
selector, only the individual offending selector is dropped from its comma-separated list -
every other, supported selector in the same rule still applies. An `@media` rule is evaluated for the static rendering
(see *Media Queries* in the SvgCssCascade design) and the other at-rules (`@font-face`, `@import`, `@supports`, ...) are
skipped with a finding, and
a trailing `!important` on a declaration, are likewise out of scope: `!important` is tolerantly
stripped so its value still applies at ordinary (non-`!important`) precedence, rather than being
rejected outright, since a document author's intent for that declaration to "win" is still best
honored by applying it at normal precedence instead of discarding it entirely.

**Cascade and specificity.** Multiple matching stylesheet rules for the same property are
resolved via the standard CSS specificity tuple (id count, class count, type count; the universal
selector contributes zero to every component), with document order as the tie-breaker at equal
specificity. A `style` element's `type` attribute gates whether its text content is parsed at
all: absent or `text/css` is parsed, any other non-blank value is treated as an opaque,
entirely-skipped block, matching the CSS specification's own rule for a non-CSS style block (for
example a template or scripting language reusing the element name). Multiple `style` elements in
one document merge into a single cascade sharing one strictly-increasing `SourceOrder` counter
assigned in document order across every `style` element combined - this is what makes "a rule in
a later `style` element outranks an equal-specificity rule in an earlier one" fall out of the
existing document-order tie-break with no special-case code.

**Three-tier precedence.** Every cascaded property resolves across exactly three precedence
tiers: a plain presentation attribute (lowest), any matching stylesheet rule (next), and an
inline `style="..."` attribute (highest, unconditionally overriding a matching stylesheet rule
regardless of that rule's own specificity). This resolution happens through a single chokepoint,
`ResolveStyledValue`, called once per cascaded property from `ApplyPresentationAttributes` (see
*Presentation-Attribute Inheritance Model* above) for every `RenderState`-inherited property
(`fill`, `stroke`, `fill-opacity`, `stroke-opacity`, `opacity`, `fill-rule`, `stroke-width`,
`stroke-linecap`, `stroke-linejoin`, `stroke-miterlimit`, `stroke-dasharray`,
`stroke-dashoffset`, `font-family`, `font-size`, `font-weight`, `font-style`, `text-anchor`,
`letter-spacing`, `word-spacing`, and
`marker-start`/`marker-mid`/`marker-end`): it returns the winning inline or stylesheet
declaration's raw value, or `null` if neither tier has one, in which case the caller falls
through to reading the plain presentation attribute directly - preserving exactly the
pre-existing, backward-compatible behavior for a document with no `style` element and no inline
`style` attributes anywhere. Critically, every tier's raw value - whichever origin it came from -
is handed to the *exact same* value parser (`ParseFillRule`, `ParseGeometryCoordinate`,
`ParseOpacityValue`, and so on) a plain presentation attribute already used before this feature
existed: the CSS engine itself never understands SVG paint/numeric/keyword syntax, only
property/value token boundaries, so no SVG-specific value-parsing logic is duplicated between a
presentation attribute and a CSS declaration carrying the same property. The six element-level
properties that do *not* flow through `RenderState` inheritance - `filter`, `clip-path`, `mask`,
`clip-rule`, `stop-color`, and `stop-opacity` (see **Filters** and *Clipping and Masking* below,
and *Gradients* above/below for why each is resolved independently of ordinary paint
inheritance) - still resolve through this same three-tier precedence: each call site (filter/
clip-path/mask reference resolution, a `clipPath` child's own `clip-rule`, a gradient `stop`'s
own `stop-color`/`stop-opacity`) is read when the reader binds the
element, through the same precedence as every other property, so a stylesheet rule targeting, for
example, `filter` has an observable effect exactly as a rule targeting `fill` does. The match work of an element is
charged once when the reader matches the stylesheet against it, not once per property read.

**Malformed input and resource safety.** A syntactically malformed individual declaration is
skipped (the parser resynchronizes at the next `;`) without discarding the rest of that rule's
declarations. An unterminated rule body (missing its closing `}`) is dropped entirely - it can
never be recovered as well-formed - but the parser resynchronizes onto the next rule attempt
(the next `{` found anywhere after the failed one, backing off only far enough to recover a
single trailing compound-selector-like token with no intervening whitespace - see
the recovery rule of the `SvgCssCascade` parser) rather than discarding every
later rule in the stylesheet, matching this codec's established tolerant-parsing policy for other
out-of-scope or malformed constructs. A whole-document `BuildStylesheet` pre-pass (mirroring the
existing `BuildIdIndex` pre-pass) bounds the number of retained stylesheet rules, selectors per
rule, combinator segments per selector, and declarations per rule with fixed constants, each
documented with the same "generous but bounded" rationale style as
`MaxFilterPrimitivesPerFilter`/`MaxConvolveMatrixOrder`; a document exceeding one of these is not
rejected outright, it simply stops retaining further rules/selectors/declarations past the cap.
Separately, a mutable `CssMatchWorkBudget` - following the exact
`GeometryWorkBudget`/`FilterWorkBudget` pattern (`Charge`, throwing `InvalidDataException` once a
fixed cumulative ceiling is exceeded) - bounds the *cumulative* selector-matching work performed
across the whole document, charged once per element against each stylesheet's own precomputed
`CssStylesheet.MatchWorkPerElement` - the sum, across every retained rule, of every one of that
rule's comma-separated selectors' own worst-case matching weight. Because `Descendant`-combinator
matching backtracks (retrying every matching ancestor for the remaining, further-left chain
rather than committing to only the nearest one - see *Selector support* above), the weight for a
segment chain is computed with the same recurrence the matcher itself follows, left to right:
`Child` adds a flat `1`; `Descendant` multiplies `MaxElementDepth` by `1 +` the accumulated weight
of everything still further left, since a failing match from any one of up to `MaxElementDepth`
candidate ancestors must redo the entire remaining chain's own worst-case work. This makes the
weight of a long run of chained descendant combinators grow exponentially in the number of such
segments (genuinely bounding backtracking's own worst case, not merely the single-descendant-segment
case an additive formula would already cover), so the weight computation saturates at a
fixed `MaxSaturatedSelectorMatchWeight` ceiling using checked-overflow-free saturating
arithmetic (`AddSaturating`/`MultiplySaturating`) rather than overflowing `long` - a document's
own combinator-chain-length cap (`MaxCssCombinatorSegmentsPerSelector`) already makes an
unsaturated value astronomically larger than any real budget ceiling could ever allow through
regardless, so saturating instead of overflowing changes no accepted/rejected document, only how
the intermediate arithmetic stays well-defined. A document that legitimately needs more total
weighted matching work than this budget allows is rejected the same way an oversized `path` `d`
attribute already is.

### Gradient, Use, and Text Support and Limits

**Gradients.** A `fill`/`stroke` of `url(#id)` referencing a `linearGradient`/`radialGradient`
element is resolved into a `Drawing.LinearGradient`/`Drawing.RadialGradient` with
`Drawing.GradientStop`s, honoring `gradientUnits`, `gradientTransform`, and `spreadMethod`
(mapped to `Drawing.GradientSpread`). A gradient element with no `stop` children of its own
inherits its stops from the gradient it references via `href`/`xlink:href`, walking a single
linear chain (not merging stops across multiple levels) with a visited-set cycle check that
raises `InvalidDataException` if the chain loops back on itself, rather than looping
indefinitely. Only color stops are inherited this way — a gradient's own `gradientUnits`/
`gradientTransform`/`spreadMethod`/coordinate attributes are always read directly from the
gradient element itself, never inherited through the chain. This is a deliberate, bounded
simplification of the full SVG href-inheritance model. A gradient's stops are bound once by the
reader into the typed model, so a gradient referenced by many shapes - directly,
or via many sibling `use` elements - has its `stop` children parsed only once rather than once per reference. This is
safe because the model is immutable and this codec implements no scripting/animation support that could redefine the
stops mid-render.

**Paint fallback and empty bounding boxes.** A paint value may write a fallback color after the reference
(`url(#g) red`). `ExtractUrlId` ends the referenced id at the first `)` after `url(`, as for an unquoted CSS
`url()`, so a functional fallback such as `rgb(0,128,0)` is not taken into the id. A gradient in `objectBoundingBox`
units (the default) cannot map its unit square onto a shape whose bounding box has no width or no height, such as a
horizontal or vertical line; SVG 2 (Coordinate Systems, object bounding box units) then ignores the paint server.
`IsObjectBoundingBoxServerOnEmptyBox` detects that case, and `ResolvePaint` returns the fallback color from
`ResolvePaintFallback` (with the opacities folded into its alpha), or no paint when there is none, `none`, or an
unrecognized color - the behavior of Chromium and Firefox. A pattern is ignored the same way when its `patternUnits`
is `objectBoundingBox` or its content is in `objectBoundingBox` units without a `viewBox`; `RenderFill` and
`RenderStroke` then paint the fallback color instead of calling `RenderPatternFill`, and the arrowhead hint's
`HasVisiblePaint` follows the same rule. `ComputeObjectBoundingBoxMap` itself is unchanged, because its identity
result for an empty box is still what `clipPathUnits` and `maskContentUnits` rely on. A reference that is invalid -
not a local `#id` (`url(other.svg#g)`), naming no element (`url(#missing) red`), or naming an element that is not a
`linearGradient`, `radialGradient` or `pattern` (`IsPaintServerElement`) - paints its fallback color through
`ResolvePaintFallback`, or nothing without one (SVG 2 Painting, "Specifying paint"; Edge does the same). A gradient
that exists but has no stops paints nothing even with a fallback, because zero stops are a valid server that paints
as `none`. Known differences from Edge, kept: an empty pattern paints nothing here (Edge paints the fallback), and
`url(#missing) bogus` paints nothing here (Edge treats the invalid declaration as the initial black).

**Use.** A `use` element referencing any element by id via `href`/`xlink:href` renders a copy of
the referenced element (translated by the `use` element's own `x`/`y`), resolved through the
document-order-independent id index described above. When the referenced element is a `symbol`
with its own `viewBox`, the `symbol`'s content is additionally fit into the `use`/`symbol`
element's resolved `width`/`height` via the shared `preserveAspectRatio` fit helper - see
*ViewBox Fitting Policy*'s "`symbol`/`use` viewBox-fit" bullet above - composed as
`viewportFit * Translate(x, y) * transform`, so the `use` element's own `x`/`y` translation is
applied in the *outer*, already-fitted coordinate space, exactly as the SVG specification
describes. A `use` referencing a nonexistent id, or a resolved `width`/`height`/fit that is
non-positive, non-finite, or otherwise degenerate, is tolerated as a silent no-op. Because `use`
can reference another `use` (directly or through intervening groups), rendering guards against
unbounded mutual recursion with a fixed maximum recursion depth, raising `InvalidDataException`
if it is exceeded rather than recursing indefinitely - see **Element/Group Nesting and
Total-Element Bounds** below for why this depth cap, on its own, does not bound every form of
unbounded rendering work.

**Markers.** A `line`/`polyline`/`polygon`/`path` element's own `marker-start`/`marker-mid`/ `marker-end` presentation
attributes (each `url(#id)`, resolved through the same id index and dangling-reference tolerance as a gradient
`fill`/`stroke` reference above) each identify a `marker` element rendered once per eligible vertex of that shape's
already-built local-space outline (never re-parsed from the shape's own raw attribute text): the first vertex uses
`marker-start`, the last uses `marker-end`, and every vertex between uses `marker-mid` - a 2-vertex shape therefore has
a start and an end but no mid. For a multi-subpath `path`, this whole-shape first/last classification is a deliberate,
documented simplification: `marker-start`/ `marker-end` apply only to the very first/last vertex of the *whole* path,
not to each subpath's own start/end (matches at least one common browser's behavior, rather than a spec clause verified
directly). A closepath is a real segment, as in SVG 2: a closed subpath with at least one segment gets a closing vertex
back at its first point, so the `marker-end` of a closed path or a `polygon` is drawn at its first point (as browsers
draw it), not at its last explicit point; the closing vertex of an earlier subpath is a mid vertex. A subpath started
implicitly by a drawing command after closepath shares that closing vertex rather than adding a second vertex at the
same point: one `marker-mid` there, arriving along the closing segment and leaving along the new segment. The geometry
does not record whether a moveto was implicit, so this is decided by position (a subpath with commands whose start
exactly equals the previous closed subpath's start), and an explicit `Z M` back to exactly that point is treated the
same way - a documented simplification (Edge draws one `marker-mid` there for the implicit case, as this codec does, but
two for the explicit moveto). At both ends of a closed subpath the `orient="auto"` angle bisects the closing segment and
the first segment (a zero-length closing segment takes the direction of the first segment, as browsers draw it). A
vertex's `orient="auto"` rotation angle is the average of its incoming and outgoing segment tangents (falling back to
whichever one is present at an open subpath's own start/end), except that `orient="auto-start-reverse"` adds a further
180 degrees at the shape's very first vertex only. Per the SVG specification, an absent/blank `orient` attribute uses
the fixed 0-degree default (no rotation) rather than following the vertex tangent - only the explicit
`auto`/`auto-start-reverse` keywords opt into tangent-following behavior; an unparseable explicit value also tolerantly
falls back to this same 0-degree default. Each marker instance is scaled by `markerWidth`/`markerHeight` (further fitted
by the marker's own optional `viewBox` - see *ViewBox Fitting Policy*'s "marker's own explicit `preserveAspectRatio`"
bullet above for the two distinct code paths this fitting takes depending on whether the marker declares an explicit
`preserveAspectRatio` attribute), then by the referencing shape's own effective stroke width when `markerUnits` is
`strokeWidth` (the default) or left at 1:1 for `userSpaceOnUse`, then rotated and translated to the vertex position, and
finally composed with the shape's own accumulated transform - so a marker is transformed through exactly the same
pipeline as the shape it decorates. A marker's content renders through a fresh `RenderState` cascade seeded from the
marker element's own presentation attributes (or the SVG/CSS initial defaults if it sets none), never inheriting the
referencing shape's own fill/ stroke - per the SVG specification's independent marker-content model. Marker content
renders through the same `RenderElement` recursion used for every other element (including `use`), so the existing
element-tree-depth and total-rendered-element bounds described below apply to it automatically; because a `marker` can
reference another `marker` (directly, or through a chain, via a child shape's own
`marker-start`/`marker-mid`/`marker-end`), rendering additionally tracks its own independent `marker`-reference
recursion depth, mirroring `use`'s cycle guard exactly (same fixed-depth-cap pattern, same `InvalidDataException` on
exceeding it) but counted separately, since a marker chain and a `use` chain are independent nesting concerns. `rect`/
`circle`/`ellipse` never receive markers (these shapes have no natural vertices to orient one along), and a
`marker-start`/`marker-mid`/`marker-end` referencing a nonexistent id, or an id that does not resolve to a `marker`
element, is tolerated as a silent no-op for that one vertex.

**Filters.** A directly renderable shape or `text` element's own `filter` presentation attribute (`url(#id)`, resolved
through the same id index and dangling-reference tolerance as a gradient `fill`/`stroke` reference above) identifies a
`filter` element whose primitive children are evaluated against that one element's own rendered content - `filter` never
cascades through `RenderState` (matching `transform`'s own non-cascading handling), so a filter on an ancestor element
has no effect on its descendants' own, independent `filter` attributes. A `g`/`symbol` reference or `use` element's own
`filter` attribute is resolved the same way but is instead evaluated against the *whole resolved subtree*'s combined
rendered content, as one unit (see **Group-level filters** below); `marker` content is never recursed into by the
ordinary element walk regardless of any `filter` attribute present there, so filters on marker content continue to have
no effect. The filter region - the rectangular area, in the element's own local space, that the filter's temporary
offscreen buffer covers - defaults to -10%/-10%/120%/120% (`x`/`y`/`width`/`height`, objectBoundingBox units) of the
element's own local-space object bounding box - its fill geometry (`localPath.GetBounds()`, the union of the runs for a
text), without stroke or markers, the same box gradients and patterns use - or uses the filter element's own explicit
`x`/`y`/`width`/`height` attributes when present, as objectBoundingBox-relative fractions. Under
`filterUnits="userSpaceOnUse"` the region is instead absolute user-space coordinates, with a percentage (plain, in a
math function, or the `-10%`/`120%` initial value of an omitted attribute) of the current viewport on the
attribute's axis - the same reader (`ReadEffectRegionValue`) as a `maskUnits="userSpaceOnUse"` region - and does
not depend on the object bounding box, so an empty box does not stop it (`ComputeFilterRegionLocalBounds`, which
the bounds pre-pass shares through `ApplyOwnFilterToLocalBounds`). This local-space region is
transformed by the element's own accumulated transform, then rounded outward to an integer pixel bounding box; if that
box is degenerate, non-finite, or exceeds `Surface.MaxDimension` on either axis, the filter is tolerantly skipped
entirely and the element renders normally, exactly as if it had no `filter` attribute - the same bounded-resource
philosophy as `Surface`'s own dimension cap, applied here to prevent an attacker-controlled filter region from driving
an unbounded temporary allocation. An object bounding box with no width or no height (a stroked horizontal or vertical
`line`) cannot map an objectBoundingBox region, so a filter there - and a mask with an objectBoundingBox region or
content, or a clip path with `clipPathUnits="objectBoundingBox"` - makes the element draw nothing
(`IsObjectBoundingBoxEffectOnEmptyBox`), as SVG 2 (Coordinate Systems, object bounding box units) and browsers do; the
stroke never stands in for the box. The filter's own `fe*` primitive chain is additionally bounded by a fixed
primitive-count cap (`MaxFilterPrimitivesPerFilter`, 1,000) and a primitive-count-times-region-area work budget
(`MaxFilterPrimitiveWorkUnits`, 5,000,000), checked once, upfront, before `SourceGraphic` is even allocated, and
tolerantly skipped the same way once either is exceeded - because, unlike the per-element costs
`MaxTotalRenderedElements` already bounds (which assumes O(1)/O(perimeter) cost per element, not O(region-area) cost per
primitive), a single filter's own primitive-chain cost is O(primitive count × region area), a cost dimension no
pre-existing guard actually covers. That per-filter ceiling alone is enforced independently for every shape that
references a filter, so a single `filter` definition referenced by many shapes could otherwise be charged the same
ceiling once per reference with no bound on the total number of references - a document with enough shapes could drive
total filter-evaluation work arbitrarily high even though every individual reference stayed within budget. A second,
cumulative, per-`Load`-call `FilterWorkBudget` closes that gap: it charges each filter application's own region-weighted
work unit into one running total across the whole document, and once that running total would exceed a fixed
`MaxCumulativeFilterWorkUnits` ceiling (50,000,000 - ten times `MaxFilterPrimitiveWorkUnits`, generous enough that a
real document reusing one filter across a modest number of shapes is never rejected, while still keeping worst-case
total filter-evaluation work bounded to a small, fixed multiple of a single filter's own bound), every further filter
application for the remainder of that `Load` call tolerantly falls back to unfiltered rendering instead - the same
fallback behavior as every other filter resource bound, never a thrown exception. Deterministic work counters
(`SvgCodec.RenderDiagnostics`: work units charged, charges rejected, effects surfaces and pixels allocated; the surfaces
counter covers every effects-pipeline surface - content, clip coverage, mask source, `SourceAlpha` and each primitive
output - while work units are charged separately) are updated by that same `FilterWorkBudget` through an internal-only
`LoadWithDiagnostics` entry point (visible to the test assembly via `InternalsVisibleTo`; the public API is unchanged
and the counters are per-call, never static), so resource-bound tests assert work performed instead of measuring elapsed
time. A `filter` element with zero primitive children is likewise tolerantly skipped, identically to an out-of-budget
chain and checked in the same guard, before `SourceGraphic` is allocated - because a filter with no primitives to
evaluate can never change the rendered output, regardless of how large its filter region is. When the region is accepted
and the chain's work stays within both the per-filter and cumulative budgets, the element's own content is rendered a
second time - independently of its main render onto `context.Surface` - into a fresh, region-sized temporary `Surface`
(this buffer is the filter's implicit `SourceGraphic` input; `SourceAlpha`, its alpha-only derivative, is built lazily
only if some primitive actually references it). Each primitive in document order reads a named or default input (the
previous primitive's own output, or `SourceGraphic` if it is first), and writes a named or default output, all buffers
always exactly the temporary surface's own dimensions - this invariant is what lets `feComposite`'s `over` operator and
`feMerge` both reuse `Surface.CompositeOver(Surface)` (which requires equal-size surfaces) unchanged, with no new
per-pixel blending math. `feFlood` fills a buffer with a solid, alpha-scaled color (`flood-color`/`flood-opacity`).
`feGaussianBlur` approximates a Gaussian blur with three passes of a sliding-window box blur (cost independent of the
requested radius, unlike a naive per-pixel-kernel blur), reading `stdDeviation` as one number for both axes or an x/y
pair (a box radius per axis; an axis whose radius is zero is not blurred)
and clamping each to a fixed `MaxFilterBlurStdDeviationPixels` bound so a pathologically large requested radius cannot
translate into unbounded per-pixel work. `feOffset` shifts a buffer's content by `dx`/`dy` (scaled by the element's own
transform). `feComposite` implements Porter-Duff `over` by delegating to `Surface.CompositeOver`, implements
`in`/`out`/`atop`/`xor` via one small, dedicated per-pixel premultiplied-alpha helper, and implements `arithmetic` via a
second small per-pixel helper evaluating `result = k1*i1*i2 + k2*i1 + k3*i2 + k4` for each of R/G/B/A on premultiplied
values (the one `feComposite` operator the spec itself defines on premultiplied rather than straight color), clamped to
`[0, 1]` before being un-premultiplied for storage. `feMerge` layers each `feMergeNode` child's own resolved input over
an initially transparent accumulator, in document order, via the same `CompositeOver`. `feBlend` evaluates one of
fifteen CSS Compositing Level 1 blend modes - the twelve separable modes (`normal`, `multiply`, `screen`, `overlay`,
`darken`, `lighten`, `color-dodge`, `color-burn`, `hard-light`, `soft-light`, `difference`, `exclusion`) per channel,
and the four non-separable modes (`hue`, `saturation`, `color`, `luminosity`) via the spec's exact whole-triple `Lum`/
`ClipColor`/`SetLum`/`Sat`/`SetSat` reference algorithm - then composites the blended `in` layer over `in2` using the
standard simple-alpha ("source-over") formula, mirroring the same inline premultiply/un-premultiply pattern as the
`arithmetic` operator above. `overlay` is defined as `hard-light` with its own backdrop/source arguments swapped
(`Overlay(Cb, Cs) = HardLight(Cs, Cb)`), reusing that formula rather than duplicating its multiply/screen split. Any
other, genuinely unrecognized primitive name is a tolerant no-op passthrough of its own input, still registered under
its own `result` name so later primitives can still resolve it by name. The final primitive's own output buffer is
composited onto `context.Surface` at the region's own pixel position via `Surface.CompositeOverSpan`, clipped to the
canvas's own bounds - reusing the same offset-aware compositing primitive used elsewhere in this codec, rather than
inventing new canvas-writing logic for filters. The element's own cascaded `opacity` (forced to `1.0` while
`SourceGraphic` itself is rendered, so the filter chain always evaluates against a fully-opaque source) is applied at
this same final compositing step, as a uniform per-pixel coverage multiplier passed to `CompositeOverSpan` - per SVG
semantics, `opacity` applies to the filtered result as a whole, exactly once, not to the pre-filter source paint.

Beyond that initial subset, `feColorMatrix` now implements SVG's `matrix`, `saturate`,
`hueRotate`, and `luminanceToAlpha` modes. The `matrix` form applies the full 4x5 affine color
transform against straight-alpha RGBA samples; `saturate` and `hueRotate` use their standard
SVG-derived matrices; and `luminanceToAlpha` zeroes the color channels while computing alpha from
the same shared luminance coefficients this codec already uses for luminance masks. Missing or
malformed `values` fall back to each type's own SVG default rather than rejecting the whole
filter.

`feComponentTransfer` remaps each channel independently through its matching `feFuncR`/`feFuncG`/
`feFuncB`/`feFuncA` child, supporting the SVG `identity`, `table`, `discrete`, `linear`, and
`gamma` transfer types with the same tolerant defaulting the rest of this codec uses: a missing
function element leaves that channel unchanged, a malformed table is treated as identity, and
every lookup ultimately clamps back to the codec's byte color range. `feMorphology` implements
`erode` and `dilate` as separable sliding-window extrema passes over a transform-scaled pixel
radius, so its cost stays linear in filter-region area rather than quadratic in neighborhood
size; a resolved radius less than or equal to zero is treated as an identity operation per SVG
semantics. `feConvolveMatrix` implements bounded 2-D convolution with parsed `order`,
`kernelMatrix`, optional `divisor`/`bias`, `targetX`/`targetY`, `preserveAlpha`, and the
supported edge modes (`duplicate`, `wrap`, otherwise transparent outside the source extent);
malformed kernel sizes tolerate by passing the input through unchanged, while an oversized
`order` is rejected as malformed input.

`feDisplacementMap` samples the displaced `in` source through the requested
`xChannelSelector`/`yChannelSelector`, scaling displacement by the primitive's `scale` and the
current transform just as `feOffset` and `feMorphology` already convert authored SVG lengths to
pixels. `feTile` now has meaningful behavior because filter evaluation records each primitive's
subregion (see *Primitive units and subregions*): each computed output is clipped to its subregion once,
generically, after the primitive-specific work finishes, and `feTile` repeats exactly that clipped upstream subregion
across the full filter region. A primitive whose inputs are standard inputs and that declares no subregion keeps the
full filter region, so filters without subregions draw exactly as before. `feDropShadow` is expressed in terms of the
existing primitives' own semantics - blur the alpha-only source, offset it, flood it with the
requested color/opacity, then composite the source graphic over that shadow - so it reuses the
same blur, offset, flood, and compositing behavior the simpler primitives had already
established.

**Primitive units and subregions.** `FilterChain` reads the filter's `primitiveUnits` once. Under the default
`userSpaceOnUse` the primitive space is user space: `PrimitiveToPixel` is the referencing element's transform and both
axes use the uniform `Scale` (`EstimateUniformScale`), exactly as before. Under `objectBoundingBox`, `PrimitiveToPixel`
prepends `ComputeObjectBoundingBoxMap(ReferenceBounds)` (the fill box), and `ScaleX`/`ScaleY` are the pixel lengths of
one unit on each axis, so `stdDeviation` (one number or an x/y pair, now read per axis in both modes), `dx`/`dy`,
`radius` and the displacement `scale` are fractions of the box on their own axis, and a light's `x`/`y`/`pointsAt` map
through `PrimitiveToPixel` with `z` scaled by `LengthScale` (`sqrt((ScaleX^2 + ScaleY^2) / 2)`, the normalized diagonal,
as Chromium resolves it). `surfaceScale` and `feTurbulence`'s `baseFrequency` stay in user space, as Edge draws them.
Each primitive gets a subregion (Filter Effects 1, filter primitive subregion): `ResolveDefaultPrimitiveSubregion` takes
the union of the subregions of the inputs it references (`FilterChain.SubregionOf`), the filter region for a standard
input (`SourceGraphic`, `SourceAlpha`, or an unknown name that falls back to the source), and the filter region for
`feFlood`, `feImage`, `feTurbulence`, an `feMerge` with no node, and `feTile`. `ResolvePrimitiveSubregionPixelBounds`
applies the declared `x`/`y`/`width`/`height` in primitive units (a user length, a percentage of the viewport under
`userSpaceOnUse`; a fraction or percentage of the box under `objectBoundingBox`), each omitted or unparseable one taken
from the default subregion mapped back into primitive units, maps the rectangle through `PrimitiveToPixel`, and takes
its pixel bounds rounded outward (a value within 1e-3 of a whole pixel snaps to it) and clamped to the filter region; a
zero or negative size gives an empty subregion. A primitive that declares a subregion gets a clipped copy
(`ClipPrimitiveOutputToSubregion`, charged one work unit in `CountFilterPrimitiveWorkUnits`); a new output whose default
subregion is smaller than the filter region is cleared outside it in place (`ClearOutsideSubregion`, no allocation), and
a pass-through keeps its input. Under a rotation the subregion is its bounding box, as the filter region is.

`feImage` supports both forms SVG uses in practice. A raster/data-URI `href` reuses the same
image-decoding helpers already introduced for Phase 4's standalone `<image>` element support: the
payload is decoded through the existing raster codec resolution path, sampled into the
primitive's own subregion, and fitted with the same `preserveAspectRatio` handling this codec
already applies to `<image>`. An element-reference `href="#id"` instead renders the resolved SVG
element into an offscreen surface covering the primitive's own subregion, reusing the existing
`RenderElement` traversal rather than introducing a second element-rendering path. Because this
form can recurse back into normal SVG rendering, it reuses the existing `MaxUseDepth` guard
before descending, and it also charges the shared `FilterWorkBudget` before allocating the nested
offscreen surface. Two new attribute-value sanity caps round out this phase's resource-safety
work: `feConvolveMatrix` rejects `order` values above `MaxConvolveMatrixOrder` (25) and
`feMorphology` rejects a resolved pixel radius above `MaxMorphologyRadiusPixels` (250) with
`InvalidDataException`, matching the codec's existing malformed-input policy for absurd
single-attribute values, while the aggregate per-filter and cumulative filter work budgets remain
tolerant fallback paths that simply render unfiltered once the requested total work is too high.
A primitive that declares an explicit `x`/`y`/`width`/`height` subregion allocates one further
region-sized copy when its output is clipped (`ClipPrimitiveOutputToSubregion`); the work-unit
count behind both the per-filter check and the cumulative charge adds one unit for each such
primitive, so every surface counted by `EffectSurfacesAllocated` is also charged. The filter's own
content buffer is likewise one further unit on top of the primitive units (and one more when a
resolved input references `SourceAlpha`, which builds a shared alpha buffer - any primitive's `in`,
`in2` of `feComposite`/`feBlend`/`feDisplacementMap`, or an `feMergeNode`'s `in`, exactly the inputs the
executor resolves); these fixed units are added
in `ComputeEffectsPipelineWorkUnits` and deliberately are not part of the primitive count, so they never
count toward `MaxFilterPrimitivesPerFilter`. The charge therefore covers every filter surface:
content, `SourceAlpha`, clip-path/mask buffers, primitive outputs and subregion clip copies.

`feDiffuseLighting` and `feSpecularLighting` relight a surface described by SourceAlpha (or
another primitive's own alpha channel) as if it were a bump map. Both share a single surface-normal
estimation helper that approximates the local surface gradient with the SVG specification's own
3x3 Sobel kernels, selecting one of nine literal kernel-pair variants (the interior case, each of
the four edges, and each of the four corners) by pixel position so no branch needs to
special-case out-of-bounds neighbor reads. A shared light-source resolver produces a per-pixel
light vector `L` and color from whichever of `feDistantLight`, `fePointLight`, or `feSpotLight`
child element is present; `feSpotLight` additionally attenuates by its `pointsAt`-derived cone
direction, cutting off entirely past its own `limitingConeAngle` and otherwise raising `-L.S` to
its own `specularExponent`. `feDiffuseLighting` computes SVG's Lambertian formula,
`output = kd * (N.L) * lightColor`, clamped to non-negative `N.L`, and always emits a fully opaque
result (`alpha = 1.0`) per specification. `feSpecularLighting` computes SVG's Blinn-Phong formula,
`output = ks * pow(N.H, specularExponent) * lightColor` where `H = normalize(L + E)` and
`E = (0, 0, 1)`, but - unlike every other primitive in this codec, which either preserves or fully
replaces alpha - its own output alpha is the maximum of its own computed R/G/B channels rather
than a constant, matching the specification's own definition of specular alpha.

`feTurbulence` implements the SVG specification's own reference Perlin-noise algorithm verbatim,
rather than substituting a different noise function, because no independent golden-pixel
reference exists for this primitive - the specification's own permutation-table initialization
(seeded by the Park-Miller minimal-standard PRNG) and `noise2`/`turbulence` functions are the only
available fidelity anchor. `type="turbulence"` uses the raw signed noise sum directly, while
`type="fractalNoise"` remaps it to `(noise + 1) / 2`; both honor `baseFrequency` (independent x/y
components), `numOctaves` (defaulting to `1`, capped by `MaxTurbulenceOctaves`), and `seed`,
computing an independent noise field per output channel via the specification's own per-channel
gradient-table offset. `stitchTiles="stitch"` is parsed but not implemented: this codec tolerantly
falls back to `noStitch` behavior in that case (documented in the source's own XML doc comments)
rather than throwing, consistent with this codec's general policy of degrading gracefully on
unsupported attribute values instead of rejecting an otherwise-renderable document. A third
attribute-value sanity cap, `MaxTurbulenceOctaves` (32), rejects excessive `numOctaves` values
with `InvalidDataException` and charges `feTurbulence`'s resolved octave count through the same
`FilterWorkBudget` mechanism used by `feConvolveMatrix`'s kernel area, alongside the existing
`MaxConvolveMatrixOrder` and `MaxMorphologyRadiusPixels` caps.

**Group-level filters.** A `filter` attribute on a `g`/`symbol` reference or `use` element
(`RenderFilteredGroup`) reuses the same per-shape pipeline above - offscreen render, primitive
chain, final composite - applied to the group's *combined* subtree instead of a single element's
own content. Because the filter region must be computed before anything is rendered (the region
determines the temporary buffer's own size), and a group has no single `Path` to call
`GetBounds()` on, a dedicated bounds-only pre-pass (`ComputeSubtreeLocalBounds`) mirrors
`RenderElement`'s own dispatch switch - recursing into the same element kinds
(`g`/`symbol`/shapes/`text`/`use`), honoring the same `MaxElementDepth`/
`MaxTotalRenderedElements`/`MaxUseDepth` guards - but only accumulates each descendant's own
transformed boxes (via `Rect.Union`) rather than painting anything. It returns two boxes
(`SubtreeBounds`): the painted box (stroke, marker content and nested filter regions included),
which sizes a clip-only buffer, and the geometry box (the union of the descendants' fill geometry,
without stroke, markers or nested filter regions - the group's object bounding box per SVG 2), on
which the group's own filter or mask region and its objectBoundingBox clip or mask content are laid
out. Because this pre-pass
necessarily re-visits the same subtree the real render pass below visits again immediately
afterward, `RenderFilteredGroup` always runs it against a fresh, local, independently bounded
scratch `totalElements` counter and `GeometryWorkBudget` instance - never the real
per-`Load`-call counter/budget `RenderElement` itself threads through - so this bounds-only
pre-pass can never permanently consume any of the real resource ceiling the render pass (and
every other filtered shape/group in the document) also needs; the same fixed ceiling constants
still bound the pre-pass's own work against a pathologically large subtree, just via a
call-scoped instance rather than the shared one. Resetting those local-scratch ceilings on every
invocation, however, leaves a distinct resource-safety gap open: a document with many levels of
nested filtered `g`/`symbol`/`use` elements, each wrapping a large subtree, causes each nesting
level's own `RenderFilteredGroup` call to re-walk an overlapping portion of that same subtree
(the real render pass only descends into a nested filtered group's own content after that
group's *own* pre-pass has already walked it once more), so total pre-pass work grows with
`depth * subtree-size` even though every individual invocation's own element count stays
comfortably under `MaxTotalRenderedElements`. A third, cumulative, per-`Load`-call
`BoundsPrePassWorkBudget` closes this gap the same way `FilterWorkBudget` closes the analogous
"one filter, many references" gap: a single shared instance (never one of the fresh local-scratch
instances above) is threaded down to every `RenderFilteredGroup`/`ComputeSubtreeLocalBounds`/
`ComputeMarkerContentLocalBounds`/`ComputeOneMarkerLocalBounds` call for the whole document,
charged once per element visited by any bounds pre-pass, and once its running total would exceed
a fixed `MaxCumulativeBoundsPrePassWork` ceiling (1,000,000 - ten times
`MaxTotalRenderedElements`, generous enough that a real document with a modest few levels of
nested filtered groups is never rejected), `ComputeSubtreeLocalBounds` throws
`InvalidDataException` - the same throwing convention (and the same call site) as its own existing
`MaxElementDepth`/`MaxTotalRenderedElements` per-invocation guards, rather than the tolerant
per-filter fallback `FilterWorkBudget`/`MaxFilterPrimitiveWorkUnits` themselves use, since this
budget bounds the same kind of "this pre-pass walk is too expensive" condition those per-invocation
guards already treat as a hard rejection. That per-visit charge alone, however, only counts how
many elements a bounds pre-pass visits, never how expensive parsing any one of those elements'
own geometry actually is: a single `path`/`polyline`/`polygon`/`text` element with an enormous
`d`/`points`/text value, nested under many levels of filtered groups, would otherwise have that
same enormous geometry fully re-parsed once per nesting level (each level's own
`RenderFilteredGroup` pre-pass re-visits it, and each individual invocation's own fresh
`GeometryWorkBudget` never accumulates across invocations to catch the repetition) - real CPU cost
proportional to `depth * geometry-size` that neither `MaxCumulativeBoundsPrePassWork` nor any
per-invocation `GeometryWorkBudget` bounds. `BoundsPrePassWorkBudget` therefore also exposes a
second, geometry-weighted charge (`ChargeGeometry`), called from `ComputeSubtreeLocalBounds`'s
`path`/`polyline`/`polygon`/`text` cases using each element's own `d`/`points` attribute character
count (or text character count) as a cheap proxy for its re-parse cost - charged upfront, before
the corresponding `Build*Path` call actually re-parses that geometry, in addition to (never
instead of) the existing per-invocation `GeometryWorkBudget` charge for the same element. Once the
running geometry-weighted total would exceed a fixed `MaxCumulativeBoundsPrePassGeometryWork`
ceiling (2,000,000 - ten times `GeometryWorkBudget`'s own 200,000-unit per-invocation ceiling,
mirroring the same "10x a single operation's own ceiling" precedent used elsewhere in this class),
`ComputeSubtreeLocalBounds` throws `InvalidDataException` identically to its element-visit
counterpart above. A `line`/`polyline`/`polygon`/`path` descendant's
own placed marker content (`marker-start`/`marker-mid`/`marker-end`) is folded into this pre-pass
too (`ComputeMarkerContentLocalBounds`/`ComputeOneMarkerLocalBounds`, sharing
`TryComputeMarkerContentTransform` with `RenderOneMarker`'s own placement math so the two can
never diverge): the real render pass paints marker pixels onto whatever surface is current, which
for a group with a clip path alone is the offscreen buffer this pre-pass's painted box sizes (a
filter or mask region is laid out on the geometry box instead, and clips what lies outside it, as
in browsers), and a marker
commonly extends beyond its host shape's own stroke-expanded outline (arrowheads being the
canonical example), so omitting that geometry would size the buffer too small and silently clip
the marker's own pixels. A bare `marker` element encountered directly by the ordinary element walk
is still excluded, unchanged: `marker` remains a `NonRenderingElements` member, and this pre-pass
only ever recurses into a `marker` element's own content when a shape's own
`marker-start`/`marker-mid`/`marker-end` attribute resolves to it, exactly mirroring
`RenderMarkers`/`RenderOneMarker`'s own recursion trigger. A descendant that itself carries a
resolvable `filter` attribute (a shape/`text` element, or a nested `g`/`symbol`/`use` rendered as
its own filtered unit via a nested `RenderFilteredGroup` call) contributes its own filter's
expanded output region (`ApplyOwnFilterToLocalBounds`/`ComputeFilterRegionLocalBounds`, a
pixel-rounding-free local-space variant of `ComputeFilterRegionPixelBounds`'s own region
computation) instead of its raw geometry bounds, mirroring the exact same "would this filter
actually apply, or tolerantly fall back to unfiltered rendering instead" decision
`RenderFilteredShape`/`RenderFilteredGroup` themselves make - a zero-primitive filter, or a filter
region that cannot be computed, falls back to that descendant's own raw bounds instead, so the
pre-pass and the real render pass that follows it never disagree about whether a given
descendant's filter will actually apply. Without this, an outer clipped group's own offscreen
buffer would be sized only from its descendants' raw geometry, silently clipping any nested
filtered descendant's own filter output that extends beyond its raw geometry (for example a
`feFlood` or an enlarged filter region) before the outer filter chain or final composite ever saw
it. `ApplyOwnFilterToLocalBounds` also falls back to that descendant's own raw bounds - rather
than its filter-expanded region - whenever the expanded region's own pre-transform local-space
size is already so large (compared directly against `MaxCoordinateMagnitude`) that it is virtually
certain to still be rejected by `ComputeFilterRegionPixelBounds`'s own pixel-space
`MaxCoordinateMagnitude` check once the real render pass eventually transforms it into actual
pixel space: without this, a descendant filter that is pathologically oversized and therefore
guaranteed to fall back to unfiltered rendering at real render time could still inflate this
pre-pass's own combined bounds enough to trip an *outer* ancestor filter's own real pixel-space
rejection checks, incorrectly skipping a perfectly reasonable outer filter purely because of an
inner descendant filter that was never actually going to apply. This is a deliberately
conservative approximation, not a precise predictor (the ancestor's own further transform, not
yet known at this point in the pre-pass, is never composed into the comparison), erring toward
never rejecting a borderline-reasonable region so a filter that would genuinely survive the real
check is never under-sized here. The resulting combined local-space bounds are then fed through the same
`ComputeFilterRegionPixelBounds` used for single shapes
(refactored to accept a `Rect` directly, so both call sites share one region-computation core),
and the same per-filter/cumulative work-budget guards apply identically - a group's filter region
can be pathologically large or its combined primitive-count × region-area cost excessive in
exactly the same ways a single shape's can, so no separate resource-safety mechanism was needed.
If the bounds pre-pass finds no renderable content at all (an empty group), or the filter
reference is missing/invalid, or any resource-safety guard rejects the filter, the group falls
back to rendering its children directly and unfiltered - the same tolerant fallback convention as
every other filter resource bound. When the filter is accepted, the group's subtree is rendered a
second time into the region-sized temporary surface (with the group's own `opacity` forced to
`1.0`, mirroring the single-shape convention, so the filter chain evaluates against fully-opaque
source content), the primitive chain evaluates identically to the single-shape case, and the
filtered result is composited back onto the canvas with the group's own `opacity` applied at that
final step - transform applies to the group as a whole via the transform already baked into the
region computation and the offscreen render; `clip-path`/`mask`, when present on the same
element, are applied to that offscreen content before the filter chain runs (see *Clipping and
Masking* below for the full clip/mask algorithm and how this ordering was generalized across both
the single-shape and group entry points).

**Clipping and masking.** A directly renderable shape/`text` element's, or a `g`/`symbol`
reference/`use` element's, own `clip-path`/`mask` presentation attributes (each `url(#id)`,
resolved through the same id index and dangling-reference tolerance as a gradient `fill`/`stroke`
reference above, and each tolerant of a reference that resolves to a well-formed element which is
not literally a `clipPath`/`mask`, mirroring `filter`'s own wrong-element-type tolerance) are
resolved alongside `filter` at the same two entry points (`RenderShapeWithEffects`/
`RenderGroupWithEffects`, generalized from the pre-existing per-shape/per-group filter-only
pipeline) and applied, in document order, to that element's own pre-filter offscreen content:
geometry → fill/stroke → clip → mask → filter → group opacity - the same ordering the SVG
rendering model specifies, so an element combining `filter` with `clip-path`/`mask` has its
filter chain evaluate against the already-clipped-and-masked result, not the raw, unclipped
geometry.

*Clip-path.* `ApplyClipPath` builds a fresh `coverage` `Surface` the same size as the element's
own offscreen content, then rasterizes each direct child of the referenced `clipPath` element
(`rect`/`circle`/`ellipse`/`polyline`/`polygon`/`path`/`text` only - see the out-of-scope list
above for excluded child kinds) as opaque white directly onto that same buffer via
`PathFiller.Fill`, honoring each child's own `clip-rule` (`nonzero`/`evenodd`). Painting every
child directly over the same buffer, rather than computing an explicit path union, naturally
realizes "union of children" with no separate union step: a pixel covered by any child ends up
opaque regardless of how many children cover it. `ApplyCoverageClip` then multiplies the
element's own content's alpha channel by the coverage buffer's own alpha per pixel (255 →
unchanged, 0 → forced to zero, else linearly scaled) - a hard geometric clip realized as an
alpha-buffer intersection, since no native clip-region primitive exists on `Canvas`/`Surface`
(confirmed by inspection before implementation - only alpha-multiply compositing primitives are
available) - functionally equivalent to a true geometric clip for this codec's purposes, since
every subsequent compositing step in this codec already operates per-pixel on `Surface` alpha
data rather than through a vector clip stack. `clipPathUnits` (default `userSpaceOnUse`) governs
which coordinate system the `clipPath` element's own children are read in: `objectBoundingBox`
prepends an object-bounding-box-to-local-space map (`ComputeObjectBoundingBoxMap`, the same
helper gradients already use for `gradientUnits="objectBoundingBox"`, generalized here to accept a
`Rect` directly rather than only a `Path`) ahead of the element's own transform; the default,
`userSpaceOnUse`, resolves children directly in the referencing element's own local space with no
such prepended map.

*Mask.* `ApplyMask` renders the referenced `mask` element's own children through the *ordinary*
`RenderElement` recursive walk (not direct rasterization, unlike clip-path) into a fresh
`maskSource` `Surface`, then `ApplyLuminanceMask` multiplies the element's own content's alpha by
each mask pixel's own computed luminance (the standard sRGB coefficients
`0.2125*R + 0.7154*G + 0.0721*B`, itself scaled by that mask pixel's own alpha) - the
SVG-specification-default mask mode; `mask-type`/`mask-mode: alpha` is not implemented (see the
out-of-scope list above). Rendering mask content through the ordinary element walk, rather than a
bespoke rasterizer, is a deliberate asymmetry with clip-path: it means mask content can itself
freely use `clip-path`/`mask`/`filter` with no special-casing, and - just as importantly - it
means a mask-reference cycle (an element's `mask` whose own content transitively re-references an
ancestor element's `mask`) is already caught by the pre-existing `MaxElementDepth` guard
`RenderElement` enforces on every recursive descent, needing no new, dedicated depth counter of
its own. Clip-path children, rasterized directly rather than walked, have no equivalent
protection and so instead rely on a flat `MaxClipPathShapesPerClipPath` (256) ceiling on a single
`clipPath` element's own direct child count - and, since a `clipPath` element's own children are
never themselves resolved for a further nested `clip-path`/`mask` reference (see the out-of-scope
list above), a clip-path reference cannot cycle in the first place, so it needs no analogous
cycle guard. `mask`'s region box (`maskUnits`/`x`/`y`/`width`/`height`, default
`objectBoundingBox`) and its content's own coordinate system (`maskContentUnits`, default
`userSpaceOnUse`) are two independent attributes, resolved independently
(`ComputeMaskRegionLocalBounds` for the former, the same `clipPathUnits`-style
object-bounding-box-map prepending for the latter) rather than one being conflated with or
overriding the other - a distinction the SVG specification itself draws and this implementation
preserves. Under the default `maskUnits="objectBoundingBox"` each of `x`/`y`/`width`/`height` is a fraction
of the reference bounds, evaluated with the `Fraction` axis (a plain `%` is a fraction of 1, a math
expression may be a number or a length/percentage, so `calc(10% + 5%)` and `calc(0.1 + 0.2)` work
while `calc(10% + 0.1)` mixes a percentage and a number, is invalid and falls back to the default
region). Under `maskUnits="userSpaceOnUse"` the value is an absolute local-space coordinate, a
number-typed math result (`calc(1 + 1)`) is user units like a literal (SVG 2 *Types* 4.2), and a
percentage - plain or inside a math function - resolves against the current viewport on the
attribute's own axis (width for `x`/`width`, height for `y`/`height`), as for gradients and patterns
(see *Percentage-Based Geometry Resolution* above); this replaces the earlier simplification that
resolved such a percentage against the reference bounds. An omitted, empty or unparseable attribute
takes its initial value (`-10%`, `-10%`, `120%`, `120%`) on the same basis as an explicit
percentage in the active mode: the reference bounds under `objectBoundingBox`, the current viewport
under `userSpaceOnUse` (one reader, `ReadEffectRegionValue`, serves all four attributes).

*Resource safety.* Both clip and mask reuse `FilterWorkBudget` (not a separate budget class) for
their own offscreen-buffer allocation charge - a deliberate judgment call rather than the
originally-considered new `EffectWorkBudget` class, because clip/mask offscreen-buffer allocation
is the exact same "region-area × content-count" cost shape `FilterWorkBudget` already bounds for
filter application, and reusing one cumulative ceiling across all three effects (rather than
three independent ceilings that could each individually permit a third of a document's total
offscreen-allocation budget) keeps one resource dimension's ceiling from being exhausted by
"legitimate reuse" spread across unrelated attributes. The single `TryCharge` call each of
`RenderShapeEffectsPipeline`/`RenderGroupWithEffects` makes before allocating its own "content"
buffer (via the shared `ComputeEffectsPipelineWorkUnits` helper) charges one region-area unit for
every offscreen buffer this element will actually allocate - the "content"/`SourceGraphic` buffer
always (and, when a filter applies, one unit per filter primitive output and subregion clip copy plus one for
`SourceAlpha` if referenced), plus one additional region-area unit each for `ApplyClipPath`'s own `coverage` buffer and
`ApplyMask`'s own `maskSource` buffer when a clip-path/mask respectively applies - so an element
combining clip-path and mask (or either with a filter) is charged for every buffer it allocates,
not just one. A mask region whose pixel-space dimensions
would exceed `Surface.MaxDimension` is rejected the same way an oversized filter region is,
tolerantly falling back to unmasked rendering rather than attempting an oversized allocation -
inherited for free from the same `ConvertLocalRegionToPixelBounds`/region-computation
generalization filter regions already used, now shared via `ResolveEffectsRegionPixelBounds` (see
**Region precedence** immediately below).

*Region precedence.* When more than one of `filter`/`clip-path`/`mask` are present on the same
element, `ResolveEffectsRegionPixelBounds` decides whose region sizes the shared offscreen
buffer(s): the filter's own region wins if a filter is present (`ComputeFilterRegionPixelBounds`, honoring
`filterUnits`); otherwise
the mask's own region (`ComputeMaskRegionPixelBounds`, properly honoring `maskUnits`) if a mask is
present; otherwise (clip-only, no mask or filter) the plain painted/stroke-expanded content
bounds with no `-10%/120%` filter-style expansion. Filter and mask regions, and the
`EffectsTarget.ReferenceBounds` that `objectBoundingBox` clip and mask content map onto, use the
object bounding box (fill geometry, no stroke); only the clip-only buffer uses the painted box. A
`maskUnits="userSpaceOnUse"` region does not depend on the box, so it is not rejected when the box
has no width or no height. Extracting this precedence into one shared
helper - rather than duplicating an equivalent three-way conditional at both the single-shape and
group entry points - was also what resolved a `SonarAnalyzer` nested-ternary violation the
straightforward inline version of this logic triggered at each call site.

**Pattern paint-server.** A `fill`/`stroke` of `url(#id)` referencing a `pattern` element (resolved
through the same id index and dangling-reference/wrong-element-type tolerance as a gradient
`fill`/`stroke` reference above) is painted as a repeating tiled fill, entirely within
`SvgRenderSupport.Patterns.cs`, dispatched from `RenderFill`/`RenderStroke` *before* their existing
`ResolvePaint` call - a purely additive branch that leaves every pre-existing solid-color/
gradient/`none`/dangling-reference code path byte-identical. A `pattern` paint is deliberately
*not* modeled as a `Drawing.Gradient` subtype: `Gradient`'s own constructor is `private protected`,
closing that hierarchy to exactly `LinearGradient`/`RadialGradient` by design, because
`GradientEvaluator`/`ScanlineRasterizer`'s own `Fill(Surface, Path, Gradient, ...)` entry point
pattern-matches exhaustively on those two subtypes alone; extending that closed hierarchy for
`pattern` would also require threading `RenderContext`/recursion state (the id index, fonts,
work budgets, element depth) into the `Drawing` namespace, which today has zero dependency on
`Codecs.Svg` concepts. `Drawing` remains untouched by pattern support - `pattern` is instead its
own, entirely manual, `SvgCodec`-layer per-pixel tile-sampling loop, the same architectural choice
Phase 2's `clipPath`/`mask` support already made for its own manual `Surface` operations rather
than extending `Drawing`.

Rendering proceeds in four stages. First, `RenderPatternFill` resolves the pattern's own tile
rectangle (`x`/`y`/`width`/`height`, `patternUnits` default `objectBoundingBox` reusing the same
`ComputeObjectBoundingBoxMap`/`GetGradientCoordinateOrDefault` helpers gradients already use) and
composes the grid-to-pixel transform as `patternTransform * bboxMap * elementTransform`, tolerant
of a non-invertible/non-finite result (mirrors `BuildGradient`'s own `IsFiniteTransform` check) or
a non-positive tile size, in either of which cases the fill/stroke tolerantly paints nothing.
Second, the tile's own pixel size is computed by reusing `ConvertLocalRegionToPixelBounds` (the
same helper filter/mask regions already use for their own pixel-space sizing/`Surface.MaxDimension`
enforcement - see `MaxPatternTileDimension`'s remarks), and a fresh tile-sized `Surface` is
rendered by walking the resolved content element's own children through the *ordinary*
`RenderElement` recursion (not a bespoke, feature-limited renderer) with `elementDepth + 1` -
exactly the deliberate asymmetry Phase 2's `mask` support already established over `clipPath`'s
direct rasterization, letting tile content freely use `clipPath`/`mask`/`filter`/nested `pattern`s
with no special-casing, and meaning a pattern-content reference cycle is already caught by the
pre-existing `MaxElementDepth` guard with no new, pattern-specific depth constant. `viewBox`/
`preserveAspectRatio` on the `pattern` element itself, when present, fits content into that tile
buffer via `ComputePreserveAspectRatioFit` (verbatim reuse of the same helper already used for
`<svg>`/`<symbol>`/`<marker>`), taking precedence over `patternContentUnits` when both are
present; otherwise, `patternContentUnits` (default `userSpaceOnUse`) is resolved independently of
`patternUnits` - the content has its origin at the tile's own origin `(x, y)` (SVG 2, Paint Servers
14.3.2), so a content coordinate is scaled by the size of the referencing element's own *whole* bounding box (for
`objectBoundingBox`, `ComputeObjectBoundingBoxMap` without its translation) or left as-is (for `userSpaceOnUse`), then
back through the scale of the tile placement transform's inverse into the tile buffer's pixel space - so
`patternContentUnits="objectBoundingBox"` always scales by the whole referencing shape, never re-normalized to an
individual repeated tile's own smaller sub-range, and neither the position of the box nor the `x` and `y` of the tile
move the content relative to the tile, exactly mirroring how `maskContentUnits` and `patternUnits` are each resolved as
genuinely independent attributes elsewhere in this codec. Third, `SampleTileIntoRegion` samples
the rendered tile buffer into a region-sized destination, one destination pixel at a time: each
pixel's own center is inverse-transformed back into grid space, wrapped (modulo) into the tile's
own `[0, width) x [0, height)` extent via `WrapCoordinate`, rescaled into the tile buffer's own
pixel coordinates, and sampled according to the tile scale: exact nearest lookup when the tile is drawn at about one
device pixel per tile pixel (within 5 percent), wrapped bilinear when magnified, and an `Area`-resized copy of the tile
(disposed after the fill) when minified (the sampling step is internal so that unit tests can exercise
each scale regime directly) - new, isolated, well-commented arithmetic with no existing
precedent to reuse, since this is a pure C# rasterizer with no native tiled/bitmap-shader
primitive of any kind. That sample's own alpha is then multiplied by a freshly rasterized
antialiased fill/stroke coverage buffer (`PathFiller.Fill` into a fresh `Surface`, the same
approach `ApplyCoverageClip` already uses, generalized here to a fractional, not merely binary,
coverage-multiply since this buffer also carries the sampled tile's own color). Fourth, the
result is composited onto the real canvas via `CompositeFilterResultOntoCanvas` (verbatim reuse,
applying the combined `fill-opacity`/`stroke-opacity`/cascaded-`opacity` multiplier uniformly).

*Resource safety.* Because no rendered-tile cache exists (a tile's own pixel size and content
mapping both depend on the *referencing* shape's own bounding box, so a naive per-pattern-element
cache would be incorrect across differently sized referencing shapes), every pattern fill/stroke
re-renders its own tile from scratch - bounded, not by a cache, but by reusing `FilterWorkBudget`
(the same cumulative budget class filter/clip-path/mask application already charges, rather than
a new, parallel budget class) for `1 * (tileArea + regionArea)` work units, charged before either
offscreen buffer (the tile buffer, the region-sized coverage/result buffers) is allocated. A
decline tolerantly falls back to painting nothing - matching `ResolvePaint`'s own
dangling-reference tolerance - never a hard exception, since a pattern is a paint-server, not a
required effect: an over-budget pattern fill degrading to "no paint" is analogous to a
dangling/unsupported paint reference, whereas clip-path/mask's own budget decline instead falls
back to "paint normally, ignoring the effect" (there being no equivalent "ignore the paint
entirely" fallback available for a required fill/stroke color).

**Image.** An `image` element's `href`/`xlink:href` (resolved via the same `GetHrefAttribute`
helper the `use`/`pattern`/gradient `href` chains already use) is rendered entirely within
`SvgRenderSupport.Image.cs`, dispatched from `RenderElement`'s own switch alongside every other directly
renderable element, and integrated through `RenderShapeEffectsPipeline`'s own generalized entry
point so `clip-path`/`mask`/`filter`/opacity apply automatically with no special-casing - unlike
every other effects-capable element, `RenderImageWithEffects` has no "no effects present" fast
path, since an `image` element always needs its own region-sized decode-and-sample pass
regardless of whether any effect is present. The codec itself decodes only an `href` of the form
`data:<mime-type>;base64,<payload>`; `TryParseDataUri` requires the literal
`;base64,` token and rejects a percent-encoded or plain-text `data:` payload, or a
`data:image/svg+xml` payload, as an out-of-scope no-op, and an external file
path/URL is a no-op unless the caller supplied an `ImageResolver` (see *Image Resolver* below and
the out-of-scope list above for the full rationale behind each).

*Image Resolver.* `SvgLoadOptions.ImageResolver` (`IImageResolver?`, default `null`) is the only way an
external reference is ever loaded, so the codec itself still performs no I/O: a host that opts in decides
what the resolver may reach (`FolderImageResolver` of the core package reads through `FileReferenceResolver` under
`FolderImageResolverOptions.FileAccess`, a `FileAccessPolicy`: `AllowAll` by default, confinement opt-in with
`UnderRoots`/`NoSymlinks`). The codec never caches a picture: every element and every load calls the
resolver again, so a resolver backed by a live source gets a fresh request each time. `RenderImageWithEffects` first
validates the placement size, then
`ClassifyImageHref` classifies the trimmed `href`: empty or a same-document `#fragment` is a no-op; a
`data:` URI (valid or not - a malformed one is never passed on) takes the data path; anything else
takes the resolver path when a resolver was supplied and is a no-op otherwise. Both paths converge on
a deferred `ImageLoad` (extra work units plus a loader), so the work-budget charge, the
fit/sample/effects pipeline, and the disposal of the loaded surface (`using`) are shared.

The resolver path computes the pixel size, which `Resolve(href, pixelWidth, pixelHeight)` receives, with
`ComputeImageDevicePixels`: the placement `width` and `height` in their own user space, times the largest singular value
`s` of the linear part of the composed transform (`s = sqrt((S + sqrt(S^2 - 4 det^2)) / 2)`, with `S` the sum of the
squares of the four entries and `det` the determinant), rounded up (with a 0.001 tolerance against floating-point noise)
and clamped to 1 through `Surface.MaxDimension` - when the larger side would exceed `Surface.MaxDimension`, both sides
are first scaled down together, so the request keeps the placement's aspect. As in SVG, the picture is laid out in its
own viewport (`x`, `y`, `width`, `height`, `preserveAspectRatio`) in user space and the full transform then maps that
viewport to the device (`imageToPixel = fit * translate(x, y) * transform`), so the request has to have the placement's
own aspect: the transformed edge lengths have a different aspect under a skew or a non-uniform scale (`scale(2,1)` turns
100 x 50 into 200 x 50), and a vector source would letterbox its content into such a box before the fit letterboxed it
again, so it would come out smaller and squashed. Using the largest stretch keeps the most stretched direction crisp;
the less stretched one is minified by the sampler. For the identity, a uniform scale and a rotation `s` equals the
transformed edge length, so those requests are unchanged; under a skew or a non-uniform scale the requested area grows
by `s^2 / |det|` (about 1.8 for `skewX(30)`, 2 for `scale(2,1)`) and is charged as usual. This is the size at which a
vector source should be drawn to look crisp. The charge against the shared `FilterWorkBudget` is the effects-pipeline
units plus the
requested pixel area plus `ResolverCallOverheadUnits` (100,000), made *before* the call; a declined charge skips the
call. With the 50,000,000-unit cumulative budget that allows fewer than 500 calls per document, which bounds `use`
fan-out. After the call, a returned surface larger than requested is charged for the extra pixels; a declined charge
disposes it and draws nothing. That after-the-fact charge is only the defense against a resolver that returns more than
it was asked for: it cannot undo the allocation. The memory is protected by the resolver, which refuses a picture that
exceeds its own pixel budget (`FolderImageResolverOptions.MaxDecodedPixels`) before it is allocated (a raster is checked
from its header), reporting `svg-image-too-large` and returning `null` here; the requested size passed to it never
exceeds `Surface.MaxDimension` per side. The surface then follows the data-URI route (`preserveAspectRatio`,
`image-rendering`, clip/mask/filter/opacity) and is disposed by the codec.

*Error policy.* A `null` result is a tolerant no-op, exactly like an undecodable data URI. An
exception thrown by the resolver propagates to the caller unchanged: the codec's tolerance is for
untrusted *document* content, while the resolver is trusted *host* code whose failures would
otherwise be hidden (and the tool needs a `ToolException` to reach the user intact). The one guard is
`FormatException`, which `LoadCore` converts to "invalid numeric data" for the document; the resolver
call wraps it in an `InvalidOperationException` so a host error is not mislabeled as bad SVG data. `LoadCore`
disposes the output `Surface` it allocated on every exceptional exit (the resolver's exception included) and
rethrows, so the exception type is preserved and no surface is leaked.
`feImage` does not use the resolver: its primitive-subregion path is separate, and an external
`feImage` href stays a no-op (a possible follow-up).

*Decode dispatch.* `ResolveRasterDecoder` maps the parsed MIME type through the core
`ImageFormats.FromMediaType` recognizer to one of the five existing raster codecs, decoded with
`ImageDecoder.Load(Stream, ImageFormat)` (a thin dispatcher over each codec's own `Load(Stream)`) -
`image/png` → `PngCodec`, `image/jpeg` → `JpegCodec`, `image/bmp` → `BmpCodec`, `image/tiff` →
`TiffCodec`, `image/gif` → `GifCodec` - with no new
decode logic of any kind: the base64 payload is decoded to raw bytes, wrapped in a
`MemoryStream`, and handed to that codec's own `Load`. `image/svg+xml` (a nested SVG, which the
recognizer does not map to a raster format) and JPEG 2000 (which the recognizer maps but this
codec deliberately does not embed) both route to the same out-of-scope no-op as an unrecognized
MIME type, documenting the nested-SVG scope decision at the dispatch site itself.
A malformed base64 payload (`FormatException`), a raster payload the target codec's own `Load`
rejects (`InvalidDataException` - every one of the six codecs already documents this as its own
malformed/oversized-data exception), an out-of-range decoded dimension
(`ArgumentOutOfRangeException` - defense-in-depth for `Surface`'s own constructor, normally
preempted by each codec's own `Surface.MaxDimension` check), or a well-formed but unsupported
raster feature (`IOException`, which also catches the sealed `UnsupportedImageFeatureException` -
for example `Jpeg2000Codec.Load`'s own unsupported-feature rejection; `UnsupportedImageFeatureException`'s
own remarks explain why this case is not already covered by the `InvalidDataException` clause
above: it deliberately derives from `IOException` rather than `InvalidDataException`, so a caller
can distinguish "well-formed but unsupported" from "malformed" without string-matching
`Exception.Message`) are all caught at the same single
call site and treated as a tolerant per-element no-op, mirroring this codec's general
dangling/malformed-reference convention rather than aborting the whole document's rendering.

*Compositing.* Once decoded, `SampleImageIntoRegion` composites the decoded `Surface` into the
element's own placement rect - a single, non-tiled draw, deliberately simpler than `pattern`'s own
`SampleTileIntoRegion`: no `WrapCoordinate`/modulo wrap (there is exactly one draw, not a repeating
grid), and no separate fractional path-coverage multiply (the destination region *is* the
placement rect itself, with no partial-shape-coverage case to account for). `preserveAspectRatio`
(default `xMidYMid meet`) is resolved via the verbatim-reused `ComputePreserveAspectRatioFit`
helper - the same helper `<svg>`/`<symbol>`/`<marker>`/`pattern` viewBox fitting already uses -
to compute a fit transform from the decoded image's own intrinsic pixel size into the placement
rect, composed as `fitTransform * Matrix3x2.CreateTranslation(x, y) * elementTransform` (matching
this codec's established left-to-right `A * B` "apply `A` first" composition convention). Each
destination pixel within the placement rect's own pixel bounds is inverse-transformed back into
the decoded image's own pixel space and resampled through the shared engine (`SurfaceResampler.TryResampleToDevice`:
`Area` when shrinking,
`Bicubic` when enlarging) for axis-aligned placements, with an inverse-mapped bilinear fallback on a
prefiltered source for rotated or skewed ones; the `image-rendering` property (attribute, style
declaration or stylesheet, inherited) set to `pixelated`, `crisp-edges` or `optimizeSpeed` selects
`Nearest` instead, while `auto`, `optimizeQuality`, `smooth` and `high-quality` select smooth
resampling and any other (unrecognized) value is ignored, so the element inherits its parent's
setting (`feImage` always smooths) - a pixel whose inverse-transformed coordinate falls
outside the decoded image's own `[0, width) x [0, height)` extent (possible under a `slice` fit,
or simply near the fit rect's own edges) is left untouched rather than wrapped, unlike `pattern`'s
own deliberate wrap-around tiling. The result is composited onto the real canvas via
`CompositeFilterResultOntoCanvas` (verbatim reuse, applying the cascaded `opacity` multiplier
uniformly), after `ApplyClipPath`/`ApplyMask` have already been applied to it, and before
`EvaluateFilterChain` if a `filter` is also present - the same geometry → content → clip → mask →
filter → opacity ordering every other effects-capable element already follows.

*Resource safety.* `RenderImageWithEffects` charges `FilterWorkBudget` (the same cumulative budget
class filter/clip-path/mask/`pattern` application already charges, not a new, parallel budget
class) for the element's own placement-region pixel area (via the shared
`ComputeEffectsPipelineWorkUnits` helper, exactly as every other effects-capable element already
does) plus the raw base64 payload's own character length, charged before performing either the
base64 decode or the raster codec's own `Load` call - mirroring `pattern`'s own "charge before
allocate" convention, so neither a maliciously huge embedded payload nor a maliciously huge
declared placement region can drive unbounded decode or sampling work before the budget check has
a chance to decline it. A decline tolerantly falls back to rendering nothing, exactly matching
`pattern`'s own over-budget fallback (an image is itself a fill of its own placement rect, not a
required effect on some other content, so "paint nothing" is the correct fallback rather than
"render unfiltered/unmasked"). The decoded image's own pixel dimensions are separately bounded by
`Surface.MaxDimension`, already enforced by each raster codec's own `Load` method with no
additional check needed at the `image`-element call site.

#### Element/Group Nesting and Total-Element Bounds

The `use`-cycle guard above only bounds recursion that passes back through a `use` element - it
does nothing to bound a document made entirely of many levels of plain nested `g`/`symbol` groups
(no `use` involved), which would otherwise recurse the element-tree walk without limit and
eventually overflow the call stack with a `StackOverflowException` (which cannot be caught), terminating the
process outright and bypassing this codec's documented `InvalidDataException`-wrapping
error-handling policy entirely. Rendering therefore also tracks a second, independent
recursion-depth counter incremented on every element-tree descent - whether through ordinary group
nesting or through a `use` reference - and raises `InvalidDataException` once it is exceeded,
before descending any further. This mirrors the same fixed-depth-cap pattern the Fonts subsystem's
`GlyfLocaReader` unit uses to bound composite glyph nesting, applied here to bound the SVG element
tree instead.

Neither depth cap bounds *total* rendering work, only how deep any single reference chain may go.
A group legitimately (non-cyclically) referenced by several sibling `use` elements, itself
containing further such fan-out, re-renders its entire subtree once per reference - so the total
number of elements rendered grows exponentially with nesting depth even while every individual
reference chain stays well within both depth caps. This is the same class of amplification the
Fonts subsystem's `GlyfLocaReader` unit guards against with its total-resolved-component budget: a
depth cap alone does not stop a non-cyclic tree from exploding exponentially when the same
sub-tree is legitimately shared. Rendering therefore also tracks a third, independent counter - the
total number of elements rendered/visited across the whole document walk - charged before each
element is processed further, and raises `InvalidDataException` once it exceeds a fixed budget far
beyond any real-world document's element count but small enough to keep worst-case rendering
CPU/memory bounded to a small, practical amount. Every fixed counter/budget in this class
(`GeometryWorkBudget.Charge`, the total-rendered-element counter above, `BuildIdIndex`'s own
whole-document-walk counter described below) checks the new amount against the remaining budget
*before* adding it to the running total, rather than adding first and checking afterward - a
single call charging an amount large enough to make the addition itself overflow `int` cannot
therefore bypass the budget by wrapping past a small, still-under-budget-looking value. This is
defense-in-depth: given today's fixed constants, no call site can charge an amount anywhere close
to large enough to threaten an `int` overflow before the very next charge past the real budget
already throws, but the check-before-add ordering remains correct regardless of whether these
constants are ever raised in the future. The cumulative filter-work budget described in
**Filters** above (`FilterWorkBudget.TryCharge`) follows the identical check-before-add pattern,
but - because a filter's own resource cost is always tolerated with a fallback rather than treated
as a hard document-rejection condition, per the existing convention for every other filter
resource bound - reports failure by returning `false` (letting the caller fall back to unfiltered
rendering) rather than throwing.

Even the total-rendered-element budget above does not bound the size of a single element's own
content: it counts how many elements are visited, so one `path`/`polyline`/`polygon`/`text`
element with an extremely large `d`/`points`/text value would otherwise count as only a single
element while parsing or allocating an unbounded amount of geometry or text. Rendering therefore
also tracks a fourth, independent budget - the combined total of path `d` data commands,
points-list coordinate pairs, and text characters parsed across the whole document walk - charged
incrementally as each command/coordinate-pair/character is actually parsed (rather than only once
per element), so a single pathological element throws partway through parsing rather than after
its entire unbounded content has already been scanned. This budget mirrors the Fonts subsystem's
`GlyfLocaReader` unit's own total-resolved-point budget (also `200,000`), the same order-of
magnitude precedent for bounding a single pathological structure's parsing cost, applied here as
an independent combined counter across all three sources rather than one bound per source.

None of the above budgets bound a single *attribute value's* own length independent of any
element/geometry counting: `ParseNumberList` - the shared parser behind `viewBox`, every
transform function's arguments, and `stroke-dasharray` - previously appended every parsed number
to an unbounded list with no upper bound, and this attribute family is not charged against the
geometry-work budget above. `ParseNumberList` therefore also enforces a fifth, independent,
per-call budget (`10,000` numbers - deliberately an order of magnitude below the total-element/
geometry-work budgets, since this bounds a single attribute value rather than a whole document),
charged the moment each number is added rather than after the list is fully built, and rejects the
excess with `InvalidDataException` - a hard rejection, not a tolerant fallback, matching this
codec's existing convention for every other size/arity/syntax budget violation.

None of the budgets above bound the *magnitude* of an individual coordinate, only how many of them
appear. A document with only a handful of `path`/`points`/shape-geometry commands using an
extreme-but-individually-finite coordinate magnitude (for example `3e38`) counts as a negligible
amount of parsed work toward every count-based budget above, yet can still drive
`Geometry.BezierFlattening`'s per-curve recursive subdivision, and `Geometry.SvgArcConverter`'s
ellipse-center arithmetic, far out of proportion to that count - a "budget counts parsed units,
not real downstream cost" mismatch. `ParseCoordinate` (the shared parser behind every single-value
geometry/length/opacity attribute) and `TryReadNumber` (the shared parser behind path `d` data,
`points` lists, `viewBox`, and transform-function arguments) therefore both additionally enforce a
sixth, independent bound - a fixed `MaxCoordinateMagnitude` constant (`1,000,000`, roughly 100
times the largest real-world coordinate magnitude any fixture in this repository's test suite
uses) - rejecting a syntactically valid, finite value whose absolute magnitude exceeds it, with
the same `InvalidDataException`/"malformed token" convention already used for a non-finite value
at each site. This closes the flattening-cost mismatch (every coordinate feeding a curve is now
bounded to a magnitude whose square cannot overflow `SvgArcConverter`'s own arithmetic) and, as a
side effect, also makes several earlier rounds' overflow-specific regression tests (which relied
on an individual literal beyond this new bound to reach their own deeper tolerant-skip mechanism)
provably unreachable through any input `Load`/`GetInfo` can be given - see the verification
document's "Coordinate Magnitude Bound" scenario for the full list and the reachability
calculations proving this.

`MaxCoordinateMagnitude`'s enforcement above is entirely **pre-transform**: it bounds a source
literal at parse time, before any `transform` attribute has been applied. `RenderShape` calls
`Path.Transform` to bake every shape/glyph-run outline's local-space points into final pixel-space
coordinates through `Vector2.Transform` - but a `transform="scale(...)"` function's own argument
only needs to stay *at or under* `MaxCoordinateMagnitude` to pass its own parse-time check (the
comparison is strict `>`, so a literal of exactly `1,000,000` is not rejected), so an in-bound
local coordinate composed with an in-bound-but-large transform can still produce a final
pixel-space magnitude the flattening/stroking pipeline was never meant to see - a second,
independent gap from the parse-time one above, since neither individual literal involved is
itself out of bounds. `RenderShape` therefore additionally checks the transformed path's every
point (each subpath's start, and every command's `EndPoint`/`Control1`/`Control2` where
applicable) against the same `MaxCoordinateMagnitude` bound immediately after `Path.Transform`,
before entering the fill/stroke pipeline. This single check point uniformly covers every shape
this class renders - plain shapes, text/glyph runs, and arc-converted rounded-rect/ellipse
geometry alike - because arc conversion happens before, and its output is just more path commands
consumed by the same `Path.Transform` call. On failure, the whole shape is tolerantly skipped
(fill and stroke both omitted), mirroring `BuildRectPath`/`BuildEllipsePath`'s existing
tolerant-skip convention for an overflowing arc conversion, rather than the parse-time check's hard
`InvalidDataException` rejection: unlike a malformed literal (a document-authoring mistake), a huge
final magnitude can arise from perfectly valid, independently-in-bound inputs composing to a
multiplied extreme, so aborting only the affected shape - not the whole document - is the more
tolerant, consistent choice.

A closely related, but independent, gap exists for stroke width: `RenderStroke` scales the
already-validated, locally-finite `stroke-width` by the same transform's estimated uniform scale,
guarding only `!float.IsFinite(strokeWidth) || strokeWidth <= 0f` - a check that catches an
overflow-to-`Infinity` composed scale, but says nothing about a *finite-but-extreme* effective
width. A compliant, in-bound `stroke-width` (up to `MaxCoordinateMagnitude`) composed with a
large-but-finite transform scale can still yield an effective width many orders of magnitude
beyond what `PathStroker`'s offset-curve generation was ever meant to see, without ever tripping
the finiteness guard. `RenderStroke`'s guard is therefore extended to also reject when the
post-transform-scaled stroke width exceeds `MaxCoordinateMagnitude`, using the same tolerant-skip
convention (the stroke alone is omitted; the shape's fill, if any, still renders normally).
Reusing one constant for both the pre-transform (source-literal) and post-transform (final
pixel-space geometry and stroke-width) bounds keeps this fix minimal; splitting it into two
distinct constants remains possible later, without any structural change, if evidence emerges that
the two bounds should diverge.

A third, independent gap exists even when `pixelPath`'s coordinates and the effective
`strokeWidth` are both individually in-bound: `stroke-miterlimit` is validated (see
`ParseValidMiterLimit`) only against `Drawing.StrokeStyle`'s documented lower-bound contract
("finite and at least `1`"), never against any upper bound. `Drawing.StrokeOutliner`'s miter-join
synthesis (`TryCreateMiter`) only rejects a candidate miter point whose ratio to half the stroke
width exceeds `StrokeStyle.MiterLimit` - a check about the point's ratio to the stroke width, not
about the point's own absolute magnitude. An in-bound-but-large `strokeWidth` (composing with an
in-bound-but-extreme `stroke-miterlimit`, and a near-straight/near-reversed "spike" vertex whose
interior angle is only a fraction of a degree from a full reversal) can therefore still synthesize
a miter point many orders of magnitude beyond `MaxCoordinateMagnitude`, even though every
individual literal involved - each `pixelPath` coordinate, `strokeWidth`, and the miterlimit -
independently passed its own check. This does not currently cause a hang, crash, or exception (the
rasterizer's clip-bounds intersection with the canvas absorbs the resulting oversized fill
harmlessly), but it is the same class of documented-gap issue the two checks above already close,
so `RenderStroke` re-checks the actual outline `PathStroker.Stroke` synthesizes - not a guessed
upper bound on `stroke-miterlimit` itself - against `MaxCoordinateMagnitude` immediately after
stroking, reusing the same `IsWithinCoordinateMagnitudeBudget` helper `RenderShape` already uses
(since `PathStroker.Stroke` only ever emits `LineTo` commands into its returned outline, that
helper directly applies without modification). On failure, the whole stroke is tolerantly skipped,
the same way an oversized post-transform stroke width already is above.

Finally, every budget above only bounds work `RenderElement` itself performs while walking the
element tree during rendering. `Load` separately calls `BuildIdIndex` **before** rendering begins,
to resolve `href`/`url(#id)` references - and that call walks every element in the whole parsed
document (`root.DescendantsAndSelf()`), independent of and unbounded by any of the rendering-time
budgets above. The same gap also left `ParseStops`'s enumeration of a `linearGradient`/
`radialGradient`'s `<stop>` children unbounded, since gradients are non-rendering elements that
`RenderElement` charges only once for the gradient itself and never recurses into (never counts)
its children at all - a document with an extreme number of never-rendered `<defs>` elements, or an
extreme number of `<stop>` children under one gradient, could bypass every rendering-time budget
entirely. `BuildIdIndex`'s whole-document walk therefore reuses the existing
`MaxTotalRenderedElements` budget, charged per element visited during that walk, closing both gaps
with a single guard - since it runs before rendering and covers every element in the document, it
transitively bounds `ParseStops`'s later, otherwise-unbounded `<stop>` enumeration too.

**Text.** A `text` element's `font-family` list is split by the `GenericFontFamilies.SplitFamilyList` of
`DemaConsulting.Fonts` (commas inside quotes do not split, the quotes are removed, CSS backslash escapes are decoded)
and each name is matched, case-insensitively, against a caller-supplied `fonts` dictionary keyed by family name, walking
the fallback list of families exactly as CSS `font-family` does; the registered-font pass and the default-resolution
pass use that one splitter, so they always agree on the candidate names. Once a family name matches, the matching
family's registered `SvgFontFace` list is narrowed to a single face via a private `SelectClosestFace` helper, scoring
each candidate face against the element's own cascaded `font-weight`/ `font-style` (parsed by private
`ParseFontWeight`/`ParseFontStyle` helpers alongside every other presentation attribute in
`ApplyPresentationAttributes` - `font-weight` accepts the keywords `normal`(`400`)/`bold`(`700`), ASCII
case-insensitively, or a literal integer from 1 to 1000 (any other number is invalid); the relative keywords
`bolder`/`lighter` are not numbers and are computed by the typed cascade of the model renderer (`ComputeFontWeight`: the
CSS Fonts 4 table against the weight of the parent), and any other unparseable value tolerantly falls back to the
inherited value; `font-style` accepts `normal`/`italic`/`oblique` (ASCII case-insensitive, `oblique` optionally with an
angle in `deg`/`grad`/`rad`/`turn` within `[-90deg, 90deg]`), the latter two both resolving to `SvgFontStyle.Italic`;
any other shape is ignored, so the inherited style applies. The CSS-wide keywords `inherit`/`initial`/`unset` on
`font-family`, `font-weight` and `font-style` take the parent's or the initial value - see *font shorthand* above) in
priority order: (1) an exact style match always beats a style mismatch, regardless of weight; (2) among faces tied on
style match, the smallest absolute `font-weight` distance wins; (3) among faces tied on both, the face on the same
"boldness side" as the request (its own weight and the requested weight are both `>= 400` or both `< 400`) wins over one
on the opposite side. This is a deliberately simple approximation of the CSS Fonts Module Level 4 font-weight fallback
cascade - not a byte-for-byte clone of it - matching a documented "do not over-engineer" design choice; the
first-registered face wins any remaining tie, since the running best is only replaced by a strictly better-scoring
candidate. A caller registering exactly one `SvgFontFace` per family (including every family registered via the legacy
single-font-per-family `Load` overload, which always wraps its entries as a single normal-weight/normal-style face) is
therefore unaffected by this algorithm: with only one candidate, it is always selected regardless of the requested
`font-weight`/`font-style`, preserving that overload's pre-existing behavior exactly.

Each mapped character's glyph outline, advance width, and kerning (against the previous glyph) are
looked up by core `Rendering.TextRenderer.CreateTextPath` (through `Fonts.TrueTypeFont.GetGlyphIndex`/
`GetGlyphOutline`/`GetAdvanceWidth`/`GetKerning`), which lays one run out as one combined local-space
outline path. A private `BuildGlyphRunPath` helper is a thin adapter: it maps `text-anchor`
(`start`/`middle`/`end`) to `TextAlign.Left`/`Center`/`Right` and passes the run's `font-size` and
origin. The runs come from one shared layout, `LayoutText` (see *Text Layout* below), so rendering,
the filter bounds pre-pass and a `clipPath` text child place every run identically. Each run path is
transformed into pixel space and filled like any other shape.

**Text Layout.** `LayoutText` (`SvgRenderSupport.TextLayout.cs`) extends the single-run layout to the SVG 2
text layout, simplified to horizontal text, and was cross-checked against Microsoft Edge:

1. *Characters.* The child nodes of the `text` are walked in document order, recursing into `tspan`
   and `a`; each nested element gets its own state from `ApplyPresentationAttributes` on its parent's
   state, so presentation attributes, `style` and stylesheet rules (classes, descendant selectors)
   cascade as for any element. `title`, `desc` and `metadata` are not content. `textPath`, `tref` and
   any other element are not drawn (reported). White space follows CSS `white-space: normal` as
   browsers do: tab, CR and LF become a space, a space after a space (across element boundaries) or
   at the start is dropped, and trailing spaces are trimmed; under `xml:space="preserve"` (inherited
   from the nearest element that sets it) only tab, CR and LF are mapped.
2. *Positions.* The `x`, `y`, `dx` and `dy` lists of the `text` and every `tspan` are read in
   document order, entry k to the k-th character of the element, so a descendant overrides its
   ancestor; a list is read only as far as its element has characters. `x`/`y` are strict geometry
   (class S); a malformed `dx`/`dy` entry ends that list (class F).
3. *Runs.* The pen starts at (0, 0). An absolute `x` or `y` moves it and starts a new text chunk;
   `dx`/`dy` are then added (so a `dy` persists for the following text). Consecutive characters of
   the same element without a position of their own form one run, measured with its own font; the
   low half of a surrogate pair never starts a run.
4. *Anchors.* A chunk is anchored by the `text-anchor` of its first character. A chunk of one run
   without spacing is outlined with the anchor as its alignment, the very arithmetic a plain text
   always used, so text without `tspan`, position lists or spacing draws as before. Any other chunk
   is shifted by `-width/2` (middle) or `-width` (end) of its whole advance, `dx` shifts and the
   spacing after its last character included (Edge anchors by that width).
5. *Spacing.* `letter-spacing` and `word-spacing` are inherited `RenderState` properties
   (`TextSpacing`), resolved by `ResolveTextSpacing` from the first valid of CSS and the attribute
   (an invalid value is ignored): `normal` and `initial` are zero, a plain percentage is kept as a
   fraction of the font size and resolved with each run's own font size (so `50%` inherited from a
   group of another font size still means half the character's size, as in Edge), and any other
   length, `em` and a unitless number included, is resolved at the declaring element. A run whose
   resolved spacing is not zero is laid out by `LayOutSpacedRun`, grapheme cluster by grapheme
   cluster (`StringInfo.GetNextTextElementLength`, so a combining sequence or a surrogate pair takes
   the spacing once): each cluster advances by the measure of itself and the next cluster less the
   measure of the next cluster (its kerned advance, glyph fallback included, exactly as
   `TextRenderer` places it), then by the letter spacing (after the last cluster too), and a cluster
   starting with a CSS word separator (U+0020, U+00A0 and the few script word separators, not
   U+2002) also by the word spacing. The renderer has no ligature shaping, so there are no ligatures
   to disable. The work is linear: two measures and, when drawing, one outline per cluster.
6. *Baseline shift.* `baseline-shift` on a `text`, `tspan` or `a` (resolved with
   `ResolveElementProperty`) accumulates through the nesting and moves only that element's runs: a
   length up, a percentage of the element's font size, and `super`/`sub` by half the font's ascent
   plus descent (Edge's rule, measured with Arial and Courier New); any other value is reported.

`RenderText` lays the text out from its state with an opacity of 1, so a run's state holds only the
opacity of its nested elements. A text of one run folds the text's opacity into its paint like any
shape; a text of several runs with an opacity below 1 goes through `RenderShapeEffectsPipeline` even
with no effect, which paints the runs opaque into one offscreen layer (charged `1 * area` to the
filter work budget) and applies the opacity once, so overlapping runs do not show through each
other, as in browsers. The opacity of a `tspan` itself is still folded into each of its runs. A text
that lays out as one run of the `text` element itself takes exactly the old `RenderShapeWithEffects`
call. Other texts pass their runs to `RenderShapeWithEffects` and `RenderShapeEffectsPipeline` (an
optional `runs` argument): the union of the runs is the shape for regions and effects, each run is
painted with its own state, and `RenderShape`'s optional `boxPath` makes the whole text the object
bounding box of a gradient or pattern on a `tspan`, as Blink does. `ComputeTextBounds` unions the
runs, each expanded by its own stroke, for the painted box, and the runs' outlines without stroke
(`ComputeTextRunsGeometryBounds`) for the geometry box; `BuildClipChildTextPath` returns the union of the runs. The
layout is linear in the characters and elements of the text: each character is visited a fixed
number of times, and each run is measured and outlined once. The geometry work budget is charged
with the character count before the layout, as before.

**Non-positive `font-size` renders nothing.** The cascaded `font-size` is only validated as finite
and within the coordinate magnitude bound at parse time, so zero or a negative value reaches the
text renderer. `BuildGlyphRunPath` returns the empty path for any `font-size` that is not finite and
positive, so such a `text` element (and a `clipPath`/`mask`/filter that uses it) draws nothing and
the document still loads. Zero behaves exactly as before; a negative size, invalid per CSS and SVG,
previously drew point-mirrored glyphs and now draws nothing, because the shared text-to-path method
rejects a non-positive size, and is reported as `svg-text-not-drawn`.

**Default font resolution.** A `text` element is never dropped for want of a registered font. A
private `ResolveFont` helper (`SvgRenderSupport.Fonts.cs`), shared by text rendering, a `clipPath`'s `text`
child, and the filter bounds pre-pass, always returns a font, in this order:

1. **Caller-registered fonts** - the matching described above, with unchanged precedence and
   semantics (the whole `font-family` list is checked against the caller's dictionary first, so a
   registered family later in the list still beats an earlier generic keyword). A family whose
   registered face list is empty no longer matches.
2. **Each family of the `font-family` list, in order** - resolved by a `DemaConsulting.Fonts.FontResolver` over the
   standard chain (`FontChain.CreateResolver`; a resolver is
   created once per render, in the `FontEnvironment`, with `UseSystemFonts` from `SvgLoadOptions` and no
   additional directories or alias mapping), whose face the shared `FontChain.LoadResolved` turns into the parsed font
   (an installed file that cannot be parsed is replaced by the default face of the same weight and style; the face of a
family is chosen by the cascaded weight, see below): the list is
   split by `GenericFontFamilies.SplitFamilyList` (quotes
   respected, so a quoted family may contain a comma); a generic keyword maps to the Liberation
   fonts of the chain (`sans-serif`, `system-ui`,
   `ui-sans-serif`, `cursive`, and `fantasy` to Liberation Sans; `serif` and `ui-serif` to
   Liberation Serif; `monospace` and `ui-monospace` to Liberation Mono; `cursive`/`fantasy` have
   no better match, so they use Sans); any other name is looked up among the host's
   installed fonts by `DemaConsulting.Fonts` (an exact,
   case-insensitive family match, closest style, with no generic-bucket substitution, so a missing
   family falls to the next list entry rather than to an arbitrary installed font). A file
   that cannot be read or parsed is tolerated (the next family is tried). The
   installed-font step is skipped when `SvgLoadOptions.UseSystemFonts` is `false`; generic keywords never consult
   installed fonts. A name that no installed font has and that is a family of the chain
   (`Liberation Sans`, `Liberation Serif`, `Liberation Mono`, and now also the real `Noto Sans`, `Noto Sans Math`,
   `Noto Sans Symbols`, `Noto Sans Symbols 2`, `Noto Emoji`, and the bundled `Montserrat`) maps to that font, so an
   SVG written for those fonts renders with them, in Serif and Mono as well as Sans, even when nothing is installed
   or the option is `false`.
3. **Last resort** - Liberation Sans of the standard chain.

The face of a default family is chosen by the weight. Steps 2 and 3 pass the cascaded `font-weight` itself (an integer,
brought into 1 to 1000 first, since a model built in code can state any number) and the `font-style` flag to
`FontResolver.Resolve(families, weight, italic)` of `DemaConsulting.Fonts`, so the face of the family that has that
weight is drawn (`font-weight: 300` and `800` of `Montserrat` draw its Light and ExtraBold faces), and, for a weight the
family lacks, the face of the nearest weight by the CSS Fonts Level 4 rule: below 400 the lighter faces nearest first
and then the heavier ones; from 400 to 500 the faces from the weight up to 500 first, then the lighter ones, then the
heavier ones; above 500 the heavier faces first and then the lighter ones (so Liberation, which has 400 and 700, draws
Regular up to 500 and Bold from 501; weights 501 to 599 drew Regular before the weight was used, and now draw Bold as
CSS says). The results for 400 and 700 are those of the bold flag they replace. A caller-registered family keeps its own
closest-face policy (step 1), which is unchanged. A `text` with no `font-family` at all resolves directly to step 3; the
italic flag is `font-style` of `italic`/`oblique`. The result is cached per render by the `FontEnvironment`'s resolver
(keyed by the raw `font-family` text, the weight and the italic flag); the only state shared beyond one render is what
`DemaConsulting.Fonts` and the core hold (the lazily scanned catalog of installed fonts, and the bounded, thread-safe
cache of parsed faces behind `FontChain.Load`), so the thread-safety contract is unchanged.

A character that the resolved font lacks is drawn from the first font of the standard chain's fallback candidates that
has it (`FontChain.Resolve`; the candidates follow the weight and style of the resolved font where the chain has them),
and the glyph run is split accordingly. Compared with the earlier bundled-font fallback, "Noto Sans" is the real Noto
Sans, Noto Sans Symbols is in the chain, and Noto Emoji (monochrome) covers emoji.

**Determinism.** Installed fonts differ from host to host, so the same document with the same
inputs can rasterize differently on different machines. `SvgLoadOptions.UseSystemFonts = false`
removes that variable: every text not satisfied by a caller-registered font then renders with the
fonts of the standard chain only, giving byte-identical output on every host. Generic keywords and
the last resort are host-independent regardless of the option. The options are carried by
additive `Load`/`LoadWithFontFaces` overloads taking a required `SvgLoadOptions`; the existing
overloads are unchanged and behave as `new SvgLoadOptions()`.

### Error Handling

`SvgCodec` draws a firm line between two categories of problem, and handles each one
differently:

- **Malformed or unparseable input** — the stream is not well-formed XML (`Load` fails with the
  `System.Xml.XmlException` of the reader's full parse of the whole document, bounded to a fixed maximum total character
  count via `XmlReaderSettings.MaxCharactersInDocument` so an unbounded-size stream cannot be fully read before any
  other guard gets a chance to run — see the accepted-limitation note below; `GetInfo` fails the same way from its
  bounded, root-start-tag-only `SvgReader.ReadRoot` read), or a value the codec must be able to parse to render anything
  at all is invalid (a `viewBox`/`transform` attribute with the wrong number of components or a non-numeric or
  non-finite (`NaN`/`Infinity`) component, `path` `d` data with an unrecognized command letter or missing required
  arguments, or a combined total of path-data commands/points-list coordinates/text characters exceeding the fixed
  geometry-parsing work budget described above). Every one of these is caught (or detected) and re-thrown/thrown as
  `System.IO.InvalidDataException` with a descriptive message naming what was invalid, exactly the same contract every
  other codec in this system uses for malformed source data. For a stream that is not well-formed XML, `Load` and
  `GetInfo` build the message the same way: it names `(line L, column C)` from the `XmlException` when the reader
  reports a line, and adds `: '--' is not allowed inside an XML comment` when the reader's message names `'--'`. The
  .NET reader messages are English, so on a runtime with localized messages only the location is added. The
  `XmlException` is kept as the inner exception. This throwing behavior is deliberately narrow: a non-finite gradient
  stop `offset`/coordinate, an `rgb()`/`rgba()` channel or alpha, or the root `<svg>` element's `width`/`height`
  fallback tier is instead tolerated — treated as absent/unrecognized and resolved via each attribute's own documented
  fallback — because rendering can still proceed meaningfully without that one value, unlike a malformed
  `viewBox`/`transform`/`path` `d`, without which nothing can be rendered at all. The same three-class policy governs
  every length (see *Length Units and font-size*): a malformed length (an unknown unit, whitespace between number and
  unit, a malformed `calc()`, a mixed-type `calc()` such as `calc(1 + 1px)`, or a non-finite or over-magnitude result)
  in shape/text/use/image/marker geometry, `stroke-width`, `stroke-dashoffset` or a `stroke-dasharray` entry is
  `InvalidDataException` (never a raw `FormatException`); in the root `width`/`height` or a gradient/pattern/mask-region
  coordinate it is treated as absent; in `font-size`, `line-height`, `font-family`, `font-weight`, `font-style`, the
  `font` shorthand or text `dx`/`dy` the declaration is dropped (the next lower source applies, else the value is
  inherited, or there is no offset for `dx`/`dy`) - a deliberate change from throwing for `font-size`, matching the CSS
  invalid-declaration rule. An invalid `stroke-miterlimit` value (non-finite, or less than `1` - the documented contract
  of the `Drawing.StrokeStyle` it eventually feeds) is a further, separate tolerant case: rather than throwing, it falls
  back to the inherited value, matching this codec's existing tolerant handling of a malformed `stroke-dasharray`, since
  there is no natural "skip the whole stroke" operation tied to an invalid miter limit alone the way there is for a
  non-positive `stroke-width`. A negative `radialGradient` `r`/`fr` value (below the documented contract of the
  `Drawing.RadialGradient` it eventually feeds — "finite and greater than or equal to zero") is likewise a tolerant
  case: rather than throwing, it falls back to the same default already used for an absent attribute, matching this
  codec's existing tolerant handling of every other gradient coordinate (`cx`/`cy`/`fx`/`fy`/`x1`/`y1`/`x2`/`y2`), since
  a radius is otherwise parsed identically to every other gradient coordinate and only its sign is additionally
  constrained. A composed transform that overflows to a non-finite value across nested `transform="scale(...)"` groups
  (each individual literal finite, but their cross-element product not) is likewise a tolerant case: the affected
  element, and independently an affected gradient's own `gradientTransform`/bounding-box composition, is skipped/treated
  as "no paint" rather than reaching a `Drawing`-namespace constructor's own finiteness check and throwing an uncaught
  `ArgumentOutOfRangeException`. A `path` `d` attribute whose relative-coordinate accumulation (each command's
  individually-finite parsed literals summed against the current point), or whose `S`/`T` smooth-curve reflection,
  overflows to a non-finite value is likewise a tolerant case: the whole `path` element is skipped (rendered as an empty
  path, the same no-op `RenderShape` already applies to any other empty path) rather than reaching
  `Drawing.DashSplitter`'s dash-interval walk with a non-finite path length, which would otherwise stall its finite-step
  `while` loop indefinitely whenever the affected shape also has a `stroke-dasharray`. An
  extreme-but-individually-finite arc radius (an `A`/`a` path-data command, or a `rect`'s
  rounded-corner/`circle`/`ellipse` quarter-arc construction) whose squared magnitude overflows
  `Geometry.SvgArcConverter`'s internal ellipse-center arithmetic to a non-finite control point or endpoint is likewise
  a tolerant case: each emitted Bezier segment's points are validated finite immediately before being appended to the
  path builder, and the whole affected `path`/ `rect`/`circle`/`ellipse` element is skipped (rendered as an empty path)
  rather than propagating a raw non-finite value into the rasterizer — the `path`-data case reuses `PathDataParser`'s
  existing `RequireFinite`/`OverflowException` tolerant-skip mechanism, and the `rect`/`circle`/`ellipse` shape-builder
  case adds the same convention (a narrowly-scoped `catch (OverflowException)` returning an empty path) at its own,
  previously entirely unguarded, call site. A `stroke-dasharray`/`stroke-dashoffset` that is individually finite as
  parsed, but overflows to a non-finite value once scaled by a composed transform's own scale factor (the same scale
  `stroke-width` is already scaled by), is likewise a tolerant case: rather than reaching `Drawing.StrokeStyle`'s
  constructor and throwing, the scaled dash array/offset fall back to "no dashing" (a solid stroke) — a more
  conservative choice than skipping the whole stroke, since the stroke geometry itself remains perfectly valid and only
  its dash pattern overflowed — mirroring `ParseDashArray`'s own existing tolerant "malformed dash array -> no dashing"
  convention.
- **Well-formed but out-of-scope constructs** — see *Out-of-scope subset* above. These are
  skipped, not errors; text that is not drawn is reported (see *Unsupported-Feature Reports*).

**Accepted limitation: document-size bound is a raw character count, not a streaming parse.**
The `MaxCharactersInDocument` bound the reader applies stops an
unbounded-size stream from being fully read before any other guard
(`MaxTotalRenderedElements`, the total-document-element budget, or the geometry-parsing work
budget) ever gets a chance to run. The reader also bounds the element count, the attribute length, and the nesting
depth while it reads (`SvgLimits`), and builds a flat arena of raw elements rather than an `XElement` tree, so a
well-formed document sized just under the character cap costs a bounded amount before the render budgets run.

**Caller-supplied output dimensions are not file data.** `Load`'s `width`/`height` parameters are
ordinary API parameters supplied directly by the caller — the raster size they want the document
fit into — not values decoded from the (untrusted) SVG document itself. `SvgCodec` therefore does
**not** pre-validate or wrap them: they are passed straight through to `new Surface(width,
height)`, and that constructor's own `ArgumentOutOfRangeException` is allowed to propagate
unwrapped. This is a deliberate asymmetry with, for example, `BmpCodec`'s handling of a BMP's
*declared* width/height (which **is** untrusted file data, and so **is** validated against
`Surface.MaxDimension` and re-thrown as `InvalidDataException`): the two cases look superficially
similar (both end up as `Surface` dimensions) but have different trust boundaries, and this
codec's exception contract reflects that difference rather than collapsing it.

Standard argument validation (`ArgumentNullException` for a null stream/path, `ArgumentException`
for a null/empty/whitespace-only path) happens at the start of each public method, before any XML
parsing is attempted.

### Dependencies

`SvgCodec` depends on the `CanvasNet` system's `Canvas.Surface` (constructing the destination
surface and compositing filled/stroked pixels into it), `Canvas.CssColor` (parsing every color
value; the codec keeps no color table or color parser of its own), `Geometry` subsystem's `Path`/
`PathBuilder` (the pixel-space transform `Path.Transform` and shape/glyph outlines) and `SvgArcConverter` (converting
elliptical arc path commands to Bezier curves in local space before they are transformed — arc
math itself is never reimplemented here), `Drawing` subsystem's `PathFiller`/`PathStroker`
(rasterizing the already-transformed, pixel-space paths this codec builds) and `Gradient`/
`LinearGradient`/`RadialGradient`/`GradientStop`/`GradientSpread` (representing resolved gradient
paint), `Fonts` subsystem's `TrueTypeFont` (font selection and metrics), and `Rendering` subsystem's
`TextRenderer.CreateTextPath` (laying a text run out as one outline path), and `Packaging` subsystem's
`SafeXml` (the hardened, bounded XML reader behind both document parses). This is a cross-system
dependency: `SvgCodec` is the sole unit of the `CanvasNetSvg`
system, referencing the separate `CanvasNet` system's public API — see the Dependencies section
of *CanvasNetSvg System Design* (`../canvas-net-svg.md`). Beyond these
units, `SvgCodec` uses only the .NET base class library's `System.Xml` (`XmlReader`, through `SafeXml`) and
`System.Numerics` (`Matrix3x2`/`Vector2`) namespaces, available on every one of
CanvasNetSvg's target frameworks with no new runtime NuGet dependency.

### Callers

`SvgCodec` is a public API entry point invoked directly by consumers of the
`DemaConsulting.CanvasNet.Svg` package. Within the system the `ModelRenderer` subsystem's `SvgModelRenderer` also
calls it: the `SvgRenderSupport` helpers (the length resolver for a typed `SvgLength`, the
viewport fit, the rect, ellipse, line, and polygon outline builders from plain values, the stroke outline builder, the
magnitude checks, the budgets, the gradient helpers, and the arrowhead hint analysis with its collector) are `internal`
members of the unit that the renderer calls, so the pixel code exists once. It
calls into the `CanvasNet` system's `Canvas.Surface`,
`Geometry`, `Drawing`, and `Fonts` (see *Dependencies* above) but nothing in `CanvasNet` calls
into it.

### Image Source

`SvgImageSource` (`SvgImageSource.cs`) is the `IImageSource` of the package for `.svg` files, so that an SVG file can be
linked from another document (another SVG, a presentation, anything that draws through the shared
`FolderImageResolver`). It claims `.svg` and no URI scheme. `Render(request)` reads the natural size of the file with
`SvgCodec.GetInfo(request.OpenContent())`, asks `request.SizeFor(naturalWidth, naturalHeight)` for the size to draw at
(the exact box when both dimensions are requested; the codec fits the drawing into it by the `preserveAspectRatio` of
the file's own root element), charges that size with `request.EnsureWithinBudget(width, height)` **before** the nested
links are loaded (a size that does not fit in the live budget is refused with `ImageSourceBudgetException` before the
document is drawn; the codec allocates its own canvas before it resolves any image, so the nested pictures see only
what is left; the contract is on `ImageSourceRequest`), and draws
with
`SvgCodec.LoadWithFontFaces(stream, width, height, null, new SvgLoadOptions
{ ImageResolver = request.Resolver })`. The background stays transparent so the embedding document shows through.
Passing the **scoped resolver of the request** on is what makes nesting work with no state in the source: the `image`
elements of the nested file resolve against the folder of that file, and the depth, cycle, and count limits of the whole
render apply. When the request has no resolver the nested file's external links are not drawn. The notes of the result
are the position bindings of the file that were not resolved, as `svg` warnings with their codes, and the features the
codec reports through `SvgLoadOptions.UnsupportedFeatureHandler`, as `Unsupported` notes with their `svg-text-*` codes;
when the request sets `ThrowOnUnsupportedFeature`, the first such feature disposes the surface and throws
`UnsupportedImageFeatureException` with its code instead. Content
that is not an SVG document is `InvalidDataException` (from `GetInfo`), a request without a file
`InvalidOperationException`, and a canceled request `OperationCanceledException`. The class is stateless, thread-safe,
and references only the core package. Its requirements are `CanvasNetSvg-SvgCodec-SvgImageSource` and
`CanvasNetSvg-SvgCodec-ImageSourceUnsupportedNotes`, verified by `SvgImageSourceTests.cs` and
`SvgUnsupportedFeatureTests.cs`.

### Position Bindings

A position binding is an attribute in the namespace `SvgPositionBinding.Namespace`
(`https://demaconsulting.com/canvasnet`), matched by its expanded name (`XName.Namespace` and the local name) whatever
its prefix; the URI is never fetched, and an undeclared prefix is not well-formed XML (`InvalidDataException`). The
pairs are `x1y1` and `x2y2` on a `line` (`x1`/`y1`, `x2`/`y2`), `center` on a `circle` or an `ellipse` (`cx`/`cy`), and
`xy` on a `text` (its single `x`/`y`; `dx`, `dy`, `text-anchor`, and rotation still apply). The value is
`#imageId selector`, trimmed and split at the first white space after the id; the id names an `image` of the same
document through the id index, and the selector is parsed by `PositionSelector.TryParse` (the grammar of `--positions`).
The file is `SvgRenderSupport.Bindings.cs` (with the model renderer's `SvgModelRenderer.Bindings.cs`); the report type
is `SvgPositionBinding` (`SvgPositionBinding.cs`).

**Pre-pass.** `RenderOnto` runs `ResolvePositionBindings` after the root cascade, the fit transform, and the shared
budgets exist and before the first child is painted, only when `HasPositionBindings` finds an attribute in the namespace
(a document without one is rendered exactly as before). The pre-pass:

1. walks the elements the painter reaches directly (`BuildBindingLayout`): the same `ApplyPresentationAttributes`
   cascade and `ParseTransformAttribute(e) * parent` composition as `RenderElement`, the same non-rendering and skipped
   elements, descent only into `g` and `symbol`, the element-depth bound, and no subtree with a non-finite transform;
2. collects the targets of every `use` and `feImage` `#id` reference (`CollectReferencedElements`);
3. checks each binding on its own (`CheckBinding`), in this order: the pair (`svg-binding-unsupported`), the value
   (`svg-binding-malformed`), the image (`svg-binding-image-missing`), the element and the image painted directly and
   not inside referenced content, a text without a list of coordinates, an external link (not `data:` or `#`), and an
   `IImagePositionResolver` (each `svg-binding-unsupported`);
4. prepares each bound image (`PrepareImageBindings`), in the order of its first binding, with the union of the
   selectors of its bindings (at most `PositionSelection.MaxSelectors`; a binding beyond is unsupported). It asks
   `PlanImagePaint`, the decision the painter itself makes before it looks at a reference (a finite, positive `width`
   and `height`, a finite transform, and a valid effects region, so a `scale(0)` transform or an empty or oversized
   filter or mask region paints nothing), without charging anything: an image the painter does not paint is never
   offered to the resolver, and each of its bindings is `svg-binding-unavailable`;
5. dry-runs the walk (`ResolveBoundImages`, see **Budget order**) and matches each binding (`MatchBinding`) against what
   the dry run learned: an image the dry run did not draw (hidden, or a load or effects charge declined) is
   `svg-binding-unavailable`, as is one whose resolver gave nothing or whose oversized result the budget declined; two
   matches or a truncated list are `svg-binding-ambiguous`, none `svg-binding-unmatched`, a match without a pixel
   `svg-binding-unavailable`; the pixel is mapped through the painter's placement as the dry run recorded it,
   `ComputePreserveAspectRatioFit(0, surface size, width, height, preserveAspectRatio) * translate(x, y) * image
   transform`, and the inverse of the element's own transform (both composed and inverted in double precision by the
   private `Affine` record struct; a transform that cannot be inverted is `svg-binding-singular`); both numbers are
   rounded to 3 decimals (no negative zero) and written into the element's attributes together;
6. after the final walk has painted the document, reports every binding, in document order, to
   `SvgLoadOptions.BindingHandler` (`ReportPositionBindings`).

**Budget order (issue #182).** The shared effects work budget and the resolver limits
(`requested pixels + ResolverCallOverheadUnits`, and the excess of an oversized result) are charged where paint order
reaches an image, whether or not the image is bound, so the admitted images, the applied effects, and the resolver
requests do not depend on the bindings. A binding may name an image that comes after the element it positions, and the
element has to be painted with its bound coordinates, so the position cannot be had during one walk.
`ResolveBoundImages` therefore runs a dry run of the whole walk (`RenderGroupElement` over a scratch surface of the size
of the target) with its own context: its own budgets, counters, and caches, and no hint, unsupported-feature, or binding
report to the host (`dryRun`). In it `RecordResolvedImage` asks a bound image through `ResolveWithPositions` with the
union of its selectors, any other image through `Resolve`, and records every answer in an `ImageReplay`, in the order
asked, by image and requested size. The final walk paints with the rewritten elements and a fresh budget;
`ReplayResolvedImage` takes each recorded answer back at the same request (charging an oversized result again where
paint order reaches the image), so the host is asked once per request however many walks there are (the host's resolver
counts what it loads against its own limits, such as the number of images and the decoded pixels, so asking again would
spend them twice), and a non-deterministic resolver cannot make the walks disagree. A request the dry run did not admit
stays declined in the final walk: it is not asked, not charged, only counted as a rejected charge, so the bound
coordinates, which can make an earlier element cheaper, do not change which images are drawn. The replay owns the
pictures, held until the end of the render (bounded by the work budget), the image path does not dispose them
(`ImageReplay.Owns`), and `RenderOnto` releases them in a `finally`. The placement transform of a bound image is the one
of the layout (the space of the target), never the transform the painter has while it paints, which is relative to the
offscreen layer of an enclosing group with a clip-path, mask, filter, or opacity. A document with no binding that passed
`CheckBinding` has no dry run, and a document without a binding is rendered as before.

**Cost.** A document with a resolvable binding is walked twice (about twice the time of a render, and one more scratch
surface the size of the target), plus the retained pictures; nothing else pays. Simulating only the charges was rejected
because they depend on the resolver's answers (a result that is null or oversized) and on every effects region on the
way, so the simulation would be the walk itself; charging a reservation in the pre-pass and replaying it in paint order
cannot tell a binding before its image whether the image will be admitted.

**Residual.** The dry run walks the document as written. A bound element's own effects (a filter, a mask, or a clip path
on a `line`, whose region follows its end points) can charge differently at the bound coordinates than at the written
ones. When they charge less, nothing changes for the images (a declined request stays declined). When they charge more,
with an exhausted budget, the final walk may decline an image the dry run drew; `ReportPositionBindings` checks the
images the final walk drew (`Context.DrawnImages`) and reports such a binding `svg-binding-unavailable`; the element
stays where it was painted. An element that is not an image (and an image of a `data:` URI) is charged where the final
walk reaches it, at its bound geometry.

**Same render.** The picture a binding is matched against is the very surface the painter draws (the replayed one), and
the work charged is that of an unbound image. A binding before its image resolves, because the dry run reaches the image
before the final walk paints the element. A binding that fails writes nothing and never fails the render; failing is the
host's choice. Writing the attributes means a CSS attribute selector on a coordinate attribute sees the written value.

**Not supported yet.** Points of `path`, `polyline`, and `polygon`; `data-cn-*` aliases for SVG inside HTML; bindings
inside `use`, pattern, marker, mask, or clip-path content; and a text with lists of coordinates.

Requirements: `CanvasNetSvg-SvgCodec-PositionBindingSyntax`, `CanvasNetSvg-SvgCodec-PositionBindingResolution`, and
`CanvasNetSvg-SvgCodec-PositionBindingBudgetOrder`, and `CanvasNetSvg-SvgCodec-PositionBindingFailures`, verified by
`SvgPositionBindingTests.cs`, `SvgPositionBindingBudgetTests.cs`, and `SvgImageSourceTests.cs`.

### Authoring Hints

`SvgLoadOptions.HintHandler` receives `SvgHint` records: drawable constructs that are likely authoring mistakes.
`SvgRenderSupport.Hints.cs` implements the one hint, `svg-arrowhead-shape` (`SvgHint.ArrowheadShapeCode`): a filled
triangle drawn by hand on the end of a connector instead of a `marker`, which does not follow the connector when it
changes.

**Collection.** `RenderRoot` creates an `ArrowheadHintCollector` on the `RenderContext` only when a handler is set, so
a render without a handler does no analysis. `RenderShapeWithMarkers` (every `line`, `polyline`, `polygon`, and
`path`) records the shape after painting it, when it is painted directly (`UseDepth` and `MarkerDepth` are 0) and has
no `defs`, `marker`, `symbol`, `pattern`, `mask`, or `clipPath` ancestor; an element painted twice (a filter fallback)
is recorded once. All measures are in device pixels, through the shape's composed transform:

- a **connector end** is the first point of the first subpath or the last point of the last subpath of a
  `line`/`polyline`/`path` with a visible stroke and no fill (a `line` never fills), when that subpath is open and no
  marker is drawn at that end; its stroke width is the local width times the square root of the transform's
  determinant;
- a **head** is a `polygon` or `path` with a visible fill made of one subpath of straight segments with 3 distinct
  points whose area is at least 5% of its longest edge squared (not a sliver), or 4 points with exactly one reflex
  corner (a notched head); its centroid and longest edge `L` are recorded.

At most 1024 connector ends and 1024 heads are recorded, which bounds the analysis of a hostile document.

**Reporting.** After the document is painted, `RenderDocument` calls `Report`: a head matches when `L` is 1.5 to 12
times the stroke width of a connector end of another element and its centroid is more than `0.2 L` and at most `L` from
that end; a centroid closer than `0.2 L` marks a symbol centered on the end (a chart's data point), not a head. When at
least one head matches, the handler is called once with the number of matched heads and a message that names the first
in document order (element, `id`, pixel position) and says to use a `marker` with `orient="auto"`. Hints never change
the pixels and never fail the render; nested SVG files drawn through the image resolver report none.

Requirement: `CanvasNetSvg-SvgCodec-ArrowheadShapeHint`, verified by `SvgArrowTests.cs`.

### Unsupported-Feature Reports

`SvgLoadOptions.UnsupportedFeatureHandler` receives `SvgUnsupportedFeature` records (`Code`, `Message`, `Count`) for
features the codec cannot draw. `SvgRenderSupport.Unsupported.cs` holds the collector; detection never changes what is
painted.

**Collection.** `RenderRoot` creates an `UnsupportedFeatureCollector` on the `RenderContext` only when a handler is set,
so a render without one does no checks. Only the painting walk records: `LayoutText` records only when called with
`report: true` (by `RenderText` and `BuildClipChildTextPath`), never from the bounds pre-pass, and the position-binding
pre-pass has its own walk. `Add(code, feature, element)` keeps per code the first element (described by name, `id` and
the first 24 characters of its text), the distinct elements (the count), and up to 16 distinct features or reasons.

- `svg-text-not-drawn` (`SvgUnsupportedFeature.TextNotDrawnCode`): `textPath` content inside a `text` (from
  `LayoutText`); a `text` inside a nested
  `svg`, a `switch` without a drawable child, or a subtree whose composed transform is not finite
  (from `RenderElement`, through `ReportSkippedText`, which scans each skipped element once; the text of a
  `foreignObject` or an unknown element is not reported, because the reader drops those elements); a run with a negative
  `font-size`; and a text whose transformed bounds are not finite or exceed `MaxCoordinateMagnitude` (from
  `RenderText`; `RenderShape` skips such geometry).
- `svg-text-unsupported` (`SvgUnsupportedFeature.TextUnsupportedCode`): a non-zero `rotate`, `textLength`,
  `alignment-baseline` and an unsupported `baseline-shift` on a text content element; a vertical `writing-mode`,
  `direction: rtl`, a `dominant-baseline` and a `text-decoration` on a text
  content element or an ancestor of the `text`; and each code point that `FontChain.FindMissing` finds no font
  for.

**Reporting.** After the document is painted, `RenderDocument` calls `Report`, which calls the handler once per code,
`svg-text-not-drawn` first, then `svg-text-unsupported`, with the count and the message.
Content that is not drawn by design (inside `defs`, a
`switch` child that is not chosen, `title`/`desc`) reports nothing; content drawn through `use`, `marker`, `pattern`,
`mask` and `clipPath` reports like any other.

Requirement: `CanvasNetSvg-SvgCodec-UnsupportedFeatureReports`, verified by `SvgUnsupportedFeatureTests.cs`.
