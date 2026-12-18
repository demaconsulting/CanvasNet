namespace DemaConsulting.CanvasNet.Tests.Codecs;

/// <summary>
///     The definitions of the known-answer vectors under <c>Jbig2Fixtures/</c>: small JBIG2 streams made by the
///     test-only encoder, whose expected bitmaps were obtained from an independent decoder (see the README of that folder),
///     so that a misreading of the standard shared by the test encoder and the decoder would show.
/// </summary>
internal static class Jbig2KnownAnswerVectors
{
    /// <summary>Gets every vector: its name, its stream, and its global segments when it has any.</summary>
    /// <returns>The vectors, in a stable order.</returns>
    internal static IEnumerable<(string Name, byte[] Stream, byte[]? Globals)> All()
    {
        // Every template, plain and with typical prediction, nominal adaptive pixels
        for (var template = 0; template < 4; template++)
        {
            yield return ($"generic-t{template}", Single("text", 37, 23, new Jbig2TestEncoder.RegionOptions(Template: template)), null);
            yield return ($"tpgd-t{template}", Single("text", 37, 23, new Jbig2TestEncoder.RegionOptions(Template: template, Typical: true)), null);
        }

        // Relocated adaptive pixels
        yield return ("at-t0", Single("structured", 45, 21, new Jbig2TestEncoder.RegionOptions(Template: 0, Adaptive: [(-5, -3), (4, -2), (-6, -2), (3, -3)])), null);
        yield return ("at-t0-tpgd", Single("text", 45, 21, new Jbig2TestEncoder.RegionOptions(Template: 0, Typical: true, Adaptive: [(-2, -7), (-1, -1), (-3, -2), (7, -1)])), null);
        yield return ("at-t1", Single("structured", 45, 21, new Jbig2TestEncoder.RegionOptions(Template: 1, Adaptive: [(-9, -4)])), null);
        yield return ("at-t2", Single("structured", 45, 21, new Jbig2TestEncoder.RegionOptions(Template: 2, Adaptive: [(-4, 0)])), null);
        yield return ("at-t3", Single("structured", 45, 21, new Jbig2TestEncoder.RegionOptions(Template: 3, Adaptive: [(6, -5)])), null);

        // MMR, with and without the end-of-block marker, and a wide page with long runs
        yield return ("mmr-text", Single("text", 37, 23, new Jbig2TestEncoder.RegionOptions(Mmr: true)), null);
        yield return ("mmr-no-eofb", Single("text", 37, 23, new Jbig2TestEncoder.RegionOptions(Mmr: true, EndOfBlock: false)), null);
        yield return ("mmr-wide", Wide(), null);

        // Odd sizes
        yield return ("tiny-1x1", Single("black", 1, 1, new Jbig2TestEncoder.RegionOptions()), null);
        yield return ("odd-width-9", Single("random", 9, 5, new Jbig2TestEncoder.RegionOptions(Template: 2)), null);

        // Page composition: default pixel, operators, offsets
        yield return ("page-black-xor", PageWithRegion(defaultBlack: true, pageOperator: 0, overrideAllowed: true, regionOperator: 2), null);
        yield return ("page-white-xnor", PageWithRegion(defaultBlack: false, pageOperator: 0, overrideAllowed: true, regionOperator: 3), null);
        yield return ("page-white-replace", PageWithRegion(defaultBlack: true, pageOperator: 0, overrideAllowed: true, regionOperator: 4), null);
        yield return ("page-override-and", PageWithRegion(defaultBlack: true, pageOperator: 1, overrideAllowed: true, regionOperator: 0), null);

        // Stripes of a page (the striping flag, end-of-stripe segments), and a region of unknown data length whose
        // template pixel bytes are 0xFF 0xAC
        yield return ("striped", Striped(), null);
        yield return ("unknown-length-ffac", UnknownLength(arithmetic: true), null);
        yield return ("unknown-length-mmr", UnknownLength(arithmetic: false), null);

        // Global segments
        var (data, globals) = WithGlobals();
        yield return ("globals", data, globals);

        // Symbol dictionaries, text regions and refinement regions (see Jbig2TextVectors)
        foreach (var vector in Jbig2TextVectors.Fixtures())
        {
            yield return (vector.Name, vector.Stream, vector.Globals);
        }
    }

