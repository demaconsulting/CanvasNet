namespace DemaConsulting.CanvasNet.Codecs;

internal sealed partial class Jbig2Decoder
{
    /// <summary>The segment type of an immediate text region.</summary>
    private const int TypeImmediateTextRegion = 6;

    /// <summary>The segment type of an immediate lossless text region.</summary>
    private const int TypeImmediateLosslessTextRegion = 7;

    /// <summary>The reference corner value of the top left corner (REFCORNER 1); bit 0 is set for the top corners, bit 1 for the right ones.</summary>
    private const int CornerTopLeft = 1;

    /// <summary>
    ///     Everything the text region decoding procedure (T.88 section 6.4) needs: the parameters of table 9, which a text
    ///     region segment reads from its header and a symbol dictionary fixes for its aggregate symbols (table 17).
    /// </summary>
    private sealed class TextRegionParameters
    {
        /// <summary>Gets or sets whether the numbers are Huffman coded (SBHUFF) rather than arithmetic coded.</summary>
        public bool Huffman { get; set; }

        /// <summary>Gets or sets whether instances may be refined (SBREFINE).</summary>
        public bool Refine { get; set; }

        /// <summary>Gets or sets the region width (SBW).</summary>
        public int Width { get; set; }

        /// <summary>Gets or sets the region height (SBH).</summary>
        public int Height { get; set; }

        /// <summary>Gets or sets the number of symbol instances (SBNUMINSTANCES).</summary>
        public int InstanceCount { get; set; }

        /// <summary>Gets or sets the base-2 logarithm of the strip size (LOGSBSTRIPS), 0 to 3.</summary>
        public int LogStrips { get; set; }

        /// <summary>Gets or sets the symbols the instances are drawn from (SBSYMS); only those present when the ID is decoded may be used.</summary>
        public IReadOnlyList<Jbig2Bitmap> Symbols { get; set; } = [];

        /// <summary>Gets or sets the number of bits of an arithmetic or fixed-length symbol ID (SBSYMCODELEN).</summary>
        public int SymbolCodeLength { get; set; }

        /// <summary>Gets or sets the Huffman table of the symbol IDs, or <see langword="null"/> to read fixed-length IDs.</summary>
        public Jbig2HuffmanTable? SymbolCodes { get; set; }

        /// <summary>Gets or sets whether the region starts black (SBDEFPIXEL).</summary>
        public bool DefaultPixel { get; set; }

        /// <summary>Gets or sets the operator that draws an instance onto the region (SBCOMBOP), 0 to 3.</summary>
        public int CombinationOperator { get; set; }

        /// <summary>Gets or sets whether the S coordinate is the vertical one (TRANSPOSED).</summary>
        public bool Transposed { get; set; }

        /// <summary>Gets or sets the corner of an instance its coordinates refer to (REFCORNER): 0 bottom left, 1 top left, 2 bottom right, 3 top right.</summary>
        public int ReferenceCorner { get; set; }

        /// <summary>Gets or sets the offset added to every S delta (SBDSOFFSET).</summary>
        public int DeltaSOffset { get; set; }

        /// <summary>Gets or sets the refinement template (SBRTEMPLATE).</summary>
        public int RefinementTemplate { get; set; }

        /// <summary>Gets or sets the adaptive refinement pixels (SBRAT).</summary>
        public int[] RefinementAdaptive { get; set; } = NominalRefinementAdaptive;

        /// <summary>Gets or sets the table of the first S deltas of strips (SBHUFFFS).</summary>
        public Jbig2HuffmanTable? FirstS { get; set; }

        /// <summary>Gets or sets the table of the S deltas within a strip (SBHUFFDS).</summary>
        public Jbig2HuffmanTable? DeltaS { get; set; }

        /// <summary>Gets or sets the table of the strip T deltas (SBHUFFDT).</summary>
        public Jbig2HuffmanTable? DeltaT { get; set; }

