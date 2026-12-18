using System.Numerics;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.CanvasNet.Svg.Model;
using static DemaConsulting.CanvasNet.Svg.ModelRenderer.SvgRenderSupport;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

// The nested svg of the model renderer (SVG 2, Structure 5.1 and Coordinate Systems 8): an svg element inside the document
// establishes a new viewport at its x, y, width, and height, maps its viewBox onto it through preserveAspectRatio, and
// clips what it paints to the viewport unless overflow says otherwise. The clip, the layer, and the test that skips it are
// those of a symbol instance; the effects of the element go around the clipped content.
internal static partial class SvgModelRenderer
{
    /// <summary>The <c>width</c> and <c>height</c> a <c>use</c> gives the nested <c>svg</c> it instantiates.</summary>
    /// <param name="Width">The <c>width</c> of the <c>use</c>, or <see langword="null"/> for <c>auto</c>.</param>
    /// <param name="Height">The <c>height</c> of the <c>use</c>, or <see langword="null"/> for <c>auto</c>.</param>
    private readonly record struct UseViewportSize(SvgLength? Width, SvgLength? Height);

    /// <summary>The viewport a nested <c>svg</c> establishes, in the user units of its parent.</summary>
    /// <param name="Origin">The <c>x</c> and <c>y</c> of the viewport.</param>
    /// <param name="Width">The width of the viewport; positive and finite.</param>
    /// <param name="Height">The height of the viewport; positive and finite.</param>
    /// <param name="Fit">The transform from the <c>viewBox</c> space into the viewport, or the identity without a <c>viewBox</c>.</param>
    /// <param name="BasisWidth">The width percentages and viewport units inside the element resolve against.</param>
    /// <param name="BasisHeight">The height percentages and viewport units inside the element resolve against.</param>
    private readonly record struct NestedViewport(Vector2 Origin, float Width, float Height, Matrix3x2 Fit, float BasisWidth, float BasisHeight);

    /// <summary>Gets the size a <c>use</c> gives the target when the target is a nested <c>svg</c>.</summary>
    /// <param name="use">The <c>use</c>.</param>
    /// <param name="target">The referenced node.</param>
    /// <returns>The size of the <c>use</c> for an <c>svg</c> target, otherwise <see langword="null"/>.</returns>
    private static UseViewportSize? UseViewportOf(SvgUse use, SvgNode target) =>
        target is SvgNestedSvg ? new UseViewportSize(use.Width, use.Height) : null;

    /// <summary>Resolves the viewport of a nested <c>svg</c>.</summary>
    /// <param name="svg">The nested <c>svg</c>.</param>
    /// <param name="state">The computed state at the element, whose viewport is the parent's.</param>
    /// <param name="useSize">The size a <c>use</c> gives it, or <see langword="null"/>.</param>
    /// <param name="viewport">The viewport when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when nothing is drawn: a zero size, or a <c>viewBox</c> fit that is not finite.</returns>
    /// <exception cref="InvalidDataException">Thrown when a length of the element is not valid.</exception>
    /// <remarks>
    ///     A <c>width</c> or <c>height</c> that is absent, <c>auto</c>, or negative is 100% of the parent's viewport, and one
    ///     of a <c>use</c> that is not negative wins over the element's own (SVG 2, Geometry 7 and Structure 5.5); a size of zero
    ///     disables rendering. Without a <c>viewBox</c> the percentages inside resolve against the size of the viewport, with one
    ///     against the size of the <c>viewBox</c>.
    /// </remarks>
    private static bool TryResolveNestedViewport(SvgNestedSvg svg, ModelState state, UseViewportSize? useSize, out NestedViewport viewport)
    {
        viewport = default;
        var basis = state.Basis;
        var x = ResolveStrict(svg.X, "x", basis, PercentageAxis.Horizontal);
        var y = ResolveStrict(svg.Y, "y", basis, PercentageAxis.Vertical);
        var width = ResolveViewportSize(useSize?.Width, svg.Width, "width", basis, PercentageAxis.Horizontal, basis.ViewportWidth);
        var height = ResolveViewportSize(useSize?.Height, svg.Height, "height", basis, PercentageAxis.Vertical, basis.ViewportHeight);
        if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(width) || !float.IsFinite(height) || width <= 0f || height <= 0f)
        {
            return false;
        }

