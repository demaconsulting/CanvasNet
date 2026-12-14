using System.IO.Compression;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;

namespace DemaConsulting.CanvasNet.Tests.Codecs;

/// <summary>
///     Unit tests for <see cref="PngCodec"/>'s Adam7 (interlace method 1) decoding. Each test
///     builds a deterministic image from a known sample function, serializes it twice with a
///     test-side encoder written independently of the production decoder - once non-interlaced
///     and once as seven Adam7 passes, every pass row filtered with a varied filter type - and
///     requires <c>Load</c> to produce identical pixels for both.
/// </summary>
public class PngAdam7Tests
{
    /// <summary>The standard 8-byte PNG file signature.</summary>
    private static readonly byte[] Signature = [137, 80, 78, 71, 13, 10, 26, 10];

    /// <summary>The first column of each Adam7 pass.</summary>
    private static readonly int[] XStart = [0, 4, 0, 2, 0, 1, 0];

    /// <summary>The first row of each Adam7 pass.</summary>
    private static readonly int[] YStart = [0, 0, 4, 0, 2, 0, 1];

    /// <summary>The horizontal spacing of each Adam7 pass.</summary>
    private static readonly int[] XStep = [8, 8, 4, 4, 2, 2, 1];

    /// <summary>The vertical spacing of each Adam7 pass.</summary>
    private static readonly int[] YStep = [8, 8, 8, 4, 4, 2, 2];

    /// <summary>The image sizes exercised: single pixel, partial passes, exact multiple of 8, and larger.</summary>
    private static readonly (int Width, int Height)[] Sizes = [(1, 1), (3, 5), (8, 8), (9, 9), (33, 17)];

    /// <summary>Every legal (color type, bit depth) combination.</summary>
    private static readonly (byte ColorType, byte BitDepth)[] Formats =
    [
        (0, 1), (0, 2), (0, 4), (0, 8), (0, 16),
        (2, 8), (2, 16),
        (3, 1), (3, 2), (3, 4), (3, 8),
        (4, 8), (4, 16),
        (6, 8), (6, 16)
    ];

    /// <summary>Every size crossed with every color type and bit depth.</summary>
    public static TheoryData<int, int, byte, byte> AllCombinations()
    {
        var data = new TheoryData<int, int, byte, byte>();
        foreach (var (width, height) in Sizes)
        {
            foreach (var (colorType, bitDepth) in Formats)
            {
                data.Add(width, height, colorType, bitDepth);
            }
        }

        return data;
    }

    /// <summary>
    ///     Proves that an Adam7-interlaced PNG decodes to exactly the same pixels as the same
    ///     image stored non-interlaced, for every size, color type, and bit depth.
    /// </summary>
    [Theory]
    [MemberData(nameof(AllCombinations))]
    public void PngCodec_Load_InterlacedAdam7_MatchesNonInterlacedDecode(
        int width,
        int height,
        byte colorType,
        byte bitDepth)
    {
        // Arrange: the same image serialized both ways
        var image = new TestImage(width, height, colorType, bitDepth);
        var interlaced = image.BuildPng(interlaced: true);
        var plain = image.BuildPng(interlaced: false);

        // Act
        var actual = PngCodec.Load(new MemoryStream(interlaced));
        var expected = PngCodec.Load(new MemoryStream(plain));

        // Assert
        AssertSurfacesEqual(expected, actual);
    }

    /// <summary>
    ///     Proves that an interlaced 8-bit RGBA image decodes to the source samples themselves,
    ///     independently of the non-interlaced decode path.
    /// </summary>
    [Fact]
    public void PngCodec_Load_InterlacedRgba8_ReturnsSourcePixels()
    {
        // Arrange
        var image = new TestImage(9, 9, 6, 8);

        // Act
        var surface = PngCodec.Load(new MemoryStream(image.BuildPng(interlaced: true)));

        // Assert
        for (var y = 0; y < 9; y++)
        {
            var row = surface.GetRowSpanBytes(y);
            for (var x = 0; x < 9; x++)
            {
                for (var c = 0; c < 4; c++)
                {
                    Assert.Equal(image.Sample(x, y, c), row[x * 4 + c]);
                }
            }
        }
    }

