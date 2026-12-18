using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Svg.Model;

/// <summary>How an <see cref="SvgValue{T}"/> was specified.</summary>
internal enum SvgValueKind
{
    /// <summary>Nothing was specified; the property inherits or takes its initial value as it defines.</summary>
    Unspecified,

    /// <summary>The CSS-wide keyword <c>inherit</c>.</summary>
    Inherit,

    /// <summary>
    ///     The CSS-wide keyword <c>initial</c>, which also stands for the property's own initial keyword
    ///     (<c>none</c> for <c>clip-path</c> and <c>filter</c>, <c>normal</c> for <c>line-height</c>).
    /// </summary>
    Initial,

    /// <summary>An explicit value in <see cref="SvgValue{T}.Value"/>.</summary>
    Value,

    /// <summary>
    ///     The keyword <c>currentColor</c> (CSS Color 4), for the color-valued properties other than <c>fill</c> and
    ///     <c>stroke</c>: it stands for the <c>color</c> of the element the property is used on, so it is resolved by the
    ///     renderer, not by the reader.
    /// </summary>
    CurrentColor,
}

/// <summary>A specified (not computed) property value: unspecified, a CSS-wide keyword, or a value.</summary>
/// <typeparam name="T">The value type.</typeparam>
/// <param name="Kind">How the property was specified.</param>
/// <param name="Value">The value when <paramref name="Kind"/> is <see cref="SvgValueKind.Value"/>.</param>
internal readonly record struct SvgValue<T>(SvgValueKind Kind, T? Value)
{
    /// <summary>Gets a value indicating whether anything was specified.</summary>
    public bool IsSpecified => Kind != SvgValueKind.Unspecified;

    /// <summary>Creates an explicit value.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The specified value.</returns>
    public static SvgValue<T> Of(T value) => new(SvgValueKind.Value, value);

    /// <summary>Gets the <c>inherit</c> keyword.</summary>
    public static SvgValue<T> Inherit => new(SvgValueKind.Inherit, default);

    /// <summary>Gets the <c>initial</c> keyword.</summary>
    public static SvgValue<T> Initial => new(SvgValueKind.Initial, default);

    /// <summary>Gets the <c>currentColor</c> keyword.</summary>
    public static SvgValue<T> CurrentColor => new(SvgValueKind.CurrentColor, default);
}

/// <summary>A <c>fill</c> or <c>stroke</c> paint.</summary>
internal abstract record SvgPaint
{
    /// <summary>Prevents derivation outside the model, keeping the hierarchy closed.</summary>
    private protected SvgPaint()
    {
    }
}

/// <summary>The <c>none</c> paint.</summary>
internal sealed record SvgPaintNone : SvgPaint
{
    /// <summary>Gets the shared instance.</summary>
    public static SvgPaintNone Instance { get; } = new();
}

/// <summary>The <c>currentColor</c> paint: the <c>color</c> of the element that is painted (CSS Color 4).</summary>
internal sealed record SvgPaintCurrentColor : SvgPaint
{
    /// <summary>Gets the shared instance.</summary>
    public static SvgPaintCurrentColor Instance { get; } = new();
}

/// <summary>A solid color paint.</summary>
/// <param name="Color">The color, with alpha.</param>
internal sealed record SvgPaintColor(Rgba32 Color) : SvgPaint;

/// <summary>A reference to a paint server (gradient or pattern) with an optional fallback.</summary>
/// <param name="Server">The referenced paint server; empty for a reference to another document.</param>
/// <param name="Fallback">The fallback used when the reference does not resolve, or <see langword="null"/>.</param>
/// <param name="ExternalUrl">
///     The text of a <c>url()</c> that names another document, which is never loaded: the reference does not resolve, so
///     the fallback is used (SVG 2, Painting: an invalid reference uses the fallback). <see langword="null"/> for a
///     reference to an element of this document.
/// </param>
internal sealed record SvgPaintReference(SvgRef<SvgPaintServer> Server, SvgPaint? Fallback, string? ExternalUrl = null) : SvgPaint;

