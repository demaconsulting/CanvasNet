using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Svg.Model;
using static DemaConsulting.CanvasNet.Svg.SvgCodec;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

/// <summary>
///     Renders a typed <see cref="SvgDocument"/> onto a <see cref="Surface"/> with the same semantics, and the same
///     pixels, as <see cref="SvgCodec"/> renders the XML tree of the same document (issue #184, step 3).
/// </summary>
/// <remarks>
///     <para>
///         This is the first part of the port of the element renderer to the typed model. It reuses the
///         <see cref="SvgCodec"/> helpers that never needed an XML element (length resolution, the viewport fit, the
///         shape outlines, the stroke outliner, the budgets) so the pixel code exists once, and walks model nodes where
///         the element renderer walks XML elements. It covers the root viewport and <c>viewBox</c> fit, <c>g</c>,
///         <c>a</c>, <c>switch</c>, <c>symbol</c>, <c>defs</c>, and <c>use</c>, transforms, every basic shape and path
///         data, and fill and stroke with solid colors, linear and radial gradients, dashes, caps, joins, miter limits,
///         opacities, and fill rules. Everything else (text, markers, masks, clip paths, filters, images, patterns,
///         nested <c>svg</c>, font-relative lengths) is reported by <see cref="SvgModelFeatures"/> as not yet ported and
///         is not drawn here.
///     </para>
///     <para>
///         The renderer applies the render budgets of the element renderer (element depth and total elements, the
///         <c>use</c> depth, and the geometry work) and throws the same <see cref="InvalidDataException"/> types. A
///         deferred fault the reader stored on a node is thrown when the walk reaches the node. Production code still
///         loads through <see cref="SvgCodec"/>; this renderer is only used by tests until the port is complete.
///     </para>
///     <para>The class is stateless and thread-safe; every render uses its own context.</para>
/// </remarks>
internal static partial class SvgModelRenderer
{
    /// <summary>Renders a document onto a new surface of the requested size.</summary>
    /// <param name="document">The typed document; must not be null.</param>
    /// <param name="width">The width of the surface in pixels.</param>
    /// <param name="height">The height of the surface in pixels.</param>
    /// <param name="options">The load options, or <see langword="null"/> for the defaults.</param>
    /// <param name="diagnostics">The optional work-counter sink, filled as <see cref="SvgCodec"/> fills it.</param>
    /// <returns>A new surface holding the rasterized document.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="document"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the size is not a valid <see cref="Surface"/> size.</exception>
    /// <exception cref="InvalidDataException">
    ///     Thrown when a node holds a deferred fault, the viewport cannot be fitted, or a render budget is exceeded.
    /// </exception>
    public static Surface Render(
        SvgDocument document,
        int width,
        int height,
        SvgLoadOptions? options = null,
        RenderDiagnostics? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var surface = new Surface(width, height);

        // Any exceptional exit must release the surface that was allocated above
        try
        {
            RenderOnto(document, surface, options, diagnostics);
        }
        catch
        {
            surface.Dispose();
            throw;
        }

        return surface;
    }

    /// <summary>Resolves the viewport, fits it onto the surface, and renders the children of the root.</summary>
    /// <param name="document">The typed document.</param>
    /// <param name="surface">The surface to render onto.</param>
    /// <param name="options">The load options, or <see langword="null"/>.</param>
    /// <param name="diagnostics">The optional work-counter sink.</param>
    private static void RenderOnto(SvgDocument document, Surface surface, SvgLoadOptions? options, RenderDiagnostics? diagnostics)
    {
        var root = document.Root;

        // A malformed root viewBox is a strict fault: the element renderer throws it before anything else
        if (root.Extras?.Fault is { } fault)
        {
            throw new InvalidDataException(fault);
        }

        var (origin, size) = ResolveViewBoxOrSize(root);
        var fitTransform = ComputePreserveAspectRatioFit(origin, size, surface.Width, surface.Height, ToCodecAspectRatio(root.AspectRatio));

        // A tiny positive viewBox can overflow the fit scale; the element renderer rejects it, so does this one
        if (!IsFiniteTransform(fitTransform))
        {
            throw new InvalidDataException(
                "The SVG document's resolved viewBox/width/height produces a non-finite fit transform.");
        }

        // The root's own cascade seeds every descendant; its transform is not applied, as in the element renderer
        var basis = RenderState.Initial with
        {
            ViewportWidth = size.X,
            ViewportHeight = size.Y,
            RootViewportWidth = size.X,
            RootViewportHeight = size.Y
        };
        var rootState = ApplyStyle(ModelState.Initial(basis), root);
        var context = new Context(document, surface, options, diagnostics);
        var scope = new Scope(0, 0, new GeometryWorkBudget());
        foreach (var child in root.Children)
        {
            RenderNode(child, rootState, fitTransform, context, scope);
        }

        context.Hints?.Report();
    }

