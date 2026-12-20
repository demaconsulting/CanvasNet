using DemaConsulting.CanvasNet.Codecs;

namespace DemaConsulting.CanvasNet.Tests.Codecs;

/// <summary>
///     Unit tests for the progressive-scan parameter validation and the coefficient magnitude check of
///     <see cref="JpegCodec"/>, built from hand-made byte streams that do not use the codec's own encoder.
/// </summary>
/// <remarks>
///     Found by fuzzing: a progressive scan header with a spectral selection end above 63 made the decoder index
///     outside the 64-entry coefficient block (<see cref="IndexOutOfRangeException"/>) instead of rejecting the file.
/// </remarks>
public class JpegCodecProgressiveScanTests
{
    /// <summary>
    ///     Builds a complete JPEG segment from a marker byte and payload bytes.
    /// </summary>
    private static byte[] Segment(byte marker, params byte[] payload)
    {
        var segment = new byte[4 + payload.Length];
        segment[0] = 0xFF;
        segment[1] = marker;
        segment[2] = (byte)((payload.Length + 2) >> 8);
        segment[3] = (byte)(payload.Length + 2);
        payload.CopyTo(segment, 4);
        return segment;
    }

    /// <summary>
    ///     Builds a progressive (or baseline) JPEG of one 8 by 8 pixel frame with the given number of components, a
    ///     quantization table whose entries are all 1, and Huffman tables with a single symbol each: the DC table
    ///     holds <paramref name="dcSymbol"/> and the AC table holds the end-of-block symbol, both with the code 0.
    /// </summary>
    private static byte[] Jpeg(bool progressive, int componentCount, byte dcSymbol, params (byte[] Sos, byte[] Entropy)[] scans)
    {
        var dqt = new byte[65];
        Array.Fill(dqt, (byte)1, 1, 64);

        var oneCode = new byte[] { 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
        var dht = new List<byte> { 0x00 };
        dht.AddRange(oneCode);
        dht.Add(dcSymbol);
        dht.Add(0x10);
        dht.AddRange(oneCode);
        dht.Add(0x00);

        var sof = new List<byte> { 8, 0, 8, 0, 8, (byte)componentCount };
        for (var i = 1; i <= componentCount; i++)
        {
            sof.AddRange([(byte)i, 0x11, 0]);
        }

        using var stream = new MemoryStream();
        stream.Write([0xFF, 0xD8]);
        stream.Write(Segment(0xDB, dqt));
        stream.Write(Segment(0xC4, [.. dht]));
        stream.Write(Segment(progressive ? (byte)0xC2 : (byte)0xC0, [.. sof]));
        foreach (var (sos, entropy) in scans)
        {
            stream.Write(Segment(0xDA, sos));
            stream.Write(entropy);
        }

        stream.Write([0xFF, 0xD9]);
        return stream.ToArray();
    }

    /// <summary>
    ///     Builds the payload of an SOS segment for the first <paramref name="componentCount"/> components, all using
    ///     the Huffman tables 0.
    /// </summary>
    private static byte[] Sos(int componentCount, int ss, int se, int ah, int al)
    {
        var payload = new List<byte> { (byte)componentCount };
        for (var i = 1; i <= componentCount; i++)
        {
            payload.AddRange([(byte)i, 0x00]);
        }

        payload.AddRange([(byte)ss, (byte)se, (byte)((ah << 4) | al)]);
        return [.. payload];
    }

    /// <summary>
    ///     Proves that a progressive file with a DC-first scan, an AC-first scan, and an AC refinement scan
    ///     decodes, so the validation of the scan parameters accepts what the standard allows.
    /// </summary>
    [Fact]
    public void JpegCodec_Load_ValidProgressiveScans_Decodes()
    {
        // Arrange - one component; every block is the code 0 (DC category 0, then the end-of-block symbol)
        var jpeg = Jpeg(
            progressive: true,
            componentCount: 1,
            dcSymbol: 0,
            (Sos(1, 0, 0, 0, 1), [0x00]),
            (Sos(1, 1, 63, 0, 1), [0x00]),
            (Sos(1, 1, 63, 1, 0), [0x00]),
            (Sos(1, 0, 0, 1, 0), [0x00]));

        // Act
        using var stream = new MemoryStream(jpeg);
        using var surface = JpegCodec.Load(stream);

        // Assert
        Assert.Equal(8, surface.Width);
        Assert.Equal(8, surface.Height);
    }

    /// <summary>
    ///     Proves that a progressive scan with parameters that T.81 section G.1.1.1.1 does not allow ends in
    ///     <see cref="InvalidDataException"/> instead of an index outside the coefficient block.
    /// </summary>
    /// <param name="ss">The start of the spectral selection.</param>
    /// <param name="se">The end of the spectral selection.</param>
    /// <param name="ah">The previous successive approximation bit position.</param>
    /// <param name="al">The successive approximation bit position.</param>
    [Theory]
    [InlineData(1, 64, 0, 0)] // the end is outside the 64-entry block (the crash found by fuzzing)
    [InlineData(1, 255, 1, 0)] // as above, in a refinement scan
    [InlineData(0, 63, 0, 0)] // a DC scan covers the DC coefficient only
    [InlineData(5, 3, 0, 0)] // the start is after the end
    [InlineData(1, 5, 3, 0)] // a refinement scan lowers the bit position by exactly one
    [InlineData(1, 5, 0, 14)] // the bit position is at most 13
    [InlineData(1, 5, 14, 13)] // the previous bit position is at most 13 too
    public void JpegCodec_Load_InvalidProgressiveScanParameters_ThrowsInvalidDataException(int ss, int se, int ah, int al)
    {
        // Arrange
        var jpeg = Jpeg(progressive: true, componentCount: 1, dcSymbol: 0, (Sos(1, ss, se, ah, al), [0x00]));

        // Act and Assert
        using var stream = new MemoryStream(jpeg);
        var exception = Assert.Throws<InvalidDataException>(() => JpegCodec.Load(stream));
        Assert.Contains("progressive", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Proves that a progressive AC scan that names more than one component ends in
    ///     <see cref="InvalidDataException"/>: an AC scan of a progressive file covers one component.
    /// </summary>
    [Fact]
    public void JpegCodec_Load_ProgressiveAcScanWithTwoComponents_ThrowsInvalidDataException()
    {
        // Arrange
        var jpeg = Jpeg(progressive: true, componentCount: 2, dcSymbol: 0, (Sos(2, 1, 63, 0, 0), [0x00]));

        // Act and Assert
        using var stream = new MemoryStream(jpeg);
        Assert.Throws<InvalidDataException>(() => JpegCodec.Load(stream));
    }

    /// <summary>
    ///     Proves that a scan that names no component ends in <see cref="InvalidDataException"/> instead of an index
    ///     outside the component list.
    /// </summary>
    [Fact]
    public void JpegCodec_Load_ScanWithoutComponents_ThrowsInvalidDataException()
    {
        // Arrange
        var jpeg = Jpeg(progressive: false, componentCount: 1, dcSymbol: 0, (Sos(0, 0, 63, 0, 0), [0x00]));

        // Act and Assert
        using var stream = new MemoryStream(jpeg);
        Assert.Throws<InvalidDataException>(() => JpegCodec.Load(stream));
    }

    /// <summary>
    ///     Proves that a DC symbol above the largest magnitude category (16) ends in
    ///     <see cref="InvalidDataException"/> instead of a read of more bits than an integer holds.
    /// </summary>
    [Fact]
    public void JpegCodec_Load_DcMagnitudeCategoryAboveSixteen_ThrowsInvalidDataException()
    {
        // Arrange - the DC table holds the symbol 17, whose code is 0, and the scan starts with that code
        var jpeg = Jpeg(progressive: false, componentCount: 1, dcSymbol: 17, (Sos(1, 0, 63, 0, 0), [0x00, 0x00, 0x00, 0x00]));

        // Act and Assert
        using var stream = new MemoryStream(jpeg);
        Assert.Throws<InvalidDataException>(() => JpegCodec.Load(stream));
    }
}
