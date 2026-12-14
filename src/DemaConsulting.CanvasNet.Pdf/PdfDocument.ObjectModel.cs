using DemaConsulting.CanvasNet.Codecs;

namespace DemaConsulting.CanvasNet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     The distinct kinds of value a <see cref="PdfObject"/> can represent.
    /// </summary>
    internal enum PdfKind
    {
        /// <summary>The PDF <c>null</c> value.</summary>
        Null,

        /// <summary>A PDF boolean (<c>true</c>/<c>false</c>).</summary>
        Boolean,

        /// <summary>A PDF integer or real number.</summary>
        Number,

        /// <summary>A PDF literal or hexadecimal string, decoded to raw bytes.</summary>
        String,

        /// <summary>A PDF name (for example <c>/Type</c>), decoded to text without the leading slash.</summary>
        Name,

        /// <summary>A PDF array.</summary>
        Array,

        /// <summary>A PDF dictionary.</summary>
        Dictionary,

        /// <summary>A PDF stream (a dictionary plus the PdfKit stream that supplies its data).</summary>
        Stream,

        /// <summary>An indirect reference (<c>N G R</c>).</summary>
        Reference,
    }

    /// <summary>
    ///     An internal tagged-union representation of a PDF value, bridged from the PdfKit object model (see
    ///     <c>PdfDocument.PdfKit.cs</c>) so the color-space, function, shading, pattern, image-dictionary and
    ///     font-fallback readers can keep consuming one small, uniform shape. This type is not part of this
    ///     package's public API.
    /// </summary>
    internal sealed class PdfObject
    {
        /// <summary>Gets the kind of value this instance represents.</summary>
        internal PdfKind Kind { get; private init; }

        /// <summary>Gets the boolean value, when <see cref="Kind"/> is <see cref="PdfKind.Boolean"/>.</summary>
        internal bool Boolean { get; private init; }

        /// <summary>Gets the numeric value, when <see cref="Kind"/> is <see cref="PdfKind.Number"/>.</summary>
        internal double Number { get; private init; }

        /// <summary>Gets the raw string bytes, when <see cref="Kind"/> is <see cref="PdfKind.String"/>.</summary>
        internal byte[] Bytes { get; private init; } = [];

        /// <summary>Gets the name text, when <see cref="Kind"/> is <see cref="PdfKind.Name"/>.</summary>
        internal string Text { get; private init; } = string.Empty;

        /// <summary>Gets the array elements, when <see cref="Kind"/> is <see cref="PdfKind.Array"/>.</summary>
        internal List<PdfObject> Items { get; private init; } = [];

        /// <summary>
        ///     Gets the dictionary entries (keyed by name text, without the leading slash), when
        ///     <see cref="Kind"/> is <see cref="PdfKind.Dictionary"/> or <see cref="PdfKind.Stream"/>.
        /// </summary>
        internal Dictionary<string, PdfObject> Entries { get; private init; } = [];

        /// <summary>Gets the referenced object number, when <see cref="Kind"/> is <see cref="PdfKind.Reference"/>.</summary>
        internal int RefNumber { get; private init; }

        /// <summary>Gets the referenced generation number, when <see cref="Kind"/> is <see cref="PdfKind.Reference"/>.</summary>
        internal int RefGeneration { get; private init; }

        /// <summary>
        ///     Gets or sets the PdfKit stream a <see cref="PdfKind.Stream"/> value was bridged from; the
        ///     stream's data comes from PdfKit.
        /// </summary>
        internal DemaConsulting.PdfKit.Objects.PdfStream? KitStream { get; set; }

        /// <summary>
        ///     Gets or sets, for a bridged image stream, the data bytes after PdfKit removed every
        ///     filter except the image-specific ones (the entries of <c>/Filter</c> and
        ///     <c>/DecodeParms</c> on the bridged dictionary are the remaining ones). <see langword="null"/>
        ///     for every other value.
        /// </summary>
        internal byte[]? KitData { get; set; }

        /// <summary>The single, shared <see cref="PdfKind.Null"/> instance.</summary>
        internal static readonly PdfObject NullValue = new() { Kind = PdfKind.Null };

        internal static PdfObject FromBoolean(bool value) => new() { Kind = PdfKind.Boolean, Boolean = value };

        internal static PdfObject FromNumber(double value) => new() { Kind = PdfKind.Number, Number = value };

        internal static PdfObject FromString(byte[] value) => new() { Kind = PdfKind.String, Bytes = value };

        internal static PdfObject FromName(string value) => new() { Kind = PdfKind.Name, Text = value };

        internal static PdfObject FromArray(List<PdfObject> items) => new() { Kind = PdfKind.Array, Items = items };

        internal static PdfObject FromDictionary(Dictionary<string, PdfObject> entries) =>
            new() { Kind = PdfKind.Dictionary, Entries = entries };

        internal static PdfObject FromStream(Dictionary<string, PdfObject> entries) =>
            new() { Kind = PdfKind.Stream, Entries = entries };

        internal static PdfObject FromReference(int number, int generation) =>
            new() { Kind = PdfKind.Reference, RefNumber = number, RefGeneration = generation };

        /// <summary>
        ///     Gets the dictionary entry with the given key (without the leading slash), or
        ///     <see langword="null"/> if this is not a dictionary/stream or the key is absent.
        /// </summary>
        /// <param name="key">The entry key, without a leading slash.</param>
        /// <returns>The entry's value, or <see langword="null"/>.</returns>
        internal PdfObject? Get(string key) => Entries.TryGetValue(key, out var value) ? value : null;
    }

    /// <summary>Gets the text of a dictionary's name-valued entry, or <see langword="null"/> when it is absent or not a name.</summary>
    private static string? GetNameValue(PdfObject dictionary, string key) =>
        dictionary.Get(key) is { Kind: PdfKind.Name } name ? name.Text : null;

    /// <summary>Resolves an object, following one level of indirect reference if necessary.</summary>
    private PdfObject Resolve(PdfObject value) =>
        value.Kind != PdfKind.Reference ? value : ResolveKitReference(value);

    /// <summary>
    ///     Resolves an optional, possibly indirect object, treating a reference that cannot be resolved (an
    ///     object PdfKit cannot read) as absent instead of failing the render.
    /// </summary>
    /// <param name="value">The possibly indirect object, or <see langword="null"/>.</param>
    /// <returns>The resolved object, or <see langword="null"/> when absent or unresolvable.</returns>
    private PdfObject? TryResolve(PdfObject? value)
    {
        if (value is null)
        {
            return null;
        }

        try
        {
            return Resolve(value);
        }
        catch (Exception ex) when (IsReaderFailure(ex))
        {
            return null;
        }
    }

    /// <summary>
    ///     Resolves a stream's <c>/Filter</c> and <c>/DecodeParms</c> into the ordered filter names (empty when
    ///     <c>/Filter</c> is absent) and their parallel, possibly-<see langword="null"/> parameter
    ///     dictionaries. For a bridged image stream these are the filters PdfKit left for the pixel decoders
    ///     (see <c>PdfDocument.PdfKit.cs</c>).
    /// </summary>
    /// <param name="streamObject">The already-resolved stream object.</param>
    /// <returns>The filter names and their parameters.</returns>
    /// <exception cref="InvalidDataException">
    ///     Thrown when <c>/Filter</c> is neither a name nor an array of names, or when <c>/DecodeParms</c> does
    ///     not match <c>/Filter</c>'s own shape.
    /// </exception>
    private (IReadOnlyList<string> Names, IReadOnlyList<PdfObject?> Parms) ResolveFilterPipeline(PdfObject streamObject)
    {
        var filterObject = streamObject.Get("Filter");
        if (filterObject is null)
        {
            return ([], []);
        }

        var resolvedFilter = Resolve(filterObject);
        List<string> names;
        if (resolvedFilter.Kind == PdfKind.Name)
        {
            names = [resolvedFilter.Text];
        }
        else if (resolvedFilter.Kind == PdfKind.Array)
        {
            names = [with(resolvedFilter.Items.Count)];
            foreach (var item in resolvedFilter.Items)
            {
                var resolvedItem = Resolve(item);
                if (resolvedItem.Kind != PdfKind.Name)
                {
                    throw new InvalidDataException("/Filter array entries must be names.");
                }

                names.Add(resolvedItem.Text);
            }
        }
        else
        {
            throw new InvalidDataException("Unsupported /Filter value.");
        }

        return (names, ResolveDecodeParms(streamObject, resolvedFilter, names.Count));
    }

    /// <summary>Resolves <c>/DecodeParms</c> into a list of length <paramref name="filterCount"/>, aligned 1:1 with <c>/Filter</c>.</summary>
    private List<PdfObject?> ResolveDecodeParms(PdfObject streamObject, PdfObject resolvedFilter, int filterCount)
    {
        var parmsObject = streamObject.Get("DecodeParms");
        if (parmsObject is null)
        {
            return [.. new PdfObject?[filterCount]];
        }

        var resolvedParms = Resolve(parmsObject);
        if (resolvedFilter.Kind == PdfKind.Name)
        {
            return [resolvedParms.Kind == PdfKind.Null ? null : resolvedParms];
        }

        if (resolvedParms.Kind != PdfKind.Array)
        {
            throw new InvalidDataException("/DecodeParms must be an array when /Filter is an array.");
        }

        if (resolvedParms.Items.Count != filterCount)
        {
            throw new InvalidDataException("/DecodeParms array length must match /Filter array length.");
        }

        var parms = new List<PdfObject?>(filterCount);
        foreach (var item in resolvedParms.Items)
        {
            var resolvedItem = Resolve(item);
            parms.Add(resolvedItem.Kind == PdfKind.Null ? null : resolvedItem);
        }

        return parms;
    }

    /// <summary>
    ///     Returns a bridged stream's fully decoded data bytes: PdfKit decodes every filter of a non-image
    ///     stream; an image stream's data is what PdfKit left after removing every filter but the image
    ///     codecs (see <see cref="GetStreamRawBytes"/>).
    /// </summary>
    /// <param name="streamObject">The already-resolved stream object.</param>
    /// <returns>The decoded bytes.</returns>
    /// <exception cref="InvalidDataException">Thrown when PdfKit cannot decode the stream.</exception>
    /// <exception cref="UnsupportedImageFeatureException">Thrown when PdfKit does not support one of the stream's filters.</exception>
    private byte[] GetStreamDecodedBytes(PdfObject streamObject)
    {
        if (streamObject.KitData is { } partial)
        {
            return partial;
        }

        return streamObject.KitStream is { } kitStream
            ? DecodeKitStream(kitStream)
            : throw new InvalidDataException("The value is not a stream.");
    }

    /// <summary>
    ///     Returns the bytes a pixel decoder starts from: for an image stream the data PdfKit left after
    ///     removing every filter but the image codecs (<c>DCTDecode</c>, <c>JPXDecode</c>,
    ///     <c>CCITTFaxDecode</c>, <c>JBIG2Decode</c>), otherwise the stream's raw bytes.
    /// </summary>
    /// <param name="streamObject">The already-resolved stream object.</param>
    /// <returns>The bytes.</returns>
    private static byte[] GetStreamRawBytes(PdfObject streamObject) =>
        streamObject.KitData
        ?? streamObject.KitStream?.EncodedData.ToArray()
        ?? throw new InvalidDataException("The value is not a stream.");
}
