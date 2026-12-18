using DemaConsulting.CanvasNet.Codecs;

namespace DemaConsulting.CanvasNet.Tests.Codecs;

/// <summary>
///     Known-answer tests of the <see cref="Jbig2Codec"/>: the committed streams of <c>Jbig2Fixtures/</c>, whose
///     expected bitmaps were produced by independent decoders (pdf.js and poppler; see the README of that folder), and
///     two MMR regions derived by hand from the T.6 rules.
/// </summary>
public class Jbig2FixtureTests
{
    /// <summary>The names of the committed vectors.</summary>
    public static IEnumerable<object[]> VectorNames() => Jbig2KnownAnswerVectors.All().Select(v => new object[] { v.Name });

    /// <summary>Finds a fixture file next to the test assembly.</summary>
    internal static string FixturePath(string file) => Path.Combine(AppContext.BaseDirectory, "Jbig2Fixtures", file);

    /// <summary>Reads a binary PBM (P4) into its size and packed rows.</summary>
    internal static (int Width, int Height, byte[] Rows) ReadPbm(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var newlines = 0;
        var offset = 0;
        while (newlines < 2)
        {
            if (bytes[offset++] == (byte)'\n')
            {
                newlines++;
            }
        }

        var size = System.Text.Encoding.ASCII.GetString(bytes[3..(offset - 1)]).Split(' ');
        Assert.Equal("P4", System.Text.Encoding.ASCII.GetString(bytes[..2]));
        return (int.Parse(size[0], System.Globalization.CultureInfo.InvariantCulture), int.Parse(size[1], System.Globalization.CultureInfo.InvariantCulture), bytes[offset..]);
    }

    /// <summary>Tests that every committed stream decodes to the bitmap the independent decoders produced.</summary>
    [Theory]
    [MemberData(nameof(VectorNames))]
    public void Jbig2Codec_Decode_IndependentlyDecodedFixture_MatchesTheOracleBitmap(string name)
    {
        // Arrange
        var stream = File.ReadAllBytes(FixturePath(name + ".jb2"));
        var globalsPath = FixturePath(name + ".globals.jb2");
        var globals = File.Exists(globalsPath) ? File.ReadAllBytes(globalsPath) : null;
        var (width, height, rows) = ReadPbm(FixturePath(name + ".pbm"));

        // Act
        var image = Jbig2Codec.Decode(stream, globals);

        // Assert
        Assert.Equal((width, height), (image.Width, image.Height));
        Assert.Equal(rows, image.Bits.ToArray());
    }

    /// <summary>The names of the streams written by jbig2enc (<c>Jbig2Fixtures/jbig2enc/</c>).</summary>
    public static IEnumerable<object[]> Jbig2EncNames() =>
        new[] { "shapes-generic", "shapes-tpgd", "text-generic", "text-symbol", "text-symbol-noisy" }.Select(n => new object[] { n });

    /// <summary>
    ///     Tests that streams written by jbig2enc, an encoder independent of this project, decode to the page the independent
    ///     decoders (pdf.js and poppler) produce: the generic streams are lossless, so that page is the source image.
    /// </summary>
    [Theory]
    [MemberData(nameof(Jbig2EncNames))]
    public void Jbig2Codec_Decode_Jbig2EncStream_MatchesTheOracleBitmap(string name)
    {
        // Arrange
        var stream = File.ReadAllBytes(FixturePath(Path.Combine("jbig2enc", name + ".jb2")));
        var globalsPath = FixturePath(Path.Combine("jbig2enc", name + ".globals.jb2"));
        var globals = File.Exists(globalsPath) ? File.ReadAllBytes(globalsPath) : null;
        var (width, height, rows) = ReadPbm(FixturePath(Path.Combine("jbig2enc", name + ".pbm")));

        // Act
        var image = Jbig2Codec.Decode(stream, globals);

        // Assert
        Assert.Equal((width, height), (image.Width, image.Height));
        Assert.Equal(rows, image.Bits.ToArray());
    }

