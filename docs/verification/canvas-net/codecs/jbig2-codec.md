### Jbig2Codec Unit Verification Design

This document describes the unit-level verification strategy for the `Jbig2Codec` class.

#### Verification Approach

The `Jbig2Codec` unit is verified by `Jbig2CodecTests.cs` and `Jbig2ValidationTests.cs`, which feed the decoder
streams produced by the test-only `Jbig2TestEncoder` (`Jbig2TestEncoder.cs`). The encoder writes embedded-organization
streams (segment headers in every form, page information, end of stripe, end of page) and immediate generic regions
coded with the MQ coder (templates 0 to 3, any adaptive pixels, typical prediction) or with ITU-T T.6, so every
decoder feature is covered by a round trip: the decoded bitmap must equal the encoded one exactly. The encoder is
written independently of the decoder: it forms each pixel's context from explicit neighbor offset lists where the
decoder uses sliding windows, its MQ coder is the one of the JPEG 2000 test encoder (verified against the T.88
reference code stream by `Jpeg2000Codec_MqEncoder_T88TestSequence_MatchesReferenceCodeStream`), its T.6 line coding
is checked against the independent CCITT test encoder of the PDF tests (the two produce identical bytes for the same
picture), and the T.4 run-length codes are the production tables, which have their own every-code round-trip tests.

An encoder written alongside a decoder could share a misreading of the standard. Three things guard against that:

- **Committed known-answer streams with independently obtained expected bitmaps.** `Jbig2Fixtures/` holds 26 small
  streams (every template with and without typical prediction, relocated adaptive pixels, MMR, page default pixel,
  region offsets, combination operators, stripes, regions of unknown data length whose template pixel bytes are the end
  marker `0xFF 0xAC`, and global segments). Their expected bitmaps were produced by **pdf.js** (Apache-2.0, under
  Node.js) and **poppler**, never by `Jbig2Codec`; the README of that folder says how, which oracle decoded which vector
  and where an oracle cannot decode a vector (pdf.js lacks XNOR and REPLACE and unknown-length regions).
  `Jbig2FixtureTests` decodes each stream to its bitmap and checks the streams are reproducible from their definitions;
  the PDF tests render and decode a sample of them through the PDF pipeline, globals included. Two MMR regions (one and
  two rows) were derived by hand from the T.6 rules and are asserted as byte arrays.
- **Real-encoder streams (development evidence, not committed).** Streams from other tools were also compared pixel for
  pixel with poppler: a 2550 x 3300 template 0 arithmetic region and a 431 x 359 template 0 region combined with XOR
  (both from public PDF test suites), and the generic-region segments of the ITU-T T.88 Annex H conformance stream, an
  MMR region and a typical-prediction (TPGDON) arithmetic region, which decode to the same bitmap. These files are not
  in the repository (their licenses were not checked for redistribution). The typical-prediction contexts of templates 1
  to 3 and the context bit order of every template were additionally read against a published open-source decoder's
  source (read, not copied).
- **Exhaustive structure.** Every template is run with and without typical prediction against six kinds of bitmap
  (noise, sparse, structured, text-like, blank, black), relocated adaptive pixels at the extremes of their range, and
  sizes around the byte boundaries of a row.

Behaviors that the two oracles do not implement as ITU-T T.88 defines them are verified by tests that compute the
expected pixels from the standard's rules: the page's default combination operator when the page does not allow an
override (both oracles ignore the page flag), a page of unknown height built from stripes (both fail to decode it), and
regions whose coded rows are fewer than the declared height.

No mocking is required; the unit's only dependencies are in-house.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None required
- **Isolation**: Every test builds its own in-memory stream; no test depends on the clock or on the file system

#### Unit-Level Test Scenarios

##### CanvasNet-Codecs-Jbig2Codec-ArithmeticRegions: Arithmetic Generic Regions

