using System.Globalization;
using System.Numerics;
using System.Xml;
using System.Xml.Linq;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.CanvasNet.Svg.ModelRenderer;
using DemaConsulting.CanvasNet.Svg.Serialization;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Svg;

/// <summary>
///     Provides hand-rolled, dependency-free decoding (rasterization) of a useful subset of SVG
///     (Scalable Vector Graphics) documents onto a <see cref="Surface"/> pixel buffer.
/// </summary>
/// <remarks>
///     <para>
///     <c>SvgCodec</c> is decode-only: unlike <see cref="BmpCodec"/>, <see cref="PngCodec"/>,
///     <see cref="TiffCodec"/>, and <see cref="JpegCodec"/>, it has no <c>Save</c> method. SVG is a
///     textual, vector document format rather than a fixed-size raster format, so "saving" a
///     <see cref="Surface"/> back to SVG would require tracing raster pixels into vector shapes -
///     a fundamentally different (and out of scope) problem from rasterizing an existing document.
///     </para>
///     <para>
///     Parsing reads the document with a hardened, budgeted XML reader into a typed in-memory model (see
///     <c>SvgReader</c>) and renders that model: the one render path of the library. No third-party XML or SVG package is
///     referenced, a DTD is never processed, and no external resource is ever resolved.
///     </para>
///     <para>
///     <b>Standards.</b> The renderer follows SVG 2 (SVG 1.1 where SVG 2 is silent), CSS Cascade 4, CSS Values 4, CSS
///     Color 4, CSS Masking 1, Filter Effects 1 and the URL Standard, and what Chromium and Firefox do, not a private
///     dialect: for example <c>currentColor</c> and the inherited <c>color</c> property, <c>display: none</c>, an
///     inherited <c>clip-rule</c>, a marker <c>orient</c> in any angle unit, keywords and function names matched without
///     regard to case, an invalid declaration dropped so a lower source applies (CSS Syntax 3), and the content of a
///     marker, pattern, mask, or clip path inheriting from its own ancestors. A malformed geometry attribute (a shape
///     length, <c>d</c>, <c>points</c>, <c>transform</c>, the root <c>viewBox</c>) is still a fault of the document that
///     fails the render with <see cref="InvalidDataException"/> instead of being guessed at.
///     </para>
///     <para>
///     <b>Supported subset.</b> Shapes <c>rect</c> (including rounded corners), <c>circle</c>,
///     <c>ellipse</c>, <c>line</c>, <c>polyline</c>, <c>polygon</c>, and <c>path</c> (the full
///     <c>d</c> mini-language: <c>M/m L/l H/h V/v C/c S/s Q/q T/t A/a Z/z</c>); <c>g</c> grouping
///     with attribute inheritance and nested <c>transform</c>; the <c>transform</c> attribute's
///     <c>translate</c>/<c>scale</c>/<c>rotate</c>/<c>skewX</c>/<c>skewY</c>/<c>matrix</c>
///     functions; presentation attributes <c>fill</c>, <c>fill-opacity</c>, <c>fill-rule</c>,
///     <c>stroke</c>, <c>stroke-width</c>, <c>stroke-opacity</c>, <c>stroke-linecap</c>,
///     <c>stroke-linejoin</c>, <c>stroke-miterlimit</c>, <c>stroke-dasharray</c>,
///     <c>stroke-dashoffset</c>, and <c>opacity</c>; <c>defs</c> plus <c>linearGradient</c>/
///     <c>radialGradient</c> (with <c>stop</c> children, <c>gradientUnits</c>,
///     <c>gradientTransform</c>, <c>spreadMethod</c>, and a single linear <c>href</c>/
///     <c>xlink:href</c> template-inheritance chain, cycle-checked); <c>use</c> (with
///     <c>x</c>/<c>y</c> translation); <c>marker</c> (referenced from a <c>line</c>/
///     <c>polyline</c>/<c>polygon</c>/<c>path</c>'s <c>marker-start</c>/<c>marker-mid</c>/
///     <c>marker-end</c> presentation attributes via <c>url(#id)</c>; supports
///     <c>markerWidth</c>/<c>markerHeight</c>/<c>refX</c>/<c>refY</c>/<c>markerUnits</c>
///     (<c>strokeWidth</c> or <c>userSpaceOnUse</c>)/<c>orient</c> (<c>auto</c>,
///     <c>auto-start-reverse</c>, or a fixed angle in degrees) and an optional <c>viewBox</c>
///     fitted with the same "meet, centered" policy described below; marker content renders with
///     its own fresh presentation-attribute cascade, never the referencing shape's fill/stroke -
///     see this class's <c>RenderMarkers</c>/<c>RenderOneMarker</c> remarks for the documented
///     vertex-placement, orientation-averaging, and multi-subpath simplifications); a
///     <c>rect</c>/<c>circle</c>/<c>ellipse</c>/<c>line</c>/<c>polyline</c>/<c>polygon</c>/
///     <c>path</c>/<c>text</c> element's own <c>filter="url(#id)"</c> presentation attribute
///     (resolved via the same <c>url(#id)</c> dangling-reference tolerance, per element only -
///     never for a <c>g</c>/<c>symbol</c> group, and never for a shape's own marker content),
///     referencing a <c>filter</c> element whose <c>fe*</c> primitive children
///     (<c>feFlood</c>, <c>feGaussianBlur</c>, <c>feOffset</c>, <c>feComposite</c> with
///     <c>operator</c> <c>over</c>/<c>in</c>/<c>out</c>/<c>atop</c>/<c>xor</c>/<c>arithmetic</c>,
///     <c>feMerge</c>/<c>feMergeNode</c>, <c>feBlend</c>, <c>feColorMatrix</c>,
///     <c>feComponentTransfer</c>, <c>feMorphology</c>, <c>feConvolveMatrix</c>,
///     <c>feDisplacementMap</c>, <c>feTile</c>, <c>feDropShadow</c>, <c>feImage</c>,
///     <c>feDiffuseLighting</c>, <c>feSpecularLighting</c>, and <c>feTurbulence</c> - the full
///     set of standard SVG filter primitives) are evaluated in document order against an
///     offscreen buffer sized to
///     the filter region, with the <c>SourceGraphic</c> and <c>SourceAlpha</c> implicit inputs
///     supported; the filter region defaults to <c>objectBoundingBox</c>'s standard
///     <c>-10% -10% 120% 120%</c> of the element's object bounding box (its fill geometry, without
///     stroke or markers, the same box a mask, an <c>objectBoundingBox</c> clip path and a gradient use;
///     an <c>objectBoundingBox</c> effect on a box with no width or no height draws nothing)
///     (each independently overridable via <c>x</c>/<c>y</c>/
///     <c>width</c>/<c>height</c>) - see this class's <c>RenderFilteredShape</c>/
///     <c>EvaluateFilterChain</c> remarks for the documented simplifications; and
///     <c>text</c> (with <c>font-family</c> resolved first against a caller-supplied font
///     dictionary and otherwise against installed fonts, the generic families
///     (<c>sans-serif</c>, <c>serif</c>, <c>monospace</c>, ...) mapped to the bundled Liberation
///     fonts, and a bundled Liberation Sans last resort - see <see cref="SvgLoadOptions"/> to disable
///     the installed-font lookup for reproducible output - plus <c>font-size</c>, <c>fill</c>,
///     <c>text-anchor</c>, and, for a caller that registers more than one <see cref="SvgFontFace"/>
///     per family via the <see cref="LoadWithFontFaces(Stream, int, int, IReadOnlyDictionary{string, IReadOnlyList{SvgFontFace}}?)"/>
///     overload, <c>font-weight</c>/<c>font-style</c>-aware closest-face matching - see this
///     class's <c>SelectClosestFace</c> remarks for the matching algorithm - laid out as styled,
///     positioned runs: <c>tspan</c> and <c>a</c> inside <c>text</c> take their own cascade
///     (presentation attributes, <c>style</c>, stylesheet rules), <c>x</c>/<c>y</c>/<c>dx</c>/<c>dy</c>
///     lists place characters, an absolute position starts a text chunk anchored by its first
///     character's <c>text-anchor</c>, <c>baseline-shift</c> moves a run, and white space collapses
///     as in browsers - see <c>SvgCodec.TextLayout.cs</c>); <c>a</c> drawn like a group and
///     <c>switch</c> drawing its first child that does not need <c>foreignObject</c>; a shape/text
///     element's own <c>clip-path="url(#id)"</c> and <c>mask="url(#id)"</c> presentation
///     attributes (resolved with the same dangling-reference tolerance as <c>filter</c>, and
///     combinable with <c>filter</c> and with each other on the same element, applied in the
///     SVG-defined <c>clip-path</c> &#8594; <c>mask</c> &#8594; <c>filter</c> order - see
///     <c>SvgCodec.ClippingAndMasking.cs</c>'s remarks for the <c>clipPathUnits</c>/
///     <c>maskUnits</c>/<c>maskContentUnits</c> unit-space handling and documented per-feature
///     simplifications); a <c>fill</c>/<c>stroke</c> <c>url(#id)</c> reference to a <c>pattern</c>
///     paint server (with <c>x</c>/<c>y</c>/<c>width</c>/<c>height</c>, <c>patternUnits</c>/
///     <c>patternContentUnits</c>, <c>patternTransform</c>, an <c>href</c>/<c>xlink:href</c>
///     content-inheritance chain, and an optional <c>viewBox</c>/<c>preserveAspectRatio</c> - see
///     <c>SvgCodec.Patterns.cs</c>'s remarks for the documented per-feature simplifications); and
///     an <c>image</c> element (with <c>x</c>/<c>y</c>/<c>width</c>/<c>height</c> placement,
///     <c>preserveAspectRatio</c> fitting, and a base64-encoded <c>data:</c> URI <c>href</c>/
///     <c>xlink:href</c> decoded via this codec's own sibling raster codecs - <see cref="PngCodec"/>,
///     <see cref="JpegCodec"/>, <see cref="BmpCodec"/>, <see cref="TiffCodec"/>, and
///     <see cref="GifCodec"/> - fully integrated with the same <c>filter</c>/<c>clip-path</c>/
///     <c>mask</c>/<c>opacity</c> pipeline every other shape/text element uses; any other
///     <b>external</b> (non-<c>data:</c>) href (a file path or URL, including an external
///     <c>.svg</c> file) renders nothing unless the caller opted in through
///     <see cref="SvgLoadOptions.ImageResolver"/>, which loads it (a model, a chart, another SVG,
///     a raster) as an already rendered <see cref="Surface"/> - the codec itself never reads a
///     file or the network. A <c>data:</c> URI is never passed to the resolver, so a nested SVG
///     data URI (<c>data:image/svg+xml</c>), a <c>data:</c> URI with an unsupported MIME type and a
///     <c>data:</c> URI without <c>;base64</c> stay unsupported and render nothing, even when a
///     resolver is set; see <c>SvgCodec.Image.cs</c>'s remarks for the full rationale).
///     </para>
///     <para>
///     <b>Out of scope (silently ignored, per element).</b>
///     SMIL animation (<c>animate</c>/<c>animateTransform</c>/<c>animateMotion</c>/
///     <c>animateColor</c>/<c>set</c>), <c>foreignObject</c>, and nested <c>svg</c> are all
///     well-formed-but-unsupported
///     constructs: encountering one never aborts the document, it is simply skipped, and every
///     other element continues to render normally. Text that is skipped this way, and text features
///     the layout ignores (<c>textPath</c>, <c>rotate</c>, <c>textLength</c>, vertical
///     writing), are reported through <see cref="SvgLoadOptions.UnsupportedFeatureHandler"/> when the
///     caller sets one. Within the supported <c>marker</c> feature itself,
///     <c>markerContentUnits</c> (a rarely-used SVG 2 attribute) is not read - explicitly out of
///     scope - while a marker's content is clipped to its <c>markerWidth</c>/<c>markerHeight</c>
///     viewport unless its <c>overflow</c> is <c>visible</c> or <c>auto</c>.
///     Within the supported <c>filter</c> feature itself, <c>filterUnits</c>, <c>primitiveUnits</c>
///     and primitive subregions (<c>x</c>/<c>y</c>/<c>width</c>/<c>height</c> on an <c>fe*</c>
///     primitive, defaulting to the union of its inputs' subregions) are honored; group-level (<c>g</c>/<c>symbol</c>)
///     filtering and filtering a shape's own marker content are both not implemented (a
///     <c>filter</c> only ever affects the single element it is set on directly); and any
///     primitive type other than the seventeen implemented filter primitives listed above (for
///     example a future/non-standard <c>fe*</c> element) is a tolerant no-op passthrough of its
///     own input rather than actually implemented. <c>feImage</c>'s element-reference form can
///     recurse back into the ordinary element walk, so filter evaluation reuses the existing
///     <c>MaxUseDepth</c> guard that already bounds <c>use</c>/marker reference depth, declining
///     the nested render once that limit is reached.
///     </para>
///     <para>
///     Within the supported <c>text</c> feature itself, the <c>font-weight</c> relative
///     keywords <c>bolder</c>/<c>lighter</c> (which resolve to a value relative to the
///     inherited weight rather than an absolute one) are not implemented - encountering either
///     keyword is tolerantly treated the same as an absent/unparseable <c>font-weight</c>,
///     falling back to the inherited value rather than throwing or guessing a relative
///     adjustment - and the <c>font-style</c> keyword <c>oblique</c> is not distinguished from
///     <c>italic</c>: both map onto the same <see cref="SvgFontStyle.Italic"/> value (see
///     <see cref="SvgFontStyle"/>'s remarks for the rationale).
///     </para>
///     <para>
///     <b>CSS <c>style</c> element and selector-based styling.</b> A <c>style</c> element's text
///     content is parsed as CSS (honoring its <c>type</c> attribute - only absent or
///     <c>text/css</c> is parsed, any other value is opaque and skipped), matching type
///     (<c>rect</c>), class (<c>.foo</c>, including a space-separated multi-class <c>class</c>
///     attribute), id (<c>#foo</c>), universal (<c>*</c>), and compound (<c>rect.foo</c>)
///     selectors, comma-separated selector lists, and the descendant (whitespace) and child
///     (<c>&gt;</c>) combinators. Sibling (<c>+</c>/<c>~</c>) combinators and pseudo-classes
///     (for example <c>:hover</c>) are not implemented - SVG rendering has no interactive state
///     for a pseudo-class to target, and this codec does not otherwise track the sibling-position
///     data a sibling combinator would need; only the individual unsupported selector is dropped
///     from its comma-separated list, not the whole rule. <c>@media</c>/other at-rules are not
///     implemented, and a trailing <c>!important</c> is tolerantly stripped, applying that
///     declaration's value at ordinary (non-<c>!important</c>) precedence rather than rejecting
///     it. Multiple matching rules for the same property resolve via standard CSS specificity
///     (id/class/type tuple comparison, universal contributing zero), with document order as the
///     tie-breaker at equal specificity; multiple <c>style</c> elements merge into one cascade
///     sharing a single document-order source-order counter, so a later <c>style</c> element's
///     equal-specificity rule outranks an earlier one. Every cascaded property resolves across
///     exactly 3 precedence tiers - a plain presentation attribute (lowest), any matching
///     stylesheet rule (next), and an inline <c>style="..."</c> attribute (highest,
///     unconditionally overriding a matching stylesheet rule regardless of its own specificity) -
///     with every tier's raw value handed to the exact same value parser a plain presentation
///     attribute already used, so no SVG-value-parsing logic is duplicated by the CSS engine. A
///     malformed individual rule or declaration is skipped (resynchronizing at the next
///     <c>}</c>/<c>;</c>) rather than aborting the whole stylesheet or document, and both the
///     number of retained stylesheet rules/selectors/declarations and the cumulative
///     selector-matching work performed against the document are bounded, mirroring this
///     codec's existing <c>GeometryWorkBudget</c>/<c>FilterWorkBudget</c> resource-safety
///     conventions.
///     </para>
///     <para>
///     <b>ViewBox fitting and <c>preserveAspectRatio</c>.</b> <see cref="Load(Stream, int, int, IReadOnlyDictionary{string, TrueTypeFont}?)"/>
///     fits the document's intrinsic user-space size into the caller-requested raster size per the
///     root <c>svg</c> element's own <c>preserveAspectRatio</c> attribute (parsed as
///     <c>[defer] &lt;align&gt; [meet|slice]</c>, with <c>defer</c> parsed and ignored - it is only
///     meaningful for an <c>&lt;image&gt;</c>-referenced external resource's own load ordering, and
///     has no observable effect either way even for a supported <c>data:</c> URI <c>&lt;image&gt;</c>,
///     since this codec decodes it synchronously in place with no separate load-ordering concept
///     at all); when absent, the SVG-defined default is <c>xMidYMid meet</c>, equivalent to CSS
///     <c>object-fit: contain</c>: the content is uniformly scaled as large as possible while
///     remaining fully visible, then centered, leaving transparent letterbox/pillarbox bars on the
///     raster's shorter axis. All ten <c>align</c> values (<c>none</c>, or a cross product of
///     <c>xMin</c>/<c>xMid</c>/<c>xMax</c> and <c>YMin</c>/<c>YMid</c>/<c>YMax</c>) and both
///     <c>meet</c>/<c>slice</c> <c>meetOrSlice</c> values are implemented via one shared fit-transform
///     helper, <c>ComputePreserveAspectRatioFit</c>, also reused by a <c>symbol</c> referenced via
///     <c>use</c> (which establishes its own nested viewport, fitted against the symbol's own
///     <c>viewBox</c> and <c>preserveAspectRatio</c> - new capability) and, for an explicit
///     <c>marker</c>-own <c>preserveAspectRatio</c> attribute only, a <c>marker</c>'s own content
///     fit against its <c>viewBox</c> (a <c>marker</c> with no explicit <c>preserveAspectRatio</c>
///     attribute keeps its original, simpler uniform-scale-about-the-origin fit unchanged, to avoid
///     double-counting a centering offset against its own <c>refX</c>/<c>refY</c> anchoring).
///     </para>
///     <para>
///     <b>Length units and percentage-based geometry.</b> Every <c>&lt;length&gt;</c> - a
///     shape/text/<c>use</c>/<c>image</c>/<c>marker</c> geometry attribute (<c>x</c>, <c>y</c>,
///     <c>width</c>, <c>height</c>, <c>rx</c>, <c>ry</c>, <c>cx</c>, <c>cy</c>, <c>r</c>,
///     <c>x1</c>/<c>y1</c>/<c>x2</c>/<c>y2</c>, <c>refX</c>/<c>refY</c>, <c>markerWidth</c>/
///     <c>markerHeight</c>), <c>stroke-width</c>, <c>stroke-dashoffset</c>, each
///     <c>stroke-dasharray</c> entry, <c>font-size</c>, each <c>text</c>/<c>tspan</c> <c>x</c>/<c>y</c>/<c>dx</c>/<c>dy</c> entry, the
///     gradient/pattern/mask-region coordinates and the root <c>width</c>/<c>height</c> - accepts a
///     bare number (user units, per SVG 2 "Units"), a number with a CSS unit, a percentage, or a
///     <c>calc()</c>/<c>min()</c>/<c>max()</c>/<c>clamp()</c> expression (CSS Values and Units
///     Level 4). Units are matched ASCII case-insensitively and converted to user units at the CSS
///     reference ratio (<c>1in = 96px</c>): the absolute units <c>px</c>, <c>pt</c>, <c>pc</c>,
///     <c>in</c>, <c>cm</c>, <c>mm</c> and <c>Q</c>; the font-relative units <c>em</c>, <c>ex</c>,
///     <c>ch</c>, <c>rem</c>, <c>lh</c> and <c>rlh</c>; and the viewport-relative units <c>vw</c>,
///     <c>vh</c>, <c>vmin</c> and <c>vmax</c>. <c>em</c>, <c>ex</c>, <c>ch</c> and <c>lh</c> resolve
///     against the element's own computed font (the <em>parent's</em> font for the <c>font-size</c>
///     property itself); <c>ex</c> is the height of the font's <c>x</c> glyph and <c>ch</c> the
///     advance of <c>0</c>, each falling back to <c>0.5em</c> when the font lacks the glyph; a
///     <c>normal</c> line height is <c>1.2em</c>; <c>rem</c> and <c>rlh</c> resolve against the root
///     <c>svg</c> element (also for a root <c>width</c>/<c>height</c>); inside <c>line-height</c>
///     itself <c>lh</c> resolves against the parent's line height and <c>rlh</c> on the root against
///     the initial values (CSS Values 4), so a line height never refers to itself; and the viewport
///     units are percentages of the root viewport in user
///     units (the same viewBox-derived basis a percentage uses), which differs from a browser only
///     when the root <c>width</c>/<c>height</c> and <c>viewBox</c> disagree. A trailing <c>%</c>
///     resolves against the current viewport, per the SVG specification's per-attribute basis rules:
///     a horizontal attribute resolves against the current viewport width; a vertical attribute
///     against the current viewport height; an axis-agnostic length (<c>stroke-width</c>, a
///     circle's <c>r</c>, and each <c>stroke-dasharray</c> entry) against
///     <c>sqrt(width^2 + height^2) / sqrt(2)</c>; and <c>font-size</c> against the parent element's
///     own already-cascaded <c>font-size</c>. The current viewport is carried by the same cascading
///     per-element render state as every other inherited presentation attribute, and is only ever
///     changed by the document root or a <c>symbol</c> referenced via <c>use</c> (see the ViewBox
///     fitting paragraph above); every other element inherits it unchanged. Quantities that are not
///     <c>&lt;length&gt;</c>s - <c>viewBox</c>, <c>transform</c> arguments, path data, <c>points</c>,
///     <c>stroke-miterlimit</c>, filter primitive parameters - stay unitless numbers per the
///     specification; a percentage on <c>stroke-miterlimit</c> is deliberately still rejected as
///     invalid numeric syntax (see below). Gradient, pattern and mask-region coordinates resolve a
///     <c>%</c> against their own coordinate space, identically for a plain percentage and one
///     inside a math function (SVG 2, Paint Servers): a fraction of <c>1</c> under the default
///     <c>objectBoundingBox</c> units, and the current viewport on the attribute's own axis
///     (width for the <c>x</c> family, height for the <c>y</c> family, the diagonal basis for
///     <c>r</c>/<c>fr</c>) under <c>userSpaceOnUse</c>; an omitted attribute whose initial value is a
///     percentage (a mask region's <c>-10% -10% 120% 120%</c>, CSS Masking 1) uses the same basis.
///     A math expression keeps its type (CSS Values
///     Level 4, "Type Checking"). One that resolves to a number (<c>calc(1 + 1)</c>) is accepted
///     wherever SVG 2 allows a <c>&lt;number&gt;</c> - the property grammar
///     <c>&lt;length-percentage&gt; | &lt;number&gt;</c> of <c>stroke-width</c>,
///     <c>stroke-dasharray</c> entries and <c>stroke-dashoffset</c> (SVG 2, Painting), and every
///     length presentation attribute, because SVG 2 "Attribute syntax" (Types 4.2) inserts
///     <c>&lt;number&gt;</c> into <c>&lt;length&gt;</c> and <c>&lt;length-percentage&gt;</c> for a
///     presentation attribute (shape/text/<c>use</c>/<c>image</c>/<c>marker</c> geometry, text
///     <c>dx</c>/<c>dy</c>, gradient/pattern/mask coordinates, the root <c>width</c>/<c>height</c>
///     and the <c>font-size</c> attribute) - and is then user units, exactly like a literal bare
///     number. A mixed expression (<c>calc(1 + 1px)</c>, <c>calc(10% + 1)</c>) is always invalid.
///     The one length-percentage-only grammar is a CSS-declared <c>font-size</c> (inline style,
///     stylesheet rule, <c>font</c> shorthand or <c>font</c> attribute), where a number-typed result
///     is ignored (class F); <c>line-height</c> keeps treating it as a multiplier. This rests on
///     the specification text alone; browser behavior for a number-typed math function in an SVG
///     attribute has not been verified.
///     </para>
///     <para>
///     <b><c>font-size</c>, <c>line-height</c> and the <c>font</c> shorthand.</b> <c>font-size</c> is
///     read from the presentation attribute, an inline <c>style</c>, a stylesheet rule, or the
///     <c>font</c> shorthand (CSS Fonts Level 4: style, weight, size, <c>/ line-height</c> and
///     family; the <c>font</c> presentation attribute ranks below every other source, and a
///     system-font keyword drops the declaration). It accepts any length above, the keywords
///     <c>xx-small</c> ... <c>xxx-large</c> (browser pixel sizes 9/10/13/16/18/24/32/48; the
///     specification's factors would give 9.6/12/14.22/16/19.2/24/32/48), <c>larger</c>/
///     <c>smaller</c> (parent times or divided by 1.2) and <c>inherit</c>/<c>initial</c>/<c>unset</c>.
///     </para>
///     <para>
///     <b>Malformed-length policy.</b> Three classes, chosen so that no raw exception ever escapes.
///     <i>Class S (strict)</i> - shape, text-container, use,
///     image and marker geometry attributes (not CSS properties): a value that is not a number, a number with a known
///     unit, a
///     percentage or a math function, that is a mixed-type math expression (a number combined
///     with a length or percentage), or that is non-finite or beyond the supported magnitude after
///     conversion, throws <see cref="InvalidDataException"/> (never a <see cref="FormatException"/>).
///     <i>Class T (tolerant)</i> - root <c>width</c>/<c>height</c>, gradient and pattern coordinates,
///     mask-region coordinates and the lists of text positions (<c>x</c>, <c>y</c>, <c>dx</c>, <c>dy</c>): an
///     unparseable value is treated as absent and the
///     usual default or fallback applies. <i>Class F (properties)</i> - every CSS property, including
///     <c>stroke-width</c>, <c>stroke-dashoffset</c>, <c>stroke-dasharray</c>, <c>font-size</c>,
///     <c>line-height</c> and the <c>font</c> shorthand: an
///     invalid declaration (including a number-typed math result in a CSS-declared
///     <c>font-size</c>) is ignored (the CSS invalid-declaration rule), so the next source applies or the value is
///     inherited or initial.
///     </para>
///     <para>
///     <b>GetInfo fallback policy.</b> <see cref="GetInfo(Stream)"/> resolves an intrinsic size in
///     three tiers: a valid <c>viewBox</c> attribute, if present; otherwise valid <c>width</c>/
///     <c>height</c> attributes (converted to user units - <c>1in</c> is 96 - using the root's own
///     <c>font-size</c> and <c>line-height</c> from its attributes, inline <c>style</c> and stylesheet rules for
///     <c>em</c>/<c>rem</c>/<c>lh</c>/<c>rlh</c>, as it is drawn; a percentage or viewport unit, or a font size or
///     line height in viewport units, has no basis and counts as absent), if both are present and parse successfully;
///     otherwise the CSS/UA
///     default replaced-element intrinsic size of 300x150. <see cref="ImageInfo.Channels"/> is
///     always <c>4</c> and <see cref="ImageInfo.HasAlpha"/> is always <see langword="true"/>,
///     since every rasterized pixel carries an alpha channel regardless of document content.
///     </para>
///     <para>
///     <b>Error-handling policy.</b> Malformed or unparseable input - an XML error (read by the document
///     reader for <see cref="Load(Stream, int, int, IReadOnlyDictionary{string, TrueTypeFont}?)"/>, and by
///     the bounded header read of <see cref="GetInfo(Stream)"/>: the root start-tag, and the body only for a
///     font-relative root size) up to the root start-tag, a
///     non-<c>svg</c> root element, missing required path/shape data, invalid numeric syntax in a geometry
///     attribute (including a non-finite <c>NaN</c>/<c>Infinity</c> value), a non-positive <c>viewBox</c>
///     size, a malformed <c>transform</c> attribute, a gradient <c>href</c> cycle, or a load or render budget
///     of the document (its size, element count or depth, attribute length, geometry work, style-sheet size or
///     matching work, the render-time element and effects work) - is
///     re-thrown as <see cref="InvalidDataException"/> with a descriptive message. An invalid value of a
///     <i>property</i> (a paint, a color, an opacity, a stroke or font property, a list of text positions) is not an
///     error: the declaration is dropped as CSS Syntax 3 says, so the next source or the inherited or initial value
///     applies, as in a browser. A dangling <c>url(#id)</c>
///     paint reference (or one to an element that is not a paint server, or to another document) paints the fallback color
///     written after it, or nothing without one, and a <c>text</c> element whose <c>font-family</c>
///     no caller-registered font satisfies is not skipped but resolved to a default font (installed
///     family, generic family, or bundled Liberation Sans) rather than throwing. An invalid
///     <c>stroke-miterlimit</c> value (non-finite, or less than <c>1</c> - see
///     <see cref="Drawing.StrokeStyle"/>'s documented contract) is dropped like any invalid property value, falling back
///     to the inherited value. A negative
///     <c>radialGradient</c> <c>r</c>/<c>fr</c> (below <see cref="Drawing.RadialGradient"/>'s
///     documented contract of "finite and greater than or equal to zero") is likewise tolerant:
///     it falls back to the same default used for an absent attribute, matching this class's
///     existing tolerant handling of every other gradient coordinate. A composed transform that
///     overflows to a non-finite value across nested <c>transform="scale(...)"</c> groups (each
///     individual literal finite, but their cross-element product not) is likewise tolerant: the
///     affected element (and, independently, an affected gradient's own
///     <c>gradientTransform</c>/bounding-box composition) is skipped/treated as "no paint" rather
///     than reaching a <see cref="Drawing"/>-namespace constructor's own finiteness check. A
///     <c>path</c> <c>d</c> attribute whose relative-coordinate accumulation, or whose <c>S</c>/
///     <c>T</c> smooth-curve reflection, overflows an individually-finite pair of literals to a
///     non-finite value is likewise tolerant: the whole <c>path</c> element is skipped (rendered
///     as an empty path) rather than reaching <see cref="Drawing.DashSplitter"/>'s dash-interval
///     walk, which would otherwise stall indefinitely on a non-finite path length. An <c>image</c>
///     element's own malformed base64 payload, or a malformed/truncated/oversized decoded raster
///     payload (each rejected by the matching sibling raster codec's own <c>Load</c>, already
///     enforcing <see cref="Surface.MaxDimension"/> internally), is likewise tolerant: the whole
///     <c>image</c> element is skipped (rendered as if absent) rather than the exception
///     propagating past it - see <c>SvgCodec.Image.cs</c>'s remarks for the full catalog of
///     tolerant <c>image</c>-specific no-op conditions, including its own href-scope security
///     decisions.
///     </para>
///     <para>
///     <b>Caller-supplied raster dimensions.</b> The <c>width</c>/<c>height</c>
///     parameters of both <c>Load</c> overloads are ordinary API parameters, not untrusted file
///     data: they are passed directly to <see cref="Surface"/>'s constructor and its own
///     <see cref="ArgumentOutOfRangeException"/> is allowed to propagate uncaught, rather than
///     being pre-validated or wrapped as <see cref="InvalidDataException"/>.
///     </para>
/// </remarks>
public static partial class SvgCodec
{
    // ================================================================================================
    // Public API
    // ================================================================================================

