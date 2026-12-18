using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.CanvasNet.Svg.Model;
using static DemaConsulting.CanvasNet.Svg.ModelRenderer.SvgRenderSupport;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

internal static partial class SvgModelRenderer
{
    /// <summary>Builds the outline of a basic shape or path and paints it.</summary>
    /// <param name="shape">The shape node.</param>
    /// <param name="state">The shape's computed state.</param>
    /// <param name="transform">The shape's composed transform.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the geometry budget.</param>
    /// <exception cref="InvalidDataException">Thrown when a geometry value is invalid or the geometry budget is exceeded.</exception>
    private static void RenderShapeNode(SvgShape shape, ModelState state, Matrix3x2 transform, Context context, Scope scope)
    {
        // The outline is built, and so validated and charged, whether or not the shape is painted: a hidden shape keeps its
        // place in the layout (CSS 2.1, 11.2)
        var path = BuildShapePath(shape, state, scope);

        // A hidden shape paints no fill, no stroke, and no markers (the viewers do the same: the markers are part of the
        // element's own painting), and a descendant that says visible is a different element
        if (!state.Visible)
        {
            return;
        }

        // Only these shapes have vertices to place markers on or to take for an arrowhead; their markers are painted with
        // them, inside the same effects
        var isMarkerShape = shape is SvgLine or SvgPolyline or SvgPolygon or SvgPath;
        RenderShapeWithEffects(shape, path, state, transform, context, scope, placesMarkers: isMarkerShape);
        if (!isMarkerShape)
        {
            return;
        }

        // Hand-drawn arrowheads are reported for shapes painted directly by the document, never through a use or as
        // marker content
        if (context.Hints is { } hints && scope.UseDepth == 0 && scope.MarkerDepth == 0)
        {
            CollectHint(hints, shape, path, state, transform, context, scope);
        }
    }

    /// <summary>
    ///     Paints the fill, the stroke, and the markers of a shape in the order of its <c>paint-order</c> (SVG 2, Painting),
    ///     all onto the surface of the context: the effects of the element wrap this whole painting.
    /// </summary>
    /// <param name="path">The shape's local-space outline.</param>
    /// <param name="state">The shape's computed state, whose <c>paint-order</c> decides the order.</param>
    /// <param name="transform">The shape's composed transform.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the budgets.</param>
    private static void RenderShapeAndMarkers(Path path, ModelState state, Matrix3x2 transform, Context context, Scope scope)
    {
        var parts = state.PaintOrder switch
        {
            SvgPaintOrder.FillMarkersStroke => new[] { PaintPart.Fill, PaintPart.Markers, PaintPart.Stroke },
            SvgPaintOrder.StrokeFillMarkers => new[] { PaintPart.Stroke, PaintPart.Fill, PaintPart.Markers },
            SvgPaintOrder.StrokeMarkersFill => new[] { PaintPart.Stroke, PaintPart.Markers, PaintPart.Fill },
            SvgPaintOrder.MarkersFillStroke => new[] { PaintPart.Markers, PaintPart.Fill, PaintPart.Stroke },
            SvgPaintOrder.MarkersStrokeFill => new[] { PaintPart.Markers, PaintPart.Stroke, PaintPart.Fill },
            _ => new[] { PaintPart.Fill, PaintPart.Stroke, PaintPart.Markers },
        };
        foreach (var part in parts)
        {
            if (part == PaintPart.Markers)
            {
                RenderMarkers(path, state, transform, context, scope);
            }
            else
            {
                RenderShape(path, state, transform, context, scope, parts: part);
            }
        }
    }

    /// <summary>The parts of the painting of a shape, which <c>paint-order</c> puts in order.</summary>
    private enum PaintPart
    {
        /// <summary>Both the fill and the stroke, in the order of <c>paint-order</c>.</summary>
        Both,

        /// <summary>The fill.</summary>
        Fill,

        /// <summary>The stroke.</summary>
        Stroke,

        /// <summary>The markers.</summary>
        Markers,
    }


