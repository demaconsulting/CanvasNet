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
    ///     Checks whether every component of <paramref name="transform"/> is a finite value.
    /// </summary>
    /// <param name="transform">The composed transform to check.</param>
    /// <returns>
    ///     <see langword="true"/> if all six components (<see cref="Matrix3x2.M11"/>,
    ///     <see cref="Matrix3x2.M12"/>, <see cref="Matrix3x2.M21"/>, <see cref="Matrix3x2.M22"/>,
    ///     <see cref="Matrix3x2.M31"/>, <see cref="Matrix3x2.M32"/>) are finite;
    ///     <see langword="false"/> if any is <c>NaN</c> or an infinity.
    /// </returns>
    /// <remarks>
    ///     Every individual transform-function literal parsed by <c>ParseTransformList</c>
    ///     is already validated finite on its own (via <c>TryReadNumber</c>), but composing
    ///     several individually-finite transforms across nested elements (each cross-element
    ///     product, not any single function's own arguments) can still overflow to a non-finite
    ///     result - this helper lets each composition call site re-validate its own product before
    ///     letting it reach a <see cref="Drawing"/>-namespace constructor's own finiteness check,
    ///     which throws an uncaught <see cref="ArgumentOutOfRangeException"/> rather than this
    ///     codec's documented <see cref="InvalidDataException"/> contract.
    /// </remarks>
    internal static bool IsFiniteTransform(Matrix3x2 transform) =>
        float.IsFinite(transform.M11) && float.IsFinite(transform.M12) &&
        float.IsFinite(transform.M21) && float.IsFinite(transform.M22) &&
        float.IsFinite(transform.M31) && float.IsFinite(transform.M32);

    /// <summary>Converts an angle in degrees to radians.</summary>
    /// <param name="degrees">The angle, in degrees.</param>
    /// <returns>The angle, in radians.</returns>
    private static float DegreesToRadians(float degrees) => degrees * (MathF.PI / 180f);

    /// <summary>
    ///     Builds a rectangle's outline, including optional rounded corners, from already resolved values - the geometry
    ///     used by the model renderer.
    /// </summary>
    /// <param name="x">The left edge, in user units.</param>
    /// <param name="y">The top edge, in user units.</param>
    /// <param name="width">The width; the path is empty when it is not positive.</param>
    /// <param name="height">The height; the path is empty when it is not positive.</param>
    /// <param name="rx">The <c>rx</c> corner radius, or <see cref="float.NaN"/> when unspecified (<c>auto</c>).</param>
    /// <param name="ry">The <c>ry</c> corner radius, or <see cref="float.NaN"/> when unspecified (<c>auto</c>).</param>
    /// <returns>The local-space path; see the element overload for the empty cases.</returns>
    internal static Path BuildRectPathFromValues(float x, float y, float width, float height, float rx, float ry)
    {
        var builder = new PathBuilder();
        if (width <= 0f || height <= 0f)
        {
            return builder.Build();
        }

        (rx, ry) = ResolveRectRadii(rx, ry, width, height);

        if (rx <= 0f || ry <= 0f)
        {
            AppendRectOutline(builder, x, y, width, height);
        }
        else
        {
            try
            {
                AppendRoundedRectOutline(builder, x, y, width, height, rx, ry);
            }
            catch (OverflowException)
            {
                // Tolerant skip: see the element overload's remarks
                return new PathBuilder().Build();
            }
        }

        return builder.Build();
    }

    /// <summary>Appends a sharp-cornered rectangle's outline to <paramref name="builder"/>.</summary>
    /// <param name="builder">The path builder to append to.</param>
    /// <param name="x">The rectangle's left edge.</param>
    /// <param name="y">The rectangle's top edge.</param>
    /// <param name="width">The rectangle's width.</param>
    /// <param name="height">The rectangle's height.</param>
    internal static void AppendRectOutline(PathBuilder builder, float x, float y, float width, float height)
    {
        builder.MoveTo(new Vector2(x, y));
        builder.LineTo(new Vector2(x + width, y));
        builder.LineTo(new Vector2(x + width, y + height));
        builder.LineTo(new Vector2(x, y + height));
        builder.Close();
    }

    /// <summary>Appends a rounded-corner rectangle's outline to <paramref name="builder"/>.</summary>
    /// <param name="builder">The path builder to append to.</param>
    /// <param name="x">The rectangle's left edge.</param>
    /// <param name="y">The rectangle's top edge.</param>
    /// <param name="width">The rectangle's width.</param>
    /// <param name="height">The rectangle's height.</param>
    /// <param name="rx">The corner radius along x, already clamped to at most half the width.</param>
    /// <param name="ry">The corner radius along y, already clamped to at most half the height.</param>
    private static void AppendRoundedRectOutline(
        PathBuilder builder,
        float x,
        float y,
        float width,
        float height,
        float rx,
        float ry)
    {
        var radius = new Vector2(rx, ry);

        // Each straight edge runs between the points where its adjacent corner arcs begin/end;
        // each arc then sweeps clockwise (sweep=true) from the end of one edge to the start of
        // the next, per the SVG 2 rect geometry rules
        var topEdgeEnd = new Vector2(x + width - rx, y);
        var rightEdgeStart = new Vector2(x + width, y + ry);
        var rightEdgeEnd = new Vector2(x + width, y + height - ry);
        var bottomEdgeStart = new Vector2(x + width - rx, y + height);
        var bottomEdgeEnd = new Vector2(x + rx, y + height);
        var leftEdgeStart = new Vector2(x, y + height - ry);
        var leftEdgeEnd = new Vector2(x, y + ry);
        var topEdgeStart = new Vector2(x + rx, y);

        builder.MoveTo(topEdgeStart);
        builder.LineTo(topEdgeEnd);
        AppendArcTo(builder, topEdgeEnd, radius, rightEdgeStart);
        builder.LineTo(rightEdgeEnd);
        AppendArcTo(builder, rightEdgeEnd, radius, bottomEdgeStart);
        builder.LineTo(bottomEdgeEnd);
        AppendArcTo(builder, bottomEdgeEnd, radius, leftEdgeStart);
        builder.LineTo(leftEdgeEnd);
        AppendArcTo(builder, leftEdgeEnd, radius, topEdgeStart);
        builder.Close();
    }

    /// <summary>
    ///     Resolves a <c>rect</c> element's effective corner radii from its (possibly absent)
    ///     <c>rx</c>/<c>ry</c> attributes, per the SVG rule that either one alone implies an equal
    ///     value for the other, then clamps both to at most half the rectangle's corresponding
    ///     side length.
    /// </summary>
    /// <param name="rx">The parsed <c>rx</c> attribute, or <see cref="float.NaN"/> if absent.</param>
    /// <param name="ry">The parsed <c>ry</c> attribute, or <see cref="float.NaN"/> if absent.</param>
    /// <param name="width">The rectangle's width.</param>
    /// <param name="height">The rectangle's height.</param>
    /// <returns>The resolved, clamped <c>(rx, ry)</c> pair; both zero if neither was specified/valid.</returns>
    private static (float Rx, float Ry) ResolveRectRadii(float rx, float ry, float width, float height)
    {
        if (float.IsNaN(rx) && float.IsNaN(ry))
        {
            return (0f, 0f);
        }

        if (float.IsNaN(rx))
        {
            rx = ry;
        }
        else if (float.IsNaN(ry))
        {
            ry = rx;
        }

        if (rx < 0f || ry < 0f)
        {
            return (0f, 0f);
        }

        return (Math.Min(rx, width / 2f), Math.Min(ry, height / 2f));
    }

    /// <summary>
    ///     Builds an ellipse's outline from four quarter-arcs, from already resolved values - the geometry used by the
    ///     model renderer.
    /// </summary>
    /// <param name="cx">The center x, in user units.</param>
    /// <param name="cy">The center y, in user units.</param>
    /// <param name="radius">The x and y radii; the path is empty when either is not positive.</param>
    /// <returns>The local-space path; see the element overload for the empty cases.</returns>
    internal static Path BuildEllipsePathFromValues(float cx, float cy, Vector2 radius)
    {
        var builder = new PathBuilder();
        if (radius.X <= 0f || radius.Y <= 0f)
        {
            return builder.Build();
        }

        var right = new Vector2(cx + radius.X, cy);
        var bottom = new Vector2(cx, cy + radius.Y);
        var left = new Vector2(cx - radius.X, cy);
        var top = new Vector2(cx, cy - radius.Y);

        try
        {
            builder.MoveTo(right);
            AppendArcTo(builder, right, radius, bottom);
            AppendArcTo(builder, bottom, radius, left);
            AppendArcTo(builder, left, radius, top);
            AppendArcTo(builder, top, radius, right);
            builder.Close();
        }
        catch (OverflowException)
        {
            // Tolerant skip: see BuildRectPath's remarks
            return new PathBuilder().Build();
        }

        return builder.Build();
    }

    /// <summary>Builds a two-point open path from already resolved end points, shared with the model renderer.</summary>
    /// <param name="start">The first point, in user units.</param>
    /// <param name="end">The second point, in user units.</param>
    /// <returns>The local-space path.</returns>
    internal static Path BuildLinePathFromValues(Vector2 start, Vector2 end)
    {
        var builder = new PathBuilder();
        builder.MoveTo(start);
        builder.LineTo(end);
        return builder.Build();
    }

    /// <summary>Builds a polyline or polygon path from already parsed points, shared with the model renderer.</summary>
    /// <param name="points">The points in document order.</param>
    /// <param name="closed"><see langword="true"/> for a polygon.</param>
    /// <returns>The local-space path, empty if fewer than two points are present.</returns>
    internal static Path BuildPolyPathFromPoints(IReadOnlyList<Vector2> points, bool closed)
    {
        var builder = new PathBuilder();
        if (points.Count < 2)
        {
            return builder.Build();
        }

        builder.MoveTo(points[0]);
        for (var i = 1; i < points.Count; i++)
        {
            builder.LineTo(points[i]);
        }

        if (closed)
        {
            builder.Close();
        }

        return builder.Build();
    }

    /// <summary>
    ///     Appends one arc segment (converted to cubic Beziers via <see cref="Geometry.SvgArcConverter"/>)
    ///     to <paramref name="builder"/>, using the fixed <c>rotation=0, largeArc=false, sweep=true</c>
    ///     parameters every quarter-arc built by this codec's own shape builders (rounded-rect
    ///     corners, circles, ellipses) needs.
    /// </summary>
    /// <param name="builder">The path builder to append to.</param>
    /// <param name="start">The arc's start point (must match the builder's current point).</param>
    /// <param name="radius">The arc's x/y radii.</param>
    /// <param name="end">The arc's end point.</param>
    private static void AppendArcTo(PathBuilder builder, Vector2 start, Vector2 radius, Vector2 end)
    {
        var segments = new List<(Vector2 Control1, Vector2 Control2, Vector2 End)>();
        SvgArcConverter.ToBeziers(start, radius, 0f, false, true, end, segments);
        foreach (var segment in segments)
        {
            builder.CubicBezierTo(
                RequireFiniteArcPoint(segment.Control1),
                RequireFiniteArcPoint(segment.Control2),
                RequireFiniteArcPoint(segment.End));
        }
    }

    /// <summary>
    ///     Validates that <paramref name="value"/>'s components are both finite, throwing
    ///     <see cref="OverflowException"/> otherwise - used by <see cref="AppendArcTo"/> to guard
    ///     <see cref="Geometry.SvgArcConverter"/>'s output against an extreme-but-individually-
    ///     finite radius/start/end combination whose internal rotation/trig arithmetic overflows
    ///     to a non-finite control point or endpoint. Mirrors
    ///     <c>PathDataParser.RequireFinite(Vector2)</c>'s identical tolerant-skip
    ///     convention - the same BCL <see cref="OverflowException"/> sentinel type, reused here
    ///     rather than a bespoke exception, so <c>BuildRectPath</c>/
    ///     <c>BuildEllipsePath</c>'s own narrowly-scoped catch clauses can identify it
    ///     without risking confusion with an actual arithmetic-overflow bug elsewhere.
    /// </summary>
    /// <param name="value">The point to validate.</param>
    /// <returns><paramref name="value"/> unchanged, when both components are finite.</returns>
    /// <exception cref="OverflowException">Thrown when either component of <paramref name="value"/> is not finite.</exception>
    private static Vector2 RequireFiniteArcPoint(Vector2 value)
    {
        if (!float.IsFinite(value.X) || !float.IsFinite(value.Y))
        {
            throw new OverflowException("Arc-to-Bezier conversion overflowed to a non-finite value.");
        }

        return value;
    }
}
