using System.Globalization;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Positions;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     What to render: where to write, which pages, how to load the source and write the pictures, and which
///     operations to apply in between.
/// </summary>
/// <remarks>
///     <para>
///         The output path is the only required member; every other member is an optional init property whose default
///         is what the <c>canvasnet render</c> command uses when the option is not given.
///     </para>
///     <para>
///         <b>Files, not pixels.</b> A render writes files and returns their paths: <c>RenderedPage.Result</c> is a
///         <see cref="WriteResult"/> (path, format, size in pixels, bytes) and there is no <c>Surface</c> in the result.
///         How each file is written is <see cref="Write"/> (<see cref="WriteOptions"/>: <c>Quality</c> for JPEG,
///         <c>Format</c>, <c>NoClobber</c>, <c>FlattenBackground</c>), for example
///         <c>Write = WriteOptions.Default with { Quality = 85 }</c>. For pixels in memory use
///         <c>CanvasNetViewer.Render</c> or <see cref="SourceLoader.Load(SourceInfo, SourceOptions)"/>, and write the
///         surface with <see cref="ImageWriter.Write(Surface, string, string, WriteOptions)"/>.
///     </para>
/// </remarks>
/// <param name="Output">
///     The output path. With <see cref="AllPages"/> it names a directory (an existing directory, or a path that ends
///     with a directory separator) or contains <c>{page}</c>, which is replaced by the 1-based page number: the first
///     page is <c>1</c>, so <c>out-{page}.png</c> gives <c>out-1.png</c>, <c>out-2.png</c>, and so on.
/// </param>
/// <example>
///     Render page 2 of a document at 150 dots per inch, cropped to the 400 x 300 pixel region at its top-left corner:
///     <code language="csharp">
///     using DemaConsulting.CanvasNet.Viewer;
///     using DemaConsulting.CanvasNet.Viewer.Imaging;
///
///     try
///     {
///         var info = SourceLoader.Probe("slides.pdf");
///         var request = new RenderRequest("page-{page}.png")
///         {
///             Source = new SourceOptions { Page = 2, Dpi = 150 },
///             Operations = [new CropOperation(new GeometrySpec(
///                 Dimension.Pixels(0), Dimension.Pixels(0), Dimension.Pixels(400), Dimension.Pixels(300)))]
///         };
///         var result = ImageRenderer.Execute(info, request);
///         Console.WriteLine(result.Pages[0].Result.Path);
///     }
///     catch (ViewerException ex) when (ex.Code == ErrorCodes.PageOutOfRange)
///     {
///         Console.WriteLine(ex.Message);
///     }
///     </code>
///     Render every page of a document as JPEG at quality 85 (a trailing separator names a directory, and
///     <c>Format</c> makes the extension <c>.jpg</c>):
///     <code language="csharp">
///     var request = new RenderRequest("pages/")
///     {
///         AllPages = true,
///         Write = WriteOptions.Default with { Format = OutputFormat.Jpeg, Quality = 85 }
///     };
///     </code>
/// </example>
public sealed record RenderRequest(string Output)
{
    /// <summary>
    ///     Gets a value indicating whether every page of a document is rendered; <see langword="false"/> (the default)
    ///     renders only <see cref="SourceOptions.Page"/> of <see cref="Source"/>.
    /// </summary>
    public bool AllPages { get; init; }

    /// <summary>
    ///     Gets how the source is loaded (page, resolution, size, background, model view, and so on); the library
    ///     defaults unless set.
    /// </summary>
    public SourceOptions Source { get; init; } = new();

    /// <summary>
    ///     Gets how each file is written: <see cref="WriteOptions.Format"/> (<see langword="null"/>: from the extension
    ///     of the output), <see cref="WriteOptions.Quality"/> (JPEG only, 1 to 100, default 90),
    ///     <see cref="WriteOptions.NoClobber"/>, and <see cref="WriteOptions.FlattenBackground"/>;
    ///     <see cref="WriteOptions.Default"/> unless set.
    /// </summary>
    /// <remarks>
    ///     Set it with a <see langword="with"/> expression on the default:
    ///     <c>Write = WriteOptions.Default with { Quality = 85 }</c>.
    /// </remarks>
    public WriteOptions Write { get; init; } = WriteOptions.Default;

