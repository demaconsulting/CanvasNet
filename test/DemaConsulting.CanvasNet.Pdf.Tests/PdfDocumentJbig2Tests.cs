using DemaConsulting.CanvasNet.Tests.Codecs;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Tests of the <c>JBIG2Decode</c> filter (ITU-T T.88, ISO 32000-1 section 7.4.7) as the page renderer paints it:
///     every stream is made by the test-only JBIG2 encoder, so each test knows the exact pixels the page must show.
/// </summary>
public class PdfDocumentJbig2Tests
{
    /// <summary>Proves that each coding of a generic region (every template, MMR, typical prediction) renders the encoded pixels, black as black.</summary>
    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void PdfDocument_Jbig2_GenericRegionEncodings_RenderEncodedPixels(int template, bool typical)
    {
        // Arrange: template -1 stands for MMR
        const int width = 61;
        const int height = 43;
        var pixels = Jbig2Harness.Picture(width, height);
        var options = new Jbig2TestEncoder.RegionOptions(Mmr: template < 0, Template: Math.Max(template, 0), Typical: typical);
        var pdf = Jbig2Harness.Pdf(width, height, Jbig2Harness.ImageEntries(width, height), Jbig2Harness.Stream(pixels, width, height, options));

        // Act / Assert
        CcittHarness.AssertRenders(pdf, Jbig2Harness.Expected(pixels, width, height));
    }

