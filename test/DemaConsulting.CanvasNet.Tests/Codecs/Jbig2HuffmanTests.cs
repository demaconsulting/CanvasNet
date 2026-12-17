using DemaConsulting.CanvasNet.Codecs;

namespace DemaConsulting.CanvasNet.Tests.Codecs;

/// <summary>
///     Tests of the JBIG2 Huffman tables (ITU-T T.88 Annex B): the fifteen standard tables line by line against the
///     tabulated prefix codes, numbers decoded from bit strings worked out by hand, user-defined tables read from code
///     table segments, and the rejection of tables no prefix code can have.
/// </summary>
public class Jbig2HuffmanTests
{
    /// <summary>Packs a string of 0 and 1 (spaces ignored) into bytes, most significant bit first, padding with zeros.</summary>
    private static byte[] Bits(string bits)
    {
        var digits = bits.Replace(" ", string.Empty, StringComparison.Ordinal);
        var bytes = new byte[(digits.Length + 7) / 8];
        for (var i = 0; i < digits.Length; i++)
        {
            if (digits[i] == '1')
            {
                bytes[i / 8] |= (byte)(0x80 >> (i % 8));
            }
        }

        return bytes;
    }

    /// <summary>Decodes one number from a bit string with a table.</summary>
    private static long Decode(Jbig2HuffmanTable table, string bits)
    {
        var data = Bits(bits);
        return table.Decode(new Jbig2BitReader(data, 0, data.Length));
    }

    /// <summary>The numbers of the standard tables.</summary>
    public static IEnumerable<object[]> TableNumbers() => Enumerable.Range(1, 15).Select(n => new object[] { n });

    /// <summary>Tests that every line of a standard table (range, prefix length, range bits, kind and assigned prefix code) is the tabulated one.</summary>
    [Theory]
    [MemberData(nameof(TableNumbers))]
    public void Jbig2HuffmanTable_Standard_MatchesTheTabulatedLinesAndCodes(int number)
    {
        // Arrange
        var expected = Jbig2StandardTableData.Table(number);

        // Act
        var table = Jbig2HuffmanTable.Standard(number);

        // Assert
        Assert.Equal(expected.Length, table.Lines.Count);
        for (var i = 0; i < expected.Length; i++)
        {
            var line = table.Lines[i];
            Assert.Equal(expected[i].Prefix, line.PrefixLength);
            Assert.Equal(expected[i].Range, line.RangeLength);
            Assert.Equal(expected[i].Kind switch { 'L' => Jbig2HuffmanTable.LineKind.Lower, 'U' => Jbig2HuffmanTable.LineKind.Upper, 'O' => Jbig2HuffmanTable.LineKind.OutOfBand, _ => Jbig2HuffmanTable.LineKind.Normal }, line.Kind);
            if (line.Kind != Jbig2HuffmanTable.LineKind.OutOfBand)
            {
                Assert.Equal(expected[i].Low, line.RangeLow);
            }

            Assert.Equal((uint)expected[i].Code, table.PrefixCodes[i]);
        }
    }

