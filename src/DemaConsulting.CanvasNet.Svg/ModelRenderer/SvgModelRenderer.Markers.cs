using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.CanvasNet.Svg.Model;
using static DemaConsulting.CanvasNet.Svg.ModelRenderer.SvgRenderSupport;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

// The markers of the model renderer. The vertices, the orientation angles, the placement transform, and the viewport clip
// are helpers of SvgRenderSupport; this file walks the marker content.
internal static partial class SvgModelRenderer
{
    /// <summary>
    ///     Renders the markers of a <c>line</c>, <c>polyline</c>, <c>polygon</c>, or <c>path</c>: one per vertex whose
    ///     <c>marker-start</c>, <c>marker-mid</c>, or <c>marker-end</c> names a <c>marker</c> element.
    /// </summary>
    /// <param name="localPath">The shape's local-space outline.</param>
    /// <param name="state">The shape's computed state, which supplies the three marker references and the local <c>stroke-width</c>.</param>
    /// <param name="transform">The shape's accumulated transform; every marker instance is transformed through it.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the budgets at the shape.</param>
    /// <remarks>Markers are drawn onto the surface of the context, as part of the painting of the shape: the effects of the shape wrap them.</remarks>
    private static void RenderMarkers(Path localPath, ModelState state, Matrix3x2 transform, Context context, Scope scope)
    {
        if (state.MarkerStart is null && state.MarkerMid is null && state.MarkerEnd is null)
        {
            return;
        }

        // A single vertex has no segment to orient a marker along
        var vertices = BuildMarkerVertices(localPath);
        if (vertices.Count < 2)
        {
            return;
        }

        for (var i = 0; i < vertices.Count; i++)
        {
            if (!TryGetVertexMarker(vertices, i, state, context, out var marker, out var isStartVertex))
            {
                continue;
            }

            var placement = new MarkerPlacement(vertices[i].Position, ComputeVertexAngleDegrees(vertices[i]), isStartVertex, state.StrokeWidth);
            RenderOneMarker(marker, placement, state, transform, context, scope);
        }
    }

    /// <summary>Resolves the <c>marker</c> that applies at one vertex: the start marker at the first, the end marker at the last.</summary>
    /// <param name="vertices">The whole vertex sequence of the shape.</param>
    /// <param name="index">The vertex index.</param>
    /// <param name="state">The shape's computed state.</param>
    /// <param name="context">The render context.</param>
    /// <param name="marker">The marker when this method returns <see langword="true"/>.</param>
    /// <param name="isStartVertex">Whether the vertex is the first of the shape.</param>
    /// <returns><see langword="true"/> when a marker applies at the vertex.</returns>
    private static bool TryGetVertexMarker(
        List<MarkerVertex> vertices,
        int index,
        ModelState state,
        Context context,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out SvgMarker? marker,
        out bool isStartVertex)
    {
        isStartVertex = index == 0;
        marker = null;
        SvgRef<SvgMarker>? reference;
        if (isStartVertex)
        {
            reference = state.MarkerStart;
        }
        else if (index == vertices.Count - 1)
        {
            reference = state.MarkerEnd;
        }
        else
        {
            reference = state.MarkerMid;
        }

        if (reference is not { } value)
        {
            return false;
        }

        marker = context.Document.Resolve(value);
        return marker != null;
    }

    /// <summary>Renders the content of one marker at one vertex.</summary>
    /// <param name="marker">The marker.</param>
    /// <param name="placement">The vertex, its angle, whether it is the first, and the local <c>stroke-width</c>.</param>
    /// <param name="viewportState">The shape's computed state, whose viewport and bases resolve the marker's own lengths.</param>
    /// <param name="shapeTransform">The shape's accumulated transform.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the budgets at the shape.</param>
    /// <exception cref="InvalidDataException">Thrown when the marker nesting is too deep or the marker content fails.</exception>
    /// <remarks>
    ///     A degenerate size, a scale that is not usable, or a transform that is not finite skips this one instance. The
    ///     content starts a fresh cascade from the marker element itself, never from the shape.
    /// </remarks>
    private static void RenderOneMarker(
        SvgMarker marker,
        MarkerPlacement placement,
        ModelState viewportState,
        Matrix3x2 shapeTransform,
        Context context,
        Scope scope)
    {
        if (scope.MarkerDepth >= MaxMarkerDepth)
        {
            throw new InvalidDataException("Exceeded the maximum <marker> reference nesting depth.");
        }

        if (!TryPlaceMarker(marker, placement, viewportState, shapeTransform, out var contentTransform, out var viewport))
        {
            return;
        }

        var markerState = StartMarkerContent(marker, viewportState, context);
        var childScope = scope.NestedMarker();
        if (!MarkerClipsToViewport(marker, context.Document) || MarkerContentFitsViewport(marker, markerState, viewport, context, childScope))
        {
            RenderChildrenDirect(marker.Children, markerState, contentTransform, context, childScope);
            return;
        }

        RenderMarkerClipped(marker, markerState, contentTransform, viewport, context, childScope);
    }