        /// <summary>Gets or sets the table of the width deltas of refined instances (SBHUFFRDW).</summary>
        public Jbig2HuffmanTable? RefinementDeltaWidth { get; set; }

        /// <summary>Gets or sets the table of the height deltas of refined instances (SBHUFFRDH).</summary>
        public Jbig2HuffmanTable? RefinementDeltaHeight { get; set; }

        /// <summary>Gets or sets the table of the X offsets of refined instances (SBHUFFRDX).</summary>
        public Jbig2HuffmanTable? RefinementDeltaX { get; set; }

        /// <summary>Gets or sets the table of the Y offsets of refined instances (SBHUFFRDY).</summary>
        public Jbig2HuffmanTable? RefinementDeltaY { get; set; }

        /// <summary>Gets or sets the table of the byte sizes of refined instances (SBHUFFRSIZE).</summary>
        public Jbig2HuffmanTable? RefinementSize { get; set; }
    }

    /// <summary>
    ///     Decodes a text region segment (types 4, 6 and 7; T.88 sections 7.4.3 and 6.4): the symbol instances of the
    ///     dictionaries it refers to, placed in strips, drawn onto a region that is combined onto the page (types 6 and 7)
    ///     or kept for a later refinement (type 4).
    /// </summary>
    /// <param name="data">The buffer.</param>
    /// <param name="start">The first byte of the segment data.</param>
    /// <param name="length">The data length.</param>
    /// <param name="header">The segment header; its referred-to segments are the symbol dictionaries and the user-defined tables.</param>
    /// <exception cref="InvalidDataException">Thrown for malformed data or when a limit is exceeded.</exception>
    private void DecodeTextRegionSegment(byte[] data, int start, int length, SegmentHeader header)
    {
        const string what = "text region";
        _ = _page ?? throw Malformed($"{what} segment {header.Number} comes before the page information.");
        var end = start + length;

        // The region information, the flags and the counts that follow it (T.88 section 7.4.3.1)
        var info = ReadRegionInformation(data, start, length, header, what, RegionInformationLength + 2);
        var position = start + RegionInformationLength;
        var flags = (data[position] << 8) | data[position + 1];
        position += 2;
        var huffman = (flags & 0x0001) != 0;
        var refine = (flags & 0x0002) != 0;
        var refinementTemplate = (flags >> 15) & 1;
        var deltaSOffset = (flags >> 10) & 0x1F;
        if (deltaSOffset >= 16)
        {
            deltaSOffset -= 32;
        }

        var huffmanFlags = 0;
        if (huffman)
        {
            if (position + 2 > end)
            {
                throw Malformed($"{what} segment {header.Number} is truncated in its Huffman flags.");
            }

            huffmanFlags = (data[position] << 8) | data[position + 1];
            position += 2;
            if ((huffmanFlags & 0x8000) != 0)
            {
                throw Malformed($"{what} segment {header.Number} sets a reserved Huffman flag bit.");
            }
        }

        ChargeRegion(info.Width, info.Height, header.Number, what);
        var refinementAdaptive = NominalRefinementAdaptive;
        if (refine && refinementTemplate == 0)
        {
            refinementAdaptive = ReadRefinementAdaptivePixels(data, position, end, header.Number);
            position += 4;
        }

        if (position + 4 > end)
        {
            throw Malformed($"{what} segment {header.Number} is truncated in its instance count.");
        }

        var instanceCount = ReadUInt32(data, position);
        position += 4;
        if (instanceCount > _limits.MaxTextInstances)
        {
            throw Malformed($"{what} segment {header.Number} has {instanceCount} symbol instances; the limit is {_limits.MaxTextInstances}.");
        }

        // The symbols are those the referred-to dictionaries export, in order; the code tables are used in the order the flags select them
        var symbols = new List<Jbig2Bitmap>();
        var referredTables = new Queue<Jbig2HuffmanTable>();
        foreach (var referred in header.Referred)
        {
            if (_symbolDictionaries.TryGetValue(referred, out var dictionary))
            {
                if ((long)symbols.Count + dictionary.Symbols.Length > _limits.MaxSymbols)
                {
                    throw Malformed($"{what} segment {header.Number} refers to more than the limit of {_limits.MaxSymbols} symbols.");
                }

                // Gathering the symbols of the dictionaries copies one entry per symbol, for every text region
                ChargeWork(dictionary.Symbols.Length);
                symbols.AddRange(dictionary.Symbols);
            }
            else if (_customTables.TryGetValue(referred, out var table))
            {
                referredTables.Enqueue(table);
            }
            else
            {
                throw Malformed($"{what} segment {header.Number} refers to segment {referred}, which is neither a symbol dictionary nor a code table.");
            }
        }

        var parameters = new TextRegionParameters
        {
            Huffman = huffman,
            Refine = refine,
            Width = (int)info.Width,
            Height = (int)info.Height,
            InstanceCount = (int)instanceCount,
            LogStrips = (flags >> 2) & 3,
            Symbols = symbols,
            SymbolCodeLength = CodeLength(symbols.Count),
            ReferenceCorner = (flags >> 4) & 3,
            Transposed = (flags & 0x0040) != 0,
            CombinationOperator = (flags >> 7) & 3,
            DefaultPixel = (flags & 0x0200) != 0,
            DeltaSOffset = deltaSOffset,
            RefinementTemplate = refinementTemplate,
            RefinementAdaptive = refinementAdaptive,
        };

        // The refinement contexts (and, for arithmetic coding, the integer and symbol ID contexts) live in the arithmetic state
        var arith = new Jbig2ArithmeticState(0, refine ? RefinementContextCounts[refinementTemplate] : 0, huffman ? 0 : parameters.SymbolCodeLength);
        Jbig2Bitmap region;
        try
        {
            Jbig2BitReader? bits = null;
            if (huffman)
            {
                SelectTextRegionTables(parameters, huffmanFlags, referredTables, header.Number);
                bits = new Jbig2BitReader(data, position, end - position);

                // Building the symbol ID table takes work in proportion to the symbols, however short the region's data
                ChargeWork(symbols.Count + 35L);
                parameters.SymbolCodes = ReadSymbolCodeTable(bits, symbols.Count);
            }
            else
            {
                arith.Mq.Init(data, position, end - position, MaxArithmeticFillBytes);
            }

            region = DecodeTextRegionBitmap(data, parameters, arith, bits, header.Number);
        }
        catch (InvalidDataException ex) when (!IsMalformed(ex))
        {
            throw Malformed($"the arithmetic-coded data of text region segment {header.Number} ends before all of its symbol instances are decoded.");
        }

        if (header.Type == TypeIntermediateTextRegion)
        {
            _intermediateRegions[header.Number] = region;
            return;
        }

        ComposeRegion(region, info.X, info.Y, info.CombinationOperator, header.Number, what);
    }