**Tests**: `Jbig2Codec_Decode_ArithmeticTemplates_RoundTripsExactly` (`[Theory]`: 4 templates x typical prediction x 6
bitmap kinds), `Jbig2Codec_Decode_AdaptivePixels_RoundTripsExactly` (`[Theory]`),
`Jbig2Codec_Decode_OddSizes_RoundTripsExactly` (`[Theory]`),
`MqArithmeticDecoder_DecodeBit_ManyContexts_RecoversTheEncodedBits`,
`Jpeg2000Codec_MqDecoder_T88ReferenceCodeStream_RecoversTestSequence`,
`Jbig2Codec_Decode_IndependentlyDecodedFixture_MatchesTheOracleBitmap` (`[Theory]`),
`Jbig2Fixtures_CommittedStreams_AreReproducibleFromTheirDefinitions` (`[Theory]`),
`Jbig2Codec_Decode_FillBound_AcceptsEveryTerminatedRegion`,
`MqArithmeticDecoder_FillBytes_TerminatedStream_StayWithinTheLookAhead`,
`MqArithmeticDecoder_Init_FillBound_FailsOnlyWhenSet`

Decodes streams of every template and typical-prediction setting and compares the bitmap with the encoded one; the
adaptive pixel cases include offsets of the whole range (-128 to 127 across, 0 to -128 up) and pixels that overlap the
fixed template. The shared MQ decoder is checked with 300 contexts and against the T.88 sequence. The fill bound is
verified from both sides: terminated streams of many lengths consume at most four fill bytes (the bound of eight is
never reached by a valid region, whatever its content), and a decoder started with a bound fails when it is exceeded
while the default (JPEG 2000) decoder keeps reading fill without limit.

##### CanvasNet-Codecs-Jbig2Codec-MmrRegions: MMR Generic Regions

**Tests**: `Jbig2Codec_Decode_Mmr_RoundTripsExactly` (`[Theory]`, with and without the end-of-block marker),
`Jbig2Codec_Decode_MmrLongRuns_RoundTripsExactly`, `Jbig2Codec_Decode_HandDerivedOneRowMmr_ReturnsTheRow`,
`Jbig2Codec_Decode_HandDerivedTwoRowMmr_RepeatsTheRowWithVerticalCodes`,
`PdfDocument_Filters_CcittFaxRunLengthTables_RoundTripEveryCode`,
`PdfDocument_Filters_CcittFaxModeCodeTable_RoundTripEveryCode`

Decodes T.6 coded regions of every kind of bitmap, including a run of 5000 pixels (makeup codes up to 2560 and
beyond). The two table tests (in the PDF test project, which owns the CCITT tests) round-trip every code of the shared
tables through the shared bit reader.

##### CanvasNet-Codecs-Jbig2Codec-PageComposition: Page Composition

