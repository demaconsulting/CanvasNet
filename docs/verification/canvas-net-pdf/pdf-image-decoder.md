## PdfImageDecoder Unit Verification Design

This document describes the unit-level verification strategy for the `PdfImageDecoder` class and its supporting types
(`PdfImageDecodeOptions`, `PdfImageDecodeResult`, `PdfImageDecodeStatus`, `PdfImageConversion`, `PdfJpegHeader`).

`PdfImageDecoder` is distributed in the `DemaConsulting.CanvasNet.Pdf` NuGet package (namespace
`DemaConsulting.CanvasNet.Pdf`); its unit tests live in the sibling `DemaConsulting.CanvasNet.Pdf.Tests` project, in
the files `PdfImageDecoderTests.cs` (the contract) and its topic files `PdfImageDecoderTests.Filters.cs`,
`PdfImageDecoderTests.ColorSpaces.cs`, `PdfImageDecoderTests.Masks.cs`, `PdfImageDecoderTests.Jpeg.cs` and
`PdfImageDecoderTests.Inline.cs`, with `PdfImageLowBitDecodeTests.cs` and the shared helper `PdfImageFixture.cs`.

### Verification Approach

The unit is verified with unit tests that drive the public API end to end on synthetic PDFs. The helper
`PdfImageFixture` writes a one-page PDF around one image object (or inline image in the page content), opens it with
PdfKit, lists the page's images with `PdfImageExtractor`, calls `PdfImageDecoder.Decode` and loads the delivered PNG
with `PngCodec`, so each test states its case as the image dictionary and its data and asserts exact pixels (alpha
included), the status, the reason code, the media type, the delivered size and the reported conversions. Test data is
produced independently of the code under test: ASCII85, LZW (literal codes) and PNG predictor encoders are written in
the test, the CCITT Group 4 and Group 3 streams are bit patterns derived by hand from ITU-T T.6 and T.4 or written by
the test-only `CcittTestEncoder`, the JPEG files come from the core encoder (`JpegCodec.Save`) and the shared
real-encoder fixtures (grayscale baseline and progressive 4:2:0 JPEG), with Adobe `APP14` markers, frame markers and
frame component counts patched in by the test, and the JPEG 2000 streams come from the shared test-only
`Jpeg2000TestEncoder`. Colors that depend on a conversion formula (CIE-based spaces) are asserted within a stated
tolerance of the exact white and black points; every other color is asserted exactly.

No mocking is needed: the unit's dependencies are PdfKit, the pixel pipeline of `PdfDocument` and the core codecs, all
in-house or package types. The mapping of failures that cannot be provoked from a document (a spent PdfKit limit, an
out-of-memory condition, PdfKit exceptions with a chosen code, an unexpected codec exception) is verified by calling the
internal `MapFailure` directly (`InternalsVisibleTo`), using test-local subclasses of PdfKit's exceptions that choose
their `Code`. Cancellation is verified deterministically through an internal overload, `DecodeObserved`, that invokes
a callback just before each cancellation check: a test cancels (or throws an unrelated cancellation) from inside that
callback, at a chosen checkpoint, with no timers. The `/Decode` mapping at 1, 2 and 4 bits is verified through both the
page renderer and the decoder (`PdfImageLowBitDecodeTests.cs`), because they share the sample pipeline. The other
renderer-facing behavior of the shared pipeline is not re-verified here: the existing `PdfDocument` tests prove that
rendering is unchanged.

### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None required
- **Isolation**: Each test builds its own PDF bytes and opens its own PdfKit document; there is no shared state. The
  concurrency test opens one document per iteration and compares the results, with no timing, sleeps or timeouts.
- **Fixtures**: the grayscale baseline and progressive JPEG files, linked from the core test project's
  `JpegFixtures/` folder

### Acceptance Criteria

All tests pass on every target framework. Each requirement of `docs/reqstream/canvas-net-pdf/pdf-image-decoder.yaml`
is linked to at least one passing test through the ReqStream trace matrix.

### Unit-Level Test Scenarios

#### CanvasNetPdf-PdfImageDecoder-Decode: An Image Is Delivered as a File

**Tests**: `PdfImageDecoder_Decode_DeviceGray8_ProducesExactOpaquePng`,
`PdfImageDecoder_Decode_DeviceRgb_CopiesSamples`,
`PdfImageDecoder_Decode_XObjectAndInlineOnOnePage_DecodeIndependently`,
`PdfImageDecoder_Decode_LeavesDocumentOpenForFurtherUse`

A 2 x 2 gray image decodes to a 2 x 2 opaque RGB PNG with the exact samples, no reason and no conversions; an RGB image
is copied; an XObject and an inline image of one page decode independently by index; and decoding twice with the same
document leaves it open and gives the same bytes.

#### CanvasNetPdf-PdfImageDecoder-NeverThrowsForContent: Problems Are Data

**Tests**: `PdfImageDecoder_Decode_TruncatedSamples_ReportsInvalid`,
`PdfImageDecoder_Decode_MissingColorSpace_ReportsInvalid`, `PdfImageDecoder_Decode_MissingWidth_ReportsInvalid`,
`PdfImageDecoder_Decode_OversizedPredictorRow_ReportsInvalidWithPdfKitCode`,
`PdfImageDecoder_Decode_CorruptFlateData_ReportsInvalidCompressedData`,
`PdfImageDecoder_Decode_UnknownFilter_ReportsUnsupportedFilter`,
`PdfImageDecoder_Decode_UnsupportedBitDepth_ReportsUnsupportedBitDepth`,
`PdfImageDecoder_Decode_UnknownColorSpace_ReportsUnsupportedColorSpace`,
`PdfImageDecoder_Decode_UndefinedNamedColorSpace_ReportsUnsupportedColorSpace`,
`PdfImageDecoder_Decode_DisposedDocument_ReportsInvalid`, `PdfImageDecoder_Decode_FailedResult_HasEmptyConversions`,
`PdfImageDecoder_MapFailure_LimitsAndResourceFailures_MapToTooLarge`,
`PdfImageDecoder_MapFailure_PdfKitAndCodecFailures_MapToUnsupportedAndInvalid`,
`PdfImageDecoder_Decode_CorruptJpeg_ReportsInvalid`, `PdfImageDecoder_Decode_TruncatedJpeg_ReportsInvalid`

