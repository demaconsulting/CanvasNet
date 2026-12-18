# CanvasNet SVG Package

## API Reference

### SvgCodec

`SvgCodec` is distributed via the separate `DemaConsulting.CanvasNet.Svg` NuGet package (namespace
`DemaConsulting.CanvasNet.Svg`), which references the core `DemaConsulting.CanvasNet` package -
see the Installation section of the project README.

The `SvgCodec` static class decodes and rasterizes a common real-world subset of SVG documents into a `Surface` of
caller-chosen pixel dimensions. `SvgCodec` is decode-only: there is no `Save`. It supports basic shapes (`rect`,
`circle`, `ellipse`, `line`, `polyline`, `polygon`, `path`), grouping (`g`) with cascading presentation attributes,
`transform` functions, linear/radial gradients (including `xlink:href`/`href` template inheritance), `use` references,
`marker` elements (referenced via `marker-start`/`marker-mid`/`marker-end`, with `markerWidth`/ `markerHeight`,
`refX`/`refY`, `markerUnits`, `orient`, and an optional `viewBox`; as in SVG 2 and browsers, the `marker-end` of a
closed path or a `polygon` is drawn at its first point, oriented by bisecting the closing and the first segment, and the
marker content is clipped to its `markerWidth` by `markerHeight` viewport unless the marker sets `overflow="visible"` or
`overflow="auto"`), `filter` elements (referenced via the `filter` presentation attribute on any directly renderable
shape or `text` element, or on a `g`/`symbol` reference/`use` element - applied to the whole referenced subtree as a
single unit - with `x`/`y`/`width`/`height` filter-region attributes, `filterUnits`, `primitiveUnits` (under
`objectBoundingBox` lengths such as `stdDeviation` and `dx` are fractions of the box), primitive subregions
(`x`/`y`/`width`/`height` on a primitive, an omitted one taken from the union of its inputs' subregions), and `feBlend`/
`feColorMatrix`/`feComponentTransfer`/`feComposite`/`feConvolveMatrix`/`feDiffuseLighting`/
`feDisplacementMap`/`feDropShadow`/`feFlood`/`feGaussianBlur`/`feImage`/`feMerge`/`feMorphology`/
`feOffset`/`feSpecularLighting`/`feTile`/`feTurbulence` primitive children), `clipPath` elements (referenced via the
`clip-path` presentation attribute, hard-clipping to the union of the `clipPath` element's own
rect/circle/ellipse/polyline/polygon/path/text children, honoring `clipPathUnits` and the `clip-rule` they inherit),
`mask` elements (referenced via the `mask` presentation attribute, attenuating alpha by the referenced content's own
computed luminance, honoring `maskUnits`/`x`/`y`/`width`/`height` and `maskContentUnits` as independent attributes) -
`clip-path`/`mask` apply to the same per-shape/per-group targets `filter` does, and, when combined with `filter` on the
same element, are applied before that element's own filter chain runs - `pattern` elements (referenced from a shape/text
element's own `fill`/`stroke` as a tiled paint server, honoring `patternUnits`/`patternContentUnits`,
`patternTransform`, an optional `viewBox`/`preserveAspectRatio`, and `href`/`xlink:href` tile-content inheritance) -
`image` elements (a base64-encoded `data:` URI in a supported raster format, decoded through that format's own existing
codec and drawn into the element's own `x`/`y`/`width`/`height` placement rect; any other `href` only through the opt-in
`SvgLoadOptions.ImageResolver` - see *Embedding External Images* below) - `image-rendering` on an `image` (attribute,
`style` declaration or stylesheet rule, inherited from ancestors) selects the resampling filter: `pixelated`,
`crisp-edges` and `optimizeSpeed` draw with hard nearest-pixel edges, any other recognized value (for example `auto` or
`optimizeQuality`) smooths, and an unrecognized value is ignored so the inherited value applies - and best-effort,
weight/style-aware `text` rendering - against a caller-supplied dictionary of per-family font faces (and, for a family
you do not register, installed fonts and the bundled Liberation fonts - see *SvgCodec Default Fonts* below): either a
single `TrueTypeFont` per family (the legacy shape), or a list of `SvgFontFace` values - each pairing a `TrueTypeFont`
with the `font-weight`/`font-style` it represents - letting a caller register distinct bold/italic variants of a family
and have `SvgCodec` pick the closest-matching face for each `text` element's own cascaded `font-weight`/`font-style`.
The root `viewBox`/`width`/`height` are fit into the requested raster via the root `svg` element's own
`preserveAspectRatio` attribute (`[defer] <align> [<meetOrSlice>]` - all 10 aligns and both `meet`/`slice`), defaulting
to "xMidYMid meet" (equivalent to CSS `object-fit: contain`) when the attribute is absent - the centered-letterbox
default every document without an explicit `preserveAspectRatio` attribute already rendered with. This same fit
algorithm also applies to a `use` element referencing a `symbol` element with its own `viewBox`, and to a `marker`
element's own explicit `preserveAspectRatio` attribute. Every SVG length - shape and text positions and sizes,
`stroke-width`, `stroke-dasharray`, `stroke-dashoffset`, `font-size`, the root `width`/`height` and
gradient/pattern/mask coordinates - accepts a CSS unit (`px`, `pt`, `in`, `mm`, `em`, `rem`, `vw`, ...), a percentage
(resolved against the current viewport or, for `font-size`, the parent's `font-size`), or a
`calc()`/`min()`/`max()`/`clamp()` expression; see *Lengths, Units, and font-size* below. `stroke-miterlimit` is the
sole exception, since it is a unitless ratio rather than a length. A `style` element's text content is parsed as CSS,
matching type/class/id/universal/compound selectors (including comma-separated lists and descendant/child combinators)
against elements, with standard CSS specificity/cascade-order resolution and a 3-tier precedence (presentation
attribute, then any matching stylesheet rule, then an inline `style="..."` attribute, which always wins). An `@media`
rule is evaluated for the static rendering of an image: a light screen whose viewport is the size of the document (the
`viewBox`, else an absolute `width` and `height`, else 300 by 150), so `all` and `screen` match and `print` does not,
`width`, `height`, `aspect-ratio`, `orientation`, and `resolution` compare with that size and 1 dppx,
`prefers-color-scheme` is `light`, `prefers-reduced-motion` and `prefers-contrast` are `no-preference`, and there is no
hover, pointer, or script; a query that uses anything else (the range syntax `(width >= 600px)`, `or` between
conditions, an unknown feature) counts as not matching and is reported as `svg-unsupported-media-query`. The other
at-rules are skipped and reported as `svg-unsupported-at-rule` (once for each kind, with the line of the `style` element
and how often it was met): `@font-face` (CanvasNet resolves fonts by family name itself, with the fonts of the
`SvgLoadOptions` and the system, so a font face of a style sheet is not loaded), `@import` (nothing outside the document
is read), `@supports`, `@keyframes`, and the like; `@charset` and `@namespace` are not reported. The reports are
findings of the load: writing a drawing as SVG lists them as unsupported notes, and `canvasnet flatten` as warnings (an
error with `--strict`). The `transform` of the outermost `svg` (SVG 2) maps its viewport: the viewBox into the viewport
(which has the size of the viewBox), then the transform, then the viewport onto the picture, with the origin at the top
left of the viewport. Well-formed but out-of-scope constructs (`animate`/SMIL, `foreignObject`, and any element inside a
`filter` that is not a filter primitive) are skipped/dropped so the rest of the document still renders (text that is
skipped this way is reported, see *Unsupported Features* below); malformed/unparseable input throws
`InvalidDataException`; for a document that is not well-formed XML the message names the line and column of the error
(and says that `--` is not allowed inside an XML comment when that is the cause).

Rendering is bounded by fixed resource budgets so that hostile input cannot consume unbounded
memory or CPU: a cap on document size (5,000,000 characters, not counting embedded image data), a separate cap on
embedded image data (the `data:` URIs of picture links, 67,108,864 characters in all, so a document with a large photo
loads), element nesting depth (100) and
total rendered elements (100,000); cumulative geometry and CSS-matching work budgets; and, for
filters, a cap of 1,000 primitives per filter, a per-filter work budget (primitive count times
region area) and a cumulative per-`Load`-call filter work budget. A filter whose region is too
large, whose chain exceeds either budget, or that has no primitives is skipped and the element
renders unfiltered rather than throwing; exceeding the document, depth or element caps throws
`InvalidDataException`. The deterministic effect counters used to verify these budgets (work
charged, charges rejected, effects surfaces and pixels allocated) are internal to the library and
are not part of the public API.

#### Standards and Compliance

Every load reads the document into a typed model and draws it with one renderer; there is no second path and no
private dialect. The renderer follows SVG 2 (SVG 1.1 where SVG 2 is silent), CSS Cascade 4, CSS Values 4, CSS Color 4,
CSS Masking 1, Filter Effects 1, the URL Standard, and what Chromium and Firefox do. What that means in practice:

- **`currentColor` and `color`**: `color` is an inherited property (attribute, `style`, or style sheet) and
  `currentColor` is a valid `fill`, `stroke` (also as the fallback after a `url()`), `stop-color`, `flood-color` and
  `lighting-color`. The keyword stands for the `color` of the element that is painted, so
  `<g fill="currentColor" color="red"><rect color="blue"/></g>` draws a blue rectangle; a `use` instance takes the
  `color` inherited through its `use`, and a gradient stop, a filter primitive, and the content of a marker, pattern,
  mask, or clip path take the `color` of their own place in the document and not of the element that references them.
  With no `color` anywhere the initial color is black. `color: currentColor` means `inherit`.
- **`display`**: `display: none` (attribute, `style`, or style sheet) removes the element and everything below it from
  the rendering; a descendant cannot undo it. Every other value renders the element. It has its normal effect on the
  instance of a `use` (an element that says `display: none` is not drawn through a `use` either, and neither is a `use`
  that says it or sits under an element that does), and on the children of a clip path, mask, marker, or pattern, but
  `display: none` on a `symbol`, `clipPath`, `mask`, `marker`, `pattern`, gradient, or on any ancestor of an element
  that a `use` references changes nothing: a sprite sheet inside `<svg style="display:none">`, a hidden `defs`, or a
  hidden `g` is drawn through its `use` elements, as in a browser. `display: none` on the root `svg` renders nothing.
  The value follows the grammar of CSS Display 3 (`block flow`, `table-row-group`, `inline list-item`, ...): any valid
  value other than `none` and `contents` renders the element, so `display: none; display: table-row-group` shows it, and
  an invalid value is dropped. `display: contents` on a `g`, `a`, `switch`, or `use` draws its contents in its place
  without its own transform, position, opacity, clip path, mask, or filter; on the root, a shape, text, or an image it
  means `none`.
- **`revert`**: `revert` and `revert-layer` roll a property back past the whole author origin, so a presentation
  attribute on the same element is discarded too; the SVG user-agent style sheet sets none of the properties read here
  except `overflow` (`hidden` for a marker, pattern, symbol, image, and nested `svg`), so the result is the inherited
  value for an inherited property and the initial value for the others.
- **Paint server templates**: the stops of a gradient and the children of a pattern that are taken through `href` are
  treated as children of the gradient or pattern that was referenced: they inherit `color`, `fill`,
  `stop-color: inherit` and the like from it and from its ancestors, so `currentColor` in a template means the `color`
  of the gradient that uses the template. The attributes the referenced element does not specify are taken from the
  first template along the chain that does: `x1` to `y2`, `cx` to `fr`, `gradientUnits`, `gradientTransform`,
  `spreadMethod`, and for a pattern `x`, `y`, `width`, `height`, `patternUnits`, `patternContentUnits`,
  `patternTransform`, `viewBox`, and `preserveAspectRatio`; a linear and a radial gradient share only the units, the
  transform, and the spread method, and a chain that loops ends where it closes.
- **`symbol`**: a `symbol` is drawn only through a `use`, never where it is written. The `use` gives it a viewport at
  the `x` and `y` of the `use` plus those of the symbol, with the `width` and `height` of the `use`, else of the symbol,
  else 100%; the `viewBox` is fitted with the symbol's `preserveAspectRatio`, and the content is clipped to the viewport
  unless `overflow` is `visible` or `auto`. A viewport with no width or height draws nothing. Percentages and
  viewport units inside the content resolve against the size of the `viewBox` when there is one, else against the
  viewport.
- **`opacity`**: the opacity of a container (`g`, `a`, `switch`, a nested `svg`, the instance of a `symbol` or a `use`)
  with two or more children that render is applied to the children as one group, composited once, so overlapping
  children do not show through each other; a shape with a fill and a stroke (or markers), and a text with a stroke, is a
  group too. The group is charged to the effects budget like a filter before it is allocated; when the budget is spent
  the group is drawn directly with the opacity multiplied into each paint. The markers of a shape are part of its
  painting: its `opacity`, `clip-path`, `mask`, and `filter` apply to them too. The effects of an element apply in the
  order of CSS: the filter, then the clip path, then the mask, then the opacity; the root `svg` has them as well.
- **Nested `svg`**: an `svg` inside the document establishes a viewport of its own (SVG 2, Structure 5.1), where it is
  written or through a `use`. It is placed at its `x` and `y` (default 0) with its `width` and `height`, which when
  absent, `auto`, or negative are 100% of the viewport of its parent (a percentage is one of it too), and a size of zero
  draws nothing; a `use` that references it gives it its own `width` and `height` unless they are `auto` or negative.
  The `viewBox` is fitted with the element's `preserveAspectRatio` (all aligns, `meet` and `slice`), the content is
  clipped to the viewport unless `overflow` is `visible` or `auto` (`hidden` is the user-agent value of an inner `svg`,
  and `scroll` clips), and percentages inside the element resolve against the size of the `viewBox` when there is one,
  else against the size of the viewport; the units `vw` and `vh` stay those of the root. The element's `transform`
  applies (SVG 2) before its position, its presentation properties are inherited by its content, and its own `opacity`,
  `clip-path`, `mask`, and `filter` apply to the clipped content, in the user space of the content, as in Chromium.
  Nested elements nest, each clipped to its own viewport. A position binding for an element inside a nested `svg` is
  reported as `svg-binding-unsupported`.
- **`visibility`**: `visible`, `hidden`, and `collapse` (hidden for SVG); it is inherited, so a hidden group hides what
  it holds unless a descendant says `visible`, which is then painted. A hidden element paints nothing (its fill,
  stroke, markers, picture, or glyphs) but keeps its place: a hidden `tspan` still advances the text, and a hidden
  element still counts in a bounding box, so an `objectBoundingBox` clip path, mask, gradient, or filter on its group is
  as large as with it. The instance of a `use` inherits the `visibility` of the `use`; the content of a marker, pattern,
  mask, or clip path inherits it from its own ancestors; a child of a `clipPath` that is hidden adds nothing to the
  clip (a run of a text with the same); and the markers of a hidden shape are not drawn (as in Chromium).
- **`paint-order`**: `normal`, or the keywords `fill`, `stroke`, and `markers`, each at most once, in the order they
  are to be painted; the ones left out follow in that order, so `paint-order: stroke` is `stroke fill markers`. It is
  inherited and applies to shapes and to text (each run of a text paints its own fill and stroke in the order), so a
  stroke can be painted under its fill, and a marker under or between the two. A value with a keyword twice, an
  unknown keyword, or `normal` with another keyword is invalid and dropped.
- **Invalid values are dropped**: a property value that does not parse (`fill="oops"`, `stroke-width="3furlong"`, an
  invalid `rgba()`) is ignored as if it were not written, so the next source (a style sheet beneath an inline style) or
  the inherited or initial value applies, as in a browser. A malformed geometry attribute of a shape (`width`, `d`,
  `points`, `transform`, the root `viewBox`) is a fault of the document and throws `InvalidDataException` when the
  renderer reaches the element, and a list of text positions (`x`, `dx`, ...) with a bad entry is ignored as a whole.
- **Keywords are case-insensitive**: `fill-rule="EVENODD"`, `CALC(1PX + 1PX)`, `rx="AUTO"` and `display="NONE"` work.
  CSS-wide `initial` gives the property's own initial value; `inherit`, `unset` follow CSS.
- **Properties**: `clip-rule` is inherited (a `clip-rule` on a `clipPath` applies to its children); a marker `orient`
  takes an angle in `deg`, `grad`, `rad` or `turn`; a marker with `overflow="inherit"` takes the computed `overflow` of
  its parent; an `image` `href` is parsed as a URL (leading and trailing white space and control characters, and tabs
  and newlines inside, are removed); a `url()` that names another document never resolves, so the fallback color is
  painted; `font-style: oblique <angle>` and `image-rendering: smooth`/`high-quality` are accepted; `line-height` is not
  a presentation attribute (only a style sheet or `style` sets it); a `pattern` takes content only from a `pattern`
  named by its `href`; only the filter primitive elements are primitives of a `filter`.
- **Content that is referenced**: a marker, pattern, mask, or clip path inherits its presentation from its own ancestors
  in the document (for example the `fill` of the root `svg`), never from the shape that references it.

A pattern's content has its origin at the tile's `(x, y)`: without a `viewBox`, `x` and `y` move the tile and its
content together, and `patternContentUnits="objectBoundingBox"` scales the content by the size of the box and does not
offset it by the position of the box.

#### Lengths, Units, and font-size

Anywhere SVG takes a length, `SvgCodec` accepts a number (user units), a number with a CSS unit,
a percentage, or a math function. A unit follows the number with no space (`12px`, not `12 px`) and
is not case sensitive (`10PX` is `10px`).

| Unit | Meaning | In user units |
| --- | --- | --- |
| `px` | CSS pixel | 1 |
| `pt` | point | 96/72 (1.333...) |
| `pc` | pica | 16 |
| `in` | inch | 96 |
| `cm`, `mm`, `Q` | centimeter, millimeter, quarter-millimeter | 96/2.54, 96/25.4, 96/101.6 |
| `em` | the element's own `font-size` (the parent's, for `font-size` itself) | font size |
| `ex` | height of the font's `x` glyph | 0.5 em when the font has no `x` glyph |
| `ch` | advance of the glyph `0` | 0.5 em when the font has no `0` glyph |
| `rem` | `font-size` of the root `svg` element | 16 when the root sets none |
| `lh`, `rlh` | the element's, and the root's, `line-height` | `normal` is 1.2 em |
| `vw`, `vh`, `vmin`, `vmax` | 1% of the root viewport width, height, smaller side, larger side | see note |

