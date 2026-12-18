#pragma warning disable S3776, S107, S1541, S138
using static DemaConsulting.CanvasNet.Tests.Codecs.Jbig2TextTestEncoder;

namespace DemaConsulting.CanvasNet.Tests.Codecs;

/// <summary>
///     The symbol dictionary, text region and refinement vectors: small JBIG2 streams made by the test-only encoder
///     (<see cref="Jbig2TextTestEncoder"/>) together with the page they have to decode to, computed by the encoder's
///     independent renderer. They are round-tripped by <c>Jbig2TextRegionTests</c>, and the ones listed by
///     <see cref="Fixtures"/> are committed under <c>Jbig2Fixtures/</c> with the bitmaps independent decoders produced for them.
/// </summary>
internal static partial class Jbig2TextVectors
{
    /// <summary>The width of the standard page and text region.</summary>
    private const int PageWidth = 120;

    /// <summary>The height of the standard page and text region.</summary>
    private const int PageHeight = 80;

    /// <summary>A vector: a stream, its global segments if any, and the expected page.</summary>
    /// <param name="Name">The vector's name (the fixture file name).</param>
    /// <param name="Stream">The embedded stream.</param>
    /// <param name="Globals">The global segments, or <see langword="null"/>.</param>
    /// <param name="Expected">The page the stream decodes to.</param>
    internal sealed record Vector(string Name, byte[] Stream, byte[]? Globals, Bmp Expected);

    /// <summary>Gets the glyph bitmaps: sizes sorted by height (so they form height classes), shapes of several kinds.</summary>
    /// <param name="count">The number of glyphs.</param>
    /// <returns>The glyphs.</returns>
    internal static List<Bmp> Glyphs(int count)
    {
        (int W, int H)[] sizes = [(5, 8), (6, 8), (7, 8), (5, 11), (8, 11), (4, 13), (6, 13), (9, 13), (3, 14), (10, 14), (7, 14), (5, 15)];
        string[] kinds = ["structured", "text", "random", "sparse"];
        return Enumerable.Range(0, count)
            .Select(i => Bmp.Of(kinds[i % kinds.Length], i < sizes.Length ? sizes[i].W : 3 + ((i * 5) % 8), i < sizes.Length ? sizes[i].H : 15 + ((i - sizes.Length) / 5)))
            .ToList();
    }

