namespace DemaConsulting.CanvasNet.Codecs;

/// <summary>
///     A JBIG2 Huffman table (ITU-T T.88 Annex B): the prefix-coded integer ranges that the Huffman-coded symbol
///     dictionaries and text regions read their numbers with. A table is one of the fifteen standard tables (B.1 to
///     B.15), a user-defined one read from a code table segment (type 53), or one built from the code lengths of
///     the symbol ID table of a text region.
/// </summary>
/// <remarks>
///     <para>
///         Each line of a table covers a range of values: a prefix code is followed by a number of range bits that
///         select the value within the range. A table may also have a lower range line (the values below the table, which
///         count downward from the line's value), an upper range line (the values above it), and an out-of-band (OOB) line,
///         which signals the end of a list instead of a number. Prefix codes are assigned to the lines of the same
///         length in line order, counting up (T.88 section B.3), so a table is fully described by its lines.
///     </para>
///     <para>
///         A table is immutable once built and therefore thread-safe; the standard tables are built once and shared.
///         All input is validated: prefix lengths over 32 bits, over-subscribed codes (more codes of a length than
///         fit) and an undefined code raise <see cref="InvalidDataException"/>, so a hostile table cannot overflow the
///         code arithmetic or make the decoder read past the table.
///     </para>
/// </remarks>
internal sealed class Jbig2HuffmanTable
{
    /// <summary>The value returned by <see cref="Decode"/> for the out-of-band line.</summary>
    internal const long OutOfBand = long.MinValue;

    /// <summary>The longest prefix the decoder supports, in bits; the standard tables use at most 9.</summary>
    private const int MaxPrefixLength = 32;

    /// <summary>The standard tables B.1 to B.15, built on first use; index 0 is table B.1.</summary>
    private static readonly Lazy<Jbig2HuffmanTable>[] StandardTables = Enumerable.Range(1, 15)
        .Select(number => new Lazy<Jbig2HuffmanTable>(() => new Jbig2HuffmanTable(Jbig2StandardTables.Lines(number))))
        .ToArray();

    /// <summary>The lines in table order.</summary>
    private readonly Line[] _lines;

    /// <summary>The prefix code of every line, in table order (meaningful where the line's prefix length is not 0).</summary>
    private readonly uint[] _codes;

    /// <summary>The line indexes ordered by prefix length, then by line order: the canonical code order.</summary>
    private readonly int[] _byLength;

    /// <summary>For each prefix length, the first code of that length.</summary>
    private readonly ulong[] _firstCode;

    /// <summary>For each prefix length, the number of lines of that length.</summary>
    private readonly int[] _count;

    /// <summary>For each prefix length, the index into <see cref="_byLength"/> of its first line.</summary>
    private readonly int[] _firstIndex;

    /// <summary>The longest prefix length of the table, 0 when no line has a prefix.</summary>
    private readonly int _maxLength;

    /// <summary>
    ///     Builds a table from its lines and assigns the prefix codes (T.88 section B.3).
    /// </summary>
    /// <param name="lines">The lines in table order: the normal lines, then the lower range, upper range and OOB lines.</param>
    /// <exception cref="InvalidDataException">Thrown for a prefix length over 32 or a set of lengths no prefix code can have.</exception>
    public Jbig2HuffmanTable(Line[] lines)
    {
        _lines = lines;
        foreach (var length in lines.Select(line => line.PrefixLength))
        {
            if (length > MaxPrefixLength)
            {
                throw Jbig2Decoder.Malformed($"a Huffman table has a prefix length of {length} bits; the decoder supports at most {MaxPrefixLength}.");
            }

            _maxLength = Math.Max(_maxLength, length);
        }

        // Count the lines of each length (lines without a prefix are unused and take no code)
        _count = new int[_maxLength + 2];
        foreach (var length in lines.Select(line => line.PrefixLength).Where(length => length > 0))
        {
            _count[length]++;
        }

        // The first code of a length follows the codes of the length before, shifted one bit (the canonical assignment)
        _firstCode = new ulong[_maxLength + 2];
        _firstIndex = new int[_maxLength + 2];
        _codes = new uint[lines.Length];
        _byLength = new int[lines.Length];
        var ordered = 0;
        for (var length = 1; length <= _maxLength; length++)
        {
            _firstCode[length] = (_firstCode[length - 1] + (ulong)_count[length - 1]) << 1;
            _firstIndex[length] = ordered;
            if (_firstCode[length] + (ulong)_count[length] > 1UL << length)
            {
                throw Jbig2Decoder.Malformed($"a Huffman table has more prefix codes of {length} bits than fit; its code lengths are not a valid prefix code.");
            }

            ordered += _count[length];
        }

        // One pass over the lines places each at the next free slot of its length (a counting sort), so building a table
        // takes time in proportion to its lines plus its longest prefix, however many lengths it uses
        var filled = new int[_maxLength + 2];
        for (var i = 0; i < lines.Length; i++)
        {
            var length = lines[i].PrefixLength;
            if (length > 0)
            {
                _codes[i] = (uint)(_firstCode[length] + (ulong)filled[length]);
                _byLength[_firstIndex[length] + filled[length]++] = i;
            }
        }
    }

