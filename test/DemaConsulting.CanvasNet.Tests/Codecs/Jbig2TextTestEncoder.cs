#pragma warning disable S3776, S107, S1541, S1067, S4144, S2325

namespace DemaConsulting.CanvasNet.Tests.Codecs;

/// <summary>
///     The test-only JBIG2 encoder of symbol dictionaries, text regions and generic refinement regions, with
///     arithmetic coding and Huffman coding, written from ITU-T T.88 independently of the decoder: numbers are coded
///     with the standard tables' tabulated prefix codes (<see cref="Jbig2StandardTableData"/>), instances are placed
///     by their reference corner coordinates, and a renderer computes the bitmap a decoder has to reproduce.
/// </summary>
/// <remarks>
///     The encoder is never shipped. It lets the decoder be round-tripped across every mode (arithmetic and Huffman,
///     refinement and aggregation, corners and transposition, retained contexts) with license-clean data; independent
///     decoders confirm a selection of its streams (see the fixture README).
/// </remarks>
internal static class Jbig2TextTestEncoder
{
    /// <summary>The generic region context count the encoder's context array reserves (template 0 uses 16 bits).</summary>
    private const int GenericContexts = 1 << 16;

    /// <summary>The refinement context count the encoder's context array reserves (template 0 uses 13 bits).</summary>
    private const int RefinementContexts = 1 << 13;

    /// <summary>The number of contexts of each integer procedure.</summary>
    private const int IntegerContexts = 512;

    /// <summary>The integer procedures, in the order of their context sets.</summary>
    internal enum Proc
    {
        /// <summary>IADH.</summary>
        Dh,

        /// <summary>IADW.</summary>
        Dw,

        /// <summary>IAEX.</summary>
        Ex,

        /// <summary>IAAI.</summary>
        Ai,

        /// <summary>IADT.</summary>
        Dt,

        /// <summary>IAFS.</summary>
        Fs,

        /// <summary>IADS.</summary>
        Ds,

        /// <summary>IAIT.</summary>
        It,

        /// <summary>IARI.</summary>
        Ri,

        /// <summary>IARDW.</summary>
        Rdw,

        /// <summary>IARDH.</summary>
        Rdh,

        /// <summary>IARDX.</summary>
        Rdx,

        /// <summary>IARDY.</summary>
        Rdy,
    }

    /// <summary>A bilevel bitmap with one byte per pixel (1 is black).</summary>
    /// <param name="W">The width.</param>
    /// <param name="H">The height.</param>
    /// <param name="P">The pixels, row-major.</param>
    internal sealed record Bmp(int W, int H, byte[] P)
    {
        /// <summary>Makes a test bitmap of a kind known to <see cref="Jbig2CodecTests.Bitmap"/>.</summary>
        public static Bmp Of(string kind, int width, int height) => new(width, height, Jbig2CodecTests.Bitmap(kind, width, height));

        /// <summary>Gets a pixel, white outside the bitmap.</summary>
        public int At(long x, long y) => x < 0 || y < 0 || x >= W || y >= H ? 0 : P[(int)((y * W) + x)];
    }

    /// <summary>One symbol instance of a text region.</summary>
    /// <param name="Id">The symbol number.</param>
    /// <param name="S">The S coordinate of the reference corner (SI).</param>
    /// <param name="CurT">The T offset within the strip (CURT), 0 to the strip size minus 1.</param>
    /// <param name="Refined">The refined bitmap, or <see langword="null"/> for the symbol itself.</param>
    /// <param name="Rdx">The refinement offset RDX.</param>
    /// <param name="Rdy">The refinement offset RDY.</param>
    internal sealed record Instance(int Id, long S, int CurT = 0, Bmp? Refined = null, int Rdx = 0, int Rdy = 0);

    /// <summary>A strip of a text region.</summary>
    /// <param name="T">The strip's T coordinate; a multiple of the strip size.</param>
    /// <param name="Instances">The instances in coding order.</param>
    internal sealed record Strip(long T, IReadOnlyList<Instance> Instances);

    /// <summary>The options of a text region (T.88 table 9).</summary>
    internal sealed record TextOptions(
        bool Huffman = false,
        bool Refine = false,
        int LogStrips = 0,
        int Corner = 1,
        bool Transposed = false,
        int Op = 0,
        bool DefPixel = false,
        int DsOffset = 0,
        int RefTemplate = 0,
        (int X, int Y)[]? RefAdaptive = null,
        int InitialT = 0,
        int FsSel = 0,
        int DsSel = 0,
        int DtSel = 0,
        int RdwSel = 0,
        int RdhSel = 0,
        int RdxSel = 0,
        int RdySel = 0,
        bool RsizeCustom = false,
        IReadOnlyList<HuffTable>? CustomTables = null,
        int[]? IdLengths = null);

    /// <summary>A Huffman table that can code numbers: lines with explicit prefix codes.</summary>
    internal sealed class HuffTable
    {
        /// <summary>Initializes a table from lines with their codes.</summary>
        public HuffTable((long Low, int Prefix, int Range, int Code, char Kind)[] lines) => Lines = lines;

        /// <summary>Gets the lines (low value, prefix length, range bits, code, kind N/L/U/O).</summary>
        public (long Low, int Prefix, int Range, int Code, char Kind)[] Lines { get; }

        /// <summary>Gets a standard table.</summary>
        public static HuffTable Standard(int number) => new(Jbig2StandardTableData.Table(number));

