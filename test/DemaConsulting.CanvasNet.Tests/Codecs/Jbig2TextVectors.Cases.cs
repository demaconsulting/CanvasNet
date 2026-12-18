#pragma warning disable S3776, S107, S1541, S138
using static DemaConsulting.CanvasNet.Tests.Codecs.Jbig2TextTestEncoder;

namespace DemaConsulting.CanvasNet.Tests.Codecs;

/// <summary>The vector definitions: which streams exist, and which of them are committed as fixtures.</summary>
internal static partial class Jbig2TextVectors
{
    /// <summary>The vectors committed as fixtures, with the bitmaps independent decoders produced.</summary>
    /// <returns>The vectors in a stable order.</returns>
    internal static IEnumerable<Vector> Fixtures()
    {
        // The arithmetic dictionary templates and the arithmetic text region
        for (var template = 0; template < 4; template++)
        {
            yield return Text($"sym-arith-t{template}", new TextOptions(), new DictionaryOptions(Template: template));
        }

        yield return Text("sym-arith-at", new TextOptions(), new DictionaryOptions(Template: 0, Adaptive: [(-4, -2), (3, -2), (-5, -1), (2, -3)]));
        yield return Text("sym-arith-at-t1", new TextOptions(), new DictionaryOptions(Template: 1, Adaptive: [(-6, -2)]));
        yield return Text("sym-arith-at-t2", new TextOptions(), new DictionaryOptions(Template: 2, Adaptive: [(3, -2)]));
        yield return Text("sym-arith-at-t3", new TextOptions(), new DictionaryOptions(Template: 3, Adaptive: [(-5, -2)]));

        // Every reference corner, plain and transposed
        for (var corner = 0; corner < 4; corner++)
        {
            yield return Text($"text-corner{corner}", new TextOptions(Corner: corner));
            yield return Text($"text-transposed-corner{corner}", new TextOptions(Corner: corner, Transposed: true));
        }

        // Strips of 2, 4 and 8 rows, and the S delta offset
        for (var log = 1; log <= 3; log++)
        {
            yield return Text($"text-strips{1 << log}", new TextOptions(LogStrips: log));
        }

        yield return Text("text-delta-offset-neg", new TextOptions(DsOffset: -3));
        yield return Text("text-delta-offset-pos", new TextOptions(DsOffset: 7));

        // Combination operators with overlapping instances (many on a small region), and a black default pixel
        for (var op = 0; op < 4; op++)
        {
            yield return Text($"text-op{op}", new TextOptions(Op: op), glyphs: 6, lines: 2, perLine: 9, regionWidth: 40, regionHeight: 40, pageWidth: 40, pageHeight: 40);
        }

        yield return Text("text-default-black", new TextOptions(DefPixel: true, Op: 2));

        // The region on the page: an offset, partly outside the page, with a page operator
        yield return Text("text-region-offset", new TextOptions(), regionX: 30, regionY: 20, regionWidth: 60, regionHeight: 40);
        yield return Text("text-region-clipped", new TextOptions(), regionX: 70, regionY: 50, regionWidth: 90, regionHeight: 60, regionOperator: 2, defaultBlack: true);
        yield return Text("text-global-dictionary", new TextOptions(), globalDictionary: true);

        // Instances partly outside the region on its left and top, and a dictionary of one symbol (a symbol ID of no bits)
        yield return Text("text-clip-negative", new TextOptions(Corner: 2), lines: 2, firstS: 3, baseT: 8);
        yield return Text("text-single-symbol", new TextOptions(), glyphs: 1, lines: 2, perLine: 3);
        yield return Text("huff-single-symbol", new TextOptions(Huffman: true), new DictionaryOptions(Huffman: true), glyphs: 1, lines: 2, perLine: 3);

        // Huffman coding with the standard tables: the default selections, MMR collective bitmaps, the other selections
        yield return Text("huff-uncompressed", new TextOptions(Huffman: true), new DictionaryOptions(Huffman: true));
        yield return Text("huff-mmr", new TextOptions(Huffman: true), new DictionaryOptions(Huffman: true, Mmr: true));
        yield return Text(
            "huff-tables-b5-b3-b7-b9-b12",
            new TextOptions(Huffman: true, FsSel: 1, DsSel: 1, DtSel: 1),
            new DictionaryOptions(Huffman: true, DhSel: 1, DwSel: 1));
        yield return Text("huff-tables-b10-b13", new TextOptions(Huffman: true, DsSel: 2, DtSel: 2), new DictionaryOptions(Huffman: true));
        yield return Text("huff-strips4", new TextOptions(Huffman: true, LogStrips: 2, Corner: 2), new DictionaryOptions(Huffman: true));

        // User-defined tables in code table segments (type 53)
        yield return Text(
            "huff-custom-tables",
            new TextOptions(
                Huffman: true,
                FsSel: 3,
                DsSel: 3,
                DtSel: 3,
                CustomTables:
                [
                    HuffTable.Custom(0, [(1, 2)], 2, 2, null),
                    HuffTable.Custom(0, [(2, 3)], 3, 3, 2),
                    HuffTable.Custom(1, [(1, 5)], 2, 2, null),
                ]),
            new DictionaryOptions(
                Huffman: true,
                DhSel: 3,
                DwSel: 3,
                CustomTables:
                [
                    HuffTable.Custom(0, [(1, 3), (2, 4)], 3, 3, null),
                    HuffTable.Custom(0, [(2, 3), (2, 5)], 3, 3, 2),
                ]));

        // Symbol ID codes of unequal lengths, and with runs of unused symbols (the run codes 32, 33 and 34)
        yield return Text("huff-id-codes", new TextOptions(Huffman: true, IdLengths: [2, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5]), new DictionaryOptions(Huffman: true, DwSel: 1), glyphs: 12);
        yield return Text(
            "huff-id-codes-runs",
            new TextOptions(Huffman: true, IdLengths: [.. Enumerable.Repeat(4, 10), 0, 0, 0, 4, 4, .. new int[25]]),
            new DictionaryOptions(Huffman: true, DwSel: 1),
            glyphs: 40,
            usedSymbols: 10);

        // Refinement of symbol instances (arithmetic), with both templates and relocated adaptive pixels
        yield return Text("text-refine-t0", new TextOptions(Refine: true));
        yield return Text("text-refine-t1", new TextOptions(Refine: true, RefTemplate: 1));
        yield return Text("text-refine-at", new TextOptions(Refine: true, RefAdaptive: [(-2, -1), (1, 1)]));
        yield return Text("text-refine-strips-corner", new TextOptions(Refine: true, LogStrips: 1, Corner: 3));

        // Refinement in Huffman coded text regions
        yield return Text("huff-refine-t0", new TextOptions(Huffman: true, Refine: true), new DictionaryOptions(Huffman: true));
        yield return Text("huff-refine-t1", new TextOptions(Huffman: true, Refine: true, RefTemplate: 1, RsizeCustom: false), new DictionaryOptions(Huffman: true));

        // Dictionaries that refine and aggregate symbols, that import and export symbols, and that keep contexts
        yield return RefAgg("dict-aggregate-t0", huffman: false, refTemplate: 0);
        yield return RefAgg("dict-aggregate-t1", huffman: false, refTemplate: 1);
        yield return RefAgg("dict-aggregate-at", huffman: false, refTemplate: 0, refAdaptive: [(-2, -2), (2, -1)]);
        yield return RefAgg("dict-aggregate-huff", huffman: true, refTemplate: 0);
        yield return Inputs("dict-inputs-export");
        yield return Retained("dict-retained-contexts");

        // Generic refinement regions: of the page, of an intermediate generic region, of an intermediate text region
        yield return PageRefinement("refine-region-page-t0", template: 0, typical: false);
        yield return PageRefinement("refine-region-page-t1", template: 1, typical: false);
        yield return PageRefinement("refine-region-page-typical-t0", template: 0, typical: true);
        yield return PageRefinement("refine-region-page-typical-t1", template: 1, typical: true);
        yield return PageRefinement("refine-region-page-at", template: 0, typical: false, adaptive: [(-3, -1), (2, 1)]);
        yield return IntermediateRefinement("refine-region-intermediate-generic", textRegion: false);
        yield return IntermediateRefinement("refine-region-intermediate-text", textRegion: true);
    }