    /// <summary>The kind of a table line.</summary>
    internal enum LineKind
    {
        /// <summary>A range of <c>2^RangeLength</c> values starting at the line's low value.</summary>
        Normal,

        /// <summary>The values below the table: the line's low value minus the 32 range bits.</summary>
        Lower,

        /// <summary>The values above the table: the line's low value plus the 32 range bits.</summary>
        Upper,

        /// <summary>The out-of-band value: no range bits follow.</summary>
        OutOfBand,
    }

    /// <summary>Gets the lines of the table in table order.</summary>
    public IReadOnlyList<Line> Lines => _lines;

    /// <summary>Gets the prefix code assigned to each line, in table order; only lines with a prefix length have one.</summary>
    public IReadOnlyList<uint> PrefixCodes => _codes;

    /// <summary>Gets one of the standard tables B.1 to B.15 (T.88 Annex B.5).</summary>
    /// <param name="number">The table number, 1 to 15.</param>
    /// <returns>The shared table.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="number"/> is not a standard table.</exception>
    public static Jbig2HuffmanTable Standard(int number)
    {
        if (number is < 1 or > 15)
        {
            throw new ArgumentOutOfRangeException(nameof(number), number, "The standard Huffman tables are B.1 to B.15.");
        }

        return StandardTables[number - 1].Value;
    }

    /// <summary>
    ///     Reads a user-defined table from the data of a code table segment, type 53 (T.88 sections 7.4.13 and B.2).
    /// </summary>
    /// <param name="data">The buffer.</param>
    /// <param name="start">The first byte of the segment data.</param>
    /// <param name="length">The data length.</param>
    /// <param name="maxLines">The most lines a table may have (a limit of the decoder).</param>
    /// <returns>The table.</returns>
    /// <exception cref="InvalidDataException">Thrown when the segment is truncated or invalid, or the table has more than <paramref name="maxLines"/> lines.</exception>
    public static Jbig2HuffmanTable Parse(byte[] data, int start, int length, int maxLines)
    {
        // The flags and the two bounds of the table: HTOOB, HTPS-1 and HTRS-1, then HTLOW and HTHIGH (signed)
        if (length < 9)
        {
            throw Jbig2Decoder.Malformed($"a code table segment has {length} data bytes; at least 9 are needed.");
        }

        var flags = data[start];
        if ((flags & 0x80) != 0)
        {
            throw Jbig2Decoder.Malformed("a code table segment sets a reserved flag bit.");
        }

        var hasOutOfBand = (flags & 1) != 0;
        var prefixBits = ((flags >> 1) & 7) + 1;
        var rangeBits = ((flags >> 4) & 7) + 1;
        long low = (int)ReadUInt32(data, start + 1);
        long high = (int)ReadUInt32(data, start + 5);
        if (low >= high)
        {
            throw Jbig2Decoder.Malformed($"a code table segment has the lowest value {low} not below the highest value {high}.");
        }

        // The lines of the ranges between the bounds: each takes at least two bits of the data, so the data bounds the
        // loop as well as the limit does; the lower range, upper range and out-of-band lines that follow count against
        // the limit too
        var reader = new Jbig2BitReader(data, start + 9, length - 9);
        var lines = new List<Line>();
        var rangeLow = low;
        var specialLines = hasOutOfBand ? 3 : 2;
        while (rangeLow < high)
        {
            if (lines.Count + specialLines >= maxLines)
            {
                throw Jbig2Decoder.Malformed($"a code table has more than the limit of {maxLines} lines.");
            }

            var prefixLength = (int)reader.ReadBits(prefixBits);
            var rangeLength = (int)reader.ReadBits(rangeBits);
            if (rangeLength > 32)
            {
                throw Jbig2Decoder.Malformed($"a code table line has {rangeLength} range bits; at most 32 are supported.");
            }

            lines.Add(new Line(rangeLow, prefixLength, rangeLength, LineKind.Normal));
            rangeLow += 1L << rangeLength;
        }

        // The lower range, the upper range and the optional out-of-band line carry only their prefix lengths
        lines.Add(new Line(low - 1, (int)reader.ReadBits(prefixBits), 32, LineKind.Lower));
        lines.Add(new Line(high, (int)reader.ReadBits(prefixBits), 32, LineKind.Upper));
        if (hasOutOfBand)
        {
            lines.Add(new Line(0, (int)reader.ReadBits(prefixBits), 0, LineKind.OutOfBand));
        }

        return new Jbig2HuffmanTable([.. lines]);
    }

