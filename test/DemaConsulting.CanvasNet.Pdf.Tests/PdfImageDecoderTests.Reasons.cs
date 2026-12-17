using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Tests.Codecs;
using Kit = DemaConsulting.PdfKit;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>The reasons and reason codes of a failed <see cref="PdfImageDecoder"/> decode: one consistent form, stable codes.</summary>
public partial class PdfImageDecoderTests
{
    /// <summary>Builds the failed results of every reason code a document can provoke, each with the code it must report.</summary>
    private static IEnumerable<(string Name, string Code, PdfImageDecodeResult Result)> FailedResults()
    {
        // The failures a document provokes, through the whole decode
        yield return ("jbig2", "unsupported-jbig2", PdfImageFixture.DecodeXObject(PdfImageFixture.Image(
            "/Width 8 /Height 8 /ColorSpace /DeviceGray /BitsPerComponent 1 /Filter /JBIG2Decode", Jbig2TestEncoder.Segment(0, 16, new byte[16]))));
        yield return ("damaged jbig2", "invalid-image-data", PdfImageFixture.DecodeXObject(PdfImageFixture.Image(
            "/Width 8 /Height 8 /ColorSpace /DeviceGray /BitsPerComponent 1 /Filter /JBIG2Decode", Jbig2TestEncoder.Segment(0, 48, new byte[5]))));
        yield return ("unknown filter", "unsupported-filter", PdfImageFixture.DecodeXObject(
            PdfImageFixture.GrayImage(2, 2, [1, 2, 3, 4], "/Filter /FooDecode")));
        yield return ("unknown color space", "unsupported-color-space", PdfImageFixture.DecodeXObject(
            PdfImageFixture.Image("/Width 1 /Height 1 /ColorSpace [/Foo] /BitsPerComponent 8", [1])));
        yield return ("bit depth", "unsupported-bit-depth", PdfImageFixture.DecodeXObject(
            PdfImageFixture.Image("/Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 3", [1])));
        yield return ("non-baseline jpeg", "unsupported-jpeg", DecodeDct(
            PdfImageFixture.WithFrameMarker(RgbJpeg8(), 0xC1), "/ColorSpace /DeviceRGB", new PdfImageDecodeOptions { AllowJpegPassthrough = false }));
        yield return ("truncated samples", "invalid-image-data", PdfImageFixture.DecodeXObject(
            PdfImageFixture.RgbImage(4, 4, [1, 2, 3, 4, 5])));
        yield return ("corrupt flate", "invalid-compressed-data", PdfImageFixture.DecodeXObject(
            PdfImageFixture.GrayImage(2, 2, [1, 2, 3, 4, 5, 6, 7, 8], "/Filter /FlateDecode")));
        yield return ("missing color space", "invalid-image-data", PdfImageFixture.DecodeXObject(
            PdfImageFixture.Image("/Width 1 /Height 1 /BitsPerComponent 8", [1])));
        yield return ("predictor row", "invalid-pdf-data", PdfImageFixture.DecodeXObject(PdfImageFixture.GrayImage(
            2, 2, PdfImageFixture.Flate([1, 2, 3, 4]), "/Filter /FlateDecode /DecodeParms << /Predictor 12 /Columns 2000000000 /Colors 4 >>")));
        yield return ("over max pixels", "image-too-large", PdfImageFixture.DecodeXObject(Gray2x2(), new PdfImageDecodeOptions { MaxPixels = 3 }));
        yield return ("over default pixels", "image-too-large", PdfImageFixture.DecodeXObject(
            PdfImageFixture.GrayImage(Canvas.Surface.MaxDimension, Canvas.Surface.MaxDimension + 1, [0])));

        // The failures that are hard to provoke from a document are mapped from the exception that reports them
        yield return ("render limit", "limit-exceeded", PdfImageDecoder.MapFailure(new PdfRenderLimitException("a limit was spent")));
        yield return ("out of memory", "out-of-memory", PdfImageDecoder.MapFailure(new OutOfMemoryException()));
        yield return ("disposed", "document-disposed", PdfImageDecoder.MapFailure(new ObjectDisposedException("document")));
        yield return ("unsupported feature", "unsupported-feature", PdfImageDecoder.MapFailure(
            new UnsupportedImageFeatureException("pdf-something", "Something is not supported")));
        yield return ("unsupported jpx", "unsupported-jpx", PdfImageDecoder.MapFailure(
            new UnsupportedImageFeatureException("pdf-jpx-thing", "A JPEG 2000 thing is not supported")));
        yield return ("filter exception", "unsupported-filter", PdfImageDecoder.MapFailure(
            new UnsupportedImageFeatureException("pdf-filter-LZWDecode", "Stream filter is not supported")));
        yield return ("unexpected", "invalid-image-data", PdfImageDecoder.MapFailure(new IndexOutOfRangeException("past the end")));
        yield return ("component cancel", "invalid-image-data", PdfImageDecoder.MapFailure(new OperationCanceledException()));
        yield return ("pdfkit-wrapped", "invalid-pdf-data", PdfImageDecoder.MapFailure(
            new InvalidDataException("a message without a period", new Kit.PdfFormatException("inner"))));
    }

    /// <summary>Proves that every reason of every failure path is one line that ends with a period, whatever the component's own text ended with (issue 254).</summary>
    [Fact]
    public void PdfImageDecoder_Decode_EveryFailureReason_EndsWithPeriod()
    {
        // Arrange / Act
        var failures = FailedResults().ToList();

        // Assert: each path reports its own code, and its reason is a single sentence that ends with a period
        Assert.NotEmpty(failures);
        Assert.All(failures, failure =>
        {
            Assert.Equal(failure.Code, failure.Result.ReasonCode);
            Assert.False(string.IsNullOrWhiteSpace(failure.Result.Reason), failure.Name);
            Assert.EndsWith(".", failure.Result.Reason, StringComparison.Ordinal);
            Assert.DoesNotContain('\n', failure.Result.Reason);
            Assert.DoesNotContain('\r', failure.Result.Reason);
            Assert.False(failure.Result.Reason.EndsWith("..", StringComparison.Ordinal), failure.Name);
        });
    }

    /// <summary>Proves that the failed-result factory adds the period to a text without one and leaves a text that has one unchanged.</summary>
    [Theory]
    [InlineData("JBIG2Decode is not supported", "JBIG2Decode is not supported.")]
    [InlineData("Already ends here.", "Already ends here.")]
    [InlineData("Trailing space ", "Trailing space.")]
    public void PdfImageDecodeResult_Failed_ReasonWithoutPeriod_GetsPeriod(string reason, string expected)
    {
        // Arrange / Act
        var result = PdfImageDecodeResult.Failed(PdfImageDecodeStatus.Unsupported, "unsupported-filter", reason);

        // Assert
        Assert.Equal(expected, result.Reason);
    }

    /// <summary>Proves that the PdfKit error code of a wrapped failure stays in the reason, after the sentence.</summary>
    [Fact]
    public void PdfImageDecoder_MapFailure_WrappedPdfKitFailure_KeepsErrorCodeInReason()
    {
        // Arrange / Act
        var result = PdfImageDecoder.MapFailure(new InvalidDataException("bad object", new Kit.PdfFormatException("inner")));

        // Assert
        Assert.StartsWith("bad object. PdfKit error: ", result.Reason, StringComparison.Ordinal);
        Assert.EndsWith(".", result.Reason, StringComparison.Ordinal);
    }
}