The viewport units use the root viewport in user units - the `viewBox` size, as a percentage does
at the root. A browser instead uses the size the SVG is displayed at, so the two differ only when
the root `width`/`height` and the `viewBox` disagree.

`lh` and `rlh` follow the `line-height` set by a `style` attribute, a `style` element rule or the
`font` shorthand (a number multiplies each element's own font size; a length, `em` or percentage is
fixed where it is declared). Inside `line-height` itself, `lh` is the parent's line height and, on
the root `svg`, `rlh` is the initial 1.2 x 16 = 19.2, as in CSS, so `line-height: 2lh` never refers
to itself. A root `width`/`height` in `em`, `rem`, `lh` or `rlh` uses the root's own font size and
line height (from its `style` attribute, a `style` element rule, its `font-size` attribute or its `font`
attribute), exactly as the root is drawn and as browsers size it, so `GetInfo` reports
`width="2lh" height="3rlh" font-size="10" style="line-height: 2"` as 40 by 60, and
`width="10em" height="5em"` with `<style>svg { font-size: 20px }</style>` as 200 by 100. CSS `width` and
`height` rules do not size the root, as browsers ignore them for an SVG image. A root `font-size` or
`line-height` in viewport units (`font-size: 5vw`) depends on the size it would decide, so a `width` or
`height` that uses it counts as absent: `GetInfo` and `Load` both use the `viewBox` or 300 by 150, and
the viewport unit is then resolved against that size (browsers give such an image no natural size).

