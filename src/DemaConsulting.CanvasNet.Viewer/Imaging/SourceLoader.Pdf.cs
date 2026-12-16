using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Pdf;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     PDF sources of <see cref="SourceLoader"/>.
/// </summary>
/// <remarks>
///     A page rendered here carries the notes the PDF library recorded while drawing it as diagnostics (an object it
///     cannot read - an image with an unsupported filter, an embedded font that cannot be loaded, an unsupported
///     shading - is left out and the rest of the page is still drawn), and with <see cref="SourceOptions.Strict"/>
///     the first unsupported feature fails the load, exactly as for a PDF embedded by an image link
///     (<see cref="PdfImageSource"/>).
/// </remarks>
public static partial class SourceLoader
{
    /// <summary>
    ///     Reads the pages of a PDF file without rendering them.
    /// </summary>
    /// <param name="input">Where the bytes of the file come from.</param>
    /// <param name="bytes">The size of the file in bytes.</param>
    /// <returns>The facts about the file, with the size (in points, rotation applied) and rotation of every page.</returns>
    private static SourceInfo ProbePdf(SourceInput input, long bytes)
    {
        using var document = Read(input.Name, SourceKind.Pdf, () => OpenPdf(input));
        return DescribePdf(input.Name, document, bytes);
    }

    /// <summary>
    ///     Describes the pages of an opened PDF document.
    /// </summary>
    /// <param name="name">The name of the source.</param>
    /// <param name="document">The opened document.</param>
    /// <param name="bytes">The size of the file in bytes.</param>
    /// <returns>The facts about the file.</returns>
    private static SourceInfo DescribePdf(string name, PdfDocument document, long bytes)
    {
        var pages = Read(
            name,
            SourceKind.Pdf,
            () => Enumerable.Range(0, document.PageCount)
                .Select(i =>
                {
                    var page = document.GetPageInfo(i);
                    return CreatePage(i + 1, page.Width, page.Height, null, page.Rotation);
                })
                .ToList());
        return CreateDocumentInfo(name, SourceKind.Pdf, bytes, pages);
    }

    /// <summary>
    ///     Opens a PDF document from its source; the document holds no reference to the stream afterwards.
    /// </summary>
    /// <param name="input">Where the bytes of the file come from.</param>
    /// <returns>The opened document; the caller disposes it.</returns>
    private static PdfDocument OpenPdf(SourceInput input)
    {
        _documentParses++;
        using var stream = input.Open();
        return PdfDocument.Open(stream);
    }

    /// <summary>
    ///     A PDF file opened for rendering its pages.
    /// </summary>
    private sealed class PdfPageSource : DocumentPageSource
    {
        /// <summary>
        ///     The opened document.
        /// </summary>
        private readonly PdfDocument _document;

        /// <summary>
        ///     Initializes a new instance of the <see cref="PdfPageSource"/> class.
        /// </summary>
        /// <param name="document">The opened document; the page source owns it.</param>
        /// <param name="info">The facts about the file.</param>
        /// <param name="options">The loading options.</param>
        /// <param name="input">Where the bytes of the file come from.</param>
        /// <param name="context">The hooks of the caller.</param>
        private PdfPageSource(PdfDocument document, SourceInfo info, SourceOptions options, SourceInput input, LoadContext context)
            : base(info, options, input, context)
        {
            _document = document;
        }

        /// <summary>
        ///     Opens a PDF file.
        /// </summary>
        /// <param name="input">Where the bytes of the file come from.</param>
        /// <param name="info">The facts about the file.</param>
        /// <param name="options">The loading options.</param>
        /// <param name="context">The hooks of the caller.</param>
        /// <param name="opened">The source as it was opened for its facts, whose parsed document is reused, or <see langword="null"/> to parse the file.</param>
        /// <returns>The page source.</returns>
        /// <exception cref="ViewerException">Thrown when the file cannot be opened or the resolution is not usable.</exception>
        public static PdfPageSource Open(SourceInput input, SourceInfo info, SourceOptions options, LoadContext context, OpenedSource? opened = null)
        {
            ValidateDpi(options, false);
            var document = opened?.TakeDocument<PdfDocument>() ?? Read(info.Path, SourceKind.Pdf, () => OpenPdf(input));
            return new PdfPageSource(document, info, options, input, context);
        }

        /// <inheritdoc />
        protected override Surface Render(int index, int width, int height, List<ImageDiagnostic> diagnostics)
        {
            var surface = _document.Render(index, width, height, new PdfRenderOptions { BackgroundColor = Background });

            // What the render left out (an embedded font that cannot be loaded, an unsupported image or shading) is
            // reported, not silent; a strict load stops at the first unsupported feature, as PdfImageSource does
            var notes = _document.RenderNotes;
            diagnostics.AddRange(notes.Select(note => new ImageDiagnostic("pdf", note.Severity.ToString().ToLowerInvariant(), note.Code, OneLine(note.Message))));
            if (Options.Strict && notes.FirstOrDefault(note => note.Severity == ImageDiagnosticSeverity.Unsupported) is { } first)
            {
                surface.Dispose();
                throw new UnsupportedImageFeatureException(first.Code, OneLine(first.Message));
            }

            return surface;
        }

        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _document.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
