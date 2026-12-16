using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.Mermaid.Scenegraph;

/// <content>
///     Drop shadows (<see cref="ScenePath.Shadow"/>): CSS's <c>filter: drop-shadow(dx dy blur color)</c> is an
///     <c>feDropShadow</c> filter that the shape refers to.
/// </content>
/// <remarks>
///     The painter draws the blurred silhouette of the fill and the stroke, moved and painted in the shadow color, under
///     the shape, and that is what <c>feDropShadow</c> draws: the alpha of the filtered shape, blurred by the standard
///     deviation, moved, flooded with the color, under the shape. The offset and the standard deviation are in scene
///     units (the filter is in the user space of the shape, so the placement scales them like the shape), the color is the
///     opaque shadow color with its alpha as the flood opacity, and the blur is kept to the painter's
///     <see cref="ScenePainter.MaxShadowBlur"/> device pixels. The region of the filter is written in the user space of the
///     shape, as the union of the shape grown by its stroke and the moved shape grown by the reach of the three box blurs
///     the painter applies, so no shadow is cut off by the default region of the filter (10 percent of the shape). A shadow
///     that the painter does not draw (a transparent color, an offset that is not bounded, a blur that is negative or not
///     finite) is not written.
/// </remarks>
internal sealed partial class SceneSvgBuilder
{
    /// <summary>The miter limit of strokes, which bounds how far a stroke reaches past its path in stroke widths (as the painter's).</summary>
    private const double StrokeReach = 2;

    /// <summary>
    ///     Gets the filter of a shadow, creating it when no equal shadow has been needed before.
    /// </summary>
    /// <param name="shadow">The shadow.</param>
    /// <param name="bounds">The bounds of the geometry of the shape in scene units.</param>
    /// <param name="stroke">The stroke that is drawn, or null for none.</param>
    /// <param name="placement">The placement, which turns the scene units into device pixels.</param>
    /// <returns>The reference to the filter, or null when the painter draws no shadow.</returns>
    private SvgRef<SvgFilter>? ShadowFilter(SceneShadow shadow, Geometry.Rect bounds, SceneStroke? stroke, ScenePlacement placement)
    {
        // The offset and blur in device pixels; a transparent or unbounded shadow draws nothing
        var scale = placement.Scale;
        var sigmaDevice = shadow.Blur * scale;
        if (shadow.Color.A == 0 || !ScenePainter.IsBounded(shadow.OffsetX * scale, shadow.OffsetY * scale) || !double.IsFinite(sigmaDevice) || sigmaDevice < 0)
        {
            return null;
        }

        // The blur the painter applies (at most MaxShadowBlur pixels) and how far its three boxes reach
        sigmaDevice = Math.Min(sigmaDevice, ScenePainter.MaxShadowBlur);
        var boxSize = sigmaDevice > 0 ? (int)Math.Floor((sigmaDevice * 3 * Math.Sqrt(2 * Math.PI) / 4) + 0.5) : 0;
        var reach = boxSize > 0 ? 3 * ((boxSize / 2) + 1) / scale : 0;
        var sigma = sigmaDevice / scale;
        var strokeReach = stroke is null ? 0 : stroke.Width * StrokeReach;

        // The shape and the moved shadow, each grown by what it reaches
        var left = Math.Min(bounds.X - strokeReach, bounds.X - strokeReach + shadow.OffsetX - reach);
        var top = Math.Min(bounds.Y - strokeReach, bounds.Y - strokeReach + shadow.OffsetY - reach);
        var right = Math.Max(bounds.Right + strokeReach, bounds.Right + strokeReach + shadow.OffsetX + reach);
        var bottom = Math.Max(bounds.Bottom + strokeReach, bounds.Bottom + strokeReach + shadow.OffsetY + reach);
        var key = new ShadowKey((float)left, (float)top, (float)(right - left), (float)(bottom - top), (float)shadow.OffsetX, (float)shadow.OffsetY, (float)sigma, shadow.Color);
        if (!_filters.TryGetValue(key, out var filter))
        {
            var flood = new SvgStyle
            {
                FloodColor = SvgValue<Rgba32>.Of(new Rgba32(shadow.Color.R, shadow.Color.G, shadow.Color.B, 255)),
                FloodOpacity = SvgValue<float>.Of(shadow.Color.A / 255f),
            };
            filter = new SvgFilter
            {
                Id = "mermaid-shadow-" + (_filters.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                Units = SvgUnits.UserSpaceOnUse,
                X = SvgLength.User(key.X),
                Y = SvgLength.User(key.Y),
                Width = SvgLength.User(key.Width),
                Height = SvgLength.User(key.Height),
                Primitives = new EquatableArray<SvgFilterPrimitive>(
                [
                    new SvgFeDropShadow
                    {
                        Dx = key.Dx,
                        Dy = key.Dy,
                        StdDeviationX = key.Sigma,
                        Style = _pool.Intern(flood),
                    },
                ]),
            };
            _filters.Add(key, filter);
            _filterNodes.Add(filter);
        }

        return new SvgRef<SvgFilter>(filter.Id!);
    }

    /// <summary>
    ///     What makes two shadows the same filter: the region in the user space of the shape, the offset, the standard
    ///     deviation, and the color.
    /// </summary>
    /// <param name="X">The left of the region.</param>
    /// <param name="Y">The top of the region.</param>
    /// <param name="Width">The width of the region.</param>
    /// <param name="Height">The height of the region.</param>
    /// <param name="Dx">The horizontal offset.</param>
    /// <param name="Dy">The vertical offset.</param>
    /// <param name="Sigma">The standard deviation of the blur.</param>
    /// <param name="Color">The color of the shadow, with its alpha.</param>
    private readonly record struct ShadowKey(float X, float Y, float Width, float Height, float Dx, float Dy, float Sigma, Rgba32 Color);
}
