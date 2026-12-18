using DemaConsulting.CanvasNet.Geometry;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Svg.Model;

/// <summary>The unit of an <see cref="SvgLength"/>.</summary>
internal enum SvgUnit
{
    /// <summary>A bare number, in user units.</summary>
    None,

    /// <summary>CSS pixels (<c>px</c>), the same as user units.</summary>
    Px,

    /// <summary>Points (<c>pt</c>), 1/72 inch.</summary>
    Pt,

    /// <summary>Picas (<c>pc</c>), 1/6 inch.</summary>
    Pc,

    /// <summary>Inches (<c>in</c>).</summary>
    In,

    /// <summary>Centimeters (<c>cm</c>).</summary>
    Cm,

    /// <summary>Millimeters (<c>mm</c>).</summary>
    Mm,

    /// <summary>Quarter-millimeters (<c>Q</c>).</summary>
    Q,

    /// <summary>The font size of the element (<c>em</c>).</summary>
    Em,

    /// <summary>The x-height of the font (<c>ex</c>).</summary>
    Ex,

    /// <summary>The advance of the character 0 (<c>ch</c>).</summary>
    Ch,

    /// <summary>The root element's font size (<c>rem</c>).</summary>
    Rem,

    /// <summary>The line height of the element (<c>lh</c>).</summary>
    Lh,

    /// <summary>The root element's line height (<c>rlh</c>).</summary>
    Rlh,

    /// <summary>1% of the viewport width (<c>vw</c>).</summary>
    Vw,

    /// <summary>1% of the viewport height (<c>vh</c>).</summary>
    Vh,

    /// <summary>1% of the smaller viewport dimension (<c>vmin</c>).</summary>
    Vmin,

    /// <summary>1% of the larger viewport dimension (<c>vmax</c>).</summary>
    Vmax,

    /// <summary>A percentage, resolved against a context the renderer knows (<c>%</c>).</summary>
    Percent,
}

/// <summary>
///     A specified SVG length: a number with a unit, or an unresolved symbolic form.
/// </summary>
/// <remarks>
///     Resolving percentages, font-relative units, and viewport units needs render context, so the model keeps
///     the specified value only. <see cref="Expression"/> carries what is not a plain number and unit: a
///     <c>calc()</c>, <c>min()</c>, <c>max()</c>, or <c>clamp()</c> expression, or a keyword such as
///     <c>medium</c> (<c>font-size</c>) or <c>sub</c> (<c>baseline-shift</c>) where a property allows one. The
///     expression text is kept verbatim (trimmed) and the number and unit are then unused.
/// </remarks>
/// <param name="Value">The number; unused when <paramref name="Expression"/> is set.</param>
/// <param name="Unit">The unit; unused when <paramref name="Expression"/> is set.</param>
/// <param name="Expression">The symbolic form, or <see langword="null"/> for a plain number and unit.</param>
/// <param name="Literal">
///     The number as written, in double precision, when the reader parsed it from a unit-bearing literal (the
///     single-precision <paramref name="Value"/> can lose digits); <see langword="null"/> otherwise. It only feeds the
///     unit conversion (so <c>10416.6666in</c> resolves exactly as the former element renderer does) and does not take part in
///     equality, so a document read back from its own output still equals the original.
/// </param>
internal readonly record struct SvgLength(float Value, SvgUnit Unit = SvgUnit.None, string? Expression = null, double? Literal = null)
{
    /// <summary>Compares two lengths by value, unit, and expression; the <see cref="Literal"/> precision is ignored.</summary>
    /// <param name="other">The other length.</param>
    /// <returns><see langword="true"/> when the lengths are the same specified value.</returns>
    public bool Equals(SvgLength other) =>
        EqualityComparer<float>.Default.Equals(Value, other.Value) && Unit == other.Unit &&
        string.Equals(Expression, other.Expression, StringComparison.Ordinal);

    /// <summary>Gets a hash code consistent with <see cref="Equals(SvgLength)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode() => HashCode.Combine(Value, Unit, Expression);

    /// <summary>Creates a length in user units.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The length.</returns>
    public static SvgLength User(float value) => new(value);
}