    /// <summary>Resolves the root's intrinsic origin and size: the <c>viewBox</c>, then <c>width</c> and <c>height</c>, then 300 by 150.</summary>
    /// <param name="root">The root element.</param>
    /// <returns>The origin and size in user units.</returns>
    private static (Vector2 Origin, Vector2 Size) ResolveViewBoxOrSize(SvgRoot root)
    {
        if (root.ViewBox is { } viewBox)
        {
            return (new Vector2(viewBox.X, viewBox.Y), new Vector2(viewBox.Width, viewBox.Height));
        }

        // A percentage or viewport unit has no basis yet (the state carries NaN for it), so it counts as absent
        var sizeState = RenderState.Initial with
        {
            ViewportWidth = float.NaN,
            ViewportHeight = float.NaN,
            RootViewportWidth = float.NaN,
            RootViewportHeight = float.NaN
        };
        var width = ResolveRootLength(root.Width, sizeState);
        var height = ResolveRootLength(root.Height, sizeState);
        if (width is > 0f && height is > 0f)
        {
            return (Vector2.Zero, new Vector2(width.Value, height.Value));
        }

        return (Vector2.Zero, new Vector2(300f, 150f));
    }

    /// <summary>Resolves a root <c>width</c> or <c>height</c> leniently: anything unusable counts as absent.</summary>
    /// <param name="length">The specified length, or <see langword="null"/>.</param>
    /// <param name="state">The root-size state.</param>
    /// <returns>The user-unit value, or <see langword="null"/> when absent or not resolvable.</returns>
    private static float? ResolveRootLength(SvgLength? length, RenderState state) =>
        length is { } value && TryResolveSvgLength(value, state, PercentageAxis.Horizontal, out var resolved, out _, enforceMagnitude: false)
            ? resolved
            : null;

    /// <summary>Converts a model <c>preserveAspectRatio</c> to the codec's identical value.</summary>
    /// <param name="ratio">The model value.</param>
    /// <returns>The codec value; the alignment enumerations list the same ten alignments in the same order.</returns>
    private static PreserveAspectRatio ToCodecAspectRatio(SvgAspectRatio ratio) =>
        new((PreserveAspectRatioAlign)(int)ratio.Align, ratio.Slice);

    /// <summary>The recursion depths and the shared geometry budget threaded through the walk.</summary>
    /// <param name="UseDepth">The current <c>use</c> nesting depth.</param>
    /// <param name="ElementDepth">The current element recursion depth.</param>
    /// <param name="WorkBudget">The shared geometry work budget.</param>
    /// <param name="InSymbol">Whether the walk is inside a <c>symbol</c> met in place, whose shapes never report a hint.</param>
    private readonly record struct Scope(int UseDepth, int ElementDepth, GeometryWorkBudget WorkBudget, bool InSymbol = false)
    {
        /// <summary>Gets this scope one element level deeper.</summary>
        /// <returns>The nested scope.</returns>
        public Scope Nested() => this with { ElementDepth = ElementDepth + 1 };

        /// <summary>Gets this scope one <c>use</c> level and one element level deeper.</summary>
        /// <returns>The nested scope.</returns>
        public Scope NestedUse() => this with { UseDepth = UseDepth + 1, ElementDepth = ElementDepth + 1 };
    }

    /// <summary>The per-render data shared by the whole walk.</summary>
    /// <param name="document">The document, for id resolution.</param>
    /// <param name="surface">The pixel target.</param>
    /// <param name="options">The load options, or <see langword="null"/>.</param>
    /// <param name="diagnostics">The optional work-counter sink.</param>
    private sealed class Context(SvgDocument document, Surface surface, SvgLoadOptions? options, RenderDiagnostics? diagnostics)
    {
        /// <summary>Gets the document.</summary>
        public SvgDocument Document { get; } = document;

        /// <summary>Gets the pixel target.</summary>
        public Surface Surface { get; } = surface;

        /// <summary>Gets the work-counter sink, or <see langword="null"/>.</summary>
        public RenderDiagnostics? Diagnostics { get; } = diagnostics;