`calc()` supports `+`, `-`, `*` and `/` (with spaces around `+` and `-`, as CSS requires),
parentheses and nested `calc()`, and `min()`, `max()` and `clamp()` take lengths or numbers (not
a mix). A length can be combined with a percentage or a font-relative unit (`calc(100% - 2em)`). A
division by zero, a product of two lengths and a sum of a number and a length are invalid, and an
expression is limited to 1,024 characters and 16 levels of nesting.

A math expression keeps its type, as in CSS (Values 4, "Type Checking"): `calc(2 * 10px)` is a
length, while `calc(1 + 1)` or `min(1, 2)` is a plain *number*. A number-typed result is accepted
wherever SVG 2 allows a number, and is then user units exactly like a literal `width="10"`: in
`stroke-width`, each `stroke-dasharray` entry and `stroke-dashoffset` (SVG 2 Painting:
`<length-percentage> | <number>`), and in every length attribute (SVG 2 "Attribute syntax"
inserts `<number>` into `<length>` and `<length-percentage>` for presentation attributes) - shape,
text, `use`, `image` and `marker` geometry, text `dx`/`dy`, gradient, pattern and mask coordinates,
the root `width`/`height` and the `font-size` attribute - so `width="calc(1 + 1)"` is 2 user units.
A mixed expression (`calc(1 + 1px)`, `calc(10% + 1)`) is always invalid. The one exception is a
`font-size` declared in CSS (a `style` attribute, a `style` element rule, or the `font` shorthand or
attribute), whose grammar has no number: a number-typed result there is ignored and the inherited
size stays. `line-height` keeps treating a number-typed result as a multiplier like a bare number
(`line-height: calc(1 + 1)` is twice each element's own font size). A negative math `line-height`
(`calc(10px - 20px)`, `calc(1 - 2)`) is clamped to 0, as CSS and the browsers do, while a negative literal (`-5px`,
`-2`) is invalid and dropped. This follows the specification text; browser behavior for a number-typed math function in
an SVG attribute has not been verified. In the `font` shorthand a negative literal line height makes the whole
declaration invalid, so `font: 10px/-5px serif` is ignored and its size and family do not apply either.

**Percentages in gradient, pattern and mask coordinates.** A plain percentage and a percentage
inside `calc()` always agree. Under the default
`objectBoundingBox` units, a `%` is a fraction of 1 (`50%` is `0.5`), so `calc(10% + 5%)` is `0.15`
and `calc(0.1 + 0.2)` is `0.3`; mixing a percentage and a number (`calc(10% + 0.1)`) is invalid, and
the default value is used. Under `userSpaceOnUse` (`gradientUnits`, `patternUnits`, `maskUnits`) a
`%` is relative to the current viewport on the attribute's own axis - width for `x`, `x1`, `x2`,
`cx`, `fx` and `width`, height for the `y` family and `height`, and `sqrt(w^2 + h^2) / sqrt(2)` for
`r` and `fr`. This is a behavior change: a plain `%` in a `userSpaceOnUse` gradient, pattern or mask
region used to be a fraction of 1 (or of the shape's bounds, for a mask) and is now viewport-relative,
as in SVG 2. An omitted attribute with a percentage default uses the same basis: under
`userSpaceOnUse` an omitted `x2` is `100%` of the viewport width and an omitted `cx`, `cy` and `r`
are `50%` of the viewport width, height and diagonal basis (`fx` and `fy` follow `cx` and `cy`), so
a `userSpaceOnUse` gradient that leaves them out now spans the viewport instead of one user unit.
Under `objectBoundingBox` they stay `1` and `0.5` of the shape's box. A pattern without `width` or
`height` paints nothing, as the SVG 2 initial value is `0`. A mask region's omitted `x`, `y`,
`width` and `height` are `-10%`, `-10%`, `120%` and `120%` in both modes: of the shape's box under
`objectBoundingBox`, and of the viewport width or height under `userSpaceOnUse` (they used to be of
the shape's box in both modes).

**Paint on a shape with no width or no height.** A gradient or pattern in `objectBoundingBox` units (the default)
is ignored on a shape whose box has no width or no height, such as a horizontal or vertical `line`, as SVG 2 and the
browsers do. The fallback color written after the reference is painted instead, and without one nothing is drawn:
`stroke="url(#g) red"` on a horizontal line is red, and `stroke="url(#g)"` draws nothing. Use
`gradientUnits="userSpaceOnUse"` (or `patternUnits="userSpaceOnUse"`) to paint such a line with the gradient or
pattern. A fallback may be any color, including `rgb(...)`. A reference that names no element (`url(#missing) red`),
names an element that is not a gradient or pattern, or points into another file (`url(other.svg#g) red`) also paints
its fallback color, as SVG 2 and the browsers do, and nothing without one. A gradient without stops paints nothing,
even with a fallback.

**Effects use the fill box.** A `filter`, `mask` or `clip-path` in `objectBoundingBox` units (the default filter and
mask region, `maskContentUnits="objectBoundingBox"` and `clipPathUnits="objectBoundingBox"`) is laid out on the
element's fill geometry box, without its stroke, markers or nested filter effects, as SVG 2 and the browsers do: a
filter region of `x="0" width="0.5"` on a stroked `rect` covers the left half of the fill, and the stroke outside the
fill box is not drawn. On a group the box is the union of its children's fill geometry. On an element whose box has
no width or no height, such as a stroked horizontal `line`, such an effect draws nothing; a `userSpaceOnUse` mask or
clip path still draws it.

`font-size` can be set by an attribute, a `style` attribute, a `style` element rule, or the `font`
shorthand (for example `font: italic bold 12px/1.5 "Helvetica Neue", sans-serif`, which also resets
the style, weight and line height it does not name; the `font` attribute ranks below every other
source). An invalid font declaration is dropped as in CSS, so it does not hide a valid one from a
lower source: with `font-size="30" style="font-size: bad"` the size is 30, and only when no source is
valid is the parent's value inherited. In the `font` shorthand the style, variant, weight and stretch
components may each appear at most once (`bold bold` and `italic oblique` are invalid; `normal` may
fill any free slot), and the size needs a unit (`font: 12 serif` and `font: 0.5 serif` are invalid;
only `0` may be bare). It accepts:

- a length or percentage, resolved against the parent's size (`font-size="10px"`, `2em`, `120%`);
- the keywords `xx-small`, `x-small`, `small`, `medium`, `large`, `x-large`, `xx-large` and
  `xxx-large`, which are 9, 10, 13, 16, 18, 24, 32 and 48 pixels as in the major browsers (the CSS
  Fonts specification gives 9.6, 12, 14.2, 16, 19.2, 24, 32 and 48, and no longer requires fixed
  values);
- `larger` and `smaller`, which multiply and divide the parent's size by 1.2;
- `inherit`, `initial` (16) and `unset`.

The CSS-wide keywords `inherit`, `initial`, `unset` and `revert` (and `revert-layer`) work
the same way on `font-family`, `font-weight` and `font-style` (`initial` is the default family,
weight `400` and `normal`; `revert` discards the attribute written below it and gives the inherited value, as `unset`
does for these properties), and used alone as the `font` value (`font: inherit`, `font: revert`) they reset every
font property - `font-family` included - not just the size. A quoted `"inherit"` is a family name, not
a keyword. The `font-weight` and `font-style` keywords (`normal`, `bold`, `italic`, `oblique`) are
accepted in any letter case in an attribute, a `style` attribute and a `style` element rule.
`font-style: oblique` and the `font` shorthand also accept an angle after `oblique`, in `deg`,
`grad`, `rad` or `turn` between -90deg and 90deg (`oblique 10deg`, `oblique 0.25turn`); the angle is
validated but not used to slant text, and `oblique` renders with the italic face. An out-of-range
or malformed angle makes the declaration invalid, so it is dropped.

A `font-family` list is split only at commas outside quotes, so a quoted name may contain a comma
(`"Acme, Sans", sans-serif`), the quotes are removed, and a registered family and the default
resolution see the same names. CSS backslash escapes in a family name are decoded (`Acme\, Sans`,
`\41 cme`); a backslash before a newline joins the lines inside a quoted name and invalidates an
unquoted list, which is then dropped like any invalid declaration.

Text is laid out as browsers lay it out (checked against Microsoft Edge):

- **`tspan` and `a` runs.** A `tspan` or `a` inside a `text` draws its characters in its own style: its
  presentation attributes, `style` attribute, and stylesheet rules (classes, `text tspan` selectors) for `fill`,
  `stroke`, `opacity`, `font-family`, `font-size`, `font-weight`, and `font-style`, inherited by nested elements. The
  `opacity` of the `text` applies to all its runs together, so a run drawn over another covers it. A gradient on a
  `tspan` spans the whole text. `title`, `desc`, and `metadata` inside a text are not drawn.
- **Positions.** `x`, `y`, `dx`, and `dy` on a `text` or `tspan` are lists with one entry per character
  (`x="10 30 50"`); a nested element's entries win over its parent's. An absolute `x` or `y` starts a new text chunk
  (a new line of a multi-line label), and a `dy` moves the text that follows too (`dy="0.71em"`, as Vega writes it).
  An `x` or `y` entry that is not a length makes the document invalid, as a single `x` does; a bad `dx` or `dy`
  entry ends that list.
- **Anchors.** `text-anchor` aligns each chunk as a whole, by the anchor of the chunk's first character.
- **`baseline-shift`.** A length moves the characters up, a percentage is of the font size, and `super`/`sub` move
  them by half the font's ascent plus descent.
- **White space.** Tabs and line breaks are spaces, consecutive spaces collapse to one (also across `tspan`
  boundaries), and spaces at the start and end of the text are removed; `xml:space="preserve"` keeps every space.
- **Spacing.** `letter-spacing` adds space after every character, the last one too, so a centered or end-anchored
  label is placed with that trailing space as in the browsers; `word-spacing` adds space after every space and
  no-break space (on top of the letter spacing). Each takes a length (`2px`, `0.1em`), a percentage of the font size
  (`10%`), or `normal`, may be negative, is inherited, and keeps the font's kerning; an invalid value is ignored.
- **Not supported** (drawn without, and reported): `rotate`, `textLength`, vertical
  `writing-mode`, `direction: rtl`, `dominant-baseline`, `alignment-baseline`, and `text-decoration`. Text on a
  `textPath` is not drawn (reported).

An `a` element outside text is drawn like a group. A `switch` draws its first child that is not a `foreignObject`
and does not require the `Extensibility` feature or an extension, so a draw.io label (HTML in a `foreignObject`, then a
`text` fallback) draws its text. A nested `svg` is drawn in the viewport it establishes (see above).

Example:

```xml
<svg xmlns="http://www.w3.org/2000/svg" width="3in" height="1in" font-size="12pt">
  <rect x="0.1in" y="0.1in" width="1in" height="0.5in" fill="#4c78a8"/>
  <text x="1.3in" y="0.4in" dy="0.35em" style="font: bold 1.2em sans-serif">Bar</text>
</svg>
```

A length that cannot be understood (an unknown unit, a space before the unit, a bad `calc()`, a
mixed-type `calc()` such as `calc(1 + 1px)`, a number-typed `calc()` in a CSS-declared `font-size`,
a non-finite or too large result) is handled by the kind of
value it is:

- **Shape, text, `use`, `image` and `marker` geometry; `stroke-width`, `stroke-dashoffset`, `stroke-dasharray`**:
  `InvalidDataException`, naming the attribute.
- **Root `width`/`height`; gradient, pattern and mask coordinates**: treated as absent: the default is used (a
  percentage or viewport unit on the root `width`/`height` has no basis and is absent too).
- **`font-size`, `line-height`, `font-family`, `font-weight`, `font-style`, the `font` shorthand; text `dx`/`dy`**:
  dropped, as in CSS: the next lower source applies, else the inherited value stays.

Before units were supported, a `font-size="10px"` was rejected as corrupt; it now renders. A root
`width="1in"` used to report 1 pixel and now reports 96, so `GetInfo` and `Load` return the size
the author wrote.

#### SvgCodec Methods

##### SvgCodec.LoadWithFontFaces(Stream, ..., IReadOnlyDictionary&lt;string, IReadOnlyList&lt;SvgFontFace&gt;&gt;?)

```csharp
public static Surface LoadWithFontFaces(
    Stream stream,
    int width,
    int height,
    IReadOnlyDictionary<string, IReadOnlyList<SvgFontFace>>? fonts)
```

Decodes and rasterizes an SVG document from an open, readable stream into a new `width` x
`height` `Surface`, matching each `text` element's cascaded `font-family`/`font-weight`/
`font-style` against `fonts` - a dictionary mapping family names to the list of `SvgFontFace`
instances registered for that family. When a family has more than one registered face, the face
whose `Weight`/`Style` most closely matches the element's own cascaded `font-weight`/`font-style`
is selected: an exact style match always beats a style mismatch; among faces tied on style, the
smallest weight distance wins; among faces tied on both, the face on the same "boldness side"
(`>= 400` or `< 400`) as the request wins. A `null` value, a dictionary with no entry matching a
given `text` element's `font-family`, or a matching entry whose face list is empty, makes that
element use the default font instead (see *SvgCodec Default Fonts* below) - text is never silently
dropped.

**Exceptions:**

- `ArgumentNullException`: Thrown when `stream` is null.
- `ArgumentOutOfRangeException`: Thrown when `width` or `height` is not a valid `Surface` size (not
  pre-validated by `SvgCodec`; propagates from `new Surface(width, height)`).
- `InvalidDataException`: Thrown when the stream does not contain valid, supported SVG content.

##### SvgCodec.LoadWithFontFaces(string, ..., IReadOnlyDictionary&lt;string, IReadOnlyList&lt;SvgFontFace&gt;&gt;?)

```csharp
public static Surface LoadWithFontFaces(
    string path,
    int width,
    int height,
    IReadOnlyDictionary<string, IReadOnlyList<SvgFontFace>>? fonts)
```

Decodes and rasterizes an SVG file at the specified path, as
`LoadWithFontFaces(Stream, int, int, IReadOnlyDictionary<string, IReadOnlyList<SvgFontFace>>?)`.

**Exceptions:**

- `ArgumentNullException`: Thrown when `path` is null.
- `ArgumentException`: Thrown when `path` is an empty string.
- `ArgumentOutOfRangeException`: Thrown for the same reason as the stream overload above.
- `InvalidDataException`: Thrown for the same conditions as the stream overload above.

##### SvgCodec.Load(..., fonts, SvgLoadOptions) and SvgCodec.LoadWithFontFaces(..., fonts, SvgLoadOptions)

```csharp
public static Surface Load(Stream stream, int width, int height,
    IReadOnlyDictionary<string, TrueTypeFont>? fonts, SvgLoadOptions options)
public static Surface Load(string path, int width, int height,
    IReadOnlyDictionary<string, TrueTypeFont>? fonts, SvgLoadOptions options)
public static Surface LoadWithFontFaces(Stream stream, int width, int height,
    IReadOnlyDictionary<string, IReadOnlyList<SvgFontFace>>? fonts, SvgLoadOptions options)
public static Surface LoadWithFontFaces(string path, int width, int height,
    IReadOnlyDictionary<string, IReadOnlyList<SvgFontFace>>? fonts, SvgLoadOptions options)
```

The same as the overloads without `options`, with explicit load options. `SvgLoadOptions` has two
properties: `UseSystemFonts` (default `true`) and `ImageResolver` (default `null`, see below);
`new SvgLoadOptions()` behaves exactly like omitting the
argument. `options` must not be null (`ArgumentNullException`); the other exceptions are as for the
overloads above.

##### Embedding External Images: SvgLoadOptions.ImageResolver

```csharp
public IImageResolver? ImageResolver { get; init; }   // DemaConsulting.CanvasNet.ImageSources

public interface IImageResolver
{
    Surface? Resolve(string href, int pixelWidth, int pixelHeight);
}
```

By default `SvgCodec` draws an `image` element only when its `href` is a base64 `data:` URI, and it
**never reads a file or the network** for any other `href` (the element draws nothing). To embed a
picture by file name, set `ImageResolver`: the codec then calls `Resolve` for every `image` whose `href`
is not a `data:` URI and not a same-document `#fragment` (an empty `href` is never passed either), and
draws the `Surface` it returns. A `data:` URI is never passed to the resolver: a nested SVG given as a
`data:image/svg+xml` URI is not supported and draws nothing, with or without a resolver (an external SVG file can be
embedded through the resolver). This is an explicit opt-in: **the codec still performs no I/O itself -
the only I/O is whatever your resolver does**, so what it may reach (a folder, a file-access policy, an
allow-list) is your decision.

`FolderImageResolver` of the core package (see the core user guide, *Linked Images*) resolves each link relative to
the document under `FolderImageResolverOptions.FileAccess`: the default reads every regular local file and never the
network. For an untrusted document use
`FileAccessPolicy.Combine(FileAccessPolicy.UnderRoots(folder), FileAccessPolicy.NoSymlinks)` (see the core user
guide, *Migrating from the Folder Sandbox*). It hands the file to the image source
that claims its extension (or the link to the source that claims its URI scheme), and bounds the depth,
the cycles, the number of images, and the pixels they may use in total (a picture over that budget is refused before
it is decoded, with the warning `svg-image-too-large`). A query after a file name (`logo.png?v=2`) is
ignored, and a fragment (`report.pdf#page=3`) is read as `name=value` parameters: `#page=N` chooses the page of a
PDF or VSDX document, `#slide=N` (or `#page=N`) the slide of a presentation, and `#view=front` the view of a model
(and `#azimuth=`/`#elevation=` its angles, `#projection=` its projection)
(viewer package); `#def.width=20` sets a variable of a linked model (like `-D width=20`) and `#param.threshold=5` a
parameter of a
linked chart (like `--param threshold=5`; the warning `vl-param-unknown` for a name the chart does not declare); without
a fragment
page 1 is drawn. A parameter the linked file does not use is the warning
`image-fragment-unknown-parameter` (the picture is still drawn - this includes `logo.png#anything`, which used to be
ignored silently), a value that is not allowed or a page that does not exist is `image-fragment-invalid` or
`image-page-out-of-range` (nothing is drawn), and the same parameter with two values is
`image-fragment-duplicate-parameter` (the last wins). Inside an XML attribute write `&amp;` between parameters. The
Viewer user guide has the grammar and the table of parameters. The core package has a raster source; the `Svg` package
has
`SvgImageSource` for `.svg` files; and the `Scad`, `VegaLite`, `Mermaid`, `PlantUml`, `MathMl`, `Pdf`, `Pptx` and
`Vsdx` packages have one each. The `DemaConsulting.CanvasNet.Viewer` package lists them all.
The Mermaid user guide, *Example 56*, shows an SVG that embeds Mermaid diagrams next to a model and a chart, the
PlantUML user guide, *Example 71*, an SVG that embeds two PlantUML diagrams (`.puml`), and the MathML user guide,
*Example 80*, an SVG figure that embeds an equation (`.mml`, with `#display=inline` or `block`).

```csharp
// SVG files that embed raster images and other SVG files from the folder of the document
var resolver = new FolderImageResolver("assets", [new RasterImageSource(), new SvgImageSource()]);
var options = new SvgLoadOptions { ImageResolver = resolver };
using var surface = SvgCodec.Load("assets/diagram.svg", 800, 600, fonts: null, options);

foreach (var note in resolver.Diagnostics)
{
    Console.WriteLine($"{note.Severity}: {note.Message}");   // for example a link that could not be drawn
}
```

Create a **new resolver for every render**: it counts the images of one render, accumulates its
`Diagnostics`, and is not thread-safe. Nothing is cached, neither by the codec nor by the folder resolver:
every `image` element and every render calls the resolver (and its source) again, so a resolver backed by a
live source, such as a video frame, gives a fresh picture each time. The codec charges the size of the placement (and
any larger picture the resolver returns) against its own work budget, but it can only discard an oversize picture
after it exists; a resolver must protect the memory itself, as `FolderImageResolver` does by refusing a picture over
its pixel budget before it is allocated.

A resolver receives the `href` exactly as written (trimmed) and `pixelWidth` x `pixelHeight`, the size of the
element's placement rectangle **in device pixels after all transforms** (the viewBox fit and `transform`
attributes), rounded up and between 1 and `Surface.MaxDimension`. Under a rotation, a skew, or a non-uniform scale
the size is the placement's own `width` x `height` scaled by the largest stretch of the transform, so it keeps the
placement's aspect: a 100 x 50 placement under `scale(2,1)` asks for 200 x 100, not 200 x 50, because the picture is
laid out in its placement and the transform then stretches it, as in a browser. When the larger side would exceed
`Surface.MaxDimension`, both sides are scaled down together. Draw a vector
source (a rendered chart, another SVG) at that size to keep it sharp. The returned surface is fitted into the
placement rectangle with the element's `preserveAspectRatio` and drawn through the same `image-rendering`,
`opacity`, `clip-path`, `mask`, and `filter` handling as a `data:` raster. Return `null` for "not found / not
allowed": the element then draws nothing.

- **Ownership.** The codec takes ownership of the returned surface and disposes it after drawing:
  return a surface you own exclusively, never one you keep or reuse.
- **Budget.** Each call is charged (the placement's pixel area plus a fixed overhead, before the call)
  against the codec's shared work budget, so a document cannot make you load an unbounded number of
  pictures (fewer than 500 calls); a surface larger than the requested size is charged for the extra
  pixels and is dropped when the budget is exhausted. `FolderImageResolver` additionally bounds the nesting
  depth, cycles, and the number of images.
- **Errors.** An exception thrown by your resolver propagates to the caller of `Load` unchanged (it is
  trusted host code, not untrusted document content), except that a `FormatException` is wrapped in an
  `InvalidOperationException` so it is not mistaken for invalid SVG data. `FolderImageResolver` throws
  `ImageSourceException` for a file that exists but cannot be drawn, and only warns for a link it cannot
  resolve.
- **Scope.** `feImage` does not use the resolver; an external `feImage` `href` still draws nothing.
- **Other SVG readers.** A browser or WeasyPrint draws nothing for an `image` that links a model, a chart, a diagram, or
  a page of a document. `SvgFlattener` of the Viewer package (the `canvasnet flatten` command) writes a copy of such a
  drawing in which those links are replaced by the pictures (diagrams, charts, and equations as vector graphics spliced
  in, the rest as PNG pictures of their placement size), so any SVG reader shows it.

To write your own resolver, implement `IImageResolver`; to add a format or a live source to
`FolderImageResolver`, implement `IImageSource` (see the core user guide, *Linked Images*):

```csharp
// A resolver that serves one prepared picture for the link "logo"; anything else draws nothing.
sealed class LogoResolver(Func<Surface> makeLogo) : IImageResolver
{
    public Surface? Resolve(string href, int pixelWidth, int pixelHeight)
        => href == "logo" ? makeLogo() : null;   // a new surface every call; the codec disposes it
}
```

##### Position Bindings: SvgLoadOptions.BindingHandler

A position binding places a point of a shape on a feature of a picture that the same document embeds, so an arrow
lands on a node of a diagram at any output size. Declare the namespace `https://demaconsulting.com/canvasnet` (any
prefix; `cn` by convention; it is matched by the namespace URI, never fetched) and add one of these attributes:

| Attribute | Element | Receives |
| --- | --- | --- |
| `cn:x1y1` | `line` | `x1`, `y1` |
| `cn:x2y2` | `line` | `x2`, `y2` |
| `cn:center` | `circle`, `ellipse` | `cx`, `cy` |
| `cn:xy` | `text` | its single `x`, `y` (`dx`, `dy`, `text-anchor` still apply) |

The value is `#imageId selector`: the id of an `image` of the same document, white space, and one position selector
(the grammar of `PositionSelector`), which must match exactly one feature.

```xml
<svg xmlns="http://www.w3.org/2000/svg" xmlns:cn="https://demaconsulting.com/canvasnet" viewBox="0 0 1000 568">
  <image id="flow" href="flowchart.mmd" x="285" y="162" width="430" height="280"/>
  <line x1="712" y1="221" x2="677.2" y2="286.9" cn:x2y2="#flow node:send" stroke="#ea580c"/>
</svg>
```

When `SvgLoadOptions.ImageResolver` implements `IImagePositionResolver` (the resolver of `CanvasNetViewer` does, for
Mermaid diagrams, Vega-Lite charts, and the anchors of OpenSCAD models), the codec loads each bound image once before
it paints, maps the pixel of the matching feature through the placement of the image (x, y, width, height,
`preserveAspectRatio` of the drawn size, and its transforms) into the user space of the bound element, writes both
numbers (rounded to 3 decimals), and paints that same picture. Every binding is reported, in document order, to
`SvgLoadOptions.BindingHandler` as an `SvgPositionBinding` (element, attribute, image id, selector, the written `X` and
`Y`, or a `Code`). A binding that cannot be resolved keeps the numbers written in the file and never fails the load;
its code is one of `svg-binding-malformed`, `svg-binding-image-missing`, `svg-binding-unsupported` (wrong element,
content inside `defs`, a pattern, marker, mask, clip path, nested `svg` or a `use`, a text with a list of x or y, a
`data:` image, or a resolver or file that reports no positions), `svg-binding-unmatched`, `svg-binding-ambiguous`,
`svg-binding-unavailable` (the picture was not drawn, or the feature has no pixel), and `svg-binding-singular`.

```csharp
var bindings = new List<SvgPositionBinding>();
var options = new SvgLoadOptions
{
    ImageResolver = CanvasNetViewer.CreateImageResolver("figures"),
    BindingHandler = bindings.Add
};
using var surface = SvgCodec.LoadWithFontFaces("figures/framed.svg", 1200, 682, null, options);
var failed = bindings.Where(b => !b.IsResolved).ToList();   // fail the build here if you need to
```

Not supported yet: the points of `path`, `polyline`, and `polygon`, `data-cn-*` attributes for SVG inside HTML, and
bindings inside the content of a `use`.

##### Authoring Hints: SvgLoadOptions.HintHandler

Set `SvgLoadOptions.HintHandler` to learn about constructs that draw but are likely mistakes. After the document is
painted, the codec calls the handler at most once per hint code with an `SvgHint` (`Code`, `Message`, and `Count`, the
number of occurrences); the message names the first occurrence (its element, `id`, and pixel position). A hint never
changes the pixels and never fails the load, and no analysis runs when no handler is set.

The one code today is `svg-arrowhead-shape` (`SvgHint.ArrowheadShapeCode`): a filled triangle (or a notched four-point
arrow shape) drawn by hand on the end of a stroked, unfilled `line`, `polyline`, or `path` that has no marker at that
end. Such a head does not turn or move with the connector; draw it with a `marker` instead: on `marker-end` with
`orient="auto"` at the end of the connector, or on `marker-start` with `orient="auto-start-reverse"` at its start. To
keep false alarms rare, a head counts only when its longest edge is 1.5 to 12 times the
connector's stroke width and its center is within that length of the connector end, and content inside `defs`,
`marker`, `symbol`, `pattern`, `mask`, and `clipPath`, content drawn through `use`, and nested SVG files report
nothing.

```csharp
var hints = new List<SvgHint>();
using var surface = SvgCodec.LoadWithFontFaces("figure.svg", 1200, 800, null, new SvgLoadOptions { HintHandler = hints.Add });
foreach (var hint in hints)
{
    Console.WriteLine($"{hint.Code}: {hint.Message}");
}
```

##### Unsupported Features: SvgLoadOptions.UnsupportedFeatureHandler

Set `SvgLoadOptions.UnsupportedFeatureHandler` to learn about text and filters the codec cannot draw as written. After
the document is painted,
the codec calls the handler at most once per code with an `SvgUnsupportedFeature` (`Code`, `Message`, and `Count`, the
number of elements); the message lists the features or reasons and names the first element (its name, `id`, and the
start of its text). A report never changes the pixels and never fails the load, and no checks run when no handler is
set. Content drawn through `use`, `marker`, `pattern`, `mask`, and `clipPath` reports too; content that is never drawn
(inside `defs`, or a `switch` child that is not chosen) does not.

- `svg-text-not-drawn` (`SvgUnsupportedFeature.TextNotDrawnCode`): text that is not drawn at all - text on a `textPath`,
  an unknown element inside a `text`, the HTML of a `foreignObject`, a `text` inside an unknown element, or a `switch`
  without a drawable child, text with a negative `font-size`, text under a transform that overflows, and text whose
  coordinates are beyond the supported range.
- `svg-text-unsupported` (`SvgUnsupportedFeature.TextUnsupportedCode`): text drawn without a feature it uses - `rotate`,
  `textLength`, a vertical `writing-mode`, `direction: rtl`, `dominant-baseline`,
  `alignment-baseline`, `text-decoration`, an unsupported `baseline-shift`, and a character that no font has a glyph
  for (drawn as the missing-glyph box, named by its code point).

```csharp
var unsupported = new List<SvgUnsupportedFeature>();
using var surface = SvgCodec.LoadWithFontFaces(
    "figure.svg", 1200, 800, null, new SvgLoadOptions { UnsupportedFeatureHandler = unsupported.Add });
foreach (var feature in unsupported)
{
    Console.WriteLine($"{feature.Code} ({feature.Count}): {feature.Message}");
}
```

##### SvgImageSource

```csharp
public sealed class SvgImageSource : IImageSource   // Name "svg"; Extensions [".svg"]; no Schemes
```

`SvgImageSource` lets one SVG file be embedded in another (or in any document that draws through a
`FolderImageResolver`). It draws the file at the size of its placement over a transparent background and
resolves the file's own `image` elements through the resolver of the request, so relative links inside the
nested file resolve against its own folder and the limits of the whole render apply: SVG files that embed each
other stop with a warning instead of recursing without end. A position binding of the nested file that is not resolved
is a warning of the result with its `svg-binding-*` code, and text the nested file cannot draw is an `Unsupported` note
with its `svg-text-*` code; with `ThrowOnUnsupportedFeature` set on the request, such text throws
`UnsupportedImageFeatureException` instead.

##### SvgCodec Default Fonts

A `text` element is drawn even when you register no font. For each `text` element the font is
chosen in this order:

1. **A font you registered** for a family in the element's `font-family` list (case-insensitive;
   the whole list is checked against your dictionary first, so a registered family anywhere in the
   list wins over a generic keyword).
2. **Otherwise, each family of the `font-family` list, in order:** a generic keyword is drawn with
   a bundled Liberation font - `sans-serif`, `system-ui`, `ui-sans-serif`, `cursive`, and
   `fantasy` with Liberation Sans; `serif` and `ui-serif` with Liberation Serif; `monospace` and
   `ui-monospace` with Liberation Mono - and any other name is looked up among the fonts installed
   on the machine, matching the family name exactly (ignoring case).
3. **Otherwise,** Liberation Sans.

Bold is chosen when the cascaded `font-weight` is 600 or more, and italic when `font-style` is
`italic` or `oblique`; the installed or bundled variant that matches is used. Installed fonts differ
between machines, so the same SVG can look different on different hosts. For output that is
identical everywhere, pass `new SvgLoadOptions { UseSystemFonts = false }`: installed fonts are then
never consulted and every text you did not register a font for uses the bundled Liberation fonts.

**Characters the font lacks.** Whatever font was chosen, a character it has no glyph for - `∝` (U+221D), `≫`
(U+226B), most arrows and mathematical operators are not in the Liberation fonts - is drawn per character with the
bundled Noto Sans, Noto Sans Math, or Noto Sans Symbols 2 (the fallback of the core `GlyphFallback`, never an installed
font), scaled to the font size, in the regular style and without kerning against a neighbor from another font. Text
anchoring and measuring use the same advances, so a mixed run stays aligned. A character that no bundled font covers
(a private-use or CJK character, for example) is drawn as the chosen font's own missing-glyph box and reported as
`svg-text-unsupported` through `SvgLoadOptions.UnsupportedFeatureHandler` (see *Unsupported Features* above).

```csharp
// Reproducible: text is drawn with the bundled Liberation fonts on every machine
var surface = SvgCodec.Load("diagram.svg", 800, 600, fonts: null,
    new SvgLoadOptions { UseSystemFonts = false });
```

##### SvgCodec.Load(Stream stream, int width, int height, IReadOnlyDictionary&lt;string, TrueTypeFont&gt;? fonts = null)

```csharp
public static Surface Load(
    Stream stream,
    int width,
    int height,
    IReadOnlyDictionary<string, TrueTypeFont>? fonts = null)
```

Decodes and rasterizes an SVG document from an open, readable stream into a new `width` x
`height` `Surface`, using at most one `TrueTypeFont` per font-family. A thin wrapper over the
richer `SvgFontFace`-list overload above: each registered font is wrapped as a single
normal-weight (`400`)/normal-style face, so every `text` element always resolves to that single
registered font, regardless of its own `font-weight`/`font-style` - exactly as before the richer
overload existed. If `fonts` is supplied, `text` elements are rendered using the matching
`TrueTypeFont` keyed by family name; unmatched or missing fonts make that `text` element use the
default font (see *SvgCodec Default Fonts* above) rather than being skipped or throwing. Callers
registering more than one face per family (bold/
italic variants) should call the richer overload directly instead. Because the richer overload is
named `LoadWithFontFaces` rather than sharing the `Load` name, there is no ambiguity between the
two: `Load(stream, width, height, null)` always resolves to this legacy single-font-per-family
overload with no fonts registered, and `LoadWithFontFaces(stream, width, height, null)` always
resolves to the richer per-face overload with no fonts registered - each call is unambiguous
regardless of which overload the caller intends.

**Exceptions:**

- `ArgumentNullException`: Thrown when `stream` is null.
- `ArgumentOutOfRangeException`: Thrown when `width` or `height` is not a valid `Surface` size (not
  pre-validated by `SvgCodec`; propagates from `new Surface(width, height)`).
- `InvalidDataException`: Thrown when the stream does not contain valid, supported SVG content.

##### SvgCodec.Load(string path, int width, int height, IReadOnlyDictionary&lt;string, TrueTypeFont&gt;? fonts = null)

```csharp
public static Surface Load(
    string path,
    int width,
    int height,
    IReadOnlyDictionary<string, TrueTypeFont>? fonts = null)
```

Decodes and rasterizes an SVG file at the specified path, as `Load(Stream, int, int, ...)`.

**Exceptions:**

- `ArgumentNullException`: Thrown when `path` is null.
- `ArgumentException`: Thrown when `path` is an empty string.
- `ArgumentOutOfRangeException`: Thrown for the same reason as `Load(Stream, int, int, ...)`.
- `InvalidDataException`: Thrown for the same conditions as `Load(Stream, int, int, ...)`.

##### SvgCodec.GetInfo(Stream stream)

```csharp
public static ImageInfo GetInfo(Stream stream)
```

Parses the SVG document's root `svg` start-tag and its own attributes and returns an `ImageInfo`
describing its intrinsic size, without rasterizing pixel data. Uses `viewBox` when present; otherwise
falls back to `width`/`height` attributes; otherwise falls back to the CSS/UA default replaced-element
intrinsic size of 300x150. The document body is read only when the root has no `viewBox` and a
`width` or `height` in `em`, `ex`, `ch`, `rem`, `lh` or `rlh`, so a `style` element's `font-size`
or `line-height` sizes it as `Load` draws it; when that body is not well-formed, the size comes from
the start-tag alone. `Channels` is always 4 and `HasAlpha` is always true.

**Exceptions:**

- `ArgumentNullException`: Thrown when `stream` is null.
- `InvalidDataException`: Thrown when the stream is not well-formed XML up to and including the
  root start-tag, its character count exceeds the document character cap, its root element is not
  named `svg`, or its `viewBox` attribute is present but malformed (not exactly four numbers, or
  non-positive width/height). A malformed or unparseable `width`/`height` attribute is **not**
  included in this list: such a value is treated as absent and falls back to the next sizing tier
  (ultimately the 300x150 default size) rather than throwing. For a font-relative root size it is also
  thrown when matching the document's stylesheet against the root exceeds the CSS matching budget.

##### SvgCodec.GetInfo(string path)

```csharp
public static ImageInfo GetInfo(string path)
```

Parses an SVG file at the specified path and returns an `ImageInfo`.

**Exceptions:**

- `ArgumentNullException`: Thrown when `path` is null.
- `ArgumentException`: Thrown when `path` is an empty string.
- `InvalidDataException`: Thrown for the same conditions as `GetInfo(Stream)`.

When rendering a `.pptx` presentation via the separate `DemaConsulting.CanvasNet.Pptx` package's
`PptxDocument.Render`, a `<p:pic>` picture blip that declares only a Microsoft SVG extension
fallback (no raster `r:embed`/`r:link`, only `<a:extLst>/<a:ext>` wrapping an
`<asvg:svgBlip r:embed="...">`) is automatically resolved and rasterized via `SvgCodec` at the
referenced SVG's own intrinsic size - no extra caller code is required beyond calling
`PptxDocument.Render` itself.

## Examples

### Example 14: Decoding and Rasterizing an SVG Document

```csharp
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Svg;
using System.IO;
using System.Text;

const string svg = """
    <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100">
      <rect x="10" y="10" width="80" height="80" fill="#0080ff"/>
    </svg>
    """;

// Probe the intrinsic size from the viewBox before rasterizing.
using var probeStream = new MemoryStream(Encoding.UTF8.GetBytes(svg));
var info = SvgCodec.GetInfo(probeStream);
Console.WriteLine($"{info.Width}x{info.Height}"); // Output: 100x100

// Rasterize the document into a caller-chosen 64x64 surface (SvgCodec is decode-only).
using var loadStream = new MemoryStream(Encoding.UTF8.GetBytes(svg));
using var surfaceSvg = SvgCodec.Load(loadStream, 64, 64);
Console.WriteLine(surfaceSvg[32, 32].A); // Output: 255 (well inside the filled rectangle)
```
