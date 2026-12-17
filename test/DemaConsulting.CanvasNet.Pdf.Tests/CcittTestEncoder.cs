namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     A small, test-only ITU-T T.4 (Group 3, one-dimensional Modified Huffman and two-dimensional Modified READ) and
///     T.6 (Group 4) encoder of black-and-white images (<c>pixels[x, y]</c>, <see langword="true"/> = black), used to
///     synthesize <c>CCITTFaxDecode</c> test streams; it is never shipped.
/// </summary>
/// <remarks>
///     The run-length codes come from the production tables (<c>CcittFaxCoding.WhiteCodeTable</c> and
///     <c>CcittFaxCoding.BlackCodeTable</c>, which have their own every-code round-trip tests); the line coding
///     (changing elements, mode selection, EOL, fill, tag, byte alignment, RTC and EOFB) is written separately from the
///     decoder's, from the recommendations. Hand-derived byte vectors in the tests cross-check both.
/// </remarks>
internal static class CcittTestEncoder
{
    private static readonly Dictionary<(bool Black, int Run), (int Length, int Code)> RunCodes = BuildRunCodes();

    /// <summary>How the encoder lays the stream out.</summary>
    /// <param name="K"><c>/K</c>: negative Group 4, zero Group 3 one-dimensional, positive mixed (one-dimensional every K rows).</param>
    /// <param name="Eol">Whether an <c>EOL</c> precedes every Group 3 row (always written before the tag bit when K is positive).</param>
    /// <param name="ByteAlign">Whether each row (Group 4), or each <c>EOL</c> and its tag bit (Group 3), is aligned with fill bits.</param>
    /// <param name="EndOfBlock">Whether the <c>RTC</c> (Group 3) or <c>EOFB</c> (Group 4) ends the data.</param>
    internal sealed record Options(int K = -1, bool Eol = false, bool ByteAlign = false, bool EndOfBlock = true);

    /// <summary>
    ///     Encodes <paramref name="pixels"/>. <paramref name="rawRows"/> replaces the coded data of the listed rows
    ///     with the given bit strings (to damage a row); <paramref name="pixels"/> must then hold the row the decoder is
    ///     expected to produce for it, since the following rows are coded against that.
    /// </summary>
    internal static byte[] Encode(bool[,] pixels, Options options, IReadOnlyDictionary<int, string>? rawRows = null)
    {
        var width = pixels.GetLength(0);
        var height = pixels.GetLength(1);
        var bits = new List<bool>();
        var reference = new bool[width];
        for (var y = 0; y < height; y++)
        {
            var row = Row(pixels, y);
            var oneDimensional = options.K == 0 || (options.K > 0 && y % options.K == 0);
            if (options.K >= 0)
            {
                if (options.Eol)
                {
                    WriteEol(bits, options.ByteAlign, options.K > 0 ? oneDimensional : null);
                }
                else
                {
                    if (options.ByteAlign)
                    {
                        Pad(bits);
                    }

                    if (options.K > 0)
                    {
                        bits.Add(oneDimensional);
                    }
                }
            }
            else if (options.ByteAlign)
            {
                Pad(bits);
            }

            if (rawRows is not null && rawRows.TryGetValue(y, out var raw))
            {
                AppendBits(bits, raw);
            }
            else if (oneDimensional)
            {
                Write1D(bits, row);
            }
            else
            {
                Write2D(bits, row, reference);
            }

            reference = row;
        }

        if (options.EndOfBlock)
        {
            if (options.K >= 0)
            {
                for (var i = 0; i < 6; i++)
                {
                    WriteEol(bits, options.ByteAlign, options.K > 0 ? true : null);
                }
            }
            else
            {
                if (options.ByteAlign)
                {
                    Pad(bits);
                }

                WriteEol(bits, align: false, tag: null);
                WriteEol(bits, align: false, tag: null);
            }
        }

        Pad(bits);
        return ToBytes(bits);
    }

    /// <summary>Converts a string of <c>0</c> and <c>1</c> characters (other characters, such as spaces, are ignored) to bytes, padding with zero bits.</summary>
    internal static byte[] FromBitString(string bitString)
    {
        var bits = new List<bool>();
        AppendBits(bits, bitString);
        Pad(bits);
        return ToBytes(bits);
    }

    private static bool[] Row(bool[,] pixels, int y)
    {
        var row = new bool[pixels.GetLength(0)];
        for (var x = 0; x < row.Length; x++)
        {
            row[x] = pixels[x, y];
        }

        return row;
    }

    private static void Write1D(List<bool> bits, bool[] row)
    {
        var x = 0;
        var black = false;
        while (x < row.Length)
        {
            var start = x;
            while (x < row.Length && row[x] == black)
            {
                x++;
            }

            WriteRun(bits, black, x - start);
            black = !black;
        }
    }