    /// <summary>Selects the Huffman tables of a text region from its Huffman flags (T.88 section 7.4.3.1.2).</summary>
    private static void SelectTextRegionTables(TextRegionParameters p, int flags, Queue<Jbig2HuffmanTable> referredTables, uint number)
    {
        // The user-defined tables are taken in the order FS, DS, DT, RDW, RDH, RDX, RDY, RSIZE
        p.FirstS = SelectTable((flags & 3) switch { 0 => 6, 1 => 7, 3 => 0, _ => -1 }, referredTables, number, "first S delta");
        p.DeltaS = SelectTable(((flags >> 2) & 3) switch { 0 => 8, 1 => 9, 2 => 10, _ => 0 }, referredTables, number, "S delta");
        p.DeltaT = SelectTable(((flags >> 4) & 3) switch { 0 => 11, 1 => 12, 2 => 13, _ => 0 }, referredTables, number, "T delta");
        p.RefinementDeltaWidth = SelectTable(((flags >> 6) & 3) switch { 0 => 14, 1 => 15, 3 => 0, _ => -1 }, referredTables, number, "refinement width delta");
        p.RefinementDeltaHeight = SelectTable(((flags >> 8) & 3) switch { 0 => 14, 1 => 15, 3 => 0, _ => -1 }, referredTables, number, "refinement height delta");
        p.RefinementDeltaX = SelectTable(((flags >> 10) & 3) switch { 0 => 14, 1 => 15, 3 => 0, _ => -1 }, referredTables, number, "refinement X offset");
        p.RefinementDeltaY = SelectTable(((flags >> 12) & 3) switch { 0 => 14, 1 => 15, 3 => 0, _ => -1 }, referredTables, number, "refinement Y offset");
        p.RefinementSize = SelectTable((flags & 0x4000) != 0 ? 0 : 1, referredTables, number, "refinement size");
    }

