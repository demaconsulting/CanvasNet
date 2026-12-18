namespace DemaConsulting.CanvasNet.Codecs;

internal sealed partial class Jbig2Decoder
{
    /// <summary>The segment type of a symbol dictionary.</summary>
    private const int TypeSymbolDictionary = 0;

    /// <summary>The segment type of a code table (user-defined Huffman table).</summary>
    private const int TypeCodeTable = 53;

    /// <summary>The most dictionaries that may keep their coding contexts for a later dictionary at the same time (a limit of the decoder).</summary>
    private const int MaxRetainedContextSets = 256;

    /// <summary>The number of generic region contexts of each template (the bits of its context).</summary>
    private static readonly int[] GenericContextCounts = [1 << 16, 1 << 13, 1 << 10, 1 << 10];

    /// <summary>The symbol dictionaries decoded so far, by segment number.</summary>
    private readonly Dictionary<uint, SymbolDictionary> _symbolDictionaries = [];

    /// <summary>The user-defined Huffman tables read so far, by segment number.</summary>
    private readonly Dictionary<uint, Jbig2HuffmanTable> _customTables = [];

    /// <summary>The number of dictionaries that kept their contexts.</summary>
    private int _retainedContextSets;

    /// <summary>The pixels of the symbols decoded so far (limited by <see cref="Jbig2DecoderLimits.MaxSymbolPixels"/>).</summary>
    private long _symbolPixels;

    /// <summary>The lines of the user-defined tables charged so far (limited by <see cref="Jbig2DecoderLimits.MaxRetainedTableLines"/>).</summary>
    private long _retainedTableLines;

    /// <summary>The symbols charged so far to the dictionaries (limited by <see cref="Jbig2DecoderLimits.MaxRetainedSymbols"/>).</summary>
    private long _retainedSymbols;

    /// <summary>
    ///     A decoded symbol dictionary: the symbols it exports, and the coding contexts it kept when it asked for that
    ///     (T.88 section 7.4.2.1.1), for a dictionary that continues from its statistics.
    /// </summary>
    /// <param name="Symbols">The exported symbols, in export order.</param>
    /// <param name="Retained">The kept contexts, or <see langword="null"/> when the dictionary did not retain them.</param>
    private sealed record SymbolDictionary(Jbig2Bitmap[] Symbols, RetainedContexts? Retained);

    /// <summary>The coding contexts a symbol dictionary kept, with the templates they belong to.</summary>
    /// <param name="GenericTemplate">The generic region template (SDTEMPLATE) of the generic contexts.</param>
    /// <param name="RefinementTemplate">The refinement template (SDRTEMPLATE) of the refinement contexts.</param>
    /// <param name="Generic">The generic region contexts, or <see langword="null"/> when the dictionary coded no bitmaps directly.</param>
    /// <param name="Refinement">The refinement contexts, or <see langword="null"/> when the dictionary refined nothing.</param>
    private sealed record RetainedContexts(
        int GenericTemplate,
        int RefinementTemplate,
        (byte[] State, byte[] Mps)? Generic,
        (byte[] State, byte[] Mps)? Refinement);

    /// <summary>
    ///     The flags and tables of a symbol dictionary segment header (T.88 section 7.4.2.1).
    /// </summary>
    /// <param name="Huffman">Whether the symbols are Huffman coded (SDHUFF).</param>
    /// <param name="Refinement">Whether symbols are refined or aggregated (SDREFAGG).</param>
    /// <param name="Template">The generic region template (SDTEMPLATE).</param>
    /// <param name="RefinementTemplate">The refinement template (SDRTEMPLATE).</param>
    /// <param name="Adaptive">The adaptive generic region pixels (SDAT); empty for Huffman coding.</param>
    /// <param name="RefinementAdaptive">The adaptive refinement pixels (SDRAT).</param>
    /// <param name="DeltaHeight">The height class delta table (SDHUFFDH).</param>
    /// <param name="DeltaWidth">The symbol width delta table (SDHUFFDW).</param>
    /// <param name="BitmapSize">The collective bitmap size table (SDHUFFBMSIZE).</param>
    /// <param name="AggregateInstances">The aggregate instance count table (SDHUFFAGGINST).</param>
    private sealed record SymbolDictionaryParameters(
        bool Huffman,
        bool Refinement,
        int Template,
        int RefinementTemplate,
        int[] Adaptive,
        int[] RefinementAdaptive,
        Jbig2HuffmanTable? DeltaHeight,
        Jbig2HuffmanTable? DeltaWidth,
        Jbig2HuffmanTable? BitmapSize,
        Jbig2HuffmanTable? AggregateInstances);

