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

    // ================================================================================================
    // "marker" element handling
    // ================================================================================================

    /// <summary>
    ///     One vertex of a <c>line</c>/<c>polyline</c>/<c>polygon</c>/<c>path</c>'s local-space
    ///     outline eligible to receive a <c>marker-start</c>/<c>marker-mid</c>/<c>marker-end</c>
    ///     marker, together with the unit tangent direction(s) of the segment(s) meeting at it -
    ///     used to compute an <c>orient="auto"</c> marker's rotation angle (see
    ///     <see cref="ComputeVertexAngleDegrees"/>).
    /// </summary>
    /// <remarks>
    ///     Either tangent is <see langword="null"/> at an open subpath's first (no incoming
    ///     segment) or last (no outgoing segment) vertex, or when the adjacent segment itself
    ///     degenerates to a zero-length direction (for example a repeated coordinate) - see
    ///     <see cref="PathCommand.ComputeTangents"/>.
    /// </remarks>
    internal readonly struct MarkerVertex(Vector2 position, Vector2? incomingTangent, Vector2? outgoingTangent)
    {
        /// <summary>The vertex's position, in the shape's own local (untransformed) space.</summary>
        public Vector2 Position { get; } = position;

        /// <summary>The unit direction of the segment arriving at this vertex, or <see langword="null"/> if none.</summary>
        public Vector2? IncomingTangent { get; } = incomingTangent;

        /// <summary>The unit direction of the segment leaving this vertex, or <see langword="null"/> if none.</summary>
        public Vector2? OutgoingTangent { get; } = outgoingTangent;

        /// <summary>Returns a copy of this vertex with <see cref="OutgoingTangent"/> replaced.</summary>
        /// <param name="outgoingTangent">The new outgoing tangent.</param>
        public MarkerVertex WithOutgoingTangent(Vector2? outgoingTangent) => new(Position, IncomingTangent, outgoingTangent);

        /// <summary>Returns a copy of this vertex with <see cref="IncomingTangent"/> replaced.</summary>
        /// <param name="incomingTangent">The new incoming tangent.</param>
        public MarkerVertex WithIncomingTangent(Vector2? incomingTangent) => new(Position, incomingTangent, OutgoingTangent);
    }

    /// <summary>
    ///     One marker instance's placement at a shape vertex.
    /// </summary>
    /// <param name="Position">The vertex position, in the referencing shape's own local space.</param>
    /// <param name="AngleDegrees">The vertex's own computed tangent angle.</param>
    /// <param name="IsStartVertex">Whether this vertex is the shape's very first vertex.</param>
    /// <param name="LocalStrokeWidth">The shape's own <c>stroke-width</c>, in local user-space units.</param>
    internal readonly record struct MarkerPlacement(Vector2 Position, float AngleDegrees, bool IsStartVertex, float LocalStrokeWidth);

    /// <summary>
    ///     One marker instance's viewport: the <c>markerWidth</c> by <c>markerHeight</c> box its content
    ///     is clipped to when <c>overflow</c> is hidden.
    /// </summary>
    /// <param name="Width">The viewport width (<c>markerWidth</c>), in viewport units.</param>
    /// <param name="Height">The viewport height (<c>markerHeight</c>), in viewport units.</param>
    /// <param name="Fit">The transform from marker content space (the <c>viewBox</c> space) into viewport space.</param>
    /// <param name="ToShape">The transform from viewport space into the referencing shape's reference frame.</param>
    internal readonly record struct MarkerViewport(float Width, float Height, Matrix3x2 Fit, Matrix3x2 ToShape);

    /// <summary>
    ///     Builds the ordered, whole-shape list of marker-eligible vertices (and their tangents)
    ///     from a <c>line</c>/<c>polyline</c>/<c>polygon</c>/<c>path</c>'s already-built
    ///     local-space outline, for <c>RenderMarkers</c> to place markers along.
    /// </summary>
    /// <param name="localPath">
    ///     The shape's local-space outline, exactly as returned by <c>BuildLinePath</c>/
    ///     <c>BuildPolyPath</c>/<c>BuildPathDataPath</c> - reused directly, never
    ///     re-parsed from the shape's own raw attribute text.
    /// </param>
    /// <returns>
    ///     The vertices in whole-path document order: every subpath's start point, followed by
    ///     every one of its non-<c>Close</c> commands' end points, subpaths concatenated in the
    ///     order they appear in <paramref name="localPath"/>. A multi-subpath <c>path</c>'s
    ///     <c>marker-start</c>/<c>marker-end</c> therefore apply only to the very first/last
    ///     vertex of the whole path, not per-subpath - a deliberate, documented simplification
    ///     (matches at least one common browser's behavior; the SVG specification's own wording
    ///     on this point is not unambiguous across implementations) rather than a stricter
    ///     per-subpath interpretation. A <c>Close</c> command of a subpath with at least one real
    ///     segment is a real segment, as in SVG 2: it adds a closing vertex back at the subpath's
    ///     own <see cref="Subpath.Start"/>, so a closed subpath (and a <c>polygon</c>) has its
    ///     <c>marker-end</c> at its first point, not at its last explicit point. The closing
    ///     segment's tangent - computed identically to an equivalent
    ///     <see cref="PathCommandType.LineTo"/> back to <see cref="Subpath.Start"/>, or the first
    ///     segment's direction when it has zero length (as browsers draw it) - is the closing vertex's incoming tangent,
    ///     the last explicit vertex's outgoing tangent and the first vertex's incoming tangent; the
    ///     subpath's first segment is the closing vertex's outgoing tangent. An <c>orient="auto"</c>
    ///     marker at either end of a closed subpath therefore bisects the closing and the first
    ///     segment (SVG 2 "Painting", the direction at the start and end of a closed subpath).
    ///     A drawing command after closepath with no moveto starts a new subpath at the closed
    ///     subpath's start (see the path-data parser), and that new subpath shares the closing
    ///     vertex rather than adding a second vertex at the same point: one <c>marker-mid</c> is
    ///     placed there, arriving along the closing segment and leaving along the new subpath's
    ///     first segment. <see cref="Path"/> does not record whether a moveto was implicit, so
    ///     this is detected by position: a subpath with at least one command whose
    ///     <see cref="Subpath.Start"/> exactly equals the previous closed subpath's start shares
    ///     its closing vertex. An explicit <c>Z M</c> back to exactly that point is therefore
    ///     treated the same way - a documented simplification: a browser (Edge) draws a second
    ///     <c>marker-mid</c> there for the explicit moveto, and one for the implicit case.
    /// </returns>
    /// <remarks>
    ///     Internal (with <see cref="MarkerVertex"/> and <see cref="ComputeVertexAngleDegrees"/>)
    ///     so the unit tests can check the vertex geometry without rasterizing.
    /// </remarks>
    internal static List<MarkerVertex> BuildMarkerVertices(Path localPath)
    {
        var vertices = new List<MarkerVertex>();

        // The start point of the previous subpath when it was closed and added a closing vertex
        // (the last entry in vertices); null otherwise
        Vector2? previousClosedStart = null;
        foreach (var subpath in localPath.Subpaths)
        {
            // A subpath that starts exactly where the previous closed subpath started (a drawing
            // command after closepath without a moveto) shares that subpath's closing vertex:
            // the first command below folds its outgoing tangent into it
            var startMerged = previousClosedStart == subpath.Start && subpath.Commands.Count > 0;
            previousClosedStart = null;
            int subpathStartIndex;
            if (startMerged)
            {
                subpathStartIndex = vertices.Count - 1;
            }
            else
            {
                subpathStartIndex = vertices.Count;
                vertices.Add(new MarkerVertex(subpath.Start, incomingTangent: null, outgoingTangent: null));
            }

            var current = subpath.Start;
            var closed = false;

            foreach (var command in subpath.Commands)
            {
                if (command.Type == PathCommandType.Close)
                {
                    // Returns to Start (already recorded above) without introducing a new vertex
                    // of its own - the closing segment's own tangent is folded in below, once the
                    // subpath's last real vertex is known
                    closed = true;
                    current = subpath.Start;
                    continue;
                }

                var (outgoing, incoming) = command.ComputeTangents(current);

                // Fold this command's outgoing tangent into the vertex it starts from (the
                // previously-added vertex, whether that was the subpath's own Start or a prior
                // command's end point)
                var previousIndex = vertices.Count - 1;
                vertices[previousIndex] = vertices[previousIndex].WithOutgoingTangent(outgoing);

                vertices.Add(new MarkerVertex(command.EndPoint, incoming, outgoingTangent: null));
                current = command.EndPoint;
            }

            // A closed subpath with at least one real segment beyond its own Start has an
            // implicit closing edge back to Start - a real segment (SVG 2 "Path data", the
            // closepath command): its tangent is folded into the last explicit vertex's outgoing
            // tangent and the first vertex's incoming tangent, exactly as any other segment's
            // tangent is folded into its two endpoints above, and its own end point (back at
            // Start) is the subpath's closing vertex
            var lastIndex = vertices.Count - 1;
            if (closed && lastIndex != subpathStartIndex)
            {
                // The implicit closing edge is not itself recorded as a PathCommand in
                // subpath.Commands (a Close command carries no EndPoint of its own), so a
                // standalone LineTo command representing it is synthesized here via
                // PathCommand's own public LineTo factory, then handed to the same
                // ComputeTangents this class uses for every other segment - rather than
                // reimplementing tangent math independently in this package.
                var (closingOutgoing, closingIncoming) =
                    PathCommand.LineTo(subpath.Start).ComputeTangents(vertices[lastIndex].Position);

                // A zero-length closing segment (the last explicit point already equals Start)
                // takes the direction of the subpath's first segment, as browsers draw it
                var firstDirection = vertices[subpathStartIndex].OutgoingTangent;
                var closingDirection = closingIncoming ?? firstDirection;
                vertices[lastIndex] = vertices[lastIndex].WithOutgoingTangent(closingOutgoing ?? firstDirection);

                // A shared start vertex keeps the earlier subpath's closing direction as its
                // incoming tangent, because the pen arrives there along that closing segment
                if (!startMerged)
                {
                    vertices[subpathStartIndex] = vertices[subpathStartIndex].WithIncomingTangent(closingDirection);
                }

                // The closing vertex: arrives along the closing segment and leaves along the
                // subpath's first segment, so an orient="auto" marker there bisects the two (SVG 2
                // "Painting", the direction at the start and end of a closed subpath)
                vertices.Add(new MarkerVertex(subpath.Start, closingDirection, vertices[subpathStartIndex].OutgoingTangent));
                previousClosedStart = subpath.Start;
            }
        }

        return vertices;
    }

    /// <summary>Normalizes <paramref name="vector"/>, tolerating a zero-length or non-finite result.</summary>
    /// <param name="vector">The vector to normalize.</param>
    /// <returns>
    ///     The unit-length direction, or <see langword="null"/> if <paramref name="vector"/>'s
    ///     length is zero, subnormal-to-zero, or non-finite (a degenerate direction has no
    ///     meaningful orientation to contribute).
    /// </returns>
    private static Vector2? NormalizeOrNull(Vector2 vector)
    {
        var lengthSquared = vector.LengthSquared();
        return float.IsFinite(lengthSquared) && lengthSquared > float.Epsilon
            ? Vector2.Normalize(vector)
            : null;
    }

    /// <summary>
    ///     Computes an <c>orient="auto"</c> marker's rotation angle at <paramref name="vertex"/>,
    ///     per the SVG averaging rule: the average of the incoming and outgoing tangents when both
    ///     are present, falling back to whichever single tangent is present, or <c>0</c> degrees
    ///     for a fully degenerate (zero-length) vertex.
    /// </summary>
    /// <param name="vertex">The vertex to orient a marker at.</param>
    /// <returns>The computed angle, in degrees, suitable for <see cref="Matrix3x2.CreateRotation(float)"/> via <see cref="DegreesToRadians"/>.</returns>
    internal static float ComputeVertexAngleDegrees(MarkerVertex vertex)
    {
        Vector2? direction;
        if (vertex.IncomingTangent.HasValue && vertex.OutgoingTangent.HasValue)
        {
            // Average the two tangents; if they nearly cancel (a near-180-degree reversal), fall
            // back to just the outgoing tangent (or the incoming one, if outgoing is somehow also
            // absent) rather than an undefined zero-length average
            var sum = vertex.IncomingTangent.Value + vertex.OutgoingTangent.Value;
            direction = NormalizeOrNull(sum) ?? vertex.OutgoingTangent ?? vertex.IncomingTangent;
        }
        else
        {
            direction = vertex.OutgoingTangent ?? vertex.IncomingTangent;
        }

        return direction.HasValue
            ? MathF.Atan2(direction.Value.Y, direction.Value.X) * (180f / MathF.PI)
            : 0f;
    }

    /// <summary>Tells whether painted marker content bounds lie inside the marker viewport, so clipping would change nothing.</summary>
    /// <param name="bounds">The content bounds in marker content space; empty when nothing paints.</param>
    /// <param name="viewport">The marker instance's viewport.</param>
    /// <returns><see langword="true"/> when nothing paints outside the viewport.</returns>
    internal static bool MarkerBoundsFitViewport(Rect bounds, MarkerViewport viewport)
    {
        if (bounds.IsEmpty)
        {
            return true;
        }

        // A small tolerance keeps content that touches the viewport edge (an arrowhead filling its
        // box exactly) on the direct path despite float rounding in the fit
        const float Tolerance = 1e-3f;
        var fitted = bounds.Transform(viewport.Fit);
        return fitted.X >= -Tolerance && fitted.Y >= -Tolerance &&
               fitted.Right <= viewport.Width + Tolerance && fitted.Bottom <= viewport.Height + Tolerance;
    }

    /// <summary>How a marker whose <c>overflow</c> clips its content is to be drawn.</summary>
    internal enum MarkerClipKind
    {
        /// <summary>The viewport cannot be represented or the effects budget is exhausted: draw the content unclipped.</summary>
        Direct,

        /// <summary>The viewport lies entirely off the surface: draw nothing.</summary>
        Nothing,

        /// <summary>Draw the content into an offscreen layer and clip it to the viewport.</summary>
        Clipped
    }

    /// <summary>The decision and the pixel window of a clipped marker.</summary>
    /// <param name="Kind">How the marker is drawn.</param>
    /// <param name="Left">The left edge of the layer on the surface, for a clipped marker.</param>
    /// <param name="Top">The top edge of the layer on the surface, for a clipped marker.</param>
    /// <param name="Width">The layer width.</param>
    /// <param name="Height">The layer height.</param>
    internal readonly record struct MarkerClipPlan(MarkerClipKind Kind, int Left, int Top, int Width, int Height)
    {
        /// <summary>Gets the translation from the surface into the layer.</summary>
        public Matrix3x2 ToBuffer => Matrix3x2.CreateTranslation(-Left, -Top);
    }

    /// <summary>
    ///     Decides how a clipped marker is drawn and charges the two offscreen buffers to the shared effects budget: the
    ///     plain-value first half of <c>RenderMarkerClipped</c>, shared with the model renderer.
    /// </summary>
    /// <param name="canvas">The target surface.</param>
    /// <param name="viewport">The marker instance's viewport.</param>
    /// <param name="budget">The shared effects budget.</param>
    /// <returns>The plan.</returns>
    internal static MarkerClipPlan PlanMarkerClip(Surface canvas, MarkerViewport viewport, FilterWorkBudget budget)
    {
        var region = IsFiniteTransform(viewport.ToShape)
            ? ConvertLocalRegionToPixelBounds(new Rect(0f, 0f, viewport.Width, viewport.Height), viewport.ToShape)
            : null;
        if (region == null)
        {
            return new MarkerClipPlan(MarkerClipKind.Direct, 0, 0, 0, 0);
        }

        var (regionX, regionY, regionWidth, regionHeight) = region.Value;
        var left = Math.Max(regionX, 0);
        var top = Math.Max(regionY, 0);
        var right = Math.Min(regionX + regionWidth, canvas.Width);
        var bottom = Math.Min(regionY + regionHeight, canvas.Height);
        if (right <= left || bottom <= top)
        {
            return new MarkerClipPlan(MarkerClipKind.Nothing, 0, 0, 0, 0);
        }

        var width = right - left;
        var height = bottom - top;
        return budget.TryCharge(2L * width * height)
            ? new MarkerClipPlan(MarkerClipKind.Clipped, left, top, width, height)
            : new MarkerClipPlan(MarkerClipKind.Direct, 0, 0, 0, 0);
    }

    /// <summary>Allocates the layer a clipped marker's content is drawn into.</summary>
    /// <param name="plan">The plan of a clipped marker.</param>
    /// <param name="budget">The shared effects budget, which records the allocation.</param>
    /// <returns>The transparent layer.</returns>
    internal static Surface AllocateMarkerLayer(MarkerClipPlan plan, FilterWorkBudget budget)
    {
        budget.RecordSurfaceAllocated(plan.Width, plan.Height);
        return new Surface(plan.Width, plan.Height);
    }

    /// <summary>
    ///     Clips a drawn marker layer to the marker viewport and composites it onto the target: the plain-value second half
    ///     of <c>RenderMarkerClipped</c>, shared with the model renderer.
    /// </summary>
    /// <param name="content">The layer the content was drawn into.</param>
    /// <param name="plan">The plan of a clipped marker.</param>
    /// <param name="viewport">The marker instance's viewport.</param>
    /// <param name="canvas">The target surface.</param>
    /// <param name="budget">The shared effects budget, which records the coverage buffer.</param>
    internal static void FinishClippedMarker(Surface content, MarkerClipPlan plan, MarkerViewport viewport, Surface canvas, FilterWorkBudget budget)
    {
        budget.RecordSurfaceAllocated(plan.Width, plan.Height);
        var coverage = new Surface(plan.Width, plan.Height);
        var outline = new PathBuilder();
        AppendRectOutline(outline, 0f, 0f, viewport.Width, viewport.Height);
        PathFiller.Fill(coverage, outline.Build().Transform(viewport.ToShape * plan.ToBuffer), OpaqueWhite, FillRule.NonZero);

        ApplyCoverageClip(content, coverage);
        CompositeFilterResultOntoCanvas(content, plan.Left, plan.Top, canvas, 1f);
    }

    /// <summary>
    ///     Computes one marker instance's content transform and viewport from plain values: the core shared by the element
    ///     renderer and the model renderer, so both place, scale, and orient a marker identically.
    /// </summary>
    /// <param name="markerWidth">The viewport width; finite and positive.</param>
    /// <param name="markerHeight">The viewport height; finite and positive.</param>
    /// <param name="reference">The <c>refX</c> and <c>refY</c> anchor in marker content space.</param>
    /// <param name="unitsScale">The <c>markerUnits</c> scale; finite, positive, and within the coordinate bound.</param>
    /// <param name="angleDegrees">The resolved orientation angle.</param>
    /// <param name="viewBox">The marker's <c>viewBox</c>, or <see langword="null"/>.</param>
    /// <param name="explicitAspectRatio">The marker's <c>preserveAspectRatio</c> when it was written, otherwise <see langword="null"/>.</param>
    /// <param name="vertexPosition">The vertex in the shape's local space.</param>
    /// <param name="shapeTransform">The shape's accumulated transform.</param>
    /// <param name="contentTransform">The content transform, or the identity when this method returns <see langword="false"/>.</param>
    /// <param name="viewport">The marker viewport that <c>overflow</c> clips to.</param>
    /// <returns><see langword="false"/> when the composed transform is not finite.</returns>
    internal static bool TryComputeMarkerInstanceTransform(
        float markerWidth,
        float markerHeight,
        Vector2 reference,
        float unitsScale,
        float angleDegrees,
        (Vector2 Origin, Vector2 Size)? viewBox,
        PreserveAspectRatio? explicitAspectRatio,
        Vector2 vertexPosition,
        Matrix3x2 shapeTransform,
        out Matrix3x2 contentTransform,
        out MarkerViewport viewport)
    {
        viewport = default;
        var refX = reference.X;
        var refY = reference.Y;

        Matrix3x2 fitTransform;
        Vector2 refInFitSpace;
        if (explicitAspectRatio is { } par && viewBox.HasValue)
        {
            // Explicit-preserveAspectRatio path - new capability, see this method's remarks
            fitTransform = ComputePreserveAspectRatioFit(viewBox.Value.Origin, viewBox.Value.Size, markerWidth, markerHeight, par);
            refInFitSpace = Vector2.Transform(new Vector2(refX, refY), fitTransform);
        }
        else
        {
            // Default path - deliberately NOT routed through ComputePreserveAspectRatioFit, to
            // guarantee bit-for-bit unchanged output versus this method's pre-existing behavior (see
            // this method's remarks)
            var contentScale = viewBox.HasValue
                ? MathF.Min(markerWidth / viewBox.Value.Size.X, markerHeight / viewBox.Value.Size.Y)
                : 1f;
            fitTransform = Matrix3x2.CreateScale(contentScale);
            refInFitSpace = new Vector2(refX * contentScale, refY * contentScale);
        }

        // Composition order (see RenderOneMarker's remarks): fit the marker's own viewBox content
        // into its markerWidth/markerHeight box, recenter on its refX/refY anchor (mapped through
        // that same fit), scale by the markerUnits-derived units scale, rotate by the resolved
        // orientation angle, translate to the shape-local vertex position, then finally compose with
        // the shape's own accumulated transform - row-vector convention, matching every other
        // transform composition in this class (Vector2.Transform(p, A * B) applies A first, then B)
        contentTransform =
            fitTransform
            * Matrix3x2.CreateTranslation(-refInFitSpace)
            * Matrix3x2.CreateScale(unitsScale)
            * Matrix3x2.CreateRotation(DegreesToRadians(angleDegrees))
            * Matrix3x2.CreateTranslation(vertexPosition)
            * shapeTransform;

        // The viewport that overflow clips to is the markerWidth by markerHeight box into which the
        // viewBox is fitted per SVG: its origin and the (default xMidYMid meet) alignment are
        // honored. The default fit above drops both, which the refX/refY anchoring cancels for the
        // content itself, but not for the viewport, so the viewport is placed through the full fit
        var viewportFit = viewBox.HasValue
            ? ComputePreserveAspectRatioFit(
                viewBox.Value.Origin, viewBox.Value.Size, markerWidth, markerHeight, explicitAspectRatio ?? PreserveAspectRatio.Default)
            : Matrix3x2.Identity;
        viewport = Matrix3x2.Invert(viewportFit, out var viewportToContent)
            ? new MarkerViewport(markerWidth, markerHeight, viewportFit, viewportToContent * contentTransform)
            : default;

        return IsFiniteTransform(contentTransform);
    }
}
