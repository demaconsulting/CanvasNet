using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Svg.Model;
using static DemaConsulting.CanvasNet.Svg.SvgCodec;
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
    ///     Markers are not ported yet, so no end counts as marked; <see cref="SvgModelFeatures"/> reports a document
    ///     whose shapes reference a marker that exists. The other excluded containers (<c>defs</c>, <c>marker</c>,
    ///     <c>pattern</c>, <c>mask</c>, <c>clipPath</c>) are never walked in place, so only a <c>symbol</c> can enclose a
    ///     shape that is painted directly.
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
            () => scope.InSymbol,
            () => name != "line" && HasVisiblePaint(state.Fill, state.FillOpacity * state.Opacity, path, transform, context, state),
            () => state.StrokeWidth > 0 && HasVisiblePaint(state.Stroke, state.StrokeOpacity * state.Opacity, path, transform, context, state),
            () => false,
            () => false);
    }

    /// <summary>
    ///     Tells whether a <c>fill</c> or <c>stroke</c> draws anything, following the paint path of the renderer: a
    ///     pattern is visible when its combined opacity is not zero, a color when its alpha is, and a gradient when a
    ///     stop's alpha is; none and a reference without a usable fallback draw nothing.
    /// </summary>
    /// <param name="paint">The specified paint.</param>
    /// <param name="alpha">The combined opacity multiplier of the paint.</param>
    /// <param name="path">The shape's local-space outline.</param>
    /// <param name="transform">The shape's composed transform to device pixels.</param>
    /// <param name="context">The render context.</param>
    /// <param name="state">The shape's computed state.</param>
    /// <returns><see langword="true"/> when the paint is visible.</returns>
    private static bool HasVisiblePaint(SvgPaint paint, float alpha, Path path, Matrix3x2 transform, Context context, ModelState state)
    {
        if (paint is SvgPaintReference { } reference && context.Document.Resolve(reference.Server) is SvgPattern pattern)
        {
            // A box-relative pattern on a box with no extent is ignored and the fallback color is what shows
            return IsObjectBoundingBoxServerOnEmptyBox(pattern, path)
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
