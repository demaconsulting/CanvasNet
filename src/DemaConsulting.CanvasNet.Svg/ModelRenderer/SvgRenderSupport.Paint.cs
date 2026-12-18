using System.Globalization;
using System.Numerics;
using System.Xml;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Geometry;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

internal static partial class SvgRenderSupport
{

    /// <summary>Applies an alpha multiplier to a color, rounding half away from zero and clamping the result to a valid byte.</summary>
    /// <param name="color">The base color.</param>
    /// <param name="multiplier">The multiplier to apply to <paramref name="color"/>'s existing alpha.</param>
    /// <returns>The color with its alpha channel scaled.</returns>
    internal static Rgba32 ApplyAlpha(Rgba32 color, float multiplier)
    {
        var alpha = (byte)Math.Clamp(MathF.Round(color.A * multiplier, MidpointRounding.AwayFromZero), 0, 255);
        return new Rgba32(color.R, color.G, color.B, alpha);
    }
}
