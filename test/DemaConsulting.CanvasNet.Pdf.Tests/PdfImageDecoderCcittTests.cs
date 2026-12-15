namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Tests of the <c>CCITTFaxDecode</c> filter (ITU-T T.4 Group 3, T.6 Group 4) as <see cref="PdfImageDecoder"/>
///     delivers it: the same scenarios as <see cref="PdfDocumentCcittTests"/>, asserted on the PNG, the status, the
///     reason code and the conversions.
/// </summary>
public class PdfImageDecoderCcittTests
{
    /// <summary>Proves that every layout of Group 3 and Group 4 data (EOL, byte alignment, end of block, rows given or not) decodes to the encoded pixels.</summary>
    [Theory]
    [MemberData(nameof(CcittScenarios.MatrixCases), MemberType = typeof(CcittScenarios))]
    public void PdfImageDecoder_Decode_CcittLayoutMatrix_DecodesExpectedPixels(
        int k, bool endOfLineFlag, bool dataEol, bool byteAlign, bool endOfBlock, bool rowsGiven)
    {
        // Arrange
        var scenario = CcittScenarios.Matrix(k, endOfLineFlag, dataEol, byteAlign, endOfBlock, rowsGiven);

        // Act
        var result = CcittHarness.AssertDecodes(scenario.Pdf, scenario.Expected);

        // Assert
        Assert.DoesNotContain(result.Conversions, c => c.Code == "ccitt-damaged-rows-repaired");
    }

    /// <summary>Proves that white, black, alternating, text-like and long-run images round-trip through Group 4 and both Group 3 kinds of coding.</summary>
    [Theory]
    [MemberData(nameof(CcittScenarios.PatternCases), MemberType = typeof(CcittScenarios))]
    public void PdfImageDecoder_Decode_CcittPatterns_DecodesExpectedPixels(int k, string pattern)
    {
        // Arrange
        var scenario = CcittScenarios.Pattern(k, pattern);

        // Act / Assert
        CcittHarness.AssertDecodes(scenario.Pdf, scenario.Expected);
    }

    /// <summary>Proves that runs needing make-up and extended make-up codes (up to 2600 pixels) decode in every coding.</summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public void PdfImageDecoder_Decode_CcittWideRuns_DecodesExpectedPixels(int k)
    {
        // Arrange
        var scenario = CcittScenarios.Wide(k);

        // Act / Assert
        CcittHarness.AssertDecodes(scenario.Pdf, scenario.Expected);
    }

    /// <summary>Proves that <c>/BlackIs1</c>, <c>/Decode [1 0]</c> and <c>/ImageMask</c> act on Group 3 data as they do on Group 4.</summary>
    [Theory]
    [MemberData(nameof(CcittScenarios.LookCases), MemberType = typeof(CcittScenarios))]
    public void PdfImageDecoder_Decode_CcittGroup3Output_AppliesPolarityDecodeAndStencil(int k, string look)
    {
        // Arrange
        var scenario = CcittScenarios.Look(k, look);

        // Act / Assert
        CcittHarness.AssertDecodes(scenario.Pdf, scenario.Expected, scenario.Look);
    }

    /// <summary>Proves that hand-written ITU-T T.4 data (one-dimensional, mixed, default <c>/Columns</c>) decodes.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CcittHandWrittenGroup3_DecodesExpectedPixels()
    {
        // Arrange
        var scenarios = new[] { CcittScenarios.HandWrittenGroup3(), CcittScenarios.HandWrittenMixed(), CcittScenarios.DefaultColumns() };

        // Act / Assert
        foreach (var scenario in scenarios)
        {
            CcittHarness.AssertDecodes(scenario.Pdf, scenario.Expected);
        }
    }

