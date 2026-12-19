using System.Text;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.ModelRenderer;

namespace DemaConsulting.CanvasNet.Svg.Serialization;

/// <summary>
///     The budgets of a document read, which a caller may lower: the characters that are not embedded image data, the
///     characters of embedded image data, the elements, the nesting depth, the length of an attribute value, and the
///     path and polygon work. The defaults are the constants of <see cref="SvgLimits"/>.
/// </summary>
/// <param name="DocumentCharacters">The most characters of the document that are not embedded image data.</param>
/// <param name="ImageDataCharacters">The most characters of embedded image data (the values of the <c>data:</c> URI attributes).</param>
/// <param name="MaxElements">The most elements.</param>
/// <param name="MaxDepth">The deepest element nesting.</param>
/// <param name="MaxAttributeLength">The longest attribute value that is not embedded image data.</param>
/// <param name="MaxGeometryWork">The most path commands and polygon points in the whole document.</param>
internal sealed record SvgReadLimits(
    int DocumentCharacters,
    long ImageDataCharacters,
    int MaxElements = SvgLimits.MaxElements,
    int MaxDepth = SvgLimits.MaxDepth,
    int MaxAttributeLength = SvgLimits.MaxAttributeLength,
    long MaxGeometryWork = SvgLimits.MaxGeometryWork)
{
    /// <summary>Gets the budgets of a caller's options.</summary>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The budgets.</returns>
    public static SvgReadLimits From(SvgReadOptions? options) =>
        options is null
            ? Default
            : new SvgReadLimits(
                options.MaxDocumentCharacters,
                options.MaxImageDataCharacters,
                options.MaxElements,
                options.MaxDepth,
                options.MaxAttributeLength,
                options.MaxGeometryWork);

    public static SvgReadLimits Default { get; } = new(SvgLimits.MaxDocumentCharacters, SvgLimits.MaxImageDataCharacters);

    /// <summary>Gets the most bytes a stream may deliver: four per character of the document and one per character of image data.</summary>
    public long InputBytes => (4L * DocumentCharacters) + ImageDataCharacters;

    /// <summary>Gets the most characters the XML reader may consume, whatever they are: the sum of both budgets.</summary>
    public int HardCharacters => (int)Math.Min(int.MaxValue, DocumentCharacters + ImageDataCharacters);
}

/// <summary>
///     Loads an SVG document into the typed model: a hardened, budgeted XML read into a flat arena, then a
///     binder that applies the CSS cascade and produces typed nodes.
/// </summary>
/// <remarks>
///     <para>
///         The reader never builds an <c>XElement</c>, never resolves a DTD or an external resource, and never
///         performs I/O beyond reading the stream it is given. Unknown elements are dropped with an
///         <see cref="SvgDiagnostic"/>; a malformed geometry attribute is kept as a deferred
///         fault of its node (see <see cref="SvgBinder"/>); a load budget of <see cref="SvgLimits"/> or a
///         malformed document fails the load with an <see cref="InvalidDataException"/>.
///     </para>
///     <para>The class is stateless and thread-safe; each call reads its own stream.</para>
/// </remarks>
internal static class SvgReader
{
    /// <summary>Reads an SVG document from a stream.</summary>
    /// <param name="stream">The readable stream; it is left open.</param>
    /// <returns>The typed document with its load findings.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="stream"/> is not readable.</exception>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the stream is not well-formed XML (the message names the line and column), declares a
    ///     DTD, has a root other than <c>svg</c>, or exceeds a load budget (see <see cref="SvgLimits"/>).
    /// </exception>
    public static SvgDocument Read(Stream stream) => Read(stream, null);

    /// <summary>Reads an SVG document from a stream under the given budgets.</summary>
    /// <param name="stream">The readable stream; it is left open.</param>
    /// <param name="limits">The size budgets, or <see langword="null"/> for <see cref="SvgReadLimits.Default"/>.</param>
    /// <returns>The typed document with its load findings.</returns>
    /// <exception cref="InvalidDataException">See <see cref="Read(Stream)"/>.</exception>
    internal static SvgDocument Read(Stream stream, SvgReadLimits? limits)
    {
        limits ??= SvgReadLimits.Default;
        // Phase A: stream into the arena while charging the budgets; phase B: bind typed nodes. The stream is
        // read through a counter so no more than the byte limit is ever consumed, however it encodes characters.
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
        {
            throw new ArgumentException("The stream must be readable.", nameof(stream));
        }

        var raw = SvgRawDocument.Read(new BoundedReadStream(stream, limits.InputBytes), limits);
        return SvgBinder.Bind(raw);
    }

    /// <summary>Reads an SVG document from text.</summary>
    /// <param name="xml">The document text; an XML declaration, if present, must not name a non-UTF-8 encoding.</param>
    /// <returns>The typed document with its load findings.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="xml"/> is null.</exception>
    /// <exception cref="InvalidDataException">
    ///     See <see cref="Read(Stream)"/>; also thrown, before any copy of the text is made, when it is longer than
    ///     <see cref="SvgLimits.MaxDocumentCharacters"/> characters.
    /// </exception>
    public static SvgDocument Read(string xml) => Read(xml, null);