    /// <summary>
    ///     Starts the cascade of marker content: the initial values, the styles of the marker's own ancestors and the marker
    ///     itself on top, with the viewport of the shape.
    /// </summary>
    /// <param name="marker">The marker.</param>
    /// <param name="viewportState">The shape's computed state.</param>
    /// <param name="context">The render context.</param>
    /// <returns>The state of the marker content.</returns>
    private static ModelState StartMarkerContent(SvgMarker marker, ModelState viewportState, Context context)
    {
        var markerState = ApplyStyle(ContentState(viewportState, marker, context, includeOwner: false), marker);

        // A marker establishes no viewport of its own: percentages inside it still resolve against the shape's. Its content
        // is part of the painting of the shape, so any opacity of the shape that is not applied by a layer yet applies to it
        return markerState with
        {
            Opacity = viewportState.Opacity * markerState.Opacity,
            Basis = markerState.Basis with
            {
                ViewportWidth = viewportState.Basis.ViewportWidth,
                ViewportHeight = viewportState.Basis.ViewportHeight
            }
        };
    }

    /// <summary>
    ///     Tells whether a marker clips its content to its viewport: <c>overflow</c> is <c>hidden</c> by default for a marker
    ///     (the user-agent style sheet), and only <c>visible</c> and <c>auto</c> leave the content unclipped.
    /// </summary>
    /// <param name="marker">The marker, or the symbol whose instance is clipped to its viewport the same way.</param>
    /// <param name="document">The document, which holds the element's ancestors.</param>
    /// <returns><see langword="true"/> when the content is clipped.</returns>
    /// <remarks>
    ///     <c>initial</c> gives <c>visible</c>, and <c>inherit</c> takes the computed value of the DOM parent (<c>visible</c>
    ///     above the root), which for a parent that sets nothing is its user-agent value: <c>hidden</c> for a marker, a
    ///     pattern, a symbol, an image, and a nested <c>svg</c> (SVG 2, user-agent style sheet), otherwise <c>visible</c>.
    /// </remarks>
    private static bool MarkerClipsToViewport(SvgElement marker, SvgDocument document)
    {
        SvgNode? current = marker;
        while (current is not null)
        {
            var overflow = current is SvgElement element ? element.Style.Overflow : default;
            switch (overflow.Kind)
            {
                case SvgValueKind.Value:
                    return overflow.Value is not (SvgOverflow.Visible or SvgOverflow.Auto);
                case SvgValueKind.Initial:
                    return false;
                case SvgValueKind.Inherit:
                    current = document.ParentOf(current);
                    break;
                default:
                    return current is SvgMarker or SvgPattern or SvgSymbol or SvgImage or SvgNestedSvg;
            }
        }

        // inherit on the root takes the initial value
        return false;
    }

