using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Viewer.Imaging;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Viewer.Tests.Imaging;

/// <summary>
///     Unit tests for the ImageWriter class: format resolution, encoding, atomic writes, and the overwrite policy.
/// </summary>
public class ImageWriterTests
{
    /// <summary>
    ///     The white that a JPEG is flattened over by default.
    /// </summary>
    private static readonly Rgba32 White = new(255, 255, 255, 255);

    /// <summary>
    ///     Gets the file extensions that select each output format, as theory data.
    /// </summary>
    public static TheoryData<string, string> ExtensionFormats =>
        new()
        {
            { "out.png", "png" },
            { "out.PNG", "png" },
            { "out.jpg", "jpeg" },
            { "out.jpeg", "jpeg" },
            { "out.bmp", "bmp" },
            { "out.tif", "tiff" },
            { "out.tiff", "tiff" },
            { "dir.with.dots/out.png", "png" }
        };

    /// <summary>
    ///     Test that the extension selects the format.
    /// </summary>
    /// <param name="path">The output path.</param>
    /// <param name="expected">The expected format name.</param>
    [Theory]
    [MemberData(nameof(ExtensionFormats))]
    public void ImageWriter_ResolveFormat_Extension_SelectsFormat(string path, string expected)
    {
        // Arrange / Act: resolve the format without an option
        var format = ImageWriter.ResolveFormat(path, null);

        // Assert: the format of the extension
        Assert.Equal(expected, format.ToFormatName());
    }

    /// <summary>
    ///     Test that the format option wins over the extension and accepts the short names.
    /// </summary>
    /// <param name="option">The option value.</param>
    /// <param name="expected">The expected format name.</param>
    [Theory]
    [InlineData("png", "png")]
    [InlineData("JPEG", "jpeg")]
    [InlineData("jpg", "jpeg")]
    [InlineData("bmp", "bmp")]
    [InlineData("tiff", "tiff")]
    [InlineData("tif", "tiff")]
    [InlineData(" png ", "png")]
    public void ImageWriter_ResolveFormat_FormatOption_WinsOverExtension(string option, string expected)
    {
        // Arrange / Act: resolve the format for an output whose extension says something else
        var format = ImageWriter.ResolveFormat("out.xyz", option);

        // Assert: the option's format
        Assert.Equal(expected, format.ToFormatName());
    }

    /// <summary>
    ///     Test that an unknown format option and a missing or unknown extension are usage errors.
    /// </summary>
    [Fact]
    public void ImageWriter_ResolveFormat_UnknownFormat_ThrowsUsageError()
    {
        // Arrange / Act
        var option = Assert.Throws<ViewerException>(() => ImageWriter.ResolveFormat("out.png", "gif"));
        var none = Assert.Throws<ViewerException>(() => ImageWriter.ResolveFormat("out", null));
        var unknown = Assert.Throws<ViewerException>(() => ImageWriter.ResolveFormat("out.xyz", null));

        // Assert: usage errors that say what to do
        Assert.All(new[] { option, none, unknown }, e => Assert.Equal(ErrorCodes.UsageError, e.Code));
        Assert.Contains("Unknown output format 'gif'", option.Message);
        Assert.Contains("no extension", none.Message);
        Assert.Contains("'.xyz'", unknown.Message);
        Assert.Equal("Use .png, .jpg, .bmp, or .tif, or name the format explicitly.", unknown.Hint);
    }

    /// <summary>
    ///     Test that the lossless formats are written with every pixel and the right size.
    /// </summary>
    /// <param name="extension">The extension of the output.</param>
    [Theory]
    [InlineData(".png")]
    [InlineData(".bmp")]
    [InlineData(".tif")]
    public void ImageWriter_Write_LosslessFormat_KeepsEveryPixelIncludingAlpha(string extension)
    {
        // Arrange: an image with transparency
        using var directory = new TempDirectory();
        using var surface = FixtureFactory.CreateTranslucent();
        var output = directory.Combine("out" + extension);

        // Act: write it
        var result = ImageWriter.Write(surface, output, "in.png", WriteOptions.Default);

        // Assert: the result describes the file, and the decoded pixels are the surface's
        Assert.Equal(output, result.Path);
        Assert.Equal(FixtureFactory.Width, result.Width);
        Assert.Equal(FixtureFactory.Height, result.Height);
        Assert.Equal(new FileInfo(output).Length, result.Bytes);
        Assert.False(result.Flattened);
        using var decoded = SurfaceAssert.Load(output);
        SurfaceAssert.Equal(surface, decoded);
    }

    /// <summary>
    ///     Test that a JPEG is written close to the pixels of an opaque image.
    /// </summary>
    [Fact]
    public void ImageWriter_Write_JpegOfOpaqueImage_IsCloseAndNotFlattened()
    {
        // Arrange: an opaque image
        using var directory = new TempDirectory();
        using var surface = FixtureFactory.CreateGradient();
        var output = directory.Combine("out.jpg");

        // Act: write it
        var result = ImageWriter.Write(surface, output, "in.png", WriteOptions.Default);

        // Assert: the format, nothing was flattened, and the pixels are close
        Assert.Equal(OutputFormat.Jpeg, result.Format);
        Assert.False(result.Flattened);
        using var decoded = JpegCodec.Load(output);
        SurfaceAssert.Close(surface, decoded, 64);
    }

