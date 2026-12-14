using System.Globalization;
using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using Kit = DemaConsulting.PdfKit;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Tests of <see cref="PdfDocument.Open(Kit.PdfDocument)"/>: rendering from a PdfKit document the caller has already
///     opened, which stays owned by the caller.
/// </summary>
public class PdfDocumentOpenKitTests
{
    private static readonly PdfRenderOptions Transparent = new() { BackgroundColor = new Rgba32(0, 0, 0, 0) };

    /// <summary>Builds a two-page PDF whose pages are 100 x 50 and 40 x 80 points, the second with a red square.</summary>
    private static byte[] TwoPagePdf()
    {
        var bodies = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 5 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 50] >>",
            "<< /Length 0 >>\nstream\n\nendstream",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 40 80] /Contents 6 0 R >>",
            "<< /Length 30 >>\nstream\n1 0 0 rg 0 0 40 40 re f      \nendstream",
        };
        var buffer = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (var i = 0; i < bodies.Count; i++)
        {
            offsets.Add(buffer.Length);
            buffer.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{bodies[i]}\nendobj\n");
        }

        var xref = buffer.Length;
        buffer.Append(CultureInfo.InvariantCulture, $"xref\n0 {bodies.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            buffer.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        buffer.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {bodies.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(buffer.ToString());
    }

    /// <summary>Proves that a null PdfKit document is rejected.</summary>
    [Fact]
    public void PdfDocument_OpenKit_NullDocument_ThrowsArgumentNullException() =>
        Assert.Throws<ArgumentNullException>(() => PdfDocument.Open((Kit.PdfDocument)null!));

    /// <summary>Proves that the wrapper reports the pages of the PdfKit document with the same zero-based indices.</summary>
    [Fact]
    public void PdfDocument_OpenKit_ReportsPagesWithZeroBasedIndices()
    {
        // Arrange
        using var kit = Kit.PdfDocument.Open(TwoPagePdf());

        // Act
        using var document = PdfDocument.Open(kit);

        // Assert: index i is PdfKit's Pages[i]
        Assert.Equal(2, document.PageCount);
        Assert.Equal(new PdfPageInfo(100, 50, 0), document.GetPageInfo(0));
        Assert.Equal(new PdfPageInfo(40, 80, 0), document.GetPageInfo(1));
        Assert.Equal(kit.PageCount, document.PageCount);
        Assert.Equal(kit.Pages[1].CropBox.Right - kit.Pages[1].CropBox.Left, document.GetPageInfo(1).Width);
        Assert.Throws<ArgumentOutOfRangeException>(() => document.GetPageInfo(2));
    }

    /// <summary>Proves that rendering from a wrapped document gives the same pixels as opening the bytes directly.</summary>
    [Fact]
    public void PdfDocument_OpenKit_Render_MatchesOpeningTheBytes()
    {
        // Arrange
        var bytes = TwoPagePdf();
        using var kit = Kit.PdfDocument.Open(bytes);
        using var wrapped = PdfDocument.Open(kit);
        using var stream = new MemoryStream(bytes);
        using var direct = PdfDocument.Open(stream);

        // Act
        using var fromKit = wrapped.Render(1, 40, 80, Transparent);
        using var fromBytes = direct.Render(1, 40, 80, Transparent);

        // Assert: the red square is in the bottom half of the page
        Assert.Equal(new Rgba32(255, 0, 0, 255), fromKit[10, 70]);
        Assert.Equal(0, fromKit[10, 10].A);
        for (var y = 0; y < 80; y++)
        {
            for (var x = 0; x < 40; x++)
            {
                Assert.Equal(fromBytes[x, y], fromKit[x, y]);
            }
        }
    }

    /// <summary>Proves that disposing the wrapper leaves the caller's PdfKit document open and usable.</summary>
    [Fact]
    public void PdfDocument_OpenKit_Dispose_DoesNotDisposeTheCallersDocument()
    {
        // Arrange
        using var kit = Kit.PdfDocument.Open(TwoPagePdf());
        var document = PdfDocument.Open(kit);

        // Act
        document.Dispose();

        // Assert: the wrapper is disposed, the PdfKit document is not
        Assert.Throws<ObjectDisposedException>(() => document.GetPageInfo(0));
        Assert.Equal(2, kit.PageCount);
        Assert.NotNull(kit.Pages[0]);
        using var second = PdfDocument.Open(kit);
        using var surface = second.Render(0, 10, 5);
        Assert.Equal(10, surface.Width);
    }

    /// <summary>Proves that a PdfKit document that has been disposed is rejected with <see cref="ObjectDisposedException"/>.</summary>
    [Fact]
    public void PdfDocument_OpenKit_DisposedDocument_ThrowsObjectDisposedException()
    {
        // Arrange
        var kit = Kit.PdfDocument.Open(TwoPagePdf());
        kit.Dispose();

        // Act / Assert
        Assert.Throws<ObjectDisposedException>(() => PdfDocument.Open(kit));
    }

    /// <summary>Proves that one PdfKit document can be listed for images, decoded from and rendered, one after the other.</summary>
    [Fact]
    public void PdfDocument_OpenKit_SharedWithImageDecoder_BothWorkOnTheOneDocument()
    {
        // Arrange: a page that draws a 2 x 1 gray image over the whole page
        var pdf = PdfImageFixture.ImagePdf(PdfImageFixture.GrayImage(2, 1, [0, 255]));
        using var kit = Kit.PdfDocument.Open(pdf);

        // Act
        var decoded = PdfImageDecoder.Decode(kit, PdfImageFixture.ListImages(kit)[0], null, TestContext.Current.CancellationToken);
        using var document = PdfDocument.Open(kit);
        using var surface = document.Render(0, 100, 100);

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, decoded.Status);
        Assert.Equal(new Rgba32(0, 0, 0, 255), surface[10, 50]);
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[90, 50]);
    }
}
