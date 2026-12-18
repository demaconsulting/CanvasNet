using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.CanvasNet.Svg.Model;
using static DemaConsulting.CanvasNet.Svg.SvgCodec;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

// The pattern paint of the model renderer: the typed counterpart of RenderPatternFill of SvgCodec (issue #184, step 3). A
// pattern paints no gradient: its content is rendered into one tile buffer, and the tile is then sampled across the
// outline that is filled or stroked.
internal static partial class SvgModelRenderer
{
    /// <summary>
    ///     Renders a <c>pattern</c> as a tiled paint, sampled per pixel across the painted outline, and composites the result
    ///     onto the surface.
    /// </summary>
    /// <param name="pattern">The referenced pattern.</param>
    /// <param name="localPath">The shape's local-space outline, the object bounding box for both the tile and its content.</param>
    /// <param name="outline">The pixel-space outline being painted: the fill outline, or the outline of the stroke.</param>
    /// <param name="fillRule">The fill rule that rasterizes the coverage of <paramref name="outline"/>.</param>
    /// <param name="alphaMultiplier">The combined opacity applied uniformly to the sampled result.</param>
    /// <param name="elementTransform">The accumulated transform from the shape's local space into pixel space.</param>
    /// <param name="state">The shape's computed state, whose viewport is the basis of the tile's percentages.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the budgets.</param>
    /// <exception cref="InvalidDataException">Thrown when the <c>href</c> chain of the pattern is a cycle or the tile content fails.</exception>
    /// <remarks>
    ///     The content of a pattern is inherited through its <c>href</c> chain, and so is each of the units, the tile, the
    ///     transform, and the <c>viewBox</c> that the referenced pattern does not specify (see
    ///     <see cref="ResolvePatternAttributes"/>). Nothing is painted for a pattern without content, a
    ///     tile or region that is not a valid pixel box, a composed grid transform that is not finite and invertible, or a
    ///     declined effects budget. The content is walked with the element depth one deeper, which is the only guard against a
    ///     pattern whose content paints with the pattern itself.
    /// </remarks>
    private static void RenderPatternFill(
        SvgPattern pattern,
        Path localPath,
        Path outline,
        FillRule fillRule,
        float alphaMultiplier,
        Matrix3x2 elementTransform,
        ModelState state,
        Context context,
        Scope scope)
    {
        var contentNode = ResolvePatternContent(pattern, context);
        if (contentNode == null)
        {
            return;
        }

        // The tile, the units, the transform, and the viewBox the pattern does not specify come from its template chain
        var attributes = ResolvePatternAttributes(pattern, context);

        // The painted region is the outline being painted, already in pixel space
        var region = ConvertLocalRegionToPixelBounds(outline.GetBounds(), Matrix3x2.Identity);
        if (region == null)
        {
            return;
        }

        var (pixelX, pixelY, pixelWidth, pixelHeight) = region.Value;

        var referenceBounds = localPath.GetBounds();
        var unitsAreUserSpace = attributes.Units == SvgUnits.UserSpaceOnUse;
        var placementTransform = unitsAreUserSpace ? Matrix3x2.Identity : ComputeObjectBoundingBoxMap(referenceBounds);

        var basis = state.Basis;
        var tileX = Coordinate(attributes.X, "x", 0f, basis, unitsAreUserSpace);
        var tileY = Coordinate(attributes.Y, "y", 0f, basis, unitsAreUserSpace);
        var tileWidth = Coordinate(attributes.Width, "width", 0f, basis, unitsAreUserSpace);
        var tileHeight = Coordinate(attributes.Height, "height", 0f, basis, unitsAreUserSpace);
        if (!float.IsFinite(tileWidth) || !float.IsFinite(tileHeight) || tileWidth <= 0f || tileHeight <= 0f)
        {
            return;
        }

        var gridTransform = (attributes.PatternTransform ?? Matrix3x2.Identity) * placementTransform * elementTransform;
        if (!IsFiniteTransform(gridTransform) || !Matrix3x2.Invert(gridTransform, out var inverseGridTransform))
        {
            return;
        }

        if (ComputeTilePixelSize(tileX, tileY, tileWidth, tileHeight, gridTransform) is not { } tilePixelSize)
        {
            return;
        }

        var (tilePixelWidth, tilePixelHeight) = tilePixelSize;

        // Charge every surface allocated below before any is: the tile buffer, the coverage buffer and the sampled result
        var workUnits = ((long)tilePixelWidth * tilePixelHeight) + (2L * pixelWidth * pixelHeight);
        if (!context.FilterBudget.TryCharge(workUnits))
        {
            return;
        }

        var tile = new TileRect(tileX, tileY, tileWidth, tileHeight);
        var viewBox = attributes.ViewBox is { } box
            ? (new Vector2(box.X, box.Y), new Vector2(box.Width, box.Height))
            : ((Vector2 Origin, Vector2 Size)?)null;
        var contentSetup = TryComputePatternContentTransform(
            viewBox,
            ToCodecAspectRatio(attributes.AspectRatio ?? SvgAspectRatio.Default),
            attributes.ContentUnits == SvgUnits.ObjectBoundingBox,
            referenceBounds,
            placementTransform,
            tile,
            tilePixelWidth,
            tilePixelHeight,
            basis);
        if (contentSetup == null)
        {
            return;
        }

        var (contentRenderTransform, contentViewportWidth, contentViewportHeight) = contentSetup.Value;

        // The content starts a fresh cascade with the viewport of the tile, and is never reported as a hand-drawn arrowhead
        var tileBuffer = new Surface(tilePixelWidth, tilePixelHeight);
        context.FilterBudget.RecordSurfaceAllocated(tilePixelWidth, tilePixelHeight);
        var tileContext = context.WithSurface(tileBuffer);
        // The content inherits from the referenced pattern, the host of its shadow tree when it came through href (SVG 2,
        // Paint Servers 14.1.1), and not from the pattern it is written in
        var tileBaseState = ContentState(state, pattern, context, includeOwner: true);
        tileBaseState = tileBaseState with
        {
            Basis = tileBaseState.Basis with { ViewportWidth = contentViewportWidth, ViewportHeight = contentViewportHeight }
        };
        var childScope = scope.Nested() with { InExcludedContainer = true };
        foreach (var child in contentNode.GetChildren())
        {
            RenderNode(child, tileBaseState, contentRenderTransform, tileContext, childScope);
        }

        // The antialiased coverage of the outline, in a buffer aligned to the region
        var coverage = new Surface(pixelWidth, pixelHeight);
        context.FilterBudget.RecordSurfaceAllocated(pixelWidth, pixelHeight);
        PathFiller.Fill(coverage, outline.Transform(Matrix3x2.CreateTranslation(-pixelX, -pixelY)), OpaqueWhite, fillRule);

        context.FilterBudget.RecordSurfaceAllocated(pixelWidth, pixelHeight);
        var finalSurface = SampleTileIntoRegion(tileBuffer, coverage, pixelX, pixelY, tile, inverseGridTransform);
        CompositeFilterResultOntoCanvas(finalSurface, pixelX, pixelY, context.Surface, alphaMultiplier);
    }

