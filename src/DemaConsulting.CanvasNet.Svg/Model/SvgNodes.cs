using System.Numerics;
using DemaConsulting.CanvasNet.Geometry;

namespace DemaConsulting.CanvasNet.Svg.Model;

/// <summary>A condition set from <c>requiredExtensions</c>, <c>requiredFeatures</c>, and <c>systemLanguage</c>.</summary>
/// <param name="RequiredExtensions">The <c>requiredExtensions</c> text, or <see langword="null"/>.</param>
/// <param name="RequiredFeatures">The <c>requiredFeatures</c> text, or <see langword="null"/>.</param>
/// <param name="SystemLanguage">The <c>systemLanguage</c> text, or <see langword="null"/>.</param>
public sealed record SvgConditions(string? RequiredExtensions, string? RequiredFeatures, string? SystemLanguage);

/// <summary>The raw position-binding attributes (namespace <c>https://demaconsulting.com/canvasnet</c>).</summary>
/// <remarks>
///     CanvasNet's own extension, not part of SVG, so it is never on a node: the load keeps it in the document's
///     <see cref="SvgNotes"/>. The values are the unparsed <c>#imageId selector</c> text; resolving them is the renderer's job.
/// </remarks>
/// <param name="Attributes">The local name (without prefix) and value of every attribute of the namespace, in source order.</param>
internal sealed record SvgPositionBindings(IReadOnlyList<(string Name, string Value)> Attributes)
{
    /// <summary>Gets the <c>cn:x1y1</c> value, or <see langword="null"/>.</summary>
    public string? X1Y1 => Get("x1y1");

    /// <summary>Gets the <c>cn:x2y2</c> value, or <see langword="null"/>.</summary>
    public string? X2Y2 => Get("x2y2");

    /// <summary>Gets the <c>cn:center</c> value, or <see langword="null"/>.</summary>
    public string? Center => Get("center");

    /// <summary>Gets the <c>cn:xy</c> value, or <see langword="null"/>.</summary>
    public string? Xy => Get("xy");

    /// <summary>Gets a value indicating whether no attribute of the namespace is set.</summary>
    public bool IsEmpty => Attributes.Count == 0;

    /// <summary>Gets the value of an attribute.</summary>
    /// <param name="name">The local name.</param>
    /// <returns>The value, or <see langword="null"/> when the attribute is not set.</returns>
    public string? Get(string name)
    {
        foreach (var attribute in Attributes)
        {
            if (attribute.Name == name)
            {
                return attribute.Value;
            }
        }

        return null;
    }

    /// <summary>Removes an attribute.</summary>
    /// <param name="name">The local name.</param>
    /// <returns>The bindings without the attribute; <see langword="null"/> when none is left.</returns>
    public SvgPositionBindings? Without(string name)
    {
        var rest = Attributes.Where(a => a.Name != name).ToArray();
        return rest.Length == 0 ? null : new SvgPositionBindings(rest);
    }

    /// <summary>Rewrites the value of every attribute.</summary>
    /// <param name="map">Maps a value to its replacement.</param>
    /// <returns>The rewritten bindings.</returns>
    public SvgPositionBindings Map(Func<string, string> map) =>
        new([.. Attributes.Select(a => (a.Name, map(a.Value)))]);
}

/// <summary>The base of every node of the typed SVG model; only this assembly derives from it.</summary>
/// <remarks>
///     <para>
///         Nodes are immutable value records, so two documents with the same content compare equal and rewriting
///         passes use <c>with</c>. References between nodes are by id (<see cref="SvgRef{T}"/>), never by pointer.
///         A node holds only what SVG defines: what a load adds (findings, source lines, CanvasNet extensions) is kept
///         beside the tree, in the <see cref="SvgDocument"/>.
///     </para>
///     <para>
///         <b>The set of node kinds may grow.</b> A consumer must not assume the kinds known today are the only ones:
///         a container's children are typed <see cref="SvgNode"/>, and code that walks them handles a kind it does not
///         know (it skips it or copies it unchanged). The model carries a defined subset of SVG; what it does not carry
///         (<c>foreignObject</c>, scripts, animation, unknown and foreign-namespace elements) is dropped when a document is
///         loaded and reported on <see cref="SvgDocument.Diagnostics"/>. A later version may preserve unknown elements with a
///         node such as an <c>SvgUnknownElement</c> derived from <see cref="SvgNode"/>; that is an addition that code written
///         against the base type keeps working with.
///     </para>
/// </remarks>
public abstract record SvgNode
{
    /// <summary>Prevents derivation outside the assembly, keeping the hierarchy closed.</summary>
    private protected SvgNode()
    {
    }