Each malformed or unsupported image is decoded and the result is asserted: no exception, the expected status and
stable reason code, a non-empty reason, and no data, media type or size. A predictor row beyond PdfKit's bound carries
PdfKit's `limit.` code in the reason; a disposed document gives `document-disposed`. The direct `MapFailure` tests cover
every other mapping row of the design.

#### CanvasNetPdf-PdfImageDecoder-ArgumentValidation: Null Arguments Throw

**Tests**: `PdfImageDecoder_Decode_NullDocument_ThrowsArgumentNullException`,
`PdfImageDecoder_Decode_NullImage_ThrowsArgumentNullException`

A null document and a null image throw `ArgumentNullException`.

#### CanvasNetPdf-PdfImageDecoder-Cancellation: The Caller's Cancellation Throws, Others Are Results

**Tests**: `PdfImageDecoder_Decode_CanceledToken_ThrowsOperationCanceledException`,
`PdfImageDecoder_Decode_CanceledAfterPdfKitDecode_PassthroughThrowsOperationCanceledException`,
`PdfImageDecoder_Decode_CanceledInsidePipeline_ThrowsOperationCanceledException`,
`PdfImageDecoder_Decode_ComponentCancellationWithoutCallerCancel_ReportsInvalidResult`

A token canceled before the call throws. A token canceled from the checkpoint callback right after PdfKit decoded the
data stops a JPEG that would otherwise pass through. A token canceled at the third checkpoint, inside the pixel
pipeline, throws, and the callback is not called again. A cancellation thrown by the callback while the caller's token
is not canceled is an `Invalid` result, not an exception.

#### CanvasNetPdf-PdfImageDecoder-Defaults: Default Options

**Test**: `PdfImageDecodeOptions_Defaults_AllowPassthroughApplyMasksNoPixelLimit`

A new options object allows passthrough, applies masks and has no pixel limit.

#### CanvasNetPdf-PdfImageDecoder-PredictorFilters: Flate and LZW With Predictors

**Tests**: `PdfImageDecoder_Decode_Flate_DecodesSamples`,
`PdfImageDecoder_Decode_FlateWithPngPredictors_UndoesEveryFilterType`,
`PdfImageDecoder_Decode_FlateWithPngPredictorsOnRgb_UndoesEveryFilterType`,
`PdfImageDecoder_Decode_FlateWithTiffPredictor_UndoesDifferencing`, `PdfImageDecoder_Decode_Lzw_DecodesSamples`,
`PdfImageDecoder_Decode_LzwWithPredictor_DecodesSamples`

Gray and RGB images are written with Flate and LZW, with PNG predictor rows using each of the five filter types and with
the TIFF predictor, and the decoded pixels are compared with the raw rows.

#### CanvasNetPdf-PdfImageDecoder-SimpleFilters: RunLength, ASCII85, ASCIIHex and Chains

**Tests**: `PdfImageDecoder_Decode_RunLength_DecodesSamples`, `PdfImageDecoder_Decode_AsciiHex_DecodesSamples`,
`PdfImageDecoder_Decode_Ascii85_DecodesSamples`, `PdfImageDecoder_Decode_FilterChain_DecodesInOrder`

Each filter decodes a 3 x 2 gray image, and a chain of ASCII85 and Flate with a predictor is decoded in order.

#### CanvasNetPdf-PdfImageDecoder-CcittGroup4: CCITT Group 4 and Its Parameters

**Tests**: `PdfImageDecoder_Decode_CcittGroup4_DecodesRows`, `PdfImageDecoder_Decode_CcittBlackIs1_InvertsPolarity`,
`PdfImageDecoder_Decode_CcittEncodedByteAlign_AlignsRows`, `PdfImageDecoder_Decode_CcittWithoutRows_UsesImageHeight`,
`PdfImageDecoder_Decode_CcittGroup4WithEndOfLine_IgnoresTheFlag`

A white row and a black row are decoded; `/BlackIs1` inverts polarity, `/EncodedByteAlign` starts rows on byte
boundaries, an absent `/Rows` defaults to the image height, and `/EndOfLine true` (which does not apply to Group 4) is
ignored.

#### CanvasNetPdf-PdfImageDecoder-CcittGroup3: CCITT Group 3 and Its Parameters

**Tests**: `PdfImageDecoder_Decode_CcittGroup3_DecodesRows`,
`PdfImageDecoder_Decode_CcittLayoutMatrix_DecodesExpectedPixels`,
`PdfImageDecoder_Decode_CcittPatterns_DecodesExpectedPixels`,
`PdfImageDecoder_Decode_CcittWideRuns_DecodesExpectedPixels`,
`PdfImageDecoder_Decode_CcittGroup3Output_AppliesPolarityDecodeAndStencil`,
`PdfImageDecoder_Decode_CcittHandWrittenGroup3_DecodesExpectedPixels`,
`PdfImageDecoder_Decode_CcittRowsAbsent_InfersRowsFromData`,
`PdfImageDecoder_Decode_CcittRowsDeclared_IgnoresLaterRows`,
`PdfImageDecoder_Decode_CcittRowsAbsentWithHugeHeight_DecodesOnlyTheRowsInTheData`,
`PdfImageDecoder_Decode_CcittFillBitsBeforeExtendedMakeup_AreNotAnEol`,
`PdfImageDecoder_Decode_CcittMixedWithoutEol_ReadsTagBits`,
`PdfImageDecoder_Decode_CcittEndOfBlock_DecidesWhetherMarkerEndsData`,
`PdfImageDecoder_Decode_CcittGroup4EndOfBlock_DecidesWhetherEofbEndsData`,
`PdfImageDecoder_Decode_CcittSixEolsWithTwoDimensionalTags_AreNotAnRtc`

The decoder asserts the same scenarios as the renderer (see the `PdfDocument` verification of
`CanvasNetPdf-PdfDocument-CcittFaxGroup3`), built by the same test-only encoder and hand-derived vectors, on the pixels
of the delivered PNG, its size and the absence of conversions. The same layout matrix, patterns (including the 2600
pixel wide image with extended make-up codes), absent-`/Rows` cases, `/EndOfBlock` cases (an `RTC` followed by more rows
ends the data only with `/EndOfBlock true`; an `EOFB` is unreadable row data with `false`) and the six `EOL` codes with
tag bits of `0` (not an `RTC`) are decoded; the PNG of `/BlackIs1 true`,
`/Decode [1 0]`, `/ImageMask true`, a mask with `/Decode [1 0]` and a mask with `/BlackIs1 true` is compared with the
expected polarity or stencil (black where it paints, fully transparent elsewhere) for `/K` of 0, 1 and 4, so the output
stage is proven to act on Group 3 as on Group 4. An image declared 8192 pixels tall with `/Rows` absent and two rows of
data decodes to two rows (the decoder allocates for the rows the data holds, not the declared height).

