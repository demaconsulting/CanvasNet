using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Svg.Model;
using static DemaConsulting.CanvasNet.Svg.ModelRenderer.SvgRenderSupport;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

internal static partial class SvgModelRenderer
{
    /// <summary>
    ///     Records a shape as a connector and/or a head candidate for the hand-drawn-arrowhead hint, with the analysis the
    ///     element renderer uses.
    /// </summary>
    /// <param name="hints">The collector of the document.</param>
    /// <param name="shape">The <c>line</c>, <c>polyline</c>, <c>polygon</c>, or <c>path</c> just painted directly.</param>
    /// <param name="path">The shape's local-space outline.</param>
    /// <param name="state">The shape's computed state.</param>
    /// <param name="transform">The shape's composed transform to device pixels.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion state; a shape inside a <c>symbol</c> never reports.</param>
    /// <remarks>
    ///     A marker end counts as marked when its reference names a <c>marker</c> element that exists. The other excluded
    ///     containers (<c>defs</c>, <c>marker</c>, <c>pattern</c>, <c>mask</c>, <c>clipPath</c>) are never reported either: a
    ///     <c>defs</c>, <c>marker</c>, and <c>clipPath</c> is not walked in place, and the walk marks the content of a
    ///     <c>symbol</c>, a <c>mask</c>, and a <c>pattern</c> as excluded.
    /// </remarks>
    private static void CollectHint(
        ArrowheadHintCollector hints,
        SvgShape shape,
        Path path,
        ModelState state,
        Matrix3x2 transform,
        Context context,
        Scope scope)
    {
        var name = shape switch
        {
            SvgLine => "line",
            SvgPolyline => "polyline",
            SvgPolygon => "polygon",
            _ => "path"
        };

        CollectArrowheadHint(
            hints,
            shape,
            name,
            path,
            transform,
            state.StrokeWidth,
            () => scope.InExcludedContainer,
            () => name != "line" && HasVisiblePaint(state.Fill, state.FillOpacity * state.Opacity, path, transform, context, state),
            () => state.StrokeWidth > 0 && HasVisiblePaint(state.Stroke, state.StrokeOpacity * state.Opacity, path, transform, context, state),
            () => HasMarker(state.MarkerStart, context),
            () => HasMarker(state.MarkerEnd, context));
    }

    /// <summary>Tells whether a marker reference names a <c>marker</c> element that exists, so a marker is drawn at that end.</summary>
    /// <param name="marker">The <c>marker-start</c> or <c>marker-end</c> reference, or <see langword="null"/> for <c>none</c>.</param>
    /// <param name="context">The render context.</param>
    /// <returns><see langword="true"/> when the reference resolves.</returns>
    private static bool HasMarker(SvgRef<SvgMarker>? marker, Context context) =>
        marker is { } reference && context.Document.Resolve(reference) is not null;

    /// <summary>
    ///     Tells whether a <c>fill</c> or <c>stroke</c> draws anything, following the paint path of the renderer: a
    ///     pattern is visible when its combined opacity is not zero, a color when its alpha is, and a gradient when a
    ///     stop's alpha is; none and a reference without a usable fallback draw nothing.
    /// </summary>
    /// <param name="specified">The specified paint; <c>currentColor</c> is the state's <c>color</c>.</param>
    /// <param name="alpha">The combined opacity multiplier of the paint.</param>
    /// <param name="path">The shape's local-space outline.</param>
    /// <param name="transform">The shape's composed transform to device pixels.</param>
    /// <param name="context">The render context.</param>
    /// <param name="state">The shape's computed state.</param>
    /// <returns><see langword="true"/> when the paint is visible.</returns>
    private static bool HasVisiblePaint(SvgPaint specified, float alpha, Path path, Matrix3x2 transform, Context context, ModelState state)
    {
        var paint = ConcretePaint(specified, state.Color);
        if (paint is SvgPaintReference { } reference && context.Document.Resolve(reference.Server) is SvgPattern pattern)
        {
            // A box-relative pattern on a box with no extent is ignored and the fallback color is what shows
            return IsObjectBoundingBoxServerOnEmptyBox(pattern, path, context)
                ? ResolveFallback(reference.Fallback, alpha) is { } fallback && fallback.A > 0
                : alpha > 0;
        }

        return ResolvePaint(paint, alpha, path, transform, context, state) switch
        {
            Rgba32 color => color.A > 0,
            Gradient gradient => gradient.Stops.Any(stop => stop.Color.A > 0),
            _ => false
        };
    }
}
