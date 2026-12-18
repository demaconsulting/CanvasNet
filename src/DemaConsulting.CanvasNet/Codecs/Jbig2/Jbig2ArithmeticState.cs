namespace DemaConsulting.CanvasNet.Codecs;

/// <summary>
///     The arithmetic-coding state of one symbol dictionary or text region segment: the MQ decoder with its
///     adaptive contexts laid out in one array (the generic region contexts, the refinement contexts, one context
///     set per arithmetic integer procedure, and the symbol ID contexts), and the decoding procedures of T.88 Annex A.
/// </summary>
/// <remarks>
///     <para>
///         The recommendation gives every integer decoding procedure (IADH, IADW and so on) its own context set of
///         512 entries, and the symbol ID decoder (IAID) a set of <c>2^SBSYMCODELEN</c> entries; all of them are reset at
///         the start of a segment and not between the symbols, strips and instances of it. One MQ decoder serves them
///         all, so the contexts are offsets into its array, and the same decoder (and its contexts) decodes the
///         bitmaps of the symbols directly, through <see cref="Mq"/>.
///     </para>
///     <para>One instance is not thread-safe.</para>
/// </remarks>
internal sealed class Jbig2ArithmeticState
{
    /// <summary>The value an integer procedure returns for the out-of-band value.</summary>
    internal const long OutOfBand = long.MinValue;

    /// <summary>The number of contexts of one integer procedure (the 9-bit PREV of T.88 section A.2).</summary>
    private const int IntegerContextCount = 512;

    /// <summary>The number of procedures.</summary>
    private const int IntegerProcedureCount = 13;

    /// <summary>The number of value bits of each range of an integer (T.88 table A.1).</summary>
    private static readonly int[] ValueBits = [2, 4, 6, 8, 12, 32];

    /// <summary>The offset added to the value of each range of an integer.</summary>
    private static readonly long[] ValueOffsets = [0, 4, 20, 84, 340, 4436];

    /// <summary>The offset of the integer contexts: after the generic region and the refinement contexts.</summary>
    private readonly int _integerOffset;

    /// <summary>The offset of the symbol ID contexts.</summary>
    private readonly int _idOffset;

    /// <summary>The number of bits of a symbol ID.</summary>
    private readonly int _symbolCodeLength;

    /// <summary>Initializes the state with all contexts reset.</summary>
    /// <param name="genericContexts">The number of generic region contexts, at the start of the context array; 0 when no bitmap is coded directly.</param>
    /// <param name="refinementContexts">The number of refinement region contexts, after the generic ones; 0 when there is no refinement.</param>
    /// <param name="symbolCodeLength">The number of bits of a symbol ID (SBSYMCODELEN), 0 to 30; the caller has bounded it by the symbol count limit.</param>
    public Jbig2ArithmeticState(int genericContexts, int refinementContexts, int symbolCodeLength)
    {
        RefinementOffset = genericContexts;
        _integerOffset = genericContexts + refinementContexts;
        _idOffset = _integerOffset + (IntegerProcedureCount * IntegerContextCount);
        _symbolCodeLength = symbolCodeLength;
        Mq = new MqArithmeticDecoder(_idOffset + (1 << symbolCodeLength));
    }

    /// <summary>The arithmetic integer procedures; each has its own contexts.</summary>
    internal enum IntegerProcedure
    {
        /// <summary>The height class delta of a symbol dictionary (IADH).</summary>
        DeltaHeight,

        /// <summary>The symbol width delta of a symbol dictionary (IADW).</summary>
        DeltaWidth,

        /// <summary>The run length of the exported symbol flags (IAEX).</summary>
        ExportRun,

        /// <summary>The number of instances of an aggregate symbol (IAAI).</summary>
        AggregateInstances,

        /// <summary>The strip delta T of a text region (IADT).</summary>
        DeltaT,

        /// <summary>The first symbol's S delta of a strip (IAFS).</summary>
        FirstS,

        /// <summary>The S delta of the next symbols of a strip (IADS).</summary>
        DeltaS,

        /// <summary>The T coordinate within a strip (IAIT).</summary>
        InstanceT,

        /// <summary>The refinement flag of a symbol instance (IARI).</summary>
        RefinementFlag,

        /// <summary>The width delta of a refined instance (IARDW).</summary>
        RefinementDeltaWidth,

        /// <summary>The height delta of a refined instance (IARDH).</summary>
        RefinementDeltaHeight,

        /// <summary>The X offset of a refined instance (IARDX).</summary>
        RefinementDeltaX,

        /// <summary>The Y offset of a refined instance (IARDY).</summary>
        RefinementDeltaY,
    }

    /// <summary>Gets the MQ decoder; the generic region contexts are its contexts from index 0.</summary>
    public MqArithmeticDecoder Mq { get; }

    /// <summary>Gets the index of the first refinement region context.</summary>
    public int RefinementOffset { get; }

    /// <summary>Decodes one integer (T.88 Annex A.2).</summary>
    /// <param name="procedure">The procedure, which selects the context set.</param>
    /// <returns>The value (up to 2^32 + 4435 in magnitude), or <see cref="OutOfBand"/>.</returns>
    /// <exception cref="InvalidDataException">Thrown when the arithmetic-coded data ends too soon.</exception>
    public long DecodeInteger(IntegerProcedure procedure)
    {
        var offset = _integerOffset + ((int)procedure * IntegerContextCount);
        var prev = 1;

        // One decision in the context of the bits decoded so far; the context keeps the last nine bits (A.2 figure A.1)
        int Bit()
        {
            var bit = Mq.DecodeBit(offset + prev);
            prev = prev < 256 ? (prev << 1) | bit : (((prev << 1) | bit) & 511) | 256;
            return bit;
        }

        // The sign, then a prefix that selects how many value bits follow and the offset added to them (T.88 table A.1)
        var sign = Bit();
        var range = 0;
        while (range < ValueBits.Length - 1 && Bit() == 1)
        {
            range++;
        }

        var bits = ValueBits[range];
        long add = ValueOffsets[range];
        long value = 0;
        for (var i = 0; i < bits; i++)
        {
            value = (value << 1) | (uint)Bit();
        }

        value += add;
        if (sign == 0)
        {
            return value;
        }

        // A negative zero is the out-of-band value
        return value > 0 ? -value : OutOfBand;
    }

    /// <summary>Decodes a symbol ID of <c>SBSYMCODELEN</c> bits (T.88 Annex A.3).</summary>
    /// <returns>The symbol number, 0 to <c>2^SBSYMCODELEN - 1</c>.</returns>
    /// <exception cref="InvalidDataException">Thrown when the arithmetic-coded data ends too soon.</exception>
    public int DecodeSymbolId()
    {
        var prev = 1;
        for (var i = 0; i < _symbolCodeLength; i++)
        {
            prev = (prev << 1) | Mq.DecodeBit(_idOffset + prev);
        }

        return prev - (1 << _symbolCodeLength);
    }
}
