using System.Numerics;
using DemaConsulting.CanvasNet.Geometry;

namespace DemaConsulting.CanvasNet.Svg.Model;

/// <summary>A condition set from <c>requiredExtensions</c>, <c>requiredFeatures</c>, and <c>systemLanguage</c>.</summary>
/// <param name="RequiredExtensions">The <c>requiredExtensions</c> text, or <see langword="null"/>.</param>
/// <param name="RequiredFeatures">The <c>requiredFeatures</c> text, or <see langword="null"/>.</param>
/// <param name="SystemLanguage">The <c>systemLanguage</c> text, or <see langword="null"/>.</param>
internal sealed record SvgConditions(string? RequiredExtensions, string? RequiredFeatures, string? SystemLanguage);

/// <summary>The raw position-binding attributes (namespace <c>https://demaconsulting.com/canvasnet</c>).</summary>
/// <remarks>The values are the unparsed <c>#imageId selector</c> text; resolving them is the renderer's job.</remarks>
/// <param name="X1Y1">The <c>cn:x1y1</c> value, or <see langword="null"/>.</param>
/// <param name="X2Y2">The <c>cn:x2y2</c> value, or <see langword="null"/>.</param>
/// <param name="Center">The <c>cn:center</c> value, or <see langword="null"/>.</param>
/// <param name="Xy">The <c>cn:xy</c> value, or <see langword="null"/>.</param>
/// <param name="Source">Where the attributes were read from, or <see langword="null"/> for a node built in code; never part of equality.</param>
internal sealed record SvgPositionBindings(string? X1Y1, string? X2Y2, string? Center, string? Xy, SvgBindingSource? Source = null)
{
    /// <summary>Compares the four values; where they were read from is not part of what a document is.</summary>
    /// <param name="other">The other bindings.</param>
    /// <returns><see langword="true"/> when the four values are equal.</returns>
    public bool Equals(SvgPositionBindings? other) =>
        other is not null && X1Y1 == other.X1Y1 && X2Y2 == other.X2Y2 && Center == other.Center && Xy == other.Xy;

    /// <summary>Gets a hash code consistent with <see cref="Equals(SvgPositionBindings)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode() => HashCode.Combine(X1Y1, X2Y2, Center, Xy);
}

/// <summary>
///     Where the position-binding attributes of an element were read from: what a report about them names, kept so a
///     consumer can reproduce the report of the former element renderer exactly.
/// </summary>
/// <remarks>Every instance is equal to every other, so it never makes two documents differ.</remarks>
/// <param name="Prefix">The namespace prefix the attributes were written with.</param>
/// <param name="ElementIndex">The number of elements before the element in document order, every element counted.</param>
/// <param name="Attributes">The name (without prefix) and value of every attribute of the namespace, in source order.</param>
internal sealed class SvgBindingSource(string Prefix, int ElementIndex, IReadOnlyList<(string Name, string Value)> Attributes)
{
    /// <summary>Gets the namespace prefix the attributes were written with.</summary>
    public string Prefix { get; } = Prefix;

    /// <summary>Gets the number of elements before the element in document order.</summary>
    public int ElementIndex { get; } = ElementIndex;

    /// <summary>Gets the attributes of the namespace in source order.</summary>
    public IReadOnlyList<(string Name, string Value)> Attributes { get; } = Attributes;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is SvgBindingSource;

    /// <inheritdoc/>
    public override int GetHashCode() => 0;
}

/// <summary>
///     Rarely used node data, kept behind one reference so the common node stays small.
/// </summary>
/// <param name="Title">The text of the first <c>title</c> child, or <see langword="null"/>.</param>
/// <param name="Desc">The text of the first <c>desc</c> child, or <see langword="null"/>.</param>
/// <param name="Conditions">The conditional-processing attributes, or <see langword="null"/>.</param>
/// <param name="Fault">
///     The deferred load error of this node, or <see langword="null"/>. The reader stores a malformed
///     geometry attribute here instead of failing the load, because an unreferenced <c>defs</c> child never
///     throws today; the renderer throws <see cref="InvalidDataException"/> with this text only when it reaches
///     the node.
/// </param>
/// <param name="Tag">The producer annotation; ignored by equality and by the writer.</param>
/// <param name="Binding">The position-binding attributes, or <see langword="null"/>.</param>
internal sealed record SvgExtras(
    string? Title = null,
    string? Desc = null,
    SvgConditions? Conditions = null,
    string? Fault = null,
    SvgTag Tag = default,
    SvgPositionBindings? Binding = null);