    /// <summary>Vectors only the round-trip tests use: more combinations of the modes the fixtures cover.</summary>
    /// <returns>The vectors.</returns>
    internal static IEnumerable<Vector> RoundTripOnly()
    {
        yield return Text("rt-type7", new TextOptions(), textSegmentType: 7);
        yield return Text("rt-transposed-refine", new TextOptions(Transposed: true, Corner: 2, Refine: true, LogStrips: 2));
        yield return Text("rt-huff-transposed", new TextOptions(Huffman: true, Transposed: true, Corner: 0), new DictionaryOptions(Huffman: true));
        yield return Text("rt-huff-strips8-refine", new TextOptions(Huffman: true, Refine: true, LogStrips: 3, Corner: 1), new DictionaryOptions(Huffman: true, Mmr: true));
        yield return Text("rt-huff-default-xnor", new TextOptions(Huffman: true, DefPixel: true, Op: 3, DsOffset: -2), new DictionaryOptions(Huffman: true));
        yield return Text("rt-arith-initial-t", new TextOptions(InitialT: 3), glyphs: 5, lines: 2);
        yield return Text("rt-dict-t3-at", new TextOptions(), new DictionaryOptions(Template: 3, Adaptive: [(-5, -2)]));
        yield return RefAgg("rt-aggregate-huff-t1", huffman: true, refTemplate: 1);
        yield return PageRefinement("rt-refine-region-op-xor", template: 1, typical: true, regionOperator: 2);
        yield return IntermediateRefinementChain("rt-refine-chain");
    }