    private static void Write2D(List<bool> bits, bool[] row, bool[] reference)
    {
        var width = row.Length;
        var a0 = -1;
        var black = false;
        while (a0 < width)
        {
            var a1 = NextChange(row, a0, black, width);
            var a2 = Math.Min(NextChange(row, a1, !black, width), width);
            var b1 = ReferenceChange(reference, a0, black, width);
            var b2 = NextReferenceChange(reference, b1, width);
            if (b2 < a1)
            {
                AppendBits(bits, "0001");
                a0 = b2;
            }
            else if (Math.Abs(a1 - b1) <= 3)
            {
                AppendBits(bits, (a1 - b1) switch
                {
                    0 => "1",
                    1 => "011",
                    2 => "000011",
                    3 => "0000011",
                    -1 => "010",
                    -2 => "000010",
                    _ => "0000010",
                });
                a0 = a1;
                black = !black;
            }
            else
            {
                AppendBits(bits, "001");
                WriteRun(bits, black, a1 - Math.Max(a0, 0));
                WriteRun(bits, !black, a2 - a1);
                a0 = a2;
            }
        }
    }

    /// <summary>The first pixel after <paramref name="from"/> whose color differs from <paramref name="color"/> (or the width).</summary>
    private static int NextChange(bool[] row, int from, bool color, int width)
    {
        var x = Math.Max(from, -1) + 1;
        while (x < width && row[x] == color)
        {
            x++;
        }

        return x;
    }

    /// <summary>T.6 <c>b1</c>: the first changing element of the reference line right of <paramref name="a0"/> whose color is opposite to <paramref name="color"/>.</summary>
    private static int ReferenceChange(bool[] reference, int a0, bool color, int width)
    {
        for (var x = a0 + 1; x < width; x++)
        {
            var previous = x > 0 && reference[x - 1];
            if (reference[x] != previous && reference[x] != color)
            {
                return x;
            }
        }

        return width;
    }

    /// <summary>T.6 <c>b2</c>: the next changing element of the reference line after <paramref name="b1"/>.</summary>
    private static int NextReferenceChange(bool[] reference, int b1, int width)
    {
        for (var x = b1 + 1; x < width; x++)
        {
            if (reference[x] != reference[x - 1])
            {
                return x;
            }
        }

        return width;
    }

    private static void WriteRun(List<bool> bits, bool black, int length)
    {
        while (length >= 2560)
        {
            WriteCode(bits, black, 2560);
            length -= 2560;
        }

        if (length >= 64)
        {
            var makeup = length / 64 * 64;
            WriteCode(bits, black, makeup);
            length -= makeup;
        }

        WriteCode(bits, black, length);
    }

    private static void WriteCode(List<bool> bits, bool black, int run)
    {
        var (length, code) = RunCodes[(black, run)];
        for (var i = length - 1; i >= 0; i--)
        {
            bits.Add(((code >> i) & 1) != 0);
        }
    }

    /// <summary>Writes an <c>EOL</c> (with a tag bit when <paramref name="tag"/> is not null), first filling so that it ends on a byte boundary when aligned.</summary>
    private static void WriteEol(List<bool> bits, bool align, bool? tag)
    {
        var length = 12 + (tag.HasValue ? 1 : 0);
        while (align && (bits.Count + length) % 8 != 0)
        {
            bits.Add(false);
        }

        AppendBits(bits, "000000000001");
        if (tag.HasValue)
        {
            bits.Add(tag.Value);
        }
    }

    private static void Pad(List<bool> bits)
    {
        while (bits.Count % 8 != 0)
        {
            bits.Add(false);
        }
    }

    private static void AppendBits(List<bool> bits, string bitString)
    {
        foreach (var c in bitString)
        {
            if (c is '0' or '1')
            {
                bits.Add(c == '1');
            }
        }
    }

    private static byte[] ToBytes(List<bool> bits)
    {
        var bytes = new byte[bits.Count / 8];
        for (var i = 0; i < bits.Count; i++)
        {
            if (bits[i])
            {
                bytes[i / 8] |= (byte)(0x80 >> (i % 8));
            }
        }

        return bytes;
    }

    private static Dictionary<(bool Black, int Run), (int Length, int Code)> BuildRunCodes()
    {
        var codes = new Dictionary<(bool, int), (int, int)>();
        foreach (var ((length, code), run) in DemaConsulting.CanvasNet.Codecs.CcittFaxCoding.WhiteCodeTable)
        {
            codes[(false, run)] = (length, code);
        }

        foreach (var ((length, code), run) in DemaConsulting.CanvasNet.Codecs.CcittFaxCoding.BlackCodeTable)
        {
            codes[(true, run)] = (length, code);
        }

        return codes;
    }
}