/// <summary>The base of every node of the typed SVG model; the hierarchy is closed to this assembly.</summary>
/// <remarks>
///     Nodes are immutable value records, so two documents with the same content compare equal and rewriting
///     passes use <c>with</c>. References between nodes are by id (<see cref="SvgRef{T}"/>), never by pointer.
/// </remarks>
internal abstract record SvgNode
{
    /// <summary>Prevents derivation outside the assembly, keeping the hierarchy closed.</summary>
    private protected SvgNode()
    {
    }

    /// <summary>Gets the <c>id</c>, or <see langword="null"/>.</summary>
    public string? Id { get; init; }

    /// <summary>Gets the <c>class</c> names.</summary>
    public EquatableArray<string> Class { get; init; }

    /// <summary>Gets the rarely used data, or <see langword="null"/>.</summary>
    public SvgExtras? Extras { get; init; }

    /// <summary>Enumerates the direct child nodes, for walks such as the document's id index.</summary>
    /// <returns>The children in document order; none for a leaf.</returns>
    internal virtual IEnumerable<SvgNode> GetChildren() => [];
}

/// <summary>A node that carries style, a transform, and <c>xml:space</c>.</summary>
internal abstract record SvgElement : SvgNode
{
    /// <summary>Gets the interned, cascade-resolved style.</summary>
    public SvgStyle Style { get; init; } = SvgStyle.Empty;

    /// <summary>Gets the composed <c>transform</c>, or <see langword="null"/> for the identity.</summary>
    public Matrix3x2? Transform { get; init; }

    /// <summary>Gets the <c>xml:space</c>, or <see langword="null"/> when not specified.</summary>
    public SvgXmlSpace? Space { get; init; }
}

/// <summary>An element with child nodes.</summary>
internal abstract record SvgContainer : SvgElement
{
    /// <summary>Gets the children in document order.</summary>
    public EquatableArray<SvgNode> Children { get; init; }

    /// <inheritdoc/>
    internal override IEnumerable<SvgNode> GetChildren() => Children;
}

/// <summary>The root <c>svg</c> element: the viewport.</summary>
internal sealed record SvgRoot : SvgContainer
{
    /// <summary>Gets the <c>width</c>, or <see langword="null"/>.</summary>
    public SvgLength? Width { get; init; }

    /// <summary>Gets the <c>height</c>, or <see langword="null"/>.</summary>
    public SvgLength? Height { get; init; }

    /// <summary>Gets the <c>viewBox</c>, or <see langword="null"/>.</summary>
    public SvgViewBox? ViewBox { get; init; }

    /// <summary>Gets the <c>preserveAspectRatio</c>.</summary>
    public SvgAspectRatio AspectRatio { get; init; } = SvgAspectRatio.Default;

    /// <summary>
    ///     Gets a value indicating whether the <c>preserveAspectRatio</c> was specified, so that one that states the default
    ///     (<c>xMidYMid meet</c>) is told apart from none: an <c>image</c> that shows this document with a
    ///     <c>preserveAspectRatio</c> of <c>defer</c> takes the aspect ratio of the document only when it states one.
    /// </summary>
    public bool AspectRatioSpecified { get; init; }
}

/// <summary>A <c>g</c> group.</summary>
internal sealed record SvgGroup : SvgContainer;

/// <summary>An <c>a</c> link, drawn as a group.</summary>
internal sealed record SvgAnchor : SvgContainer;

/// <summary>A <c>switch</c>, which draws its first acceptable child.</summary>
internal sealed record SvgSwitch : SvgContainer;

