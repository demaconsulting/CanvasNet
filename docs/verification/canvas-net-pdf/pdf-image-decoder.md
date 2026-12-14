## PdfImageDecoder Unit Verification Design

This document describes the unit-level verification strategy for the `PdfImageDecoder` class and its supporting types
(`PdfImageDecodeOptions`, `PdfImageDecodeResult`, `PdfImageDecodeStatus`, `PdfImageConversion`, `PdfJpegHeader`).

`PdfImageDecoder` is distributed in the `DemaConsulting.CanvasNet.Pdf` NuGet package (namespace
`DemaConsulting.CanvasNet.Pdf`); its unit tests live in the sibling `DemaConsulting.CanvasNet.Pdf.Tests` project, in
the files `PdfImageDecoderTests.cs` (the contract) and its topic files `PdfImageDecoderTests.Filters.cs`,
`PdfImageDecoderTests.ColorSpaces.cs`, `PdfImageDecoderTests.Masks.cs`, `PdfImageDecoderTests.Jpeg.cs` and
`PdfImageDecoderTests.Inline.cs`, with the shared helper `PdfImageFixture.cs`.

### Verification Approach

The unit is verified with unit tests that drive the public API end to end on synthetic PDFs. The helper
`PdfImageFixture` writes a one-page PDF around one image object (or inline image in the page content), opens it with
PdfKit, lists the page's images with `PdfImageExtractor`, calls `PdfImageDecoder.Decode` and loads the delivered PNG
with `PngCodec`, so each test states its case as the image dictionary and its data and asserts exact pixels (alpha
included), the status, the reason code, the media type, the delivered size and the reported conversions. Test data is
produced independently of the code under test: ASCII85, LZW (literal codes) and PNG predictor encoders are written in
the test, the CCITT Group 4 streams are bit patterns derived by hand from ITU-T T.6, the JPEG files come from the core
encoder (`JpegCodec.Save`) and the shared real-encoder fixtures (grayscale baseline and progressive 4:2:0 JPEG), with
Adobe `APP14` markers and frame component counts patched in by the test, and the JPEG 2000 streams come from the
shared test-only `Jpeg2000TestEncoder`. Colors that depend on a conversion formula (CIE-based spaces) are asserted
within a stated tolerance of the exact white and black points; every other color is asserted exactly.

No mocking is needed: the unit's dependencies are PdfKit, the pixel pipeline of `PdfDocument` and the core codecs, all
in-house or package types. The mapping of failures that cannot be provoked from a document (a spent PdfKit limit, an
out-of-memory condition, PdfKit exceptions with a chosen code, an unexpected codec exception) is verified by calling the
internal `MapFailure` directly (`InternalsVisibleTo`), using test-local subclasses of PdfKit's exceptions that choose
their `Code`. The renderer-facing behavior of the shared pipeline is not re-verified here: the existing `PdfDocument`
tests (`PdfDocumentTests.cs`, `PdfDocumentJpxTests.cs`, ...) prove that rendering is unchanged.

### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None required
- **Isolation**: Each test builds its own PDF bytes and opens its own PdfKit document; there is no shared state. The
  concurrency test opens one document per iteration and compares the results, with no timing, sleeps or timeouts.
  Cancellation is tested with a token that is canceled before the call.
- **Fixtures**: the grayscale baseline and progressive JPEG files, linked from the core test project's
  `JpegFixtures/` folder

### Acceptance Criteria

All tests pass on every target framework. Each requirement of `docs/reqstream/canvas-net-pdf/pdf-image-decoder.yaml`
is linked to at least one passing test through the ReqStream trace matrix.

### Unit-Level Test Scenarios

