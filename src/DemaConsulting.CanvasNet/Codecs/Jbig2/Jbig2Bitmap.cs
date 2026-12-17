namespace DemaConsulting.CanvasNet.Codecs;

/// <summary>
///     A bilevel bitmap with one bit per pixel, as the JBIG2 decoder builds regions and the page: rows are packed
///     most significant bit first, and a set bit is a black pixel (the JBIG2 convention).
/// </summary>
/// <remarks>
///     <para>
///         The padding bits of a row (those beyond <see cref="Width"/> in its last byte) are always zero, so a row can
///         be compared, copied and combined as whole bytes. A bitmap never allocates more than the caller asked for:
///         the decoder checks every size against <see cref="Jbig2DecoderLimits"/> before it constructs one, and
///         <see cref="GrowTo"/> grows geometrically so a page of unknown height built stripe by stripe costs
///         amortized linear time. One instance is not thread-safe.
///     </para>
/// </remarks>
internal sealed class Jbig2Bitmap
{
    /// <summary>The combination operator OR (JBIG2 region flag value 0).</summary>
    internal const int OperatorOr = 0;

    /// <summary>The combination operator AND (value 1).</summary>
    internal const int OperatorAnd = 1;

    /// <summary>The combination operator XOR (value 2).</summary>
    internal const int OperatorXor = 2;

    /// <summary>The combination operator XNOR (value 3).</summary>
    internal const int OperatorXnor = 3;

    /// <summary>The combination operator REPLACE (value 4).</summary>
    internal const int OperatorReplace = 4;

    /// <summary>The mask of the pixel bits that belong to the image in the last byte of a row.</summary>
    private readonly byte _lastByteMask;

    /// <summary>Whether new rows start black (otherwise white).</summary>
    private readonly bool _fillBlack;

    /// <summary>
    ///     Initializes a bitmap of <paramref name="width"/> x <paramref name="height"/> pixels, all white or all black.
    /// </summary>
    /// <param name="width">The width in pixels, at least one.</param>
    /// <param name="height">The height in pixels, zero or more.</param>
    /// <param name="black">Whether every pixel starts black (otherwise white); rows added by <see cref="GrowTo"/> start the same way.</param>
    /// <remarks>The caller has checked <c>width * height</c> against its limits; the byte count is still checked to fit an array.</remarks>
    /// <exception cref="InvalidDataException">Thrown when the pixel bytes would not fit in one array.</exception>
    public Jbig2Bitmap(int width, int height, bool black)
    {
        Width = width;
        Stride = (width + 7) >> 3;
        _lastByteMask = (width & 7) == 0 ? (byte)0xFF : (byte)(0xFF << (8 - (width & 7)));
        _fillBlack = black;
        Height = height;
        var bytes = (long)Stride * height;
        if (bytes > Array.MaxLength)
        {
            throw new InvalidDataException("Invalid JBIG2 data: the bitmap is too large to hold.");
        }

        // A new array is zero, that is white
        Data = new byte[bytes];
        if (black)
        {
            FillRows(0, height);
        }
    }

    /// <summary>Gets the width in pixels.</summary>
    public int Width { get; }

    /// <summary>Gets the height in pixels (the logical height: <see cref="Data"/> may hold more rows after a growth).</summary>
    public int Height { get; private set; }

    /// <summary>Gets the number of bytes of one row.</summary>
    public int Stride { get; }

    /// <summary>Gets the packed pixels, <see cref="Stride"/> bytes per row; rows beyond <see cref="Height"/> may exist but are unused.</summary>
    public byte[] Data { get; private set; }

