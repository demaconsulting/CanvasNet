using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.ImageSources;

namespace DemaConsulting.CanvasNet.Tests.ImageSources;

/// <summary>
///     Tests of the raster content sniffing of <see cref="FolderImageResolver"/> for a file given as a stream: the
///     bytes choose the raster source only when no source claims the name, and nothing else is ever sniffed.
/// </summary>
public class FolderImageResolverSniffTests
{
    /// <summary>
    ///     Builds a small PNG file in memory.
    /// </summary>
    private static byte[] SolidPng(int width, int height)
    {
        using var surface = new Surface(width, height);
        using var stream = new MemoryStream();
        PngCodec.Save(surface, stream);
        return stream.ToArray();
    }

    /// <summary>
    ///     Test that PNG bytes with a missing or unknown extension are drawn by the raster source.
    /// </summary>
    [Theory]
    [InlineData("picture")]
    [InlineData("picture.dat")]
    [InlineData("picture.")]
    public void FolderImageResolver_RenderStream_PngBytesWithUnclaimedName_DrawnByRasterSource(string name)
    {
        // Arrange
        var resolver = new FolderImageResolver(null, [new RasterImageSource()]);
        using var content = new MemoryStream(SolidPng(5, 3));

        // Act
        var result = resolver.Render(content, name);

        // Assert
        using var surface = result.Surface;
        Assert.Equal((5, 3), (surface.Width, surface.Height));
        Assert.Equal("png", result.Format);
    }

    /// <summary>
    ///     Test that an Adam7-interlaced PNG without an extension is drawn too.
    /// </summary>
    [Fact]
    public void FolderImageResolver_RenderStream_InterlacedPngWithoutExtension_DrawnByRasterSource()
    {
        // Arrange
        var path = Path.Join(AppContext.BaseDirectory, "PngSuite", "basi2c08.png");
        var resolver = new FolderImageResolver(null, [new RasterImageSource()]);
        using var content = new MemoryStream(File.ReadAllBytes(path));

        // Act
        var result = resolver.Render(content, "image");

        // Assert
        using var surface = result.Surface;
        Assert.Equal((32, 32), (surface.Width, surface.Height));
    }

    /// <summary>
    ///     Test that the extension still decides when it is claimed: a name that a source claims is never re-routed by
    ///     the bytes, and a raster name with other raster bytes is decoded by content in the raster source.
    /// </summary>
    [Fact]
    public void FolderImageResolver_RenderStream_ClaimedExtension_StillChoosesSource_AndContentDecodesRaster()
    {
        // Arrange
        var resolver = new FolderImageResolver(null, [new RasterImageSource()]);
        using var png = new MemoryStream(SolidPng(4, 2));

        // Act: a PNG that is named .jpg
        var result = resolver.Render(png, "mislabeled.jpg");

        // Assert
        using var surface = result.Surface;
        Assert.Equal((4, 2), (surface.Width, surface.Height));
        Assert.Equal("png", result.Format);
    }

    /// <summary>
    ///     Test that bytes that are not a raster signature are never sniffed: text, SVG markup and PDF stay unsupported
    ///     when the name is unclaimed, so sniffing cannot reach a non-raster source.
    /// </summary>
    [Theory]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"4\" height=\"4\"/>")]
    [InlineData("%PDF-1.7 not really")]
    [InlineData("plain text")]
    public void FolderImageResolver_RenderStream_NonRasterBytesWithUnclaimedName_NotSupported(string text)
    {
        // Arrange
        var resolver = new FolderImageResolver(null, [new RasterImageSource()]);
        using var content = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text));

        // Act & Assert
        Assert.Throws<NotSupportedException>(() => resolver.Render(content, "unknown"));
    }

    /// <summary>
    ///     Test that sniffing finds no source when none claims the raster format's extension.
    /// </summary>
    [Fact]
    public void FolderImageResolver_RenderStream_PngBytesWithoutRasterSource_NotSupported()
    {
        // Arrange: no source in the set claims .png
        var resolver = new FolderImageResolver(null, []);
        using var content = new MemoryStream(SolidPng(2, 2));

        // Act & Assert
        Assert.Throws<NotSupportedException>(() => resolver.Render(content, "picture"));
    }
}
