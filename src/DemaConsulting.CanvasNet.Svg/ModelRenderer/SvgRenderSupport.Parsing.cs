using System.Globalization;
using System.Numerics;
using System.Xml;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.CanvasNet.Packaging;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

internal static partial class SvgRenderSupport
{

    /// <summary>
    ///     Builds a root-size state whose font size and line height are both <paramref name="size"/>, with no viewport,
    ///     for <c>SvgModelRenderer.RootSizeDependsOnFont</c>.
    /// </summary>
    /// <param name="size">The font size and line height, in user units.</param>
    /// <returns>The probe state.</returns>
    internal static RenderState CreateRootFontProbe(float size)
    {
        var lineHeight = new LineHeightSpec(size, IsMultiplier: false);
        return RenderState.Initial with
        {
            FontSize = size,
            RootFontSize = size,
            LineHeight = lineHeight,
            RootLineHeight = lineHeight,
            ViewportWidth = float.NaN,
            ViewportHeight = float.NaN,
            RootViewportWidth = float.NaN,
            RootViewportHeight = float.NaN
        };
    }
}
