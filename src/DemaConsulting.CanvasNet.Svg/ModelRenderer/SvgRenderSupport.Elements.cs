using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Xml;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.CanvasNet.ImageSources;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

internal static partial class SvgRenderSupport
{
    // ================================================================================================
    // Cascading render state
    // ================================================================================================

    /// <summary>
    ///     Identifies the horizontal text-alignment behavior of the <c>text-anchor</c> presentation
    ///     attribute, implemented via an advance-width offset applied before laying out glyphs.
    /// </summary>
    internal enum TextAnchor
    {
        /// <summary>The text's first character starts at the given position (the SVG/CSS default).</summary>
        Start,

        /// <summary>The text is centered on the given position.</summary>
        Middle,

        /// <summary>The text's last character ends at the given position.</summary>
        End
    }

    /// <summary>
    ///     A snapshot of every presentation attribute that cascades from a parent element to its
    ///     children while walking the document tree, plus the accumulated opacity product.
    /// </summary>
    /// <remarks>
    ///     <see cref="Opacity"/> is not itself a spec-inherited CSS property (SVG's <c>opacity</c>
    ///     applies only to the element it is set on, compositing that element/group as a single
    ///     unit against its backdrop). This codec has no notion of isolated group compositing, so,
    ///     as a documented simplification, <see cref="Opacity"/> is instead cascaded by multiplication
    ///     down the tree and folded directly into each descendant shape's fill/stroke alpha -
    ///     visually reasonable for the common case (non-overlapping children) but not equivalent to
    ///     true isolated-group compositing when a group's children overlap each other. The one
    ///     exception is a <c>text</c> of several runs with an opacity below 1, whose runs are
    ///     painted into one offscreen layer and composited with that opacity once (see
    ///     <c>NeedsTextRunsLayer</c>); a <c>tspan</c>'s own opacity, and the fill
    ///     and stroke of one shape, still fold the opacity into each paint.
    /// </remarks>
    /// <param name="Fill">The raw <c>fill</c> paint specification (color keyword/hex/rgb()/none/url(#id)).</param>
    /// <param name="Stroke">The raw <c>stroke</c> paint specification, in the same forms as <paramref name="Fill"/>.</param>
    /// <param name="FillOpacity">The <c>fill-opacity</c> value, in <c>[0, 1]</c>.</param>
    /// <param name="StrokeOpacity">The <c>stroke-opacity</c> value, in <c>[0, 1]</c>.</param>
    /// <param name="Opacity">The accumulated <c>opacity</c> product down the tree - see this record's remarks.</param>
    /// <param name="FillRule">The <c>fill-rule</c> value.</param>
    /// <param name="StrokeWidth">The <c>stroke-width</c> value, in local user-space units.</param>
    /// <param name="StrokeLineCap">The <c>stroke-linecap</c> value.</param>
    /// <param name="StrokeLineJoin">The <c>stroke-linejoin</c> value.</param>
    /// <param name="StrokeMiterLimit">The <c>stroke-miterlimit</c> value.</param>
    /// <param name="StrokeDashArray">The <c>stroke-dasharray</c> value, or <see langword="null"/> for a solid stroke.</param>
    /// <param name="StrokeDashOffset">The <c>stroke-dashoffset</c> value, in local user-space units.</param>
    /// <param name="FontFamily">The <c>font-family</c> value, or <see langword="null"/> if never set.</param>
    /// <param name="FontSize">The <c>font-size</c> value, in local user-space units.</param>
    /// <param name="FontWeight">
    ///     The CSS-numeric <c>font-weight</c> value (see <see cref="ParseFontWeight"/>), used to
    ///     pick the closest-matching <see cref="SvgFontFace"/> among those registered for
    ///     <paramref name="FontFamily"/> - see <see cref="SelectClosestFace"/>.
    /// </param>
    /// <param name="FontStyle">
    ///     The <c>font-style</c> value (see <see cref="ParseFontStyle"/>), likewise used by
    ///     <see cref="SelectClosestFace"/>.
    /// </param>
    /// <param name="TextAnchor">The <c>text-anchor</c> value.</param>
    /// <param name="MarkerStart">
    ///     The raw <c>marker-start</c> paint-like specification (<c>none</c> or <c>url(#id)</c>),
    ///     naming the <c>marker</c> element rendered at a <c>line</c>/<c>polyline</c>/
    ///     <c>polygon</c>/<c>path</c>'s first vertex - see this class's marker-rendering remarks.
    /// </param>
    /// <param name="MarkerMid">
    ///     The raw <c>marker-mid</c> specification, in the same form as <paramref name="MarkerStart"/>,
    ///     applied to every vertex strictly between the first and last.
    /// </param>
    /// <param name="MarkerEnd">
    ///     The raw <c>marker-end</c> specification, in the same form as <paramref name="MarkerStart"/>,
    ///     applied to the last vertex.
    /// </param>
    /// <param name="ViewportWidth">
    ///     The current viewport's width, in user-space units - the basis a
    ///     <see cref="PercentageAxis.Horizontal"/> percentage resolves against. Established by the
    ///     root <c>svg</c> element's own resolved viewBox/size (see <c>RenderDocument</c>) and
    ///     re-established whenever a <c>symbol</c> is rendered via a <c>use</c> reference (see
    ///     <c>RenderUse</c>'s remarks) - no other element establishes a new viewport, matching this
    ///     codec's documented, bounded <c>symbol</c>/nested-<c>svg</c> scope.
    /// </param>
    /// <param name="ViewportHeight">
    ///     The current viewport's height, in user-space units - the basis a
    ///     <see cref="PercentageAxis.Vertical"/> percentage resolves against. See
    ///     <paramref name="ViewportWidth"/>'s remarks.
    /// </param>
    /// <param name="PixelatedImages">
    ///     <see langword="true"/> when the inherited <c>image-rendering</c> property selects
    ///     <c>pixelated</c>, <c>crisp-edges</c> or <c>optimizeSpeed</c>, so a raster <c>image</c>
    ///     is drawn with nearest-neighbor sampling instead of smooth resampling.
    /// </param>
    /// <param name="RootFontSize">
    ///     The root <c>svg</c> element's computed <c>font-size</c>, the basis of the <c>rem</c>
    ///     unit. Seeded with the initial 16 and replaced once the root element's own cascade is
    ///     known (see <c>RenderDocument</c>).
    /// </param>
    /// <param name="RootViewportWidth">
    ///     The root viewport's width in user units, the basis of the <c>vw</c>/<c>vmin</c>/<c>vmax</c>
    ///     units. Unlike <paramref name="ViewportWidth"/> it is never replaced by a <c>symbol</c>
    ///     viewport: the units are defined against the initial containing block.
    /// </param>
    /// <param name="RootViewportHeight">The root viewport's height in user units, the basis of <c>vh</c>/<c>vmin</c>/<c>vmax</c>.</param>
    /// <param name="LineHeight">
    ///     The computed <c>line-height</c> (see <see cref="LineHeightSpec"/>), the basis of the
    ///     <c>lh</c> unit; <see langword="null"/> means <c>normal</c> (1.2 times the font size).
    /// </param>
    /// <param name="RootLineHeight">The root element's computed <c>line-height</c>, the basis of the <c>rlh</c> unit.</param>
    /// <param name="FontMetrics">
    ///     The lazily measured <c>ex</c>/<c>ch</c> ratios of the current font, shared down the
    ///     cascade while the font stays the same; <see langword="null"/> before any cascade has run
    ///     (those units then use their 0.5em fallback).
    /// </param>
    /// <param name="LetterSpacing">
    ///     The inherited <c>letter-spacing</c> (see <see cref="TextSpacing"/>): a length resolved where
    ///     it is declared, or a plain percentage kept relative to each character's font size; the
    ///     default is zero (<c>normal</c>).
    /// </param>
    /// <param name="WordSpacing">The inherited <c>word-spacing</c>, in the same form as <paramref name="LetterSpacing"/>.</param>
    /// <param name="OwnOpacity">
    ///     The element's own computed <c>opacity</c> (not accumulated through its ancestors, as <paramref name="Opacity"/> is),
    ///     which a child's <c>opacity: inherit</c> takes.
    /// </param>
    internal sealed record RenderState(
        string Fill,
        string Stroke,
        float FillOpacity,
        float StrokeOpacity,
        float Opacity,
        FillRule FillRule,
        float StrokeWidth,
        LineCap StrokeLineCap,
        LineJoin StrokeLineJoin,
        float StrokeMiterLimit,
        IReadOnlyList<float>? StrokeDashArray,
        float StrokeDashOffset,
        string? FontFamily,
        float FontSize,
        int FontWeight,
        SvgFontStyle FontStyle,
        TextAnchor TextAnchor,
        string MarkerStart,
        string MarkerMid,
        string MarkerEnd,
        float ViewportWidth,
        float ViewportHeight,
        bool PixelatedImages = false,
        float RootFontSize = 16f,
        float RootViewportWidth = 300f,
        float RootViewportHeight = 150f,
        LineHeightSpec? LineHeight = null,
        LineHeightSpec? RootLineHeight = null,
        FontRelativeMetrics? FontMetrics = null,
        TextSpacing LetterSpacing = default,
        TextSpacing WordSpacing = default,
        float OwnOpacity = 1f)
    {
        /// <summary>
        ///     The default render state every document starts with, matching the SVG/CSS initial
        ///     values for every cascaded presentation property this codec supports.
        /// </summary>
        /// <remarks>
        ///     <see cref="ViewportWidth"/>/<see cref="ViewportHeight"/> are seeded here with the
        ///     CSS/UA replaced-element default (300x150, matching <c>ResolveViewBoxOrSize</c>'s own
        ///     no-size fallback) purely so this record always has a well-defined, finite,
        ///     positive percentage basis even before <c>RenderDocument</c> overrides it with the
        ///     document's own resolved viewBox/size - every real render path immediately overrides
        ///     both fields (see <c>RenderDocument</c>'s remarks), so this default value is never
        ///     itself observed by a percentage resolved against a real document. The root font
        ///     size, root viewport and line height seeds follow the same reasoning.
        /// </remarks>
        public static readonly RenderState Initial = new(
            Fill: "black",
            Stroke: "none",
            FillOpacity: 1f,
            StrokeOpacity: 1f,
            Opacity: 1f,
            FillRule: FillRule.NonZero,
            StrokeWidth: 1f,
            StrokeLineCap: LineCap.Butt,
            StrokeLineJoin: LineJoin.Miter,
            StrokeMiterLimit: 4f,
            StrokeDashArray: null,
            StrokeDashOffset: 0f,
            FontFamily: null,
            FontSize: 16f,
            FontWeight: 400,
            FontStyle: SvgFontStyle.Normal,
            TextAnchor: TextAnchor.Start,
            MarkerStart: "none",
            MarkerMid: "none",
            MarkerEnd: "none",
            ViewportWidth: 300f,
            ViewportHeight: 150f,
            PixelatedImages: false,
            RootFontSize: 16f,
            RootViewportWidth: 300f,
            RootViewportHeight: 150f,
            LineHeight: null,
            RootLineHeight: null,
            FontMetrics: null);

        /// <summary>
        ///     Starts a fresh presentation cascade (the initial values) for content that does not
        ///     inherit its referencing element's presentation - <c>clipPath</c>, <c>mask</c>,
        ///     <c>marker</c>, <c>pattern</c> and <c>feImage</c> content - while keeping the
        ///     document-wide bases that are not part of the cascade: the current viewport, the root
        ///     viewport, and the root font size/line height. This is what lets <c>rem</c> and
        ///     <c>vw</c> mean the same thing inside such content as outside it.
        /// </summary>
        /// <param name="outer">The state of the referencing element.</param>
        /// <returns>A new initial state carrying <paramref name="outer"/>'s viewport and root bases.</returns>
        public static RenderState InitialWithin(RenderState outer) => Initial with
        {
            ViewportWidth = outer.ViewportWidth,
            ViewportHeight = outer.ViewportHeight,
            RootFontSize = outer.RootFontSize,
            RootViewportWidth = outer.RootViewportWidth,
            RootViewportHeight = outer.RootViewportHeight,
            RootLineHeight = outer.RootLineHeight
        };
    }

