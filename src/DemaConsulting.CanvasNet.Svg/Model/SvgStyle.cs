using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Svg.Model;

/// <summary>
///     The specified presentation properties of one element: a flat record of CSS property values, one per property.
/// </summary>
/// <remarks>
///     <para>
///         Each property holds an <see cref="SvgValue{T}"/>: <see cref="SvgValueKind.Unspecified"/> when the element does not
///         set it, one of the CSS-wide keywords (<c>inherit</c>, <c>initial</c>), or a value. Inheritance, the initial values,
///         and percentage resolution are computed by the renderer, not stored here, so the style is what the document
///         <em>says</em>. When a document is loaded the CSS cascade (presentation attribute, style sheet, inline
///         <c>style</c>) is resolved once per element into these values; the model keeps no style sheet and no <c>style</c>
///         attribute, so a document is self-contained and can be spliced into another.
///     </para>
///     <para>
///         Properties not listed here (<c>color-interpolation-filters</c>) are not read yet; the cascade ignores them. The
///         style is an immutable value record: set the properties with an object initializer, change one with
///         <c>with</c>. Two styles with the same values are equal, and a load shares one instance between the elements
///         that have the same style.
///     </para>
/// </remarks>
public sealed record SvgStyle
{
    /// <summary>Gets the style with no property specified.</summary>
    public static SvgStyle Empty { get; } = new();

    // ---- Paint ----

    /// <summary>Gets the <c>color</c>, which <c>currentColor</c> stands for; it inherits.</summary>
    public SvgValue<Rgba32> Color { get; init; }

    /// <summary>Gets the <c>display</c>; it does not inherit.</summary>
    public SvgValue<SvgDisplay> Display { get; init; }

    /// <summary>Gets the <c>fill</c> paint.</summary>
    public SvgValue<SvgPaint> Fill { get; init; }

    /// <summary>Gets the <c>fill-opacity</c>, 0 to 1.</summary>
    public SvgValue<float> FillOpacity { get; init; }

    /// <summary>Gets the <c>fill-rule</c>.</summary>
    public SvgValue<SvgFillRule> FillRule { get; init; }

    /// <summary>Gets the <c>stroke</c> paint.</summary>
    public SvgValue<SvgPaint> Stroke { get; init; }

    /// <summary>Gets the <c>stroke-opacity</c>, 0 to 1.</summary>
    public SvgValue<float> StrokeOpacity { get; init; }

    /// <summary>Gets the <c>clip-rule</c>.</summary>
    public SvgValue<SvgFillRule> ClipRule { get; init; }

    /// <summary>Gets the <c>image-rendering</c> hint.</summary>
    public SvgValue<SvgImageRendering> ImageRendering { get; init; }

    /// <summary>Gets the <c>visibility</c>; it inherits.</summary>
    public SvgValue<SvgVisibility> Visibility { get; init; }

    /// <summary>Gets the <c>paint-order</c>; it inherits, and <c>normal</c> is <see cref="SvgPaintOrder.Normal"/>.</summary>
    public SvgValue<SvgPaintOrder> PaintOrder { get; init; }

    // ---- Stroke ----

    /// <summary>Gets the <c>stroke-width</c>.</summary>
    public SvgValue<SvgLength> StrokeWidth { get; init; }

    /// <summary>Gets the <c>stroke-linecap</c>.</summary>
    public SvgValue<SvgLineCap> StrokeLineCap { get; init; }

    /// <summary>Gets the <c>stroke-linejoin</c>.</summary>
    public SvgValue<SvgLineJoin> StrokeLineJoin { get; init; }

    /// <summary>Gets the <c>stroke-miterlimit</c>.</summary>
    public SvgValue<float> StrokeMiterLimit { get; init; }

    /// <summary>Gets the <c>stroke-dasharray</c>; an empty list is <c>none</c>.</summary>
    public SvgValue<IReadOnlyList<SvgLength>> StrokeDashArray { get; init => field = Normalize(value); }

