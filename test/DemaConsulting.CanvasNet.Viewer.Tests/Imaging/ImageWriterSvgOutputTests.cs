using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Viewer.Tests.Imaging;

/// <summary>
///     Unit tests for the SVG output of the ImageWriter unit: the extension table, the refusal of an SVG output by every
///     writer of pixels, and the staging of SVG text.
/// </summary>
public class ImageWriterSvgOutputTests
{
    /// <summary>
    ///     Test that the extension <c>.svg</c> (in any case) and the format name <c>svg</c> resolve to the SVG format, and
    ///     that the name wins over another extension as the other format names do.
    /// </summary>
    [Fact]
    public void ImageWriter_ResolveFormat_SvgExtensionAndName_AreSvg()
    {
        // Arrange / Act
        var lower = ImageWriter.ResolveFormat("equation.svg", null);
        var upper = ImageWriter.ResolveFormat("EQUATION.SVG", null);
        var named = ImageWriter.ResolveFormat("equation.png", " SVG ");
        var pixels = ImageWriter.ResolveFormat("equation.svg", "png");

        // Assert
        Assert.Equal((OutputFormat.Svg, OutputFormat.Svg, OutputFormat.Svg, OutputFormat.Png), (lower, upper, named, pixels));
        Assert.Equal(".svg", Assert.Single(ImageWriter.ExtensionFormats, e => e.Value == OutputFormat.Svg).Key);
    }

    /// <summary>
    ///     Test that a writer of pixels refuses an SVG output with <c>usage-error</c>, before it writes anything.
    /// </summary>
    [Fact]
    public void ImageWriter_Write_SvgOutput_IsRefusedAsPixels()
    {
        // Arrange
        using var directory = new TempDirectory();
        using var surface = FixtureFactory.CreateGradient();
        var output = directory.Combine("pixels.svg");

        // Act
        var resolve = Assert.Throws<ViewerException>(() => ImageWriter.ResolvePixelFormat(output, null));
        var write = Assert.Throws<ViewerException>(() => ImageWriter.Write(surface, output, directory.Combine("in.png"), WriteOptions.Default));
        var named = Assert.Throws<ViewerException>(
            () => ImageWriter.Write(surface, directory.Combine("named.png"), directory.Combine("in.png"), WriteOptions.Default with { Format = OutputFormat.Svg }));

        // Assert
        Assert.Equal(ErrorCodes.UsageError, resolve.Code);
        Assert.Equal(ErrorCodes.UsageError, write.Code);
        Assert.Equal(ErrorCodes.UsageError, named.Code);
        Assert.Contains("SVG", write.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
        Assert.False(File.Exists(directory.Combine("named.png")));
    }

    /// <summary>
    ///     Test that SVG text is staged as UTF-8 without a byte-order mark, the result names the SVG format and the size, the
    ///     file appears only when the stage is committed, and an uncommitted stage leaves nothing behind.
    /// </summary>
    [Fact]
    public void ImageWriter_StageSvg_WritesUtf8TextOnCommit()
    {
        // Arrange
        using var directory = new TempDirectory();
        var output = directory.Combine("equation.svg");
        const string Svg = "<svg xmlns=\"http://www.w3.org/2000/svg\"><text>\u2211\U0001D465</text></svg>";

        // Act
        using (var abandoned = ImageWriter.StageSvg(Svg, 7, 3, output, directory.Combine("in.mml"), WriteOptions.Default))
        {
            Assert.False(File.Exists(output));
            Assert.Equal(OutputFormat.Svg, abandoned.Result.Format);
        }

        var leftovers = Directory.GetFiles(directory.Path);
        using var staged = ImageWriter.StageSvg(Svg, 7, 3, output, directory.Combine("in.mml"), WriteOptions.Default);
        var result = staged.Commit();

        // Assert
        Assert.Empty(leftovers);
        Assert.Equal((output, OutputFormat.Svg, 7, 3, false), (result.Path, result.Format, result.Width, result.Height, result.Flattened));
        var bytes = File.ReadAllBytes(output);
        Assert.Equal(bytes.Length, result.Bytes);
        Assert.Equal((byte)'<', bytes[0]);
        Assert.Equal(Svg, System.Text.Encoding.UTF8.GetString(bytes));
    }

    /// <summary>
    ///     Test that a contact sheet refuses an SVG output only through the pixel path: <c>ResolvePixelFormat</c> (used by every
    ///     command that writes pixels other than the montage) says that SVG is written by render and montage, and the montage
    ///     itself writes an SVG sheet for it.
    /// </summary>
    [Fact]
    public void MontageBuilder_Execute_SvgOutput_WritesAnSvgSheet()
    {
        // Arrange
        using var directory = new TempDirectory();
        using var surface = FixtureFactory.CreateGradient();
        var png = directory.Combine("in.png");
        Codecs.PngCodec.Save(surface, png);

        // Act
        var result = MontageBuilder.Execute([SourceLoader.Probe(png)], new MontageRequest(directory.Combine("sheet.svg")));
        var refused = Assert.Throws<ViewerException>(() => ImageWriter.ResolvePixelFormat(directory.Combine("sheet.svg"), null));

        // Assert: the sheet is an SVG and the pixel path still refuses the output with a message that names both commands
        Assert.Equal(OutputFormat.Svg, result.Written.Format);
        Assert.StartsWith("<svg ", File.ReadAllText(directory.Combine("sheet.svg")), StringComparison.Ordinal);
        Assert.Equal(ErrorCodes.UsageError, refused.Code);
        Assert.Contains("montage", refused.Message, StringComparison.Ordinal);
    }
}