    /// <summary>Gets the <c>id</c>, or <see langword="null"/>.</summary>
    public string? Id { get; init; }

    /// <summary>Gets the <c>class</c> names.</summary>
    public IReadOnlyList<string> Class { get; init => field = SvgList<string>.From(value); } = SvgList<string>.Empty;

    /// <summary>Enumerates the direct child nodes, for walks such as the document's id index.</summary>
    /// <returns>The children in document order; none for a leaf.</returns>
    internal virtual IEnumerable<SvgNode> GetChildren() => [];

    /// <summary>Enumerates this node and every node below it in document order.</summary>
    /// <remarks>
    ///     The walk is iterative, so a deep tree cannot overflow the stack. It reaches the children of containers, text,
    ///     gradients, patterns, filters, and light sources.
    /// </remarks>
    /// <returns>This node first, then its descendants, parents before their children.</returns>
    public IEnumerable<SvgNode> DescendantsAndSelf()
    {
        var stack = new Stack<SvgNode>();
        stack.Push(this);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            yield return node;

            // Push the children in reverse so the earlier sibling is visited first
            var children = node.GetChildren().ToArray();
            for (var i = children.Length - 1; i >= 0; i--)
            {
                stack.Push(children[i]);
            }
        }
    }
}

/// <summary>A node that carries style, a transform, and <c>xml:space</c>.</summary>
public abstract record SvgElement : SvgNode
{
    /// <summary>Prevents derivation outside the assembly, keeping the hierarchy closed.</summary>
    private protected SvgElement()
    {
    }

    /// <summary>Gets the interned, cascade-resolved style.</summary>
    public SvgStyle Style { get; init; } = SvgStyle.Empty;

    /// <summary>Gets the composed <c>transform</c>, or <see langword="null"/> for the identity.</summary>
    public Matrix3x2? Transform { get; init; }

    /// <summary>Gets the <c>xml:space</c>, or <see langword="null"/> when not specified.</summary>
    public SvgXmlSpace? Space { get; init; }

    /// <summary>Gets the text of the first <c>title</c> child, the accessible name, or <see langword="null"/>.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the text of the first <c>desc</c> child, the accessible description, or <see langword="null"/>.</summary>
    public string? Description { get; init; }

    /// <summary>Gets the conditional-processing attributes, or <see langword="null"/>.</summary>
    public SvgConditions? Conditions { get; init; }
}

/// <summary>An element with child nodes.</summary>
public abstract record SvgContainer : SvgElement
{
    /// <summary>Prevents derivation outside the assembly, keeping the hierarchy closed.</summary>
    private protected SvgContainer()
    {
    }

    /// <summary>Gets the children in document order.</summary>
    public IReadOnlyList<SvgNode> Children { get; init => field = SvgList<SvgNode>.From(value); } = SvgList<SvgNode>.Empty;

    /// <inheritdoc/>
    internal override IEnumerable<SvgNode> GetChildren() => Children;
}

/// <summary>The root <c>svg</c> element: the viewport.</summary>
public sealed record SvgRoot : SvgContainer
{
    /// <summary>Gets the <c>width</c>, or <see langword="null"/>.</summary>
    public SvgLength? Width { get; init; }

    /// <summary>Gets the <c>height</c>, or <see langword="null"/>.</summary>
    public SvgLength? Height { get; init; }

    /// <summary>Gets the <c>viewBox</c>, or <see langword="null"/>.</summary>
    public SvgViewBox? ViewBox { get; init; }

    /// <summary>
    ///     Gets the <c>preserveAspectRatio</c>, or <see langword="null"/> when it is not specified, which means
    ///     <c>xMidYMid meet</c>; an <c>image</c> that shows this document with <c>defer</c> takes the aspect ratio of the
    ///     document only when it states one (SVG 1.1, 5.4).
    /// </summary>
    public SvgAspectRatio? AspectRatio { get; init; }
}

