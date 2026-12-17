using DemaConsulting.CanvasNet.Tests.Codecs;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Tests of the <c>JBIG2Decode</c> filter as <see cref="PdfImageDecoder"/> delivers it: the same pictures as
///     <see cref="PdfDocumentJbig2Tests"/>, asserted on the PNG, the status, the reason code and the conversions.
/// </summary>
public class PdfImageDecoderJbig2Tests
{
    /// <summary>Proves that every coding of a generic region decodes to the encoded pixels.</summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void PdfImageDecoder_Decode_Jbig2GenericRegion_DecodesExpectedPixels(int template)
    {
        // Arrange: template -1 stands for MMR
        const int width = 53;
        const int height = 29;
        var pixels = Jbig2Harness.Picture(width, height);
        var options = new Jbig2TestEncoder.RegionOptions(Mmr: template < 0, Template: Math.Max(template, 0), Typical: template == 2);
        var pdf = Jbig2Harness.Pdf(width, height, Jbig2Harness.ImageEntries(width, height), Jbig2Harness.Stream(pixels, width, height, options));

        // Act / Assert
        CcittHarness.AssertDecodes(pdf, Jbig2Harness.Expected(pixels, width, height));
    }

    /// <summary>Proves that <c>/Decode [1 0]</c> and an image mask act on JBIG2 data as they do on CCITT data, and that the mask is reported.</summary>
    [Theory]
    [InlineData("decode")]
    [InlineData("mask")]
    public void PdfImageDecoder_Decode_Jbig2PolarityAndStencil_AreApplied(string kind)
    {
        // Arrange
        const int width = 33;
        const int height = 17;
        var look = kind == "decode" ? CcittLook.Inverted : CcittLook.Stencil;
        var pixels = Jbig2Harness.Picture(width, height);
        var pdf = kind == "decode"
            ? Jbig2Harness.PdfOf(pixels, width, height, extra: "/Decode [1 0]")
            : Jbig2Harness.PdfOf(pixels, width, height, imageMask: true);

        // Act
        var result = CcittHarness.AssertDecodes(pdf, Jbig2Harness.Expected(pixels, width, height), look);

        // Assert
        Assert.Equal(kind == "mask", result.Conversions.Any(c => c.Code == "stencil-drawn-black"));
    }