    /// <summary>
    ///     Rasterizes an SVG document read from an open, readable stream onto a new
    ///     <see cref="Surface"/> of the requested size, matching each <c>text</c> element's
    ///     cascaded <c>font-family</c>/<c>font-weight</c>/<c>font-style</c> against a
    ///     caller-supplied dictionary of per-family <see cref="SvgFontFace"/> lists.
    /// </summary>
    /// <remarks>
    ///     Named distinctly from the single-font-per-family <see cref="Load(Stream, int, int, IReadOnlyDictionary{string, TrueTypeFont}?)"/>
    ///     overload (rather than sharing the <c>Load</c> name) because both dictionary value types
    ///     would otherwise have identical arity and neither generic instantiation is more specific
    ///     than the other - an explicit <see langword="null"/> literal passed as the 4th positional
    ///     argument would be ambiguous between the two overloads, breaking existing callers who use
    ///     that pattern. Using a distinct name eliminates the ambiguity entirely.
    /// </remarks>
    /// <param name="stream">
    ///     The stream to read the SVG document from. Reading begins at the stream's current
    ///     position and consumes the remainder of the stream.
    /// </param>
    /// <param name="width">The width, in pixels, of the returned surface.</param>
    /// <param name="height">The height, in pixels, of the returned surface.</param>
    /// <param name="fonts">
    ///     An optional dictionary mapping font-family names to the list of <see cref="SvgFontFace"/>
    ///     instances registered for that family, used to render <c>text</c> elements. A
    ///     <see langword="null"/> value, a dictionary with no entry matching a given <c>text</c>
    ///     element's <c>font-family</c>, or a matching entry whose face list is empty, makes that
    ///     element fall back to the default font resolution (installed fonts, generic families
    ///     mapped to the bundled Liberation fonts, then bundled Liberation Sans - see
    ///     <see cref="SvgLoadOptions.UseSystemFonts"/>) rather than being skipped. When a
    ///     family has more than one registered face, the face whose <see cref="SvgFontFace.Weight"/>/
    ///     <see cref="SvgFontFace.Style"/> most closely matches the element's own cascaded
    ///     <c>font-weight</c>/<c>font-style</c> is selected - see <c>SelectClosestFace</c>'s remarks
    ///     for the matching algorithm.
    /// </param>
    /// <returns>
    ///     A new <see cref="Surface"/> of the requested size containing the rasterized document,
    ///     fitted per this class's viewBox-fitting policy.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="width"/> or <paramref name="height"/> is not a valid
    ///     <see cref="Surface"/> dimension - see this class's remarks on caller-supplied raster
    ///     dimensions.
    /// </exception>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the stream does not contain a well-formed, supported SVG document - see
    ///     this class's error-handling policy remarks.
    /// </exception>
    /// <example>
    ///     <code>
    ///     const string svg = "&lt;svg viewBox='0 0 100 100'&gt;&lt;text font-family='Sans' font-weight='bold'&gt;Hi&lt;/text&gt;&lt;/svg&gt;";
    ///     using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(svg));
    ///     var faces = new Dictionary&lt;string, IReadOnlyList&lt;SvgFontFace&gt;&gt;
    ///     {
    ///         ["Sans"] = [new SvgFontFace(regularFont), new SvgFontFace(boldFont, Weight: 700)]
    ///     };
    ///     var surface = SvgCodec.LoadWithFontFaces(stream, 200, 200, faces);
    ///     </code>
    /// </example>
    public static Surface LoadWithFontFaces(
        Stream stream,
        int width,
        int height,
        IReadOnlyDictionary<string, IReadOnlyList<SvgFontFace>>? fonts)
        => LoadCore(stream, width, height, fonts, options: null, diagnostics: null);