    /// <summary>
    ///     Test that a JPEG of an image with transparency is flattened over the background.
    /// </summary>
    [Fact]
    public void ImageWriter_Write_JpegOfTransparentImage_FlattensOverBackground()
    {
        // Arrange: a fully transparent image, written over white and over black
        using var directory = new TempDirectory();
        using var surface = new Surface(16, 16);
        var overWhite = directory.Combine("white.jpg");
        var overBlack = directory.Combine("black.jpg");

        // Act
        var whiteResult = ImageWriter.Write(surface, overWhite, "in.png", WriteOptions.Default);
        var blackResult = ImageWriter.Write(surface, overBlack, "in.png", WriteOptions.Default with { FlattenBackground = new Rgba32(0, 0, 0, 255) });

        // Assert: flattened, white and black as asked, and the source surface is unchanged
        Assert.True(whiteResult.Flattened);
        Assert.True(blackResult.Flattened);
        using var white = JpegCodec.Load(overWhite);
        using var black = JpegCodec.Load(overBlack);
        Assert.InRange(white[8, 8].R, 250, 255);
        Assert.InRange(black[8, 8].R, 0, 5);
        Assert.Equal(0, surface[8, 8].A);
    }

    /// <summary>
    ///     Test that the quality changes the size of a JPEG.
    /// </summary>
    [Fact]
    public void ImageWriter_Write_JpegQuality_ChangesFileSize()
    {
        // Arrange: a detailed image, written at a low and a high quality
        using var directory = new TempDirectory();
        using var surface = FixtureFactory.CreateGradient(64, 64);

        // Act
        var low = ImageWriter.Write(surface, directory.Combine("low.jpg"), "in.png", WriteOptions.Default with { Quality = 5 });
        var high = ImageWriter.Write(surface, directory.Combine("high.jpg"), "in.png", WriteOptions.Default with { Quality = 100 });

        // Assert: the higher quality is larger
        Assert.True(high.Bytes > low.Bytes, $"{high.Bytes} should be larger than {low.Bytes}");
    }

    /// <summary>
    ///     Test that the format option decides the encoding whatever the extension.
    /// </summary>
    [Fact]
    public void ImageWriter_Write_FormatOption_EncodesThatFormat()
    {
        // Arrange: an output named .dat written as BMP
        using var directory = new TempDirectory();
        using var surface = FixtureFactory.CreateGradient();
        var output = directory.Combine("out.dat");

        // Act
        var result = ImageWriter.Write(surface, output, "in.png", WriteOptions.Default with { Format = OutputFormat.Bmp });

        // Assert: it is a BMP
        Assert.Equal(OutputFormat.Bmp, result.Format);
        using var decoded = BmpCodec.Load(output);
        SurfaceAssert.Equal(surface, decoded);
    }

    /// <summary>
    ///     Test that the encoders are deterministic.
    /// </summary>
    /// <param name="extension">The extension of the output.</param>
    [Theory]
    [InlineData(".png")]
    [InlineData(".jpg")]
    [InlineData(".bmp")]
    [InlineData(".tif")]
    public void ImageWriter_Write_SamePixelsTwice_WritesIdenticalBytes(string extension)
    {
        // Arrange: an image
        using var directory = new TempDirectory();
        using var surface = FixtureFactory.CreateTranslucent(33, 21);

        // Act: write it twice
        ImageWriter.Write(surface, directory.Combine("a" + extension), "in.png", WriteOptions.Default);
        ImageWriter.Write(surface, directory.Combine("b" + extension), "in.png", WriteOptions.Default);

        // Assert: the same bytes
        Assert.Equal(File.ReadAllBytes(directory.Combine("a" + extension)), File.ReadAllBytes(directory.Combine("b" + extension)));
    }

    /// <summary>
    ///     Test that an existing output is overwritten by default and no temporary file is left behind.
    /// </summary>
    [Fact]
    public void ImageWriter_Write_ExistingOutput_IsOverwrittenWithoutLeftovers()
    {
        // Arrange: an existing output with other content
        using var directory = new TempDirectory();
        using var surface = FixtureFactory.CreateGradient();
        var output = directory.Combine("out.png");
        File.WriteAllText(output, "old content");

        // Act: write over it
        ImageWriter.Write(surface, output, "in.png", WriteOptions.Default);

        // Assert: the new image is there, and the directory holds only the output
        using var decoded = PngCodec.Load(output);
        SurfaceAssert.Equal(surface, decoded);
        Assert.Equal([output], Directory.GetFileSystemEntries(directory.Path));
    }