    /// <summary>
    ///     Proves tRNS key-color and palette alpha handling survives de-interlacing: the pixel
    ///     carrying the key color decodes as fully transparent and matches the non-interlaced decode.
    /// </summary>
    [Theory]
    [InlineData(9, 9, 0, 8)]
    [InlineData(9, 9, 0, 1)]
    [InlineData(33, 17, 0, 16)]
    [InlineData(9, 9, 2, 8)]
    [InlineData(33, 17, 2, 16)]
    [InlineData(1, 1, 2, 8)]
    [InlineData(9, 9, 3, 2)]
    [InlineData(33, 17, 3, 8)]
    public void PngCodec_Load_InterlacedWithTrns_AppliesTransparency(int width, int height, byte colorType, byte bitDepth)
    {
        // Arrange
        var image = new TestImage(width, height, colorType, bitDepth, withTrns: true);

        // Act
        var actual = PngCodec.Load(new MemoryStream(image.BuildPng(interlaced: true)));
        var expected = PngCodec.Load(new MemoryStream(image.BuildPng(interlaced: false)));

        // Assert: identical to the non-interlaced decode, and the keyed pixel really is transparent
        AssertSurfacesEqual(expected, actual);
        Assert.Contains(
            Enumerable.Range(0, height * width),
            i => actual.GetRowSpanBytes(i / width)[(i % width) * 4 + 3] != 255);
    }

    /// <summary>
    ///     Proves that GetInfo reports an Adam7-interlaced PNG as decodable with its declared size.
    /// </summary>
    [Fact]
    public void PngCodec_GetInfo_InterlacedAdam7_ReportsCanDecodeTrue()
    {
        // Arrange
        var image = new TestImage(9, 5, 2, 8);

        // Act
        var info = PngCodec.GetInfo(new MemoryStream(image.BuildPng(interlaced: true)));

        // Assert
        Assert.Equal(9, info.Width);
        Assert.Equal(5, info.Height);
        Assert.True(info.CanDecode);
    }

    /// <summary>
    ///     Proves that interlaced pixel data one byte short of the exact pass-derived length is
    ///     rejected with InvalidDataException, like truncated non-interlaced data.
    /// </summary>
    [Theory]
    [InlineData(1, 1)]
    [InlineData(3, 5)]
    [InlineData(33, 17)]
    public void PngCodec_Load_InterlacedTruncatedPassData_ThrowsInvalidDataException(int width, int height)
    {
        // Arrange
        var image = new TestImage(width, height, 6, 8);
        var raw = image.BuildInterlacedRaw();
        var png = image.WrapPng(raw[..^1], interlaced: true);

        // Act & Assert
        Assert.Throws<InvalidDataException>(() => PngCodec.Load(new MemoryStream(png)));
    }

    /// <summary>
    ///     Proves that interlaced pixel data with surplus bytes (for example rows or filter bytes
    ///     emitted for an empty pass) is rejected with InvalidDataException.
    /// </summary>
    [Fact]
    public void PngCodec_Load_InterlacedExtraData_ThrowsInvalidDataException()
    {
        // Arrange: a 3x5 image has an empty pass 2; add a filter byte plus pixel for it
        var image = new TestImage(3, 5, 6, 8);
        var raw = image.BuildInterlacedRaw().Concat(new byte[] { 0, 1, 2, 3, 4 }).ToArray();
        var png = image.WrapPng(raw, interlaced: true);

        // Act & Assert
        Assert.Throws<InvalidDataException>(() => PngCodec.Load(new MemoryStream(png)));
    }

