namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     A <c>CCITTFaxDecode</c> test image: the PDF holding it, the pixels it must decode to and how they must look.
///     Both the renderer tests and the <see cref="PdfImageDecoder"/> tests assert the same scenario.
/// </summary>
/// <param name="Pdf">The PDF (its page is exactly the size of <paramref name="Expected"/>).</param>
/// <param name="Expected">The pixels the image must decode to (<see langword="true"/> = black).</param>
/// <param name="Look">How the pixels must look.</param>
internal sealed record CcittScenario(byte[] Pdf, bool[,] Expected, CcittLook Look = CcittLook.Normal)
{
    /// <summary>Gets the page width in pixels.</summary>
    internal int Width => Expected.GetLength(0);

    /// <summary>Gets the page height in pixels.</summary>
    internal int Height => Expected.GetLength(1);
}

/// <summary>Builders of the <see cref="CcittScenario"/> values the CCITT tests share, and their theory data.</summary>
internal static class CcittScenarios
{
    /// <summary>A row that no code table accepts (eight zero bits and no <c>EOL</c>), whatever the row's coding.</summary>
    internal const string InvalidRow = "000000001111";

    /// <summary>
    ///     The layout matrix: <c>/K</c>, the <c>/EndOfLine</c> flag, whether the data really has <c>EOL</c> codes,
    ///     <c>/EncodedByteAlign</c>, <c>/EndOfBlock</c> and whether <c>/Rows</c> is given.
    /// </summary>
    public static TheoryData<int, bool, bool, bool, bool, bool> MatrixCases()
    {
        var data = new TheoryData<int, bool, bool, bool, bool, bool>();
        foreach (var k in new[] { -1, 0, 1, 4 })
        {
            foreach (var flag in new[] { false, true })
            {
                // Group 4 has no EOL codes, mixed coding always has them, one-dimensional coding may or may not
                foreach (var dataEol in k switch { < 0 => new[] { false }, 0 => new[] { false, true }, _ => new[] { true } })
                {
                    foreach (var align in new[] { false, true })
                    {
                        foreach (var endOfBlock in new[] { true, false })
                        {
                            foreach (var rowsGiven in new[] { true, false })
                            {
                                data.Add(k, flag, dataEol, align, endOfBlock, rowsGiven);
                            }
                        }
                    }
                }
            }
        }

        return data;
    }

    /// <summary>The coding by pattern matrix.</summary>
    public static TheoryData<int, string> PatternCases()
    {
        var data = new TheoryData<int, string>();
        foreach (var k in new[] { -1, 0, 1, 4 })
        {
            foreach (var pattern in new[] { "white", "black", "alternating", "text", "stripes" })
            {
                data.Add(k, pattern);
            }
        }

        return data;
    }

    /// <summary>The output variants matrix: <c>/K</c> and how the pixels are polarized or stenciled.</summary>
    public static TheoryData<int, string> LookCases()
    {
        var data = new TheoryData<int, string>();
        foreach (var k in new[] { 0, 1, 4 })
        {
            foreach (var look in new[] { "polarity", "decode", "mask", "mask-decode", "mask-polarity" })
            {
                data.Add(k, look);
            }
        }

        return data;
    }

    /// <summary>The output variants the page renderer supports (it paints an <c>/ImageMask</c> image as a gray image, not as a stencil).</summary>
    public static TheoryData<int, string> PolarityCases()
    {
        var data = new TheoryData<int, string>();
        foreach (var k in new[] { 0, 1, 4 })
        {
            foreach (var look in new[] { "polarity", "decode" })
            {
                data.Add(k, look);
            }
        }

        return data;
    }

    /// <summary>One cell of <see cref="MatrixCases"/>: a text-like image, 37 pixels wide (not a multiple of 8) and 9 rows.</summary>
    internal static CcittScenario Matrix(int k, bool endOfLineFlag, bool dataEol, bool byteAlign, bool endOfBlock, bool rowsGiven)
    {
        var expected = CcittHarness.Pattern("text", 37, 9);
        var data = CcittTestEncoder.Encode(expected, new CcittTestEncoder.Options(k, dataEol, byteAlign, endOfBlock));
        var parms = CcittHarness.Parms(37, rowsGiven ? 9 : null, k, endOfLineFlag, byteAlign, endOfBlock);
        return new CcittScenario(CcittHarness.PdfFor(expected, parms, data), expected);
    }