    /// <summary>
    ///     Computes the content transform and the viewport of one marker instance from the typed marker, sharing the placement
    ///     math with the former element renderer.
    /// </summary>
    /// <param name="marker">The marker.</param>
    /// <param name="placement">The vertex placement.</param>
    /// <param name="viewportState">The shape's computed state, which resolves the marker's lengths.</param>
    /// <param name="shapeTransform">The shape's accumulated transform.</param>
    /// <param name="contentTransform">The transform from marker content space into the shape's frame.</param>
    /// <param name="viewport">The viewport that <c>overflow</c> clips to.</param>
    /// <returns><see langword="false"/> when the instance is skipped.</returns>
    /// <exception cref="InvalidDataException">Thrown when a length of the marker is not valid.</exception>
    private static bool TryPlaceMarker(
        SvgMarker marker,
        MarkerPlacement placement,
        ModelState viewportState,
        Matrix3x2 shapeTransform,
        out Matrix3x2 contentTransform,
        out MarkerViewport viewport)
    {
        contentTransform = Matrix3x2.Identity;
        viewport = default;
        var basis = viewportState.Basis;

        var markerWidth = ResolveOptional(marker.MarkerWidth, "markerWidth", basis, PercentageAxis.Horizontal) ?? 3f;
        var markerHeight = ResolveOptional(marker.MarkerHeight, "markerHeight", basis, PercentageAxis.Vertical) ?? 3f;
        if (!float.IsFinite(markerWidth) || !float.IsFinite(markerHeight) || markerWidth <= 0f || markerHeight <= 0f)
        {
            return false;
        }

        var reference = new Vector2(
            ResolveStrict(marker.RefX, "refX", basis, PercentageAxis.Horizontal),
            ResolveStrict(marker.RefY, "refY", basis, PercentageAxis.Vertical));

        var unitsScale = marker.MarkerUnits == SvgMarkerUnits.UserSpaceOnUse ? 1f : placement.LocalStrokeWidth;
        if (!float.IsFinite(unitsScale) || unitsScale <= 0f || unitsScale > MaxCoordinateMagnitude)
        {
            return false;
        }

        // An absent orient is the fixed angle 0, not the tangent; only the keywords follow the vertex. A fixed angle is in
        // degrees whatever unit it was written with (SVG 2, 11.6.2: <angle> accepts deg, grad, rad, and turn)
        var angleDegrees = marker.Orient switch
        {
            { Kind: SvgOrientKind.Auto } => placement.AngleDegrees,
            { Kind: SvgOrientKind.AutoStartReverse } => placement.IsStartVertex ? placement.AngleDegrees + 180f : placement.AngleDegrees,
            { } fixedAngle => fixedAngle.Degrees,
            _ => 0f
        };

        var viewBox = marker.ViewBox is { } box
            ? (new Vector2(box.X, box.Y), new Vector2(box.Width, box.Height))
            : ((Vector2 Origin, Vector2 Size)?)null;
        return TryComputeMarkerInstanceTransform(
            markerWidth,
            markerHeight,
            reference,
            unitsScale,
            angleDegrees,
            viewBox,
            marker.AspectRatio is { } ratio ? ToCodecAspectRatio(ratio) : null,
            placement.Position,
            shapeTransform,
            out contentTransform,
            out viewport);
    }

    /// <summary>
    ///     Tells whether the painted content of a marker lies inside its viewport, so that clipping would change nothing. The
    ///     bounds are measured once per marker and viewport size and cached on the render context.
    /// </summary>
    /// <param name="marker">The marker.</param>
    /// <param name="markerState">The state of the marker content.</param>
    /// <param name="viewport">The marker instance's viewport.</param>
    /// <param name="context">The render context.</param>
    /// <param name="childScope">The scope the marker content is visited with.</param>
    /// <returns><see langword="true"/> when nothing paints outside the viewport.</returns>
    private static bool MarkerContentFitsViewport(SvgMarker marker, ModelState markerState, MarkerViewport viewport, Context context, Scope childScope)
    {
        var key = (marker, markerState.Basis.ViewportWidth, markerState.Basis.ViewportHeight);
        if (!context.MarkerContentBounds.TryGetValue(key, out var bounds))
        {
            bounds = ComputeChildrenLocalBounds(marker.Children, markerState, context, childScope).Painted;
            context.MarkerContentBounds[key] = bounds;
        }

        return MarkerBoundsFitViewport(bounds, viewport);
    }

    /// <summary>
    ///     Renders marker content clipped to its viewport: into an offscreen layer that covers the viewport on the surface,
    ///     multiplied by the antialiased coverage of the viewport rectangle, then composited onto the surface.
    /// </summary>
    /// <param name="marker">The marker.</param>
    /// <param name="markerState">The state of the marker content.</param>
    /// <param name="contentTransform">The transform of the marker content into the surface.</param>
    /// <param name="viewport">The marker instance's viewport.</param>
    /// <param name="context">The render context.</param>
    /// <param name="childScope">The scope the marker content is rendered with.</param>
    /// <remarks>
    ///     When the viewport cannot be represented or the shared effects budget is exhausted the content is drawn
    ///     unclipped; a viewport entirely off the surface draws nothing.
    /// </remarks>
    private static void RenderMarkerClipped(
        SvgMarker marker,
        ModelState markerState,
        Matrix3x2 contentTransform,
        MarkerViewport viewport,
        Context context,
        Scope childScope)
    {
        var canvas = context.Surface;
        var plan = PlanMarkerClip(canvas, viewport, context.FilterBudget);
        switch (plan.Kind)
        {
            case MarkerClipKind.Direct:
                RenderChildrenDirect(marker.Children, markerState, contentTransform, context, childScope);
                return;
            case MarkerClipKind.Nothing:
                return;
        }

        var content = AllocateMarkerLayer(plan, context.FilterBudget);
        RenderChildrenDirect(marker.Children, markerState, contentTransform * plan.ToBuffer, context.WithSurface(content), childScope);
        FinishClippedMarker(content, plan, viewport, canvas, context.FilterBudget);
    }

