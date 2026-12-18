#pragma warning disable S3776, S107, S1541
using DemaConsulting.CanvasNet.Codecs;

namespace DemaConsulting.CanvasNet.Tests.Codecs;

/// <summary>
///     A small, test-only JBIG2 encoder of the lossless subset the decoder supports: embedded-organization segments,
///     page information, end of stripe and end of page, and immediate generic regions coded with the MQ coder
///     (templates 0 to 3, any adaptive template pixels, typical prediction) or with ITU-T T.6 (MMR). It is never
///     shipped and exists so the decoder can be round-tripped exhaustively with license-clean streams.
/// </summary>
/// <remarks>
///     The context of each pixel is formed from explicit neighbor offset lists in the standard's bit order, a
///     formulation independent of the decoder's sliding windows; the MQ coder is the one of the JPEG 2000 test encoder
///     (verified against the T.88 reference code stream) and the T.4 run-length codes are the production tables, which
///     have their own every-code round-trip tests. The typical-prediction contexts were checked against real encoder
///     output (see the fixture notes in the verification document).
/// </remarks>
internal static class Jbig2TestEncoder
{
    /// <summary>The unknown page height of a striped page.</summary>
    internal const uint UnknownHeight = 0xFFFFFFFF;

    /// <summary>The typical-prediction (SLTP) contexts of templates 0 to 3.</summary>
    private static readonly int[] TypicalContexts = [0x9B25, 0x0795, 0x00E5, 0x0195];

    /// <summary>
    ///     The template pixel offsets (x, y) of each template, in context bit order (most significant bit first), with
    ///     the index of the adaptive pixel that replaces the nominal pixel (0 for A1 up to 3 for A4), or -1 for a fixed pixel.
    /// </summary>
    private static readonly (int X, int Y, int Adaptive)[][] Templates =
    [
        [
            (-2, -2, 3), (-1, -2, -1), (0, -2, -1), (1, -2, -1), (2, -2, 2),
            (-3, -1, 1), (-2, -1, -1), (-1, -1, -1), (0, -1, -1), (1, -1, -1), (2, -1, -1), (3, -1, 0),
            (-4, 0, -1), (-3, 0, -1), (-2, 0, -1), (-1, 0, -1),
        ],
        [
            (-1, -2, -1), (0, -2, -1), (1, -2, -1), (2, -2, -1),
            (-2, -1, -1), (-1, -1, -1), (0, -1, -1), (1, -1, -1), (2, -1, -1), (3, -1, 0),
            (-3, 0, -1), (-2, 0, -1), (-1, 0, -1),
        ],
        [
            (-1, -2, -1), (0, -2, -1), (1, -2, -1),
            (-2, -1, -1), (-1, -1, -1), (0, -1, -1), (1, -1, -1), (2, -1, 0),
            (-2, 0, -1), (-1, 0, -1),
        ],
        [
            (-3, -1, -1), (-2, -1, -1), (-1, -1, -1), (0, -1, -1), (1, -1, -1), (2, -1, 0),
            (-4, 0, -1), (-3, 0, -1), (-2, 0, -1), (-1, 0, -1),
        ],
    ];

    /// <summary>The nominal adaptive pixel offsets of each template, A1 first.</summary>
    internal static readonly (int X, int Y)[][] NominalAdaptive =
    [
        [(3, -1), (-3, -1), (2, -2), (-2, -2)],
        [(3, -1)],
        [(2, -1)],
        [(2, -1)],
    ];

    /// <summary>Builds a segment: its header (embedded organization) followed by its data.</summary>
    /// <param name="number">The segment number.</param>
    /// <param name="type">The segment type.</param>
    /// <param name="data">The segment data.</param>
    /// <param name="page">The page association.</param>
    /// <param name="unknownLength">Whether to write the unknown data length (0xFFFFFFFF).</param>
    /// <param name="referred">The referred-to segment numbers.</param>
    /// <returns>The segment bytes.</returns>
    internal static byte[] Segment(uint number, int type, byte[] data, uint page = 1, bool unknownLength = false, uint[]? referred = null)
    {
        referred ??= [];
        var bytes = new List<byte>();
        AddUInt32(bytes, number);
        bytes.Add((byte)(type | (page > 255 ? 0x40 : 0)));

        // The count and retain bits: short form up to four segments, long form with its own count word otherwise
        if (referred.Length <= 4)
        {
            bytes.Add((byte)(referred.Length << 5));
        }
        else
        {
            AddUInt32(bytes, 0xE0000000u | (uint)referred.Length);
            bytes.AddRange(new byte[(referred.Length + 8) / 8]);
        }

        foreach (var r in referred)
        {
            if (number <= 256)
            {
                bytes.Add((byte)r);
            }
            else if (number <= 65536)
            {
                bytes.Add((byte)(r >> 8));
                bytes.Add((byte)r);
            }
            else
            {
                AddUInt32(bytes, r);
            }
        }

        if (page > 255)
        {
            AddUInt32(bytes, page);
        }
        else
        {
            bytes.Add((byte)page);
        }

        AddUInt32(bytes, unknownLength ? 0xFFFFFFFF : (uint)data.Length);
        bytes.AddRange(data);
        return [.. bytes];
    }