    /// <summary>Proves that <c>/JBIG2Globals</c> (here itself Flate-compressed) supplies segments decoded before the image's own.</summary>
    [Fact]
    public void PdfDocument_Jbig2_Globals_AreDecodedBeforeTheImageSegments()
    {
        // Arrange: the page information and the first region are global; the image holds a second region XORed over it
        const int width = 40;
        const int height = 20;
        var first = Jbig2Harness.Picture(width, height, "text");
        var second = Jbig2Harness.Picture(width, height, "stripes");
        byte[] globals =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(width, height)),
            .. Jbig2TestEncoder.Segment(1, 38, Jbig2TestEncoder.GenericRegion(first, width, height, new Jbig2TestEncoder.RegionOptions())),
        ];
        var data = Jbig2TestEncoder.Segment(2, 38, Jbig2TestEncoder.GenericRegion(second, width, height, new Jbig2TestEncoder.RegionOptions(Operator: 2)));
        var expected = first.Zip(second, (a, b) => (byte)(a ^ b)).ToArray();
        var pdf = Jbig2Harness.Pdf(
            width, height, Jbig2Harness.ImageEntries(width, height, decodeParms: "/JBIG2Globals 6 0 R"), data, PdfImageFixture.Flate(globals), "/Filter /FlateDecode");

        // Act / Assert
        CcittHarness.AssertRenders(pdf, Jbig2Harness.Expected(expected, width, height));
    }

    /// <summary>Proves that a <c>/JBIG2Globals</c> that is not a stream, or whose data is damaged, skips the image with a note.</summary>
    [Theory]
    [InlineData("/JBIG2Globals 7")]
    [InlineData("/JBIG2Globals 6 0 R")]
    public void PdfDocument_Jbig2_BadGlobals_SkipTheImage(string decodeParms)
    {
        // Arrange: object 6 holds bytes that are not segments
        var pixels = Jbig2Harness.Picture(24, 12);
        var pdf = Jbig2Harness.Pdf(24, 12, Jbig2Harness.ImageEntries(24, 12, decodeParms: decodeParms), Jbig2Harness.Stream(pixels, 24, 12), [1, 2, 3]);

        // Act / Assert
        CcittHarness.AssertRenderSkipped(pdf, 24, 12);
    }

    /// <summary>Proves that <c>/Decode [1 0]</c> inverts the picture and that an image mask paints black where the picture is black.</summary>
    [Theory]
    [InlineData("decode")]
    [InlineData("mask")]
    public void PdfDocument_Jbig2_DecodeAndImageMask_ApplyPolarity(string kind)
    {
        // Arrange
        const int width = 37;
        const int height = 21;
        var look = kind == "decode" ? CcittLook.Inverted : CcittLook.Stencil;
        var pixels = Jbig2Harness.Picture(width, height);
        var pdf = kind == "decode"
            ? Jbig2Harness.PdfOf(pixels, width, height, extra: "/Decode [1 0]")
            : Jbig2Harness.PdfOf(pixels, width, height, imageMask: true);

        // Act / Assert
        CcittHarness.AssertRenders(pdf, Jbig2Harness.Expected(pixels, width, height), look);
    }

    /// <summary>Proves that an <c>/Indexed</c> image takes the JBIG2 pixels as palette indices: black is index 0, white index 1.</summary>
    [Fact]
    public void PdfDocument_Jbig2_IndexedColorSpace_UsesPixelsAsIndices()
    {
        // Arrange: a two-entry palette, red then blue
        const int width = 16;
        const int height = 8;
        var pixels = Jbig2Harness.Picture(width, height);
        var pdf = Jbig2Harness.Pdf(
            width,
            height,
            $"/Width {width} /Height {height} /ColorSpace [/Indexed /DeviceRGB 1 <FF00000000FF>] /BitsPerComponent 1 /Filter /JBIG2Decode",
            Jbig2Harness.Stream(pixels, width, height));

        // Act
        using var outcome = PdfRenderOutcome.Render(pdf, width, height);

        // Assert
        Assert.Empty(outcome.Notes);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var expected = pixels[(y * width) + x] == 1 ? new Canvas.Rgba32(255, 0, 0, 255) : new Canvas.Rgba32(0, 0, 255, 255);
                Assert.Equal(expected, outcome.Surface[x, y]);
            }
        }
    }

    /// <summary>Proves that a page smaller than the declared size is accepted at its own size, and a larger one is rejected.</summary>
    [Fact]
    public void PdfDocument_Jbig2_PageSize_IsBoundedByTheDeclaredSize()
    {
        // Arrange: a 16 x 8 page in an image declared 16 x 16, and a 32 x 8 page in one declared 16 x 8
        var small = Jbig2Harness.Picture(16, 8);
        var large = Jbig2Harness.Picture(32, 8);
        var smaller = Jbig2Harness.Pdf(16, 16, Jbig2Harness.ImageEntries(16, 16), Jbig2Harness.Stream(small, 16, 8));
        var larger = Jbig2Harness.Pdf(16, 8, Jbig2Harness.ImageEntries(16, 8), Jbig2Harness.Stream(large, 32, 8));

        // Act
        using var accepted = PdfRenderOutcome.Render(smaller, 16, 16);

        // Assert
        Assert.Empty(accepted.Notes);
        CcittHarness.AssertRenderSkipped(larger, 16, 8);
    }

    /// <summary>Proves that committed streams whose bitmaps came from independent decoders render and decode to those bitmaps, globals included.</summary>
    [Theory]
    [InlineData("generic-t0")]
    [InlineData("tpgd-t2")]
    [InlineData("mmr-text")]
    [InlineData("striped")]
    [InlineData("unknown-length-ffac")]
    [InlineData("page-white-xnor")]
    [InlineData("globals")]
    public void PdfDocument_Jbig2_IndependentlyDecodedFixtures_RenderTheOracleBitmaps(string name)
    {
        // Arrange: the PDF holds the committed stream (and globals) at the size of the expected bitmap
        var directory = Path.Combine(AppContext.BaseDirectory, "Jbig2Fixtures");
        var stream = File.ReadAllBytes(Path.Combine(directory, name + ".jb2"));
        var globalsPath = Path.Combine(directory, name + ".globals.jb2");
        var globals = File.Exists(globalsPath) ? File.ReadAllBytes(globalsPath) : null;
        var pbm = File.ReadAllBytes(Path.Combine(directory, name + ".pbm"));
        var newlines = 0;
        var offset = 0;
        while (newlines < 2)
        {
            newlines += pbm[offset++] == (byte)'\n' ? 1 : 0;
        }

        var size = System.Text.Encoding.ASCII.GetString(pbm[3..(offset - 1)]).Split(' ');
        var width = int.Parse(size[0], System.Globalization.CultureInfo.InvariantCulture);
        var height = int.Parse(size[1], System.Globalization.CultureInfo.InvariantCulture);
        var stride = (width + 7) / 8;
        var expected = CcittHarness.Fill(width, height, (x, y) => ((pbm[offset + (y * stride) + (x >> 3)] >> (7 - (x & 7))) & 1) == 1);
        var decodeParms = globals is null ? string.Empty : "/JBIG2Globals 6 0 R";
        var pdf = Jbig2Harness.Pdf(width, height, Jbig2Harness.ImageEntries(width, height, decodeParms: decodeParms), stream, globals);

        // Act / Assert: the renderer and the image decoder both give the oracle's bitmap
        CcittHarness.AssertRenders(pdf, expected);
        CcittHarness.AssertDecodes(pdf, expected);
    }

    /// <summary>Proves that a JBIG2 image whose arithmetic data is cut short is skipped as malformed, not painted as noise.</summary>
    [Fact]
    public void PdfDocument_Jbig2_CutShortArithmeticData_SkipsTheImage()
    {
        // Arrange: a noise region whose coded data keeps only a few bytes, in a consistent segment
        var pixels = Jbig2Harness.Picture(64, 64, "alternating");
        for (var i = 0; i < pixels.Length; i += 3)
        {
            pixels[i] ^= 1;
        }

        var region = Jbig2TestEncoder.GenericRegion(pixels, 64, 64, new Jbig2TestEncoder.RegionOptions());
        byte[] data =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(64, 64)),
            .. Jbig2TestEncoder.Segment(1, 38, region[..(18 + 8 + 12)]),
        ];
        var pdf = Jbig2Harness.Pdf(64, 64, Jbig2Harness.ImageEntries(64, 64), data);

        // Act / Assert
        CcittHarness.AssertRenderSkipped(pdf, 64, 64);
    }

    /// <summary>Proves that a JBIG2 feature beyond the supported segments (here a pattern dictionary of a halftone image) is noted as an unsupported feature that names the segment type.</summary>
    [Fact]
    public void PdfDocument_Jbig2_PatternDictionary_NotesTheUnsupportedSegmentType()
    {
        // Arrange: a page with a pattern dictionary and a halftone region, as a halftone encoder writes
        byte[] data =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(24, 12)),
            .. Jbig2TestEncoder.Segment(1, 16, [0, 0, 0, 0]),
            .. Jbig2TestEncoder.Segment(2, 22, [0, 0, 0, 0], referred: [1]),
        ];
        var pdf = Jbig2Harness.Pdf(24, 12, Jbig2Harness.ImageEntries(24, 12), data);

        // Act
        using var outcome = PdfRenderOutcome.Render(pdf, 24, 12);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("jbig2-segment-type-16", outcome.FirstCode);
        Assert.Equal(ImageSources.ImageDiagnosticSeverity.Unsupported, outcome.FirstSeverity);
        Assert.Contains("JBIG2 segment type 16 (pattern dictionary) is not supported.", outcome.Notes[0].Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Proves that symbol dictionary, text region and refinement streams (the committed known-answer fixtures, whose expected
    ///     bitmaps independent decoders produced), with and without <c>/JBIG2Globals</c> dictionaries, render those bitmaps.
    /// </summary>
    [Theory]
    [InlineData("sym-arith-t0")]
    [InlineData("huff-mmr")]
    [InlineData("text-refine-t0")]
    [InlineData("dict-aggregate-t0")]
    [InlineData("huff-custom-tables")]
    [InlineData("refine-region-intermediate-text")]
    [InlineData("text-global-dictionary")]
    [InlineData("dict-inputs-export")]
    public void PdfDocument_Jbig2_TextFixtures_RenderTheOracleBitmaps(string name)
    {
        // Arrange
        var fixture = Jbig2Harness.Fixture(name);
        var entries = Jbig2Harness.ImageEntries(fixture.Width, fixture.Height, decodeParms: fixture.Globals is null ? string.Empty : "/JBIG2Globals 6 0 R");
        var pdf = Jbig2Harness.Pdf(fixture.Width, fixture.Height, entries, fixture.Stream, fixture.Globals);

        // Act / Assert
        CcittHarness.AssertRenders(pdf, fixture.Expected);
    }

    /// <summary>Proves that damaged JBIG2 data, a multi-component color space and a second filter each skip the image with the matching note.</summary>
    [Theory]
    [InlineData("damaged", "pdf-image-malformed")]
    [InlineData("rgb", "pdf-jbig2-colorspace")]
    [InlineData("two filters", "pdf-image-malformed")]
    public void PdfDocument_Jbig2_UnusableImages_AreSkippedWithANote(string scenario, string code)
    {
        // Arrange
        var pixels = Jbig2Harness.Picture(24, 12);
        var stream = Jbig2Harness.Stream(pixels, 24, 12);
        var pdf = scenario switch
        {
            "damaged" => Jbig2Harness.Pdf(24, 12, Jbig2Harness.ImageEntries(24, 12), stream[..(stream.Length - 40)]),
            "rgb" => Jbig2Harness.Pdf(24, 12, "/Width 24 /Height 12 /ColorSpace /DeviceRGB /BitsPerComponent 1 /Filter /JBIG2Decode", stream),
            _ => Jbig2Harness.Pdf(24, 12, "/Width 24 /Height 12 /ColorSpace /DeviceGray /BitsPerComponent 1 /Filter [/CCITTFaxDecode /JBIG2Decode]", stream),
        };

        // Act
        using var outcome = PdfRenderOutcome.Render(pdf, 24, 12);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal(code, outcome.FirstCode);
    }

    /// <summary>Proves that an inline image with the <c>JBIG2Decode</c> filter (it cannot name globals) is decoded like an image XObject.</summary>
    [Fact]
    public void PdfDocument_Jbig2_InlineImage_RendersEncodedPixels()
    {
        // Arrange: the content stream holds the image's data as hexadecimal between ID and EI (ASCIIHexDecode, then JBIG2Decode)
        const int width = 24;
        const int height = 12;
        var pixels = Jbig2Harness.Picture(width, height);
        var hex = Convert.ToHexString(Jbig2Harness.Stream(pixels, width, height));
        var content = $"{width} 0 0 {height} 0 0 cm BI /W {width} /H {height} /CS /G /BPC 1 /F [/AHx /JBIG2Decode] ID {hex}>\nEI";
        var pdf = PdfImageFixture.Pdf(content, "<< >>");

        // Act: the 100 x 100 page shows the image in its bottom left corner at one pixel per point
        using var outcome = PdfRenderOutcome.Render(pdf, 100, 100);

        // Assert
        Assert.Empty(outcome.Notes);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var expected = pixels[(y * width) + x] == 1 ? new Canvas.Rgba32(0, 0, 0, 255) : new Canvas.Rgba32(255, 255, 255, 255);
                Assert.Equal(expected, outcome.Surface[x, 100 - height + y]);
            }
        }
    }
}