    /// <summary>Proves that an absent <c>/Rows</c> takes the rows from the data: up to the image height, ending at the end of block or the end of the data.</summary>
    [Theory]
    [InlineData(-1, 3, 10, true)]
    [InlineData(-1, 3, 10, false)]
    [InlineData(0, 3, 10, true)]
    [InlineData(0, 3, 10, false)]
    [InlineData(1, 3, 10, true)]
    [InlineData(4, 6, 10, false)]
    [InlineData(0, 8, 5, true)]
    [InlineData(-1, 8, 5, true)]
    public void PdfImageDecoder_Decode_CcittRowsAbsent_InfersRowsFromData(int k, int dataRows, int declaredHeight, bool endOfBlock)
    {
        // Arrange
        var scenario = CcittScenarios.RowsAbsent(k, dataRows, declaredHeight, endOfBlock);

        // Act / Assert
        CcittHarness.AssertDecodes(scenario.Pdf, scenario.Expected);
    }

    /// <summary>Proves that a declared <c>/Rows</c> is authoritative: the rows after it, and the end-of-block marker, are ignored.</summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(2)]
    public void PdfImageDecoder_Decode_CcittRowsDeclared_IgnoresLaterRows(int k)
    {
        // Arrange
        var scenario = CcittScenarios.RowsSmallerThanData(k);

        // Act / Assert
        CcittHarness.AssertDecodes(scenario.Pdf, scenario.Expected);
    }

    /// <summary>Proves that an image declared very tall whose data holds two rows decodes to two rows, without allocating for the declared height.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CcittRowsAbsentWithHugeHeight_DecodesOnlyTheRowsInTheData()
    {
        // Arrange: 8192 is the largest height; the data holds two rows and the end of block
        var rows = CcittHarness.Pattern("text", 8192, 2);
        var data = CcittTestEncoder.Encode(rows, new CcittTestEncoder.Options(0, Eol: true));
        var pdf = CcittHarness.Pdf(16, 2, CcittHarness.ImageEntries(8192, 8192, CcittHarness.Parms(8192, null, 0, endOfLine: true)), data);

        // Act
        var result = PdfImageFixture.DecodeImage(pdf);

        // Assert
        Assert.Equal(PdfImageDecodeStatus.Decoded, result.Status);
        Assert.Equal(8192, result.Width);
        Assert.Equal(2, result.Height);
    }

    /// <summary>Proves that fill bits before an extended make-up code are not taken for an <c>EOL</c> in byte-aligned data without EOLs.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CcittFillBitsBeforeExtendedMakeup_AreNotAnEol()
    {
        // Arrange
        var scenario = CcittScenarios.FillBitsBeforeExtendedMakeup();

        // Act / Assert
        CcittHarness.AssertDecodes(scenario.Pdf, scenario.Expected);
    }

    /// <summary>Proves that the tag bit of mixed coding is read before each row even when no <c>EOL</c> precedes it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PdfImageDecoder_Decode_CcittMixedWithoutEol_ReadsTagBits(bool byteAlign)
    {
        // Arrange
        var scenario = CcittScenarios.TagBitsWithoutEol(byteAlign);

        // Act / Assert
        CcittHarness.AssertDecodes(scenario.Pdf, scenario.Expected);
    }

    /// <summary>
    ///     Proves that damaged rows within <c>/DamagedRowsBeforeError</c> are repaired with the row above (all white
    ///     for the first row), whatever the coding, and reported as the <c>ccitt-damaged-rows-repaired</c> conversion.
    /// </summary>
    [Theory]
    [InlineData(0, 1, new[] { 2 })]
    [InlineData(0, 2, new[] { 1, 3 })]
    [InlineData(0, 3, new[] { 0 })]
    [InlineData(0, 3, new[] { 4, 5 })]
    [InlineData(1, 1, new[] { 2 })]
    [InlineData(4, 1, new[] { 2 })]
    [InlineData(4, 2, new[] { 0, 4 })]
    public void PdfImageDecoder_Decode_CcittDamagedRowsWithinLimit_AreRepairedAndReported(int k, int limit, int[] damagedRows)
    {
        // Arrange
        var scenario = CcittScenarios.Damaged(k, eol: true, limit, damagedRows);

        // Act
        var result = CcittHarness.AssertDecodes(scenario.Pdf, scenario.Expected);

        // Assert
        PdfImageFixture.AssertConversion(result, "ccitt-damaged-rows-repaired");
    }

