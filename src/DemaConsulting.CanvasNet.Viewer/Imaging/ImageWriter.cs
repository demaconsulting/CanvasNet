using System.Collections.ObjectModel;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     How an image is written.
/// </summary>
/// <remarks>
///     Every member is an optional init property whose default is what the <c>canvasnet</c> commands use when the option
///     is not given, so <c>new WriteOptions()</c> equals <see cref="Default"/>. Set one member of the defaults with a
///     <see langword="with"/> expression: <c>WriteOptions.Default with { Quality = 85 }</c>. <c>ImageRenderer</c>,
///     <c>MontageBuilder</c>, and <c>ImageComparer</c> take it as <c>Write</c>; use
///     <see cref="ImageWriter.Write(Surface, string, string, WriteOptions)"/> to write a <see cref="Surface"/> you already
///     have (for example the surface of <c>CanvasNetViewer.Render(...)</c>).
/// </remarks>
public sealed record WriteOptions
{
    /// <summary>
    ///     Gets the options with every default: format from the extension, quality 90, overwrite, flatten over white.
    /// </summary>
    public static WriteOptions Default { get; } = new();

    /// <summary>
    ///     Gets the output format, or <see langword="null"/> (the default) to take it from the output file's extension.
    /// </summary>
    public OutputFormat? Format { get; init; }

    /// <summary>
    ///     Gets the JPEG quality, 1 to 100; JPEG only: PNG, BMP, and TIFF are lossless and ignore it. The default is
    ///     <see cref="ImageWriter.DefaultQuality"/>.
    /// </summary>
    public int Quality { get; init; } = ImageWriter.DefaultQuality;

    /// <summary>
    ///     Gets a value indicating whether an existing file is refused instead of overwritten; <see langword="false"/> by
    ///     default.
    /// </summary>
    public bool NoClobber { get; init; }

    /// <summary>
    ///     Gets the color a JPEG is flattened over, because JPEG has no transparency; opaque white by default.
    /// </summary>
    public Rgba32 FlattenBackground { get; init; } = new(255, 255, 255, 255);
}

/// <summary>
///     What was written. A plain value: it holds no pixels and has nothing to dispose.
/// </summary>
/// <param name="Path">The path of the file as it was given.</param>
/// <param name="Format">The format that was written.</param>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
/// <param name="Bytes">The size of the file in bytes.</param>
/// <param name="Flattened"><see langword="true"/> when transparency was flattened over the background (JPEG only).</param>
public sealed record WriteResult(string Path, OutputFormat Format, int Width, int Height, long Bytes, bool Flattened);

/// <summary>
///     Writes an image to a file: it picks the format, encodes the pixels, and replaces the target atomically.
/// </summary>
/// <remarks>
///     <para>
///         The format comes from the <c>--format</c> option or else from the file name extension. The image is
///         encoded to a temporary file in the target directory (created exclusively through FileScope) and then moved
///         over the target, so a failure while
///         encoding never leaves a half-written output and an existing output is only replaced by a complete one. The
///         target is overwritten unless <see cref="WriteOptions.NoClobber"/> is set, and an output that is the same
///         file as the input (by file identity, so also through a link or a hard link) is always refused, and so is an
///         existing target that is read-only (it is neither replaced nor backed up). A missing
///         target directory is created.
///     </para>
///     <para>
///         The encoders are deterministic, so the same pixels written with the same options are the same bytes.
///         JPEG cannot hold transparency, so a surface with transparent pixels is flattened over
///         <see cref="WriteOptions.FlattenBackground"/> first. Write failures (a path that cannot be created or
///         written) are reported as <c>output-write-failed</c>.
///     </para>
/// </remarks>
public static class ImageWriter
{
    /// <summary>The smallest JPEG quality setting.</summary>
    public const int MinQuality = 1;

    /// <summary>The largest JPEG quality setting.</summary>
    public const int MaxQuality = 100;

    /// <summary>The JPEG quality setting used when none is given.</summary>
    public const int DefaultQuality = 90;

    /// <summary>
    ///     The output format of each file name extension (lower case, with the dot).
    /// </summary>
    /// <remarks>
    ///     The <c>formats</c> command of the tool lists the same extensions; a test keeps the two tables consistent.
    ///     The table cannot be changed, not even through a cast.
    /// </remarks>
    public static readonly IReadOnlyDictionary<string, OutputFormat> ExtensionFormats =
        new ReadOnlyDictionary<string, OutputFormat>(new Dictionary<string, OutputFormat>(StringComparer.OrdinalIgnoreCase)
        {
            [".png"] = OutputFormat.Png,
            [".jpg"] = OutputFormat.Jpeg,
            [".jpeg"] = OutputFormat.Jpeg,
            [".bmp"] = OutputFormat.Bmp,
            [".tif"] = OutputFormat.Tiff,
            [".tiff"] = OutputFormat.Tiff,
            [".svg"] = OutputFormat.Svg
        });

