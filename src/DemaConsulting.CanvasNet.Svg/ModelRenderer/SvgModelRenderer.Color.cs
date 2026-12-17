using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

internal static partial class SvgModelRenderer
{
    /// <summary>
    ///     Computes the <c>color</c> of a node of the document from its place in the document tree: the nearest value
    ///     specified on the node or one of its ancestors, or the initial color.
    /// </summary>
    /// <remarks>
    ///     This is how the colors of content that is reached through a reference (a gradient stop, a filter primitive, the
    ///     content of a marker, a pattern, a mask, or a clip path) are found: such content inherits from its own ancestors,
    ///     not from the element that references it (SVG 2, Paint Servers, Markers; CSS Color 4: <c>color</c> inherits).
    ///     <c>color: currentColor</c> is <c>inherit</c>, which the reader has already made of it.
    /// </remarks>
    /// <param name="document">The document.</param>
    /// <param name="node">The node, or <see langword="null"/> for the initial color.</param>
    /// <param name="host">
    ///     The element that <paramref name="node"/> is a shadow instance under, when it is not in its own place in the
    ///     document, or <see langword="null"/>. A gradient stop reached through <c>href</c> inherits from the referencing
    ///     gradient (SVG 2, Paint Servers 14.1.1), not from the gradient it is written in.
    /// </param>
    /// <returns>The computed <c>color</c>.</returns>
    private static Rgba32 ComputedColor(SvgDocument document, SvgNode? node, SvgNode? host = null)
    {
        for (var current = node; current is not null; current = ParentInContext(document, current, node, host))
        {
            if (current is not SvgElement element)
            {
                continue;
            }

            switch (element.Style.Color.Kind)
            {
                case SvgValueKind.Value:
                    return element.Style.Color.Value;
                case SvgValueKind.Initial:
                    return ModelState.InitialColor;
            }
        }

        return ModelState.InitialColor;
    }

    /// <summary>The parent a node inherits from: the document parent, or the host for the shadow instance itself.</summary>
    /// <param name="document">The document.</param>
    /// <param name="current">The node whose parent is wanted.</param>
    /// <param name="instance">The shadow instance the walk started at.</param>
    /// <param name="host">The host of <paramref name="instance"/>, or <see langword="null"/> when it is in its own place.</param>
    /// <returns>The parent, or <see langword="null"/> at the top.</returns>
    private static SvgNode? ParentInContext(SvgDocument document, SvgNode current, SvgNode? instance, SvgNode? host) =>
        host is not null && ReferenceEquals(current, instance) ? host : document.ParentOf(current);

    /// <summary>
    ///     Resolves a color-valued property that does not inherit (<c>stop-color</c>, <c>flood-color</c>,
    ///     <c>lighting-color</c>) for a node, following <c>inherit</c> to the DOM parent and giving <c>currentColor</c> the
    ///     <c>color</c> of the node itself.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="node">The node the property is used on.</param>
    /// <param name="select">Selects the property of a style.</param>
    /// <param name="initial">The property's initial value.</param>
    /// <param name="host">The element that <paramref name="node"/> is a shadow instance under, or <see langword="null"/>.</param>
    /// <returns>The color, opaque or not as the property says.</returns>
    private static Rgba32 ResolveColorProperty(
        SvgDocument document,
        SvgNode node,
        Func<SvgStyle, SvgValue<Rgba32>> select,
        Rgba32 initial,
        SvgNode? host = null)
    {
        for (var current = node; current is not null; current = ParentInContext(document, current, node, host))
        {
            if (current is not SvgElement element)
            {
                return initial;
            }

            var specified = select(element.Style);
            switch (specified.Kind)
            {
                case SvgValueKind.Value:
                    return specified.Value;
                case SvgValueKind.CurrentColor:
                    // The keyword is inherited as itself and resolves against the color of the element that uses it
                    return ComputedColor(document, node, host);
                case SvgValueKind.Inherit:
                    continue;
                default:
                    return initial;
            }
        }

        return initial;
    }

    /// <summary>
    ///     Starts the cascade of the content of a marker, a pattern, a mask, or a clip path: the initial values, then the
    ///     styles of the content's own ancestors in the document, as the content inherits from them and not from the element
    ///     that references it (SVG 2, Markers and Paint Servers).
    /// </summary>
    /// <param name="outer">The state of the referencing element, which supplies only the viewport and the root bases.</param>
    /// <param name="owner">The marker, pattern, mask, or clip path.</param>
    /// <param name="context">The render context, which holds the document.</param>
    /// <param name="includeOwner">
    ///     Whether the owner's own style is part of the result; a caller that applies the owner's style itself passes
    ///     <see langword="false"/>.
    /// </param>
    /// <returns>The state the content (or the owner's style) is applied on.</returns>
    /// <exception cref="InvalidDataException">Thrown when a length property of an ancestor does not resolve.</exception>
    private static ModelState ContentState(ModelState outer, SvgNode owner, Context context, bool includeOwner)
    {
        var document = context.Document;
        var state = ModelState.InitialWithin(outer);
        List<SvgElement>? chain = null;
        for (var current = includeOwner ? owner : document.ParentOf(owner); current is not null; current = document.ParentOf(current))
        {
            if (current is SvgElement { Style: var style } element && !ReferenceEquals(style, SvgStyle.Empty))
            {
                (chain ??= []).Add(element);
            }
        }

        if (chain is null)
        {
            return state;
        }

        // The ancestors apply from the outermost in
        for (var i = chain.Count - 1; i >= 0; i--)
        {
            state = ApplyStyle(state, chain[i]);
        }

        return state;
    }
}
