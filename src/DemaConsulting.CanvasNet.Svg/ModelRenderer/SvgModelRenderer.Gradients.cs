using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Svg.Model;
using static DemaConsulting.CanvasNet.Svg.SvgCodec;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

internal static partial class SvgModelRenderer
{
    /// <summary>Resolves a gradient reached through a <c>fill</c> or <c>stroke</c> reference into a drawable gradient.</summary>
    /// <param name="gradient">The referenced gradient.</param>
    /// <param name="alpha">The combined opacity multiplier folded into every stop's alpha.</param>
    /// <param name="localPath">The shape's local-space outline, the object bounding box.</param>
    /// <param name="elementTransform">The accumulated transform from local space to pixels.</param>
    /// <param name="context">The render context.</param>
    /// <param name="state">The referencing element's state, which resolves coordinates written with units or percentages.</param>
    /// <returns>
    ///     The gradient, or <see langword="null"/> when it has no stops or its composed transform overflows, both
    ///     tolerated as no paint.
    /// </returns>
    /// <exception cref="InvalidDataException">Thrown when the <c>href</c> chain that supplies the stops is a cycle.</exception>
    /// <remarks>
    ///     As in the element renderer, the units, the transform, the spread method, and the coordinates are read from the
    ///     referenced gradient alone; only the stops are inherited through the template chain.
    /// </remarks>
    private static Gradient? BuildGradient(
        SvgGradient gradient,
        float alpha,
        Path localPath,
        Matrix3x2 elementTransform,
        Context context,
        ModelState state)
    {
        var stops = ApplyAlphaToStops([.. ResolveGradientStops(gradient, context)], alpha);
        if (stops.Count == 0)
        {
            return null;
        }

        var isUserSpace = gradient.Units == SvgUnits.UserSpaceOnUse;
        var bboxMap = isUserSpace ? Matrix3x2.Identity : ComputeObjectBoundingBoxMap(localPath.GetBounds());
        var transform = (gradient.GradientTransform ?? Matrix3x2.Identity) * bboxMap * elementTransform;

        // A non-finite composed transform cannot position the stops: no paint, never a constructor failure
        if (!IsFiniteTransform(transform))
        {
            return null;
        }

        var spread = gradient.Spread switch
        {
            SvgSpread.Reflect => GradientSpread.Reflect,
            SvgSpread.Repeat => GradientSpread.Repeat,
            _ => GradientSpread.Pad
        };

        return gradient switch
        {
            SvgLinearGradient linear => BuildLinear(linear, stops, spread, transform, state.Basis, isUserSpace),
            SvgRadialGradient radial => BuildRadial(radial, stops, spread, transform, state.Basis, isUserSpace),
            _ => null
        };
    }

    /// <summary>Builds a linear gradient; an omitted coordinate takes the specification's percentage default.</summary>
    /// <param name="gradient">The gradient element.</param>
    /// <param name="stops">The alpha-adjusted stops.</param>
    /// <param name="spread">The spread method.</param>
    /// <param name="transform">The gradient-to-pixel transform.</param>
    /// <param name="basis">The state supplying the length bases.</param>
    /// <param name="isUserSpace">Whether the gradient is in <c>userSpaceOnUse</c> units.</param>
    /// <returns>The gradient.</returns>
    private static LinearGradient BuildLinear(
        SvgLinearGradient gradient,
        IReadOnlyList<GradientStop> stops,
        GradientSpread spread,
        Matrix3x2 transform,
        RenderState basis,
        bool isUserSpace)
    {
        var start = new Vector2(
            Coordinate(gradient.X1, "x1", 0f, basis, isUserSpace),
            Coordinate(gradient.Y1, "y1", 0f, basis, isUserSpace));
        var end = new Vector2(
            Coordinate(gradient.X2, "x2", GetPaintServerDefault("x2", 1f, basis, isUserSpace), basis, isUserSpace),
            Coordinate(gradient.Y2, "y2", 0f, basis, isUserSpace));
        return new LinearGradient(start, end, stops, spread, transform);
    }

    /// <summary>Builds a radial gradient; the focal point defaults to the center and the focal radius to zero.</summary>
    /// <param name="gradient">The gradient element.</param>
    /// <param name="stops">The alpha-adjusted stops.</param>
    /// <param name="spread">The spread method.</param>
    /// <param name="transform">The gradient-to-pixel transform.</param>
    /// <param name="basis">The state supplying the length bases.</param>
    /// <param name="isUserSpace">Whether the gradient is in <c>userSpaceOnUse</c> units.</param>
    /// <returns>The gradient.</returns>
    private static RadialGradient BuildRadial(
        SvgRadialGradient gradient,
        IReadOnlyList<GradientStop> stops,
        GradientSpread spread,
        Matrix3x2 transform,
        RenderState basis,
        bool isUserSpace)
    {
        var cx = Coordinate(gradient.Cx, "cx", GetPaintServerDefault("cx", 0.5f, basis, isUserSpace), basis, isUserSpace);
        var cy = Coordinate(gradient.Cy, "cy", GetPaintServerDefault("cy", 0.5f, basis, isUserSpace), basis, isUserSpace);
        var r = Radius(gradient.R, "r", GetPaintServerDefault("r", 0.5f, basis, isUserSpace), basis, isUserSpace);
        var fx = Coordinate(gradient.Fx, "fx", cx, basis, isUserSpace);
        var fy = Coordinate(gradient.Fy, "fy", cy, basis, isUserSpace);
        var fr = Radius(gradient.Fr, "fr", 0f, basis, isUserSpace);
        return new RadialGradient(new Vector2(fx, fy), fr, new Vector2(cx, cy), r, stops, spread, transform);
    }