    /// <summary>
    ///     Tests numbers decoded from codes worked out by hand from the standard tables: a prefix, then as many range bits as
    ///     the line says, added to the line's low value (or, for the lower range line, subtracted from it).
    /// </summary>
    [Theory]
    [InlineData(1, "0 0000", 0L)] // line 0..15: prefix 0, 4 range bits
    [InlineData(1, "0 0101", 5L)]
    [InlineData(1, "0 1111", 15L)]
    [InlineData(1, "10 00000000", 16L)] // 16..271: prefix 10, 8 range bits
    [InlineData(1, "10 00001001", 25L)]
    [InlineData(1, "110 0000000000000011", 275L)] // 272..65807: prefix 110, 16 range bits
    [InlineData(1, "111 00000000000000000000000000000100", 65812L)] // upper range: 65808 + 32 bits
    [InlineData(2, "0", 0L)] // B.2: 0, 1, 2 have no range bits
    [InlineData(2, "10", 1L)]
    [InlineData(2, "110", 2L)]
    [InlineData(2, "1110 101", 8L)] // 3..10: prefix 1110, 3 range bits
    [InlineData(2, "11110 000001", 12L)] // 11..74: prefix 11110, 6 range bits
    [InlineData(2, "111111", long.MinValue)] // out of band
    [InlineData(3, "11111111 00000000000000000000000000000101", -262L)] // lower range: -257 - 5
    [InlineData(3, "11111110 00000011", -253L)] // -256..-1: prefix 11111110, 8 range bits
    [InlineData(4, "0", 1L)] // B.4 starts at 1
    [InlineData(4, "11110 000000", 12L)]
    [InlineData(5, "1111110 00000000", -255L)]
    [InlineData(6, "00 0000000", 0L)] // B.6: 0..127 with prefix 00 and 7 range bits
    [InlineData(6, "11100 0000000000", -2048L)]
    [InlineData(8, "00 1", 1L)] // B.8: 0..1 with prefix 00 and 1 range bit
    [InlineData(8, "01", long.MinValue)] // B.8 out of band
    [InlineData(8, "1010", -1L)]
    [InlineData(11, "0", 1L)]
    [InlineData(11, "10 1", 3L)] // 2..3: prefix 10, 1 range bit
    [InlineData(14, "000", 0L)] // B.14 is the five values -2..2 (prefix 100, 101, 0, 110, 111)
    [InlineData(14, "100", -2L)]
    [InlineData(14, "111", 2L)]
    [InlineData(15, "0", 0L)]
    [InlineData(15, "100", -1L)]
    [InlineData(15, "101", 1L)]
    public void Jbig2HuffmanTable_Standard_DecodesHandDerivedCodes(int number, string bits, long expected)
    {
        // Arrange
        var table = Jbig2HuffmanTable.Standard(number);

        // Act / Assert
        Assert.Equal(expected, Decode(table, bits));
    }

    /// <summary>Tests that a code that is no code of the table, and data that ends inside a code, are rejected.</summary>
    [Fact]
    public void Jbig2HuffmanTable_Decode_UndefinedCodeOrTruncatedData_IsRejected()
    {
        // Arrange: an incomplete set of codes: 0 and 10 are codes, 11 is not
        var incomplete = Jbig2HuffmanTable.FromCodeLengths([1, 2]);

        // Act / Assert: 11 matches nothing, and B.1 reads a prefix of 2 bits and then 8 range bits, of which only 6 remain
        Assert.Contains("not in its table", Assert.Throws<InvalidDataException>(() => Decode(incomplete, "11")).Message, StringComparison.Ordinal);
        Assert.Contains("ends before", Assert.Throws<InvalidDataException>(() => Decode(Jbig2HuffmanTable.Standard(1), "1")).Message, StringComparison.Ordinal);
    }

    /// <summary>Tests the standard table accessor's range.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(16)]
    public void Jbig2HuffmanTable_Standard_UnknownTable_Throws(int number)
    {
        // Act / Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => Jbig2HuffmanTable.Standard(number));
    }

    /// <summary>
    ///     Tests a user-defined table (a code table segment) worked out by hand: HTLOW 0, HTHIGH 4, two lines of one range bit
    ///     (prefixes 1 and 2 bits long), a lower and an upper range line of 3 bits, no out-of-band line.
    /// </summary>
    [Fact]
    public void Jbig2HuffmanTable_Parse_HandDerivedSegment_HasTheExpectedLinesAndCodes()
    {
        // Arrange: flags 0x02 (no OOB, HTPS 2 bits, HTRS 1 bit), HTLOW 0, HTHIGH 4, then the bits 01 1 | 10 1 | 11 | 11
        byte[] data = [0x02, 0, 0, 0, 0, 0, 0, 0, 4, 0x77, 0xC0];

        // Act
        var table = Jbig2HuffmanTable.Parse(data, 0, data.Length, 100);

        // Assert: canonical codes 0, 10, 110, 111
        Assert.Equal(4, table.Lines.Count);
        Assert.Equal(new Jbig2HuffmanTable.Line(0, 1, 1, Jbig2HuffmanTable.LineKind.Normal), table.Lines[0]);
        Assert.Equal(new Jbig2HuffmanTable.Line(2, 2, 1, Jbig2HuffmanTable.LineKind.Normal), table.Lines[1]);
        Assert.Equal(new Jbig2HuffmanTable.Line(-1, 3, 32, Jbig2HuffmanTable.LineKind.Lower), table.Lines[2]);
        Assert.Equal(new Jbig2HuffmanTable.Line(4, 3, 32, Jbig2HuffmanTable.LineKind.Upper), table.Lines[3]);
        Assert.Equal<uint>([0, 2, 6, 7], table.PrefixCodes);
        Assert.Equal(1L, Decode(table, "0 1"));
        Assert.Equal(2L, Decode(table, "10 0"));
        Assert.Equal(-6L, Decode(table, "110 00000000000000000000000000000101"));
        Assert.Equal(9L, Decode(table, "111 00000000000000000000000000000101"));
    }