    /// <summary>Builds the data of a page information segment.</summary>
    /// <param name="width">The page width.</param>
    /// <param name="height">The page height, or <see cref="UnknownHeight"/>.</param>
    /// <param name="defaultBlack">Whether the default pixel value is black.</param>
    /// <param name="striped">Whether the striping flag is set.</param>
    /// <param name="defaultOperator">The page's default combination operator (0 OR, 1 AND, 2 XOR, 3 XNOR).</param>
    /// <param name="overrideAllowed">Whether a region may use another operator than the default.</param>
    /// <returns>The 19 data bytes.</returns>
    internal static byte[] PageInformation(
        uint width, uint height, bool defaultBlack = false, bool striped = false, int defaultOperator = 0, bool overrideAllowed = true)
    {
        var bytes = new List<byte>();
        AddUInt32(bytes, width);
        AddUInt32(bytes, height);
        AddUInt32(bytes, 0);
        AddUInt32(bytes, 0);
        bytes.Add((byte)((defaultBlack ? 0x04 : 0x00) | (defaultOperator << 3) | (overrideAllowed ? 0x40 : 0x00)));
        bytes.Add((byte)(striped ? 0x80 : 0x00));
        bytes.Add(0);
        return [.. bytes];
    }

    /// <summary>Builds a complete one-page stream: page information, one generic region and the end of the page.</summary>
    /// <param name="pixels">The region's pixels, row-major, 1 for black.</param>
    /// <param name="width">The region width.</param>
    /// <param name="height">The region height.</param>
    /// <param name="options">The region options.</param>
    /// <param name="pageWidth">The page width; the region width when <see langword="null"/>.</param>
    /// <param name="pageHeight">The page height; the region height when <see langword="null"/>.</param>
    /// <param name="defaultBlack">Whether the page starts black.</param>
    /// <returns>The embedded stream.</returns>
    internal static byte[] OnePage(byte[] pixels, int width, int height, RegionOptions options, uint? pageWidth = null, uint? pageHeight = null, bool defaultBlack = false) =>
    [
        .. Segment(0, 48, PageInformation(pageWidth ?? (uint)width, pageHeight ?? (uint)height, defaultBlack)),
        .. Segment(1, 38, GenericRegion(pixels, width, height, options)),
        .. Segment(2, 49, []),
    ];

    /// <summary>Builds the data of an end-of-stripe segment.</summary>
    /// <param name="lastRow">The last row of the stripe.</param>
    /// <returns>The four data bytes.</returns>
    internal static byte[] EndOfStripe(uint lastRow)
    {
        var bytes = new List<byte>();
        AddUInt32(bytes, lastRow);
        return [.. bytes];
    }

    /// <summary>The options of one generic region.</summary>
    /// <param name="X">The region's column on the page.</param>
    /// <param name="Y">The region's row on the page.</param>
    /// <param name="Operator">The external combination operator (0 OR, 1 AND, 2 XOR, 3 XNOR, 4 REPLACE).</param>
    /// <param name="Mmr">Whether to code with MMR.</param>
    /// <param name="Template">The arithmetic template, 0 to 3.</param>
    /// <param name="Typical">Whether to use typical prediction.</param>
    /// <param name="Adaptive">The adaptive pixel offsets, A1 first; <see langword="null"/> for the nominal ones.</param>
    /// <param name="EndOfBlock">For MMR, whether to end the data with the EOFB.</param>
    internal sealed record RegionOptions(
        uint X = 0,
        uint Y = 0,
        int Operator = 0,
        bool Mmr = false,
        int Template = 0,
        bool Typical = false,
        (int X, int Y)[]? Adaptive = null,
        bool EndOfBlock = true);