    /// <summary>Resolves one paint-server coordinate, tolerantly falling back for an absent or unusable value.</summary>
    /// <param name="length">The specified length, or <see langword="null"/>.</param>
    /// <param name="name">The attribute name, which selects the percentage axis.</param>
    /// <param name="fallback">The value used when the coordinate is absent or does not resolve.</param>
    /// <param name="basis">The state supplying the length bases.</param>
    /// <param name="isUserSpace">Whether the paint server is in <c>userSpaceOnUse</c> units.</param>
    /// <returns>The resolved coordinate.</returns>
    private static float Coordinate(SvgLength? length, string name, float fallback, RenderState basis, bool isUserSpace) =>
        length is { } value &&
        TryResolveSvgLength(value, basis, GetPaintServerAxis(name, isUserSpace), out var resolved, out _, enforceMagnitude: false)
            ? resolved
            : fallback;

    /// <summary>Resolves a gradient radius, which must not be negative.</summary>
    /// <param name="length">The specified length, or <see langword="null"/>.</param>
    /// <param name="name">The attribute name.</param>
    /// <param name="fallback">The value used when the radius is absent, unusable, or negative.</param>
    /// <param name="basis">The state supplying the length bases.</param>
    /// <param name="isUserSpace">Whether the gradient is in <c>userSpaceOnUse</c> units.</param>
    /// <returns>The non-negative radius.</returns>
    private static float Radius(SvgLength? length, string name, float fallback, RenderState basis, bool isUserSpace)
    {
        var value = Coordinate(length, name, fallback, basis, isUserSpace);
        return value >= 0f ? value : fallback;
    }

    /// <summary>
    ///     Resolves a gradient's effective stops: its own when it has any, otherwise those of the first gradient along
    ///     its template chain that has some. The result is cached per gradient.
    /// </summary>
    /// <param name="start">The gradient that was referenced.</param>
    /// <param name="context">The render context holding the cache and the id index.</param>
    /// <returns>The stops, or an empty list when the chain ends without any.</returns>
    /// <exception cref="InvalidDataException">Thrown when the chain revisits a gradient.</exception>
    private static IReadOnlyList<GradientStop> ResolveGradientStops(SvgGradient start, Context context)
    {
        if (context.GradientStops.TryGetValue(start, out var cached))
        {
            return cached;
        }

        var visited = new HashSet<SvgGradient>(ReferenceEqualityComparer.Instance);
        var current = start;
        while (visited.Add(current))
        {
            // Stops reached through href are children of the referenced gradient, the host of the shadow tree (SVG 2,
            // Paint Servers 14.1.1), so they inherit from it and not from the gradient they are written in
            var stops = ParseStops(current, start, context.Document);
            if (stops.Count > 0 || current.Template is not { } template || context.Document.Resolve(template) is not { } next)
            {
                // The terminal empty case is cached too, so a chain without stops is not walked again
                context.GradientStops[start] = stops;
                return stops;
            }

            current = next;
        }

        throw new InvalidDataException("The gradient's href chain contains a cycle.");
    }

    /// <summary>Turns the stops of one gradient into drawable stops with normalized offsets.</summary>
    /// <param name="gradient">The gradient.</param>
    /// <param name="host">The gradient that was referenced, the parent every stop is an instance under.</param>
    /// <param name="document">The document, which resolves <c>currentColor</c> and <c>inherit</c> for a stop from its place in it.</param>
    /// <returns>
    ///     The stops in document order, each offset clamped to 0 to 1 and forced to be at least the previous one, as the
    ///     specification requires.
    /// </returns>
    private static List<GradientStop> ParseStops(SvgGradient gradient, SvgGradient host, SvgDocument document)
    {
        var stops = new List<GradientStop>(gradient.Stops.Count);
        var previousOffset = 0f;
        foreach (var stop in gradient.Stops)
        {
            var offset = Math.Max(previousOffset, Math.Clamp(stop.Offset, 0f, 1f));
            previousOffset = offset;

            // stop-color defaults to black (and may be currentColor, the color of the stop) and stop-opacity to opaque
            var color = ResolveColorProperty(document, stop, style => style.StopColor, new Rgba32(0, 0, 0, 255), host);
            var opacity = stop.Style.StopOpacity.Kind == SvgValueKind.Value ? stop.Style.StopOpacity.Value : 1f;
            stops.Add(new GradientStop(offset, ApplyAlpha(color, opacity)));
        }

        return stops;
    }
}