    /// <summary>Makes a refined version of a symbol: another size, shifted, with a few flipped pixels.</summary>
    internal static Bmp Refine(Bmp symbol, int deltaWidth, int deltaHeight, int seed)
    {
        var width = symbol.W + deltaWidth;
        var height = symbol.H + deltaHeight;
        var pixels = new byte[width * height];
        var random = new Random(seed);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                pixels[(y * width) + x] = (byte)(symbol.At(x - (deltaWidth / 2), y - (deltaHeight / 2)) ^ (random.Next(12) == 0 ? 1 : 0));
            }
        }

        return new Bmp(width, height, pixels);
    }

    /// <summary>
    ///     Lays out lines (or, transposed, columns) of symbol instances as strips: every instance of a line has the
    ///     same T (the baseline or the column edge) plus a jitter within the strip, and advances along S by its own size.
    /// </summary>
    internal static List<Strip> Layout(
        IReadOnlyList<Bmp> symbols,
        TextOptions o,
        int lines,
        int perLine,
        int seed,
        out int instances,
        int? used = null,
        int firstS = 2,
        int baseT = 16)
    {
        var size = 1 << o.LogStrips;
        var random = new Random(seed);
        var right = (o.Corner & 2) != 0;
        var top = (o.Corner & 1) != 0;
        var strips = new List<Strip>();
        instances = 0;
        for (var line = 0; line < lines; line++)
        {
            var t0 = o.Transposed ? baseT + (40 * line) : baseT + (24 * line);
            var list = new List<Instance>();
            long advance = firstS;
            for (var i = 0; i < perLine; i++)
            {
                var id = ((line * 7) + (i * 3) + 1) % (used ?? symbols.Count);
                var symbol = symbols[id];
                Bmp? refined = null;
                var rdx = 0;
                var rdy = 0;
                if (o.Refine && ((line + i) % 2 == 0))
                {
                    refined = Refine(symbol, (i % 3) - 1, ((line + i) % 3) - 1, (line * 100) + i);
                    rdx = (i % 3) - 1;
                    rdy = (line % 3) - 1;
                }

                var bitmap = refined ?? symbol;
                var extent = o.Transposed ? bitmap.H : bitmap.W;
                var trailingSide = o.Transposed ? !top : right;
                var trailing = trailingSide ? extent - 1 : 0;
                list.Add(new Instance(id, advance + trailing, size > 1 ? random.Next(size) : 0, refined, rdx, rdy));
                advance += extent + 2;
                instances++;
            }

            strips.Add(new Strip(t0, list));
        }

        return strips;
    }

    /// <summary>Combines a region onto a white or black page with an operator (the page the decoder has to produce).</summary>
    internal static Bmp OnPage(int width, int height, bool black, Bmp region, int x, int y, int op)
    {
        var pixels = new byte[width * height];
        if (black)
        {
            Array.Fill(pixels, (byte)1);
        }

        for (var ry = 0; ry < region.H; ry++)
        {
            for (var rx = 0; rx < region.W; rx++)
            {
                var px = x + rx;
                var py = y + ry;
                if (px < 0 || py < 0 || px >= width || py >= height)
                {
                    continue;
                }

                var d = pixels[(py * width) + px];
                var s = region.P[(ry * region.W) + rx];
                pixels[(py * width) + px] = (byte)(op switch
                {
                    0 => d | s,
                    1 => d & s,
                    2 => d ^ s,
                    3 => 1 ^ d ^ s,
                    _ => s,
                });
            }
        }

        return new Bmp(width, height, pixels);
    }

    /// <summary>
    ///     Builds a vector of one dictionary and one text region: the glyphs coded as the dictionary options say, their
    ///     instances laid out as the text options say. User-defined tables of the options are written as code table segments.
    /// </summary>
    internal static Vector Text(
        string name,
        TextOptions text,
        DictionaryOptions? dictionary = null,
        int glyphs = 8,
        int lines = 3,
        int perLine = 4,
        int regionX = 0,
        int regionY = 0,
        int regionOperator = 0,
        int regionWidth = PageWidth,
        int regionHeight = PageHeight,
        int pageWidth = PageWidth,
        int pageHeight = PageHeight,
        bool defaultBlack = false,
        bool globalDictionary = false,
        int textSegmentType = 6,
        int? usedSymbols = null,
        int firstS = 2,
        int baseT = 16)
    {
        dictionary ??= new DictionaryOptions();
        var symbols = Glyphs(glyphs);
        var dict = SymbolDictionary(dictionary, [], symbols);
        if (text.Huffman && text.InitialT == 0)
        {
            text = text with { InitialT = 1 };
        }

        var strips = Layout(symbols, text, lines, perLine, name.Length, out _, usedSymbols, firstS, baseT);
        var data = TextRegion(regionWidth, regionHeight, (uint)regionX, (uint)regionY, regionOperator, text, symbols, strips);
        var region = RenderText(regionWidth, regionHeight, text, symbols, strips);
        var expected = OnPage(pageWidth, pageHeight, defaultBlack, region, regionX, regionY, regionOperator);

        // The code tables the dictionary and the text region define for themselves, then the dictionary, then the region
        var segments = new List<byte[]>();
        uint next = 1;
        var dictionaryReferred = new List<uint>();
        foreach (var table in dictionary.CustomTables ?? [])
        {
            dictionaryReferred.Add(next);
            segments.Add(Jbig2TestEncoder.Segment(next++, 53, CodeTable(table), page: 0));
        }

        var dictionaryNumber = next++;
        segments.Add(Jbig2TestEncoder.Segment(dictionaryNumber, 0, dict.Data, page: globalDictionary ? 0u : 1u, referred: [.. dictionaryReferred]));
        var textReferred = new List<uint> { dictionaryNumber };
        foreach (var table in text.CustomTables ?? [])
        {
            textReferred.Add(next);
            segments.Add(Jbig2TestEncoder.Segment(next++, 53, CodeTable(table), page: 0));
        }

        var textSegment = Jbig2TestEncoder.Segment(next, textSegmentType, data, referred: [.. textReferred]);
        return Assemble(name, pageWidth, pageHeight, defaultBlack, segments, [textSegment], expected, globalDictionary);
    }

    /// <summary>
    ///     Puts the segments of a vector together: the page information, then the body, then the end of the page; the
    ///     leading segments become the global segments when <paramref name="global"/> is set.
    /// </summary>
    /// <param name="name">The vector name.</param>
    /// <param name="width">The page width.</param>
    /// <param name="height">The page height.</param>
    /// <param name="defaultBlack">Whether the page starts black.</param>
    /// <param name="leading">The dictionaries and tables.</param>
    /// <param name="body">The regions.</param>
    /// <param name="expected">The expected page.</param>
    /// <param name="global">Whether the leading segments are the global ones.</param>
    internal static Vector Assemble(string name, int width, int height, bool defaultBlack, IEnumerable<byte[]> leading, IEnumerable<byte[]> body, Bmp expected, bool global)
    {
        var lead = leading.SelectMany(s => s).ToArray();
        var main = body.SelectMany(s => s).ToArray();
        byte[] header = Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation((uint)width, (uint)height, defaultBlack));
        byte[] end = Jbig2TestEncoder.Segment(0xFFFF, 49, []);
        return global
            ? new Vector(name, [.. header, .. main, .. end], lead, expected)
            : new Vector(name, [.. header, .. lead, .. main, .. end], null, expected);
    }

    /// <summary>All vectors: the fixtures and the ones only the round-trip tests use.</summary>
    /// <returns>The vectors.</returns>
    internal static IEnumerable<Vector> All() => Fixtures().Concat(RoundTripOnly());
}