    /// <summary>
    ///     Gets the image pipeline: the operations in the order they are applied; empty (the default) for none.
    /// </summary>
    public IReadOnlyList<IImageOperation> Operations { get; init; } = [];
}

/// <summary>
///     One page that was loaded and written, with what is reported about it.
/// </summary>
/// <remarks>
///     This is the one viewer result that carries all three kinds of report of a model: <see cref="Diagnostics"/> (the
///     notes), <see cref="Echo"/> (the text it printed), and <see cref="Anchors"/> (the points it declared, mapped to
///     pixels of the written image). The echo and the notes are those of the page itself and of the files it embeds; they
///     are reported here once, by the page that produced them. The results of the other operations (<c>InspectResult</c>,
///     <c>CompareSide</c>, <c>MontageCell</c>) carry <c>Diagnostics</c> and <c>Echo</c> only.
/// </remarks>
/// <param name="Page">The 1-based page number (the first page is 1).</param>
/// <param name="Info">The facts about the source; the size is the natural size of the page.</param>
/// <param name="Diagnostics">The notes reported while loading.</param>
/// <param name="Echo">The text a model printed while it was evaluated.</param>
/// <param name="Operations">What was done to the source to produce the output.</param>
/// <param name="Result">
///     What was written: a <see cref="WriteResult"/> with the path, format, size, and byte count of the file. The pixels
///     are not returned; read the file, or use <c>CanvasNetViewer.Render</c> or
///     <see cref="SourceLoader.Load(SourceInfo, SourceOptions)"/> for pixels in memory.
/// </param>
/// <param name="Anchors">
///     The anchors a model declared with <c>echo("anchor", name, [x, y, z])</c>, with their pixel positions in the written
///     image (after the pipeline); empty for every other kind. An anchor that cannot be read is a <c>scad-warning</c>
///     note in <paramref name="Diagnostics"/> whose <c>ScadDiagnostic.Code</c> is <c>scad-anchor-invalid</c>.
/// </param>
public sealed record RenderedPage(
    int Page,
    SourceInfo Info,
    IReadOnlyList<ImageDiagnostic> Diagnostics,
    IReadOnlyList<string> Echo,
    IReadOnlyList<AppliedOperation> Operations,
    WriteResult Result,
    IReadOnlyList<SourceAnchor> Anchors)
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="RenderedPage"/> record from a loaded page.
    /// </summary>
    /// <param name="loaded">The loaded page.</param>
    /// <param name="operations">What was done to the source to produce the output.</param>
    /// <param name="result">What was written.</param>
    /// <param name="anchors">The anchors of the loaded page, already mapped through the pipeline.</param>
    internal RenderedPage(LoadedSource loaded, IReadOnlyList<AppliedOperation> operations, WriteResult result, IReadOnlyList<SourceAnchor> anchors)
        : this(loaded.Page, loaded.Info, loaded.Diagnostics, loaded.Echo, operations, result, anchors)
    {
    }

    /// <summary>
    ///     Gets the feature positions that <see cref="SourceOptions.Positions"/> selected, with their boxes and pixels in
    ///     the written image (after the pipeline, see <see cref="ImagePipeline.MapPositions"/>); empty when no positions
    ///     were asked for and for the kinds that have none.
    /// </summary>
    public IReadOnlyList<ImagePosition> Positions { get; init; } = [];

    /// <summary>
    ///     Gets a value indicating whether matching positions were left out of <see cref="Positions"/> because of the cap.
    /// </summary>
    public bool PositionsTruncated { get; init; }
}

/// <summary>
///     What a render produced.
/// </summary>
/// <remarks>
///     Plain values: the result holds no pixels and has nothing to dispose.
/// </remarks>
/// <param name="Info">The facts about the source file.</param>
/// <param name="Pages">The pages that were written, in the order they were rendered.</param>
public sealed record RenderResult(SourceInfo Info, IReadOnlyList<RenderedPage> Pages);