    /// <summary>Builds the data of an immediate generic region segment for a bitmap.</summary>
    /// <param name="pixels">The pixels, row-major, 1 for black.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="options">The region options.</param>
    /// <param name="unknownLength">Whether the segment will have an unknown length (the end marker and row count are appended).</param>
    /// <returns>The segment data.</returns>
    internal static byte[] GenericRegion(byte[] pixels, int width, int height, RegionOptions options, bool unknownLength = false)
    {
        var bytes = new List<byte>();
        AddUInt32(bytes, (uint)width);
        AddUInt32(bytes, (uint)height);
        AddUInt32(bytes, options.X);
        AddUInt32(bytes, options.Y);
        bytes.Add((byte)options.Operator);
        bytes.Add((byte)((options.Mmr ? 1 : 0) | (options.Template << 1) | (options.Typical ? 8 : 0)));
        byte[] coded;
        if (options.Mmr)
        {
            coded = EncodeMmr(pixels, width, height, options.EndOfBlock);
            if (unknownLength)
            {
                coded = [.. coded, 0x00, 0x00];
            }
        }
        else
        {
            var adaptive = options.Adaptive ?? NominalAdaptive[options.Template];
            foreach (var (x, y) in adaptive)
            {
                bytes.Add((byte)(sbyte)x);
                bytes.Add((byte)(sbyte)y);
            }

            coded = EncodeArithmetic(pixels, width, height, options.Template, options.Typical, adaptive);
        }

        bytes.AddRange(coded);
        if (unknownLength)
        {
            AddUInt32(bytes, (uint)height);
        }

        return [.. bytes];
    }

    /// <summary>Codes a bitmap with the MQ coder (T.88 section 6.2.5).</summary>
    /// <param name="pixels">The pixels, row-major, 1 for black.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="template">The template, 0 to 3.</param>
    /// <param name="typical">Whether to use typical prediction.</param>
    /// <param name="adaptive">The adaptive pixel offsets, A1 first.</param>
    /// <returns>The coded bytes, ending with the 0xFFAC marker.</returns>
    internal static byte[] EncodeArithmetic(byte[] pixels, int width, int height, int template, bool typical, (int X, int Y)[] adaptive)
    {
        var encoder = new Jpeg2000TestEncoder.MqEncoder(1 << 16);
        encoder.ResetContexts(false);
        encoder.Start();
        EncodeArithmeticInto(encoder, pixels, width, height, template, typical, adaptive);
        return [.. encoder.Flush(), 0xFF, 0xAC];
    }

    /// <summary>
    ///     Codes a bitmap with the MQ coder into a running encoder, in the generic region contexts that start at context 0
    ///     (the symbols of a dictionary share one encoder and its contexts).
    /// </summary>
    /// <param name="encoder">The started encoder.</param>
    /// <param name="pixels">The pixels, row-major, 1 for black.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="template">The template, 0 to 3.</param>
    /// <param name="typical">Whether to use typical prediction.</param>
    /// <param name="adaptive">The adaptive pixel offsets, A1 first.</param>
    internal static void EncodeArithmeticInto(Jpeg2000TestEncoder.MqEncoder encoder, byte[] pixels, int width, int height, int template, bool typical, (int X, int Y)[] adaptive)
    {
        var slots = Templates[template];
        var ltp = 0;
        for (var y = 0; y < height; y++)
        {
            if (typical)
            {
                // The row is typical when it equals the row above (the imaginary white row above the first)
                var same = true;
                for (var x = 0; x < width && same; x++)
                {
                    same = pixels[(y * width) + x] == Pixel(pixels, width, height, x, y - 1);
                }

                var newLtp = same ? 1 : 0;
                encoder.Encode(newLtp ^ ltp, TypicalContexts[template]);
                ltp = newLtp;
                if (same)
                {
                    continue;
                }
            }

            for (var x = 0; x < width; x++)
            {
                var context = 0;
                foreach (var (dx, dy, slot) in slots)
                {
                    var (ox, oy) = slot < 0 ? (dx, dy) : ResolveAdaptive(template, slot, adaptive);
                    context = (context << 1) | Pixel(pixels, width, height, x + ox, y + oy);
                }

                encoder.Encode(pixels[(y * width) + x], context);
            }
        }
    }

    /// <summary>Gets a pixel, white outside the bitmap.</summary>
    private static int Pixel(byte[] pixels, int width, int height, int x, int y) =>
        x < 0 || y < 0 || x >= width || y >= height ? 0 : pixels[(y * width) + x];

    /// <summary>Gets the offset of an adaptive pixel: slot numbers 0 (A1), 1 (A2), 2 (A3) and 3 (A4).</summary>
    private static (int X, int Y) ResolveAdaptive(int template, int slot, (int X, int Y)[] adaptive) => template == 0 ? adaptive[slot] : adaptive[0];

