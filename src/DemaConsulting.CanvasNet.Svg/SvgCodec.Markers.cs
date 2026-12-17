using System.Globalization;
using System.Numerics;
using System.Xml;
using System.Xml.Linq;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Geometry;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Svg;

public static partial class SvgCodec
{
    // ================================================================================================
    // "use" element handling
    // ================================================================================================

    /// <summary>
    ///     Renders a <c>use</c> element by re-rendering its referenced element in place, offset by
    ///     the <c>use</c> element's own <c>x</c>/<c>y</c> translation and cascaded state/transform -
    ///     or, when the <c>use</c> element itself carries its own <c>filter</c> attribute, renders
    ///     the resolved target as one filtered unit (see <see cref="RenderGroupWithEffects"/>).
    /// </summary>
    /// <param name="element">The <c>use</c> element.</param>
    /// <param name="state">The cascaded render state at the <c>use</c> element itself.</param>
    /// <param name="transform">The accumulated transform at the <c>use</c> element itself.</param>
    /// <param name="context">The fixed per-document render context.</param>
    /// <param name="scope">
    ///     The recursion depths and shared work budgets of the enclosing <see cref="RenderElement"/>
    ///     call. <see cref="RenderScope.UseDepth"/> is the current <c>use</c>-reference nesting
    ///     depth, and <see cref="RenderScope.ElementDepth"/> is propagated (incremented) to the
    ///     re-rendered target so it also contributes toward <see cref="MaxElementDepth"/>.
    ///     <see cref="RenderScope.MarkerDepth"/> is propagated unchanged to the re-rendered target
    ///     - a <c>use</c> reference is not itself a marker reference, but a <c>marker</c>
    ///     reference reached inside the re-rendered target must still contribute toward
    ///     <see cref="MaxMarkerDepth"/> - and also determines whether this <c>use</c> element's
    ///     own <c>filter</c> attribute is resolved at all (see this method's remarks). The geometry,
    ///     filter-evaluation and bounds-pre-pass work budgets are propagated to the re-rendered target.
    /// </param>
    /// <param name="totalElements">
    ///     The running total-rendered-elements count, propagated to the re-rendered target so it
    ///     also contributes toward <see cref="MaxTotalRenderedElements"/>.
    /// </param>
    /// <exception cref="InvalidDataException">
    ///     Thrown when <see cref="RenderScope.UseDepth"/> has already reached <see cref="MaxUseDepth"/>,
    ///     guarding against a reference cycle that would otherwise recurse indefinitely.
    /// </exception>
    /// <remarks>
    ///     A dangling, absent, or malformed <c>href</c>/<c>xlink:href"</c> reference is a tolerant
    ///     no-op (nothing is rendered), consistent with this class's general dangling-reference
    ///     handling elsewhere.
    ///     <para>
    ///     This <c>use</c> element's own <c>filter</c> presentation attribute is resolved (via
    ///     <see cref="ResolveFilterElement"/>) unless <see cref="RenderScope.MarkerDepth"/> is greater
    ///     than zero - i.e. unless this very <c>use</c> element is itself part of a <c>marker</c>
    ///     element's own content - per the documented "filters on marker content have no effect"
    ///     scope decision shared with shape/text filtering. When resolved, the referenced target
    ///     (an internal-only variable named for the element resolved from <c>href</c>) is
    ///     rendered as one filtered unit via <see cref="RenderGroupWithEffects"/>
    ///     instead of the plain unfiltered re-entry into <see cref="RenderElement"/> - the
    ///     algorithm is otherwise identical for both dispatch points (see
    ///     <see cref="RenderGroupWithEffects"/>'s own remarks).
    ///     </para>
    /// </remarks>
    private static void RenderUse(XElement element, RenderState state, Matrix3x2 transform, RenderContext context, RenderScope scope, ref int totalElements)
    {
        if (scope.UseDepth >= MaxUseDepth)
        {
            throw new InvalidDataException("Exceeded the maximum <use> reference nesting depth.");
        }

        var hrefId = GetHrefAttribute(element) is { } href ? ExtractFragmentId(href) : null;
        if (hrefId == null || !context.IdIndex.TryGetValue(hrefId, out var target))
        {
            return;
        }

        var offset = new Vector2(
            GetFloatAttribute(element, "x", state, PercentageAxis.Horizontal),
            GetFloatAttribute(element, "y", state, PercentageAxis.Vertical));

        // A "symbol" target establishes a new nested viewport (per its own resolved
        // width/height, falling back to this "use" element's own width/height, falling back to
        // the current viewport) fitted via preserveAspectRatio against the symbol's own
        // viewBox - new capability, see TryResolveUseTarget's remarks. A non-"symbol" target
        // (or a degenerate/non-finite fit) returns Matrix3x2.Identity/the unchanged state,
        // reproducing this method's original translate-only behavior exactly.
        if (!TryResolveUseTarget(element, target, state, out var viewportFit, out var targetState))
        {
            return;
        }

        var useTransform = viewportFit * Matrix3x2.CreateTranslation(offset) * transform;

        // A "use" element's own "filter" attribute (suppressed identically to shape/text
        // filtering whenever this call is itself part of a marker's own content) renders its
        // resolved target as one filtered unit via RenderGroupWithEffects, instead of the plain
        // unfiltered re-entry into RenderElement - see RenderGroupWithEffects's remarks for the full
        // group-filter algorithm. A "use" element is not itself rendered as part of any marker's
        // content (only RenderOneMarker increments markerDepth), so markerDepth > 0 here means the
        // *referenced* target is being rendered as part of a marker's own content instead.
        // A "use" element's own "filter"/"clip-path"/"mask" attributes (suppressed identically to
        // shape/text effects whenever this call is itself part of a marker's own content) render
        // its resolved target as one combined unit via RenderGroupWithEffects whenever any of the
        // three is present, instead of the plain unaffected re-entry into RenderElement - see
        // RenderGroupWithEffects's remarks for the full group-effects algorithm. A "use" element
        // is not itself rendered as part of any marker's content (only RenderOneMarker increments
        // markerDepth), so markerDepth > 0 here means the *referenced* target is being rendered as
        // part of a marker's own content instead.
        var suppressEffects = scope.MarkerDepth > 0;
        var effects = ResolveEffectsSet(element, context, suppressEffects);
        if (effects.Filter == null && effects.ClipPath == null && effects.Mask == null)
        {
            RenderElement(target, targetState, useTransform, context, scope.NestedUse(), ref totalElements);
        }
        else
        {
            RenderGroupWithEffects(effects, [target], targetState, useTransform, context, scope.NestedUse(), ref totalElements);
        }
    }