    /// <summary>Builds the local-space outline of a shape from its typed geometry.</summary>
    /// <param name="shape">The shape node.</param>
    /// <param name="state">The computed state supplying the length bases.</param>
    /// <param name="scope">The shared geometry budget, charged for path commands and points.</param>
    /// <returns>The outline; empty when the shape has no area or length.</returns>
    /// <exception cref="InvalidDataException">Thrown when a geometry value is invalid or the geometry budget is exceeded.</exception>
    private static Path BuildShapePath(SvgShape shape, ModelState state, Scope scope)
    {
        var basis = state.Basis;
        switch (shape)
        {
            case SvgRect rect:
                return BuildRect(rect, basis);

            case SvgCircle circle:
                var r = ResolveStrict(circle.R, "r", basis, PercentageAxis.Diagonal);
                return BuildEllipsePathFromValues(
                    ResolveStrict(circle.Cx, "cx", basis, PercentageAxis.Horizontal),
                    ResolveStrict(circle.Cy, "cy", basis, PercentageAxis.Vertical),
                    new Vector2(r, r));

            case SvgEllipse ellipse:
                return BuildEllipsePathFromValues(
                    ResolveStrict(ellipse.Cx, "cx", basis, PercentageAxis.Horizontal),
                    ResolveStrict(ellipse.Cy, "cy", basis, PercentageAxis.Vertical),
                    new Vector2(
                        ResolveOptional(ellipse.Rx, "rx", basis, PercentageAxis.Horizontal) ?? 0f,
                        ResolveOptional(ellipse.Ry, "ry", basis, PercentageAxis.Vertical) ?? 0f));

            case SvgLine line:
                return BuildLinePathFromValues(
                    new Vector2(
                        ResolveStrict(line.X1, "x1", basis, PercentageAxis.Horizontal),
                        ResolveStrict(line.Y1, "y1", basis, PercentageAxis.Vertical)),
                    new Vector2(
                        ResolveStrict(line.X2, "x2", basis, PercentageAxis.Horizontal),
                        ResolveStrict(line.Y2, "y2", basis, PercentageAxis.Vertical)));

            case SvgPolyline polyline:
                scope.WorkBudget.Charge(polyline.Points.Count);
                return BuildPolyPathFromPoints(polyline.Points, closed: false);

            case SvgPolygon polygon:
                scope.WorkBudget.Charge(polygon.Points.Count);
                return BuildPolyPathFromPoints(polygon.Points, closed: true);

            case SvgPath pathElement:
                // The reader parsed the data once; every visit is charged what parsing it costs the former element renderer
                scope.WorkBudget.Charge(pathElement.D.Work);
                return pathElement.D.Path;

            default:
                return new PathBuilder().Build();
        }
    }

    /// <summary>Builds a <c>rect</c> outline, including rounded corners.</summary>
    /// <param name="rect">The rectangle.</param>
    /// <param name="basis">The state supplying the length bases.</param>
    /// <returns>The outline; empty when the width or the height is not positive.</returns>
    private static Path BuildRect(SvgRect rect, RenderState basis)
    {
        var x = ResolveStrict(rect.X, "x", basis, PercentageAxis.Horizontal);
        var y = ResolveStrict(rect.Y, "y", basis, PercentageAxis.Vertical);
        var width = ResolveStrict(rect.Width, "width", basis, PercentageAxis.Horizontal);
        var height = ResolveStrict(rect.Height, "height", basis, PercentageAxis.Vertical);

        // An empty rectangle returns before its radii are read, as in the former element renderer
        if (width <= 0f || height <= 0f)
        {
            return new PathBuilder().Build();
        }

        return BuildRectPathFromValues(
            x,
            y,
            width,
            height,
            ResolveOptional(rect.Rx, "rx", basis, PercentageAxis.Horizontal) ?? float.NaN,
            ResolveOptional(rect.Ry, "ry", basis, PercentageAxis.Vertical) ?? float.NaN);
    }