    /// <summary>
    ///     Reads the symbol ID Huffman table of a text region (T.88 section 7.4.3.1.7): the code lengths of 35 run codes, then the
    ///     code length of every symbol coded with those, with runs of equal and of zero lengths.
    /// </summary>
    /// <param name="bits">The reader, at the start of the table; left at the next byte boundary after it.</param>
    /// <param name="symbolCount">The number of symbols (SBNUMSYMS), already bounded by the limit.</param>
    /// <returns>The table that decodes to symbol numbers.</returns>
    /// <exception cref="InvalidDataException">Thrown when the table is truncated, repeats a length that does not exist, or its lengths are not a prefix code.</exception>
    internal static Jbig2HuffmanTable ReadSymbolCodeTable(Jbig2BitReader bits, int symbolCount)
    {
        // The 35 run codes: 0 to 31 are code lengths, 32 repeats the previous length, 33 and 34 repeat zero
        var runLengths = new int[35];
        for (var i = 0; i < runLengths.Length; i++)
        {
            runLengths[i] = (int)bits.ReadBits(4);
        }

        var runCodes = Jbig2HuffmanTable.FromCodeLengths(runLengths);
        var lengths = new int[symbolCount];
        var index = 0;
        while (index < symbolCount)
        {
            var code = (int)runCodes.Decode(bits);
            if (code < 32)
            {
                lengths[index++] = code;
                continue;
            }

            int repeat;
            var value = 0;
            switch (code)
            {
                case 32:
                    if (index == 0)
                    {
                        throw Malformed("the symbol ID code lengths repeat a previous length before the first one.");
                    }

                    repeat = (int)bits.ReadBits(2) + 3;
                    value = lengths[index - 1];
                    break;
                case 33:
                    repeat = (int)bits.ReadBits(3) + 3;
                    break;
                default:
                    repeat = (int)bits.ReadBits(7) + 11;
                    break;
            }

            if (repeat > symbolCount - index)
            {
                throw Malformed("a run of the symbol ID code lengths reaches past the last symbol.");
            }

            Array.Fill(lengths, value, index, repeat);
            index += repeat;
        }

        bits.AlignToByte();
        return Jbig2HuffmanTable.FromCodeLengths(lengths);
    }

