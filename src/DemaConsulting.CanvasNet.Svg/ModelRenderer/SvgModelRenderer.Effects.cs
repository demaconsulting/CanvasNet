using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.CanvasNet.Svg.Model;
using static DemaConsulting.CanvasNet.Svg.ModelRenderer.SvgRenderSupport;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

// The effects pipeline of the model renderer (shape and group effects, clip paths, and masks). An element with a clip-path,
// a mask, or a filter is painted
// once into an offscreen buffer of its effects region, the buffer's alpha is attenuated by the clip and then by the mask,
// the filter evaluates its primitives against the result, and the outcome is composited onto the surface with the opacity
// of the element applied once, last. A text of several runs and an opacity between 0 and 1 takes the same path, so its runs
// share the one opacity.
internal static partial class SvgModelRenderer
{
    /// <summary>The <c>filter</c>, <c>clip-path</c>, and <c>mask</c> of one element that resolve to an element of the right kind.</summary>
    /// <param name="Filter">The referenced <c>filter</c>, or <see langword="null"/>.</param>
    /// <param name="ClipPath">The referenced <c>clipPath</c>, or <see langword="null"/>.</param>
    /// <param name="Mask">The referenced <c>mask</c>, or <see langword="null"/>.</param>
    private readonly record struct EffectsSet(SvgFilter? Filter, SvgClipPath? ClipPath, SvgMask? Mask)
    {
        /// <summary>Gets a value indicating whether no effect applies.</summary>
        public bool IsEmpty => Filter is null && ClipPath is null && Mask is null;
    }

    /// <summary>The offscreen buffer an effects pipeline operates on, with the geometry that maps it back to its element.</summary>
    /// <param name="Content">The element's own offscreen content buffer.</param>
    /// <param name="ReferenceBounds">The local-space object bounding box that <c>objectBoundingBox</c> units map onto.</param>
    /// <param name="PixelX">The pixel-space X origin of <paramref name="Content"/>.</param>
    /// <param name="PixelY">The pixel-space Y origin of <paramref name="Content"/>.</param>
    /// <param name="Transform">The accumulated transform from the element's local space into pixel space.</param>
    private readonly record struct EffectsTarget(Surface Content, Rect ReferenceBounds, int PixelX, int PixelY, Matrix3x2 Transform);

    /// <summary>
    ///     Resolves the <c>clip-path</c> and <c>mask</c> of an element, which are not inherited and so are read from the
    ///     element's own style.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="context">The render context.</param>
    /// <param name="suppressEffects">Whether the element is part of marker content, whose effects are never resolved.</param>
    /// <returns>The set; a missing, dangling, or wrongly typed reference does not apply.</returns>
    private static EffectsSet ResolveEffects(SvgElement element, Context context, bool suppressEffects)
    {
        if (suppressEffects || ReferenceEquals(element.Style, SvgStyle.Empty))
        {
            return default;
        }

        var style = element.Style;
        return new EffectsSet(
            style.Filter.Kind == SvgValueKind.Value ? context.Document.Resolve(style.Filter.Value) : null,
            style.ClipPath.Kind == SvgValueKind.Value ? context.Document.Resolve(style.ClipPath.Value) : null,
            style.Mask.Kind == SvgValueKind.Value ? context.Document.Resolve(style.Mask.Value) : null);
    }

    /// <summary>Paints one shape, or a text, through its own effects, if any, otherwise directly.</summary>
    /// <param name="element">The shape or text, whose own <c>filter</c>, <c>clip-path</c>, and <c>mask</c> apply.</param>
    /// <param name="localPath">The element's local-space outline; for a text, the union of its runs.</param>
    /// <param name="state">The element's computed state.</param>
    /// <param name="transform">The accumulated transform into pixel space.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the budgets.</param>
    /// <param name="runs">
    ///     The styled runs of a text whose runs differ from <paramref name="state"/>, painted one by one in place of
    ///     <paramref name="localPath"/>; <see langword="null"/> to paint <paramref name="localPath"/> with the state.
    /// </param>
    /// <param name="placesMarkers">
    ///     Whether the element is a <c>line</c>, <c>polyline</c>, <c>polygon</c>, or <c>path</c>, whose markers are part of
    ///     its painting: they are painted, in the order of <c>paint-order</c>, inside the same effects as its fill and stroke.
    /// </param>
    private static void RenderShapeWithEffects(
        SvgElement element,
        Path localPath,
        ModelState state,
        Matrix3x2 transform,
        Context context,
        Scope scope,
        IReadOnlyList<ModelTextRun>? runs = null,
        bool placesMarkers = false)
    {
        // Nothing is painted for a hidden element, so its effects would only work on an empty buffer; a text paints its
        // runs one by one, and each run carries its own visibility
        if (runs is null ? !state.Visible : !runs.Any(run => run.State.Visible))
        {
            return;
        }

        // The markers of a shape are part of what it paints, so its opacity, clip, mask, and filter apply to them too
        var hasMarkers = placesMarkers && HasMarkerReferences(state);
        var effects = ResolveEffects(element, context, scope.MarkerDepth > 0);
        var needsLayer = NeedsOpacityLayer(element, runs, state, hasMarkers);
        if (effects.IsEmpty && !needsLayer)
        {
            RenderShapeOrRuns(localPath, runs, state, transform, context, scope, hasMarkers);
            return;
        }

        RenderShapeEffectsPipeline(effects, localPath, state, transform, context, scope, runs, hasMarkers, needsLayer);
    }

    /// <summary>
    ///     Tells whether an element that paints more than once needs its own layer for an <c>opacity</c> below 1: the fill, the
    ///     stroke, and the markers of a shape (and the runs of a text) are one group, composited once with the opacity, so
    ///     that they do not show through each other (CSS Color 4; SVG 2, Rendering Model). An element that paints once is
    ///     identical with its opacity folded into the paint and needs none.
    /// </summary>
    /// <param name="element">The shape or text; a <c>line</c> has no area to fill.</param>
    /// <param name="runs">The runs of a text, or <see langword="null"/>.</param>
    /// <param name="state">The element's computed state, whose opacity is the product of every opacity not applied yet.</param>
    /// <param name="hasMarkers">Whether the element places markers.</param>
    /// <returns><see langword="true"/> for an opacity strictly between 0 and 1 over more than one paint.</returns>
    private static bool NeedsOpacityLayer(SvgElement element, IReadOnlyList<ModelTextRun>? runs, ModelState state, bool hasMarkers)
    {
        if (!(state.Opacity > 0f && state.Opacity < 1f))
        {
            return false;
        }

        if (runs is { Count: > 1 })
        {
            return true;
        }

        var paints = runs is { Count: 1 } ? runs[0].State : state;
        var operations = (paints.Fill is not SvgPaintNone && element is not SvgLine ? 1 : 0)
            + (paints.Stroke is not SvgPaintNone && paints.StrokeWidth > 0f ? 1 : 0)
            + (hasMarkers ? 1 : 0);
        return operations >= 2;
    }

    /// <summary>Tells whether any of the three marker properties of a state names a marker.</summary>
    /// <param name="state">The shape's computed state.</param>
    /// <returns><see langword="true"/> when a reference is set.</returns>
    private static bool HasMarkerReferences(ModelState state) =>
        state.MarkerStart is not null || state.MarkerMid is not null || state.MarkerEnd is not null;

