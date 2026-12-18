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
    ///     Determines whether every point of <paramref name="path"/> - each subpath's start point,
    ///     and every command's <c>EndPoint</c>/<c>Control1</c>/<c>Control2</c> where applicable -
    ///     is finite and within <see cref="MaxCoordinateMagnitude"/>.
    /// </summary>
    /// <param name="path">The already pixel-space-transformed path to check.</param>
    /// <returns>
    ///     <see langword="true"/> if every point in <paramref name="path"/> is finite and within
    ///     <see cref="MaxCoordinateMagnitude"/>; otherwise <see langword="false"/>.
    /// </returns>
    /// <remarks>
    ///     <paramref name="path"/> is expected to have already passed through
    ///     <see cref="Path.Transform"/>, so every <see cref="PathCommandType.ArcTo"/> command has
    ///     already been converted to cubic Bezier segments - this method therefore never needs to
    ///     handle <see cref="PathCommandType.ArcTo"/> itself.
    /// </remarks>
    internal static bool IsWithinCoordinateMagnitudeBudget(Path path)
    {
        return path.Subpaths.All(subpath =>
            IsFiniteAndWithinCoordinateMagnitude(subpath.Start) &&
            subpath.Commands.All(IsCommandWithinCoordinateMagnitudeBudget));
    }

    /// <summary>
    ///     Determines whether every control/end point of a single path command is finite and
    ///     within <see cref="MaxCoordinateMagnitude"/>.
    /// </summary>
    /// <param name="command">The command to check.</param>
    private static bool IsCommandWithinCoordinateMagnitudeBudget(PathCommand command) =>
        command.Type switch
        {
            PathCommandType.LineTo => IsFiniteAndWithinCoordinateMagnitude(command.EndPoint),
            PathCommandType.QuadraticBezierTo =>
                IsFiniteAndWithinCoordinateMagnitude(command.Control1)
                && IsFiniteAndWithinCoordinateMagnitude(command.EndPoint),
            PathCommandType.CubicBezierTo =>
                IsFiniteAndWithinCoordinateMagnitude(command.Control1)
                && IsFiniteAndWithinCoordinateMagnitude(command.Control2)
                && IsFiniteAndWithinCoordinateMagnitude(command.EndPoint),
            _ => true
        };

    /// <summary>
    ///     Determines whether a single point is finite and within <see cref="MaxCoordinateMagnitude"/>
    ///     in both components.
    /// </summary>
    /// <param name="point">The point to check.</param>
    private static bool IsFiniteAndWithinCoordinateMagnitude(Vector2 point) =>
        float.IsFinite(point.X) && float.IsFinite(point.Y)
        && MathF.Abs(point.X) <= MaxCoordinateMagnitude && MathF.Abs(point.Y) <= MaxCoordinateMagnitude;

    /// <summary>
    ///     Converts a pixel-space outline into the fillable outline of its stroke: scales the dash pattern, strokes with
    ///     <see cref="Drawing.PathStroker"/>, and re-checks the magnitude of the synthesized geometry.
    /// </summary>
    /// <param name="pixelPath">The shape's pixel-space outline.</param>
    /// <param name="strokeWidth">The effective pixel-space stroke width, already validated finite, positive, and in bounds.</param>
    /// <param name="cap">The line cap.</param>
    /// <param name="join">The line join.</param>
    /// <param name="miterLimit">The miter limit, finite and at least 1.</param>
    /// <param name="dashArray">The local-space dash array, or <see langword="null"/> for a solid stroke.</param>
    /// <param name="dashOffset">The local-space dash offset.</param>
    /// <param name="scale">The local-to-pixel scale of <see cref="EstimateUniformScale"/>.</param>
    /// <returns>The stroke outline, or <see langword="null"/> when it is tolerantly skipped for exceeding the magnitude bound.</returns>
    /// <remarks>
    ///     The scaled dasharray/dashoffset - not just their raw, already-finite parsed values - must be validated:
    ///     <paramref name="scale"/> can itself be extreme from a composed transform, overflowing an individually-finite
    ///     dash entry to a non-finite value that would reach <see cref="StrokeStyle"/>'s constructor and throw. A solid
    ///     stroke is the tolerant fallback, since the stroke geometry itself is valid. After stroking, an in-bound
    ///     width composed with an extreme miter limit and a spike vertex can synthesize a miter point far beyond
    ///     <see cref="MaxCoordinateMagnitude"/>, because the outliner only rejects a miter by its ratio to the width;
    ///     the actual outline is therefore re-checked, and the whole stroke is skipped on failure.
    /// </remarks>
    internal static Path? BuildStrokeOutline(
        Path pixelPath,
        float strokeWidth,
        LineCap cap,
        LineJoin join,
        float miterLimit,
        IReadOnlyList<float>? dashArray,
        float dashOffset,
        float scale)
    {
        var scaledDashArray = ScaleDashArray(dashArray, scale);
        var scaledDashOffset = dashOffset * scale;
        if (!float.IsFinite(scaledDashOffset) || (scaledDashArray?.Any(v => !float.IsFinite(v)) ?? false))
        {
            scaledDashArray = null;
            scaledDashOffset = 0f;
        }

        var style = new StrokeStyle(strokeWidth, cap, join, miterLimit, scaledDashArray, scaledDashOffset);
        var outline = PathStroker.Stroke(pixelPath, style);
        return IsWithinCoordinateMagnitudeBudget(outline) ? outline : null;
    }

    /// <summary>Fills <paramref name="path"/> with a resolved paint value, tolerating a <see langword="null"/> (no-op) paint.</summary>
    /// <param name="surface">The surface to fill into.</param>
    /// <param name="path">The pixel-space path to fill.</param>
    /// <param name="paint">The resolved paint: a boxed <see cref="Rgba32"/>, a <see cref="Gradient"/>, or <see langword="null"/>.</param>
    /// <param name="fillRule">The fill rule to apply.</param>
    internal static void FillWithPaint(Surface surface, Path path, object? paint, FillRule fillRule)
    {
        switch (paint)
        {
            case Rgba32 color:
                PathFiller.Fill(surface, path, color, fillRule);
                break;
            case Gradient gradient:
                PathFiller.Fill(surface, path, gradient, fillRule);
                break;
        }
    }

    /// <summary>
    ///     Estimates a single isotropic scale factor for <paramref name="transform"/>, used to map
    ///     a local-space stroke-width/dash-array into pixel space.
    /// </summary>
    /// <param name="transform">The transform to estimate.</param>
    /// <returns>The square root of the absolute value of the transform's linear determinant.</returns>
    /// <remarks>
    ///     A deliberate simplification: under a non-uniform-scale or skewed transform, a
    ///     mathematically correct stroke outline would need to be generated in local space (where
    ///     the stroke width is defined) and then transformed, rather than transformed first and
    ///     stroked with a single scalar width second. This codec always does the latter, matching
    ///     this class's "bake every transform into final pixel-space points" design - visually
    ///     reasonable for the common case of uniform-scale-only transforms, but not exact for
    ///     skewed or non-uniformly scaled ones.
    /// </remarks>
    internal static float EstimateUniformScale(Matrix3x2 transform) =>
        MathF.Sqrt(MathF.Abs((transform.M11 * transform.M22) - (transform.M12 * transform.M21)));

    /// <summary>
    ///     Scales a local-space <c>stroke-width</c> into its effective pixel-space width, shared by
    ///     <c>RenderStroke</c> (to size the actual stroke outline) and
    ///     <c>RenderMarkers</c> (to size a <c>markerUnits="strokeWidth"</c> marker, the SVG
    ///     default) - extracted so both call sites compute this one expression identically rather
    ///     than duplicating it, per this codebase's no-copy-paste coding standard.
    /// </summary>
    /// <param name="strokeWidth">The local-space <c>stroke-width</c> value.</param>
    /// <param name="uniformScale">
    ///     The isotropic scale factor estimated by <see cref="EstimateUniformScale"/> for the
    ///     accumulated transform in effect.
    /// </param>
    /// <returns>
    ///     The effective pixel-space stroke width. Can be non-finite, non-positive, or extremely
    ///     large if <paramref name="uniformScale"/> is itself extreme - each caller is responsible
    ///     for its own tolerant-skip validation of the result, matching <c>RenderStroke</c>'s
    ///     existing guard.
    /// </returns>
    internal static float EstimateEffectiveStrokeWidth(float strokeWidth, float uniformScale) =>
        strokeWidth * uniformScale;

    /// <summary>Scales every entry of a dash array by <paramref name="scale"/>.</summary>
    /// <param name="dashArray">The local-space dash array, or <see langword="null"/> for a solid stroke.</param>
    /// <param name="scale">The local-to-pixel-space scale factor.</param>
    /// <returns>The scaled dash array, or <see langword="null"/> if <paramref name="dashArray"/> is <see langword="null"/>.</returns>
    private static float[]? ScaleDashArray(IReadOnlyList<float>? dashArray, float scale) =>
        dashArray?.Select(value => value * scale).ToArray();
}
