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
`PdfDocumentEncryptionTests.cs`, `PdfDocumentTransparencyTests.cs`, `PdfSystemIntegrationTests.cs` in
`DemaConsulting.CanvasNet.Pdf.Tests`) build small in-memory PDFs or open the fixture files under `PdfFixtures/` and
assert on the public API results - page count, page size and rotation, rendered pixel values, and thrown exception
types. A passing run of each test below is direct evidence that the PdfKit feature it exercises behaves as advertised,
because the test's expected values were derived independently of PdfKit (from the PDF specification, or by hand) and
the test can only observe PdfKit's behavior through CanvasNet.Pdf.

Each requirement names the tests that evidence it; every test below is an executable test that exists in
`DemaConsulting.CanvasNet.Pdf.Tests`, and no behavior is evidenced by reasoning alone.

### Exception Contract

PdfKit reports three kinds of failure, and CanvasNet.Pdf maps each to its documented exception by the exception type and
its stable `PdfException.Code` (a `PdfErrorCodes` constant), never by the message text:

- `PdfPasswordException` (missing or wrong password) → `UnsupportedImageFeatureException`, feature
  `pdf-encrypted-incorrect-password` for the code `encryption.password-incorrect` and `pdf-encrypted-password-required`
  otherwise (`encryption.password-required`).
- `PdfUnsupportedFeatureException` (security handler, revision or crypt filter) → `UnsupportedImageFeatureException`,
  feature `pdf-unsupported`.
- Any other `PdfException` → `InvalidDataException`; while rendering, the limit codes `limit.exceeded`,
  `limit.decoded-size` and `limit.nesting-depth` (a spent resource limit) → `PdfRenderLimitException`, reported as
  `InvalidDataException`. The predictor row-size bound (`format.predictor-row-size`) is not a limit but malformed data,
  and is skipped like any other unreadable object.

PdfKit's two exception types are distinct, which is what `CanvasNet-Shared-PdfKit-EncryptionPasswordRejection` and
`CanvasNet-Shared-PdfKit-EncryptionUnsupportedHandler` require of it; CanvasNet.Pdf deliberately maps both to one
exception type of its own (`UnsupportedImageFeatureException`) and keeps them apart through the `Feature` token. The
downstream tests assert the CanvasNet exception type and the token, which can only be correct if PdfKit told the two
apart (and, for the password, told a missing one from a wrong one by its code).

### Test Scenarios

#### CanvasNet-Shared-PdfKit-DocumentStructure

**Tests**: `PdfDocument_Open_ClassicXref_ResolvesRootAndPage`, `PdfDocument_Open_XrefStream_ResolvesRootAndPage`,
`PdfDocument_Open_ObjectStream_DecompressesAndResolvesCompressedPage`,
`PdfDocument_Open_HybridXref_ResolvesCompressedEntryViaXRefStm`

**Scenario**: Each test opens a fixture using one cross-reference form (classic table, cross-reference stream, object
stream, hybrid) and reads the page count and page size.

**Expected**: The page count and size match the document's known content, proving the structure was resolved.

#### CanvasNet-Shared-PdfKit-DocumentRepair

**Tests**: `PdfDocument_Open_MalformedStartxref_FallsBackToLinearScan`,
`PdfDocument_Open_ClassicXref_EntryPointingAtWrongObjectHeader_IsRepaired`

**Scenario**: A document with no usable cross-reference data, and a classic table whose entry points at another
object's header, are opened.

**Expected**: The page count and size match the document's known content, proving the objects were recovered from the
file itself.

#### CanvasNet-Shared-PdfKit-DocumentRepairObjHeaderInStreamPayload

**Test**: `PdfDocument_Open_LinearScanFallback_ObjMarkerInsideStreamPayload_DoesNotCorruptOffsets`

**Scenario**: A document without cross-reference data holds an object header only as text inside a stream payload.

**Expected**: The page count and size match the real objects, not the decoy.

#### CanvasNet-Shared-PdfKit-DocumentRepairObjHeaderInDictionaryValue

**Test**: `PdfDocument_Open_LinearScanFallback_ObjMarkerInsideNonStreamDictionaryValue_DoesNotCorruptOffset`

**Scenario**: An object header appears only as text inside a dictionary value of a non-stream object.