        /// <summary>Gets or sets the number of nodes visited so far, charged against the total-element budget.</summary>
        public int TotalElements { get; set; }

        /// <summary>Gets the arrowhead hint collector, or <see langword="null"/> when no hint handler is set.</summary>
        public ArrowheadHintCollector? Hints { get; } = options?.HintHandler is { } handler ? new ArrowheadHintCollector(handler) : null;

        /// <summary>Gets each gradient's resolved stops, computed once per gradient however often it is referenced.</summary>
        public Dictionary<SvgGradient, IReadOnlyList<GradientStop>> GradientStops { get; } = new(ReferenceEqualityComparer.Instance);
    }

    /// <summary>Tells whether a node only defines content for reference and is never drawn in place.</summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> for <c>defs</c>, paint servers, <c>clipPath</c>, <c>mask</c>, <c>marker</c>, and <c>filter</c>.</returns>
    private static bool IsNonRendering(SvgNode node) =>
        node is SvgDefs or SvgPaintServer or SvgClipPath or SvgMask or SvgMarker or SvgFilter;

    /// <summary>Renders one node and, for a container, its children, on top of the inherited state and transform.</summary>
    /// <param name="node">The node.</param>
    /// <param name="parentState">The inherited computed state.</param>
    /// <param name="parentTransform">The accumulated transform of the parent.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the geometry budget.</param>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the nesting or the total of rendered nodes exceeds its budget, when the node holds a deferred
    ///     fault, or when a descendant fails the same way.
    /// </exception>
    private static void RenderNode(SvgNode node, ModelState parentState, Matrix3x2 parentTransform, Context context, Scope scope)
    {
        // Fail fast before recursing further: an unbounded walk would overflow the stack
        if (scope.ElementDepth >= MaxElementDepth)
        {
            throw new InvalidDataException("SVG element nesting exceeds the supported depth.");
        }

        // The only bound that catches non-cyclic exponential use fan-out is the total of visited nodes
        if (context.TotalElements >= MaxTotalRenderedElements)
        {
            throw new InvalidDataException("SVG document resolves to too many total rendered elements.");
        }

        context.TotalElements++;

        // Definitions are never drawn in place, and a deferred fault in them is never thrown
        if (IsNonRendering(node) || node is not SvgElement element)
        {
            return;
        }

        if (element.Extras?.Fault is { } fault)
        {
            throw new InvalidDataException(fault);
        }

        var state = ApplyStyle(parentState, element);
        var transform = (element.Transform ?? Matrix3x2.Identity) * parentTransform;

        // A composed transform can overflow although every factor is finite; the subtree is then skipped
        if (!IsFiniteTransform(transform))
        {
            return;
        }

        switch (element)
        {
            case SvgGroup group:
                RenderChildren(group.Children, state, transform, context, scope);
                break;

            case SvgAnchor anchor:
                RenderChildren(anchor.Children, state, transform, context, scope);
                break;

            case SvgSymbol symbol:
                // A symbol met in place is a plain group, but its shapes never report an arrowhead hint
                RenderChildren(symbol.Children, state, transform, context, scope with { InSymbol = true });
                break;

            case SvgSwitch switchElement:
                if (SelectSwitchChild(switchElement) is { } chosen)
                {
                    RenderChildren([chosen], state, transform, context, scope);
                }

                break;

            case SvgUse use:
                RenderUse(use, state, transform, context, scope);
                break;

            case SvgShape shape:
                RenderShapeNode(shape, state, transform, context, scope);
                break;

            default:
                // Text, images, nested svg, and the stop of a gradient are not drawn by this renderer
                break;
        }
    }

    /// <summary>Renders the children of a container one level deeper.</summary>
    /// <param name="children">The children to draw.</param>
    /// <param name="state">The container's computed state.</param>
    /// <param name="transform">The container's composed transform.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the geometry budget.</param>
    private static void RenderChildren(IReadOnlyList<SvgNode> children, ModelState state, Matrix3x2 transform, Context context, Scope scope)
    {
        var childScope = scope.Nested();
        foreach (var child in children)
        {
            RenderNode(child, state, transform, context, childScope);
        }
    }