/// <summary>A <c>viewBox</c>: the user-space rectangle that is fitted to the viewport.</summary>
/// <param name="X">The left edge.</param>
/// <param name="Y">The top edge.</param>
/// <param name="Width">The width; positive.</param>
/// <param name="Height">The height; positive.</param>
internal readonly record struct SvgViewBox(float X, float Y, float Width, float Height);

/// <summary>The alignment part of a <c>preserveAspectRatio</c> value.</summary>
internal enum SvgAlign
{
    /// <summary>Scale each axis independently (<c>none</c>).</summary>
    None,

    /// <summary>Align the minimum x and minimum y edges (<c>xMinYMin</c>).</summary>
    XMinYMin,

    /// <summary>Align the middle x and minimum y edge (<c>xMidYMin</c>).</summary>
    XMidYMin,

    /// <summary>Align the maximum x and minimum y edge (<c>xMaxYMin</c>).</summary>
    XMaxYMin,

    /// <summary>Align the minimum x edge and middle y (<c>xMinYMid</c>).</summary>
    XMinYMid,

    /// <summary>Center on both axes (<c>xMidYMid</c>), the default.</summary>
    XMidYMid,

    /// <summary>Align the maximum x edge and middle y (<c>xMaxYMid</c>).</summary>
    XMaxYMid,

    /// <summary>Align the minimum x edge and maximum y edge (<c>xMinYMax</c>).</summary>
    XMinYMax,

    /// <summary>Align the middle x and maximum y edge (<c>xMidYMax</c>).</summary>
    XMidYMax,

    /// <summary>Align the maximum x and maximum y edges (<c>xMaxYMax</c>).</summary>
    XMaxYMax,
}

/// <summary>A <c>preserveAspectRatio</c> value; the default is <c>xMidYMid meet</c>.</summary>
/// <param name="Align">How the viewBox is aligned within the viewport.</param>
/// <param name="Slice"><see langword="true"/> for <c>slice</c>; <see langword="false"/> for <c>meet</c>.</param>
internal readonly record struct SvgAspectRatio(SvgAlign Align, bool Slice)
{
    /// <summary>Gets the default, <c>xMidYMid meet</c>.</summary>
    public static SvgAspectRatio Default => new(SvgAlign.XMidYMid, false);
}

/// <summary>A coordinate system selector for gradients, patterns, clip paths, masks, and filters.</summary>
internal enum SvgUnits
{
    /// <summary>The coordinate system in place when the element is referenced (<c>userSpaceOnUse</c>).</summary>
    UserSpaceOnUse,

    /// <summary>A system relative to the bounding box of the referencing element (<c>objectBoundingBox</c>).</summary>
    ObjectBoundingBox,
}

/// <summary>An <c>xml:space</c> value.</summary>
internal enum SvgXmlSpace
{
    /// <summary>Collapse white space (<c>default</c>).</summary>
    Default,

    /// <summary>Preserve white space (<c>preserve</c>).</summary>
    Preserve,
}

/// <summary>
///     A typed reference to the element with a given id; never an object pointer, because cycles are legal input.
/// </summary>
/// <remarks>
///     Resolve with <see cref="SvgDocument.Resolve{T}(SvgRef{T})"/>, which yields <see langword="null"/> for a
///     dangling or wrongly typed reference, as the renderer tolerates today.
/// </remarks>
/// <typeparam name="T">The kind of element the reference is expected to name.</typeparam>
/// <param name="Id">The id, without the <c>#</c>.</param>
#pragma warning disable S2326 // T is a deliberate phantom type: it records what the reference is expected to name
internal readonly record struct SvgRef<T>(string Id)
    where T : SvgNode;
#pragma warning restore S2326

/// <summary>How an <c>href</c> reaches its target.</summary>
internal enum SvgHrefKind
{
    /// <summary>A same-document fragment (<c>#id</c>).</summary>
    Fragment,

    /// <summary>A <c>data:</c> URI that carries its content.</summary>
    Data,

    /// <summary>Anything else; loaded only through an image resolver at render time.</summary>
    External,
}

