using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;

namespace DemaConsulting.CanvasNet.Tests.Codecs;

/// <summary>
///     Tests of the internal row-by-row PNG writer <c>PngCodec.SaveRows</c>, which the PDF image decoder uses to write
///     images larger than a surface without holding them as a surface or as one raw buffer.
/// </summary>
public class PngCodecSaveRowsTests
{
    /// <summary>Builds a surface of varied pixels.</summary>
    private static Surface Pattern(int width, int height)
    {
        var surface = new Surface(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                surface[x, y] = new Rgba32((byte)(x * 7), (byte)(y * 13), (byte)((x * y) + 3), (byte)(255 - ((x + y) % 5)));
            }
        }

        return surface;
    }

    /// <summary>Proves that the row writer produces exactly the bytes of <c>Save</c> for the same pixels, in both color types.</summary>
    [Theory]
    [InlineData(PngColorType.Rgba)]
    [InlineData(PngColorType.Rgb)]
    public void PngCodec_SaveRows_SamePixelsAsSurface_GivesIdenticalBytes(PngColorType colorType)
    {
        // Arrange
        using var surface = Pattern(37, 23);
        using var expected = new MemoryStream();
        PngCodec.Save(surface, expected, colorType);

        // Act
        using var actual = new MemoryStream();
        PngCodec.SaveRows(actual, surface.Width, surface.Height, colorType, y => surface.GetRowSpanBytes(y));

        // Assert
        Assert.Equal(expected.ToArray(), actual.ToArray());
    }

    /// <summary>Proves that a file written by the row writer loads back to the pixels it was given.</summary>
    [Fact]
    public void PngCodec_SaveRows_ThenLoad_ReturnsPixels()
    {
        // Arrange
        using var surface = Pattern(9, 5);
        using var stream = new MemoryStream();

        // Act
        PngCodec.SaveRows(stream, surface.Width, surface.Height, PngColorType.Rgba, y => surface.GetRowSpanBytes(y));
        stream.Position = 0;
        using var loaded = PngCodec.Load(stream);

        // Assert
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                Assert.Equal(surface[x, y], loaded[x, y]);
            }
        }
    }

    /// <summary>Proves that the row writer writes an image wider than a surface, which <c>GetInfo</c> reads back (and <c>Load</c> refuses).</summary>
    [Fact]
    public void PngCodec_SaveRows_WiderThanSurface_WritesValidFileWithThatWidth()
    {
        // Arrange: 9000 x 2 pixels, each row a single repeated color
        const int width = Surface.MaxDimension + 808;
        var row = new byte[width * 4];
        for (var x = 0; x < width; x++)
        {
            row[x * 4] = (byte)x;
            row[(x * 4) + 3] = 255;
        }

        using var stream = new MemoryStream();

        // Act
        PngCodec.SaveRows(stream, width, 2, PngColorType.Rgba, _ => row);

        // Assert
        stream.Position = 0;
        var info = PngCodec.GetInfo(stream);
        Assert.Equal((width, 2), (info.Width, info.Height));
        stream.Position = 0;
        Assert.Throws<InvalidDataException>(() => PngCodec.Load(stream));
    }

    /// <summary>Proves that a row of the wrong length, a bad size or a bad color type is rejected.</summary>
    [Fact]
    public void PngCodec_SaveRows_InvalidArguments_Throw()
    {
        // Arrange
        using var stream = new MemoryStream();

        // Act / Assert
        Assert.Throws<InvalidOperationException>(() => PngCodec.SaveRows(stream, 2, 1, PngColorType.Rgba, _ => new byte[7]));
        Assert.Throws<ArgumentOutOfRangeException>(() => PngCodec.SaveRows(stream, 0, 1, PngColorType.Rgba, _ => new byte[4]));
        Assert.Throws<ArgumentOutOfRangeException>(() => PngCodec.SaveRows(stream, 1, 0, PngColorType.Rgba, _ => new byte[4]));
        Assert.Throws<ArgumentOutOfRangeException>(() => PngCodec.SaveRows(stream, 1, 1, (PngColorType)99, _ => new byte[4]));
        Assert.Throws<ArgumentNullException>(() => PngCodec.SaveRows(null!, 1, 1, PngColorType.Rgba, _ => new byte[4]));
        Assert.Throws<ArgumentNullException>(() => PngCodec.SaveRows(stream, 1, 1, PngColorType.Rgba, null!));
    }
}