    /// <summary>
    ///     Decodes a symbol dictionary segment (type 0; T.88 sections 7.4.2 and 6.5): the new symbols it defines, with the
    ///     input symbols of the dictionaries it refers to, and which of them it exports.
    /// </summary>
    /// <param name="data">The buffer.</param>
    /// <param name="start">The first byte of the segment data.</param>
    /// <param name="length">The data length.</param>
    /// <param name="header">The segment header; its referred-to segments are the input dictionaries and the user-defined tables.</param>
    /// <exception cref="InvalidDataException">Thrown for malformed data or when a limit is exceeded.</exception>
    private void DecodeSymbolDictionarySegment(byte[] data, int start, int length, SegmentHeader header)
    {
        var end = start + length;
        if (length < 2)
        {
            throw Malformed($"symbol dictionary segment {header.Number} has only {length} data bytes.");
        }

        // The flags (T.88 section 7.4.2.1.1)
        var flags = (data[start] << 8) | data[start + 1];
        var huffman = (flags & 0x0001) != 0;
        var refinement = (flags & 0x0002) != 0;
        var contextUsed = (flags & 0x0100) != 0;
        var contextRetained = (flags & 0x0200) != 0;
        var template = (flags >> 10) & 3;
        var refinementTemplate = (flags >> 12) & 1;
        if ((flags & 0xE000) != 0)
        {
            throw Malformed($"symbol dictionary segment {header.Number} sets a reserved flag bit.");
        }

        if ((contextUsed || contextRetained) && huffman && !refinement)
        {
            throw Malformed($"symbol dictionary segment {header.Number} uses bitmap coding contexts, but codes no bitmaps arithmetically.");
        }

        // The Huffman table selections come first among the referred-to tables in the order DH, DW, BMSIZE, AGGINST
        var referredTables = new Queue<Jbig2HuffmanTable>();
        var inputs = new List<SymbolDictionary>();
        foreach (var referred in header.Referred)
        {
            if (_symbolDictionaries.TryGetValue(referred, out var dictionary))
            {
                inputs.Add(dictionary);
            }
            else if (_customTables.TryGetValue(referred, out var table))
            {
                referredTables.Enqueue(table);
            }
            else
            {
                throw Malformed($"symbol dictionary segment {header.Number} refers to segment {referred}, which is neither a symbol dictionary nor a code table.");
            }
        }

        var position = start + 2;
        var adaptive = Array.Empty<int>();
        if (!huffman)
        {
            adaptive = ReadAdaptivePixels(data, position, end, template == 0 ? 4 : 1, header.Number);
            position += adaptive.Length;
        }

        var refinementAdaptive = NominalRefinementAdaptive;
        if (refinement && refinementTemplate == 0)
        {
            refinementAdaptive = ReadRefinementAdaptivePixels(data, position, end, header.Number);
            position += 4;
        }

        if (position + 8 > end)
        {
            throw Malformed($"symbol dictionary segment {header.Number} is truncated in its symbol counts.");
        }

        var exportedCount = ReadUInt32(data, position);
        var newCount = ReadUInt32(data, position + 4);
        position += 8;

        // The symbol counts are checked against the limit before any array is allocated for them
        long inputCount = 0;
        foreach (var input in inputs)
        {
            inputCount += input.Symbols.Length;
        }

        if (newCount > _limits.MaxSymbols || exportedCount > _limits.MaxSymbols || inputCount + newCount > _limits.MaxSymbols)
        {
            throw Malformed($"symbol dictionary segment {header.Number} has {inputCount} input and {newCount} new symbols; the limit is {_limits.MaxSymbols}.");
        }

        if (exportedCount > inputCount + newCount)
        {
            throw Malformed($"symbol dictionary segment {header.Number} exports {exportedCount} symbols of only {inputCount + newCount}.");
        }

        // The list of the input and new symbols and the exported array are built for this segment: charge them, and the
        // symbols the dictionary keeps, before they are allocated
        ChargeRetainedSymbols(newCount + exportedCount, header.Number);
        ChargeWork(inputCount + newCount + exportedCount);

        var parameters = ReadSymbolDictionaryTables(flags, huffman, refinement, template, refinementTemplate, adaptive, refinementAdaptive, referredTables, header.Number);
        var symbolCodeLength = CodeLength(inputCount + newCount);
        if (huffman)
        {
            symbolCodeLength = Math.Max(symbolCodeLength, 1);
        }

        // The arithmetic state: generic contexts when bitmaps are coded directly, refinement contexts when they are refined
        var arith = new Jbig2ArithmeticState(
            huffman ? 0 : GenericContextCounts[template],
            refinement ? RefinementContextCounts[refinementTemplate] : 0,
            symbolCodeLength);
        if (contextUsed)
        {
            RestoreRetainedContexts(arith, inputs, parameters, header.Number);
        }

        var all = new List<Jbig2Bitmap>((int)(inputCount + newCount));
        foreach (var input in inputs)
        {
            all.AddRange(input.Symbols);
        }

        Jbig2Bitmap[] exported;
        try
        {
            Jbig2BitReader? bits = null;
            if (huffman)
            {
                bits = new Jbig2BitReader(data, position, end - position);
            }
            else
            {
                arith.Mq.Init(data, position, end - position, MaxArithmeticFillBytes);
            }

            DecodeNewSymbols(data, parameters, arith, bits, all, (int)newCount, symbolCodeLength, header.Number);
            exported = ReadExportedSymbols(arith, bits, parameters, all, (int)exportedCount, header.Number);
        }
        catch (InvalidDataException ex) when (!IsMalformed(ex))
        {
            throw Malformed($"the arithmetic-coded data of symbol dictionary segment {header.Number} ends before all of its symbols are decoded.");
        }

        RetainedContexts? retained = null;
        if (contextRetained)
        {
            if (++_retainedContextSets > MaxRetainedContextSets)
            {
                throw Malformed($"more than {MaxRetainedContextSets} symbol dictionaries keep their coding contexts.");
            }

            retained = new RetainedContexts(
                template,
                refinementTemplate,
                huffman ? null : arith.Mq.SaveContexts(0, GenericContextCounts[template]),
                refinement ? arith.Mq.SaveContexts(arith.RefinementOffset, RefinementContextCounts[refinementTemplate]) : null);
        }

        _symbolDictionaries[header.Number] = new SymbolDictionary(exported, retained);
    }