/// <summary>A <c>g</c> group.</summary>
public sealed record SvgGroup : SvgContainer;

/// <summary>An <c>a</c> link, drawn as a group.</summary>
public sealed record SvgAnchor : SvgContainer;

/// <summary>A <c>switch</c>, which draws its first acceptable child.</summary>
public sealed record SvgSwitch : SvgContainer;

/// <summary>A <c>defs</c> container of referenced, never directly drawn, content.</summary>
public sealed record SvgDefs : SvgContainer;

/// <summary>A <c>symbol</c>, instantiated through <c>use</c>.</summary>
public sealed record SvgSymbol : SvgContainer
{
    /// <summary>Gets the <c>viewBox</c>, or <see langword="null"/>.</summary>
    public SvgViewBox? ViewBox { get; init; }

    /// <summary>Gets the <c>preserveAspectRatio</c>.</summary>
    public SvgAspectRatio AspectRatio { get; init; } = SvgAspectRatio.Default;

    /// <summary>Gets the <c>x</c>, or <see langword="null"/>: the offset of the viewport an instance establishes (SVG 2).</summary>
    public SvgLength? X { get; init; }

    /// <summary>Gets the <c>y</c>, or <see langword="null"/>.</summary>
    public SvgLength? Y { get; init; }

    /// <summary>Gets the <c>width</c>, or <see langword="null"/>.</summary>
    public SvgLength? Width { get; init; }

    /// <summary>Gets the <c>height</c>, or <see langword="null"/>.</summary>
    public SvgLength? Height { get; init; }
}

/// <summary>A nested <c>svg</c>: it establishes a new viewport, at its <c>x</c>, <c>y</c>, <c>width</c>, and <c>height</c> (SVG 2, Structure).</summary>
public sealed record SvgNestedSvg : SvgContainer
{
    /// <summary>Gets the <c>x</c>.</summary>
    public SvgLength X { get; init; }

    /// <summary>Gets the <c>y</c>.</summary>
    public SvgLength Y { get; init; }

    /// <summary>Gets the <c>width</c>, or <see langword="null"/>.</summary>
    public SvgLength? Width { get; init; }

    /// <summary>Gets the <c>height</c>, or <see langword="null"/>.</summary>
    public SvgLength? Height { get; init; }

    /// <summary>Gets the <c>viewBox</c>, or <see langword="null"/>.</summary>
    public SvgViewBox? ViewBox { get; init; }

    /// <summary>Gets the <c>preserveAspectRatio</c>.</summary>
    public SvgAspectRatio AspectRatio { get; init; } = SvgAspectRatio.Default;
}

/// <summary>A <c>use</c> instance, stored un-expanded.</summary>
public sealed record SvgUse : SvgElement
{
    /// <summary>Gets the same-document target, or <see langword="null"/> when absent or not a fragment.</summary>
    public SvgRef<SvgNode>? Href { get; init; }

    /// <summary>Gets the <c>x</c>.</summary>
    public SvgLength X { get; init; }

    /// <summary>Gets the <c>y</c>.</summary>
    public SvgLength Y { get; init; }

    /// <summary>Gets the <c>width</c>, or <see langword="null"/>.</summary>
    public SvgLength? Width { get; init; }

    /// <summary>Gets the <c>height</c>, or <see langword="null"/>.</summary>
    public SvgLength? Height { get; init; }
}

/// <summary>A basic shape or path.</summary>
public abstract record SvgShape : SvgElement
{
    /// <summary>Prevents derivation outside the assembly, keeping the hierarchy closed.</summary>
    private protected SvgShape()
    {
    }
}

/// <summary>A <c>rect</c>.</summary>
public sealed record SvgRect : SvgShape
{
    /// <summary>Gets the <c>x</c>.</summary>
    public SvgLength X { get; init; }

    /// <summary>Gets the <c>y</c>.</summary>
    public SvgLength Y { get; init; }

    /// <summary>Gets the <c>width</c>.</summary>
    public SvgLength Width { get; init; }

    /// <summary>Gets the <c>height</c>.</summary>
    public SvgLength Height { get; init; }

