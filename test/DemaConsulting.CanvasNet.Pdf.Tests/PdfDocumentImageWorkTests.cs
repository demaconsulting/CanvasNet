using System.Text;
using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Tests of the render-wide bound on the work inline images and stencil masks may do (see
///     <c>PdfDocument.MaxImageWork</c>): a Form or glyph procedure that draws an inline image many times decodes it once
///     and is charged its pixels at each draw, a stencil is charged its painted region and its declared size before
///     anything is allocated, and a large stencil region is painted in bands. The assertions are deterministic measures
///     (work units charged, decode counts, limit errors, pixels), never time or memory.
/// </summary>
public class PdfDocumentImageWorkTests
{
    private static readonly PdfRenderOptions Transparent = new() { BackgroundColor = default };

    /// <summary>The 10 x 10 8-bit gray inline image (100 bytes) the repeated-draw tests use.</summary>
    private static readonly string TenByTenImage =
        $"BI /W 10 /H 10 /CS /G /BPC 8 /F /AHx ID {new string('8', 200)}> EI";

    /// <summary>Opens the PDF, configures the document, renders it at <paramref name="size"/> pixels square and reports the measures.</summary>
    private static (long Work, int Decodes, Surface Surface) RenderWith(byte[] pdf, Action<PdfDocument>? configure = null, int size = 100)
    {
        using var stream = new MemoryStream(pdf);
        using var document = PdfDocument.Open(stream);
        configure?.Invoke(document);
        var surface = document.Render(0, size, size, Transparent);
        return (document.LastRenderImageWork, document.InlineImageDecodeCount, surface);
    }

    /// <summary>Builds a page that shows a Type 3 font's glyph <paramref name="count"/> times; the glyph procedure draws <see cref="TenByTenImage"/>.</summary>
    private static byte[] Type3Pdf(int count)
    {
        var glyph = PdfImageFixture.Stream(string.Empty, Encoding.ASCII.GetBytes($"80 0 d0 q 80 0 0 80 0 0 cm {TenByTenImage} Q"));
        var font =
            "<< /Type /Font /Subtype /Type3 /FontBBox [0 0 80 80] /FontMatrix [0.1 0 0 0.1 0 0] /CharProcs << /a 6 0 R >> "
            + "/Encoding << /Type /Encoding /Differences [97 /a] >> /FirstChar 97 /LastChar 97 /Widths [80] >>";
        return PdfImageFixture.Pdf(
            $"BT /F1 0.1 Tf 0 50 Td ({new string('a', count)}) Tj ET",
            "<< /Font << /F1 5 0 R >> >>",
            Encoding.ASCII.GetBytes(font),
            glyph);
    }

    /// <summary>Builds a page that draws a Form <paramref name="count"/> times; the Form draws <see cref="TenByTenImage"/>.</summary>
    private static byte[] FormPdf(int count)
    {
        var form = PdfImageFixture.Stream(
            "/Type /XObject /Subtype /Form /BBox [0 0 100 100]", Encoding.ASCII.GetBytes($"q 10 0 0 10 0 0 cm {TenByTenImage} Q"));
        return PdfImageFixture.Pdf(
            string.Concat(Enumerable.Repeat("/Fm0 Do ", count)), "<< /XObject << /Fm0 5 0 R >> >>", form);
    }

    /// <summary>Proves that a stencil is charged its painted region before it is decoded: a malformed stencil is skipped, yet its region is spent, and one that would not fit the limit fails the render.</summary>
    [Fact]
    public void PdfDocument_Images_MalformedStencilCoveringPage_ChargesRegionBeforeDecoding()
    {
        // Arrange: a stencil with a /ColorSpace is malformed (skipped) and covers the 100 x 100 page: a 10,000 pixel region
        var pdf = StencilPdfWith("100 0 0 100 0 0 cm", "/Width 8 /Height 8 /ImageMask true /BitsPerComponent 1 /ColorSpace /DeviceGray");

        // Act
        var (work, _, surface) = RenderWith(pdf);
        surface.Dispose();

        // Assert: the region and the declared 64 pixels were charged although nothing was decoded; a limit below the region fails first
        Assert.Equal(10_000 + 64, work);
        var exception = Assert.Throws<InvalidDataException>(() => RenderWith(pdf, d => d.MaxImageWork = 5_000));
        Assert.Contains("image work units", exception.Message);

        // The spent limit is told from unreadable content by the public type of the inner exception
        var limit = Assert.IsType<PdfRenderLimitException>(exception.InnerException);
        Assert.Equal(PdfRenderLimitException.LimitCode, limit.Code);
        Assert.Equal("pdf-render-limit-exceeded", limit.Code);
    }

    /// <summary>Proves that a stencil wholly outside the page is neither charged nor decoded.</summary>
    [Fact]
    public void PdfDocument_Images_StencilOutsideThePage_IsNotChargedOrDecoded()
    {
        // Arrange: the 100 x 100 page, the stencil at (500, 500)
        var pdf = StencilPdf("8 0 0 8 500 500 cm");

        // Act
        var (work, _, surface) = RenderWith(pdf);

        // Assert
        using (surface)
        {
            Assert.Equal(0, work);
            Assert.True(surface.IsBlank());
        }
    }

    /// <summary>Proves that the declared size is read through indirect references: a huge indirect size is refused by the limit.</summary>
    [Fact]
    public void PdfDocument_Images_StencilWithIndirectHugeSize_ThrowsBeforeDecoding()
    {
        // Arrange: /Width 6 0 R and /Height 7 0 R, both 20000
        var pdf = PdfImageFixture.Pdf(
            "1 0 0 rg q 100 0 0 100 0 0 cm /Im0 Do Q",
            "<< /XObject << /Im0 5 0 R >> >>",
            PdfImageFixture.Image("/Width 6 0 R /Height 7 0 R /ImageMask true /BitsPerComponent 1", [0x00]),
            "20000"u8.ToArray(),
            "20000"u8.ToArray());

        // Act and assert
        var exception = Assert.Throws<InvalidDataException>(() => RenderWith(pdf));
        Assert.Contains("image work units", exception.Message);
    }

    /// <summary>Proves that a size that cannot be resolved charges nothing and the stencil is skipped as malformed.</summary>
    [Fact]
    public void PdfDocument_Images_StencilWithUnresolvableSize_IsSkippedWithNote()
    {
        // Arrange
        var pdf = PdfImageFixture.Pdf(
            "1 0 0 rg q 100 0 0 100 0 0 cm /Im0 Do Q",
            "<< /XObject << /Im0 5 0 R >> >>",
            PdfImageFixture.Image("/Width 99 0 R /Height 8 /ImageMask true /BitsPerComponent 1", [0x00]));

        // Act
        using var outcome = PdfRenderOutcome.Render(pdf);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
    }

    /// <summary>Proves that the bytes of an inline image PdfKit decoded are charged even when the image is then rejected (JPXDecode), and that this can spend the limit.</summary>
    [Fact]
    public void PdfDocument_Images_RejectedInlineImage_ChargesItsDecodedBytes()
    {
        // Arrange: 1 declared pixel and 4 decoded bytes that stop before the JPXDecode filter
        var pdf = PdfImageFixture.Pdf("q 10 0 0 10 0 0 cm BI /W 1 /H 1 /CS /RGB /BPC 8 /F [/AHx /JPXDecode] ID 00000000> EI Q", "<< >>");

        // Act
        var (work, decodes, surface) = RenderWith(pdf);
        surface.Dispose();

        // Assert
        Assert.Equal(1, decodes);
        Assert.Equal(1 + 4, work);
        var exception = Assert.Throws<InvalidDataException>(() => RenderWith(pdf, d => d.MaxImageWork = 4));
        Assert.Contains("image work units", exception.Message);
    }

    /// <summary>Proves that the decode counter and the image work belong to one render: rendering again starts them from zero.</summary>
    [Fact]
    public void PdfDocument_Images_RenderingTwice_ResetsTheRenderScopedCounters()
    {
        // Arrange
        using var stream = new MemoryStream(FormPdf(5));
        using var document = PdfDocument.Open(stream);

        // Act and assert: each render decodes the image once and does the same work
        using (document.Render(0, 100, 100, Transparent))
        {
            Assert.Equal(1, document.InlineImageDecodeCount);
            Assert.Equal((5 * 100) + 100, document.LastRenderImageWork);
        }

        using (document.Render(0, 100, 100, Transparent))
        {
            Assert.Equal(1, document.InlineImageDecodeCount);
            Assert.Equal((5 * 100) + 100, document.LastRenderImageWork);
        }
    }

    /// <summary>Builds a page that draws the 8 x 8 checker stencil through <paramref name="matrix"/> in red.</summary>
    private static byte[] StencilPdf(string matrix) =>
        StencilPdfWith(matrix, "/Width 8 /Height 8 /ImageMask true /BitsPerComponent 1");

    /// <summary>Builds a page that draws a stencil XObject with the given entries (and the 8 x 8 checker's data) through <paramref name="matrix"/> in red.</summary>
    private static byte[] StencilPdfWith(string matrix, string entries) =>
        PdfImageFixture.Pdf(
            $"1 0 0 rg q {matrix} /Im0 Do Q",
            "<< /XObject << /Im0 5 0 R >> >>",
            PdfImageFixture.Image(entries, [0xAA, 0x55, 0xAA, 0x55, 0xAA, 0x55, 0xAA, 0x55]));

    /// <summary>Proves that a Type 3 glyph that draws an inline image, shown 50 times, decodes the image once and charges its pixels at each draw.</summary>
    [Fact]
    public void PdfDocument_Images_InlineImageInRepeatedType3Glyph_DecodesOnceAndChargesEachDraw()
    {
        // Act: 50 draws of a 100 pixel image, 100 decoded bytes once
        var (work, decodes, surface) = RenderWith(Type3Pdf(50));
        surface.Dispose();

        // Assert
        Assert.Equal(1, decodes);
        Assert.Equal((50 * 100) + 100, work);
    }

    /// <summary>Proves that a Form that draws an inline image, drawn 30 times, decodes the image once and charges its pixels at each draw.</summary>
    [Fact]
    public void PdfDocument_Images_InlineImageInRepeatedForm_DecodesOnceAndChargesEachDraw()
    {
        // Act
        var (work, decodes, surface) = RenderWith(FormPdf(30));
        surface.Dispose();

        // Assert
        Assert.Equal(1, decodes);
        Assert.Equal((30 * 100) + 100, work);
    }

    /// <summary>Proves that repeating an inline image past the render's image work limit fails the render, and stays under it just below.</summary>
    [Fact]
    public void PdfDocument_Images_InlineImageRepeatedPastImageWorkLimit_ThrowsInvalidDataException()
    {
        // Arrange: the 50 draws need 5,100 units
        var pdf = Type3Pdf(50);

        // Act and assert
        var exception = Assert.Throws<InvalidDataException>(() => RenderWith(pdf, d => d.MaxImageWork = 5_000));
        Assert.Contains("image work units", exception.Message);
        var (work, _, surface) = RenderWith(pdf, d => d.MaxImageWork = 5_100);
        surface.Dispose();
        Assert.Equal(5_100, work);
    }

    /// <summary>Proves that an inline image that declares a huge size is refused by the limit before it is decoded.</summary>
    [Fact]
    public void PdfDocument_Images_InlineImageDeclaringHugeSize_ThrowsBeforeDecoding()
    {
        // Arrange: 20,000 x 20,000 declared pixels, 1 byte of data
        var pdf = PdfImageFixture.Pdf("q 10 0 0 10 0 0 cm BI /W 20000 /H 20000 /CS /G /BPC 8 /F /AHx ID 00> EI Q", "<< >>");

        // Act and assert
        var exception = Assert.Throws<InvalidDataException>(() => RenderWith(pdf));
        Assert.Contains("image work units", exception.Message);
    }

    /// <summary>Proves that a stencil XObject that declares a huge size is refused by the limit before it is decoded or allocated.</summary>
    [Fact]
    public void PdfDocument_Images_StencilDeclaringHugeSize_ThrowsBeforeDecoding()
    {
        // Arrange
        var pdf = PdfImageFixture.Pdf(
            "1 0 0 rg q 100 0 0 100 0 0 cm /Im0 Do Q",
            "<< /XObject << /Im0 5 0 R >> >>",
            PdfImageFixture.Image("/Width 20000 /Height 20000 /ImageMask true /BitsPerComponent 1", [0x00]));

        // Act and assert
        var exception = Assert.Throws<InvalidDataException>(() => RenderWith(pdf));
        Assert.Contains("image work units", exception.Message);
    }

    /// <summary>Proves that a small stencil on a large render target is charged for its own region only, not the page.</summary>
    [Fact]
    public void PdfDocument_Images_SmallStencilOnLargePage_ChargesOnlyItsRegion()
    {
        // Arrange: 8 x 8 points at 10 pixels per point is 80 x 80 pixels on a 1,000 x 1,000 pixel page
        var pdf = StencilPdf("8 0 0 8 10 10 cm");

        // Act
        var (work, _, surface) = RenderWith(pdf, size: 1000);
        surface.Dispose();

        // Assert: the 64 pixel stencil plus its 84 x 84 region (the footprint and a 2 pixel margin), a small part of 1,000,000
        Assert.Equal(64 + (84 * 84), work);
    }

    /// <summary>Proves that a stencil whose painted region is larger than the remaining image work fails the render.</summary>
    [Fact]
    public void PdfDocument_Images_StencilRegionPastImageWorkLimit_ThrowsInvalidDataException()
    {
        // Arrange: the stencil covers the whole 100 x 100 page: 64 declared pixels and a 10,000 pixel region
        var pdf = StencilPdf("100 0 0 100 0 0 cm");

        // Act and assert
        var exception = Assert.Throws<InvalidDataException>(() => RenderWith(pdf, d => d.MaxImageWork = 5_000));
        Assert.Contains("image work units", exception.Message);
        var (work, _, surface) = RenderWith(pdf, d => d.MaxImageWork = 100_000);
        surface.Dispose();
        Assert.Equal(64 + 10_000, work);
    }

    /// <summary>Proves that painting a stencil in many small bands gives exactly the pixels of painting it at once for an axis-aligned placement.</summary>
    [Theory]
    [InlineData("80 0 0 80 10 10 cm")]
    [InlineData("8 0 0 8 10 10 cm")]
    public void PdfDocument_Images_StencilPaintedInBands_MatchesPaintingAtOnce(string matrix)
    {
        // Arrange
        var pdf = StencilPdf(matrix);

        // Act: one band holds the whole region; the other holds at most 100 pixels, so a region of 80 pixels or more is one row per band
        var (_, _, once) = RenderWith(pdf);
        var (_, _, banded) = RenderWith(pdf, d => d.StencilBandPixels = 100);

        // Assert
        using (once)
        using (banded)
        {
            Assert.True(once.PaintedPixels() > 0);
            Assert.Equal(0, DifferingPixels(once, banded));
        }
    }

    /// <summary>
    ///     Proves that banding changes a rotated stencil at most by rounding noise: the band's origin shifts the float
    ///     rounding of the inverse mapping, which moves an alpha by one level and can flip a pixel exactly on the hard edge.
    /// </summary>
    [Fact]
    public void PdfDocument_Images_RotatedStencilPaintedInBands_DiffersOnlyByRoundingNoise()
    {
        // Arrange
        var pdf = StencilPdf("30 30 -30 30 50 20 cm");

        // Act
        var (_, _, once) = RenderWith(pdf);
        var (_, _, banded) = RenderWith(pdf, d => d.StencilBandPixels = 100);

        // Assert: no pixel differs by more than one level except a few on the hard edge (the diamond's border is about 170 pixels long)
        using (once)
        using (banded)
        {
            Assert.True(once.PaintedPixels() > 500);
            Assert.True(DifferingPixels(once, banded, 1) <= 40, $"{DifferingPixels(once, banded, 1)} pixels differ by more than one level");
        }
    }

    /// <summary>Counts the pixels at which two equally sized surfaces differ by more than <paramref name="tolerance"/> in any channel.</summary>
    private static int DifferingPixels(Surface a, Surface b, int tolerance = 0)
    {
        var count = 0;
        for (var y = 0; y < a.Height; y++)
        {
            for (var x = 0; x < a.Width; x++)
            {
                var p = a[x, y];
                var q = b[x, y];
                if (Math.Abs(p.R - q.R) > tolerance || Math.Abs(p.G - q.G) > tolerance
                    || Math.Abs(p.B - q.B) > tolerance || Math.Abs(p.A - q.A) > tolerance)
                {
                    count++;
                }
            }
        }

        return count;
    }
}