/// <summary>
///     The render operation: loads an image, drawing, or document, runs it through the image pipeline, and writes it as
///     PNG, JPEG, BMP, or TIFF - the library form of <c>canvasnet render</c> and of its verb commands. It writes files; it
///     returns no pixels.
/// </summary>
/// <remarks>
///     <para>
///         The operation is one pass of load, transform, and write. Everything that can be checked before pixels are
///         decoded (the page, the format, and every output path) is checked first, in that order, and the document is
///         opened once for all pages. Each page is loaded, run through <see cref="ImagePipeline"/> (crop, resize, rotate,
///         and so on), and encoded to a temporary file next to its target. No target is touched until every page has
///         been rendered and encoded, so a render or encode failure on any page leaves no new or partial output and
///         every existing output untouched. The outputs are then published all or nothing: if a move fails (for
///         example a target is no longer writable), the targets already published are rolled back and the error is
///         reported.
///     </para>
///     <para>
///         The source is probed by the caller (<see cref="SourceLoader.Probe(string)"/>, or <see cref="SourceLoader.Probe(InputReference)"/> for an input with a fragment) so that the caller can check the
///         request against the kind of the source before any work is done. The operation does file I/O, holds no state,
///         and is safe to call from several threads for different outputs.
///     </para>
/// </remarks>
public static partial class ImageRenderer
{
    /// <summary>
    ///     The text in an output name that is replaced by the 1-based page number (1, 2, ...).
    /// </summary>
    private const string PagePlaceholder = "{page}";

    /// <summary>
    ///     Renders a source.
    /// </summary>
    /// <param name="info">The facts about the source, from <see cref="SourceLoader.Probe(string)"/> or <see cref="SourceLoader.Probe(InputReference)"/>; a page the fragment of the input names replaces <see cref="SourceOptions.Page"/> and <see cref="RenderRequest.AllPages"/>.</param>
    /// <param name="request">What to render.</param>
    /// <returns>What was written, page by page.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when an argument is <see langword="null"/>, when <see cref="RenderRequest.Output"/>,
    ///     <see cref="RenderRequest.Source"/>, <see cref="RenderRequest.Write"/>, or <see cref="RenderRequest.Operations"/>
    ///     is <see langword="null"/>, or when an element of the operations is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ViewerException">
    ///     Thrown with code <c>page-out-of-range</c> when a page does not exist; with code <c>usage-error</c> when the
    ///     format cannot be told from the output (<see cref="WriteOptions.Format"/> wins over the extension), every page
    ///     would be written to the same file, a value of an operation is out of range, or an operation does not
    ///     fit the image; with code <c>size-limit</c> when a size or border of an operation is larger than the maximum;
    ///     with codes <c>same-input-output</c>, <c>output-exists</c>, or <c>output-write-failed</c> when an
    ///     output cannot be written; and with the codes of <see cref="SourceLoader.Load(SourceInfo, SourceOptions)"/> and
    ///     <see cref="ImagePipeline.Apply"/> when the source cannot be loaded or transformed.
    /// </exception>
    public static RenderResult Execute(SourceInfo info, RenderRequest request)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(request);

        // Refuse a request with a missing member, and an operation with an invalid value, before anything else
        // happens: nothing is probed, decoded, or written for a request that cannot be carried out
        ArgumentNullException.ThrowIfNull(request.Output);
        ArgumentNullException.ThrowIfNull(request.Source);
        ArgumentNullException.ThrowIfNull(request.Write);
        ArgumentNullException.ThrowIfNull(request.Operations);
        ImagePipeline.Validate(request.Operations);

        // A page that the fragment of the input names replaces --page, and makes the render a single page whatever --all-pages says
        var named = info.Selection?.Page;
        if (named is { } namedPage)
        {
            request = request with { AllPages = false, Source = request.Source with { Page = namedPage } };
        }

