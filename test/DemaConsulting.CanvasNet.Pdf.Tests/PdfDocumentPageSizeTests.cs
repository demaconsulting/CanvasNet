using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.ImageSources;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Tests of the output size of a rendered page: a page too large for the requested resolution is drawn smaller,
///     an explicit size outside the surface limits is rejected, and a page with an empty media box falls back to US
///     Letter. The pages are built in memory with no text, so the pixels do not depend on the fonts of the machine.
/// </summary>
public class PdfDocumentPageSizeTests
{
    /// <summary>The content of a page that is painted solid red over a US Letter area.</summary>
    private const string RedLetterContent = "1 0 0 rg 0 0 612 792 re f";

    /// <summary>
    ///     Builds a one-page PDF document.
    /// </summary>
    /// <param name="pageEntries">The extra entries of the page dictionary (for example its <c>/MediaBox</c>).</param>
    /// <param name="content">The content stream of the page.</param>
    /// <param name="pagesEntries">The extra entries of the <c>/Pages</c> node that is the parent of the page.</param>
    /// <param name="extraObjects">The bodies of further indirect objects, numbered from 5.</param>
    /// <returns>The bytes of the document.</returns>
    private static byte[] BuildPdf(string pageEntries, string content = "BT ET", string pagesEntries = "", params string[] extraObjects)
    {
        var bodies = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [3 0 R] /Count 1 {pagesEntries} >>",
            $"<< /Type /Page /Parent 2 0 R /Contents 4 0 R /Resources << >> {pageEntries} >>",
            $"<< /Length {content.Length} >>\nstream\n{content}\nendstream",
        };
        bodies.AddRange(extraObjects);

        var text = new StringBuilder("%PDF-1.7\n");
        for (var i = 0; i < bodies.Count; i++)
        {
            text.Append(i + 1).Append(" 0 obj\n").Append(bodies[i]).Append("\nendobj\n");
        }