    /// <summary>
    ///     Resolves a <c>use</c> element's own nested-viewport establishment when its referenced
    ///     <paramref name="target"/> is a <c>symbol</c> - new capability, since neither
    ///     <see cref="RenderElement"/>'s <c>"g"</c>/<c>"symbol"</c> case nor this method itself
    ///     previously read a <c>symbol</c>'s own <c>width</c>/<c>height</c>/<c>viewBox</c> at all
    ///     (a <c>symbol</c> was, and when encountered directly still is, treated identically to a
    ///     plain <c>g</c> - see <see cref="RenderElement"/>'s remarks). A non-<c>symbol</c> target
    ///     is untouched: <paramref name="viewportFit"/> is <see cref="Matrix3x2.Identity"/> and
    ///     <paramref name="targetState"/> is <paramref name="state"/> unchanged, reproducing
    ///     <see cref="RenderUse"/>'s original translate-only behavior exactly for every other
    ///     reference target.
    /// </summary>
    /// <param name="useElement">The referencing <c>use</c> element.</param>
    /// <param name="target">The resolved reference target (any element; only a literal <c>symbol</c> is special-cased).</param>
    /// <param name="state">The <c>use</c> element's own cascaded render state, supplying the current viewport.</param>
    /// <param name="viewportFit">
    ///     The resulting transform fitting the symbol's own <c>viewBox</c> content into its
    ///     resolved <c>width</c>/<c>height</c> box, via the shared
    ///     <see cref="ComputePreserveAspectRatioFit"/> helper (honoring the symbol's own
    ///     <c>preserveAspectRatio</c> attribute) - or <see cref="Matrix3x2.Identity"/> for a
    ///     non-<c>symbol</c> target, a <c>symbol</c> with no <c>viewBox</c> (its own children
    ///     render directly in the new viewport's coordinate space, matching the existing
    ///     "no-viewBox g" simplification), or when this method returns <see langword="false"/>.
    /// </param>
    /// <param name="targetState">
    ///     <paramref name="state"/> with <see cref="RenderState.ViewportWidth"/>/
    ///     <see cref="RenderState.ViewportHeight"/> replaced by the symbol's own resolved
    ///     width/height, for a <c>symbol</c> target - the new percentage-resolution basis every
    ///     descendant of the symbol's content inherits; otherwise <paramref name="state"/> unchanged.
    /// </param>
    /// <returns>
    ///     <see langword="false"/> - a tolerant per-reference skip, mirroring
    ///     <see cref="TryComputeMarkerContentTransform"/>'s identical degenerate-sizing contract -
    ///     when <paramref name="target"/> is a <c>symbol</c> whose resolved width/height is
    ///     non-finite or not positive, or whose resolved <paramref name="viewportFit"/> is
    ///     non-finite; otherwise <see langword="true"/>.
    /// </returns>
    private static bool TryResolveUseTarget(XElement useElement, XElement target, RenderState state, out Matrix3x2 viewportFit, out RenderState targetState)
    {
        viewportFit = Matrix3x2.Identity;
        targetState = state;

        if (target.Name.LocalName != "symbol")
        {
            return true;
        }

        // The "use" element's own width/height take priority over the symbol's own, per the SVG
        // specification; either falls back to the current viewport if neither is present
        var width = GetOptionalFloat(useElement, "width", state, PercentageAxis.Horizontal)
            ?? GetOptionalFloat(target, "width", state, PercentageAxis.Horizontal)
            ?? state.ViewportWidth;
        var height = GetOptionalFloat(useElement, "height", state, PercentageAxis.Vertical)
            ?? GetOptionalFloat(target, "height", state, PercentageAxis.Vertical)
            ?? state.ViewportHeight;

        if (!float.IsFinite(width) || !float.IsFinite(height) || width <= 0f || height <= 0f)
        {
            return false;
        }

        var viewBox = ParseViewBox((string?)target.Attribute("viewBox"));
        if (viewBox.HasValue)
        {
            viewportFit = ComputePreserveAspectRatioFit(viewBox.Value.Origin, viewBox.Value.Size, width, height, GetPreserveAspectRatio(target));
            if (!IsFiniteTransform(viewportFit))
            {
                return false;
            }
        }

        targetState = state with { ViewportWidth = width, ViewportHeight = height };
        return true;
    }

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
    ///     local-space outline, for <see cref="RenderMarkers"/> to place markers along.
    /// </summary>
    /// <param name="localPath">
    ///     The shape's local-space outline, exactly as returned by <see cref="BuildLinePath"/>/
    ///     <see cref="BuildPolyPath"/>/<see cref="BuildPathDataPath"/> - reused directly, never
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