        /// <summary>
        ///     Builds a user-defined table with canonical prefix codes assigned by this test's own implementation of T.88
        ///     section B.3.
        /// </summary>
        /// <param name="low">The lowest value (HTLOW).</param>
        /// <param name="normal">The prefix length and range bits of each normal line, from <paramref name="low"/> up.</param>
        /// <param name="lowerPrefix">The prefix length of the lower range line.</param>
        /// <param name="upperPrefix">The prefix length of the upper range line.</param>
        /// <param name="oobPrefix">The prefix length of the out-of-band line, or <see langword="null"/> for a table without one.</param>
        public static HuffTable Custom(long low, (int Prefix, int Range)[] normal, int lowerPrefix, int upperPrefix, int? oobPrefix)
        {
            var lines = new List<(long, int, int, int, char)>();
            var cur = low;
            foreach (var (prefix, range) in normal)
            {
                lines.Add((cur, prefix, range, 0, 'N'));
                cur += 1L << range;
            }

            lines.Add((low - 1, lowerPrefix, 32, 0, 'L'));
            lines.Add((cur, upperPrefix, 32, 0, 'U'));
            if (oobPrefix is { } oob)
            {
                lines.Add((0, oob, 0, 0, 'O'));
            }

            return new HuffTable(AssignCodes([.. lines]));
        }

        /// <summary>Builds a table of the values 0 to n-1 with the given prefix lengths and no range bits.</summary>
        public static HuffTable FromLengths(int[] lengths)
        {
            var lines = new (long, int, int, int, char)[lengths.Length];
            for (var i = 0; i < lengths.Length; i++)
            {
                lines[i] = (i, lengths[i], 0, 0, 'N');
            }

            return new HuffTable(AssignCodes(lines));
        }

        /// <summary>Gets the segment data of the code table segment (type 53) that defines a table built with <see cref="Custom"/>.</summary>
        public byte[] SegmentData()
        {
            var normal = Lines.Where(l => l.Kind == 'N').ToArray();
            var lower = Lines.Single(l => l.Kind == 'L');
            var upper = Lines.Single(l => l.Kind == 'U');
            var oob = Lines.Where(l => l.Kind == 'O').ToArray();
            var low = normal.Length > 0 ? normal[0].Low : lower.Low + 1;
            var high = upper.Low;
            var maxPrefix = Lines.Max(l => l.Prefix);
            var maxRange = normal.Length > 0 ? normal.Max(l => l.Range) : 1;
            var prefixBits = Math.Max(1, 32 - System.Numerics.BitOperations.LeadingZeroCount((uint)maxPrefix));
            var rangeBits = Math.Max(1, 32 - System.Numerics.BitOperations.LeadingZeroCount((uint)maxRange));
            var w = new BitWriter();
            foreach (var line in normal)
            {
                w.Write(line.Prefix, prefixBits);
                w.Write(line.Range, rangeBits);
            }

            w.Write(lower.Prefix, prefixBits);
            w.Write(upper.Prefix, prefixBits);
            if (oob.Length > 0)
            {
                w.Write(oob[0].Prefix, prefixBits);
            }

            var bytes = new List<byte>
            {
                (byte)((oob.Length > 0 ? 1 : 0) | ((prefixBits - 1) << 1) | ((rangeBits - 1) << 4)),
            };
            AddUInt32(bytes, (uint)low);
            AddUInt32(bytes, (uint)high);
            bytes.AddRange(w.ToBytes());
            return [.. bytes];
        }

        /// <summary>Writes a number, or the out-of-band value when <paramref name="value"/> is <see langword="null"/>.</summary>
        public void Write(BitWriter w, long? value)
        {
            foreach (var (low, prefix, range, code, kind) in Lines)
            {
                if (prefix == 0)
                {
                    continue;
                }

                if (value is null)
                {
                    if (kind == 'O')
                    {
                        w.Write(code, prefix);
                        return;
                    }

                    continue;
                }

                var v = value.Value;
                bool hit;
                long offset;
                switch (kind)
                {
                    case 'N':
                        offset = v - low;
                        hit = offset >= 0 && offset < (1L << range);
                        break;
                    case 'L':
                        offset = low - v;
                        hit = offset >= 0;
                        break;
                    case 'U':
                        offset = v - low;
                        hit = offset >= 0;
                        break;
                    default:
                        offset = 0;
                        hit = false;
                        break;
                }

                if (hit)
                {
                    w.Write(code, prefix);
                    w.Write(offset, range);
                    return;
                }
            }

            throw new InvalidOperationException($"The table has no line for {value?.ToString() ?? "OOB"}.");
        }

        /// <summary>Assigns the canonical prefix codes (T.88 section B.3), in line order within a length.</summary>
        private static (long Low, int Prefix, int Range, int Code, char Kind)[] AssignCodes((long Low, int Prefix, int Range, int Code, char Kind)[] lines)
        {
            var maxLength = lines.Max(l => l.Prefix);
            var first = new long[maxLength + 2];
            var counts = new int[maxLength + 2];
            foreach (var l in lines.Where(l => l.Prefix > 0))
            {
                counts[l.Prefix]++;
            }

            var result = ((long, int, int, int, char)[])lines.Clone();
            for (var length = 1; length <= maxLength; length++)
            {
                first[length] = (first[length - 1] + counts[length - 1]) << 1;
                var code = first[length];
                for (var i = 0; i < result.Length; i++)
                {
                    if (result[i].Item2 == length)
                    {
                        result[i].Item4 = (int)code++;
                    }
                }
            }

            return result;
        }
    }

    /// <summary>A most-significant-bit-first bit writer.</summary>
    internal sealed class BitWriter
    {
        private readonly List<byte> _bytes = [];
        private int _used;

        /// <summary>Writes the low <paramref name="count"/> bits of a value, most significant first.</summary>
        public void Write(long value, int count)
        {
            for (var i = count - 1; i >= 0; i--)
            {
                if (_used == 0)
                {
                    _bytes.Add(0);
                }

                if (((value >> i) & 1) != 0)
                {
                    _bytes[^1] |= (byte)(0x80 >> _used);
                }

                _used = (_used + 1) & 7;
            }
        }