    /// <summary>One cell of <see cref="PatternCases"/>.</summary>
    internal static CcittScenario Pattern(int k, string pattern)
    {
        var width = pattern == "stripes" ? 150 : 40;
        var expected = CcittHarness.Pattern(pattern, width, 6);
        var data = CcittTestEncoder.Encode(expected, new CcittTestEncoder.Options(k, Eol: k > 0));
        return new CcittScenario(CcittHarness.PdfFor(expected, CcittHarness.Parms(width, 6, k), data), expected);
    }

    /// <summary>
    ///     A 2600 pixel wide image whose runs need make-up codes and extended make-up codes (1792 to 2560): an all-white
    ///     row, a row with a 2500 pixel black run, an all-black row, a row with a single black pixel at the end and a
    ///     row of 700 pixel blocks.
    /// </summary>
    internal static CcittScenario Wide(int k)
    {
        var expected = CcittHarness.Fill(2600, 5, (x, y) => y switch
        {
            0 => false,
            1 => x >= 100,
            2 => true,
            3 => x == 2599,
            _ => (x / 700) % 2 == 0,
        });
        var data = CcittTestEncoder.Encode(expected, new CcittTestEncoder.Options(k, Eol: k > 0));
        return new CcittScenario(CcittHarness.PdfFor(expected, CcittHarness.Parms(2600, 5, k), data), expected);
    }

    /// <summary>One cell of <see cref="LookCases"/>.</summary>
    internal static CcittScenario Look(int k, string look)
    {
        var pixels = CcittHarness.Pattern("text", 24, 6);
        var data = CcittTestEncoder.Encode(pixels, new CcittTestEncoder.Options(k, Eol: k > 0));
        var inverse = CcittHarness.Fill(24, 6, (x, y) => !pixels[x, y]);
        return look switch
        {
            "polarity" => new CcittScenario(
                CcittHarness.PdfFor(pixels, CcittHarness.Parms(24, 6, k, extra: "/BlackIs1 true"), data), pixels, CcittLook.Inverted),
            "decode" => new CcittScenario(
                CcittHarness.PdfFor(pixels, CcittHarness.Parms(24, 6, k), data, "/Decode [1 0]"), pixels, CcittLook.Inverted),
            "mask" => new CcittScenario(
                CcittHarness.PdfFor(pixels, CcittHarness.Parms(24, 6, k), data, imageMask: true), pixels, CcittLook.Stencil),
            "mask-decode" => new CcittScenario(
                CcittHarness.PdfFor(pixels, CcittHarness.Parms(24, 6, k), data, "/Decode [1 0]", imageMask: true), inverse, CcittLook.Stencil),
            _ => new CcittScenario(
                CcittHarness.PdfFor(pixels, CcittHarness.Parms(24, 6, k, extra: "/BlackIs1 true"), data, imageMask: true), inverse, CcittLook.Stencil),
        };
    }

    /// <summary>
    ///     Two rows (white 3, black 5) of one-dimensional data written out by hand from ITU-T T.4: an <c>EOL</c>
    ///     (<c>000000000001</c>), white run 3 (<c>1000</c>) and black run 5 (<c>0011</c>), twice.
    /// </summary>
    internal static CcittScenario HandWrittenGroup3()
    {
        var expected = CcittHarness.Fill(8, 2, (x, _) => x >= 3);
        byte[] data = [0x00, 0x18, 0x30, 0x01, 0x83];
        return new CcittScenario(CcittHarness.PdfFor(expected, CcittHarness.Parms(8, 2, 0, endOfLine: true), data), expected);
    }

    /// <summary>
    ///     The same two rows as mixed coding, written out by hand: <c>EOL</c>, tag <c>1</c> and the one-dimensional row,
    ///     then <c>EOL</c>, tag <c>0</c> and the second row as two vertical <c>V0</c> codes (<c>1</c>, <c>1</c>) against the first.
    /// </summary>
    internal static CcittScenario HandWrittenMixed()
    {
        var expected = CcittHarness.Fill(8, 2, (x, _) => x >= 3);
        var data = CcittTestEncoder.FromBitString("000000000001 1 10000011  000000000001 0 1 1");
        return new CcittScenario(CcittHarness.PdfFor(expected, CcittHarness.Parms(8, 2, 3, endOfLine: true), data), expected);
    }

