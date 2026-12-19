namespace DemaConsulting.CanvasNet.Svg;

/// <summary>
///     The budgets of reading an SVG document: <c>SvgDocument.Parse</c>, <c>SvgDocument.Load</c>, and the load methods of
///     <c>SvgCodec</c> (through <see cref="SvgLoadOptions.ReadOptions"/>).
/// </summary>
/// <remarks>
///     <para>
///         The defaults are the safe ceilings of the reader, so a read without options is already bounded. A host that loads an
///         untrusted document can only <em>tighten</em> them: a value of zero or less, or above its default, is refused with an
///         <see cref="ArgumentOutOfRangeException"/>. A document that breaks a budget fails the read deterministically with an
///         <see cref="InvalidDataException"/> that names the budget; it is never truncated.
///     </para>
///     <para>
///         Reading performs no I/O beyond the stream it is given and never resolves a DTD or an external resource, so there is
///         no resolution policy to set here: the resolver for the pictures a document links to (and the font lookup) belong to
///         the render, see <see cref="SvgLoadOptions.ImageResolver"/> and <see cref="SvgLoadOptions.UseSystemFonts"/>. The record
///         is immutable and thread-safe.
///     </para>
/// </remarks>
public sealed record SvgReadOptions
{
    /// <summary>The ceiling and default of <see cref="MaxDocumentCharacters"/>.</summary>
    public const int DefaultMaxDocumentCharacters = 5_000_000;

    /// <summary>The ceiling and default of <see cref="MaxImageDataCharacters"/>.</summary>
    public const long DefaultMaxImageDataCharacters = 64L * 1024 * 1024;

    /// <summary>The ceiling and default of <see cref="MaxElements"/>.</summary>
    public const int DefaultMaxElements = 100_000;

    /// <summary>The ceiling and default of <see cref="MaxDepth"/>.</summary>
    public const int DefaultMaxDepth = 100;

    /// <summary>The ceiling and default of <see cref="MaxAttributeLength"/>.</summary>
    public const int DefaultMaxAttributeLength = 1_000_000;

    /// <summary>The ceiling and default of <see cref="MaxGeometryWork"/>.</summary>
    public const long DefaultMaxGeometryWork = 1_000_000;

    /// <summary>Gets the options with every budget at its default.</summary>
    public static SvgReadOptions Default { get; } = new();

    /// <summary>
    ///     Gets the most characters of the document that are not embedded image data; the default and ceiling is
    ///     <see cref="DefaultMaxDocumentCharacters"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when set to less than 1 or above the default.</exception>
    public int MaxDocumentCharacters { get; init => field = Check(value, DefaultMaxDocumentCharacters, nameof(MaxDocumentCharacters)); } = DefaultMaxDocumentCharacters;

    /// <summary>
    ///     Gets the most characters of embedded image data (the values of <c>data:</c> URI attributes); the default and ceiling is
    ///     <see cref="DefaultMaxImageDataCharacters"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when set to less than 1 or above the default.</exception>
    public long MaxImageDataCharacters { get; init => field = Check(value, DefaultMaxImageDataCharacters, nameof(MaxImageDataCharacters)); } = DefaultMaxImageDataCharacters;

    /// <summary>Gets the most elements; the default and ceiling is <see cref="DefaultMaxElements"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when set to less than 1 or above the default.</exception>
    public int MaxElements { get; init => field = Check(value, DefaultMaxElements, nameof(MaxElements)); } = DefaultMaxElements;

    /// <summary>Gets the deepest element nesting, the root being 1; the default and ceiling is <see cref="DefaultMaxDepth"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when set to less than 1 or above the default.</exception>
    public int MaxDepth { get; init => field = Check(value, DefaultMaxDepth, nameof(MaxDepth)); } = DefaultMaxDepth;

    /// <summary>
    ///     Gets the longest attribute value that is not embedded image data; the default and ceiling is
    ///     <see cref="DefaultMaxAttributeLength"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when set to less than 1 or above the default.</exception>
    public int MaxAttributeLength { get; init => field = Check(value, DefaultMaxAttributeLength, nameof(MaxAttributeLength)); } = DefaultMaxAttributeLength;

    /// <summary>
    ///     Gets the most path commands and polygon points in the whole document; the default and ceiling is
    ///     <see cref="DefaultMaxGeometryWork"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when set to less than 1 or above the default.</exception>
    public long MaxGeometryWork { get; init => field = Check(value, DefaultMaxGeometryWork, nameof(MaxGeometryWork)); } = DefaultMaxGeometryWork;

    /// <summary>Validates a budget: at least 1 and at most its default.</summary>
    /// <typeparam name="T">The numeric type.</typeparam>
    /// <param name="value">The value.</param>
    /// <param name="ceiling">The default, which is also the ceiling.</param>
    /// <param name="name">The property name.</param>
    /// <returns><paramref name="value"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
    private static T Check<T>(T value, T ceiling, string name)
        where T : struct, IComparable<T>
    {
        if (value.CompareTo(default) <= 0 || value.CompareTo(ceiling) > 0)
        {
            throw new ArgumentOutOfRangeException(name, value, $"The budget must be at least 1 and at most {ceiling}.");
        }

        return value;
    }
}
