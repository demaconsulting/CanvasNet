using System.Runtime.CompilerServices;

[assembly: DemaConsulting.CanvasNet.Pdf.Tests.SkipKnownPdfKitDifferences]

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Selects the PDF backend the whole test assembly runs against, so every PDF test also runs on the
///     trial PdfKit-driven path without duplicating any test code: run the assembly normally for the
///     built-in parser, or set <c>CANVASNET_PDF_BACKEND=PdfKit</c> (this test hook is the only place the
///     variable is read) to run the very same tests through <see cref="PdfDocument.PdfBackend.PdfKit"/>.
/// </summary>
/// <remarks>
///     A test that exercises the built-in parser's own internals (the object model, cross-reference repair,
///     filters, fonts) is not meaningful on the PdfKit path and carries
///     <c>[Trait("Backend", "Legacy")]</c>; the PdfKit run excludes those with
///     <c>--filter-not-trait "Backend=Legacy"</c>.
/// </remarks>
internal static class PdfBackendSwitch
{
    /// <summary>The environment variable that selects the backend of the test run.</summary>
    internal const string VariableName = "CANVASNET_PDF_BACKEND";

    /// <summary>Gets a value indicating whether this run uses the PdfKit-driven path.</summary>
    internal static bool UsesPdfKit => PdfDocument.DefaultBackend == PdfDocument.PdfBackend.PdfKit;

    /// <summary>Applies the selected backend before any test runs.</summary>
    [ModuleInitializer]
    internal static void Initialize()
    {
        if (string.Equals(Environment.GetEnvironmentVariable(VariableName), "PdfKit", StringComparison.OrdinalIgnoreCase))
        {
            PdfDocument.DefaultBackend = PdfDocument.PdfBackend.PdfKit;
        }
    }
}
