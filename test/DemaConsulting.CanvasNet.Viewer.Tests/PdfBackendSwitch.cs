using System.Runtime.CompilerServices;
using DemaConsulting.CanvasNet.Pdf;

namespace DemaConsulting.CanvasNet.Viewer.Tests;

/// <summary>
///     Selects the PDF backend the whole test assembly runs against, so the viewer's PDF tests also run on the
///     trial PdfKit-driven path without duplicating test code: set <c>CANVASNET_PDF_BACKEND=PdfKit</c> (this
///     test hook is the only place the variable is read) to run the very same tests through the PdfKit path.
/// </summary>
internal static class PdfBackendSwitch
{
    /// <summary>Applies the selected backend before any test runs.</summary>
    [ModuleInitializer]
    internal static void Initialize()
    {
        if (string.Equals(Environment.GetEnvironmentVariable("CANVASNET_PDF_BACKEND"), "PdfKit", StringComparison.OrdinalIgnoreCase))
        {
            PdfDocument.DefaultBackend = PdfDocument.PdfBackend.PdfKit;
        }
    }
}