    /// <summary>
    ///     Tests a Huffman symbol dictionary and a Huffman text region written by hand from the rules of ITU-T T.88 without
    ///     the test encoder or any tool; the page was also decoded by pdf.js and poppler, which agree with the expectation
    ///     derived below. The streams use the standard tables B.1, B.2 and B.4 (dictionary) and B.6, B.8 and B.11 (text).
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The dictionary (flags 0x0001: SDHUFF, tables B.4 for the heights, B.2 for the widths, B.1 for the bitmap
    ///         sizes) has three symbols in two height classes: B 2 x 3 (rows 11, 01, 11) and A 3 x 3 (111, 101, 111) at
    ///         height 3, then C 1 x 4 (four rows of 1) at height 4. Height class 1 is the bits 110 (height delta 3 in B.4),
    ///         110 (width 2 in B.2), 10 (width delta 1), 111111 (out of band), 00000 (bitmap size 0 in B.1: uncompressed);
    ///         the collective bitmap of B and A is five bits wide: 11111, 01101, 11111 padded to the bytes F8 68 F8. Class 2
    ///         is 0 (delta 1), 10 (width 1), out of band, 00000 and the bytes 80 80 80 80. The export flags are the run
    ///         lengths 0 and 3 in B.1 (00000 00011).
    ///     </para>
    ///     <para>
    ///         The text region (flags 0x0011: SBHUFF, reference corner top left; 16 x 8 pixels; four instances) uses symbol
    ///         codes of lengths 2, 2, 1 for B, A, C: C is 0, B is 10, A is 11, coded by a run-code table whose entries 1 and
    ///         2 have length 1 (35 four-bit lengths then the lengths 2, 2, 1 as the run codes 1, 1, 0). The initial strip
    ///         delta is 1 (B.11 code 0, so T starts at -1) and strip 1 has delta 1 (T = 0): first S delta 1 (B.6: 00 plus
    ///         seven bits), A at (1,0), delta 2 (B.8 11010) B at (5,0), out of band 01. Strip 2 (delta 4, B.11 code 1100, so
    ///         T = 4): first S delta 3, C at (4,4), delta 3 (B.8 111010) A at (7,4), out of band.
    ///     </para>
    /// </remarks>
    [Fact]
    public void Jbig2Codec_Decode_HandCraftedHuffmanSymbolDictionaryAndTextRegion_DrawsTheDerivedPage()
    {
        // Arrange: segment headers, page information (16 x 8), the dictionary (segment 1), the text region (segment 2), end of page
        byte[] stream =
        [
            0, 0, 0, 0, 0x30, 0x00, 0x01, 0, 0, 0, 0x13, 0, 0, 0, 0x10, 0, 0, 0, 0x08, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 1, 0x00, 0x01, 0x01, 0, 0, 0, 0x18, 0x00, 0x01, 0, 0, 0, 3, 0, 0, 0, 3,
            0xDA, 0xFC, 0x00, 0xF8, 0x68, 0xF8, 0x5F, 0x80, 0x80, 0x80, 0x80, 0x80, 0x00, 0xC0,
            0, 0, 0, 2, 0x06, 0x22, 0x01, 0x01, 0, 0, 0, 0x31, 0, 0, 0, 0x10, 0, 0, 0, 0x08, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0x00, 0x11, 0x00, 0x00, 0, 0, 0, 4,
            0x01, 0x10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x0C,
            0x00, 0x3E, 0xA7, 0x00, 0x6E, 0xB4,
            0, 0, 0, 3, 0x31, 0x00, 0x01, 0, 0, 0, 0,
        ];

        // Act
        var image = Jbig2Codec.Decode(stream);

        // Assert: A at (1,0), B at (5,0), C at (4,4) and A at (7,4), black = 1
        Assert.Equal((16, 8), (image.Width, image.Height));
        Assert.Equal([0x76, 0x00, 0x52, 0x00, 0x76, 0x00, 0x00, 0x00, 0x09, 0xC0, 0x09, 0x40, 0x09, 0xC0, 0x08, 0x00], image.Bits.ToArray());
    }

    /// <summary>Tests that the committed streams are what the vector definitions build, so the fixtures stay reproducible.</summary>
    [Theory]
    [MemberData(nameof(VectorNames))]
    public void Jbig2Fixtures_CommittedStreams_AreReproducibleFromTheirDefinitions(string name)
    {
        // Arrange
        var vector = Jbig2KnownAnswerVectors.All().Single(v => v.Name == name);

        // Act / Assert
        Assert.Equal(File.ReadAllBytes(FixturePath(name + ".jb2")), vector.Stream);
        var globalsPath = FixturePath(name + ".globals.jb2");
        Assert.Equal(vector.Globals is not null, File.Exists(globalsPath));
        if (vector.Globals is not null)
        {
            Assert.Equal(File.ReadAllBytes(globalsPath), vector.Globals);
        }
    }

    /// <summary>
    ///     Tests a one-row MMR region derived by hand: the row 00111100 against the all-white reference line is coded
    ///     horizontal mode (001), a white run of 2 (0111), a black run of 4 (011), then V0 (1) for the white rest.
    /// </summary>
    [Fact]
    public void Jbig2Codec_Decode_HandDerivedOneRowMmr_ReturnsTheRow()
    {
        // Arrange: page 8 x 1; region 8 x 1 at (0, 0), flags MMR; the coded bits 001 0111 011 1 are the bytes 0x2E 0xE0
        byte[] region = [0, 0, 0, 8, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x01, 0x2E, 0xE0];
        byte[] stream =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(8, 1)),
            .. Jbig2TestEncoder.Segment(1, 38, region),
        ];

        // Act
        var image = Jbig2Codec.Decode(stream);

        // Assert
        Assert.Equal([0x3C], image.Bits.ToArray());
    }

    /// <summary>
    ///     Tests a two-row MMR region derived by hand: the second row equals the first, so each of its three changing
    ///     elements is coded V0 (1).
    /// </summary>
    [Fact]
    public void Jbig2Codec_Decode_HandDerivedTwoRowMmr_RepeatsTheRowWithVerticalCodes()
    {
        // Arrange: bits 001 0111 011 1 | 1 1 1 are the bytes 0x2E 0xFC (the last two bits are fill)
        byte[] region = [0, 0, 0, 8, 0, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x01, 0x2E, 0xFC];
        byte[] stream =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(8, 2)),
            .. Jbig2TestEncoder.Segment(1, 38, region),
        ];

        // Act
        var image = Jbig2Codec.Decode(stream);

        // Assert
        Assert.Equal([0x3C, 0x3C], image.Bits.ToArray());
    }
}
