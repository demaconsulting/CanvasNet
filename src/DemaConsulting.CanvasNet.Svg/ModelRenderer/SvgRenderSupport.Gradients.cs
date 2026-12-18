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

    /// <summary>
    ///     Computes the transform mapping the <c>[0, 1]</c> object-bounding-box fraction space
    ///     onto <paramref name="bounds"/> directly - the bounds-only counterpart of
    ///     <c>ComputeObjectBoundingBoxMap(Path)</c> (which simply forwards to this overload
    ///     after computing its own path's bounds), also used by <c>clipPathUnits</c>/
    ///     <c>maskContentUnits</c> resolution (see <c>ApplyClipPath</c>/<c>ApplyMask</c>)
    ///     where the reference bounds are already known and no <see cref="Path"/> is available.
    /// </summary>
    /// <param name="bounds">The reference local-space bounds.</param>
    /// <returns>
    ///     The bounding-box mapping transform, or <see cref="Matrix3x2.Identity"/> if
    ///     <paramref name="bounds"/> is empty or has zero extent on either axis (a degenerate case
    ///     tolerated rather than producing a non-invertible/zero-scale mapping).
    /// </returns>
    internal static Matrix3x2 ComputeObjectBoundingBoxMap(Rect bounds)
    {
        if (bounds.IsEmpty || bounds.Width <= 0f || bounds.Height <= 0f)
        {
            return Matrix3x2.Identity;
        }

        return Matrix3x2.CreateScale(bounds.Width, bounds.Height) * Matrix3x2.CreateTranslation(bounds.X, bounds.Y);
    }

    /// <summary>Extracts the fragment id from a bare <c>#id</c>-form <c>href</c> value.</summary>
    /// <param name="raw">The raw <c>href</c>/<c>xlink:href</c> attribute value.</param>
    /// <returns>The referenced id, or <see langword="null"/> if not a <c>#id</c>-form reference.</returns>
    internal static string? ExtractFragmentId(string raw) => raw.StartsWith('#') ? raw[1..] : null;

    /// <summary>Applies an alpha multiplier to every stop's color, preserving each stop's offset.</summary>
    /// <param name="stops">The source stops.</param>
    /// <param name="multiplier">The multiplier to apply to each stop's existing alpha.</param>
    /// <returns>A new list of stops with their colors' alpha scaled.</returns>
    internal static List<GradientStop> ApplyAlphaToStops(List<GradientStop> stops, float multiplier) =>
        stops.Select(stop => new GradientStop(stop.Offset, ApplyAlpha(stop.Color, multiplier))).ToList();

    /// <summary>
    ///     Computes the value of an omitted paint-server coordinate attribute whose initial value is a
    ///     percentage, against the same basis an explicit percentage in that attribute would use.
    /// </summary>
    /// <param name="name">The attribute name (<c>x2</c>, <c>cx</c>, <c>r</c>...).</param>
    /// <param name="fraction">The initial value as a fraction (<c>1</c> for <c>100%</c>, <c>0.5</c> for <c>50%</c>).</param>
    /// <param name="state">The referencing element's cascaded state, supplying the viewport.</param>
    /// <param name="isUserSpaceOnUse"><see langword="true"/> when the paint server's units mode is <c>userSpaceOnUse</c>.</param>
    /// <returns>
    ///     <paramref name="fraction"/> itself under <c>objectBoundingBox</c> (the basis is <c>1</c>), or
    ///     <paramref name="fraction"/> times the viewport width, height or diagonal basis under
    ///     <c>userSpaceOnUse</c> (SVG 2, Paint Servers: initial values are percentages).
    /// </returns>
    internal static float GetPaintServerDefault(string name, float fraction, RenderState state, bool isUserSpaceOnUse) =>
        fraction * ResolvePercentageBasis(state, GetPaintServerAxis(name, isUserSpaceOnUse));

    /// <summary>
    ///     Selects the percentage axis for a gradient/pattern/mask-region coordinate attribute.
    /// </summary>
    /// <param name="name">The attribute name (<c>x1</c>, <c>cy</c>, <c>r</c>, <c>width</c>...).</param>
    /// <param name="isUserSpaceOnUse">
    ///     <see langword="true"/> for <c>userSpaceOnUse</c>; <see langword="false"/> for
    ///     <c>objectBoundingBox</c>, where every attribute uses <see cref="PercentageAxis.Fraction"/>.
    /// </param>
    /// <returns>The axis a <c>%</c> in this attribute resolves against.</returns>
    internal static PercentageAxis GetPaintServerAxis(string name, bool isUserSpaceOnUse)
    {
        if (!isUserSpaceOnUse)
        {
            return PercentageAxis.Fraction;
        }

        return name switch
        {
            "x" or "x1" or "x2" or "cx" or "fx" or "width" => PercentageAxis.Horizontal,
            "y" or "y1" or "y2" or "cy" or "fy" or "height" => PercentageAxis.Vertical,
            _ => PercentageAxis.Diagonal
        };
    }
}
