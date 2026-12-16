namespace DemaConsulting.CanvasNet.Codecs;

public static partial class Jpeg2000Codec
{
    // ================================================================================================
    // The MQ arithmetic decoder (ITU-T T.800 Annex C) is shared with JBIG2: see MqArithmeticDecoder.
    // This file holds the JPEG 2000 context setup and the raw (bypass) bit reader.
    // ================================================================================================

    /// <summary>The number of MQ contexts used by the tier-1 coder (0-8 ZC, 9-13 SC, 14-16 MR, 17 RL, 18 UNI).</summary>
    private const int MqContextCount = 19;

    /// <summary>Resets all contexts of a tier-1 MQ decoder to their initial states (Table D.7).</summary>
    /// <param name="mq">The decoder whose contexts are reset.</param>
    private static void ResetTier1Contexts(MqArithmeticDecoder mq)
    {
        mq.ResetContexts();
        mq.SetContext(0, 4);
        mq.SetContext(17, 3);
        mq.SetContext(18, 46);
    }

    /// <summary>Reads the raw (selective arithmetic coding bypass) bits of a codeword segment.</summary>
    internal sealed class RawBitReader
    {
        private byte[] _data = [];
        private int _pos;
        private int _end;
        private int _c;
        private int _ct;

        /// <summary>Starts reading a raw segment.</summary>
        /// <param name="data">The buffer holding the segment.</param>
        /// <param name="start">The first byte of the segment.</param>
        /// <param name="length">The segment length in bytes.</param>
        public void Init(byte[] data, int start, int length)
        {
            _data = data;
            _pos = start;
            _end = start + length;
            _c = 0;
            _ct = 0;
        }

        /// <summary>Reads one raw bit; reading past the segment yields the 0xFF fill.</summary>
        /// <returns>The bit.</returns>
        public int ReadBit()
        {
            if (_ct == 0)
            {
                // A byte following 0xFF only has seven payload bits.
                var next = _pos < _end ? _data[_pos] : 0xFF;
                if (_c == 0xFF)
                {
                    if (next > 0x8F)
                    {
                        _c = 0xFF;
                        _ct = 8;
                    }
                    else
                    {
                        _c = next;
                        _pos++;
                        _ct = 7;
                    }
                }
                else
                {
                    _c = next;
                    if (_pos < _end)
                    {
                        _pos++;
                    }

                    _ct = 8;
                }
            }

            _ct--;
            return (_c >> _ct) & 1;
        }
    }
}