#### CanvasNetPdf-PdfImageDecoder-Decode: An Image Is Decoded to a PNG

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
`PdfImageDecoder_Decode_CorruptFlateData_ReportsInvalid`,
`PdfImageDecoder_Decode_UnknownFilter_ReportsUnsupportedFilter`,
`PdfImageDecoder_Decode_Jbig2_ReportsUnsupportedFilter`,
`PdfImageDecoder_Decode_UnsupportedBitDepth_ReportsUnsupportedBitDepth`,
`PdfImageDecoder_Decode_UnknownColorSpace_ReportsUnsupportedColorSpace`,
`PdfImageDecoder_Decode_UndefinedNamedColorSpace_ReportsUnsupportedColorSpace`,
`PdfImageDecoder_Decode_DisposedDocument_ReportsInvalid`, `PdfImageDecoder_Decode_FailedResult_HasEmptyConversions`,
`PdfImageDecoder_MapFailure_LimitsAndResourceFailures_MapToTooLarge`,
`PdfImageDecoder_MapFailure_PdfKitAndCodecFailures_MapToUnsupportedAndInvalid`,
`PdfImageDecoder_Decode_CorruptJpeg_ReportsInvalid`, `PdfImageDecoder_Decode_TruncatedJpeg_ReportsInvalid`

Each malformed or unsupported image is decoded and the result is asserted: no exception, the expected status and
stable reason code, a non-empty reason, and no data, media type or size. The JBIG2 reason is exactly
`JBIG2Decode is not supported`; a predictor row beyond PdfKit's bound carries PdfKit's `limit.` code in the reason; a
disposed document gives `document-disposed`. The direct `MapFailure` tests cover every other mapping row of the design.

#### CanvasNetPdf-PdfImageDecoder-ArgumentsAndCancellation: Arguments and Cancellation Throw

**Tests**: `PdfImageDecoder_Decode_NullDocument_ThrowsArgumentNullException`,
`PdfImageDecoder_Decode_NullImage_ThrowsArgumentNullException`,
`PdfImageDecoder_Decode_CanceledToken_ThrowsOperationCanceledException`,
`PdfImageDecodeOptions_Defaults_AllowPassthroughApplyMasksNoPixelLimit`

A null document and a null image throw `ArgumentNullException`; a token canceled before the call throws
`OperationCanceledException`; a new options object allows passthrough, applies masks and has no pixel limit.

#### CanvasNetPdf-PdfImageDecoder-Filters: Every Filter Decodes

**Tests**: `PdfImageDecoder_Decode_Flate_DecodesSamples`,
`PdfImageDecoder_Decode_FlateWithPngPredictors_UndoesEveryFilterType`,
`PdfImageDecoder_Decode_FlateWithPngPredictorsOnRgb_UndoesEveryFilterType`,
`PdfImageDecoder_Decode_FlateWithTiffPredictor_UndoesDifferencing`, `PdfImageDecoder_Decode_Lzw_DecodesSamples`,
`PdfImageDecoder_Decode_LzwWithPredictor_DecodesSamples`, `PdfImageDecoder_Decode_RunLength_DecodesSamples`,
`PdfImageDecoder_Decode_AsciiHex_DecodesSamples`, `PdfImageDecoder_Decode_Ascii85_DecodesSamples`,
`PdfImageDecoder_Decode_FilterChain_DecodesInOrder`, `PdfImageDecoder_Decode_CcittGroup4_DecodesRows`,
`PdfImageDecoder_Decode_CcittBlackIs1_InvertsPolarity`, `PdfImageDecoder_Decode_CcittEncodedByteAlign_AlignsRows`,
`PdfImageDecoder_Decode_CcittWithoutRows_UsesImageHeight`

Gray and RGB images are written with each filter (and chains of filters), with PNG predictor rows using each of the
five filter types and with the TIFF predictor, and the decoded pixels are compared with the raw rows. The CCITT tests
decode a white row and a black row and assert polarity under `/BlackIs1`, byte-aligned rows under
`/EncodedByteAlign`, and the image height as the default of an absent `/Rows`.

#### CanvasNetPdf-PdfImageDecoder-UnsupportedCodecs: What Cannot Be Decoded Is Unsupported

