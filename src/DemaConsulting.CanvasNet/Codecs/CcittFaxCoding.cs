namespace DemaConsulting.CanvasNet.Codecs;

/// <summary>
///     The ITU-T T.6 two-dimensional mode codes (section 4.2.1): how the next changing element on the current coding
///     line relates to the reference (previous) line's own changing elements.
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
///     The ITU-T T.4 and T.6 line coding shared by the PDF <c>CCITTFaxDecode</c> filter and the JBIG2 MMR generic
///     region: the Modified Huffman run-length and two-dimensional mode code tables, and the decoders of one
///     one-dimensional or two-dimensional coding line into its changing elements.
/// </summary>
/// <remarks>
///     <para>
///         JBIG2 specifies its MMR coding as ITU-T T.6, so both consumers need exactly the same code tables and
///         the same line decoder; they differ only in how rows are framed (Group 3 end-of-line codes, byte
///         alignment and damaged-row repair for PDF; a known row count and an optional end-of-facsimile-block for
///         JBIG2), which each consumer keeps for itself. Keeping the line coding in one place means a table or
///         line-decoding fix reaches both.
///     </para>
///     <para>
///         The members are stateless and thread-safe. The tables and the bit reader are
///         <see langword="internal"/> (not <see langword="private"/>) so a defensive unit test can feed every table
///         entry's own exact bits back through the production decoder.
///     </para>
/// </remarks>
internal static class CcittFaxCoding
{
    /// <summary>
    ///     The ITU-T T.6 two-dimensional mode code table: each entry's bit length/value maps to one
    ///     <see cref="CcittMode"/> member. Prefix-free, so <see cref="ReadMode"/> can read one bit at a time and stop
    ///     at the first match.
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
    ///     Decodes a single ITU-T T.4 one-dimensional (Modified Huffman) coding line: alternating white and black runs,
    ///     starting with white, until <paramref name="columns"/> pixels are covered.
    /// </summary>
    /// <param name="reader">The bit reader, positioned at the start of the line.</param>
    /// <param name="columns">The line width in pixels.</param>
    /// <returns>The decoded line's own changing-element positions, ascending.</returns>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the bit stream is truncated, contains an invalid run-length code, the runs cover more than
    ///     <paramref name="columns"/> pixels, or the line produces an implausible number of changing elements.
    /// </exception>
    internal static List<int> Decode1DLine(CcittBitReader reader, int columns)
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
    ///     Decodes a single ITU-T T.6 two-dimensional coding line against <paramref name="referenceChanges"/> (the
    ///     previous line's changing elements, ascending, or empty for the imaginary all-white first reference line).
    ///     Group 4 rows, the two-dimensional rows of mixed Group 3 coding and the JBIG2 MMR rows use it alike.
    /// </summary>
    /// <param name="reader">The bit reader, positioned at the start of the line.</param>
    /// <param name="referenceChanges">The reference line's changing elements.</param>
    /// <param name="columns">The line width in pixels.</param>
    /// <returns>The decoded line's own changing-element positions, ascending.</returns>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the bit stream is truncated, contains an invalid mode/run-length code, a changing element lies
    ///     beyond <paramref name="columns"/> or to the left of the one before it, or a single coding line produces an
    ///     implausible number of changing elements (a malformed-stream safety guard, not a real ITU-T T.6 limit).
    /// </exception>
    internal static List<int> Decode2DLine(CcittBitReader reader, IReadOnlyList<int> referenceChanges, int columns)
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
                        throw new InvalidDataException("Malformed CCITTFaxDecode stream: a vertical mode code points outside the line.");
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
    /// <param name="reader">The bit reader.</param>
    /// <returns>The mode.</returns>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the bit stream is truncated or no <see cref="MaxModeCodeLength"/>-bit prefix matches a known
    ///     mode code.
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
    /// <param name="reader">The bit reader.</param>
    /// <param name="table">The White or Black code table.</param>
    /// <param name="maxLength">The longest code length to try.</param>
    /// <returns>The run length of the code.</returns>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the bit stream is truncated or no <paramref name="maxLength"/>-bit prefix matches a known code.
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
    /// <returns>The run length.</returns>
    /// <exception cref="InvalidDataException">Thrown when the run exceeds <paramref name="maxRun"/>.</exception>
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
                throw new InvalidDataException("Malformed CCITTFaxDecode stream: a run is longer than the line.");
            }
        }
        while (run >= 64);

        return total;
    }
}