    /// <summary>
    ///     The names accepted by the <c>--format</c> option.
    /// </summary>
    private static readonly Dictionary<string, OutputFormat> FormatNames =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["png"] = OutputFormat.Png,
            ["jpeg"] = OutputFormat.Jpeg,
            ["jpg"] = OutputFormat.Jpeg,
            ["bmp"] = OutputFormat.Bmp,
            ["tiff"] = OutputFormat.Tiff,
            ["tif"] = OutputFormat.Tiff,
            ["svg"] = OutputFormat.Svg
        };

    /// <summary>
    ///     Decides the output format from the <c>--format</c> option or the file name extension.
    /// </summary>
    /// <param name="outputPath">The output path.</param>
    /// <param name="formatOption">The value of the <c>--format</c> option, or <see langword="null"/>.</param>
    /// <returns>The format; the option wins over the extension.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="outputPath"/> is <see langword="null"/>.</exception>
    /// <exception cref="ViewerException">
    ///     Thrown with code <c>usage-error</c> when the option names an unknown format, or when there is no option and
    ///     the extension is missing or unknown.
    /// </exception>
    public static OutputFormat ResolveFormat(string outputPath, string? formatOption)
    {
        ArgumentNullException.ThrowIfNull(outputPath);

        if (formatOption != null)
        {
            return FormatNames.TryGetValue(formatOption.Trim(), out var named)
                ? named
                : throw new ViewerException(
                    ErrorCodes.UsageError,
                    $"Unknown output format '{formatOption}'.",
                    "Use png, jpeg, bmp, tiff, or svg.");
        }

        var extension = Path.GetExtension(outputPath);
        if (ExtensionFormats.TryGetValue(extension, out var byExtension))
        {
            return byExtension;
        }

        var problem = extension.Length == 0
            ? $"Cannot tell the output format from '{outputPath}': it has no extension."
            : $"Cannot tell the output format from the extension '{extension}' of '{outputPath}'.";
        throw new ViewerException(ErrorCodes.UsageError, problem, "Use .png, .jpg, .bmp, or .tif, or name the format explicitly.");
    }

    /// <summary>
    ///     Decides the pixel format of an output: as <see cref="ResolveFormat"/>, but an SVG output is refused, because only
    ///     <c>render</c> and <c>montage</c> write SVG, so every other command that writes pixels
    ///     reports the mistake before it loads anything.
    /// </summary>
    /// <param name="outputPath">The output path.</param>
    /// <param name="formatOption">The value of the <c>--format</c> option, or <see langword="null"/>.</param>
    /// <returns>The pixel format.</returns>
    /// <exception cref="ViewerException">Thrown with code <c>usage-error</c> as <see cref="ResolveFormat"/> does, and when the output is an SVG.</exception>
    internal static OutputFormat ResolvePixelFormat(string outputPath, string? formatOption)
    {
        var format = ResolveFormat(outputPath, formatOption);
        return format == OutputFormat.Svg
            ? throw new ViewerException(
                ErrorCodes.UsageError,
                $"The output '{outputPath}' is an SVG file, which only the render and montage commands write (render for a MathML equation, a Mermaid diagram, a PlantUML diagram, a Vega-Lite chart, or an SVG drawing; montage for a contact sheet).",
                "Use .png, .jpg, .bmp, or .tif.")
            : format;
    }

    /// <summary>
    ///     Checks that an output may be written, without writing anything.
    /// </summary>
    /// <param name="outputPath">The output path.</param>
    /// <param name="inputPath">The input path; the output must not be the same file.</param>
    /// <param name="noClobber"><see langword="true"/> to refuse an existing output.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    /// <exception cref="ViewerException">
    ///     Thrown with code <c>same-input-output</c> when the output is the input, <c>output-exists</c> when it exists and
    ///     <paramref name="noClobber"/> is set, and <c>output-write-failed</c> when the output is an existing directory,
    ///     is an existing read-only file, is not a valid path, or has a file where one of its folders should be.
    /// </exception>
    /// <remarks>
    ///     A command calls this before it loads the input, so that a mistake in the output is reported before any
    ///     work is done; <see cref="Write"/> checks again.
    /// </remarks>
    internal static void CheckTarget(string outputPath, string inputPath, bool noClobber)
    {
        ArgumentNullException.ThrowIfNull(outputPath);
        ArgumentNullException.ThrowIfNull(inputPath);

        CheckPathIsUsable(outputPath);
        CheckNotInput(outputPath, inputPath);
        CheckWritable(outputPath, noClobber);
    }

    /// <summary>
    ///     Checks that an output is not the same file as an input.
    /// </summary>
    /// <param name="outputPath">The output path.</param>
    /// <param name="inputPath">The input path.</param>
    /// <exception cref="ViewerException">Thrown with code <c>same-input-output</c> when the paths name the same file.</exception>
    private static void CheckNotInput(string outputPath, string inputPath)
    {
        if (IsSameFile(outputPath, inputPath))
        {
            throw new ViewerException(
                ErrorCodes.SameInputOutput,
                $"The output '{outputPath}' is the same file as the input.",
                "Choose a different output path.");
        }
    }

    /// <summary>
    ///     Checks that an output is not a directory, is not read-only, and, with <paramref name="noClobber"/>, does not
    ///     exist.
    /// </summary>
    /// <param name="outputPath">The output path.</param>
    /// <param name="noClobber"><see langword="true"/> to refuse an existing output.</param>
    /// <exception cref="ViewerException">Thrown with code <c>output-write-failed</c> or <c>output-exists</c>.</exception>
    private static void CheckWritable(string outputPath, bool noClobber)
    {
        if (Directory.Exists(outputPath))
        {
            throw new ViewerException(ErrorCodes.OutputWriteFailed, $"The output '{outputPath}' is a directory, not a file.");
        }

        if (noClobber && File.Exists(outputPath))
        {
            throw new ViewerException(
                ErrorCodes.OutputExists,
                $"The output '{outputPath}' already exists.",
                "Clear WriteOptions.NoClobber to overwrite it, or choose a different output path.");
        }

        CheckNotReadOnly(outputPath, Path.GetFullPath(outputPath));
    }

    /// <summary>
    ///     Refuses an existing output that is read-only, before anything is touched.
    /// </summary>
    /// <param name="outputPath">The output path as it was given.</param>
    /// <param name="fullPath">The full path of the output.</param>
    /// <exception cref="ViewerException">Thrown with code <c>output-write-failed</c> when the existing output is read-only.</exception>
    /// <remarks>
    ///     An output is replaced by renaming a complete file over it, which a read-only attribute (or, on Linux and macOS, a
    ///     missing write permission) does not prevent. A read-only output is the owner's statement that the file must not
    ///     change, so it is refused instead of replaced: nothing is renamed, backed up, or written.
    /// </remarks>
    private static void CheckNotReadOnly(string outputPath, string fullPath)
    {
        if (IsReadOnly(fullPath))
        {
            throw new ViewerException(
                ErrorCodes.OutputWriteFailed,
                $"The output '{outputPath}' cannot be written: the existing file is read-only. It was not changed.",
                "Clear the read-only attribute (or make the file writable), or choose a different output path.");
        }
    }

    /// <summary>
    ///     Tells whether an existing file is read-only for the current user.
    /// </summary>
    /// <param name="fullPath">The full path of the file.</param>
    /// <returns>
    ///     <see langword="true"/> when the file exists and is read-only: it has the read-only attribute, or the operating
    ///     system refuses to open it for writing (no write permission on Linux and macOS). A file that does not exist, or
    ///     that cannot be told because of another failure (such as a sharing violation), is not read-only.
    /// </returns>
    private static bool IsReadOnly(string fullPath)
    {
        if (!File.Exists(fullPath))
        {
            return false;
        }

        try
        {
            if ((File.GetAttributes(fullPath) & FileAttributes.ReadOnly) != 0)
            {
                return true;
            }

            // What the platform reports for this user: opening for write (without truncating or changing anything) is
            // refused when the file has no write permission for the user
            using var handle = File.OpenHandle(fullPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException)
        {
            // Not a permission failure: the publish step reports whatever is really wrong
            return false;
        }
    }

    /// <summary>
    ///     Checks that every output of a command may be written, without writing anything.
    /// </summary>
    /// <param name="outputPaths">The output paths; none may be the same file as another or as any input.</param>
    /// <param name="inputPaths">The input paths; no output may be the same file as any of them.</param>
    /// <param name="noClobber"><see langword="true"/> to refuse an existing output.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument or an element of a list is <see langword="null"/>.</exception>
    /// <exception cref="ViewerException">
    ///     Thrown for every failure of <see cref="CheckTarget"/> applied to each output and each input, and with code
    ///     <c>usage-error</c> when two outputs name the same file.
    /// </exception>
    /// <remarks>
    ///     A command with several inputs and outputs calls this once before it loads anything, so that every mistake in
    ///     the targets is reported before any work is done. Outputs are checked in the order given, each against every
    ///     input in the order given, then against the outputs before it.
    /// </remarks>
    internal static void CheckTargets(IReadOnlyList<string> outputPaths, IReadOnlyList<string> inputPaths, bool noClobber)
    {
        ArgumentNullException.ThrowIfNull(outputPaths);
        ArgumentNullException.ThrowIfNull(inputPaths);

        for (var i = 0; i < outputPaths.Count; i++)
        {
            var output = outputPaths[i] ?? throw new ArgumentNullException(nameof(outputPaths));
            CheckPathIsUsable(output);
            foreach (var input in inputPaths)
            {
                CheckNotInput(output, input ?? throw new ArgumentNullException(nameof(inputPaths)));
            }

            CheckWritable(output, noClobber);

            for (var earlier = 0; earlier < i; earlier++)
            {
                if (IsSameFile(output, outputPaths[earlier]))
                {
                    throw new ViewerException(
                        ErrorCodes.UsageError,
                        $"The outputs '{outputPaths[earlier]}' and '{output}' are the same file.",
                        "Give each output its own path.");
                }
            }
        }
    }

    /// <summary>
    ///     Checks that an output path is a valid path whose directory can exist.
    /// </summary>
    /// <param name="outputPath">The output path.</param>
    /// <exception cref="ViewerException">
    ///     Thrown with code <c>output-write-failed</c> when the path is not valid on this system (for example it is
    ///     empty, contains a null character, or is too long), or when a folder in front of the file name exists as a
    ///     file.
    /// </exception>
    /// <remarks>
    ///     A folder that does not exist is fine: <see cref="Write"/> creates it. Reporting the mistakes here means they
    ///     are found before the input is decoded, and as an expected error rather than a crash.
    /// </remarks>
    private static void CheckPathIsUsable(string outputPath)
    {
        string full;
        try
        {
            full = Path.GetFullPath(outputPath);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException)
        {
            throw new ViewerException(
                ErrorCodes.OutputWriteFailed,
                $"The output '{outputPath}' is not a valid path: {ex.Message}",
                null,
                ex);
        }

        // The nearest folder that exists must be a folder: a file in the way can never become a directory
        for (var parent = Path.GetDirectoryName(full); parent != null; parent = Path.GetDirectoryName(parent))
        {
            if (Directory.Exists(parent))
            {
                return;
            }

            if (File.Exists(parent))
            {
                throw new ViewerException(
                    ErrorCodes.OutputWriteFailed,
                    $"The output '{outputPath}' cannot be written: '{parent}' is a file, not a folder.");
            }
        }
    }

    /// <summary>
    ///     Writes a surface to a file.
    /// </summary>
    /// <remarks>
    ///     Use this to write pixels you hold in memory, such as the surface of a <c>ViewerImage</c> or a
    ///     <see cref="LoadedSource"/>. <paramref name="inputPathForGuard"/> is the file the pixels came from; the output
    ///     may not be that file.
    /// </remarks>
    /// <param name="surface">The pixels; the surface is not modified or disposed.</param>
    /// <param name="outputPath">The output path.</param>
    /// <param name="inputPathForGuard">The input path; the output must not be the same file.</param>
    /// <param name="options">The write options.</param>
    /// <returns>What was written.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the quality is not 1 to 100.</exception>
    /// <exception cref="ViewerException">
    ///     Thrown for the failures of <see cref="ResolveFormat"/> and <see cref="CheckTarget"/>, and with code
    ///     <c>output-write-failed</c> when the file or its directory cannot be created or written.
    /// </exception>
    public static WriteResult Write(Surface surface, string outputPath, string inputPathForGuard, WriteOptions options)
    {
        using var staged = Stage(surface, outputPath, inputPathForGuard, options);
        return staged.Commit();
    }

    /// <summary>
    ///     Encodes a surface to a temporary file next to the output, without publishing it.
    /// </summary>
    /// <param name="surface">The pixels; the surface is not modified or disposed.</param>
    /// <param name="outputPath">The output path.</param>
    /// <param name="inputPathForGuard">The input path; the output must not be the same file.</param>
    /// <param name="options">The write options.</param>
    /// <returns>
    ///     The staged output; <see cref="StagedOutput.Commit"/> moves it into place and disposing it deletes the
    ///     temporary file when it was not committed.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the quality is not 1 to 100.</exception>
    /// <exception cref="ViewerException">
    ///     Thrown for the failures of <see cref="ResolveFormat"/> and <see cref="CheckTarget"/>, and with code
    ///     <c>output-write-failed</c> when the temporary file or its directory cannot be created or written.
    /// </exception>
    /// <remarks>
    ///     A command that writes several outputs stages every one of them first and publishes them with
    ///     <see cref="PublishAll"/> only when all were staged, so a failure while rendering or encoding leaves no new or
    ///     partial output and every existing output untouched, and a failure while publishing is rolled back.
    /// </remarks>
    internal static StagedOutput Stage(Surface surface, string outputPath, string inputPathForGuard, WriteOptions options)
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(outputPath);
        ArgumentNullException.ThrowIfNull(inputPathForGuard);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.Quality, MinQuality);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.Quality, MaxQuality);

        var format = ResolvePixelFormat(outputPath, options.Format?.ToFormatName());
        CheckTarget(outputPath, inputPathForGuard, options.NoClobber);

        // JPEG has no transparency: flatten first, but only when there is something to flatten
        var flatten = format == OutputFormat.Jpeg && surface.HasTransparency();
        var pixels = flatten ? surface.FlattenOver(options.FlattenBackground) : surface;
        try
        {
            return StageEncoded(
                outputPath, options.NoClobber, format, surface.Width, surface.Height, flatten, stream => Encode(pixels, format, options.Quality, stream));
        }
        finally
        {
            if (flatten)
            {
                pixels.Dispose();
            }
        }
    }

    /// <summary>
    ///     Writes SVG text to a temporary file next to the output, without publishing it.
    /// </summary>
    /// <param name="svg">The SVG text, written as UTF-8 without a byte-order mark.</param>
    /// <param name="width">The width of the picture in pixels.</param>
    /// <param name="height">The height of the picture in pixels.</param>
    /// <param name="outputPath">The output path.</param>
    /// <param name="inputPathForGuard">The input path; the output must not be the same file.</param>
    /// <param name="options">The write options; only <see cref="WriteOptions.NoClobber"/> applies.</param>
    /// <returns>The staged output, whose result has the format <see cref="OutputFormat.Svg"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    /// <exception cref="ViewerException">
    ///     Thrown for the failures of <see cref="CheckTarget"/>, and with code <c>output-write-failed</c> when the temporary
    ///     file or its directory cannot be created or written.
    /// </exception>
    internal static StagedOutput StageSvg(string svg, int width, int height, string outputPath, string inputPathForGuard, WriteOptions options)
    {
        ArgumentNullException.ThrowIfNull(svg);
        ArgumentNullException.ThrowIfNull(outputPath);
        ArgumentNullException.ThrowIfNull(inputPathForGuard);
        ArgumentNullException.ThrowIfNull(options);

        CheckTarget(outputPath, inputPathForGuard, options.NoClobber);
        return StageEncoded(
            outputPath,
            options.NoClobber,
            OutputFormat.Svg,
            width,
            height,
            false,
            stream => stream.Write(new System.Text.UTF8Encoding(false).GetBytes(svg)));
    }

    /// <summary>
    ///     Encodes an output to a temporary file next to its target.
    /// </summary>
    /// <param name="outputPath">The output path.</param>
    /// <param name="noClobber"><see langword="true"/> to refuse an existing target when it is published.</param>
    /// <param name="format">The format that is written.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="flattened">Whether transparency was flattened.</param>
    /// <param name="encode">Writes the content to the stream of the temporary file.</param>
    /// <returns>The staged output.</returns>
    private static StagedOutput StageEncoded(
        string outputPath, bool noClobber, OutputFormat format, int width, int height, bool flattened, Action<Stream> encode)
    {
        var fullPath = Path.GetFullPath(outputPath);
        var directory = Path.GetDirectoryName(fullPath)!;
        // A short fixed name: a name made from the target could be too long for the file system when the target's is long
        var temporary = Path.Join(directory, $".canvasnet-{Guid.NewGuid():N}.tmp");
        var staged = new StagedOutput(temporary, fullPath, outputPath, noClobber);
        try
        {
            // FileScope creates the temporary file exclusively (and its missing folders) without following a link, so a
            // link planted at the name is never written through
            using var scope = Scope.Trusted();
            using (var stream = scope.CreateNew(temporary))
            {
                encode(stream);
            }

            staged.Result = new WriteResult(outputPath, format, width, height, new FileInfo(temporary).Length, flattened);
            return staged;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or PathException
            or PathAccessException)
        {
            // The temporary file is removed here, and one that cannot be removed is named in the error
            var left = TryDelete(staged.Temporary, out var why)
                ? string.Empty
                : $" The temporary file '{staged.Temporary}' could not be removed ({why}).";
            throw new ViewerException(
                ErrorCodes.OutputWriteFailed,
                $"The output '{outputPath}' cannot be written: {ex.Message}{left}",
                null,
                ex);
        }
        catch
        {
            staged.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     Publishes every staged output, all or nothing.
    /// </summary>
    /// <param name="outputs">The staged outputs, in the order they are published; every one is already encoded.</param>
    /// <param name="beforeStep">
    ///     A test seam called with the step and the index of an output just before an existing target is renamed to
    ///     its backup (<see cref="PublishStep.Backup"/>, only when the target exists) and just before its temporary
    ///     file is moved into place (<see cref="PublishStep.Move"/>); a failure it throws is handled like a failure
    ///     of that step.
    /// </param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="outputs"/> is <see langword="null"/>.</exception>
    /// <exception cref="ViewerException">
    ///     Thrown with code <c>output-exists</c> when a target appeared and no-clobber is set, and
    ///     <c>output-write-failed</c> when a step fails.
    /// </exception>
    /// <remarks>
    ///     <para>
    ///         Before any target is touched, an existing target that is read-only (the read-only attribute, or on Linux and
    ///         macOS no write permission for the user) is refused with <c>output-write-failed</c>, so a read-only output is
    ///         never replaced and no backup or temporary file is left; the temporary files of the set are removed.
    ///         For each target in order, an existing target is first renamed to a unique backup in the same
    ///         directory (<c>.canvasnet-{guid}.bak</c>) and then the temporary file is moved into place. When any step
    ///         fails, every target that was touched, including the one whose step failed, is rolled back: a published
    ///         new file is deleted and a backup is restored over whatever now holds the name (a target that did not
    ///         exist is left absent, and one whose backup rename failed has nothing to restore). Every restore is
    ///         attempted even when another fails. The remaining temporary files are deleted and the original error
    ///         is reported, so the set is published completely or not at all. On success the backups are deleted.
    ///     </para>
    ///     <para>
    ///         A cleanup that fails is never silent. A failure to restore a backup names the backup file, which still holds
    ///         the previous content of that target; a temporary file that cannot be removed after a failure is named in the
    ///         same error, after the original one (which stays the cause); and a backup that cannot be removed after every
    ///         output was published fails the call with <c>output-write-failed</c>, whose message says the outputs were
    ///         written and names the backup and the reason it could not be removed.
    ///     </para>
    /// </remarks>
    internal static void PublishAll(IReadOnlyList<StagedOutput> outputs, Action<PublishStep, int>? beforeStep = null)
    {
        ArgumentNullException.ThrowIfNull(outputs);

        // Per target: the backup of its previous file (set only once the rename succeeded), and whether its temporary
        // file reached the target. A target is touched from the moment its step starts, so the one that fails is
        // rolled back too.
        var backups = new string?[outputs.Count];
        var published = new bool[outputs.Count];
        var touched = 0;
        ViewerException? failure = null;

        // A read-only target is refused before any target is touched, so nothing is backed up, replaced, or rolled back
        foreach (var output in outputs)
        {
            if (output.NoClobber || failure != null)
            {
                continue;
            }

            try
            {
                CheckNotReadOnly(output.OutputPath, output.FullPath);
            }
            catch (ViewerException ex)
            {
                failure = ex;
            }
        }

        for (var index = 0; index < outputs.Count && failure == null; index++)
        {
            touched = index + 1;
            var output = outputs[index];
            try
            {
                if (File.Exists(output.FullPath))
                {
                    if (output.NoClobber)
                    {
                        throw new ViewerException(
                            ErrorCodes.OutputExists,
                            $"The output '{output.OutputPath}' already exists.",
                            "Clear WriteOptions.NoClobber to overwrite it, or choose a different output path.");
                    }

                    var backup = Path.Join(Path.GetDirectoryName(output.FullPath)!, $".canvasnet-{Guid.NewGuid():N}.bak");
                    beforeStep?.Invoke(PublishStep.Backup, index);
                    File.Move(output.FullPath, backup);
                    backups[index] = backup;
                }

                beforeStep?.Invoke(PublishStep.Move, index);
                File.Move(output.Temporary, output.FullPath, overwrite: false);
                published[index] = true;
            }
            catch (ViewerException ex)
            {
                failure = ex;
            }
            catch (IOException) when (output.NoClobber && File.Exists(output.FullPath))
            {
                // Another process created the target between the check and the move
                failure = new ViewerException(
                    ErrorCodes.OutputExists,
                    $"The output '{output.OutputPath}' already exists.",
                    "Clear WriteOptions.NoClobber to overwrite it, or choose a different output path.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                failure = new ViewerException(
                    ErrorCodes.OutputWriteFailed,
                    $"The output '{output.OutputPath}' cannot be written: {ex.Message}",
                    null,
                    ex);
            }
        }

        if (failure == null)
        {
            foreach (var output in outputs)
            {
                output.MarkCommitted();
            }

            // Every output is published; a backup that cannot be removed still holds the previous content of its target
            // and is reported, so no file is left behind unannounced
            var leftBackups = new List<string>();
            for (var index = 0; index < backups.Length; index++)
            {
                if (backups[index] is { } backup && Remove(backup, PublishStep.RemoveBackup, index, beforeStep) is { } why)
                {
                    leftBackups.Add($"'{backup}' ({why})");
                }
            }

            if (leftBackups.Count > 0)
            {
                throw new ViewerException(
                    ErrorCodes.OutputWriteFailed,
                    $"The outputs were written, but the backup of the previous content could not be removed: {string.Join(", ", leftBackups)}.",
                    "Remove the backup file yourself, or restore it over the output to get the previous content back.");
            }

            return;
        }

        // Roll back: undo what was published, put every previous file back, and remove what is left of the temporaries
        // (in reverse, so a target listed twice unwinds correctly); every restore is attempted even when one fails
        var notRestored = new List<string>();
        for (var i = touched - 1; i >= 0; i--)
        {
            var backup = backups[i];
            try
            {
                if (published[i])
                {
                    File.Delete(outputs[i].FullPath);
                }

                if (backup != null)
                {
                    // Replaces whatever now occupies the name, such as a partial file
                    File.Move(backup, outputs[i].FullPath, overwrite: true);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                notRestored.Add(backup != null
                    ? $"'{outputs[i].OutputPath}' (its previous content is kept in '{backup}')"
                    : $"'{outputs[i].OutputPath}' (the new file could not be removed)");
            }
        }

        // A temporary file that is already moved into place is gone; one that cannot be removed is reported
        var leftTemporaries = new List<string>();
        for (var index = 0; index < outputs.Count; index++)
        {
            if (Remove(outputs[index].Temporary, PublishStep.RemoveTemporary, index, beforeStep) is { } why)
            {
                leftTemporaries.Add($"'{outputs[index].Temporary}' ({why})");
            }
        }

        if (notRestored.Count == 0 && leftTemporaries.Count == 0)
        {
            throw failure;
        }

        var detail = new List<string>();
        if (notRestored.Count > 0)
        {
            detail.Add($"Rolling back also failed for {string.Join(", ", notRestored)}.");
        }

        if (leftTemporaries.Count > 0)
        {
            detail.Add($"The temporary file could not be removed: {string.Join(", ", leftTemporaries)}.");
        }

        throw new ViewerException(failure.Code, $"{failure.Message} {string.Join(' ', detail)}", failure.Hint, failure);
    }

    /// <summary>
    ///     The steps of publishing one output that the test seam of <see cref="PublishAll"/> can fail.
    /// </summary>
    internal enum PublishStep
    {
        /// <summary>Renaming an existing target to its backup.</summary>
        Backup,

        /// <summary>Moving the temporary file into place.</summary>
        Move,

        /// <summary>Deleting the backup of a target after every output was published.</summary>
        RemoveBackup,

        /// <summary>Deleting what is left of a temporary file after a failure.</summary>
        RemoveTemporary,
    }

    /// <summary>
    ///     Removes a file through FileScope and says why it is still there when it could not be removed.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="step">The step, for the test seam.</param>
    /// <param name="index">The index of the output, for the test seam.</param>
    /// <param name="beforeStep">The test seam of <see cref="PublishAll"/>; a failure it throws is a failed removal.</param>
    /// <returns><see langword="null"/> when the file no longer exists; otherwise the reason it could not be removed.</returns>
    private static string? Remove(string path, PublishStep step, int index, Action<PublishStep, int>? beforeStep)
    {
        try
        {
            beforeStep?.Invoke(step, index);
            return TryDelete(path, out var reason) ? null : reason;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return ex.Message;
        }
    }

    /// <summary>
    ///     Deletes a file through FileScope and tells whether it is gone, and why not.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="reason">Why the file is still there; <see cref="string.Empty"/> when it is gone.</param>
    /// <returns><see langword="true"/> when the file no longer exists after the attempt.</returns>
    private static bool TryDelete(string path, out string reason)
    {
        reason = string.Empty;
        try
        {
            using var scope = Scope.Trusted();
            // FileScope's PathDecision (not FileAccessDecision): its Message is the one-line reason of a refusal
            if (!scope.TryDelete(path, out var refusal) && !refusal.IsAllowed)
            {
                reason = refusal.Message;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PathException or PathAccessException)
        {
            reason = ex.Message;
        }

        if (!File.Exists(path))
        {
            reason = string.Empty;
            return true;
        }

        if (reason.Length == 0)
        {
            reason = "it is still there after the delete";
        }

        return false;
    }

    /// <summary>
    ///     An output that has been encoded to a temporary file but not yet moved into place.
    /// </summary>
    internal sealed class StagedOutput : IDisposable
    {
        /// <summary>Whether the temporary file has been moved into place and kept there.</summary>
        private bool _committed;

        /// <summary>
        ///     Initializes a new instance of the <see cref="StagedOutput"/> class.
        /// </summary>
        /// <param name="temporary">The temporary file.</param>
        /// <param name="fullPath">The full path of the target.</param>
        /// <param name="outputPath">The target path as it was given.</param>
        /// <param name="noClobber"><see langword="true"/> to refuse an existing target.</param>
        internal StagedOutput(string temporary, string fullPath, string outputPath, bool noClobber)
        {
            Temporary = temporary;
            FullPath = fullPath;
            OutputPath = outputPath;
            NoClobber = noClobber;
            Result = null!;
        }

        /// <summary>
        ///     Gets the temporary file.
        /// </summary>
        internal string Temporary { get; }

        /// <summary>
        ///     Gets the full path of the target.
        /// </summary>
        internal string FullPath { get; }

        /// <summary>
        ///     Gets the target path as it was given.
        /// </summary>
        internal string OutputPath { get; }

        /// <summary>
        ///     Gets a value indicating whether an existing target is refused.
        /// </summary>
        internal bool NoClobber { get; }

        /// <summary>
        ///     Records that the output was published and must be kept.
        /// </summary>
        internal void MarkCommitted()
        {
            _committed = true;
        }

        /// <summary>
        ///     Gets what will be written when the output is committed.
        /// </summary>
        public WriteResult Result { get; internal set; }

        /// <summary>
        ///     Publishes this output alone; see <see cref="PublishAll"/>.
        /// </summary>
        /// <returns>What was written.</returns>
        /// <exception cref="ViewerException">Thrown as <see cref="PublishAll"/> does.</exception>
        public WriteResult Commit()
        {
            PublishAll([this]);
            return Result;
        }

        /// <summary>
        ///     Deletes the temporary file when it was not committed.
        /// </summary>
        public void Dispose()
        {
            if (_committed)
            {
                return;
            }

            // Nothing is left behind when the encode or the move failed
            _ = TryDelete(Temporary, out _);
        }
    }

    /// <summary>
    ///     Encodes pixels to a stream in the given format.
    /// </summary>
    /// <param name="pixels">The pixels.</param>
    /// <param name="format">The format.</param>
    /// <param name="quality">The JPEG quality.</param>
    /// <param name="stream">The stream to write to.</param>
    private static void Encode(Surface pixels, OutputFormat format, int quality, Stream stream)
    {
        switch (format)
        {
            case OutputFormat.Png:
                PngCodec.Save(pixels, stream);
                break;
            case OutputFormat.Jpeg:
                JpegCodec.Save(pixels, stream, quality);
                break;
            case OutputFormat.Bmp:
                BmpCodec.Save(pixels, stream);
                break;
            default:
                TiffCodec.Save(pixels, stream);
                break;
        }
    }

    /// <summary>
    ///     Determines whether two paths name the same file.
    /// </summary>
    /// <param name="first">The first path.</param>
    /// <param name="second">The second path.</param>
    /// <returns>
    ///     <see langword="true"/> when both paths are identical after full-path normalization, when both name an existing
    ///     file with the same file identity, or when they have the same real path.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         FileScope compares the file identity (volume and file index) of the two opened entries, so two names for
    ///         one file are detected whatever makes them two: a symbolic link or junction (to the file or to any parent
    ///         directory), a hard link (a second directory entry for the same file), or a different letter case on a
    ///         case-insensitive volume. The identity is read from the opened handles, not from the names.
    ///     </para>
    ///     <para>
    ///         A path that does not exist yet has no identity, so two paths are also compared by their real paths (the
    ///         real path of the deepest existing folder followed by the rest as written), which finds two outputs that
    ///         reach one new file through a linked folder. Windows and macOS file systems are case-insensitive by
    ///         default, so written paths are compared ignoring case; this errs on the side of refusing, which is harmless.
    ///     </para>
    /// </remarks>
    private static bool IsSameFile(string first, string second)
    {
        var comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        var firstFull = Path.GetFullPath(first);
        var secondFull = Path.GetFullPath(second);
        if (string.Equals(firstFull, secondFull, comparison))
        {
            return true;
        }

        try
        {
            using var scope = Scope.Trusted();
            if (File.Exists(firstFull) && File.Exists(secondFull)
                && scope.TryIsSameFile(firstFull, secondFull, out var same, out _) && same)
            {
                return true;
            }

            return scope.TryGetRealPath(firstFull, out var firstReal, out _)
                && scope.TryGetRealPath(secondFull, out var secondReal, out _)
                && string.Equals(firstReal, secondReal, comparison);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PathException or PathAccessException)
        {
            // What cannot be resolved cannot be told to be the same file; the written paths already differ
            return false;
        }
    }
}