**Expected**: The real objects resolve at the right offsets.

#### CanvasNet-Shared-PdfKit-DocumentRepairStreamKeywordInDictionaryValue

**Test**: `PdfDocument_Open_LinearScanFallback_StreamWordInsideDictionaryValue_DoesNotSkipFollowingObject`

**Scenario**: The word `stream` appears only inside a dictionary value.

**Expected**: The object after it is still found.

#### CanvasNet-Shared-PdfKit-DocumentRepairObjHeaderInMultilineString

**Test**: `PdfDocument_Open_LinearScanFallback_ObjectHeaderDecoyInsideMultilineString_DoesNotCorruptOffsets`

**Scenario**: A string spanning lines contains a line that looks like an object header.

**Expected**: The decoy is ignored and the real objects resolve.

#### CanvasNet-Shared-PdfKit-DocumentRepairObjNumberTokenSuffix

**Test**: `PdfDocument_Open_LinearScanFallback_ObjectNumberAsTokenSuffix_DoesNotCorruptOffset`

**Scenario**: An object number that is only the suffix of a longer token precedes an `obj` keyword.

**Expected**: The decoy is ignored and the real objects resolve.

#### CanvasNet-Shared-PdfKit-DocumentRepairObjNumberNameToken

**Test**: `PdfDocument_Open_LinearScanFallback_ObjectNumberAsNameToken_DoesNotCorruptOffset`

**Scenario**: An object number that is only part of a name precedes an `obj` keyword.

**Expected**: The decoy is ignored and the real objects resolve.

#### CanvasNet-Shared-PdfKit-DocumentRepairHexStringAngleBracket

**Test**: `PdfDocument_Open_LinearScanFallback_SecondAngleBracketAsHexStringStart_DoesNotCorruptOffset`

**Scenario**: A hex string starts right after a second angle bracket and contains object-header-like text.

**Expected**: The text is treated as string content and the real objects resolve.

#### CanvasNet-Shared-PdfKit-DocumentRepairTrailerInStreamPayload

**Test**: `PdfDocument_Open_LinearScanFallback_TrailerKeywordInsideStreamPayload_DoesNotReplaceRealTrailer`

**Scenario**: The `trailer` keyword appears as text inside a stream payload.

**Expected**: The real trailer is used: the catalog resolves and the page size matches.

#### CanvasNet-Shared-PdfKit-DocumentRepairTrailerInComment

**Test**: `PdfDocument_Open_LinearScanFallback_TrailerKeywordInCommentOutsideStream_DoesNotReplaceRealTrailer`

**Scenario**: The `trailer` keyword appears as text inside a comment.

**Expected**: The real trailer is used.

#### CanvasNet-Shared-PdfKit-DocumentRepairTrailerAsName

**Test**: `PdfDocument_Open_LinearScanFallback_TrailerKeywordAsNameToken_DoesNotReplaceRealTrailer`

**Scenario**: The `trailer` keyword appears only as part of a name.

**Expected**: The real trailer is used.

#### CanvasNet-Shared-PdfKit-DocumentRepairTrailerAfterHashByte

**Test**: `PdfDocument_Open_LinearScanFallback_TrailerKeywordAfterHashByte_DoesNotReplaceRealTrailer`

**Scenario**: The `trailer` keyword follows a hash byte in a name.

**Expected**: The real trailer is used.

#### CanvasNet-Shared-PdfKit-DocumentRepairManyStreamPayloadsBeforeTrailer

**Test**: `PdfDocument_Open_LinearScanFallback_ManyStreamPayloadRangesBeforeTrailer_StillResolvesTrailer`

**Scenario**: Many stream payloads precede the real trailer.

**Expected**: The real trailer is still found.

#### CanvasNet-Shared-PdfKit-DocumentRepairStartxrefTokenSuffix

**Test**: `PdfDocument_Open_ClassicXref_StartxrefAsTokenSuffix_DoesNotRedirectToBogusOffset`

**Scenario**: A classic document holds `startxref` as the suffix of a longer token.

**Expected**: The document is not redirected to a bogus revision; its real objects resolve.

#### CanvasNet-Shared-PdfKit-DocumentRepairStartxrefNameToken

**Test**: `PdfDocument_Open_ClassicXref_StartxrefAsNameToken_DoesNotRedirectToBogusOffset`