    /// <summary>Gets the <c>stroke-dashoffset</c>.</summary>
    public SvgValue<SvgLength> StrokeDashOffset { get; init; }

    // ---- Font ----

    /// <summary>Gets the <c>font-family</c> list, family names without quotes.</summary>
    public SvgValue<IReadOnlyList<string>> FontFamily { get; init => field = Normalize(value); }

    /// <summary>Gets the <c>font-size</c>: a length or a keyword.</summary>
    public SvgValue<SvgFontSize> FontSize { get; init; }

    /// <summary>Gets the <c>font-weight</c>.</summary>
    public SvgValue<SvgFontWeight> FontWeight { get; init; }

    /// <summary>Gets the <c>font-style</c>.</summary>
    public SvgValue<SvgFontSlant> FontStyle { get; init; }

    /// <summary>Gets the <c>line-height</c>; <c>normal</c> is <see cref="SvgValueKind.Initial"/>.</summary>
    public SvgValue<SvgLength> LineHeight { get; init; }

    /// <summary>Gets the <c>letter-spacing</c>; <c>normal</c> is <see cref="SvgValueKind.Initial"/>.</summary>
    public SvgValue<SvgLength> LetterSpacing { get; init; }

    /// <summary>Gets the <c>word-spacing</c>; <c>normal</c> is <see cref="SvgValueKind.Initial"/>.</summary>
    public SvgValue<SvgLength> WordSpacing { get; init; }

    // ---- Text ----

    /// <summary>Gets the <c>text-anchor</c>.</summary>
    public SvgValue<SvgTextAnchor> TextAnchor { get; init; }

    /// <summary>Gets the <c>baseline-shift</c>: a length or a keyword.</summary>
    public SvgValue<SvgBaselineShift> BaselineShift { get; init; }

    /// <summary>Gets the <c>dominant-baseline</c> keyword, lower case.</summary>
    public SvgValue<string> DominantBaseline { get; init; }

    /// <summary>Gets the <c>alignment-baseline</c> keyword, lower case.</summary>
    public SvgValue<string> AlignmentBaseline { get; init; }

    /// <summary>Gets the <c>text-decoration</c> keywords, lower case.</summary>
    public SvgValue<string> TextDecoration { get; init; }

    /// <summary>Gets the <c>writing-mode</c> keyword, lower case.</summary>
    public SvgValue<string> WritingMode { get; init; }

    /// <summary>Gets the <c>direction</c> keyword, lower case.</summary>
    public SvgValue<string> Direction { get; init; }

    /// <summary>Gets the <c>white-space</c> keywords, lower case.</summary>
    public SvgValue<string> WhiteSpace { get; init; }

    // ---- Effects ----

    /// <summary>Gets the <c>opacity</c>, 0 to 1.</summary>
    public SvgValue<float> Opacity { get; init; }

    /// <summary>Gets the <c>clip-path</c> reference; <c>none</c> is <see cref="SvgValueKind.Initial"/>.</summary>
    public SvgValue<SvgRef<SvgClipPath>> ClipPath { get; init; }

    /// <summary>Gets the <c>mask</c> reference; <c>none</c> is <see cref="SvgValueKind.Initial"/>.</summary>
    public SvgValue<SvgRef<SvgMask>> Mask { get; init; }

    /// <summary>Gets the <c>filter</c> reference; <c>none</c> is <see cref="SvgValueKind.Initial"/>.</summary>
    public SvgValue<SvgRef<SvgFilter>> Filter { get; init; }

    /// <summary>Gets the <c>marker-start</c> reference; <c>none</c> is <see cref="SvgValueKind.Initial"/>.</summary>
    public SvgValue<SvgRef<SvgMarker>> MarkerStart { get; init; }

    /// <summary>Gets the <c>marker-mid</c> reference; <c>none</c> is <see cref="SvgValueKind.Initial"/>.</summary>
    public SvgValue<SvgRef<SvgMarker>> MarkerMid { get; init; }

