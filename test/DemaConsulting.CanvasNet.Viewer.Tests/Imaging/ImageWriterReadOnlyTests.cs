using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Viewer.Tests.Imaging;

/// <summary>
///     Tests that an existing read-only output is refused before anything is touched, by every writer of outputs: the
///     image writer, the render operation (pixels and SVG), the flatten operation, and the montage operation.
/// </summary>
public class ImageWriterReadOnlyTests
{
    /// <summary>The content of an existing output; it is not an image, so a replacement would be noticed.</summary>
    private const string OldContent = "old content";

    /// <summary>A minimal SVG drawing.</summary>
    private const string SvgText = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"16\" height=\"16\"><rect width=\"8\" height=\"8\"/></svg>";

    /// <summary>
    ///     Asserts that a read-only output was refused and that nothing changed.
    /// </summary>
    /// <param name="exception">The refusal.</param>
    /// <param name="directory">The folder of the output.</param>
    /// <param name="target">The output.</param>
    /// <param name="names">The names that may be in the folder, besides the output.</param>
    private static void AssertRefused(ViewerException exception, TempDirectory directory, string target, params string[] names)
    {
        Assert.Equal(ErrorCodes.OutputWriteFailed, exception.Code);
        Assert.Contains("read-only", exception.Message, StringComparison.Ordinal);
        Assert.Contains(target, exception.Message, StringComparison.Ordinal);
        Assert.Equal(OldContent, File.ReadAllText(target));
        Assert.True((File.GetAttributes(target) & FileAttributes.ReadOnly) != 0);
        string[] expected = [.. names, Path.GetFileName(target)];
        Assert.Equal(expected.Order(StringComparer.Ordinal), ReadOnlyFile.Names(directory.Path));
    }

    /// <summary>
    ///     Test that writing pixels over a read-only output is refused with <c>output-write-failed</c>, that the file is
    ///     unchanged (still read-only) and no backup or temporary file is left, and that the same write works once the
    ///     output is writable.
    /// </summary>
    /// <param name="name">The output name, which selects the format.</param>
    [Theory]
    [InlineData("out.png")]
    [InlineData("out.jpg")]
    [InlineData("out.bmp")]
    [InlineData("out.tif")]
    public void ImageWriter_Write_ReadOnlyOutput_IsRefusedAndNothingChanges(string name)
    {
        // Arrange: an existing read-only output
        using var directory = new TempDirectory();
        var target = directory.Combine(name);
        File.WriteAllText(target, OldContent);
        using var surface = FixtureFactory.CreateGradient();

        // Act
        using (ReadOnlyFile.Create(target))
        {
            var exception = Assert.Throws<ViewerException>(() => ImageWriter.Write(surface, target, "in.png", WriteOptions.Default));

            // Assert: refused up front
            AssertRefused(exception, directory, target);
        }

        // Act / Assert: a writable output is replaced
        var written = ImageWriter.Write(surface, target, "in.png", WriteOptions.Default);
        Assert.True(written.Bytes > 0);
        Assert.NotEqual(OldContent, File.ReadAllText(target, System.Text.Encoding.Latin1));
        Assert.Equal([name], ReadOnlyFile.Names(directory.Path));
    }

    /// <summary>
    ///     Test that the check a command runs before it loads anything refuses a read-only output too.
    /// </summary>
    [Fact]
    public void ImageWriter_CheckTarget_ReadOnlyOutput_IsRefused()
    {
        // Arrange
        using var directory = new TempDirectory();
        var target = directory.Combine("out.png");
        File.WriteAllText(target, OldContent);

        // Act
        using var readOnly = ReadOnlyFile.Create(target);
        var single = Assert.Throws<ViewerException>(() => ImageWriter.CheckTarget(target, "in.png", false));
        var several = Assert.Throws<ViewerException>(() => ImageWriter.CheckTargets([directory.Combine("first.png"), target], ["in.png"], false));
        var clobber = Assert.Throws<ViewerException>(() => ImageWriter.CheckTarget(target, "in.png", true));

        // Assert: output-write-failed, except that no-clobber reports the existing output as it always did
        AssertRefused(single, directory, target);
        AssertRefused(several, directory, target);
        Assert.Equal(ErrorCodes.OutputExists, clobber.Code);
    }

