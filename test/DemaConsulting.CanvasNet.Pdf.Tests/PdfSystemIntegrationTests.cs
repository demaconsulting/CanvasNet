using System.Security.Cryptography;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.ImageSources;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     System-level integration tests for PDF page-info/blank-render support via the
///     CanvasNet.Pdf package. Each test proves one <c>CanvasNetPdf-*</c> top-level requirement
///     end-to-end through the public <see cref="PdfDocument"/> API, complementing (never
///     replacing) the unit-level <c>PdfDocument_*</c> coverage in
///     <see cref="PdfDocumentTests"/>, which exercises each feature's finer-grained behavioral
///     variations.
/// </summary>
public class PdfSystemIntegrationTests
{
    /// <summary>
    ///     Asserts every channel of <paramref name="actual"/> is within <paramref name="tolerance"/>
    ///     levels of <paramref name="expected"/>; enlarged images are smoothly resampled, so a
    ///     sample just off a source pixel's center differs from its exact value by a few levels.
    /// </summary>
    private static void AssertNear(Canvas.Rgba32 expected, Canvas.Rgba32 actual, int tolerance = 4)
    {
        Assert.True(Math.Abs(expected.R - actual.R) <= tolerance, $"R expected {expected.R} actual {actual.R}");
        Assert.True(Math.Abs(expected.G - actual.G) <= tolerance, $"G expected {expected.G} actual {actual.G}");
        Assert.True(Math.Abs(expected.B - actual.B) <= tolerance, $"B expected {expected.B} actual {actual.B}");
        Assert.True(Math.Abs(expected.A - actual.A) <= tolerance, $"A expected {expected.A} actual {actual.A}");
    }

    private static string FixturesPath => Path.Join(AppContext.BaseDirectory, "PdfFixtures");

    private static string Fixture(string name) => Path.Join(FixturesPath, name);

    /// <summary>
    ///     A fully transparent <see cref="PdfRenderOptions.BackgroundColor"/>, used by tests that
    ///     assert an unpainted region equals <see langword="default"/> to prove paint isolation
    ///     from neighboring drawing, reproducing the fully transparent background <c>Render</c>
    ///     always produced before <see cref="PdfRenderOptions"/> was introduced.
    /// </summary>
    private static readonly PdfRenderOptions Transparent = new() { BackgroundColor = new(0, 0, 0, 0) };

    /// <summary>
    ///     The path to the real "Open Sans" TrueType font, copied to the test output directory by
    ///     this project's <c>FontFixtures\**</c> content-link item (mirroring
    ///     <c>DemaConsulting.CanvasNet.Svg.Tests</c>'s own reuse of the same shared file - see
    ///     <c>DemaConsulting.CanvasNet.Tests\FontFixtures\README.md</c> for provenance/licensing).
    /// </summary>
    private static string FontPath => Path.Join(AppContext.BaseDirectory, "FontFixtures", "OpenSans-Regular.ttf");

    /// <summary>
    ///     Opens a multi-page fixture once, asserts <see cref="PdfDocument.PageCount"/>, then calls
    ///     <see cref="PdfDocument.GetPageInfo"/> for two different pages and
    ///     <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> for two different pages against the <em>same</em>
    ///     opened instance - demonstrating the "parse once, reused across calls" property that no
    ///     stateless design could express. This is also the shared platform-proof test referenced
    ///     by every <c>CanvasNetPdf-Platform-*</c> requirement.
    /// </summary>
    [Fact]
    [Trait("Category", "Platform")]
    public void CanvasNetPdf_SystemIntegration_PdfOpen_ReturnsExpectedPageCount()
    {
        // Arrange
        using var document = PdfDocument.Open(Fixture("multi-page-mixed-mediabox-rotate.pdf"));

        // Act
        var pageCount = document.PageCount;
        var firstInfo = document.GetPageInfo(0);
        var secondInfo = document.GetPageInfo(2);
        using var firstSurface = document.Render(0, 32, 32, Transparent);
        using var secondSurface = document.Render(2, 16, 16, Transparent);

        // Assert
        Assert.Equal(3, pageCount);
        Assert.Equal(200, firstInfo.Width);
        Assert.Equal(300, firstInfo.Height);
        Assert.Equal(150, secondInfo.Width);
        Assert.Equal(250, secondInfo.Height);
        Assert.Equal(32, firstSurface.Width);
        Assert.Equal(16, secondSurface.Width);
    }

    /// <summary>Proves a rotated page reports swapped display dimensions and its effective rotation.</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfGetPageInfo_ReportsRotatedDimensions()
    {
        // Arrange
        using var document = PdfDocument.Open(Fixture("multi-page-mixed-mediabox-rotate.pdf"));

        // Act
        var info = document.GetPageInfo(1);

        // Assert: raw /MediaBox [0 0 400 100] with /Rotate 90 swaps to a taller-than-wide display
        Assert.Equal(100, info.Width);
        Assert.Equal(400, info.Height);
        Assert.Equal(90, info.Rotation);
    }

    /// <summary>Proves <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> returns an opaque-white, correctly sized surface by default (Phase 1 renders no content).</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_ReturnsOpaqueWhiteSizedSurface()
    {
        // Arrange
        using var document = PdfDocument.Open(Fixture("classic-xref-single-page.pdf"));

        // Act
        using var surface = document.Render(0, 40, 20);

        // Assert
        Assert.Equal(40, surface.Width);
        Assert.Equal(20, surface.Height);
        Assert.Equal(new Canvas.Rgba32(255, 255, 255, 255), surface[0, 0]);
        Assert.Equal(new Canvas.Rgba32(255, 255, 255, 255), surface[39, 19]);
    }

    /// <summary>
    ///     Proves <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> rasterizes real path geometry end-to-end: a
    ///     hand-authored fixture containing a filled rectangle and a stroked vertical line,
    ///     asserting specific opaque-black/transparent pixels at specific coordinates (not merely
    ///     "the surface is not blank").
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_FilledRectangleAndStrokedLine_PaintsExpectedPixels()
    {
        // Arrange: MediaBox [0 0 100 100], /Contents = "10 10 40 40 re f\n2 w 60 10 m 60 90 l S"
        // (a filled 40x40 square at user (10,10)-(50,50), plus a 2-unit-wide stroked vertical
        // line at user x=60 from y=10 to y=90).
        using var document = PdfDocument.Open(Fixture("path-construction-rect-and-line.pdf"));

        // Act
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert: interior of the filled rectangle is opaque black; a point outside it is not.
        Assert.Equal(new Canvas.Rgba32(0, 0, 0, 255), surface[30, 70]);
        Assert.Equal(default, surface[5, 5]);

        // Assert: the stroked line is opaque black at its own x-position, but not a bit away.
        Assert.Equal(new Canvas.Rgba32(0, 0, 0, 255), surface[60, 50]);
        Assert.Equal(default, surface[70, 50]);
    }

    /// <summary>
    ///     Proves the base CTM correctly incorporates a page's effective <c>/Rotate</c>: a
    ///     hand-authored, 90-degree-rotated fixture's asymmetric filled rectangle lands at its
    ///     mathematically correct device-pixel position, not at the mirrored/opposite position a
    ///     270-degree-instead-of-90-degree rotation-sign bug would produce.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_RotatedPage_MapsGeometryToCorrectPixelPosition()
    {
        // Arrange: MediaBox [0 0 200 100], /Rotate 90, /Contents = "10 10 30 20 re f" (an
        // asymmetric rectangle near the raw MediaBox's bottom-left corner).
        using var document = PdfDocument.Open(Fixture("path-construction-rotated-page.pdf"));

        // Act: displayed size swaps to 100x200 under /Rotate 90 - render at that exact size.
        using var surface = document.Render(0, 100, 200, Transparent);

        // Assert: correctly rotated, the rectangle lands at device px in [10,30), py in [10,40).
        Assert.Equal(new Canvas.Rgba32(0, 0, 0, 255), surface[20, 25]);

        // Assert: a 270-instead-of-90 rotation-sign bug would instead place it near (80,175) -
        // proving this specific pixel is untouched rules out that regression.
        Assert.Equal(default, surface[80, 175]);
    }

    /// <summary>Proves a null stream is rejected before any parsing is attempted.</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfValidationNull_NullStreamThrowsArgumentNullException()
    {
        // Arrange, Act & Assert
        Assert.Throws<ArgumentNullException>(() => PdfDocument.Open((Stream)null!));
    }

    /// <summary>Proves an empty path is rejected before any file access is attempted.</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfValidationEmptyPath_EmptyPathThrowsArgumentException()
    {
        // Arrange, Act & Assert
        Assert.Throws<ArgumentException>(() => PdfDocument.Open(string.Empty));
    }

    /// <summary>Proves a page reports the size of its <c>/CropBox</c> (clipped to its <c>/MediaBox</c>), not its raw media box.</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfGetPageInfo_ReportsCropBoxSize()
    {
        // Arrange: a 200 x 200 media box cropped to 100 x 50; the document has no cross-reference table
        // (PdfKit repairs it), so the file is just its objects.
        const string pdf = "%PDF-1.7\n"
            + "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n"
            + "2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n"
            + "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /CropBox [50 50 150 100] >>\nendobj\n"
            + "trailer\n<< /Root 1 0 R /Size 4 >>\n%%EOF\n";
        using var document = PdfDocument.Open(new MemoryStream(System.Text.Encoding.ASCII.GetBytes(pdf)));

        // Act
        var info = document.GetPageInfo(0);

        // Assert
        Assert.Equal(100, info.Width);
        Assert.Equal(50, info.Height);
        Assert.Equal(0, info.Rotation);
    }

    /// <summary>
    ///     Proves a page whose crop box extends beyond its media box reports the crop box clipped to the media box,
    ///     not the raw crop box (PdfKit owns this clipping; CanvasNet.Pdf only reads the box it reports).
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfGetPageInfo_CropBoxBeyondMediaBox_ReportsClippedSize()
    {
        // Arrange: a 200 x 200 media box and a crop box [-50 20 300 300] that extends beyond it on three sides,
        // so the clipped crop box is [0 20 200 200]
        using var document = PdfDocument.Open(
            new MemoryStream(BuildPageEntriesPdf("/MediaBox [0 0 200 200] /CropBox [-50 20 300 300]", "BT ET")));

        // Act
        var info = document.GetPageInfo(0);

        // Assert: 200 x 180, not the raw 350 x 280
        Assert.Equal(new PdfPageInfo(200, 180, 0), info);
    }