    /// <summary>
    ///     Proves that non-interlaced-sized pixel data under an Adam7 header is rejected, because
    ///     the decompressed length does not match the pass-derived length.
    /// </summary>
    [Fact]
    public void PngCodec_Load_InterlacedHeaderWithNonInterlacedData_ThrowsInvalidDataException()
    {
        // Arrange
        var image = new TestImage(9, 9, 6, 8);
        var png = image.WrapPng(image.BuildPlainRaw(), interlaced: true);

        // Act & Assert
        Assert.Throws<InvalidDataException>(() => PngCodec.Load(new MemoryStream(png)));
    }

    /// <summary>
    ///     Proves that an invalid filter byte in an interlaced pass row is rejected with
    ///     InvalidDataException, like an invalid filter byte in a non-interlaced image.
    /// </summary>
    [Fact]
    public void PngCodec_Load_InterlacedInvalidFilterByte_ThrowsInvalidDataException()
    {
        // Arrange: corrupt the filter byte of the first row of pass 1 (offset 0)
        var image = new TestImage(9, 9, 6, 8);
        var raw = image.BuildInterlacedRaw();
        raw[0] = 5;
        var png = image.WrapPng(raw, interlaced: true);

        // Act & Assert
        Assert.Throws<InvalidDataException>(() => PngCodec.Load(new MemoryStream(png)));
    }

    /// <summary>
    ///     Proves that a decompression bomb under an Adam7 header is rejected by the pass-derived
    ///     inflate limit.
    /// </summary>
    [Fact]
    public void PngCodec_Load_InterlacedDecompressionBomb_ThrowsInvalidDataException()
    {
        // Arrange: a 4x4 RGBA image whose IDAT inflates to far more than the 7-pass size
        var image = new TestImage(4, 4, 6, 8);
        var png = image.WrapPng(new byte[1_000_000], interlaced: true);

        // Act & Assert
        Assert.Throws<InvalidDataException>(() => PngCodec.Load(new MemoryStream(png)));
    }

    /// <summary>
    ///     Asserts two surfaces have identical dimensions and pixels.
    /// </summary>
    private static void AssertSurfacesEqual(Surface expected, Surface actual)
    {
        Assert.Equal(expected.Width, actual.Width);
        Assert.Equal(expected.Height, actual.Height);
        for (var y = 0; y < expected.Height; y++)
        {
            Assert.True(
                expected.GetRowSpanBytes(y).SequenceEqual(actual.GetRowSpanBytes(y)),
                $"Row {y} differs.");
        }
    }

    /// <summary>
    ///     A deterministic test image plus a test-side PNG encoder for it, covering both layouts.
    /// </summary>
    private sealed class TestImage
    {
        /// <summary>The image width.</summary>
        private readonly int _width;

        /// <summary>The image height.</summary>
        private readonly int _height;

        /// <summary>The PNG color type.</summary>
        private readonly byte _colorType;

        /// <summary>The PNG bit depth.</summary>
        private readonly byte _bitDepth;

        /// <summary>The number of samples per pixel.</summary>
        private readonly int _samplesPerPixel;

        /// <summary>The PLTE payload, or null for non-palette images.</summary>
        private readonly byte[]? _plte;

        /// <summary>The tRNS payload, or null.</summary>
        private readonly byte[]? _trns;

        /// <summary>Initializes a new instance of the <see cref="TestImage"/> class.</summary>
        public TestImage(int width, int height, byte colorType, byte bitDepth, bool withTrns = false)
        {
            _width = width;
            _height = height;
            _colorType = colorType;
            _bitDepth = bitDepth;
            _samplesPerPixel = colorType switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, _ => 4 };