/// <summary>A <c>defs</c> container of referenced, never directly drawn, content.</summary>
internal sealed record SvgDefs : SvgContainer;

/// <summary>A <c>symbol</c>, instantiated through <c>use</c>.</summary>
internal sealed record SvgSymbol : SvgContainer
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
internal sealed record SvgNestedSvg : SvgContainer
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
internal sealed record SvgUse : SvgElement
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

/// <summary>
///     A node the model does not represent, kept only as a tombstone: a <c>foreignObject</c> or an unknown
///     element. Its children are dropped; the writer omits it.
/// </summary>
/// <remarks>
///     It exists so that unsupported-text reports can still count the text a dropped element held and so that
///     <c>switch</c> selection can skip a <c>foreignObject</c> sibling.
/// </remarks>
/// <param name="Name">The element's local name.</param>
/// <param name="TextLength">The number of text characters inside it.</param>
/// <param name="Sample">
///     The start of its text, in document order: white space runs collapsed to one space, no leading white space, and at
///     most 25 characters other than white space. It is empty when the element holds no text other than white space.
/// </param>
/// <param name="HoldsText"><see langword="true"/> when a <c>text</c> element is among its descendants.</param>
internal sealed record SvgOpaqueElement(string Name, int TextLength, string Sample = "", bool HoldsText = false) : SvgNode;

/// <summary>A basic shape or path.</summary>
internal abstract record SvgShape : SvgElement;

/// <summary>A <c>rect</c>.</summary>
internal sealed record SvgRect : SvgShape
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
internal sealed record SvgCircle : SvgShape
{
    /// <summary>Gets the <c>cx</c>.</summary>
    public SvgLength Cx { get; init; }

    /// <summary>Gets the <c>cy</c>.</summary>
    public SvgLength Cy { get; init; }

    /// <summary>Gets the <c>r</c>.</summary>
    public SvgLength R { get; init; }
}

/// <summary>An <c>ellipse</c>.</summary>
internal sealed record SvgEllipse : SvgShape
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
internal sealed record SvgLine : SvgShape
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
internal sealed record SvgPolyline : SvgShape
{
    /// <summary>Gets the points; a trailing unpaired number is dropped.</summary>
    public EquatableArray<Vector2> Points { get; init; }

    /// <summary>Gets the length of the <c>points</c> text the reader parsed; not part of equality.</summary>
    public SvgSourceLength SourceLength { get; init; }
}

/// <summary>A <c>polygon</c>.</summary>
internal sealed record SvgPolygon : SvgShape
{
    /// <summary>Gets the points; a trailing unpaired number is dropped.</summary>
    public EquatableArray<Vector2> Points { get; init; }

    /// <summary>Gets the length of the <c>points</c> text the reader parsed; not part of equality.</summary>
    public SvgSourceLength SourceLength { get; init; }
}

/// <summary>A <c>path</c>.</summary>
internal sealed record SvgPath : SvgShape
{
    /// <summary>Gets the parsed geometry.</summary>
    public SvgPathData D { get; init; } = SvgPathData.Empty;
}

/// <summary>The position lists and length adjustment shared by <c>text</c>, <c>tspan</c>, and <c>textPath</c>.</summary>
/// <param name="X">The <c>x</c> list.</param>
/// <param name="Y">The <c>y</c> list.</param>
/// <param name="Dx">The <c>dx</c> list.</param>
/// <param name="Dy">The <c>dy</c> list.</param>
/// <param name="Rotate">The <c>rotate</c> list in degrees.</param>
/// <param name="TextLength">The <c>textLength</c>, or <see langword="null"/>.</param>
internal sealed record SvgTextPosition(
    EquatableArray<SvgLength> X,
    EquatableArray<SvgLength> Y,
    EquatableArray<SvgLength> Dx,
    EquatableArray<SvgLength> Dy,
    EquatableArray<float> Rotate,
    SvgLength? TextLength)
{
    /// <summary>Gets the position with every list empty.</summary>
    public static SvgTextPosition Empty { get; } = new(default, default, default, default, default, null);
}