    /// <summary>
    ///     Chooses the child a <c>switch</c> draws: the first one that is not a <c>foreignObject</c>, <c>title</c>,
    ///     <c>desc</c>, or <c>metadata</c>, is not a definition, requires no extension (an unknown element keeps its
    ///     conditional-processing attributes for this test), and does not require the <c>Extensibility</c> feature.
    /// </summary>
    /// <param name="switchElement">The <c>switch</c>.</param>
    /// <returns>The chosen child, or <see langword="null"/> when none qualifies.</returns>
    private static SvgNode? SelectSwitchChild(SvgSwitch switchElement)
    {
        foreach (var child in switchElement.Children)
        {
            var conditions = child.Extras?.Conditions;
            if (child is SvgOpaqueElement { Name: "foreignObject" or "title" or "desc" or "metadata" } || IsNonRendering(child) ||
                !string.IsNullOrWhiteSpace(conditions?.RequiredExtensions) ||
                conditions?.RequiredFeatures?.Contains("#Extensibility", StringComparison.Ordinal) == true)
            {
                continue;
            }

            return child;
        }

        return null;
    }

    /// <summary>Renders a <c>use</c> by re-rendering its target in place, offset by its own position.</summary>
    /// <param name="use">The <c>use</c>.</param>
    /// <param name="state">The computed state at the <c>use</c>.</param>
    /// <param name="transform">The composed transform at the <c>use</c>.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the geometry budget.</param>
    /// <exception cref="InvalidDataException">Thrown when the <c>use</c> nesting is too deep.</exception>
    private static void RenderUse(SvgUse use, ModelState state, Matrix3x2 transform, Context context, Scope scope)
    {
        if (scope.UseDepth >= MaxUseDepth)
        {
            throw new InvalidDataException("Exceeded the maximum <use> reference nesting depth.");
        }

        // A dangling or absent reference draws nothing
        if (use.Href is not { } href || context.Document.Find(href.Id) is not { } target)
        {
            return;
        }

        var offset = new Vector2(
            ResolveStrict(use.X, "x", state.Basis, PercentageAxis.Horizontal),
            ResolveStrict(use.Y, "y", state.Basis, PercentageAxis.Vertical));

        // A symbol target establishes a new viewport fitted to its own viewBox
        if (!TryResolveUseTarget(use, target, state, out var viewportFit, out var targetState))
        {
            return;
        }

        var useTransform = viewportFit * Matrix3x2.CreateTranslation(offset) * transform;
        RenderNode(target, targetState, useTransform, context, scope.NestedUse());
    }

    /// <summary>Resolves the nested viewport a <c>use</c> of a <c>symbol</c> establishes.</summary>
    /// <param name="use">The <c>use</c>.</param>
    /// <param name="target">The referenced node; only a <c>symbol</c> is special.</param>
    /// <param name="state">The computed state at the <c>use</c>.</param>
    /// <param name="viewportFit">The transform fitting the symbol's <c>viewBox</c> into its box, or the identity.</param>
    /// <param name="targetState">The state with the symbol's viewport, or <paramref name="state"/> unchanged.</param>
    /// <returns><see langword="false"/> when the symbol's box is not positive and finite, or its fit overflows.</returns>
    private static bool TryResolveUseTarget(SvgUse use, SvgNode target, ModelState state, out Matrix3x2 viewportFit, out ModelState targetState)
    {
        viewportFit = Matrix3x2.Identity;
        targetState = state;
        if (target is not SvgSymbol symbol)
        {
            return true;
        }

        // The use's own size wins over the symbol's, and either falls back to the current viewport
        var basis = state.Basis;
        var width = ResolveOptional(use.Width, "width", basis, PercentageAxis.Horizontal)
            ?? ResolveOptional(symbol.Width, "width", basis, PercentageAxis.Horizontal)
            ?? basis.ViewportWidth;
        var height = ResolveOptional(use.Height, "height", basis, PercentageAxis.Vertical)
            ?? ResolveOptional(symbol.Height, "height", basis, PercentageAxis.Vertical)
            ?? basis.ViewportHeight;
        if (!float.IsFinite(width) || !float.IsFinite(height) || width <= 0f || height <= 0f)
        {
            return false;
        }

        if (symbol.ViewBox is { } viewBox)
        {
            viewportFit = ComputePreserveAspectRatioFit(
                new Vector2(viewBox.X, viewBox.Y),
                new Vector2(viewBox.Width, viewBox.Height),
                width,
                height,
                ToCodecAspectRatio(symbol.AspectRatio));
            if (!IsFiniteTransform(viewportFit))
            {
                return false;
            }
        }

        targetState = state with { Basis = basis with { ViewportWidth = width, ViewportHeight = height } };
        return true;
    }
}