**Tests**: `PdfImageDecoder_Decode_Jbig2_ReportsUnsupportedFilter`,
`PdfImageDecoder_Decode_CcittGroup3_ReportsUnsupportedCcitt`,
`PdfImageDecoder_Decode_CcittWithRgbColorSpace_ReportsUnsupportedColorSpace`,
`PdfImageDecoder_Decode_CmykJpeg_ReportsUnsupportedJpeg`,
`PdfImageDecoder_Decode_JpegWithAdobeRgbMarkerAndNoPassthrough_ReportsUnsupportedJpeg`,
`PdfImageDecoder_Decode_JpegWithOverridingColorTransform_IsNotPassedThrough`

JBIG2, CCITT Group 3 (`/K 0`), a CCITT image in a three-component color space, a JPEG whose frame header declares four
components, and JPEG data whose components are RGB (an Adobe transform of 0, or `/ColorTransform 0`) are each
`Unsupported` with the expected code.

#### CanvasNetPdf-PdfImageDecoder-BitDepths: 1, 2, 4, 8 and 16 Bits

**Tests**: `PdfImageDecoder_Decode_OneBit_UnpacksAndScales`, `PdfImageDecoder_Decode_TwoBit_UnpacksAndScales`,
`PdfImageDecoder_Decode_FourBit_UnpacksScalesAndPadsRows`,
`PdfImageDecoder_Decode_SixteenBit_ReducesToEightBitsAndReportsIt`,
`PdfImageDecoder_Decode_SixteenBitRgb_KeepsHighBytes`, `PdfImageDecoder_Decode_EightBit_ReportsNoBitDepthConversion`

Samples are unpacked high bit first and scaled to 0..255 (rows padded to whole bytes); 16-bit samples keep their high
byte and the `bit-depth-reduced` conversion is reported, while an 8-bit image reports none.

#### CanvasNetPdf-PdfImageDecoder-DeviceAndCieColorSpaces: Device, CIE-Based and ICC Color

**Tests**: `PdfImageDecoder_Decode_DeviceRgb_CopiesSamples`,
`PdfImageDecoder_Decode_DeviceCmyk_ConvertsToRgbAndReportsIt`, `PdfImageDecoder_Decode_CalGray_ConvertsAndReportsIt`,
`PdfImageDecoder_Decode_CalRgb_ConvertsAndReportsIt`, `PdfImageDecoder_Decode_Lab_ConvertsAndReportsIt`,
`PdfImageDecoder_Decode_IccBasedRgb_UsesAlternateAndReportsIt`, `PdfImageDecoder_Decode_IccBasedGray_DecodesAsGray`,
`PdfImageDecoder_Decode_IccBasedCmyk_DecodesAsCmykAndReportsIt`,
`PdfImageDecoder_Decode_DecodeArrayOnGray_InvertsSamples`, `PdfImageDecoder_Decode_DecodeArrayOnRgb_MapsEachComponent`,
`PdfImageDecoder_Decode_DecodeArrayOnLab_ReportsUnsupported`,
`PdfImageDecoder_Decode_NamedColorSpaceInPageResources_Resolves`

CMYK corner colors are exact; CalGray, CalRGB and Lab black and white are within a stated tolerance; ICCBased images
with `/N` 1, 3 and 4 decode through their alternate or device space with `icc-profile-not-applied`; `/Decode` arrays
invert or remap components; an explicit `/Decode` on a Lab image is `Unsupported`; a named color space resolves
through the page resources.

#### CanvasNetPdf-PdfImageDecoder-IndexedAndTintColorSpaces: Palettes and Tint Transforms