    /// <summary>Gets the <c>marker-end</c> reference; <c>none</c> is <see cref="SvgValueKind.Initial"/>.</summary>
    public SvgValue<SvgRef<SvgMarker>> MarkerEnd { get; init; }

    /// <summary>Gets the <c>overflow</c>.</summary>
    public SvgValue<SvgOverflow> Overflow { get; init; }

    // ---- Colors ----

    /// <summary>Gets the <c>stop-color</c>.</summary>
    public SvgValue<Rgba32> StopColor { get; init; }

    /// <summary>Gets the <c>stop-opacity</c>, 0 to 1.</summary>
    public SvgValue<float> StopOpacity { get; init; }

    /// <summary>Gets the <c>flood-color</c>.</summary>
    public SvgValue<Rgba32> FloodColor { get; init; }

    /// <summary>Gets the <c>flood-opacity</c>, 0 to 1.</summary>
    public SvgValue<float> FloodOpacity { get; init; }

    /// <summary>Gets the <c>lighting-color</c>.</summary>
    public SvgValue<Rgba32> LightingColor { get; init; }

    /// <summary>Makes a list-valued property compare by content, however the caller built the list.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="value">The specified value.</param>
    /// <returns>The value, with an explicit list copied into the list type of the model.</returns>
    private static SvgValue<IReadOnlyList<T>> Normalize<T>(SvgValue<IReadOnlyList<T>> value) =>
        value.Kind == SvgValueKind.Value ? SvgValue<IReadOnlyList<T>>.Of(SvgList<T>.From(value.Value)) : value;
}

/// <summary>
///     The bounded, thread-safe cache behind <see cref="SvgFactory.Share"/>.
/// </summary>
/// <remarks>The cache never evicts and never grows past <see cref="Capacity"/> styles, so a hostile producer cannot grow it without bound.</remarks>
internal static class SvgSharedStyles
{
    /// <summary>The most styles the cache holds.</summary>
    internal const int Capacity = 4_096;

    /// <summary>Serializes the admission of a new style, so that the capacity check and the insert are atomic.</summary>
    private static readonly object Gate = new();

    /// <summary>The shared instances by value.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<SvgStyle, SvgStyle> Styles = new();

    /// <summary>Returns the shared instance equal to <paramref name="style"/>.</summary>
    /// <param name="style">The style.</param>
    /// <returns>The empty style, the shared instance, or <paramref name="style"/> when the cache is full.</returns>
    public static SvgStyle Share(SvgStyle style)
    {
        if (style.Equals(SvgStyle.Empty))
        {
            return SvgStyle.Empty;
        }

        if (Styles.TryGetValue(style, out var existing))
        {
            return existing;
        }

        // A full cache keeps what it has; the style is still correct, only not shared. The admission is under a lock so the
        // count check and the insert are one step and concurrent callers can never push the cache past its capacity.
        lock (Gate)
        {
            if (Styles.TryGetValue(style, out var raced))
            {
                return raced;
            }

            if (Styles.Count >= Capacity)
            {
                return style;
            }

            Styles[style] = style;
            return style;
        }
    }

    /// <summary>Gets the number of styles the cache holds.</summary>
    internal static int Count => Styles.Count;
}

/// <summary>
///     Interns <see cref="SvgStyle"/> instances so that every element with the same specified values shares one.
/// </summary>
/// <remarks>
///     One pool serves one load. It is not thread-safe, and it is not part of the public API: a producer shares styles
///     through <see cref="SvgFactory.Share"/>. Interning matters for scale: a chart with 100,000 marks has a handful of
///     distinct styles.
/// </remarks>
internal sealed class SvgStylePool
{
    /// <summary>The canonical instances by value.</summary>
    private readonly Dictionary<SvgStyle, SvgStyle> _styles = [];

    /// <summary>Gets the number of distinct styles seen.</summary>
    public int Count => _styles.Count;

    /// <summary>Returns the canonical instance equal to <paramref name="style"/>.</summary>
    /// <param name="style">A fully filled-in style.</param>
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
