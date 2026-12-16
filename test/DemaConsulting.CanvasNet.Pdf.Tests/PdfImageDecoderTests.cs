using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Tests.Codecs;
using Kit = DemaConsulting.PdfKit;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Tests of <see cref="PdfImageDecoder"/>: the contract (arguments, cancellation, never throwing for content, limits,
///     determinism, thread safety) in this file, and the coverage of filters, bit depths, color spaces, masks, JPEG
///     passthrough and inline images in the topic files of this class.
/// </summary>
public partial class PdfImageDecoderTests
{
    private static byte[] Gray2x2() => PdfImageFixture.GrayImage(2, 2, [0, 85, 170, 255]);

    /// <summary>Proves that a null document is rejected with <see cref="ArgumentNullException"/>.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_NullDocument_ThrowsArgumentNullException()
    {
        // Arrange
        using var document = Kit.PdfDocument.Open(PdfImageFixture.ImagePdf(Gray2x2()));
        var image = PdfImageFixture.ListImages(document)[0];

        // Act / Assert
        Assert.Throws<ArgumentNullException>(
            () => PdfImageDecoder.Decode(null!, image, null, TestContext.Current.CancellationToken));
    }

    /// <summary>Proves that a null image is rejected with <see cref="ArgumentNullException"/>.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_NullImage_ThrowsArgumentNullException()
    {
        // Arrange
        using var document = Kit.PdfDocument.Open(PdfImageFixture.ImagePdf(Gray2x2()));

        // Act / Assert
        Assert.Throws<ArgumentNullException>(
            () => PdfImageDecoder.Decode(document, null!, null, TestContext.Current.CancellationToken));
    }

    /// <summary>Proves that a token that is already canceled throws <see cref="OperationCanceledException"/>.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CanceledToken_ThrowsOperationCanceledException()
    {
        // Arrange
        using var document = Kit.PdfDocument.Open(PdfImageFixture.ImagePdf(Gray2x2()));
        var image = PdfImageFixture.ListImages(document)[0];
        using var source = new CancellationTokenSource();
        source.Cancel();

        // Act / Assert
        Assert.Throws<OperationCanceledException>(() => PdfImageDecoder.Decode(document, image, null, source.Token));
    }

    /// <summary>Proves that a token canceled right after PdfKit decoded the data stops a JPEG that would pass through.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CanceledAfterPdfKitDecode_PassthroughThrowsOperationCanceledException()
    {
        // Arrange: a faithful JPEG, which is otherwise returned straight away; the hook cancels at the first checkpoint
        using var document = Kit.PdfDocument.Open(PdfImageFixture.ImagePdf(DctImage(8, 8, "/ColorSpace /DeviceRGB", RgbJpeg8())));
        var image = PdfImageFixture.ListImages(document)[0];
        using var source = new CancellationTokenSource();

        // Act / Assert
        Assert.Throws<OperationCanceledException>(
            () => PdfImageDecoder.DecodeObserved(document, image, null, source.Token, source.Cancel));
    }

    /// <summary>Proves that a token canceled from inside the pixel pipeline (at a later checkpoint) throws.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CanceledInsidePipeline_ThrowsOperationCanceledException()
    {
        // Arrange: cancel at the third checkpoint, after the PdfKit decode and the size checks
        using var document = Kit.PdfDocument.Open(PdfImageFixture.ImagePdf(Gray2x2()));
        var image = PdfImageFixture.ListImages(document)[0];
        using var source = new CancellationTokenSource();
        var checkpoints = 0;

        // Act
        var thrown = Assert.Throws<OperationCanceledException>(() => PdfImageDecoder.DecodeObserved(
            document,
            image,
            null,
            source.Token,
            () =>
            {
                if (++checkpoints == 3)
                {
                    source.Cancel();
                }
            }));

        // Assert: the pipeline reached the cancellation point it was canceled at, and no further
        Assert.NotNull(thrown);
        Assert.Equal(3, checkpoints);
    }

    /// <summary>Proves that a cancellation raised by a component while the caller's token is not canceled is a result.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_ComponentCancellationWithoutCallerCancel_ReportsInvalidResult()
    {
        // Arrange
        using var document = Kit.PdfDocument.Open(PdfImageFixture.ImagePdf(Gray2x2()));
        var image = PdfImageFixture.ListImages(document)[0];

        // Act: the hook throws a cancellation that does not belong to the caller's (default, never canceled) token
        var result = PdfImageDecoder.DecodeObserved(
            document, image, null, CancellationToken.None, () => throw new OperationCanceledException());

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Invalid, "invalid-image-data");
    }

    /// <summary>Proves that the default options pass JPEG through, apply masks and use the renderer's pixel limit.</summary>
    [Fact]
    public void PdfImageDecodeOptions_Defaults_AllowPassthroughApplyMasksNoPixelLimit()
    {
        // Arrange / Act
        var options = new PdfImageDecodeOptions();

        // Assert
        Assert.True(options.AllowJpegPassthrough);
        Assert.True(options.ApplyMasks);
        Assert.Null(options.MaxPixels);
    }

    /// <summary>Proves that an 8-bit DeviceGray image decodes to a PNG with its exact pixels and no conversions.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_DeviceGray8_ProducesExactOpaquePng()
    {
        // Arrange / Act
        var result = PdfImageFixture.DecodeXObject(Gray2x2());

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
        Assert.Equal("image/png", result.MediaType);
        Assert.Equal(2, result.Width);
        Assert.Equal(2, result.Height);
        Assert.Null(result.ReasonCode);
        Assert.Null(result.Reason);
        Assert.Empty(result.Conversions);
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 0, 0, 0);
        PdfImageFixture.AssertPixel(png, 1, 0, 85, 85, 85);
        PdfImageFixture.AssertPixel(png, 0, 1, 170, 170, 170);
        PdfImageFixture.AssertPixel(png, 1, 1, 255, 255, 255);
        using var info = new MemoryStream(result.Data!);
        Assert.False(PngCodec.GetInfo(info).HasAlpha);
    }

    /// <summary>Proves that decoding the same image twice, and in two documents, gives identical bytes.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_SameInput_IsByteIdentical()
    {
        // Arrange
        var pdf = PdfImageFixture.ImagePdf(PdfImageFixture.RgbImage(2, 1, [255, 0, 0, 0, 0, 255]));

        // Act
        var first = PdfImageFixture.DecodeImage(pdf);
        var second = PdfImageFixture.DecodeImage(pdf);

        // Assert
        Assert.Equal(first.Data, second.Data);
    }

    /// <summary>Proves that concurrent decodes on different documents are independent and give identical results.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_ConcurrentOnDifferentDocuments_AreDeterministic()
    {
        // Arrange
        var pdf = PdfImageFixture.ImagePdf(PdfImageFixture.RgbImage(2, 2, [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]));
        var results = new byte[16][];

        // Act: every iteration opens its own document
        Parallel.For(0, results.Length, i => results[i] = PdfImageFixture.DecodeImage(pdf).Data!);

        // Assert
        Assert.All(results, data => Assert.Equal(results[0], data));
        Assert.NotEmpty(results[0]);
    }

    /// <summary>Proves that the decoder neither disposes nor changes the document: a second image of it still decodes.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_LeavesDocumentOpenForFurtherUse()
    {
        // Arrange
        using var document = Kit.PdfDocument.Open(PdfImageFixture.ImagePdf(Gray2x2()));
        var image = PdfImageFixture.ListImages(document)[0];

        // Act
        var first = PdfImageDecoder.Decode(document, image, null, TestContext.Current.CancellationToken);
        var second = PdfImageDecoder.Decode(document, image, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, first.Status);
        Assert.Equal(first.Data, second.Data);
        Assert.Equal(1, document.PageCount);
    }

    /// <summary>Proves that an image with more pixels than <see cref="PdfImageDecodeOptions.MaxPixels"/> is reported as too large.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_OverMaxPixels_ReportsTooLarge()
    {
        // Arrange / Act
        var result = PdfImageFixture.DecodeXObject(Gray2x2(), new PdfImageDecodeOptions { MaxPixels = 3 });

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.TooLarge, "image-too-large");
    }

    /// <summary>Proves that an image with exactly <see cref="PdfImageDecodeOptions.MaxPixels"/> pixels is decoded.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_ExactlyMaxPixels_Decodes()
    {
        // Arrange / Act
        var result = PdfImageFixture.DecodeXObject(Gray2x2(), new PdfImageDecodeOptions { MaxPixels = 4 });

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
    }

    /// <summary>Proves that an image wider than a surface can be is no longer limited by it: a declared size beyond 8192 reads its data (here too short) rather than being refused for its width.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_BeyondSurfaceDimensionWithShortData_ReportsInvalidNotTooLarge()
    {
        // Arrange: the declared size is beyond a surface; the (short) data is what is wrong with the image
        var image = PdfImageFixture.GrayImage(Surface.MaxDimension + 1, 1, [0]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Invalid, "invalid-image-data");
    }

    /// <summary>Proves that a soft mask beyond the pixel limit fails the decode as too large rather than being skipped.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_SoftMaskOverMaxPixels_ReportsTooLarge()
    {
        // Arrange: a 1 x 1 image with a 2 x 2 soft mask and a limit of 3 pixels
        var image = PdfImageFixture.RgbImage(1, 1, [1, 2, 3], "/SMask 6 0 R");
        var mask = PdfImageFixture.GrayImage(2, 2, [255, 255, 255, 255]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image, new PdfImageDecodeOptions { MaxPixels = 3 }, mask);

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.TooLarge, "image-too-large");
    }

    /// <summary>Proves that truncated sample data is reported as invalid, not thrown.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_TruncatedSamples_ReportsInvalid()
    {
        // Arrange / Act: a 4 x 4 RGB image needs 48 bytes
        var result = PdfImageFixture.DecodeXObject(PdfImageFixture.RgbImage(4, 4, [1, 2, 3, 4, 5]));

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Invalid, "invalid-image-data");
    }

    /// <summary>Proves that a missing <c>/ColorSpace</c> is reported as invalid.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_MissingColorSpace_ReportsInvalid()
    {
        // Arrange
        var image = PdfImageFixture.Image("/Width 1 /Height 1 /BitsPerComponent 8", [1]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Invalid, "invalid-image-data");
    }

    /// <summary>Proves that a missing <c>/Width</c> is reported as invalid.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_MissingWidth_ReportsInvalid()
    {
        // Arrange
        var image = PdfImageFixture.Image("/Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8", [1]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Invalid, "invalid-image-data");
    }

    /// <summary>Proves that a PdfKit stream error (a predictor row beyond PdfKit's bound) is reported as invalid PDF data with PdfKit's code.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_OversizedPredictorRow_ReportsInvalidWithPdfKitCode()
    {
        // Arrange: a row of two billion samples is rejected by PdfKit before any work is done
        var image = PdfImageFixture.GrayImage(
            2,
            2,
            PdfImageFixture.Flate([1, 2, 3, 4]),
            "/Filter /FlateDecode /DecodeParms << /Predictor 12 /Columns 2000000000 /Colors 4 >>");

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Invalid, "invalid-pdf-data");
        Assert.Contains($"PdfKit error: {Kit.PdfErrorCodes.FormatPredictorRowSize}.", result.Reason, StringComparison.Ordinal);
    }

    /// <summary>A PdfKit format exception with a chosen code, so the mapping of every code can be tested.</summary>
    private sealed class CodedFormatException(string message, string code) : Kit.PdfFormatException(message)
    {
        protected override string DefaultCode => code;
    }

    /// <summary>A PdfKit unsupported-feature exception with a chosen code.</summary>
    private sealed class CodedUnsupportedException(string message, string code) : Kit.PdfUnsupportedFeatureException(message)
    {
        protected override string DefaultCode => code;
    }

    /// <summary>Proves that failures that cannot easily be provoked from a document map to their documented results.</summary>
    [Fact]
    public void PdfImageDecoder_MapFailure_LimitsAndResourceFailures_MapToTooLarge()
    {
        // Arrange / Act
        var limit = PdfImageDecoder.MapFailure(new PdfRenderLimitException("a limit was spent"));
        var pdfKitLimit = PdfImageDecoder.MapFailure(new CodedFormatException("too much", Kit.PdfErrorCodes.LimitExceeded));
        var nesting = PdfImageDecoder.MapFailure(new CodedFormatException("too deep", Kit.PdfErrorCodes.LimitNestingDepth));
        var memory = PdfImageDecoder.MapFailure(new OutOfMemoryException());

        // Assert
        PdfImageFixture.AssertFailure(limit, PdfImageDecodeStatus.TooLarge, "limit-exceeded");
        PdfImageFixture.AssertFailure(pdfKitLimit, PdfImageDecodeStatus.TooLarge, "limit-exceeded");
        PdfImageFixture.AssertFailure(nesting, PdfImageDecodeStatus.TooLarge, "limit-exceeded");
        PdfImageFixture.AssertFailure(memory, PdfImageDecodeStatus.TooLarge, "out-of-memory");
    }

    /// <summary>
    ///     Proves that PdfKit's failures are told apart by their code alone, never by their message: a decoded-size
    ///     overflow is a spent limit whatever it says, a budget whose message happens to mention a predictor is still a
    ///     spent limit, and the predictor row-size bound is malformed data whatever its message says about limits.
    /// </summary>
    [Fact]
    public void PdfImageDecoder_MapFailure_DistinctCodes_AreMappedByCodeNotByMessage()
    {
        // Arrange / Act
        var decodedSize = PdfImageDecoder.MapFailure(new CodedFormatException("too many bytes", Kit.PdfErrorCodes.LimitDecodedSize));
        var budgetNamingAPredictor = PdfImageDecoder.MapFailure(new CodedFormatException("the predictor work is spent", Kit.PdfErrorCodes.LimitExceeded));
        var rowSize = PdfImageDecoder.MapFailure(new CodedFormatException("the limit of the row size was reached", Kit.PdfErrorCodes.FormatPredictorRowSize));

        // Assert
        PdfImageFixture.AssertFailure(decodedSize, PdfImageDecodeStatus.TooLarge, "limit-exceeded");
        PdfImageFixture.AssertFailure(budgetNamingAPredictor, PdfImageDecodeStatus.TooLarge, "limit-exceeded");
        PdfImageFixture.AssertFailure(rowSize, PdfImageDecodeStatus.Invalid, "invalid-pdf-data");
        Assert.Contains($"PdfKit error: {Kit.PdfErrorCodes.FormatPredictorRowSize}.", rowSize.Reason, StringComparison.Ordinal);
    }

    /// <summary>Proves that PdfKit's other failures and unexpected codec failures map to unsupported and invalid results.</summary>
    [Fact]
    public void PdfImageDecoder_MapFailure_PdfKitAndCodecFailures_MapToUnsupportedAndInvalid()
    {
        // Arrange / Act
        var unsupported = PdfImageDecoder.MapFailure(new CodedUnsupportedException("a feature", Kit.PdfErrorCodes.FeatureUnsupported));
        var filter = PdfImageDecoder.MapFailure(new CodedUnsupportedException("a filter", Kit.PdfErrorCodes.FilterUnsupported));
        var password = PdfImageDecoder.MapFailure(new Kit.PdfPasswordException("a password is needed"));
        var format = PdfImageDecoder.MapFailure(new CodedFormatException("bad object", Kit.PdfErrorCodes.FormatMalformed));
        var unexpected = PdfImageDecoder.MapFailure(new IndexOutOfRangeException("past the end"));

        // Assert
        PdfImageFixture.AssertFailure(unsupported, PdfImageDecodeStatus.Unsupported, "unsupported-feature");
        PdfImageFixture.AssertFailure(filter, PdfImageDecodeStatus.Unsupported, "unsupported-filter");
        PdfImageFixture.AssertFailure(password, PdfImageDecodeStatus.Unsupported, "unsupported-feature");
        PdfImageFixture.AssertFailure(format, PdfImageDecodeStatus.Invalid, "invalid-pdf-data");
        Assert.Contains("PdfKit error: format.malformed.", format.Reason, StringComparison.Ordinal);
        PdfImageFixture.AssertFailure(unexpected, PdfImageDecodeStatus.Invalid, "invalid-image-data");
    }

    /// <summary>Proves that data declared as <c>FlateDecode</c> that is not a zlib stream is reported as corrupt, not as truncated samples.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CorruptFlateData_ReportsInvalidCompressedData()
    {
        // Arrange: eight bytes that are not a zlib stream (the header is invalid)
        var image = PdfImageFixture.GrayImage(2, 2, [1, 2, 3, 4, 5, 6, 7, 8], "/Filter /FlateDecode");

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Invalid, "invalid-compressed-data");
        Assert.Equal("The image's FlateDecode data is corrupt.", result.Reason);
    }

    /// <summary>Proves that a valid zlib stream that holds fewer samples than the image needs is still reported as truncated samples.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_ValidFlateWithTooFewSamples_ReportsInvalidImageData()
    {
        // Arrange: a 4 x 4 gray image needs 16 samples; the (valid) stream holds 4
        var image = PdfImageFixture.GrayImage(4, 4, PdfImageFixture.Flate([1, 2, 3, 4]), "/Filter /FlateDecode");

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Invalid, "invalid-image-data");
        Assert.Equal("Image XObject sample data is truncated.", result.Reason);
    }

    /// <summary>Proves that 64 random bytes declared as <c>FlateDecode</c> (the case of issue 254) are reported as corrupt data.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_RandomBytesAsFlate_ReportsInvalidCompressedData()
    {
        // Arrange: pseudo-random bytes from a fixed seed whose first two bytes are not a zlib header
        var data = new byte[64];
        new Random(254).NextBytes(data);
        data[0] = 0xFF;
        var image = PdfImageFixture.GrayImage(8, 8, data, "/Filter /FlateDecode");

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Invalid, "invalid-compressed-data");
    }

    /// <summary>Proves that an unknown filter is reported as an unsupported filter.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_UnknownFilter_ReportsUnsupportedFilter()
    {
        // Arrange
        var image = PdfImageFixture.GrayImage(2, 2, [1, 2, 3, 4], "/Filter /FooDecode");

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Unsupported, "unsupported-filter");
    }

    /// <summary>Proves that a JBIG2 image with a segment type of a later step is reported as unsupported, naming the type.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_Jbig2_ReportsUnsupportedFilter()
    {
        // Arrange: JBIG2 data that opens with a pattern dictionary
        var image = PdfImageFixture.Image(
            "/Width 8 /Height 8 /ColorSpace /DeviceGray /BitsPerComponent 1 /Filter /JBIG2Decode",
            Jbig2TestEncoder.Segment(0, 16, [1, 2, 3, 4]));

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Unsupported, "unsupported-jbig2");
        Assert.Equal("JBIG2 segment type 16 (pattern dictionary) is not supported.", result.Reason);
    }

    /// <summary>Proves that an unsupported bit depth is reported as such.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_UnsupportedBitDepth_ReportsUnsupportedBitDepth()
    {
        // Arrange
        var image = PdfImageFixture.Image("/Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 3", [1]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Unsupported, "unsupported-bit-depth");
    }

    /// <summary>Proves that an unknown color space family is reported as an unsupported color space.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_UnknownColorSpace_ReportsUnsupportedColorSpace()
    {
        // Arrange
        var image = PdfImageFixture.Image("/Width 1 /Height 1 /ColorSpace [/Foo] /BitsPerComponent 8", [1]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Unsupported, "unsupported-color-space");
    }

    /// <summary>Proves that a named color space that no resource defines is reported as an unsupported color space.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_UndefinedNamedColorSpace_ReportsUnsupportedColorSpace()
    {
        // Arrange
        var image = PdfImageFixture.Image("/Width 1 /Height 1 /ColorSpace /Nope /BitsPerComponent 8", [1]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Unsupported, "unsupported-color-space");
    }

    /// <summary>Proves that a document that has been disposed yields an invalid result, not an exception.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_DisposedDocument_ReportsInvalid()
    {
        // Arrange: the color space is an indirect object, so decoding must read the (disposed) document
        var image = PdfImageFixture.Image("/Width 1 /Height 1 /ColorSpace 6 0 R /BitsPerComponent 8", [1, 2, 3]);
        var document = Kit.PdfDocument.Open(PdfImageFixture.ImagePdf(image, "/DeviceRGB"u8.ToArray()));
        var listed = PdfImageFixture.ListImages(document)[0];
        document.Dispose();

        // Act
        var result = PdfImageDecoder.Decode(document, listed, null, TestContext.Current.CancellationToken);

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Invalid, "document-disposed");
    }

    /// <summary>Proves that conversions are never null and that a failed result carries none.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_FailedResult_HasEmptyConversions()
    {
        // Arrange / Act
        var result = PdfImageFixture.DecodeXObject(PdfImageFixture.Image("/Width 1 /Height 1", []));

        // Assert
        Assert.NotNull(result.Conversions);
        Assert.Empty(result.Conversions);
    }
}