**Tests**: `PdfImageDecoder_Decode_IndexedPaletteString_LooksUpEntries`,
`PdfImageDecoder_Decode_IndexedPaletteStream_LooksUpEntries`, `PdfImageDecoder_Decode_IndexedOverCmyk_ConvertsPalette`,
`PdfImageDecoder_Decode_IndexedTwoBit_UsesRawIndices`, `PdfImageDecoder_Decode_DecodeArrayOnIndexed_RemapsIndices`,
`PdfImageDecoder_Decode_SeparationType2_AppliesTintTransform`,
`PdfImageDecoder_Decode_SeparationType0_AppliesTintTransform`,
`PdfImageDecoder_Decode_SeparationType3_AppliesTintTransform`,
`PdfImageDecoder_Decode_SeparationType4_AppliesTintTransform`,
`PdfImageDecoder_Decode_DeviceNType4_AppliesTintTransform`

Palettes as strings and streams, over RGB, gray and CMYK bases, with raw indices at 2 bits and a remapping `/Decode`;
Separation images through function types 0, 2, 3 and 4 and a two-colorant DeviceN image through a type 4 function, all
asserting exact RGB values and the `tint-transform-to-rgb` conversion.

#### CanvasNetPdf-PdfImageDecoder-StencilMasks: Stencils Are Black on Transparent

**Tests**: `PdfImageDecoder_Decode_ImageMask_IsBlackOnTransparent`,
`PdfImageDecoder_Decode_ImageMaskWithInvertedDecode_PaintsTheOtherSamples`,
`PdfImageDecoder_Decode_CcittImageMask_IsBlackOnTransparent`,
`PdfImageDecoder_Decode_ImageMaskWithoutApplyMasks_StaysAStencil`

An image mask with no color space or bit depth paints black and opaque where its sample is 0 and is fully transparent
elsewhere, inverted by `/Decode [1 0]`, also for CCITT data and with `ApplyMasks` off, and reports
`stencil-drawn-black`.

#### CanvasNetPdf-PdfImageDecoder-SoftMasks: Soft Masks and Matte

**Tests**: `PdfImageDecoder_Decode_SoftMask_BecomesAlpha`,
`PdfImageDecoder_Decode_SoftMaskWithDecodeArray_InvertsAlpha`,
`PdfImageDecoder_Decode_SoftMaskOfDifferentSize_IsScaledToImageGrid` (a mask smaller and larger than the image),
`PdfImageDecoder_Decode_SoftMaskWithMatte_UnpremultipliesColors`,
`PdfImageDecoder_Decode_SoftMaskWithWhiteMatte_UnpremultipliesAgainstMatte`,
`PdfImageDecoder_Decode_JpxSoftMask_BecomesAlpha`, `PdfImageDecoder_Decode_JpegWithSoftMask_DecodesWithAlpha`

The mask's luminosity is the PNG's alpha (RGBA output), also for JPEG 2000 masks and JPEG images; a uniform mask at a
different size gives the uniform alpha with `mask-scaled`; a premultiplied color over a black and over a white matte
is restored within one level and `matte-removed` is reported.

#### CanvasNetPdf-PdfImageDecoder-ExplicitAndColorKeyMasks: Explicit Masks and Color Keys

**Tests**: `PdfImageDecoder_Decode_ExplicitStencilMask_BecomesAlpha`,
`PdfImageDecoder_Decode_ExplicitStencilMaskOfDifferentSize_IsScaledToImageGrid`,
`PdfImageDecoder_Decode_ColorKeyMask_MakesMatchingPixelsTransparent`,
`PdfImageDecoder_Decode_ColorKeyMaskOnIndexed_ComparesIndices`,
`PdfImageDecoder_Decode_SoftMaskAndColorKey_SoftMaskWins`,
`PdfImageDecoder_Decode_UnreadableSoftMask_IsIgnoredAndReported`,
`PdfImageDecoder_Decode_UnreadableExplicitMask_IsIgnoredAndReported`,
`PdfImageDecoder_Decode_JpxWithColorKey_ReportsItIsNotApplied`,
`PdfImageDecoder_Decode_JpegWithColorKeyMask_MakesMatchingPixelsTransparent`