        /// <summary>Pads the current byte with zero bits.</summary>
        public void Align() => _used = 0;

        /// <summary>Appends whole bytes after aligning.</summary>
        public void AppendBytes(byte[] bytes)
        {
            Align();
            _bytes.AddRange(bytes);
        }

        /// <summary>Gets the bytes written so far.</summary>
        public byte[] ToBytes() => [.. _bytes];
    }

    /// <summary>
    ///     The arithmetic coding side: one MQ encoder whose contexts are laid out as the generic region contexts, the
    ///     refinement contexts, the integer procedures and the symbol IDs.
    /// </summary>
    internal sealed class ArithCoder
    {
        private readonly int _integerBase = GenericContexts + RefinementContexts;
        private readonly int _idBase = GenericContexts + RefinementContexts + (13 * IntegerContexts);
        private readonly int _idBits;

        /// <summary>Initializes a coder with all contexts reset.</summary>
        public ArithCoder(int symbolCodeLength)
        {
            _idBits = symbolCodeLength;
            Mq = new Jpeg2000TestEncoder.MqEncoder(_idBase + (1 << symbolCodeLength));
            Mq.ResetContexts(false);
            Mq.Start();
        }

        /// <summary>Gets the MQ encoder.</summary>
        public Jpeg2000TestEncoder.MqEncoder Mq { get; }

        /// <summary>Gets the first refinement context.</summary>
        public static int RefinementBase => GenericContexts;

        /// <summary>Codes an integer (T.88 Annex A.2), or the out-of-band value for <see langword="null"/>.</summary>
        public void Integer(Proc proc, long? value)
        {
            var offset = _integerBase + ((int)proc * IntegerContexts);
            var prev = 1;
            void Bit(int d)
            {
                Mq.Encode(d, offset + prev);
                prev = prev < 256 ? (prev << 1) | d : (((prev << 1) | d) & 511) | 256;
            }

            var sign = value is null || value < 0 ? 1 : 0;
            var magnitude = value is null ? 0 : Math.Abs(value.Value);
            int[] prefix;
            int bits;
            long add;
            if (magnitude < 4)
            {
                (prefix, bits, add) = ([0], 2, 0);
            }
            else if (magnitude < 20)
            {
                (prefix, bits, add) = ([1, 0], 4, 4);
            }
            else if (magnitude < 84)
            {
                (prefix, bits, add) = ([1, 1, 0], 6, 20);
            }
            else if (magnitude < 340)
            {
                (prefix, bits, add) = ([1, 1, 1, 0], 8, 84);
            }
            else if (magnitude < 4436)
            {
                (prefix, bits, add) = ([1, 1, 1, 1, 0], 12, 340);
            }
            else
            {
                (prefix, bits, add) = ([1, 1, 1, 1, 1], 32, 4436);
            }

            Bit(sign);
            foreach (var p in prefix)
            {
                Bit(p);
            }

            var rest = magnitude - add;
            for (var i = bits - 1; i >= 0; i--)
            {
                Bit((int)((rest >> i) & 1));
            }
        }

        /// <summary>Codes a symbol ID of <c>SBSYMCODELEN</c> bits (T.88 Annex A.3).</summary>
        public void SymbolId(int id)
        {
            var prev = 1;
            for (var i = _idBits - 1; i >= 0; i--)
            {
                var d = (id >> i) & 1;
                Mq.Encode(d, _idBase + prev);
                prev = (prev << 1) | d;
            }
        }

        /// <summary>Terminates the coded data with the 0xFFAC marker.</summary>
        public byte[] Finish() => [.. Mq.Flush(), 0xFF, 0xAC];
    }

    /// <summary>The tables a text region codes its numbers with.</summary>
    internal sealed record TextTables(
        HuffTable Fs,
        HuffTable Ds,
        HuffTable Dt,
        HuffTable Rdw,
        HuffTable Rdh,
        HuffTable Rdx,
        HuffTable Rdy,
        HuffTable Rsize,
        HuffTable? SymbolCodes);

    /// <summary>The coding context of one text region or dictionary body: arithmetic or Huffman, with the refinement settings.</summary>
    internal sealed class Coder
    {
        /// <summary>Initializes a coder.</summary>
        public Coder(ArithCoder arith, BitWriter? bits, TextTables? tables, int refTemplate, (int X, int Y)[] refAdaptive, int symbolCodeLength)
        {
            Arith = arith;
            Bits = bits;
            Tables = tables;
            RefTemplate = refTemplate;
            RefAdaptive = refAdaptive;
            SymbolCodeLength = symbolCodeLength;
        }

        /// <summary>Gets the arithmetic coder (it also holds the refinement contexts in Huffman mode).</summary>
        public ArithCoder Arith { get; }

        /// <summary>Gets the Huffman bit writer, or <see langword="null"/> for arithmetic coding.</summary>
        public BitWriter? Bits { get; }

        /// <summary>Gets the text tables (Huffman only).</summary>
        public TextTables? Tables { get; }

        /// <summary>Gets the refinement template.</summary>
        public int RefTemplate { get; }

        /// <summary>Gets the adaptive refinement pixels.</summary>
        public (int X, int Y)[] RefAdaptive { get; }

        /// <summary>Gets the number of bits of a fixed-length or arithmetic symbol ID.</summary>
        public int SymbolCodeLength { get; }

        /// <summary>Gets a value indicating whether the coding is Huffman.</summary>
        public bool Huffman => Bits is not null;

        /// <summary>Codes a number with a table (Huffman) or an integer procedure (arithmetic).</summary>
        public void Number(Proc proc, HuffTable? table, long? value)
        {
            if (Huffman)
            {
                table!.Write(Bits!, value);
            }
            else
            {
                Arith.Integer(proc, value);
            }
        }