    /// <summary>
    ///     Tells whether a container needs its own layer for an <c>opacity</c> below 1: with two or more children that
    ///     render, the children are composited as one group with the opacity applied once (CSS Color 4; SVG 2, Rendering
    ///     Model), so that overlapping children do not show through each other. A container with one child that renders
    ///     passes the opacity to it, which is identical, and the child makes a layer when it needs one.
    /// </summary>
    /// <param name="state">The container's computed state, whose opacity is the product of every opacity not applied yet.</param>
    /// <param name="children">The children that are drawn.</param>
    /// <param name="context">The render context, which resolves a <c>use</c>.</param>
    /// <returns><see langword="true"/> for an opacity strictly between 0 and 1 over two or more children that can paint.</returns>
    private static bool NeedsGroupOpacityLayer(ModelState state, IReadOnlyList<SvgNode> children, Context context)
    {
        if (!(state.Opacity > 0f && state.Opacity < 1f))
        {
            return false;
        }

        return children.Where(child => MayPaint(child, state.Visible, context, 0)).Take(2).Count() >= 2;
    }

    /// <summary>
    ///     Tells whether a node can paint anything where it stands, judged from the document alone: a definition, a
    ///     <c>symbol</c> met in place, an element with <c>display: none</c>, a <c>use</c> with no target, a hidden shape, text,
    ///     or image, and a container with nothing that can paint do not count, so they never make a layer.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="inheritedVisible">Whether the <c>visibility</c> inherited from the parent is visible.</param>
    /// <param name="context">The render context, which resolves a <c>use</c>.</param>
    /// <param name="depth">The nesting depth below the container being asked.</param>
    /// <returns><see langword="true"/> when the node may paint.</returns>
    private static bool MayPaint(SvgNode node, bool inheritedVisible, Context context, int depth)
    {
        if (node is not SvgElement element || node is SvgSymbol || IsNonRendering(node) || ComputesToNone(element))
        {
            return false;
        }

        // The walk is bounded by the nesting of the document; past the ceiling the answer that keeps the layer is the safe one
        if (depth >= MaxElementDepth)
        {
            return true;
        }

        var visible = element.Style.Visibility.Kind switch
        {
            SvgValueKind.Value => element.Style.Visibility.Value == SvgVisibility.Visible,
            SvgValueKind.Initial => true,
            _ => inheritedVisible
        };
        switch (element)
        {
            case SvgUse use:
                return use.Href is { } href && context.Document.Find(href.Id) is not null;

            case SvgSwitch switchElement:
                return SelectSwitchChild(switchElement) is { } chosen && MayPaint(chosen, visible, context, depth + 1);

            case SvgContainer container:
                return container.Children.Any(child => MayPaint(child, visible, context, depth + 1));

            case SvgShape or SvgText or SvgImage:
                return visible;

            default:
                return false;
        }
    }

    /// <summary>
    ///     Expands the bounds of a shape by what its stroke reaches beyond the outline: half of the width, and more for the tip
    ///     of a miter join (up to the miter limit) and the corner of a square cap (the square root of 2), so that a layer that
    ///     covers the bounds never cuts a stroke.
    /// </summary>
    /// <param name="bounds">The local-space bounds of the outline.</param>
    /// <param name="outline">The outline, whose segments decide whether there are joins.</param>
    /// <param name="state">The shape's computed state.</param>
    /// <returns>The bounds with the stroke, or <paramref name="bounds"/> when nothing is stroked.</returns>
    private static Rect ExpandBoundsForStroke(Rect bounds, Path outline, ModelState state)
    {
        if (bounds.IsEmpty || state.Stroke is SvgPaintNone || !float.IsFinite(state.StrokeWidth) || state.StrokeWidth <= 0f)
        {
            return bounds;
        }

        // A miter tip only exists where two segments meet
        var reach = 1f;
        if (state.StrokeLineJoin == LineJoin.Miter && float.IsFinite(state.StrokeMiterLimit) &&
            outline.Subpaths.Any(subpath => subpath.IsClosed || subpath.Commands.Count >= 2))
        {
            reach = MathF.Max(reach, state.StrokeMiterLimit);
        }

        if (state.StrokeLineCap == LineCap.Square)
        {
            reach = MathF.Max(reach, MathF.Sqrt(2f));
        }

        var half = state.StrokeWidth * reach / 2f;
        return new Rect(bounds.X - half, bounds.Y - half, bounds.Width + (2f * half), bounds.Height + (2f * half));
    }

    /// <summary>Limits an effects region to a surface: what lies outside it is never seen, so no layer needs to cover it.</summary>
    /// <param name="region">The region in pixels.</param>
    /// <param name="surface">The surface the layer is composited onto.</param>
    /// <returns>The part of the region on the surface, or <see langword="null"/> when none of it is.</returns>
    private static (int X, int Y, int Width, int Height)? ClampRegionToSurface((int X, int Y, int Width, int Height) region, Surface surface)
    {
        var left = Math.Max(region.X, 0);
        var top = Math.Max(region.Y, 0);
        var right = Math.Min(region.X + region.Width, surface.Width);
        var bottom = Math.Min(region.Y + region.Height, surface.Height);
        return right <= left || bottom <= top ? null : (left, top, right - left, bottom - top);
    }