A 2 x 2 stencil mask and a 4 x 4 one (sampled at the centers of the 2 x 2 grid) set the alpha of an image; a color-key
array hides the pixels in range (inclusive, in raw sample units, indices for an Indexed image, also for a JPEG); an
`/SMask` wins over a color key; a soft mask that is a color image and an explicit mask without a width are left out
and reported as `soft-mask-ignored` and `mask-ignored` while the image is delivered; a color key on JPEG 2000 data is
reported as `color-key-mask-ignored`.

#### CanvasNetPdf-PdfImageDecoder-ApplyMasksOption: Masks Can Be Turned Off

**Tests**: `PdfImageDecoder_Decode_SoftMaskWithoutApplyMasks_IsOpaque`,
`PdfImageDecoder_Decode_ColorKeyMaskWithoutApplyMasks_IsOpaque`,
`PdfImageDecoder_Decode_JpxSMaskInDataWithoutApplyMasks_IsOpaque`,
`PdfImageDecoder_Decode_ImageMaskWithoutApplyMasks_StaysAStencil`

With `ApplyMasks` off a soft mask, a color key and the JPEG 2000 opacity channel all leave the image opaque, and a
stencil mask is still a stencil.

#### CanvasNetPdf-PdfImageDecoder-Jpx: JPEG 2000 Is Always a PNG

**Tests**: `PdfImageDecoder_Decode_Jpx_DeliversPng`, `PdfImageDecoder_Decode_JpxWithoutColorSpace_UsesOwnColorSpace`,
`PdfImageDecoder_Decode_JpxSMaskInDataOne_AppliesOpacityChannel`,
`PdfImageDecoder_Decode_JpxSMaskInDataTwo_UnpremultipliesColors`,
`PdfImageDecoder_Decode_JpxSMaskInDataZero_IgnoresOpacityChannel`,
`PdfImageDecoder_Decode_JpxWithPassthroughAllowed_StillDecodesToPng`

JPEG 2000 images made by the test encoder decode to PNG with `image/png` even when passthrough is allowed; the
codestream's own color space is used when `/ColorSpace` is absent; `/SMaskInData` 1 gives straight alpha, 2 also
un-premultiplies and 0 ignores the opacity channel.

#### CanvasNetPdf-PdfImageDecoder-JpegPassthrough: A Faithful JPEG Is Passed Through

**Tests**: `PdfImageDecoder_Decode_RgbJpeg_PassesThroughUnchanged`,
`PdfImageDecoder_Decode_GrayJpeg_PassesThroughUnchanged`,
`PdfImageDecoder_Decode_ProgressiveJpeg_PassesThroughUnchanged`,
`PdfImageDecoder_Decode_IccBasedJpeg_PassesThroughAndReportsDroppedProfile`,
`PdfImageDecoder_Decode_IccBasedGrayJpeg_PassesThrough`, `PdfImageDecoder_Decode_JpegWithIdentityDecode_PassesThrough`,
`PdfImageDecoder_Decode_JpegWithMatchingColorTransform_PassesThrough`,
`PdfImageDecoder_Decode_JpegWithAdobeYCbCr_PassesThrough`,
`PdfImageDecoder_Decode_JpegWithAdobeRgbMarker_PassesThrough`,
`PdfImageDecoder_Decode_JpegWithSoftMaskAndMasksOff_PassesThrough`,
`PdfImageDecoder_Decode_PassthroughJpegOverMaxPixels_StillPassesThrough`,
`PdfJpegHeader_Read_ReportsFrameAndAdobeMarker`, `PdfJpegHeader_Read_NotAJpegOrNoFrame_ReturnsNull`

Baseline RGB, gray and progressive JPEGs are returned byte for byte with the delivered size and `image/jpeg`; an ICC
profile is reported as dropped; an identity `/Decode`, a matching `/ColorTransform` and Adobe markers do not prevent
passthrough; masks off allow it; the pixel limit does not apply to it. The header reader is checked on frame, Adobe
marker and malformed input.