    /// <summary>
    ///     Renders every marker attached to a marker-eligible shape (<c>line</c>/<c>polyline</c>/
    ///     <c>polygon</c>/<c>path</c>), one per vertex whose corresponding
    ///     <c>marker-start</c>/<c>marker-mid</c>/<c>marker-end</c> spec is not <c>none</c> and
    ///     resolves to an actual <c>marker</c> element.
    /// </summary>
    /// <param name="localPath">The shape's local-space outline (see <see cref="BuildMarkerVertices"/>).</param>
    /// <param name="state">The shape's own cascaded render state, supplying the three marker specs and local <c>stroke-width</c>.</param>
    /// <param name="transform">The shape's own accumulated transform - every marker instance is transformed through this same transform.</param>
    /// <param name="context">The fixed per-document render context.</param>
    /// <param name="scope">The recursion depths and budgets at the host shape element, propagated to each marker's content.</param>
    /// <param name="totalElements">The running total-rendered-elements count.</param>
    /// <remarks>
    ///     Never called for <c>rect</c>/<c>circle</c>/<c>ellipse</c> - those shapes have no
    ///     natural vertices to orient a marker along, per the SVG specification, and this class's
    ///     <see cref="RenderElement"/> dispatch simply never routes them through this method.
    ///     Cheaply no-ops (before building any vertex list) when every one of
    ///     <paramref name="state"/>'s three marker specs is <c>"none"</c> - the overwhelming
    ///     majority of real-world shapes - so ordinary marker-free rendering pays only one string
    ///     comparison per marker-eligible element.
    /// </remarks>
    private static void RenderMarkers(
        Path localPath,
        RenderState state,
        Matrix3x2 transform,
        RenderContext context,
        RenderScope scope,
        ref int totalElements)
    {
        if (state.MarkerStart == "none" && state.MarkerMid == "none" && state.MarkerEnd == "none")
        {
            return;
        }

        var vertices = BuildMarkerVertices(localPath);
        if (vertices.Count < 2)
        {
            // A single-vertex (or empty) shape has no segment to orient a marker along - no
            // start, mid, or end marker applies, per the SVG specification
            return;
        }

        for (var i = 0; i < vertices.Count; i++)
        {
            if (!TryGetVertexMarker(vertices, i, state, context, out var markerElement, out var isStartVertex))
            {
                continue;
            }

            var placement = new MarkerPlacement(vertices[i].Position, ComputeVertexAngleDegrees(vertices[i]), isStartVertex, state.StrokeWidth);
            RenderOneMarker(markerElement, placement, state, transform, context, scope, ref totalElements);
        }
    }