    /// <summary>Tests a user-defined table with an out-of-band line and a negative low value.</summary>
    [Fact]
    public void Jbig2HuffmanTable_Parse_NegativeLowAndOutOfBand_DecodesBothEnds()
    {
        // Arrange: HTLOW -2, HTHIGH 2, HTOOB 1, HTPS 2 bits, HTRS 1 bit: lines -2..-1 and 0..1 (each a 2-bit prefix and 1 range bit), then the
        // lower range (prefix 3), the upper range (prefix 3) and out-of-band (prefix 2): bits 10 1 | 10 1 | 11 | 11 | 10
        byte[] data = [0x03, 0xFF, 0xFF, 0xFF, 0xFE, 0, 0, 0, 2, .. Pack(["10", "1", "10", "1", "11", "11", "10"])];

        // Act
        var table = Jbig2HuffmanTable.Parse(data, 0, data.Length, 100);

        // Assert: lengths 2,2,3,3,2 -> canonical codes: len 2 in line order: 00 (line 0), 01 (line 1), 10 (OOB); len 3: 110 lower, 111 upper
        Assert.Equal(5, table.Lines.Count);
        Assert.Equal(long.MinValue, Decode(table, "10"));
        Assert.Equal(-1L, Decode(table, "00 1"));
        Assert.Equal(1L, Decode(table, "01 1"));
        Assert.Equal(-5L, Decode(table, "110 00000000000000000000000000000010"));
    }

    /// <summary>Packs bit strings into bytes.</summary>
    private static byte[] Pack(string[] parts) => Bits(string.Concat(parts));