    /// <summary>Gets a pixel; a position outside the bitmap is white (0), as the context formation of the coding templates requires.</summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>1 for black, 0 for white.</returns>
    public int GetPixel(int x, int y)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height)
        {
            return 0;
        }

        return (Data[(y * Stride) + (x >> 3)] >> (7 - (x & 7))) & 1;
    }

    /// <summary>Makes a pixel black; the position must be inside the bitmap.</summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    public void SetBlack(int x, int y) => Data[(y * Stride) + (x >> 3)] |= (byte)(0x80 >> (x & 7));

    /// <summary>Makes the pixels <c>[start, end)</c> of a row black; the range must be inside the row.</summary>
    /// <param name="y">The row.</param>
    /// <param name="start">The first column.</param>
    /// <param name="end">One past the last column.</param>
    public void SetBlackRun(int y, int start, int end)
    {
        for (var x = start; x < end; x++)
        {
            SetBlack(x, y);
        }
    }

    /// <summary>Copies row <paramref name="source"/> over row <paramref name="target"/> (typical prediction repeats a row).</summary>
    /// <param name="target">The row to overwrite.</param>
    /// <param name="source">The row to copy; a negative row is the imaginary all-white row above the bitmap.</param>
    public void CopyRow(int target, int source)
    {
        if (source < 0)
        {
            Array.Clear(Data, target * Stride, Stride);
            return;
        }

        Buffer.BlockCopy(Data, source * Stride, Data, target * Stride, Stride);
    }

    /// <summary>
    ///     Grows the bitmap to at least <paramref name="height"/> rows; the new rows have the fill the bitmap was made
    ///     with. Does nothing when the bitmap is already tall enough.
    /// </summary>
    /// <param name="height">The wanted height; the caller has checked it against its limits.</param>
    /// <exception cref="InvalidDataException">Thrown when the pixel bytes would not fit in one array.</exception>
    public void GrowTo(int height)
    {
        if (height <= Height)
        {
            return;
        }

        var needed = (long)Stride * height;
        if (needed > Array.MaxLength)
        {
            throw new InvalidDataException("Invalid JBIG2 data: the bitmap is too large to hold.");
        }

        // Grow geometrically so a page of unknown height built a stripe at a time is amortized linear
        if (needed > Data.Length)
        {
            var capacity = Math.Min(Array.MaxLength, Math.Max(needed, (long)Data.Length * 2));
            var grown = Data;
            Array.Resize(ref grown, (int)capacity);
            Data = grown;
        }

        var oldHeight = Height;
        Height = height;
        FillRows(oldHeight, height);
    }

    /// <summary>Reduces the logical height (the page's final height is known once its last stripe ends).</summary>
    /// <param name="height">The new height; a larger value leaves the height unchanged.</param>
    public void Truncate(int height) => Height = Math.Min(Height, height);

    /// <summary>
    ///     Combines <paramref name="source"/> onto this bitmap with its top-left pixel at <c>(x, y)</c>, clipping what
    ///     falls outside, per ITU-T T.88 section 7.4.1.5 (the region's external combination operator).
    /// </summary>
    /// <param name="source">The region bitmap; its padding bits are zero.</param>
    /// <param name="x">The destination column of the source's left edge; may be negative.</param>
    /// <param name="y">The destination row of the source's top edge; may be negative.</param>
    /// <param name="combinationOperator">One of the <c>Operator*</c> values.</param>
    /// <exception cref="InvalidDataException">Thrown when <paramref name="combinationOperator"/> is not defined.</exception>
    public void Compose(Jbig2Bitmap source, long x, long y, int combinationOperator)
    {
        if (combinationOperator is < OperatorOr or > OperatorReplace)
        {
            throw new InvalidDataException($"Invalid JBIG2 data: combination operator {combinationOperator} is not defined.");
        }

        // The part of the source that lands inside this bitmap, worked out in 64 bits and checked before it is narrowed
        // (a text region places symbols at coordinates far outside the region)
        var sx0Long = Math.Max(0, -x);
        var sx1Long = Math.Min(source.Width, Width - x);
        var sy0Long = Math.Max(0, -y);
        var sy1Long = Math.Min(source.Height, Height - y);
        if (sx0Long >= sx1Long || sy0Long >= sy1Long)
        {
            return;
        }

        var sx0 = (int)sx0Long;
        var sx1 = (int)sx1Long;
        var sy0 = (int)sy0Long;
        var sy1 = (int)sy1Long;

        // A byte-aligned destination is combined a byte at a time; everything else (and the tail) pixel by pixel
        var aligned = x >= 0 && (x & 7) == 0;
        var fullBytes = aligned ? sx1 >> 3 : 0;
        for (var sy = sy0; sy < sy1; sy++)
        {
            var dstRow = (int)(y + sy) * Stride;
            var srcRow = sy * source.Stride;
            var tailStart = sx0;
            if (aligned)
            {
                var dstByte = dstRow + (int)(x >> 3);
                for (var b = 0; b < fullBytes; b++)
                {
                    Data[dstByte + b] = CombineByte(Data[dstByte + b], source.Data[srcRow + b], combinationOperator);
                }

                tailStart = fullBytes << 3;
            }

            for (var sx = tailStart; sx < sx1; sx++)
            {
                var dx = (int)(x + sx);
                var s = (source.Data[srcRow + (sx >> 3)] >> (7 - (sx & 7))) & 1;
                var bit = (byte)(0x80 >> (dx & 7));
                var index = dstRow + (dx >> 3);
                var d = (Data[index] & bit) != 0 ? 1 : 0;
                var r = combinationOperator switch
                {
                    OperatorOr => d | s,
                    OperatorAnd => d & s,
                    OperatorXor => d ^ s,
                    OperatorXnor => 1 ^ d ^ s,
                    _ => s,
                };
                Data[index] = (byte)(r == 1 ? Data[index] | bit : Data[index] & ~bit);
            }
        }
    }

    /// <summary>Combines eight destination pixels with eight source pixels.</summary>
    private static byte CombineByte(byte destination, byte source, int combinationOperator) => combinationOperator switch
    {
        OperatorOr => (byte)(destination | source),
        OperatorAnd => (byte)(destination & source),
        OperatorXor => (byte)(destination ^ source),
        OperatorXnor => (byte)~(destination ^ source),
        _ => source,
    };

    /// <summary>Gives the rows <c>[from, to)</c> the fill of the bitmap, keeping the padding bits of every row zero.</summary>
    private void FillRows(int from, int to)
    {
        for (var y = from; y < to; y++)
        {
            var row = y * Stride;
            if (_fillBlack)
            {
                Array.Fill(Data, (byte)0xFF, row, Stride);
                Data[row + Stride - 1] &= _lastByteMask;
            }
            else
            {
                Array.Clear(Data, row, Stride);
            }
        }
    }
}
