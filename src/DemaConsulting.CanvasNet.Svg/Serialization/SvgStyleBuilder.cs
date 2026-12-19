using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.Svg.Serialization;

/// <summary>
///     The mutable twin of <see cref="SvgStyle"/> that the reader fills in while it resolves the cascade of one element.
/// </summary>
/// <remarks>
///     The model style is an immutable record whose properties can only be set when it is created, so the reader collects the
///     winning value of each property here and <see cref="Build"/> creates the style once. Not thread-safe; one per element.
/// </remarks>
internal sealed class SvgStyleBuilder
{
    /// <summary>Gets or sets the <c>color</c>.</summary>
    public SvgValue<Rgba32> Color { get; set; }

    /// <summary>Gets or sets the <c>display</c>.</summary>
    public SvgValue<SvgDisplay> Display { get; set; }

    /// <summary>Gets or sets the <c>fill</c>.</summary>
    public SvgValue<SvgPaint> Fill { get; set; }

    /// <summary>Gets or sets the <c>fill-opacity</c>.</summary>
    public SvgValue<float> FillOpacity { get; set; }

    /// <summary>Gets or sets the <c>fill-rule</c>.</summary>
    public SvgValue<SvgFillRule> FillRule { get; set; }

    /// <summary>Gets or sets the <c>stroke</c>.</summary>
    public SvgValue<SvgPaint> Stroke { get; set; }

    /// <summary>Gets or sets the <c>stroke-opacity</c>.</summary>
    public SvgValue<float> StrokeOpacity { get; set; }

    /// <summary>Gets or sets the <c>clip-rule</c>.</summary>
    public SvgValue<SvgFillRule> ClipRule { get; set; }

    /// <summary>Gets or sets the <c>image-rendering</c>.</summary>
    public SvgValue<SvgImageRendering> ImageRendering { get; set; }

    /// <summary>Gets or sets the <c>visibility</c>.</summary>
    public SvgValue<SvgVisibility> Visibility { get; set; }

    /// <summary>Gets or sets the <c>paint-order</c>.</summary>
    public SvgValue<SvgPaintOrder> PaintOrder { get; set; }

    /// <summary>Gets or sets the <c>stroke-width</c>.</summary>
    public SvgValue<SvgLength> StrokeWidth { get; set; }

    /// <summary>Gets or sets the <c>stroke-linecap</c>.</summary>
    public SvgValue<SvgLineCap> StrokeLineCap { get; set; }

    /// <summary>Gets or sets the <c>stroke-linejoin</c>.</summary>
    public SvgValue<SvgLineJoin> StrokeLineJoin { get; set; }

    /// <summary>Gets or sets the <c>stroke-miterlimit</c>.</summary>
    public SvgValue<float> StrokeMiterLimit { get; set; }

    /// <summary>Gets or sets the <c>stroke-dasharray</c>.</summary>
    public SvgValue<IReadOnlyList<SvgLength>> StrokeDashArray { get; set; }

    /// <summary>Gets or sets the <c>stroke-dashoffset</c>.</summary>
    public SvgValue<SvgLength> StrokeDashOffset { get; set; }

    /// <summary>Gets or sets the <c>font-family</c>.</summary>
    public SvgValue<IReadOnlyList<string>> FontFamily { get; set; }

    /// <summary>Gets or sets the <c>font-size</c>.</summary>
    public SvgValue<SvgFontSize> FontSize { get; set; }

    /// <summary>Gets or sets the <c>font-weight</c>.</summary>
    public SvgValue<SvgFontWeight> FontWeight { get; set; }

    /// <summary>Gets or sets the <c>font-style</c>.</summary>
    public SvgValue<SvgFontSlant> FontStyle { get; set; }

    /// <summary>Gets or sets the <c>line-height</c>.</summary>
    public SvgValue<SvgLength> LineHeight { get; set; }

    /// <summary>Gets or sets the <c>letter-spacing</c>.</summary>
    public SvgValue<SvgLength> LetterSpacing { get; set; }

    /// <summary>Gets or sets the <c>word-spacing</c>.</summary>
    public SvgValue<SvgLength> WordSpacing { get; set; }

    /// <summary>Gets or sets the <c>text-anchor</c>.</summary>
    public SvgValue<SvgTextAnchor> TextAnchor { get; set; }

    /// <summary>Gets or sets the <c>baseline-shift</c>.</summary>
    public SvgValue<SvgBaselineShift> BaselineShift { get; set; }

    /// <summary>Gets or sets the <c>dominant-baseline</c>.</summary>
    public SvgValue<string> DominantBaseline { get; set; }

