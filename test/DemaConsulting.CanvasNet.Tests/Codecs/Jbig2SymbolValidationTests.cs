using DemaConsulting.CanvasNet.Codecs;
using static DemaConsulting.CanvasNet.Tests.Codecs.Jbig2TextTestEncoder;

namespace DemaConsulting.CanvasNet.Tests.Codecs;

/// <summary>
///     Fail-closed tests of the symbol dictionary, text region, code table and refinement region decoding: every structural
///     field the decoder reads is checked, malformed data is rejected with <see cref="InvalidDataException"/> and a specific
///     message, and every resource limit raises its own deterministic error before the memory or work it guards is spent.
/// </summary>
public class Jbig2SymbolValidationTests
{
    /// <summary>The page size of the streams.</summary>
    private const int Size = 120;

    /// <summary>The four glyphs of the baseline dictionary: three of height 8 (one class) and one of height 11.</summary>
    private static readonly List<Bmp> Glyphs = Jbig2TextVectors.Glyphs(4);

    /// <summary>The data of a symbol dictionary of the glyphs (template 2: one adaptive pixel, so the counts are at bytes 4 and 8).</summary>
    private static byte[] DictionaryData(DictionaryOptions? options = null) => SymbolDictionary(options ?? new DictionaryOptions(Template: 2), [], Glyphs).Data;

    /// <summary>The data of a text region that draws four instances of the glyphs.</summary>
    private static byte[] TextData(TextOptions? options = null, IReadOnlyList<Bmp>? symbols = null)
    {
        options ??= new TextOptions();
        symbols ??= Glyphs;
        var strips = Jbig2TextVectors.Layout(symbols, options, 1, 4, 1, out _);
        return TextRegion(Size, Size, 0, 0, 0, options, symbols, strips);
    }