    /// <summary>
    ///     Rasterizes an SVG document read from an open, readable stream, exactly as
    ///     <see cref="LoadWithFontFaces(Stream, int, int, IReadOnlyDictionary{string, IReadOnlyList{SvgFontFace}}?)"/>
    ///     does, but with explicit <see cref="SvgLoadOptions"/> - for example to disable installed-font
    ///     lookup (<see cref="SvgLoadOptions.UseSystemFonts"/>) for reproducible output.
    /// </summary>
    /// <param name="stream">The stream to read the SVG document from.</param>
    /// <param name="width">The width, in pixels, of the returned surface.</param>
    /// <param name="height">The height, in pixels, of the returned surface.</param>
    /// <param name="fonts">The optional caller-registered font faces; see the overload without options.</param>
    /// <param name="options">The load options; must not be null.</param>
    /// <returns>A new <see cref="Surface"/> containing the rasterized document.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="stream"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="width"/> or <paramref name="height"/> is not a valid <see cref="Surface"/> dimension.</exception>
    /// <exception cref="InvalidDataException">Thrown when the stream does not contain a well-formed, supported SVG document.</exception>
    public static Surface LoadWithFontFaces(
        Stream stream,
        int width,
        int height,
        IReadOnlyDictionary<string, IReadOnlyList<SvgFontFace>>? fonts,
        SvgLoadOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return LoadCore(stream, width, height, fonts, options, diagnostics: null);
    }