    /// <summary>Tests whether an exception is this decoder's own malformed-data error rather than one of the MQ decoder.</summary>
    /// <param name="exception">The exception.</param>
    /// <returns><see langword="true"/> for an error made by <see cref="Malformed"/>.</returns>
    private static bool IsMalformed(InvalidDataException exception) =>
        exception.Message.StartsWith("Invalid JBIG2 data: ", StringComparison.Ordinal);

    /// <summary>
    ///     Gets the number of bits that number a count of symbols (<c>ceil(log2(count))</c>, 0 for a count of 0 or 1):
    ///     the length of the symbol ID of the arithmetic coding (SBSYMCODELEN).
    /// </summary>
    /// <param name="count">The number of symbols.</param>
    /// <returns>The number of bits.</returns>
    private static int CodeLength(long count)
    {
        var bits = 0;
        while ((1L << bits) < count)
        {
            bits++;
        }

        return bits;
    }

    /// <summary>Selects the Huffman tables of a symbol dictionary from its flags (T.88 section 7.4.2.1.6).</summary>
    private static SymbolDictionaryParameters ReadSymbolDictionaryTables(
        int flags,
        bool huffman,
        bool refinement,
        int template,
        int refinementTemplate,
        int[] adaptive,
        int[] refinementAdaptive,
        Queue<Jbig2HuffmanTable> referredTables,
        uint number)
    {
        Jbig2HuffmanTable? deltaHeight = null;
        Jbig2HuffmanTable? deltaWidth = null;
        Jbig2HuffmanTable? bitmapSize = null;
        Jbig2HuffmanTable? aggregateInstances = null;
        if (huffman)
        {
            deltaHeight = SelectTable(((flags >> 2) & 3) switch { 0 => 4, 1 => 5, 3 => 0, _ => -1 }, referredTables, number, "height class delta");
            deltaWidth = SelectTable(((flags >> 4) & 3) switch { 0 => 2, 1 => 3, 3 => 0, _ => -1 }, referredTables, number, "symbol width delta");
            bitmapSize = SelectTable((flags & 0x0040) != 0 ? 0 : 1, referredTables, number, "bitmap size");
            aggregateInstances = SelectTable((flags & 0x0080) != 0 ? 0 : 1, referredTables, number, "aggregate instance count");
        }

        return new SymbolDictionaryParameters(huffman, refinement, template, refinementTemplate, adaptive, refinementAdaptive, deltaHeight, deltaWidth, bitmapSize, aggregateInstances);
    }