        text.Append($"trailer\n<< /Root 1 0 R /Size {bodies.Count + 1} >>\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    /// <summary>
    ///     Opens a one-page PDF document built by <see cref="BuildPdf"/>; the document does not keep the stream.
    /// </summary>
    /// <param name="pageEntries">The extra entries of the page dictionary.</param>
    /// <param name="content">The content stream of the page.</param>
    /// <param name="pagesEntries">The extra entries of the parent <c>/Pages</c> node.</param>
    /// <param name="extraObjects">The bodies of further indirect objects, numbered from 5.</param>
    /// <returns>The opened document; the caller disposes it.</returns>
    private static PdfDocument OpenPdf(string pageEntries, string content = "BT ET", string pagesEntries = "", params string[] extraObjects)
    {
        using var stream = new MemoryStream(BuildPdf(pageEntries, content, pagesEntries, extraObjects));
        return PdfDocument.Open(stream);
    }

    /// <summary>
    ///     Test that a page wider than the surface limit at the requested resolution is drawn with its longer side at
    ///     exactly <see cref="Surface.MaxDimension"/> and the other side in proportion.
    /// </summary>
    [Fact]
    public void PdfDocument_RenderWithDpi_PageWiderThanMaxDimension_FitsLongerSideKeepingAspectRatio()
    {
        // Arrange: 4000 x 400 points is 8333 x 833 pixels at 150 dpi
        using var document = OpenPdf("/MediaBox [0 0 4000 400]");

        // Act
        using var surface = document.Render(0, 150f);

        // Assert
        Assert.Equal(Surface.MaxDimension, surface.Width);
        Assert.Equal((int)Math.Round(400d / 4000d * Surface.MaxDimension), surface.Height);
    }

    /// <summary>
    ///     Test that a page that is too large even at 72 dpi is drawn smaller to fit instead of failing, on whichever
    ///     side is longer.
    /// </summary>
    [Fact]
    public void PdfDocument_RenderWithDpi_PageTooLargeAtPointResolution_Fits()
    {
        // Arrange: 20000 x 1000 points is 20000 x 1000 pixels at 72 dpi
        using var document = OpenPdf("/MediaBox [0 0 20000 1000]");

        // Act
        using var surface = document.Render(0, 72f);

        // Assert
        Assert.Equal(Surface.MaxDimension, surface.Width);
        Assert.Equal((int)Math.Round(1000d / 20000d * Surface.MaxDimension), surface.Height);
    }

    /// <summary>
    ///     Test that a page that is far thinner than one pixel at the fitted scale keeps a short side of at least one
    ///     pixel.
    /// </summary>
    [Fact]
    public void PdfDocument_RenderWithDpi_PathologicallyThinPage_KeepsShortSideAtLeastOnePixel()
    {
        // Arrange: 40000 x 1 points shrinks to 8192 x 0.2 pixels
        using var document = OpenPdf("/MediaBox [0 0 40000 1]");

        // Act
        using var surface = document.Render(0, 72f);

        // Assert
        Assert.Equal(Surface.MaxDimension, surface.Width);
        Assert.Equal(1, surface.Height);
    }

    /// <summary>
    ///     Test that an explicit pixel size outside the surface limits is rejected by <c>Render</c> itself, naming the
    ///     argument and the limit.
    /// </summary>
    /// <param name="width">The requested width.</param>
    /// <param name="height">The requested height.</param>
    /// <param name="expectedParameter">The name of the argument that is out of range.</param>
    [Theory]
    [InlineData(Surface.MaxDimension + 1, 10, "width")]
    [InlineData(10, Surface.MaxDimension + 1, "height")]
    public void PdfDocument_Render_ExplicitSizeAboveMaxDimension_ThrowsArgumentOutOfRangeException(int width, int height, string expectedParameter)
    {
        // Arrange
        using var document = OpenPdf("/MediaBox [0 0 100 100]");

        // Act
        var exception = Assert.Throws<ArgumentOutOfRangeException>(() => document.Render(0, width, height));

        // Assert
        Assert.Equal(expectedParameter, exception.ParamName);
        Assert.Contains(Surface.MaxDimension.ToString(System.Globalization.CultureInfo.InvariantCulture), exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that a page whose media box and crop box are both empty is reported at the US Letter size, and that it
    ///     renders and draws its content over that area.
    /// </summary>
    [Fact]
    public void PdfDocument_GetPageInfo_EmptyMediaBox_ReportsUsLetterAndRendersContent()
    {
        // Arrange
        using var document = OpenPdf("/MediaBox [0 0 0 0] /CropBox [0 0 0 0]", RedLetterContent);

        // Act
        var info = document.GetPageInfo(0);
        using var surface = document.Render(0, 72f);

        // Assert
        Assert.Equal(new PdfPageInfo(612, 792, 0), info);
        Assert.Equal((612, 792), (surface.Width, surface.Height));
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[300, 400]);
    }

    /// <summary>
    ///     Test that a crop box which overlaps the US Letter substitute for an empty media box still applies, clipped to
    ///     the substitute.
    /// </summary>
    [Fact]
    public void PdfDocument_GetPageInfo_EmptyMediaBoxWithCropBox_ClipsCropBoxToUsLetter()
    {
        // Arrange: the crop box reaches beyond the right edge of the 612 x 792 substitute
        using var document = OpenPdf("/MediaBox [0 0 0 0] /CropBox [500 100 900 300]");

        // Act
        var info = document.GetPageInfo(0);

        // Assert
        Assert.Equal(new PdfPageInfo(112, 200, 0), info);
    }

    /// <summary>
    ///     Test that a media box that is not a rectangle of four numbers is reported at the US Letter size.
    /// </summary>
    [Fact]
    public void PdfDocument_GetPageInfo_InvalidMediaBox_ReportsUsLetter()
    {
        // Arrange
        using var document = OpenPdf("/MediaBox [0 0 100]");

        // Act
        var info = document.GetPageInfo(0);

        // Assert
        Assert.Equal(new PdfPageInfo(612, 792, 0), info);
    }

    /// <summary>
    ///     Test that the crop box a page inherits from its <c>/Pages</c> node is applied, clipped to the US Letter
    ///     substitute, when the page's own media box is empty.
    /// </summary>
    [Fact]
    public void PdfDocument_GetPageInfo_EmptyMediaBoxWithAncestorCropBox_UsesTheInheritedCropBox()
    {
        // Arrange
        using var document = OpenPdf("/MediaBox [0 0 0 0]", pagesEntries: "/CropBox [100 100 300 400]");

        // Act
        var info = document.GetPageInfo(0);

        // Assert
        Assert.Equal(new PdfPageInfo(200, 300, 0), info);
    }

    /// <summary>
    ///     Test that a crop box written as an indirect array is applied, clipped to the US Letter substitute, when the
    ///     page's own media box is empty.
    /// </summary>
    [Fact]
    public void PdfDocument_GetPageInfo_EmptyMediaBoxWithIndirectCropBox_UsesTheReferencedCropBox()
    {
        // Arrange: the crop box is object 5, and its last number is object 6
        using var document = OpenPdf("/MediaBox [0 0 0 0] /CropBox 5 0 R", "BT ET", string.Empty, "[100 100 300 6 0 R]", "400");

        // Act
        var info = document.GetPageInfo(0);

        // Assert
        Assert.Equal(new PdfPageInfo(200, 300, 0), info);
    }

    /// <summary>
    ///     Test that the media box of the page wins over an inherited one even when it is empty: the page is US Letter,
    ///     not the size its ancestor declares.
    /// </summary>
    [Fact]
    public void PdfDocument_GetPageInfo_EmptyMediaBoxWithAncestorMediaBox_ReportsUsLetter()
    {
        // Arrange
        using var document = OpenPdf("/MediaBox [0 0 0 0]", pagesEntries: "/MediaBox [0 0 200 100]");

        // Act
        var info = document.GetPageInfo(0);

        // Assert
        Assert.Equal(new PdfPageInfo(612, 792, 0), info);
    }

    /// <summary>
    ///     Test that a media box inherited from the <c>/Pages</c> node is used when the page declares none.
    /// </summary>
    [Fact]
    public void PdfDocument_GetPageInfo_InheritedMediaBox_IsUsedWhenThePageDeclaresNone()
    {
        // Arrange
        using var document = OpenPdf(string.Empty, pagesEntries: "/MediaBox [0 0 200 100]");

        // Act
        var info = document.GetPageInfo(0);

        // Assert
        Assert.Equal(new PdfPageInfo(200, 100, 0), info);
    }

    /// <summary>
    ///     Test that a page with a natural size at 96 dpi beyond the surface limit is drawn by the image source with
    ///     its aspect ratio kept, not clamped on each side separately.
    /// </summary>
    [Fact]
    public void PdfImageSource_Render_PageLargerThanMaxDimension_KeepsAspectRatio()
    {
        // Arrange: 20000 x 1000 points is 26667 x 1333 pixels at 96 dpi
        var request = new ImageSourceRequest
        {
            Href = "page.pdf",
            FileName = "page.pdf",
            Content = BuildPdf("/MediaBox [0 0 20000 1000]"),
            Budget = new ImageBudget(long.MaxValue),
        };

        // Act
        using var surface = new PdfImageSource().Render(request).Surface;

        // Assert
        Assert.Equal(Surface.MaxDimension, surface.Width);
        Assert.Equal((int)Math.Round(1000d / 20000d * Surface.MaxDimension), surface.Height);
    }

    /// <summary>
    ///     Test that a media box far beyond what a surface can show (found by fuzzing: a coordinate of 1e100 points
    ///     overflowed the base matrix to NaN) is replaced by US Letter, like an empty one, and the page renders.
    /// </summary>
    [Fact]
    public void PdfDocument_GetPageInfo_HugeMediaBox_ReportsUsLetterAndRendersContent()
    {
        // Arrange - a coordinate that is a finite number for PdfKit but not for single precision
        var huge = "1" + new string('7', 100);
        using var document = OpenPdf($"/MediaBox [0 0 100 {huge}]", RedLetterContent);

        // Act
        var info = document.GetPageInfo(0);
        using var surface = document.Render(0, 72f);

        // Assert
        Assert.Equal(new PdfPageInfo(612, 792, 0), info);
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[300, 400]);
    }

    /// <summary>
    ///     Test that a media box just inside the limit of one million points is kept, so the limit only drops boxes
    ///     that no surface could show anyway.
    /// </summary>
    [Fact]
    public void PdfDocument_GetPageInfo_MediaBoxAtTheLimit_IsKept()
    {
        // Arrange
        using var document = OpenPdf("/MediaBox [0 0 1000000 10]");

        // Act
        var info = document.GetPageInfo(0);

        // Assert
        Assert.Equal(new PdfPageInfo(1_000_000, 10, 0), info);
    }
}