    /// <summary>
    ///     Computes the bounds of one marker instance's content at one vertex: the bounds-only counterpart of
    ///     <see cref="RenderOneMarker"/>, with the same placement and the same nesting guard.
    /// </summary>
    /// <param name="marker">The marker.</param>
    /// <param name="placement">The vertex placement.</param>
    /// <param name="viewportState">The shape's computed state.</param>
    /// <param name="shapeTransform">The shape's accumulated transform into the caller's frame.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the budgets at the shape.</param>
    /// <param name="totalElements">The scratch count of visited nodes.</param>
    /// <returns>The painted bounds in the caller's frame, or <see langword="null"/> when the instance is skipped or paints nothing.</returns>
    /// <exception cref="InvalidDataException">Thrown when the marker nesting is too deep.</exception>
    private static Rect? ComputeOneMarkerLocalBounds(
        SvgMarker marker,
        MarkerPlacement placement,
        ModelState viewportState,
        Matrix3x2 shapeTransform,
        Context context,
        Scope scope,
        ref int totalElements)
    {
        if (scope.MarkerDepth >= MaxMarkerDepth)
        {
            throw new InvalidDataException("Exceeded the maximum <marker> reference nesting depth.");
        }

        if (!TryPlaceMarker(marker, placement, viewportState, shapeTransform, out var contentTransform, out _))
        {
            return null;
        }

        var markerState = StartMarkerContent(marker, viewportState, context);
        var childScope = scope.NestedMarker();
        var bounds = Rect.Empty;
        foreach (var child in marker.Children)
        {
            // Marker content sizes a buffer, so its painted box is what counts
            var childBounds = ComputeSubtreeLocalBounds(child, markerState, contentTransform, context, childScope, ref totalElements);
            if (childBounds != null)
            {
                bounds = bounds.Union(childBounds.Value.Painted);
            }
        }

        return bounds.IsEmpty ? null : bounds;
    }

    /// <summary>
    ///     Computes the union of the bounds of every marker instance a shape places: the bounds-only counterpart of
    ///     <see cref="RenderMarkers"/>, which lets a group's offscreen buffer be sized to hold marker pixels that extend
    ///     beyond the shape.
    /// </summary>
    /// <param name="localPath">The shape's local-space outline.</param>
    /// <param name="state">The shape's computed state.</param>
    /// <param name="transform">The shape's accumulated transform into the caller's frame.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the budgets at the shape.</param>
    /// <param name="totalElements">The scratch count of visited nodes.</param>
    /// <returns>The union, or <see langword="null"/> when no marker is placed or none paints.</returns>
    private static Rect? ComputeMarkerContentLocalBounds(
        Path localPath,
        ModelState state,
        Matrix3x2 transform,
        Context context,
        Scope scope,
        ref int totalElements)
    {
        if (state.MarkerStart is null && state.MarkerMid is null && state.MarkerEnd is null)
        {
            return null;
        }

        var vertices = BuildMarkerVertices(localPath);
        if (vertices.Count < 2)
        {
            return null;
        }

        var bounds = Rect.Empty;
        for (var i = 0; i < vertices.Count; i++)
        {
            if (!TryGetVertexMarker(vertices, i, state, context, out var marker, out var isStartVertex))
            {
                continue;
            }

            var placement = new MarkerPlacement(vertices[i].Position, ComputeVertexAngleDegrees(vertices[i]), isStartVertex, state.StrokeWidth);
            var markerBounds = ComputeOneMarkerLocalBounds(marker, placement, state, transform, context, scope, ref totalElements);
            if (markerBounds != null)
            {
                bounds = bounds.Union(markerBounds.Value);
            }
        }

        return bounds.IsEmpty ? null : bounds;
    }
}
