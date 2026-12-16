namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Tests of the <c>CCITTFaxDecode</c> filter (ITU-T T.4 Group 3, T.6 Group 4) as the page renderer paints it: each
///     test encodes a known black-and-white image (see <see cref="CcittTestEncoder"/>), renders a page that shows it 1:1 and asserts
///     the pixels and the notes. <see cref="PdfImageDecoderCcittTests"/> asserts the same scenarios through
///     <see cref="PdfImageDecoder"/>.
/// </summary>
public class PdfDocumentCcittTests
{
    /// <summary>Proves that every layout of Group 3 and Group 4 data (EOL, byte alignment, end of block, rows given or not) paints the encoded pixels.</summary>
    [Theory]
    [MemberData(nameof(CcittScenarios.MatrixCases), MemberType = typeof(CcittScenarios))]
    public void PdfDocument_Images_CcittFaxLayoutMatrix_PlacesExpectedPixels(
        int k, bool endOfLineFlag, bool dataEol, bool byteAlign, bool endOfBlock, bool rowsGiven)
    {
        // Arrange
        var scenario = CcittScenarios.Matrix(k, endOfLineFlag, dataEol, byteAlign, endOfBlock, rowsGiven);

        // Act / Assert
        CcittHarness.AssertRenders(scenario.Pdf, scenario.Expected);
    }

    /// <summary>Proves that white, black, alternating, text-like and long-run images round-trip through Group 4 and both Group 3 kinds of coding.</summary>
    [Theory]
    [MemberData(nameof(CcittScenarios.PatternCases), MemberType = typeof(CcittScenarios))]
    public void PdfDocument_Images_CcittFaxPatterns_PlacesExpectedPixels(int k, string pattern)
    {
        // Arrange
        var scenario = CcittScenarios.Pattern(k, pattern);

        // Act / Assert
        CcittHarness.AssertRenders(scenario.Pdf, scenario.Expected);
    }

    /// <summary>Proves that runs needing make-up and extended make-up codes (up to 2600 pixels) decode in every coding.</summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public void PdfDocument_Images_CcittFaxWideRuns_PlacesExpectedPixels(int k)
    {
        // Arrange
        var scenario = CcittScenarios.Wide(k);

        // Act / Assert
        CcittHarness.AssertRenders(scenario.Pdf, scenario.Expected);
    }

    /// <summary>Proves that <c>/BlackIs1</c>, <c>/Decode [1 0]</c> and <c>/ImageMask</c> act on Group 3 data as they do on Group 4.</summary>
    [Theory]
    [MemberData(nameof(CcittScenarios.LookCases), MemberType = typeof(CcittScenarios))]
    public void PdfDocument_Images_CcittFaxGroup3Output_AppliesPolarityDecodeAndStencil(int k, string look)
    {
        // Arrange
        var scenario = CcittScenarios.Look(k, look);

        // Act / Assert
        CcittHarness.AssertRenders(scenario.Pdf, scenario.Expected, scenario.Look);
    }

    /// <summary>Proves that hand-written ITU-T T.4 data (one-dimensional, mixed, default <c>/Columns</c>) decodes.</summary>
    [Fact]
    public void PdfDocument_Images_CcittFaxHandWrittenGroup3_PlacesExpectedPixels()
    {
        // Arrange
        var scenarios = new[] { CcittScenarios.HandWrittenGroup3(), CcittScenarios.HandWrittenMixed(), CcittScenarios.DefaultColumns() };

        // Act / Assert
        foreach (var scenario in scenarios)
        {
            CcittHarness.AssertRenders(scenario.Pdf, scenario.Expected);
        }
    }