    /// <summary>A one-page stream with one region of a kind of test bitmap.</summary>
    private static byte[] Single(string kind, int width, int height, Jbig2TestEncoder.RegionOptions options) =>
        Jbig2TestEncoder.OnePage(Jbig2CodecTests.Bitmap(kind, width, height), width, height, options);

    /// <summary>A page 3000 wide whose rows hold long runs (make-up codes), coded with MMR.</summary>
    private static byte[] Wide()
    {
        const int width = 3000;
        const int height = 6;
        var pixels = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            Array.Fill(pixels, (byte)1, (y * width) + (y * 100), 1800 + (y * 37));
        }

        return Jbig2TestEncoder.OnePage(pixels, width, height, new Jbig2TestEncoder.RegionOptions(Mmr: true));
    }

    /// <summary>A 40 x 20 page with a 21 x 9 region at (5, 3) and the page flags and region operator given.</summary>
    private static byte[] PageWithRegion(bool defaultBlack, int pageOperator, bool overrideAllowed, int regionOperator)
    {
        var region = Jbig2CodecTests.Bitmap("text", 21, 9);
        return
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(40, 20, defaultBlack, false, pageOperator, overrideAllowed)),
            .. Jbig2TestEncoder.Segment(1, 38, Jbig2TestEncoder.GenericRegion(region, 21, 9, new Jbig2TestEncoder.RegionOptions(X: 5, Y: 3, Operator: regionOperator))),
            .. Jbig2TestEncoder.Segment(2, 49, []),
        ];
    }

    /// <summary>A page of known height 14 written as two stripes (one MMR, one arithmetic) with end-of-stripe segments.</summary>
    private static byte[] Striped() =>
    [
        .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(29, 14, striped: true)),
        .. Jbig2TestEncoder.Segment(1, 38, Jbig2TestEncoder.GenericRegion(Jbig2CodecTests.Bitmap("text", 29, 8), 29, 8, new Jbig2TestEncoder.RegionOptions(Mmr: true))),
        .. Jbig2TestEncoder.Segment(2, 50, Jbig2TestEncoder.EndOfStripe(7)),
        .. Jbig2TestEncoder.Segment(3, 38, Jbig2TestEncoder.GenericRegion(Jbig2CodecTests.Bitmap("structured", 29, 6), 29, 6, new Jbig2TestEncoder.RegionOptions(Y: 8, Template: 1))),
        .. Jbig2TestEncoder.Segment(4, 50, Jbig2TestEncoder.EndOfStripe(13)),
        .. Jbig2TestEncoder.Segment(5, 49, []),
    ];

    /// <summary>A region of unknown data length: the end marker and the row count are found after the template pixel bytes.</summary>
    private static byte[] UnknownLength(bool arithmetic)
    {
        var pixels = Jbig2CodecTests.Bitmap("text", 40, 12);
        var options = arithmetic
            ? new Jbig2TestEncoder.RegionOptions(Template: 0, Adaptive: [(-1, -84), (-3, -1), (2, -2), (-2, -2)])
            : new Jbig2TestEncoder.RegionOptions(Mmr: true);
        var region = Jbig2TestEncoder.GenericRegion(pixels, 40, 12, options, unknownLength: true);
        return
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(40, 12)),
            .. Jbig2TestEncoder.Segment(1, 38, region, unknownLength: true),
            .. Jbig2TestEncoder.Segment(2, 49, []),
        ];
    }

    /// <summary>A page whose information and first region are global, and a second region XORed over it.</summary>
    private static (byte[] Data, byte[] Globals) WithGlobals()
    {
        var first = Jbig2CodecTests.Bitmap("text", 33, 15);
        var second = Jbig2CodecTests.Bitmap("structured", 33, 15);
        byte[] globals =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(33, 15)),
            .. Jbig2TestEncoder.Segment(1, 38, Jbig2TestEncoder.GenericRegion(first, 33, 15, new Jbig2TestEncoder.RegionOptions(Template: 3))),
        ];
        byte[] data = Jbig2TestEncoder.Segment(2, 38, Jbig2TestEncoder.GenericRegion(second, 33, 15, new Jbig2TestEncoder.RegionOptions(Operator: 2, Mmr: true)));
        return (data, globals);
    }
}
