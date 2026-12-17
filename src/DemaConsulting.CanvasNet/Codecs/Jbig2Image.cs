namespace DemaConsulting.CanvasNet.Codecs;

/// <summary>
///     A decoded JBIG2 page: a bilevel bitmap with one bit per pixel, packed most significant bit first, in which a
///     set bit is a black pixel (the JBIG2 convention).
/// </summary>
/// <remarks>
///     <para>
///         The result is a plain data holder: <see cref="Bits"/> holds <see cref="Height"/> rows of
///         <see cref="Stride"/> bytes, and the padding bits at the end of each row are zero. Converting to another
///         pixel convention (for example the PDF <c>DeviceGray</c> one in which black is 0) is the caller's concern.
///         Instances are immutable and safe to share between threads.
///     </para>
/// </remarks>
public sealed class Jbig2Image
{
    /// <summary>The packed pixels.</summary>
    private readonly byte[] _bits;

    /// <summary>Initializes an image over packed pixels the decoder owns.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="bits">The packed rows; the image keeps the array.</param>
    internal Jbig2Image(int width, int height, byte[] bits)
    {
        Width = width;
        Height = height;
        Stride = (width + 7) >> 3;
        _bits = bits;
    }

    /// <summary>Gets the width in pixels.</summary>
    public int Width { get; }

    /// <summary>Gets the height in pixels.</summary>
    public int Height { get; }

    /// <summary>Gets the number of bytes of one row, <c>(Width + 7) / 8</c>.</summary>
    public int Stride { get; }

    /// <summary>Gets the packed pixels: <see cref="Height"/> rows of <see cref="Stride"/> bytes, a set bit being black.</summary>
    public ReadOnlySpan<byte> Bits => _bits;

    /// <summary>Gets one packed row.</summary>
    /// <param name="y">The row, from 0 to <see cref="Height"/> - 1.</param>
    /// <returns>The <see cref="Stride"/> bytes of the row.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="y"/> is outside the image.</exception>
    public ReadOnlySpan<byte> GetRow(int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Height);
        return _bits.AsSpan(y * Stride, Stride);
    }

    /// <summary>Determines whether a pixel is black.</summary>
    /// <param name="x">The column, from 0 to <see cref="Width"/> - 1.</param>
    /// <param name="y">The row, from 0 to <see cref="Height"/> - 1.</param>
    /// <returns><see langword="true"/> for a black pixel.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the position is outside the image.</exception>
    public bool IsBlack(int x, int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(x);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(x, Width);
        return (GetRow(y)[x >> 3] & (0x80 >> (x & 7))) != 0;
    }
}