/// <summary>The rule that decides which areas are inside a shape.</summary>
internal enum SvgFillRule
{
    /// <summary><c>nonzero</c>.</summary>
    NonZero,

    /// <summary><c>evenodd</c>.</summary>
    EvenOdd,
}

/// <summary>The shape at the end of an open stroke.</summary>
internal enum SvgLineCap
{
    /// <summary><c>butt</c>.</summary>
    Butt,

    /// <summary><c>round</c>.</summary>
    Round,

    /// <summary><c>square</c>.</summary>
    Square,
}

/// <summary>The shape at a stroke corner.</summary>
internal enum SvgLineJoin
{
    /// <summary><c>miter</c>.</summary>
    Miter,

    /// <summary><c>round</c>.</summary>
    Round,

    /// <summary><c>bevel</c>.</summary>
    Bevel,

    /// <summary><c>miter-clip</c>.</summary>
    MiterClip,

    /// <summary><c>arcs</c>.</summary>
    Arcs,
}

/// <summary>How text is anchored to its x position.</summary>
internal enum SvgTextAnchor
{
    /// <summary><c>start</c>.</summary>
    Start,

    /// <summary><c>middle</c>.</summary>
    Middle,

    /// <summary><c>end</c>.</summary>
    End,
}

/// <summary>A <c>font-style</c> value; named to avoid the public <c>SvgFontStyle</c> of the codec.</summary>
internal enum SvgFontSlant
{
    /// <summary><c>normal</c>.</summary>
    Normal,

    /// <summary><c>italic</c>.</summary>
    Italic,

    /// <summary><c>oblique</c>.</summary>
    Oblique,
}

/// <summary>An <c>overflow</c> value.</summary>
internal enum SvgOverflow
{
    /// <summary><c>visible</c>.</summary>
    Visible,

    /// <summary><c>hidden</c>.</summary>
    Hidden,

    /// <summary><c>scroll</c>.</summary>
    Scroll,

    /// <summary><c>auto</c>.</summary>
    Auto,
}

/// <summary>A <c>display</c> value, reduced to what decides whether an element is rendered.</summary>
internal enum SvgDisplay
{
    /// <summary>Any value other than <c>none</c> and <c>contents</c>: the element is rendered.</summary>
    Inline,

    /// <summary>
    ///     <c>contents</c>: the element makes no box of its own; a container is replaced by its contents, and any other
    ///     element is not rendered (CSS Display 3, Appendix B).
    /// </summary>
    Contents,

    /// <summary><c>none</c>: the element and its descendants are not rendered.</summary>
    None,
}

/// <summary>A <c>visibility</c> value (CSS 2.1, 11.2).</summary>
internal enum SvgVisibility
{
    /// <summary><c>visible</c>: the element is painted.</summary>
    Visible,

    /// <summary><c>hidden</c>: the element is not painted but still takes its place in the layout and the bounding boxes.</summary>
    Hidden,

    /// <summary><c>collapse</c>: as <c>hidden</c> for every SVG element (CSS 2.1 limits the difference to table parts).</summary>
    Collapse,
}

/// <summary>
///     A <c>paint-order</c> value (SVG 2, Painting): the order in which the fill, the stroke, and the markers of a shape or a
///     text are painted. The keywords that are left out follow in the default order (fill, stroke, markers), so the
///     property has six values, named by their resulting order.
/// </summary>
internal enum SvgPaintOrder
{
    /// <summary><c>normal</c> (and <c>fill stroke markers</c>): the fill, then the stroke, then the markers.</summary>
    Normal,

    /// <summary><c>fill markers stroke</c>.</summary>
    FillMarkersStroke,

    /// <summary><c>stroke fill markers</c> (and <c>stroke</c>).</summary>
    StrokeFillMarkers,

    /// <summary><c>stroke markers fill</c>.</summary>
    StrokeMarkersFill,

    /// <summary><c>markers fill stroke</c> (and <c>markers</c>).</summary>
    MarkersFillStroke,

    /// <summary><c>markers stroke fill</c>.</summary>
    MarkersStrokeFill,
}

