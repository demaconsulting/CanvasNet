using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Codecs;

/// <summary>
///     The resource limits enforced by <see cref="Jbig2Codec"/> while decoding untrusted JBIG2 data.
/// </summary>
/// <remarks>
///     <para>
///         Every limit is checked against a header field before the memory or work it governs is spent, so a few
///         bytes of input cannot make the decoder allocate or compute more than the limits allow. Exceeding a limit
///         raises <see cref="InvalidDataException"/> with a message that names the limit.
///     </para>
///     <para>
///         Arithmetic-coded regions are not bounded by the length of their data (a blank region of millions of
///         pixels codes in a few bytes), which is why the total pixels decoded are limited separately from the size
///         of any one bitmap. The defaults follow <see cref="Surface.MaxDimension"/>; a caller that knows the
///         expected image (for example a PDF image dictionary with its own <c>/Width</c> and <c>/Height</c>) can pass
///         tighter limits to <see cref="Jbig2Codec.Decode(byte[], byte[], Jbig2DecoderLimits)"/>.
///     </para>
/// </remarks>
public sealed record Jbig2DecoderLimits
{
    /// <summary>Gets the default limits used by <see cref="Jbig2Codec.Decode(byte[], byte[])"/>.</summary>
    public static Jbig2DecoderLimits Default { get; } = new();

    /// <summary>Gets the maximum number of input bytes (the stream plus its global segments). The default is 256 MiB.</summary>
    public long MaxInputBytes { get; init; } = 256L * 1024 * 1024;

    /// <summary>Gets the maximum page and region width in pixels. The default is <see cref="Surface.MaxDimension"/>.</summary>
    public int MaxWidth { get; init; } = Surface.MaxDimension;

    /// <summary>Gets the maximum page and region height in pixels. The default is <see cref="Surface.MaxDimension"/>.</summary>
    public int MaxHeight { get; init; } = Surface.MaxDimension;

    /// <summary>
    ///     Gets the maximum number of pixels (width times height) of the page and of any one region bitmap. The default
    ///     is 2^26, the pixels of the largest default image.
    /// </summary>
    public long MaxPixels { get; init; } = 1L << 26;

    /// <summary>
    ///     Gets the maximum number of region pixels decoded in total, summed over all segments: the work limit.
    ///     The default is 2^28 (four full default pages).
    /// </summary>
    public long MaxRegionPixels { get; init; } = 1L << 28;

    /// <summary>Gets the maximum number of segments (including the global ones). The default is 65536.</summary>
    public int MaxSegments { get; init; } = 65536;

    /// <summary>Gets the maximum data length of one segment in bytes. The default is 64 MiB.</summary>
    public long MaxSegmentDataBytes { get; init; } = 64L * 1024 * 1024;

    /// <summary>
    ///     Gets the maximum number of symbols of one symbol dictionary (the input symbols it takes from the dictionaries it
    ///     refers to plus the new ones it defines) and of one text region (the symbols it can draw). The default is 2^18.
    /// </summary>
    public int MaxSymbols { get; init; } = 1 << 18;

    /// <summary>
    ///     Gets the maximum number of pixels of the symbols decoded in total, summed over all symbol dictionaries
    ///     including the symbols a dictionary does not export. The default is 2^27 (16 MiB of bitmap data).
    /// </summary>
    public long MaxSymbolPixels { get; init; } = 1L << 27;

    /// <summary>
    ///     Gets the maximum number of symbol instances of one text region, the count its header declares. The default is 2^22.
    /// </summary>
    public int MaxTextInstances { get; init; } = 1 << 22;

    /// <summary>
    ///     Gets the maximum number of lines of a user-defined Huffman table (a code table segment). The default is 65536.
    /// </summary>
    public int MaxHuffmanTableLines { get; init; } = 1 << 16;

    /// <summary>
    ///     Gets the maximum number of lines of all the user-defined Huffman tables of a stream together: the tables are kept
    ///     for the segments that use them, so this bounds their storage. Each table is charged before it is parsed, at the
    ///     most lines its data can hold. The default is 2^20.
    /// </summary>
    public int MaxRetainedTableLines { get; init; } = 1 << 20;

    /// <summary>
    ///     Gets the maximum number of symbols kept by all the symbol dictionaries of a stream together (the new symbols each
    ///     defines plus the symbols it exports, charged before they are decoded). The default is 2^22.
    /// </summary>
    public int MaxRetainedSymbols { get; init; } = 1 << 22;

    /// <summary>Checks that every limit is positive and within the range the decoder can honor.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a limit is not positive or is too large.</exception>
    internal void Validate()
    {
        Check(MaxInputBytes, int.MaxValue, nameof(MaxInputBytes));
        Check(MaxWidth, int.MaxValue, nameof(MaxWidth));
        Check(MaxHeight, int.MaxValue, nameof(MaxHeight));
        Check(MaxPixels, 1L << 34, nameof(MaxPixels));
        Check(MaxRegionPixels, long.MaxValue / 2, nameof(MaxRegionPixels));
        Check(MaxSegments, int.MaxValue, nameof(MaxSegments));
        Check(MaxSegmentDataBytes, int.MaxValue, nameof(MaxSegmentDataBytes));
        Check(MaxSymbols, 1 << 24, nameof(MaxSymbols));
        Check(MaxSymbolPixels, long.MaxValue / 2, nameof(MaxSymbolPixels));
        Check(MaxTextInstances, int.MaxValue, nameof(MaxTextInstances));
        Check(MaxHuffmanTableLines, 1 << 24, nameof(MaxHuffmanTableLines));
        Check(MaxRetainedTableLines, int.MaxValue, nameof(MaxRetainedTableLines));
        Check(MaxRetainedSymbols, int.MaxValue, nameof(MaxRetainedSymbols));
    }


    /// <summary>Checks one limit.</summary>
    private static void Check(long value, long max, string name)
    {
        if (value < 1 || value > max)
        {
            throw new ArgumentOutOfRangeException(name, value, "The limit must be between 1 and " + max + ".");
        }
    }
}