    /// <summary>
    ///     Resolves a raw <c>marker-start</c>/<c>marker-mid</c>/<c>marker-end</c> specification
    ///     (<c>url(#id)</c>) to its referenced <c>marker</c> element, reusing the exact same
    ///     <c>url(#id)</c>-parsing and dangling-reference tolerance as <see cref="ResolvePaint"/>.
    /// </summary>
    /// <param name="spec">The raw, already-known-non-<c>"none"</c> marker specification.</param>
    /// <param name="context">The fixed per-document render context.</param>
    /// <returns>
    ///     The referenced <c>marker</c> element, or <see langword="null"/> if <paramref name="spec"/>
    ///     is not <c>url(#id)</c> syntax, the id is dangling (no matching element), or the
    ///     resolved element is not literally a <c>marker</c> (a <c>url(#id)</c> mistakenly
    ///     pointing at an unrelated element, such as a <c>rect</c>, is tolerated the same way).
    /// </returns>
    private static XElement? ResolveMarkerElement(string spec, RenderContext context)
    {
        var trimmed = spec.Trim();
        if (!trimmed.StartsWith("url(", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var id = ExtractUrlId(trimmed);
        if (id == null || !context.IdIndex.TryGetValue(id, out var element))
        {
            return null;
        }

        return element.Name.LocalName == "marker" ? element : null;
    }

    /// <summary>
    ///     Renders one resolved <c>marker</c> element's content at one shape vertex: computes the
    ///     marker's own <c>refX</c>/<c>refY</c>/<c>markerWidth</c>/<c>markerHeight</c>/
    ///     <c>markerUnits</c>/<c>orient</c>/<c>viewBox</c> transform, composes it with
    ///     <paramref name="shapeTransform"/>, then re-enters <see cref="RenderElement"/> for each
    ///     of the marker's own children with a fresh cascade seeded from the marker element itself
    ///     (never inheriting <paramref name="shapeTransform"/>'s own fill/stroke state).
    /// </summary>
    /// <param name="markerElement">The resolved <c>marker</c> element.</param>
    /// <param name="placement">
    ///     The vertex position (in the referencing shape's own local space), its computed tangent
    ///     angle (see <see cref="ComputeVertexAngleDegrees"/>, used when <c>orient</c> is
    ///     <c>auto</c>/<c>auto-start-reverse</c>/absent), whether it is the shape's very first
    ///     vertex (needed only to resolve <c>orient="auto-start-reverse"</c>), and the shape's own
    ///     <c>stroke-width</c> in local (pre-<paramref name="shapeTransform"/>) user-space units -
    ///     not the pixel-scaled effective width - used to scale this marker instance when
    ///     <c>markerUnits</c> is <c>strokeWidth</c> (the SVG default). Deliberately left unscaled:
    ///     <paramref name="shapeTransform"/>, composed last below, is the only place the pixel
    ///     scale is applied, so composing an already-pixel-scaled width here would apply that
    ///     scale twice.
    /// </param>
    /// <param name="viewportState">
    ///     The referencing shape's own cascaded render state, supplying the current viewport/
    ///     font-size basis for the marker's own percentage-eligible attributes, and inherited
    ///     unchanged into the marker's own fresh content cascade (a <c>marker</c> element
    ///     establishes no new viewport of its own).
    /// </param>
    /// <param name="shapeTransform">The referencing shape's own accumulated transform.</param>
    /// <param name="context">The fixed per-document render context.</param>
    /// <param name="scope">
    ///     The recursion depths and budgets at the host shape element. Its marker depth is
    ///     checked against <see cref="MaxMarkerDepth"/> before any other work, then propagated
    ///     (incremented by one, along with the element depth) to the marker's own content.
    /// </param>
    /// <param name="totalElements">The running total-rendered-elements count.</param>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the scope's marker depth has already reached
    ///     <see cref="MaxMarkerDepth"/>, guarding against a marker-referencing-marker reference
    ///     cycle (directly, or via a chain) that would otherwise recurse indefinitely - mirrors
    ///     <see cref="RenderUse"/>'s identical <see cref="MaxUseDepth"/> guard, checked before any
    ///     other work for the same reason.
    /// </exception>
    /// <remarks>
    ///     A degenerate <c>markerWidth</c>/<c>markerHeight</c> (non-finite or non-positive), a
    ///     degenerate <c>markerUnits="strokeWidth"</c> scale (non-finite, non-positive, or beyond
    ///     <see cref="MaxCoordinateMagnitude"/> - which also tolerantly covers a zero/negative
    ///     <c>stroke-width</c>, since <c>stroke="none"</c> shapes still have a defined, positive
    ///     <c>stroke-width</c> value even when nothing is actually stroked), or a non-finite
    ///     composed transform are all tolerant per-marker-instance skips (this one vertex renders
    ///     no marker), mirroring <see cref="RenderStroke"/>'s/<see cref="RenderElement"/>'s own
    ///     established tolerant-skip conventions - none of them abort the whole document.
    /// </remarks>
    private static void RenderOneMarker(
        XElement markerElement,
        MarkerPlacement placement,
        RenderState viewportState,
        Matrix3x2 shapeTransform,
        RenderContext context,
        RenderScope scope,
        ref int totalElements)
    {
        if (scope.MarkerDepth >= MaxMarkerDepth)
        {
            throw new InvalidDataException("Exceeded the maximum <marker> reference nesting depth.");
        }

        if (!TryComputeMarkerContentTransform(markerElement, placement, viewportState, shapeTransform, out var contentTransform, out var viewport))
        {
            return;
        }

        // A marker's content cascade starts fresh from RenderState.Initial (seeded by the marker
        // element's own presentation attributes, if any) - never inherited from the referencing
        // shape's own state, per the SVG specification's marker-content-is-independent model and
        // this class's explicit task contract. The current viewport is the one exception:
        // percentage geometry within the marker's own content still resolves against the
        // referencing shape's own cascaded viewport, not a marker-local one (a "marker" element
        // establishes no new viewport of its own)
        var markerState = ApplyPresentationAttributes(RenderState.InitialWithin(viewportState), markerElement, context) with
        {
            ViewportWidth = viewportState.ViewportWidth,
            ViewportHeight = viewportState.ViewportHeight
        };
        var childScope = scope.NestedMarker();
        var children = markerElement.Elements().ToList();
        if (!MarkerClipsToViewport(markerElement, context) ||
            MarkerContentFitsViewport(markerElement, children, markerState, viewport, context, childScope))
        {
            RenderChildrenDirect(children, markerState, contentTransform, context, childScope, ref totalElements);
            return;
        }

        RenderMarkerClipped(children, markerState, contentTransform, viewport, context, childScope, ref totalElements);
    }

    /// <summary>
    ///     Determines whether a <c>marker</c> clips its content to its viewport: its <c>overflow</c>
    ///     property (inline <c>style</c>, stylesheet rule or presentation attribute) is <c>hidden</c>
    ///     by default for a marker (the SVG 2 user-agent style sheet), and only <c>visible</c> and
    ///     <c>auto</c> leave the content unclipped; <c>hidden</c>, <c>scroll</c>, <c>clip</c> and any
    ///     other value clip. CSS-wide keywords are resolved first (see
    ///     <see cref="ResolveComputedOverflow"/>), so <c>initial</c> and <c>unset</c> leave the content
    ///     unclipped, as in a browser.
    /// </summary>
    /// <param name="markerElement">The resolved <c>marker</c> element.</param>
    /// <param name="context">The fixed per-document render context.</param>
    /// <returns><see langword="true"/> when the content is clipped to the marker viewport.</returns>
    private static bool MarkerClipsToViewport(XElement markerElement, RenderContext context)
    {
        var overflow = ResolveComputedOverflow(markerElement, context);
        return !string.Equals(overflow, "visible", StringComparison.OrdinalIgnoreCase) &&
               !string.Equals(overflow, "auto", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Resolves the computed <c>overflow</c> of an element, honoring the CSS-wide keywords for this
    ///     non-inherited property: <c>initial</c> and <c>unset</c> give the initial value
    ///     <c>visible</c>; <c>revert</c> and <c>revert-layer</c> give the user-agent value (as does no
    ///     value at all); and <c>inherit</c> takes the parent's computed value (<c>visible</c> above
    ///     the root). The user-agent value is <c>hidden</c> for the elements the SVG 2 user-agent
    ///     style sheet names (<c>marker</c>, <c>pattern</c>, <c>symbol</c>, <c>image</c> and a
    ///     non-root <c>svg</c>) and <c>visible</c> for every other element.
    /// </summary>
    /// <param name="element">The element whose computed <c>overflow</c> is resolved.</param>
    /// <param name="context">The fixed per-document render context.</param>
    /// <returns>The computed <c>overflow</c> keyword (trimmed, in its original case).</returns>
    private static string ResolveComputedOverflow(XElement element, RenderContext context)
    {
        // Walk up the ancestor chain only while the value is "inherit"; the chain is finite, so
        // the loop always ends.
        for (XElement? current = element; current != null; current = current.Parent)
        {
            var overflow = ResolveElementProperty(current, "overflow", context)?.Trim();
            if (overflow == null ||
                string.Equals(overflow, "revert", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(overflow, "revert-layer", StringComparison.OrdinalIgnoreCase))
            {
                return HasHiddenUserAgentOverflow(current) ? "hidden" : "visible";
            }

            if (string.Equals(overflow, "initial", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(overflow, "unset", StringComparison.OrdinalIgnoreCase))
            {
                return "visible";
            }

            if (!string.Equals(overflow, "inherit", StringComparison.OrdinalIgnoreCase))
            {
                return overflow;
            }
        }

        // "inherit" on the root element takes the initial value.
        return "visible";
    }

    /// <summary>
    ///     Determines whether the SVG 2 user-agent style sheet sets <c>overflow: hidden</c> on an
    ///     element (<c>svg:not(:root), image, marker, pattern, symbol</c>).
    /// </summary>
    /// <param name="element">The element to test.</param>
    /// <returns><see langword="true"/> when the user-agent value is <c>hidden</c>.</returns>
    private static bool HasHiddenUserAgentOverflow(XElement element) =>
        element.Name.LocalName switch
        {
            "marker" or "pattern" or "symbol" or "image" => true,
            "svg" => element.Parent != null,
            _ => false
        };

    /// <summary>
    ///     Determines whether a marker's painted content lies inside its viewport, so clipping would
    ///     change nothing and the content can be drawn directly, exactly as an unclipped marker. The
    ///     content bounds (in marker content space) are computed once per marker element and viewport
    ///     size and cached on the render context, so a marker repeated along many shapes runs the bounds
    ///     pre-pass only once.
    /// </summary>
    /// <param name="markerElement">The resolved <c>marker</c> element.</param>
    /// <param name="children">The marker's child elements.</param>
    /// <param name="markerState">The marker content's own cascaded state.</param>
    /// <param name="viewport">The marker instance's viewport.</param>
    /// <param name="context">The fixed per-document render context.</param>
    /// <param name="childScope">The scope the marker's children are visited with.</param>
    /// <returns><see langword="true"/> when nothing paints outside the viewport.</returns>
    private static bool MarkerContentFitsViewport(
        XElement markerElement,
        IReadOnlyList<XElement> children,
        RenderState markerState,
        MarkerViewport viewport,
        RenderContext context,
        RenderScope childScope)
    {
        var key = (markerElement, markerState.ViewportWidth, markerState.ViewportHeight);
        if (!context.MarkerContentBounds.TryGetValue(key, out var bounds))
        {
            bounds = ComputeChildrenLocalBounds(children, markerState, context, childScope).Painted;
            context.MarkerContentBounds[key] = bounds;
        }

        return MarkerBoundsFitViewport(bounds, viewport);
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

    /// <summary>
    ///     Renders a marker's content clipped to its viewport: the content is drawn into an offscreen
    ///     buffer covering the viewport's pixel bounds (cut to the target surface), its alpha is
    ///     multiplied by the antialiased coverage of the viewport rectangle, and the result is
    ///     composited onto the target surface.
    /// </summary>
    /// <param name="children">The marker's child elements.</param>
    /// <param name="markerState">The marker content's own cascaded state.</param>
    /// <param name="contentTransform">The marker content transform into the target surface's pixel space.</param>
    /// <param name="viewport">The marker instance's viewport.</param>
    /// <param name="context">The fixed per-document render context.</param>
    /// <param name="childScope">The scope the marker's children are rendered with.</param>
    /// <param name="totalElements">The running total-rendered-elements count.</param>
    /// <remarks>
    ///     The two offscreen buffers are charged to the shared effects budget
    ///     (<see cref="FilterWorkBudget"/>); when it is exhausted, or the viewport's pixel bounds cannot
    ///     be represented, the content is drawn directly (unclipped), the same tolerant fallback the
    ///     effects pipeline uses. A viewport entirely off the surface draws nothing.
    /// </remarks>
    private static void RenderMarkerClipped(
        IReadOnlyList<XElement> children,
        RenderState markerState,
        Matrix3x2 contentTransform,
        MarkerViewport viewport,
        RenderContext context,
        RenderScope childScope,
        ref int totalElements)
    {
        var canvas = context.Surface;
        var plan = PlanMarkerClip(canvas, viewport, childScope.FilterWorkBudget);
        switch (plan.Kind)
        {
            case MarkerClipKind.Direct:
                RenderChildrenDirect(children, markerState, contentTransform, context, childScope, ref totalElements);
                return;
            case MarkerClipKind.Nothing:
                return;
        }

        var content = AllocateMarkerLayer(plan, childScope.FilterWorkBudget);
        RenderChildrenDirect(
            children, markerState, contentTransform * plan.ToBuffer, context with { Surface = content }, childScope, ref totalElements);
        FinishClippedMarker(content, plan, viewport, canvas, childScope.FilterWorkBudget);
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
    ///     plain-value first half of <see cref="RenderMarkerClipped"/>, shared with the model renderer.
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
    ///     of <see cref="RenderMarkerClipped"/>, shared with the model renderer.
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
    ///     Computes one <c>marker</c> element instance's own content transform - the marker's
    ///     <c>refX</c>/<c>refY</c>/<c>markerWidth</c>/<c>markerHeight</c>/<c>markerUnits</c>/
    ///     <c>orient</c>/<c>viewBox</c> composed with the placement vertex and the referencing
    ///     shape's own accumulated transform - shared identically by <see cref="RenderOneMarker"/>
    ///     (which then re-enters <see cref="RenderElement"/> to actually paint the marker's
    ///     content) and <see cref="ComputeOneMarkerLocalBounds"/> (which instead unions the
    ///     marker's content bounds into a filtered group's own pre-render bounds pass), so both
    ///     call sites can never silently diverge on how a marker instance is placed/scaled/oriented.
    /// </summary>
    /// <param name="markerElement">The resolved <c>marker</c> element.</param>
    /// <param name="placement">
    ///     The vertex position, its computed tangent angle (used when <c>orient</c> is
    ///     <c>auto</c>/<c>auto-start-reverse</c>/absent), whether it is the shape's very first
    ///     vertex (needed only for <c>orient="auto-start-reverse"</c>), and the shape's own local
    ///     <c>stroke-width</c> - see <see cref="RenderOneMarker"/>'s identical parameter for the
    ///     full rationale.
    /// </param>/
    /// <param name="viewportState">
    ///     The referencing shape's own cascaded render state, supplying the current viewport/
    ///     font-size basis for the marker's own percentage-eligible <c>markerWidth</c>/
    ///     <c>markerHeight</c>/<c>refX</c>/<c>refY</c> - a <c>marker</c> element establishes no new
    ///     viewport of its own.
    /// </param>
    /// <param name="shapeTransform">The referencing shape's own accumulated transform.</param>
    /// <param name="contentTransform">
    ///     The resulting composed transform from the marker's own local content space into
    ///     <paramref name="shapeTransform"/>'s reference frame, or <see cref="Matrix3x2.Identity"/>
    ///     if this method returns <see langword="false"/>.
    /// </param>
    /// <param name="viewport">
    ///     The marker viewport that <c>overflow</c> clips to: its size (<c>markerWidth</c> by
    ///     <c>markerHeight</c>), the fit transform from content space into viewport space (origin at the
    ///     viewport's top left, the space the <c>viewBox</c> is fitted into), and the transform from
    ///     viewport space into <paramref name="shapeTransform"/>'s reference frame.
    /// </param>
    /// <returns>
    ///     <see langword="false"/> if <paramref name="markerElement"/>'s own <c>markerWidth</c>/
    ///     <c>markerHeight</c> is non-finite/non-positive, its resolved <c>markerUnits</c> scale is
    ///     non-finite/non-positive/beyond <see cref="MaxCoordinateMagnitude"/>, or the final
    ///     composed <paramref name="contentTransform"/> is non-finite - all tolerant
    ///     per-marker-instance skip conditions (see <see cref="RenderOneMarker"/>'s remarks);
    ///     otherwise <see langword="true"/>.
    /// </returns>
    /// <remarks>
    ///     When <paramref name="markerElement"/> carries no explicit <c>preserveAspectRatio</c>
    ///     attribute, this method reproduces the exact pre-existing fit math - a plain uniform
    ///     <c>Min(markerWidth/viewBoxWidth, markerHeight/viewBoxHeight)</c> scale about the origin,
    ///     silently dropping the viewBox's own <c>Origin</c> and applying no centering offset - so
    ///     that behavior is byte-for-byte unchanged (per this phase's marker judgment call: changing
    ///     it would double-count <c>refX</c>/<c>refY</c> anchoring against a centering offset that
    ///     never existed before). Only an <b>explicit</b> <c>preserveAspectRatio</c> attribute routes
    ///     through the shared <see cref="ComputePreserveAspectRatioFit"/> helper, which does honor the
    ///     viewBox's own origin and the requested align/meetOrSlice, mapping <c>refX</c>/<c>refY</c>
    ///     through that same fit before anchoring - new capability, scoped to this explicit-attribute
    ///     path only.
    /// </remarks>
    private static bool TryComputeMarkerContentTransform(
        XElement markerElement,
        MarkerPlacement placement,
        RenderState viewportState,
        Matrix3x2 shapeTransform,
        out Matrix3x2 contentTransform,
        out MarkerViewport viewport)
    {
        contentTransform = Matrix3x2.Identity;
        viewport = default;

        var markerWidth = GetFloatAttribute(markerElement, "markerWidth", viewportState, PercentageAxis.Horizontal, 3f);
        var markerHeight = GetFloatAttribute(markerElement, "markerHeight", viewportState, PercentageAxis.Vertical, 3f);
        if (!float.IsFinite(markerWidth) || !float.IsFinite(markerHeight) || markerWidth <= 0f || markerHeight <= 0f)
        {
            return false;
        }

        var refX = GetFloatAttribute(markerElement, "refX", viewportState, PercentageAxis.Horizontal);
        var refY = GetFloatAttribute(markerElement, "refY", viewportState, PercentageAxis.Vertical);

        var isUserSpaceOnUse = string.Equals(
            (string?)markerElement.Attribute("markerUnits"), "userSpaceOnUse", StringComparison.OrdinalIgnoreCase);
        var unitsScale = isUserSpaceOnUse ? 1f : placement.LocalStrokeWidth;
        if (!float.IsFinite(unitsScale) || unitsScale <= 0f || unitsScale > MaxCoordinateMagnitude)
        {
            return false;
        }

        var angleDegrees = ParseMarkerOrient((string?)markerElement.Attribute("orient"), placement.AngleDegrees, placement.IsStartVertex);
        var viewBox = ParseViewBox((string?)markerElement.Attribute("viewBox"));
        var explicitParRaw = (string?)markerElement.Attribute("preserveAspectRatio");
        return TryComputeMarkerInstanceTransform(
            markerWidth,
            markerHeight,
            new Vector2(refX, refY),
            unitsScale,
            angleDegrees,
            viewBox,
            explicitParRaw != null ? ParsePreserveAspectRatio(explicitParRaw) : null,
            placement.Position,
            shapeTransform,
            out contentTransform,
            out viewport);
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

    /// <summary>
    ///     Computes one <c>marker</c> element instance's own content bounds at one shape vertex -
    ///     the bounds-only counterpart of <see cref="RenderOneMarker"/>, sharing its exact
    ///     placement/scale/orientation transform (via <see cref="TryComputeMarkerContentTransform"/>)
    ///     and <see cref="MaxMarkerDepth"/> cycle guard, but unioning
    ///     <see cref="ComputeSubtreeLocalBounds"/>'s bounds over the marker's own children instead
    ///     of re-entering <see cref="RenderElement"/> to actually paint them. Used exclusively by
    ///     <see cref="ComputeMarkerContentLocalBounds"/>, itself used exclusively by
    ///     <see cref="ComputeSubtreeLocalBounds"/>'s <c>line</c>/<c>polyline</c>/<c>polygon</c>/
    ///     <c>path</c> cases, so a filtered group's own offscreen buffer is always sized large
    ///     enough to contain any marker pixels the real render pass paints for it (see this
    ///     method's remarks and <see cref="ComputeSubtreeLocalBounds"/>'s remarks for the full
    ///     rationale).
    /// </summary>
    /// <param name="markerElement">The resolved <c>marker</c> element.</param>
    /// <param name="placement">The vertex position, tangent angle, start-vertex flag and local stroke width the marker instance is placed with.</param>
    /// <param name="viewportState">The referencing shape's own cascaded render state, supplying the current viewport/font-size basis for the marker's own percentage-eligible attributes.</param>
    /// <param name="shapeTransform">The referencing shape's own accumulated transform.</param>
    /// <param name="context">The fixed per-document render context.</param>
    /// <param name="scope">
    ///     The recursion depths and budgets at the host shape element. Its element depth is
    ///     propagated (incremented by one) to the marker's content, and its marker depth is checked
    ///     against <see cref="MaxMarkerDepth"/> before any other work - identical to
    ///     <see cref="RenderOneMarker"/>'s own guard, so a marker-referencing-marker reference
    ///     cycle throws during this bounds pre-pass exactly as it would during the real render
    ///     pass that follows it, rather than only being caught later. Its geometry work budget is
    ///     the caller-supplied one, subject to the same scoping as <paramref name="totalElements"/>,
    ///     while its bounds-pre-pass budget is the shared, per-<c>Load</c>-call cumulative budget
    ///     (see <see cref="BoundsPrePassWorkBudget"/>), so this method's own
    ///     <see cref="ComputeSubtreeLocalBounds"/> recursion still contributes toward the one
    ///     cumulative ceiling shared by every nested filtered group in the whole document.
    /// </param>
    /// <param name="totalElements">
    ///     The running total-rendered-elements count - the caller-supplied instance, which for
    ///     <see cref="RenderGroupWithEffects"/>'s own bounds pre-pass is a local, independently
    ///     bounded scratch counter, never the real per-<c>Load</c>-call counter (see
    ///     <see cref="ComputeSubtreeLocalBounds"/>'s remarks).
    /// </param>
    /// <returns>
    ///     The union of every descendant shape/text element's stroke-expanded, transformed local
    ///     bounds within the marker's own content, mapped through the composed marker-instance
    ///     transform - or <see langword="null"/> if the marker instance itself is degenerate/
    ///     skipped (see <see cref="TryComputeMarkerContentTransform"/>) or its own content paints
    ///     nothing.
    /// </returns>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the scope's marker depth has already reached <see cref="MaxMarkerDepth"/>.
    /// </exception>
    private static Rect? ComputeOneMarkerLocalBounds(
        XElement markerElement,
        MarkerPlacement placement,
        RenderState viewportState,
        Matrix3x2 shapeTransform,
        RenderContext context,
        RenderScope scope,
        ref int totalElements)
    {
        if (scope.MarkerDepth >= MaxMarkerDepth)
        {
            throw new InvalidDataException("Exceeded the maximum <marker> reference nesting depth.");
        }

        if (!TryComputeMarkerContentTransform(markerElement, placement, viewportState, shapeTransform, out var contentTransform, out _))
        {
            return null;
        }

        var markerState = ApplyPresentationAttributes(RenderState.InitialWithin(viewportState), markerElement, context) with
        {
            ViewportWidth = viewportState.ViewportWidth,
            ViewportHeight = viewportState.ViewportHeight
        };
        var childScope = scope.NestedMarker();
        var bounds = Rect.Empty;
        foreach (var child in markerElement.Elements())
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
    ///     Computes the union of every marker instance's own content bounds a
    ///     <c>line</c>/<c>polyline</c>/<c>polygon</c>/<c>path</c>'s <c>marker-start</c>/
    ///     <c>marker-mid</c>/<c>marker-end</c> presentation attributes would place along
    ///     <paramref name="localPath"/> - the bounds-only counterpart of <see cref="RenderMarkers"/>,
    ///     sharing its exact vertex-eligibility/role-selection logic, used exclusively by
    ///     <see cref="ComputeSubtreeLocalBounds"/> so a filtered group's own offscreen buffer is
    ///     sized large enough to contain marker pixels that extend beyond the host shape's own
    ///     stroke-expanded outline (a real-world-common case for arrowhead markers) - without this,
    ///     those marker pixels would be silently clipped by a too-small offscreen buffer during the
    ///     real render pass (see <see cref="ComputeSubtreeLocalBounds"/>'s remarks).
    /// </summary>
    /// <param name="localPath">The shape's already-built local-space outline.</param>
    /// <param name="state">The cascaded render state.</param>
    /// <param name="transform">The accumulated transform from local space into the caller's reference frame.</param>
    /// <param name="context">The fixed per-document render context.</param>
    /// <param name="scope">The recursion depths and budgets at the host shape element itself (see <see cref="ComputeOneMarkerLocalBounds"/>'s remarks on scoping).</param>
    /// <param name="totalElements">The running total-rendered-elements count (see <see cref="ComputeOneMarkerLocalBounds"/>'s remarks on scoping).</param>
    /// <returns>
    ///     The union of every placed marker instance's own content bounds, or <see langword="null"/>
    ///     if <paramref name="state"/> specifies no markers at all, <paramref name="localPath"/> has
    ///     fewer than two marker-eligible vertices, every referenced marker id is dangling/invalid,
    ///     or every placed marker instance's own content paints nothing.
    /// </returns>
    private static Rect? ComputeMarkerContentLocalBounds(
        Path localPath,
        RenderState state,
        Matrix3x2 transform,
        RenderContext context,
        RenderScope scope,
        ref int totalElements)
    {
        if (state.MarkerStart == "none" && state.MarkerMid == "none" && state.MarkerEnd == "none")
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
            if (!TryGetVertexMarker(vertices, i, state, context, out var markerElement, out var isStartVertex))
            {
                continue;
            }

            var placement = new MarkerPlacement(vertices[i].Position, ComputeVertexAngleDegrees(vertices[i]), isStartVertex, state.StrokeWidth);
            var markerBounds = ComputeOneMarkerLocalBounds(markerElement, placement, state, transform, context, scope, ref totalElements);
            if (markerBounds != null)
            {
                bounds = bounds.Union(markerBounds.Value);
            }
        }

        return bounds.IsEmpty ? null : bounds;
    }

    /// <summary>
    ///     Resolves the <c>marker</c> element (if any) that applies at one vertex of a
    ///     marker-eligible shape, selecting <c>marker-start</c>/<c>marker-mid</c>/<c>marker-end</c>
    ///     by the vertex's position in the whole vertex sequence.
    /// </summary>
    /// <param name="vertices">The shape's whole vertex sequence.</param>
    /// <param name="index">The vertex index.</param>
    /// <param name="state">The shape's own cascaded render state, supplying the three marker specs.</param>
    /// <param name="context">The fixed per-document render context.</param>
    /// <param name="markerElement">The resolved <c>marker</c> element when this method returns <see langword="true"/>.</param>
    /// <param name="isStartVertex">Whether the vertex is the shape's very first vertex.</param>
    /// <returns><see langword="true"/> if a marker applies at the vertex; otherwise <see langword="false"/>.</returns>
    private static bool TryGetVertexMarker(
        List<MarkerVertex> vertices,
        int index,
        RenderState state,
        RenderContext context,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out XElement? markerElement,
        out bool isStartVertex)
    {
        isStartVertex = index == 0;
        markerElement = null;
        string spec;
        if (isStartVertex)
        {
            spec = state.MarkerStart;
        }
        else if (index == vertices.Count - 1)
        {
            spec = state.MarkerEnd;
        }
        else
        {
            spec = state.MarkerMid;
        }

        if (string.Equals(spec.Trim(), "none", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        markerElement = ResolveMarkerElement(spec, context);
        return markerElement != null;
    }

    /// <summary>
    ///     Resolves a <c>marker</c> element's <c>orient</c> attribute to a concrete rotation angle.
    /// </summary>
    /// <param name="raw">The raw <c>orient</c> attribute value, or <see langword="null"/> if absent.</param>
    /// <param name="autoAngleDegrees">The vertex's own computed tangent angle (see <see cref="ComputeVertexAngleDegrees"/>).</param>
    /// <param name="isStartVertex">Whether this vertex is the referencing shape's very first vertex.</param>
    /// <returns>
    ///     <paramref name="autoAngleDegrees"/> when <paramref name="raw"/> is exactly the keyword
    ///     <c>"auto"</c>; <paramref name="autoAngleDegrees"/> plus 180 degrees when
    ///     <paramref name="raw"/> is <c>"auto-start-reverse"</c> and <paramref name="isStartVertex"/>
    ///     is <see langword="true"/> (unchanged at any other vertex); otherwise an attempted fixed
    ///     degrees value, tolerantly falling back to <c>0</c> if <paramref name="raw"/> is absent,
    ///     blank, or not a valid/finite number. Per the SVG specification, an absent/blank
    ///     <c>orient</c> uses this fixed 0-degree default rather than following the vertex tangent -
    ///     only the explicit <c>auto</c>/<c>auto-start-reverse</c> keywords opt into tangent-following
    ///     behavior. The fallback-to-<c>0</c> parse failure path is a cosmetic-only concern parallel
    ///     to this class's existing tolerant handling of an invalid
    ///     <c>stroke-miterlimit</c>/<c>stroke-dasharray</c>, not a document-abort concern.
    /// </returns>
    internal static float ParseMarkerOrient(string? raw, float autoAngleDegrees, bool isStartVertex)
    {
        // An absent/blank orient is NOT the same as an explicit "auto": the SVG spec's fixed
        // 0-degree default only falls through to the parse-failure branch below, which returns 0 -
        // it must never be routed into the tangent-following "auto" branch
        if (string.IsNullOrWhiteSpace(raw))
        {
            return 0f;
        }

        var trimmed = raw.Trim();
        if (string.Equals(trimmed, "auto", StringComparison.OrdinalIgnoreCase))
        {
            return autoAngleDegrees;
        }

        if (string.Equals(trimmed, "auto-start-reverse", StringComparison.OrdinalIgnoreCase))
        {
            return isStartVertex ? autoAngleDegrees + 180f : autoAngleDegrees;
        }

        return float.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var fixedAngle) && float.IsFinite(fixedAngle)
            ? fixedAngle
            : 0f;
    }
}