            if (colorType == 3)
            {
                var entries = 1 << bitDepth;
                _plte = new byte[entries * 3];
                for (var i = 0; i < entries; i++)
                {
                    _plte[i * 3] = (byte)(i * 3);
                    _plte[i * 3 + 1] = (byte)(i * 5 + 1);
                    _plte[i * 3 + 2] = (byte)(i * 7 + 2);
                }

                if (withTrns)
                {
                    _trns = new byte[Math.Max(2, entries / 2)];
                    for (var i = 0; i < _trns.Length; i++)
                    {
                        _trns[i] = (byte)(i == 0 ? 0 : i * 37);
                    }
                }
            }
            else if (withTrns && colorType == 0)
            {
                _trns = [(byte)(Sample(width - 1, height - 1, 0) >> 8), (byte)Sample(width - 1, height - 1, 0)];
            }
            else if (withTrns && colorType == 2)
            {
                _trns = new byte[6];
                for (var c = 0; c < 3; c++)
                {
                    var value = Sample(width - 1, height - 1, c);
                    _trns[c * 2] = (byte)(value >> 8);
                    _trns[c * 2 + 1] = (byte)value;
                }
            }
        }

        /// <summary>Gets the deterministic sample value at a pixel and channel.</summary>
        public int Sample(int x, int y, int channel)
        {
            var count = 1 << _bitDepth;
            return (int)(((long)x * 2311 + (long)y * 4093 + channel * 977 + 12345) % count);
        }

        /// <summary>Builds a complete PNG file in the requested layout.</summary>
        public byte[] BuildPng(bool interlaced) =>
            WrapPng(interlaced ? BuildInterlacedRaw() : BuildPlainRaw(), interlaced);

        /// <summary>Builds the raw (pre-compression) non-interlaced scanline data.</summary>
        public byte[] BuildPlainRaw()
        {
            var raw = new List<byte>();
            var previous = new byte[RowBytes(_width)];
            for (var y = 0; y < _height; y++)
            {
                var row = PackRow(y, Enumerable.Range(0, _width).ToArray());
                var filter = (byte)(y % 5);
                raw.Add(filter);
                raw.AddRange(Filter(filter, row, previous));
                previous = row;
            }

            return [.. raw];
        }

        /// <summary>Builds the raw (pre-compression) Adam7 scanline data: seven filtered passes.</summary>
        public byte[] BuildInterlacedRaw()
        {
            var raw = new List<byte>();
            for (var pass = 0; pass < 7; pass++)
            {
                var xs = new List<int>();
                for (var x = XStart[pass]; x < _width; x += XStep[pass])
                {
                    xs.Add(x);
                }

                // An empty pass has no rows and no filter bytes at all
                if (xs.Count == 0)
                {
                    continue;
                }

                var previous = new byte[RowBytes(xs.Count)];
                var passRow = 0;
                for (var y = YStart[pass]; y < _height; y += YStep[pass])
                {
                    var row = PackRow(y, [.. xs]);
                    var filter = (byte)((pass + passRow) % 5);
                    raw.Add(filter);
                    raw.AddRange(Filter(filter, row, previous));
                    previous = row;
                    passRow++;
                }
            }

            return [.. raw];
        }

        /// <summary>Wraps raw scanline data into a complete PNG file.</summary>
        public byte[] WrapPng(byte[] raw, bool interlaced)
        {
            using var stream = new MemoryStream();
            stream.Write(Signature);

            var ihdr = new byte[13];
            WriteUInt32Be(ihdr, 0, (uint)_width);
            WriteUInt32Be(ihdr, 4, (uint)_height);
            ihdr[8] = _bitDepth;
            ihdr[9] = _colorType;
            ihdr[12] = (byte)(interlaced ? 1 : 0);
            WriteChunk(stream, "IHDR", ihdr);

            if (_plte != null)
            {
                WriteChunk(stream, "PLTE", _plte);
            }

            if (_trns != null)
            {
                WriteChunk(stream, "tRNS", _trns);
            }

            WriteChunk(stream, "IDAT", ZlibCompress(raw));
            WriteChunk(stream, "IEND", []);
            return stream.ToArray();
        }

        /// <summary>Gets the packed byte width of a row of the given pixel count.</summary>
        private int RowBytes(int pixels) => (pixels * _samplesPerPixel * _bitDepth + 7) / 8;