    /// <summary>
    ///     Test that an existing output is kept untouched when overwriting is disabled.
    /// </summary>
    [Fact]
    public void ImageWriter_Write_NoClobberAndExistingOutput_ThrowsOutputExistsAndKeepsFile()
    {
        // Arrange: an existing output
        using var directory = new TempDirectory();
        using var surface = FixtureFactory.CreateGradient();
        var output = directory.Combine("out.png");
        File.WriteAllText(output, "old content");

        // Act
        var exception = Assert.Throws<ViewerException>(
            () => ImageWriter.Write(surface, output, "in.png", WriteOptions.Default with { NoClobber = true }));

        // Assert: output-exists, the file is untouched, and no temporary file was left
        Assert.Equal(ErrorCodes.OutputExists, exception.Code);
        Assert.Equal("Clear WriteOptions.NoClobber to overwrite it, or choose a different output path.", exception.Hint);
        Assert.Equal("old content", File.ReadAllText(output));
        Assert.Single(Directory.GetFileSystemEntries(directory.Path));
    }

    /// <summary>
    ///     Test that no-clobber still writes a new file.
    /// </summary>
    [Fact]
    public void ImageWriter_Write_NoClobberAndNewOutput_WritesFile()
    {
        // Arrange: no existing output
        using var directory = new TempDirectory();
        using var surface = FixtureFactory.CreateGradient();
        var output = directory.Combine("new.png");

        // Act
        ImageWriter.Write(surface, output, "in.png", WriteOptions.Default with { NoClobber = true });

        // Assert: the file exists
        Assert.True(File.Exists(output));
    }

