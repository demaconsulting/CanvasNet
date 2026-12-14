## PdfKit Verification

This document provides the verification evidence for the PdfKit Shared Package (`DemaConsulting.PdfKit.Core`).
Its requirements are in `docs/reqstream/shared/pdf-kit.yaml`; its integration design is in
`docs/design/shared/pdf-kit.md`.

### Required Functionality

CanvasNet.Pdf uses PdfKit as its only PDF parser: document structure and repair, page tree, encryption, stream
filters, content-stream interpretation and font resolution. Each of these advertised features must work
correctly for CanvasNet.Pdf to render a document, and its failure modes must map to CanvasNet's documented
exception contract.

### Verification Approach

PdfKit's own internal test suite belongs to the repository that produces it. In this repository PdfKit is
verified through downstream integration tests: `PdfDocument` tests (`PdfDocumentTests.cs`,
`PdfDocumentEncryptionTests.cs`, `PdfSystemIntegrationTests.cs` in `DemaConsulting.CanvasNet.Pdf.Tests`) build
small in-memory PDFs or open the fixture files under `PdfFixtures/` and assert on the public API results -
page count, page size and rotation, rendered pixel values, and thrown exception types. A passing run of each
test below is direct evidence that the PdfKit feature it exercises behaves as advertised, because the test's
expected values were derived independently of PdfKit (from the PDF specification, or by hand) and the test can
only observe PdfKit's behavior through CanvasNet.Pdf.

### Test Scenarios

#### CanvasNet-Shared-PdfKit-DocumentStructure

**Tests**: `PdfDocument_Open_ClassicXref_ResolvesRootAndPage`, `PdfDocument_Open_XrefStream_ResolvesRootAndPage`,
`PdfDocument_Open_ObjectStream_DecompressesAndResolvesCompressedPage`,
`PdfDocument_Open_HybridXref_ResolvesCompressedEntryViaXRefStm`,
`PdfDocument_Open_MalformedStartxref_FallsBackToLinearScan`,
`PdfDocument_Open_ClassicXref_EntryPointingAtWrongObjectHeader_IsRepaired`

**Scenario**: Each test opens a fixture or synthesized document using one cross-reference form (classic table,
cross-reference stream, object stream, hybrid, no usable cross-reference data, or a table pointing at the wrong
object) and reads the page count and page size.

**Expected**: The page count and size match the document's known content, proving the structure was resolved or
repaired.

#### CanvasNet-Shared-PdfKit-PageTree

**Tests**: `PdfDocument_PageTree_Traversal_ReportsAllPagesInDocumentOrder`,
`PdfDocument_PageTree_Inheritance_MediaBoxInheritedFromPagesNodeWhenPageOmitsIt`,
`PdfDocument_PageTree_CropBox_DeterminesThePageSize`,
`PdfDocument_PageTree_CycleRejection_ThrowsInvalidDataException`,
`PdfDocument_PageTree_NestingDepth_OpensWithinTheLimitAndFailsClosedBeyondIt`

**Scenario**: Documents with nested `/Kids`, an inherited `/MediaBox`, a `/CropBox`, a cyclic tree and a tree
nested at and beyond the depth limit are opened.

**Expected**: Pages are reported in document order with inherited attributes applied; a cyclic or too-deep tree
yields no usable pages and fails closed with `InvalidDataException` rather than hanging.

#### CanvasNet-Shared-PdfKit-Encryption

**Tests**: `PdfDocument_Open_EncryptedRc4_128Bit_DecryptsAndRenders`,
`PdfDocument_Open_EncryptedAesV2_128Bit_DecryptsAndRenders`,
`PdfDocument_Open_EncryptedAesV3_R5_DecryptsAndRenders`,
`PdfDocument_Open_EncryptedAesV3_R6_CorrectOwnerPassword_DecryptsAndRenders`,
`PdfDocument_Open_Encrypted_EmptyOwnerPassword_OpensWithEmptyPassword`,
`PdfDocument_Open_Encrypted_IncorrectPassword_ThrowsUnsupportedImageFeatureException`,
`PdfDocument_Open_Encrypted_NoUsableEmptyPassword_ThrowsPasswordRequired`,
`PdfDocument_Open_EncryptedTrailer_ThrowsUnsupportedImageFeatureException`