    /// <summary>Transforms an outline to pixel space once and paints its fill and its stroke.</summary>
    /// <param name="localPath">The outline in local user space; also the bounding box of a gradient.</param>
    /// <param name="state">The computed state supplying paint and stroke properties.</param>
    /// <param name="transform">The accumulated transform from local space to pixels.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the geometry budget, forwarded to the content of a pattern.</param>
    /// <param name="boxPath">
    ///     The outline whose bounding box a gradient or pattern is laid out on, or <see langword="null"/> for
    ///     <paramref name="localPath"/> itself; a run of a text uses the whole text.
    /// </param>
    /// <param name="parts">Which part of the painting to paint: both (in the order of <c>paint-order</c>), the fill, or the stroke.</param>
    private static void RenderShape(Path localPath, ModelState state, Matrix3x2 transform, Context context, Scope scope, Path? boxPath = null, PaintPart parts = PaintPart.Both)
    {
        // A hidden element paints nothing; a descendant (a tspan of a text) that says visible is painted by its own run
        if (!state.Visible || localPath.Subpaths.Count == 0)
        {
            return;
        }

        var pixelPath = localPath.Transform(transform);

        // Valid factors can multiply into geometry the rasterizer was never meant to see; skip only this shape
        if (!IsWithinCoordinateMagnitudeBudget(pixelPath))
        {
            return;
        }

        if (parts == PaintPart.Fill)
        {
            RenderFill(boxPath ?? localPath, pixelPath, state, transform, context, scope);
            return;
        }

        if (parts == PaintPart.Stroke)
        {
            RenderStroke(boxPath ?? localPath, pixelPath, state, transform, context, scope);
            return;
        }

        // paint-order (SVG 2, Painting): the fill goes first unless the stroke is listed before it
        if (state.PaintOrder is SvgPaintOrder.StrokeFillMarkers or SvgPaintOrder.StrokeMarkersFill or SvgPaintOrder.MarkersStrokeFill)
        {
            RenderStroke(boxPath ?? localPath, pixelPath, state, transform, context, scope);
            RenderFill(boxPath ?? localPath, pixelPath, state, transform, context, scope);
            return;
        }

        RenderFill(boxPath ?? localPath, pixelPath, state, transform, context, scope);
        RenderStroke(boxPath ?? localPath, pixelPath, state, transform, context, scope);
    }

    /// <summary>Fills a pixel-space outline per the <c>fill</c> paint of the state.</summary>
    /// <param name="localPath">The local-space outline; also the object bounding box of a gradient or a pattern.</param>
    /// <param name="pixelPath">The pixel-space outline.</param>
    /// <param name="state">The computed state.</param>
    /// <param name="transform">The accumulated transform from local space to pixels.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the geometry budget, forwarded to the content of a pattern.</param>
    /// <remarks>
    ///     A pattern in <c>objectBoundingBox</c> units on a box with no width or no height is ignored: the fallback color
    ///     after the reference is painted instead, or nothing.
    /// </remarks>
    private static void RenderFill(Path localPath, Path pixelPath, ModelState state, Matrix3x2 transform, Context context, Scope scope)
    {
        var alpha = state.FillOpacity * state.Opacity;
        var fill = ConcretePaint(state.Fill, state.Color);
        if (ResolvePatternServer(fill, context) is { } pattern)
        {
            if (IsObjectBoundingBoxServerOnEmptyBox(pattern, localPath, context))
            {
                FillWithPaint(context.Surface, pixelPath, ResolvePaintFallback(fill, alpha), state.FillRule);
                return;
            }

            RenderPatternFill(pattern, localPath, pixelPath, state.FillRule, alpha, transform, state, context, scope);
            return;
        }

        FillWithPaint(context.Surface, pixelPath, ResolvePaint(fill, alpha, localPath, transform, context, state), state.FillRule);
    }