/// <summary>A <c>text</c> element.</summary>
internal sealed record SvgText : SvgElement
{
    /// <summary>Gets the position lists.</summary>
    public SvgTextPosition Position { get; init; } = SvgTextPosition.Empty;

    /// <summary>Gets the content: <see cref="SvgTextRun"/>, <see cref="SvgTspan"/>, and <see cref="SvgTextPath"/> nodes.</summary>
    public EquatableArray<SvgNode> Content { get; init; }

    /// <inheritdoc/>
    internal override IEnumerable<SvgNode> GetChildren() => Content;
}

/// <summary>A run of character data inside text, kept raw: white space collapse is a render-time rule.</summary>
/// <param name="Raw">The characters exactly as read.</param>
internal sealed record SvgTextRun(string Raw) : SvgNode;

/// <summary>A <c>tspan</c> element, or an <c>a</c> inside text, which is laid out as a <c>tspan</c>.</summary>
internal sealed record SvgTspan : SvgElement
{
    /// <summary>Gets a value indicating whether the element is an <c>a</c> link rather than a <c>tspan</c>.</summary>
    public bool Anchor { get; init; }

    /// <summary>Gets the position lists.</summary>
    public SvgTextPosition Position { get; init; } = SvgTextPosition.Empty;

    /// <summary>Gets the content.</summary>
    public EquatableArray<SvgNode> Content { get; init; }

    /// <inheritdoc/>
    internal override IEnumerable<SvgNode> GetChildren() => Content;
}

/// <summary>A <c>textPath</c> element: modeled so it round-trips; the renderer still reports it unsupported.</summary>
internal sealed record SvgTextPath : SvgElement
{
    /// <summary>Gets the path the text follows, or <see langword="null"/>.</summary>
    public SvgRef<SvgPath>? Href { get; init; }

    /// <summary>Gets the <c>startOffset</c>, or <see langword="null"/>.</summary>
    public SvgLength? StartOffset { get; init; }

    /// <summary>Gets the position lists (<c>textLength</c> only is meaningful).</summary>
    public SvgTextPosition Position { get; init; } = SvgTextPosition.Empty;

    /// <summary>Gets the content.</summary>
    public EquatableArray<SvgNode> Content { get; init; }

    /// <inheritdoc/>
    internal override IEnumerable<SvgNode> GetChildren() => Content;
}

/// <summary>An <c>image</c> element.</summary>
internal sealed record SvgImage : SvgElement
{
    /// <summary>Gets the <c>x</c>.</summary>
    public SvgLength X { get; init; }

    /// <summary>Gets the <c>y</c>.</summary>
    public SvgLength Y { get; init; }

    /// <summary>Gets the <c>width</c>, or <see langword="null"/>.</summary>
    public SvgLength? Width { get; init; }

    /// <summary>Gets the <c>height</c>, or <see langword="null"/>.</summary>
    public SvgLength? Height { get; init; }

    /// <summary>Gets the <c>preserveAspectRatio</c>.</summary>
    public SvgAspectRatio AspectRatio { get; init; } = SvgAspectRatio.Default;

    /// <summary>
    ///     Gets a value indicating whether the <c>preserveAspectRatio</c> began with the <c>defer</c> keyword: for a picture
    ///     that is an SVG document with an aspect ratio of its own, that one applies instead of <see cref="AspectRatio"/>
    ///     (SVG 1.1, 5.4). Only an <c>image</c> has it; the renderer does not use it, and the writer gives it back.
    /// </summary>
    public bool DeferAspect { get; init; }

    /// <summary>Gets the <c>href</c>, or <see langword="null"/>.</summary>
    public SvgHref? Href { get; init; }

    /// <summary>Gets the line of the element in the text it was read from; never part of equality.</summary>
    public SvgSourceLine SourceLine { get; init; }
}

/// <summary>A paint server: a gradient or a pattern.</summary>
internal abstract record SvgPaintServer : SvgElement;

