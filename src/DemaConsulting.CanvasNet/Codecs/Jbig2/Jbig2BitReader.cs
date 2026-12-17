namespace DemaConsulting.CanvasNet.Codecs;

/// <summary>
///     Reads the bits of a byte range most significant bit first: the bit order of the Huffman-coded parts of JBIG2
///     (the table segments, the symbol ID code lengths, and the Huffman-coded symbol dictionaries and text regions).
/// </summary>
/// <remarks>
///     Every read is bounded by the end of the range given at construction, so a truncated segment raises
///     <see cref="InvalidDataException"/> instead of reading the bytes of the next segment. One instance is not
///     thread-safe.
/// </remarks>
internal sealed class Jbig2BitReader
{
    /// <summary>The buffer.</summary>
    private readonly byte[] _data;

    /// <summary>The index one past the last byte of the range.</summary>
    private readonly int _end;

    /// <summary>The index of the byte the next bit comes from.</summary>
    private int _position;

    /// <summary>The number of bits of the current byte that are already consumed (0 to 7); 0 means at a byte boundary.</summary>
    private int _bitsUsed;

    /// <summary>Initializes a reader of <c>data[start .. start + length)</c>.</summary>
    /// <param name="data">The buffer.</param>
    /// <param name="start">The first byte to read.</param>
    /// <param name="length">The number of bytes in the range; the caller has checked them against the buffer.</param>
    public Jbig2BitReader(byte[] data, int start, int length)
    {
        _data = data;
        _position = start;
        _end = start + length;
    }

    /// <summary>Gets the index of the first byte not yet fully consumed (the current byte when part of it is read).</summary>
    public int BytePosition => _position;

    /// <summary>Gets the index one past the last byte of the range.</summary>
    public int End => _end;

    /// <summary>Reads one bit.</summary>
    /// <returns>0 or 1.</returns>
    /// <exception cref="InvalidDataException">Thrown when the range is exhausted.</exception>
    public int ReadBit()
    {
        if (_position >= _end)
        {
            throw Jbig2Decoder.Malformed("the Huffman-coded data ends before the decoding is complete.");
        }

        var bit = (_data[_position] >> (7 - _bitsUsed)) & 1;
        if (++_bitsUsed == 8)
        {
            _bitsUsed = 0;
            _position++;
        }

        return bit;
    }

    /// <summary>Reads <paramref name="count"/> bits as an unsigned number, the first bit being the most significant.</summary>
    /// <param name="count">The number of bits, 0 to 32.</param>
    /// <returns>The value.</returns>
    /// <exception cref="InvalidDataException">Thrown when the range ends first.</exception>
    public uint ReadBits(int count)
    {
        uint value = 0;
        for (var i = 0; i < count; i++)
        {
            value = (value << 1) | (uint)ReadBit();
        }

        return value;
    }

    /// <summary>Skips the rest of the current byte so the next read starts at a byte boundary.</summary>
    public void AlignToByte()
    {
        if (_bitsUsed != 0)
        {
            _bitsUsed = 0;
            _position++;
        }
    }

    /// <summary>Skips a number of whole bytes; the reader must be at a byte boundary.</summary>
    /// <param name="count">The number of bytes to skip.</param>
    /// <exception cref="InvalidDataException">Thrown when fewer bytes are left.</exception>
    public void SkipBytes(long count)
    {
        if (count < 0 || count > _end - _position)
        {
            throw Jbig2Decoder.Malformed("the Huffman-coded data ends before the decoding is complete.");
        }

        _position += (int)count;
    }
}
