using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     The isolation of <see cref="SvgPictureSplicer"/>: what the group of a picture says about the properties that inherit.
/// </summary>
internal static partial class SvgPictureSplicer
{
    /// <summary>
    ///     Builds the style of the group that holds the content of a picture: every property that inherits has the value the
    ///     picture would have as a separate document, so what the drawing around the <c>image</c> element sets (a
    ///     <c>fill="none"</c> or a <c>font-size</c> on an ancestor) does not reach it, and the values of the root of the
    ///     picture come after them.
    /// </summary>
    /// <param name="root">The style of the root of the picture.</param>
    /// <returns>
    ///     The style: for each inherited property the value of the root, or the initial value when the root does not say (or
    ///     says <c>inherit</c>, which in a separate document is the initial value too); for each other property the value of
    ///     the root, with <c>inherit</c> replaced by <c>initial</c> for the same reason.
    /// </returns>
    private static SvgStyle PinnedStyle(SvgStyle root)
    {
        var black = new Rgba32(0, 0, 0, 255);
        return new SvgStyle
        {
            // Paint
            Color = Pin(root.Color, SvgValue<Rgba32>.Of(black)),
            Display = Detach(root.Display),
            Fill = Pin(root.Fill, SvgValue<SvgPaint>.Of(new SvgPaintColor(black))),
            FillOpacity = Pin(root.FillOpacity, SvgValue<float>.Of(1)),
            FillRule = Pin(root.FillRule, SvgValue<SvgFillRule>.Of(SvgFillRule.NonZero)),
            Stroke = Pin(root.Stroke, SvgValue<SvgPaint>.Of(SvgPaintNone.Instance)),
            StrokeOpacity = Pin(root.StrokeOpacity, SvgValue<float>.Of(1)),
            ClipRule = Pin(root.ClipRule, SvgValue<SvgFillRule>.Of(SvgFillRule.NonZero)),
            ImageRendering = Pin(root.ImageRendering, SvgValue<SvgImageRendering>.Of(SvgImageRendering.Auto)),
            Visibility = Pin(root.Visibility, SvgValue<SvgVisibility>.Of(SvgVisibility.Visible)),
            PaintOrder = Pin(root.PaintOrder, SvgValue<SvgPaintOrder>.Of(SvgPaintOrder.Normal)),

            // Stroke
            StrokeWidth = Pin(root.StrokeWidth, SvgValue<SvgLength>.Of(SvgLength.User(1))),
            StrokeLineCap = Pin(root.StrokeLineCap, SvgValue<SvgLineCap>.Of(SvgLineCap.Butt)),
            StrokeLineJoin = Pin(root.StrokeLineJoin, SvgValue<SvgLineJoin>.Of(SvgLineJoin.Miter)),
            StrokeMiterLimit = Pin(root.StrokeMiterLimit, SvgValue<float>.Of(4)),
            StrokeDashArray = Pin(root.StrokeDashArray, SvgValue<IReadOnlyList<SvgLength>>.Of([])),
            StrokeDashOffset = Pin(root.StrokeDashOffset, SvgValue<SvgLength>.Of(SvgLength.User(0))),

            // Font
            FontFamily = Pin(root.FontFamily, SvgValue<IReadOnlyList<string>>.Initial),
            FontSize = Pin(root.FontSize, SvgValue<SvgFontSize>.Initial),
            FontWeight = PinFontWeight(root.FontWeight),
            FontStyle = Pin(root.FontStyle, SvgValue<SvgFontSlant>.Initial),
            LineHeight = Pin(root.LineHeight, SvgValue<SvgLength>.Initial),
            LetterSpacing = Pin(root.LetterSpacing, SvgValue<SvgLength>.Initial),
            WordSpacing = Pin(root.WordSpacing, SvgValue<SvgLength>.Initial),

            // Text
            TextAnchor = Pin(root.TextAnchor, SvgValue<SvgTextAnchor>.Of(SvgTextAnchor.Start)),
            BaselineShift = Detach(root.BaselineShift),
            DominantBaseline = Detach(root.DominantBaseline),
            AlignmentBaseline = Detach(root.AlignmentBaseline),
            TextDecoration = Detach(root.TextDecoration),
            WritingMode = Pin(root.WritingMode, SvgValue<string>.Of("horizontal-tb")),
            Direction = Pin(root.Direction, SvgValue<string>.Of("ltr")),
            WhiteSpace = Pin(root.WhiteSpace, SvgValue<string>.Of("normal")),

            // Effects (not inherited: the root's own values only)
            Opacity = Detach(root.Opacity),
            ClipPath = Detach(root.ClipPath),
            Mask = Detach(root.Mask),
            Filter = Detach(root.Filter),
            MarkerStart = Pin(root.MarkerStart, SvgValue<SvgRef<SvgMarker>>.Initial),
            MarkerMid = Pin(root.MarkerMid, SvgValue<SvgRef<SvgMarker>>.Initial),
            MarkerEnd = Pin(root.MarkerEnd, SvgValue<SvgRef<SvgMarker>>.Initial),
            Overflow = Detach(root.Overflow),

            // Colors (not inherited)
            StopColor = Detach(root.StopColor),
            StopOpacity = Detach(root.StopOpacity),
            FloodColor = Detach(root.FloodColor),
            FloodOpacity = Detach(root.FloodOpacity),
            LightingColor = Detach(root.LightingColor)
        };
    }

    /// <summary>
    ///     Gives <c>font-weight</c> the value it has in a separate document: a relative weight (<c>bolder</c> or <c>lighter</c>)
    ///     of the root of the picture is relative to the initial weight of 400, not to the weight of the drawing around the
    ///     picture, so it is pinned to the number that it has there.
    /// </summary>
    /// <param name="own">The value the root of the picture gives the property.</param>
    /// <returns>
    ///     The number of a relative weight against 400 (<c>bolder</c> is 700 and <c>lighter</c> is 100, by the table of CSS
    ///     Fonts 4); otherwise as <see cref="Pin{T}"/>.
    /// </returns>
    private static SvgValue<SvgFontWeight> PinFontWeight(SvgValue<SvgFontWeight> own)
    {
        if (own.Kind == SvgValueKind.Value && own.Value.Kind != SvgFontWeightKind.Number)
        {
            return SvgValue<SvgFontWeight>.Of(new SvgFontWeight(SvgFontWeightKind.Number, own.Value.Kind == SvgFontWeightKind.Bolder ? 700 : 100));
        }

        return Pin(own, SvgValue<SvgFontWeight>.Initial);
    }

    /// <summary>
    ///     Gives an inherited property the value it has in a separate document.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="own">The value the root of the picture gives the property.</param>
    /// <param name="initial">The initial value of the property.</param>
    /// <returns>The value of the root, or <paramref name="initial"/> when the root gives none or says <c>inherit</c>.</returns>
    private static SvgValue<T> Pin<T>(SvgValue<T> own, SvgValue<T> initial)
    {
        return own.Kind is SvgValueKind.Unspecified or SvgValueKind.Inherit ? initial : own;
    }

    /// <summary>
    ///     Keeps a property that does not inherit as the root of the picture gives it, so that <c>inherit</c> does not take
    ///     the value of the drawing around the picture.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="own">The value the root of the picture gives the property.</param>
    /// <returns>The value of the root; <c>initial</c> for <c>inherit</c>.</returns>
    private static SvgValue<T> Detach<T>(SvgValue<T> own)
    {
        return own.Kind == SvgValueKind.Inherit ? SvgValue<T>.Initial : own;
    }
}