    /// <summary>
    ///     Paints a shape into an offscreen buffer, applies the clip, the mask, and the filter to the buffer, and
    ///     composites it onto the surface with the opacity of the shape applied once, last.
    /// </summary>
    /// <param name="effects">The resolved effects.</param>
    /// <param name="localPath">The shape's local-space outline.</param>
    /// <param name="state">The shape's computed state.</param>
    /// <param name="transform">The accumulated transform into pixel space.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the budgets.</param>
    /// <param name="runs">The runs of a text, or <see langword="null"/>.</param>
    /// <param name="hasMarkers">Whether the markers of the shape are painted with it, inside the buffer.</param>
    /// <param name="needsLayer">Whether the opacity of the element needs a layer of its own.</param>
    /// <remarks>
    ///     The buffer is sized by the region of the filter when there is one, then by the region of the mask, otherwise by
    ///     the painted, stroke-expanded bounds, with the content of the markers. An <c>objectBoundingBox</c> effect on an
    ///     element whose box has no width or no height paints nothing. If no region can be established, or the shared effects
    ///     budget declines the buffers (charged before any is allocated), the shape is painted directly, with its opacity
    ///     folded into its paints; a filter that does not survive its own guard never applies, but a clip or a mask that is
    ///     also present still does. A layer for the opacity alone is limited to the surface.
    /// </remarks>
    private static void RenderShapeEffectsPipeline(
        EffectsSet effects,
        Path localPath,
        ModelState state,
        Matrix3x2 transform,
        Context context,
        Scope scope,
        IReadOnlyList<ModelTextRun>? runs = null,
        bool hasMarkers = false,
        bool needsLayer = false)
    {
        // Two boxes: the object bounding box that objectBoundingBox units map onto, and the painted, stroke-expanded box
        // that sizes a clip-only buffer
        var geometryBounds = localPath.GetBounds();
        var paintedBounds = runs == null
            ? ExpandBoundsForStroke(geometryBounds, localPath, state)
            : ComputeTextRunsBounds(runs);
        if (hasMarkers)
        {
            var markerCount = 0;
            var markerScope = scope with { WorkBudget = new GeometryWorkBudget() };
            if (ComputeMarkerContentLocalBounds(localPath, state, Matrix3x2.Identity, context, markerScope, ref markerCount) is { } markerBounds)
            {
                paintedBounds = paintedBounds.Union(markerBounds);
            }
        }

        if (IsObjectBoundingBoxEffectOnEmptyBox(effects, geometryBounds))
        {
            return;
        }

        var region = ResolveEffectsRegionPixelBounds(effects, geometryBounds, paintedBounds, transform, state);
        if (region != null && effects.IsEmpty)
        {
            region = ClampRegionToSurface(region.Value, context.Surface);
            if (region == null)
            {
                return;
            }
        }

        if (region == null)
        {
            RenderShapeOrRuns(localPath, runs, state, transform, context, scope, hasMarkers);
            return;
        }

        var (pixelX, pixelY, pixelWidth, pixelHeight) = region.Value;

        // A filter that has no primitive, or does not fit the work budget, never applies
        var primitiveCount = effects.Filter == null ? 0 : CountFilterPrimitiveWorkUnits(effects.Filter);
        var filterApplies = effects.Filter != null && primitiveCount != 0 &&
            IsFilterPrimitiveWorkWithinBudget(primitiveCount, pixelWidth, pixelHeight);
        if (!filterApplies && effects.ClipPath == null && effects.Mask == null && !needsLayer)
        {
            RenderShapeOrRuns(localPath, runs, state, transform, context, scope, hasMarkers);
            return;
        }

        // Charge the one buffer of the content plus the buffer of each effect before any of them is allocated
        var workUnits = ComputeEffectsPipelineWorkUnits(
            filterApplies,
            primitiveCount,
            effects.Filter != null && FilterUsesSourceAlpha(effects.Filter),
            effects.ClipPath is not null,
            effects.Mask is not null,
            pixelWidth,
            pixelHeight);
        if (!context.FilterBudget.TryCharge(workUnits))
        {
            RenderShapeOrRuns(localPath, runs, state, transform, context, scope, hasMarkers);
            return;
        }

        context.FilterBudget.RecordSurfaceAllocated(pixelWidth, pixelHeight);
        var content = new Surface(pixelWidth, pixelHeight);
        var localToTemp = transform * Matrix3x2.CreateTranslation(-pixelX, -pixelY);

        // The content is painted fully opaque; the opacity of the shape applies once, to the result
        RenderShapeOrRuns(localPath, runs, state with { Opacity = 1f }, localToTemp, context.WithSurface(content), scope, hasMarkers);
        ApplyEffectsAndComposite(effects, filterApplies, new EffectsTarget(content, geometryBounds, pixelX, pixelY, transform), state, context, scope);
    }
    /// <summary>
    ///     Tells whether an element is not drawn because one of its effects is laid out in <c>objectBoundingBox</c> units and
    ///     its object bounding box has no width or no height.
    /// </summary>
    /// <param name="effects">The resolved effects.</param>
    /// <param name="geometryBounds">The element's local-space object bounding box.</param>
    /// <returns><see langword="true"/> when the box cannot map the unit square and an effect needs it.</returns>
    private static bool IsObjectBoundingBoxEffectOnEmptyBox(EffectsSet effects, Rect geometryBounds)
    {
        // A box with extent on both axes can always be mapped, whatever the units
        if (!geometryBounds.IsEmpty && geometryBounds.Width > 0f && geometryBounds.Height > 0f)
        {
            return false;
        }

        var filterUsesBox = effects.Filter is { } filter && filter.Units != SvgUnits.UserSpaceOnUse;
        var maskUsesBox = effects.Mask is { } mask &&
            (mask.Units != SvgUnits.UserSpaceOnUse || mask.ContentUnits == SvgUnits.ObjectBoundingBox);
        var clipUsesBox = effects.ClipPath is { Units: SvgUnits.ObjectBoundingBox };
        return filterUsesBox || maskUsesBox || clipUsesBox;
    }

    /// <summary>
    ///     Resolves the pixel-space region an effects pipeline allocates its buffer at: the region of the mask when there is
    ///     one, otherwise the painted bounds with no expansion.
    /// </summary>
    /// <param name="effects">The resolved effects.</param>
    /// <param name="geometryBounds">The local-space object bounding box the mask region is laid out on.</param>
    /// <param name="paintedBounds">The stroke-expanded local-space painted bounds of a clip-only application.</param>
    /// <param name="transform">The accumulated transform into pixel space.</param>
    /// <param name="state">The referencing element's state, which resolves a region written with units.</param>
    /// <returns>The region, or <see langword="null"/> when it is not a valid pixel box.</returns>
    private static (int X, int Y, int Width, int Height)? ResolveEffectsRegionPixelBounds(
        EffectsSet effects,
        Rect geometryBounds,
        Rect paintedBounds,
        Matrix3x2 transform,
        ModelState state)
    {
        // A filter's own region wins (it may need to expand beyond the painted bounds), then a mask's, otherwise the plain
        // painted bounds with no expansion
        if (effects.Filter is { } filter)
        {
            var filterRegion = ComputeFilterRegionLocalBounds(filter, geometryBounds, state.Basis);
            return filterRegion == null ? null : ConvertLocalRegionToPixelBounds(filterRegion.Value, transform);
        }

        if (effects.Mask is null)
        {
            return ConvertLocalRegionToPixelBounds(paintedBounds, transform);
        }

        var localRegion = ComputeMaskRegionLocalBounds(effects.Mask, geometryBounds, state.Basis);
        return localRegion == null ? null : ConvertLocalRegionToPixelBounds(localRegion.Value, transform);
    }

    /// <summary>
    ///     Computes the region of a mask in the local space of the bounds, honoring <c>maskUnits</c>, which defaults to
    ///     <c>objectBoundingBox</c> and is distinct from <c>maskContentUnits</c>.
    /// </summary>
    /// <param name="mask">The mask.</param>
    /// <param name="bounds">The referencing element's local-space object bounding box.</param>
    /// <param name="basis">The state that resolves a length written with units or as a percentage.</param>
    /// <returns>The region, or <see langword="null"/> when it has no area or the box cannot map it.</returns>
    private static Rect? ComputeMaskRegionLocalBounds(SvgMask mask, Rect bounds, RenderState basis)
    {
        var isUserSpaceOnUse = mask.Units == SvgUnits.UserSpaceOnUse;

        // Only an objectBoundingBox region needs a box with extent on both axes
        if (!isUserSpaceOnUse && (bounds.IsEmpty || bounds.Width <= 0f || bounds.Height <= 0f))
        {
            return null;
        }

        // The initial values are -10%, -10%, 120%, and 120% in either mode; a coordinate is offset from the origin of
        // the bounds, an extent is not
        var x = RegionValue(mask.X, -0.10f, bounds.X, bounds.Width, isUserSpaceOnUse, basis, PercentageAxis.Horizontal);
        var y = RegionValue(mask.Y, -0.10f, bounds.Y, bounds.Height, isUserSpaceOnUse, basis, PercentageAxis.Vertical);
        var width = RegionValue(mask.Width, 1.20f, 0f, bounds.Width, isUserSpaceOnUse, basis, PercentageAxis.Horizontal);
        var height = RegionValue(mask.Height, 1.20f, 0f, bounds.Height, isUserSpaceOnUse, basis, PercentageAxis.Vertical);
        if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(width) || !float.IsFinite(height) || width <= 0f || height <= 0f)
        {
            return null;
        }