/// <summary>An <c>href</c> kept with its classification; the model never performs I/O.</summary>
/// <param name="Raw">
///     The attribute text as the URL Standard's parser sees it: leading and trailing C0 controls and spaces removed, and
///     every tab and newline removed, which is what the classification looks at and what a data URI is decoded from.
/// </param>
/// <param name="Kind">The classification of <paramref name="Raw"/>.</param>
/// <param name="Source">The attribute text exactly as written.</param>
internal readonly record struct SvgHref(string Raw, SvgHrefKind Kind, string Source)
{
    /// <summary>Classifies and wraps an <c>href</c> value.</summary>
    /// <param name="raw">The attribute text.</param>
    /// <returns>The href.</returns>
    public static SvgHref Parse(string raw)
    {
        // URL Standard, "basic URL parser": strip leading and trailing C0 control or space, then remove all ASCII tab or
        // newline, before anything else is looked at
        var trimmed = raw.Trim(Enumerable.Range(0, 0x21).Select(c => (char)c).ToArray());
        if (trimmed.AsSpan().IndexOfAny('\t', '\n', '\r') >= 0)
        {
            trimmed = string.Concat(trimmed.Where(c => c is not ('\t' or '\n' or '\r')));
        }

        var kind = SvgHrefKind.External;
        if (trimmed.StartsWith('#'))
        {
            kind = SvgHrefKind.Fragment;
        }
        else if (trimmed.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            kind = SvgHrefKind.Data;
        }

        return new SvgHref(trimmed, kind, raw);
    }
}

/// <summary>
///     Whether the reader dropped a child element of a node that the former element renderer still counts as one (a <c>style</c>,
///     a <c>metadata</c>, a script, or an element of another namespace), which decides where it looks for a pattern's tile
///     content.
/// </summary>
/// <remarks>Ignored by equality, like <see cref="SvgSourceLength"/>, because a write drops the same elements.</remarks>
/// <param name="Any">Whether such a child was dropped.</param>
internal readonly record struct SvgDroppedChildren(bool Any)
{
    /// <summary>Always equal: dropped elements are not part of a node's value.</summary>
    /// <param name="other">The other flag.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    public bool Equals(SvgDroppedChildren other) => true;

    /// <inheritdoc/>
    public override int GetHashCode() => 0;
}

/// <summary>
///     The 1-based line an element was read from, kept for the elements a report about a link names (<c>image</c>).
/// </summary>
/// <remarks>Ignored by equality, like <see cref="SvgTag"/>, because where an element was written is not part of its value; zero for a model that was not read from text.</remarks>
/// <param name="Line">The 1-based line, or 0 when unknown.</param>
internal readonly record struct SvgSourceLine(int Line)
{
    /// <summary>Always equal: the line of an element is not part of its value.</summary>
    /// <param name="other">The other line.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    public bool Equals(SvgSourceLine other) => true;

    /// <inheritdoc/>
    public override int GetHashCode() => 0;
}

/// <summary>
///     The number of characters of the text a geometry attribute (<c>points</c> or <c>d</c>) was read from, which is what a
///     bounds pre-pass charges to its cumulative geometry budget each time it re-measures the shape.
/// </summary>
/// <remarks>Ignored by equality, like <see cref="SvgTag"/>, because two spellings of one geometry are equal; zero for a model that was not read from text.</remarks>
/// <param name="Characters">The character count.</param>
internal readonly record struct SvgSourceLength(int Characters)
{
    /// <summary>Always equal: the length of the text is not part of a node's value.</summary>
    /// <param name="other">The other length.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    public bool Equals(SvgSourceLength other) => true;

    /// <inheritdoc/>
    public override int GetHashCode() => 0;
}

/// <summary>
///     The geometry of a <c>path</c> element, held as the core <see cref="Geometry.Path"/> with structural equality.
/// </summary>
/// <remarks>
///     The core path has reference equality, so this wrapper compares the subpaths command by command. Relative
///     and shorthand commands are normalized to absolute <c>L</c>, <c>Q</c>, <c>C</c>, and <c>A</c> by the
///     reader. The wrapper is immutable and thread-safe.
/// </remarks>
internal sealed class SvgPathData : IEquatable<SvgPathData>
{
    /// <summary>Initializes a new instance over <paramref name="path"/>.</summary>
    /// <param name="path">The geometry; must not be null.</param>
    /// <param name="work">
    ///     The number of path commands (argument groups) the <c>d</c> text executed, which is what the geometry budget
    ///     charges for a visit; or a negative number to derive it from <paramref name="path"/>.
    /// </param>
    /// <param name="sourceLength">The number of characters of the <c>d</c> text that was parsed; zero for geometry that was not read from text.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="path"/> is null.</exception>
    public SvgPathData(Path path, int work = -1, int sourceLength = 0)
    {
        ArgumentNullException.ThrowIfNull(path);
        Path = path;
        Work = work >= 0 ? work : CountCommands(path);
        SourceLength = sourceLength;
    }