**Scenario**: A classic document holds `startxref` as part of a name.

**Expected**: The document is not redirected to a bogus revision; its real objects resolve.

#### CanvasNet-Shared-PdfKit-DocumentRepairEarlyEndstreamInPayload

**Test**: `PdfDocument_Open_LinearScanFallback_EarlyFalseEndstreamInPayload_DoesNotCorruptOffsets`

**Scenario**: A stream payload contains an early false `endstream` keyword.

**Expected**: Every object after the stream resolves at the right offset.

#### CanvasNet-Shared-PdfKit-DocumentRepairEarlyEndstreamIndirectLength

**Test**: `PdfDocument_Open_LinearScanFallback_EarlyFalseEndstreamWithIndirectLength_DoesNotCorruptOffsets`

**Scenario**: A stream with an indirect `/Length` contains an early false `endstream` keyword.

**Expected**: Every object after the stream resolves at the right offset.

#### CanvasNet-Shared-PdfKit-DocumentRepairCommentBeforeEndstream

**Test**: `PdfDocument_Open_LinearScanFallback_CommentBeforeDeclaredLengthEndstream_DoesNotCorruptOffsets`

**Scenario**: A comment sits between a stream's declared length and its `endstream` keyword.

**Expected**: Every object after the stream resolves at the right offset.

#### CanvasNet-Shared-PdfKit-DocumentRepairCommentBeforeEndobj

**Test**: `PdfDocument_Open_LinearScanFallback_CommentBeforeEndobj_DoesNotCorruptOffsets`

**Scenario**: A comment precedes an object's `endobj` keyword.

**Expected**: Every object after it resolves at the right offset.

#### CanvasNet-Shared-PdfKit-DocumentRepairUnterminatedCommentAtScanBound

**Test**: `PdfDocument_Open_LinearScanFallback_UnterminatedCommentAtForwardScanBound_DoesNotCorruptOffsets`

**Scenario**: A comment is still unterminated where the scan for the end of a stream stops.

**Expected**: Every object resolves at the right offset.

#### CanvasNet-Shared-PdfKit-DocumentRepairObjHeaderNotAtLineStart

**Test**: `PdfDocument_Open_LinearScanFallback_ObjectHeaderNotAtLineStart_StillResolves`

**Scenario**: An object header does not start a line.

**Expected**: The object resolves.

#### CanvasNet-Shared-PdfKit-DocumentRepairCommentInObjHeader

**Test**: `PdfDocument_Open_LinearScanFallback_CommentInObjectHeader_ResolvesObject`

**Scenario**: A comment separates an object header from its `obj` keyword.

**Expected**: The object resolves.

#### CanvasNet-Shared-PdfKit-DocumentRepairUnterminatedStringBeforeHeader

**Test**:
`PdfDocument_Open_LinearScanFallback_UnrelatedUnterminatedLiteralStringBeforeObjectHeader_StillResolvesDocument`

**Scenario**: An unrelated unterminated string precedes an object header.

**Expected**: The document still resolves.

#### CanvasNet-Shared-PdfKit-DocumentRepairLongUnterminatedStringRun

**Test**: `PdfDocument_Open_LinearScanFallback_LongUnterminatedLiteralStringRun_OpensAndRenders`

**Scenario**: A document contains a long run of unterminated literal strings; it is opened and rendered.

**Expected**: The document opens and its content renders.

#### CanvasNet-Shared-PdfKit-DocumentRepairEncryptedObjectStream

**Test**: `PdfDocument_Open_Encrypted_LinearScanFallback_RecoversObjectsCompressedInObjectStream`

**Scenario**: An encrypted document without cross-reference data keeps its page in an object stream.

**Expected**: The compressed objects are recovered and the content renders.

#### CanvasNet-Shared-PdfKit-DocumentRepairUnsupportedFilterObjectStream

**Test**: `PdfDocument_Open_LinearScanFallback_UnsupportedFilterObjectStream_DoesNotAbortRecovery`

**Scenario**: One object stream uses an unsupported filter beside a readable one.

**Expected**: The objects of the readable stream still resolve.

#### CanvasNet-Shared-PdfKit-DocumentRepairLaterCompressedRedefinition

