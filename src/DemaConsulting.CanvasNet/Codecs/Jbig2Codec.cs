namespace DemaConsulting.CanvasNet.Codecs;

/// <summary>
///     Decodes JBIG2 (ITU-T T.88 | ISO/IEC 14492) bilevel images in the embedded stream organization that PDF
///     uses for the <c>/JBIG2Decode</c> filter (ISO 32000-1 section 7.4.7), into a <see cref="Jbig2Image"/>.
/// </summary>
/// <remarks>
///     <para>
///         This is a decode-only, dependency-free implementation of the standard's lossless and text modes: the
///         segment structure (headers, page information, stripes, end of page), generic regions with either MMR
///         (ITU-T T.6) or arithmetic coding with templates 0 to 3, adaptive template pixels and typical prediction, and
///         the text mode of scanned-document encoders: symbol dictionaries (arithmetic or Huffman coded, with
///         refinement and aggregation, imported and exported symbols and retained coding contexts), text regions
///         (arithmetic or Huffman coded, with every reference corner, transposition, strips and refinement of instances),
///         generic refinement regions, intermediate regions and the standard and user-defined Huffman tables, combined
///         onto the page with any of the five combination operators. A page of unknown height
///         built from stripes is supported. The optional global segments of a PDF image (<c>/JBIG2Globals</c>) are
///         decoded before the image's own segments, so the symbol dictionaries they hold serve the image's text regions.
///     </para>
///     <para>
///         Pattern dictionaries, halftone regions, the extended generic template and color extensions are not
///         supported yet. A stream that uses one is rejected with <see cref="UnsupportedImageFeatureException"/>,
///         whose message names the segment type, so a caller can report what is missing instead of drawing a page
///         without its halftones. The stand-alone file organization (file header, random access) is not supported
///         either, because PDF never uses it.
///     </para>
///     <para>
///         The decoder fails closed: malformed or truncated structure raises <see cref="InvalidDataException"/>, and
///         inputs that would need unreasonable memory or time are rejected with it as well; the bounds are the
///         <see cref="Jbig2DecoderLimits"/>, checked against the headers before anything is allocated. There is no
///         recovery or partial decoding. Every structural field is validated where it is parsed; a last-resort
///         backstop converts an index or arithmetic fault that slipped through into
///         <see cref="InvalidDataException"/> as well. All members are stateless and thread-safe.
///     </para>
/// </remarks>
public static class Jbig2Codec
{
    /// <summary>
    ///     Decodes a JBIG2 embedded stream, with the default <see cref="Jbig2DecoderLimits"/>.
    /// </summary>
    /// <param name="data">The segments of the image: what a PDF image stream holds after its other filters are removed.</param>
    /// <param name="globals">
    ///     The global segments shared by several images (the decoded <c>/JBIG2Globals</c> stream of a PDF), or
    ///     <see langword="null"/> for none. They are decoded before <paramref name="data"/>.
    /// </param>
    /// <returns>The decoded page.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="data"/> is null.</exception>
    /// <exception cref="InvalidDataException">Thrown when the data is malformed or exceeds the default limits.</exception>
    /// <exception cref="UnsupportedImageFeatureException">Thrown when the data uses a feature the decoder does not support.</exception>
    public static Jbig2Image Decode(byte[] data, byte[]? globals = null) => Decode(data, globals, Jbig2DecoderLimits.Default);

    /// <summary>
    ///     Decodes a JBIG2 embedded stream, enforcing the given limits.
    /// </summary>
    /// <param name="data">The segments of the image; see <see cref="Decode(byte[], byte[])"/>.</param>
    /// <param name="globals">The global segments, or <see langword="null"/>; see <see cref="Decode(byte[], byte[])"/>.</param>
    /// <param name="limits">The resource limits to enforce.</param>
    /// <returns>The decoded page.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="data"/> or <paramref name="limits"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a limit is not positive or is too large.</exception>
    /// <exception cref="InvalidDataException">Thrown when the data is malformed or exceeds <paramref name="limits"/>.</exception>
    /// <exception cref="UnsupportedImageFeatureException">Thrown when the data uses a feature the decoder does not support.</exception>
    public static Jbig2Image Decode(byte[] data, byte[]? globals, Jbig2DecoderLimits limits)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(limits);
        limits.Validate();

        return Guard(() => new Jbig2Decoder(limits).Decode(data, globals));
    }

    /// <summary>
    ///     A last-resort backstop for the decoding steps: converts an index or arithmetic fault into
    ///     <see cref="InvalidDataException"/> so that only the documented exception types escape on bad input.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="action">The decoding step.</param>
    /// <returns>The step's result.</returns>
    /// <remarks>
    ///     This is deliberately narrow. Every structural field is validated explicitly where it is parsed, so
    ///     well-understood malformed input fails with a specific message and no inner exception. Only
    ///     <see cref="IndexOutOfRangeException"/> and <see cref="OverflowException"/> are mapped; the original is
    ///     kept as the inner exception. Null references, invalid casts and out-of-memory conditions are never mapped:
    ///     they indicate decoder defects and propagate. Memory is bounded up front by
    ///     <see cref="Jbig2DecoderLimits"/> instead of by catching <see cref="OutOfMemoryException"/>.
    /// </remarks>
    private static T Guard<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (Exception ex) when (ex is IndexOutOfRangeException or OverflowException)
        {
            throw new InvalidDataException("Invalid JBIG2 data: " + ex.Message, ex);
        }
    }
}