    /// <summary>
    ///     Gives the Huffman table a header selection names: a standard table, or (selection 0) the next user-defined table
    ///     among the referred-to segments.
    /// </summary>
    /// <param name="standard">The standard table number (1 to 15), 0 for a user-defined table, or -1 for an undefined selection.</param>
    /// <param name="referredTables">The user-defined tables the segment refers to, in order, not yet used.</param>
    /// <param name="number">The segment number, for the message.</param>
    /// <param name="what">What the table is for, for the message.</param>
    /// <returns>The table.</returns>
    /// <exception cref="InvalidDataException">Thrown when the selection is undefined or the segment refers to no table for it.</exception>
    private static Jbig2HuffmanTable SelectTable(int standard, Queue<Jbig2HuffmanTable> referredTables, uint number, string what)
    {
        if (standard < 0)
        {
            throw Malformed($"segment {number} selects an undefined Huffman table for the {what}.");
        }

        if (standard > 0)
        {
            return Jbig2HuffmanTable.Standard(standard);
        }

        if (!referredTables.TryDequeue(out var table))
        {
            throw Malformed($"segment {number} selects a user-defined Huffman table for the {what}, but does not refer to enough code tables.");
        }

        return table;
    }

    /// <summary>Sets the contexts of a dictionary to those the last dictionary it refers to retained (T.88 section 7.4.2.2).</summary>
    private static void RestoreRetainedContexts(Jbig2ArithmeticState arith, List<SymbolDictionary> inputs, SymbolDictionaryParameters parameters, uint number)
    {
        var retained = inputs.Count > 0 ? inputs[^1].Retained : null;
        if (retained is null)
        {
            throw Malformed($"symbol dictionary segment {number} uses the coding contexts of the last dictionary it refers to, which kept none.");
        }

        if (!parameters.Huffman)
        {
            if (retained.Generic is not { } generic || retained.GenericTemplate != parameters.Template)
            {
                throw Malformed($"symbol dictionary segment {number} uses generic contexts that the last dictionary it refers to did not keep for template {parameters.Template}.");
            }

            arith.Mq.RestoreContexts(0, generic);
        }

        if (parameters.Refinement)
        {
            if (retained.Refinement is not { } refinement || retained.RefinementTemplate != parameters.RefinementTemplate)
            {
                throw Malformed($"symbol dictionary segment {number} uses refinement contexts that the last dictionary it refers to did not keep for its template.");
            }

            arith.Mq.RestoreContexts(arith.RefinementOffset, refinement);
        }
    }