    /// <summary>Reads an SVG document from text under the given budgets.</summary>
    /// <param name="xml">The document text.</param>
    /// <param name="limits">The size budgets, or <see langword="null"/> for <see cref="SvgReadLimits.Default"/>.</param>
    /// <returns>The typed document with its load findings.</returns>
    /// <exception cref="InvalidDataException">See <see cref="Read(string)"/>.</exception>
    internal static SvgDocument Read(string xml, SvgReadLimits? limits)
    {
        ArgumentNullException.ThrowIfNull(xml);
        limits ??= SvgReadLimits.Default;

        // Reject an oversized text before encoding it, so the limit also bounds the bytes allocated for it; whether the
        // characters beyond the document budget are embedded image data is decided as the text is read
        if (xml.Length > limits.DocumentCharacters + limits.ImageDataCharacters)
        {
            throw new InvalidDataException(
                string.Create(System.Globalization.CultureInfo.InvariantCulture, $"The document is longer than {limits.DocumentCharacters} characters, not counting {limits.ImageDataCharacters} characters of embedded image data."));
        }

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return Read(stream, limits);
    }

    /// <summary>Reads the root element of an SVG document for its intrinsic size, without its body unless the size needs it.</summary>
    /// <remarks>
    ///     The cost is the root start-tag alone for a root with a <c>viewBox</c> or a size in absolute units. A root size in a
    ///     font-relative unit depends on the font a style sheet may set, so then the whole document is read; a body that
    ///     cannot be read leaves the size to the start-tag.
    /// </remarks>
    /// <param name="stream">The readable stream; it is left open.</param>
    /// <returns>The typed document; its root has children only when the whole document was read.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="stream"/> is not readable.</exception>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the stream is not well-formed XML up to the root start-tag, the root is not <c>svg</c>, or the
    ///     start-tag breaks a limit.
    /// </exception>
    public static SvgDocument ReadHeader(Stream stream) => ReadHeader(stream, null);

    /// <summary>Reads the root element of an SVG document under the given budgets.</summary>
    /// <param name="stream">The readable stream; it is left open.</param>
    /// <param name="limits">The size budgets, or <see langword="null"/> for <see cref="SvgReadLimits.Default"/>.</param>
    /// <returns>The typed document.</returns>
    /// <exception cref="InvalidDataException">See <see cref="ReadHeader(Stream)"/>.</exception>
    internal static SvgDocument ReadHeader(Stream stream, SvgReadLimits? limits)
    {
        limits ??= SvgReadLimits.Default;
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
        {
            throw new ArgumentException("The stream must be readable.", nameof(stream));
        }

        var raw = SvgRawDocument.ReadHeader(
            new BoundedReadStream(stream, limits.InputBytes),
            static header => SvgModelRenderer.RootSizeDependsOnFont(SvgBinder.Bind(header)),
            limits);
        return SvgBinder.Bind(raw);
    }
}

/// <summary>
///     A forward-only read wrapper that counts the bytes it hands out and fails the load, deterministically, once a
///     limit is passed.
/// </summary>
/// <remarks>
///     It makes the document size limit independent of how the reader buffers or decodes: nothing beyond
///     <c>limit</c> bytes plus one read is ever pulled from the source. The wrapper does not own the stream.
/// </remarks>
internal sealed class BoundedReadStream : Stream
{
    /// <summary>The stream being limited.</summary>
    private readonly Stream _inner;

    /// <summary>The most bytes that may be read.</summary>
    private readonly long _limit;

    /// <summary>The bytes handed out so far.</summary>
    private long _consumed;

    /// <summary>The bytes handed out so far that are not UTF-8 continuation bytes: the characters of a UTF-8 or ASCII document.</summary>
    private long _leadBytes;

    /// <summary>Whether the document starts with a UTF-16 byte order mark, so that two bytes are one character.</summary>
    private bool _utf16;

    /// <summary>The first byte handed out, kept until the second tells whether the document starts with a UTF-16 byte order mark.</summary>
    private int _firstByte = -1;

    /// <summary>Initializes a wrapper.</summary>
    /// <param name="inner">The readable stream.</param>
    /// <param name="limit">The most bytes that may be read.</param>
    public BoundedReadStream(Stream inner, long limit)
    {
        _inner = inner;
        _limit = limit;
    }

    /// <summary>
    ///     Gets the number of characters handed out so far, counted from the bytes: one for each byte that does not continue a UTF-8
    ///     character, or one for each two bytes of a document with a UTF-16 byte order mark. It is exact for ASCII and UTF-8, and
    ///     never more than the characters the XML reader counts for the same bytes, so a budget on it never rejects a document the
    ///     writer of the library may write.
    /// </summary>
    public long Characters => _utf16 ? _consumed / 2 : _leadBytes;

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidDataException">Thrown when the bytes read pass the limit.</exception>
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    /// <inheritdoc/>
    /// <exception cref="InvalidDataException">Thrown when the bytes read pass the limit.</exception>
    public override int Read(Span<byte> buffer)
    {
        // Never ask the source for more than the limit still allows plus one byte, which proves the overrun
        var room = _limit - _consumed + 1;
        var read = _inner.Read(buffer[..(int)Math.Min(buffer.Length, room)]);
        Count(buffer[..read]);
        _consumed += read;
        if (_consumed > _limit)
        {
            throw new InvalidDataException(
                string.Create(System.Globalization.CultureInfo.InvariantCulture, $"The document is larger than {_limit} bytes."));
        }

        return read;
    }

    /// <summary>Counts the lead bytes of the bytes just read, and recognizes a UTF-16 byte order mark at the start.</summary>
    /// <param name="bytes">The bytes.</param>
    private void Count(ReadOnlySpan<byte> bytes)
    {
        var seen = 0;
        foreach (var value in bytes)
        {
            var position = _consumed + seen++;
            if (position == 0)
            {
                _firstByte = value;
            }
            else if (position == 1)
            {
                _utf16 = (_firstByte == 0xFF && value == 0xFE) || (_firstByte == 0xFE && value == 0xFF);
            }

            if ((value & 0xC0) != 0x80)
            {
                _leadBytes++;
            }
        }
    }

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