    /// <summary>Gets the <c>rx</c>, or <see langword="null"/> for <c>auto</c>.</summary>
    public SvgLength? Rx { get; init; }

    /// <summary>Gets the <c>ry</c>, or <see langword="null"/> for <c>auto</c>.</summary>
    public SvgLength? Ry { get; init; }
}

/// <summary>A <c>circle</c>.</summary>
public sealed record SvgCircle : SvgShape
{
    /// <summary>Gets the <c>cx</c>.</summary>
    public SvgLength Cx { get; init; }

    /// <summary>Gets the <c>cy</c>.</summary>
    public SvgLength Cy { get; init; }

    /// <summary>Gets the <c>r</c>.</summary>
    public SvgLength R { get; init; }
}

/// <summary>An <c>ellipse</c>.</summary>
public sealed record SvgEllipse : SvgShape
{
    /// <summary>Gets the <c>cx</c>.</summary>
    public SvgLength Cx { get; init; }

    /// <summary>Gets the <c>cy</c>.</summary>
    public SvgLength Cy { get; init; }

    /// <summary>Gets the <c>rx</c>, or <see langword="null"/> for <c>auto</c>.</summary>
    public SvgLength? Rx { get; init; }

    /// <summary>Gets the <c>ry</c>, or <see langword="null"/> for <c>auto</c>.</summary>
    public SvgLength? Ry { get; init; }
}

/// <summary>A <c>line</c>.</summary>
public sealed record SvgLine : SvgShape
{
    /// <summary>Gets the <c>x1</c>.</summary>
    public SvgLength X1 { get; init; }

    /// <summary>Gets the <c>y1</c>.</summary>
    public SvgLength Y1 { get; init; }

    /// <summary>Gets the <c>x2</c>.</summary>
    public SvgLength X2 { get; init; }

    /// <summary>Gets the <c>y2</c>.</summary>
    public SvgLength Y2 { get; init; }
}

/// <summary>A <c>polyline</c>.</summary>
public sealed record SvgPolyline : SvgShape
{
    /// <summary>Gets the points; a trailing unpaired number is dropped.</summary>
    public IReadOnlyList<Vector2> Points { get; init => field = SvgList<Vector2>.From(value); } = SvgList<Vector2>.Empty;
}

/// <summary>A <c>polygon</c>.</summary>
public sealed record SvgPolygon : SvgShape
{
    /// <summary>Gets the points; a trailing unpaired number is dropped.</summary>
    public IReadOnlyList<Vector2> Points { get; init => field = SvgList<Vector2>.From(value); } = SvgList<Vector2>.Empty;
}

/// <summary>A <c>path</c>.</summary>
public sealed record SvgPath : SvgShape
{
    /// <summary>Gets the parsed geometry.</summary>
    public SvgPathData D { get; init; } = SvgPathData.Empty;
}

/// <summary>The position lists and length adjustment shared by <c>text</c>, <c>tspan</c>, and <c>textPath</c>.</summary>
public sealed record SvgTextPosition
{
    /// <summary>Gets the position with every list empty.</summary>
    public static SvgTextPosition Empty { get; } = new();

    /// <summary>Gets the <c>x</c> list.</summary>
    public IReadOnlyList<SvgLength> X { get; init => field = SvgList<SvgLength>.From(value); } = SvgList<SvgLength>.Empty;

    /// <summary>Gets the <c>y</c> list.</summary>
    public IReadOnlyList<SvgLength> Y { get; init => field = SvgList<SvgLength>.From(value); } = SvgList<SvgLength>.Empty;

    /// <summary>Gets the <c>dx</c> list.</summary>
    public IReadOnlyList<SvgLength> Dx { get; init => field = SvgList<SvgLength>.From(value); } = SvgList<SvgLength>.Empty;

    /// <summary>Gets the <c>dy</c> list.</summary>
    public IReadOnlyList<SvgLength> Dy { get; init => field = SvgList<SvgLength>.From(value); } = SvgList<SvgLength>.Empty;

    /// <summary>Gets the <c>rotate</c> list in degrees.</summary>
    public IReadOnlyList<float> Rotate { get; init => field = SvgList<float>.From(value); } = SvgList<float>.Empty;