    /// <summary>
    ///     Builds a table in which the line for value <c>i</c> has prefix length <c>lengths[i]</c> and no range bits:
    ///     the table of the 35 run codes and the table of the symbol ID codes of a Huffman-coded text region.
    /// </summary>
    /// <param name="lengths">The prefix length of each value, 0 for a value that has no code.</param>
    /// <returns>The table; decoding a code gives the value's index.</returns>
    /// <exception cref="InvalidDataException">Thrown when the lengths are not a valid prefix code.</exception>
    public static Jbig2HuffmanTable FromCodeLengths(IReadOnlyList<int> lengths)
    {
        var lines = new Line[lengths.Count];
        for (var i = 0; i < lines.Length; i++)
        {
            lines[i] = new Line(i, lengths[i], 0, LineKind.Normal);
        }

        return new Jbig2HuffmanTable(lines);
    }

    /// <summary>Reads one number from the reader.</summary>
    /// <param name="reader">The bit reader, positioned at a prefix code.</param>
    /// <returns>The number, or <see cref="OutOfBand"/> for the out-of-band line.</returns>
    /// <exception cref="InvalidDataException">Thrown when the data ends or the bits are no code of the table.</exception>
    public long Decode(Jbig2BitReader reader)
    {
        // Read bit by bit until the code read so far is one of the codes of its length
        ulong code = 0;
        for (var length = 1; length <= _maxLength; length++)
        {
            code = (code << 1) | (uint)reader.ReadBit();
            if (_count[length] > 0 && code >= _firstCode[length] && code - _firstCode[length] < (ulong)_count[length])
            {
                var line = _lines[_byLength[_firstIndex[length] + (int)(code - _firstCode[length])]];
                return line.Kind switch
                {
                    LineKind.Normal => line.RangeLow + reader.ReadBits(line.RangeLength),
                    LineKind.Lower => line.RangeLow - reader.ReadBits(32),
                    LineKind.Upper => line.RangeLow + reader.ReadBits(32),
                    _ => OutOfBand,
                };
            }
        }

        throw Jbig2Decoder.Malformed("the Huffman-coded data holds a code that is not in its table.");
    }

    /// <summary>Reads a big-endian 32-bit value.</summary>
    private static uint ReadUInt32(byte[] data, int position) =>
        ((uint)data[position] << 24) | ((uint)data[position + 1] << 16) | ((uint)data[position + 2] << 8) | data[position + 3];

    /// <summary>One line of a table.</summary>
    /// <param name="RangeLow">The first value of the range (for a lower range line, the highest value of it).</param>
    /// <param name="PrefixLength">The length of the line's prefix code in bits, 0 when the line is unused.</param>
    /// <param name="RangeLength">The number of range bits that follow the prefix.</param>
    /// <param name="Kind">What the line covers.</param>
    internal readonly record struct Line(long RangeLow, int PrefixLength, int RangeLength, LineKind Kind);
}