**Scenario**: Encrypted documents built independently of PdfKit (RC4, AES-128, AES-256 R5 and R6) are opened
with the correct user or owner password, an empty password, a wrong password and no password, and a document
with an unsupported security handler is opened.

**Expected**: A correct password (or an empty password that works as user or owner password) decrypts the
content stream and paints the expected pixels; a missing or wrong password and an unsupported handler throw
`UnsupportedImageFeatureException` with the documented feature token.

#### CanvasNet-Shared-PdfKit-StreamFilters

**Tests**: `PdfDocument_Images_FlateDecodePngPredictor_DecodesExpectedPixels`,
`PdfDocument_Images_FlateDecodeTiffPredictor_DecodesExpectedPixels`,
`PdfDocument_Filters_LzwDecode_SpecExampleTable7_DecodesExpectedBytes`,
`PdfDocument_Filters_Ascii85Decode_FullGroup_DecodesExpectedBytes`,
`PdfDocument_Filters_AsciiHexDecode_HexDigitPairs_DecodesExpectedBytes`,
`PdfDocument_Filters_RunLengthDecode_RepeatRun_RepeatsSingleByte`,
`PdfDocument_Filters_FlateDecode_OutputExceedsMaxSize_ThrowsInvalidDataException`,
`PdfDocument_Images_Jpx_CombinedWithAnotherFilter_DecodesAfterLeadingFilters`

**Scenario**: Streams encoded with each filter (including the ISO 32000-1 LZW worked example, predictors, and a
decompression bomb) are decoded through their use as content streams or images; a JPX image preceded by another
filter exercises the remaining-filter hand-off.

**Expected**: Decoded bytes or pixels match the independently known values; an oversized expansion throws
`InvalidDataException`; the hand-off yields the same pixels as the unfiltered image.

#### CanvasNet-Shared-PdfKit-ContentInterpretation

**Tests**: `CanvasNetPdf_SystemIntegration_PdfRender_FilledRectangleAndStrokedLine_PaintsExpectedPixels`,
`PdfDocument_Images_DoOperator_FormXObject_PaintsNestedContentStream`,
`PdfDocument_Images_DoOperator_SelfReferencingFormXObject_IsSkipped`,
`PdfDocument_Text_ShowText_PaintsGlyphAtComposedTextRenderingMatrix`,
`PdfDocument_PathOps_MalformedOperandCount_IsTolerated`,
`PdfDocument_GraphicsState_ExcessiveQNestingDepth_ThrowsInvalidDataException`

**Scenario**: Pages with path, Form XObject and text content are rendered; a self-referencing form and a
malformed operator are tolerated; extreme `q` nesting is exercised.

**Expected**: The expected pixels are painted at the expected positions, defects are skipped without throwing,
and the nesting limit throws `InvalidDataException`.

#### CanvasNet-Shared-PdfKit-Fonts

**Tests**: `PdfDocument_Fonts_Differences_OverridesBaseEncodingCode`,
`PdfDocument_Fonts_Differences_LigatureUnderscoreName_ResolvesViaEnrichedEmbeddedFontGlyphMap`,
`PdfDocument_Fonts_Widths_ExplicitEntry_DeterminesAdvance`,
`PdfDocument_ShowText_Type0_TwoByteCodes_ShowsEachGlyphAtCorrectPosition`,
`PdfDocument_Fonts_Type0_Widths_WArrayRangeForm_DeterminesAdvance`,
`PdfDocument_Fonts_Type3_Widths_ScaledViaFontMatrix_DeterminesAdvance`,
`PdfDocument_Fonts_ZapfDingbatsDifferencesGlyphName_PaintsSameGlyphAsBuiltInEncoding`,
`PdfDocument_Fonts_Type3_MalformedFontDictionary_IsTolerated`

**Scenario**: Text is shown with fonts that use `/Differences` encodings, ligature glyph names, `/Widths`, Type 0
CID fonts with `/W` arrays, Type 3 fonts and Zapf Dingbats names; a malformed Type 3 font dictionary is
rendered.

**Expected**: Each glyph is selected by the right code or name and advances by the right width, so the painted
ink lands at the independently computed positions; the malformed font is tolerated.

### Requirements Coverage

- **`CanvasNet-Shared-PdfKit-DocumentStructure`**, **`-PageTree`**, **`-Encryption`**, **`-StreamFilters`**,
  **`-ContentInterpretation`**, **`-Fonts`**: the tests listed under the heading of the same name above.