    /// <summary>
    ///     Replaces <c>currentColor</c>, in a paint or in the fallback of a paint server reference, by the <c>color</c> of the
    ///     element being painted (CSS Color 4: the keyword is inherited and resolved where it is used).
    /// </summary>
    /// <param name="paint">The specified paint.</param>
    /// <param name="color">The element's computed <c>color</c>.</param>
    /// <returns>The paint with a solid color where it named <c>currentColor</c>.</returns>
    private static SvgPaint ConcretePaint(SvgPaint paint, Rgba32 color) => paint switch
    {
        SvgPaintCurrentColor => new SvgPaintColor(color),
        SvgPaintReference { Fallback: SvgPaintCurrentColor } reference => reference with { Fallback = new SvgPaintColor(color) },
        _ => paint
    };

    /// <summary>Strokes a pixel-space outline per the stroke properties of the state.</summary>
    /// <param name="localPath">The local-space outline, the bounding box of a gradient or a pattern.</param>
    /// <param name="pixelPath">The pixel-space outline.</param>
    /// <param name="state">The computed state.</param>
    /// <param name="transform">The accumulated transform, whose scale sizes the stroke.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the geometry budget, forwarded to the content of a pattern.</param>
    private static void RenderStroke(Path localPath, Path pixelPath, ModelState state, Matrix3x2 transform, Context context, Scope scope)
    {
        // A stroke that cannot be sized is tolerantly skipped, never a failure
        var scale = EstimateUniformScale(transform);
        var strokeWidth = EstimateEffectiveStrokeWidth(state.StrokeWidth, scale);
        if (!float.IsFinite(strokeWidth) || strokeWidth <= 0f || strokeWidth > MaxCoordinateMagnitude)
        {
            return;
        }

        // A pattern stroke is resolved before the paint, which would find nothing to draw for it
        var alpha = state.StrokeOpacity * state.Opacity;
        var stroke = ConcretePaint(state.Stroke, state.Color);
        var pattern = ResolvePatternServer(stroke, context);
        object? paint = null;
        if (pattern != null && IsObjectBoundingBoxServerOnEmptyBox(pattern, localPath, context))
        {
            // A box-relative pattern on a box with no extent (a horizontal or vertical line) is ignored; the stroke is
            // painted with the fallback color, if any
            pattern = null;
            paint = ResolvePaintFallback(stroke, alpha);
            if (paint == null)
            {
                return;
            }
        }
        else if (pattern == null)
        {
            paint = ResolvePaint(stroke, alpha, localPath, transform, context, state);
            if (paint == null)
            {
                return;
            }
        }

        var outline = BuildStrokeOutline(
            pixelPath,
            strokeWidth,
            state.StrokeLineCap,
            state.StrokeLineJoin,
            state.StrokeMiterLimit,
            state.StrokeDashArray,
            state.StrokeDashOffset,
            scale);
        if (outline == null)
        {
            return;
        }

        if (pattern != null)
        {
            RenderPatternFill(pattern, localPath, outline, FillRule.NonZero, alpha, transform, state, context, scope);
            return;
        }

        FillWithPaint(context.Surface, outline, paint, FillRule.NonZero);
    }

    /// <summary>Resolves a paint to the <c>pattern</c> it references.</summary>
    /// <param name="paint">The specified paint.</param>
    /// <param name="context">The render context.</param>
    /// <returns>The pattern, or <see langword="null"/> for any other paint or a reference that names no pattern.</returns>
    private static SvgPattern? ResolvePatternServer(SvgPaint paint, Context context) =>
        paint is SvgPaintReference reference ? context.Document.Resolve(reference.Server) as SvgPattern : null;

    /// <summary>Resolves the fallback color written after a paint server reference, for a paint that is a reference.</summary>
    /// <param name="paint">The specified paint.</param>
    /// <param name="alpha">The combined opacity multiplier.</param>
    /// <returns>The fallback color with its alpha scaled, or <see langword="null"/> for none.</returns>
    private static Rgba32? ResolvePaintFallback(SvgPaint paint, float alpha) =>
        paint is SvgPaintReference reference ? ResolveFallback(reference.Fallback, alpha) : null;