    /// <summary>
    ///     Decodes the new symbols of a dictionary, height class by height class (T.88 section 6.5.5), appending them to
    ///     <paramref name="all"/> behind the input symbols.
    /// </summary>
    private void DecodeNewSymbols(
        byte[] data,
        SymbolDictionaryParameters p,
        Jbig2ArithmeticState arith,
        Jbig2BitReader? bits,
        List<Jbig2Bitmap> all,
        int newCount,
        int symbolCodeLength,
        uint number)
    {
        var widths = p.Huffman && !p.Refinement ? new int[newCount] : [];
        var decoded = 0;
        long height = 0;

        // A height class holds at least one symbol in a sensible stream; empty ones are tolerated in a bounded number so
        // that a stream of nothing but empty classes cannot loop for ever
        var classes = 0L;
        while (decoded < newCount)
        {
            if (++classes > (2L * newCount) + 1)
            {
                throw Malformed($"symbol dictionary segment {number} has more height classes than it can have symbols.");
            }

            var deltaHeight = p.Huffman ? p.DeltaHeight!.Decode(bits!) : arith.DecodeInteger(Jbig2ArithmeticState.IntegerProcedure.DeltaHeight);
            RequireValue(deltaHeight, "a height class delta", number);
            height += deltaHeight;
            if (height < 0 || height > _limits.MaxHeight)
            {
                throw Malformed($"symbol dictionary segment {number} has a height class of {height} rows; the limit is {_limits.MaxHeight}.");
            }

            long symbolWidth = 0;
            long totalWidth = 0;
            var firstInClass = decoded;
            while (true)
            {
                var deltaWidth = p.Huffman ? p.DeltaWidth!.Decode(bits!) : arith.DecodeInteger(Jbig2ArithmeticState.IntegerProcedure.DeltaWidth);
                if (deltaWidth == Jbig2ArithmeticState.OutOfBand)
                {
                    break;
                }

                if (decoded >= newCount)
                {
                    throw Malformed($"symbol dictionary segment {number} defines more symbols than the {newCount} it declares.");
                }

                symbolWidth += deltaWidth;
                if (symbolWidth < 0 || symbolWidth > _limits.MaxWidth)
                {
                    throw Malformed($"symbol dictionary segment {number} has a symbol {symbolWidth} pixels wide; the limit is {_limits.MaxWidth}.");
                }

                totalWidth += symbolWidth;
                ChargeSymbol(symbolWidth, height, number);
                if (p.Huffman && !p.Refinement)
                {
                    // Huffman symbols without refinement are coded together per height class: only the width is known yet
                    widths[decoded] = (int)symbolWidth;
                }
                else
                {
                    all.Add(p.Refinement
                        ? DecodeRefinedSymbol(data, p, arith, bits, all, (int)symbolWidth, (int)height, symbolCodeLength, number)
                        : DecodeDirectSymbol(arith, p, (int)symbolWidth, (int)height));
                }

                decoded++;
            }

            if (p.Huffman && !p.Refinement)
            {
                DecodeCollectiveBitmap(data, p, bits!, all, widths, firstInClass, decoded, totalWidth, (int)height, number);
            }
        }
    }

    /// <summary>Checks that a decoded number is not the out-of-band value.</summary>
    private static void RequireValue(long value, string what, uint number)
    {
        if (value == Jbig2ArithmeticState.OutOfBand)
        {
            throw Malformed($"segment {number} has an out-of-band value where {what} is needed.");
        }
    }

    /// <summary>
    ///     Charges the pixels of a symbol (and its decoding work) before its bitmap is allocated, and checks its size.
    /// </summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="number">The segment number, for the message.</param>
    /// <exception cref="InvalidDataException">Thrown when the symbol is over a size limit or the budgets are spent.</exception>
    private void ChargeSymbol(long width, long height, uint number)
    {
        CheckBitmapSize(width, height, $"symbol of segment {number}");
        _symbolPixels += width * height;
        if (_symbolPixels > _limits.MaxSymbolPixels)
        {
            throw Malformed($"the symbols to decode total more than the limit of {_limits.MaxSymbolPixels} pixels.");
        }

        ChargeWork(Math.Max(1, width * height));
    }

    /// <summary>Adds to the work counter shared with the regions, failing when the total is spent.</summary>
    /// <param name="pixels">The units of work to charge: pixels, or the entries of a table or list that is built.</param>
    /// <exception cref="InvalidDataException">Thrown when the work limit is exceeded.</exception>
    private void ChargeWork(long pixels)
    {
        _regionPixels += pixels;
        if (_regionPixels > _limits.MaxRegionPixels)
        {
            throw Malformed($"the regions and symbols to decode total more than the limit of {_limits.MaxRegionPixels} pixels.");
        }
    }