    /// <summary>Gets the empty path data.</summary>
    public static SvgPathData Empty { get; } = new(Path.Empty);

    /// <summary>Gets the geometry.</summary>
    public Path Path { get; }

    /// <summary>
    ///     Gets the number of characters of the <c>d</c> text that was parsed, which a bounds pre-pass charges to its
    ///     cumulative geometry budget each time it re-measures the path. Like <see cref="Work"/>, it is not part of equality.
    /// </summary>
    public int SourceLength { get; }

    /// <summary>
    ///     Gets the geometry work of the path: the commands its text executed, charged against the render-time geometry
    ///     budget each time the path is drawn. It is not part of equality, because two spellings of one geometry are
    ///     equal.
    /// </summary>
    public int Work { get; }

    /// <summary>Counts the commands of a path as the nearest equivalent of the commands that produced it.</summary>
    /// <param name="path">The geometry.</param>
    /// <returns>One per subpath start, one per drawing command, and one per closed subpath.</returns>
    private static int CountCommands(Path path)
    {
        var count = 0;
        foreach (var subpath in path.Subpaths)
        {
            count += 1 + subpath.Commands.Count + (subpath.IsClosed ? 1 : 0);
        }

        return count;
    }

    /// <inheritdoc/>
    public bool Equals(SvgPathData? other)
    {
        // Compare subpath by subpath, then command by command, on every field a command carries
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        var left = Path.Subpaths;
        var right = other.Path.Subpaths;
        if (left.Count != right.Count)
        {
            return false;
        }

        for (var i = 0; i < left.Count; i++)
        {
            if (!SubpathEquals(left[i], right[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is SvgPathData other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        // Hash the structure the equality compares: start points, closed flags, command kinds and end points
        var hash = new HashCode();
        foreach (var subpath in Path.Subpaths)
        {
            hash.Add(subpath.Start);
            hash.Add(subpath.IsClosed);
            foreach (var command in subpath.Commands)
            {
                hash.Add(command.Type);
                hash.Add(command.EndPoint);
            }
        }

        return hash.ToHashCode();
    }

    /// <summary>Compares two subpaths field by field.</summary>
    /// <param name="a">The first subpath.</param>
    /// <param name="b">The second subpath.</param>
    /// <returns><see langword="true"/> when start, closed flag, and every command match.</returns>
    private static bool SubpathEquals(Subpath a, Subpath b)
    {
        if (!a.Start.Equals(b.Start) || a.IsClosed != b.IsClosed || a.Commands.Count != b.Commands.Count)
        {
            return false;
        }

        for (var i = 0; i < a.Commands.Count; i++)
        {
            var x = a.Commands[i];
            var y = b.Commands[i];
            if (x.Type != y.Type || !x.EndPoint.Equals(y.EndPoint) || !x.Control1.Equals(y.Control1) ||
                !x.Control2.Equals(y.Control2) || !x.Radius.Equals(y.Radius) ||
                x.RotationDegrees.CompareTo(y.RotationDegrees) != 0 || x.LargeArc != y.LargeArc || x.Sweep != y.Sweep)
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>
///     An opaque producer annotation carried on a node, ignored by equality and by the writer.
/// </summary>
/// <remarks>
///     Diagram producers attach their scene role or position tag here so later passes can find it again. Two
///     tags always compare equal so the annotation never makes two otherwise equal models differ.
/// </remarks>
/// <param name="Value">The annotation, or <see langword="null"/>.</param>
internal readonly record struct SvgTag(object? Value)
{
    /// <summary>Always equal: a tag is not part of a node's value.</summary>
    /// <param name="other">The other tag.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    public bool Equals(SvgTag other) => true;

    /// <inheritdoc/>
    public override int GetHashCode() => 0;
}
