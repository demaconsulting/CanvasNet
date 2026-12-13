using System.Reflection;
using Xunit.v3;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Skips, on the PdfKit-driven path only, the tests that pin a behavior of the built-in parser or
///     interpreter that PdfKit deliberately does differently (see <see cref="PdfKitKnownDifferences"/>), so the
///     rest of the suite shows the parity of the two paths as a plain pass count.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
internal sealed class SkipKnownPdfKitDifferencesAttribute : BeforeAfterTestAttribute
{
    /// <inheritdoc />
    public override void Before(MethodInfo methodUnderTest, IXunitTest test)
    {
        if (PdfBackendSwitch.UsesPdfKit && PdfKitKnownDifferences.TryGetReason(methodUnderTest.Name, out var reason))
        {
            Assert.Skip(reason);
        }
    }
}