    /// <summary>
    ///     A dictionary of six glyphs and a dictionary that takes them as input and defines four symbols by refinement or
    ///     aggregation (T.88 section 6.5.8.2), exporting everything; a text region draws from the second.
    /// </summary>
    private static Vector RefAgg(string name, bool huffman, int refTemplate, (int X, int Y)[]? refAdaptive = null)
    {
        var glyphs = Glyphs(6);
        var first = SymbolDictionary(new DictionaryOptions(Huffman: huffman), [], glyphs);
        var all = new List<Bmp>(glyphs);

        // Two single refinements (of glyph 0 and glyph 3), then two aggregates of the symbols defined so far
        var news = new List<Bmp>();
        var recipes = new List<RefAggSymbol>();
        var single0 = Refine(glyphs[0], 0, 0, 5);
        recipes.Add(new RefAggSymbol(single0, 0, 0, 0));
        var single1 = Refine(glyphs[3], 1, 0, 6);
        recipes.Add(new RefAggSymbol(single1, 3, 1, -1));
        news.AddRange([single0, single1]);
        all.AddRange(news);

        var aggregateOptions = new TextOptions(Refine: true, RefTemplate: refTemplate);
        var firstAggregate = new List<Strip>
        {
            new(0, [new Instance(1, 0), new Instance(6, 8), new Instance(2, 17, Refined: Refine(glyphs[2], 1, 1, 9), Rdx: 1, Rdy: 0)]),
            new(10, [new Instance(7, 3), new Instance(4, 12)]),
        };
        var aggregate0 = RenderText(24, 22, aggregateOptions, all, firstAggregate);
        recipes.Add(new RefAggSymbol(aggregate0, Aggregate: firstAggregate));
        news.Add(aggregate0);
        all.Add(aggregate0);
        var secondAggregate = new List<Strip>
        {
            new(0, [new Instance(8, 1), new Instance(5, 4, Refined: Refine(glyphs[5], 0, 1, 11), Rdx: 0, Rdy: 1)]),
        };
        var aggregate1 = RenderText(30, 22, aggregateOptions, all, secondAggregate);
        recipes.Add(new RefAggSymbol(aggregate1, Aggregate: secondAggregate));
        news.Add(aggregate1);
        all.Add(aggregate1);

        var second = SymbolDictionary(
            new DictionaryOptions(Huffman: huffman, RefineAggregate: true, RefTemplate: refTemplate, RefAdaptive: refAdaptive, Export: [.. Enumerable.Repeat(true, 10)]),
            glyphs,
            news,
            recipes);

        var options = new TextOptions(Huffman: false);
        var strips = Layout(all, options, 3, 4, name.Length, out _);
        var data = TextRegion(PageWidth, PageHeight, 0, 0, 0, options, all, strips);
        var expected = OnPage(PageWidth, PageHeight, false, RenderText(PageWidth, PageHeight, options, all, strips), 0, 0, 0);
        return Assemble(
            name,
            PageWidth,
            PageHeight,
            false,
            [Jbig2TestEncoder.Segment(1, 0, first.Data, page: 0), Jbig2TestEncoder.Segment(2, 0, second.Data, page: 0, referred: [1])],
            [Jbig2TestEncoder.Segment(3, 6, data, referred: [2])],
            expected,
            global: true);
    }