#### CanvasNetPdf-PdfImageDecoder-JpegDecode: A JPEG That Is Not Faithful Is Decoded

**Tests**: `PdfImageDecoder_Decode_JpegWithPassthroughDisabled_DecodesToPng`,
`PdfImageDecoder_Decode_JpegWithInvertedDecode_DecodesInverted`,
`PdfImageDecoder_Decode_JpegWithSizeMismatch_DecodesAtJpegSize`,
`PdfImageDecoder_Decode_GrayJpegWithRgbColorSpace_IsDecodedAndReported`,
`PdfImageDecoder_Decode_GrayJpegInSeparation_AppliesTintTransform`, `PdfImageDecoder_Decode_JpegInCalRgb_IsConverted`

With passthrough off, an inverting `/Decode`, a frame size that differs from the dictionary, a component count that
does not match `/ColorSpace`, a Separation color space and a CalRGB color space, the JPEG is decoded to a PNG within a
small tolerance of the encoded color (exactly for the tint transform of the decoded gray).

#### CanvasNetPdf-PdfImageDecoder-InlineImages: Inline Images

**Tests**: `PdfImageDecoder_Decode_InlineGrayWithAbbreviations_Decodes`, `PdfImageDecoder_Decode_InlineRgb_Decodes`,
`PdfImageDecoder_Decode_InlineCmyk_DecodesAndReportsConversion`,
`PdfImageDecoder_Decode_InlineIndexedWithAbbreviations_Decodes`,
`PdfImageDecoder_Decode_InlineNamedColorSpace_ResolvesThroughPageResources`,
`PdfImageDecoder_Decode_InlineImageInForm_ResolvesThroughFormResources`,
`PdfImageDecoder_Decode_InlineUndefinedNamedColorSpace_ReportsUnsupportedColorSpace`,
`PdfImageDecoder_Decode_InlineImageMask_IsBlackOnTransparent`,
`PdfImageDecoder_Decode_InlineDecodeAbbreviation_InvertsSamples`,
`PdfImageDecoder_Decode_InlineColorKeyMask_MakesMatchingPixelsTransparent`

Inline images written with abbreviated keys and names (`/W /H /CS /G /BPC /F /AHx /IM /D`), color spaces given by an
abbreviated array and by a resource name resolved through the page's resources and, for an image drawn by a form,
through the form's own resources (the page does not define it), an undefined name, a stencil and a color key.

#### CanvasNetPdf-PdfImageDecoder-PixelLimit: Images Over the Limit Are TooLarge

**Tests**: `PdfImageDecoder_Decode_OverMaxPixels_ReportsTooLarge`, `PdfImageDecoder_Decode_ExactlyMaxPixels_Decodes`,
`PdfImageDecoder_Decode_BeyondSurfaceDimension_ReportsTooLarge`,
`PdfImageDecoder_Decode_SoftMaskOverMaxPixels_ReportsTooLarge`,
`PdfImageDecoder_Decode_JpegOverMaxPixels_ReportsTooLarge`

A 2 x 2 image with a limit of 3 pixels is `TooLarge` (`image-too-large`) and with a limit of 4 decodes; a declared width
beyond the largest surface and a soft mask over the limit are `TooLarge`, as is a JPEG over the limit, judged from its
frame header before it is decoded.

#### CanvasNetPdf-PdfImageDecoder-Determinism: The Same Input Gives the Same Bytes

**Test**: `PdfImageDecoder_Decode_SameInput_IsByteIdentical`

Decodes the same image in two separately opened documents and asserts byte-identical PNG files.

#### CanvasNetPdf-PdfImageDecoder-ThreadSafety: Concurrent Calls on Different Documents

**Test**: `PdfImageDecoder_Decode_ConcurrentOnDifferentDocuments_AreDeterministic`

Sixteen iterations of `Parallel.For` each open their own PdfKit document, decode the same image and store the bytes;
all results are asserted equal. The test uses no timing.
