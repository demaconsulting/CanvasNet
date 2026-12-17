using System.Text;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.ModelRenderer;

namespace DemaConsulting.CanvasNet.Svg.Serialization;

/// <summary>
///     Loads an SVG document into the typed model: a hardened, budgeted XML read into a flat arena, then a
///     binder that applies the CSS cascade and produces typed nodes.
/// </summary>
/// <remarks>
///     <para>
///         The reader never builds an <c>XElement</c>, never resolves a DTD or an external resource, and never
///         performs I/O beyond reading the stream it is given. Unknown elements are dropped with an
///         <see cref="SvgDiagnostic"/> (and a tombstone); a malformed geometry attribute is stored as a deferred
///         fault on its node (see <see cref="SvgBinder"/>); a load budget of <see cref="SvgLimits"/> or a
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
    public static SvgDocument Read(Stream stream)
    {
        // Phase A: stream into the arena while charging the budgets; phase B: bind typed nodes. The stream is
        // read through a counter so no more than the byte limit is ever consumed, however it encodes characters.
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
        {
            throw new ArgumentException("The stream must be readable.", nameof(stream));
        }

        var raw = SvgRawDocument.Read(new BoundedReadStream(stream, SvgLimits.MaxDocumentBytes));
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
    public static SvgDocument Read(string xml)
    {
        ArgumentNullException.ThrowIfNull(xml);

        // Reject an oversized text before encoding it, so the limit also bounds the bytes allocated for it
        if (xml.Length > SvgLimits.MaxDocumentCharacters)
        {
            throw new InvalidDataException(
                string.Create(System.Globalization.CultureInfo.InvariantCulture, $"The document is longer than {SvgLimits.MaxDocumentCharacters} characters."));
        }

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return Read(stream);
    }

    /// <summary>Reads the root element of an SVG document for its intrinsic size, without its body unless the size needs it.</summary>
    /// <remarks>
    ///     The cost is the root start-tag alone for a root with a <c>viewBox</c> or a size in absolute units. A root size in a
    ///     font-relative unit depends on the font a style sheet may set, so then the whole document is read; a body that
    ///     cannot be read leaves the size to the start-tag.
    /// </remarks>
    /// <param name="stream">The readable stream; it is left open.</param>
    /// <returns>The typed root; its children are present only when the whole document was read.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="stream"/> is not readable.</exception>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the stream is not well-formed XML up to the root start-tag, the root is not <c>svg</c>, or the
    ///     start-tag breaks a limit.
    /// </exception>
    public static SvgRoot ReadRoot(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
        {
            throw new ArgumentException("The stream must be readable.", nameof(stream));
        }

        var raw = SvgRawDocument.ReadHeader(
            new BoundedReadStream(stream, SvgLimits.MaxDocumentBytes),
            static header => SvgModelRenderer.RootSizeDependsOnFont(SvgBinder.Bind(header).Root));
        return SvgBinder.Bind(raw).Root;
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

    /// <summary>Initializes a wrapper.</summary>
    /// <param name="inner">The readable stream.</param>
    /// <param name="limit">The most bytes that may be read.</param>
    public BoundedReadStream(Stream inner, long limit)
    {
        _inner = inner;
        _limit = limit;
    }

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
        _consumed += read;
        if (_consumed > _limit)
        {
            throw new InvalidDataException(
                string.Create(System.Globalization.CultureInfo.InvariantCulture, $"The document is larger than {_limit} bytes."));
        }

        return read;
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