/// <summary>A gradient spread method.</summary>
internal enum SvgSpread
{
    /// <summary><c>pad</c>.</summary>
    Pad,

    /// <summary><c>reflect</c>.</summary>
    Reflect,

    /// <summary><c>repeat</c>.</summary>
    Repeat,
}

/// <summary>A gradient <c>stop</c>.</summary>
internal sealed record SvgStop : SvgElement
{
    /// <summary>Gets the offset along the gradient vector, clamped to 0 to 1.</summary>
    public float Offset { get; init; }
}

/// <summary>The part a linear or radial gradient shares.</summary>
internal abstract record SvgGradient : SvgPaintServer
{
    /// <summary>Gets the <c>gradientUnits</c>, or <see langword="null"/> to inherit from the template.</summary>
    public SvgUnits? Units { get; init; }

    /// <summary>Gets the <c>gradientTransform</c>, or <see langword="null"/>.</summary>
    public Matrix3x2? GradientTransform { get; init; }

    /// <summary>Gets the <c>spreadMethod</c>, or <see langword="null"/> to inherit from the template.</summary>
    public SvgSpread? Spread { get; init; }

    /// <summary>Gets the template gradient, or <see langword="null"/>.</summary>
    public SvgRef<SvgGradient>? Template { get; init; }

    /// <summary>Gets the stops.</summary>
    public EquatableArray<SvgStop> Stops { get; init; }

    /// <inheritdoc/>
    internal override IEnumerable<SvgNode> GetChildren() => Stops;
}

/// <summary>A <c>linearGradient</c>.</summary>
internal sealed record SvgLinearGradient : SvgGradient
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
internal sealed record SvgRadialGradient : SvgGradient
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
internal sealed record SvgPattern : SvgPaintServer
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
    public EquatableArray<SvgNode> Children { get; init; }

    /// <summary>
    ///     Gets whether the pattern has no tile content in the model and no title or description, yet had a child element the
    ///     reader dropped; the former element renderer counts that element as content.
    /// </summary>
    public SvgDroppedChildren Dropped { get; init; }

    /// <inheritdoc/>
    internal override IEnumerable<SvgNode> GetChildren() => Children;
}

/// <summary>A <c>clipPath</c>.</summary>
internal sealed record SvgClipPath : SvgContainer
{
    /// <summary>Gets the <c>clipPathUnits</c>, or <see langword="null"/>.</summary>
    public SvgUnits? Units { get; init; }
}

/// <summary>A <c>mask</c>.</summary>
internal sealed record SvgMask : SvgContainer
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
internal enum SvgMarkerUnits
{
    /// <summary><c>strokeWidth</c>.</summary>
    StrokeWidth,

    /// <summary><c>userSpaceOnUse</c>.</summary>
    UserSpaceOnUse,
}

/// <summary>The kind of a marker's <c>orient</c>.</summary>
internal enum SvgOrientKind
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
/// <param name="Degrees">The angle in degrees when <paramref name="Kind"/> is <see cref="SvgOrientKind.Angle"/>.</param>
/// <param name="HasUnit">
///     Whether the angle was written with a unit (<c>deg</c>, <c>grad</c>, <c>rad</c>, or <c>turn</c>); the angle is
///     already converted to degrees, and the flag lets the writer give the unit back.
/// </param>
internal readonly record struct SvgOrient(SvgOrientKind Kind, float Degrees, bool HasUnit = false);

/// <summary>A <c>marker</c>.</summary>
internal sealed record SvgMarker : SvgContainer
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

    /// <summary>
    ///     Gets the <c>preserveAspectRatio</c>, or <see langword="null"/> when it is not specified. An omitted value is not
    ///     the same as an explicit <c>xMidYMid meet</c>: the former element renderer fits a marker without the attribute by a plain
    ///     uniform scale that ignores the <c>viewBox</c> origin, and honors the origin and the alignment only when it is written.
    /// </summary>
    public SvgAspectRatio? AspectRatio { get; init; }
}