**Test**: `PdfDocument_Open_LinearScanFallback_LaterCompressedRedefinitionOverridesEarlierDirectObject`

**Scenario**: A compressed object redefines an earlier direct object.

**Expected**: The later compressed definition wins.

#### CanvasNet-Shared-PdfKit-PageTree

**Tests**: `PdfDocument_PageTree_Traversal_ReportsAllPagesInDocumentOrder`

**Scenario**: A document with nested `/Kids` arrays is opened and every page's size is read.

**Expected**: Pages are reported in document order.

#### CanvasNet-Shared-PdfKit-PageTreeInheritance

**Tests**: `PdfDocument_PageTree_Inheritance_MediaBoxInheritedFromPagesNodeWhenPageOmitsIt`

**Scenario**: A page that omits `/MediaBox` under a `/Pages` node that declares one is opened.

**Expected**: The page reports the inherited media box's size.

#### CanvasNet-Shared-PdfKit-PageTreeCropBox

**Tests**: `PdfDocument_PageTree_CropBox_DeterminesThePageSize`,
`PdfDocument_PageTree_CropBoxBeyondTheMediaBox_IsClippedToTheMediaBox`,
`CanvasNetPdf_SystemIntegration_PdfGetPageInfo_CropBoxBeyondMediaBox_ReportsClippedSize`

**Scenario**: Pages with a `/CropBox` inside the `/MediaBox`, a `/CropBox` that extends beyond it, and (in the system
test) a `/CropBox` that overlaps it only partly are opened and their size read.

**Expected**: The size is that of the crop box limited to the media box. PdfKit owns this clipping: CanvasNet.Pdf reads
the crop box PdfKit reports and does not clip a second time, so these tests are the evidence of the boundary.

#### CanvasNet-Shared-PdfKit-PageTreeCycleTolerance

**Tests**: `PdfDocument_PageTree_CycleRejection_ThrowsInvalidDataException`,
`PdfDocument_PageTree_NestingDepth_OpensWithinTheLimitAndFailsClosedBeyondIt`

**Scenario**: A cyclic tree whose only page is unreachable, and trees nested at and beyond the depth limit, are
opened.