        /// <summary>Packs the samples of the given pixel columns of one image row, MSB first.</summary>
        private byte[] PackRow(int y, int[] columns)
        {
            var row = new byte[RowBytes(columns.Length)];
            var bit = 0;
            foreach (var x in columns)
            {
                for (var c = 0; c < _samplesPerPixel; c++)
                {
                    var value = Sample(x, y, c);
                    if (_bitDepth == 16)
                    {
                        row[bit / 8] = (byte)(value >> 8);
                        row[bit / 8 + 1] = (byte)value;
                    }
                    else if (_bitDepth == 8)
                    {
                        row[bit / 8] = (byte)value;
                    }
                    else
                    {
                        row[bit / 8] |= (byte)(value << (8 - _bitDepth - (bit % 8)));
                    }

                    bit += _bitDepth;
                }
            }

            return row;
        }

        /// <summary>Applies a PNG filter (0-4) to a raw row given the previous raw row.</summary>
        private byte[] Filter(byte filter, byte[] row, byte[] previous)
        {
            var bpp = Math.Max(1, _samplesPerPixel * _bitDepth / 8);
            var result = new byte[row.Length];
            for (var i = 0; i < row.Length; i++)
            {
                int left = i >= bpp ? row[i - bpp] : 0;
                int up = previous[i];
                int upLeft = i >= bpp ? previous[i - bpp] : 0;
                var predicted = filter switch
                {
                    0 => 0,
                    1 => left,
                    2 => up,
                    3 => (left + up) / 2,
                    _ => Paeth(left, up, upLeft)
                };
                result[i] = (byte)(row[i] - predicted);
            }

            return result;
        }

        /// <summary>Computes the PNG Paeth predictor.</summary>
        private static int Paeth(int a, int b, int c)
        {
            var p = a + b - c;
            var pa = Math.Abs(p - a);
            var pb = Math.Abs(p - b);
            var pc = Math.Abs(p - c);
            if (pa <= pb && pa <= pc)
            {
                return a;
            }

            return pb <= pc ? b : c;
        }

        /// <summary>Writes one PNG chunk (length, type, data, CRC-32).</summary>
        private static void WriteChunk(Stream stream, string type, byte[] data)
        {
            var length = new byte[4];
            WriteUInt32Be(length, 0, (uint)data.Length);
            stream.Write(length);

            var body = new byte[4 + data.Length];
            for (var i = 0; i < 4; i++)
            {
                body[i] = (byte)type[i];
            }

            data.CopyTo(body, 4);
            stream.Write(body);

            var crc = 0xFFFFFFFFu;
            foreach (var b in body)
            {
                crc ^= b;
                for (var k = 0; k < 8; k++)
                {
                    crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
                }
            }

            var crcBytes = new byte[4];
            WriteUInt32Be(crcBytes, 0, crc ^ 0xFFFFFFFFu);
            stream.Write(crcBytes);
        }

        /// <summary>Compresses raw bytes into a zlib stream with an Adler-32 trailer.</summary>
        private static byte[] ZlibCompress(byte[] raw)
        {
            using var output = new MemoryStream();
            output.WriteByte(0x78);
            output.WriteByte(0x9C);
            using (var deflate = new DeflateStream(output, CompressionLevel.Optimal, true))
            {
                deflate.Write(raw);
            }

            var a = 1u;
            var b = 0u;
            foreach (var value in raw)
            {
                a = (a + value) % 65521;
                b = (b + a) % 65521;
            }

            var trailer = new byte[4];
            WriteUInt32Be(trailer, 0, (b << 16) | a);
            output.Write(trailer);
            return output.ToArray();
        }

        /// <summary>Writes a big-endian unsigned 32-bit integer.</summary>
        private static void WriteUInt32Be(byte[] buffer, int offset, uint value)
        {
            buffer[offset] = (byte)(value >> 24);
            buffer[offset + 1] = (byte)(value >> 16);
            buffer[offset + 2] = (byte)(value >> 8);
            buffer[offset + 3] = (byte)value;
        }
    }
}