    /// <summary>Resolves a <c>fill</c> or <c>stroke</c> paint to something the rasterizer can fill with.</summary>
    /// <param name="paint">The specified paint.</param>
    /// <param name="alpha">The combined opacity multiplier folded into the paint's alpha.</param>
    /// <param name="localPath">The shape's local-space outline, the bounding box of a gradient.</param>
    /// <param name="transform">The accumulated transform, composed into a gradient's own.</param>
    /// <param name="context">The render context.</param>
    /// <param name="state">The computed state supplying the length bases of a gradient.</param>
    /// <returns>A boxed <see cref="Rgba32"/>, a <see cref="Gradient"/>, or <see langword="null"/> to paint nothing.</returns>
    /// <remarks>
    ///     A reference that names no paint server, or one that is ignored on a box with no width or no height, paints
    ///     its fallback color or nothing. A gradient without stops paints nothing even with a fallback. A pattern is not
    ///     resolved here: <c>RenderFill</c> and <c>RenderStroke</c> handle it before they ask for a paint, so a reference to
    ///     one paints nothing through this method.
    /// </remarks>
    private static object? ResolvePaint(SvgPaint paint, float alpha, Path localPath, Matrix3x2 transform, Context context, ModelState state)
    {
        switch (paint)
        {
            case SvgPaintColor color:
                return ApplyAlpha(color.Color, alpha);

            case SvgPaintReference reference:
                if (context.Document.Resolve(reference.Server) is not { } server || IsObjectBoundingBoxServerOnEmptyBox(server, localPath, context))
                {
                    return ResolveFallback(reference.Fallback, alpha);
                }

                return server is SvgGradient gradient ? BuildGradient(gradient, alpha, localPath, transform, context, state) : null;

            default:
                return null;
        }
    }

    /// <summary>Resolves the fallback color written after a paint server reference.</summary>
    /// <param name="fallback">The fallback paint, or <see langword="null"/>.</param>
    /// <param name="alpha">The combined opacity multiplier.</param>
    /// <returns>The fallback color with its alpha scaled, or <see langword="null"/> for none.</returns>
    private static Rgba32? ResolveFallback(SvgPaint? fallback, float alpha) =>
        fallback is SvgPaintColor color ? ApplyAlpha(color.Color, alpha) : null;

    /// <summary>
    ///     Tells whether a paint server must be ignored because it is laid out in <c>objectBoundingBox</c> units and the
    ///     shape's bounding box has no width or no height.
    /// </summary>
    /// <param name="server">The paint server.</param>
    /// <param name="localPath">The shape's local-space outline.</param>
    /// <param name="context">The render context, which resolves the attributes a paint server takes from its template.</param>
    /// <returns><see langword="true"/> when the box cannot map the unit square.</returns>
    private static bool IsObjectBoundingBoxServerOnEmptyBox(SvgPaintServer server, Path localPath, Context context)
    {
        // A box with extent on both axes can always be mapped, whatever the units
        var bounds = localPath.GetBounds();
        if (!bounds.IsEmpty && bounds.Width > 0f && bounds.Height > 0f)
        {
            return false;
        }

        return server switch
        {
            // objectBoundingBox is the default gradientUnits
            SvgGradient gradient => ResolveGradientAttributes(gradient, context).Units != SvgUnits.UserSpaceOnUse,

            // The tile uses the box by default; the content only when asked, and a viewBox overrides that
            SvgPattern pattern => IsPatternBoxRelative(ResolvePatternAttributes(pattern, context)),
            _ => false
        };
    }

    /// <summary>Tells whether the tile of a pattern, or its content when no <c>viewBox</c> overrides it, is in box units.</summary>
    /// <param name="pattern">The pattern with its attributes resolved.</param>
    /// <returns><see langword="true"/> when an empty bounding box cannot be mapped.</returns>
    private static bool IsPatternBoxRelative(SvgPattern pattern) =>
        pattern.Units != SvgUnits.UserSpaceOnUse
        || (pattern.ContentUnits == SvgUnits.ObjectBoundingBox && pattern.ViewBox is null);
}
