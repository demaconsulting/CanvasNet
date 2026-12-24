using System.Text;
using DemaConsulting.CanvasNet.Files;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     The flatten of an SVG drawing in memory: the drawing is given as bytes with a logical location, every file it links is
///     read through a FileScope resolver, and the copy is returned as SVG text, never written to a file.
/// </summary>
/// <remarks>
///     <para>
///         The flatten in memory is the self-contained flatten of <see cref="FlattenRequest.SelfContained"/> without a folder:
///         a link is resolved relative to the location of the file that holds it (a nested SVG file relative to itself), a
///         picture of a kind that can be written as SVG (Mermaid, PlantUML, Vega-Lite, MathML, SVG) is spliced as vector
///         graphics, every other picture a PDF page, a slide, a Visio page, an OpenSCAD model is a PNG picture at the size of
///         its placement times the raster scale, and a linked raster is embedded as a <c>data:</c> URI. A link the resolver
///         refuses (outside the roots, a link, a remote reference, too large) is not read and is a note, as the file route
///         reports it. The copy has no folder, so no link is rebased and every link that could not be embedded stays as
///         written.
///     </para>
///     <para>
///         The code is the one of the flatten of a file: <see cref="MemoryRun"/> only replaces the places that touched the
///         file system (the bytes of the drawing, the folder of the resolver of the pictures, the file engine of the
///         embedded files, the read of a nested drawing and the rebasing of links).
///     </para>
/// </remarks>
public static partial class SvgFlattener
{
    /// <summary>
    ///     The most bytes of a drawing that is read through a resolver: the limit of a file of the file engine.
    /// </summary>
    private const long MaxLinkedBytes = FileReferenceOptions.DefaultMaxFileBytes;

    /// <summary>
    ///     Where an SVG drawing that is flattened in memory comes from.
    /// </summary>
    /// <param name="Resources">The resolver that reads every file the drawing links.</param>
    /// <param name="Location">The logical location of the drawing: its folder is the referrer of its links.</param>
    /// <param name="Bytes">The bytes of the drawing.</param>
    /// <param name="CancellationToken">The token that stops the flatten.</param>
    /// <param name="MaxDecodedPixels">The pixel budget of the pictures the resolver draws, or <see langword="null"/> for its default.</param>
    /// <param name="Limits">The resource limits of a chart or a diagram, or <see langword="null"/> for the library defaults.</param>
    private sealed record MemoryRun(
        IResourceResolver Resources,
        ContentLocation Location,
        byte[] Bytes,
        CancellationToken CancellationToken,
        long? MaxDecodedPixels,
        SourceLoader.SourceLimits? Limits);

    /// <summary>
    ///     The result of the flatten of an SVG drawing in memory.
    /// </summary>
    /// <param name="Svg">The SVG text of the copy.</param>
    /// <param name="Width">The width in pixels of the drawing at the size that was asked for (its natural width when no size was asked for).</param>
    /// <param name="Height">The height in pixels of the drawing at the size that was asked for.</param>
    /// <param name="Diagnostics">The notes: those of the linked files and of the links that were not drawn.</param>
    /// <param name="Echo">The text the linked models printed.</param>
    /// <param name="Replaced">The links that were replaced by pictures.</param>
    internal sealed record MemoryFlatten(
        string Svg,
        int Width,
        int Height,
        IReadOnlyList<ImageDiagnostic> Diagnostics,
        IReadOnlyList<string> Echo,
        IReadOnlyList<FlattenedImage> Replaced);