    /// <summary>
    ///     Charges a user-defined table before it is parsed: at the most lines its data can hold (each takes at least its
    ///     prefix and range bits, and the lower range, upper range and out-of-band lines follow) against the budget of the
    ///     tables the stream keeps, and the same as work.
    /// </summary>
    /// <param name="data">The buffer.</param>
    /// <param name="start">The first byte of the segment data.</param>
    /// <param name="length">The data length.</param>
    /// <param name="number">The segment number, for the message.</param>
    /// <exception cref="InvalidDataException">Thrown when the tables of the stream exceed the budget or the work is spent.</exception>
    private void ChargeTable(byte[] data, int start, int length, uint number)
    {
        // A segment too short to be a table is rejected by the parser
        if (length < 9)
        {
            return;
        }

        var bitsPerLine = (((data[start] >> 1) & 7) + 1) + (((data[start] >> 4) & 7) + 1);
        var lines = Math.Min(((long)(length - 9) * 8 / bitsPerLine) + 3, _limits.MaxHuffmanTableLines);
        _retainedTableLines += lines;
        if (_retainedTableLines > _limits.MaxRetainedTableLines)
        {
            throw Malformed($"code table segment {number} brings the lines of the code tables over the limit of {_limits.MaxRetainedTableLines}.");
        }

        ChargeWork(lines);
    }

    /// <summary>Charges the symbols a dictionary keeps (those it defines and those it exports) before they are decoded.</summary>
    /// <param name="count">The number of symbols.</param>
    /// <param name="number">The segment number, for the message.</param>
    /// <exception cref="InvalidDataException">Thrown when the symbols of the stream's dictionaries exceed the budget.</exception>
    private void ChargeRetainedSymbols(long count, uint number)
    {
        _retainedSymbols += count;
        if (_retainedSymbols > _limits.MaxRetainedSymbols)
        {
            throw Malformed($"symbol dictionary segment {number} brings the symbols of the dictionaries over the limit of {_limits.MaxRetainedSymbols}.");
        }
    }

    /// <summary>Decodes a symbol bitmap coded as a generic region with the dictionary's template and its shared contexts (T.88 section 6.5.8.1).</summary>
    private static Jbig2Bitmap DecodeDirectSymbol(Jbig2ArithmeticState arith, SymbolDictionaryParameters p, int width, int height)
    {
        var bitmap = new Jbig2Bitmap(width, height, false);
        DecodeArithmeticRows(arith.Mq, bitmap, GenericTemplates[p.Template], false, p.Adaptive);
        return bitmap;
    }