    /// <summary>The numeric <c>font-weight</c> of the <c>normal</c> keyword (and the property's initial value).</summary>
    private const int NormalFontWeight = 400;

    /// <summary>The CSS-wide keywords the font properties honor (see <see cref="ParseCssWideKeyword"/>).</summary>
    private enum CssWideKeyword
    {
        /// <summary>The value is not a CSS-wide keyword.</summary>
        None,

        /// <summary>
        ///     <c>inherit</c>, <c>unset</c> or <c>revert</c>/<c>revert-layer</c>: take the parent's
        ///     value. Every font property is inherited, so <c>unset</c> is <c>inherit</c>, and the
        ///     user-agent style sheet sets none of them, so <c>revert</c> falls back to it too.
        /// </summary>
        Inherit,

        /// <summary><c>initial</c>: take the property's initial value.</summary>
        Initial
    }

    /// <summary>
    ///     Recognizes a CSS-wide keyword that is the whole (unquoted) value, ASCII
    ///     case-insensitively (CSS Values 4, "Keywords").
    /// </summary>
    /// <param name="raw">The raw property value, or <see langword="null"/> if absent.</param>
    /// <returns>The keyword, or <see cref="CssWideKeyword.None"/> for any other value (including a quoted <c>"inherit"</c>).</returns>
    private static CssWideKeyword ParseCssWideKeyword(string? raw)
    {
        if (raw == null)
        {
            return CssWideKeyword.None;
        }

        var text = raw.AsSpan().Trim();
        if (text.Equals("initial", StringComparison.OrdinalIgnoreCase))
        {
            return CssWideKeyword.Initial;
        }

        return text.Equals("inherit", StringComparison.OrdinalIgnoreCase) ||
               text.Equals("unset", StringComparison.OrdinalIgnoreCase) ||
               text.Equals("revert", StringComparison.OrdinalIgnoreCase) ||
               text.Equals("revert-layer", StringComparison.OrdinalIgnoreCase)
            ? CssWideKeyword.Inherit
            : CssWideKeyword.None;
    }