    /// <summary>Proves rendering shows only the crop box region of the page, stretched to the requested surface.</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_CropBox_ShowsOnlyTheCropBoxRegion()
    {
        // Arrange: a 200 x 200 media box cropped to [50 50 150 150]; a red square in the lower-left quarter of the crop
        // box and a blue square entirely outside it
        using var document = PdfDocument.Open(new MemoryStream(BuildPageEntriesPdf(
            "/MediaBox [0 0 200 200] /CropBox [50 50 150 150]",
            "1 0 0 rg 50 50 50 50 re f 0 0 1 rg 0 0 40 40 re f")));

        // Act
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert: only the red quarter is painted
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[25, 75]);
        Assert.Equal(default, surface[75, 25]);
        Assert.Equal(default, surface[75, 75]);
    }

    /// <summary>Proves rendering at a resolution sizes the surface from the page's point size at 72 points per inch.</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_Dpi_SizesSurfaceFromThePageSize()
    {
        // Arrange: a 100 x 50 point page
        using var document = PdfDocument.Open(new MemoryStream(BuildPageEntriesPdf("/MediaBox [0 0 100 50]", "BT ET")));

        // Act
        using var surface = document.Render(0, 144f);

        // Assert: 144 dpi is twice 72, with the aspect ratio kept; a resolution that is not positive is rejected
        Assert.Equal((200, 100), (surface.Width, surface.Height));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.Render(0, 0f));
    }

    /// <summary>Proves every cross-reference form (and a document with none) opens and reports its page size.</summary>
    /// <param name="fixture">The fixture file name.</param>
    /// <param name="width">The expected page width.</param>
    /// <param name="height">The expected page height.</param>
    [Theory]
    [InlineData("classic-xref-single-page.pdf", 200, 300)]
    [InlineData("xref-stream-single-page.pdf", 200, 300)]
    [InlineData("object-stream.pdf", 220, 320)]
    [InlineData("hybrid-xref.pdf", 250, 350)]
    [InlineData("malformed-startxref.pdf", 180, 260)]
    public void CanvasNetPdf_SystemIntegration_PdfOpen_EveryCrossReferenceForm_OpensAndReportsThePageSize(string fixture, int width, int height)
    {
        // Arrange & Act
        using var document = PdfDocument.Open(Fixture(fixture));

        // Assert
        Assert.Equal(1, document.PageCount);
        var info = document.GetPageInfo(0);
        Assert.Equal((width, height), (info.Width, info.Height));
    }

    /// <summary>Proves the stream and path overloads open the same document and a caller's stream stays open.</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfOpen_StreamAndPath_OpenTheSameDocumentAndLeaveTheStreamOpen()
    {
        // Arrange
        var path = Fixture("multi-page-mixed-mediabox-rotate.pdf");
        using var stream = new MemoryStream(File.ReadAllBytes(path));

        // Act
        var fromStream = PdfDocument.Open(stream);
        var fromPath = PdfDocument.Open(path);

        // Assert: the same pages, and the caller's stream is neither closed by Open nor by disposing the document
        Assert.Equal(fromPath.PageCount, fromStream.PageCount);
        for (var page = 0; page < fromPath.PageCount; page++)
        {
            Assert.Equal(fromPath.GetPageInfo(page), fromStream.GetPageInfo(page));
        }

        Assert.True(stream.CanRead);
        fromStream.Dispose();
        fromPath.Dispose();
        Assert.True(stream.CanRead);
    }

    /// <summary>Proves a page whose <c>/Contents</c> is an array of streams renders as one content stream.</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_ContentsArray_ConcatenatesStreamsIntoOneContent()
    {
        // Arrange: stream 4 holds "10 10 40" and stream 5 holds "40 re f", so only a space-separated concatenation
        // reconstructs "10 10 40 40 re f" (a filled 40 x 40 square)
        using var document = PdfDocument.Open(Fixture("contents-array-two-streams.pdf"));

        // Act
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert
        Assert.Equal(new Canvas.Rgba32(0, 0, 0, 255), surface[30, 70]);
        Assert.Equal(default, surface[90, 90]);
    }

    /// <summary>
    ///     Proves defects that are not on the fail-closed list are tolerated: an undefined font, an undefined XObject and an
    ///     unknown operator are skipped and the rest of the page is still painted.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfLenient_UndefinedResourcesAndUnknownOperators_StillPaintTheRest()
    {
        // Arrange: text in a font that is not declared, a Do of an XObject that is not declared, an unknown operator and
        // an unbalanced Q, followed by a red square
        using var document = PdfDocument.Open(new MemoryStream(BuildPageEntriesPdf(
            "/MediaBox [0 0 100 100]",
            "BT /NoSuchFont 12 Tf (x) Tj ET /NoSuchXObject Do 1 2 3 frobnicate Q 1 0 0 rg 10 10 40 40 re f")));

        // Act
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert: nothing threw, the defects were recorded, and the square after them is painted
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[30, 70]);
        Assert.NotEmpty(document.ContentIssues);
    }

    /// <summary>
    ///     Proves each condition on the fail-closed list throws its documented exception: data that cannot be opened, a
    ///     document with no usable page, a page that does not exist, an exhausted resource limit, and a missing and a wrong
    ///     password.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfFailClosed_ListedConditionsThrowTheDocumentedExceptions()
    {
        // Data that cannot be opened at all
        Assert.Throws<InvalidDataException>(() => PdfDocument.Open(new MemoryStream("this is not a PDF document"u8.ToArray())));

        // A document with no usable page
        const string noPages = "%PDF-1.7\n"
            + "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n"
            + "2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n"
            + "trailer\n<< /Root 1 0 R /Size 3 >>\n%%EOF\n";
        Assert.Throws<InvalidDataException>(
            () => PdfDocument.Open(new MemoryStream(System.Text.Encoding.ASCII.GetBytes(noPages))));

        // A page that does not exist
        using (var document = PdfDocument.Open(Fixture("classic-xref-single-page.pdf")))
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => document.GetPageInfo(7));
            Assert.Throws<ArgumentOutOfRangeException>(() => document.Render(7, 10, 10));
        }

        // An exhausted resource limit: graphics states nested far beyond the supported depth
        using (var document = PdfDocument.Open(new MemoryStream(BuildPageEntriesPdf(
            "/MediaBox [0 0 100 100]",
            string.Concat(Enumerable.Repeat("q ", 400))))))
        {
            Assert.Throws<InvalidDataException>(() => document.Render(0, 50, 50));
        }

        // A missing and a wrong password, each with its own feature
        var encrypted = BuildRc4PdfRequiringPassword("secret");
        var missing = Assert.Throws<UnsupportedImageFeatureException>(() => PdfDocument.Open(new MemoryStream(encrypted)));
        Assert.Equal("pdf-encrypted-password-required", missing.Feature);
        var wrong = Assert.Throws<UnsupportedImageFeatureException>(() => PdfDocument.Open(new MemoryStream(encrypted), "wrong"));
        Assert.Equal("pdf-encrypted-incorrect-password", wrong.Feature);
    }

    /// <summary>
    ///     Proves a PDF page with objects the library cannot read (an image with an unsupported bit depth and a shading of
    ///     an unsupported type) still renders through the public API: the unreadable objects are left out and every other
    ///     object of the page is drawn, instead of the page failing.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_UnreadableObjects_AreSkippedAndTheRestOfThePageIsDrawn()
    {
        // Arrange: a red square, an unreadable image, a blue square, an unreadable shading and a green square; object
        // 5 is an image with a 3-bit component (unsupported) and object 6 a shading of type 8 (unsupported)
        var image = "<< /Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 3 /Length 4 >>\nstream\nabcd\nendstream"u8.ToArray();
        var shading = "<< /ShadingType 8 >>"u8.ToArray();
        var bytes = BuildSyntheticPatternPdf(
            "1 0 0 rg 0 0 20 20 re f q 20 0 0 20 30 0 cm /Im0 Do Q 0 0 1 rg 60 0 20 20 re f /Sh1 sh 0 1 0 rg 0 70 20 20 re f",
            "/XObject << /Im0 5 0 R >> /Shading << /Sh1 6 0 R >>",
            [image, shading]);

        // Act
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        using var surface = document.Render(0, 100, 100, new PdfRenderOptions { BackgroundColor = new Canvas.Rgba32(0, 0, 0, 0) });

        // Assert: the three squares are painted (pixel y = 100 - point y); the image's area and the rest of the page,
        // where the shading would have painted, are untouched
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[10, 90]);
        Assert.Equal(new Canvas.Rgba32(0, 0, 255, 255), surface[70, 90]);
        Assert.Equal(new Canvas.Rgba32(0, 255, 0, 255), surface[10, 20]);
        Assert.Equal(default, surface[40, 90]);
        Assert.Equal(default, surface[50, 50]);
    }

    /// <summary>
    ///     Proves the PDF image source reports each object the PDF library could not read as a note of the page it
    ///     drew, with the feature code for an unsupported feature, and still returns the drawn page.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfImageSource_Render_UnreadableObject_ReportsANoteAndDrawsThePage()
    {
        // Arrange: a one-page document whose bottom-right quarter is an image with an unsupported bit depth
        var image = "<< /Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 3 /Length 4 >>\nstream\nabcd\nendstream"u8.ToArray();
        var bytes = BuildSyntheticPatternPdf(
            "1 0 0 rg 0 50 50 50 re f q 50 0 0 50 50 0 cm /Im0 Do Q",
            "/XObject << /Im0 5 0 R >>",
            [image]);
        var request = new ImageSourceRequest
        {
            Href = "page.pdf",
            FileName = "page.pdf",
            Content = bytes,
            Budget = new ImageBudget(long.MaxValue),
        };

        // Act
        var result = new PdfImageSource().Render(request);
        using var surface = result.Surface;

        // Assert: 100 points are 133 pixels at 96 dpi; the red quarter is drawn, the unreadable image's quarter is not
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[30, 30]);
        Assert.Equal(0, surface[100, 100].A);
        var note = Assert.Single(result.Diagnostics);
        Assert.Equal(ImageDiagnosticSeverity.Unsupported, note.Severity);
        Assert.Equal("pdf-image-bitdepth-3", note.Code);
        Assert.Equal(1, note.Page);
    }

    /// <summary>Proves the PDF image source draws a page fitted inside the size its placement asks for.</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfImageSource_Render_FitsPageInsideTheRequestedBox()
    {
        // Arrange: a 100 x 100 point page (128 x 128 pixels at 96 dpi) with a black square, placed in a 50 x 25 box
        var request = new ImageSourceRequest
        {
            Href = "page.pdf",
            FileName = "page.pdf",
            Content = File.ReadAllBytes(Fixture("path-construction-rect-and-line.pdf")),
            PixelWidth = 50,
            PixelHeight = 25,
            Budget = new ImageBudget(long.MaxValue),
        };

        // Act
        using var surface = new PdfImageSource().Render(request).Surface;

        // Assert: the square page fits the box as 25 x 25 without distortion, with its square drawn on a transparent page
        Assert.Equal((25, 25), (surface.Width, surface.Height));
        Assert.Equal(new Canvas.Rgba32(0, 0, 0, 255), surface[7, 17]);
        Assert.Equal(0, surface[22, 2].A);
    }

    /// <summary>
    ///     Proves the PDF image decoder delivers each image PdfKit lists on a page as a file or a stable reason, never
    ///     throwing for content: a plain image and an inline image decode to PNG, a faithful JPEG passes through, and a
    ///     JBIG2 image decodes to PNG as well.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfImageDecoder_Decode_ImagesOfAPage_DeliverFilesOrReasons()
    {
        // Arrange: four images on one page: gray (5), JPEG (6), JBIG2 (7) and an inline RGB image
        var jpeg = PdfImageFixture.SolidJpeg(8, 8, new Canvas.Rgba32(10, 200, 30, 255));
        var jbig2 = Jbig2Harness.Stream(Jbig2Harness.Picture(8, 8), 8, 8);
        var content = "q 10 0 0 10 0 0 cm /Gray Do Q q 10 0 0 10 10 0 cm /Jpeg Do Q q 10 0 0 10 20 0 cm /Jbig Do Q "
            + "q 10 0 0 10 30 0 cm BI /W 1 /H 1 /CS /RGB /BPC 8 /F /AHx ID\nFF8000>\nEI Q";
        var bytes = PdfImageFixture.Pdf(
            content,
            "<< /XObject << /Gray 5 0 R /Jpeg 6 0 R /Jbig 7 0 R >> >>",
            PdfImageFixture.GrayImage(2, 1, [0, 255]),
            PdfImageFixture.Image("/Width 8 /Height 8 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode", jpeg),
            PdfImageFixture.Image("/Width 8 /Height 8 /ColorSpace /DeviceGray /BitsPerComponent 1 /Filter /JBIG2Decode", jbig2));

        // Act
        using var document = DemaConsulting.PdfKit.PdfDocument.Open(bytes);
        var results = PdfImageFixture.ListImages(document)
            .Select(image => PdfImageDecoder.Decode(document, image, null, TestContext.Current.CancellationToken))
            .ToArray();

        // Assert
        Assert.Equal(4, results.Length);
        Assert.Equal(PdfImageDecodeStatus.Decoded, results[0].Status);
        Assert.Equal((2, 1), (results[0].Width, results[0].Height));
        Assert.Equal(PdfImageDecodeStatus.Passthrough, results[1].Status);
        Assert.Equal(jpeg, results[1].Data);
        Assert.Equal(PdfImageDecodeStatus.Decoded, results[2].Status);
        Assert.Equal((8, 8), (results[2].Width, results[2].Height));
        Assert.Equal(PdfImageDecodeStatus.Decoded, results[3].Status);
        using var inline = PngCodec.Load(new MemoryStream(results[3].Data!));
        Assert.Equal(new Canvas.Rgba32(255, 128, 0, 255), inline[0, 0]);
    }

    /// <summary>
    ///     Proves a PDF can be opened from a PdfKit document the caller already holds: the pages are the document's pages
    ///     (zero-based), the render matches the one from the document's bytes, and disposing the wrapper leaves the
    ///     caller's document open.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfOpen_FromOpenPdfKitDocument_RendersAndLeavesItOpen()
    {
        // Arrange: a page with a red square, opened once by PdfKit
        var bytes = PdfImageFixture.Pdf("1 0 0 rg 0 0 50 50 re f", "<< >>");
        using var kit = DemaConsulting.PdfKit.PdfDocument.Open(bytes);

        // Act
        Canvas.Rgba32 fromKit;
        using (var document = PdfDocument.Open(kit))
        {
            Assert.Equal(kit.PageCount, document.PageCount);
            using var surface = document.Render(0, 100, 100);
            fromKit = surface[10, 90];
        }

        // Assert: the red square is bottom left; the caller's document is still open after the wrapper is disposed
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), fromKit);
        Assert.Equal(1, kit.PageCount);
    }

    /// <summary>
    ///     Builds a one-page document (no cross-reference table: PdfKit repairs it) whose page dictionary carries
    ///     <paramref name="pageEntries"/> and whose content is <paramref name="content"/>.
    /// </summary>
    /// <param name="pageEntries">The extra page dictionary entries.</param>
    /// <param name="content">The page's content stream.</param>
    /// <returns>The bytes of the document.</returns>
    private static byte[] BuildPageEntriesPdf(string pageEntries, string content)
    {
        var bodies = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R /Contents 4 0 R {pageEntries} >>",
            $"<< /Length {content.Length} >>\nstream\n{content}\nendstream",
        };

        var text = new System.Text.StringBuilder("%PDF-1.7\n");
        for (var i = 0; i < bodies.Length; i++)
        {
            text.Append(i + 1).Append(" 0 obj\n").Append(bodies[i]).Append("\nendobj\n");
        }

        text.Append("trailer\n<< /Root 1 0 R /Size 5 >>\n%%EOF\n");
        return System.Text.Encoding.ASCII.GetBytes(text.ToString());
    }

    /// <summary>Builds an RC4 128-bit encrypted document whose user password is <paramref name="userPassword"/>.</summary>
    /// <param name="userPassword">The user password the document requires.</param>
    /// <returns>The bytes of the document.</returns>
    private static byte[] BuildRc4PdfRequiringPassword(string userPassword)
    {
        const int keyLengthBytes = 16;
        const int revision = 3;
        const int permissions = -3904;
        byte[] idBytes = [.. Enumerable.Range(0, 16).Select(i => (byte)(0x10 + i))];

        var paddedUserPassword = EncodeAndPadRc4Password(userPassword);
        var oBytes = ComputeOwnerEntryRc4Algorithm3(keyLengthBytes, revision, EncodeAndPadRc4Password("owner-secret"), paddedUserPassword);
        var fileKey = ComputeFileKeyRc4Algorithm2(paddedUserPassword, oBytes, permissions, idBytes, keyLengthBytes, revision);
        var uBytes = ComputeUserEntryRc4Algorithm45(fileKey, idBytes);
        var encryptedContent = Rc4(ComputeObjectKeyRc4Algorithm1(fileKey, 4, 0), "10 10 40 40 re f"u8.ToArray());

        var encryptDictBody =
            $"<< /Filter /Standard /V 2 /R {revision} /Length 128 /O <{Convert.ToHexString(oBytes)}> /U <{Convert.ToHexString(uBytes)}> /P {permissions} >>";
        return BuildEncryptedPdf(encryptDictBody, idBytes, encryptedContent);
    }

    /// <summary>Proves an AES-256 document whose user password is empty opens for both an omitted and an empty password.</summary>
    /// <param name="password">The password supplied to <see cref="PdfDocument.Open(string, string?)"/>.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void CanvasNetPdf_SystemIntegration_PdfOpen_EncryptedEmptyUserPassword_OpensWithNullAndEmptyPassword(string? password)
    {
        // Arrange, Act
        using var document = PdfDocument.Open(Fixture("encrypted-aes256-r6-empty-user-password.pdf"), password);
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert: the content stream decrypted and painted the fixture's blue rectangle
        Assert.Equal(new Canvas.Rgba32(0, 0, 255, 255), surface[50, 50]);
    }

    /// <summary>
    ///     Proves a well-formed document/xref/page-tree whose <c>/Contents</c> stream is itself
    ///     malformed (a <c>re</c> operator given only 2 of its 4 required operands) is
    ///     tolerated end-to-end through <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/>: PdfKit
    ///     ignores the operator and reports an issue, so the page renders, with nothing painted.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfLenientContent_MalformedContentStreamIsTolerated()
    {
        // Arrange
        using var document = PdfDocument.Open(Fixture("malformed-content-stream.pdf"));

        // Act
        using var surface = document.Render(0, 100, 100);

        // Assert
        Assert.Equal(100, surface.Width);
        Assert.Contains(document.ContentIssues, issue => issue.Kind == DemaConsulting.PdfKit.PdfContentIssueKind.OperandMismatch);
    }

    /// <summary>Proves an out-of-range page index is rejected by <see cref="PdfDocument.GetPageInfo"/>.</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfGetPageInfoValidation_OutOfRangePageIndexThrowsArgumentOutOfRangeException()
    {
        // Arrange
        using var document = PdfDocument.Open(Fixture("classic-xref-single-page.pdf"));

        // Act & Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => document.GetPageInfo(1));
    }

    /// <summary>Proves every other public member throws once the document has been disposed.</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfDispose_ObjectDisposedExceptionAfterDispose()
    {
        // Arrange
        var document = PdfDocument.Open(Fixture("classic-xref-single-page.pdf"));

        // Act
        document.Dispose();
        document.Dispose(); // idempotent - must not throw

        // Assert
        Assert.Throws<ObjectDisposedException>(() => document.PageCount);
        Assert.Throws<ObjectDisposedException>(() => document.GetPageInfo(0));
        Assert.Throws<ObjectDisposedException>(() => document.Render(0, 10, 10));
    }

    /// <summary>Proves a document encrypted with a non-<c>/Standard</c> security handler is rejected rather than silently mis-parsed.</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfEncryptDetection_EncryptedTrailerThrowsUnsupportedImageFeatureException()
    {
        // Arrange, Act & Assert
        var exception = Assert.Throws<UnsupportedImageFeatureException>(
            () => PdfDocument.Open(Fixture("encrypted-trailer.pdf")));
        Assert.Equal("pdf-unsupported", exception.Feature);
    }

    /// <summary>
    ///     Proves <see cref="PdfDocument.Open(Stream, string?)"/> genuinely decrypts and renders an
    ///     RC4 128-bit (<c>/V 2</c>/<c>/R 3</c>) encrypted document end-to-end when the correct,
    ///     non-empty, real user password is supplied: a synthetic, in-memory encrypted PDF (no
    ///     binary fixture) whose <c>/Contents</c> stream is RC4-encrypted with a file key derived
    ///     from a real (not empty) user password, proving the painted rectangle's device pixel is
    ///     actually opaque black (i.e. the content stream was genuinely decrypted to its real
    ///     plaintext operators and rendered, not merely that <c>Open</c> fails to throw).
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfOpen_EncryptedRc4_CorrectUserPassword_DecryptsAndRendersExpectedPixels()
    {
        // Arrange: RC4 128-bit, correct real (non-empty) user password "test".
        const int keyLengthBytes = 16;
        const int revision = 3;
        const int permissions = -3904;
        const string userPassword = "test";
        const string plaintextContent = "10 10 40 40 re f";
        byte[] idBytes = [.. Enumerable.Range(0, 16).Select(i => (byte)(0x10 + i))];

        var paddedUserPassword = EncodeAndPadRc4Password(userPassword);
        var oBytes = ComputeOwnerEntryRc4Algorithm3(keyLengthBytes, revision, PasswordPadding, paddedUserPassword);
        var fileKey = ComputeFileKeyRc4Algorithm2(paddedUserPassword, oBytes, permissions, idBytes, keyLengthBytes, revision);
        var uBytes = ComputeUserEntryRc4Algorithm45(fileKey, idBytes);

        var objectKey = ComputeObjectKeyRc4Algorithm1(fileKey, 4, 0);
        var encryptedContent = Rc4(objectKey, System.Text.Encoding.ASCII.GetBytes(plaintextContent));

        var encryptDictBody =
            $"<< /Filter /Standard /V 2 /R {revision} /Length 128 /O <{Convert.ToHexString(oBytes)}> /U <{Convert.ToHexString(uBytes)}> /P {permissions} >>";
        var pdfBytes = BuildEncryptedPdf(encryptDictBody, idBytes, encryptedContent);

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream, userPassword);
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert: the rectangle's device footprint is painted; outside it is left blank.
        Assert.Equal(new Canvas.Rgba32(0, 0, 0, 255), surface[30, 70]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Proves <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> paints real device color end-to-end (Phase 3):
    ///     a hand-authored fixture using <c>rg</c> to fill a rectangle red, asserting a specific
    ///     interior pixel is opaque red and an exterior pixel remains transparent.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_ColoredRectangleFill_PaintsExpectedRgbPixels()
    {
        // Arrange: MediaBox [0 0 100 100], /Contents = "1 0 0 rg 10 10 80 80 re f" (an
        // 80x80 rectangle filled opaque red).
        using var document = PdfDocument.Open(Fixture("color-rgb-rectangle-fill.pdf"));

        // Act
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert: interior of the filled rectangle is opaque red; a point outside it is not.
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[50, 50]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Proves <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> decodes and composites an image XObject
    ///     end-to-end (Phase 3): a hand-authored fixture placing a 2x2 <c>DeviceRGB</c>
    ///     <c>FlateDecode</c> image via <c>cm</c>/<c>Do</c>, asserting specific composited pixel
    ///     colors matching the fixture's known source pixels, and a pixel outside the placed
    ///     image's device-space footprint remains transparent.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_ImageXObjectPlacement_CompositesExpectedPixels()
    {
        // Arrange: MediaBox [0 0 100 100], /Contents = "60 0 0 60 10 10 cm /Im0 Do" places a 2x2
        // image (top-left red, top-right green, bottom-left blue, bottom-right yellow) into the
        // device-space footprint x in [10,70], y in [30,90] (PDF user y=30..90 flips to that same
        // device y range for this identity-rotation, full-page-sized MediaBox).
        using var document = PdfDocument.Open(Fixture("image-xobject-devicergb-flate.pdf"));

        // Act
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert: the four source quadrants land in their mathematically correct device pixels.
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[25, 40]);
        AssertNear(new Canvas.Rgba32(0, 255, 0, 255), surface[55, 40]);
        AssertNear(new Canvas.Rgba32(0, 0, 255, 255), surface[25, 75]);
        AssertNear(new Canvas.Rgba32(255, 255, 0, 255), surface[55, 75]);

        // Assert: a pixel outside the placed image's device-space footprint remains transparent.
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Proves <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> executes a <c>/Subtype /Form</c> XObject
    ///     placed via the <c>Do</c> operator end-to-end: a synthetic, in-memory single-page PDF
    ///     (no binary fixture) whose page content stream invokes <c>/Fm0 Do</c>, where <c>/Fm0</c>
    ///     is a genuine Form XObject (<c>/Type /XObject /Subtype /Form</c>) with its own nested
    ///     content stream filling a rectangle, proving the Form's nested content is actually
    ///     painted at the correct device pixels (not merely that <c>Do</c> fails to throw).
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_FormXObject_PaintsNestedContentStream()
    {
        // Arrange: the Form's own content stream fills a centered rectangle.
        const string formContent = "10 10 80 80 re f";
        var formStreamBytes = System.Text.Encoding.ASCII.GetBytes(formContent);
        var formStreamBody = System.Text.Encoding.ASCII.GetBytes(
            $"<< /Type /XObject /Subtype /Form /BBox [0 0 100 100] /Length {formStreamBytes.Length} >>\nstream\n{formContent}\nendstream");

        var bytes = BuildSyntheticPatternPdf(
            "/Fm0 Do",
            "/XObject << /Fm0 5 0 R >>",
            [formStreamBody]);

        // Act
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert: the rectangle's device footprint is painted; outside it is left blank.
        Assert.Equal(new Canvas.Rgba32(0, 0, 0, 255), surface[50, 50]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Proves <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> renders a transparency
    ///     group end-to-end: a Form XObject with <c>/Group &lt;&lt; /S /Transparency &gt;&gt;</c> holding two
    ///     overlapping opaque red squares, drawn at half constant opacity, composites as one object, so its
    ///     overlap is as light as the rest of the group instead of darker.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_TransparencyGroup_CompositesAsOneObject()
    {
        // Arrange: a group of two overlapping red squares (PDF 10..50 and 30..70), drawn with /ca 0.5.
        const string formContent = "1 0 0 rg 10 10 40 40 re f 30 30 40 40 re f";
        var formStreamBody = System.Text.Encoding.ASCII.GetBytes(
            "<< /Type /XObject /Subtype /Form /BBox [0 0 100 100] /Group << /S /Transparency /I true >> " +
            $"/Length {formContent.Length} >>\nstream\n{formContent}\nendstream");
        var bytes = BuildSyntheticPatternPdf(
            "/Half gs /Fm0 Do",
            "/ExtGState << /Half << /ca 0.5 >> >> /XObject << /Fm0 5 0 R >>",
            [formStreamBody]);

        // Act
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        using var surface = document.Render(0, 100, 100);

        // Assert: half-opacity red over white, uniformly (no darker overlap); white outside the group.
        AssertNear(new Canvas.Rgba32(255, 128, 128, 255), surface[20, 80]);
        AssertNear(new Canvas.Rgba32(255, 128, 128, 255), surface[40, 60]);
        AssertNear(new Canvas.Rgba32(255, 255, 255, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> honors an ExtGState
    ///     <c>/SMask</c> luminosity soft mask end-to-end: a red fill painted under a mask whose group is white on
    ///     the left half and black on the right half shows only on the left, and a fill after the <c>Q</c> that
    ///     restores the state is unmasked.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_SoftMask_LimitsPaintToMaskedArea()
    {
        // Arrange: the mask group (object 5) is white for PDF x 0..50 and black for 50..100.
        const string maskContent = "1 g 0 0 50 100 re f 0 g 50 0 50 100 re f";
        var maskBody = System.Text.Encoding.ASCII.GetBytes(
            "<< /Type /XObject /Subtype /Form /BBox [0 0 100 100] /Group << /S /Transparency /CS /DeviceGray >> " +
            $"/Length {maskContent.Length} >>\nstream\n{maskContent}\nendstream");
        var bytes = BuildSyntheticPatternPdf(
            "q /Mask gs 1 0 0 rg 0 50 100 50 re f Q 1 0 0 rg 0 0 100 50 re f",
            "/ExtGState << /Mask << /SMask << /Type /Mask /S /Luminosity /G 5 0 R >> >> >>",
            [maskBody]);

        // Act
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        using var surface = document.Render(0, 100, 100);

        // Assert: the masked upper fill shows on the left only; the unmasked lower fill (after Q) shows on both sides.
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[25, 25]);
        AssertNear(new Canvas.Rgba32(255, 255, 255, 255), surface[75, 25]);
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[25, 75]);
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[75, 75]);
    }

    /// <summary>
    ///     Proves <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> honors an <c>ExtGState</c>
    ///     (<c>gs</c>) end-to-end: a synthetic single-page PDF fills a red square at half constant
    ///     opacity over the opaque white page background and a second square in the Multiply blend
    ///     mode over a cyan one, proving the opacity and blend mode reach the painted pixels.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_ExtGStateOpacityAndBlendMode_PaintsExpectedPixels()
    {
        // Arrange: left half-opacity red square; right Multiply yellow over cyan (green).
        var bytes = BuildSyntheticPatternPdf(
            "q /Half gs 1 0 0 rg 5 5 30 30 re f Q 0 1 1 rg 55 55 40 40 re f /Mul gs 1 1 0 rg 60 60 30 30 re f",
            "/ExtGState << /Half << /ca 0.5 >> /Mul << /BM /Multiply >> >>",
            []);

        // Act
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        using var surface = document.Render(0, 100, 100);

        // Assert: red at half opacity over white; multiply of yellow and cyan.
        AssertNear(new Canvas.Rgba32(255, 128, 128, 255), surface[20, 80]);
        AssertNear(new Canvas.Rgba32(0, 255, 0, 255), surface[75, 25]);
    }

    /// <summary>
    ///     Proves <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> honors the ExtGState
    ///     stroke opacity <c>/CA</c> end-to-end: a blue stroke at half stroke opacity over the white page
    ///     reads half-mixed, while a fill painted under the same state with <c>/ca</c> left at its default
    ///     stays opaque.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_ExtGStateStrokeOpacity_PaintsExpectedPixels()
    {
        // Arrange: a half-stroke-opacity blue line and an opaque red square
        var bytes = BuildSyntheticPatternPdf(
            "/Half gs 0 0 1 RG 20 w 0 80 m 100 80 l S 1 0 0 rg 30 10 40 40 re f",
            "/ExtGState << /Half << /CA 0.5 >> >>",
            []);

        // Act
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        using var surface = document.Render(0, 100, 100);

        // Assert: the stroke is blended with the white page; the fill is unaffected
        AssertNear(new Canvas.Rgba32(128, 128, 255, 255), surface[50, 20]);
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[50, 70]);
    }

    /// <summary>
    ///     Proves <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> honors the ExtGState
    ///     line parameters end-to-end: a line stroked after a <c>gs</c> that sets <c>/LW</c>, <c>/LC</c>
    ///     and <c>/D</c> is as wide as declared and dashed as declared.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_ExtGStateLineParameters_PaintsExpectedPixels()
    {
        // Arrange: a 20-wide line dashed 20 on, 20 off with butt caps
        var bytes = BuildSyntheticPatternPdf(
            "/Dash gs 0 50 m 100 50 l S",
            "/ExtGState << /Dash << /LW 20 /LC 0 /D [[20 20] 0] >> >>",
            []);

        // Act
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        using var surface = document.Render(0, 100, 100);

        // Assert: the first dash is painted 8 rows from the centerline, the first gap is white
        AssertNear(new Canvas.Rgba32(0, 0, 0, 255), surface[10, 58]);
        AssertNear(new Canvas.Rgba32(255, 255, 255, 255), surface[30, 50]);
        AssertNear(new Canvas.Rgba32(255, 255, 255, 255), surface[10, 70]);
    }

    /// <summary>
    ///     Proves <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> decodes an <c>LZWDecode</c>-compressed page
    ///     content stream end-to-end (Phase 7): a hand-authored fixture whose <c>/Contents</c>
    ///     stream is the PDF-variant-LZW-compressed bytes of <c>"1 0 0 rg 10 10 80 80 re f"</c>
    ///     (an 80x80 rectangle filled opaque red), proving the decoded operator text is parsed
    ///     and rendered exactly like an uncompressed content stream would be.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_LzwDecodeContentStream_PaintsExpectedPixels()
    {
        // Arrange
        using var document = PdfDocument.Open(Fixture("content-stream-lzw.pdf"));

        // Act
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert: interior of the filled rectangle is opaque red; a point outside it is not.
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[50, 50]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Proves <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> decodes an <c>ASCII85Decode</c>-armored page
    ///     content stream end-to-end (Phase 7): a hand-authored fixture whose <c>/Contents</c>
    ///     stream is the base-85 encoding (terminated by <c>~&gt;</c>) of the same
    ///     <c>"1 0 0 rg 10 10 80 80 re f"</c> content-stream text.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_Ascii85DecodeContentStream_PaintsExpectedPixels()
    {
        // Arrange
        using var document = PdfDocument.Open(Fixture("content-stream-ascii85.pdf"));

        // Act
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert: interior of the filled rectangle is opaque red; a point outside it is not.
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[50, 50]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Proves <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> decodes an <c>ASCIIHexDecode</c>-armored page
    ///     content stream end-to-end (Phase 7): a hand-authored fixture whose <c>/Contents</c>
    ///     stream is the hex-digit-pair encoding (terminated by <c>&gt;</c>) of the same
    ///     <c>"1 0 0 rg 10 10 80 80 re f"</c> content-stream text.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_AsciiHexDecodeContentStream_PaintsExpectedPixels()
    {
        // Arrange
        using var document = PdfDocument.Open(Fixture("content-stream-asciihex.pdf"));

        // Act
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert: interior of the filled rectangle is opaque red; a point outside it is not.
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[50, 50]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Proves <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> decodes a <c>RunLengthDecode</c>-compressed
    ///     page content stream end-to-end (Phase 7): a hand-authored fixture whose
    ///     <c>/Contents</c> stream is a single PackBits-style literal run (length byte, the
    ///     literal bytes, then the <c>128</c> EOD marker) wrapping the same
    ///     <c>"1 0 0 rg 10 10 80 80 re f"</c> content-stream text.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_RunLengthDecodeContentStream_PaintsExpectedPixels()
    {
        // Arrange
        using var document = PdfDocument.Open(Fixture("content-stream-runlength.pdf"));

        // Act
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert: interior of the filled rectangle is opaque red; a point outside it is not.
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[50, 50]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Proves <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> resolves an embedded simple TrueType font end
    ///     to end (Phase 4): a hand-authored fixture with a real, embedded (via
    ///     <c>/FontDescriptor/FontFile2</c>) copy of the shared <c>OpenSans-Regular.ttf</c>
    ///     production font (see <c>PdfFixtures\README.md</c> for provenance and the
    ///     <c>FontFixtures\README.md</c> in <c>DemaConsulting.CanvasNet.Tests</c> for the font's
    ///     own SIL OFL 1.1 licensing - not duplicated here), drawing <c>"HO"</c> at font size 60
    ///     with the default <c>/WinAnsiEncoding</c>. Rather than hardcoding font-specific magic
    ///     pixel numbers, this test independently re-derives the expected device-pixel positions
    ///     of real glyph ink from the font's own outline/metrics (the same production
    ///     <see cref="TrueTypeFont"/> API <see cref="PdfDocument"/> itself uses) via the
    ///     documented text-rendering-matrix formula, then asserts specific pixels: one inside
    ///     'H's left stroke (opaque), one inside 'O's hollow counter (transparent), and the
    ///     canvas corners, well outside both glyphs (transparent background).
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_EmbeddedTrueTypeFontText_PaintsGlyphStrokesNotCounters()
    {
        // Arrange: MediaBox [0 0 200 100], /Contents = "BT /F1 60 Tf 10 20 Td (HO) Tj ET" -
        // renders "HO" at font size 60, text-space origin (10, 20), using the embedded font's
        // own advance widths (the font dictionary declares no /Widths array).
        const double fontSize = 60;
        const double originX = 10;
        const double originY = 20;
        const double mediaBoxHeight = 100;

        using var document = PdfDocument.Open(Fixture("text-embedded-truetype-font.pdf"));

        // Act: render at the MediaBox's own pixel dimensions (a 1:1 user-space-to-device-pixel
        // mapping, since width/height exactly match the MediaBox), then load the same real font
        // independently to re-derive expected glyph-ink pixel positions from its own metrics.
        using var surface = document.Render(0, 200, 100, Transparent);
        var font = TrueTypeFont.Load(FontPath);

        // Maps a font-design-space point (in the glyph currently being measured, whose text-space
        // origin is (originXForGlyph, originY)) to the device pixel it lands on, replicating the
        // exact Trm/base-CTM composition PdfDocument.Text.cs uses: text-space x/y scale by
        // fontSize/UnitsPerEm and offset by the glyph's own text-space origin, then flip y against
        // the MediaBox height (device x is otherwise unchanged for this identity-rotation page).
        (int X, int Y) ToDevicePixel(double originXForGlyph, double fx, double fy)
        {
            var textX = fx / font.UnitsPerEm * fontSize + originXForGlyph;
            var textY = fy / font.UnitsPerEm * fontSize + originY;
            return ((int)Math.Floor(textX), (int)Math.Floor(mediaBoxHeight - textY));
        }

        var hGlyph = font.GetGlyphIndex('H');
        var oGlyph = font.GetGlyphIndex('O');
        Assert.NotEqual(0, hGlyph);
        Assert.NotEqual(0, oGlyph);

        var hBounds = font.GetGlyphOutline(hGlyph).GetBounds(0.25f);
        var oBounds = font.GetGlyphOutline(oGlyph).GetBounds(0.25f);
        Assert.False(hBounds.IsEmpty);
        Assert.False(oBounds.IsEmpty);

        // 'O' is placed immediately after 'H', advanced by 'H's own advance width (in text
        // space) - matching ShowText's undeclared-/Widths fallback to the font's own metrics.
        var originXForO = originX + (double)font.GetAdvanceWidth(hGlyph) / font.UnitsPerEm * fontSize;

        // Assert: a point 15% in from 'H's left edge, at half its glyph height, lies on 'H's
        // solid left vertical stem (which spans 'H's full height) - real opaque ink.
        var (strokeX, strokeY) = ToDevicePixel(originX, hBounds.X + hBounds.Width * 0.15, hBounds.Y + hBounds.Height * 0.5);
        Assert.True(surface[strokeX, strokeY].A > 0, $"Expected opaque ink inside 'H's left stroke at ({strokeX},{strokeY}).");

        // Assert: the exact center of 'O's bounding box lies within its hollow counter (the
        // round hole every 'O' glyph has at its geometric center) - not painted.
        var (counterX, counterY) = ToDevicePixel(
            originXForO, oBounds.X + oBounds.Width * 0.5, oBounds.Y + oBounds.Height * 0.5);
        Assert.Equal(0, surface[counterX, counterY].A);

        // Assert: the canvas's far corners, well outside both glyphs, remain fully transparent.
        Assert.Equal(0, surface[0, 0].A);
        Assert.Equal(0, surface[199, 0].A);
        Assert.Equal(0, surface[0, 99].A);
        Assert.Equal(0, surface[199, 99].A);
    }

    /// <summary>
    ///     Proves <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> resolves a <c>/Type0</c>/<c>/Identity-H</c>
    ///     <c>CIDFontType2</c> composite font end to end (Phase 9): a hand-authored fixture with a
    ///     real, embedded (via the descendant font's <c>/FontDescriptor/FontFile2</c>) copy of the
    ///     shared <c>OpenSans-Regular.ttf</c> production font (see <c>PdfFixtures\README.md</c> for
    ///     provenance), a non-identity <c>/CIDToGIDMap</c> stream remapping CID 1 to the glyph
    ///     index of <c>'H'</c> and CID 2 to the glyph index of <c>'O'</c>, and an explicit
    ///     <c>/W</c> array declaring their advance widths - drawing the 2-byte Identity-H codes
    ///     <c>0001 0002</c> at font size 60. Rather than hardcoding font-specific magic pixel
    ///     numbers, this test independently re-derives the expected device-pixel positions of real
    ///     glyph ink from the font's own outline (looked up directly by glyph index, bypassing
    ///     <c>cmap</c> entirely - exactly as the composite code path does), combined with the
    ///     fixture's own declared <c>/W</c> advance widths (composite fonts never fall back to the
    ///     font's own metrics), then asserts specific pixels: one inside 'H's left stroke (opaque),
    ///     one inside 'O's hollow counter (transparent), and the canvas corners, well outside both
    ///     glyphs (transparent background).
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_RenderType0CompositeFont_PaintsExpectedGlyphInk()
    {
        // Arrange: MediaBox [0 0 200 100], /Contents = "BT /F1 60 Tf 10 20 Td <00010002> Tj ET" -
        // renders CID 1 then CID 2 at font size 60, text-space origin (10, 20). The descendant
        // font's /CIDToGIDMap stream remaps CID 1 -> GID 43 ('H') and CID 2 -> GID 50 ('O'); its
        // /W array declares CID 1's width as 700 and CID 2's width as 650 (both /1000 em units).
        const double fontSize = 60;
        const double originX = 10;
        const double originY = 20;
        const double mediaBoxHeight = 100;
        const int hGlyph = 43;
        const int oGlyph = 50;
        const double wH = 700.0 / 1000.0;
        const double wO = 650.0 / 1000.0;

        using var document = PdfDocument.Open(Fixture("text-composite-truetype-identity-h.pdf"));

        // Act: render at the MediaBox's own pixel dimensions (a 1:1 user-space-to-device-pixel
        // mapping), then load the same real font independently to re-derive expected glyph-ink
        // pixel positions from its own outline, looked up directly by glyph index.
        using var surface = document.Render(0, 200, 100, Transparent);
        var font = TrueTypeFont.Load(FontPath);

        // Maps a font-design-space point (in the glyph currently being measured, whose text-space
        // origin is (originXForGlyph, originY)) to the device pixel it lands on, replicating the
        // exact Trm/base-CTM composition PdfDocument.Text.cs uses: text-space x/y scale by
        // fontSize/UnitsPerEm and offset by the glyph's own text-space origin, then flip y against
        // the MediaBox height (device x is otherwise unchanged for this identity-rotation page).
        (int X, int Y) ToDevicePixel(double originXForGlyph, double fx, double fy)
        {
            var textX = fx / font.UnitsPerEm * fontSize + originXForGlyph;
            var textY = fy / font.UnitsPerEm * fontSize + originY;
            return ((int)Math.Floor(textX), (int)Math.Floor(mediaBoxHeight - textY));
        }

        var hBounds = font.GetGlyphOutline(hGlyph).GetBounds(0.25f);
        var oBounds = font.GetGlyphOutline(oGlyph).GetBounds(0.25f);
        Assert.False(hBounds.IsEmpty);
        Assert.False(oBounds.IsEmpty);

        // The second glyph ('O') is placed immediately after the first ('H'), advanced by CID 1's
        // declared /W width (in text space) - never the font's own metrics, since composite fonts
        // have no such fallback.
        var originXForO = originX + wH * fontSize;

        // Assert: a point 15% in from 'H's left edge, at half its glyph height, lies on 'H's
        // solid left vertical stem (which spans 'H's full height) - real opaque ink.
        var (strokeX, strokeY) = ToDevicePixel(originX, hBounds.X + hBounds.Width * 0.15, hBounds.Y + hBounds.Height * 0.5);
        Assert.True(surface[strokeX, strokeY].A > 0, $"Expected opaque ink inside 'H's left stroke at ({strokeX},{strokeY}).");

        // Assert: the exact center of 'O's bounding box lies within its hollow counter (the
        // round hole every 'O' glyph has at its geometric center) - not painted.
        var (counterX, counterY) = ToDevicePixel(
            originXForO, oBounds.X + oBounds.Width * 0.5, oBounds.Y + oBounds.Height * 0.5);
        Assert.Equal(0, surface[counterX, counterY].A);

        // Assert: a point one full CID-2 advance width (per its declared /W entry) past 'O's own
        // origin lies well beyond 'O's right edge - transparent background, confirming CID 2's
        // declared width (not the font's own advance metric) determines how far text position
        // moves.
        var (pastOX, pastOY) = ToDevicePixel(originXForO + wO * fontSize, oBounds.X + oBounds.Width * 0.5, oBounds.Y + oBounds.Height * 0.5);
        Assert.Equal(0, surface[pastOX, pastOY].A);

        // Assert: the canvas's far corners, well outside both glyphs, remain fully transparent.
        Assert.Equal(0, surface[0, 0].A);
        Assert.Equal(0, surface[199, 0].A);
        Assert.Equal(0, surface[0, 99].A);
        Assert.Equal(0, surface[199, 99].A);
    }

    /// <summary>
    ///     Proves <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> resolves a <c>/Type0</c>/<c>/Identity-H</c>
    ///     <c>CIDFontType0</c> composite font end to end (Phase 12): a hand-authored, entirely
    ///     synthetic fixture (see <c>PdfFixtures\README.md</c>) whose descendant font's
    ///     <c>/FontDescriptor/FontFile3</c> is a synthetic, non-CID-keyed, <c>/OpenType</c>-
    ///     wrapped CFF program (built via <c>SyntheticFontBuilder.Cff</c> - no third-party font
    ///     asset), with no <c>/CIDToGIDMap</c> declared (identity CID-to-glyph-index is used
    ///     unconditionally for this subtype). The content stream draws the 2-byte Identity-H code
    ///     <c>0001</c> (CID 1, resolving to GID 1 - a filled square spanning font-design-space
    ///     <c>(100, 100)</c>-<c>(500, 500)</c> of a 1000-unit em) at font size 20, text-space
    ///     origin <c>(5, 5)</c>, on a 100x100 MediaBox - matching
    ///     <see cref="PdfDocumentTests"/>'s own <c>PdfDocument_Fonts_Type0_CidFontType0_*</c> unit
    ///     tests' pixel-position convention exactly, since both share the same synthetic glyph
    ///     design.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_RenderCidFontType0CompositeFont_PaintsExpectedGlyphInk()
    {
        // Arrange
        using var document = PdfDocument.Open(Fixture("text-composite-cff-cidfonttype0-identity-h.pdf"));

        // Act
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert: text x [7, 15) holds the painted square glyph (design x [100, 500) of 1000,
        // scaled by fontSize 20, offset by originX 5, flipped against the MediaBox height for
        // originY 5) - real glyph ink, not merely "did not throw".
        Assert.NotEqual(0, surface[11, 89].A);

        // Assert: the canvas's far corners, well outside the glyph, remain fully transparent.
        Assert.Equal(0, surface[0, 0].A);
        Assert.Equal(0, surface[99, 0].A);
        Assert.Equal(0, surface[0, 99].A);
        Assert.Equal(0, surface[99, 99].A);
    }

    /// <summary>
    ///     Proves <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> resolves a <c>/Subtype /Type1</c> simple font
    ///     with an embedded classic PostScript <c>/FontDescriptor/FontFile</c> program end to end
    ///     (Phase B): a hand-authored, entirely synthetic fixture (see
    ///     <c>PdfFixtures\README.md</c>) built via <c>SyntheticFontBuilder.Type1</c> (no
    ///     third-party font asset), whose <c>A</c> glyph is a filled square spanning
    ///     font-design-space <c>(100, 100)</c>-<c>(500, 500)</c> of a 1000-unit em - deliberately
    ///     matching <see cref="CanvasNetPdf_SystemIntegration_RenderCidFontType0CompositeFont_PaintsExpectedGlyphInk"/>'s
    ///     own glyph design/placement (font size 20, text-space origin <c>(5, 5)</c>, on a 100x100
    ///     MediaBox), so both share the exact same pixel-assertion convention.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_RenderEmbeddedType1Font_PaintsExpectedGlyphInk()
    {
        // Arrange
        using var document = PdfDocument.Open(Fixture("text-embedded-type1-font.pdf"));

        // Act
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert: text x [7, 15) holds the painted square glyph (design x [100, 500) of 1000,
        // scaled by fontSize 20, offset by originX 5, flipped against the MediaBox height for
        // originY 5) - real glyph ink, not merely "did not throw".
        Assert.NotEqual(0, surface[11, 89].A);

        // Assert: the canvas's far corners, well outside the glyph, remain fully transparent.
        Assert.Equal(0, surface[0, 0].A);
        Assert.Equal(0, surface[99, 0].A);
        Assert.Equal(0, surface[0, 99].A);
        Assert.Equal(0, surface[99, 99].A);
    }

    /// <summary>
    ///     Proves <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> resolves a Standard-14 simple TrueType font
    ///     (<c>/BaseFont /Helvetica</c>) with no embedded <c>/FontFile2</c> end to end (Phase 6):
    ///     a synthetic, in-memory single-page document (no new binary fixture needed) drawing a
    ///     single glyph. Since the actual substitute font (a matching system font, or the bundled
    ///     Liberation Sans fallback) genuinely varies across the Windows/Linux/macOS CI matrix,
    ///     this test asserts the strongest property achievable without hardcoding a
    ///     platform-specific glyph shape: real, visible glyph ink is painted somewhere on the
    ///     canvas, proving the fallback path genuinely renders rather than merely not throwing.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_RenderStandard14HelveticaWithoutEmbeddedFont_PaintsVisibleGlyphInk()
    {
        // Arrange: a synthetic single-page PDF with a /Helvetica font resource and no /FontFile2
        var bytes = BuildSyntheticFontFallbackPdf(
            "/Type /FontDescriptor",
            "/Type /Font /Subtype /TrueType /BaseFont /Helvetica /FirstChar 65 /LastChar 65 /Widths [600]",
            "BT /F1 60 Tf 20 30 Td (A) Tj ET");

        // Act
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert: at least one visibly-painted (non-transparent) pixel proves a real substitute
        // glyph was actually rendered, not merely that no exception was thrown.
        var paintedAnyPixel = false;
        for (var y = 0; y < surface.Height && !paintedAnyPixel; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                if (surface[x, y].A > 0)
                {
                    paintedAnyPixel = true;
                    break;
                }
            }
        }

        Assert.True(paintedAnyPixel, "Expected the Standard-14 fallback-resolved font to paint visible glyph ink.");
    }

    /// <summary>
    ///     Regression test for the <c>combined-vector-text-image.pdf</c> "missing HO text" defect:
    ///     a <c>cm</c> scale that is not wrapped in <c>q</c>/<c>Q</c> legitimately persists in the
    ///     graphics state (PDF 32000-1 §8.4.2), so text drawn after it is scaled with it and lands
    ///     off the page. Proves the renderer honors that - the same text paints visible ink when
    ///     the scale is scoped with <c>q</c>/<c>Q</c> and none at all when it is left unbalanced.
    /// </summary>
    /// <param name="scoped">Whether the <c>cm</c> is wrapped in <c>q</c>/<c>Q</c>.</param>
    /// <param name="expectInk">Whether glyph ink is expected in the text band.</param>
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void CanvasNetPdf_SystemIntegration_RenderTextAfterScalingCm_OnlyPaintsWhenScaleIsScopedByQ(bool scoped, bool expectInk)
    {
        // Arrange: a 60x20 scale (like the image placement in the combined fixture) applied to a
        // small filled rect at the bottom of the page, then 30pt text at (10,50) - device y ~[28,50].
        var scaledRect = "60 0 0 20 0 0 cm 0 0 1 1 re f";
        var content = (scoped ? $"q {scaledRect} Q" : scaledRect) + " BT /F1 30 Tf 10 50 Td (H) Tj ET";
        var bytes = BuildSyntheticFontFallbackPdf(
            "/Type /FontDescriptor",
            "/Type /Font /Subtype /TrueType /BaseFont /Helvetica /FirstChar 72 /LastChar 72 /Widths [722]",
            content);

        // Act
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert: the bottom rect (device y >= 80) always paints; ink above it is text only.
        Assert.True(surface[30, 90].A > 0, "Expected the scaled rectangle to paint.");
        var textBandInk = 0;
        for (var y = 0; y < 70; y++)
        {
            for (var x = 0; x < 100; x++)
            {
                if (surface[x, y].A > 0)
                {
                    textBandInk++;
                }
            }
        }

        Assert.Equal(expectInk, textBandInk > 0);
    }

    /// <summary>
    ///     Proves <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> resolves a <c>/BaseFont /Symbol</c> font with
    ///     no embedded <c>/FontFile2</c> and no <c>/FontDescriptor</c> entries at all (PDF
    ///     32000-1 §9.6.2.2 permits an entirely absent/empty descriptor) end to end (Phase 6):
    ///     Symbol/ZapfDingbats no longer fail closed, instead resolving via the bundled Noto
    ///     substitute font union and painting real, visible glyph ink - the same
    ///     "actually painted ink, not merely did not throw" assertion style as the Standard-14
    ///     Helvetica fallback test above.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_RenderSymbolFontWithoutEmbeddedFont_PaintsVisibleGlyphInk()
    {
        // Arrange: a synthetic single-page PDF with a /Symbol font resource, no /FontFile2, and
        // an entirely empty /FontDescriptor
        var bytes = BuildSyntheticFontFallbackPdf(
            string.Empty,
            "/Type /Font /Subtype /TrueType /BaseFont /Symbol /FirstChar 97 /LastChar 97 /Widths [600]",
            "BT /F1 60 Tf 20 30 Td (a) Tj ET");

        // Act
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert: at least one visibly-painted (non-transparent) pixel proves a real Noto
        // substitute glyph was actually rendered, not merely that no exception was thrown.
        var paintedAnyPixel = false;
        for (var y = 0; y < surface.Height && !paintedAnyPixel; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                if (surface[x, y].A > 0)
                {
                    paintedAnyPixel = true;
                    break;
                }
            }
        }

        Assert.True(paintedAnyPixel, "Expected the Symbol Noto-substitute-resolved font to paint visible glyph ink.");
    }

    /// <summary>
    ///     Proves, via the full production round-trip (<see cref="SystemFontCatalog.LoadBundledFallback"/>'s
    ///     embedded-resource-loading path, loading <c>NotoSans-Regular.ttf</c> the same way
    ///     <c>PdfDocument.FontFallback.cs</c>'s <c>ResolveSymbolicNotoFallback</c> does for the
    ///     <c>Symbol</c> substitute's primary font) that Symbol code <c>0x61</c> ('alpha', per
    ///     PDF 32000-1 Appendix D's Symbol encoding, mapped to Unicode U+03B1) resolves to a
    ///     nonzero, valid glyph index - proving the bundled substitute font genuinely carries a
    ///     real Greek alpha glyph, not merely that the pipeline declines to throw.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_NotoSansRegularBundledFont_ResolvesSymbolAlphaToNonzeroGlyphIndex()
    {
        // Arrange: load the exact same embedded resource the Symbol fallback path loads
        using var stream = typeof(SystemFontCatalog).Assembly.GetManifestResourceStream(
            "DemaConsulting.CanvasNet.Fonts.BundledFonts.NotoSans-Regular.ttf");
        Assert.NotNull(stream);
        var font = TrueTypeFont.Load(stream);

        // Act: Symbol code 0x61 ('alpha') maps to Unicode U+03B1 per the Symbol encoding table
        var glyphIndex = font.GetGlyphIndex(0x03B1);

        // Assert: a real, non-.notdef glyph exists for Greek alpha in this substitute font
        Assert.NotEqual(0, glyphIndex);
    }

    /// <summary>
    ///     Proves <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> skips (rather than fails closed on) a
    ///     non-Symbol/ZapfDingbats font whose <c>/FontDescriptor/Flags</c>
    ///     declares the <c>Symbolic</c> bit without also declaring <c>Nonsymbolic</c>, and has no
    ///     embedded <c>/FontFile2</c> end to end: its text is not drawn and the rest of the page still is, so the
    ///     Symbol/ZapfDingbats Noto-substitution path does not loosen what is drawn for any other symbolic font (an
    ///     unrelated font is never substituted for it).
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_RenderOtherSymbolicFontWithoutEmbeddedFont_SkipsTheTextAndDrawsTheRest()
    {
        // Arrange: a synthetic single-page PDF with a non-Symbol/ZapfDingbats symbolic font
        // resource (Flags = 4, Symbolic bit only) and no /FontFile2, then a filled square after the text
        var bytes = BuildSyntheticFontFallbackPdf(
            "/Type /FontDescriptor /Flags 4",
            "/Type /Font /Subtype /TrueType /BaseFont /SomeCustomSymbolFont",
            "BT /F1 20 Tf (A) Tj ET 0 0 1 rg 60 60 30 30 re f");

        // Act
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        using var surface = document.Render(0, 100, 100, new PdfRenderOptions { BackgroundColor = new Canvas.Rgba32(0, 0, 0, 0) });

        // Assert: the text left no ink (the lower-left of the page, where it would be, is untouched) and the
        // blue square after it was still painted
        Assert.Equal(default, surface[10, 85]);
        Assert.Equal(new Canvas.Rgba32(0, 0, 255, 255), surface[75, 25]);
    }

    /// <summary>
    ///     Builds a minimal, synthetic, in-memory single-page PDF (100x100 <c>/MediaBox</c>)
    ///     declaring one <c>/F1</c> simple TrueType font resource (object 5, referencing a
    ///     <c>/FontDescriptor</c> at object 6, deliberately without any <c>/FontFile2</c> entry)
    ///     and the given content stream - used by the Phase 6 font-fallback end-to-end tests, so
    ///     no new binary PDF fixture file is needed for them.
    /// </summary>
    private static byte[] BuildSyntheticFontFallbackPdf(string descriptorEntries, string fontDictEntries, string content)
    {
        var contentBytes = System.Text.Encoding.ASCII.GetBytes(content);
        var streamBody = System.Text.Encoding.ASCII.GetBytes(
            $"<< /Length {contentBytes.Length} >>\nstream\n{content}\nendstream");

        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            "<< /Type /Page /Parent 2 0 R /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>"u8.ToArray(),
            streamBody,
            System.Text.Encoding.ASCII.GetBytes($"<< {fontDictEntries} /FontDescriptor 6 0 R >>"),
            System.Text.Encoding.ASCII.GetBytes($"<< {descriptorEntries} >>"),
        };

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        var offsets = new List<int>();
        for (var i = 0; i < bodies.Count; i++)
        {
            offsets.Add(buffer.Count);
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        var xrefOffset = buffer.Count;
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"xref\n0 {bodies.Count + 1}\n"));
        buffer.AddRange("0000000000 65535 f \n"u8.ToArray());
        foreach (var offset in offsets)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{offset:D10} 00000 n \n"));
        }

        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes(
            $"trailer\n<< /Size {bodies.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n"));
        return [.. buffer];
    }

    /// <summary>
    ///     Proves <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> paints an axial (<c>/ShadingType 2</c>) shading
    ///     pattern fill end-to-end through the public API: a synthetic, in-memory single-page PDF
    ///     (no binary fixture) declaring a <c>/Pattern</c>-color-space fill driven by a
    ///     <c>/FunctionType 2</c> function, proving the painted gradient visibly varies from
    ///     near-black at one end to near-white at the other.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_AxialShadingPatternFill_PaintsVisiblyVaryingColors()
    {
        // Arrange: axis from (0,0) to (100,0), black -> white, filling the whole 100x100 page.
        var bytes = BuildSyntheticPatternPdf(
            "/Pattern cs /P1 scn 0 0 100 100 re f",
            "/Pattern << /P1 5 0 R >>",
            [
                "<< /PatternType 2 /Shading 6 0 R >>"u8.ToArray(),
                "<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 100 0] /Function 7 0 R >>"u8.ToArray(),
                BuildPatternFunctionStreamBody("/FunctionType 2 /Domain [0 1] /C0 [0 0 0] /C1 [1 1 1] /N 1"),
            ]);

        // Act
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert: near-black at the start coordinate, near-white at the end coordinate.
        Assert.True(surface[2, 50].R < 50);
        Assert.True(surface[97, 50].R > 200);
    }

    /// <summary>
    ///     Proves <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> paints the
    ///     <c>sh</c> operator's gradient over a previously-painted solid fallback shape, rather
    ///     than the fallback remaining visibly solid underneath it - the exact reproduction of the
    ///     reported bug (a producer paints a solid-color fallback shape, then overlays a gradient
    ///     via <c>sh</c>, not via a second path fill with a <c>/Pattern</c> color space; before
    ///     this fix, <c>sh</c> was silently skipped, leaving the solid fallback visible with no
    ///     exception thrown).
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_ShadingOperatorOverBlackFallback_PaintsGradientNotBlack()
    {
        // Arrange: a solid black fallback rectangle painted first across the whole page (0 0 0
        // rg ... re f), then a light-blue (0.68 0.85 0.9) -> white axial gradient painted
        // directly over the identical region via 'sh', with no intervening scn/Pattern selection
        // at all.
        var bytes = BuildSyntheticPatternPdf(
            "0 0 0 rg 0 0 100 100 re f /Sh1 sh",
            "/Shading << /Sh1 5 0 R >>",
            [
                "<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 100 0] /Function 6 0 R >>"u8.ToArray(),
                BuildPatternFunctionStreamBody(
                    "/FunctionType 2 /Domain [0 1] /C0 [0.68 0.85 0.9] /C1 [1 1 1] /N 1"),
            ]);

        // Act
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert: the result is not solid black (the gradient now actually overlays the
        // fallback) - both sampled pixels show the light-blue-to-white gradient progression, not
        // the black fallback color.
        Assert.NotEqual(new Canvas.Rgba32(0, 0, 0, 255), surface[2, 50]);
        Assert.NotEqual(new Canvas.Rgba32(0, 0, 0, 255), surface[97, 50]);
        Assert.True(surface[2, 50].B > 200);
        Assert.True(surface[97, 50].R > 200 && surface[97, 50].G > 200 && surface[97, 50].B > 200);
    }

    /// <summary>
    ///     Proves <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> paints a colored (<c>/PaintType 1</c>) tiling
    ///     pattern fill end-to-end through the public API: a synthetic, in-memory single-page PDF
    ///     (no binary fixture) declaring a <c>/Pattern</c>-color-space fill driven by a 10x10
    ///     pattern cell (left half red, right half blue), proving the painted result repeats both
    ///     tile colors at the correctly offset device pixel columns.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_ColoredTilingPatternFill_PaintsRepeatingTileColors()
    {
        // Arrange: 10x10 pattern-space cell, left half red / right half blue, tiled across a
        // 100x100 fill.
        const string cellContent = "1 0 0 rg 0 0 5 10 re f 0 0 1 rg 5 0 5 10 re f";
        var patternStreamBytes = System.Text.Encoding.ASCII.GetBytes(cellContent);
        var patternStreamBody = System.Text.Encoding.ASCII.GetBytes(
            $"<< /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 10 10] /XStep 10 /YStep 10 /Length {patternStreamBytes.Length} >>\nstream\n{cellContent}\nendstream");

        var bytes = BuildSyntheticPatternPdf(
            "/Pattern cs /P1 scn 0 0 100 100 re f",
            "/Pattern << /P1 5 0 R >>",
            [patternStreamBody]);

        // Act
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert: both tile colors appear, at multiple repeated tile offsets.
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[2, 50]);
        Assert.Equal(new Canvas.Rgba32(0, 0, 255, 255), surface[7, 50]);
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[92, 50]);
        Assert.Equal(new Canvas.Rgba32(0, 0, 255, 255), surface[97, 50]);
    }

    /// <summary>
    ///     Proves <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> resolves even-odd (<c>f*</c>) coverage
    ///     correctly end-to-end when multiple subpaths' y-boundaries land inside the SAME
    ///     device-pixel row - the real-world "double border" regression fixed in
    ///     <c>ScanlineRasterizer</c>'s <c>CoverageSweep</c> (see
    ///     <c>ScanlineRasterizerTests</c>'s unit-level regressions, and
    ///     <c>docs/design/canvas-net/drawing/path-filler.md</c>, for the underlying mechanism).
    ///     The fixture's content stream is the literal bug-report operator sequence: four nested
    ///     rectangles sharing the same x-range but with slightly different y-ranges, filled with a
    ///     single <c>f*</c>. Rendered at this test's chosen resolution, all four bottom-edge
    ///     y-boundaries (user-space y <c>60</c>/<c>61.67</c>/<c>63.33</c>/<c>65</c>) land strictly
    ///     inside device row 183 (out of 195), forcing the rare multi-toggle-per-row code path.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_EvenOddFill_MultipleBoundariesInSameRow_ResolvesPartialCoverageNotFullyOpaque()
    {
        // Arrange: MediaBox [0 0 816 1061], /Contents = four nested "0.6 0.6 0.6 rg ... re"
        // rectangles painted with a single "f*" - see PdfFixtures/README.md for the exact
        // operator sequence and provenance.
        using var document = PdfDocument.Open(Fixture("fill-evenodd-nested-rectangles-double-border.pdf"));

        // Act: render at 149x195 - the smallest integral scale (preserving the page's aspect
        // ratio) at which device row 183 spans user-space y [59.852, 65.293), wide enough to
        // contain all four bottom-edge boundaries (60/61.67/63.33/65) strictly inside one row.
        using var surface = document.Render(0, 149, 195, Transparent);
        var alpha = surface[74, 183].A;

        // Assert: the affected row's coverage matches an independently hand-computed
        // height-weighted even-odd parity average over its four sub-intervals -
        // [59.852, 60) parity 0 (height 0.148), [60, 61.67) parity 1 (height 1.67),
        // [61.67, 63.33) parity 0 (height 1.66), [63.33, 65) parity 1 (height 1.67),
        // [65, 65.293) parity 0 (height 0.293) - total covered height (1.67 + 1.67) over the
        // 5.441-unit row height is ~0.6139 coverage, i.e. alpha 157 - strictly between fully
        // transparent (0) and fully opaque (255), proving the "double border" gap is no longer
        // folded away into a single solid, fully-opaque block.
        Assert.Equal(157, alpha);
        Assert.True(alpha is > 0 and < 255);
    }

    /// <summary>
    ///     Proves <c>sh</c> paints all four mesh shading types (4 free-form triangles, 5 lattice,
    ///     6 Coons patch, 7 tensor-product patch) end-to-end from a real fixture, one 200x200
    ///     quadrant each on a 400x400 page rendered 1:1, and that type 7's interior control points
    ///     change the interior color relative to the type 6 patch with the same boundary.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_ShOperatorMeshShadingTypes4To7_PaintsExpectedCornerColors()
    {
        // Arrange: see PdfFixtures/README.md. Device y = 400 - user y; quadrant origins are
        // top-left (0,200) type 4, top-right (200,200) type 5, bottom-left (0,0) type 6,
        // bottom-right (200,0) type 7.
        using var document = PdfDocument.Open(Fixture("shading-mesh-types-4-5-6-7.pdf"));

        // Act
        using var surface = document.Render(0, 400, 400, Transparent);

        // Assert: type 4 - red/green near the lower corners, yellow near the apex, and the
        // upper-left half of the quadrant (outside both triangles) stays unpainted.
        AssertRed(surface[12, 188]);
        AssertGreen(surface[185, 188]);
        AssertYellow(surface[188, 12]);
        Assert.Equal(0, surface[20, 20].A);

        // Assert: type 5 - lattice vertex colors and the white center vertex.
        AssertRed(surface[212, 188]);
        AssertBlue(surface[388, 188]);
        AssertGreen(surface[212, 12]);
        AssertYellow(surface[388, 12]);
        var center = surface[300, 90];
        Assert.True(center.R > 240 && center.G > 240 && center.B > 240);

        // Assert: type 6 and 7 share corner colors (red, green, blue, yellow).
        foreach (var offsetX in new[] { 0, 200 })
        {
            AssertRed(surface[offsetX + 12, 388]);
            AssertGreen(surface[offsetX + 12, 215]);
            AssertBlue(surface[offsetX + 188, 215]);
            AssertYellow(surface[offsetX + 188, 385]);
        }

        // Assert: type 7's interior control points change the interior color, and the gap
        // between quadrants is unpainted.
        var coons = surface[131, 261];
        var tensor = surface[331, 261];
        Assert.True(
            Math.Abs(coons.R - tensor.R) + Math.Abs(coons.G - tensor.G) + Math.Abs(coons.B - tensor.B) > 50);
        Assert.Equal(0, surface[200, 200].A);
    }

    /// <summary>
    ///     Proves the <c>sh</c> operator applies a nonlinear <c>/Function</c> (<c>f(t) = t^2</c>) to
    ///     the parametric value interpolated across a mesh triangle (end-to-end through the public
    ///     API, from a synthetic in-memory PDF): the midpoint of <c>t = 0</c> and <c>t = 1</c> maps to
    ///     about 0.25, not the 0.5 a vertex-color blend would give.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_MeshShadingWithNonlinearFunction_AppliesFunctionToInterpolatedParameter()
    {
        // Arrange: 8-bit coordinates/t/flags; vertices (x=25, y=25, t=0), (x=229, y=25, t=1), (x=25, y=229, t=0).
        byte[] meshData = [0, 25, 25, 0, 0, 229, 25, 255, 0, 25, 229, 0];
        byte[] meshStream =
        [
            .. System.Text.Encoding.ASCII.GetBytes(
                "<< /ShadingType 4 /ColorSpace /DeviceGray /BitsPerCoordinate 8 /BitsPerComponent 8 /BitsPerFlag 8 " +
                $"/Decode [0 100 0 100 0 1] /Function 6 0 R /Length {meshData.Length} >>\nstream\n"),
            .. meshData,
            .. "\nendstream"u8.ToArray(),
        ];
        var bytes = BuildSyntheticPatternPdf(
            "/Sh1 sh",
            "/Shading << /Sh1 5 0 R >>",
            [
                meshStream,
                BuildPatternFunctionStreamBody("/FunctionType 2 /Domain [0 1] /C0 [0] /C1 [1] /N 2"),
            ]);

        // Act
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert: pixel x = 50 (center 50.5) has t = (50.5 - 9.8) / 80 = 0.509, f = 0.259 -> ~66.
        var pixel = surface[50, 85];
        Assert.Equal(255, pixel.A);
        Assert.InRange(pixel.R, 66 - 6, 66 + 6);
    }

    private static void AssertRed(Canvas.Rgba32 pixel) =>
        Assert.True(pixel.A == 255 && pixel.R > 200 && pixel.G < 60 && pixel.B < 60, $"Expected red but was {pixel}");

    private static void AssertGreen(Canvas.Rgba32 pixel) =>
        Assert.True(pixel.A == 255 && pixel.G > 200 && pixel.R < 60 && pixel.B < 60, $"Expected green but was {pixel}");

    private static void AssertBlue(Canvas.Rgba32 pixel) =>
        Assert.True(pixel.A == 255 && pixel.B > 200 && pixel.R < 60 && pixel.G < 60, $"Expected blue but was {pixel}");

    private static void AssertYellow(Canvas.Rgba32 pixel) =>
        Assert.True(pixel.A == 255 && pixel.R > 200 && pixel.G > 200 && pixel.B < 60, $"Expected yellow but was {pixel}");

    /// <summary>
    ///     Builds a Form XObject object body for the transparency system tests: a <c>/BBox</c>, an optional
    ///     <c>/Group</c> dictionary (<see langword="null"/> omits it), and any extra form-dictionary entries
    ///     such as <c>/Resources</c>.
    /// </summary>
    private static byte[] BuildTransparencyForm(string content, string? groupEntries = "/S /Transparency /I true", string bbox = "0 0 100 100", string extraEntries = "")
    {
        var group = groupEntries is null ? string.Empty : $"/Group << {groupEntries} >>";
        return System.Text.Encoding.ASCII.GetBytes(
            $"<< /Type /XObject /Subtype /Form /BBox [{bbox}] {group} {extraEntries} /Length {content.Length} >>\nstream\n{content}\nendstream");
    }

    /// <summary>Renders a synthetic one-page PDF (extra objects start at object 5) at 100x100 through the public API.</summary>
    private static Canvas.Surface RenderTransparencyPdf(string content, string resources, params byte[][] objects) =>
        RenderTransparencyPdfWithPageEntries(content, resources, string.Empty, objects);

    /// <summary>Renders a synthetic one-page PDF whose page dictionary carries <paramref name="pageEntries"/> (for example a page-level <c>/Group</c>).</summary>
    private static Canvas.Surface RenderTransparencyPdfWithPageEntries(string content, string resources, string pageEntries, params byte[][] objects)
    {
        var bytes = BuildSyntheticPatternPdf(content, resources, objects, pageEntries);
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        return document.Render(0, 100, 100);
    }

    /// <summary>The left half white and the right half black: a luminosity mask that shows only the left half.</summary>
    private const string LeftWhiteMask = "1 g 0 0 50 100 re f 0 g 50 0 50 100 re f";

    /// <summary>A mask group Form (object 5) with the given content.</summary>
    private static byte[] BuildMaskGroup(string content = LeftWhiteMask, string extraEntries = "") =>
        BuildTransparencyForm(content, "/S /Transparency /CS /DeviceGray", extraEntries: extraEntries);

    /// <summary>
    ///     Proves every Form XObject's <c>/BBox</c> clips its content end-to-end, here for a Form with no
    ///     <c>/Group</c>: a full-page red fill from a Form whose <c>/BBox</c> covers the left half shows only
    ///     there.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_FormXObjectBBox_ClipsContent()
    {
        // Arrange and act
        using var surface = RenderTransparencyPdf(
            "/Fm0 Do",
            "/XObject << /Fm0 5 0 R >>",
            BuildTransparencyForm("1 0 0 rg 0 0 100 100 re f", groupEntries: null, bbox: "0 0 50 100"));

        // Assert: red inside the /BBox, untouched white outside it
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[25, 50]);
        AssertNear(new Canvas.Rgba32(255, 255, 255, 255), surface[75, 50]);
    }

    /// <summary>Proves a transparency group's content is also clipped to the Form's <c>/BBox</c> end-to-end.</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_TransparencyGroupBBox_ClipsContent()
    {
        // Arrange and act
        using var surface = RenderTransparencyPdf(
            "/Fm0 Do",
            "/XObject << /Fm0 5 0 R >>",
            BuildTransparencyForm("1 0 0 rg 0 0 100 100 re f", bbox: "0 0 50 100"));

        // Assert
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[25, 50]);
        AssertNear(new Canvas.Rgba32(255, 255, 255, 255), surface[75, 50]);
    }

    /// <summary>Proves a transparency group is composited with the <c>/BM</c> blend mode in effect where it is drawn.</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_TransparencyGroupBlendMode_BlendsGroupWithBackdrop()
    {
        // Arrange: a cyan page, then a yellow group (two overlapping squares) drawn under /BM /Multiply
        using var surface = RenderTransparencyPdf(
            "0 1 1 rg 0 0 100 100 re f /Mul gs /Fm0 Do",
            "/ExtGState << /Mul << /BM /Multiply >> >> /XObject << /Fm0 5 0 R >>",
            BuildTransparencyForm("1 1 0 rg 10 10 40 40 re f 30 30 40 40 re f"));

        // Assert: cyan x yellow is green inside the group (also in the overlap); cyan outside it
        AssertNear(new Canvas.Rgba32(0, 255, 0, 255), surface[20, 80]);
        AssertNear(new Canvas.Rgba32(0, 255, 0, 255), surface[40, 60]);
        AssertNear(new Canvas.Rgba32(0, 255, 255, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves a group's content starts with opacity 1 (the opacity at the <c>Do</c> applies once, to the group)
    ///     and that a <c>gs</c> inside the group applies to the group's own content.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_TransparencyGroupGraphicsState_StartsWithOpaqueNormal()
    {
        // Arrange: the group is drawn at /ca 0.5; its left half is painted with no gs, its right half after an inner /ca 0.5
        using var surface = RenderTransparencyPdf(
            "/Half gs /Fm0 Do",
            "/ExtGState << /Half << /ca 0.5 >> >> /XObject << /Fm0 5 0 R >>",
            BuildTransparencyForm(
                "1 0 0 rg 0 0 50 100 re f /Half gs 50 0 50 100 re f",
                extraEntries: "/Resources << /ExtGState << /Half << /ca 0.5 >> >> >>"));

        // Assert: left 0.5 (inner opacity reset to 1, group at 0.5); right 0.25 (inner 0.5 then group 0.5)
        AssertNear(new Canvas.Rgba32(255, 128, 128, 255), surface[25, 50]);
        AssertNear(new Canvas.Rgba32(255, 191, 191, 255), surface[75, 50]);
    }

    /// <summary>Proves a transparency group drawn inside another group is composited into the parent group's layer as one object.</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_NestedTransparencyGroups_CompositeAsOneObject()
    {
        // Arrange: an outer group draws an inner group (two overlapping red squares) at /ca 0.5
        using var surface = RenderTransparencyPdf(
            "/Outer Do",
            "/XObject << /Outer 5 0 R >>",
            [
                BuildTransparencyForm(
                    "/Half gs /Inner Do",
                    extraEntries: "/Resources << /ExtGState << /Half << /ca 0.5 >> >> /XObject << /Inner 6 0 R >> >>"),
                BuildTransparencyForm("1 0 0 rg 10 10 40 40 re f 30 30 40 40 re f"),
            ]);

        // Assert: uniform half-opacity red, the overlap included, and white outside
        AssertNear(new Canvas.Rgba32(255, 128, 128, 255), surface[20, 80]);
        AssertNear(new Canvas.Rgba32(255, 128, 128, 255), surface[40, 60]);
        AssertNear(new Canvas.Rgba32(255, 255, 255, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves the <c>/I</c>, <c>/K</c> and <c>/CS</c> entries are accepted and the group is still rendered as an
    ///     isolated, non-knockout group: translucent squares inside it accumulate where they overlap.
    /// </summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_TransparencyGroupAttributes_RenderIsolatedNonKnockout()
    {
        // Arrange: a knockout, non-isolated group of two overlapping squares, each painted at /ca 0.5
        using var surface = RenderTransparencyPdf(
            "/Fm0 Do",
            "/XObject << /Fm0 5 0 R >>",
            BuildTransparencyForm(
                "/Half gs 1 0 0 rg 10 10 40 40 re f 30 30 40 40 re f",
                groupEntries: "/S /Transparency /I false /K true /CS /DeviceRGB",
                extraEntries: "/Resources << /ExtGState << /Half << /ca 0.5 >> >> >>"));

        // Assert: 0.5 alone, 0.75 where the squares overlap (a knockout group would show only 0.5)
        AssertNear(new Canvas.Rgba32(255, 128, 128, 255), surface[20, 80]);
        AssertNear(new Canvas.Rgba32(255, 64, 64, 255), surface[40, 60]);
    }

    /// <summary>Proves a Form XObject without a transparency <c>/Group</c> paints directly onto the page: translucent overlaps darken.</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_FormWithoutTransparencyGroup_PaintsDirectly()
    {
        // Arrange: two overlapping squares from a plain Form (and one whose /Group is not a transparency group), at /ca 0.5
        using var surface = RenderTransparencyPdf(
            "/Half gs /Fm0 Do /Fm1 Do",
            "/ExtGState << /Half << /ca 0.5 >> >> /XObject << /Fm0 5 0 R /Fm1 6 0 R >>",
            [
                BuildTransparencyForm("1 0 0 rg 10 60 40 30 re f 30 70 40 30 re f", groupEntries: null),
                BuildTransparencyForm("1 0 0 rg 10 10 40 30 re f 30 20 40 30 re f", groupEntries: "/S /Other"),
            ]);

        // Assert: the overlap of each Form is darker (0.75) than the rest of it (0.5)
        AssertNear(new Canvas.Rgba32(255, 128, 128, 255), surface[15, 25]);
        AssertNear(new Canvas.Rgba32(255, 64, 64, 255), surface[40, 25]);
        AssertNear(new Canvas.Rgba32(255, 128, 128, 255), surface[15, 75]);
        AssertNear(new Canvas.Rgba32(255, 64, 64, 255), surface[40, 75]);
    }

    /// <summary>Proves a page-level <c>/Group</c> dictionary is accepted and the page renders as if it were absent.</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_PageGroup_IsIgnored()
    {
        // Arrange: translucent overlapping fills on a page with a page-level transparency group
        using var surface = RenderTransparencyPdfWithPageEntries(
            "/Half gs 1 0 0 rg 10 10 40 40 re f 30 30 40 40 re f",
            "/ExtGState << /Half << /ca 0.5 >> >>",
            "/Group << /S /Transparency /CS /DeviceRGB /I true >>");

        // Assert: painted directly (the overlap accumulates), exactly as without the page group
        AssertNear(new Canvas.Rgba32(255, 128, 128, 255), surface[20, 80]);
        AssertNear(new Canvas.Rgba32(255, 64, 64, 255), surface[40, 60]);
    }

    /// <summary>Proves an <c>/Alpha</c> soft mask uses the group's alpha whatever colors it paints.</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_AlphaSoftMask_UsesGroupAlpha()
    {
        // Arrange: the mask group paints only the left half, in black (a luminosity mask would hide it)
        using var surface = RenderTransparencyPdf(
            "/Mask gs 1 0 0 rg 0 0 100 100 re f",
            "/ExtGState << /Mask << /SMask << /Type /Mask /S /Alpha /G 5 0 R >> >> >>",
            BuildMaskGroup("0 g 0 0 50 100 re f"));

        // Assert: shown where the group painted, hidden elsewhere
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[25, 50]);
        AssertNear(new Canvas.Rgba32(255, 255, 255, 255), surface[75, 50]);
    }

    /// <summary>Proves the <c>/BC</c> backdrop decides a luminosity mask outside its group's bounds.</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_LuminositySoftMaskBackdrop_DecidesMaskOutsideGroup()
    {
        // Arrange: a white mask group bounded to the left half, with a white backdrop (/BC [1]) outside it
        using var surface = RenderTransparencyPdf(
            "/Mask gs 1 0 0 rg 0 0 100 100 re f",
            "/ExtGState << /Mask << /SMask << /Type /Mask /S /Luminosity /G 5 0 R /BC [1] >> >> >>",
            BuildTransparencyForm("1 g 0 0 50 100 re f", "/S /Transparency /CS /DeviceGray", bbox: "0 0 50 100"));

        // Assert: the white backdrop shows the fill outside the group's bounds too
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[25, 50]);
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[75, 50]);
    }

    /// <summary>Proves an <c>/SMask /TR</c> transfer function remaps the mask values.</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_SoftMaskTransfer_RemapsMask()
    {
        // Arrange: an inverting /TR (type 2, C0 1 to C1 0) over the white-left, black-right mask
        using var surface = RenderTransparencyPdf(
            "/Mask gs 1 0 0 rg 0 0 100 100 re f",
            "/ExtGState << /Mask << /SMask << /Type /Mask /S /Luminosity /G 5 0 R " +
            "/TR << /FunctionType 2 /Domain [0 1] /C0 [1] /C1 [0] /N 1 >> >> >> >>",
            BuildMaskGroup());

        // Assert: the mask is inverted
        AssertNear(new Canvas.Rgba32(255, 255, 255, 255), surface[25, 50]);
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[75, 50]);
    }

    /// <summary>Proves <c>/SMask /None</c> removes the soft mask in effect.</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_SoftMaskNone_RemovesMask()
    {
        // Arrange: set a mask, then clear it before painting
        using var surface = RenderTransparencyPdf(
            "/Mask gs /NoMask gs 1 0 0 rg 0 0 100 100 re f",
            "/ExtGState << /Mask << /SMask << /Type /Mask /S /Luminosity /G 5 0 R >> >> /NoMask << /SMask /None >> >>",
            BuildMaskGroup());

        // Assert: the fill is unmasked on both halves
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[25, 50]);
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[75, 50]);
    }

    /// <summary>Proves an active soft mask also applies to strokes, images and transparency groups, not only fills.</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_SoftMask_AppliesToStrokesImagesAndGroups()
    {
        // Arrange: under the white-left/black-right mask, stroke a blue band, place a red image and draw a red group
        var image = System.Text.Encoding.ASCII.GetBytes(
            "<< /Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceRGB /BitsPerComponent 8 " +
            "/Filter /ASCIIHexDecode /Length 7 >>\nstream\nFF0000>\nendstream");
        using var surface = RenderTransparencyPdf(
            "/Mask gs 20 w 0 0 1 RG 0 85 m 100 85 l S q 100 0 0 20 0 50 cm /Im0 Do Q /Fm0 Do",
            "/ExtGState << /Mask << /SMask << /Type /Mask /S /Luminosity /G 5 0 R >> >> >> " +
            "/XObject << /Im0 6 0 R /Fm0 7 0 R >>",
            [BuildMaskGroup(), image, BuildTransparencyForm("1 0 0 rg 0 0 100 30 re f")]);

        // Assert: each shows on the left half only
        AssertNear(new Canvas.Rgba32(0, 0, 255, 255), surface[25, 15]);
        AssertNear(new Canvas.Rgba32(255, 255, 255, 255), surface[75, 15]);
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[25, 40]);
        AssertNear(new Canvas.Rgba32(255, 255, 255, 255), surface[75, 40]);
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[25, 85]);
        AssertNear(new Canvas.Rgba32(255, 255, 255, 255), surface[75, 85]);
    }

    /// <summary>Proves a malformed <c>/SMask</c> dictionary is ignored (painting as if there were no mask) without failing the render.</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_MalformedSoftMask_IsIgnored()
    {
        // Arrange: one mask with an unknown /S and one with no /G, each applied to half of the page
        using var surface = RenderTransparencyPdf(
            "/Bad1 gs 1 0 0 rg 0 0 50 100 re f /Bad2 gs 50 0 50 100 re f",
            "/ExtGState << /Bad1 << /SMask << /Type /Mask /S /Bogus /G 5 0 R >> >> " +
            "/Bad2 << /SMask << /Type /Mask /S /Luminosity >> >> >>",
            BuildMaskGroup());

        // Assert: both halves paint unmasked
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[25, 50]);
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[75, 50]);
    }

    /// <summary>Proves a mask whose own group sets the same mask neither recurses without limit nor fails the render.</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_SelfReferencingSoftMask_IsBounded()
    {
        // Arrange: the mask group (object 5) sets itself as its own soft mask
        using var surface = RenderTransparencyPdf(
            "/Mask gs 1 0 0 rg 0 0 100 100 re f",
            "/ExtGState << /Mask << /SMask << /Type /Mask /S /Luminosity /G 5 0 R >> >> >>",
            BuildMaskGroup(
                "/Mask gs 1 g 0 0 50 100 re f",
                "/Resources << /ExtGState << /Mask << /SMask << /Type /Mask /S /Luminosity /G 5 0 R >> >> >> >>"));

        // Assert: the render completes and still shows the fill where the mask group is white
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[25, 50]);
        AssertNear(new Canvas.Rgba32(255, 255, 255, 255), surface[75, 50]);
    }

    /// <summary>Proves a Form XObject (here a transparency group) that invokes itself is skipped at the cycle (PdfKit reports a recursive form) instead of overflowing the stack: the render completes.</summary>
    [Fact]
    public void CanvasNetPdf_SystemIntegration_PdfRender_SelfReferencingFormXObject_IsSkipped()
    {
        // Arrange: a group Form whose content invokes the same Form again
        var bytes = BuildSyntheticPatternPdf(
            "/Fm0 Do",
            "/XObject << /Fm0 5 0 R >>",
            [BuildTransparencyForm("1 0 0 rg 0 0 10 10 re f /Self Do", extraEntries: "/Resources << /XObject << /Self 5 0 R >> >>")]);
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);

        // Act
        using var surface = document.Render(0, 100, 100);

        // Assert
        Assert.Equal(100, surface.Width);
        Assert.Contains(document.ContentIssues, issue => issue.Kind == DemaConsulting.PdfKit.PdfContentIssueKind.RecursiveForm);
    }

    /// <summary>Builds a <c>/FunctionType 2</c> stream object body (no sample data - exponential functions carry no <c>/FunctionType 0</c> sample bytes) for <see cref="BuildSyntheticPatternPdf"/>'s own <paramref name="dictionaryEntries"/>-driven extra objects.</summary>
    private static byte[] BuildPatternFunctionStreamBody(string dictionaryEntries) =>
        System.Text.Encoding.ASCII.GetBytes($"<< {dictionaryEntries} /Length 0 >>\nstream\n\nendstream");

    /// <summary>
    ///     Builds a minimal, synthetic, in-memory single-page PDF (100x100 <c>/MediaBox</c>)
    ///     declaring the given content stream and <c>/Resources</c> body (object 4's own page
    ///     dictionary references object 5, 6, 7, ... in <paramref name="extraObjectBodies"/>
    ///     order), mirroring <see cref="BuildSyntheticFontFallbackPdf"/>'s own "hand-rolled
    ///     classic-xref PDF, no binary fixture" shape - used by the Pattern system-integration
    ///     tests so no new binary PDF fixture file is needed for them.
    /// </summary>
    private static byte[] BuildSyntheticPatternPdf(string content, string resourcesBody, IReadOnlyList<byte[]> extraObjectBodies, string pageEntries = "")
    {
        var contentBytes = System.Text.Encoding.ASCII.GetBytes(content);
        var streamBody = System.Text.Encoding.ASCII.GetBytes(
            $"<< /Length {contentBytes.Length} >>\nstream\n{content}\nendstream");

        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            System.Text.Encoding.ASCII.GetBytes(
                $"<< /Type /Page /Parent 2 0 R /Contents 4 0 R /Resources << {resourcesBody} >> {pageEntries} >>"),
            streamBody,
        };
        bodies.AddRange(extraObjectBodies);

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        var offsets = new List<int>();
        for (var i = 0; i < bodies.Count; i++)
        {
            offsets.Add(buffer.Count);
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        var xrefOffset = buffer.Count;
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"xref\n0 {bodies.Count + 1}\n"));
        buffer.AddRange("0000000000 65535 f \n"u8.ToArray());
        foreach (var offset in offsets)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{offset:D10} 00000 n \n"));
        }

        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes(
            $"trailer\n<< /Size {bodies.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n"));
        return [.. buffer];
    }

    #region RC4 encryption test-only helpers

    /// <summary>
    ///     The standard 32-byte password padding string (ISO 32000-1 7.6.3.3). Duplicated
    ///     (rather than shared) from <see cref="PdfDocumentEncryptionTests"/>'s own identical
    ///     constant/helpers below, consistent with that file's own "independently re-derived, not
    ///     copy-pasted" philosophy for test-only cryptographic helpers - this system-level test
    ///     only needs the single RC4-with-a-real-password path, not that file's full RC4/AES
    ///     matrix, so the subset is re-derived here rather than exposed as shared production- or
    ///     test-internal surface.
    /// </summary>
    private static readonly byte[] PasswordPadding =
    [
        0x28, 0xBF, 0x4E, 0x5E, 0x4E, 0x75, 0x8A, 0x41, 0x64, 0x00, 0x4E, 0x56, 0xFF, 0xFA, 0x01, 0x08,
        0x2E, 0x2E, 0x00, 0xB6, 0xD0, 0x68, 0x3E, 0x80, 0x2F, 0x0C, 0xA9, 0xFE, 0x64, 0x53, 0x69, 0x7A,
    ];

    /// <summary>A from-scratch, hand-rolled RC4 stream cipher (classic KSA/PRGA) - symmetric, so this single method both "encrypts" the test fixture and would decrypt it.</summary>
    private static byte[] Rc4(byte[] key, byte[] data)
    {
        var state = new byte[256];
        for (var i = 0; i < 256; i++)
        {
            state[i] = (byte)i;
        }

        var j = 0;
        for (var i = 0; i < 256; i++)
        {
            j = (j + state[i] + key[i % key.Length]) & 0xFF;
            (state[i], state[j]) = (state[j], state[i]);
        }

        var output = new byte[data.Length];
        var x = 0;
        j = 0;
        for (var n = 0; n < data.Length; n++)
        {
            x = (x + 1) & 0xFF;
            j = (j + state[x]) & 0xFF;
            (state[x], state[j]) = (state[j], state[x]);
            var keystreamByte = state[(state[x] + state[j]) & 0xFF];
            output[n] = (byte)(data[n] ^ keystreamByte);
        }

        return output;
    }

    /// <summary>Encodes (Latin-1) and pads/truncates a real password to exactly 32 bytes per ISO 32000-1 7.6.3.3.</summary>
    private static byte[] EncodeAndPadRc4Password(string password)
    {
        var encoded = System.Text.Encoding.Latin1.GetBytes(password);
        var padded = new byte[32];
        var copyLength = Math.Min(encoded.Length, 32);
        encoded.AsSpan(0, copyLength).CopyTo(padded);
        if (copyLength < 32)
        {
            PasswordPadding.AsSpan(0, 32 - copyLength).CopyTo(padded.AsSpan(copyLength));
        }

        return padded;
    }

    /// <summary>Computes the Encrypt dictionary's <c>/O</c> entry per ISO 32000-1 Algorithm 3's encrypt direction.</summary>
    private static byte[] ComputeOwnerEntryRc4Algorithm3(int keyLengthBytes, int revision, byte[] paddedOwnerPasswordBytes, byte[] paddedUserPasswordBytes)
    {
        var digest = MD5.HashData(paddedOwnerPasswordBytes);
        if (revision >= 3)
        {
            for (var i = 0; i < 50; i++)
            {
                digest = MD5.HashData(digest.AsSpan(0, keyLengthBytes).ToArray());
            }
        }

        var ownerKey = digest.AsSpan(0, keyLengthBytes).ToArray();
        var result = Rc4(ownerKey, paddedUserPasswordBytes);

        if (revision >= 3)
        {
            for (var round = 1; round <= 19; round++)
            {
                var roundKey = new byte[ownerKey.Length];
                for (var i = 0; i < ownerKey.Length; i++)
                {
                    roundKey[i] = (byte)(ownerKey[i] ^ round);
                }

                result = Rc4(roundKey, result);
            }
        }

        return result;
    }

    /// <summary>Computes the file encryption key per ISO 32000-1 Algorithm 2, given an already-padded 32-byte password.</summary>
    private static byte[] ComputeFileKeyRc4Algorithm2(byte[] paddedPasswordBytes, byte[] oBytes, int permissions, byte[] idBytes, int keyLengthBytes, int revision)
    {
        using var input = new MemoryStream();
        input.Write(paddedPasswordBytes);
        input.Write(oBytes);
        input.Write([(byte)permissions, (byte)(permissions >> 8), (byte)(permissions >> 16), (byte)(permissions >> 24)]);
        input.Write(idBytes);

        var digest = MD5.HashData(input.ToArray());
        if (revision >= 3)
        {
            for (var i = 0; i < 50; i++)
            {
                digest = MD5.HashData(digest.AsSpan(0, keyLengthBytes).ToArray());
            }
        }

        return digest.AsSpan(0, keyLengthBytes).ToArray();
    }

    /// <summary>Computes the Encrypt dictionary's <c>/U</c> entry per ISO 32000-1 Algorithm 5 (revision 3/4).</summary>
    private static byte[] ComputeUserEntryRc4Algorithm45(byte[] fileKey, byte[] idBytes)
    {
        using var hashInput = new MemoryStream();
        hashInput.Write(PasswordPadding);
        hashInput.Write(idBytes);
        var result = MD5.HashData(hashInput.ToArray());
        result = Rc4(fileKey, result);
        for (var round = 1; round <= 19; round++)
        {
            var roundKey = new byte[fileKey.Length];
            for (var i = 0; i < fileKey.Length; i++)
            {
                roundKey[i] = (byte)(fileKey[i] ^ round);
            }

            result = Rc4(roundKey, result);
        }

        var padded = new byte[32];
        result.CopyTo(padded, 0);
        for (var i = 16; i < 32; i++)
        {
            padded[i] = (byte)(0xAA + i);
        }

        return padded;
    }

    /// <summary>Computes a per-object encryption key per ISO 32000-1 Algorithm 1 (RC4 only).</summary>
    private static byte[] ComputeObjectKeyRc4Algorithm1(byte[] fileKey, int objectNumber, int generation)
    {
        using var input = new MemoryStream();
        input.Write(fileKey);
        input.Write([(byte)objectNumber, (byte)(objectNumber >> 8), (byte)(objectNumber >> 16)]);
        input.Write([(byte)generation, (byte)(generation >> 8)]);

        var digest = MD5.HashData(input.ToArray());
        var keyLength = Math.Min(fileKey.Length + 5, 16);
        return digest.AsSpan(0, keyLength).ToArray();
    }

    /// <summary>
    ///     Builds an in-memory, single-page (<c>/MediaBox [0 0 100 100]</c>), classic-xref,
    ///     encrypted PDF: objects 1-3 are the Catalog/Pages/Page, object 4 is the RC4-encrypted
    ///     <c>/Contents</c> stream holding <paramref name="encryptedContentBytes"/> verbatim,
    ///     object 5 is the Encrypt dictionary (<paramref name="encryptDictBody"/>), and the
    ///     trailer declares <c>/Encrypt 5 0 R</c> plus a two-element <c>/ID</c> array (both
    ///     elements set to <paramref name="idBytes"/>).
    /// </summary>
    private static byte[] BuildEncryptedPdf(string encryptDictBody, byte[] idBytes, byte[] encryptedContentBytes)
    {
        var header = System.Text.Encoding.ASCII.GetBytes($"<< /Length {encryptedContentBytes.Length} >>\nstream\n");
        var footer = "\nendstream"u8.ToArray();
        var contentStreamBody = new byte[header.Length + encryptedContentBytes.Length + footer.Length];
        header.CopyTo(contentStreamBody, 0);
        encryptedContentBytes.CopyTo(contentStreamBody, header.Length);
        footer.CopyTo(contentStreamBody, header.Length + encryptedContentBytes.Length);

        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>"u8.ToArray(),
            contentStreamBody,
            System.Text.Encoding.ASCII.GetBytes(encryptDictBody),
        };

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        var offsets = new List<int>();
        for (var i = 0; i < bodies.Count; i++)
        {
            offsets.Add(buffer.Count);
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        var xrefOffset = buffer.Count;
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"xref\n0 {bodies.Count + 1}\n"));
        buffer.AddRange("0000000000 65535 f \n"u8.ToArray());
        foreach (var offset in offsets)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{offset:D10} 00000 n \n"));
        }

        var idHex = Convert.ToHexString(idBytes);
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes(
            $"trailer\n<< /Size {bodies.Count + 1} /Root 1 0 R /Encrypt 5 0 R /ID [<{idHex}> <{idHex}>] >>\nstartxref\n{xrefOffset}\n%%EOF\n"));
        return [.. buffer];
    }

    #endregion
}