        /// <summary>Codes the symbol ID of an instance.</summary>
        public void Id(int id)
        {
            if (!Huffman)
            {
                Arith.SymbolId(id);
            }
            else if (Tables?.SymbolCodes is { } codes)
            {
                codes.Write(Bits!, id);
            }
            else
            {
                Bits!.Write(id, SymbolCodeLength);
            }
        }

        /// <summary>Codes a refinement of <paramref name="reference"/> into <paramref name="target"/>.</summary>
        public void Refinement(Bmp target, Bmp reference, long dx, long dy, HuffTable sizeTable)
        {
            if (!Huffman)
            {
                EncodeRefinement(Arith.Mq, ArithCoder.RefinementBase, target, reference, dx, dy, RefTemplate, RefAdaptive, false);
                return;
            }

            // Huffman: the size in bytes, then the arithmetic-coded refinement at a byte boundary, coded by a coder restarted on the same contexts
            Arith.Mq.Start();
            EncodeRefinement(Arith.Mq, ArithCoder.RefinementBase, target, reference, dx, dy, RefTemplate, RefAdaptive, false);
            var bytes = Arith.Finish();
            sizeTable.Write(Bits!, bytes.Length);
            Bits!.AppendBytes(bytes);
        }
    }

    /// <summary>The refinement template pixels in context bit order, as (x, y) with the adaptive slot index or -1.</summary>
    private static readonly (int X, int Y, int Slot)[][] RefinementCoded =
    [
        [(0, -1, -1), (1, -1, -1), (-1, 0, -1), (-1, -1, 0)],
        [(-1, -1, -1), (0, -1, -1), (1, -1, -1), (-1, 0, -1)],
    ];

    /// <summary>The reference pixels of the refinement templates in context bit order.</summary>
    private static readonly (int X, int Y, int Slot)[][] RefinementReference =
    [
        [(0, -1, -1), (1, -1, -1), (-1, 0, -1), (0, 0, -1), (1, 0, -1), (-1, 1, -1), (0, 1, -1), (1, 1, -1), (-1, -1, 1)],
        [(0, -1, -1), (-1, 0, -1), (0, 0, -1), (1, 0, -1), (0, 1, -1), (1, 1, -1)],
    ];

    /// <summary>
    ///     Codes a generic refinement region (T.88 section 6.3): every pixel of <paramref name="target"/> in the context of its
    ///     neighbors and of the reference bitmap around the corresponding position.
    /// </summary>
    internal static void EncodeRefinement(
        Jpeg2000TestEncoder.MqEncoder mq,
        int contextBase,
        Bmp target,
        Bmp reference,
        long dx,
        long dy,
        int template,
        (int X, int Y)[]? adaptive,
        bool typicalPrediction)
    {
        adaptive ??= [(-1, -1), (-1, -1)];
        var coded = RefinementCoded[template];
        var refs = RefinementReference[template];
        var total = coded.Length + refs.Length;

        // The typical-prediction context: the one in which only the reference pixel at the current position is black
        var centerIndex = coded.Length + Array.FindIndex(refs, r => r is { X: 0, Y: 0, Slot: -1 });
        var typicalContext = 1 << (total - 1 - centerIndex);
        var ltp = 0;
        for (var y = 0; y < target.H; y++)
        {
            var typicalRow = false;
            if (typicalPrediction)
            {
                typicalRow = true;
                for (var x = 0; x < target.W && typicalRow; x++)
                {
                    if (UniformReference(reference, x - dx, y - dy, out var value) && value != target.At(x, y))
                    {
                        typicalRow = false;
                    }
                }

                var newLtp = typicalRow ? 1 : 0;
                mq.Encode(newLtp ^ ltp, contextBase + typicalContext);
                ltp = newLtp;
            }

            for (var x = 0; x < target.W; x++)
            {
                if (typicalRow && UniformReference(reference, x - dx, y - dy, out _))
                {
                    continue;
                }

                var context = 0;
                foreach (var (px, py, slot) in coded)
                {
                    var (ox, oy) = slot >= 0 ? adaptive[0] : (px, py);
                    context = (context << 1) | target.At(x + ox, y + oy);
                }

                foreach (var (px, py, slot) in refs)
                {
                    var (ox, oy) = slot >= 0 ? adaptive[1] : (px, py);
                    context = (context << 1) | reference.At(x + ox - dx, y + oy - dy);
                }

                mq.Encode(target.At(x, y), contextBase + context);
            }
        }
    }