        return new Rect(x, y, width, height);
    }

    /// <summary>Reads one region attribute of a mask.</summary>
    /// <param name="length">The specified length, or <see langword="null"/> when absent.</param>
    /// <param name="defaultFraction">The initial value as a fraction.</param>
    /// <param name="origin">The origin of the bounds on this axis for a coordinate, or 0 for an extent.</param>
    /// <param name="extent">The extent of the bounds on this axis.</param>
    /// <param name="isUserSpaceOnUse">Whether the units are <c>userSpaceOnUse</c>.</param>
    /// <param name="basis">The state supplying the unit and percentage bases.</param>
    /// <param name="axis">The viewport axis a percentage resolves against.</param>
    /// <returns>The local-space coordinate or extent; an unusable value takes the initial one.</returns>
    private static float RegionValue(
        SvgLength? length,
        float defaultFraction,
        float origin,
        float extent,
        bool isUserSpaceOnUse,
        RenderState basis,
        PercentageAxis axis)
    {
        float? resolved = null;
        if (length is { } value)
        {
            // userSpaceOnUse is an absolute length; objectBoundingBox is a fraction of the bounds, where a percentage is
            // a fraction of 1
            resolved = isUserSpaceOnUse
                ? ResolveOptionalLength(value, basis, axis, enforceMagnitude: true)
                : ResolveOptionalLength(value, basis, PercentageAxis.Fraction, enforceMagnitude: false);
        }

        return ComposeEffectRegionValue(resolved, defaultFraction, origin, extent, isUserSpaceOnUse, basis, axis);
    }

    /// <summary>Resolves a length tolerantly: one that does not resolve counts as absent.</summary>
    /// <param name="length">The specified length.</param>
    /// <param name="basis">The state supplying the unit and percentage bases.</param>
    /// <param name="axis">Which basis a percentage resolves against.</param>
    /// <param name="enforceMagnitude">Whether a magnitude beyond the coordinate bound is not valid.</param>
    /// <returns>The user-unit value, or <see langword="null"/> when the length does not resolve.</returns>
    private static float? ResolveOptionalLength(SvgLength length, RenderState basis, PercentageAxis axis, bool enforceMagnitude) =>
        TryResolveSvgLength(length, basis, axis, out var resolved, out _, enforceMagnitude) ? resolved : null;

    /// <summary>
    ///     Evaluates the filter on an already painted buffer, then applies the clip and then the mask to its result, and
    ///     composites that onto the surface with the opacity of the element applied once: the order of CSS Filter Effects 1
    ///     and CSS Masking 1 (the content, with its overflow clip, then the filter, the clip path, the mask, and the opacity).
    /// </summary>
    /// <param name="effects">The resolved effects.</param>
    /// <param name="filterApplies">Whether the filter survived its own primitive-count and region-area guard.</param>
    /// <param name="target">The painted buffer and the geometry that maps it back to its element.</param>
    /// <param name="state">The element's computed state, which supplies its opacity.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the budgets, forwarded to the content of a mask.</param>
    private static void ApplyEffectsAndComposite(EffectsSet effects, bool filterApplies, EffectsTarget target, ModelState state, Context context, Scope scope)
    {
        // The filter comes first: what it produces (a blur, an offset, a flood) is what the clip path and the mask then cut
        var finalSurface = filterApplies ? EvaluateFilterChain(effects.Filter!, target, state, context, scope) : target.Content;
        var filtered = ReferenceEquals(finalSurface, target.Content) ? target : target with { Content = finalSurface };

        // Clip-path is applied before mask
        if (effects.ClipPath is { } clipPath)
        {
            ApplyClipPath(clipPath, filtered, state, context, scope);
        }

        if (effects.Mask is { } mask)
        {
            ApplyMask(mask, filtered, state, context, scope);
        }

        CompositeFilterResultOntoCanvas(finalSurface, target.PixelX, target.PixelY, context.Surface, state.Opacity);
    }

    /// <summary>
    ///     Applies a <c>clipPath</c> as a hard geometric clip to a buffer, in place: every pixel outside the union of the
    ///     clip shapes loses its alpha.
    /// </summary>
    /// <param name="clipPath">The clip path.</param>
    /// <param name="target">The buffer and its geometry.</param>
    /// <param name="state">The referencing element's state; only its viewport and root bases reach the clip content.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the geometry budget.</param>
    /// <remarks>
    ///     As in the former element renderer, only the <c>rect</c>, <c>circle</c>, <c>ellipse</c>, <c>polyline</c>, <c>polygon</c>,
    ///     <c>path</c>, and <c>text</c> children draw the clip, at most <see cref="MaxClipPathShapesPerClipPath"/> of them; a
    ///     <c>line</c>, a group, a <c>use</c>, and a clip of its own on a child have no effect. A child with <c>visibility</c>
    ///     hidden (or a run of a text that is) adds nothing to the clip. Each child establishes its
    ///     cascade from the clip path itself, not from the referencing element, and clips with its own <c>clip-rule</c>,
    ///     which it inherits from the clip path.
    /// </remarks>
    private static void ApplyClipPath(SvgClipPath clipPath, EffectsTarget target, ModelState state, Context context, Scope scope)
    {
        var (content, referenceBounds, pixelX, pixelY, transform) = target;
        var contentTransform = clipPath.Units == SvgUnits.ObjectBoundingBox
            ? ComputeObjectBoundingBoxMap(referenceBounds) * transform
            : transform;
        var localToTemp = contentTransform * Matrix3x2.CreateTranslation(-pixelX, -pixelY);

        context.FilterBudget.RecordSurfaceAllocated(content.Width, content.Height);
        var coverage = new Surface(content.Width, content.Height);
        var clipBaseState = ApplyStyle(ContentState(state, clipPath, context, includeOwner: false), clipPath);

        var shapeCount = 0;
        foreach (var child in clipPath.Children)
        {
            if (shapeCount >= MaxClipPathShapesPerClipPath)
            {
                break;
            }

            // A node the reader keeps only as a tombstone has no style and draws nothing; an element with display: none
            // contributes no clip shape (CSS Masking 1: the clipping path is the union of the shapes that render)
            if (child is not SvgElement element || ComputesToNone(element))
            {
                continue;
            }

            var childState = ApplyStyle(clipBaseState, element);
            if (BuildClipChildPath(element, childState, context, scope) is not { } childPath)
            {
                continue;
            }

            shapeCount++;

            // clip-rule is inherited (CSS Masking 1), so a child takes the rule of its clip path when it specifies none
            PathFiller.Fill(coverage, childPath.Transform(localToTemp), OpaqueWhite, childState.ClipRule);
        }

        ApplyCoverageClip(content, coverage);
    }

    /// <summary>Builds the local-space outline of one direct child of a <c>clipPath</c>.</summary>
    /// <param name="child">The child.</param>
    /// <param name="childState">The child's computed state.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the geometry budget.</param>
    /// <returns>The outline, or <see langword="null"/> when the child is not one that draws a clip.</returns>
    /// <exception cref="InvalidDataException">Thrown when a clip shape holds a deferred fault or exceeds a budget.</exception>
    private static Path? BuildClipChildPath(SvgElement child, ModelState childState, Context context, Scope scope)
    {
        if (child is not (SvgRect or SvgCircle or SvgEllipse or SvgPolyline or SvgPolygon or SvgPath or SvgText))
        {
            return null;
        }

        if (context.Document.Notes.FaultOf(child) is { } fault)
        {
            throw new InvalidDataException(fault);
        }

        // A text clips with the union of its laid-out runs, as it paints; one with no content clips nothing at all
        if (child is SvgText text)
        {
            var characterCount = CountTextCharacters(text);
            if (characterCount == 0)
            {
                return null;
            }

            scope.WorkBudget.Charge(characterCount);
            var runs = LayoutText(text, childState, context, report: true);
            if (runs.Count == 0)
            {
                return Path.Empty;
            }

            // A run with visibility hidden adds nothing to the clipping path (CSS Masking 1: the shapes that render)
            var visibleRuns = runs.FindAll(run => run.State.Visible);
            return visibleRuns.Count == 0 ? null : CombineTextRuns(visibleRuns);
        }

        // The outline is built, and so validated and charged, for a hidden shape too, which adds nothing to the clip
        var shapePath = BuildShapePath((SvgShape)child, childState, scope);
        return childState.Visible ? shapePath : null;
    }

    /// <summary>
    ///     Applies a <c>mask</c> as a luminance mask to a buffer, in place: the alpha of every pixel is scaled by the
    ///     luminance times the alpha of the mask content at the pixel.
    /// </summary>
    /// <param name="mask">The mask.</param>
    /// <param name="target">The buffer and its geometry.</param>
    /// <param name="state">The referencing element's state; only its viewport and root bases reach the mask content.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the budgets.</param>
    /// <remarks>
    ///     The mask content is rendered with the ordinary walk into a fresh buffer of the size of the content buffer, so a
    ///     clip, a mask, and a pattern on mask content work as anywhere. Its cascade starts from the initial values, not from
    ///     the referencing element, and the walk depth is the only guard against a mask that references itself.
    /// </remarks>
    private static void ApplyMask(SvgMask mask, EffectsTarget target, ModelState state, Context context, Scope scope)
    {
        var (content, referenceBounds, pixelX, pixelY, transform) = target;
        var contentTransform = mask.ContentUnits == SvgUnits.ObjectBoundingBox
            ? ComputeObjectBoundingBoxMap(referenceBounds) * transform
            : transform;
        var localToTemp = contentTransform * Matrix3x2.CreateTranslation(-pixelX, -pixelY);

        context.FilterBudget.RecordSurfaceAllocated(content.Width, content.Height);
        var maskSource = new Surface(content.Width, content.Height);
        var maskContext = context.WithSurface(maskSource);
        var maskState = ContentState(state, mask, context, includeOwner: true);

        // Mask content is never reported as a hand-drawn arrowhead
        var childScope = scope.Nested() with { InExcludedContainer = true };
        RenderChildrenDirect(mask.Children, maskState, localToTemp, maskContext, childScope);

        ApplyLuminanceMask(content, maskSource);
    }

    /// <summary>
    ///     Renders the children as one combined unit through the effects pipeline: the group counterpart of
    ///     <see cref="RenderShapeEffectsPipeline"/>, with the same ordering and the same budgets.
    /// </summary>
    /// <param name="effects">The resolved effects of the group or <c>use</c>; at least one applies.</param>
    /// <param name="children">The children that make up the unit.</param>
    /// <param name="state">The computed state of the group.</param>
    /// <param name="childrenTransform">The accumulated transform into pixel space of the group's children.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the budgets at the group.</param>
    /// <param name="frame">
    ///     How the content of a nested <c>svg</c> is placed and drawn, or <see langword="null"/> for the children of a group.
    /// </param>
    /// <remarks>
    ///     The region is sized by a bounds pre-pass over the children, which has its own scratch element counter and
    ///     geometry budget so that it does not charge the ceilings the real pass charges again, and the one shared bounds
    ///     budget so that the pre-passes of nested groups are bounded in aggregate. Every guard that finds no usable region
    ///     paints the children directly, as if the group had no effect.
    /// </remarks>
    private static void RenderGroupWithEffects(
        EffectsSet effects,
        IReadOnlyList<SvgNode> children,
        ModelState state,
        Matrix3x2 childrenTransform,
        Context context,
        Scope scope,
        GroupFrame? frame = null)
    {
        var childScope = scope.Nested();

        // The children are drawn by the group's own walk, or by the viewport of a nested svg, which clips them first; the
        // offset moves the drawing into the buffer of the effects
        void Draw(ModelState drawState, Matrix3x2 offset, Context drawContext)
        {
            if (frame is null)
            {
                RenderChildrenDirect(children, drawState, childrenTransform * offset, drawContext, childScope);
            }
            else
            {
                frame.Draw(drawState, offset, drawContext, childScope);
            }
        }

        var localBounds = ComputeChildrenLocalBounds(children, state, context, childScope);

        // Every tolerant guard below paints each child directly, as if the group had none of its effects
        if (localBounds.Painted.IsEmpty)
        {
            Draw(state, Matrix3x2.Identity, context);
            return;
        }

        // The effects of a nested svg are laid out in the user space of its content, which its position and its viewBox fit
        // make, as a symbol instance's are (Chromium does the same). The overflow clip of the viewport is part of what the
        // element paints, so it limits the painted box
        var geometryBounds = localBounds.Geometry;
        var paintedBounds = localBounds.Painted;
        if (frame?.ViewportClip is { } viewportClip)
        {
            paintedBounds = paintedBounds.Intersect(viewportClip);
            if (paintedBounds.IsEmpty)
            {
                return;
            }
        }

        // An objectBoundingBox effect cannot map a box with no width or no height: the group is not drawn
        if (IsObjectBoundingBoxEffectOnEmptyBox(effects, geometryBounds))
        {
            return;
        }

        var region = ResolveEffectsRegionPixelBounds(effects, geometryBounds, paintedBounds, childrenTransform, state);
        if (region != null && effects.IsEmpty)
        {
            // A layer for the opacity alone only needs to cover the surface
            region = ClampRegionToSurface(region.Value, context.Surface);
            if (region == null)
            {
                return;
            }
        }

        if (region == null)
        {
            Draw(state, Matrix3x2.Identity, context);
            return;
        }

        var (pixelX, pixelY, pixelWidth, pixelHeight) = region.Value;

        // The same guards as a shape: a filter that cannot apply leaves a clip or a mask in force, and nothing at all
        // leaves the children painted directly (with their opacity folded into their paints)
        var primitiveCount = effects.Filter == null ? 0 : CountFilterPrimitiveWorkUnits(effects.Filter);
        var filterApplies = effects.Filter != null && primitiveCount != 0 &&
            IsFilterPrimitiveWorkWithinBudget(primitiveCount, pixelWidth, pixelHeight);
        if (!filterApplies && effects.ClipPath == null && effects.Mask == null && !NeedsGroupOpacityLayer(state, children, context))
        {
            Draw(state, Matrix3x2.Identity, context);
            return;
        }

        var workUnits = ComputeEffectsPipelineWorkUnits(
            filterApplies,
            primitiveCount,
            effects.Filter != null && FilterUsesSourceAlpha(effects.Filter),
            effects.ClipPath is not null,
            effects.Mask is not null,
            pixelWidth,
            pixelHeight);
        if (!context.FilterBudget.TryCharge(workUnits))
        {
            Draw(state, Matrix3x2.Identity, context);
            return;
        }

        context.FilterBudget.RecordSurfaceAllocated(pixelWidth, pixelHeight);
        var content = new Surface(pixelWidth, pixelHeight);

        // Every child is painted fully opaque; the opacity of the group applies once, to the result
        Draw(state with { Opacity = 1f }, Matrix3x2.CreateTranslation(-pixelX, -pixelY), context.WithSurface(content));
        ApplyEffectsAndComposite(effects, filterApplies, new EffectsTarget(content, geometryBounds, pixelX, pixelY, childrenTransform), state, context, childScope);
    }

    /// <summary>
    ///     How the content of a nested <c>svg</c> is drawn inside the effects of the element: inside the clip of its viewport.
    /// </summary>
    /// <param name="ViewportClip">The viewport in the user space of the content when <c>overflow</c> clips to it, otherwise <see langword="null"/>.</param>
    /// <param name="Draw">Draws the content, given the state, the offset into the buffer being drawn on, the context, and the scope.</param>
    private sealed record GroupFrame(
        Rect? ViewportClip,
        Action<ModelState, Matrix3x2, Context, Scope> Draw);

    /// <summary>
    ///     Computes the union of the bounds of every child, in the local space of the group (the relative transform starts
    ///     at the identity), the bounds pre-pass of <see cref="RenderGroupWithEffects"/>.
    /// </summary>
    /// <param name="children">The children whose bounds are combined.</param>
    /// <param name="state">The computed state at the group.</param>
    /// <param name="context">The render context.</param>
    /// <param name="childScope">The scope the children are visited with; its geometry budget is replaced by a scratch one.</param>
    /// <returns>The union of the painted bounds and of the geometry boxes, both empty when nothing paints.</returns>
    private static SubtreeBounds ComputeChildrenLocalBounds(IReadOnlyList<SvgNode> children, ModelState state, Context context, Scope childScope)
    {
        var preRenderElementCount = 0;
        var preRenderScope = childScope with { WorkBudget = new GeometryWorkBudget() };
        var painted = Rect.Empty;
        var geometry = Rect.Empty;
        foreach (var child in children)
        {
            var childBounds = ComputeSubtreeLocalBounds(child, state, Matrix3x2.Identity, context, preRenderScope, ref preRenderElementCount);
            if (childBounds != null)
            {
                painted = painted.Union(childBounds.Value.Painted);
                geometry = geometry.Union(childBounds.Value.Geometry);
            }
        }

        return new SubtreeBounds(painted, geometry);
    }

    /// <summary>
    ///     Computes the painted bounds and the object bounding box of a subtree in the frame that the relative transform maps
    ///     into: a bounds-only mirror of <see cref="RenderNode"/>, which sizes the offscreen buffer of a group with effects.
    /// </summary>
    /// <param name="node">The node whose subtree is measured.</param>
    /// <param name="parentState">The computed state of the parent.</param>
    /// <param name="relativeTransform">The transform from the parent's frame into the caller's frame.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the budgets; the geometry budget is a scratch one.</param>
    /// <param name="totalElements">The scratch count of visited nodes.</param>
    /// <returns>The two boxes, or <see langword="null"/> when the subtree paints nothing.</returns>
    /// <exception cref="InvalidDataException">Thrown when a ceiling is exceeded or a visited node holds a deferred fault.</exception>
    /// <remarks>
    ///     The painted box is the union of every shape's stroke-expanded bounds, with the content of the markers it places;
    ///     the box of objects is the union of the fill geometry only. A <c>text</c> adds its laid-out glyph runs (measured by
    ///     <c>ComputeTextBounds</c>, each run expanded by its own stroke); an <c>image</c> adds nothing to either, since the
    ///     pre-pass does not size it.
    /// </remarks>
    private static SubtreeBounds? ComputeSubtreeLocalBounds(
        SvgNode node,
        ModelState parentState,
        Matrix3x2 relativeTransform,
        Context context,
        Scope scope,
        ref int totalElements)
    {
        // Mirror the guards of the real pass: this pre-pass walks the same subtree and must be bounded by the same ceilings
        if (scope.ElementDepth >= MaxElementDepth)
        {
            throw new InvalidDataException("SVG element nesting exceeds the supported depth.");
        }

        if (totalElements >= MaxTotalRenderedElements)
        {
            throw new InvalidDataException("SVG document resolves to too many total rendered elements.");
        }

        totalElements++;
        context.BoundsBudget.Charge();
        if (context.Overrides.Count > 0 && context.Overrides.TryGetValue(node, out var rewritten))
        {
            node = rewritten;
        }

        if (IsSkipped(node))
        {
            return null;
        }

        var element = (SvgElement)node;
        if (ComputesToNone(element))
        {
            return null;
        }

        var unboxed = IsUnboxed(element);
        if (!unboxed && context.Document.Notes.FaultOf(element) is { } fault)
        {
            throw new InvalidDataException(fault);
        }

        var state = ApplyStyle(parentState, element);
        if (unboxed)
        {
            state = state with { Opacity = parentState.Opacity };
            element = Unbox(element);
        }

        var transform = (element.Transform ?? Matrix3x2.Identity) * relativeTransform;
        if (!IsFiniteTransform(transform))
        {
            return null;
        }

        switch (element)
        {
            case SvgGroup or SvgAnchor:
                return ComputeGroupBounds(element, ((SvgContainer)element).Children, state, transform, context, scope, ref totalElements);

            case SvgSymbol symbol:
                // Never drawn in place, so it measures nothing; an instance is measured with its viewBox fit and, as the
                // viewport clip is only a refinement of the bounds, unclipped
                return scope.Symbol is { } instance
                    ? ComputeGroupBounds(symbol, symbol.Children, state, instance.Fit * transform, context, scope with { Symbol = null }, ref totalElements)
                    : null;

            case SvgSwitch switchElement:
                return SelectSwitchChild(switchElement) is { } chosen
                    ? ComputeGroupBounds(element, [chosen], state, transform, context, scope, ref totalElements)
                    : null;

            case SvgRect or SvgCircle or SvgEllipse:
                return WithVisibility(ShapeBoundsRespectingOwnFilter(element, BuildShapePath((SvgShape)element, state, scope), state, transform, context, scope.MarkerDepth), state);

            case SvgPolyline polyline:
                context.BoundsBudget.ChargeGeometry(polyline.Points.Count);
                return ShapeAndMarkerBounds(polyline, BuildShapePath(polyline, state, scope), state, transform, context, scope, ref totalElements);

            case SvgPolygon polygon:
                context.BoundsBudget.ChargeGeometry(polygon.Points.Count);
                return ShapeAndMarkerBounds(polygon, BuildShapePath(polygon, state, scope), state, transform, context, scope, ref totalElements);

            case SvgPath path:
                context.BoundsBudget.ChargeGeometry(path.D.Count);
                return ShapeAndMarkerBounds(path, BuildShapePath(path, state, scope), state, transform, context, scope, ref totalElements);

            case SvgLine line:
                return ShapeAndMarkerBounds(line, BuildShapePath(line, state, scope), state, transform, context, scope, ref totalElements);

            case SvgUse use:
                return ComputeUseBounds(use, state, transform, context, scope, ref totalElements);

            case SvgNestedSvg nested:
                return ComputeNestedSvgBounds(nested, state, transform, context, scope, ref totalElements);

            case SvgText text:
                return WithVisibility(ComputeTextBounds(text, state, transform, context, scope), state);

            case SvgImage image:
                return WithVisibility(ComputeImageBounds(image, state, transform, context, scope.MarkerDepth), state);

            default:
                // Anything else (the stops of a gradient, a tombstone) paints nothing
                return null;
        }
    }

    /// <summary>
    ///     Takes a hidden element out of the painted box of the pre-pass while it stays in the box of objects: a hidden
    ///     element paints nothing, so no layer needs to cover it, but it still has its place in a bounding box.
    /// </summary>
    /// <param name="bounds">The measured bounds, or <see langword="null"/>.</param>
    /// <param name="state">The element's computed state.</param>
    /// <returns>The bounds, with an empty painted box for a hidden element.</returns>
    private static SubtreeBounds? WithVisibility(SubtreeBounds? bounds, ModelState state) =>
        bounds is { } measured && !state.Visible ? measured with { Painted = Rect.Empty } : bounds;

    /// <summary>
    ///     Computes the bounds of an <c>image</c> for the pre-pass: its placement rectangle, as the paint places it, which is
    ///     both its painted box and its box of objects (a picture has no stroke).
    /// </summary>
    /// <param name="image">The image.</param>
    /// <param name="state">The image's computed state.</param>
    /// <param name="transform">The image's composed transform.</param>
    /// <param name="context">The render context.</param>
    /// <param name="markerDepth">The marker nesting depth.</param>
    /// <returns>The bounds, or <see langword="null"/> when the placement is not positive and finite, as the paint draws nothing then.</returns>
    /// <exception cref="InvalidDataException">Thrown when a length of the image is not valid, as the paint throws it.</exception>
    private static SubtreeBounds? ComputeImageBounds(SvgImage image, ModelState state, Matrix3x2 transform, Context context, int markerDepth)
    {
        var basis = state.Basis;
        var x = ResolveStrict(image.X, "x", basis, PercentageAxis.Horizontal);
        var y = ResolveStrict(image.Y, "y", basis, PercentageAxis.Vertical);
        var width = ResolveOptional(image.Width, "width", basis, PercentageAxis.Horizontal) ?? 0f;
        var height = ResolveOptional(image.Height, "height", basis, PercentageAxis.Vertical) ?? 0f;
        if (!float.IsFinite(width) || !float.IsFinite(height) || width <= 0f || height <= 0f)
        {
            return null;
        }

        var placement = new Rect(x, y, width, height);
        return BoundsRespectingOwnFilter(image, new SubtreeBounds(placement, placement), state, transform, context, markerDepth);
    }

    /// <summary>
    ///     Resolves the <c>filter</c> of an element for the bounds pre-pass, which never resolves the effects of marker
    ///     content, as the paint does not.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="context">The render context.</param>
    /// <param name="markerDepth">The marker nesting depth; above zero the walk is inside marker content.</param>
    /// <returns>The referenced <c>filter</c>, or <see langword="null"/>.</returns>
    private static SvgFilter? ResolveOwnFilter(SvgElement element, Context context, int markerDepth) =>
        markerDepth > 0 || ReferenceEquals(element.Style, SvgStyle.Empty) || element.Style.Filter.Kind != SvgValueKind.Value
            ? null
            : context.Document.Resolve(element.Style.Filter.Value);

    /// <summary>
    ///     Computes the bounds of a group's children, each visited in the frame of the group: relative to the group's own
    ///     local space when the group carries a filter of its own, so the filter region is laid out on the right frame, and
    ///     otherwise already composed with the group's transform.
    /// </summary>
    /// <param name="element">The container whose own filter applies to its children as one unit.</param>
    /// <param name="children">The children to measure.</param>
    /// <param name="state">The group's computed state.</param>
    /// <param name="transform">The group's composed transform.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the budgets at the group.</param>
    /// <param name="totalElements">The scratch count of visited nodes.</param>
    /// <returns>The union of the children's bounds, or <see langword="null"/> when nothing paints.</returns>
    private static SubtreeBounds? ComputeGroupBounds(
        SvgElement element,
        IReadOnlyList<SvgNode> children,
        ModelState state,
        Matrix3x2 transform,
        Context context,
        Scope scope,
        ref int totalElements)
    {
        var ownFilter = ResolveOwnFilter(element, context, scope.MarkerDepth);
        var childRelativeTransform = ownFilter == null ? transform : Matrix3x2.Identity;
        var childScope = scope.Nested();
        var painted = Rect.Empty;
        var geometry = Rect.Empty;
        foreach (var child in children)
        {
            var childBounds = ComputeSubtreeLocalBounds(child, state, childRelativeTransform, context, childScope, ref totalElements);
            if (childBounds != null)
            {
                painted = painted.Union(childBounds.Value.Painted);
                geometry = geometry.Union(childBounds.Value.Geometry);
            }
        }

        if (painted.IsEmpty)
        {
            return null;
        }

        return ownFilter == null
            ? new SubtreeBounds(painted, geometry)
            : ApplyOwnFilterToLocalBounds(ownFilter, new SubtreeBounds(painted, geometry), transform, state);
    }

    /// <summary>
    ///     Computes the bounds of one shape: its stroke-expanded bounds and its geometry box, both transformed, or the
    ///     region of its own filter.
    /// </summary>
    /// <param name="element">The shape, whose own filter widens its bounds.</param>
    /// <param name="localPath">The shape's local-space outline.</param>
    /// <param name="state">The shape's computed state.</param>
    /// <param name="transform">The shape's composed transform.</param>
    /// <param name="context">The render context.</param>
    /// <param name="markerDepth">The marker nesting depth.</param>
    /// <returns>The bounds, or <see langword="null"/> when the painted box is empty.</returns>
    private static SubtreeBounds? ShapeBoundsRespectingOwnFilter(
        SvgElement element,
        Path localPath,
        ModelState state,
        Matrix3x2 transform,
        Context context,
        int markerDepth)
    {
        var geometry = localPath.GetBounds();
        return BoundsRespectingOwnFilter(
            element,
            new SubtreeBounds(ExpandBoundsForStroke(geometry, localPath, state), geometry),
            state,
            transform,
            context,
            markerDepth);
    }

    /// <summary>Transforms local bounds into the caller's frame, replacing the painted box by the region of the element's own filter.</summary>
    /// <param name="element">The element.</param>
    /// <param name="localBounds">The element's local-space bounds.</param>
    /// <param name="state">The element's computed state.</param>
    /// <param name="transform">The element's composed transform.</param>
    /// <param name="context">The render context.</param>
    /// <param name="markerDepth">The marker nesting depth.</param>
    /// <returns>The bounds, or <see langword="null"/> when the painted box is empty.</returns>
    private static SubtreeBounds? BoundsRespectingOwnFilter(
        SvgElement element,
        SubtreeBounds localBounds,
        ModelState state,
        Matrix3x2 transform,
        Context context,
        int markerDepth)
    {
        var ownFilter = ResolveOwnFilter(element, context, markerDepth);
        if (ownFilter == null)
        {
            var painted = localBounds.Painted.Transform(transform);
            return painted.IsEmpty ? null : new SubtreeBounds(painted, localBounds.Geometry.Transform(transform));
        }

        return ApplyOwnFilterToLocalBounds(ownFilter, localBounds, transform, state);
    }

    /// <summary>
    ///     Widens local bounds to the region of the filter the element carries, so an ancestor's offscreen buffer is large
    ///     enough for the filtered result.
    /// </summary>
    /// <param name="filter">The element's own filter.</param>
    /// <param name="localBounds">The element's local-space bounds.</param>
    /// <param name="transform">The element's composed transform.</param>
    /// <param name="state">The element's computed state.</param>
    /// <returns>The transformed bounds, or <see langword="null"/> when nothing paints.</returns>
    /// <remarks>
    ///     A filter with no primitive never changes the output, and a region that is far beyond the coordinate bound is
    ///     certain to be rejected at paint time, so both keep the raw bounds, as the former element renderer does.
    /// </remarks>
    private static SubtreeBounds? ApplyOwnFilterToLocalBounds(SvgFilter filter, SubtreeBounds localBounds, Matrix3x2 transform, ModelState state)
    {
        if (localBounds.Painted.IsEmpty)
        {
            return null;
        }

        var filterLocalRegion = CountFilterPrimitiveWorkUnits(filter) == 0
            ? null
            : ComputeFilterRegionLocalBounds(filter, localBounds.Geometry, state.Basis);
        var isObviouslyDoomed = filterLocalRegion is { } candidateRegion &&
            (MathF.Abs(candidateRegion.X) > MaxCoordinateMagnitude ||
             MathF.Abs(candidateRegion.Y) > MaxCoordinateMagnitude ||
             candidateRegion.Width > MaxCoordinateMagnitude ||
             candidateRegion.Height > MaxCoordinateMagnitude);

        var effectiveLocalBounds = filterLocalRegion == null || isObviouslyDoomed ? localBounds.Painted : filterLocalRegion.Value;
        var transformed = effectiveLocalBounds.Transform(transform);
        return transformed.IsEmpty ? null : new SubtreeBounds(transformed, localBounds.Geometry.Transform(transform));
    }

    /// <summary>Computes the bounds of a <c>text</c> from the same layout as the paint, without reporting.</summary>
    /// <param name="text">The <c>text</c>.</param>
    /// <param name="state">The text's computed state.</param>
    /// <param name="transform">The text's composed transform.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the budgets at the text.</param>
    /// <returns>The bounds, or <see langword="null"/> when the text has no characters or paints nothing.</returns>
    private static SubtreeBounds? ComputeTextBounds(SvgText text, ModelState state, Matrix3x2 transform, Context context, Scope scope)
    {
        var characterCount = CountTextCharacters(text);
        if (characterCount == 0)
        {
            return null;
        }

        // Charged like the paint, subject to the same scratch budgets, and to the cumulative bounds budget as well, since the
        // glyph layout below is proportional to the characters and repeats once per nesting level of filtered groups
        scope.WorkBudget.Charge(characterCount);
        context.BoundsBudget.ChargeGeometry(characterCount);

        // A single run of the text element itself keeps the plain-shape bounds; each other run is expanded by its own stroke
        var runs = LayoutText(text, state, context, report: false);
        if (runs.Count == 0)
        {
            return ShapeBoundsRespectingOwnFilter(text, Path.Empty, state, transform, context, scope.MarkerDepth);
        }

        if (runs.Count == 1 && ReferenceEquals(runs[0].Element, text))
        {
            return ShapeBoundsRespectingOwnFilter(text, runs[0].Path, state, transform, context, scope.MarkerDepth);
        }

        return BoundsRespectingOwnFilter(
            text,
            new SubtreeBounds(ComputeTextRunsBounds(runs), ComputeTextRunsGeometryBounds(runs)),
            state,
            transform,
            context,
            scope.MarkerDepth);
    }

    /// <summary>
    ///     Computes the bounds of a <c>line</c>, <c>polyline</c>, <c>polygon</c>, or <c>path</c> together with the content of
    ///     the markers it places; marker content paints but is not part of the object bounding box.
    /// </summary>
    /// <param name="element">The shape.</param>
    /// <param name="path">The shape's built path.</param>
    /// <param name="state">The shape's computed state.</param>
    /// <param name="transform">The shape's composed transform.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the budgets at the shape.</param>
    /// <param name="totalElements">The scratch count of visited nodes.</param>
    /// <returns>The union of the shape and marker painted bounds with the shape's geometry box, or <see langword="null"/>.</returns>
    private static SubtreeBounds? ShapeAndMarkerBounds(
        SvgElement element,
        Path path,
        ModelState state,
        Matrix3x2 transform,
        Context context,
        Scope scope,
        ref int totalElements)
    {
        var shapeBounds = ShapeBoundsRespectingOwnFilter(element, path, state, transform, context, scope.MarkerDepth);
        if (!state.Visible)
        {
            // A hidden shape draws no markers either
            return WithVisibility(shapeBounds, state);
        }

        var markerBounds = ComputeMarkerContentLocalBounds(path, state, transform, context, scope, ref totalElements);
        if (markerBounds == null)
        {
            return shapeBounds;
        }

        return shapeBounds == null
            ? new SubtreeBounds(markerBounds.Value, Rect.Empty)
            : shapeBounds.Value with { Painted = shapeBounds.Value.Painted.Union(markerBounds.Value) };
    }

    /// <summary>Computes the bounds of a <c>use</c>: those of its resolved target, placed as the real pass places it.</summary>
    /// <param name="use">The <c>use</c>.</param>
    /// <param name="state">The <c>use</c>'s computed state.</param>
    /// <param name="transform">The <c>use</c>'s composed transform.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the budgets at the <c>use</c>.</param>
    /// <param name="totalElements">The scratch count of visited nodes.</param>
    /// <returns>The target's bounds, or <see langword="null"/> when nothing paints.</returns>
    /// <exception cref="InvalidDataException">Thrown when the <c>use</c> nesting is too deep.</exception>
    private static SubtreeBounds? ComputeUseBounds(
        SvgUse use,
        ModelState state,
        Matrix3x2 transform,
        Context context,
        Scope scope,
        ref int totalElements)
    {
        if (scope.UseDepth >= MaxUseDepth)
        {
            throw new InvalidDataException("Exceeded the maximum <use> reference nesting depth.");
        }

        if (use.Href is not { } href || context.Document.Find(href.Id) is not { } target)
        {
            return null;
        }

        var offset = new Vector2(
            ResolveStrict(use.X, "x", state.Basis, PercentageAxis.Horizontal),
            ResolveStrict(use.Y, "y", state.Basis, PercentageAxis.Vertical));
        if (!TryResolveUseTarget(use, target, state, out var symbolInstance, out var viewportOrigin, out var targetState))
        {
            return null;
        }

        // A use that carries its own filter has its target measured in the target's own frame, as a filtered group does
        var useTransform = Matrix3x2.CreateTranslation(offset + viewportOrigin) * transform;
        var ownFilter = ResolveOwnFilter(use, context, scope.MarkerDepth);
        var targetRelativeTransform = ownFilter == null ? useTransform : Matrix3x2.Identity;
        var targetBounds = ComputeSubtreeLocalBounds(
            target, targetState, targetRelativeTransform, context, scope.NestedUse() with { Symbol = symbolInstance, UseViewport = UseViewportOf(use, target) }, ref totalElements);
        if (targetBounds == null)
        {
            return null;
        }

        return ownFilter == null ? targetBounds : ApplyOwnFilterToLocalBounds(ownFilter, targetBounds.Value, useTransform, state);
    }
}