    /// <summary>Tests that tables that are not valid are rejected with specific messages.</summary>
    [Theory]
    [InlineData("short", "at least 9")]
    [InlineData("reserved", "reserved flag")]
    [InlineData("order", "not below the highest")]
    [InlineData("range", "range bits")]
    [InlineData("oversubscribed", "more prefix codes")]
    [InlineData("truncated", "ends before")]
    public void Jbig2HuffmanTable_Parse_InvalidSegment_IsRejected(string scenario, string message)
    {
        // Arrange: flags 0x02 = HTPS 2 bits, HTRS 1 bit; the bounds 0 and 4 need two lines
        byte[] data = scenario switch
        {
            "short" => [0x02, 0, 0, 0, 0],
            "reserved" => [0x82, 0, 0, 0, 0, 0, 0, 0, 4, 0x77, 0xC0],
            "order" => [0x02, 0, 0, 0, 4, 0, 0, 0, 4, 0x77, 0xC0],

            // HTRS 6 bits (flags 0x52) and a first line that declares 40 range bits: prefix 01, range 0b101000 = 40
            "range" => [0x52, 0, 0, 0, 0, 0, 0, 0, 4, 0x68, 0x00, 0x00],

            // Every line's prefix is 1 bit long: three lines of length 1 cannot be told apart
            "oversubscribed" => [0x02, 0, 0, 0, 0, 0, 0, 0, 4, .. Pack(["01", "1", "01", "1", "01", "01"])],
            _ => [0x02, 0, 0, 0, 0, 0, 0, 0, 4, 0x77],
        };

        // Act
        var ex = Assert.Throws<InvalidDataException>(() => Jbig2HuffmanTable.Parse(data, 0, data.Length, 100));

        // Assert
        Assert.Contains(message, ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Tests that the number of lines of a user-defined table is limited before it is built.</summary>
    [Fact]
    public void Jbig2HuffmanTable_Parse_TooManyLines_RaisesTheLimitError()
    {
        // Arrange: HTLOW 0, HTHIGH 1000 with one-value lines needs 1000 lines; the data (all zero bits) would give them
        byte[] data = [0x00, 0, 0, 0, 0, 0, 0, 0x03, 0xE8, .. new byte[400]];

        // Act
        var ex = Assert.Throws<InvalidDataException>(() => Jbig2HuffmanTable.Parse(data, 0, data.Length, 8));

        // Assert
        Assert.Contains("more than the limit of 8 lines", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Tests that the lower range, upper range and out-of-band lines count against the line limit: a table of exactly
    ///     the limit is accepted, one line more is rejected (two normal lines plus lower and upper make 4; with OOB, 5).
    /// </summary>
    [Theory]
    [InlineData(false, 4, true)]
    [InlineData(false, 3, false)]
    [InlineData(true, 5, true)]
    [InlineData(true, 4, false)]
    public void Jbig2HuffmanTable_Parse_SpecialLines_CountAgainstTheLimit(bool outOfBand, int limit, bool accepted)
    {
        // Arrange: the two hand-derived tables of the tests above
        byte[] data = outOfBand
            ? [0x03, 0xFF, 0xFF, 0xFF, 0xFE, 0, 0, 0, 2, .. Pack(["10", "1", "10", "1", "11", "11", "10"])]
            : [0x02, 0, 0, 0, 0, 0, 0, 0, 4, 0x77, 0xC0];

        // Act / Assert
        if (accepted)
        {
            Assert.Equal(limit, Jbig2HuffmanTable.Parse(data, 0, data.Length, limit).Lines.Count);
        }
        else
        {
            var ex = Assert.Throws<InvalidDataException>(() => Jbig2HuffmanTable.Parse(data, 0, data.Length, limit));
            Assert.Contains($"more than the limit of {limit} lines", ex.Message, StringComparison.Ordinal);
        }
    }

    /// <summary>Tests that prefix lengths over 32 bits and codes that cannot all exist are rejected when a table is built.</summary>
    [Fact]
    public void Jbig2HuffmanTable_FromCodeLengths_InvalidLengths_AreRejected()
    {
        // Act / Assert
        Assert.Contains("at most 32", Assert.Throws<InvalidDataException>(() => Jbig2HuffmanTable.FromCodeLengths([33])).Message, StringComparison.Ordinal);
        Assert.Contains("more prefix codes", Assert.Throws<InvalidDataException>(() => Jbig2HuffmanTable.FromCodeLengths([1, 1, 1])).Message, StringComparison.Ordinal);

        // An incomplete set (one code of each of two lengths) is allowed: unused codes are not an error until they are read
        var table = Jbig2HuffmanTable.FromCodeLengths([2, 0, 3]);
        Assert.Equal<uint>([0, 0, 2], table.PrefixCodes);
    }

    /// <summary>Builds the 35 run code lengths (4 bits each) of a symbol ID table from the few that are not 0.</summary>
    private static string RunLengths(params (int Index, int Length)[] used)
    {
        var lengths = new int[35];
        foreach (var (index, length) in used)
        {
            lengths[index] = length;
        }

        return string.Concat(lengths.Select(l => Convert.ToString(l, 2).PadLeft(4, '0')));
    }

    /// <summary>
    ///     Tests the symbol ID code table (T.88 section 7.4.3.1.7) worked out by hand: run code lengths 2 for the run codes 0, 1 and 2 and 3
    ///     for 33 and 34 give the codes 00, 01, 10, 110, 111; the symbol lengths 1, 2, 2 and then three zeros (run code 33 with 3 repeats)
    ///     give the symbol codes 0, 10 and 11.
    /// </summary>
    [Fact]
    public void Jbig2Decoder_ReadSymbolCodeTable_HandDerivedLengthsWithAZeroRun_GivesTheCanonicalCodes()
    {
        // Arrange: tokens 01 (length 1), 10 (length 2), 10 (length 2), 110 + 000 (three zeros); then the byte boundary
        var data = Bits(RunLengths((0, 2), (1, 2), (2, 2), (33, 3), (34, 3)) + "01 10 10 110 000");
        var reader = new Jbig2BitReader(data, 0, data.Length);

        // Act
        var table = Jbig2Decoder.ReadSymbolCodeTable(reader, 6);

        // Assert
        Assert.Equal(data.Length, reader.BytePosition);
        Assert.Equal(0L, Decode(table, "0"));
        Assert.Equal(1L, Decode(table, "10"));
        Assert.Equal(2L, Decode(table, "11"));
        Assert.Equal<uint>([0, 2, 3, 0, 0, 0], table.PrefixCodes);
    }

    /// <summary>Tests the run code 32 (repeat the previous length 3 to 6 times) with a hand-derived table of four symbols of 2 bits.</summary>
    [Fact]
    public void Jbig2Decoder_ReadSymbolCodeTable_RepeatPreviousLength_FillsTheRun()
    {
        // Arrange: run code lengths: run code 2 has 1 bit (0), run codes 0 and 32 have 2 bits (10 and 11); tokens 0 (length 2), 11 + 00 (repeat 3)
        var data = Bits(RunLengths((0, 2), (2, 1), (32, 2)) + "0 11 00");
        var reader = new Jbig2BitReader(data, 0, data.Length);

        // Act
        var table = Jbig2Decoder.ReadSymbolCodeTable(reader, 4);

        // Assert: four symbols with 2-bit codes 00, 01, 10, 11
        Assert.Equal(1L, Decode(table, "01"));
        Assert.Equal(3L, Decode(table, "11"));
        Assert.Equal<uint>([0, 1, 2, 3], table.PrefixCodes);
    }

    /// <summary>Tests the run code 34 (11 to 138 zeros) with a hand-derived table where only the last of twelve symbols has a code.</summary>
    [Fact]
    public void Jbig2Decoder_ReadSymbolCodeTable_LongZeroRun_LeavesUnusedSymbols()
    {
        // Arrange: run codes 1 and 34 have 1 bit (0 and 1); tokens 1 + 0000000 (eleven zeros), 0 (length 1)
        var data = Bits(RunLengths((1, 1), (34, 1)) + "1 0000000 0");
        var reader = new Jbig2BitReader(data, 0, data.Length);

        // Act
        var table = Jbig2Decoder.ReadSymbolCodeTable(reader, 12);

        // Assert
        Assert.Equal(11L, Decode(table, "0"));
    }

    /// <summary>Tests that a repeat before any length, and a run that reaches past the last symbol, are rejected.</summary>
    [Theory]
    [InlineData("repeat first", "before the first")]
    [InlineData("past the end", "reaches past")]
    public void Jbig2Decoder_ReadSymbolCodeTable_BadRuns_AreRejected(string scenario, string message)
    {
        // Arrange: run code 32 (or 33) has the 1-bit code 1 and run code 1 the code 0; the token is 32 + two bits, or 33 + three bits (10 repeats)
        var tokens = scenario == "repeat first" ? "1 00" : "1 111";
        var runs = scenario == "repeat first" ? RunLengths((1, 1), (32, 1)) : RunLengths((1, 1), (33, 1));
        var data = Bits(runs + tokens);
        var reader = new Jbig2BitReader(data, 0, data.Length);

        // Act
        var ex = Assert.Throws<InvalidDataException>(() => Jbig2Decoder.ReadSymbolCodeTable(reader, 4));

        // Assert
        Assert.Contains(message, ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Tests the bit reader: bits across bytes, alignment, skipping, and the bound of its range.</summary>
    [Fact]
    public void Jbig2BitReader_Reads_BitsAcrossBytesAlignsAndStopsAtTheEnd()
    {
        // Arrange: the range is the middle two bytes of the buffer
        byte[] data = [0xFF, 0b1010_0101, 0b1100_0011, 0xFF];
        var reader = new Jbig2BitReader(data, 1, 2);

        // Act / Assert
        Assert.Equal(1u, reader.ReadBits(1));
        Assert.Equal(0b01u, reader.ReadBits(2));
        Assert.Equal(0b0_0101u, reader.ReadBits(5));
        Assert.Equal(2, reader.BytePosition);
        Assert.Equal(1, reader.ReadBit());
        reader.AlignToByte();
        Assert.Equal(3, reader.BytePosition);
        Assert.Equal(3, reader.End);
        Assert.Throws<InvalidDataException>(() => reader.ReadBit());
        Assert.Throws<InvalidDataException>(() => reader.SkipBytes(1));
        reader.SkipBytes(0);
    }
}