    /// <summary>
    ///     Proves that a hand-decoded Group 4 image paints the pixels ITU-T T.6 gives: two bytes <c>0x36 0xC0</c> are
    ///     <c>001</c> (horizontal mode), <c>1011</c> (white run of 4), <c>011</c> (black run of 4) and padding, so an
    ///     8-column row is four white then four black pixels, also when the dictionary carries <c>/EndOfLine true</c>
    ///     (meaningless for Group 4, and ignored) and an eight-bit <c>/BitsPerComponent</c>, as a real-world file may.
    ///     The image is modeled on a corpus file (an 8x1 image with exactly these parameters and data).
    /// </summary>
    [Fact]
    public void PdfDocument_Images_CcittFaxGroup4HandDecoded_EndOfLineFlagIgnored_PlacesFourWhiteThenFourBlack()
    {
        // Arrange
        var expected = CcittHarness.Fill(8, 1, (x, _) => x >= 4);
        var pdf = CcittHarness.Pdf(
            8,
            1,
            "/Width 8 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /Filter /CCITTFaxDecode "
            + "/DecodeParms << /K -1 /Columns 8 /Rows 1 /EndOfLine true >>",
            [0x36, 0xC0]);

        // Act / Assert
        CcittHarness.AssertRenders(pdf, expected);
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
    public void PdfDocument_Images_CcittFaxRowsAbsent_InfersRowsFromData(int k, int dataRows, int declaredHeight, bool endOfBlock)
    {
        // Arrange
        var scenario = CcittScenarios.RowsAbsent(k, dataRows, declaredHeight, endOfBlock);

        // Act / Assert
        CcittHarness.AssertRenders(scenario.Pdf, scenario.Expected);
    }

    /// <summary>Proves that a declared <c>/Rows</c> is authoritative: the rows after it, and the end-of-block marker, are ignored.</summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(2)]
    public void PdfDocument_Images_CcittFaxRowsDeclared_IgnoresLaterRows(int k)
    {
        // Arrange
        var scenario = CcittScenarios.RowsSmallerThanData(k);

        // Act / Assert
        CcittHarness.AssertRenders(scenario.Pdf, scenario.Expected);
    }

    /// <summary>Proves that fill bits before an extended make-up code are not taken for an <c>EOL</c> in byte-aligned data without EOLs.</summary>
    [Fact]
    public void PdfDocument_Images_CcittFaxFillBitsBeforeExtendedMakeup_AreNotAnEol()
    {
        // Arrange
        var scenario = CcittScenarios.FillBitsBeforeExtendedMakeup();

        // Act / Assert
        CcittHarness.AssertRenders(scenario.Pdf, scenario.Expected);
    }

    /// <summary>Proves that the tag bit of mixed coding is read before each row even when no <c>EOL</c> precedes it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PdfDocument_Images_CcittFaxMixedWithoutEol_ReadsTagBits(bool byteAlign)
    {
        // Arrange
        var scenario = CcittScenarios.TagBitsWithoutEol(byteAlign);

        // Act / Assert
        CcittHarness.AssertRenders(scenario.Pdf, scenario.Expected);
    }

    /// <summary>
    ///     Proves that damaged rows within <c>/DamagedRowsBeforeError</c> are repaired with the row above (all white
    ///     for the first row) and noted, whatever the coding, and that the rows around them are unaffected.
    /// </summary>
    [Theory]
    [InlineData(0, 1, new[] { 2 })]
    [InlineData(0, 2, new[] { 1, 3 })]
    [InlineData(0, 3, new[] { 0 })]
    [InlineData(0, 3, new[] { 4, 5 })]
    [InlineData(1, 1, new[] { 2 })]
    [InlineData(4, 1, new[] { 2 })]
    [InlineData(4, 2, new[] { 0, 4 })]
    public void PdfDocument_Images_CcittFaxDamagedRowsWithinLimit_AreRepairedAndNoted(int k, int limit, int[] damagedRows)
    {
        // Arrange
        var scenario = CcittScenarios.Damaged(k, eol: true, limit, damagedRows);

        // Act
        using var outcome = CcittHarness.Render(scenario.Pdf, scenario.Expected);

        // Assert
        CcittHarness.AssertPixels(outcome.Surface, scenario.Expected);
        var note = Assert.Single(outcome.Notes);
        Assert.Equal("pdf-image-ccitt-damaged-rows-repaired", note.Code);
        Assert.Equal(ImageSources.ImageDiagnosticSeverity.Warning, note.Severity);
    }

    /// <summary>Proves that a row with the wrong length is repaired at the next <c>EOL</c> when <c>/EndOfLine</c> is true.</summary>
    [Fact]
    public void PdfDocument_Images_CcittFaxWrongLengthRowWithEol_IsRepairedAndNoted()
    {
        // Arrange
        var scenario = CcittScenarios.Damaged(0, eol: true, limit: 1, [2], CcittScenarios.TooLongRow);

        // Act
        using var outcome = CcittHarness.Render(scenario.Pdf, scenario.Expected);

        // Assert
        CcittHarness.AssertPixels(outcome.Surface, scenario.Expected);
        Assert.Equal("pdf-image-ccitt-damaged-rows-repaired", Assert.Single(outcome.Notes).Code);
    }

    /// <summary>Proves that a damaged row (even one read completely, with the wrong length) is not repaired without <c>/EndOfLine true</c>, whatever the limit.</summary>
    [Fact]
    public void PdfDocument_Images_CcittFaxDamagedRowWithoutEndOfLine_SkipsImage()
    {
        // Arrange: no EOL codes in the data, and EOL codes in the data under /EndOfLine false
        var withoutEols = CcittScenarios.Damaged(0, eol: false, limit: 3, [2], CcittScenarios.TooLongRow);
        var eolsNotDeclared = CcittScenarios.Damaged(0, eol: true, limit: 3, [2], endOfLineFlag: false);

        // Act / Assert
        CcittHarness.AssertRenderSkipped(withoutEols.Pdf, withoutEols.Width, withoutEols.Height);
        CcittHarness.AssertRenderSkipped(eolsNotDeclared.Pdf, eolsNotDeclared.Width, eolsNotDeclared.Height);
    }

    /// <summary>Proves that <c>/EndOfBlock</c> decides whether an <c>RTC</c> or <c>EOFB</c> ends the data when <c>/Rows</c> is absent.</summary>
    [Theory]
    [InlineData(0, true)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(2, false)]
    public void PdfDocument_Images_CcittFaxEndOfBlock_DecidesWhetherMarkerEndsData(int k, bool endOfBlock)
    {
        // Arrange
        var scenario = CcittScenarios.EndOfBlockFlag(k, endOfBlock);

        // Act / Assert
        CcittHarness.AssertRenders(scenario.Pdf, scenario.Expected);
    }

    /// <summary>Proves that for Group 4 an <c>EOFB</c> ends the data only when <c>/EndOfBlock</c> is true.</summary>
    [Fact]
    public void PdfDocument_Images_CcittFaxGroup4EndOfBlock_DecidesWhetherEofbEndsData()
    {
        // Arrange
        var ends = CcittScenarios.EndOfBlockFlag(-1, endOfBlock: true);
        var notAMarker = CcittScenarios.EndOfBlockFlag(-1, endOfBlock: false);

        // Act / Assert
        CcittHarness.AssertRenders(ends.Pdf, ends.Expected);
        CcittHarness.AssertRenderSkipped(notAMarker.Pdf, notAMarker.Width, notAMarker.Height);
    }

    /// <summary>Proves that six <c>EOL</c> codes whose tag bits are not all <c>1</c> are not an <c>RTC</c>.</summary>
    [Fact]
    public void PdfDocument_Images_CcittFaxSixEolsWithTwoDimensionalTags_AreNotAnRtc()
    {
        // Arrange
        var scenario = CcittScenarios.SixEolsWithTwoDimensionalTags();

        // Act / Assert
        CcittHarness.AssertRenders(scenario.Pdf, scenario.Expected);
    }

    /// <summary>Proves that a stream whose rows end early (a short row followed by an <c>EOL</c>) is repaired at that <c>EOL</c>.</summary>
    [Fact]
    public void PdfDocument_Images_CcittFaxShortRow_IsRepairedAtNextEol()
    {
        // Arrange: white 3 then black 3 is only 6 of 16 pixels
        var scenario = CcittScenarios.Damaged(0, eol: true, limit: 1, [3], "1000 10");

        // Act
        using var outcome = CcittHarness.Render(scenario.Pdf, scenario.Expected);

        // Assert
        CcittHarness.AssertPixels(outcome.Surface, scenario.Expected);
        Assert.Equal("pdf-image-ccitt-damaged-rows-repaired", Assert.Single(outcome.Notes).Code);
    }

    /// <summary>Proves that damage beyond the limit (or any damage with no limit, or without EOLs to resynchronize at) skips the image with a note.</summary>
    [Theory]
    [InlineData(0, true, 1, new[] { 1, 3 })]
    [InlineData(0, true, 0, new[] { 2 })]
    [InlineData(4, true, 1, new[] { 1, 2 })]
    [InlineData(0, false, 5, new[] { 2 })]
    [InlineData(-1, false, 5, new[] { 2 })]
    public void PdfDocument_Images_CcittFaxDamagedRowsBeyondLimit_SkipsImage(int k, bool eol, int limit, int[] damagedRows)
    {
        // Arrange
        var scenario = CcittScenarios.Damaged(k, eol, limit, damagedRows);

        // Act / Assert
        CcittHarness.AssertRenderSkipped(scenario.Pdf, scenario.Width, scenario.Height);
    }

    /// <summary>Proves that truncated data (cut inside the rows, or inside a row) skips the image with a note.</summary>
    [Theory]
    [InlineData(-1, 6)]
    [InlineData(0, 6)]
    [InlineData(1, 6)]
    [InlineData(0, 1)]
    [InlineData(0, 0)]
    public void PdfDocument_Images_CcittFaxTruncatedData_SkipsImage(int k, int tenths)
    {
        // Arrange
        var scenario = CcittScenarios.Truncated(k, tenths);

        // Act / Assert
        CcittHarness.AssertRenderSkipped(scenario.Pdf, scenario.Width, scenario.Height);
    }

    /// <summary>Proves that data that is not CCITT data at all (all zero bits, pseudo-random bytes) skips the image with a note.</summary>
    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(-1, 1)]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    public void PdfDocument_Images_CcittFaxGarbage_SkipsImage(int k, int kind)
    {
        // Arrange
        var bytes = kind == 0 ? new byte[24] : CcittScenarios.RandomBytes(48, 7);
        var scenario = CcittScenarios.Garbage(k, bytes);

        // Act / Assert
        CcittHarness.AssertRenderSkipped(scenario.Pdf, scenario.Width, scenario.Height);
    }
}
