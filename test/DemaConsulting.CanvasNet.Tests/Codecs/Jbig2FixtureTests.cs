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