    /// <summary>
    ///     A dictionary of six glyphs and a second one that imports them and defines four more, exporting only some of the
    ///     imported and some of the new symbols; a text region draws from both dictionaries.
    /// </summary>
    private static Vector Inputs(string name)
    {
        var glyphs = Glyphs(10);
        var inputs = glyphs.Take(6).ToList();
        var news = glyphs.Skip(6).ToList();
        bool[] export = [false, true, false, true, false, true, true, false, true, true];
        var first = SymbolDictionary(new DictionaryOptions(), [], inputs);
        var second = SymbolDictionary(new DictionaryOptions(Template: 1, Export: export), inputs, news);
        var drawn = new List<Bmp>(inputs);
        for (var i = 0; i < export.Length; i++)
        {
            if (export[i])
            {
                drawn.Add(glyphs[i]);
            }
        }

        var options = new TextOptions();
        var strips = Layout(drawn, options, 3, 5, name.Length, out _);
        var data = TextRegion(PageWidth, PageHeight, 0, 0, 0, options, drawn, strips);
        var expected = OnPage(PageWidth, PageHeight, false, RenderText(PageWidth, PageHeight, options, drawn, strips), 0, 0, 0);
        return Assemble(
            name,
            PageWidth,
            PageHeight,
            false,
            [Jbig2TestEncoder.Segment(1, 0, first.Data, page: 0), Jbig2TestEncoder.Segment(2, 0, second.Data, page: 1, referred: [1])],
            [Jbig2TestEncoder.Segment(3, 6, data, referred: [1, 2])],
            expected,
            global: true);
    }

    /// <summary>A dictionary that keeps its coding contexts and a second one, with the same templates, that continues from them.</summary>
    private static Vector Retained(string name)
    {
        var glyphs = Glyphs(10);
        var first = SymbolDictionary(new DictionaryOptions(Template: 2, ContextRetained: true), [], glyphs.Take(6).ToList());
        var second = SymbolDictionary(new DictionaryOptions(Template: 2, ContextUsed: true), glyphs.Take(6).ToList(), glyphs.Skip(6).ToList(), null, first.Contexts);
        var drawn = glyphs;
        var options = new TextOptions();
        var strips = Layout(drawn, options, 3, 5, name.Length, out _);
        var data = TextRegion(PageWidth, PageHeight, 0, 0, 0, options, drawn, strips);
        var expected = OnPage(PageWidth, PageHeight, false, RenderText(PageWidth, PageHeight, options, drawn, strips), 0, 0, 0);
        return Assemble(
            name,
            PageWidth,
            PageHeight,
            false,
            [Jbig2TestEncoder.Segment(1, 0, first.Data, page: 0), Jbig2TestEncoder.Segment(2, 0, second.Data, page: 0, referred: [1])],
            [Jbig2TestEncoder.Segment(3, 6, data, referred: [1, 2])],
            expected,
            global: true);
    }

    /// <summary>Changes a few rows of a bitmap (so that the other rows are typical for refinement with typical prediction).</summary>
    private static Bmp Perturb(Bmp bitmap, int[] rows, int seed)
    {
        var pixels = (byte[])bitmap.P.Clone();
        var random = new Random(seed);
        foreach (var row in rows)
        {
            for (var x = 0; x < bitmap.W; x++)
            {
                if (random.Next(4) == 0)
                {
                    pixels[(row * bitmap.W) + x] ^= 1;
                }
            }
        }

        return new Bmp(bitmap.W, bitmap.H, pixels);
    }