    /// <summary>
    ///     Test that a failure of one step of publishing one output rolls every output back, including the output
    ///     whose step failed.
    /// </summary>
    /// <param name="failOnMove"><see langword="true"/> to fail the move into place, else the rename to the backup.</param>
    /// <param name="failIndex">The index of the output whose step fails.</param>
    [Theory]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    [InlineData(false, 0)]
    [InlineData(false, 2)]
    public void ImageWriter_PublishAll_FailureOnStep_RestoresEverything(bool failOnMove, int failIndex)
    {
        // Arrange: three staged outputs, of which the first and third already exist
        using var directory = new TempDirectory();
        using var surface = FixtureFactory.CreateGradient();
        var first = directory.Combine("a.png");
        var second = directory.Combine("b.png");
        var third = directory.Combine("c.png");
        File.WriteAllBytes(first, [1, 2, 3]);
        File.WriteAllBytes(third, [4, 5, 6]);
        var staged = new[] { first, second, third }
            .Select(path => ImageWriter.Stage(surface, path, "in.png", WriteOptions.Default))
            .ToList();
        var failingStep = failOnMove ? ImageWriter.PublishStep.Move : ImageWriter.PublishStep.Backup;

        // Act: the chosen step of the chosen output fails
        var exception = Assert.Throws<ViewerException>(
            () => ImageWriter.PublishAll(
                staged,
                (step, index) =>
                {
                    if (step == failingStep && index == failIndex)
                    {
                        throw new IOException("injected failure");
                    }
                }));

        // Assert: the error is the expected one, previous files are byte-identical at their names, no new file is
        // left, and no temporary or backup file is left
        Assert.Equal(ErrorCodes.OutputWriteFailed, exception.Code);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(first));
        Assert.Equal([4, 5, 6], File.ReadAllBytes(third));
        Assert.False(File.Exists(second));
        Assert.Equal(
            [first, third],
            Directory.GetFileSystemEntries(directory.Path).Order().ToArray());
        staged.ForEach(output => output.Dispose());
    }

    /// <summary>
    ///     Test that a failing move into place over a target that has just been renamed to its backup restores the
    ///     previous file even when something else already occupies the target name.
    /// </summary>
    [Fact]
    public void ImageWriter_PublishAll_FailureAfterNameIsOccupied_ReplacesOccupantWithBackup()
    {
        // Arrange: one staged output over an existing target
        using var directory = new TempDirectory();
        using var surface = FixtureFactory.CreateGradient();
        var target = directory.Combine("a.png");
        File.WriteAllBytes(target, [1, 2, 3]);
        var staged = new List<ImageWriter.StagedOutput> { ImageWriter.Stage(surface, target, "in.png", WriteOptions.Default) };

        // Act: a partial file appears under the target name before the move fails
        Assert.Throws<ViewerException>(
            () => ImageWriter.PublishAll(
                staged,
                (step, _) =>
                {
                    if (step == ImageWriter.PublishStep.Move)
                    {
                        File.WriteAllBytes(target, [9, 9]);
                        throw new IOException("injected failure");
                    }
                }));

        // Assert: the original content is back and nothing else is left
        Assert.Equal([1, 2, 3], File.ReadAllBytes(target));
        Assert.Equal([target], Directory.GetFileSystemEntries(directory.Path));
        staged.ForEach(output => output.Dispose());
    }

    /// <summary>
    ///     Test that a target listed twice is rolled back to its original content.
    /// </summary>
    [Fact]
    public void ImageWriter_PublishAll_SameTargetTwiceAndFailure_RestoresOriginal()
    {
        // Arrange: the same existing target staged twice, followed by a third output
        using var directory = new TempDirectory();
        using var surface = FixtureFactory.CreateGradient();
        var target = directory.Combine("a.png");
        var other = directory.Combine("b.png");
        File.WriteAllBytes(target, [1, 2, 3]);
        var staged = new[] { target, target, other }
            .Select(path => ImageWriter.Stage(surface, path, "in.png", WriteOptions.Default))
            .ToList();

        // Act: the move of the last output fails
        Assert.Throws<ViewerException>(
            () => ImageWriter.PublishAll(
                staged,
                (step, index) =>
                {
                    if (step == ImageWriter.PublishStep.Move && index == 2)
                    {
                        throw new IOException("injected failure");
                    }
                }));

        // Assert: the original content is back and nothing else is left
        Assert.Equal([1, 2, 3], File.ReadAllBytes(target));
        Assert.Equal([target], Directory.GetFileSystemEntries(directory.Path));
        staged.ForEach(output => output.Dispose());
    }

    /// <summary>
    ///     Test that publishing replaces every output and leaves no backup.
    /// </summary>
    [Fact]
    public void ImageWriter_PublishAll_Success_ReplacesAllAndLeavesNoBackups()
    {
        // Arrange: two staged outputs, of which the first exists
        using var directory = new TempDirectory();
        using var surface = FixtureFactory.CreateGradient();
        var first = directory.Combine("a.png");
        var second = directory.Combine("b.png");
        File.WriteAllText(first, "old content");
        var staged = new[] { first, second }
            .Select(path => ImageWriter.Stage(surface, path, "in.png", WriteOptions.Default))
            .ToList();

        // Act
        ImageWriter.PublishAll(staged);
        staged.ForEach(output => output.Dispose());

        // Assert: both are the new image, and the directory holds only them
        using var decodedFirst = PngCodec.Load(first);
        using var decodedSecond = PngCodec.Load(second);
        SurfaceAssert.Equal(surface, decodedFirst);
        SurfaceAssert.Equal(surface, decodedSecond);
        Assert.Equal(2, Directory.GetFileSystemEntries(directory.Path).Length);
    }

    /// <summary>
    ///     Test that an output that is the input is refused before anything is written.
    /// </summary>
    [Fact]
    public void ImageWriter_Write_OutputIsInput_ThrowsSameInputOutput()
    {
        // Arrange: an input file, and the same file named through a different spelling of its path
        using var directory = new TempDirectory();
        using var surface = FixtureFactory.CreateGradient();
        var input = directory.Combine("in.png");
        PngCodec.Save(surface, input);
        var before = File.ReadAllBytes(input);
        var sameFile = Path.Join(directory.Path, ".", "in.png");

        // Act
        var exception = Assert.Throws<ViewerException>(() => ImageWriter.Write(surface, sameFile, input, WriteOptions.Default));

        // Assert: refused, and the input is untouched
        Assert.Equal(ErrorCodes.SameInputOutput, exception.Code);
        Assert.Equal(before, File.ReadAllBytes(input));
    }

    /// <summary>
    ///     Test that CheckTarget reports every problem with the target without writing.
    /// </summary>
    [Fact]
    public void ImageWriter_CheckTarget_Problems_AreReported()
    {
        // Arrange: a directory that is named like an output, and an existing file
        using var directory = new TempDirectory();
        var existing = directory.Combine("existing.png");
        File.WriteAllText(existing, "x");
        var folder = directory.Combine("folder.png");
        Directory.CreateDirectory(folder);

        // Act
        var same = Assert.Throws<ViewerException>(() => ImageWriter.CheckTarget(existing, existing, false));
        var isDirectory = Assert.Throws<ViewerException>(() => ImageWriter.CheckTarget(folder, "in.png", false));
        var exists = Assert.Throws<ViewerException>(() => ImageWriter.CheckTarget(existing, "in.png", true));

        // Assert: the three codes; a fresh target and an existing one that may be overwritten are fine
        Assert.Equal(ErrorCodes.SameInputOutput, same.Code);
        Assert.Equal(ErrorCodes.OutputWriteFailed, isDirectory.Code);
        Assert.Equal(ErrorCodes.OutputExists, exists.Code);
        ImageWriter.CheckTarget(directory.Combine("fresh.png"), "in.png", true);
        ImageWriter.CheckTarget(existing, "in.png", false);
    }

    /// <summary>
    ///     Test that CheckTargets refuses an output that is any one of the inputs, whatever its position.
    /// </summary>
    /// <param name="inputIndex">The index of the input that is also the output.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ImageWriter_CheckTargets_OutputIsAnyInput_ThrowsSameInputOutput(int inputIndex)
    {
        // Arrange: three inputs, and an output that names one of them through a different spelling
        using var directory = new TempDirectory();
        string[] inputs = [directory.Combine("a.png"), directory.Combine("b.png"), directory.Combine("c.png")];
        var output = Path.Join(directory.Path, ".", Path.GetFileName(inputs[inputIndex]));

        // Act
        var exception = Assert.Throws<ViewerException>(() => ImageWriter.CheckTargets([directory.Combine("fresh.png"), output], inputs, false));

        // Assert: refused as the same file as an input
        Assert.Equal(ErrorCodes.SameInputOutput, exception.Code);
    }

    /// <summary>
    ///     Test that CheckTargets refuses two outputs that are the same file, however the path is spelled.
    /// </summary>
    [Fact]
    public void ImageWriter_CheckTargets_TwoOutputsSameFile_ThrowsUsageError()
    {
        // Arrange: two spellings of one output: a dot segment, and (where the file system ignores case) another case
        using var directory = new TempDirectory();
        var first = directory.Combine("out.png");
        var dotted = Path.Join(directory.Path, ".", "out.png");
        string[] inputs = [directory.Combine("in.png")];

        // Act
        var exception = Assert.Throws<ViewerException>(() => ImageWriter.CheckTargets([first, dotted], inputs, false));

        // Assert: a usage error that names the problem
        Assert.Equal(ErrorCodes.UsageError, exception.Code);
        Assert.Contains("same file", exception.Message);
        if (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS())
        {
            var upper = Assert.Throws<ViewerException>(
                () => ImageWriter.CheckTargets([first, directory.Combine("OUT.PNG")], inputs, false));
            Assert.Equal(ErrorCodes.UsageError, upper.Code);
        }
    }

    /// <summary>
    ///     Test that distinct outputs that are not inputs pass, including an existing output that may be overwritten.
    /// </summary>
    [Fact]
    public void ImageWriter_CheckTargets_DistinctPaths_Passes()
    {
        // Arrange: two inputs, two new outputs, and one existing output
        using var directory = new TempDirectory();
        var existing = directory.Combine("existing.png");
        File.WriteAllText(existing, "x");
        string[] inputs = [directory.Combine("a.png"), directory.Combine("b.png")];

        // Act / Assert: nothing is thrown, with and without outputs
        ImageWriter.CheckTargets([directory.Combine("one.png"), directory.Combine("two.png"), existing], inputs, false);
        ImageWriter.CheckTargets([directory.Combine("one.png")], inputs, true);
        ImageWriter.CheckTargets([], inputs, true);
    }

    /// <summary>
    ///     Test that no-clobber refuses an existing output and that the other target problems are reported too.
    /// </summary>
    [Fact]
    public void ImageWriter_CheckTargets_NoClobberAndExistingOutput_ThrowsOutputExists()
    {
        // Arrange: an existing output and a directory named like an output
        using var directory = new TempDirectory();
        var existing = directory.Combine("existing.png");
        File.WriteAllText(existing, "old content");
        var folder = directory.Combine("folder.png");
        Directory.CreateDirectory(folder);
        string[] inputs = [directory.Combine("in.png")];

        // Act
        var exists = Assert.Throws<ViewerException>(() => ImageWriter.CheckTargets([directory.Combine("new.png"), existing], inputs, true));
        var isDirectory = Assert.Throws<ViewerException>(() => ImageWriter.CheckTargets([folder], inputs, false));

        // Assert: output-exists naming the file, which is untouched; a directory is output-write-failed
        Assert.Equal(ErrorCodes.OutputExists, exists.Code);
        Assert.Contains("existing.png", exists.Message);
        Assert.Equal("Clear WriteOptions.NoClobber to overwrite it, or choose a different output path.", exists.Hint);
        Assert.Equal("old content", File.ReadAllText(existing));
        Assert.Equal(ErrorCodes.OutputWriteFailed, isDirectory.Code);
    }

    /// <summary>
    ///     Test that an output reaching the input through a symbolic link to its directory is refused.
    /// </summary>
    [Fact]
    public void ImageWriter_CheckTarget_LinkedDirectory_IsSameFile()
    {
        // Arrange: a real file and a link to its directory (creating links may need privileges on Windows)
        using var directory = new TempDirectory();
        var real = directory.Combine("real");
        Directory.CreateDirectory(real);
        var input = Path.Join(real, "in.png");
        File.WriteAllText(input, "x");
        var link = directory.Combine("link");
        try
        {
            Directory.CreateSymbolicLink(link, real);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("Symbolic links cannot be created here.");
            return;
        }

        // Act
        var exception = Assert.Throws<ViewerException>(() => ImageWriter.CheckTarget(Path.Join(link, "in.png"), input, false));

        // Assert
        Assert.Equal(ErrorCodes.SameInputOutput, exception.Code);
        ImageWriter.CheckTarget(Path.Join(link, "other.png"), input, false);
    }

    /// <summary>
    ///     Test that an output is refused when it reaches the input through a link whose target itself goes through a
    ///     link; macOS does this for every temporary file, because <c>/var</c> is a link to <c>/private/var</c>.
    /// </summary>
    [Fact]
    public void ImageWriter_CheckTarget_LinkTargetThroughLink_IsSameFile()
    {
        // Arrange: a real file, a link to its parent, and a link whose stored target goes through the first link
        using var directory = new TempDirectory();
        var parent = directory.Combine("parent");
        var real = Path.Join(parent, "real");
        Directory.CreateDirectory(real);
        var input = Path.Join(real, "in.png");
        File.WriteAllText(input, "x");
        var outer = directory.Combine("outer");
        var link = directory.Combine("link");
        try
        {
            Directory.CreateSymbolicLink(outer, parent);
            Directory.CreateSymbolicLink(link, Path.Join(outer, "real"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("Symbolic links cannot be created here.");
            return;
        }

        // Act: the output through the second link, and the input spelled through the first link
        var exception = Assert.Throws<ViewerException>(() => ImageWriter.CheckTarget(Path.Join(link, "in.png"), input, false));
        var viaOuter = Assert.Throws<ViewerException>(() => ImageWriter.CheckTarget(Path.Join(link, "in.png"), Path.Join(outer, "real", "in.png"), false));

        // Assert: both are the same file; another name in the same folder is not
        Assert.Equal(ErrorCodes.SameInputOutput, exception.Code);
        Assert.Equal(ErrorCodes.SameInputOutput, viaOuter.Code);
        ImageWriter.CheckTarget(Path.Join(link, "other.png"), input, false);
    }

    /// <summary>
    ///     Test that an output that is a hard link to the input (a second directory entry for the same file) is refused:
    ///     FileScope compares the file identity of the opened files, which a name comparison cannot see.
    /// </summary>
    [Fact]
    public void ImageWriter_CheckTarget_HardLinkToTheInput_IsSameFile()
    {
        // Arrange: an input and a hard link to it in another folder
        using var scratch = ScratchDirectory.Create("canvasnet-");
        scratch.RequireLink(LinkKind.HardLink);
        var input = scratch.WriteText("a/in.png", "x");
        Assert.True(scratch.TryCreateLink(LinkKind.HardLink, "b/hard.png", "a/in.png", out var hard, out var reason), reason);

        // Act
        var exception = Assert.Throws<ViewerException>(() => ImageWriter.CheckTarget(hard, input, false));
        var others = Assert.Throws<ViewerException>(() => ImageWriter.CheckTargets([input, hard], [], false));

        // Assert: the same file by identity; a different file in the same folder is not
        Assert.Equal(ErrorCodes.SameInputOutput, exception.Code);
        Assert.Equal(ErrorCodes.UsageError, others.Code);
        ImageWriter.CheckTarget(scratch.PathOf("b/other.png"), input, false);
    }

    /// <summary>
    ///     Test that two outputs that do not exist yet but reach one new file through a linked folder (a junction on
    ///     Windows, a symbolic link elsewhere, so no privilege is needed) are the same file, by their real paths.
    /// </summary>
    [Fact]
    public void ImageWriter_CheckTargets_NewOutputsThroughALinkedFolder_AreTheSameFile()
    {
        // Arrange: real/ and a link to it; neither output exists
        using var scratch = ScratchDirectory.Create("canvasnet-");
        var kind = OperatingSystem.IsWindows() ? LinkKind.Junction : LinkKind.SymbolicLinkFolder;
        scratch.RequireLink(kind);
        scratch.CreateFolder("real");
        Assert.True(scratch.TryCreateLink(kind, "link", "real", out var link, out var reason), reason);
        var direct = scratch.PathOf("real/out.png");
        var linked = Path.Join(link, "out.png");

        // Act
        var same = Assert.Throws<ViewerException>(() => ImageWriter.CheckTargets([direct, linked], [], false));

        // Assert: the same new file; a different name through the link is another file
        Assert.Equal(ErrorCodes.UsageError, same.Code);
        ImageWriter.CheckTargets([direct, Path.Join(link, "other.png")], [], false);
    }

    /// <summary>
    ///     Test that a staged output whose publish fails keeps the previous content of an existing output and leaves no
    ///     temporary or backup file: the all-or-nothing publish of FileScope-created temporary files.
    /// </summary>
    [Fact]
    public void ImageWriter_PublishAll_FailureOnMove_KeepsTheOldContentAndLeavesNoTemporaryFiles()
    {
        // Arrange: an existing output and a staged replacement whose move fails
        using var directory = new TempDirectory();
        var target = directory.Combine("out.png");
        File.WriteAllText(target, "old content");
        using var surface = new Surface(2, 2);
        var staged = new List<ImageWriter.StagedOutput> { ImageWriter.Stage(surface, target, "in.png", WriteOptions.Default) };

        // Act
        var exception = Assert.Throws<ViewerException>(() => ImageWriter.PublishAll(
            staged,
            (step, _) =>
            {
                if (step == ImageWriter.PublishStep.Move)
                {
                    throw new IOException("move failed");
                }
            }));

        // Assert
        Assert.Equal(ErrorCodes.OutputWriteFailed, exception.Code);
        Assert.Equal("old content", File.ReadAllText(target));
        Assert.Equal(["out.png"], Directory.GetFileSystemEntries(directory.Path).Select(Path.GetFileName).ToArray());
    }

    /// <summary>
    ///     Test that a backup which cannot be removed after every output was published is reported, not ignored: the call
    ///     fails with <c>output-write-failed</c>, the message says the outputs were written and names the backup, the new
    ///     content is in place, and the backup still holds the previous content.
    /// </summary>
    [Fact]
    public void ImageWriter_PublishAll_BackupCannotBeRemoved_IsReportedAndTheOutputsStayPublished()
    {
        // Arrange: an existing output replaced by a staged one, with a removal of the backup that fails
        using var directory = new TempDirectory();
        var target = directory.Combine("out.png");
        File.WriteAllText(target, "old content");
        using var surface = FixtureFactory.CreateGradient();
        var staged = new List<ImageWriter.StagedOutput> { ImageWriter.Stage(surface, target, "in.png", WriteOptions.Default) };

        // Act
        var exception = Assert.Throws<ViewerException>(() => ImageWriter.PublishAll(
            staged,
            (step, _) =>
            {
                if (step == ImageWriter.PublishStep.RemoveBackup)
                {
                    throw new IOException("the backup is in use");
                }
            }));

        // Assert: the new image is published, and the one backup (previous content) is named, not silently left
        Assert.Equal(ErrorCodes.OutputWriteFailed, exception.Code);
        Assert.Contains("The outputs were written, but the backup of the previous content could not be removed", exception.Message, StringComparison.Ordinal);
        using var decoded = PngCodec.Load(target);
        SurfaceAssert.Equal(surface, decoded);
        var backup = Assert.Single(Directory.GetFiles(directory.Path, ".canvasnet-*.bak"));
        Assert.Contains(backup, exception.Message, StringComparison.Ordinal);
        Assert.Contains("the backup is in use", exception.Message, StringComparison.Ordinal);
        Assert.Equal("old content", File.ReadAllText(backup));
        Assert.Equal(2, Directory.GetFileSystemEntries(directory.Path).Length);
    }

    /// <summary>
    ///     Test that when a publish fails and the temporary file cannot be removed either, the error still has the original
    ///     failure as its cause and its message, and also names the temporary file, while the previous content is kept.
    /// </summary>
    [Fact]
    public void ImageWriter_PublishAll_FailureAndTemporaryCannotBeRemoved_NamesTheFileWithoutMaskingTheCause()
    {
        // Arrange: an existing output, a move that fails, and a removal of the temporary file that fails
        using var directory = new TempDirectory();
        var target = directory.Combine("out.png");
        File.WriteAllText(target, "old content");
        using var surface = new Surface(2, 2);
        var staged = new List<ImageWriter.StagedOutput> { ImageWriter.Stage(surface, target, "in.png", WriteOptions.Default) };
        var temporary = staged[0].Temporary;

        // Act
        var exception = Assert.Throws<ViewerException>(() => ImageWriter.PublishAll(
            staged,
            (step, _) =>
            {
                if (step == ImageWriter.PublishStep.Move)
                {
                    throw new IOException("move failed");
                }

                if (step == ImageWriter.PublishStep.RemoveTemporary)
                {
                    throw new IOException("the temporary file is in use");
                }
            }));

        // Assert: the cause is the move failure, the temporary file is named and still there, the old output is intact
        Assert.Equal(ErrorCodes.OutputWriteFailed, exception.Code);
        Assert.Contains("move failed", exception.Message, StringComparison.Ordinal);
        Assert.Contains("The temporary file could not be removed", exception.Message, StringComparison.Ordinal);
        Assert.Contains(temporary, exception.Message, StringComparison.Ordinal);
        Assert.Contains("move failed", Assert.IsType<ViewerException>(exception.InnerException).Message, StringComparison.Ordinal);
        Assert.True(File.Exists(temporary));
        Assert.Equal("old content", File.ReadAllText(target));
    }

    /// <summary>
    ///     Test that an output path that is not valid, or that has a file where a folder should be, is an expected
    ///     error reported before any work is done.
    /// </summary>
    [Fact]
    public void ImageWriter_CheckTarget_UnusablePath_IsOutputWriteFailed()
    {
        // Arrange: a file, so that a path below it can never be created
        using var directory = new TempDirectory();
        var file = directory.Combine("file.txt");
        File.WriteAllText(file, "x");

        // Act
        var empty = Assert.Throws<ViewerException>(() => ImageWriter.CheckTarget(string.Empty, "in.png", false));
        var nullCharacter = Assert.Throws<ViewerException>(() => ImageWriter.CheckTarget("a\0b.png", "in.png", false));
        var belowFile = Assert.Throws<ViewerException>(() => ImageWriter.CheckTarget(Path.Join(file, "sub", "out.png"), "in.png", false));

        // Assert: output-write-failed each time, naming the problem; a missing folder is fine
        Assert.Equal(ErrorCodes.OutputWriteFailed, empty.Code);
        Assert.Equal(ErrorCodes.OutputWriteFailed, nullCharacter.Code);
        Assert.Equal(ErrorCodes.OutputWriteFailed, belowFile.Code);
        Assert.Contains("is a file, not a folder", belowFile.Message, StringComparison.Ordinal);
        ImageWriter.CheckTarget(Path.Join(directory.Path, "missing", "out.png"), "in.png", false);
    }

    /// <summary>
    ///     Test that an output with the longest usual file name is written: the temporary file does not take its name
    ///     from the target, so it cannot be too long when the target is not.
    /// </summary>
    [Fact]
    public void ImageWriter_Write_LongFileName_IsWritten()
    {
        // Arrange: a 244-character file name, within the 255-character limit of the common file systems
        using var directory = new TempDirectory();
        using var surface = FixtureFactory.CreateGradient();
        var output = directory.Combine(new string('a', 240) + ".png");

        // Act
        ImageWriter.Write(surface, output, "in.png", WriteOptions.Default);

        // Assert: the output exists and nothing else is left in the folder
        Assert.True(File.Exists(output));
        Assert.Single(Directory.GetFileSystemEntries(directory.Path));
    }

    /// <summary>
    ///     Test that a missing output directory is created.
    /// </summary>
    [Fact]
    public void ImageWriter_Write_MissingDirectory_IsCreated()
    {
        // Arrange: an output in a directory that does not exist
        using var directory = new TempDirectory();
        using var surface = FixtureFactory.CreateGradient();
        var output = Path.Join(directory.Path, "a", "b", "out.png");

        // Act
        ImageWriter.Write(surface, output, "in.png", WriteOptions.Default);

        // Assert: written
        Assert.True(File.Exists(output));
    }

    /// <summary>
    ///     Test that a target that cannot be written is reported as an expected error.
    /// </summary>
    [Fact]
    public void ImageWriter_Write_DirectoryCannotBeCreated_ThrowsOutputWriteFailed()
    {
        // Arrange: a file where the output's directory would have to be
        using var directory = new TempDirectory();
        using var surface = FixtureFactory.CreateGradient();
        var blocker = directory.Combine("blocker");
        File.WriteAllText(blocker, "a file, not a directory");

        // Act
        var exception = Assert.Throws<ViewerException>(
            () => ImageWriter.Write(surface, Path.Join(blocker, "out.png"), "in.png", WriteOptions.Default));

        // Assert: output-write-failed naming the output and the file in the way (found before anything is encoded)
        Assert.Equal(ErrorCodes.OutputWriteFailed, exception.Code);
        Assert.Contains("out.png", exception.Message);
        Assert.Contains(blocker, exception.Message);
    }

    /// <summary>
    ///     Test that invalid arguments are rejected.
    /// </summary>
    [Fact]
    public void ImageWriter_Write_InvalidArguments_Throw()
    {
        // Arrange: a surface
        using var surface = FixtureFactory.CreateGradient();

        // Act / Assert: null arguments and a quality outside 1 to 100
        Assert.Throws<ArgumentNullException>(() => ImageWriter.Write(null!, "o.png", "i.png", WriteOptions.Default));
        Assert.Throws<ArgumentNullException>(() => ImageWriter.Write(surface, null!, "i.png", WriteOptions.Default));
        Assert.Throws<ArgumentNullException>(() => ImageWriter.Write(surface, "o.png", null!, WriteOptions.Default));
        Assert.Throws<ArgumentNullException>(() => ImageWriter.Write(surface, "o.png", "i.png", null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageWriter.Write(surface, "o.png", "i.png", WriteOptions.Default with { Quality = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageWriter.Write(surface, "o.png", "i.png", WriteOptions.Default with { Quality = 101 }));
        Assert.Throws<ArgumentNullException>(() => ImageWriter.ResolveFormat(null!, null));
        Assert.Throws<ArgumentNullException>(() => ImageWriter.CheckTarget(null!, "i.png", false));
        Assert.Throws<ArgumentNullException>(() => ImageWriter.CheckTarget("o.png", null!, false));
    }

    /// <summary>
    ///     Test the defaults of the write options.
    /// </summary>
    [Fact]
    public void ImageWriter_WriteOptionsDefault_HasDocumentedDefaults()
    {
        // Arrange / Act: the defaults
        var options = WriteOptions.Default;

        // Assert: format from the extension, quality 90, overwrite, flatten over white
        Assert.Null(options.Format);
        Assert.Equal(90, options.Quality);
        Assert.False(options.NoClobber);
        Assert.Equal(White, options.FlattenBackground);
    }

    /// <summary>
    ///     Test that the extension table is lower case and covers every output format.
    /// </summary>
    [Fact]
    public void ImageWriter_ExtensionFormats_AreWellFormed()
    {
        // Arrange / Act: the table
        var extensions = ImageWriter.ExtensionFormats;

        // Assert: lower case with a dot, and every format has an extension
        Assert.All(extensions.Keys, e =>
        {
            Assert.StartsWith(".", e);
            Assert.Equal(e.ToLowerInvariant(), e);
        });
        Assert.Equal(Enum.GetValues<OutputFormat>().Order(), extensions.Values.Distinct().Order());
    }

    /// <summary>
    ///     Test that the table of extensions cannot be changed through a cast, and still resolves an extension.
    /// </summary>
    [Fact]
    public void ImageWriter_ExtensionFormats_CannotBeChangedThroughACast()
    {
        // Arrange / Act / Assert: every way of changing the table is refused
        ViewerFixtures.AssertReadOnlyDictionary(ImageWriter.ExtensionFormats, ".xyz", OutputFormat.Png);

        // The table is unchanged, and the lookup is still case-insensitive
        Assert.False(ImageWriter.ExtensionFormats.ContainsKey(".xyz"));
        Assert.Equal(OutputFormat.Png, ImageWriter.ExtensionFormats[".PNG"]);
    }
}