    /// <summary>
    ///     Decodes a symbol that refines or aggregates other symbols (T.88 section 6.5.8.2): either a refinement of one
    ///     earlier symbol, or a small text region of several.
    /// </summary>
    private Jbig2Bitmap DecodeRefinedSymbol(
        byte[] data,
        SymbolDictionaryParameters p,
        Jbig2ArithmeticState arith,
        Jbig2BitReader? bits,
        List<Jbig2Bitmap> all,
        int width,
        int height,
        int symbolCodeLength,
        uint number)
    {
        var instances = p.Huffman ? p.AggregateInstances!.Decode(bits!) : arith.DecodeInteger(Jbig2ArithmeticState.IntegerProcedure.AggregateInstances);
        RequireValue(instances, "the instance count of an aggregate symbol", number);
        if (instances < 1 || instances > _limits.MaxTextInstances)
        {
            throw Malformed($"symbol dictionary segment {number} has an aggregate symbol of {instances} instances; the limit is {_limits.MaxTextInstances}.");
        }

        if (instances > 1)
        {
            // An aggregate: a text region of the symbols so far, with the fixed parameters of table 17
            var text = new TextRegionParameters
            {
                Huffman = p.Huffman,
                Refine = true,
                Width = width,
                Height = height,
                InstanceCount = (int)instances,
                Symbols = all,
                SymbolCodeLength = symbolCodeLength,
                RefinementTemplate = p.RefinementTemplate,
                RefinementAdaptive = p.RefinementAdaptive,
                ReferenceCorner = CornerTopLeft,
                FirstS = Jbig2HuffmanTable.Standard(6),
                DeltaS = Jbig2HuffmanTable.Standard(8),
                DeltaT = Jbig2HuffmanTable.Standard(11),
                RefinementDeltaWidth = Jbig2HuffmanTable.Standard(15),
                RefinementDeltaHeight = Jbig2HuffmanTable.Standard(15),
                RefinementDeltaX = Jbig2HuffmanTable.Standard(15),
                RefinementDeltaY = Jbig2HuffmanTable.Standard(15),
                RefinementSize = Jbig2HuffmanTable.Standard(1),
            };
            return DecodeTextRegionBitmap(data, text, arith, bits, number);
        }

        // A single refined symbol: the ID of the symbol to refine and the offset of the refinement
        var id = p.Huffman ? (int)bits!.ReadBits(symbolCodeLength) : arith.DecodeSymbolId();
        var deltaX = p.Huffman ? Jbig2HuffmanTable.Standard(15).Decode(bits!) : arith.DecodeInteger(Jbig2ArithmeticState.IntegerProcedure.RefinementDeltaX);
        var deltaY = p.Huffman ? Jbig2HuffmanTable.Standard(15).Decode(bits!) : arith.DecodeInteger(Jbig2ArithmeticState.IntegerProcedure.RefinementDeltaY);
        RequireValue(deltaX, "a refinement offset", number);
        RequireValue(deltaY, "a refinement offset", number);
        if (id >= all.Count)
        {
            throw Malformed($"symbol dictionary segment {number} refines symbol {id}, but only {all.Count} symbols are defined.");
        }

        if (p.Huffman)
        {
            return DecodeHuffmanRefinement(data, arith, bits!, Jbig2HuffmanTable.Standard(1), width, height, p.RefinementTemplate, all[id], deltaX, deltaY, p.RefinementAdaptive);
        }

        return DecodeRefinement(arith.Mq, arith.RefinementOffset, width, height, p.RefinementTemplate, all[id], deltaX, deltaY, false, p.RefinementAdaptive);
    }

    /// <summary>
    ///     Decodes a refinement in a Huffman-coded stream: its size in bytes is read first, the arithmetic decoder is started on
    ///     those bytes (with the refinement contexts of the segment kept), and the reader is moved past them.
    /// </summary>
    private static Jbig2Bitmap DecodeHuffmanRefinement(
        byte[] data,
        Jbig2ArithmeticState arith,
        Jbig2BitReader bits,
        Jbig2HuffmanTable sizeTable,
        int width,
        int height,
        int template,
        Jbig2Bitmap reference,
        long deltaX,
        long deltaY,
        int[] adaptive)
    {
        var size = sizeTable.Decode(bits);
        if (size == Jbig2HuffmanTable.OutOfBand)
        {
            throw Malformed("a refinement has an out-of-band size.");
        }

        bits.AlignToByte();
        if (size < 0 || size > bits.End - bits.BytePosition)
        {
            throw Malformed($"a refinement of {size} bytes does not fit in the data that is left.");
        }

        arith.Mq.Init(data, bits.BytePosition, (int)size, MaxArithmeticFillBytes);
        var bitmap = DecodeRefinement(arith.Mq, arith.RefinementOffset, width, height, template, reference, deltaX, deltaY, false, adaptive);
        bits.SkipBytes(size);
        return bitmap;
    }

