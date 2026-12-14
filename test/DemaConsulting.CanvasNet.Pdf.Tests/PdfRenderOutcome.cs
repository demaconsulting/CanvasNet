using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.ImageSources;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Renders a PDF page the way the skip-and-continue tests need it: the surface (over a fully transparent
///     background, so every pixel the page did not paint stays <see langword="default"/>) together with the notes
///     the render recorded for the objects it could not read.
/// </summary>
/// <param name="Surface">The rendered page; the caller owns it.</param>
/// <param name="Notes">The notes of the render (see <c>PdfDocument.RenderNotes</c>), in the order they were recorded.</param>
internal sealed record PdfRenderOutcome(Surface Surface, IReadOnlyList<PdfRenderNote> Notes) : IDisposable
{
    /// <summary>
    ///     The options every skip test renders with: a fully transparent background, so an object that was skipped
    ///     leaves its pixels exactly <see langword="default"/>.
    /// </summary>
    private static readonly PdfRenderOptions TransparentBackground = new() { BackgroundColor = new Rgba32(0, 0, 0, 0) };

    /// <summary>
    ///     Opens the document <paramref name="pdf"/> and renders its page <paramref name="pageIndex"/> over a
    ///     transparent background.
    /// </summary>
    /// <param name="pdf">The bytes of the PDF file.</param>
    /// <param name="width">The surface width, in pixels.</param>
    /// <param name="height">The surface height, in pixels.</param>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <returns>The rendered surface and the notes the render recorded.</returns>
    internal static PdfRenderOutcome Render(byte[] pdf, int width = 100, int height = 100, int pageIndex = 0)
    {
        using var stream = new MemoryStream(pdf);
        using var document = PdfDocument.Open(stream);
        var surface = document.Render(pageIndex, width, height, TransparentBackground);
        return new PdfRenderOutcome(surface, document.RenderNotes);
    }

    /// <summary>Gets a value indicating whether no pixel of the page was painted (every pixel is still the transparent background).</summary>
    internal bool IsBlank => Surface.IsBlank();

    /// <summary>Gets the code of the first note, or <see langword="null"/> when the render recorded none.</summary>
    internal string? FirstCode => Notes.Count == 0 ? null : Notes[0].Code;

    /// <summary>Gets the severity of the first note.</summary>
    internal ImageDiagnosticSeverity? FirstSeverity => Notes.Count == 0 ? null : Notes[0].Severity;

    /// <inheritdoc />
    public void Dispose() => Surface.Dispose();
}

/// <summary>Helpers for asserting which pixels a rendered page painted.</summary>
internal static class SurfaceAssertions
{
    /// <summary>
    ///     Determines whether every pixel of <paramref name="surface"/> is the fully transparent background.
    /// </summary>
    /// <param name="surface">The rendered page.</param>
    /// <returns><see langword="true"/> when nothing was painted.</returns>
    internal static bool IsBlank(this Surface surface)
    {
        for (var y = 0; y < surface.Height; y++)
        {
            foreach (var pixel in surface.GetRowSpan(y))
            {
                if (pixel.A != 0)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    ///     Counts the pixels of <paramref name="surface"/> that are not the fully transparent background.
    /// </summary>
    /// <param name="surface">The rendered page.</param>
    /// <returns>The number of painted pixels.</returns>
    internal static int PaintedPixels(this Surface surface)
    {
        var count = 0;
        for (var y = 0; y < surface.Height; y++)
        {
            foreach (var pixel in surface.GetRowSpan(y))
            {
                if (pixel.A != 0)
                {
                    count++;
                }
            }
        }

        return count;
    }
}
