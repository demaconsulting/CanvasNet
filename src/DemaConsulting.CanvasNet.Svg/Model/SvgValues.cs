namespace DemaConsulting.CanvasNet.Svg.Model;

/// <summary>The unit of an <see cref="SvgLength"/>.</summary>
/// <remarks>The units follow CSS Values, which may grow: new members may be added, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgUnit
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
///     The number is a <see cref="float"/>, the type of the canvas pipeline; a <see cref="double"/> converts implicitly
///     (<c>Width = 200</c>) and is narrowed once, while the renderer converts units and compares limits in
///     <see cref="double"/>.
/// </remarks>
/// <param name="Value">The number; unused when <paramref name="Expression"/> is set.</param>
/// <param name="Unit">The unit; unused when <paramref name="Expression"/> is set.</param>
/// <param name="Expression">The symbolic form, or <see langword="null"/> for a plain number and unit.</param>
public readonly record struct SvgLength(float Value, SvgUnit Unit = SvgUnit.None, string? Expression = null)
{
    /// <summary>Creates a length in user units.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The length.</returns>
    public static SvgLength User(float value) => new(value);

    /// <summary>Converts a number to a length in user units, narrowing it to <see cref="float"/>.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The length.</returns>
    public static implicit operator SvgLength(double value) => new((float)value);
}

/// <summary>A <c>viewBox</c>: the user-space rectangle that is fitted to the viewport.</summary>
/// <param name="X">The left edge.</param>
/// <param name="Y">The top edge.</param>
/// <param name="Width">The width; positive.</param>
/// <param name="Height">The height; positive.</param>
public readonly record struct SvgViewBox(float X, float Y, float Width, float Height);

/// <summary>The alignment part of a <c>preserveAspectRatio</c> value.</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgAlign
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
/// <param name="Defer">
///     <see langword="true"/> when the value began with <c>defer</c> (SVG 1.1, 5.4): for an <c>image</c> that shows an SVG
///     document with an aspect ratio of its own, that one applies instead.
/// </param>
public readonly record struct SvgAspectRatio(SvgAlign Align, bool Slice, bool Defer = false)
{
    /// <summary>Gets the default, <c>xMidYMid meet</c>.</summary>
    public static SvgAspectRatio Default => new(SvgAlign.XMidYMid, false);
}

/// <summary>A coordinate system selector for gradients, patterns, clip paths, masks, and filters.</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgUnits
{
    /// <summary>The coordinate system in place when the element is referenced (<c>userSpaceOnUse</c>).</summary>
    UserSpaceOnUse,

    /// <summary>A system relative to the bounding box of the referencing element (<c>objectBoundingBox</c>).</summary>
    ObjectBoundingBox,
}

/// <summary>An <c>xml:space</c> value.</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgXmlSpace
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
public readonly record struct SvgRef<T>(string Id)
    where T : SvgNode;
#pragma warning restore S2326

/// <summary>How an <c>href</c> reaches its target.</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgHrefKind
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
public readonly record struct SvgHref(string Raw, SvgHrefKind Kind)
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

        return new SvgHref(trimmed, kind);
    }
}