    /// <summary>Proves that global segments are decoded with the image.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_Jbig2Globals_DecodesExpectedPixels()
    {
        // Arrange: the page and its region are global, the image holds only an end of page
        const int width = 30;
        const int height = 14;
        var pixels = Jbig2Harness.Picture(width, height);
        byte[] globals =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(width, height)),
            .. Jbig2TestEncoder.Segment(1, 38, Jbig2TestEncoder.GenericRegion(pixels, width, height, new Jbig2TestEncoder.RegionOptions(Template: 1))),
        ];
        var pdf = Jbig2Harness.Pdf(
            width, height, Jbig2Harness.ImageEntries(width, height, decodeParms: "/JBIG2Globals 6 0 R"), Jbig2TestEncoder.Segment(2, 49, []), globals);

        // Act / Assert
        CcittHarness.AssertDecodes(pdf, Jbig2Harness.Expected(pixels, width, height));
    }

    /// <summary>Proves that a page of unknown height, built from stripes, is as tall as its last stripe, within the declared size.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_Jbig2StripedPage_UsesTheStripeHeight()
    {
        // Arrange: two stripes of 6 and 4 rows in an image declared 20 rows high
        const int width = 25;
        var top = Jbig2Harness.Picture(width, 6);
        var bottom = Jbig2Harness.Picture(width, 4, "stripes");
        byte[] data =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(width, Jbig2TestEncoder.UnknownHeight, striped: true)),
            .. Jbig2TestEncoder.Segment(1, 38, Jbig2TestEncoder.GenericRegion(top, width, 6, new Jbig2TestEncoder.RegionOptions())),
            .. Jbig2TestEncoder.Segment(2, 50, Jbig2TestEncoder.EndOfStripe(5)),
            .. Jbig2TestEncoder.Segment(3, 38, Jbig2TestEncoder.GenericRegion(bottom, width, 4, new Jbig2TestEncoder.RegionOptions(Y: 6))),
            .. Jbig2TestEncoder.Segment(4, 50, Jbig2TestEncoder.EndOfStripe(9)),
        ];
        var pdf = Jbig2Harness.Pdf(width, 20, Jbig2Harness.ImageEntries(width, 20), data);

        // Act
        var result = PdfImageFixture.DecodeImage(pdf);

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
        Assert.Equal((width, 10), (result.Width, result.Height));
    }

    /// <summary>Proves that, without a per-side limit, an export decodes a page wider than the renderer's ceiling.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_Jbig2WiderThanTheSurfaceLimit_Decodes()
    {
        // Arrange: a page 9000 wide, wider than Surface.MaxDimension, with a black bar in the last columns
        const int width = 9000;
        const int height = 3;
        var pixels = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            Array.Fill(pixels, (byte)1, (y * width) + 8000, 1000);
        }

        var pdf = Jbig2Harness.Pdf(width, height, Jbig2Harness.ImageEntries(width, height), Jbig2Harness.Stream(pixels, width, height, new Jbig2TestEncoder.RegionOptions(Mmr: true)));

        // Act
        var result = PdfImageFixture.DecodeImage(pdf);

        // Assert: the export has no per-side limit, so the page is delivered whole as a PNG
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
        Assert.Equal((width, height), (result.Width, result.Height));
    }

    /// <summary>Proves that a segment type of a later step (a pattern dictionary) is reported as an unsupported JBIG2 feature that names the type.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_Jbig2PatternDictionary_ReportsUnsupportedJbig2()
    {
        // Arrange
        byte[] data =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(24, 12)),
            .. Jbig2TestEncoder.Segment(1, 16, [0, 0, 0, 0]),
        ];
        var pdf = Jbig2Harness.Pdf(24, 12, Jbig2Harness.ImageEntries(24, 12), data);

        // Act
        var result = PdfImageFixture.DecodeImage(pdf);

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Unsupported, "unsupported-jbig2");
        Assert.Equal("JBIG2 segment type 16 (pattern dictionary) is not supported.", result.Reason);
    }

    /// <summary>
    ///     Proves that the committed symbol dictionary, text region and refinement fixtures (expected bitmaps from independent
    ///     decoders), with and without <c>/JBIG2Globals</c> dictionaries, decode to those bitmaps.
    /// </summary>
    [Theory]
    [InlineData("sym-arith-t1")]
    [InlineData("huff-uncompressed")]
    [InlineData("text-transposed-corner2")]
    [InlineData("refine-region-page-t1")]
    [InlineData("dict-retained-contexts")]
    [InlineData("text-global-dictionary")]
    public void PdfImageDecoder_Decode_Jbig2TextFixtures_DecodeTheOracleBitmaps(string name)
    {
        // Arrange
        var fixture = Jbig2Harness.Fixture(name);
        var entries = Jbig2Harness.ImageEntries(fixture.Width, fixture.Height, decodeParms: fixture.Globals is null ? string.Empty : "/JBIG2Globals 6 0 R");
        var pdf = Jbig2Harness.Pdf(fixture.Width, fixture.Height, entries, fixture.Stream, fixture.Globals);

        // Act / Assert
        CcittHarness.AssertDecodes(pdf, fixture.Expected);
    }

    /// <summary>Proves that damaged JBIG2 data is invalid image data, and a multi-component color space an unsupported one.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_Jbig2UnusableImages_ReportTheirReasons()
    {
        // Arrange
        var stream = Jbig2Harness.Stream(Jbig2Harness.Picture(24, 12), 24, 12);
        var damaged = Jbig2Harness.Pdf(24, 12, Jbig2Harness.ImageEntries(24, 12), [0, 1, 2, 3]);
        var rgb = Jbig2Harness.Pdf(24, 12, "/Width 24 /Height 12 /ColorSpace /DeviceRGB /BitsPerComponent 1 /Filter /JBIG2Decode", stream);

        // Act / Assert
        CcittHarness.AssertDecodeInvalid(damaged);
        PdfImageFixture.AssertFailure(PdfImageFixture.DecodeImage(rgb), PdfImageDecodeStatus.Unsupported, "unsupported-color-space");
    }

    /// <summary>Proves that a JBIG2 image whose arithmetic data is cut short is reported as damaged, not decoded to noise.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_Jbig2CutShortArithmeticData_IsInvalid()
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
        CcittHarness.AssertDecodeInvalid(pdf);
    }

    /// <summary>Proves that the pixel limit of the decoder is enforced from the declared size, before anything is decoded.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_Jbig2OverMaxPixels_ReportsImageTooLarge()
    {
        // Arrange
        var pixels = Jbig2Harness.Picture(40, 40);
        var pdf = Jbig2Harness.Pdf(40, 40, Jbig2Harness.ImageEntries(40, 40), Jbig2Harness.Stream(pixels, 40, 40));

        // Act
        var result = PdfImageFixture.DecodeImage(pdf, new PdfImageDecodeOptions { MaxPixels = 100 });

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.TooLarge, "image-too-large");
    }
}