/// <summary>An <c>image-rendering</c> value.</summary>
internal enum SvgImageRendering
{
    /// <summary><c>auto</c>.</summary>
    Auto,

    /// <summary><c>optimizeSpeed</c>.</summary>
    OptimizeSpeed,

    /// <summary><c>optimizeQuality</c>.</summary>
    OptimizeQuality,

    /// <summary><c>crisp-edges</c>.</summary>
    CrispEdges,

    /// <summary><c>pixelated</c>.</summary>
    Pixelated,

    /// <summary><c>smooth</c> (CSS Images 3): smooth interpolation, as <c>auto</c> does here.</summary>
    Smooth,

    /// <summary><c>high-quality</c> (CSS Images 3): the best interpolation, as <c>optimizeQuality</c> does here.</summary>
    HighQuality,
}

/// <summary>The kind of a <see cref="SvgFontWeight"/>.</summary>
internal enum SvgFontWeightKind
{
    /// <summary>A number from 1 to 1000 (the keywords <c>normal</c> and <c>bold</c> are 400 and 700).</summary>
    Number,

    /// <summary><c>bolder</c>, relative to the parent.</summary>
    Bolder,

    /// <summary><c>lighter</c>, relative to the parent.</summary>
    Lighter,
}

/// <summary>A <c>font-weight</c> value.</summary>
/// <param name="Kind">Whether the weight is a number or relative.</param>
/// <param name="Value">The number when <paramref name="Kind"/> is <see cref="SvgFontWeightKind.Number"/>.</param>
internal readonly record struct SvgFontWeight(SvgFontWeightKind Kind, float Value);

/// <summary>
///     The cascaded, specified presentation properties of one element, interned so that equal styles share one
///     instance.
/// </summary>
/// <remarks>
///     <para>
///         The reader resolves the CSS cascade (attribute, stylesheet, inline <c>style</c>) once per element and
///         stores the winning specified value for each property. The model keeps no stylesheet and no
///         <c>style</c> attribute, so a document is self-contained and can be spliced into another. Inheritance
///         and percentage resolution are computed by the renderer, not stored here.
///     </para>
///     <para>
///         Properties not listed here (<c>color-interpolation-filters</c>) are not read yet; the cascade ignores them.
///     </para>
///     <para>
///         Instances are mutable only while the reader fills one in, through the <c>internal</c> setters; the
///         <see cref="SvgStylePool"/> then returns the canonical instance, and nothing mutates an interned
///         style. The style is value-equal, so a model compares by content.
///     </para>
/// </remarks>
internal sealed record SvgStyle
{
    /// <summary>Gets the style with no property specified.</summary>
    public static SvgStyle Empty { get; } = new();

    // ---- Paint ----

    /// <summary>Gets the <c>color</c>, which <c>currentColor</c> stands for; it inherits.</summary>
    public SvgValue<Rgba32> Color { get; internal set; }

    /// <summary>Gets the <c>display</c>; it does not inherit.</summary>
    public SvgValue<SvgDisplay> Display { get; internal set; }

    /// <summary>Gets the <c>fill</c> paint.</summary>
    public SvgValue<SvgPaint> Fill { get; internal set; }

    /// <summary>Gets the <c>fill-opacity</c>, 0 to 1.</summary>
    public SvgValue<float> FillOpacity { get; internal set; }

    /// <summary>Gets the <c>fill-rule</c>.</summary>
    public SvgValue<SvgFillRule> FillRule { get; internal set; }

    /// <summary>Gets the <c>stroke</c> paint.</summary>
    public SvgValue<SvgPaint> Stroke { get; internal set; }

    /// <summary>Gets the <c>stroke-opacity</c>, 0 to 1.</summary>
    public SvgValue<float> StrokeOpacity { get; internal set; }

    /// <summary>Gets the <c>clip-rule</c>.</summary>
    public SvgValue<SvgFillRule> ClipRule { get; internal set; }

    /// <summary>Gets the <c>image-rendering</c> hint.</summary>
    public SvgValue<SvgImageRendering> ImageRendering { get; internal set; }