    /// <summary>Codes a bitmap with ITU-T T.6 (Group 4), black as 1, optionally ending with the EOFB.</summary>
    /// <param name="pixels">The pixels, row-major, 1 for black.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="endOfBlock">Whether to append the EOFB.</param>
    /// <returns>The coded bytes.</returns>
    internal static byte[] EncodeMmr(byte[] pixels, int width, int height, bool endOfBlock)
    {
        var bits = new List<bool>();
        var modes = CcittFaxCoding.ModeCodeTable.ToDictionary(p => p.Value, p => p.Key);
        for (var y = 0; y < height; y++)
        {
            var a0 = -1;
            var color = 0;
            while (a0 < width)
            {
                var a1 = NextChange(pixels, width, y, a0, color);
                var (b1, b2) = ReferenceChanges(pixels, width, y, a0, color);
                if (b2 < a1)
                {
                    AddBits(bits, modes[CcittMode.Pass]);
                    a0 = b2;
                }
                else if (Math.Abs(a1 - b1) <= 3)
                {
                    var mode = (a1 - b1) switch
                    {
                        0 => CcittMode.V0,
                        1 => CcittMode.VR1,
                        2 => CcittMode.VR2,
                        3 => CcittMode.VR3,
                        -1 => CcittMode.VL1,
                        -2 => CcittMode.VL2,
                        _ => CcittMode.VL3,
                    };
                    AddBits(bits, modes[mode]);
                    a0 = a1;
                    color ^= 1;
                }
                else
                {
                    var a2 = NextChange(pixels, width, y, a1, color ^ 1);
                    AddBits(bits, modes[CcittMode.Horizontal]);
                    AddRun(bits, a1 - Math.Max(a0, 0), color);
                    AddRun(bits, a2 - a1, color ^ 1);
                    a0 = a2;
                }
            }
        }

        if (endOfBlock)
        {
            AddBits(bits, (12, 1));
            AddBits(bits, (12, 1));
        }

        var bytes = new byte[(bits.Count + 7) / 8];
        for (var i = 0; i < bits.Count; i++)
        {
            if (bits[i])
            {
                bytes[i / 8] |= (byte)(0x80 >> (i % 8));
            }
        }

        return bytes;
    }

    /// <summary>
    ///     Finds the next changing element of row <paramref name="y"/> to the right of <paramref name="from"/>: the
    ///     first pixel of a color other than <paramref name="color"/> (the width when there is none).
    /// </summary>
    private static int NextChange(byte[] pixels, int width, int y, int from, int color)
    {
        var x = from + 1;
        while (x < width && pixels[(y * width) + x] == color)
        {
            x++;
        }

        return Math.Min(x, width);
    }

    /// <summary>Finds b1 and b2 of the row above: the first changing element right of a0 to the opposite color, and the next one.</summary>
    private static (int B1, int B2) ReferenceChanges(byte[] pixels, int width, int y, int a0, int color)
    {
        int Ref(int x) => y == 0 || x < 0 ? 0 : pixels[((y - 1) * width) + x];
        var b1 = a0 + 1;
        while (b1 < width && !(Ref(b1) != color && Ref(b1) != Ref(b1 - 1)))
        {
            b1++;
        }

        var b2 = Math.Min(width, b1 + 1);
        while (b2 < width && Ref(b2) == Ref(b2 - 1))
        {
            b2++;
        }

        return (b1, b2);
    }

    /// <summary>Appends the run-length codes of a run: makeup codes of up to 2560, then a terminating code.</summary>
    private static void AddRun(List<bool> bits, int run, int color)
    {
        var table = (color == 0 ? CcittFaxCoding.WhiteCodeTable : CcittFaxCoding.BlackCodeTable).ToDictionary(p => p.Value, p => p.Key);
        while (run >= 2560)
        {
            AddBits(bits, table[2560]);
            run -= 2560;
        }

        if (run >= 64)
        {
            AddBits(bits, table[run / 64 * 64]);
            run %= 64;
        }

        AddBits(bits, table[run]);
    }

    /// <summary>Appends a code's bits, most significant first.</summary>
    private static void AddBits(List<bool> bits, (int Length, int Code) code)
    {
        for (var i = code.Length - 1; i >= 0; i--)
        {
            bits.Add(((code.Code >> i) & 1) != 0);
        }
    }

    /// <summary>Appends a big-endian 32-bit value.</summary>
    private static void AddUInt32(List<byte> bytes, uint value)
    {
        bytes.Add((byte)(value >> 24));
        bytes.Add((byte)(value >> 16));
        bytes.Add((byte)(value >> 8));
        bytes.Add((byte)value);
    }
}