    /// <summary>
    ///     Resolves a pattern's effective attributes: each one it does not specify (<c>x</c>, <c>y</c>, <c>width</c>,
    ///     <c>height</c>, <c>patternUnits</c>, <c>patternContentUnits</c>, <c>patternTransform</c>, <c>viewBox</c>, and
    ///     <c>preserveAspectRatio</c>) is taken from the first pattern along its <c>href</c> chain that specifies it (SVG 2,
    ///     Paint Servers 14.1.1 and 14.3). The result is cached per pattern.
    /// </summary>
    /// <param name="start">The pattern that was referenced.</param>
    /// <param name="context">The render context holding the cache and the id index.</param>
    /// <returns>
    ///     A copy of <paramref name="start"/> with the attributes filled in (the copy only supplies values: it is not a node
    ///     of the document), or <paramref name="start"/> itself when nothing is inherited.
    /// </returns>
    /// <remarks>
    ///     A template that is not a pattern ends the chain, and so does a pattern met twice, so a cycle ends where it closes
    ///     (the content of a pattern that has none is what reports it).
    /// </remarks>
    private static SvgPattern ResolvePatternAttributes(SvgPattern start, Context context)
    {
        if (context.PatternAttributes.TryGetValue(start, out var cached))
        {
            return cached;
        }

        var merged = start;
        var visited = new HashSet<SvgPattern>(ReferenceEqualityComparer.Instance) { start };
        var current = start;
        while (current.Template is { } template && context.Document.Resolve(template) is { } next && visited.Add(next))
        {
            merged = merged with
            {
                X = merged.X ?? next.X,
                Y = merged.Y ?? next.Y,
                Width = merged.Width ?? next.Width,
                Height = merged.Height ?? next.Height,
                Units = merged.Units ?? next.Units,
                ContentUnits = merged.ContentUnits ?? next.ContentUnits,
                PatternTransform = merged.PatternTransform ?? next.PatternTransform,
                ViewBox = merged.ViewBox ?? next.ViewBox,
                AspectRatio = merged.AspectRatio ?? next.AspectRatio,
            };
            current = next;
        }

        context.PatternAttributes[start] = merged;
        return merged;
    }

    /// <summary>
    ///     Resolves the node whose children are rendered into each tile: the pattern itself when it has content, otherwise the
    ///     first node along its <c>href</c> chain that has some. The result is cached per pattern.
    /// </summary>
    /// <param name="start">The pattern that was referenced.</param>
    /// <param name="context">The render context holding the cache and the document.</param>
    /// <returns>The pattern with content (not merged across the chain), or <see langword="null"/> when the chain ends without one.</returns>
    /// <exception cref="InvalidDataException">Thrown when the chain revisits a node.</exception>
    /// <remarks>
    ///     Only a <c>pattern</c> is a template (SVG 2, Paint Servers 14.1.1): an <c>href</c> to any other element ends the
    ///     chain, where the element renderer followed it to the children of any element. A child element of any kind (a
    ///     <c>title</c> or a <c>desc</c> as well) counts as content, as in the element renderer; the model keeps a title and a
    ///     description on the element, so they count here.
    /// </remarks>
    private static SvgNode? ResolvePatternContent(SvgPattern start, Context context)
    {
        if (context.PatternContent.TryGetValue(start, out var cached))
        {
            return cached;
        }

        var visited = new HashSet<SvgPattern>(ReferenceEqualityComparer.Instance);
        var current = start;
        while (visited.Add(current))
        {
            if (HasChildElement(current))
            {
                context.PatternContent[start] = current;
                return current;
            }

            if (current.Template is not { } template || context.Document.Resolve(template) is not { } next)
            {
                // The terminal case is cached too, so a chain without content is not walked again
                context.PatternContent[start] = null;
                return null;
            }

            current = next;
        }

        throw new InvalidDataException("The pattern's href chain contains a cycle.");
    }

    /// <summary>Tells whether a node has at least one child element, as the element renderer counts them.</summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> for any bound child, a title, or a description.</returns>
    private static bool HasChildElement(SvgNode node) =>
        node.GetChildren().Any() || node.Extras?.Title is not null || node.Extras?.Desc is not null;
}
