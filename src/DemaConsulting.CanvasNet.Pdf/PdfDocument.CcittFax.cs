using DemaConsulting.CanvasNet.Codecs;

namespace DemaConsulting.CanvasNet.Pdf;

public sealed partial class PdfDocument
{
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
    /// <param name="EndOfBlock">
    ///     <c>/EndOfBlock</c>: when <see langword="true"/> the <c>RTC</c> (Group 3) or <c>EOFB</c> (Group 4) ends the
    ///     data (a missing one is tolerated: the data then ends at <paramref name="Rows"/> or its end); when
    ///     <see langword="false"/> such a pattern is not a terminator and decoding stops only at
    ///     <paramref name="Rows"/> or the end of the data.
    /// </param>
    /// <param name="DamagedRowsBeforeError"><c>/DamagedRowsBeforeError</c>: how many damaged rows are repaired before the data is rejected (only with <c>/EndOfLine</c> true and Group 3).</param>
    internal readonly record struct CcittOptions(
        int K,
        int Columns,
        int Rows,
        int MaxRows,
        bool BlackIs1,
        bool EncodedByteAlign,
        bool EndOfLine,
        bool EndOfBlock,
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
    ///     One place where a row may start: its bit position, whether it is two-dimensionally coded and whether an
    ///     <c>EOL</c> code preceded it.
    /// </summary>
    private readonly record struct CcittRowStart(long Position, bool TwoDimensional, bool AfterEol);

    /// <summary>The longest run of <c>EOL</c> codes (with their tag bits) a <c>Group 3</c> block ends with (the <c>RTC</c>).</summary>
    private const int ReturnToControlEolCount = 6;

    /// <summary>
    ///     Decodes a <c>CCITTFaxDecode</c>-filtered image stream: ITU-T T.6 Group 4 (<c>/K</c> negative), and ITU-T
    ///     T.4 Group 3, one-dimensional (<c>/K</c> zero) or mixed one- and two-dimensional (<c>/K</c> positive).
    /// </summary>
    /// <param name="data">The raw (pre-<c>CCITTFaxDecode</c>) stream bytes.</param>
    /// <param name="options">The resolved <c>/DecodeParms</c>; the caller has already bounded the size of the image.</param>
    /// <returns>The decoded samples, the row count and the number of repaired rows.</returns>
    /// <remarks>
    ///     <para>
    ///         Every row is decoded one-dimensionally (<see cref="CcittFaxCoding.Decode1DLine"/>) or two-dimensionally
    ///         (<see cref="CcittFaxCoding.Decode2DLine"/>, shared by Group 4 and the two-dimensional rows of mixed Group 3) into the
    ///         row's changing elements, then packed (<see cref="PackRow"/>, with <c>/BlackIs1</c> applied) and finally
    ///         expanded into one gray byte per pixel (<see cref="ExpandPackedBitsToGrayBytes"/>). The reference line of
    ///         the first row is the imaginary all-white line.
    ///     </para>
    ///     <para>
    ///         Rows are framed by <see cref="FrameGroup3Row"/> (<c>EOL</c> codes, fill bits, the tag bit of mixed
    ///         coding, byte alignment) or <see cref="FrameGroup4Row"/> (byte alignment, the <c>EOFB</c>). A declared
    ///         <c>/Rows</c> is authoritative: decoding stops after that many rows whatever follows, and data that ends
    ///         before them is rejected. Without it, the rows end at the <c>RTC</c>/<c>EOFB</c> (only when
    ///         <c>/EndOfBlock</c> is true) or the end of the data, but never exceed <see cref="CcittOptions.MaxRows"/>.
    ///     </para>
    ///     <para>
    ///         A damaged row (an invalid code, a row that is not <c>/Columns</c> wide, or data that ends inside the
    ///         row) is tolerated up to <see cref="CcittOptions.DamagedRowsBeforeError"/> times, but only for Group 3
    ///         with <c>/EndOfLine</c> true (ISO 32000-2 section 7.4.6): the decoder resynchronizes at the next
    ///         <c>EOL</c> and repeats the previous row (an all-white row for the first). Anything beyond the limit,
    ///         every damaged row without <c>EOL</c> codes (Group 4, or <c>/EndOfLine</c> false) and damage that
    ///         cannot be resynchronized is rejected.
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

            // A damaged row: repair it with the row above, when the limit allows and an EOL code can resynchronize
            damaged++;
            var message = failure!.Message;
            if (damaged > options.DamagedRowsBeforeError)
            {
                throw new InvalidDataException(
                    options.DamagedRowsBeforeError == 0
                        ? message
                        : $"{message} (more than the {options.DamagedRowsBeforeError} damaged rows /DamagedRowsBeforeError allows)");
            }

            if (!group3 || !options.EndOfLine)
            {
                throw new InvalidDataException(
                    $"{message} (a damaged row can only be repaired at an EOL code: /EndOfLine true and /K of 0 or more)");
            }

            reader.Position = starts[0].Position;
            var resynchronized = reader.SeekEol();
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
    private static (List<int>? Changes, InvalidDataException? Failure) DecodeRowFromStarts(
        CcittBitReader reader,
        IReadOnlyList<CcittRowStart> starts,
        IReadOnlyList<int> referenceChanges,
        int columns,
        out CcittRowStart usedStart)
    {
        InvalidDataException? firstFailure = null;
        usedStart = starts[0];
        foreach (var start in starts)
        {
            reader.Position = start.Position;
            try
            {
                var changes = start.TwoDimensional
                    ? CcittFaxCoding.Decode2DLine(reader, referenceChanges, columns)
                    : CcittFaxCoding.Decode1DLine(reader, columns);
                usedStart = start;
                return (changes, null);
            }
            catch (InvalidDataException ex)
            {
                firstFailure ??= ex;
            }
        }

        return (null, firstFailure);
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
    ///     only that it is required; real streams have them regardless). When <c>/EndOfBlock</c> is true, six <c>EOL</c>
    ///     codes in a row are the <c>RTC</c> and end the block; with <c>/K</c> positive each of them must be followed by a
    ///     tag bit <c>1</c> (six <c>EOL</c> codes with another tag are not an <c>RTC</c>: they are skipped like any
    ///     <c>EOL</c>). When <c>/EndOfBlock</c> is false the <c>RTC</c> pattern is not a terminator. With <c>/K</c>
    ///     positive each <c>EOL</c> is followed by a tag bit (<c>1</c>: the next row is
    ///     one-dimensional, <c>0</c>: two-dimensional); a stream without any <c>EOL</c> carries the tag bit before every
    ///     row. A row that follows no <c>EOL</c> starts on the next byte boundary when <c>/EncodedByteAlign</c> is
    ///     true; one that follows an <c>EOL</c> starts right after it, since the encoder aligned the <c>EOL</c> (with
    ///     fill bits before it) so that the row's data begins on a byte boundary.
    /// </remarks>
    private static List<CcittRowStart> FrameGroup3Row(CcittBitReader reader, CcittOptions options, bool sawEol)
    {
        var twoDimensional = false;
        var eols = 0;
        var returnToControlRun = 0;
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
            var tagIsOneDimensional = true;
            if (options.K > 0)
            {
                if (reader.AtEnd)
                {
                    return [];
                }

                tagIsOneDimensional = reader.ReadBit() == 1;
                twoDimensional = !tagIsOneDimensional;
            }

            // The RTC is six EOL codes in a row, each with a tag bit of 1 when the coding is mixed
            returnToControlRun = tagIsOneDimensional ? returnToControlRun + 1 : 0;
            if (options.EndOfBlock && returnToControlRun >= ReturnToControlEolCount)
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
        // the complete 24-bit pattern: fill bits followed by a vertical mode code could mimic a lone EOL). It is a
        // terminator only when /EndOfBlock is true
        if (options.EndOfBlock && reader.IsEofbAhead())
        {
            return [];
        }

        if (options.EncodedByteAlign)
        {
            reader.AlignToByte();
        }

        // After the alignment no valid mode code begins with eleven zero bits, so a lone EOL is a truncated EOFB
        if (reader.AtEnd || reader.RemainingBitsAreZero() || (options.EndOfBlock && reader.TrySkipEol()))
        {
            return [];
        }

        return [new CcittRowStart(reader.Position, true, false)];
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
}