    /// <summary>Gets the <c>textLength</c>, or <see langword="null"/>.</summary>
    public SvgLength? TextLength { get; init; }
}

/// <summary>A <c>text</c> element.</summary>
public sealed record SvgText : SvgElement
{
    /// <summary>Gets the position lists.</summary>
    public SvgTextPosition Position { get; init; } = SvgTextPosition.Empty;

    /// <summary>Gets the content: <see cref="SvgTextRun"/>, <see cref="SvgTspan"/>, and <see cref="SvgTextPath"/> nodes.</summary>
    public IReadOnlyList<SvgNode> Content { get; init => field = SvgList<SvgNode>.From(value); } = SvgList<SvgNode>.Empty;

    /// <inheritdoc/>
    internal override IEnumerable<SvgNode> GetChildren() => Content;
}

/// <summary>A run of character data inside text, kept raw: white space collapse is a render-time rule.</summary>
/// <param name="Raw">The characters exactly as read.</param>
public sealed record SvgTextRun(string Raw) : SvgNode;

/// <summary>A <c>tspan</c> element, or an <c>a</c> inside text, which is laid out as a <c>tspan</c>.</summary>
public sealed record SvgTspan : SvgElement
{
    /// <summary>Gets a value indicating whether the element is an <c>a</c> link rather than a <c>tspan</c>.</summary>
    public bool Anchor { get; init; }

    /// <summary>Gets the position lists.</summary>
    public SvgTextPosition Position { get; init; } = SvgTextPosition.Empty;

    /// <summary>Gets the content.</summary>
    public IReadOnlyList<SvgNode> Content { get; init => field = SvgList<SvgNode>.From(value); } = SvgList<SvgNode>.Empty;

    /// <inheritdoc/>
    internal override IEnumerable<SvgNode> GetChildren() => Content;
}

/// <summary>A <c>textPath</c> element: modeled so it round-trips; the renderer still reports it unsupported.</summary>
public sealed record SvgTextPath : SvgElement
{
    /// <summary>Gets the path the text follows, or <see langword="null"/>.</summary>
    public SvgRef<SvgPath>? Href { get; init; }

    /// <summary>Gets the <c>startOffset</c>, or <see langword="null"/>.</summary>
    public SvgLength? StartOffset { get; init; }

    /// <summary>Gets the position lists (<c>textLength</c> only is meaningful).</summary>
    public SvgTextPosition Position { get; init; } = SvgTextPosition.Empty;

    /// <summary>Gets the content.</summary>
    public IReadOnlyList<SvgNode> Content { get; init => field = SvgList<SvgNode>.From(value); } = SvgList<SvgNode>.Empty;

    /// <inheritdoc/>
    internal override IEnumerable<SvgNode> GetChildren() => Content;
}

/// <summary>An <c>image</c> element.</summary>
public sealed record SvgImage : SvgElement
{
    /// <summary>Gets the <c>x</c>.</summary>
    public SvgLength X { get; init; }

    /// <summary>Gets the <c>y</c>.</summary>
    public SvgLength Y { get; init; }

    /// <summary>Gets the <c>width</c>, or <see langword="null"/>.</summary>
    public SvgLength? Width { get; init; }

    /// <summary>Gets the <c>height</c>, or <see langword="null"/>.</summary>
    public SvgLength? Height { get; init; }

    /// <summary>Gets the <c>preserveAspectRatio</c>; its <see cref="SvgAspectRatio.Defer"/> flag is the <c>defer</c> keyword.</summary>
    public SvgAspectRatio AspectRatio { get; init; } = SvgAspectRatio.Default;

    /// <summary>Gets the <c>href</c>, or <see langword="null"/>.</summary>
    public SvgHref? Href { get; init; }
}

/// <summary>A paint server: a gradient or a pattern.</summary>
public abstract record SvgPaintServer : SvgElement
{
    /// <summary>Prevents derivation outside the assembly, keeping the hierarchy closed.</summary>
    private protected SvgPaintServer()
    {
    }
}

/// <summary>A gradient spread method.</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgSpread
{
    /// <summary><c>pad</c>.</summary>
    Pad,

    /// <summary><c>reflect</c>.</summary>
    Reflect,

    /// <summary><c>repeat</c>.</summary>
    Repeat,
}

