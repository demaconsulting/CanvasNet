using System.Xml.Linq;
using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Svg;

public static partial class SvgCodec
{
    /// <summary>
    ///     Evaluates one <c>feDropShadow</c> primitive by composing the already-implemented blur,
    ///     offset, flood, and composite helpers.
    /// </summary>
    /// <param name="element">The <c>feDropShadow</c> element.</param>
    /// <param name="input">The already-resolved input buffer.</param>
    /// <param name="scaleX">The pixel length of one horizontal primitive unit.</param>
    /// <param name="scaleY">The pixel length of one vertical primitive unit.</param>
    /// <returns>A new, independent output buffer.</returns>
    private static Surface ApplyFeDropShadow(XElement element, Surface input, float scaleX, float scaleY)
    {
        var (rawX, rawY) = ParseNumberPair((string?)element.Attribute("stdDeviation") ?? "2");
        var dx = ParsePercentOrNumber((string?)element.Attribute("dx") ?? "2", 1f) ?? 0f;
        var dy = ParsePercentOrNumber((string?)element.Attribute("dy") ?? "2", 1f) ?? 0f;
        var (color, opacity) = ReadFloodValues(element);
        return ApplyFeDropShadowValues(rawX, rawY, dx, dy, color, opacity, input, scaleX, scaleY);
    }

    /// <summary>Adds a blurred, offset, tinted shadow below a buffer, the plain-value core of <c>feDropShadow</c>.</summary>
    /// <param name="rawX">The horizontal standard deviation in primitive units.</param>
    /// <param name="rawY">The vertical standard deviation in primitive units.</param>
    /// <param name="dx">The horizontal offset in primitive units.</param>
    /// <param name="dy">The vertical offset in primitive units.</param>
    /// <param name="color">The flood color.</param>
    /// <param name="opacity">The flood opacity.</param>
    /// <param name="input">The input buffer.</param>
    /// <param name="scaleX">The pixel length of one horizontal primitive unit.</param>
    /// <param name="scaleY">The pixel length of one vertical primitive unit.</param>
    /// <returns>A new, independent output buffer.</returns>
    internal static Surface ApplyFeDropShadowValues(
        float rawX,
        float rawY,
        float dx,
        float dy,
        Rgba32 color,
        float opacity,
        Surface input,
        float scaleX,
        float scaleY)
    {
        var shadowAlpha = BuildSourceAlpha(input);
        var blurred = ApplyFeGaussianBlurValues(rawX, rawY, shadowAlpha, scaleX, scaleY);
        var offset = ApplyFeOffsetValues(dx, dy, blurred, scaleX, scaleY);
        var flood = ApplyFeFloodValues(color, opacity, input.Width, input.Height);
        var tintedShadow = CompositeFeOperator(flood, offset, FeCompositeOperator.In);
        var result = tintedShadow.Crop(0, 0, tintedShadow.Width, tintedShadow.Height);
        result.CompositeOver(input);
        return result;
    }
}