#### CanvasNetPdf-PdfImageDecoder-CcittDamagedRows: Damaged Rows and Malformed Data

**Tests**: `PdfImageDecoder_Decode_CcittDamagedRowsWithinLimit_AreRepairedAndReported`,
`PdfImageDecoder_Decode_CcittWrongLengthRowWithEol_IsRepairedAndReported`,
`PdfImageDecoder_Decode_CcittShortRow_IsRepairedAtNextEol`,
`PdfImageDecoder_Decode_CcittDamagedRowWithoutEndOfLine_IsInvalid`,
`PdfImageDecoder_Decode_CcittTruncatedLastRowWithoutRows_FollowsTheDamagedRowLimit`,
`PdfImageDecoder_Decode_CcittDamagedRowsBeyondLimit_IsInvalid`, `PdfImageDecoder_Decode_CcittTruncatedData_IsInvalid`,
`PdfImageDecoder_Decode_CcittGarbage_IsInvalid`

Damaged rows (replaced by raw bits) within `/DamagedRowsBeforeError` decode, with `/EndOfLine true`, to the expected
pixels (the row above repeated, all white for the first row, with the following rows unaffected) and report the
`ccitt-damaged-rows-repaired` conversion; one more damaged row than the limit, a limit of 0, any damaged row without
`/EndOfLine true` (no `EOL` codes in the data, even for a complete row of the wrong length; `EOL` codes under
`/EndOfLine false`; Group 4), data cut inside the rows or inside a row, empty data, all zero bits and pseudo-random
bytes are `Invalid` with `invalid-image-data` and no data. A truncated last row with `/Rows` absent is `Invalid` without
a limit or without `/EndOfLine true`, and repaired (and reported) with both.

#### CanvasNetPdf-PdfImageDecoder-CcittLimits: CCITT Images Are Held to the Pixel Limit

**Test**: `PdfImageDecoder_Decode_CcittGroup3BeyondMaxPixels_IsTooLarge`

A Group 3 image of 333 pixels with `MaxPixels` of 100 is `TooLarge` with `image-too-large`, with `/Rows` given and
absent (the image height then bounds the rows).

#### CanvasNetPdf-PdfImageDecoder-UnsupportedFilters: Unknown Filters

**Tests**: `PdfImageDecoder_Decode_UnknownFilter_ReportsUnsupportedFilter`

An unknown filter is `Unsupported` with the code `unsupported-filter`.

#### CanvasNetPdf-PdfImageDecoder-Jbig2Decode: JBIG2Decode Images

**Tests**: `PdfImageDecoder_Decode_Jbig2GenericRegion_DecodesExpectedPixels`,
`PdfImageDecoder_Decode_Jbig2PolarityAndStencil_AreApplied`,
`PdfImageDecoder_Decode_Jbig2Globals_DecodesExpectedPixels`,
`PdfImageDecoder_Decode_Jbig2StripedPage_UsesTheStripeHeight`,
`PdfImageDecoder_Decode_Jbig2WiderThanTheSurfaceLimit_Decodes`,
`PdfImageDecoder_Decode_Jbig2OverMaxPixels_ReportsImageTooLarge`,
`PdfImageDecoder_Decode_Jbig2TextFixtures_DecodeTheOracleBitmaps` (`[Theory]`)

The same pictures as the renderer tests, asserted on the PNG: every coding, `/Decode [1 0]` and `/ImageMask` (with the
`stencil-drawn-black` conversion), globals, a striped page of unknown height that is shorter than the declared one
(the delivered image has the stripe height), a 9000-pixel-wide page that an export delivers although it is wider than
`Surface.MaxDimension`, and a pixel limit that rejects an image from its declared size as `TooLarge`/`image-too-large`.
Six committed symbol dictionary, text region and refinement fixtures (arithmetic, Huffman, a transposed text region, a
page refinement, retained coding contexts and a dictionary from the globals) decode to the bitmaps independent decoders
produced.

#### CanvasNetPdf-PdfImageDecoder-Jbig2Unsupported: Unsupported and Damaged JBIG2

**Tests**: `PdfImageDecoder_Decode_Jbig2_ReportsUnsupportedFilter`,
`PdfImageDecoder_Decode_Jbig2PatternDictionary_ReportsUnsupportedJbig2`,
`PdfImageDecoder_Decode_Jbig2UnusableImages_ReportTheirReasons`,
`PdfImageDecoder_Decode_Jbig2CutShortArithmeticData_IsInvalid`