        var fit = Matrix3x2.Identity;
        var basisWidth = width;
        var basisHeight = height;
        if (svg.ViewBox is { } viewBox)
        {
            fit = ComputePreserveAspectRatioFit(
                new Vector2(viewBox.X, viewBox.Y),
                new Vector2(viewBox.Width, viewBox.Height),
                width,
                height,
                ToCodecAspectRatio(svg.AspectRatio));
            if (!IsFiniteTransform(fit))
            {
                return false;
            }

            basisWidth = viewBox.Width;
            basisHeight = viewBox.Height;
        }

        viewport = new NestedViewport(new Vector2(x, y), width, height, fit, basisWidth, basisHeight);
        return true;
    }

    /// <summary>Resolves one size of a nested <c>svg</c>: the first of the <c>use</c>'s and the element's own that is valid.</summary>
    /// <param name="useLength">The size of the <c>use</c>, or <see langword="null"/>.</param>
    /// <param name="ownLength">The size of the element, or <see langword="null"/>.</param>
    /// <param name="name">The attribute name, for messages.</param>
    /// <param name="basis">The state the length resolves against.</param>
    /// <param name="axis">The axis a percentage resolves against.</param>
    /// <param name="auto">The value of <c>auto</c>: 100% of the parent's viewport.</param>
    /// <returns>The size in user units.</returns>
    private static float ResolveViewportSize(SvgLength? useLength, SvgLength? ownLength, string name, RenderState basis, PercentageAxis axis, float auto)
    {
        // A negative value is invalid and counts as auto, so the next source is tried
        if (useLength is { } fromUse && ResolveStrict(fromUse, name, basis, axis) is var useValue && useValue >= 0f)
        {
            return useValue;
        }

        if (ownLength is { } own && ResolveStrict(own, name, basis, axis) is var ownValue && ownValue >= 0f)
        {
            return ownValue;
        }

        return auto;
    }

    /// <summary>Gets the state of the content of a nested <c>svg</c>: the element's own, with the viewport it establishes.</summary>
    /// <param name="state">The computed state at the element.</param>
    /// <param name="viewport">The viewport of the element.</param>
    /// <returns>The state the children inherit.</returns>
    private static ModelState NestedContentState(ModelState state, NestedViewport viewport) =>
        state with { Basis = state.Basis with { ViewportWidth = viewport.BasisWidth, ViewportHeight = viewport.BasisHeight } };

    /// <summary>
    ///     Renders a nested <c>svg</c>: its children in the viewport it establishes, clipped to that viewport unless its
    ///     <c>overflow</c> says otherwise, through its own <c>opacity</c>, <c>clip-path</c>, <c>mask</c>, and <c>filter</c>.
    /// </summary>
    /// <param name="svg">The nested <c>svg</c>.</param>
    /// <param name="state">The computed state at the element.</param>
    /// <param name="transform">The composed transform of the element, which includes its own <c>transform</c>.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the budgets at the element; its <c>use</c> size is consumed here.</param>
    /// <exception cref="InvalidDataException">Thrown when a length of the element is not valid or a budget is exceeded.</exception>
    private static void RenderNestedSvg(SvgNestedSvg svg, ModelState state, Matrix3x2 transform, Context context, Scope scope)
    {
        if (!TryResolveNestedViewport(svg, state, scope.UseViewport, out var viewport))
        {
            return;
        }

        // The position moves the viewport inside the element's own frame, and the viewBox maps into the viewport; the effects
        // of the element are laid out in the user space of the content, as those of a symbol instance are
        var viewportToPixel = Matrix3x2.CreateTranslation(viewport.Origin) * transform;
        var contentTransform = viewport.Fit * viewportToPixel;
        if (!IsFiniteTransform(contentTransform))
        {
            return;
        }

        var contentState = NestedContentState(state, viewport);
        var childScope = scope with { UseViewport = null };
        var effects = ResolveEffects(svg, context, scope.MarkerDepth > 0);
        if (effects.IsEmpty && !NeedsGroupOpacityLayer(contentState, svg.Children, context))
        {
            DrawNestedContent(svg, contentState, Matrix3x2.Identity, viewport, viewportToPixel, context, childScope.Nested());
            return;
        }

        // The clip limits the region of the effects, which is laid out in the user space of the content
        Rect? viewportClip = null;
        if (MarkerClipsToViewport(svg, context.Document) && Matrix3x2.Invert(viewport.Fit, out var contentFromViewport))
        {
            viewportClip = new Rect(0f, 0f, viewport.Width, viewport.Height).Transform(contentFromViewport);
        }

        var frame = new GroupFrame(
            viewportClip,
            (drawState, offset, drawContext, drawScope) =>
                DrawNestedContent(svg, drawState, offset, viewport, viewportToPixel, drawContext, drawScope));
        RenderGroupWithEffects(effects, svg.Children, contentState, contentTransform, context, childScope, frame);
    }

    /// <summary>
    ///     Draws the children of a nested <c>svg</c> clipped to its viewport: directly when <c>overflow</c> does not clip or
    ///     nothing reaches outside, otherwise through a layer that is cut to the viewport, as a symbol instance is.
    /// </summary>
    /// <param name="svg">The nested <c>svg</c>.</param>
    /// <param name="contentState">The computed state of the content.</param>
    /// <param name="offset">The transform from pixel space into the buffer drawn on; the identity for the surface itself.</param>
    /// <param name="viewport">The viewport of the element.</param>
    /// <param name="viewportToPixel">The transform from the viewport's top left corner into pixel space.</param>
    /// <param name="context">The render context, whose surface is drawn on.</param>
    /// <param name="childScope">The scope the children are rendered with, already one level deeper.</param>
    /// <remarks>
    ///     When the viewport cannot be represented or the shared effects budget is exhausted the content is drawn unclipped;
    ///     a viewport entirely off the surface draws nothing.
    /// </remarks>
    private static void DrawNestedContent(
        SvgNestedSvg svg,
        ModelState contentState,
        Matrix3x2 offset,
        NestedViewport viewport,
        Matrix3x2 viewportToPixel,
        Context context,
        Scope childScope)
    {
        var toBuffer = viewportToPixel * offset;
        var contentTransform = viewport.Fit * toBuffer;
        var clipViewport = new MarkerViewport(viewport.Width, viewport.Height, viewport.Fit, toBuffer);
        if (!MarkerClipsToViewport(svg, context.Document) || SymbolContentFitsViewport(svg, contentState, clipViewport, context, childScope))
        {
            RenderChildrenDirect(svg.Children, contentState, contentTransform, context, childScope);
            return;
        }

        var plan = PlanMarkerClip(context.Surface, clipViewport, context.FilterBudget);
        switch (plan.Kind)
        {
            case MarkerClipKind.Direct:
                RenderChildrenDirect(svg.Children, contentState, contentTransform, context, childScope);
                return;
            case MarkerClipKind.Nothing:
                return;
        }

        // The content is drawn into a layer that covers the viewport, which is then cut to the viewport and composited
        var layer = AllocateMarkerLayer(plan, context.FilterBudget);
        RenderChildrenDirect(svg.Children, contentState, contentTransform * plan.ToBuffer, context.WithSurface(layer), childScope);
        FinishClippedMarker(layer, plan, clipViewport, context.Surface, context.FilterBudget);
    }

    /// <summary>Computes the bounds of a nested <c>svg</c>: those of its children placed by its viewport.</summary>
    /// <param name="svg">The nested <c>svg</c>.</param>
    /// <param name="state">The computed state at the element.</param>
    /// <param name="transform">The composed transform of the element.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the budgets at the element.</param>
    /// <param name="totalElements">The scratch count of visited nodes.</param>
    /// <returns>The bounds, or <see langword="null"/> when the element or its content paints nothing.</returns>
    private static SubtreeBounds? ComputeNestedSvgBounds(
        SvgNestedSvg svg,
        ModelState state,
        Matrix3x2 transform,
        Context context,
        Scope scope,
        ref int totalElements)
    {
        if (!TryResolveNestedViewport(svg, state, scope.UseViewport, out var viewport))
        {
            return null;
        }

        var viewportToFrame = Matrix3x2.CreateTranslation(viewport.Origin) * transform;
        var contentTransform = viewport.Fit * viewportToFrame;
        if (!IsFiniteTransform(contentTransform))
        {
            return null;
        }

        var bounds = ComputeGroupBounds(
            svg,
            svg.Children,
            NestedContentState(state, viewport),
            contentTransform,
            context,
            scope with { UseViewport = null },
            ref totalElements);

        // What the viewport clips away does not paint; with a filter of its own the bounds are already its region
        if (bounds is { } measured && ResolveOwnFilter(svg, context, scope.MarkerDepth) is null && MarkerClipsToViewport(svg, context.Document))
        {
            var painted = measured.Painted.Intersect(new Rect(0f, 0f, viewport.Width, viewport.Height).Transform(viewportToFrame));
            return painted.IsEmpty ? null : measured with { Painted = painted };
        }

        return bounds;
    }
}