        // Report every mistake about the pages and the outputs before any pixels are decoded
        var pages = request.AllPages ? Enumerable.Range(1, info.PageCount).ToList() : [request.Source.Page];
        SourceLoader.CheckPage(info, pages[0]);
        var targets = PlanTargets(request, info, pages);
        if (IsSvgOutput(request, targets[0].Path))
        {
            return ExecuteSvg(info, request, targets);
        }

        ImageWriter.ResolveFormat(targets[0].Path, request.Write.Format?.ToFormatName());
        foreach (var (_, target) in targets)
        {
            ImageWriter.CheckTarget(target, info.Path, request.Write.NoClobber);
        }

        // Each page is loaded, run through the image pipeline (crop, resize, rotate, and so on), and encoded to a
        // temporary file next to its target. No target is touched until every page has been rendered and encoded, so a
        // render or encode failure on any page leaves no new or partial output and every existing output untouched.
        // The outputs are then published all or nothing: if a move fails (for example a target is no longer
        // writable), the targets already published are rolled back and the error is reported.
        var outputs = new List<RenderedPage>();
        var staged = new List<ImageWriter.StagedOutput>();
        try
        {
            using (var source = SourceLoader.OpenPages(info, request.Source))
            {
                foreach (var (page, target) in targets)
                {
                    using var loaded = source.ReadPage(page);
                    var (output, pending) = TransformAndStage(loaded, target, request, info.Path, info.Format.IsDocument());
                    staged.Add(pending);
                    outputs.Add(output);
                }
            }

            ImageWriter.PublishAll(staged);
        }
        finally
        {
            // Disposing removes the temporary file of every output that was not moved into place
            foreach (var pending in staged)
            {
                pending.Dispose();
            }
        }

