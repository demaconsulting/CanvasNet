using System.IO.Compression;

namespace DemaConsulting.CanvasNet.Codecs;

/// <summary>
///     Supplies the pixels of one row of an image being written by <see cref="PngCodec.SaveRows"/>.
/// </summary>
/// <param name="y">The zero-based row index, from <c>0</c> to <c>height - 1</c>, requested in increasing order.</param>
/// <returns>
///     The row's pixels as RGBA bytes (four bytes per pixel: red, green, blue, alpha), exactly <c>width * 4</c> bytes. The
///     span must stay valid until the next call.
/// </returns>
internal delegate ReadOnlySpan<byte> PngRowSource(int y);

public static partial class PngCodec
{
    /// <summary>
    ///     Writes an image of any size as a PNG, taking its pixels one row at a time from <paramref name="rows"/> instead of
    ///     from a <see cref="Canvas.Surface"/>, so the image is not limited to <see cref="Canvas.Surface.MaxDimension"/>
    ///     and is never held as one raw buffer: the scanlines are compressed as they are produced, so the peak memory is the
    ///     compressed output plus one row.
    /// </summary>
    /// <remarks>
    ///     Internal: used by the <c>DemaConsulting.CanvasNet.Pdf</c> friend assembly to deliver single images larger than a
    ///     surface. The file has the same settings as <see cref="Save(Canvas.Surface, Stream, PngColorType)"/> (8-bit
    ///     samples, no interlacing, filter type 0 on every scanline, the same fixed compression level), so the same
    ///     pixels give the same bytes. A file wider or taller than <see cref="Canvas.Surface.MaxDimension"/> is a valid PNG
    ///     that <see cref="Load(Stream)"/> rejects (use <see cref="GetInfo(Stream)"/> to read its size).
    /// </remarks>
    /// <param name="stream">The stream to write the file to.</param>
    /// <param name="width">The width in pixels, at least one.</param>
    /// <param name="height">The height in pixels, at least one.</param>
    /// <param name="colorType">The color type to write: <see cref="PngColorType.Rgb"/> drops the alpha channel.</param>
    /// <param name="rows">The source of the rows.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> or <paramref name="rows"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="width"/> or <paramref name="height"/> is less than one, or <paramref name="colorType"/> is not
    ///     <see cref="PngColorType.Rgb"/> or <see cref="PngColorType.Rgba"/>.
    /// </exception>
    internal static void SaveRows(Stream stream, int width, int height, PngColorType colorType, PngRowSource rows)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        if (colorType != PngColorType.Rgb && colorType != PngColorType.Rgba)
        {
            throw new ArgumentOutOfRangeException(nameof(colorType), colorType, "Color type must be Rgb or Rgba.");
        }

        stream.Write(Signature, 0, Signature.Length);

        var channels = colorType == PngColorType.Rgba ? 4 : 3;
        var ihdrData = new byte[13];
        WriteUInt32Be(ihdrData, 0, (uint)width);
        WriteUInt32Be(ihdrData, 4, (uint)height);
        ihdrData[8] = SaveBitDepth;
        ihdrData[9] = (byte)colorType;
        ihdrData[10] = CompressionMethodZlib;
        ihdrData[11] = FilterMethodStandard;
        ihdrData[12] = InterlaceNone;
        WriteChunk(stream, "IHDR", ihdrData);

        // One scanline at a time: the filter-type byte (always 0, None) then the packed pixels, compressed straight away
        var rowBytes = checked(width * channels);
        var scanline = new byte[rowBytes + 1];
        using var compressedStream = new MemoryStream();
        using (var zlib = ZlibHelper.CreateCompressor(compressedStream))
        {
            for (var y = 0; y < height; y++)
            {
                var row = rows(y);
                if (row.Length != width * 4)
                {
                    throw new InvalidOperationException($"Row {y} has {row.Length} bytes; {width * 4} were expected.");
                }

                PackRow(row, scanline.AsSpan(1), width, channels);
                zlib.Write(scanline, 0, scanline.Length);
            }
        }

        var compressed = compressedStream.GetBuffer().AsSpan(0, (int)compressedStream.Length);
        var position = 0;
        while (position < compressed.Length)
        {
            var chunkLength = Math.Min(MaxIdatChunkSize, compressed.Length - position);
            WriteChunk(stream, "IDAT", compressed.Slice(position, chunkLength).ToArray());
            position += chunkLength;
        }

        WriteChunk(stream, "IEND", []);
    }
}