    /// <summary>Tests whether the 3 x 3 reference pixels around a position are all equal, giving the value.</summary>
    private static bool UniformReference(Bmp reference, long x, long y, out int value)
    {
        value = reference.At(x, y);
        for (var j = -1; j <= 1; j++)
        {
            for (var i = -1; i <= 1; i++)
            {
                if (reference.At(x + i, y + j) != value)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Builds the data of a generic refinement region segment (types 40, 42, 43).</summary>
    internal static byte[] RefinementRegion(Bmp target, Bmp reference, uint x, uint y, int op, int template, bool typicalPrediction, (int X, int Y)[]? adaptive)
    {
        var bytes = new List<byte>();
        AddUInt32(bytes, (uint)target.W);
        AddUInt32(bytes, (uint)target.H);
        AddUInt32(bytes, x);
        AddUInt32(bytes, y);
        bytes.Add((byte)op);
        bytes.Add((byte)(template | (typicalPrediction ? 2 : 0)));
        adaptive ??= [(-1, -1), (-1, -1)];
        if (template == 0)
        {
            bytes.Add((byte)(sbyte)adaptive[0].X);
            bytes.Add((byte)(sbyte)adaptive[0].Y);
            bytes.Add((byte)(sbyte)adaptive[1].X);
            bytes.Add((byte)(sbyte)adaptive[1].Y);
        }

        var mq = new Jpeg2000TestEncoder.MqEncoder(RefinementContexts);
        mq.ResetContexts(false);
        mq.Start();
        EncodeRefinement(mq, 0, target, reference, 0, 0, template, adaptive, typicalPrediction);
        bytes.AddRange(mq.Flush());
        bytes.AddRange([0xFF, 0xAC]);
        return [.. bytes];
    }

    /// <summary>
    ///     Renders the bitmap a text region decodes to: every instance's bitmap (refined or not) with its reference corner at the
    ///     coordinates its S and T give, combined in coding order with the region's operator.
    /// </summary>
    internal static Bmp RenderText(int width, int height, TextOptions o, IReadOnlyList<Bmp> symbols, IReadOnlyList<Strip> strips)
    {
        var pixels = new byte[width * height];
        if (o.DefPixel)
        {
            Array.Fill(pixels, (byte)1);
        }

        var right = (o.Corner & 2) != 0;
        var top = (o.Corner & 1) != 0;
        foreach (var strip in strips)
        {
            foreach (var instance in strip.Instances)
            {
                var bitmap = instance.Refined ?? symbols[instance.Id];
                var t = strip.T + instance.CurT;
                var (cornerX, cornerY) = o.Transposed ? (t, instance.S) : (instance.S, t);
                var left = right ? cornerX - (bitmap.W - 1) : cornerX;
                var upper = top ? cornerY : cornerY - (bitmap.H - 1);
                for (var by = 0; by < bitmap.H; by++)
                {
                    for (var bx = 0; bx < bitmap.W; bx++)
                    {
                        var px = left + bx;
                        var py = upper + by;
                        if (px < 0 || py < 0 || px >= width || py >= height)
                        {
                            continue;
                        }

                        var d = pixels[(int)((py * width) + px)];
                        var s = bitmap.P[(by * bitmap.W) + bx];
                        pixels[(int)((py * width) + px)] = (byte)(o.Op switch
                        {
                            0 => d | s,
                            1 => d & s,
                            2 => d ^ s,
                            _ => 1 ^ d ^ s,
                        });
                    }
                }
            }
        }

        return new Bmp(width, height, pixels);
    }

    /// <summary>
    ///     Gets how far the S coordinate is moved before an instance is placed: its extent along S when the reference
    ///     corner is on the trailing side (right when not transposed, bottom when transposed), else 0.
    /// </summary>
    private static int TrailingEdge(TextOptions o, Bmp bitmap)
    {
        var right = (o.Corner & 2) != 0;
        var top = (o.Corner & 1) != 0;
        if (!o.Transposed)
        {
            return right ? bitmap.W - 1 : 0;
        }

        return top ? 0 : bitmap.H - 1;
    }

    /// <summary>Gets how far the S coordinate is moved after an instance is placed: its extent along S when the corner is on the leading side.</summary>
    private static int LeadingEdge(TextOptions o, Bmp bitmap)
    {
        var right = (o.Corner & 2) != 0;
        var top = (o.Corner & 1) != 0;
        if (!o.Transposed)
        {
            return right ? 0 : bitmap.W - 1;
        }

        return top ? bitmap.H - 1 : 0;
    }

    /// <summary>Codes the strips of a text region body (T.88 section 6.4.5) with <paramref name="coder"/>.</summary>
    internal static void EncodeStrips(
        Coder coder,
        TextOptions o,
        TextTables? tables,
        IReadOnlyList<Bmp> symbols,
        IReadOnlyList<Strip> strips)
    {
        var size = 1 << o.LogStrips;
        coder.Number(Proc.Dt, tables?.Dt, o.InitialT);
        long stripT = -(long)o.InitialT * size;
        long firstS = 0;
        foreach (var strip in strips)
        {
            if ((strip.T % size) != 0)
            {
                throw new ArgumentException("A strip's T must be a multiple of the strip size.");
            }

            coder.Number(Proc.Dt, tables?.Dt, (strip.T - stripT) / size);
            stripT = strip.T;
            long currentS = 0;
            var first = true;
            foreach (var instance in strip.Instances)
            {
                var symbol = symbols[instance.Id];
                var bitmap = instance.Refined ?? symbol;

                // The S coordinate before it is moved to the instance's trailing edge, which is what the deltas count
                var trailing = TrailingEdge(o, bitmap);
                var pre = instance.S - trailing;
                if (first)
                {
                    coder.Number(Proc.Fs, tables?.Fs, pre - firstS);
                    firstS = pre;
                    first = false;
                }
                else
                {
                    coder.Number(Proc.Ds, tables?.Ds, pre - currentS - o.DsOffset);
                }

                if (size > 1)
                {
                    if (coder.Huffman)
                    {
                        coder.Bits!.Write(instance.CurT, o.LogStrips);
                    }
                    else
                    {
                        coder.Arith.Integer(Proc.It, instance.CurT);
                    }
                }

                coder.Id(instance.Id);
                if (o.Refine)
                {
                    if (coder.Huffman)
                    {
                        coder.Bits!.Write(instance.Refined is null ? 0 : 1, 1);
                    }
                    else
                    {
                        coder.Arith.Integer(Proc.Ri, instance.Refined is null ? 0 : 1);
                    }

                    if (instance.Refined is { } refined)
                    {
                        var rdw = refined.W - symbol.W;
                        var rdh = refined.H - symbol.H;
                        coder.Number(Proc.Rdw, tables?.Rdw, rdw);
                        coder.Number(Proc.Rdh, tables?.Rdh, rdh);
                        coder.Number(Proc.Rdx, tables?.Rdx, instance.Rdx);
                        coder.Number(Proc.Rdy, tables?.Rdy, instance.Rdy);
                        coder.Refinement(refined, symbol, (rdw >> 1) + instance.Rdx, (rdh >> 1) + instance.Rdy, tables?.Rsize ?? HuffTable.Standard(1));
                    }
                }

                // The S the next delta counts from: the trailing edge, or the leading edge after the instance is placed
                currentS = pre + trailing + LeadingEdge(o, bitmap);
            }

            coder.Number(Proc.Ds, tables?.Ds, null);
        }
    }

    /// <summary>Resolves the tables a text region's flags select, taking the user-defined ones in order.</summary>
    private static (TextTables Tables, int HuffmanFlags) ResolveTextTables(TextOptions o, int[]? idLengths)
    {
        var custom = new Queue<HuffTable>(o.CustomTables ?? []);
        HuffTable Pick(int selection, params int[] standard) => selection == 3 ? custom.Dequeue() : HuffTable.Standard(standard[selection]);
        var fs = Pick(o.FsSel, 6, 7);
        var ds = Pick(o.DsSel, 8, 9, 10);
        var dt = Pick(o.DtSel, 11, 12, 13);
        var rdw = Pick(o.RdwSel, 14, 15);
        var rdh = Pick(o.RdhSel, 14, 15);
        var rdx = Pick(o.RdxSel, 14, 15);
        var rdy = Pick(o.RdySel, 14, 15);
        var rsize = o.RsizeCustom ? custom.Dequeue() : HuffTable.Standard(1);
        var codes = idLengths is null ? null : HuffTable.FromLengths(idLengths);
        var flags = o.FsSel | (o.DsSel << 2) | (o.DtSel << 4) | (o.RdwSel << 6) | (o.RdhSel << 8) | (o.RdxSel << 10) | (o.RdySel << 12) | (o.RsizeCustom ? 0x4000 : 0);
        return (new TextTables(fs, ds, dt, rdw, rdh, rdx, rdy, rsize, codes), flags);
    }

    /// <summary>Gets the number of bits that number a count of symbols (ceil(log2(n))).</summary>
    internal static int CodeLength(int count)
    {
        var bits = 0;
        while ((1 << bits) < count)
        {
            bits++;
        }

        return bits;
    }

    /// <summary>The symbol ID code lengths a Huffman text region uses when the options give none: all as long as a fixed-length code needs.</summary>
    internal static int[] UniformLengths(int count) => Enumerable.Repeat(Math.Max(1, CodeLength(count)), count).ToArray();

    /// <summary>Builds the data of a text region segment (types 4, 6 and 7).</summary>
    internal static byte[] TextRegion(
        int width,
        int height,
        uint x,
        uint y,
        int regionOperator,
        TextOptions o,
        IReadOnlyList<Bmp> symbols,
        IReadOnlyList<Strip> strips)
    {
        var bytes = new List<byte>();
        AddUInt32(bytes, (uint)width);
        AddUInt32(bytes, (uint)height);
        AddUInt32(bytes, x);
        AddUInt32(bytes, y);
        bytes.Add((byte)regionOperator);
        var flags = (o.Huffman ? 1 : 0) | (o.Refine ? 2 : 0) | (o.LogStrips << 2) | (o.Corner << 4) | (o.Transposed ? 0x40 : 0)
            | (o.Op << 7) | (o.DefPixel ? 0x200 : 0) | ((o.DsOffset & 0x1F) << 10) | (o.RefTemplate << 15);
        bytes.Add((byte)(flags >> 8));
        bytes.Add((byte)flags);
        var tables = (TextTables?)null;
        var idLengths = o.IdLengths ?? UniformLengths(symbols.Count);
        if (o.Huffman)
        {
            var (resolved, huffmanFlags) = ResolveTextTables(o, idLengths);
            tables = resolved;
            bytes.Add((byte)(huffmanFlags >> 8));
            bytes.Add((byte)huffmanFlags);
        }

        var adaptive = o.RefAdaptive ?? [(-1, -1), (-1, -1)];
        if (o.Refine && o.RefTemplate == 0)
        {
            bytes.Add((byte)(sbyte)adaptive[0].X);
            bytes.Add((byte)(sbyte)adaptive[0].Y);
            bytes.Add((byte)(sbyte)adaptive[1].X);
            bytes.Add((byte)(sbyte)adaptive[1].Y);
        }

        AddUInt32(bytes, (uint)strips.Sum(s => s.Instances.Count));
        if (o.Huffman)
        {
            var writer = new BitWriter();
            WriteSymbolCodeTable(writer, idLengths);
            writer.Align();
            var coder = new Coder(new ArithCoder(0), writer, tables, o.RefTemplate, adaptive, Math.Max(1, CodeLength(symbols.Count)));
            EncodeStrips(coder, o, tables, symbols, strips);
            bytes.AddRange(writer.ToBytes());
        }
        else
        {
            var arith = new ArithCoder(CodeLength(symbols.Count));
            var coder = new Coder(arith, null, null, o.RefTemplate, adaptive, CodeLength(symbols.Count));
            EncodeStrips(coder, o, null, symbols, strips);
            bytes.AddRange(arith.Finish());
        }

        return [.. bytes];
    }

    /// <summary>
    ///     Writes the symbol ID code table (T.88 section 7.4.3.1.7): the lengths of the 35 run codes (all 6 bits), then the code
    ///     length of each symbol, using the run codes for repeats (32: the previous length 3 to 6 times; 33 and 34: zeros).
    /// </summary>
    internal static void WriteSymbolCodeTable(BitWriter writer, int[] lengths)
    {
        for (var i = 0; i < 35; i++)
        {
            writer.Write(6, 4);
        }

        // The run codes all have 6 bits, so the code of run code i is i
        var index = 0;
        while (index < lengths.Length)
        {
            var run = 1;
            while (index + run < lengths.Length && lengths[index + run] == lengths[index])
            {
                run++;
            }

            if (lengths[index] == 0 && run >= 11)
            {
                var n = Math.Min(run, 138);
                writer.Write(34, 6);
                writer.Write(n - 11, 7);
                index += n;
            }
            else if (lengths[index] == 0 && run >= 3)
            {
                var n = Math.Min(run, 10);
                writer.Write(33, 6);
                writer.Write(n - 3, 3);
                index += n;
            }
            else if (index > 0 && lengths[index] == lengths[index - 1] && run >= 3)
            {
                var n = Math.Min(run, 6);
                writer.Write(32, 6);
                writer.Write(n - 3, 2);
                index += n;
            }
            else
            {
                writer.Write(lengths[index], 6);
                index++;
            }
        }
    }

    /// <summary>A new symbol of a refining or aggregating dictionary: the single symbol it refines, or the instances it aggregates.</summary>
    /// <param name="Target">The symbol's bitmap (for an aggregate, the rendering of its instances).</param>
    /// <param name="RefineId">The symbol refined, for a single refinement.</param>
    /// <param name="Dx">The refinement offset RDX, for a single refinement.</param>
    /// <param name="Dy">The refinement offset RDY, for a single refinement.</param>
    /// <param name="Aggregate">The strips of an aggregate (strip size 1, reference corner top left), or <see langword="null"/> for a single refinement.</param>
    internal sealed record RefAggSymbol(Bmp Target, int RefineId = 0, int Dx = 0, int Dy = 0, IReadOnlyList<Strip>? Aggregate = null);

    /// <summary>The options of a symbol dictionary (T.88 section 7.4.2.1).</summary>
    internal sealed record DictionaryOptions(
        bool Huffman = false,
        bool RefineAggregate = false,
        int Template = 0,
        (int X, int Y)[]? Adaptive = null,
        int RefTemplate = 0,
        (int X, int Y)[]? RefAdaptive = null,
        int DhSel = 0,
        int DwSel = 0,
        bool BmSizeCustom = false,
        bool AggCustom = false,
        IReadOnlyList<HuffTable>? CustomTables = null,
        bool ContextUsed = false,
        bool ContextRetained = false,
        bool Mmr = false,
        bool[]? Export = null);

    /// <summary>The result of coding a dictionary: its segment data, and the encoder whose contexts a later dictionary may continue from.</summary>
    internal sealed record DictionaryResult(byte[] Data, Jpeg2000TestEncoder.MqEncoder Contexts);

    /// <summary>
    ///     Builds the data of a symbol dictionary segment. The new symbols are coded in the order given, in height classes
    ///     of consecutive equal heights.
    /// </summary>
    /// <param name="o">The options.</param>
    /// <param name="inputs">The input symbols (those the dictionary's referred-to dictionaries export, in order).</param>
    /// <param name="news">The new symbols; with refinement or aggregation, <paramref name="refAgg"/> says how each is coded.</param>
    /// <param name="refAgg">For a refining dictionary, the coding of each new symbol.</param>
    /// <param name="previous">For a dictionary that uses retained contexts, the encoder of the dictionary they come from.</param>
    internal static DictionaryResult SymbolDictionary(
        DictionaryOptions o,
        IReadOnlyList<Bmp> inputs,
        IReadOnlyList<Bmp> news,
        IReadOnlyList<RefAggSymbol>? refAgg = null,
        Jpeg2000TestEncoder.MqEncoder? previous = null)
    {
        var total = inputs.Count + news.Count;
        var exportFlags = o.Export ?? [.. new bool[inputs.Count], .. Enumerable.Repeat(true, news.Count)];
        var exportCount = exportFlags.Count(f => f);
        var symbolCodeLength = CodeLength(total);
        if (o.Huffman)
        {
            symbolCodeLength = Math.Max(symbolCodeLength, 1);
        }

        var bytes = new List<byte>();
        var flags = (o.Huffman ? 1 : 0) | (o.RefineAggregate ? 2 : 0) | (o.DhSel << 2) | (o.DwSel << 4) | (o.BmSizeCustom ? 0x40 : 0) | (o.AggCustom ? 0x80 : 0)
            | (o.ContextUsed ? 0x100 : 0) | (o.ContextRetained ? 0x200 : 0) | (o.Template << 10) | (o.RefTemplate << 12);
        bytes.Add((byte)(flags >> 8));
        bytes.Add((byte)flags);
        var adaptive = o.Adaptive ?? Jbig2TestEncoder.NominalAdaptive[o.Template];
        if (!o.Huffman)
        {
            foreach (var (ax, ay) in adaptive)
            {
                bytes.Add((byte)(sbyte)ax);
                bytes.Add((byte)(sbyte)ay);
            }
        }

        var refAdaptive = o.RefAdaptive ?? [(-1, -1), (-1, -1)];
        if (o.RefineAggregate && o.RefTemplate == 0)
        {
            bytes.Add((byte)(sbyte)refAdaptive[0].X);
            bytes.Add((byte)(sbyte)refAdaptive[0].Y);
            bytes.Add((byte)(sbyte)refAdaptive[1].X);
            bytes.Add((byte)(sbyte)refAdaptive[1].Y);
        }

        AddUInt32(bytes, (uint)exportCount);
        AddUInt32(bytes, (uint)news.Count);

        var custom = new Queue<HuffTable>(o.CustomTables ?? []);
        HuffTable Pick(int selection, params int[] standard) => selection == 3 ? custom.Dequeue() : HuffTable.Standard(standard[selection]);
        HuffTable? dh = null;
        HuffTable? dw = null;
        HuffTable? bmSize = null;
        HuffTable? aggInst = null;
        if (o.Huffman)
        {
            dh = Pick(o.DhSel, 4, 5);
            dw = Pick(o.DwSel, 2, 3);
            bmSize = o.BmSizeCustom ? custom.Dequeue() : HuffTable.Standard(1);
            aggInst = o.AggCustom ? custom.Dequeue() : HuffTable.Standard(1);
        }

        var arith = new ArithCoder(symbolCodeLength);
        if (o.ContextUsed)
        {
            arith.Mq.CopyContexts(previous!, 0, GenericContexts);
            arith.Mq.CopyContexts(previous!, GenericContexts, RefinementContexts);
        }

        var writer = o.Huffman ? new BitWriter() : null;
        var coder = new Coder(arith, writer, null, o.RefTemplate, refAdaptive, symbolCodeLength);
        var all = new List<Bmp>(inputs);
        var index = 0;
        long height = 0;
        while (index < news.Count)
        {
            var classHeight = news[index].H;
            var end = index;
            while (end < news.Count && news[end].H == classHeight)
            {
                end++;
            }

            coder.Number(Proc.Dh, dh, classHeight - height);
            height = classHeight;
            long width = 0;
            for (var i = index; i < end; i++)
            {
                coder.Number(Proc.Dw, dw, news[i].W - width);
                width = news[i].W;
                if (o.RefineAggregate)
                {
                    EncodeRefAgg(coder, o, aggInst, bmSize, all, refAgg![i], symbolCodeLength);
                }
                else if (!o.Huffman)
                {
                    Jbig2TestEncoder.EncodeArithmeticInto(arith.Mq, news[i].P, news[i].W, news[i].H, o.Template, false, adaptive);
                }

                all.Add(news[i]);
            }

            coder.Number(Proc.Dw, dw, null);
            if (o.Huffman && !o.RefineAggregate)
            {
                WriteCollective(writer!, bmSize!, news.Skip(index).Take(end - index).ToArray(), classHeight, o.Mmr);
            }

            index = end;
        }

        // The export flags as alternating runs, the first of symbols that are not exported
        var position = 0;
        var exporting = false;
        while (position < total)
        {
            var run = 0;
            while (position + run < total && exportFlags[position + run] == exporting)
            {
                run++;
            }

            coder.Number(Proc.Ex, HuffTable.Standard(1), run);
            position += run;
            exporting = !exporting;
        }

        bytes.AddRange(o.Huffman ? writer!.ToBytes() : arith.Finish());
        return new DictionaryResult([.. bytes], arith.Mq);
    }

    /// <summary>Codes one symbol of a refining or aggregating dictionary.</summary>
    private static void EncodeRefAgg(Coder coder, DictionaryOptions o, HuffTable? aggInst, HuffTable? bmSize, List<Bmp> all, RefAggSymbol symbol, int symbolCodeLength)
    {
        var instances = symbol.Aggregate is null ? 1 : symbol.Aggregate.Sum(s => s.Instances.Count);
        coder.Number(Proc.Ai, aggInst, instances);
        if (symbol.Aggregate is null)
        {
            coder.Id(symbol.RefineId);
            coder.Number(Proc.Rdx, HuffTable.Standard(15), symbol.Dx);
            coder.Number(Proc.Rdy, HuffTable.Standard(15), symbol.Dy);
            coder.Refinement(symbol.Target, all[symbol.RefineId], symbol.Dx, symbol.Dy, bmSize ?? HuffTable.Standard(1));
            return;
        }

        // An aggregate is a text region with the fixed parameters of table 17: strips of 1, top left corner, OR, tables B.6 B.8 B.11 B.15 B.1
        var options = new TextOptions(
            Huffman: o.Huffman,
            Refine: true,
            RefTemplate: o.RefTemplate,
            RefAdaptive: o.RefAdaptive,
            InitialT: o.Huffman ? 1 : 0,
            FsSel: 0,
            DsSel: 0,
            DtSel: 0,
            RdwSel: 1,
            RdhSel: 1,
            RdxSel: 1,
            RdySel: 1);
        var tables = o.Huffman ? ResolveTextTables(options, null).Tables : null;
        var inner = new Coder(coder.Arith, coder.Bits, tables, o.RefTemplate, coder.RefAdaptive, symbolCodeLength);
        EncodeStrips(inner, options, tables, all, symbol.Aggregate);
    }

    /// <summary>Writes the collective bitmap of a height class of a Huffman dictionary, uncompressed or MMR (T.88 section 6.5.9).</summary>
    private static void WriteCollective(BitWriter writer, HuffTable bmSize, Bmp[] symbols, int height, bool mmr)
    {
        var totalWidth = symbols.Sum(s => s.W);
        var pixels = new byte[totalWidth * height];
        var x0 = 0;
        foreach (var symbol in symbols)
        {
            for (var y = 0; y < height; y++)
            {
                Array.Copy(symbol.P, y * symbol.W, pixels, (y * totalWidth) + x0, symbol.W);
            }

            x0 += symbol.W;
        }

        if (mmr)
        {
            var coded = Jbig2TestEncoder.EncodeMmr(pixels, totalWidth, height, false);
            bmSize.Write(writer, coded.Length);
            writer.AppendBytes(coded);
            return;
        }

        // Uncompressed: BMSIZE 0, then the rows padded to bytes
        bmSize.Write(writer, 0);
        writer.Align();
        var stride = (totalWidth + 7) / 8;
        var rows = new byte[stride * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < totalWidth; x++)
            {
                if (pixels[(y * totalWidth) + x] != 0)
                {
                    rows[(y * stride) + (x / 8)] |= (byte)(0x80 >> (x % 8));
                }
            }
        }

        writer.AppendBytes(rows);
    }

    /// <summary>Builds the data of a code table segment (type 53).</summary>
    internal static byte[] CodeTable(HuffTable table) => table.SegmentData();

    private static void AddUInt32(List<byte> bytes, uint value)
    {
        bytes.Add((byte)(value >> 24));
        bytes.Add((byte)(value >> 16));
        bytes.Add((byte)(value >> 8));
        bytes.Add((byte)value);
    }
}