        return new RenderResult(info, outputs);
    }

    /// <summary>
    ///     Decides which output file each page is written to.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="info">The facts about the input.</param>
    /// <param name="pages">The 1-based pages to render.</param>
    /// <returns>The page and the output path of each.</returns>
    /// <exception cref="ViewerException">
    ///     Thrown with code <c>usage-error</c> when every page is rendered but the output would be the same file for
    ///     each of them.
    /// </exception>
    /// <remarks>
    ///     <c>{page}</c> in the output is replaced by the 1-based page number (1, 2, ...). With all pages an output that is an
    ///     existing directory, or ends with a directory separator, names a directory: each page is written there as
    ///     the input's file name without extension, a dash, and the page number, with the extension of the format.
    /// </remarks>
    private static List<(int Page, string Path)> PlanTargets(RenderRequest request, SourceInfo info, IReadOnlyList<int> pages)
    {
        var template = request.Output;
        if (request.AllPages && IsDirectoryOutput(template))
        {
            var extension = (request.Write.Format ?? OutputFormat.Png) switch
            {
                OutputFormat.Jpeg => ".jpg",
                OutputFormat.Bmp => ".bmp",
                OutputFormat.Tiff => ".tif",
                _ => ".png"
            };
            template = Path.Join(template, Path.GetFileNameWithoutExtension(info.Path) + "-{page}" + extension);
        }
        else if (request.AllPages && info.PageCount > 1 && !template.Contains(PagePlaceholder, StringComparison.Ordinal))
        {
            throw new ViewerException(
                ErrorCodes.UsageError,
                $"The output '{request.Output}' would be the same file for every page.",
                "When rendering all pages, put {page} in the output name, for example out-{page}.png, or name a directory.");
        }

        return pages
            .Select(page => (page, template.Replace(PagePlaceholder, page.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)))
            .ToList();
    }

    /// <summary>
    ///     Determines whether an output names a directory.
    /// </summary>
    /// <param name="output">The output path.</param>
    /// <returns><see langword="true"/> when it is an existing directory or ends with a directory separator.</returns>
    private static bool IsDirectoryOutput(string output)
    {
        return Directory.Exists(output)
               || output.EndsWith('/')
               || output.EndsWith(Path.DirectorySeparatorChar)
               || output.EndsWith(Path.AltDirectorySeparatorChar);
    }

    /// <summary>
    ///     Runs the image pipeline over a loaded page and stages the result next to its output.
    /// </summary>
    /// <param name="loaded">The loaded page; it is not disposed.</param>
    /// <param name="target">The output path of the page.</param>
    /// <param name="request">The request.</param>
    /// <param name="inputPath">The path of the input, which no output may be.</param>
    /// <param name="isDocument"><see langword="true"/> when the source is a document.</param>
    /// <returns>What was loaded, done to it, and will be written, and the staged output that publishes it.</returns>
    /// <remarks>
    ///     The pipeline makes a new surface for every step and disposes the previous one, so at most two full-size
    ///     surfaces exist at a time (plus the writer's flattened copy of a JPEG). A border that has no color of its
    ///     own is the background the user gave, else white for a vector source (which is flattened over white), else
    ///     transparent.
    /// </remarks>
    private static (RenderedPage Output, ImageWriter.StagedOutput Staged) TransformAndStage(
        LoadedSource loaded, string target, RenderRequest request, string inputPath, bool isDocument)
    {
        Surface? transformed = null;
        try
        {
            var surface = loaded.Surface;
            IReadOnlyList<AppliedOperation> applied = [];
            if (request.Operations.Count > 0)
            {
                var defaultPad = request.Source.Background ?? (loaded.IsVector ? SourceLoader.DefaultVectorBackground : new Rgba32(0, 0, 0, 0));
                transformed = ImagePipeline.Apply(surface, request.Operations, defaultPad, out applied, request.Source.Background);
                surface = transformed;
            }

            var staged = ImageWriter.Stage(surface, target, inputPath, request.Write);
            var result = staged.Result;

            // The anchors of a model follow the pixels through the pipeline; the loaded image is the starting point
            var anchors = request.Operations.Count > 0
                ? ImagePipeline.MapAnchors(loaded.Anchors, loaded.Surface.Width, loaded.Surface.Height, applied)
                : loaded.Anchors;

            // The feature positions of a diagram or a chart follow the pixels the same way
            var positions = request.Operations.Count > 0
                ? ImagePipeline.MapPositions(loaded.Positions, loaded.Surface.Width, loaded.Surface.Height, applied)
                : loaded.Positions;
            var page = new RenderedPage(loaded, CollectOperations(loaded, applied, result, request, isDocument), result, anchors)
            {
                Positions = positions,
                PositionsTruncated = loaded.PositionsTruncated,
            };
            return (page, staged);
        }
        finally
        {
            transformed?.Dispose();
        }
    }

    /// <summary>
    ///     Lists what was done to a loaded page to produce its output.
    /// </summary>
    /// <param name="loaded">The loaded page.</param>
    /// <param name="applied">What the image pipeline did, in order.</param>
    /// <param name="result">What was written.</param>
    /// <param name="request">The request.</param>
    /// <param name="isDocument"><see langword="true"/> when the source is a document.</param>
    /// <returns>
    ///     The operations of the loader, then those of the pipeline, then the flattening of a JPEG when the writer did
    ///     it; when every page of a document is rendered each operation names its page.
    /// </returns>
    private static List<AppliedOperation> CollectOperations(
        LoadedSource loaded,
        IReadOnlyList<AppliedOperation> applied,
        WriteResult result,
        RenderRequest request,
        bool isDocument)
    {
        var operations = loaded.Operations.Concat(applied).ToList();
        if (result.Flattened)
        {
            operations.Add(SourceLoader.Operation("flatten", ("background", SourceLoader.FormatColor(request.Write.FlattenBackground))));
        }

        if (request.AllPages && isDocument)
        {
            return operations
                .Select(o => o.Fields.Any(f => f.Key == "page")
                    ? o
                    : o with { Fields = [.. o.Fields, new KeyValuePair<string, object>("page", loaded.Page)] })
                .ToList();
        }

        return operations;
    }
}