    /// <summary>Gets or sets the <c>alignment-baseline</c>.</summary>
    public SvgValue<string> AlignmentBaseline { get; set; }

    /// <summary>Gets or sets the <c>text-decoration</c>.</summary>
    public SvgValue<string> TextDecoration { get; set; }

    /// <summary>Gets or sets the <c>writing-mode</c>.</summary>
    public SvgValue<string> WritingMode { get; set; }

    /// <summary>Gets or sets the <c>direction</c>.</summary>
    public SvgValue<string> Direction { get; set; }

    /// <summary>Gets or sets the <c>white-space</c>.</summary>
    public SvgValue<string> WhiteSpace { get; set; }

    /// <summary>Gets or sets the <c>opacity</c>.</summary>
    public SvgValue<float> Opacity { get; set; }

    /// <summary>Gets or sets the <c>clip-path</c>.</summary>
    public SvgValue<SvgRef<SvgClipPath>> ClipPath { get; set; }

    /// <summary>Gets or sets the <c>mask</c>.</summary>
    public SvgValue<SvgRef<SvgMask>> Mask { get; set; }

    /// <summary>Gets or sets the <c>filter</c>.</summary>
    public SvgValue<SvgRef<SvgFilter>> Filter { get; set; }

    /// <summary>Gets or sets the <c>marker-start</c>.</summary>
    public SvgValue<SvgRef<SvgMarker>> MarkerStart { get; set; }

    /// <summary>Gets or sets the <c>marker-mid</c>.</summary>
    public SvgValue<SvgRef<SvgMarker>> MarkerMid { get; set; }

    /// <summary>Gets or sets the <c>marker-end</c>.</summary>
    public SvgValue<SvgRef<SvgMarker>> MarkerEnd { get; set; }

    /// <summary>Gets or sets the <c>overflow</c>.</summary>
    public SvgValue<SvgOverflow> Overflow { get; set; }

    /// <summary>Gets or sets the <c>stop-color</c>.</summary>
    public SvgValue<Rgba32> StopColor { get; set; }

    /// <summary>Gets or sets the <c>stop-opacity</c>.</summary>
    public SvgValue<float> StopOpacity { get; set; }

    /// <summary>Gets or sets the <c>flood-color</c>.</summary>
    public SvgValue<Rgba32> FloodColor { get; set; }

    /// <summary>Gets or sets the <c>flood-opacity</c>.</summary>
    public SvgValue<float> FloodOpacity { get; set; }

    /// <summary>Gets or sets the <c>lighting-color</c>.</summary>
    public SvgValue<Rgba32> LightingColor { get; set; }

    /// <summary>Creates the style with the collected values.</summary>
    /// <returns>A new immutable style.</returns>
    public SvgStyle Build() => new()
    {
        Color = Color,
        Display = Display,
        Fill = Fill,
        FillOpacity = FillOpacity,
        FillRule = FillRule,
        Stroke = Stroke,
        StrokeOpacity = StrokeOpacity,
        ClipRule = ClipRule,
        ImageRendering = ImageRendering,
        Visibility = Visibility,
        PaintOrder = PaintOrder,
        StrokeWidth = StrokeWidth,
        StrokeLineCap = StrokeLineCap,
        StrokeLineJoin = StrokeLineJoin,
        StrokeMiterLimit = StrokeMiterLimit,
        StrokeDashArray = StrokeDashArray,
        StrokeDashOffset = StrokeDashOffset,
        FontFamily = FontFamily,
        FontSize = FontSize,
        FontWeight = FontWeight,
        FontStyle = FontStyle,
        LineHeight = LineHeight,
        LetterSpacing = LetterSpacing,
        WordSpacing = WordSpacing,
        TextAnchor = TextAnchor,
        BaselineShift = BaselineShift,
        DominantBaseline = DominantBaseline,
        AlignmentBaseline = AlignmentBaseline,
        TextDecoration = TextDecoration,
        WritingMode = WritingMode,
        Direction = Direction,
        WhiteSpace = WhiteSpace,
        Opacity = Opacity,
        ClipPath = ClipPath,
        Mask = Mask,
        Filter = Filter,
        MarkerStart = MarkerStart,
        MarkerMid = MarkerMid,
        MarkerEnd = MarkerEnd,
        Overflow = Overflow,
        StopColor = StopColor,
        StopOpacity = StopOpacity,
        FloodColor = FloodColor,
        FloodOpacity = FloodOpacity,
        LightingColor = LightingColor,
    };
}