/// <summary>A gradient <c>stop</c>.</summary>
public sealed record SvgStop : SvgElement
{
    /// <summary>Gets the offset along the gradient vector, clamped to 0 to 1.</summary>
    public float Offset { get; init; }
}

/// <summary>The part a linear or radial gradient shares.</summary>
public abstract record SvgGradient : SvgPaintServer
{
    /// <summary>Prevents derivation outside the assembly, keeping the hierarchy closed.</summary>
    private protected SvgGradient()
    {
    }

    /// <summary>Gets the <c>gradientUnits</c>, or <see langword="null"/> to inherit from the template.</summary>
    public SvgUnits? Units { get; init; }

    /// <summary>Gets the <c>gradientTransform</c>, or <see langword="null"/>.</summary>
    public Matrix3x2? GradientTransform { get; init; }

    /// <summary>Gets the <c>spreadMethod</c>, or <see langword="null"/> to inherit from the template.</summary>
    public SvgSpread? Spread { get; init; }

    /// <summary>Gets the template gradient, or <see langword="null"/>.</summary>
    public SvgRef<SvgGradient>? Template { get; init; }

    /// <summary>Gets the stops.</summary>
    public IReadOnlyList<SvgStop> Stops { get; init => field = SvgList<SvgStop>.From(value); } = SvgList<SvgStop>.Empty;

    /// <inheritdoc/>
    internal override IEnumerable<SvgNode> GetChildren() => Stops;
}

/// <summary>A <c>linearGradient</c>.</summary>
public sealed record SvgLinearGradient : SvgGradient
{
    /// <summary>Gets the <c>x1</c>, or <see langword="null"/>.</summary>
    public SvgLength? X1 { get; init; }

    /// <summary>Gets the <c>y1</c>, or <see langword="null"/>.</summary>
    public SvgLength? Y1 { get; init; }

    /// <summary>Gets the <c>x2</c>, or <see langword="null"/>.</summary>
    public SvgLength? X2 { get; init; }

    /// <summary>Gets the <c>y2</c>, or <see langword="null"/>.</summary>
    public SvgLength? Y2 { get; init; }
}

/// <summary>A <c>radialGradient</c>.</summary>
public sealed record SvgRadialGradient : SvgGradient
{
    /// <summary>Gets the <c>cx</c>, or <see langword="null"/>.</summary>
    public SvgLength? Cx { get; init; }

    /// <summary>Gets the <c>cy</c>, or <see langword="null"/>.</summary>
    public SvgLength? Cy { get; init; }

    /// <summary>Gets the <c>r</c>, or <see langword="null"/>.</summary>
    public SvgLength? R { get; init; }

    /// <summary>Gets the <c>fx</c>, or <see langword="null"/>.</summary>
    public SvgLength? Fx { get; init; }

    /// <summary>Gets the <c>fy</c>, or <see langword="null"/>.</summary>
    public SvgLength? Fy { get; init; }

    /// <summary>Gets the <c>fr</c>, or <see langword="null"/>.</summary>
    public SvgLength? Fr { get; init; }
}

/// <summary>A <c>pattern</c> paint server.</summary>
public sealed record SvgPattern : SvgPaintServer
{
    /// <summary>Gets the <c>x</c>, or <see langword="null"/>.</summary>
    public SvgLength? X { get; init; }

    /// <summary>Gets the <c>y</c>, or <see langword="null"/>.</summary>
    public SvgLength? Y { get; init; }

    /// <summary>Gets the <c>width</c>, or <see langword="null"/>.</summary>
    public SvgLength? Width { get; init; }

    /// <summary>Gets the <c>height</c>, or <see langword="null"/>.</summary>
    public SvgLength? Height { get; init; }

    /// <summary>Gets the <c>patternUnits</c>, or <see langword="null"/>.</summary>
    public SvgUnits? Units { get; init; }

    /// <summary>Gets the <c>patternContentUnits</c>, or <see langword="null"/>.</summary>
    public SvgUnits? ContentUnits { get; init; }

    /// <summary>Gets the <c>patternTransform</c>, or <see langword="null"/>.</summary>
    public Matrix3x2? PatternTransform { get; init; }

