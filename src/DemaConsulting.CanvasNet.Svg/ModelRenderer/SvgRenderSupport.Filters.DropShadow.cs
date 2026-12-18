using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

internal static partial class SvgRenderSupport
{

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