    /// <summary>
    ///     Test that a set of outputs with one read-only target publishes nothing: the writable target keeps its content,
    ///     the read-only one is unchanged, and no backup or temporary file is left.
    /// </summary>
    [Fact]
    public void ImageWriter_PublishAll_ReadOnlyTarget_TouchesNothing()
    {
        // Arrange: two staged outputs, the second over a read-only file
        using var directory = new TempDirectory();
        var first = directory.Combine("first.png");
        var second = directory.Combine("second.png");
        File.WriteAllText(first, OldContent);
        File.WriteAllText(second, OldContent);
        using var surface = FixtureFactory.CreateGradient();
        var staged = new List<ImageWriter.StagedOutput>
        {
            ImageWriter.Stage(surface, first, "in.png", WriteOptions.Default),
            ImageWriter.Stage(surface, second, "in.png", WriteOptions.Default)
        };
        using var readOnly = ReadOnlyFile.Create(second);
        var steps = new List<ImageWriter.PublishStep>();

        // Act
        var exception = Assert.Throws<ViewerException>(() => ImageWriter.PublishAll(staged, (step, _) => steps.Add(step)));

        // Assert: refused before the first target was renamed, and everything staged was removed
        AssertRefused(exception, directory, second, "first.png");
        Assert.Equal(OldContent, File.ReadAllText(first));
        Assert.DoesNotContain(ImageWriter.PublishStep.Backup, steps);
        Assert.DoesNotContain(ImageWriter.PublishStep.Move, steps);
    }

    /// <summary>
    ///     Test that rendering to a read-only output is refused, for a pixel output and for an SVG output.
    /// </summary>
    /// <param name="name">The output name.</param>
    [Theory]
    [InlineData("out.svg")]
    [InlineData("out.png")]
    public void ImageRenderer_Execute_ReadOnlyOutput_IsRefusedAndNothingChanges(string name)
    {
        // Arrange: an SVG drawing and a read-only output
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteText(directory.Path, "in.svg", SvgText);
        var target = directory.Combine(name);
        File.WriteAllText(target, OldContent);
        var info = SourceLoader.Probe(input);

        // Act
        using var readOnly = ReadOnlyFile.Create(target);
        var exception = Assert.Throws<ViewerException>(() => ImageRenderer.Execute(info, new RenderRequest(target)));

        // Assert
        AssertRefused(exception, directory, target, "in.svg");
    }

    /// <summary>
    ///     Test that flattening to a read-only output is refused.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_ReadOnlyOutput_IsRefusedAndNothingChanges()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteText(directory.Path, "in.svg", SvgText);
        var target = directory.Combine("flat.svg");
        File.WriteAllText(target, OldContent);
        var info = SourceLoader.Probe(input);

        // Act
        using var readOnly = ReadOnlyFile.Create(target);
        var exception = Assert.Throws<ViewerException>(() => SvgFlattener.Execute(info, new FlattenRequest(target)));

        // Assert
        AssertRefused(exception, directory, target, "in.svg");
    }

    /// <summary>
    ///     Test that a contact sheet over a read-only output is refused, as pixels and as SVG.
    /// </summary>
    /// <param name="name">The output name.</param>
    [Theory]
    [InlineData("sheet.png")]
    [InlineData("sheet.svg")]
    public void MontageBuilder_Execute_ReadOnlyOutput_IsRefusedAndNothingChanges(string name)
    {
        // Arrange: a picture and a read-only output
        using var directory = new TempDirectory();
        var picture = directory.Combine("in.png");
        using (var surface = FixtureFactory.CreateGradient())
        {
            PngCodec.Save(surface, picture);
        }

        var target = directory.Combine(name);
        File.WriteAllText(target, OldContent);
        var info = SourceLoader.Probe(picture);

        // Act
        using var readOnly = ReadOnlyFile.Create(target);
        var exception = Assert.Throws<ViewerException>(() => MontageBuilder.Execute([info], new MontageRequest(target)));

        // Assert
        AssertRefused(exception, directory, target, "in.png");
    }
}
