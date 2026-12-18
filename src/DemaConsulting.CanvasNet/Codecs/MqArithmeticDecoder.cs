namespace DemaConsulting.CanvasNet.Codecs;

/// <summary>
///     The MQ arithmetic decoder shared by the JPEG 2000 (ITU-T T.800 Annex C) and JBIG2 (ITU-T T.88 Annex E)
///     codecs, with the adaptive context states of one decoding.
/// </summary>
/// <remarks>
///     <para>
///         Both recommendations specify the same coder (the same probability state table and the same
///         software-convention decoder), so there is one implementation: a second copy would have to be kept in
///         step with the first for every fix. The codecs differ only in how many contexts they use and in the
///         initial context states, which is why the context count is a constructor argument and the initial
///         states are set by the caller (see <see cref="SetContext"/>).
///     </para>
///     <para>
///         By default the decoder never throws for bad data: bytes read past the end of the segment are the 0xFF fill that
///         the recommendations specify (as if a marker followed), so a truncated or hostile stream decodes to
///         some bit sequence in bounded time and the caller's own structure checks decide whether it is valid. A caller
///         that knows its segments are complete passes a fill bound to <see cref="Init"/> and gets
///         <see cref="InvalidDataException"/> once the decoder has consumed more fill than a terminated segment can need.
///         One instance is not thread-safe.
///     </para>
/// </remarks>
internal sealed class MqArithmeticDecoder
{
    /// <summary>The probability state table (T.800 Table C.2 and T.88 Table E.1): the Qe value of each state.</summary>
    private static readonly ushort[] Qe =
    [
        0x5601, 0x3401, 0x1801, 0x0AC1, 0x0521, 0x0221, 0x5601, 0x5401, 0x4801, 0x3801, 0x3001, 0x2401, 0x1C01, 0x1601,
        0x5601, 0x5401, 0x5101, 0x4801, 0x3801, 0x3401, 0x3001, 0x2801, 0x2401, 0x2201, 0x1C01, 0x1801, 0x1601, 0x1401,
        0x1201, 0x1101, 0x0AC1, 0x09C1, 0x08A1, 0x0521, 0x0441, 0x02A1, 0x0221, 0x0141, 0x0111, 0x0085, 0x0049, 0x0025,
        0x0015, 0x0009, 0x0005, 0x0001, 0x5601,
    ];

    /// <summary>The next state after a more probable symbol (NMPS) renormalization.</summary>
    private static readonly byte[] NextMps =
    [
        1, 2, 3, 4, 5, 38, 7, 8, 9, 10, 11, 12, 13, 29, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32,
        33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 45, 46,
    ];

    /// <summary>The next state after a less probable symbol (NLPS) renormalization.</summary>
    private static readonly byte[] NextLps =
    [
        1, 6, 9, 12, 29, 33, 6, 14, 14, 14, 17, 18, 20, 21, 14, 14, 15, 16, 17, 18, 19, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28,
        29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 46,
    ];

    /// <summary>Whether a less probable symbol in the state swaps the sense of the more probable symbol (SWITCH).</summary>
    private static readonly byte[] Switch =
    [
        1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0,
    ];

    /// <summary>The probability state index of each context.</summary>
    private readonly byte[] _state;

    /// <summary>The current more probable symbol (0 or 1) of each context.</summary>
    private readonly byte[] _mps;

    /// <summary>The buffer holding the segment being decoded.</summary>
    private byte[] _data = [];

    /// <summary>The index of the next byte to read.</summary>
    private int _pos;

    /// <summary>The index one past the last byte of the segment.</summary>
    private int _end;

    /// <summary>The code register (C).</summary>
    private uint _c;

    /// <summary>The interval register (A).</summary>
    private uint _a;

    /// <summary>The number of bits left to shift before the next byte is needed (CT).</summary>
    private int _ct;

    /// <summary>The number of fill bytes the decoder has been fed (marker or end-of-segment 0xFF).</summary>
    private long _fillBytes;

    /// <summary>The most fill bytes the decoder may be fed before it reports exhausted data.</summary>
    private long _maxFillBytes = long.MaxValue;

    /// <summary>Initializes a decoder with <paramref name="contextCount"/> contexts, all in state 0 with MPS 0.</summary>
    /// <param name="contextCount">The number of contexts; the caller sizes it to the largest context index it uses plus one.</param>
    public MqArithmeticDecoder(int contextCount)
    {
        _state = new byte[contextCount];
        _mps = new byte[contextCount];
    }

    /// <summary>Gets the number of contexts of the decoder.</summary>
    public int ContextCount => _state.Length;

    /// <summary>Resets every context to state 0 with MPS 0; the caller then sets any codec-specific initial states.</summary>
    public void ResetContexts()
    {
        Array.Clear(_state);
        Array.Clear(_mps);
    }

    /// <summary>Sets one context to a given probability state (with MPS 0), as a codec's initial states require.</summary>
    /// <param name="context">The context index.</param>
    /// <param name="state">The probability state index (0 to 46).</param>
    public void SetContext(int context, int state)
    {
        _state[context] = (byte)state;
        _mps[context] = 0;
    }