    /// <summary>
    ///     Flattens an SVG drawing that is given as bytes, reading every file it links through a resolver.
    /// </summary>
    /// <param name="content">The bytes of the drawing.</param>
    /// <param name="name">The name of the drawing, which names it in messages.</param>
    /// <param name="location">The logical location of the drawing: its folder is the referrer of its links.</param>
    /// <param name="resources">The resolver that reads the files the drawing links; it is not disposed.</param>
    /// <param name="rasterScale">The factor the pictures that stay pixels are drawn at, relative to their placement; from 0.001 to 8192.</param>
    /// <param name="strict">Whether a link that cannot be drawn is an error instead of a note.</param>
    /// <param name="maxDecodedPixels">The pixel budget of the pictures the links draw, or <see langword="null"/> for the default.</param>
    /// <param name="limits">The resource limits of a chart or a diagram a link draws, or <see langword="null"/> for the library defaults.</param>
    /// <param name="sizing">
    ///     The size that was asked for (<see cref="SourceOptions.Width"/>, <see cref="SourceOptions.Height"/> and
    ///     <see cref="SourceOptions.Scale"/>; no other member is read), or <see langword="null"/> for the natural size of the
    ///     drawing. The copy is written at the size that <see cref="SourceLoader.ComputeTargetSize"/> gives, which is the
    ///     size of the pixel render of the same options.
    /// </param>
    /// <param name="cancellationToken">The token that stops the flatten.</param>
    /// <returns>The copy as SVG text and what was reported.</returns>
    /// <exception cref="ViewerException">
    ///     Thrown with the codes of <see cref="Execute"/> for a drawing that is not well-formed UTF-8 SVG or whose linked file
    ///     is found but broken, <c>usage-error</c> for a raster scale out of range, <c>size-limit</c> for a copy over
    ///     <see cref="FlattenRequest.DefaultMaxOutputBytes"/> or a size over the largest picture, and
    ///     <c>input-unreadable</c> for a linked file that is too large.
    /// </exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled, also between the reads of a linked file.</exception>
    internal static MemoryFlatten FlattenInMemory(
        byte[] content,
        string name,
        ContentLocation location,
        IResourceResolver resources,
        double rasterScale,
        bool strict,
        long? maxDecodedPixels,
        SourceLoader.SourceLimits? limits,
        SourceOptions? sizing,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(resources);
        cancellationToken.ThrowIfCancellationRequested();
        if (SourceLoader.FindOptionProblem(new SourceOptions { Scale = rasterScale }) is { } problem)
        {
            throw new ViewerException(ErrorCodes.UsageError, problem.Message, problem.Hint);
        }

        // The drawing is its own source: its facts come from its bytes, and its links start at its own location
        var info = SourceLoader.ProbeInput(
            SourceLoader.SourceInput.FromResources(content, name, resources, location),
            SourceKind.Svg,
            FileAccessPolicy.AllowAll);
        var request = new FlattenRequest(string.Empty) { Scale = rasterScale, Strict = strict, SelfContained = true };
        var run = Run(info, request, null, new MemoryRun(resources, location, content, cancellationToken, maxDecodedPixels, limits));

        // The copy has the size of the pixel render of the same options: the viewBox of the drawing maps it into that size,
        // as it maps it into the canvas of the pixels (a drawing without sizing options keeps its own size and text)
        var (width, height) = SourceLoader.ComputeTargetSize(name, info.Width, info.Height, sizing ?? new SourceOptions { FileAccess = FileAccessPolicy.AllowAll });
        var document = width == info.Width && height == info.Height ? run.Document : MontageBuilder.FitRootToBox(run.Document, width, height, info);

        // The copy is written as it would be to a file, so its size and its readability are checked the same way
        var text = StrictUtf8.GetString(Encode(document, false, request.MaxOutputBytes));
        return new MemoryFlatten(text, width, height, run.Result.Diagnostics, run.Result.Echo, run.Result.Replaced);
    }

    /// <summary>
    ///     Reads the bytes of a file that a drawing links, through the resolver, for a nested drawing that is spliced.
    /// </summary>
    /// <param name="resources">The resolver.</param>
    /// <param name="path">The logical location of the file, as the resolver that drew it named it.</param>
    /// <param name="cancellationToken">The token polled before each read of the stream, so that a long or blocking stream is stopped between chunks.</param>
    /// <returns>The bytes.</returns>
    /// <exception cref="ViewerException">Thrown with code <c>input-not-found</c> or <c>input-unreadable</c> when the resolver does not give the file or it is too large.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    private static byte[] ReadLinkedBytes(IResourceResolver resources, string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!resources.TryOpen(path, ContentLocation.Root, out var resource, out var decision) || resource is null)
        {
            throw new ViewerException(
                decision.IsMissing() ? ErrorCodes.InputNotFound : ErrorCodes.InputUnreadable,
                $"'{path}' cannot be read: {decision.Message}",
                null);
        }

        using (resource)
        {
            using var bytes = new MemoryStream();
            var buffer = new byte[81920];
            int count;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if ((count = resource.Stream.Read(buffer, 0, buffer.Length)) <= 0)
                {
                    break;
                }

                if (bytes.Length + count > MaxLinkedBytes)
                {
                    throw new ViewerException(ErrorCodes.InputUnreadable, $"'{path}' is larger than the allowed {MaxLinkedBytes / (1024 * 1024)} MiB.", null);
                }

                bytes.Write(buffer, 0, count);
            }

            cancellationToken.ThrowIfCancellationRequested();
            return bytes.ToArray();
        }
    }
}