    /// <summary>
    ///     Decodes the collective bitmap of a height class of a Huffman-coded dictionary (T.88 section 6.5.9), uncompressed
    ///     or MMR coded, and cuts it into the symbols of the class.
    /// </summary>
    private void DecodeCollectiveBitmap(
        byte[] data,
        SymbolDictionaryParameters p,
        Jbig2BitReader bits,
        List<Jbig2Bitmap> all,
        int[] widths,
        int first,
        int decoded,
        long totalWidth,
        int height,
        uint number)
    {
        var size = p.BitmapSize!.Decode(bits);
        RequireValue(size, "the size of a collective bitmap", number);
        bits.AlignToByte();

        // The bitmap holds the symbols side by side; its size is checked against the symbol pixel limit before it is allocated
        // (it may be wider than a page: a height class can hold thousands of symbols)
        if (totalWidth > int.MaxValue || totalWidth * height > _limits.MaxSymbolPixels)
        {
            throw Malformed($"symbol dictionary segment {number} has a height class of {totalWidth} x {height} pixels; the symbol limit is {_limits.MaxSymbolPixels} pixels.");
        }

        ChargeWork(Math.Max(1, totalWidth * height));
        Jbig2Bitmap collective;
        if (size == 0)
        {
            // Uncompressed: the rows, each padded to a whole number of bytes
            var stride = (totalWidth + 7) >> 3;
            var bytes = stride * height;
            if (bytes > bits.End - bits.BytePosition)
            {
                throw Malformed($"symbol dictionary segment {number} is truncated in an uncompressed collective bitmap.");
            }

            collective = new Jbig2Bitmap((int)totalWidth, height, false);
            for (var y = 0; y < height; y++)
            {
                Buffer.BlockCopy(data, bits.BytePosition + (int)(y * stride), collective.Data, y * collective.Stride, collective.Stride);
            }

            MaskPadding(collective);
            bits.SkipBytes(bytes);
        }
        else
        {
            if (size < 0 || size > bits.End - bits.BytePosition)
            {
                throw Malformed($"symbol dictionary segment {number} has a collective bitmap of {size} bytes that does not fit in the data that is left.");
            }

            collective = totalWidth == 0 || height == 0
                ? new Jbig2Bitmap((int)totalWidth, height, false)
                : DecodeMmrGenericRegion(data, bits.BytePosition, (int)size, (int)totalWidth, height);
            bits.SkipBytes(size);
        }

        // Cut the symbols out of the collective bitmap
        var x = 0;
        for (var i = first; i < decoded; i++)
        {
            var symbol = new Jbig2Bitmap(widths[i], height, false);
            symbol.Compose(collective, -x, 0, Jbig2Bitmap.OperatorReplace);
            all.Add(symbol);
            x += widths[i];
        }
    }

    /// <summary>Clears the padding bits of every row, which the bitmap must keep zero (an uncompressed row may carry any).</summary>
    private static void MaskPadding(Jbig2Bitmap bitmap)
    {
        var used = bitmap.Width & 7;
        if (used == 0)
        {
            return;
        }

        var mask = (byte)(0xFF << (8 - used));
        for (var y = 0; y < bitmap.Height; y++)
        {
            bitmap.Data[(y * bitmap.Stride) + bitmap.Stride - 1] &= mask;
        }
    }

    /// <summary>
    ///     Reads the run lengths of the export flags (T.88 section 6.5.10) and gathers the exported symbols: runs
    ///     alternately of symbols that are not exported and of symbols that are, over the input and new symbols.
    /// </summary>
    private static Jbig2Bitmap[] ReadExportedSymbols(
        Jbig2ArithmeticState arith,
        Jbig2BitReader? bits,
        SymbolDictionaryParameters p,
        List<Jbig2Bitmap> all,
        int exportedCount,
        uint number)
    {
        var total = all.Count;
        var exported = new Jbig2Bitmap[exportedCount];
        var found = 0;
        var index = 0;
        var export = false;
        var runs = 0;
        while (index < total)
        {
            // Every run but the first is at least one symbol in a sensible stream; the bound keeps hostile zero runs from looping
            if (++runs > total + 1)
            {
                throw Malformed($"symbol dictionary segment {number} has more export runs than symbols.");
            }

            var run = p.Huffman ? Jbig2HuffmanTable.Standard(1).Decode(bits!) : arith.DecodeInteger(Jbig2ArithmeticState.IntegerProcedure.ExportRun);
            RequireValue(run, "an export run length", number);
            if (run < 0 || run > total - index)
            {
                throw Malformed($"symbol dictionary segment {number} has an export run of {run} symbols with only {total - index} left.");
            }

            for (var i = 0; i < run; i++)
            {
                if (export)
                {
                    if (found >= exportedCount)
                    {
                        throw Malformed($"symbol dictionary segment {number} exports more symbols than the {exportedCount} it declares.");
                    }

                    exported[found++] = all[index];
                }

                index++;
            }

            export = !export;
        }

        if (found != exportedCount)
        {
            throw Malformed($"symbol dictionary segment {number} exports {found} symbols, not the {exportedCount} it declares.");
        }

        return exported;
    }
}