    /// <summary>Gets the <c>visibility</c>; it inherits.</summary>
    public SvgValue<SvgVisibility> Visibility { get; internal set; }

    /// <summary>Gets the <c>paint-order</c>; it inherits, and <c>normal</c> is <see cref="SvgPaintOrder.Normal"/>.</summary>
    public SvgValue<SvgPaintOrder> PaintOrder { get; internal set; }

    // ---- Stroke ----

    /// <summary>Gets the <c>stroke-width</c>.</summary>
    public SvgValue<SvgLength> StrokeWidth { get; internal set; }

    /// <summary>Gets the <c>stroke-linecap</c>.</summary>
    public SvgValue<SvgLineCap> StrokeLineCap { get; internal set; }

    /// <summary>Gets the <c>stroke-linejoin</c>.</summary>
    public SvgValue<SvgLineJoin> StrokeLineJoin { get; internal set; }

    /// <summary>Gets the <c>stroke-miterlimit</c>.</summary>
    public SvgValue<float> StrokeMiterLimit { get; internal set; }

    /// <summary>Gets the <c>stroke-dasharray</c>; an empty list is <c>none</c>.</summary>
    public SvgValue<EquatableArray<SvgLength>> StrokeDashArray { get; internal set; }

    /// <summary>Gets the <c>stroke-dashoffset</c>.</summary>
    public SvgValue<SvgLength> StrokeDashOffset { get; internal set; }

    // ---- Font ----

    /// <summary>Gets the <c>font-family</c> list, family names without quotes.</summary>
    public SvgValue<EquatableArray<string>> FontFamily { get; internal set; }

    /// <summary>Gets the <c>font-size</c>; a keyword such as <c>medium</c> is in <see cref="SvgLength.Expression"/>.</summary>
    public SvgValue<SvgLength> FontSize { get; internal set; }

    /// <summary>Gets the <c>font-weight</c>.</summary>
    public SvgValue<SvgFontWeight> FontWeight { get; internal set; }

    /// <summary>Gets the <c>font-style</c>.</summary>
    public SvgValue<SvgFontSlant> FontStyle { get; internal set; }

    /// <summary>Gets the <c>line-height</c>; <c>normal</c> is <see cref="SvgValueKind.Initial"/>.</summary>
    public SvgValue<SvgLength> LineHeight { get; internal set; }

    /// <summary>Gets the <c>letter-spacing</c>; <c>normal</c> is <see cref="SvgValueKind.Initial"/>.</summary>
    public SvgValue<SvgLength> LetterSpacing { get; internal set; }

    /// <summary>Gets the <c>word-spacing</c>; <c>normal</c> is <see cref="SvgValueKind.Initial"/>.</summary>
    public SvgValue<SvgLength> WordSpacing { get; internal set; }

    // ---- Text ----

    /// <summary>Gets the <c>text-anchor</c>.</summary>
    public SvgValue<SvgTextAnchor> TextAnchor { get; internal set; }

    /// <summary>Gets the <c>baseline-shift</c>; <c>sub</c>, <c>super</c>, and <c>baseline</c> are in <see cref="SvgLength.Expression"/>.</summary>
    public SvgValue<SvgLength> BaselineShift { get; internal set; }

    /// <summary>Gets the <c>dominant-baseline</c> keyword, lower case.</summary>
    public SvgValue<string> DominantBaseline { get; internal set; }

    /// <summary>Gets the <c>alignment-baseline</c> keyword, lower case.</summary>
    public SvgValue<string> AlignmentBaseline { get; internal set; }

    /// <summary>Gets the <c>text-decoration</c> keywords, lower case.</summary>
    public SvgValue<string> TextDecoration { get; internal set; }

    /// <summary>Gets the <c>writing-mode</c> keyword, lower case.</summary>
    public SvgValue<string> WritingMode { get; internal set; }

    /// <summary>Gets the <c>direction</c> keyword, lower case.</summary>
    public SvgValue<string> Direction { get; internal set; }

