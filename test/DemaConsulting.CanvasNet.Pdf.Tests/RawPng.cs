using System.IO.Compression;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Reads the pixels of a PNG file of any size that <see cref="PdfImageDecoder"/> wrote (8-bit RGB or RGBA, no
///     interlacing, filter type 0 on every scanline), without <see cref="DemaConsulting.CanvasNet.Codecs.PngCodec.Load(Stream)"/>,
///     which rejects an image larger than a surface can be.
/// </summary>
internal sealed class RawPng
{
    private readonly byte[] _scanlines;
    private readonly int _rowBytes;

    private RawPng(int width, int height, int channels, byte[] scanlines)
    {
        Width = width;
        Height = height;
        Channels = channels;
        _scanlines = scanlines;
        _rowBytes = (width * channels) + 1;
    }

    /// <summary>Gets the width in pixels.</summary>
    internal int Width { get; }

    /// <summary>Gets the height in pixels.</summary>
    internal int Height { get; }

    /// <summary>Gets the number of bytes per pixel: <c>3</c> for RGB, <c>4</c> for RGBA.</summary>
    internal int Channels { get; }

    /// <summary>Gets the pixel at a position as red, green, blue and alpha (255 for an RGB file).</summary>
    internal (byte R, byte G, byte B, byte A) this[int x, int y]
    {
        get
        {
            var offset = (y * _rowBytes) + 1 + (x * Channels);
            return (_scanlines[offset], _scanlines[offset + 1], _scanlines[offset + 2], Channels == 4 ? _scanlines[offset + 3] : (byte)255);
        }
    }

    /// <summary>Parses the file, asserting that it is a PNG of 8-bit RGB or RGBA pixels with unfiltered scanlines.</summary>
    /// <param name="png">The PNG file.</param>
    /// <returns>The parsed image.</returns>
    internal static RawPng Read(byte[] png)
    {
        Assert.True(png.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }), "not a PNG signature");
        var position = 8;
        int width = 0, height = 0, channels = 0;
        using var idat = new MemoryStream();
        while (position < png.Length)
        {
            var length = (png[position] << 24) | (png[position + 1] << 16) | (png[position + 2] << 8) | png[position + 3];
            var type = System.Text.Encoding.ASCII.GetString(png, position + 4, 4);
            var data = position + 8;
            if (type == "IHDR")
            {
                width = (png[data] << 24) | (png[data + 1] << 16) | (png[data + 2] << 8) | png[data + 3];
                height = (png[data + 4] << 24) | (png[data + 5] << 16) | (png[data + 6] << 8) | png[data + 7];
                Assert.Equal(8, png[data + 8]);
                channels = png[data + 9] == 6 ? 4 : 3;
                Assert.Equal(0, png[data + 12]);
            }
            else if (type == "IDAT")
            {
                idat.Write(png, data, length);
            }

            position = data + length + 4;
        }

        idat.Position = 0;
        using var inflated = new MemoryStream();
        using (var zlib = new ZLibStream(idat, CompressionMode.Decompress))
        {
            zlib.CopyTo(inflated);
        }

        var scanlines = inflated.ToArray();
        var rowBytes = (width * channels) + 1;
        Assert.Equal((long)rowBytes * height, scanlines.Length);
        for (var y = 0; y < height; y++)
        {
            Assert.Equal(0, scanlines[y * rowBytes]);
        }

        return new RawPng(width, height, channels, scanlines);
    }
}