**Expected**: The enumeration terminates; a tree with no reachable page makes `Open` fail with `InvalidDataException`
(CanvasNet.Pdf's rule for a document with no usable page), and a tree within the limit opens.

#### CanvasNet-Shared-PdfKit-Encryption

**Tests**: `PdfDocument_Open_EncryptedRc4_128Bit_DecryptsAndRenders`,
`PdfDocument_Open_EncryptedAesV2_128Bit_DecryptsAndRenders`, `PdfDocument_Open_EncryptedAesV3_R5_DecryptsAndRenders`,
`PdfDocument_Open_EncryptedAesV3_R6_CorrectOwnerPassword_DecryptsAndRenders`

**Scenario**: Encrypted documents built independently of PdfKit (RC4, AES-128, AES-256 R5 and R6) are opened with the
correct password and rendered.

**Expected**: The content stream is decrypted and paints the expected pixels.

#### CanvasNet-Shared-PdfKit-EncryptionEmptyPassword

**Tests**: `PdfDocument_Open_Encrypted_EmptyOwnerPassword_OpensWithEmptyPassword`,
`CanvasNetPdf_SystemIntegration_PdfOpen_EncryptedEmptyUserPassword_OpensWithNullAndEmptyPassword`

**Scenario**: A document whose owner password is empty and a document whose user password is empty are opened with an
omitted password and with an empty password.

**Expected**: Both open and render the same content, whichever of the two the empty password authenticates as.

#### CanvasNet-Shared-PdfKit-EncryptionPasswordRejection

**Tests**: `PdfDocument_Open_Encrypted_IncorrectPassword_ThrowsUnsupportedImageFeatureException`,
`PdfDocument_Open_Encrypted_NoUsableEmptyPassword_ThrowsPasswordRequired`

**Scenario**: A document that needs a password is opened with a wrong password and with none.

**Expected**: `UnsupportedImageFeatureException` with feature `pdf-encrypted-incorrect-password` for the wrong password
and `pdf-encrypted-password-required` for the missing one (see *Exception Contract*).

#### CanvasNet-Shared-PdfKit-EncryptionUnsupportedHandler

**Tests**: `PdfDocument_Open_EncryptedTrailer_ThrowsUnsupportedImageFeatureException`

**Scenario**: A document whose security handler is not `/Standard` is opened.

**Expected**: `UnsupportedImageFeatureException` with feature `pdf-unsupported`, distinct from both password features.

#### CanvasNet-Shared-PdfKit-StreamFilters

**Tests**: `PdfDocument_Filters_LzwDecode_SpecExampleTable7_DecodesExpectedBytes`,
`PdfDocument_Filters_Ascii85Decode_FullGroup_DecodesExpectedBytes`,
`PdfDocument_Filters_AsciiHexDecode_HexDigitPairs_DecodesExpectedBytes`,
`PdfDocument_Filters_RunLengthDecode_RepeatRun_RepeatsSingleByte`

**Scenario**: Streams encoded with each filter (including the ISO 32000-1 LZW worked example) are decoded through
their use as content streams.

**Expected**: The decoded bytes match the independently known values.

#### CanvasNet-Shared-PdfKit-StreamPredictors

**Tests**: `PdfDocument_Images_FlateDecodePngPredictor_DecodesExpectedPixels`,
`PdfDocument_Images_FlateDecodeTiffPredictor_DecodesExpectedPixels`

**Scenario**: Images compressed with Flate and a PNG or TIFF predictor are placed on a page.

**Expected**: The pixels equal those of the unpredicted image.

#### CanvasNet-Shared-PdfKit-StreamDecodedSizeBound

**Tests**: `PdfDocument_Filters_FlateDecode_OutputExceedsMaxSize_ThrowsInvalidDataException`

**Scenario**: A small stream that expands far beyond the decoded-size budget is decoded.

**Expected**: Decoding stops and CanvasNet.Pdf reports `InvalidDataException`.

#### CanvasNet-Shared-PdfKit-StreamRemainingFilters

**Tests**: `PdfDocument_Images_Jpx_CombinedWithAnotherFilter_DecodesAfterLeadingFilters`

**Scenario**: A JPX image preceded by another filter is placed on a page.

**Expected**: The leading filter is decoded by PdfKit and the JPX data handed over still named, giving the same pixels
as the unfiltered image.

#### CanvasNet-Shared-PdfKit-ImageListing

**Tests**: `PdfImageDecoder_Decode_InlineGrayWithAbbreviations_Decodes`,
`PdfImageDecoder_Decode_InlineNamedColorSpace_ResolvesThroughPageResources`,
`PdfImageDecoder_Decode_InlineImageInForm_ResolvesThroughFormResources`,
`PdfImageDecoder_Decode_XObjectAndInlineOnOnePage_DecodeIndependently`,
`CanvasNetPdf_SystemIntegration_PdfImageDecoder_Decode_ImagesOfAPage_DeliverFilesOrReasons`

**Scenario**: Pages with image XObjects and inline images (written with abbreviated keys and names, and with a color
space given by a resource name defined by the page or by the form that draws the image) are listed by PdfKit and each
image is decoded.

**Expected**: The expanded dictionary, the source resources and the data with only the non-image filters removed are
enough to decode every image to its exact pixels.

#### CanvasNet-Shared-PdfKit-ImageMaskModel

**Tests**: `PdfImageDecoder_Decode_ImageMask_IsBlackOnTransparent`,
`PdfImageDecoder_Decode_SoftMaskWithMatte_UnpremultipliesColors`,
`PdfImageDecoder_Decode_ExplicitStencilMask_BecomesAlpha`,
`PdfImageDecoder_Decode_ColorKeyMask_MakesMatchingPixelsTransparent`,
`PdfImageDecoder_Decode_JpxSMaskInDataOne_AppliesOpacityChannel`

**Scenario**: Images that are stencil masks, or have a soft mask with a matte, an explicit mask, a color key or a
JPEG 2000 opacity setting, are listed and decoded.

**Expected**: The masking entries PdfKit reports decide the passthrough rule and the mask objects it reads give the
expected alpha.

#### CanvasNet-Shared-PdfKit-ContentInterpretation

**Tests**: `CanvasNetPdf_SystemIntegration_PdfRender_FilledRectangleAndStrokedLine_PaintsExpectedPixels`,
`PdfDocument_Images_DoOperator_FormXObject_PaintsNestedContentStream`,
`PdfDocument_Text_ShowText_PaintsGlyphAtComposedTextRenderingMatrix`

**Scenario**: Pages with path, Form XObject and text content are rendered.

**Expected**: The expected pixels are painted at the expected positions.

#### CanvasNet-Shared-PdfKit-ContentLeniency

**Tests**: `PdfDocument_PathOps_MalformedOperandCount_IsTolerated`,
`PdfDocument_Images_DoOperator_SelfReferencingFormXObject_IsSkipped`

**Scenario**: A rectangle operator with too few operands, and a form that invokes itself, are rendered.

**Expected**: The render completes without throwing, the defect is recorded as a content issue, and the rest of the
page is painted.

#### CanvasNet-Shared-PdfKit-ContentLimits

**Tests**: `PdfDocument_GraphicsState_ExcessiveQNestingDepth_ThrowsInvalidDataException`,
`PdfDocument_Patterns_ManyTilingCells_CombinedOperationsExceedLimit_ThrowsInvalidDataException`,
`PdfDocument_Render_ManySoftMaskGroups_CombinedOperationsExceedLimit_ThrowsInvalidDataException`

**Scenario**: Extreme `q` nesting, a pattern with many cells and a page with many mask groups are rendered with lowered
limits.

**Expected**: Each fails with `InvalidDataException`; the last two prove that the limits are applied to the render as a
whole rather than to each nested run.

#### CanvasNet-Shared-PdfKit-SharedBudget

**Tests**: `PdfDocument_Patterns_ManyTilingCells_CombinedOperationsExceedLimit_ThrowsInvalidDataException`,
`PdfDocument_Patterns_ManyTilingCells_CombinedContentBytesExceedLimit_ThrowsInvalidDataException`,
`PdfDocument_Patterns_ManyTilingCells_CombinedContentValuesExceedLimit_ThrowsInvalidDataException`,
`PdfDocument_Patterns_ManyTilingCellsWithFonts_CombinedFontBytesExceedLimit_ThrowsInvalidDataException`,
`PdfDocument_Fonts_MultiPageFontBytes_AreChargedToEveryRender`,
`PdfDocument_Text_Type3ClipGlyphProcedures_CountInRenderWideOperationBudget`,
`PdfDocument_Render_ManySoftMaskGroups_CombinedOperationsExceedLimit_ThrowsInvalidDataException`,
`PdfDocument_Render_ManySoftMaskGroups_CombinedContentBytesExceedLimit_ThrowsInvalidDataException`,
`PdfDocument_Render_ManySoftMaskGroups_CombinedContentValuesExceedLimit_ThrowsInvalidDataException`

**Scenario**: Pages with 30 tiling-pattern fills or 40 soft-mask fills, and a page whose pattern cells load 20 fonts,
are rendered with one limit lowered at a time (operations, decoded content bytes, parsed content values, font bytes)
to a value that the page alone and every nested run alone stay under but that their sum exceeds, and again with the
limit raised.

**Expected**: With the lowered limit the render fails with `InvalidDataException` whose message names the limit
(`OperationLimitReached`, `MaxContentBytes`, `MaxContentValues` or `MaxFontBytes`); with the raised limit the same
page renders. Both prove that every interpreter of the render draws on one budget, so nesting cannot multiply it.

#### CanvasNet-Shared-PdfKit-RunStatistics

**Tests**: `PdfDocument_Patterns_ManyTilingCells_StatisticsCountPageAndEveryCell`,
`PdfDocument_Render_ManySoftMaskGroups_StatisticsCountPageAndEveryGroup`

**Scenario**: The same pages are rendered with the default limits and the statistics of the render (PdfKit's
`PdfRunStatistics` of the shared budget) are read.

**Expected**: The decoded content bytes, parsed content values and (for the tiling page) operations exceed what the page
alone consumes, and the limits of the tests of `-SharedBudget`, so each nested run adds its work to the render's totals.
The assertions are deterministic counts, not timings.

#### CanvasNet-Shared-PdfKit-DistinctLimitCodes

**Tests**: `PdfImageDecoder_MapFailure_DistinctCodes_AreMappedByCodeNotByMessage`,
`PdfImageDecoder_Decode_OversizedPredictorRow_ReportsInvalidWithPdfKitCode`,
`PdfDocument_Images_FlateDecodePredictorRowSizeBeyondBound_SkipsImageAndNotesMalformedData`,
`PdfDocument_Filters_FlateDecode_OutputExceedsMaxSize_ThrowsInvalidDataException`

**Scenario**: Exceptions with the codes `limit.decoded-size`, `limit.exceeded` and `format.predictor-row-size`, whose
messages say the opposite of their meaning, are mapped; an image with a predictor row of two billion samples is decoded
and rendered; a stream that expands past the decoded-size bound is rendered.

**Expected**: The decoded-size overflow and the spent budget are limit failures (too large; `InvalidDataException` while
rendering) whatever their message says; the predictor row size is malformed data (invalid, with the code in the reason)
and, while rendering, the image is skipped with a `pdf-image-malformed` note and the page is still produced.

#### CanvasNet-Shared-PdfKit-Fonts

**Tests**: `PdfDocument_Fonts_Differences_OverridesBaseEncodingCode`,
`PdfDocument_Fonts_Widths_ExplicitEntry_DeterminesAdvance`

**Scenario**: Text is shown with a simple font that overrides a code through `/Differences` and declares `/Widths`.

**Expected**: The glyph is selected by the overridden code and advances by the declared width.

#### CanvasNet-Shared-PdfKit-FontsGlyphNames

**Tests**: `PdfDocument_Fonts_Differences_LigatureUnderscoreName_ResolvesViaEnrichedEmbeddedFontGlyphMap`,
`PdfDocument_Fonts_ZapfDingbatsDifferencesGlyphName_PaintsSameGlyphAsBuiltInEncoding`

**Scenario**: Text is shown with an underscore ligature glyph name and with a ZapfDingbats glyph name.

**Expected**: Each name resolves to its glyph, and the ZapfDingbats name paints the same glyph as the built-in encoding.

#### CanvasNet-Shared-PdfKit-FontsComposite

**Tests**: `PdfDocument_ShowText_Type0_TwoByteCodes_ShowsEachGlyphAtCorrectPosition`,
`PdfDocument_Fonts_Type0_Widths_WArrayRangeForm_DeterminesAdvance`

**Scenario**: Two-byte codes are shown with a Type 0 font whose `/W` array uses the range form.

**Expected**: Each glyph is placed at the position its width puts it.

#### CanvasNet-Shared-PdfKit-FontsType3

**Tests**: `PdfDocument_Fonts_Type3_Widths_ScaledViaFontMatrix_DeterminesAdvance`

**Scenario**: Text is shown with a Type 3 font whose widths are scaled by its `/FontMatrix`.

**Expected**: The glyphs advance by the scaled widths.

#### CanvasNet-Shared-PdfKit-FontsMalformedTolerance

**Tests**: `PdfDocument_Fonts_Type3_MalformedFontDictionary_IsTolerated`,
`PdfDocument_Fonts_Type0_MissingDescendantFonts_IsTolerated`

**Scenario**: A Type 3 font with a malformed dictionary and a Type 0 font with no descendant are rendered.

**Expected**: The render completes without throwing and the rest of the page is painted.

### Requirements Coverage

Every requirement in `docs/reqstream/shared/pdf-kit.yaml` has a heading of the same name above, and each of its linked
tests is listed under that heading: `CanvasNet-Shared-PdfKit-DocumentStructure`, `-DocumentRepair`, `-PageTree`,
`-PageTreeInheritance`, `-PageTreeCropBox`, `-PageTreeCycleTolerance`, `-Encryption`, `-EncryptionEmptyPassword`,
`-EncryptionPasswordRejection`, `-EncryptionUnsupportedHandler`, `-StreamFilters`, `-StreamPredictors`,
`-StreamDecodedSizeBound`, `-StreamRemainingFilters`, `-ImageListing`, `-ImageMaskModel`, `-ContentInterpretation`,
`-ContentLeniency`, `-ContentLimits`, `-SharedBudget`, `-RunStatistics`, `-DistinctLimitCodes`,
`-Fonts`, `-FontsGlyphNames`, `-FontsComposite`, `-FontsType3` and `-FontsMalformedTolerance`.