    /// <summary>Copies the states of a range of contexts, so a codec can carry them to a later decoding (JBIG2 retained contexts).</summary>
    /// <param name="start">The first context of the range.</param>
    /// <param name="count">The number of contexts in the range.</param>
    /// <returns>The probability state indexes and the more probable symbols of the range, in two arrays of <paramref name="count"/> entries.</returns>
    public (byte[] State, byte[] Mps) SaveContexts(int start, int count) =>
        (_state.AsSpan(start, count).ToArray(), _mps.AsSpan(start, count).ToArray());

    /// <summary>Sets a range of contexts to states saved by <see cref="SaveContexts"/>.</summary>
    /// <param name="start">The first context of the range.</param>
    /// <param name="saved">The saved probability state indexes and more probable symbols.</param>
    public void RestoreContexts(int start, (byte[] State, byte[] Mps) saved)
    {
        saved.State.CopyTo(_state, start);
        saved.Mps.CopyTo(_mps, start);
    }

    /// <summary>Initializes the arithmetic decoder on a codeword segment (INITDEC).</summary>
    /// <param name="data">The buffer holding the segment.</param>
    /// <param name="start">The first byte of the segment.</param>
    /// <param name="length">The segment length in bytes.</param>
    /// <param name="maxFillBytes">
    ///     The most 0xFF fill bytes (the marker bytes of a terminated segment, or the bytes past its end) the decoder may
    ///     consume before it throws <see cref="InvalidDataException"/>. The recommendations specify the fill, and a
    ///     JPEG 2000 code-block segment may legitimately be decoded far into it, so the default is unbounded; a codec
    ///     whose segments are always complete (JBIG2) passes a small bound so that truncated data is detected. A
    ///     correctly terminated segment never needs more than the few bytes the decoder registers look ahead.
    /// </param>
    /// <exception cref="InvalidDataException">Thrown (by this method or a later decode) when the fill bound is exceeded.</exception>
    public void Init(byte[] data, int start, int length, long maxFillBytes = long.MaxValue)
    {
        _data = data;
        _pos = start;
        _end = start + length;
        _fillBytes = 0;
        _maxFillBytes = maxFillBytes;
        _c = (uint)ByteAt(_pos) << 16;
        ByteIn();
        _c <<= 7;
        _ct -= 7;
        _a = 0x8000;
    }

    /// <summary>Gets the number of fill bytes consumed since <see cref="Init"/>; for tests and diagnostics.</summary>
    public long FillBytes => _fillBytes;

    /// <summary>Decodes one decision in context <paramref name="cx"/> (DECODE).</summary>
    /// <param name="cx">The context index, below <see cref="ContextCount"/>.</param>
    /// <returns>The decoded bit.</returns>
    public int DecodeBit(int cx)
    {
        int i = _state[cx];
        uint qe = Qe[i];
        int d;
        _a -= qe;
        if ((_c >> 16) < qe)
        {
            // Conditional exchange on the LPS interval.
            d = _a < qe ? TakeMps(cx, i) : TakeLps(cx, i);
            _a = qe;
            Renormalize();
        }
        else
        {
            _c -= qe << 16;
            if ((_a & 0x8000) == 0)
            {
                d = _a < qe ? TakeLps(cx, i) : TakeMps(cx, i);
                Renormalize();
            }
            else
            {
                d = _mps[cx];
            }
        }

        return d;
    }

    /// <summary>Takes the more probable symbol: advances the state and returns the symbol.</summary>
    private int TakeMps(int cx, int i)
    {
        _state[cx] = NextMps[i];
        return _mps[cx];
    }

    /// <summary>Takes the less probable symbol: switches the sense when the state says so, advances the state and returns the symbol.</summary>
    private int TakeLps(int cx, int i)
    {
        var d = 1 - _mps[cx];
        if (Switch[i] != 0)
        {
            _mps[cx] = (byte)(1 - _mps[cx]);
        }

        _state[cx] = NextLps[i];
        return d;
    }

    /// <summary>Reads a byte of the segment; past its end the decoder is fed 0xFF as if a marker followed.</summary>
    private int ByteAt(int index) => index < _end ? _data[index] : 0xFF;

    /// <summary>Loads the next byte into the code register (BYTEIN), honoring the marker and bit-stuffing rules.</summary>
    /// <exception cref="InvalidDataException">Thrown when more fill bytes are consumed than <see cref="Init"/> allowed.</exception>
    private void ByteIn()
    {
        var cur = ByteAt(_pos);
        var next = (uint)ByteAt(_pos + 1);
        if (cur == 0xFF)
        {
            if (next > 0x8F)
            {
                // A marker (or the end of the segment): 1-bits are fed without advancing, and counted
                if (++_fillBytes > _maxFillBytes)
                {
                    throw new InvalidDataException("The arithmetic-coded data ends before the decoding is complete.");
                }

                _c += 0xFF00;
                _ct = 8;
            }
            else
            {
                _pos++;
                _c += next << 9;
                _ct = 7;
            }
        }
        else
        {
            _pos++;
            _c += next << 8;
            _ct = 8;
        }
    }

    /// <summary>Shifts the registers left until the interval is normalized again (RENORMD).</summary>
    private void Renormalize()
    {
        do
        {
            if (_ct == 0)
            {
                ByteIn();
            }

            _a <<= 1;
            _c <<= 1;
            _ct--;
        }
        while ((_a & 0x8000) == 0);
    }
}