    /// <summary>
    ///     Parses a <c>font-weight</c> value: the keywords <c>normal</c> (<c>400</c>) and
    ///     <c>bold</c> (<c>700</c>), matched ASCII case-insensitively (CSS Values 4, "Keywords"), or
    ///     a literal integer from 1 to 1000.
    /// </summary>
    /// <param name="raw">The attribute's raw value, or <see langword="null"/> if absent.</param>
    /// <returns>
    ///     The resolved numeric weight, or <see langword="null"/> if <paramref name="raw"/> is
    ///     absent, blank, the relative keywords <c>bolder</c>/<c>lighter</c> (which need the inherited weight and are
    ///     computed by the typed cascade of the model renderer, not by this text parser), a number outside 1 to 1000, or
    ///     any other unparseable value - each dropped here, so
    ///     the next lower source applies, else the inherited weight, matching this codec's established
    ///     tolerant-fallback policy for a malformed presentation attribute (for example <c>stroke-miterlimit</c>).
    /// </returns>
    private static int? ParseFontWeight(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim();
        if (trimmed.Equals("normal", StringComparison.OrdinalIgnoreCase))
        {
            return NormalFontWeight;
        }

        if (trimmed.Equals("bold", StringComparison.OrdinalIgnoreCase))
        {
            return 700;
        }

        // A number is a weight only within the CSS range of 1 to 1000; anything else (0, a negative number, 1001, or a
        // number too large for an int) is invalid, so the declaration is dropped and the inherited weight applies
        return int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value is >= 1 and <= 1000
            ? value
            : null;
    }

