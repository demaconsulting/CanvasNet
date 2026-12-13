namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     The tests whose assertion is about the built-in parser or interpreter itself rather than about the
///     rendering, and that the PdfKit-driven path therefore cannot pass as written, with the reason. Matched by
///     exact test method name (every theory case of a method is covered); the list holds exactly the tests that
///     fail on the PdfKit path, nothing broader. Each reason starts with the classification used in the trial
///     report: <c>(b)</c> an intentional PdfKit behavior difference (more lenient parsing, issues instead of
///     exceptions, broader support) that is an expected change when PdfKit replaces the built-in parser, or
///     <c>(c)</c> a PdfKit gap to raise upstream. A test that is an adapter bug never belongs here.
/// </summary>
internal static class PdfKitKnownDifferences
{
    /// <summary>The built-in object model, read through reflection.</summary>
    private const string Reflection = "(b) reads the built-in parser's object model or internals through reflection";

    /// <summary>PdfKit repairs damaged structure.</summary>
    private const string Repairs = "(b) PdfKit repairs a damaged document structure instead of rejecting the document";

    /// <summary>PdfKit's exceptions carry no feature token.</summary>
    private const string NoFeatureToken = "(c) PdfKit's exceptions carry no machine-readable feature token (the asserted token is lost)";

    /// <summary>PdfKit decodes damaged filter data leniently.</summary>
    private const string LenientFilter = "(b) PdfKit decodes damaged or over-long filter data leniently instead of failing";

    /// <summary>PdfKit loads fonts leniently.</summary>
    private const string LenientFont = "(b) PdfKit repairs, substitutes or ignores a malformed or unsupported font instead of rejecting the content";

    /// <summary>The failure is reported with PdfKit's own message.</summary>
    private const string Message = "(b) the failure is still reported as an exception, with PdfKit's message instead of the built-in one";

