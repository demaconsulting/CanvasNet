using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.ImageSources;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Unit-level tests of the skip-and-continue behavior of <see cref="PdfDocument"/>: an object this library's own
///     readers cannot read (a font, an image, a shading, a pattern, a color space, a soft mask) is left out and noted
///     in <c>PdfDocument.RenderNotes</c> while the rest of the page is painted, and a spent resource limit is never
///     skipped. The notes are internal; <see cref="PdfImageSource"/> reports them as diagnostics (see
///     <see cref="PdfImageSourceTests"/>).
/// </summary>
public class PdfDocumentRenderNotesTests
{
    /// <summary>The transparent background every test renders over, so an unpainted pixel is <see langword="default"/>.</summary>
    private static readonly PdfRenderOptions Transparent = new() { BackgroundColor = new Rgba32(0, 0, 0, 0) };

    /// <summary>The page size in points and pixels: pixel <c>(x, y)</c> covers the point <c>(x, 100 - y)</c>.</summary>
    private const int PageSize = 100;

    /// <summary>Builds a one-page, 100 x 100 point PDF with the given content stream, resources and extra objects (from object 5).</summary>
    private static byte[] BuildPdf(string content, string resources, params byte[][] extraBodies)
    {
        var contentBytes = Encoding.ASCII.GetBytes(content);
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"u8.ToArray(),
            Encoding.ASCII.GetBytes(
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {PageSize} {PageSize}] /Contents 4 0 R /Resources << {resources} >> >>"),
            Stream($"<< /Length {contentBytes.Length} >>", contentBytes),
        };
        bodies.AddRange(extraBodies);

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        var offsets = new List<int>();
        for (var i = 0; i < bodies.Count; i++)
        {
            offsets.Add(buffer.Count);
            buffer.AddRange(Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        var xrefOffset = buffer.Count;
        buffer.AddRange(Encoding.ASCII.GetBytes($"xref\n0 {bodies.Count + 1}\n0000000000 65535 f \n"));
        foreach (var offset in offsets)
        {
            buffer.AddRange(Encoding.ASCII.GetBytes($"{offset:D10} 00000 n \n"));
        }

        buffer.AddRange(Encoding.ASCII.GetBytes(
            $"trailer\n<< /Size {bodies.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n"));
        return [.. buffer];
    }

    /// <summary>Builds a stream object body from a dictionary (without <c>/Length</c>) and its raw data.</summary>
    private static byte[] Stream(string dictionary, byte[] data)
    {
        var buffer = new List<byte>();
        buffer.AddRange(Encoding.ASCII.GetBytes(dictionary + "\nstream\n"));
        buffer.AddRange(data);
        buffer.AddRange("\nendstream"u8.ToArray());
        return [.. buffer];
    }

    /// <summary>Builds an unfiltered 8-bit image XObject body whose samples are <paramref name="samples"/>.</summary>
    private static byte[] Image(int width, int height, string colorSpace, byte[] samples, string extra = "") =>
        Stream(
            $"<< /Type /XObject /Subtype /Image /Width {width} /Height {height} /ColorSpace {colorSpace} " +
            $"/BitsPerComponent 8 {extra} /Length {samples.Length} >>",
            samples);

    /// <summary>Builds an image XObject the readers cannot decode: it declares a bit depth that is not supported.</summary>
    private static byte[] UnsupportedImage(int bitsPerComponent = 3) =>
        Stream(
            $"<< /Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent {bitsPerComponent} /Length 4 >>",
            [1, 2, 3, 4]);

    /// <summary>Gets the center pixel of the 20 x 20 square whose lower-left corner is at the point <c>(x, y)</c>.</summary>
    private static Rgba32 SquareCenter(Surface surface, int x, int y) => surface[x + 10, PageSize - (y + 10)];

    /// <summary>
    ///     Proves a page with several unreadable objects renders the rest: an image with an unsupported bit depth, a
    ///     shading of an unsupported type and a font whose program cannot be loaded are left out, the squares
    ///     painted before, between and after them are painted, and each unreadable object is noted once.
    /// </summary>
    [Fact]
    public void PdfDocument_Render_SeveralUnreadableObjects_AreSkippedAndEveryOtherObjectIsPainted()
    {
        // Arrange: red square, broken image, blue square, broken shading, broken font text, green square
        var content =
            "1 0 0 rg 0 0 20 20 re f " +
            "q 20 0 0 20 30 0 cm /Im0 Do Q " +
            "0 0 1 rg 60 0 20 20 re f " +
            "/Sh1 sh " +
            "BT /F1 12 Tf 10 50 Td (Hello) Tj ET " +
            "0 1 0 rg 0 70 20 20 re f";
        var pdf = BuildPdf(
            content,
            "/XObject << /Im0 5 0 R >> /Shading << /Sh1 6 0 R >> /Font << /F1 7 0 R >>",
            UnsupportedImage(),
            "<< /ShadingType 8 >>"u8.ToArray(),
            "<< /Type /Font /Subtype /Type1 /BaseFont /Broken /FontDescriptor << /Type /FontDescriptor /FontFile3 8 0 R >> >>"u8.ToArray(),
            Stream("<< /Subtype /Type1C /Length 8 >>", "NOTAFONT"u8.ToArray()));
        using var stream = new MemoryStream(pdf);
        using var document = PdfDocument.Open(stream);

        // Act
        using var surface = document.Render(0, PageSize, PageSize, Transparent);

        // Assert: every readable object is painted ...
        Assert.Equal(new Rgba32(255, 0, 0, 255), SquareCenter(surface, 0, 0));
        Assert.Equal(new Rgba32(0, 0, 255, 255), SquareCenter(surface, 60, 0));
        Assert.Equal(new Rgba32(0, 255, 0, 255), SquareCenter(surface, 0, 70));

        // ... the image left its area untouched, and the shading and the text left no ink anywhere else
        Assert.Equal(default, SquareCenter(surface, 30, 0));
        Assert.Equal(default, SquareCenter(surface, 40, 40));
        Assert.Equal(default, surface[10, PageSize - 50]);

        // ... and each unreadable object is noted
        var notes = document.RenderNotes;
        Assert.Equal(3, notes.Count);
        Assert.Contains(notes, n => n.Code == "pdf-image-bitdepth-3" && n.Severity == ImageDiagnosticSeverity.Unsupported);
        Assert.Contains(notes, n => n.Code == "pdf-shading-type-8" && n.Severity == ImageDiagnosticSeverity.Unsupported);
        Assert.Contains(notes, n => n.Code == "pdf-font-fontfile3-unrecognized-shape");
    }

    /// <summary>Proves one unreadable font is noted once however many glyphs are shown with it, and its text is left out every time.</summary>
    [Fact]
    public void PdfDocument_Render_UnreadableFontShownManyTimes_IsNotedOnce()
    {
        // Arrange: three text runs with the same font whose embedded program cannot be loaded
        var pdf = BuildPdf(
            "BT /F1 12 Tf 10 50 Td (One) Tj 0 -20 Td (Two) Tj 0 -20 Td (Three) Tj ET",
            "/Font << /F1 5 0 R >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Broken /FontDescriptor << /Type /FontDescriptor /FontFile3 6 0 R >> >>"u8.ToArray(),
            Stream("<< /Subtype /Type1C /Length 8 >>", "NOTAFONT"u8.ToArray()));
        using var stream = new MemoryStream(pdf);
        using var document = PdfDocument.Open(stream);

        // Act
        using var surface = document.Render(0, PageSize, PageSize, Transparent);

        // Assert
        Assert.True(surface.IsBlank());
        Assert.Single(document.RenderNotes);
    }

    /// <summary>Proves the notes belong to one render: a following render of another page content starts with none.</summary>
    [Fact]
    public void PdfDocument_Render_Twice_NotesAreClearedForTheNextRender()
    {
        // Arrange
        var pdf = BuildPdf("q 20 0 0 20 0 0 cm /Im0 Do Q", "/XObject << /Im0 5 0 R >>", UnsupportedImage());
        using var stream = new MemoryStream(pdf);
        using var document = PdfDocument.Open(stream);

        // Act
        using var first = document.Render(0, PageSize, PageSize, Transparent);
        var afterFirst = document.RenderNotes;
        using var second = document.Render(0, 50, 50, Transparent);
        var afterSecond = document.RenderNotes;

        // Assert: the same single problem is noted for each render, not accumulated across them
        Assert.Single(afterFirst);
        Assert.Single(afterSecond);
    }

    /// <summary>Proves a page with nothing unreadable records no notes.</summary>
    [Fact]
    public void PdfDocument_Render_NothingUnreadable_RecordsNoNotes()
    {
        // Arrange
        var pdf = BuildPdf("0 0 1 rg 10 10 30 30 re f", string.Empty);
        using var stream = new MemoryStream(pdf);
        using var document = PdfDocument.Open(stream);

        // Act
        using var surface = document.Render(0, PageSize, PageSize, Transparent);

        // Assert
        Assert.Empty(document.RenderNotes);
    }

    /// <summary>
    ///     Proves the notes of one render are bounded: a page of more unreadable objects than the cap keeps only the first
    ///     <c>100</c>, so a hostile page cannot grow the list without limit.
    /// </summary>
    [Fact]
    public void PdfDocument_Render_MoreDistinctProblemsThanTheCap_KeepsOnlyTheFirstHundredNotes()
    {
        // Arrange: 150 images, each with its own unsupported bit depth (so each note differs)
        const int count = 150;
        var content = new StringBuilder();
        var resources = new StringBuilder("/XObject << ");
        var bodies = new List<byte[]>();
        for (var i = 0; i < count; i++)
        {
            content.Append(System.Globalization.CultureInfo.InvariantCulture, $"/Im{i} Do ");
            resources.Append(System.Globalization.CultureInfo.InvariantCulture, $"/Im{i} {5 + i} 0 R ");
            bodies.Add(UnsupportedImage(17 + i));
        }

        resources.Append(">>");
        using var stream = new MemoryStream(BuildPdf(content.ToString(), resources.ToString(), [.. bodies]));
        using var document = PdfDocument.Open(stream);

        // Act
        using var surface = document.Render(0, PageSize, PageSize, Transparent);

        // Assert
        Assert.Equal(100, document.RenderNotes.Count);
    }

    /// <summary>
    ///     Proves the first unsupported-feature note survives a full list: when more than <c>100</c> distinct warnings come
    ///     first, a later unsupported feature is still noted, so <see cref="PdfImageSource"/> with
    ///     <see cref="ImageSourceRequest.ThrowOnUnsupportedFeature"/> still stops at it instead of succeeding.
    /// </summary>
    [Fact]
    public void PdfDocument_Render_UnsupportedFeatureAfterTheCapIsFull_IsStillNotedAndStopsAStrictRequest()
    {
        // Arrange: 120 fonts, each with its own name and an embedded program that is not a font at all (shown once each,
        // so each adds a warning of its own that names it), then one image with an unsupported bit depth
        const int count = 120;
        var content = new StringBuilder();
        var resources = new StringBuilder("/Font << ");
        var bodies = new List<byte[]>();
        for (var i = 0; i < count; i++)
        {
            content.Append(System.Globalization.CultureInfo.InvariantCulture, $"BT /F{i} 12 Tf 10 50 Td (A) Tj ET ");
            resources.Append(System.Globalization.CultureInfo.InvariantCulture, $"/F{i} {5 + (2 * i)} 0 R ");
            bodies.Add(Encoding.ASCII.GetBytes(
                $"<< /Type /Font /Subtype /TrueType /BaseFont /Broken{i} /FontDescriptor << /Type /FontDescriptor /FontFile2 {6 + (2 * i)} 0 R >> >>"));
            bodies.Add(Stream("<< /Length 8 >>", "NOTAFONT"u8.ToArray()));
        }

        content.Append("q 20 0 0 20 0 0 cm /Im0 Do Q");
        resources.Append(System.Globalization.CultureInfo.InvariantCulture, $">> /XObject << /Im0 {5 + (2 * count)} 0 R >>");
        bodies.Add(UnsupportedImage());
        var pdf = BuildPdf(content.ToString(), resources.ToString(), [.. bodies]);
        using var stream = new MemoryStream(pdf);
        using var document = PdfDocument.Open(stream);

        // Act
        using var surface = document.Render(0, PageSize, PageSize, Transparent);

        // Assert: the list is full of warnings, and the unsupported feature is kept besides them
        var notes = document.RenderNotes;
        Assert.Equal(100, notes.Count(n => n.Severity == ImageDiagnosticSeverity.Warning));
        var unsupported = Assert.Single(notes, n => n.Severity == ImageDiagnosticSeverity.Unsupported);
        Assert.Equal("pdf-image-bitdepth-3", unsupported.Code);

        // ... so a caller that stops at an unsupported feature is told
        var request = new ImageSourceRequest
        {
            Href = "page.pdf",
            FileName = "page.pdf",
            Content = pdf,
            Budget = new ImageBudget(long.MaxValue),
            ThrowOnUnsupportedFeature = true,
        };
        var exception = Assert.Throws<Codecs.UnsupportedImageFeatureException>(() => new PdfImageSource().Render(request));
        Assert.Equal("pdf-image-bitdepth-3", exception.Feature);
    }

    /// <summary>
    ///     Proves an image soft mask that cannot be read is ignored (the image is painted as if it had no mask) and noted, while
    ///     a readable soft mask still limits the image.
    /// </summary>
    [Fact]
    public void PdfDocument_Render_UnreadableImageSoftMask_PaintsImageWithoutMask()
    {
        // Arrange: a red image with an /SMask that is an RGB (not gray) image, beside one with a gray half-transparent mask
        var rgbMask = Image(1, 1, "/DeviceRGB", [10, 10, 10]);
        var grayMask = Image(1, 1, "/DeviceGray", [0]);
        var unreadable = Image(1, 1, "/DeviceRGB", [255, 0, 0], "/SMask 5 0 R");
        var readable = Image(1, 1, "/DeviceRGB", [255, 0, 0], "/SMask 6 0 R");
        var pdf = BuildPdf(
            "q 20 0 0 20 0 0 cm /Im0 Do Q q 20 0 0 20 40 0 cm /Im1 Do Q",
            "/XObject << /Im0 7 0 R /Im1 8 0 R >>",
            rgbMask,
            grayMask,
            unreadable,
            readable);
        using var stream = new MemoryStream(pdf);
        using var document = PdfDocument.Open(stream);

        // Act
        using var surface = document.Render(0, PageSize, PageSize, Transparent);

        // Assert: the unreadable mask left the image opaque; the gray mask of 0 made the other image fully transparent
        Assert.Equal(new Rgba32(255, 0, 0, 255), SquareCenter(surface, 0, 0));
        Assert.Equal(0, SquareCenter(surface, 40, 0).A);
        var note = Assert.Single(document.RenderNotes);
        Assert.Equal("pdf-image-mask-malformed", note.Code);
    }

    /// <summary>
    ///     Proves an <c>ExtGState</c> soft mask whose group cannot be used paints the content as if no mask were set (the
    ///     specification gives no other fallback): the content is painted, not hidden by a mask that never took effect.
    /// </summary>
    [Fact]
    public void PdfDocument_Render_SoftMaskWithUnusableGroup_PaintsContentAsIfNoMask()
    {
        // Arrange: /G names a stream that is not a Form XObject
        var pdf = BuildPdf(
            "/GS1 gs 1 0 0 rg 0 0 20 20 re f",
            "/ExtGState << /GS1 << /SMask << /Type /Mask /S /Luminosity /G 5 0 R >> >> >>",
            Stream("<< /Subtype /Image /Length 1 >>", [0]));
        using var stream = new MemoryStream(pdf);
        using var document = PdfDocument.Open(stream);

        // Act
        using var surface = document.Render(0, PageSize, PageSize, Transparent);

        // Assert
        Assert.Equal(new Rgba32(255, 0, 0, 255), SquareCenter(surface, 0, 0));
        var note = Assert.Single(document.RenderNotes);
        Assert.Equal("pdf-soft-mask-malformed", note.Code);
        Assert.Equal(ImageDiagnosticSeverity.Warning, note.Severity);
        Assert.Contains("soft mask was ignored", note.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Proves a soft mask is resolved against the resources in effect where <c>gs</c> set it, not those of a transparency-group
    ///     Form drawn afterwards: the mask group has no <c>/Resources</c> and names a color space the page and the Form define
    ///     differently, so only the page's definition (a gray space, in which the mask group paints white) lets the Form's
    ///     content through.
    /// </summary>
    [Fact]
    public void PdfDocument_Render_SoftMaskWithoutResourcesSetInPageScope_UsesPageResourcesNotTheFormsOwn()
    {
        // Arrange: the Form (object 5) defines /CS1 as RGB, where the one-component color `1 sc` of the mask group (object 6) is
        // not a valid color (black, so the mask would hide the Form); the page defines /CS1 as gray, where it is white
        var formContent = "1 0 0 rg 0 0 20 20 re f";
        var form = Stream(
            "<< /Type /XObject /Subtype /Form /BBox [0 0 100 100] /Group << /S /Transparency >> " +
            $"/Resources << /ColorSpace << /CS1 /DeviceRGB >> >> /Length {formContent.Length} >>",
            Encoding.ASCII.GetBytes(formContent));
        var maskContent = "/CS1 cs 1 sc 0 0 100 100 re f";
        var maskGroup = Stream(
            $"<< /Type /XObject /Subtype /Form /BBox [0 0 100 100] /Group << /S /Transparency >> /Length {maskContent.Length} >>",
            Encoding.ASCII.GetBytes(maskContent));
        var pdf = BuildPdf(
            "/GS1 gs /Fm0 Do",
            "/ExtGState << /GS1 << /SMask << /Type /Mask /S /Luminosity /G 6 0 R >> >> >> " +
            "/ColorSpace << /CS1 /DeviceGray >> /XObject << /Fm0 5 0 R >>",
            form,
            maskGroup);
        using var stream = new MemoryStream(pdf);
        using var document = PdfDocument.Open(stream);

        // Act
        using var surface = document.Render(0, PageSize, PageSize, Transparent);

        // Assert: the mask is white everywhere, so the red square is painted
        Assert.Equal(new Rgba32(255, 0, 0, 255), SquareCenter(surface, 0, 0));
    }

    /// <summary>
    ///     Proves a transparency group whose geometry cannot be read (a malformed <c>/Matrix</c>) is painted as plain content,
    ///     without the group's isolation and effects, and noted: its content is not lost.
    /// </summary>
    [Fact]
    public void PdfDocument_Render_TransparencyGroupWithMalformedMatrix_PaintsContentWithoutGroupEffects()
    {
        // Arrange
        var form = Stream(
            "<< /Type /XObject /Subtype /Form /BBox [0 0 100 100] /Matrix [1 2] /Group << /S /Transparency >> /Length 24 >>",
            "1 0 0 rg 0 0 20 20 re f "u8.ToArray());
        var pdf = BuildPdf("/Fm0 Do", "/XObject << /Fm0 5 0 R >>", form);
        using var stream = new MemoryStream(pdf);
        using var document = PdfDocument.Open(stream);

        // Act
        using var surface = document.Render(0, PageSize, PageSize, Transparent);

        // Assert
        Assert.Equal(new Rgba32(255, 0, 0, 255), SquareCenter(surface, 0, 0));
        var note = Assert.Single(document.RenderNotes);
        Assert.Equal("pdf-group-malformed", note.Code);
    }

    /// <summary>
    ///     Proves an exhausted resource limit still fails the render even though objects that cannot be read are skipped: the
    ///     limit is not swallowed by the skip of the object it was met in (here, a tiling pattern whose cell nests graphics
    ///     states beyond the limit).
    /// </summary>
    [Fact]
    public void PdfDocument_Render_ResourceLimitInsideAPatternCell_StillFailsTheRender()
    {
        // Arrange
        var cell = Stream(
            "<< /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 10 10] /XStep 10 /YStep 10 /Resources << >> /Length 1200 >>",
            Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("q ", 400))));
        var pdf = BuildPdf("/Pattern cs /P1 scn 0 0 100 100 re f", "/Pattern << /P1 5 0 R >>", cell);
        using var stream = new MemoryStream(pdf);
        using var document = PdfDocument.Open(stream);

        // Act and assert: the exhausted limit is reported to the caller, as the documented exception
        var exception = Assert.Throws<InvalidDataException>(() => document.Render(0, PageSize, PageSize, Transparent));
        Assert.Contains("StateDepthExceeded", exception.Message, StringComparison.Ordinal);
    }
}