    /// <summary>An all-white row of the default 1728 columns (<c>/Columns</c> absent), written by hand: make-up 1728 (<c>010011011</c>) and white 0 (<c>00110101</c>).</summary>
    internal static CcittScenario DefaultColumns()
    {
        var expected = new bool[1728, 1];
        var data = CcittTestEncoder.FromBitString("010011011 00110101");
        return new CcittScenario(CcittHarness.Pdf(1728, 1, CcittHarness.ImageEntries(1728, 1, "/K 0"), data), expected);
    }

    /// <summary>
    ///     A stream whose <c>/Rows</c> is absent and whose image <c>/Height</c> (<paramref name="declaredHeight"/>)
    ///     differs from the rows in the data (<paramref name="dataRows"/>): the decoded rows are the data's, up to the height.
    /// </summary>
    internal static CcittScenario RowsAbsent(int k, int dataRows, int declaredHeight, bool endOfBlock)
    {
        var all = CcittHarness.Pattern("text", 21, dataRows);
        var shown = CcittHarness.FirstRows(all, Math.Min(dataRows, declaredHeight));
        var data = CcittTestEncoder.Encode(all, new CcittTestEncoder.Options(k, Eol: k > 0, EndOfBlock: endOfBlock));
        var pdf = CcittHarness.Pdf(21, shown.GetLength(1), CcittHarness.ImageEntries(21, declaredHeight, CcittHarness.Parms(21, null, k)), data);
        return new CcittScenario(pdf, shown);
    }

    /// <summary>A declared <c>/Rows</c> smaller than the rows in the data: the declared rows are decoded, the rest ignored.</summary>
    internal static CcittScenario RowsSmallerThanData(int k)
    {
        var all = CcittHarness.Pattern("text", 21, 8);
        var shown = CcittHarness.FirstRows(all, 5);
        var data = CcittTestEncoder.Encode(all, new CcittTestEncoder.Options(k, Eol: k > 0));
        return new CcittScenario(CcittHarness.PdfFor(shown, CcittHarness.Parms(21, 5, k), data), shown);
    }

    /// <summary>
    ///     One-dimensional data without <c>EOL</c> codes, byte aligned, whose rows start with an extended make-up code
    ///     (an all-white 2600 pixel row, seven zero bits then a one): the fill bits before it look like an <c>EOL</c>.
    /// </summary>
    internal static CcittScenario FillBitsBeforeExtendedMakeup()
    {
        var expected = new bool[2600, 3];
        var data = CcittTestEncoder.Encode(expected, new CcittTestEncoder.Options(0, ByteAlign: true, EndOfBlock: false));
        return new CcittScenario(CcittHarness.PdfFor(expected, CcittHarness.Parms(2600, 3, 0, byteAlign: true, endOfBlock: false), data), expected);
    }

    /// <summary>Mixed data that carries the tag bit but no <c>EOL</c> before each row.</summary>
    internal static CcittScenario TagBitsWithoutEol(bool byteAlign)
    {
        var expected = CcittHarness.Pattern("text", 29, 7);
        var data = CcittTestEncoder.Encode(expected, new CcittTestEncoder.Options(3, Eol: false, ByteAlign: byteAlign, EndOfBlock: false));
        return new CcittScenario(CcittHarness.PdfFor(expected, CcittHarness.Parms(29, 7, 3, byteAlign: byteAlign, endOfBlock: false), data), expected);
    }

    /// <summary>
    ///     Data in which the listed rows are replaced by <paramref name="raw"/> bits, decoded with
    ///     <c>/DamagedRowsBeforeError</c> <paramref name="limit"/>; the expected pixels repeat the row above for each of them.
    /// </summary>
    internal static CcittScenario Damaged(
        int k, bool eol, int limit, int[] damagedRows, string raw = InvalidRow, bool rowsGiven = true, bool? endOfLineFlag = null)
    {
        var expected = CcittHarness.Pattern("text", 16, 6);
        var rawRows = new Dictionary<int, string>();
        foreach (var row in damagedRows)
        {
            expected = CcittHarness.WithRowRepeated(expected, row);
            rawRows[row] = raw;
        }

        var data = CcittTestEncoder.Encode(expected, new CcittTestEncoder.Options(k, eol), rawRows);
        var parms = CcittHarness.Parms(16, rowsGiven ? 6 : null, k, endOfLineFlag ?? eol, extra: $"/DamagedRowsBeforeError {limit}");
        return new CcittScenario(CcittHarness.PdfFor(expected, parms, data), expected);
    }

