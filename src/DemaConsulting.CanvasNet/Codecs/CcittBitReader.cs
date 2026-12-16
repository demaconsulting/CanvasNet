namespace DemaConsulting.CanvasNet.Codecs;

/// <summary>
///     An MSB-first (high-order bit first, per ITU-T T.6's own bit-packing convention), single bit-at-a-time reader
///     over a byte array, with optional byte-boundary alignment for <c>/EncodedByteAlign</c> support and the look-ahead
///     the <c>EOL</c> and end-of-block codes of Group 3 need.
/// </summary>
/// <remarks>
///     Shared by the PDF <c>CCITTFaxDecode</c> filter and the JBIG2 MMR generic region (see
///     <see cref="CcittFaxCoding"/>). Reading past the end of the data throws instead of yielding fill bits, so a
///     truncated stream is reported where it ends. One instance is not thread-safe.
/// </remarks>
/// <param name="data">The data to read; the reader reads it in place and does not copy it.</param>
internal sealed class CcittBitReader(byte[] data)
{
    /// <summary>The fewest zero bits that precede the <c>1</c> bit of an <c>EOL</c> code (<c>000000000001</c>).</summary>
    internal const int EolZeroBits = 11;

    /// <summary>The number of bits of the data.</summary>
    private readonly long _bitLength = data.LongLength * 8;

    /// <summary>Gets or sets the position of the next bit to read, counted in bits from the start of the data.</summary>
    internal long Position { get; set; }

    /// <summary>Gets a value indicating whether every bit has been read.</summary>
    internal bool AtEnd => Position >= _bitLength;

    /// <summary>Reads and returns the next single bit (<c>0</c> or <c>1</c>).</summary>
    /// <returns>The bit.</returns>
    /// <exception cref="InvalidDataException">Thrown when the stream is exhausted.</exception>
    internal int ReadBit()
    {
        if (Position >= _bitLength)
        {
            throw new InvalidDataException("Truncated CCITTFaxDecode stream.");
        }

        return PeekBit(Position++);
    }

    /// <summary>Advances to the start of the next byte when not already at one (a no-op if already byte-aligned).</summary>
    internal void AlignToByte() => Position = (Position + 7) & ~7L;

    /// <summary>Determines whether every bit from the current position to the end of the data is zero (fill or padding).</summary>
    /// <returns><see langword="true"/> when no one bit remains.</returns>
    internal bool RemainingBitsAreZero()
    {
        for (var p = Position; p < _bitLength; p++)
        {
            if (PeekBit(p) != 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     Consumes an <c>EOL</c> code (eleven or more zero bits - the zeros beyond eleven being fill bits - and a one
    ///     bit) when one starts at the current position.
    /// </summary>
    /// <returns><see langword="true"/> when an <c>EOL</c> was consumed; otherwise the position is unchanged.</returns>
    internal bool TrySkipEol()
    {
        var p = Position;
        while (p < _bitLength && PeekBit(p) == 0)
        {
            p++;
        }

        if (p >= _bitLength || p - Position < EolZeroBits)
        {
            return false;
        }

        Position = p + 1;
        return true;
    }

    /// <summary>
    ///     Moves to the start of the next <c>EOL</c> code (its first zero bit) at or after the current position.
    /// </summary>
    /// <returns><see langword="false"/> when the data holds no further <c>EOL</c> (the position is then at the end).</returns>
    internal bool SeekEol()
    {
        var zeros = 0;
        for (var p = Position; p < _bitLength; p++)
        {
            if (PeekBit(p) == 0)
            {
                zeros++;
                continue;
            }

            if (zeros >= EolZeroBits)
            {
                Position = p - zeros;
                return true;
            }

            zeros = 0;
        }

        Position = _bitLength;
        return false;
    }

    /// <summary>Determines whether the complete <c>EOFB</c> (two <c>EOL</c> codes, 24 bits) starts at the current position.</summary>
    /// <returns><see langword="true"/> when the 24-bit pattern is next.</returns>
    internal bool IsEofbAhead()
    {
        if (Position + 24 > _bitLength)
        {
            return false;
        }

        for (var i = 0; i < 24; i++)
        {
            if (PeekBit(Position + i) != (i is 11 or 23 ? 1 : 0))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads the bit at <paramref name="position"/> without moving; the caller has checked the bounds.</summary>
    private int PeekBit(long position) => (data[position >> 3] >> (7 - (int)(position & 7))) & 1;
}