    /// <summary>Proves that a row with the wrong length is repaired at the next <c>EOL</c> when <c>/EndOfLine</c> is true.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CcittWrongLengthRowWithEol_IsRepairedAndReported()
    {
        // Arrange
        var scenario = CcittScenarios.Damaged(0, eol: true, limit: 1, [2], CcittScenarios.TooLongRow);

        // Act
        var result = CcittHarness.AssertDecodes(scenario.Pdf, scenario.Expected);

        // Assert
        PdfImageFixture.AssertConversion(result, "ccitt-damaged-rows-repaired");
    }

    /// <summary>Proves that a damaged row (even one read completely, with the wrong length) is not repaired without <c>/EndOfLine true</c>, whatever the limit.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CcittDamagedRowWithoutEndOfLine_IsInvalid()
    {
        // Arrange: no EOL codes in the data, and EOL codes in the data under /EndOfLine false
        var withoutEols = CcittScenarios.Damaged(0, eol: false, limit: 3, [2], CcittScenarios.TooLongRow);
        var eolsNotDeclared = CcittScenarios.Damaged(0, eol: true, limit: 3, [2], endOfLineFlag: false);

        // Act / Assert
        CcittHarness.AssertDecodeInvalid(withoutEols.Pdf);
        CcittHarness.AssertDecodeInvalid(eolsNotDeclared.Pdf);
    }

    /// <summary>Proves that <c>/EndOfBlock</c> decides whether an <c>RTC</c> or <c>EOFB</c> ends the data when <c>/Rows</c> is absent.</summary>
    [Theory]
    [InlineData(0, true)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(2, false)]
    public void PdfImageDecoder_Decode_CcittEndOfBlock_DecidesWhetherMarkerEndsData(int k, bool endOfBlock)
    {
        // Arrange
        var scenario = CcittScenarios.EndOfBlockFlag(k, endOfBlock);

        // Act / Assert
        CcittHarness.AssertDecodes(scenario.Pdf, scenario.Expected);
    }

    /// <summary>Proves that for Group 4 an <c>EOFB</c> ends the data only when <c>/EndOfBlock</c> is true.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CcittGroup4EndOfBlock_DecidesWhetherEofbEndsData()
    {
        // Arrange
        var ends = CcittScenarios.EndOfBlockFlag(-1, endOfBlock: true);
        var notAMarker = CcittScenarios.EndOfBlockFlag(-1, endOfBlock: false);

        // Act / Assert
        CcittHarness.AssertDecodes(ends.Pdf, ends.Expected);
        CcittHarness.AssertDecodeInvalid(notAMarker.Pdf);
    }

    /// <summary>Proves that six <c>EOL</c> codes whose tag bits are not all <c>1</c> are not an <c>RTC</c>.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CcittSixEolsWithTwoDimensionalTags_AreNotAnRtc()
    {
        // Arrange
        var scenario = CcittScenarios.SixEolsWithTwoDimensionalTags();

        // Act / Assert
        CcittHarness.AssertDecodes(scenario.Pdf, scenario.Expected);
    }

    /// <summary>Proves that a truncated last row with no <c>/Rows</c> is a damaged row: rejected without a limit, repaired within one when <c>/EndOfLine</c> is true, and never repaired without <c>/EndOfLine</c>.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CcittTruncatedLastRowWithoutRows_FollowsTheDamagedRowLimit()
    {
        // Arrange: valid data for rows of a stream without end of block, cut inside a row
        var strict = CcittScenarios.Truncated(0, 6, rowsGiven: false, eol: true);
        var tolerant = CcittScenarios.Truncated(0, 6, rowsGiven: false, limit: 1, eol: true);
        var withoutEol = CcittScenarios.Truncated(0, 6, rowsGiven: false, limit: 1);

        // Act
        var strictResult = PdfImageFixture.DecodeImage(strict.Pdf);
        var tolerantResult = PdfImageFixture.DecodeImage(tolerant.Pdf);
        var withoutEolResult = PdfImageFixture.DecodeImage(withoutEol.Pdf);

        // Assert
        PdfImageFixture.AssertFailure(strictResult, PdfImageDecodeStatus.Invalid, "invalid-image-data");
        Assert.Equal(PdfImageDecodeStatus.Decoded, tolerantResult.Status);
        PdfImageFixture.AssertConversion(tolerantResult, "ccitt-damaged-rows-repaired");
        PdfImageFixture.AssertFailure(withoutEolResult, PdfImageDecodeStatus.Invalid, "invalid-image-data");
    }