    /// <summary>
    ///     Data that ends its first part with an <c>RTC</c> or <c>EOFB</c> and then goes on with two more rows, declared
    ///     with <c>/Rows</c> absent: with <c>/EndOfBlock true</c> only the first three rows are read, with
    ///     <c>/EndOfBlock false</c> the marker is not a terminator and all five are (Group 3, where it reads as <c>EOL</c>
    ///     codes). The third row is white so that the second part, encoded on its own, is also right against the row above
    ///     it. For Group 4 (where data cannot go on after an <c>EOFB</c>) the data is the first part only, and with
    ///     <c>/EndOfBlock false</c> the <c>EOFB</c> is not a terminator but unreadable row data.
    /// </summary>
    internal static CcittScenario EndOfBlockFlag(int k, bool endOfBlock)
    {
        var topRows = CcittHarness.TextLike(21, 2, 3);
        var top = CcittHarness.Fill(21, 3, (x, y) => y < 2 && topRows[x, y]);
        var bottom = CcittHarness.TextLike(21, 2, 9);
        var all = CcittHarness.Fill(21, 5, (x, y) => y < 3 ? top[x, y] : bottom[x, y - 3]);
        var options = new CcittTestEncoder.Options(k, Eol: k >= 0);
        byte[] data = k < 0
            ? CcittTestEncoder.Encode(top, options)
            : [.. CcittTestEncoder.Encode(top, options), .. CcittTestEncoder.Encode(bottom, options with { EndOfBlock = false })];
        var shown = endOfBlock || k < 0 ? top : all;
        var pdf = CcittHarness.Pdf(
            21, shown.GetLength(1), CcittHarness.ImageEntries(21, 5, CcittHarness.Parms(21, null, k, endOfBlock: endOfBlock)), data);
        return new CcittScenario(pdf, shown);
    }

    /// <summary>
    ///     Mixed data with six <c>EOL</c> codes in a row whose tag bits are <c>0</c> (not an <c>RTC</c>, which needs tag bits
    ///     of <c>1</c>) followed by a two-dimensional row that repeats the first: two rows, declared with <c>/Rows</c> absent.
    /// </summary>
    internal static CcittScenario SixEolsWithTwoDimensionalTags()
    {
        var expected = CcittHarness.Fill(8, 2, (x, _) => x >= 3);
        var data = CcittTestEncoder.FromBitString(
            "000000000001 1 10000011  " + string.Concat(Enumerable.Repeat("000000000001 0 ", 6)) + " 1 1");
        var pdf = CcittHarness.Pdf(8, 2, CcittHarness.ImageEntries(8, 2, CcittHarness.Parms(8, null, 3, endOfLine: true)), data);
        return new CcittScenario(pdf, expected);
    }

    /// <summary>A white run of 10 then a black run of 10: ends past the 16 pixels of the row, but is a complete row of codes.</summary>
    internal const string TooLongRow = "00111 0000100";

    /// <summary>Valid data cut off at the given share (in tenths) of its length, decoded with <c>/Rows</c> 6.</summary>
    internal static CcittScenario Truncated(int k, int tenths, bool rowsGiven = true, int limit = 0, bool eol = false)
    {
        var expected = CcittHarness.Pattern("text", 16, 6);
        var data = CcittTestEncoder.Encode(expected, new CcittTestEncoder.Options(k, Eol: k > 0 || eol, EndOfBlock: false));
        var cut = data[..(data.Length * tenths / 10)];
        var parms = CcittHarness.Parms(16, rowsGiven ? 6 : null, k, eol, endOfBlock: false, extra: $"/DamagedRowsBeforeError {limit}");
        return new CcittScenario(CcittHarness.PdfFor(expected, parms, cut), expected);
    }

    /// <summary>A stream of the given bytes (not CCITT data at all) declared as 16 x 6 pixels.</summary>
    internal static CcittScenario Garbage(int k, byte[] bytes)
    {
        var expected = new bool[16, 6];
        return new CcittScenario(CcittHarness.PdfFor(expected, CcittHarness.Parms(16, 6, k), bytes), expected);
    }

    /// <summary>Deterministic pseudo-random bytes.</summary>
    internal static byte[] RandomBytes(int count, uint seed)
    {
        var bytes = new byte[count];
        var state = seed;
        for (var i = 0; i < count; i++)
        {
            state = unchecked((state * 1664525u) + 1013904223u);
            bytes[i] = (byte)(state >> 24);
        }

        return bytes;
    }
}
