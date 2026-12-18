namespace DemaConsulting.CanvasNet.Svg.Serialization;

/// <summary>
///     The fixed load budgets of the SVG reader. Exceeding one fails the load with an
///     <see cref="InvalidDataException"/> that names the limit, never with a partial model.
/// </summary>
/// <remarks>
///     The limits apply to every element, referenced or not, so they are stricter than the renderer's own
///     render-time budgets, which only charge what is drawn. The values are constants rather than options so a
///     limit error is deterministic for a given document on every machine.
/// </remarks>
internal static class SvgLimits
{
    /// <summary>
    ///     The most characters of a document that are not embedded image data: the XML reader charges every other
    ///     character of the document (markup, names, text, and attribute values) to this budget. The characters of an
    ///     attribute value that is a <c>data:</c> URI (see <see cref="IsDataUri"/>) are charged to
    ///     <see cref="MaxImageDataCharacters"/> instead.
    /// </summary>
    public const int MaxDocumentCharacters = 5_000_000;

    /// <summary>The most bytes of a document that are not embedded image data: four per character, the widest a UTF-8 character is.</summary>
    public const long MaxDocumentBytes = 4L * MaxDocumentCharacters;

    /// <summary>
    ///     The most characters of embedded image data a document may hold: the total length of the attribute values that are
    ///     <c>data:</c> URIs (the <c>href</c> of an <c>image</c> or <c>feImage</c>), 64 MiB of characters, the largest file a
    ///     <c>flatten</c> or <c>montage</c> writes by default. Charged separately from <see cref="MaxDocumentCharacters"/>, so
    ///     a document with a large photo is read while the rest of it keeps its budget.
    /// </summary>
    public const long MaxImageDataCharacters = 64L * 1024 * 1024;

    /// <summary>The most bytes a stream may deliver: the bytes of the document and the characters of its image data (ASCII, one byte each).</summary>
    public const long MaxDocumentInputBytes = MaxDocumentBytes + MaxImageDataCharacters;

    /// <summary>
    ///     Determines whether an attribute value is an embedded data URI, whose characters are charged to
    ///     <see cref="MaxImageDataCharacters"/>: it starts, after any leading control characters and spaces, with <c>data:</c>
    ///     in any case (the classification of <c>SvgHref</c>).
    /// </summary>
    /// <param name="value">The attribute value.</param>
    /// <returns><see langword="true"/> for a data URI.</returns>
    public static bool IsDataUri(string value)
    {
        var start = 0;
        while (start < value.Length && value[start] <= ' ')
        {
            start++;
        }

        return value.AsSpan(start).StartsWith("data:", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The most elements in a document, including unknown and foreign ones.</summary>
    public const int MaxElements = 100_000;

    /// <summary>The deepest element nesting, the root being depth 1.</summary>
    public const int MaxDepth = 100;

    /// <summary>The longest attribute value, in characters.</summary>
    public const int MaxAttributeLength = 1_000_000;

    /// <summary>The longest run of character data in one parent, in characters.</summary>
    public const int MaxTextLength = 100_000;

    /// <summary>The most numbers in one list attribute.</summary>
    public const int MaxNumberListLength = 10_000;

    /// <summary>The most path commands and polygon points in the whole document.</summary>
    public const long MaxGeometryWork = 1_000_000;

    /// <summary>The most rules in all style sheets together.</summary>
    public const int MaxCssRules = 2_000;

    /// <summary>The most selectors in one rule; further ones are dropped.</summary>
    public const int MaxCssSelectorsPerRule = 64;

    /// <summary>The most compound selectors in one selector chain; a longer selector is dropped.</summary>
    public const int MaxCssSegmentsPerSelector = 16;

    /// <summary>The most declarations in one rule or <c>style</c> attribute; further ones are dropped.</summary>
    public const int MaxCssDeclarationsPerRule = 256;

    /// <summary>The most selector-matching steps in the whole document.</summary>
    public const long MaxCssMatchWork = 2_000_000;

    /// <summary>The longest length expression (<c>calc()</c> and friends), in characters.</summary>
    public const int MaxLengthExpressionLength = 1_024;
}