A pattern dictionary (a halftone image's) is `Unsupported` with the code `unsupported-jbig2` and exactly the reason
`JBIG2 segment type 16 (pattern dictionary) is not supported.`; an `/DeviceRGB` image is `unsupported-color-space`;
damaged data and arithmetic data cut short are `Invalid`/`invalid-image-data`.

#### CanvasNetPdf-PdfImageDecoder-UnsupportedCcittColorSpace: CCITT in a Multi-Component Color Space

**Tests**: `PdfImageDecoder_Decode_CcittWithRgbColorSpace_ReportsUnsupportedColorSpace`,
`PdfImageDecoder_Decode_CcittGroup3WithRgbColorSpace_ReportsUnsupportedColorSpace`

A Group 4 or Group 3 CCITT image in a three-component color space is `Unsupported` with `unsupported-color-space`.

#### CanvasNetPdf-PdfImageDecoder-UnsupportedJpeg: JPEG Data That Cannot Be Decoded

**Tests**: `PdfImageDecoder_Decode_NonBaselineJpeg_ReportsUnsupportedJpeg`,
`PdfImageDecoder_Decode_TwelveBitCmykJpeg_ReportsUnsupportedJpeg`

A JPEG with an extended sequential frame marker (SOF1; asserted with passthrough both allowed and turned off, because
it is also excluded from passthrough) and a 12-bit JPEG (the precision byte of a four-component file patched to 12) are
each `Unsupported` with `unsupported-jpeg`.

#### CanvasNetPdf-PdfImageDecoder-JpegColorModels: CMYK, YCCK and RGB-Component JPEGs Decode to a PNG

**Tests**: `PdfImageDecoder_Decode_CmykJpegDeviceCmyk_DecodesToPngAndReportsConversion`,
`PdfImageDecoder_Decode_AdobeCmykJpegWithDecodeInversion_UndoesInvertedStorage`,
`PdfImageDecoder_Decode_AdobeCmykJpegWithoutDecode_UsesStoredSamples`,
`PdfImageDecoder_Decode_ProgressiveCmykJpeg_Decodes`,
`PdfImageDecoder_Decode_AdobeYcckJpegWithDecodeInversion_ConvertsThroughCmyk`,
`PdfImageDecoder_Decode_FourComponentsWithColorTransformOne_ConvertsYcckToCmyk`,
`PdfImageDecoder_Decode_AdobeYcckWithColorTransformZero_AdobeMarkerWins`,
`PdfImageDecoder_Decode_CmykJpegIccBased_DecodesAsCmykAndReportsIt`,
`PdfImageDecoder_Decode_CmykJpegDeviceNFourColorants_AppliesTintTransform`,
`PdfImageDecoder_Decode_CmykJpegWithRgbColorSpace_ReadsAsCmykAndReportsIt`,
`PdfImageDecoder_Decode_CmykJpegWithColorKeyMask_MakesMatchingPixelsTransparent`,
`PdfImageDecoder_Decode_CmykJpegOverMaxPixels_ReportsTooLarge`,
`PdfImageDecoder_Decode_TruncatedCmykJpeg_ReportsInvalid`,
`PdfImageDecoder_Decode_AdobeRgbJpegWithoutPassthrough_DecodesAsRgb`,
`PdfImageDecoder_Decode_ThreeComponentsWithColorTransformZero_DecodesAsRgb`,
`PdfImageDecoder_Decode_RgbComponentIdsWithoutPassthrough_DecodesAsRgb`,
`PdfImageDecoder_Decode_AdobeRgbWithColorTransformOne_AdobeMarkerWins`,
`PdfImageDecoder_Decode_RgbComponentIdsWithColorTransformOne_DecodesAsYCbCr`,
`PdfImageDecoder_Decode_JpegWithAdobeRgbMarkerAndNoPassthrough_DecodesAsRgb`,
`PdfImageDecoder_Decode_JpegWithOverridingColorTransform_IsNotPassedThrough`,
`PdfImageDecoder_Decode_AdobeTransformThree_IsNotPassedThroughAndReportsInvalid` (`[Theory]`, passthrough on and off),
`PdfJpegHeader_Read_AdobeTransform_IsValidOnlyFromZeroToTwo` (`[Theory]`)

A three-component JPEG whose Adobe transform byte is 3 is never passed through (the header reader flags it, as the core
decoder rejects it) and the decode path reports it `Invalid` with `invalid-image-data`; the renderer skips it. JPEG
encoder (`TestSupport\JpegTestEncoder.cs`, linked from the core test project) writes flat-color four-component and
three-component files, so the decoded colors are exact up to the YCbCr rounding. Each CMYK case decodes to a `Decoded`
PNG (never `Passthrough`) with `cmyk-to-rgb`: no marker and no `/Decode` (ink amounts as stored), an Adobe marker with
`/Decode [1 0 1 0 1 0 1 0]` (the intended color) and without it (the stored samples, since the PDF does not invert on
its own), progressive, YCCK by Adobe marker and by `/ColorTransform 1` (without a marker), an Adobe YCCK marker that
wins over `/ColorTransform 0`, ICCBased `/N 4` (with `icc-profile-not-applied`), a four-colorant DeviceN (with
`tint-transform-to-rgb`), a mismatched `/ColorSpace` (read as DeviceCMYK, with `jpeg-colorspace-ignored`), and a `/Mask`
color key. A pixel limit of 10 is `TooLarge` before decoding; a truncated file is `Invalid`. RGB-component data (an
Adobe transform of 0 with passthrough off, `/ColorTransform 0` without a marker, the identifiers `R`, `G`, `B`) decodes
as RGB; an Adobe RGB marker wins over `/ColorTransform 1`, and without a marker `/ColorTransform 1` beats the
identifiers (YCbCr). The transform order is: Adobe marker, then `/ColorTransform`, then identifiers and defaults.

#### CanvasNetPdf-PdfImageDecoder-BitDepths: 1, 2, 4, 8 and 16 Bits

**Tests**: `PdfImageDecoder_Decode_OneBit_UnpacksAndScales`, `PdfImageDecoder_Decode_TwoBit_UnpacksAndScales`,
`PdfImageDecoder_Decode_FourBit_UnpacksScalesAndPadsRows`, `PdfImageDecoder_Decode_SixteenBitRgb_KeepsHighBytes`

Samples are unpacked high bit first and scaled to 0..255, rows are padded to whole bytes, and 16-bit RGB samples keep
their high bytes.

#### CanvasNetPdf-PdfImageDecoder-BitDepthReduction: 16 Bits Are Reduced and Reported

**Tests**: `PdfImageDecoder_Decode_SixteenBit_ReducesToEightBitsAndReportsIt`,
`PdfImageDecoder_Decode_EightBit_ReportsNoBitDepthConversion`

16-bit gray samples keep their high byte and the `bit-depth-reduced` conversion is reported; an 8-bit image reports
none.

#### CanvasNetPdf-PdfImageDecoder-DeviceColorSpaces: Gray, RGB and CMYK

**Tests**: `PdfImageDecoder_Decode_DeviceRgb_CopiesSamples`,
`PdfImageDecoder_Decode_DeviceCmyk_ConvertsToRgbAndReportsIt`

RGB samples are copied without a conversion; CMYK corner colors convert exactly and `cmyk-to-rgb` is reported.

#### CanvasNetPdf-PdfImageDecoder-CieColorSpaces: CalGray, CalRGB and Lab

**Tests**: `PdfImageDecoder_Decode_CalGray_ConvertsAndReportsIt`, `PdfImageDecoder_Decode_CalRgb_ConvertsAndReportsIt`,
`PdfImageDecoder_Decode_Lab_ConvertsAndReportsIt`, `PdfImageDecoder_Decode_DecodeArrayOnLab_ReportsUnsupported`

Black and white (neutral for Lab) are within a stated tolerance and `cie-to-srgb` is reported; an explicit `/Decode` on
a Lab image is `Unsupported` rather than decoded wrongly.

#### CanvasNetPdf-PdfImageDecoder-IccColorSpaces: ICCBased Through the Alternate

**Tests**: `PdfImageDecoder_Decode_IccBasedRgb_UsesAlternateAndReportsIt`,
`PdfImageDecoder_Decode_IccBasedGray_DecodesAsGray`, `PdfImageDecoder_Decode_IccBasedCmyk_DecodesAsCmykAndReportsIt`

ICCBased images with `/N` 1, 3 and 4 decode through their alternate or device space and report
`icc-profile-not-applied` (and `cmyk-to-rgb` for 4).

#### CanvasNetPdf-PdfImageDecoder-NamedColorSpaces: Color Spaces Given by Name

**Tests**: `PdfImageDecoder_Decode_NamedColorSpaceInPageResources_Resolves`,
`PdfImageDecoder_Decode_InlineNamedColorSpace_ResolvesThroughPageResources`,
`PdfImageDecoder_Decode_InlineImageInForm_ResolvesThroughFormResources`,
`PdfImageDecoder_Decode_InlineUndefinedNamedColorSpace_ReportsUnsupportedColorSpace`

A name resolves through the page's resources, for an image drawn by a form through the form's own resources (the page
does not define it), and an undefined name is `unsupported-color-space`.

#### CanvasNetPdf-PdfImageDecoder-DecodeArrays: /Decode at Every Bit Depth

**Tests**: `PdfImageDecoder_Decode_DecodeArrayOnGray_InvertsSamples`,
`PdfImageDecoder_Decode_DecodeArrayOnRgb_MapsEachComponent`,
`PdfImageDecoder_Decode_DecodeArrayOnIndexed_RemapsIndices`,
`PdfImageLowBitDecode_TwoBitGray_InvertedDecode_MapsEverySample`,
`PdfImageLowBitDecode_OneBitGray_PartialRange_MapsToRangeEnds`,
`PdfImageLowBitDecode_FourBitGray_PartialRange_MapsIntermediateSamples`,
`PdfImageLowBitDecode_TwoBitRgb_MapsEachComponent`, `PdfImageLowBitDecode_TwoBitIndexed_DecodeMapsIndexRange`,
`PdfImageLowBitDecode_FourBitIndexed_DecodeScalesBySampleRange`

8-bit gray and RGB images are inverted or remapped by component. The low-bit tests render and decode 1-, 2- and 4-bit
gray, RGB and Indexed images with non-default `/Decode` arrays and assert every sample against
`Dmin + sample * (Dmax - Dmin) / (2^bits - 1)` (in palette-index units for Indexed), in the page renderer and in the
decoder alike.

#### CanvasNetPdf-PdfImageDecoder-IndexedColorSpaces: Palettes

**Tests**: `PdfImageDecoder_Decode_IndexedPaletteString_LooksUpEntries`,
`PdfImageDecoder_Decode_IndexedPaletteStream_LooksUpEntries`, `PdfImageDecoder_Decode_IndexedOverCmyk_ConvertsPalette`,
`PdfImageDecoder_Decode_IndexedTwoBit_UsesRawIndices`

Palettes as strings and streams, over RGB, gray and CMYK bases, with raw indices at 2 bits.

#### CanvasNetPdf-PdfImageDecoder-TintColorSpaces: Separation and DeviceN

**Tests**: `PdfImageDecoder_Decode_SeparationType2_AppliesTintTransform`,
`PdfImageDecoder_Decode_SeparationType0_AppliesTintTransform`,
`PdfImageDecoder_Decode_SeparationType3_AppliesTintTransform`,
`PdfImageDecoder_Decode_SeparationType4_AppliesTintTransform`,
`PdfImageDecoder_Decode_DeviceNType4_AppliesTintTransform`

Separation images through function types 0, 2, 3 and 4 and a two-colorant DeviceN image through a type 4 function,
asserting exact RGB values and the `tint-transform-to-rgb` conversion.

#### CanvasNetPdf-PdfImageDecoder-StencilMasks: Stencils Are Black on Transparent

**Tests**: `PdfImageDecoder_Decode_ImageMask_IsBlackOnTransparent`,
`PdfImageDecoder_Decode_ImageMaskWithInvertedDecode_PaintsTheOtherSamples`,
`PdfImageDecoder_Decode_CcittImageMask_IsBlackOnTransparent`,
`PdfImageDecoder_Decode_ImageMaskWithoutApplyMasks_StaysAStencil`

An image mask with no color space or bit depth paints black and opaque where its sample is 0 and is fully transparent
elsewhere, inverted by `/Decode [1 0]`, also for CCITT data and with `ApplyMasks` off, and reports
`stencil-drawn-black`.

#### CanvasNetPdf-PdfImageDecoder-SoftMasks: Soft Masks

**Tests**: `PdfImageDecoder_Decode_SoftMask_BecomesAlpha`,
`PdfImageDecoder_Decode_SoftMaskWithDecodeArray_InvertsAlpha`,
`PdfImageDecoder_Decode_SoftMaskOfDifferentSize_IsScaledToImageGrid` (a mask smaller and larger than the image),
`PdfImageDecoder_Decode_JpxSoftMask_BecomesAlpha`, `PdfImageDecoder_Decode_JpegWithSoftMask_DecodesWithAlpha`

The mask's luminosity is the PNG's alpha (RGBA output), also for JPEG 2000 masks and JPEG images; a mask with its own
`/Decode` is inverted; a uniform mask at a different size gives the uniform alpha with `mask-scaled`.

#### CanvasNetPdf-PdfImageDecoder-SoftMaskMatte: /Matte Is Removed

**Tests**: `PdfImageDecoder_Decode_SoftMaskWithMatte_UnpremultipliesColors`,
`PdfImageDecoder_Decode_SoftMaskWithWhiteMatte_UnpremultipliesAgainstMatte`,
`PdfImageDecoder_Decode_SoftMaskWithRgbMatte_UnpremultipliesEachComponent`

A premultiplied color over a black matte, over a white gray matte and over a red RGB matte is restored within two levels
per component and `matte-removed` is reported.

#### CanvasNetPdf-PdfImageDecoder-ExplicitMasks: Explicit Stencil Masks

**Tests**: `PdfImageDecoder_Decode_ExplicitStencilMask_BecomesAlpha`,
`PdfImageDecoder_Decode_ExplicitStencilMaskOfDifferentSize_IsScaledToImageGrid`

A 2 x 2 stencil mask and a 4 x 4 one (sampled at the centers of the 2 x 2 grid) set the alpha of an image.

#### CanvasNetPdf-PdfImageDecoder-ColorKeyMasks: Color Keys

**Tests**: `PdfImageDecoder_Decode_ColorKeyMask_MakesMatchingPixelsTransparent`,
`PdfImageDecoder_Decode_ColorKeyMaskOnIndexed_ComparesIndices`,
`PdfImageDecoder_Decode_SoftMaskAndColorKey_SoftMaskWins`,
`PdfImageDecoder_Decode_JpxWithColorKey_ReportsItIsNotApplied`,
`PdfImageDecoder_Decode_CcittWithColorKey_ReportsItIsNotApplied`,
`PdfImageDecoder_Decode_JpegWithColorKeyMask_MakesMatchingPixelsTransparent`

A color-key array hides the pixels in range (inclusive, in raw sample units, indices for an Indexed image, also for a
JPEG); an `/SMask` wins over a color key; a color key on JPEG 2000 or CCITT data, which cannot be applied, is reported
as `color-key-mask-ignored` while the image is delivered opaque.

#### CanvasNetPdf-PdfImageDecoder-UnreadableMasks: A Damaged Mask Does Not Cost the Image

**Tests**: `PdfImageDecoder_Decode_UnreadableSoftMask_IsIgnoredAndReported`,
`PdfImageDecoder_Decode_UnreadableExplicitMask_IsIgnoredAndReported`,
`PdfImageDecoder_Decode_UnusableMaskEntry_IsDeliveredAndReportedAsIgnored`,
`PdfDocument_Render_UnusableMaskEntry_IsNotedAndImageIsPainted`

A soft mask that is a color image and an explicit mask without a width are left out and reported as
`soft-mask-ignored` and `mask-ignored` while the image is delivered. A `/Mask` that is a scalar, a name, a plain
dictionary or a color-key array of the wrong length is delivered opaque with `mask-ignored`; the page renderer records
the `pdf-image-mask-malformed` note for a scalar or name and still paints the image.

#### CanvasNetPdf-PdfImageDecoder-ApplyMasksOption: Masks Can Be Turned Off

**Tests**: `PdfImageDecoder_Decode_SoftMaskWithoutApplyMasks_IsOpaque`,
`PdfImageDecoder_Decode_ColorKeyMaskWithoutApplyMasks_IsOpaque`,
`PdfImageDecoder_Decode_JpxSMaskInDataWithoutApplyMasks_IsOpaque`,
`PdfImageDecoder_Decode_ImageMaskWithoutApplyMasks_StaysAStencil`

With `ApplyMasks` off a soft mask, a color key and the JPEG 2000 opacity channel all leave the image opaque, and a
stencil mask is still a stencil.

#### CanvasNetPdf-PdfImageDecoder-Jpx: JPEG 2000 Is Always a PNG

**Tests**: `PdfImageDecoder_Decode_Jpx_DeliversPng`, `PdfImageDecoder_Decode_JpxWithoutColorSpace_UsesOwnColorSpace`,
`PdfImageDecoder_Decode_JpxWithPassthroughAllowed_StillDecodesToPng`

JPEG 2000 images made by the test encoder decode to PNG with `image/png` even when passthrough is allowed, and the
codestream's own color space is used when `/ColorSpace` is absent.

#### CanvasNetPdf-PdfImageDecoder-JpxOpacity: /SMaskInData

**Tests**: `PdfImageDecoder_Decode_JpxSMaskInDataOne_AppliesOpacityChannel`,
`PdfImageDecoder_Decode_JpxSMaskInDataTwo_UnpremultipliesColors`,
`PdfImageDecoder_Decode_JpxSMaskInDataZero_IgnoresOpacityChannel`

`/SMaskInData` 1 gives straight alpha, 2 also un-premultiplies and 0 ignores the opacity channel.

#### CanvasNetPdf-PdfImageDecoder-JpegPassthrough: A Faithful JPEG Is Passed Through

**Tests**: `PdfImageDecoder_Decode_RgbJpeg_PassesThroughUnchanged`,
`PdfImageDecoder_Decode_GrayJpeg_PassesThroughUnchanged`,
`PdfImageDecoder_Decode_ProgressiveJpeg_PassesThroughUnchanged`,
`PdfImageDecoder_Decode_IccBasedGrayJpeg_PassesThrough`, `PdfImageDecoder_Decode_JpegWithIdentityDecode_PassesThrough`,
`PdfImageDecoder_Decode_JpegWithMatchingColorTransform_PassesThrough`,
`PdfImageDecoder_Decode_JpegWithAdobeYCbCr_PassesThrough`,
`PdfImageDecoder_Decode_JpegWithAdobeRgbMarker_PassesThrough`,
`PdfImageDecoder_Decode_AdobeMarkerWithConflictingColorTransform_PassesThrough` (`[Theory]`),
`PdfImageDecoder_Decode_NoAdobeMarkerWithColorTransform_PassesThroughOnlyWhenItMatchesTheFile` (`[Theory]`),
`PdfImageDecoder_Decode_JpegWithSoftMaskAndMasksOff_PassesThrough`,
`PdfImageDecoder_Decode_JpegWithTrailingZeroPadding_PassesThroughUnchanged`,
`PdfImageDecoder_Decode_JpegTruncatedAfterStartOfScan_IsNotPassedThrough`,
`PdfImageDecoder_Decode_JpegWithoutEndOfImage_IsNotPassedThrough`,
`PdfImageDecoder_Decode_JpegWithTrailingGarbage_IsNotPassedThrough`,
`PdfJpegHeader_IsComplete_RequiresScanAndEndOfImage`,
`PdfImageDecoder_Decode_PassthroughJpegOverMaxPixels_StillPassesThrough`,
`PdfJpegHeader_Read_ReportsFrameAndAdobeMarker`, `PdfJpegHeader_Read_NotAJpegOrNoFrame_ReturnsNull`

Baseline RGB, gray and progressive JPEGs are returned byte for byte with the delivered size and `image/jpeg`; an
identity `/Decode`, a matching `/ColorTransform` and Adobe markers do not prevent passthrough; an Adobe marker decides,
so a conflicting `/ColorTransform` is ignored and the file still passes through (both directions); without a marker an
explicit `/ColorTransform` passes through only when it equals what a viewer of the file assumes (YCbCr for identifiers
1, 2, 3, RGB for `R`, `G`, `B`); masks off allow it; the
pixel limit does not apply to it. A JPEG with only zero padding after its end-of-image marker is passed through
(padding included); one cut off inside its scan, without the end-of-image marker, or with other trailing bytes is not
(the decode path then decides). The header reader is checked on frame, Adobe marker, completeness and malformed input.

#### CanvasNetPdf-PdfImageDecoder-JpegPassthroughExclusions: Otherwise the JPEG Is Decoded

**Tests**: `PdfImageDecoder_Decode_JpegWithPassthroughDisabled_DecodesToPng`,
`PdfImageDecoder_Decode_JpegWithInvertedDecode_DecodesInverted`,
`PdfImageDecoder_Decode_JpegWithSoftMask_DecodesWithAlpha`,
`PdfImageDecoder_Decode_JpegWithColorKeyMask_MakesMatchingPixelsTransparent`,
`PdfImageDecoder_Decode_JpegWithSizeMismatch_DecodesAtJpegSize`,
`PdfImageDecoder_Decode_GrayJpegWithRgbColorSpace_IsDecodedAndReported`

With passthrough off, an inverting `/Decode`, a soft mask, a color key, a frame size that differs from the dictionary,
or a component count that does not match `/ColorSpace` (reported as `jpeg-colorspace-ignored`), the JPEG is decoded to a
PNG within a small tolerance of the encoded color.

#### CanvasNetPdf-PdfImageDecoder-JpegIccProfileDropped: The Lost Profile Is Reported

**Test**: `PdfImageDecoder_Decode_IccBasedJpeg_PassesThroughAndReportsDroppedProfile`

An ICCBased RGB JPEG is passed through byte for byte and `icc-profile-dropped` is reported.

#### CanvasNetPdf-PdfImageDecoder-JpegColorSpaceRouting: Decoded JPEG Samples Use the Color Space

**Tests**: `PdfImageDecoder_Decode_GrayJpegInSeparation_AppliesTintTransform`,
`PdfImageDecoder_Decode_JpegInCalRgb_IsConverted`

A gray JPEG in a Separation color space gives exactly the tint transform of its decoded gray; a JPEG in CalRGB reports
`cie-to-srgb`.

#### CanvasNetPdf-PdfImageDecoder-InlineImages: Inline Images

**Tests**: `PdfImageDecoder_Decode_InlineGrayWithAbbreviations_Decodes`, `PdfImageDecoder_Decode_InlineRgb_Decodes`,
`PdfImageDecoder_Decode_InlineCmyk_DecodesAndReportsConversion`,
`PdfImageDecoder_Decode_InlineIndexedWithAbbreviations_Decodes`,
`PdfImageDecoder_Decode_InlineImageMask_IsBlackOnTransparent`,
`PdfImageDecoder_Decode_InlineDecodeAbbreviation_InvertsSamples`,
`PdfImageDecoder_Decode_InlineColorKeyMask_MakesMatchingPixelsTransparent`

Inline images written with abbreviated keys and names (`/W /H /CS /G /BPC /F /AHx /IM /D`), an abbreviated Indexed
array, a stencil and a color key decode as the equivalent XObject images do.

#### CanvasNetPdf-PdfImageDecoder-PixelLimit: Images Over the Limit Are TooLarge

**Tests**: `PdfImageDecoder_Decode_OverMaxPixels_ReportsTooLarge`, `PdfImageDecoder_Decode_ExactlyMaxPixels_Decodes`,
`PdfImageDecoder_Decode_SoftMaskOverMaxPixels_ReportsTooLarge`,
`PdfImageDecoder_Decode_JpegOverMaxPixels_ReportsTooLarge`,
`PdfImageDecoder_Decode_JpxHeaderOverMaxPixels_IsTooLargeBeforeDecoding`,
`PdfImageDecoder_Decode_BeyondSurfaceDimensionOverMaxPixels_ReportsTooLarge`,
`PdfImageDecoder_Decode_BeyondSurfaceDimensionExactlyMaxPixels_Decodes`,
`PdfImageDecoder_Decode_DefaultLimitOverPixelCount_ReportsTooLarge`,
`PdfImageDecoder_Decode_SoftMaskBeyondSurfaceDimensionOverMaxPixels_ReportsTooLarge`,
`ImageRaster_Create_SurfaceBackedKeepsCeilingLargeDoesNot`

A 2 x 2 image with a limit of 3 pixels is `TooLarge` (`image-too-large`) and with a limit of 4 decodes; a soft mask over
the limit is `TooLarge`, as is a JPEG over the limit, judged from its frame header before it is decoded. A JPEG 2000
codestream whose header is over the limit but whose body is corrupted is `TooLarge` (with the default limit the same
data fails in decoding instead), which proves the limit is applied from the header before any decoding. The limit is on
the pixel count only: a 9000 x 1 image with a limit of 8999 is `TooLarge` (its reason names the pixel limit, not a limit
per side) and with a limit of 9000 decodes; with the default limit an 8192 x 8193 image (one pixel row too many) is
`TooLarge` from its declared size alone, with no data read; and a 9000 x 2 soft mask of a 9000 x 1 image with a limit of
9000 fails the decode as `TooLarge`. A surface-backed raster still refuses a side beyond 8192 (the renderer keeps its
ceiling), a large one accepts it, and one with more pixels than an array can hold is refused before it is allocated.

#### CanvasNetPdf-PdfImageDecoder-LargeImages: Images Beyond 8192 Pixels on a Side Decode

**Tests**: `PdfImageDecoder_Decode_GrayBeyondSurfaceDimension_DecodesPixels`,
`PdfImageDecoder_Decode_RgbBeyondSurfaceDimension_DecodesPixels`,
`PdfImageDecoder_Decode_IndexedBeyondSurfaceDimension_DecodesPalettePixels`,
`PdfImageDecoder_Decode_SoftMaskBeyondSurfaceDimension_AppliesAlpha`,
`PdfImageDecoder_Decode_SoftMaskOnOtherGridBeyondSurfaceDimension_ScalesMask`,
`PdfImageDecoder_Decode_SoftMaskRampOnHalfGridBeyondSurfaceDimension_ScalesSmoothly`,
`PdfImageDecoder_Decode_MatteBeyondSurfaceDimension_RemovesMatte`,
`PdfImageDecoder_Decode_StencilMaskBeyondSurfaceDimension_DecodesBlackAndTransparent`,
`PdfImageDecoder_Decode_ExplicitMaskBeyondSurfaceDimension_ScalesMask`,
`PdfImageDecoder_Decode_OneBitGrayBeyondSurfaceDimension_DecodesPixels`,
`PdfImageDecoder_Decode_FlateWithDecodeBeyondSurfaceDimension_InvertsSamples`,
`PdfImageDecoder_Decode_CcittBeyondSurfaceDimension_DecodesRows`,
`PdfImageDecoder_Decode_JpegBeyondSurfaceDimension_DecodesPixels`,
`PdfImageDecoder_Decode_JpegBeyondSurfaceDimension_StillPassesThrough`,
`PdfImageDecoder_Decode_BeyondSurfaceDimensionWithShortData_ReportsInvalidNotTooLarge`,
`PdfDocument_ApplySoftMaskOpacity_TiledMatchesWholeResampling`,
`PdfDocument_ApplySoftMaskOpacity_MaskFarTooLargeForTile_ThrowsInvalidDataException`,
`PdfDocument_Render_ImageBeyondSurfaceDimension_IsSkippedWithNote`,
`PngCodec_SaveRows_SamePixelsAsSurface_GivesIdenticalBytes`, `PngCodec_SaveRows_ThenLoad_ReturnsPixels`,
`PngCodec_SaveRows_WiderThanSurface_WritesValidFileWithThatWidth`, `PngCodec_SaveRows_InvalidArguments_Throw`

Images of 9000 x 1 and 1 x 9000 pixels in DeviceGray, DeviceRGB and Indexed decode to PNG files of exactly that size,
and probe pixels (both ends, the 8192 boundary) are read back with a test PNG reader that does not go through a surface
(the core loader refuses such a file). Each of them is also decoded with a soft mask on its own grid (the alpha
channel is the mask), and an RGB image with soft masks on other grids (4500 and 30000 pixels, so the mask itself is
beyond a surface and is scaled tile by tile) keeps a constant mask constant and follows a ramp mask to within the
interpolation rounding. A `/Matte` is removed, a 1-bit stencil is black on transparent, an explicit stencil `/Mask`
on a coarser grid is scaled nearest neighbor, a 1-bit gray image, a Flate image with `/Decode`, a CCITT Group 4 image
and a baseline JPEG (written byte by byte, since the core encoder cannot write one wider than a surface) all decode at
9000 pixels, and the same JPEG is still passed through unchanged. Declared sizes beyond a surface are no longer refused
for their width: data that is too short is `invalid-image-data`.

The tiled mask scaling is proven equal to a whole resampling by forcing small tiles (64, 50 and 33 pixels) on masks
that are enlarged, reduced and scaled differently along the two axes, and comparing every alpha value with
`Surface.Resize` (bilinear). A mask so different in size from the image that one output pixel would need more source
pixels than a tile holds is rejected (and so left out and reported by the export). Rendering a page with a 9000 pixel
wide image is unchanged: it renders blank with the malformed-image note. The core `SaveRows` tests prove that the row
writer gives the same bytes as `Save`, loads back, writes a width beyond a surface that `GetInfo` reads (and `Load`
refuses), and rejects bad arguments.

#### CanvasNetPdf-PdfImageDecoder-FailureReasons: Reasons Are Uniform, Corrupt Flate Is Not Truncation

**Tests**: `PdfImageDecoder_Decode_EveryFailureReason_EndsWithPeriod`,
`PdfImageDecodeResult_Failed_ReasonWithoutPeriod_GetsPeriod`,
`PdfImageDecoder_MapFailure_WrappedPdfKitFailure_KeepsErrorCodeInReason`,
`PdfImageDecoder_Decode_CorruptFlateData_ReportsInvalidCompressedData`,
`PdfImageDecoder_Decode_RandomBytesAsFlate_ReportsInvalidCompressedData`,
`PdfImageDecoder_Decode_ValidFlateWithTooFewSamples_ReportsInvalidImageData`,
`PdfImageDecoder_Decode_Jbig2_ReportsUnsupportedFilter`

One test drives every failure path a document can provoke (an unsupported JBIG2 segment, damaged JBIG2 data, an unknown
filter, an unknown color space, an unsupported bit depth, a non-baseline JPEG, truncated samples, corrupt Flate data, a
missing color space, an oversized predictor row, a pixel limit) and maps every exception the decoder translates (a spent
render limit, out of memory, a disposed document, unsupported features, an unexpected codec failure, a component's
cancellation, a wrapped PdfKit failure), then asserts that each result has the code it must have and a one-line reason
that ends with exactly one period. The failure factory is also tested directly with a text that has no period, one that
has it and one with trailing white space, and a wrapped PdfKit failure keeps its code after the sentence. Eight bytes
and 64 pseudo-random bytes declared as `FlateDecode` are `invalid-compressed-data` with the reason that the image's
`FlateDecode` data is corrupt, while a valid zlib stream that holds too few samples remains `invalid-image-data`
(truncated samples).

#### CanvasNetPdf-PdfImageDecoder-Determinism: The Same Input Gives the Same Bytes

**Tests**: `PdfImageDecoder_Decode_SameInput_IsByteIdentical`,
`PdfImageDecoder_Decode_BeyondSurfaceDimension_IsByteIdentical`

Decodes the same image in two separately opened documents and asserts byte-identical PNG files, for a small RGB image
and for a 9000 x 1 RGB image with a soft mask on another grid.

#### CanvasNetPdf-PdfImageDecoder-ThreadSafety: Concurrent Calls on Different Documents

**Test**: `PdfImageDecoder_Decode_ConcurrentOnDifferentDocuments_AreDeterministic`

Sixteen iterations of `Parallel.For` each open their own PdfKit document, decode the same image and store the bytes;
all results are asserted equal. The test uses no timing.