    /// <summary>Builds a stream: the page, a dictionary (segment 1), a text region (segment 2) and the end of the page.</summary>
    private static byte[] Stream(byte[] dictionary, byte[] text, uint[]? dictionaryReferred = null, uint[]? textReferred = null, uint textPage = 1, uint dictionaryPage = 1) =>
    [
        .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(Size, Size)),
        .. Jbig2TestEncoder.Segment(1, 0, dictionary, page: dictionaryPage, referred: dictionaryReferred),
        .. Jbig2TestEncoder.Segment(2, 6, text, page: textPage, referred: textReferred ?? [1]),
        .. Jbig2TestEncoder.Segment(3, 49, []),
    ];

    /// <summary>Decodes and returns the exception of the given type.</summary>
    private static T Fails<T>(byte[] data, byte[]? globals = null, Jbig2DecoderLimits? limits = null)
        where T : Exception => Assert.Throws<T>(() => Jbig2Codec.Decode(data, globals, limits ?? Jbig2DecoderLimits.Default));

    /// <summary>Asserts that decoding fails as malformed data with a message that has the given part.</summary>
    private static void AssertMalformed(byte[] data, string message, Jbig2DecoderLimits? limits = null, byte[]? globals = null)
    {
        var ex = Fails<InvalidDataException>(data, globals, limits);
        Assert.StartsWith("Invalid JBIG2 data: ", ex.Message, StringComparison.Ordinal);
        Assert.Contains(message, ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Writes a big-endian 32-bit value into a copy of an array.</summary>
    private static byte[] With(byte[] data, int offset, uint value)
    {
        var copy = (byte[])data.Clone();
        copy[offset] = (byte)(value >> 24);
        copy[offset + 1] = (byte)(value >> 16);
        copy[offset + 2] = (byte)(value >> 8);
        copy[offset + 3] = (byte)value;
        return copy;
    }

    /// <summary>Tests that the baseline stream decodes (so the failures below are caused by their one change).</summary>
    [Fact]
    public void Jbig2Codec_Decode_BaselineSymbolStream_Decodes()
    {
        // Act
        var image = Jbig2Codec.Decode(Stream(DictionaryData(), TextData()));

        // Assert
        Assert.Equal((Size, Size), (image.Width, image.Height));
        Assert.Contains((byte)1, Jbig2CodecTests.Pixels(image));
    }

    /// <summary>Tests the fields of a symbol dictionary header and its references.</summary>
    [Theory]
    [InlineData("short", "only 1 data bytes")]
    [InlineData("reserved flags", "reserved flag bit")]
    [InlineData("exports more than exist", "exports 100 symbols of only 4")]
    [InlineData("too few declared", "defines more symbols than the 2")]
    [InlineData("export count too small", "exports more symbols than the 3")]
    [InlineData("adaptive pixel not decoded", "not yet decoded")]
    [InlineData("truncated counts", "truncated in its symbol counts")]
    [InlineData("context used, none kept", "which kept none")]
    [InlineData("refers to the page", "neither a symbol dictionary nor a code table")]
    [InlineData("refers to itself", "does not precede it")]
    [InlineData("huffman context", "codes no bitmaps arithmetically")]
    [InlineData("undefined table", "undefined Huffman table")]
    [InlineData("missing table", "does not refer to enough code tables")]
    public void Jbig2Codec_Decode_BadSymbolDictionary_IsRejected(string scenario, string message)
    {
        // Arrange: the counts of a template 2 dictionary are the exported count at byte 4 and the new count at byte 8
        var dictionary = DictionaryData();
        var huffman = SymbolDictionary(new DictionaryOptions(Huffman: true), [], Glyphs).Data;
        uint[]? referred = null;
        switch (scenario)
        {
            case "short":
                dictionary = [0];
                break;
            case "reserved flags":
                dictionary[0] |= 0x20;
                break;
            case "exports more than exist":
                dictionary = With(dictionary, 4, 100);
                break;
            case "too few declared":
                dictionary = With(With(dictionary, 4, 2), 8, 2);
                break;
            case "export count too small":
                dictionary = With(dictionary, 4, 3);
                break;
            case "adaptive pixel not decoded":
                dictionary[2] = 0;
                dictionary[3] = 0;
                break;
            case "truncated counts":
                dictionary = dictionary[..10];
                break;
            case "context used, none kept":
                dictionary[0] |= 0x01;
                break;
            case "refers to the page":
                referred = [0];
                break;
            case "refers to itself":
                referred = [1];
                break;
            case "huffman context":
                dictionary = huffman;
                dictionary[0] |= 0x01;
                break;
            case "undefined table":
                dictionary = huffman;
                dictionary[1] |= 0x08;
                break;
            default:
                dictionary = huffman;
                dictionary[1] |= 0x0C;
                break;
        }

        // Act / Assert
        AssertMalformed(Stream(dictionary, TextData(), referred), message);
    }

    /// <summary>Tests that cut-short coded data of a dictionary (arithmetic or Huffman) is rejected, never decoded to noise or read past the segment.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Jbig2Codec_Decode_TruncatedSymbolDictionaryData_IsRejected(bool huffman)
    {
        // Arrange: keep the header and only a few bytes of the coded data
        var dictionary = SymbolDictionary(new DictionaryOptions(Huffman: huffman, Template: 2), [], Glyphs).Data;
        var cut = dictionary[..(huffman ? 16 : 17)];

        // Act
        var ex = Fails<InvalidDataException>(Stream(cut, TextData()));

        // Assert
        Assert.StartsWith("Invalid JBIG2 data: ", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Tests the fields of a text region header, its references and its association with the page.</summary>
    [Theory]
    [InlineData("short", "only 5 data bytes")]
    [InlineData("truncated count", "truncated in its instance count")]
    [InlineData("too few declared", "more symbol instances than the 3")]
    [InlineData("no symbols", "draws symbol")]
    [InlineData("refers to the page", "neither a symbol dictionary nor a code table")]
    [InlineData("other page", "belongs to page 1, not to page 2")]
    [InlineData("huffman reserved", "reserved Huffman flag bit")]
    [InlineData("huffman missing table", "does not refer to enough code tables")]
    [InlineData("huffman undefined table", "undefined Huffman table")]
    [InlineData("huffman truncated", "ends before")]
    public void Jbig2Codec_Decode_BadTextRegion_IsRejected(string scenario, string message)
    {
        // Arrange: the instance count of a plain text region is at byte 19; the Huffman flags follow the flags at byte 19
        var text = TextData();
        var huffmanOptions = new TextOptions(Huffman: true, InitialT: 1);
        var huffman = TextData(huffmanOptions);
        uint[]? textReferred = null;
        uint page = 1;
        switch (scenario)
        {
            case "short":
                text = text[..5];
                break;
            case "truncated count":
                text = text[..21];
                break;
            case "too few declared":
                text = With(text, 19, 3);
                break;
            case "no symbols":
                textReferred = [];
                break;
            case "refers to the page":
                textReferred = [0];
                break;
            case "other page":
                page = 2;
                break;
            case "huffman reserved":
                text = huffman;
                text[19] |= 0x80;
                break;
            case "huffman missing table":
                text = huffman;
                text[20] |= 0x03;
                break;
            case "huffman undefined table":
                text = huffman;
                text[20] = 0x02;
                break;
            default:
                text = huffman[..40];
                break;
        }

        // Act / Assert
        AssertMalformed(Stream(DictionaryData(), text, textReferred: textReferred, textPage: page), message);
    }

    /// <summary>Tests that a text region before the page information, and a refinement region before it, are rejected.</summary>
    [Theory]
    [InlineData(6, "text region segment 1 comes before the page information")]
    [InlineData(42, "generic refinement region segment 1 comes before the page information")]
    public void Jbig2Codec_Decode_RegionBeforeThePage_IsRejected(int type, string message)
    {
        // Arrange
        var stream = Jbig2TestEncoder.Segment(1, type, TextData());

        // Act / Assert
        AssertMalformed(stream, message);
    }

    /// <summary>Builds a page with an intermediate generic region (segment 1) and a refinement region (segment 2) of it.</summary>
    private static byte[] RefinementStream(Func<byte[], byte[]> change, uint[]? referred = null, int type = 42, int firstType = 36)
    {
        var reference = Bmp.Of("structured", 40, 30);
        var target = Jbig2TextVectors.Refine(reference, 0, 0, 5);
        var region = RefinementRegion(target, reference, 0, 0, 4, 0, false, null);
        return
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(40, 30)),
            .. Jbig2TestEncoder.Segment(1, firstType, Jbig2TestEncoder.GenericRegion(reference.P, 40, 30, new Jbig2TestEncoder.RegionOptions())),
            .. Jbig2TestEncoder.Segment(2, type, change(region), referred: referred ?? [1]),
            .. Jbig2TestEncoder.Segment(3, 49, []),
        ];
    }

    /// <summary>Tests that the baseline refinement stream decodes.</summary>
    [Fact]
    public void Jbig2Codec_Decode_BaselineRefinementStream_Decodes()
    {
        // Act
        var image = Jbig2Codec.Decode(RefinementStream(r => r));

        // Assert
        Assert.Equal((40, 30), (image.Width, image.Height));
    }

    /// <summary>Tests the fields of a refinement region and what it refers to.</summary>
    [Theory]
    [InlineData("reserved flag", "reserved flag bit")]
    [InlineData("pixel not decoded", "not yet decoded")]
    [InlineData("truncated pixels", "truncated in its refinement template pixels")]
    [InlineData("short", "has only 10 data bytes")]
    [InlineData("size differs", "but the region it refines is 40 x 30")]
    [InlineData("two references", "refers to 2 segments")]
    [InlineData("not a region", "which is not an intermediate region")]
    [InlineData("cut data", "ends before all of its pixels")]
    public void Jbig2Codec_Decode_BadRefinementRegion_IsRejected(string scenario, string message)
    {
        // Arrange: the flags are at byte 17 and the adaptive pixels at bytes 18 to 21
        uint[]? referred = null;
        Func<byte[], byte[]> change = r => r;
        switch (scenario)
        {
            case "reserved flag":
                change = r => { r[17] |= 0x04; return r; };
                break;
            case "pixel not decoded":
                change = r => { r[18] = 1; r[19] = 0; return r; };
                break;
            case "truncated pixels":
                change = r => r[..20];
                break;
            case "short":
                change = r => r[..10];
                break;
            case "size differs":
                change = r => With(r, 4, 29);
                break;
            case "two references":
                referred = [1, 1];
                break;
            case "not a region":
                referred = [0];
                break;
            default:
                change = r => r[..23];
                break;
        }

        // Act / Assert
        AssertMalformed(RefinementStream(change, referred), message);
    }

    /// <summary>Tests that a refinement region cannot refine a region of another kind of segment (a code table, a dictionary).</summary>
    [Fact]
    public void Jbig2Codec_Decode_RefinementOfADictionary_IsRejected()
    {
        // Arrange: segment 1 is a symbol dictionary, which is not a region
        var reference = Bmp.Of("structured", 40, 30);
        var region = RefinementRegion(reference, reference, 0, 0, 4, 0, false, null);
        byte[] stream =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(40, 30)),
            .. Jbig2TestEncoder.Segment(1, 0, DictionaryData()),
            .. Jbig2TestEncoder.Segment(2, 42, region, referred: [1]),
        ];

        // Act / Assert
        AssertMalformed(stream, "which is not an intermediate region");
    }

    /// <summary>Tests that segments that cannot refer to anything are rejected when they do (a generic region, a code table, a page information).</summary>
    [Theory]
    [InlineData(38)]
    [InlineData(36)]
    [InlineData(53)]
    public void Jbig2Codec_Decode_SegmentThatMayNotRefer_IsRejected(int type)
    {
        // Arrange
        byte[] stream =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(40, 30)),
            .. Jbig2TestEncoder.Segment(1, type, [0, 0, 0, 0], referred: [0]),
        ];

        // Act / Assert
        AssertMalformed(stream, "cannot do");
    }

    /// <summary>
    ///     Tests that an intermediate refinement region (type 40) must refine one intermediate region: the page bitmap is
    ///     no admissible reference for it, while an immediate refinement region may refine the page.
    /// </summary>
    [Fact]
    public void Jbig2Codec_Decode_IntermediateRefinementWithoutReference_IsRejected()
    {
        // Arrange: a refinement of the blank page; the same region data is valid as an immediate region (type 42)
        var blank = new Bmp(40, 30, new byte[40 * 30]);
        var region = RefinementRegion(Jbig2TextVectors.Refine(Bmp.Of("structured", 40, 30), 0, 0, 5), blank, 0, 0, 4, 0, false, null);
        byte[] Build(int type) =>
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(40, 30)),
            .. Jbig2TestEncoder.Segment(1, type, region),
        ];

        // Act / Assert
        AssertMalformed(Build(40), "must refine exactly one intermediate region");
        var image = Jbig2Codec.Decode(Build(42));
        Assert.Equal((40, 30), (image.Width, image.Height));
    }

    /// <summary>Tests that a refinement region cannot refine an immediate region (it is on the page already): only intermediate regions are references.</summary>
    [Theory]
    [InlineData(38)]
    [InlineData(39)]
    public void Jbig2Codec_Decode_RefinementOfAnImmediateRegion_IsRejected(int firstType)
    {
        // Act / Assert
        AssertMalformed(RefinementStream(r => r, firstType: firstType), $"(type {firstType}), which is not an intermediate region");
    }

    /// <summary>Tests that a text region cannot use a symbol dictionary that belongs to another page, while the global ones (page 0) are fine.</summary>
    [Theory]
    [InlineData(2u, false)]
    [InlineData(0u, true)]
    [InlineData(1u, true)]
    public void Jbig2Codec_Decode_DictionaryOfAnotherPage_IsRejected(uint dictionaryPage, bool accepted)
    {
        // Arrange
        var stream = Stream(DictionaryData(), TextData(), dictionaryPage: dictionaryPage);

        // Act / Assert
        if (accepted)
        {
            Assert.NotNull(Jbig2Codec.Decode(stream));
        }
        else
        {
            AssertMalformed(stream, "belongs to page 2, not to page 1 or to the global segments");
        }
    }

    /// <summary>Tests that a symbol dictionary cannot refer to a text region or another segment that is no dictionary or table.</summary>
    [Fact]
    public void Jbig2Codec_Decode_DictionaryReferringToARegion_IsRejected()
    {
        // Arrange: segment 2 is a text region, segment 3 a dictionary that refers to it
        byte[] stream =
        [
            .. Stream(DictionaryData(), TextData()),
            .. Jbig2TestEncoder.Segment(4, 0, DictionaryData(), referred: [2]),
        ];

        // Act / Assert
        AssertMalformed(stream, "segment 4 (type 0) refers to segment 2 (type 6), which is neither a symbol dictionary nor a code table");
    }

    /// <summary>Tests that a generic region placed far outside the page (an unsigned coordinate near 2^32) is clipped, not mistaken for a position inside.</summary>
    [Fact]
    public void Jbig2Codec_Decode_RegionFarOutsideThePage_IsClipped()
    {
        // Arrange: a region at x = 4294967295 on a 24 x 12 page
        var pixels = Jbig2CodecTests.Bitmap("black", 10, 5);
        var region = Jbig2TestEncoder.GenericRegion(pixels, 10, 5, new Jbig2TestEncoder.RegionOptions(X: 0xFFFFFFFF, Y: 0xFFFFFFF0));
        byte[] stream =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(24, 12)),
            .. Jbig2TestEncoder.Segment(1, 38, region),
        ];

        // Act
        var image = Jbig2Codec.Decode(stream);

        // Assert: nothing was drawn
        Assert.All(Jbig2CodecTests.Pixels(image), p => Assert.Equal(0, p));
    }

    /// <summary>Tests that instances placed far outside the region by the 32-bit ranges of the Huffman tables (and the arithmetic integers) are clipped.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Jbig2Codec_Decode_InstancesFarOutsideTheRegion_AreClipped(bool huffman)
    {
        // Arrange: strips whose S and T are billions away (within the 32-bit ranges of the numbers), and an instance inside
        var options = new TextOptions(Huffman: huffman, InitialT: huffman ? 1 : 0);
        List<Strip> strips =
        [
            new(16, [new Instance(0, 2_000_000_000), new Instance(1, -2_000_000_000), new Instance(2, 5)]),
            new(3_000_000_016, [new Instance(3, 7)]),
            new(3_000_000_032, [new Instance(1, 9)]),
        ];
        var dictionary = SymbolDictionary(new DictionaryOptions(Huffman: huffman, DwSel: huffman ? 1 : 0), [], Glyphs).Data;
        var text = TextRegion(Size, Size, 0, 0, 0, options, Glyphs, strips);
        var expected = Jbig2TextVectors.OnPage(Size, Size, false, RenderText(Size, Size, options, Glyphs, strips), 0, 0, 0);

        // Act
        var image = Jbig2Codec.Decode(Stream(dictionary, text));

        // Assert
        Assert.Equal(expected.P, Jbig2CodecTests.Pixels(image));
    }

    /// <summary>Tests that symbols of no width or no height are legal: they are coded and placed, and draw nothing.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Jbig2Codec_Decode_ZeroSizeSymbols_DrawNothing(bool huffman)
    {
        // Arrange: a dictionary of a symbol of width 0 and two normal symbols (one class of two, one of one); instances of all of them
        List<Bmp> symbols = [new Bmp(0, 5, []), new Bmp(6, 5, Jbig2CodecTests.Bitmap("text", 6, 5)), new Bmp(4, 9, Jbig2CodecTests.Bitmap("random", 4, 9))];
        var options = new TextOptions(Huffman: huffman, InitialT: huffman ? 1 : 0);
        List<Strip> strips = [new(16, [new Instance(0, 4), new Instance(1, 12), new Instance(2, 25)])];
        var dictionary = SymbolDictionary(new DictionaryOptions(Huffman: huffman, DwSel: huffman ? 1 : 0), [], symbols).Data;
        var text = TextRegion(Size, Size, 0, 0, 0, options, symbols, strips);
        var expected = Jbig2TextVectors.OnPage(Size, Size, false, RenderText(Size, Size, options, symbols, strips), 0, 0, 0);

        // Act
        var image = Jbig2Codec.Decode(Stream(dictionary, text));

        // Assert
        Assert.Equal(expected.P, Jbig2CodecTests.Pixels(image));
    }

    /// <summary>Tests that each new limit raises its own error naming the limit, before the memory or work it guards is spent.</summary>
    [Theory]
    [InlineData("symbols of a dictionary", "the limit is 3")]
    [InlineData("symbols of a text region", "refers to more than the limit of 4 symbols")]
    [InlineData("symbol pixels", "symbols to decode total more than the limit of 10 pixels")]
    [InlineData("text instances", "the limit is 3")]
    [InlineData("symbol height", "height class of 11 rows; the limit is 10")]
    [InlineData("symbol width", "symbol 7 pixels wide; the limit is 6")]
    [InlineData("region work", "total more than the limit of")]
    [InlineData("table lines", "more than the limit of 8 lines")]
    public void Jbig2Codec_Decode_SymbolLimits_RaiseTheirOwnErrors(string scenario, string message)
    {
        // Arrange: the default stream with one limit lowered below what it needs
        var stream = Stream(DictionaryData(), TextData());
        var limits = Jbig2DecoderLimits.Default;
        switch (scenario)
        {
            case "symbols of a dictionary":
                limits = limits with { MaxSymbols = 3 };
                break;
            case "symbols of a text region":
                // Two dictionaries of three symbols (within the limit) that a text region draws from together
                stream =
                [
                    .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(Size, Size)),
                    .. Jbig2TestEncoder.Segment(1, 0, SymbolDictionary(new DictionaryOptions(Template: 2), [], Glyphs.Take(3).ToList()).Data),
                    .. Jbig2TestEncoder.Segment(2, 0, SymbolDictionary(new DictionaryOptions(Template: 2), [], Glyphs.Take(3).ToList()).Data),
                    .. Jbig2TestEncoder.Segment(3, 6, TextData(symbols: Glyphs.Take(3).Concat(Glyphs.Take(3)).ToList()), referred: [1, 2]),
                ];
                limits = limits with { MaxSymbols = 4 };
                break;
            case "symbol pixels":
                limits = limits with { MaxSymbolPixels = 10 };
                break;
            case "text instances":
                limits = limits with { MaxTextInstances = 3 };
                break;
            case "symbol height":
                // A page of 8 x 8 so that the page itself is within the lowered limit; the glyph of height 11 is not
                stream = SmallStream(8, 8);
                limits = limits with { MaxHeight = 10 };
                break;
            case "symbol width":
                stream = SmallStream(6, 8);
                limits = limits with { MaxWidth = 6 };
                break;
            case "region work":
                limits = limits with { MaxRegionPixels = (Size * Size) + 50 };
                break;
            default:
                stream = [.. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(Size, Size)), .. Jbig2TestEncoder.Segment(1, 53, [0x00, 0, 0, 0, 0, 0, 0, 0x03, 0xE8, .. new byte[400]])];
                limits = limits with { MaxHuffmanTableLines = 8 };
                break;
        }

        // Act / Assert
        AssertMalformed(stream, message, limits);
    }

    /// <summary>Builds a stream of a small page whose text region is the size of the page (the instances are mostly clipped).</summary>
    private static byte[] SmallStream(int width, int height)
    {
        var options = new TextOptions();
        var strips = Jbig2TextVectors.Layout(Glyphs, options, 1, 4, 1, out _);
        return
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation((uint)width, (uint)height)),
            .. Jbig2TestEncoder.Segment(1, 0, DictionaryData()),
            .. Jbig2TestEncoder.Segment(2, 6, TextRegion(width, height, 0, 0, 0, options, Glyphs, strips), referred: [1]),
            .. Jbig2TestEncoder.Segment(3, 49, []),
        ];
    }

    /// <summary>Tests that more dictionaries keeping their coding contexts than the decoder retains are rejected.</summary>
    [Fact]
    public void Jbig2Codec_Decode_TooManyRetainedContextSets_IsRejected()
    {
        // Arrange: 257 dictionaries of one symbol, each asking to keep its contexts
        var data = new List<byte>(Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(8, 8)));
        var symbols = new List<Bmp> { Glyphs[0] };
        for (uint i = 1; i <= 257; i++)
        {
            data.AddRange(Jbig2TestEncoder.Segment(i, 0, SymbolDictionary(new DictionaryOptions(Template: 2, ContextRetained: true), [], symbols).Data, page: 0));
        }

        // Act / Assert
        AssertMalformed([.. data], "more than 256 symbol dictionaries keep");
    }

    /// <summary>Tests that the new limits are validated like the others.</summary>
    [Theory]
    [InlineData("MaxSymbols", 0)]
    [InlineData("MaxSymbols", 1 << 25)]
    [InlineData("MaxSymbolPixels", 0)]
    [InlineData("MaxTextInstances", 0)]
    [InlineData("MaxHuffmanTableLines", -1)]
    [InlineData("MaxHuffmanTableLines", 1 << 25)]
    [InlineData("MaxRetainedTableLines", 0)]
    [InlineData("MaxRetainedSymbols", -1)]
    public void Jbig2Codec_Decode_InvalidSymbolLimits_AreRejectedUpFront(string name, int value)
    {
        // Arrange
        var limits = name switch
        {
            "MaxSymbols" => Jbig2DecoderLimits.Default with { MaxSymbols = value },
            "MaxSymbolPixels" => Jbig2DecoderLimits.Default with { MaxSymbolPixels = value },
            "MaxTextInstances" => Jbig2DecoderLimits.Default with { MaxTextInstances = value },
            "MaxRetainedTableLines" => Jbig2DecoderLimits.Default with { MaxRetainedTableLines = value },
            "MaxRetainedSymbols" => Jbig2DecoderLimits.Default with { MaxRetainedSymbols = value },
            _ => Jbig2DecoderLimits.Default with { MaxHuffmanTableLines = value },
        };

        // Act
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => Jbig2Codec.Decode(Stream(DictionaryData(), TextData()), null, limits));

        // Assert
        Assert.Equal(name, ex.ParamName);
    }

    /// <summary>
    ///     Tests that the user-defined tables of a stream are charged together, before each is parsed: every table of the
    ///     stream is kept, so many small tables reach the budget, and the table that would exceed it fails with the limit
    ///     error even when its own data is not valid.
    /// </summary>
    [Fact]
    public void Jbig2Codec_Decode_ManyCodeTables_ReachTheCumulativeBudget()
    {
        // Arrange: the hand-derived table of 11 bytes (flags 0x02: 3 bits a line), charged 8 lines each: (11 - 9) * 8 / 3 + 3
        byte[] table = [0x02, 0, 0, 0, 0, 0, 0, 0, 4, 0x77, 0xC0];
        byte[] invalid = [0x82, 0, 0, 0, 0, 0, 0, 0, 4, 0x77, 0xC0];
        var limits = Jbig2DecoderLimits.Default with { MaxRetainedTableLines = 20 };
        byte[] Build(params byte[][] tables) =>
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(8, 8)),
            .. tables.SelectMany((data, i) => Jbig2TestEncoder.Segment((uint)i + 1, 53, data)),
        ];

        // Act / Assert: two tables are within 20 lines, the third is over (and is rejected for that before its flags are read)
        Assert.NotNull(Jbig2Codec.Decode(Build(table, table), null, limits));
        AssertMalformed(Build(table, table, table), "brings the lines of the code tables over the limit of 20", limits);
        AssertMalformed(Build(table, table, invalid), "brings the lines of the code tables over the limit of 20", limits);
        Assert.Contains("reserved flag", Fails<InvalidDataException>(Build(invalid)).Message, StringComparison.Ordinal);
    }

    /// <summary>Tests that the symbols the dictionaries of a stream keep are charged together, before they are decoded.</summary>
    [Fact]
    public void Jbig2Codec_Decode_ManyDictionaries_ReachTheCumulativeSymbolBudget()
    {
        // Arrange: each dictionary defines 4 symbols and exports 4, charged 8; the budget is 12
        var limits = Jbig2DecoderLimits.Default with { MaxRetainedSymbols = 12 };
        byte[] Build(int dictionaries) =>
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(8, 8)),
            .. Enumerable.Range(1, dictionaries).SelectMany(i => Jbig2TestEncoder.Segment((uint)i, 0, DictionaryData())),
        ];

        // Act / Assert
        Assert.NotNull(Jbig2Codec.Decode(Build(1), null, limits));
        AssertMalformed(Build(2), "brings the symbols of the dictionaries over the limit of 12", limits);
    }

    /// <summary>
    ///     Tests that every Huffman text region is charged for building its symbol ID table and gathering its symbols: the
    ///     smallest work limit that decodes six regions is higher than the one for one region by more than the table work of
    ///     the five extra ones, and a stream of six regions fails with the work error one unit below its own minimum.
    /// </summary>
    [Fact]
    public void Jbig2Codec_Decode_RepeatedHuffmanTextRegions_AreChargedTheirTableWork()
    {
        // Arrange: one dictionary of four symbols, then n Huffman text regions that each draw from it
        var text = TextData(new TextOptions(Huffman: true, InitialT: 1));
        byte[] Build(int regions) =>
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(Size, Size)),
            .. Jbig2TestEncoder.Segment(1, 0, DictionaryData()),
            .. Enumerable.Range(0, regions).SelectMany(i => Jbig2TestEncoder.Segment((uint)i + 2, 6, text, referred: [1])),
        ];

        // Act: the least work limit that lets the stream decode, found by bisection (the decoder is deterministic)
        var one = LeastWorkLimit(Build(1));
        var six = LeastWorkLimit(Build(6));

        // Assert: each extra region costs at least the table of its four symbols and the 35 run codes (39), over its pixels
        Assert.True(six - one >= 5 * (39 + 4), $"one region needs {one}, six need {six}");
        var tight = Jbig2DecoderLimits.Default with { MaxRegionPixels = six - 1 };
        AssertMalformed(Build(6), "total more than the limit of " + (six - 1), tight);
        Assert.NotNull(Jbig2Codec.Decode(Build(6), null, Jbig2DecoderLimits.Default with { MaxRegionPixels = six }));
    }

    /// <summary>Finds the smallest <see cref="Jbig2DecoderLimits.MaxRegionPixels"/> with which a stream decodes.</summary>
    private static long LeastWorkLimit(byte[] stream)
    {
        long low = 1;
        long high = 1L << 30;
        while (low < high)
        {
            var middle = low + ((high - low) / 2);
            try
            {
                Jbig2Codec.Decode(stream, null, Jbig2DecoderLimits.Default with { MaxRegionPixels = middle });
                high = middle;
            }
            catch (InvalidDataException)
            {
                low = middle + 1;
            }
        }

        return low;
    }

    /// <summary>Tests the same data decodes the same way twice and fails with the same message twice (the limits are deterministic).</summary>
    [Fact]
    public void Jbig2Codec_Decode_LimitErrors_AreDeterministic()
    {
        // Arrange
        var stream = Stream(DictionaryData(), TextData());
        var limits = Jbig2DecoderLimits.Default with { MaxSymbolPixels = 10 };

        // Act
        var first = Fails<InvalidDataException>(stream, null, limits).Message;
        var second = Fails<InvalidDataException>(stream, null, limits).Message;

        // Assert
        Assert.Equal(first, second);
    }

    /// <summary>
    ///     Tests that damaged copies of every known-answer stream (seeded byte changes and cuts) fail only as malformed or
    ///     unsupported data, or decode: no other exception, no hang, within tightened limits.
    /// </summary>
    [Fact]
    public void Jbig2Codec_Decode_DamagedKnownAnswerStreams_FailOnlyAsMalformedOrUnsupported()
    {
        // Arrange
        var limits = new Jbig2DecoderLimits
        {
            MaxSymbols = 4000,
            MaxSymbolPixels = 1 << 20,
            MaxTextInstances = 20000,
            MaxHuffmanTableLines = 2000,
            MaxPixels = 1 << 20,
            MaxRegionPixels = 1 << 22,
            MaxWidth = 4096,
            MaxHeight = 4096,
        };
        var random = new Random(20260101);
        var decoded = 0;
        var rejected = 0;

        // Act
        foreach (var vector in Jbig2TextVectors.All())
        {
            for (var round = 0; round < 40; round++)
            {
                // Damage the stream or its globals: a few changed bytes, or (every eighth round) a cut
                var stream = (byte[])vector.Stream.Clone();
                var globals = vector.Globals is null ? null : (byte[])vector.Globals.Clone();
                var inGlobals = globals is not null && random.Next(2) == 0;
                var target = inGlobals ? globals! : stream;
                if (round % 8 == 7)
                {
                    target = target[..random.Next(target.Length)];
                    if (inGlobals)
                    {
                        globals = target;
                    }
                    else
                    {
                        stream = target;
                    }
                }
                else
                {
                    for (var change = random.Next(1, 4); change > 0; change--)
                    {
                        target[random.Next(target.Length)] = (byte)random.Next(256);
                    }
                }

                try
                {
                    Jbig2Codec.Decode(stream, globals, limits);
                    decoded++;
                }
                catch (Exception ex) when (ex is InvalidDataException or UnsupportedImageFeatureException)
                {
                    rejected++;
                }
            }
        }

        // Assert: both outcomes occurred, and nothing else escaped
        Assert.True(rejected > 0);
        Assert.True(decoded + rejected > 1000);
    }
}
