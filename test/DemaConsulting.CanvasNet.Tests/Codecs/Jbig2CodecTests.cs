using DemaConsulting.CanvasNet.Codecs;

namespace DemaConsulting.CanvasNet.Tests.Codecs;

/// <summary>
///     Tests of the <see cref="Jbig2Codec"/>: every stream is made by the test-only <see cref="Jbig2TestEncoder"/>
///     (an encoder written independently of the decoder), so each test knows the exact pixels the decoder must return.
///     Real-encoder streams were compared pixel for pixel with an independent decoder during development; the
///     validation tests (<see cref="Jbig2ValidationTests"/>) cover malformed, unsupported and oversized input.
/// </summary>
public class Jbig2CodecTests
{
    // ------------------------------------------------------------------------------------------
    // Test images and stream builders
    // ------------------------------------------------------------------------------------------

    /// <summary>The kinds of test bitmap, so each coding option is exercised with noise, structure and extremes.</summary>
    public static readonly string[] Kinds = ["random", "sparse", "structured", "text", "blank", "black"];

    /// <summary>Builds a test bitmap of a kind.</summary>
    internal static byte[] Bitmap(string kind, int width, int height)
    {
        if (kind == "text")
        {
            return TextBitmap(width, height);
        }

        var pixels = new byte[width * height];
        var random = new Random((width * 7919) + (height * 104729));
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                pixels[(y * width) + x] = kind switch
                {
                    "random" => (byte)(random.Next(2)),
                    "sparse" => (byte)(random.Next(16) == 0 ? 1 : 0),
                    "structured" => (byte)((x < 3 || y < 2 || x >= width - 3 || y >= height - 2 || (x + y) % 11 == 0 || ((x / 5) + (y / 4)) % 4 == 0) ? 1 : 0),
                    "black" => 1,
                    _ => 0,
                };
            }
        }

        return pixels;
    }

    /// <summary>
    ///     A text-like bitmap: short runs of both colors, and many rows that nearly repeat the row above (so the
    ///     pass, vertical and horizontal codes of MMR and the typical rows of arithmetic coding all occur, including rows
    ///     that end in a run reaching the right edge).
    /// </summary>
    private static byte[] TextBitmap(int width, int height)
    {
        var pixels = new byte[width * height];
        var random = new Random((width * 31) + height);
        for (var y = 0; y < height; y++)
        {
            if (y > 0 && random.Next(3) != 0)
            {
                Array.Copy(pixels, (y - 1) * width, pixels, y * width, width);
                for (var flips = random.Next(3); flips > 0; flips--)
                {
                    pixels[(y * width) + random.Next(width)] ^= 1;
                }

                continue;
            }

            var x = 0;
            var black = random.Next(2) == 0;
            while (x < width)
            {
                var end = Math.Min(width, x + 1 + random.Next(9));
                for (; x < end; x++)
                {
                    pixels[(y * width) + x] = (byte)(black ? 1 : 0);
                }

                black = !black;
            }
        }

        return pixels;
    }

    /// <summary>The case data of the theories that combine a template or coding with every kind of bitmap.</summary>
    public static IEnumerable<object[]> KindCases() => Kinds.Select(k => new object[] { k });

    /// <summary>The case data of every template with and without typical prediction, for every kind of bitmap.</summary>
    public static IEnumerable<object[]> TemplateCases() =>
        from template in Enumerable.Range(0, 4)
        from typical in new[] { false, true }
        from kind in Kinds
        select new object[] { template, typical, kind };

    /// <summary>Builds a complete one-page stream: page information, one generic region and the end of the page.</summary>
    internal static byte[] OnePage(byte[] pixels, int width, int height, Jbig2TestEncoder.RegionOptions options, uint? pageWidth = null, uint? pageHeight = null, bool defaultBlack = false) =>
        Jbig2TestEncoder.OnePage(pixels, width, height, options, pageWidth, pageHeight, defaultBlack);

    /// <summary>Reads a decoded image back into one byte per pixel and checks that the padding bits of every row are zero.</summary>
    internal static byte[] Pixels(Jbig2Image image)
    {
        var pixels = new byte[image.Width * image.Height];
        for (var y = 0; y < image.Height; y++)
        {
            var row = image.GetRow(y);
            for (var x = 0; x < image.Width; x++)
            {
                pixels[(y * image.Width) + x] = (byte)((row[x >> 3] >> (7 - (x & 7))) & 1);
            }

            if ((image.Width & 7) != 0)
            {
                Assert.Equal(0, row[^1] & (0xFF >> (image.Width & 7)));
            }
        }

        return pixels;
    }

    // ------------------------------------------------------------------------------------------
    // Arithmetic generic regions
    // ------------------------------------------------------------------------------------------

    /// <summary>Tests that every template, with and without typical prediction, decodes every kind of bitmap exactly.</summary>
    [Theory]
    [MemberData(nameof(TemplateCases))]
    public void Jbig2Codec_Decode_ArithmeticTemplates_RoundTripsExactly(int template, bool typical, string kind)
    {
        // Arrange: a bitmap whose width is not a multiple of eight, coded with nominal adaptive pixels
        var pixels = Bitmap(kind, 53, 41);
        var stream = OnePage(pixels, 53, 41, new Jbig2TestEncoder.RegionOptions(Template: template, Typical: typical));

        // Act
        var image = Jbig2Codec.Decode(stream);

        // Assert
        Assert.Equal(53, image.Width);
        Assert.Equal(41, image.Height);
        Assert.Equal(pixels, Pixels(image));
    }

    /// <summary>Tests that adaptive template pixels placed away from their nominal offsets decode exactly.</summary>
    [Theory]
    [InlineData(0, 3, -1, -3, -1, 2, -2, -2, -2)]
    [InlineData(0, -8, 0, 5, -7, -20, -3, 127, -128)]
    [InlineData(0, -128, 0, -128, -128, 127, -1, 0, -1)]
    [InlineData(0, -1, 0, -2, 0, -3, 0, -4, 0)]
    [InlineData(1, -6, -4, 0, 0, 0, 0, 0, 0)]
    [InlineData(1, 127, -1, 0, 0, 0, 0, 0, 0)]
    [InlineData(2, -128, -128, 0, 0, 0, 0, 0, 0)]
    [InlineData(2, -1, 0, 0, 0, 0, 0, 0, 0)]
    [InlineData(3, 9, -9, 0, 0, 0, 0, 0, 0)]
    [InlineData(3, 0, -1, 0, 0, 0, 0, 0, 0)]
    public void Jbig2Codec_Decode_AdaptivePixels_RoundTripsExactly(int template, int x1, int y1, int x2, int y2, int x3, int y3, int x4, int y4)
    {
        // Arrange: template 0 has four adaptive pixels, the others one
        var all = new[] { (x1, y1), (x2, y2), (x3, y3), (x4, y4) };
        var adaptive = all.Take(template == 0 ? 4 : 1).ToArray();
        foreach (var typical in new[] { false, true })
        {
            var pixels = Bitmap("structured", 70, 48);
            var stream = OnePage(pixels, 70, 48, new Jbig2TestEncoder.RegionOptions(Template: template, Typical: typical, Adaptive: adaptive));

            // Act
            var image = Jbig2Codec.Decode(stream);

            // Assert
            Assert.Equal(pixels, Pixels(image));
        }
    }

    /// <summary>Tests tiny and odd sizes, around the byte boundaries of a row.</summary>
    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 9)]
    [InlineData(7, 3)]
    [InlineData(8, 8)]
    [InlineData(9, 2)]
    [InlineData(16, 1)]
    [InlineData(17, 17)]
    [InlineData(200, 3)]
    public void Jbig2Codec_Decode_OddSizes_RoundTripsExactly(int width, int height)
    {
        foreach (var template in Enumerable.Range(0, 4))
        {
            foreach (var kind in new[] { "random", "structured", "text" })
            {
                // Arrange
                var pixels = Bitmap(kind, width, height);
                var stream = OnePage(pixels, width, height, new Jbig2TestEncoder.RegionOptions(Template: template, Typical: template % 2 == 0));

                // Act
                var image = Jbig2Codec.Decode(stream);

                // Assert
                Assert.Equal(pixels, Pixels(image));
            }
        }
    }

    // ------------------------------------------------------------------------------------------
    // MMR generic regions
    // ------------------------------------------------------------------------------------------

    /// <summary>Tests that MMR regions decode every kind of bitmap exactly, with and without the end-of-block marker.</summary>
    [Theory]
    [MemberData(nameof(KindCases))]
    public void Jbig2Codec_Decode_Mmr_RoundTripsExactly(string kind)
    {
        foreach (var endOfBlock in new[] { true, false })
        {
            // Arrange
            var pixels = Bitmap(kind, 61, 37);
            var stream = OnePage(pixels, 61, 37, new Jbig2TestEncoder.RegionOptions(Mmr: true, EndOfBlock: endOfBlock));

            // Act
            var image = Jbig2Codec.Decode(stream);

            // Assert
            Assert.Equal(pixels, Pixels(image));
        }
    }

    /// <summary>Tests runs longer than the largest make-up code (2560) and rows that are a single run.</summary>
    [Fact]
    public void Jbig2Codec_Decode_MmrLongRuns_RoundTripsExactly()
    {
        // Arrange: a wide bitmap with a black run of 5000 pixels and an all-white row
        const int width = 6000;
        var pixels = new byte[width * 3];
        for (var x = 100; x < 5100; x++)
        {
            pixels[width + x] = 1;
        }

        var stream = OnePage(pixels, width, 3, new Jbig2TestEncoder.RegionOptions(Mmr: true));

        // Act
        var image = Jbig2Codec.Decode(stream);

        // Assert
        Assert.Equal(pixels, Pixels(image));
    }

    // ------------------------------------------------------------------------------------------
    // The page: combination, position, default pixel, stripes
    // ------------------------------------------------------------------------------------------

    /// <summary>Tests every combination operator, on a white and a black page, at byte-aligned and unaligned positions.</summary>
    [Theory]
    [InlineData(0, false, 0)]
    [InlineData(1, false, 0)]
    [InlineData(2, false, 0)]
    [InlineData(3, false, 0)]
    [InlineData(4, false, 0)]
    [InlineData(0, true, 0)]
    [InlineData(1, true, 0)]
    [InlineData(2, true, 0)]
    [InlineData(3, true, 0)]
    [InlineData(4, true, 0)]
    [InlineData(0, false, 3)]
    [InlineData(1, true, 3)]
    [InlineData(2, false, 8)]
    [InlineData(3, true, 8)]
    [InlineData(4, false, 13)]
    [InlineData(3, false, 16)]
    public void Jbig2Codec_Decode_CombinationOperators_MatchPixelFormula(int combinationOperator, bool defaultBlack, int x)
    {
        // Arrange: a 40 x 20 page holding a 21 x 9 region at (x, 4); the page starts white or black
        var region = Bitmap("random", 21, 9);
        var stream = OnePage(region, 21, 9, new Jbig2TestEncoder.RegionOptions(X: (uint)x, Y: 4, Operator: combinationOperator), pageWidth: 40, pageHeight: 20, defaultBlack: defaultBlack);
        var expected = new byte[40 * 20];
        Array.Fill(expected, (byte)(defaultBlack ? 1 : 0));
        for (var ry = 0; ry < 9; ry++)
        {
            for (var rx = 0; rx < 21; rx++)
            {
                if (x + rx >= 40)
                {
                    continue;
                }

                var d = expected[((4 + ry) * 40) + x + rx];
                var s = region[(ry * 21) + rx];
                expected[((4 + ry) * 40) + x + rx] = (byte)(combinationOperator switch
                {
                    0 => d | s,
                    1 => d & s,
                    2 => d ^ s,
                    3 => 1 ^ d ^ s,
                    _ => s,
                });
            }
        }

        // Act
        var image = Jbig2Codec.Decode(stream);

        // Assert
        Assert.Equal(expected, Pixels(image));
    }

    /// <summary>Tests that a region reaching beyond the right and bottom edges of a known-size page is clipped.</summary>
    [Fact]
    public void Jbig2Codec_Decode_RegionBeyondPage_IsClipped()
    {
        // Arrange: a 30 x 20 region placed at (20, 15) on a 32 x 24 page, and one wholly outside
        var region = Bitmap("structured", 30, 20);
        var inside = Jbig2TestEncoder.GenericRegion(region, 30, 20, new Jbig2TestEncoder.RegionOptions(X: 20, Y: 15));
        var outside = Jbig2TestEncoder.GenericRegion(region, 30, 20, new Jbig2TestEncoder.RegionOptions(X: 40, Y: 30));
        byte[] stream =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(32, 24)),
            .. Jbig2TestEncoder.Segment(1, 38, inside),
            .. Jbig2TestEncoder.Segment(2, 38, outside),
        ];
        var expected = new byte[32 * 24];
        for (var y = 15; y < 24; y++)
        {
            for (var x = 20; x < 32; x++)
            {
                expected[(y * 32) + x] = region[((y - 15) * 30) + (x - 20)];
            }
        }

        // Act
        var image = Jbig2Codec.Decode(stream);

        // Assert
        Assert.Equal(expected, Pixels(image));
    }

    /// <summary>Tests that several regions of different coding methods combine in segment order.</summary>
    [Fact]
    public void Jbig2Codec_Decode_SeveralRegions_CombineInOrder()
    {
        // Arrange: an MMR region, an arithmetic region XORed over it and a REPLACE of a corner
        var a = Bitmap("structured", 48, 32);
        var b = Bitmap("random", 24, 16);
        var c = Bitmap("sparse", 10, 10);
        byte[] stream =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(48, 32)),
            .. Jbig2TestEncoder.Segment(1, 38, Jbig2TestEncoder.GenericRegion(a, 48, 32, new Jbig2TestEncoder.RegionOptions(Mmr: true))),
            .. Jbig2TestEncoder.Segment(2, 39, Jbig2TestEncoder.GenericRegion(b, 24, 16, new Jbig2TestEncoder.RegionOptions(X: 5, Y: 6, Operator: 2, Template: 2, Typical: true))),
            .. Jbig2TestEncoder.Segment(3, 38, Jbig2TestEncoder.GenericRegion(c, 10, 10, new Jbig2TestEncoder.RegionOptions(X: 38, Y: 22, Operator: 4, Template: 3))),
        ];
        var expected = (byte[])a.Clone();
        for (var y = 0; y < 16; y++)
        {
            for (var x = 0; x < 24; x++)
            {
                expected[((y + 6) * 48) + x + 5] ^= b[(y * 24) + x];
            }
        }

        for (var y = 0; y < 10; y++)
        {
            for (var x = 0; x < 10; x++)
            {
                expected[((y + 22) * 48) + x + 38] = c[(y * 10) + x];
            }
        }

        // Act
        var image = Jbig2Codec.Decode(stream);

        // Assert
        Assert.Equal(expected, Pixels(image));
    }

    /// <summary>Tests a page of unknown height built from two stripes: the last end-of-stripe segment gives the height.</summary>
    [Fact]
    public void Jbig2Codec_Decode_StripedUnknownHeight_UsesTheLastStripe()
    {
        // Arrange: two stripes of 16 and 9 rows, so the page is 25 rows high
        var top = Bitmap("structured", 37, 16);
        var bottom = Bitmap("random", 37, 9);
        byte[] stream =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(37, Jbig2TestEncoder.UnknownHeight, striped: true)),
            .. Jbig2TestEncoder.Segment(1, 38, Jbig2TestEncoder.GenericRegion(top, 37, 16, new Jbig2TestEncoder.RegionOptions())),
            .. Jbig2TestEncoder.Segment(2, 50, Jbig2TestEncoder.EndOfStripe(15)),
            .. Jbig2TestEncoder.Segment(3, 38, Jbig2TestEncoder.GenericRegion(bottom, 37, 9, new Jbig2TestEncoder.RegionOptions(Y: 16, Mmr: true))),
            .. Jbig2TestEncoder.Segment(4, 50, Jbig2TestEncoder.EndOfStripe(24)),
            .. Jbig2TestEncoder.Segment(5, 49, []),
        ];

        // Act
        var image = Jbig2Codec.Decode(stream);

        // Assert
        Assert.Equal(25, image.Height);
        Assert.Equal([.. top, .. bottom], Pixels(image));
    }

    /// <summary>Tests that a stripe end beyond the last region extends the page with the default pixel value.</summary>
    [Fact]
    public void Jbig2Codec_Decode_StripeEndBeyondRegions_ExtendsWithDefaultPixel()
    {
        // Arrange: a black-default page whose only region is 4 rows, with the stripe ending at row 9
        var region = Bitmap("random", 12, 4);
        byte[] stream =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(12, Jbig2TestEncoder.UnknownHeight, defaultBlack: true, striped: true)),
            .. Jbig2TestEncoder.Segment(1, 38, Jbig2TestEncoder.GenericRegion(region, 12, 4, new Jbig2TestEncoder.RegionOptions(Operator: 4))),
            .. Jbig2TestEncoder.Segment(2, 50, Jbig2TestEncoder.EndOfStripe(9)),
        ];
        var expected = new byte[12 * 10];
        Array.Fill(expected, (byte)1);
        Array.Copy(region, expected, region.Length);

        // Act
        var image = Jbig2Codec.Decode(stream);

        // Assert
        Assert.Equal(expected, Pixels(image));
    }

    /// <summary>Tests that, without any stripe segment, a page of unknown height is as tall as its regions reach.</summary>
    [Fact]
    public void Jbig2Codec_Decode_UnknownHeightWithoutStripes_UsesTheRegionExtent()
    {
        // Arrange
        var region = Bitmap("structured", 20, 13);
        byte[] stream =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(20, Jbig2TestEncoder.UnknownHeight)),
            .. Jbig2TestEncoder.Segment(1, 38, Jbig2TestEncoder.GenericRegion(region, 20, 13, new Jbig2TestEncoder.RegionOptions())),
        ];

        // Act
        var image = Jbig2Codec.Decode(stream);

        // Assert
        Assert.Equal(13, image.Height);
        Assert.Equal(region, Pixels(image));
    }

    /// <summary>Tests many stripes (the page grows geometrically) against the expected rows.</summary>
    [Fact]
    public void Jbig2Codec_Decode_ManyStripes_RoundTripsExactly()
    {
        // Arrange: 40 stripes of 7 rows
        const int width = 29;
        const int stripeRows = 7;
        var stream = new List<byte>(Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(width, Jbig2TestEncoder.UnknownHeight, striped: true)));
        var expected = new List<byte>();
        for (var i = 0; i < 40; i++)
        {
            var rows = Bitmap(i % 2 == 0 ? "random" : "structured", width, stripeRows);
            expected.AddRange(rows);
            stream.AddRange(Jbig2TestEncoder.Segment((uint)((i * 2) + 1), 38, Jbig2TestEncoder.GenericRegion(rows, width, stripeRows, new Jbig2TestEncoder.RegionOptions(Y: (uint)(i * stripeRows), Template: i % 4))));
            stream.AddRange(Jbig2TestEncoder.Segment((uint)((i * 2) + 2), 50, Jbig2TestEncoder.EndOfStripe((uint)(((i + 1) * stripeRows) - 1))));
        }

        // Act
        var image = Jbig2Codec.Decode([.. stream]);

        // Assert
        Assert.Equal(40 * stripeRows, image.Height);
        Assert.Equal(expected.ToArray(), Pixels(image));
    }

    // ------------------------------------------------------------------------------------------
    // Segment structure
    // ------------------------------------------------------------------------------------------

    /// <summary>Tests that global segments are decoded before the image's own: the page comes from the globals.</summary>
    [Fact]
    public void Jbig2Codec_Decode_Globals_AreDecodedBeforeTheImageSegments()
    {
        // Arrange: the page information and a first region are global (page association 0), a second region is local
        var first = Bitmap("structured", 24, 12);
        var second = Bitmap("random", 24, 12);
        byte[] globals =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(24, 12)),
            .. Jbig2TestEncoder.Segment(1, 38, Jbig2TestEncoder.GenericRegion(first, 24, 12, new Jbig2TestEncoder.RegionOptions())),
        ];
        var data = Jbig2TestEncoder.Segment(2, 38, Jbig2TestEncoder.GenericRegion(second, 24, 12, new Jbig2TestEncoder.RegionOptions(Operator: 2)));
        var expected = first.Zip(second, (a, b) => (byte)(a ^ b)).ToArray();

        // Act
        var image = Jbig2Codec.Decode(data, globals);

        // Assert
        Assert.Equal(expected, Pixels(image));
    }

    /// <summary>Tests an arithmetic region of unknown data length: its end marker and row count are found.</summary>
    [Fact]
    public void Jbig2Codec_Decode_UnknownDataLengthArithmetic_UsesTheRowCount()
    {
        // Arrange: the header declares 20 rows, but only 14 are coded and the row count says so
        var pixels = Bitmap("structured", 33, 14);
        var region = Jbig2TestEncoder.GenericRegion(pixels, 33, 14, new Jbig2TestEncoder.RegionOptions(Template: 1), unknownLength: true);
        region[7] = 20;
        byte[] stream =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(33, 20)),
            .. Jbig2TestEncoder.Segment(1, 38, region, unknownLength: true),
            .. Jbig2TestEncoder.Segment(2, 49, []),
        ];
        var expected = new byte[33 * 20];
        Array.Copy(pixels, expected, pixels.Length);

        // Act
        var image = Jbig2Codec.Decode(stream);

        // Assert
        Assert.Equal(expected, Pixels(image));
    }

    /// <summary>Tests an MMR region of unknown data length.</summary>
    [Fact]
    public void Jbig2Codec_Decode_UnknownDataLengthMmr_UsesTheRowCount()
    {
        // Arrange
        var pixels = Bitmap("random", 40, 11);
        byte[] stream =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(40, 11)),
            .. Jbig2TestEncoder.Segment(1, 39, Jbig2TestEncoder.GenericRegion(pixels, 40, 11, new Jbig2TestEncoder.RegionOptions(Mmr: true), unknownLength: true), unknownLength: true),
        ];

        // Act
        var image = Jbig2Codec.Decode(stream);

        // Assert
        Assert.Equal(pixels, Pixels(image));
    }

    /// <summary>Tests that segments that do not change the page are skipped, and that the end of file stops the decoding.</summary>
    [Fact]
    public void Jbig2Codec_Decode_SkippableSegments_AreSkipped()
    {
        // Arrange: profiles, an extension (comment) and the end of file around a region, and garbage after the end of file
        var pixels = Bitmap("structured", 16, 8);
        byte[] stream =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(16, 8)),
            .. Jbig2TestEncoder.Segment(1, 52, [1, 2, 3, 4]),
            .. Jbig2TestEncoder.Segment(2, 62, [0x20, 0, 0, 0, 65, 66]),
            .. Jbig2TestEncoder.Segment(3, 38, Jbig2TestEncoder.GenericRegion(pixels, 16, 8, new Jbig2TestEncoder.RegionOptions())),
            .. Jbig2TestEncoder.Segment(4, 49, []),
            .. Jbig2TestEncoder.Segment(5, 51, []),
            0xFF, 0xFF,
        ];

        // Act
        var image = Jbig2Codec.Decode(stream);

        // Assert
        Assert.Equal(pixels, Pixels(image));
    }

    /// <summary>Tests the segment header forms: large segment numbers, long page association and long referred-to lists.</summary>
    [Fact]
    public void Jbig2Codec_Decode_SegmentHeaderForms_AreParsed()
    {
        // Arrange: extension segments (which may refer to earlier segments) with a long-form list of six references and a
        // number above 65536 (four-byte references) and a four-byte page association, one with two-byte references
        // (number above 256) and one with one-byte references, then a region
        var a = Bitmap("structured", 16, 8);
        byte[] comment = [0x20, 0, 0, 0, 65];
        byte[] stream =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(16, 8)),
            .. Jbig2TestEncoder.Segment(1, 62, comment),
            .. Jbig2TestEncoder.Segment(2, 62, comment),
            .. Jbig2TestEncoder.Segment(3, 62, comment),
            .. Jbig2TestEncoder.Segment(4, 62, comment),
            .. Jbig2TestEncoder.Segment(5, 62, comment),
            .. Jbig2TestEncoder.Segment(70000, 62, comment, page: 300, referred: [0, 1, 2, 3, 4, 5]),
            .. Jbig2TestEncoder.Segment(300, 62, comment, referred: [1, 2]),
            .. Jbig2TestEncoder.Segment(200, 62, comment, referred: [1, 2, 3]),
            .. Jbig2TestEncoder.Segment(6, 38, Jbig2TestEncoder.GenericRegion(a, 16, 8, new Jbig2TestEncoder.RegionOptions())),
        ];

        // Act
        var image = Jbig2Codec.Decode(stream);

        // Assert
        Assert.Equal(a, Pixels(image));
    }

    /// <summary>Tests that the page's default combination operator applies when the page information does not allow an override.</summary>
    [Theory]
    [InlineData(0, 4)]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(3, 4)]
    public void Jbig2Codec_Decode_PageDefaultOperator_AppliesWithoutOverride(int pageOperator, int regionOperator)
    {
        // Arrange: a black-default page whose information says operator pageOperator and no override; the region asks for another
        var region = Bitmap("random", 24, 10);
        var page = Jbig2TestEncoder.PageInformation(24, 10, defaultBlack: true, defaultOperator: pageOperator, overrideAllowed: false);
        byte[] withoutOverride =
        [
            .. Jbig2TestEncoder.Segment(0, 48, page),
            .. Jbig2TestEncoder.Segment(1, 38, Jbig2TestEncoder.GenericRegion(region, 24, 10, new Jbig2TestEncoder.RegionOptions(Operator: regionOperator))),
        ];
        byte[] withOverride =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(24, 10, defaultBlack: true, defaultOperator: pageOperator, overrideAllowed: true)),
            .. Jbig2TestEncoder.Segment(1, 38, Jbig2TestEncoder.GenericRegion(region, 24, 10, new Jbig2TestEncoder.RegionOptions(Operator: regionOperator))),
        ];

        // Act
        var page1 = Pixels(Jbig2Codec.Decode(withoutOverride));
        var page2 = Pixels(Jbig2Codec.Decode(withOverride));

        // Assert: the pixel formula of each operator on a black page
        Assert.Equal(region.Select(s => Combine(1, s, pageOperator)).ToArray(), page1);
        Assert.Equal(region.Select(s => Combine(1, s, regionOperator)).ToArray(), page2);
    }

    /// <summary>Combines one destination and one source pixel with a combination operator.</summary>
    private static byte Combine(int destination, int source, int combinationOperator) => (byte)(combinationOperator switch
    {
        0 => destination | source,
        1 => destination & source,
        2 => destination ^ source,
        3 => 1 ^ destination ^ source,
        _ => source,
    });

    /// <summary>Tests an unknown-length arithmetic region whose adaptive pixel bytes are the end marker 0xFF 0xAC.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Jbig2Codec_Decode_UnknownLengthWithMarkerInTemplatePixels_ScansAfterThem(int template)
    {
        // Arrange: the first adaptive pixel is (-1, -84): the bytes 0xFF 0xAC, right after the generic region flags
        var pixels = Bitmap("text", 40, 12);
        (int X, int Y)[] adaptive = template == 0 ? [(-1, -84), (-3, -1), (2, -2), (-2, -2)] : [(-1, -84)];
        var region = Jbig2TestEncoder.GenericRegion(pixels, 40, 12, new Jbig2TestEncoder.RegionOptions(Template: template, Adaptive: adaptive), unknownLength: true);
        byte[] stream =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(40, 12)),
            .. Jbig2TestEncoder.Segment(1, 38, region, unknownLength: true),
            .. Jbig2TestEncoder.Segment(2, 49, []),
        ];

        // Act
        var image = Jbig2Codec.Decode(stream);

        // Assert
        Assert.Equal(pixels, Pixels(image));
    }

    // ------------------------------------------------------------------------------------------
    // The result type
    // ------------------------------------------------------------------------------------------

    /// <summary>Tests the accessors of the result: size, stride, rows and pixels.</summary>
    [Fact]
    public void Jbig2Image_Accessors_ReportTheDecodedPage()
    {
        // Arrange: a 10 x 3 image with a single black pixel at (9, 2)
        var pixels = new byte[30];
        pixels[(2 * 10) + 9] = 1;
        var image = Jbig2Codec.Decode(OnePage(pixels, 10, 3, new Jbig2TestEncoder.RegionOptions(Mmr: true)));

        // Act / Assert
        Assert.Equal(10, image.Width);
        Assert.Equal(3, image.Height);
        Assert.Equal(2, image.Stride);
        Assert.Equal(6, image.Bits.Length);
        Assert.Equal([0x00, 0x40], image.GetRow(2).ToArray());
        Assert.True(image.IsBlack(9, 2));
        Assert.False(image.IsBlack(8, 2));
    }

    /// <summary>Tests that out-of-range accessors throw.</summary>
    [Fact]
    public void Jbig2Image_Accessors_OutOfRange_Throw()
    {
        // Arrange
        var image = Jbig2Codec.Decode(OnePage(new byte[12], 4, 3, new Jbig2TestEncoder.RegionOptions(Mmr: true)));

        // Act / Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => image.GetRow(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => image.GetRow(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => image.IsBlack(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => image.IsBlack(4, 0));
    }

    /// <summary>Tests that null arguments are rejected.</summary>
    [Fact]
    public void Jbig2Codec_Decode_NullArguments_Throw()
    {
        // Arrange / Act / Assert
        Assert.Throws<ArgumentNullException>(() => Jbig2Codec.Decode(null!));
        Assert.Throws<ArgumentNullException>(() => Jbig2Codec.Decode([], null, null!));
    }

    /// <summary>Tests that the shared MQ decoder recovers a stream the independent test encoder wrote, through every context count.</summary>
    [Fact]
    public void MqArithmeticDecoder_FillBytes_TerminatedStream_StayWithinTheLookAhead()
    {
        // Arrange: many streams of different lengths and skew, each flushed as the standard says
        var random = new Random(11);
        var worst = 0L;
        for (var length = 1; length < 400; length += 7)
        {
            var bits = new int[length];
            var encoder = new Jpeg2000TestEncoder.MqEncoder(4);
            encoder.ResetContexts(false);
            encoder.Start();
            for (var i = 0; i < length; i++)
            {
                bits[i] = random.Next(8) == 0 ? 1 : 0;
                encoder.Encode(bits[i], i & 3);
            }

            var coded = encoder.Flush();
            byte[] terminated = [.. coded, 0xFF, 0xAC];

            // Act
            var decoder = new MqArithmeticDecoder(4);
            decoder.ResetContexts();
            decoder.Init(terminated, 0, terminated.Length, 4);
            var decoded = Enumerable.Range(0, length).Select(i => decoder.DecodeBit(i & 3)).ToArray();
            worst = Math.Max(worst, decoder.FillBytes);

            // Assert
            Assert.Equal(bits, decoded);
        }

        Assert.InRange(worst, 0, 4);
    }

    /// <summary>Tests the fill bound: with the default (unbounded) bound decoding past the data is the standard fill, with a bound it fails.</summary>
    [Fact]
    public void MqArithmeticDecoder_Init_FillBound_FailsOnlyWhenSet()
    {
        // Arrange: three bytes of data decoded far beyond their end
        byte[] data = [0x12, 0x34, 0x56];
        var unbounded = new MqArithmeticDecoder(1);
        unbounded.Init(data, 0, data.Length);
        var bounded = new MqArithmeticDecoder(1);
        bounded.Init(data, 0, data.Length, 3);

        // Act
        for (var i = 0; i < 20000; i++)
        {
            unbounded.DecodeBit(0);
        }

        // Assert: the JPEG 2000 behavior (fill without limit) is kept, and the bound raises the documented exception
        Assert.True(unbounded.FillBytes > 3);
        Assert.Throws<InvalidDataException>(() =>
        {
            for (var i = 0; i < 20000; i++)
            {
                bounded.DecodeBit(0);
            }
        });
    }

    /// <summary>Tests that the shared MQ decoder recovers a stream the independent test encoder wrote, through every context count.</summary>
    [Fact]
    public void MqArithmeticDecoder_DecodeBit_ManyContexts_RecoversTheEncodedBits()
    {
        // Arrange: 5000 bits over 300 contexts
        var random = new Random(5);
        var contexts = new int[5000];
        var bits = new int[5000];
        var encoder = new Jpeg2000TestEncoder.MqEncoder(300);
        encoder.ResetContexts(false);
        encoder.Start();
        for (var i = 0; i < bits.Length; i++)
        {
            contexts[i] = random.Next(300);
            bits[i] = random.Next(10) < contexts[i] % 10 ? 1 : 0;
            encoder.Encode(bits[i], contexts[i]);
        }

        var coded = encoder.Flush();

        // Act
        var decoder = new MqArithmeticDecoder(300);
        decoder.ResetContexts();
        decoder.Init(coded, 0, coded.Length);
        var decoded = contexts.Select(decoder.DecodeBit).ToArray();

        // Assert
        Assert.Equal(300, decoder.ContextCount);
        Assert.Equal(bits, decoded);
    }
}