**Tests**: `Jbig2Codec_Decode_CombinationOperators_MatchPixelFormula` (`[Theory]`: five operators, white and black
page, byte-aligned and unaligned positions), `Jbig2Codec_Decode_PageDefaultOperator_AppliesWithoutOverride` (`[Theory]`:
the page's default operator with and without the override flag), `Jbig2Codec_Decode_RegionBeyondPage_IsClipped`,
`Jbig2Codec_Decode_SeveralRegions_CombineInOrder`, `Jbig2Codec_Decode_StripedUnknownHeight_UsesTheLastStripe`,
`Jbig2Codec_Decode_StripeEndBeyondRegions_ExtendsWithDefaultPixel`,
`Jbig2Codec_Decode_UnknownHeightWithoutStripes_UsesTheRegionExtent`, `Jbig2Codec_Decode_ManyStripes_RoundTripsExactly`,
`Jbig2Image_Accessors_ReportTheDecodedPage`, `Jbig2Image_Accessors_OutOfRange_Throw`

Compares the page with the result of the combination formula applied pixel by pixel, and checks that the padding bits
of every row are zero.

##### CanvasNet-Codecs-Jbig2Codec-SegmentStructure: Segment Structure

**Tests**: `Jbig2Codec_Decode_Globals_AreDecodedBeforeTheImageSegments`,
`Jbig2Codec_Decode_UnknownDataLengthArithmetic_UsesTheRowCount`,
`Jbig2Codec_Decode_UnknownDataLengthMmr_UsesTheRowCount`, `Jbig2Codec_Decode_SkippableSegments_AreSkipped`,
`Jbig2Codec_Decode_SegmentHeaderForms_AreParsed`,
`Jbig2Codec_Decode_UnknownLengthWithMarkerInTemplatePixels_ScansAfterThem`,
`Jbig2Codec_Decode_UnknownLength_MarkerSearchIsBounded`, `Jbig2Codec_Decode_UnknownLength_TrailerIsChargedToTheLimit`,
`Jbig2Codec_Decode_UnknownLengthExtendedTemplate_IsReported`

Uses segment numbers above 256 and 65536, extension segments with a six-segment referred-to list in the long form, a
four-byte page association, regions of unknown data length whose coded height is smaller than the declared one and
whose template pixel bytes are `0xFF 0xAC`, a segment limit that the marker or the row-count trailer would exceed,
profile and extension segments, an end of file followed by garbage, and a page that comes from the globals.

##### CanvasNet-Codecs-Jbig2Codec-Unsupported: Unsupported Features

**Tests**: `Jbig2Codec_Decode_UnsupportedSegmentType_ReportsTheTypeByName` (`[Theory]` over every type of the later
steps and two unknown types), `Jbig2Codec_Decode_UnsupportedSegmentInGlobals_IsReported`,
`Jbig2Codec_Decode_UnsupportedSegmentWithMissingData_IsStillReportedByName`,
`Jbig2Codec_Decode_ExtendedTemplateAndColor_AreReported`, `Jbig2Codec_Decode_FileHeader_IsReported`,
`Jbig2Codec_Decode_SecondPage_IsReported`

Asserts the feature token and the exact message that names the type, and that no inner exception is attached.

##### CanvasNet-Codecs-Jbig2Codec-Malformed: Malformed Data

**Tests**: `Jbig2Codec_Decode_EveryTruncation_FailsClosed`, `Jbig2Codec_Decode_MalformedStructure_IsRejected`
(`[Theory]`, 21 scenarios, each asserting its own message),
`Jbig2Codec_Decode_CorruptedStreams_OnlyDocumentedExceptionsEscape`,
`Jbig2Codec_Decode_ArithmeticDataEndingEarly_IsRejected` (`[Theory]`: data cut after 8 to 200 coded bytes, in every
template, with and without typical prediction), `Jbig2Codec_Decode_SegmentReferencesAndPages_AreValidated` (`[Theory]`:
unknown, self and forward references, a duplicate number, too many references, retain flags beyond the references, a
reference from a region, and regions or stripes of another page or of the globals),
`Jbig2Codec_Decode_NullArguments_Throw`

Cuts a valid stream at every length, sets every byte of three streams (arithmetic, MMR, typical prediction) to 0x00,
0xFF and a seeded random value, and requires the result to be a page or one of the two documented exceptions, with
tight limits so that a mutated size cannot allocate much.

##### CanvasNet-Codecs-Jbig2Codec-ResourceLimits: Resource Limits

**Tests**: `Jbig2Codec_Decode_Limits_AreEnforced` (`[Theory]`, one limit at a time),
`Jbig2Codec_Decode_PageGrowth_IsBounded`, `Jbig2Codec_Decode_StripeEndBeyondLimit_IsRejected`,
`Jbig2Codec_Decode_PageWithoutRows_IsRejected`, `Jbig2DecoderLimits_InvalidValues_AreRejected`

Asserts the limit error message of each limit and that the same stream passes with the default limits. No test
measures time: the work is bounded by the deterministic total of region pixels.