    /// <summary>
    ///     Rasterizes an SVG document loaded from a file path, exactly as
    ///     <see cref="LoadWithFontFaces(string, int, int, IReadOnlyDictionary{string, IReadOnlyList{SvgFontFace}}?)"/>
    ///     does, but with explicit <see cref="SvgLoadOptions"/>.
    /// </summary>
    /// <param name="path">The path of the SVG file to load. Must not be null, empty, or whitespace.</param>
    /// <param name="width">The width, in pixels, of the returned surface.</param>
    /// <param name="height">The height, in pixels, of the returned surface.</param>
    /// <param name="fonts">The optional caller-registered font faces.</param>
    /// <param name="options">The load options; must not be null.</param>
    /// <returns>A new <see cref="Surface"/> containing the rasterized document.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="path"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is empty or consists only of whitespace.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="width"/> or <paramref name="height"/> is not a valid <see cref="Surface"/> dimension.</exception>
    /// <exception cref="InvalidDataException">Thrown when the file does not contain a well-formed, supported SVG document.</exception>
    public static Surface LoadWithFontFaces(
        string path,
        int width,
        int height,
        IReadOnlyDictionary<string, IReadOnlyList<SvgFontFace>>? fonts,
        SvgLoadOptions options)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("Path must not be empty or whitespace.", nameof(path));
        }

        ArgumentNullException.ThrowIfNull(options);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read);
        return LoadWithFontFaces(stream, width, height, fonts, options);
    }

    /// <summary>
    ///     Rasterizes an SVG document loaded from a file path onto a new <see cref="Surface"/> of
    ///     the requested size. See <see cref="LoadWithFontFaces(Stream, int, int, IReadOnlyDictionary{string, IReadOnlyList{SvgFontFace}}?)"/>
    ///     for the full contract.
    /// </summary>
    /// <param name="path">The path of the SVG file to load. Must not be null, empty, or whitespace.</param>
    /// <param name="width">The width, in pixels, of the returned surface.</param>
    /// <param name="height">The height, in pixels, of the returned surface.</param>
    /// <param name="fonts">
    ///     An optional dictionary mapping font-family names to the list of <see cref="SvgFontFace"/>
    ///     instances registered for that family. See the stream overload's remarks.
    /// </param>
    /// <returns>A new <see cref="Surface"/> containing the rasterized document.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="path"/> is empty or consists only of whitespace.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="width"/> or <paramref name="height"/> is not a valid
    ///     <see cref="Surface"/> dimension.
    /// </exception>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the file does not contain a well-formed, supported SVG document.
    /// </exception>
    public static Surface LoadWithFontFaces(
        string path,
        int width,
        int height,
        IReadOnlyDictionary<string, IReadOnlyList<SvgFontFace>>? fonts)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("Path must not be empty or whitespace.", nameof(path));
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read);
        return LoadWithFontFaces(stream, width, height, fonts);
    }

    /// <summary>
    ///     Internal test seam: identical to <see cref="Load(Stream, int, int, IReadOnlyDictionary{string, TrueTypeFont}?)"/>
    ///     but records deterministic work counters into <paramref name="diagnostics"/>, so
    ///     resource-bound tests can assert work performed instead of elapsed time.
    /// </summary>
    /// <param name="stream">The stream to read the SVG document from.</param>
    /// <param name="width">The width, in pixels, of the returned surface.</param>
    /// <param name="height">The height, in pixels, of the returned surface.</param>
    /// <param name="diagnostics">The per-call work-counter sink; must not be null.</param>
    /// <returns>A new <see cref="Surface"/> containing the rasterized document.</returns>
    internal static Surface LoadWithDiagnostics(Stream stream, int width, int height, RenderDiagnostics diagnostics)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        return LoadCore(stream, width, height, fonts: null, options: null, diagnostics);
    }

    /// <summary>
    ///     Internal test seam: identical to <see cref="LoadWithDiagnostics(Stream, int, int, RenderDiagnostics)"/>
    ///     but with explicit <see cref="SvgLoadOptions"/>, so tests can observe the work charged for
    ///     <see cref="SvgLoadOptions.ImageResolver"/> calls.
    /// </summary>
    /// <param name="stream">The stream to read the SVG document from.</param>
    /// <param name="width">The width, in pixels, of the returned surface.</param>
    /// <param name="height">The height, in pixels, of the returned surface.</param>
    /// <param name="options">The load options; must not be null.</param>
    /// <param name="diagnostics">The per-call work-counter sink; must not be null.</param>
    /// <returns>A new <see cref="Surface"/> containing the rasterized document.</returns>
    internal static Surface LoadWithDiagnostics(
        Stream stream, int width, int height, SvgLoadOptions options, RenderDiagnostics diagnostics)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(diagnostics);
        return LoadCore(stream, width, height, fonts: null, options, diagnostics);
    }

    /// <summary>
    ///     Shared implementation of the stream-based load entry points.
    /// </summary>
    /// <param name="stream">The stream to read the SVG document from.</param>
    /// <param name="width">The width, in pixels, of the returned surface.</param>
    /// <param name="height">The height, in pixels, of the returned surface.</param>
    /// <param name="fonts">The optional font-face registry.</param>
    /// <param name="options">The optional load options; <see langword="null"/> means the defaults.</param>
    /// <param name="diagnostics">The optional work-counter sink.</param>
    /// <returns>A new <see cref="Surface"/> containing the rasterized document.</returns>
    private static Surface LoadCore(
        Stream stream,
        int width,
        int height,
        IReadOnlyDictionary<string, IReadOnlyList<SvgFontFace>>? fonts,
        SvgLoadOptions? options,
        RenderDiagnostics? diagnostics)
    {
        ArgumentNullException.ThrowIfNull(stream);

        // The caller's size is validated before the document is read, as it always was
        var surface = new Surface(width, height);

        // Any exceptional exit (including a host image resolver's exception, which propagates with its own
        // type) must release the surface that was allocated above
        try
        {
            // The one render path: the reader builds the typed model, the model renderer draws it
            var document = SvgReader.Read(stream);
            SvgModelRenderer.RenderOnto(document, surface, options, diagnostics, fonts);
        }
        catch
        {
            surface.Dispose();
            throw;
        }

        return surface;
    }

    /// <summary>
    ///     Test-only entry: renders a document through the retired element-tree walker, which exists solely so the
    ///     parity harness can compare it with the model renderer; no production code may call it (a test guards that).
    /// </summary>
    /// <param name="stream">The stream to read the SVG document from.</param>
    /// <param name="width">The width, in pixels, of the returned surface.</param>
    /// <param name="height">The height, in pixels, of the returned surface.</param>
    /// <param name="options">The optional load options.</param>
    /// <param name="diagnostics">The optional work-counter sink.</param>
    /// <returns>A new <see cref="Surface"/> containing the rasterized document.</returns>
    internal static Surface LoadWithElementWalkerForParityTests(
        Stream stream, int width, int height, SvgLoadOptions? options, RenderDiagnostics? diagnostics)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var surface = new Surface(width, height);
        try
        {
            var root = LoadRootElement(stream);
            RenderRoot(root, surface, fonts: null, options, diagnostics);
        }
        catch
        {
            surface.Dispose();
            throw;
        }

        return surface;
    }

    /// <summary>
    ///     Renders the parsed root element onto <paramref name="surface"/>, translating a
    ///     <see cref="FormatException"/> into an <see cref="InvalidDataException"/>.
    /// </summary>
    /// <param name="root">The parsed root element.</param>
    /// <param name="surface">The surface to render onto.</param>
    /// <param name="fonts">The optional font-face registry.</param>
    /// <param name="options">The optional load options.</param>
    /// <param name="diagnostics">The optional work-counter sink.</param>
    private static void RenderRoot(
        XElement root,
        Surface surface,
        IReadOnlyDictionary<string, IReadOnlyList<SvgFontFace>>? fonts,
        SvgLoadOptions? options,
        RenderDiagnostics? diagnostics)
    {
        try
        {
            // The stylesheet is built first so a stylesheet font-size or line-height sizes the root as it draws it
            var stylesheet = BuildStylesheet(root);
            var (origin, size) = ResolveViewBoxOrSize(root, stylesheet);
            var fitTransform = ComputeFitTransform(root, origin, size, surface.Width, surface.Height);

            // A tiny-but-positive, finite resolved viewBox/width/height (for example a subnormal
            // float) passes ResolveViewBoxOrSize's own "must be positive" check but can still
            // overflow ComputeFitTransform's own division to a non-finite scale. Left without a
            // check here, the resulting non-finite fitTransform would silently fail IsFiniteTransform's
            // per-element check for every single element in the document, rendering a blank,
            // fully-transparent surface with no exception at all - a worse "quiet" failure than
            // the sibling non-positive-viewBox case already throws for. Treat a degenerate fit
            // scale as the same class of malformed-sizing-data error instead.
            if (!IsFiniteTransform(fitTransform))
            {
                throw new InvalidDataException(
                    "The SVG document's resolved viewBox/width/height produces a non-finite fit transform.");
            }

            var idIndex = BuildIdIndex(root);
            var context = new RenderContext(surface, idIndex, fonts, stylesheet)
            {
                UseSystemFonts = options?.UseSystemFonts ?? true,
                ImageResolver = options?.ImageResolver,
                BindingHandler = options?.BindingHandler,
                ArrowheadHints = options?.HintHandler is { } hintHandler ? new ArrowheadHintCollector(hintHandler) : null,
                Unsupported = options?.UnsupportedFeatureHandler is { } unsupportedHandler ? new UnsupportedFeatureCollector(unsupportedHandler) : null
            };
            RenderDocument(root, fitTransform, size, context, diagnostics);
        }
        catch (FormatException ex)
        {
            throw new InvalidDataException("The SVG document contains invalid numeric data.", ex);
        }
    }

    /// <summary>
    ///     Rasterizes an SVG document read from an open, readable stream onto a new
    ///     <see cref="Surface"/> of the requested size, using at most one <see cref="TrueTypeFont"/>
    ///     per font-family.
    /// </summary>
    /// <param name="stream">
    ///     The stream to read the SVG document from. Reading begins at the stream's current
    ///     position and consumes the remainder of the stream.
    /// </param>
    /// <param name="width">The width, in pixels, of the returned surface.</param>
    /// <param name="height">The height, in pixels, of the returned surface.</param>
    /// <param name="fonts">
    ///     An optional dictionary mapping font-family names to loaded <see cref="TrueTypeFont"/>
    ///     instances, used to render <c>text</c> elements. A <see langword="null"/> value (the
    ///     default) or a dictionary with no entry matching a given <c>text</c> element's
    ///     <c>font-family</c> makes that element fall back to the default font resolution
    ///     (installed fonts, generic families mapped to the bundled Liberation fonts, then bundled
    ///     Liberation Sans) rather than being skipped - see this class's remarks.
    /// </param>
    /// <returns>
    ///     A new <see cref="Surface"/> of the requested size containing the rasterized document,
    ///     fitted per this class's viewBox-fitting policy.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="width"/> or <paramref name="height"/> is not a valid
    ///     <see cref="Surface"/> dimension - see this class's remarks on caller-supplied raster
    ///     dimensions.
    /// </exception>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the stream does not contain a well-formed, supported SVG document - see
    ///     this class's error-handling policy remarks.
    /// </exception>
    /// <remarks>
    ///     A thin wrapper delegating to
    ///     <see cref="LoadWithFontFaces(Stream, int, int, IReadOnlyDictionary{string, IReadOnlyList{SvgFontFace}}?)"/>,
    ///     via <c>ToFontFaces</c> wrapping each entry as a single normal-weight/normal-style
    ///     <see cref="SvgFontFace"/> - so every <c>text</c> element always resolves to that single
    ///     registered font, regardless of its own <c>font-weight</c>/<c>font-style</c>, exactly as
    ///     before this overload existed. A caller registering more than one face per family (bold/
    ///     italic variants) should call <see cref="LoadWithFontFaces(Stream, int, int, IReadOnlyDictionary{string, IReadOnlyList{SvgFontFace}}?)"/>
    ///     directly instead. That richer overload is deliberately named differently (rather than
    ///     overloading <c>Load</c> itself) because both dictionary value types have identical
    ///     arity, so an overload sharing this name would make an explicit untyped
    ///     <see langword="null"/> literal passed as the 4th positional argument ambiguous between
    ///     the two - a source-breaking change for existing callers using that pattern.
    /// </remarks>
    /// <example>
    ///     <code>
    ///     const string svg = "&lt;svg viewBox='0 0 100 100'&gt;&lt;circle cx='50' cy='50' r='40' fill='red'/&gt;&lt;/svg&gt;";
    ///     using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(svg));
    ///     var surface = SvgCodec.Load(stream, 200, 200);
    ///     </code>
    /// </example>
    public static Surface Load(
        Stream stream,
        int width,
        int height,
        IReadOnlyDictionary<string, TrueTypeFont>? fonts = null)
        => LoadWithFontFaces(stream, width, height, ToFontFaces(fonts));

    /// <summary>
    ///     Rasterizes an SVG document loaded from a file path onto a new <see cref="Surface"/> of
    ///     the requested size, using at most one <see cref="TrueTypeFont"/> per font-family. See
    ///     <see cref="Load(Stream, int, int, IReadOnlyDictionary{string, TrueTypeFont}?)"/>
    ///     for the full contract.
    /// </summary>
    /// <param name="path">The path of the SVG file to load. Must not be null, empty, or whitespace.</param>
    /// <param name="width">The width, in pixels, of the returned surface.</param>
    /// <param name="height">The height, in pixels, of the returned surface.</param>
    /// <param name="fonts">
    ///     An optional dictionary mapping font-family names to loaded <see cref="TrueTypeFont"/>
    ///     instances. See the stream overload's remarks.
    /// </param>
    /// <returns>A new <see cref="Surface"/> containing the rasterized document.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="path"/> is empty or consists only of whitespace.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="width"/> or <paramref name="height"/> is not a valid
    ///     <see cref="Surface"/> dimension.
    /// </exception>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the file does not contain a well-formed, supported SVG document.
    /// </exception>
    /// <remarks>
    ///     A thin wrapper delegating to
    ///     <see cref="LoadWithFontFaces(string, int, int, IReadOnlyDictionary{string, IReadOnlyList{SvgFontFace}}?)"/>,
    ///     via <c>ToFontFaces</c> - see the <see cref="Stream"/> overload's remarks.
    /// </remarks>
    public static Surface Load(
        string path,
        int width,
        int height,
        IReadOnlyDictionary<string, TrueTypeFont>? fonts = null)
        => LoadWithFontFaces(path, width, height, ToFontFaces(fonts));

    /// <summary>
    ///     Rasterizes an SVG document read from an open, readable stream, exactly as
    ///     <see cref="Load(Stream, int, int, IReadOnlyDictionary{string, TrueTypeFont}?)"/> does, but
    ///     with explicit <see cref="SvgLoadOptions"/> - for example to disable installed-font lookup
    ///     (<see cref="SvgLoadOptions.UseSystemFonts"/>) for reproducible output.
    /// </summary>
    /// <param name="stream">The stream to read the SVG document from.</param>
    /// <param name="width">The width, in pixels, of the returned surface.</param>
    /// <param name="height">The height, in pixels, of the returned surface.</param>
    /// <param name="fonts">
    ///     The optional caller-registered font per family (may be <see langword="null"/>); see the
    ///     overload without options.
    /// </param>
    /// <param name="options">The load options; must not be null.</param>
    /// <returns>A new <see cref="Surface"/> containing the rasterized document.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="stream"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="width"/> or <paramref name="height"/> is not a valid <see cref="Surface"/> dimension.</exception>
    /// <exception cref="InvalidDataException">Thrown when the stream does not contain a well-formed, supported SVG document.</exception>
    public static Surface Load(
        Stream stream,
        int width,
        int height,
        IReadOnlyDictionary<string, TrueTypeFont>? fonts,
        SvgLoadOptions options)
        => LoadWithFontFaces(stream, width, height, ToFontFaces(fonts), options);

    /// <summary>
    ///     Rasterizes an SVG document loaded from a file path, exactly as
    ///     <see cref="Load(string, int, int, IReadOnlyDictionary{string, TrueTypeFont}?)"/> does, but
    ///     with explicit <see cref="SvgLoadOptions"/>.
    /// </summary>
    /// <param name="path">The path of the SVG file to load. Must not be null, empty, or whitespace.</param>
    /// <param name="width">The width, in pixels, of the returned surface.</param>
    /// <param name="height">The height, in pixels, of the returned surface.</param>
    /// <param name="fonts">The optional caller-registered font per family (may be <see langword="null"/>).</param>
    /// <param name="options">The load options; must not be null.</param>
    /// <returns>A new <see cref="Surface"/> containing the rasterized document.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="path"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is empty or consists only of whitespace.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="width"/> or <paramref name="height"/> is not a valid <see cref="Surface"/> dimension.</exception>
    /// <exception cref="InvalidDataException">Thrown when the file does not contain a well-formed, supported SVG document.</exception>
    public static Surface Load(
        string path,
        int width,
        int height,
        IReadOnlyDictionary<string, TrueTypeFont>? fonts,
        SvgLoadOptions options)
        => LoadWithFontFaces(path, width, height, ToFontFaces(fonts), options);

    /// <summary>
    ///     Wraps a legacy single-font-per-family dictionary as the richer per-family
    ///     <see cref="SvgFontFace"/>-list shape, each entry becoming a single normal-weight
    ///     (<c>400</c>)/normal-style (<see cref="SvgFontStyle.Normal"/>) face - see the legacy
    ///     <c>Load</c> overloads' remarks.
    /// </summary>
    /// <param name="fonts">The legacy single-font-per-family dictionary, or <see langword="null"/>.</param>
    /// <returns>
    ///     <see langword="null"/> if <paramref name="fonts"/> is <see langword="null"/>; otherwise
    ///     a new dictionary with the same family-name keys, each mapped to a single-element face list.
    /// </returns>
    private static Dictionary<string, IReadOnlyList<SvgFontFace>>? ToFontFaces(IReadOnlyDictionary<string, TrueTypeFont>? fonts)
    {
        if (fonts == null)
        {
            return null;
        }

        var result = new Dictionary<string, IReadOnlyList<SvgFontFace>>(fonts.Count);
        foreach (var (familyName, font) in fonts)
        {
            result[familyName] = new SvgFontFace[] { new(font) };
        }

        return result;
    }

    /// <summary>
    ///     Reads an SVG document's root <c>svg</c> element (<c>viewBox</c>/<c>width</c>/
    ///     <c>height</c> attributes) and reports its resolved intrinsic size, without rendering
    ///     any shape content.
    /// </summary>
    /// <remarks>
    ///     Only the root start-tag is read, unless the root has no <c>viewBox</c> and a <c>width</c> or <c>height</c> in a
    ///     font-relative unit (<c>em</c>, <c>ex</c>, <c>ch</c>, <c>rem</c>, <c>lh</c>, <c>rlh</c>): then the whole
    ///     document is read, so a stylesheet <c>font-size</c> or <c>line-height</c> sizes the root as <c>Load</c>
    ///     draws it. If the rest of that document is not well-formed, the size comes from the start-tag alone.
    /// </remarks>
    /// <param name="stream">
    ///     The stream to read the SVG document from. Reading begins at the stream's current
    ///     position.
    /// </param>
    /// <returns>
    ///     The document's resolved intrinsic size (see this class's GetInfo fallback policy
    ///     remarks), rounded to the nearest integer pixel (minimum <c>1</c> on each axis).
    ///     <see cref="ImageInfo.Channels"/> is always <c>4</c> and <see cref="ImageInfo.HasAlpha"/>
    ///     is always <see langword="true"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="stream"/> is null.</exception>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the stream is not well-formed XML up to and including the root start-tag,
    ///     its character count exceeds <see cref="MaxDocumentCharacters"/>, its root element is not
    ///     named <c>svg</c>, or its <c>viewBox</c> attribute is present but malformed (not exactly
    ///     four numbers, or non-positive width/height). A malformed or unparseable <c>width</c>/
    ///     <c>height</c> attribute is <b>not</b> included in this list: per this class's GetInfo
    ///     fallback policy remarks, such a value is treated as absent and falls back to the next
    ///     sizing tier (ultimately the 300x150 default size) rather than throwing. Also thrown when, for a
    ///     font-relative root size, matching the document's stylesheet against the root exceeds the CSS matching budget.
    /// </exception>
    public static ImageInfo GetInfo(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        // The header read: the root start-tag alone, plus the body only for a font-relative size, through the same
        // reader and the same size resolution that Load uses
        var root = SvgReader.ReadRoot(stream);
        if (root.Extras?.Fault is { } fault)
        {
            throw new InvalidDataException(fault);
        }

        var (_, size) = SvgModelRenderer.ResolveViewBoxOrSize(root);

        // Clamp each resolved dimension to a valid Int32 range in double precision *before*
        // casting to int: int.MaxValue (2147483647) is not exactly representable as a float
        // (it rounds up to 2147483648f), so clamping in float first would leave an
        // out-of-range value that is undefined behavior to cast to int. int.MaxValue *is*
        // exactly representable as a double, so clamp-then-cast here is well-defined for
        // every possible resolved size, including a viewBox/width/height large enough to
        // otherwise overflow Int32 on cast.
        var width = (int)Math.Clamp((double)MathF.Round(size.X), 1d, int.MaxValue);
        var height = (int)Math.Clamp((double)MathF.Round(size.Y), 1d, int.MaxValue);
        return new ImageInfo(width, height, 4, true);
    }

    /// <summary>
    ///     Reads an SVG file's root <c>svg</c> element (its start-tag, and the body only for a font-relative root
    ///     size) and reports its resolved intrinsic size. See <see cref="GetInfo(Stream)"/> for the full contract.
    /// </summary>
    /// <param name="path">The path of the SVG file to inspect. Must not be null, empty, or whitespace.</param>
    /// <returns>The document's resolved intrinsic size.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="path"/> is empty or consists only of whitespace.
    /// </exception>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the file's content is not well-formed XML up to and including the root
    ///     start-tag, its character count exceeds <see cref="MaxDocumentCharacters"/>, its root
    ///     element is not named <c>svg</c>, or its <c>viewBox</c> attribute is present but
    ///     malformed (not exactly four numbers, or non-positive width/height). A malformed or
    ///     unparseable <c>width</c>/<c>height</c> attribute is <b>not</b> included in this list:
    ///     per this class's GetInfo fallback policy remarks, such a value is treated as absent and
    ///     falls back to the next sizing tier (ultimately the 300x150 default size) rather than
    ///     throwing. Also thrown when, for a font-relative root size, matching the document's stylesheet against the
    ///     root exceeds the CSS matching budget.
    /// </exception>
    public static ImageInfo GetInfo(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("Path must not be empty or whitespace.", nameof(path));
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read);
        return GetInfo(stream);
    }

}