    /// <summary>Gets the <c>viewBox</c>, or <see langword="null"/>.</summary>
    public SvgViewBox? ViewBox { get; init; }

    /// <summary>Gets the <c>preserveAspectRatio</c>, or <see langword="null"/> when not specified.</summary>
    public SvgAspectRatio? AspectRatio { get; init; }

    /// <summary>Gets the template pattern, or <see langword="null"/>.</summary>
    public SvgRef<SvgPattern>? Template { get; init; }

    /// <summary>Gets the tile content.</summary>
    public IReadOnlyList<SvgNode> Children { get; init => field = SvgList<SvgNode>.From(value); } = SvgList<SvgNode>.Empty;

    /// <inheritdoc/>
    internal override IEnumerable<SvgNode> GetChildren() => Children;
}

/// <summary>A <c>clipPath</c>.</summary>
public sealed record SvgClipPath : SvgContainer
{
    /// <summary>Gets the <c>clipPathUnits</c>, or <see langword="null"/>.</summary>
    public SvgUnits? Units { get; init; }
}

/// <summary>A <c>mask</c>.</summary>
public sealed record SvgMask : SvgContainer
{
    /// <summary>Gets the <c>maskUnits</c>, or <see langword="null"/>.</summary>
    public SvgUnits? Units { get; init; }

    /// <summary>Gets the <c>maskContentUnits</c>, or <see langword="null"/>.</summary>
    public SvgUnits? ContentUnits { get; init; }

    /// <summary>Gets the <c>x</c>, or <see langword="null"/>.</summary>
    public SvgLength? X { get; init; }

    /// <summary>Gets the <c>y</c>, or <see langword="null"/>.</summary>
    public SvgLength? Y { get; init; }

    /// <summary>Gets the <c>width</c>, or <see langword="null"/>.</summary>
    public SvgLength? Width { get; init; }

    /// <summary>Gets the <c>height</c>, or <see langword="null"/>.</summary>
    public SvgLength? Height { get; init; }
}

/// <summary>The <c>markerUnits</c> of a marker.</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgMarkerUnits
{
    /// <summary><c>strokeWidth</c>.</summary>
    StrokeWidth,

    /// <summary><c>userSpaceOnUse</c>.</summary>
    UserSpaceOnUse,
}

/// <summary>The kind of a marker's <c>orient</c>.</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgOrientKind
{
    /// <summary>A fixed angle.</summary>
    Angle,

    /// <summary><c>auto</c>.</summary>
    Auto,

    /// <summary><c>auto-start-reverse</c>.</summary>
    AutoStartReverse,
}

/// <summary>A marker's <c>orient</c>.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Degrees">The angle in degrees when <paramref name="Kind"/> is <see cref="SvgOrientKind.Angle"/>; an angle written in another unit is converted.</param>
public readonly record struct SvgOrient(SvgOrientKind Kind, float Degrees);

/// <summary>A <c>marker</c>.</summary>
public sealed record SvgMarker : SvgContainer
{
    /// <summary>Gets the <c>refX</c>.</summary>
    public SvgLength RefX { get; init; }

    /// <summary>Gets the <c>refY</c>.</summary>
    public SvgLength RefY { get; init; }

    /// <summary>Gets the <c>markerWidth</c>, or <see langword="null"/>.</summary>
    public SvgLength? MarkerWidth { get; init; }

    /// <summary>Gets the <c>markerHeight</c>, or <see langword="null"/>.</summary>
    public SvgLength? MarkerHeight { get; init; }

    /// <summary>Gets the <c>markerUnits</c>, or <see langword="null"/>.</summary>
    public SvgMarkerUnits? MarkerUnits { get; init; }

    /// <summary>Gets the <c>orient</c>, or <see langword="null"/>.</summary>
    public SvgOrient? Orient { get; init; }

    /// <summary>Gets the <c>viewBox</c>, or <see langword="null"/>.</summary>
    public SvgViewBox? ViewBox { get; init; }

    /// <summary>Gets the <c>preserveAspectRatio</c>.</summary>
    public SvgAspectRatio AspectRatio { get; init; } = SvgAspectRatio.Default;
}