    /// <summary>
    ///     Parses a <c>font-style</c> value: <c>normal</c>, <c>italic</c>, or <c>oblique</c> with an
    ///     optional angle (CSS Fonts 4: <c>oblique &lt;angle [-90deg,90deg]&gt;</c>), the keywords
    ///     matched ASCII case-insensitively. <c>italic</c> and <c>oblique</c> both resolve to
    ///     <see cref="SvgFontStyle.Italic"/> - see <see cref="SvgFontStyle"/>'s remarks - and the
    ///     angle is validated (<c>deg</c>, <c>grad</c>, <c>rad</c> or <c>turn</c>, within
    ///     <c>[-90deg, 90deg]</c>) but otherwise ignored, since the codec has no slant model.
    /// </summary>
    /// <param name="raw">The attribute's raw value, or <see langword="null"/> if absent.</param>
    /// <returns>
    ///     The matching <see cref="SvgFontStyle"/>, or <see langword="null"/> if absent, blank, or
    ///     not valid <c>font-style</c> syntax (an unknown keyword, extra tokens, or a bad or
    ///     out-of-range angle) - dropped, so the next lower source applies, else the inherited style
    ///     (the CSS invalid-declaration rule).
    /// </returns>
    private static SvgFontStyle? ParseFontStyle(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var tokens = raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var keyword = tokens[0];
        if (tokens.Length == 1)
        {
            if (keyword.Equals("normal", StringComparison.OrdinalIgnoreCase))
            {
                return SvgFontStyle.Normal;
            }

            return keyword.Equals("italic", StringComparison.OrdinalIgnoreCase) ||
                   keyword.Equals("oblique", StringComparison.OrdinalIgnoreCase)
                ? SvgFontStyle.Italic
                : null;
        }

        return tokens.Length == 2 &&
               keyword.Equals("oblique", StringComparison.OrdinalIgnoreCase) &&
               TryParseObliqueAngle(tokens[1], out _)
            ? SvgFontStyle.Italic
            : null;
    }
}
