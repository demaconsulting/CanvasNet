using DemaConsulting.CanvasNet.Codecs;

namespace DemaConsulting.CanvasNet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     The ITU-T T.6 two-dimensional mode codes (section 4.2.1): how the next changing
    ///     element on the current coding line relates to the reference (previous) line's own
    ///     changing elements.
    /// </summary>
    internal enum CcittMode
    {
        /// <summary>The current color run extends past the reference line's <c>b2</c> changing element without itself changing color.</summary>
        Pass,

        /// <summary>Two explicit run-length codes (current color, then the opposite color) describe the next two changing elements.</summary>
        Horizontal,

        /// <summary>The next changing element is at the reference line's <c>b1</c> position (0 offset).</summary>
        V0,

        /// <summary>The next changing element is 1 pixel to the right of <c>b1</c>.</summary>
        VR1,

        /// <summary>The next changing element is 2 pixels to the right of <c>b1</c>.</summary>
        VR2,

        /// <summary>The next changing element is 3 pixels to the right of <c>b1</c>.</summary>
        VR3,

        /// <summary>The next changing element is 1 pixel to the left of <c>b1</c>.</summary>
        VL1,

        /// <summary>The next changing element is 2 pixels to the left of <c>b1</c>.</summary>
        VL2,

        /// <summary>The next changing element is 3 pixels to the left of <c>b1</c>.</summary>
        VL3,
    }

    /// <summary>
    ///     The ITU-T T.6 two-dimensional mode code table: each entry's bit length/value maps to
    ///     one <see cref="CcittMode"/> member. Prefix-free, so <see cref="ReadMode"/> can read one
    ///     bit at a time and stop at the first match. Deliberately <see langword="internal"/>
    ///     (not <see langword="private"/>), together with <see cref="CcittMode"/> and
    ///     <see cref="ReadMode"/>, so a defensive unit test can feed every table entry's own exact
    ///     bits back through the same decoder the production code path uses - mirroring
    ///     <see cref="WhiteCodeTable"/>'s own identical visibility rationale.
    /// </summary>
    internal static readonly Dictionary<(int Length, int Code), CcittMode> ModeCodeTable = new()
    {
        [(1, 0b1)] = CcittMode.V0,
        [(3, 0b001)] = CcittMode.Horizontal,
        [(3, 0b011)] = CcittMode.VR1,
        [(3, 0b010)] = CcittMode.VL1,
        [(4, 0b0001)] = CcittMode.Pass,
        [(6, 0b000011)] = CcittMode.VR2,
        [(6, 0b000010)] = CcittMode.VL2,
        [(7, 0b0000011)] = CcittMode.VR3,
        [(7, 0b0000010)] = CcittMode.VL3,
    };

    /// <summary>The longest bit length any <see cref="ModeCodeTable"/> entry uses.</summary>
    private const int MaxModeCodeLength = 7;

    /// <summary>The longest bit length any White/Black run-length code table entry uses (ITU-T T.4 Table 3b's 13-bit Black codes).</summary>
    private const int MaxRunLengthCodeLength = 13;

    /// <summary>
    ///     The ITU-T T.4 Table 3 White terminating (run lengths <c>0</c>-<c>63</c>) and makeup
    ///     (<c>64</c>-<c>1728</c>) Modified Huffman run-length codes, as <c>(bit length, code
    ///     value, run length)</c> triples. Transcribed from libtiff's independently published,
    ///     widely-used <c>TIFFFaxWhiteCodes</c> table (<c>libtiff/t4.h</c>), itself a direct
    ///     encoding of the ITU-T T.4 recommendation's own published table - used here only as a
    ///     cross-check source, not copied code (these are the recommendation's own numeric
    ///     values, not copyrightable expression).
    /// </summary>
    private static readonly (int Length, int Code, int Run)[] WhiteCodeEntries =
    [
        (8, 0x35, 0), (6, 0x7, 1), (4, 0x7, 2), (4, 0x8, 3), (4, 0xB, 4), (4, 0xC, 5), (4, 0xE, 6), (4, 0xF, 7),
        (5, 0x13, 8), (5, 0x14, 9), (5, 0x7, 10), (5, 0x8, 11), (6, 0x8, 12), (6, 0x3, 13), (6, 0x34, 14), (6, 0x35, 15),
        (6, 0x2A, 16), (6, 0x2B, 17), (7, 0x27, 18), (7, 0xC, 19), (7, 0x8, 20), (7, 0x17, 21), (7, 0x3, 22), (7, 0x4, 23),
        (7, 0x28, 24), (7, 0x2B, 25), (7, 0x13, 26), (7, 0x24, 27), (7, 0x18, 28),
        (8, 0x2, 29), (8, 0x3, 30), (8, 0x1A, 31), (8, 0x1B, 32), (8, 0x12, 33), (8, 0x13, 34), (8, 0x14, 35), (8, 0x15, 36),
        (8, 0x16, 37), (8, 0x17, 38), (8, 0x28, 39), (8, 0x29, 40), (8, 0x2A, 41), (8, 0x2B, 42), (8, 0x2C, 43), (8, 0x2D, 44),
        (8, 0x4, 45), (8, 0x5, 46), (8, 0xA, 47), (8, 0xB, 48), (8, 0x52, 49), (8, 0x53, 50), (8, 0x54, 51), (8, 0x55, 52),
        (8, 0x24, 53), (8, 0x25, 54), (8, 0x58, 55), (8, 0x59, 56), (8, 0x5A, 57), (8, 0x5B, 58), (8, 0x4A, 59), (8, 0x4B, 60),
        (8, 0x32, 61), (8, 0x33, 62), (8, 0x34, 63),
        (5, 0x1B, 64), (5, 0x12, 128), (6, 0x17, 192), (7, 0x37, 256), (8, 0x36, 320), (8, 0x37, 384), (8, 0x64, 448), (8, 0x65, 512),
        (8, 0x68, 576), (8, 0x67, 640), (9, 0xCC, 704), (9, 0xCD, 768), (9, 0xD2, 832), (9, 0xD3, 896), (9, 0xD4, 960), (9, 0xD5, 1024),
        (9, 0xD6, 1088), (9, 0xD7, 1152), (9, 0xD8, 1216), (9, 0xD9, 1280), (9, 0xDA, 1344), (9, 0xDB, 1408), (9, 0x98, 1472), (9, 0x99, 1536),
        (9, 0x9A, 1600), (6, 0x18, 1664), (9, 0x9B, 1728),
    ];

    /// <summary>
    ///     The ITU-T T.4 Table 2 Black terminating (run lengths <c>0</c>-<c>63</c>) and makeup
    ///     (<c>64</c>-<c>1728</c>) Modified Huffman run-length codes - see
    ///     <see cref="WhiteCodeEntries"/>'s remarks for the transcription source/provenance.
    /// </summary>
    private static readonly (int Length, int Code, int Run)[] BlackCodeEntries =
    [
        (10, 0x37, 0), (3, 0x2, 1), (2, 0x3, 2), (2, 0x2, 3), (3, 0x3, 4), (4, 0x3, 5), (4, 0x2, 6), (5, 0x3, 7),
        (6, 0x5, 8), (6, 0x4, 9), (7, 0x4, 10), (7, 0x5, 11), (7, 0x7, 12), (8, 0x4, 13), (8, 0x7, 14), (9, 0x18, 15),
        (10, 0x17, 16), (10, 0x18, 17), (10, 0x8, 18), (11, 0x67, 19), (11, 0x68, 20), (11, 0x6C, 21), (11, 0x37, 22), (11, 0x28, 23),
        (11, 0x17, 24), (11, 0x18, 25), (12, 0xCA, 26), (12, 0xCB, 27), (12, 0xCC, 28), (12, 0xCD, 29), (12, 0x68, 30), (12, 0x69, 31),
        (12, 0x6A, 32), (12, 0x6B, 33), (12, 0xD2, 34), (12, 0xD3, 35), (12, 0xD4, 36), (12, 0xD5, 37), (12, 0xD6, 38), (12, 0xD7, 39),
        (12, 0x6C, 40), (12, 0x6D, 41), (12, 0xDA, 42), (12, 0xDB, 43), (12, 0x54, 44), (12, 0x55, 45), (12, 0x56, 46), (12, 0x57, 47),
        (12, 0x64, 48), (12, 0x65, 49), (12, 0x52, 50), (12, 0x53, 51), (12, 0x24, 52), (12, 0x37, 53), (12, 0x38, 54), (12, 0x27, 55),
        (12, 0x28, 56), (12, 0x58, 57), (12, 0x59, 58), (12, 0x2B, 59), (12, 0x2C, 60), (12, 0x5A, 61), (12, 0x66, 62), (12, 0x67, 63),
        (10, 0xF, 64), (12, 0xC8, 128), (12, 0xC9, 192), (12, 0x5B, 256), (12, 0x33, 320), (12, 0x34, 384), (12, 0x35, 448),
        (13, 0x6C, 512), (13, 0x6D, 576), (13, 0x4A, 640), (13, 0x4B, 704), (13, 0x4C, 768), (13, 0x4D, 832), (13, 0x72, 896),
        (13, 0x73, 960), (13, 0x74, 1024), (13, 0x75, 1088), (13, 0x76, 1152), (13, 0x77, 1216), (13, 0x52, 1280), (13, 0x53, 1344),
        (13, 0x54, 1408), (13, 0x55, 1472), (13, 0x5A, 1536), (13, 0x5B, 1600), (13, 0x64, 1664), (13, 0x65, 1728),
    ];

    /// <summary>
    ///     The ITU-T T.4 Table 3a/3b extended makeup codes (run lengths <c>1792</c>-<c>2560</c>),
    ///     shared verbatim between the White and Black code tables (identical bit patterns for
    ///     both colors) - see <see cref="WhiteCodeEntries"/>'s remarks for the transcription
    ///     source/provenance.
    /// </summary>
    private static readonly (int Length, int Code, int Run)[] ExtendedMakeupCodeEntries =
    [
        (11, 0x8, 1792), (11, 0xC, 1856), (11, 0xD, 1920), (12, 0x12, 1984), (12, 0x13, 2048), (12, 0x14, 2112),
        (12, 0x15, 2176), (12, 0x16, 2240), (12, 0x17, 2304), (12, 0x1C, 2368), (12, 0x1D, 2432), (12, 0x1E, 2496),
        (12, 0x1F, 2560),
    ];

    /// <summary>
    ///     The White run-length code table (<see cref="WhiteCodeEntries"/> merged with the shared
    ///     <see cref="ExtendedMakeupCodeEntries"/>), keyed by <c>(bit length, code value)</c>.
    ///     Deliberately <see langword="internal"/> (not <see langword="private"/>), together with
    ///     <see cref="BlackCodeTable"/>, <see cref="CcittBitReader"/>, and
    ///     <see cref="ReadVariableLengthCode"/>, so a defensive unit test can feed every table
    ///     entry's own exact bits back through the same generic decoder the production code path
    ///     uses, independently of whether a given run length happens to appear in any rendered
    ///     test image.
    /// </summary>
    internal static readonly Dictionary<(int Length, int Code), int> WhiteCodeTable =
        BuildRunLengthCodeTable(WhiteCodeEntries, ExtendedMakeupCodeEntries);

    /// <summary>The Black run-length code table - see <see cref="WhiteCodeTable"/>'s remarks.</summary>
    internal static readonly Dictionary<(int Length, int Code), int> BlackCodeTable =
        BuildRunLengthCodeTable(BlackCodeEntries, ExtendedMakeupCodeEntries);

    /// <summary>Merges a color's own terminating/makeup entries with the shared extended makeup entries into a lookup dictionary.</summary>
    private static Dictionary<(int Length, int Code), int> BuildRunLengthCodeTable(
        (int Length, int Code, int Run)[] colorEntries,
        (int Length, int Code, int Run)[] sharedExtendedEntries)
    {
        var table = new Dictionary<(int Length, int Code), int>(colorEntries.Length + sharedExtendedEntries.Length);
        foreach (var entry in colorEntries)
        {
            table[(entry.Length, entry.Code)] = entry.Run;
        }

        foreach (var entry in sharedExtendedEntries)
        {
            table[(entry.Length, entry.Code)] = entry.Run;
        }

        return table;
    }

    /// <summary>
    ///     The resolved <c>/DecodeParms</c> of a <c>CCITTFaxDecode</c> image (ISO 32000-2 section 7.4.6), as the
    ///     decoder needs them.
    /// </summary>
    /// <param name="K">
    ///     <c>/K</c>: negative for Group 4 (ITU-T T.6, two-dimensional only), <c>0</c> for Group 3 one-dimensional
    ///     (T.4 Modified Huffman) and positive for Group 3 mixed one- and two-dimensional (T.4 Modified READ).
    /// </param>
    /// <param name="Columns">Pixels per row.</param>
    /// <param name="Rows">
    ///     The declared row count, or <c>0</c> when <c>/Rows</c> is absent: then the rows are the ones the data holds
    ///     (up to <paramref name="MaxRows"/>), ending at the end-of-block marker or the end of the data.
    /// </param>
    /// <param name="MaxRows">The most rows to decode when <paramref name="Rows"/> is <c>0</c> (the image's own height).</param>
    /// <param name="BlackIs1"><c>/BlackIs1</c>: whether a black pixel is bit <c>1</c> (default: bit <c>0</c>).</param>
    /// <param name="EncodedByteAlign"><c>/EncodedByteAlign</c>: whether every row starts on a byte boundary.</param>
    /// <param name="EndOfLine"><c>/EndOfLine</c>: whether every Group 3 row is preceded by an <c>EOL</c> code.</param>
    /// <param name="DamagedRowsBeforeError"><c>/DamagedRowsBeforeError</c>: how many damaged rows are repaired before the data is rejected.</param>
    internal readonly record struct CcittOptions(
        int K,
        int Columns,
        int Rows,
        int MaxRows,
        bool BlackIs1,
        bool EncodedByteAlign,
        bool EndOfLine,
        int DamagedRowsBeforeError);

    /// <summary>The result of decoding a <c>CCITTFaxDecode</c> stream.</summary>
    /// <param name="Samples">
    ///     <c>Columns</c> x <paramref name="Rows"/> 8-bit gray samples (one byte per pixel, each either <c>0</c> or
    ///     <c>255</c>), row-major, ready for the shared <c>/ColorSpace</c> pipeline.
    /// </param>
    /// <param name="Rows">The number of rows decoded.</param>
    /// <param name="DamagedRows">The number of damaged rows that were replaced by the row above them.</param>
    internal readonly record struct CcittDecoded(byte[] Samples, int Rows, int DamagedRows);

    /// <summary>
    ///     A row that was read completely but whose geometry is wrong (it is longer or shorter than <c>/Columns</c>, or
    ///     its changing elements run backwards): the bit position after it is still meaningful, unlike after an invalid
    ///     code.
    /// </summary>
    internal sealed class CcittLineLengthException(string message) : InvalidOperationException(message);

    /// <summary>
    ///     One place where a row may start: its bit position, whether it is two-dimensionally coded and whether an
    ///     <c>EOL</c> code preceded it.
    /// </summary>
    private readonly record struct CcittRowStart(long Position, bool TwoDimensional, bool AfterEol);

    /// <summary>The longest run of <c>EOL</c> codes (with their tag bits) a <c>Group 3</c> block ends with (the <c>RTC</c>).</summary>
    private const int ReturnToControlEolCount = 6;

    /// <summary>The fewest zero bits that precede the <c>1</c> bit of an <c>EOL</c> code (<c>000000000001</c>).</summary>
    private const int EolZeroBits = 11;

    /// <summary>
    ///     Decodes a <c>CCITTFaxDecode</c>-filtered image stream: ITU-T T.6 Group 4 (<c>/K</c> negative), and ITU-T
    ///     T.4 Group 3, one-dimensional (<c>/K</c> zero) or mixed one- and two-dimensional (<c>/K</c> positive).
    /// </summary>
    /// <param name="data">The raw (pre-<c>CCITTFaxDecode</c>) stream bytes.</param>
    /// <param name="options">The resolved <c>/DecodeParms</c>; the caller has already bounded the size of the image.</param>
    /// <returns>The decoded samples, the row count and the number of repaired rows.</returns>
    /// <remarks>
    ///     <para>
    ///         Every row is decoded one-dimensionally (<see cref="Decode1DLine"/>) or two-dimensionally
    ///         (<see cref="Decode2DLine"/>, shared by Group 4 and the two-dimensional rows of mixed Group 3) into the
    ///         row's changing elements, then packed (<see cref="PackRow"/>, with <c>/BlackIs1</c> applied) and finally
    ///         expanded into one gray byte per pixel (<see cref="ExpandPackedBitsToGrayBytes"/>). The reference line of
    ///         the first row is the imaginary all-white line.
    ///     </para>
    ///     <para>
    ///         Rows are framed by <see cref="FrameGroup3Row"/> (<c>EOL</c> codes, fill bits, the tag bit of mixed
    ///         coding, byte alignment) or <see cref="FrameGroup4Row"/> (byte alignment, the <c>EOFB</c>). A declared
    ///         <c>/Rows</c> is authoritative: decoding stops after that many rows whatever follows, and data that ends
    ///         before them is rejected. Without it, the rows end at the <c>RTC</c>/<c>EOFB</c> or the end of the
    ///         data, but never exceed <see cref="CcittOptions.MaxRows"/>.
    ///     </para>
    ///     <para>
    ///         A damaged row (an invalid code, a row that is not <c>/Columns</c> wide, or data that ends inside the
    ///         row) is tolerated up to <see cref="CcittOptions.DamagedRowsBeforeError"/> times: the decoder
    ///         resynchronizes at the next <c>EOL</c> (Group 3 only, once an <c>EOL</c> has been seen or
    ///         <c>/EndOfLine</c> is true; a row that was read completely but has the wrong length needs no <c>EOL</c>
    ///         to continue) and repeats the previous row (an all-white row for the first). Anything beyond the limit,
    ///         and damage that cannot be resynchronized, is rejected.
    ///     </para>
    /// </remarks>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the data holds no row, ends before the declared <c>/Rows</c>, or is damaged beyond what
    ///     <see cref="CcittOptions.DamagedRowsBeforeError"/> and the resynchronization rules allow.
    /// </exception>
    private static CcittDecoded DecodeCcittFax(byte[] data, CcittOptions options)
    {
        var columns = options.Columns;
        var group3 = options.K >= 0;
        var rowsKnown = options.Rows > 0;
        var rowLimit = rowsKnown ? options.Rows : options.MaxRows;
        var reader = new CcittBitReader(data);
        var rows = new List<byte[]>(rowsKnown ? Math.Min(rowLimit, 4096) : 64);
        IReadOnlyList<int> referenceChanges = [];
        var previousRow = PackRow([], columns, options.BlackIs1);
        var damaged = 0;
        var sawEol = false;

        while (rows.Count < rowLimit)
        {
            var starts = group3
                ? FrameGroup3Row(reader, options, sawEol)
                : FrameGroup4Row(reader, options);
            if (starts.Count == 0)
            {
                if (rowsKnown)
                {
                    throw new InvalidDataException(
                        $"Truncated CCITTFaxDecode stream: it ends after {rows.Count} of the {options.Rows} declared rows.");
                }

                break;
            }

            var (changes, failure) = DecodeRowFromStarts(reader, starts, referenceChanges, columns, out var usedStart);
            if (changes is not null)
            {
                sawEol |= usedStart.AfterEol;
                previousRow = PackRow(changes, columns, options.BlackIs1);
                rows.Add(previousRow);
                referenceChanges = changes;
                continue;
            }

            // A damaged row: repair it with the row above, when the limit allows, and find where the next row starts
            damaged++;
            var message = failure!.Message;
            if (damaged > options.DamagedRowsBeforeError)
            {
                throw new InvalidDataException(
                    options.DamagedRowsBeforeError == 0
                        ? message
                        : $"{message} (more than the {options.DamagedRowsBeforeError} damaged rows /DamagedRowsBeforeError allows)");
            }

            var resynchronized = ResynchronizeAfterDamage(reader, starts[0].Position, group3 && (sawEol || options.EndOfLine), failure);
            if (!resynchronized && rowsKnown)
            {
                throw new InvalidDataException($"{message} (the damaged row cannot be skipped: no EOL code follows it)");
            }

            rows.Add(previousRow);
            if (!resynchronized)
            {
                break;
            }
        }

        if (rows.Count == 0)
        {
            throw new InvalidDataException("The CCITTFaxDecode stream holds no rows.");
        }

        return new CcittDecoded(ExpandPackedBitsToGrayBytes(rows, columns), rows.Count, damaged);
    }

    /// <summary>
    ///     Decodes one row from the first of <paramref name="starts"/> that reads as a valid row (usually the only one).
    /// </summary>
    /// <param name="reader">The reader; positioned by this method.</param>
    /// <param name="starts">The candidate row starts, most likely first (at least one).</param>
    /// <param name="referenceChanges">The changing elements of the line above.</param>
    /// <param name="columns">Pixels per row.</param>
    /// <param name="usedStart">The start that decoded, or the first candidate when none did.</param>
    /// <returns>The changing elements and no failure, or no changing elements and the failure of the first candidate.</returns>
    private static (List<int>? Changes, Exception? Failure) DecodeRowFromStarts(
        CcittBitReader reader,
        IReadOnlyList<CcittRowStart> starts,
        IReadOnlyList<int> referenceChanges,
        int columns,
        out CcittRowStart usedStart)
    {
        Exception? firstFailure = null;
        usedStart = starts[0];
        foreach (var start in starts)
        {
            reader.Position = start.Position;
            try
            {
                var changes = start.TwoDimensional
                    ? Decode2DLine(reader, referenceChanges, columns)
                    : Decode1DLine(reader, columns);
                usedStart = start;
                return (changes, null);
            }
            catch (Exception ex) when (ex is InvalidDataException or CcittLineLengthException)
            {
                firstFailure ??= ex;
            }
        }

        return (null, firstFailure);
    }

    /// <summary>
    ///     Positions the reader where the row after a damaged one starts.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="rowStart">The position where the damaged row started.</param>
    /// <param name="eolsExpected">Whether the stream has <c>EOL</c> codes to resynchronize at (Group 3 with <c>EOL</c>s).</param>
    /// <param name="failure">The failure that made the row damaged.</param>
    /// <returns>
    ///     <see langword="true"/> when the reader is at the next <c>EOL</c> (or, for a completely read row, at the
    ///     row after it); <see langword="false"/> when there is no way to continue.
    /// </returns>
    private static bool ResynchronizeAfterDamage(CcittBitReader reader, long rowStart, bool eolsExpected, Exception failure)
    {
        if (eolsExpected)
        {
            reader.Position = rowStart;
            return reader.SeekEol();
        }

        // Without EOL codes the next row can only be found when this one was read completely (the reader is just after it)
        return failure is CcittLineLengthException;
    }

    /// <summary>
    ///     Finds where the next Group 3 row starts, consuming the fill bits, <c>EOL</c> codes and tag bits before it.
    /// </summary>
    /// <param name="reader">The reader, positioned just after the previous row (or at the start of the data).</param>
    /// <param name="options">The resolved parameters.</param>
    /// <param name="sawEol">Whether an <c>EOL</c> has preceded an earlier row of this stream.</param>
    /// <returns>
    ///     The candidate row starts (usually one; two when <c>/EncodedByteAlign</c> makes an <c>EOL</c> ambiguous with
    ///     fill bits followed by an extended make-up code), or none when the block or the data ends here.
    /// </returns>
    /// <remarks>
    ///     An <c>EOL</c> is eleven or more zero bits followed by a one bit: the zeros beyond eleven are the fill bits T.4
    ///     allows before it. It is recognized whether or not <c>/EndOfLine</c> says it is there (the parameter says
    ///     only that it is required; real streams have them regardless). Six <c>EOL</c> codes in a row are the <c>RTC</c>
    ///     and end the block. With <c>/K</c> positive each <c>EOL</c> is followed by a tag bit (<c>1</c>: the next row is
    ///     one-dimensional, <c>0</c>: two-dimensional); a stream without any <c>EOL</c> carries the tag bit before every
    ///     row. A row that follows no <c>EOL</c> starts on the next byte boundary when <c>/EncodedByteAlign</c> is
    ///     true; one that follows an <c>EOL</c> starts right after it, since the encoder aligned the <c>EOL</c> (with
    ///     fill bits before it) so that the row's data begins on a byte boundary.
    /// </remarks>
    private static List<CcittRowStart> FrameGroup3Row(CcittBitReader reader, CcittOptions options, bool sawEol)
    {
        var twoDimensional = false;
        var eols = 0;
        CcittRowStart? alternative = null;
        while (true)
        {
            var before = reader.Position;
            if (!reader.TrySkipEol())
            {
                break;
            }

            // Fill bits followed by a code that starts with zeros (an extended make-up code, or the tag bit and a
            // two-dimensional mode code) look like an EOL: the aligned reading is the alternative when no EOL has
            // been seen so far, because only then can the stream be without EOL codes
            if (eols == 0 && options.EncodedByteAlign && !options.EndOfLine && !sawEol && (before & 7) != 0)
            {
                alternative = AlignedRowStart(reader, options, (before + 7) & ~7L);
            }

            eols++;
            if (options.K > 0)
            {
                if (reader.AtEnd)
                {
                    return [];
                }

                twoDimensional = reader.ReadBit() == 0;
            }

            if (eols >= ReturnToControlEolCount)
            {
                return [];
            }
        }

        if (eols == 0)
        {
            if (options.EncodedByteAlign)
            {
                reader.AlignToByte();
            }

            if (reader.AtEnd || reader.RemainingBitsAreZero())
            {
                return [];
            }

            if (options.K > 0)
            {
                twoDimensional = reader.ReadBit() == 0;
            }
        }
        else if (reader.AtEnd || reader.RemainingBitsAreZero())
        {
            return [];
        }

        var starts = new List<CcittRowStart> { new(reader.Position, twoDimensional, eols > 0) };
        if (alternative is { } aligned)
        {
            starts.Add(aligned);
        }

        return starts;
    }

    /// <summary>
    ///     Gets the row start of the reading in which the Group 3 row follows the fill bits to <paramref name="aligned"/>
    ///     directly (with its tag bit, for mixed coding), without an <c>EOL</c>.
    /// </summary>
    /// <returns>The row start, or <see langword="null"/> when the data ends before it.</returns>
    private static CcittRowStart? AlignedRowStart(CcittBitReader reader, CcittOptions options, long aligned)
    {
        var resume = reader.Position;
        reader.Position = aligned;
        try
        {
            if (reader.AtEnd)
            {
                return null;
            }

            var twoDimensional = options.K > 0 && reader.ReadBit() == 0;
            return new CcittRowStart(reader.Position, twoDimensional, false);
        }
        finally
        {
            reader.Position = resume;
        }
    }

    /// <summary>
    ///     Finds where the next Group 4 row starts: after the fill bits of <c>/EncodedByteAlign</c>, and unless the
    ///     <c>EOFB</c> (two <c>EOL</c> codes), or the end of the data, comes first.
    /// </summary>
    /// <param name="reader">The reader, positioned just after the previous row (or at the start of the data).</param>
    /// <param name="options">The resolved parameters.</param>
    /// <returns>The row start, or none when the block or the data ends here.</returns>
    private static List<CcittRowStart> FrameGroup4Row(CcittBitReader reader, CcittOptions options)
    {
        // The EOFB may directly follow an unaligned row, so it is looked for before the fill bits are skipped (only
        // the complete 24-bit pattern: fill bits followed by a vertical mode code could mimic a lone EOL)
        if (reader.IsEofbAhead())
        {
            return [];
        }

        if (options.EncodedByteAlign)
        {
            reader.AlignToByte();
        }

        // After the alignment no valid mode code begins with eleven zero bits, so a lone EOL is a truncated EOFB
        if (reader.AtEnd || reader.RemainingBitsAreZero() || reader.TrySkipEol())
        {
            return [];
        }

        return [new CcittRowStart(reader.Position, true, false)];
    }

    /// <summary>
    ///     Decodes a single ITU-T T.4 one-dimensional (Modified Huffman) coding line: alternating white and black runs,
    ///     starting with white, until <paramref name="columns"/> pixels are covered.
    /// </summary>
    /// <returns>The decoded line's own changing-element positions, ascending.</returns>
    /// <exception cref="CcittLineLengthException">Thrown when the runs cover more than <paramref name="columns"/> pixels.</exception>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the bit stream is truncated, contains an invalid run-length code, or the line produces an
    ///     implausible number of changing elements.
    /// </exception>
    private static List<int> Decode1DLine(CcittBitReader reader, int columns)
    {
        var changes = new List<int>();
        var position = 0;
        var isBlack = false;
        var maxChanges = (columns * 2) + 16;

        while (position < columns)
        {
            if (changes.Count > maxChanges)
            {
                throw new InvalidDataException("Malformed CCITTFaxDecode stream: a coding line produced too many changing elements.");
            }

            position += ReadRun(reader, isBlack, columns - position);
            changes.Add(position);
            isBlack = !isBlack;
        }

        return changes;
    }

    /// <summary>
    ///     Decodes a single ITU-T T.6 two-dimensional coding line against
    ///     <paramref name="referenceChanges"/> (the previous line's changing elements, ascending,
    ///     or empty for the imaginary all-white first reference line). Group 4 rows and the two-dimensional rows of
    ///     mixed Group 3 coding use it alike.
    /// </summary>
    /// <returns>The decoded line's own changing-element positions, ascending.</returns>
    /// <exception cref="CcittLineLengthException">
    ///     Thrown when a changing element lies beyond <paramref name="columns"/> or to the left of the one before it.
    /// </exception>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the bit stream is truncated, contains an invalid mode/run-length code, or
    ///     a single coding line produces an implausible number of changing elements (a malformed-
    ///     stream safety guard, not a real ITU-T T.6 limit).
    /// </exception>
    private static List<int> Decode2DLine(CcittBitReader reader, IReadOnlyList<int> referenceChanges, int columns)
    {
        var changes = new List<int>();
        var a0 = -1;
        var isBlack = false;
        var maxChanges = (columns * 2) + 16;

        while (a0 < columns)
        {
            if (changes.Count > maxChanges)
            {
                throw new InvalidDataException("Malformed CCITTFaxDecode stream: a coding line produced too many changing elements.");
            }

            var mode = ReadMode(reader);
            var (b1, b2) = FindB1B2(referenceChanges, a0, isBlack, columns);
            var floor = Math.Max(a0, 0);

            switch (mode)
            {
                case CcittMode.Pass:
                    a0 = b2;
                    break;

                case CcittMode.Horizontal:
                    var run1 = ReadRun(reader, isBlack, columns - floor);
                    var run2 = ReadRun(reader, !isBlack, columns - floor - run1);
                    var a1 = floor + run1;
                    var a2 = a1 + run2;
                    changes.Add(a1);
                    changes.Add(a2);
                    a0 = a2;
                    break;

                default:
                    var vertical = b1 + VerticalDelta(mode);
                    if (vertical < floor || vertical > columns)
                    {
                        throw new CcittLineLengthException("Malformed CCITTFaxDecode stream: a vertical mode code points outside the line.");
                    }

                    changes.Add(vertical);
                    a0 = vertical;
                    isBlack = !isBlack;
                    break;
            }
        }

        return changes;
    }

    /// <summary>Maps a vertical <see cref="CcittMode"/> member to its <c>b1</c> pixel offset.</summary>
    private static int VerticalDelta(CcittMode mode) => mode switch
    {
        CcittMode.V0 => 0,
        CcittMode.VR1 => 1,
        CcittMode.VR2 => 2,
        CcittMode.VR3 => 3,
        CcittMode.VL1 => -1,
        CcittMode.VL2 => -2,
        CcittMode.VL3 => -3,
        _ => throw new InvalidOperationException($"Unreachable: {mode} is not a vertical mode."),
    };

    /// <summary>
    ///     Finds the <c>b1</c>/<c>b2</c> changing elements on the reference line relative to
    ///     <paramref name="a0"/>/<paramref name="currentIsBlack"/>, per ITU-T T.6 section 4.2.1:
    ///     <c>b1</c> is the first changing element on the reference line to the right of
    ///     <paramref name="a0"/> and of opposite color to <paramref name="currentIsBlack"/>;
    ///     <c>b2</c> is the next changing element after <c>b1</c>. Either/both default to
    ///     <paramref name="columns"/> when no such element exists.
    /// </summary>
    private static (int B1, int B2) FindB1B2(
        IReadOnlyList<int> referenceChanges,
        int a0,
        bool currentIsBlack,
        int columns)
    {
        var idx = 0;
        while (idx < referenceChanges.Count && referenceChanges[idx] <= a0)
        {
            idx++;
        }

        // Changing element 0 is where the (imaginary, all-white-before-it) reference line
        // transitions from white to black, so even indices are black, odd indices are white.
        var colorAtIdxIsBlack = idx % 2 == 0;
        if (colorAtIdxIsBlack == currentIsBlack)
        {
            idx++;
        }

        var b1 = idx < referenceChanges.Count ? referenceChanges[idx] : columns;
        var b2 = idx + 1 < referenceChanges.Count ? referenceChanges[idx + 1] : columns;
        return (b1, b2);
    }

    /// <summary>Reads one ITU-T T.6 two-dimensional mode code (<see cref="ModeCodeTable"/>).</summary>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the bit stream is truncated or no <see cref="MaxModeCodeLength"/>-bit
    ///     prefix matches a known mode code.
    /// </exception>
    internal static CcittMode ReadMode(CcittBitReader reader)
    {
        var code = 0;
        for (var length = 1; length <= MaxModeCodeLength; length++)
        {
            code = (code << 1) | reader.ReadBit();
            if (ModeCodeTable.TryGetValue((length, code), out var mode))
            {
                return mode;
            }
        }

        throw new InvalidDataException("Invalid CCITTFaxDecode two-dimensional mode code.");
    }

    /// <summary>
    ///     Reads one run-length code's worth of run (a terminating code <c>0</c>-<c>63</c>, a
    ///     makeup code <c>64</c>-<c>1728</c>, or an extended makeup code <c>1792</c>-<c>2560</c>)
    ///     from <paramref name="table"/>, returning as soon as the accumulated bits match a known
    ///     code - valid since every entry in both tables is prefix-free.
    /// </summary>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the bit stream is truncated or no <paramref name="maxLength"/>-bit prefix
    ///     matches a known code.
    /// </exception>
    internal static int ReadVariableLengthCode(
        CcittBitReader reader,
        IReadOnlyDictionary<(int Length, int Code), int> table,
        int maxLength)
    {
        var code = 0;
        for (var length = 1; length <= maxLength; length++)
        {
            code = (code << 1) | reader.ReadBit();
            if (table.TryGetValue((length, code), out var run))
            {
                return run;
            }
        }

        throw new InvalidDataException("Invalid CCITTFaxDecode run-length code.");
    }

    /// <summary>
    ///     Reads a complete run length for <paramref name="isBlack"/>'s color: a chain of 0 or
    ///     more makeup codes (each <c>&gt;= 64</c>), terminated by exactly one terminating code
    ///     (<c>&lt; 64</c>), summing every code's run length.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="isBlack">Whether the run is black.</param>
    /// <param name="maxRun">The longest run that still fits in the line; a longer one is a line-length error.</param>
    /// <exception cref="CcittLineLengthException">Thrown when the run exceeds <paramref name="maxRun"/>.</exception>
    private static int ReadRun(CcittBitReader reader, bool isBlack, int maxRun)
    {
        var table = isBlack ? BlackCodeTable : WhiteCodeTable;
        var total = 0;
        int run;
        do
        {
            run = ReadVariableLengthCode(reader, table, MaxRunLengthCodeLength);
            total += run;
            if (total > maxRun)
            {
                // Checked as the codes arrive, so a hostile chain of make-up codes cannot overflow the sum
                throw new CcittLineLengthException("Malformed CCITTFaxDecode stream: a run is longer than the line.");
            }
        }
        while (run >= 64);

        return total;
    }

    /// <summary>
    ///     Packs one decoded coding line's changing elements into <c>(columns + 7) / 8</c> bytes,
    ///     MSB-first, applying <paramref name="blackIs1"/> polarity: per ISO 32000-1/2 Table 11,
    ///     the default (<see langword="false"/>) maps a physically black pixel to bit <c>0</c>
    ///     and white to bit <c>1</c>; <see langword="true"/> reverses this.
    /// </summary>
    private static byte[] PackRow(IReadOnlyList<int> changes, int columns, bool blackIs1)
    {
        var packed = new byte[(columns + 7) / 8];
        var pos = 0;
        var isBlack = false;

        foreach (var changeRaw in changes)
        {
            var change = Math.Min(changeRaw, columns);
            if (change > pos)
            {
                if (isBlack == blackIs1)
                {
                    SetBitRange(packed, pos, change);
                }

                pos = change;
            }

            isBlack = !isBlack;
            if (pos >= columns)
            {
                break;
            }
        }

        if (pos < columns && isBlack == blackIs1)
        {
            SetBitRange(packed, pos, columns);
        }

        return packed;
    }

    /// <summary>Sets every bit in <c>[start, end)</c> (MSB-first pixel-to-bit mapping) to <c>1</c>.</summary>
    private static void SetBitRange(byte[] packed, int start, int end)
    {
        for (var x = start; x < end; x++)
        {
            packed[x / 8] |= (byte)(0x80 >> (x % 8));
        }
    }

    /// <summary>
    ///     Expands <paramref name="packedRows"/> (rows of
    ///     <c>(columns + 7) / 8</c> packed bits each, <see cref="PackRow"/>'s own output format)
    ///     into one 8-bit gray sample per pixel (bit <c>1</c> -&gt; <c>255</c>, bit <c>0</c> -&gt;
    ///     <c>0</c>), row-major.
    /// </summary>
    private static byte[] ExpandPackedBitsToGrayBytes(IReadOnlyList<byte[]> packedRows, int columns)
    {
        var output = new byte[columns * packedRows.Count];
        for (var row = 0; row < packedRows.Count; row++)
        {
            var packedRow = packedRows[row];
            for (var x = 0; x < columns; x++)
            {
                var bit = (packedRow[x / 8] >> (7 - (x % 8))) & 1;
                output[(row * columns) + x] = bit == 1 ? (byte)255 : (byte)0;
            }
        }

        return output;
    }

    /// <summary>
    ///     An MSB-first (high-order bit first, per ITU-T T.6's own bit-packing convention), single
    ///     bit-at-a-time reader over a byte array, with optional byte-boundary alignment for
    ///     <c>/EncodedByteAlign</c> support and the look-ahead the <c>EOL</c> and end-of-block codes of Group 3
    ///     need. Deliberately <see langword="internal"/> (see <see cref="WhiteCodeTable"/>'s remarks).
    /// </summary>
    internal sealed class CcittBitReader(byte[] data)
    {
        private readonly long _bitLength = data.LongLength * 8;

        /// <summary>Gets or sets the position of the next bit to read, counted in bits from the start of the data.</summary>
        internal long Position { get; set; }

        /// <summary>Gets a value indicating whether every bit has been read.</summary>
        internal bool AtEnd => Position >= _bitLength;

        /// <summary>Reads and returns the next single bit (<c>0</c> or <c>1</c>).</summary>
        /// <exception cref="InvalidDataException">Thrown when the stream is exhausted.</exception>
        internal int ReadBit()
        {
            if (Position >= _bitLength)
            {
                throw new InvalidDataException("Truncated CCITTFaxDecode stream.");
            }

            return PeekBit(Position++);
        }

        /// <summary>Advances to the start of the next byte when not already at one (a no-op if already byte-aligned).</summary>
        internal void AlignToByte() => Position = (Position + 7) & ~7L;

        /// <summary>Determines whether every bit from the current position to the end of the data is zero (fill or padding).</summary>
        internal bool RemainingBitsAreZero()
        {
            for (var p = Position; p < _bitLength; p++)
            {
                if (PeekBit(p) != 0)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        ///     Consumes an <c>EOL</c> code (eleven or more zero bits - the zeros beyond eleven being fill bits - and a one
        ///     bit) when one starts at the current position.
        /// </summary>
        /// <returns><see langword="true"/> when an <c>EOL</c> was consumed; otherwise the position is unchanged.</returns>
        internal bool TrySkipEol()
        {
            var p = Position;
            while (p < _bitLength && PeekBit(p) == 0)
            {
                p++;
            }

            if (p >= _bitLength || p - Position < EolZeroBits)
            {
                return false;
            }

            Position = p + 1;
            return true;
        }

        /// <summary>
        ///     Moves to the start of the next <c>EOL</c> code (its first zero bit) at or after the current position.
        /// </summary>
        /// <returns><see langword="false"/> when the data holds no further <c>EOL</c> (the position is then at the end).</returns>
        internal bool SeekEol()
        {
            var zeros = 0;
            for (var p = Position; p < _bitLength; p++)
            {
                if (PeekBit(p) == 0)
                {
                    zeros++;
                    continue;
                }

                if (zeros >= EolZeroBits)
                {
                    Position = p - zeros;
                    return true;
                }

                zeros = 0;
            }

            Position = _bitLength;
            return false;
        }

        /// <summary>Determines whether the complete <c>EOFB</c> (two <c>EOL</c> codes, 24 bits) starts at the current position.</summary>
        internal bool IsEofbAhead()
        {
            if (Position + 24 > _bitLength)
            {
                return false;
            }

            for (var i = 0; i < 24; i++)
            {
                if (PeekBit(Position + i) != (i is 11 or 23 ? 1 : 0))
                {
                    return false;
                }
            }

            return true;
        }

        private int PeekBit(long position) => (data[position >> 3] >> (7 - (int)(position & 7))) & 1;
    }
}