    /// <summary>
    ///     Draws the symbol instances of a text region onto a bitmap (T.88 section 6.4.5): strips of instances, each
    ///     placed by its S and T coordinates relative to the reference corner, optionally refined first.
    /// </summary>
    /// <param name="data">The buffer holding the segment (the refinements of Huffman coding are arithmetic-coded inside it).</param>
    /// <param name="p">The parameters.</param>
    /// <param name="arith">The arithmetic state; its decoder is started on the data for arithmetic coding, and holds the refinement contexts either way.</param>
    /// <param name="bits">The Huffman reader, or <see langword="null"/> for arithmetic coding.</param>
    /// <param name="number">The segment number, for the messages.</param>
    /// <returns>The region bitmap.</returns>
    /// <exception cref="InvalidDataException">Thrown for malformed data or when a limit is exceeded.</exception>
    private Jbig2Bitmap DecodeTextRegionBitmap(byte[] data, TextRegionParameters p, Jbig2ArithmeticState arith, Jbig2BitReader? bits, uint number)
    {
        var region = new Jbig2Bitmap(p.Width, p.Height, p.DefaultPixel);
        var strips = 1 << p.LogStrips;
        var corner = p.ReferenceCorner;
        var right = (corner & 2) != 0;
        var top = (corner & 1) != 0;

        // The first strip's T is the (negated) initial delta, in units of the strip size
        long stripT = -ReadNumber(p.DeltaT, Jbig2ArithmeticState.IntegerProcedure.DeltaT, arith, bits, "a strip delta", number) * strips;
        long firstS = 0;
        var instances = 0;
        while (instances < p.InstanceCount)
        {
            stripT += ReadNumber(p.DeltaT, Jbig2ArithmeticState.IntegerProcedure.DeltaT, arith, bits, "a strip delta", number) * strips;
            firstS += ReadNumber(p.FirstS, Jbig2ArithmeticState.IntegerProcedure.FirstS, arith, bits, "the first S delta of a strip", number);
            var currentS = firstS;

            // The instances of one strip, ended by an out-of-band S delta
            while (true)
            {
                long currentT = 0;
                if (strips > 1)
                {
                    currentT = p.Huffman
                        ? bits!.ReadBits(p.LogStrips)
                        : ReadNumber(null, Jbig2ArithmeticState.IntegerProcedure.InstanceT, arith, null, "an instance T coordinate", number);
                }

                var instanceT = stripT + currentT;
                var symbol = ReadInstanceSymbol(data, p, arith, bits, number);
                int width = symbol.Width;
                int height = symbol.Height;

                // The reference corner decides which edge of the instance S and T name; S is advanced to the far edge first when it names a trailing one
                if (!p.Transposed && right)
                {
                    currentS += width - 1;
                }
                else if (p.Transposed && !top)
                {
                    currentS += height - 1;
                }

                long left;
                long upper;
                if (!p.Transposed)
                {
                    left = right ? currentS - (width - 1) : currentS;
                    upper = top ? instanceT : instanceT - (height - 1);
                }
                else
                {
                    left = right ? instanceT - (width - 1) : instanceT;
                    upper = top ? currentS : currentS - (height - 1);
                }

                ChargeWork(Math.Max(1, (long)width * height));
                region.Compose(symbol, left, upper, p.CombinationOperator);
                if (!p.Transposed && !right)
                {
                    currentS += width - 1;
                }
                else if (p.Transposed && top)
                {
                    currentS += height - 1;
                }

                instances++;

                // The next S delta, or the out-of-band value that ends the strip
                var deltaS = ReadSignedOrOutOfBand(p.DeltaS, Jbig2ArithmeticState.IntegerProcedure.DeltaS, arith, bits);
                if (deltaS == Jbig2ArithmeticState.OutOfBand)
                {
                    break;
                }

                if (instances >= p.InstanceCount)
                {
                    throw Malformed($"text region segment {number} has more symbol instances than the {p.InstanceCount} it declares.");
                }

                currentS += deltaS + p.DeltaSOffset;
            }
        }

        return region;
    }

    /// <summary>Reads one number of a text region: from the Huffman table when the reader is given, else with the arithmetic procedure.</summary>
    private static long ReadNumber(
        Jbig2HuffmanTable? table,
        Jbig2ArithmeticState.IntegerProcedure procedure,
        Jbig2ArithmeticState arith,
        Jbig2BitReader? bits,
        string what,
        uint number)
    {
        var value = bits is not null ? table!.Decode(bits) : arith.DecodeInteger(procedure);
        RequireValue(value, what, number);
        return value;
    }