    /// <summary>Gets the <c>white-space</c> keywords, lower case.</summary>
    public SvgValue<string> WhiteSpace { get; internal set; }

    // ---- Effects ----

    /// <summary>Gets the <c>opacity</c>, 0 to 1.</summary>
    public SvgValue<float> Opacity { get; internal set; }

    /// <summary>Gets the <c>clip-path</c> reference; <c>none</c> is <see cref="SvgValueKind.Initial"/>.</summary>
    public SvgValue<SvgRef<SvgClipPath>> ClipPath { get; internal set; }

    /// <summary>Gets the <c>mask</c> reference; <c>none</c> is <see cref="SvgValueKind.Initial"/>.</summary>
    public SvgValue<SvgRef<SvgMask>> Mask { get; internal set; }

    /// <summary>Gets the <c>filter</c> reference; <c>none</c> is <see cref="SvgValueKind.Initial"/>.</summary>
    public SvgValue<SvgRef<SvgFilter>> Filter { get; internal set; }

    /// <summary>Gets the <c>marker-start</c> reference; <c>none</c> is <see cref="SvgValueKind.Initial"/>.</summary>
    public SvgValue<SvgRef<SvgMarker>> MarkerStart { get; internal set; }

    /// <summary>Gets the <c>marker-mid</c> reference; <c>none</c> is <see cref="SvgValueKind.Initial"/>.</summary>
    public SvgValue<SvgRef<SvgMarker>> MarkerMid { get; internal set; }

    /// <summary>Gets the <c>marker-end</c> reference; <c>none</c> is <see cref="SvgValueKind.Initial"/>.</summary>
    public SvgValue<SvgRef<SvgMarker>> MarkerEnd { get; internal set; }

    /// <summary>Gets the <c>overflow</c>.</summary>
    public SvgValue<SvgOverflow> Overflow { get; internal set; }

    // ---- Colors ----

    /// <summary>Gets the <c>stop-color</c>.</summary>
    public SvgValue<Rgba32> StopColor { get; internal set; }

    /// <summary>Gets the <c>stop-opacity</c>, 0 to 1.</summary>
    public SvgValue<float> StopOpacity { get; internal set; }

    /// <summary>Gets the <c>flood-color</c>.</summary>
    public SvgValue<Rgba32> FloodColor { get; internal set; }

    /// <summary>Gets the <c>flood-opacity</c>, 0 to 1.</summary>
    public SvgValue<float> FloodOpacity { get; internal set; }

    /// <summary>Gets the <c>lighting-color</c>.</summary>
    public SvgValue<Rgba32> LightingColor { get; internal set; }

    /// <summary>Creates an independent, still mutable copy for the reader to fill in.</summary>
    /// <returns>A copy with the same specified values.</returns>
    public SvgStyle Duplicate() => this with { };
}

/// <summary>
///     Interns <see cref="SvgStyle"/> instances so that every element with the same specified values shares one.
/// </summary>
/// <remarks>
///     One pool serves one load. It is not thread-safe. Interning matters for scale: a chart with 100,000
///     marks has a handful of distinct styles.
/// </remarks>
internal sealed class SvgStylePool
{
    /// <summary>The canonical instances by value.</summary>
    private readonly Dictionary<SvgStyle, SvgStyle> _styles = [];

    /// <summary>Gets the number of distinct styles seen.</summary>
    public int Count => _styles.Count;

    /// <summary>Returns the canonical instance equal to <paramref name="style"/>.</summary>
    /// <param name="style">A fully filled-in style; the caller must not mutate it afterwards.</param>
    /// <returns><see cref="SvgStyle.Empty"/> for an empty style, otherwise the shared instance.</returns>
    public SvgStyle Intern(SvgStyle style)
    {
        // The empty style is by far the commonest, so it short-circuits the dictionary
        if (style.Equals(SvgStyle.Empty))
        {
            return SvgStyle.Empty;
        }

        if (_styles.TryGetValue(style, out var existing))
        {
            return existing;
        }

        _styles.Add(style, style);
        return style;
    }
}