    /// <summary>A page holding a generic region, and a refinement region of part of it (no referred-to segment: the page is the reference).</summary>
    private static Vector PageRefinement(string name, int template, bool typical, (int X, int Y)[]? adaptive = null, int regionOperator = 4)
    {
        var content = Bmp.Of("text", 60, 40);
        var reference = new Bmp(32, 20, [.. Enumerable.Range(0, 32 * 20).Select(i => content.P[(((5 + (i / 32)) * 60) + 8) + (i % 32)])]);
        var target = Perturb(reference, [3, 4, 12], 17);
        var expected = OnPageOver(OnPage(60, 40, false, content, 0, 0, 0), target, 8, 5, regionOperator);

        // The refinement replaces (or combines with) the page content it refined
        var firstRegion = Jbig2TestEncoder.Segment(1, 38, Jbig2TestEncoder.GenericRegion(content.P, 60, 40, new Jbig2TestEncoder.RegionOptions()));
        var refinement = Jbig2TestEncoder.Segment(2, 42, RefinementRegion(target, reference, 8, 5, regionOperator, template, typical, adaptive));
        return Assemble(name, 60, 40, false, [], [firstRegion, refinement], expected, global: false);
    }

    /// <summary>Combines a region onto an existing page bitmap with an operator.</summary>
    private static Bmp OnPageOver(Bmp page, Bmp region, int x, int y, int op)
    {
        var pixels = (byte[])page.P.Clone();
        for (var ry = 0; ry < region.H; ry++)
        {
            for (var rx = 0; rx < region.W; rx++)
            {
                var d = pixels[((y + ry) * page.W) + x + rx];
                var s = region.P[(ry * region.W) + rx];
                pixels[((y + ry) * page.W) + x + rx] = (byte)(op switch { 0 => d | s, 1 => d & s, 2 => d ^ s, 3 => 1 ^ d ^ s, _ => s });
            }
        }

        return new Bmp(page.W, page.H, pixels);
    }

    /// <summary>
    ///     An intermediate region (a generic region, or a text region) that is not drawn, and a refinement region that
    ///     refers to it and is: the page shows the refinement only.
    /// </summary>
    private static Vector IntermediateRefinement(string name, bool textRegion)
    {
        Bmp reference;
        List<byte[]> leading = [];
        List<byte[]> body = [];
        if (textRegion)
        {
            var symbols = Glyphs(6);
            var dict = SymbolDictionary(new DictionaryOptions(), [], symbols);
            var options = new TextOptions();
            var strips = Layout(symbols, options, 2, 3, 3, out _);
            reference = RenderText(48, 40, options, symbols, strips);
            leading.Add(Jbig2TestEncoder.Segment(1, 0, dict.Data, page: 0));
            body.Add(Jbig2TestEncoder.Segment(2, 4, TextRegion(48, 40, 0, 0, 0, options, symbols, strips), referred: [1]));
        }
        else
        {
            reference = Bmp.Of("structured", 48, 40);
            body.Add(Jbig2TestEncoder.Segment(2, 36, Jbig2TestEncoder.GenericRegion(reference.P, 48, 40, new Jbig2TestEncoder.RegionOptions(Template: 1))));
        }

        var target = Perturb(reference, [2, 3, 20, 33], 29);
        body.Add(Jbig2TestEncoder.Segment(3, 42, RefinementRegion(target, reference, 6, 4, 4, 0, false, null), referred: [2]));
        var expected = OnPage(64, 52, false, target, 6, 4, 4);
        return Assemble(name, 64, 52, false, leading, body, expected, global: leading.Count > 0);
    }

    /// <summary>An intermediate generic region, refined by an intermediate refinement region (type 40), refined again by an immediate one.</summary>
    private static Vector IntermediateRefinementChain(string name)
    {
        var reference = Bmp.Of("text", 40, 30);
        var middle = Perturb(reference, [1, 8, 9], 3);
        var target = Perturb(middle, [5, 6, 20], 4);
        List<byte[]> body =
        [
            Jbig2TestEncoder.Segment(1, 36, Jbig2TestEncoder.GenericRegion(reference.P, 40, 30, new Jbig2TestEncoder.RegionOptions())),
            Jbig2TestEncoder.Segment(2, 40, RefinementRegion(middle, reference, 0, 0, 4, 1, true, null), referred: [1]),
            Jbig2TestEncoder.Segment(3, 42, RefinementRegion(target, middle, 3, 2, 4, 0, false, null), referred: [2]),
        ];
        return Assemble(name, 50, 40, false, [], body, OnPage(50, 40, false, target, 3, 2, 4), global: false);
    }
}