    /// <summary>Test method name to reason.</summary>
    private static readonly Dictionary<string, string> Differences = new(StringComparer.Ordinal)
    {
        ["PdfDocument_Open_Encrypted_CatalogOwnStringIsDecrypted"] = Reflection,
        ["PdfDocument_Open_Encrypted_LinearScanFallback_RecoversObjectsCompressedInObjectStream"] = Reflection,
        ["PdfDocument_Open_Encrypted_ObjStmContainedObjects_AreNeverDoubleDecrypted_DocumentedByDesign"] = Reflection,
        ["PdfDocument_Open_LinearScanFallback_LongUnterminatedLiteralStringRun_ScanWorkIsLinear"] = "(b) asserts the built-in linear-scan work counter",
        ["PdfDocument_GetStreamRawBytes_LengthOverflowsIntArithmetic_ThrowsInvalidDataException"] = Reflection,
        ["PdfDocument_Open_ClassicXref_EntryOffsetBeyondInt32Range_ThrowsInvalidDataException"] = Repairs,
        ["PdfDocument_Open_ClassicXref_EntryPointingAtWrongObjectHeader_ThrowsInvalidDataException"] = Repairs,
        ["PdfDocument_Open_ClassicXref_NonIntegerObjectNumberHeader_ThrowsInvalidDataException"] = Repairs,
        ["PdfDocument_Open_LinearScanFallback_CompressedObjectNonIntegerNumber_ThrowsInvalidDataException"] = Repairs,
        ["PdfDocument_Open_LinearScanFallback_ObjectStreamNonIntegerCount_ThrowsInvalidDataException"] = Repairs,
        ["PdfDocument_Open_ContainerLengthReferencesOwnCompressedObjectCycle_ThrowsInvalidDataException"] = Repairs,
        ["PdfDocument_PageTree_CycleRejection_ThrowsInvalidDataException"] = Repairs,
        ["PdfDocument_PageTree_ExcessiveNestingDepth_ThrowsInvalidDataException"] = Repairs,
        ["PdfDocument_Open_EncryptedTrailer_ThrowsUnsupportedImageFeatureException"] = NoFeatureToken,
        ["PdfDocument_Open_Encrypted_NonAsciiPassword_ThrowsUnsupportedImageFeatureException"] = NoFeatureToken,
        ["PdfDocument_Open_EncryptedAesV3_UnknownRevision_ThrowsUnsupportedImageFeatureException"] = NoFeatureToken,
        ["CanvasNetPdf_SystemIntegration_PdfEncryptDetection_EncryptedTrailerThrowsUnsupportedImageFeatureException"] = NoFeatureToken,
        ["PdfDocument_Filters_Ascii85Decode_MissingEodMarker_ThrowsInvalidDataException"] = LenientFilter,
        ["PdfDocument_Filters_AsciiHexDecode_MissingEodMarker_ThrowsInvalidDataException"] = LenientFilter,
        ["PdfDocument_Filters_LzwDecode_ClearCodeMidStream_ReinitializesTable"] = LenientFilter,
        ["PdfDocument_Filters_LzwDecode_MissingEodCode_ThrowsInvalidDataException"] = LenientFilter,
        ["PdfDocument_Filters_RunLengthDecode_RunExceedsRemainingBudget_ThrowsBeforeExceedingCap"] = Message,
        ["PdfDocument_Filters_RunLengthDecode_TruncatedRun_ThrowsInvalidDataException"] = LenientFilter,
        ["PdfDocument_Images_FlateDecodePngPredictor_HugeColorsAndColumns_ThrowsInvalidDataException"] = Message,
        ["PdfDocument_Images_FlateDecodeTiffPredictor_ColumnsOverflowsRowStride_ThrowsInvalidDataException"] = Message,
        ["PdfDocument_Images_Jpx_CombinedWithAnotherFilter_ThrowsInvalidDataException"] = "(b) PdfKit removes the leading filters and leaves the JPEG 2000 data to the decoder",
        ["PdfDocument_Fonts_Differences_NameBeforeStartingCode_ThrowsInvalidDataException"] = LenientFont,
        ["PdfDocument_Fonts_Type0_CidFontType0_NoFontFile3_ThrowsInvalidDataException"] = LenientFont,
        ["PdfDocument_Fonts_Type0_DescendantFontsNotSingleElement_ThrowsInvalidDataException"] = LenientFont,
        ["PdfDocument_Fonts_Type0_MissingDescendantFonts_ThrowsInvalidDataException"] = LenientFont,
        ["PdfDocument_Fonts_Type0_NoEmbeddedFontFile_ThrowsInvalidDataException"] = LenientFont,
        ["PdfDocument_Fonts_Type0_NonIdentityHEncoding_ThrowsUnsupportedImageFeatureException"] = "(b) PdfKit supports more composite-font encodings than the built-in path",
        ["PdfDocument_Fonts_Type0_Widths_MalformedWArray_ThrowsInvalidDataException"] = LenientFont,
        ["PdfDocument_Fonts_Type0_Widths_WArrayRangeFormExcessiveSpan_ThrowsInvalidDataException"] = LenientFont,
        ["PdfDocument_Fonts_Type3_CharProcsNotADictionary_ThrowsInvalidDataException"] = LenientFont,
        ["PdfDocument_Fonts_Type3_FontMatrixNonNumberEntry_ThrowsInvalidDataException"] = LenientFont,
        ["PdfDocument_Fonts_Type3_FontMatrixWrongArrayLength_ThrowsInvalidDataException"] = LenientFont,
        ["PdfDocument_Fonts_Type3_MissingCharProcs_ThrowsInvalidDataException"] = LenientFont,
        ["PdfDocument_Fonts_Type3_MissingFontMatrix_ThrowsInvalidDataException"] = LenientFont,
        ["PdfDocument_Fonts_UnrecognizedEncoding_ThrowsUnsupportedImageFeatureException"] = "(b) PdfKit supports more simple-font base encodings than the built-in path",
        ["PdfDocument_Fonts_UnsupportedSubtype_ThrowsUnsupportedImageFeatureException"] = "(b) PdfKit renders an MMType1 font with a substitute",
        ["PdfDocument_ShowText_Type0_OddByteLengthString_ThrowsInvalidDataException"] = LenientFont,
        ["PdfDocument_Text_RenderMode_ClipModes_Type3Font_ThrowsUnsupportedImageFeatureException"] = "(b) PdfKit interprets a Type 3 glyph under a clipping render mode instead of rejecting it",
        ["PdfDocument_Fonts_MacRomanEncoding_DiffersFromWinAnsiEncoding"] = "(c) PdfKit draws a glyph for a MacRoman code the font's cmap does not cover (a fallback by character code)",
        ["PdfDocument_Fonts_Widths_FontOwnAdvanceFallback_DeterminesAdvance"] = "(b) PdfKit advances by /MissingWidth (0) for a code outside /Widths, not by the font program's own advance",
        ["PdfDocument_Render_InvalidGsOperands_AreIgnored"] = "(b) PdfKit applies the last name of a gs operator with extra operands",
        ["PdfDocument_Tint_DeviceNTwelveColorants_ConvertsThroughTintTransform"] = "(c) PdfKit caps sc at four operands (a DeviceN color of more than four components set with sc)",
        ["PdfDocument_Functions_Type0_SizeElementNonFinite_ThrowsInvalidDataException"] = Message,
        ["PdfDocument_Functions_Type3_Stitching_NonFiniteBound_ThrowsInvalidDataException"] = Message,
        ["PdfDocument_Functions_Type3_Stitching_NonFiniteEncode_ThrowsInvalidDataException"] = Message,
        ["PdfDocument_GraphicsState_ExcessiveQNestingDepth_ThrowsInvalidDataException"] = Message,
    };

    /// <summary>Gets the reason a test is a known difference of the PdfKit-driven path.</summary>
    /// <param name="methodName">The test method name.</param>
    /// <param name="reason">The reason, when the test is a known difference.</param>
    /// <returns><see langword="true"/> when the test is a known difference.</returns>
    internal static bool TryGetReason(string methodName, out string reason)
    {
        if (Differences.TryGetValue(methodName, out var text))
        {
            reason = $"Known PdfKit-path difference {text}";
            return true;
        }

        reason = string.Empty;
        return false;
    }
}
