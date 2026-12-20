using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Pdf;

namespace DemaConsulting.CanvasNet.Fuzz.Targets;

/// <summary>
///     Fuzz target for the <c>DemaConsulting.CanvasNet.Pdf</c> bridge: opens a document with PdfKit and renders page 0
///     at a low resolution.
/// </summary>
/// <remarks>
///     <para>
///         <see cref="PdfDocument.Open(Stream, string?)"/> hands the bytes to PdfKit and maps its failures to the
///         documented exceptions; page 0 is then rendered at 36 dpi, lowered further so that neither side of the
///         surface exceeds <see cref="MaxSide"/> pixels, whatever the page size is.
///     </para>
///     <para>
///         Handled by design: <see cref="InvalidDataException"/> (a document PdfKit cannot open, a document with no
///         page, or a resource limit of the renderer) and <see cref="UnsupportedImageFeatureException"/> (an
///         encrypted document whose password is missing, or an encryption that PdfKit does not support). Everything
///         else is a defect.
///     </para>
/// </remarks>
internal static class PdfTarget
{
    /// <summary>The longest side, in pixels, of the rendered surface.</summary>
    internal const int MaxSide = 256;

    /// <summary>The nominal resolution of the render, in dots per inch; a PDF point is 1/72 inch.</summary>
    private const float Dpi = 36f;

    /// <summary>
    ///     Opens and renders one document.
    /// </summary>
    /// <param name="data">The bytes of the PDF file.</param>
    internal static void Run(ReadOnlySpan<byte> data)
    {
        try
        {
            using var stream = new MemoryStream(data.ToArray(), false);
            using var document = PdfDocument.Open(stream);
            if (document.PageCount == 0)
            {
                return;
            }

            var page = document.GetPageInfo(0);
            var scale = Math.Min(Dpi / 72f, MaxSide / (float)Math.Max(1, Math.Max(page.Width, page.Height)));
            var width = Math.Clamp((int)Math.Ceiling(page.Width * scale), 1, MaxSide);
            var height = Math.Clamp((int)Math.Ceiling(page.Height * scale), 1, MaxSide);
            using var surface = document.Render(0, width, height);
        }
        catch (InvalidDataException)
        {
            // A document that cannot be opened or rendered: the documented outcome
        }
        catch (UnsupportedImageFeatureException)
        {
            // An encrypted document whose password is missing, or an unsupported encryption: the documented outcome
        }
    }
}