    /// <summary>Proves that a stream whose rows end early (a short row followed by an <c>EOL</c>) is repaired at that <c>EOL</c>.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CcittShortRow_IsRepairedAtNextEol()
    {
        // Arrange: white 3 then black 3 is only 6 of 16 pixels
        var scenario = CcittScenarios.Damaged(0, eol: true, limit: 1, [3], "1000 10");

        // Act
        var result = CcittHarness.AssertDecodes(scenario.Pdf, scenario.Expected);

        // Assert
        PdfImageFixture.AssertConversion(result, "ccitt-damaged-rows-repaired");
    }

    /// <summary>Proves that damage beyond the limit (or any damage with no limit, or without EOLs to resynchronize at) is Invalid.</summary>
    [Theory]
    [InlineData(0, true, 1, new[] { 1, 3 })]
    [InlineData(0, true, 0, new[] { 2 })]
    [InlineData(4, true, 1, new[] { 1, 2 })]
    [InlineData(0, false, 5, new[] { 2 })]
    [InlineData(-1, false, 5, new[] { 2 })]
    public void PdfImageDecoder_Decode_CcittDamagedRowsBeyondLimit_IsInvalid(int k, bool eol, int limit, int[] damagedRows)
    {
        // Arrange
        var scenario = CcittScenarios.Damaged(k, eol, limit, damagedRows);

        // Act / Assert
        CcittHarness.AssertDecodeInvalid(scenario.Pdf);
    }

    /// <summary>Proves that truncated data (cut inside the rows, or inside a row) is Invalid.</summary>
    [Theory]
    [InlineData(-1, 6)]
    [InlineData(0, 6)]
    [InlineData(1, 6)]
    [InlineData(0, 1)]
    [InlineData(0, 0)]
    public void PdfImageDecoder_Decode_CcittTruncatedData_IsInvalid(int k, int tenths)
    {
        // Arrange
        var scenario = CcittScenarios.Truncated(k, tenths);

        // Act / Assert
        CcittHarness.AssertDecodeInvalid(scenario.Pdf);
    }

    /// <summary>Proves that data that is not CCITT data at all (all zero bits, pseudo-random bytes) is Invalid.</summary>
    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(-1, 1)]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    public void PdfImageDecoder_Decode_CcittGarbage_IsInvalid(int k, int kind)
    {
        // Arrange
        var bytes = kind == 0 ? new byte[24] : CcittScenarios.RandomBytes(48, 7);
        var scenario = CcittScenarios.Garbage(k, bytes);

        // Act / Assert
        CcittHarness.AssertDecodeInvalid(scenario.Pdf);
    }

    /// <summary>Proves that Group 3 data is held to the decoder's pixel limit, whether or not <c>/Rows</c> is given.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PdfImageDecoder_Decode_CcittGroup3BeyondMaxPixels_IsTooLarge(bool rowsGiven)
    {
        // Arrange
        var scenario = CcittScenarios.Matrix(0, false, false, false, true, rowsGiven);

        // Act
        var result = PdfImageFixture.DecodeImage(scenario.Pdf, new PdfImageDecodeOptions { MaxPixels = 100 });

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.TooLarge, "image-too-large");
    }

    /// <summary>Proves that a Group 3 image with a multi-component color space is still reported as an unsupported color space.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CcittGroup3WithRgbColorSpace_ReportsUnsupportedColorSpace()
    {
        // Arrange
        var expected = CcittHarness.Pattern("text", 8, 2);
        var data = CcittTestEncoder.Encode(expected, new CcittTestEncoder.Options(0));
        var image = PdfImageFixture.Image(
            "/Width 8 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 1 /Filter /CCITTFaxDecode /DecodeParms << /K 0 /Columns 8 /Rows 2 >>",
            data);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Unsupported, "unsupported-color-space");
    }
}