    /// <summary>Reads a number that may be the out-of-band value.</summary>
    private static long ReadSignedOrOutOfBand(Jbig2HuffmanTable? table, Jbig2ArithmeticState.IntegerProcedure procedure, Jbig2ArithmeticState arith, Jbig2BitReader? bits) =>
        bits is not null ? table!.Decode(bits) : arith.DecodeInteger(procedure);

    /// <summary>
    ///     Reads the symbol ID of an instance and its refinement information, and gives the bitmap to draw: the symbol itself,
    ///     or the symbol refined to the size and content the refinement data describes (T.88 section 6.4.11).
    /// </summary>
    private Jbig2Bitmap ReadInstanceSymbol(byte[] data, TextRegionParameters p, Jbig2ArithmeticState arith, Jbig2BitReader? bits, uint number)
    {
        long id;
        if (!p.Huffman)
        {
            id = arith.DecodeSymbolId();
        }
        else if (p.SymbolCodes is not null)
        {
            id = p.SymbolCodes.Decode(bits!);
        }
        else
        {
            id = bits!.ReadBits(p.SymbolCodeLength);
        }

        if (id < 0 || id >= p.Symbols.Count)
        {
            throw Malformed($"segment {number} draws symbol {id}, but only {p.Symbols.Count} symbols are available.");
        }

        var symbol = p.Symbols[(int)id];
        if (!p.Refine)
        {
            return symbol;
        }

        var refined = p.Huffman ? bits!.ReadBit() : ReadNumber(null, Jbig2ArithmeticState.IntegerProcedure.RefinementFlag, arith, null, "a refinement flag", number);
        if (refined == 0)
        {
            return symbol;
        }

        if (refined != 1)
        {
            throw Malformed($"segment {number} has the refinement flag {refined}, which is not 0 or 1.");
        }

        // The size change and the offset of the refinement
        var deltaWidth = ReadNumber(p.RefinementDeltaWidth, Jbig2ArithmeticState.IntegerProcedure.RefinementDeltaWidth, arith, bits, "a refinement width delta", number);
        var deltaHeight = ReadNumber(p.RefinementDeltaHeight, Jbig2ArithmeticState.IntegerProcedure.RefinementDeltaHeight, arith, bits, "a refinement height delta", number);
        var deltaX = ReadNumber(p.RefinementDeltaX, Jbig2ArithmeticState.IntegerProcedure.RefinementDeltaX, arith, bits, "a refinement X offset", number);
        var deltaY = ReadNumber(p.RefinementDeltaY, Jbig2ArithmeticState.IntegerProcedure.RefinementDeltaY, arith, bits, "a refinement Y offset", number);
        var width = symbol.Width + deltaWidth;
        var height = symbol.Height + deltaHeight;
        if (width < 0 || width > _limits.MaxWidth || height < 0 || height > _limits.MaxHeight)
        {
            throw Malformed($"segment {number} refines a symbol to {width} x {height} pixels; the limits are {_limits.MaxWidth} x {_limits.MaxHeight}.");
        }

        // The refined bitmap is temporary (it is drawn and dropped), so it counts as work, not against the retained symbols
        CheckBitmapSize(width, height, $"refined symbol of segment {number}");
        ChargeWork(Math.Max(1, width * height));

        // The reference position: half the size change (rounded down) plus the offset
        var referenceDx = (deltaWidth >> 1) + deltaX;
        var referenceDy = (deltaHeight >> 1) + deltaY;
        if (p.Huffman)
        {
            return DecodeHuffmanRefinement(data, arith, bits!, p.RefinementSize!, (int)width, (int)height, p.RefinementTemplate, symbol, referenceDx, referenceDy, p.RefinementAdaptive);
        }

        return DecodeRefinement(arith.Mq, arith.RefinementOffset, (int)width, (int)height, p.RefinementTemplate, symbol, referenceDx, referenceDy, false, p.RefinementAdaptive);
    }
}
