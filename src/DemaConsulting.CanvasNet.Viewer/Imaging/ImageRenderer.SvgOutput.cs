namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <content>
///     The SVG output of the render operation: an output named <c>*.svg</c> is the SVG of the source instead of its pixels.
/// </content>
/// <remarks>
///     The format comes from the extension of the output, as for the pixel formats, and there is no <c>--format</c> name
///     for it. A MathML equation, a Mermaid diagram, a PlantUML diagram, a Vega-Lite chart, and an SVG drawing have an SVG producer (see <see cref="SourceLoader"/>); every other
///     kind of source fails with <c>unsupported-format</c> before anything is loaded, and the image pipeline
///     (<c>--crop</c>, <c>--rotate</c>, and so on) works on pixels, so it is refused with <c>usage-error</c>. The outputs
///     are staged and published all or nothing, as for pixels.
/// </remarks>
public static partial class ImageRenderer
{
    /// <summary>
    ///     Determines whether an output is written as SVG: the format is <see cref="OutputFormat.Svg"/>, or no format is
    ///     named and the output has the extension <c>.svg</c>.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="output">The path of the first output.</param>
    /// <returns><see langword="true"/> for an SVG output.</returns>
    private static bool IsSvgOutput(RenderRequest request, string output) =>
        request.Write.Format is { } format
            ? format == OutputFormat.Svg
            : string.Equals(Path.GetExtension(output), ".svg", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     Renders a source as SVG.
    /// </summary>
    /// <param name="info">The facts about the source.</param>
    /// <param name="request">The request.</param>
    /// <param name="targets">The page and the output path of each page.</param>
    /// <returns>What was written, page by page.</returns>
    /// <exception cref="ViewerException">
    ///     Thrown with code <c>unsupported-format</c> when the source cannot be written as SVG, <c>usage-error</c> when image
    ///     operations were requested, the codes of <see cref="ImageWriter.CheckTarget"/> and the staging of an output, and the
    ///     codes of the loader for a source that cannot be read or drawn.
    /// </exception>
    private static RenderResult ExecuteSvg(SourceInfo info, RenderRequest request, IReadOnlyList<(int Page, string Path)> targets)
    {
        // The kind is judged first, so a source with no SVG producer says so whatever else the request holds
        if (!SourceLoader.CanWriteSvg(info.Format))
        {
            throw SourceLoader.SvgOutputUnsupported(info);
        }

        if (request.Operations.Count > 0)
        {
            throw new ViewerException(
                ErrorCodes.UsageError,
                "Image operations (--crop, --resize, --rotate, --grayscale, and so on) work on pixels and cannot be applied to an SVG output.",
                "Remove them, or write a .png, .jpg, .bmp, or .tif.");
        }

        foreach (var (_, target) in targets)
        {
            ImageWriter.CheckTarget(target, info.Path, request.Write.NoClobber);
        }

        var outputs = new List<RenderedPage>();
        var staged = new List<ImageWriter.StagedOutput>();
        try
        {
            foreach (var (page, target) in targets)
            {
                var svg = SourceLoader.LoadSvgOutput(info, request.Source with { Page = page });
                var pending = ImageWriter.StageSvg(svg.Svg, svg.Width, svg.Height, target, info.Path, request.Write);
                staged.Add(pending);
                outputs.Add(new RenderedPage(page, svg.Info, svg.Diagnostics, [], svg.Operations, pending.Result, []));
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
}
