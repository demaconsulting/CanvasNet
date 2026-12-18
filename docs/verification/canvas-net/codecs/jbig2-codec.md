### Jbig2Codec Unit Verification Design

This document describes the unit-level verification strategy for the `Jbig2Codec` class.

#### Verification Approach

The `Jbig2Codec` unit is verified by `Jbig2CodecTests.cs`, `Jbig2ValidationTests.cs`, `Jbig2TextRegionTests.cs`,
`Jbig2SymbolValidationTests.cs` and `Jbig2HuffmanTests.cs`, which feed the decoder streams produced by the test-only
`Jbig2TestEncoder` (`Jbig2TestEncoder.cs`) and `Jbig2TextTestEncoder` (`Jbig2TextTestEncoder.cs`). The first encoder
writes embedded-organization streams (segment headers in every form, page information, end of stripe, end of page) and
immediate generic regions coded with the MQ coder (templates 0 to 3, any adaptive pixels, typical prediction) or with
ITU-T T.6, so every generic-region feature is covered by a round trip: the decoded bitmap must equal the encoded one
exactly. The second writes symbol dictionaries (arithmetic and Huffman, collective bitmaps uncompressed and MMR,
refinement and aggregation, export flags, imported symbols, retained contexts), text regions (arithmetic and Huffman,
every corner plain and transposed, strips, delta offsets, operators, refinement, symbol ID codes with run codes,
user-defined tables in code table segments) and refinement regions (intermediate and page references, typical
prediction); the page a vector has to decode to is computed by its own renderer, which places each instance by the
coordinates of its reference corner, a formulation independent of the decoder's cursor arithmetic. The encoders are
written independently of the decoder: the first forms each pixel's context from explicit neighbor offset lists where the
decoder uses sliding windows, its MQ coder is the one of the JPEG 2000 test encoder (verified against the T.88 reference
code stream by `Jpeg2000Codec_MqEncoder_T88TestSequence_MatchesReferenceCodeStream`), its T.6 line coding is checked
against the independent CCITT test encoder of the PDF tests (the two produce identical bytes for the same picture), and
the T.4 run-length codes are the production tables, which have their own every-code round-trip tests; the second codes
numbers with the prefix codes of the standard's tables as tabulated in `Jbig2StandardTableData` (not the decoder's
canonical assignment, which it is compared with), assigns the codes of its own user-defined tables with its own
implementation of T.88 section B.3, and forms the refinement contexts from explicit pixel lists whose typical-prediction
context is derived from the pixel pattern, not typed in.

An encoder written alongside a decoder could share a misreading of the standard. Four things guard against that:

- **Committed known-answer streams with independently obtained expected bitmaps.** `Jbig2Fixtures/` holds 26 small
  generic-region streams (every template with and without typical prediction, relocated adaptive pixels, MMR, page
  default pixel, region offsets, combination operators, stripes, regions of unknown data length whose template pixel
  bytes are the end marker `0xFF 0xAC`, and global segments) and 59 symbol dictionary, text region and refinement
  streams (every dictionary template and relocated pixels, every corner plain and transposed, strips, delta offsets,
  operators, regions partly outside the page, Huffman coding with the standard tables B.1 to B.15, user-defined tables,
  symbol ID codes with run codes, refinement of instances, aggregate dictionaries, imported and exported symbols,
  retained contexts, page and intermediate refinement regions with typical prediction). Their expected bitmaps were
  produced by **pdf.js** (Apache-2.0, under Node.js), **poppler** and **PDFium** (through pypdfium2), never by
  `Jbig2Codec`; the README of that folder says how, which oracle decoded which vector, and where an oracle cannot decode
  a vector or disagrees with the standard (pdf.js lacks AND, XNOR, REPLACE, refinement regions and Huffman refinement
  and places transposed bottom and right corners differently from the other two; poppler's typical prediction of
  refinement and its retained contexts do not work; PDFium disagrees on Huffman-coded refinement, where poppler and
  `Jbig2Codec` agree). `Jbig2FixtureTests` decodes each stream to its bitmap and checks the streams are reproducible
  from their definitions; the PDF tests render and decode a sample of them through the PDF pipeline, globals included.
  Two MMR regions (one and two rows) were derived by hand from the T.6 rules and are asserted as byte arrays.
- **Hand-derived known answers.** The standard Huffman tables are compared line by line (range, prefix length, range
  bits, kind and prefix code) with the standard's tabulated values, numbers are decoded from codes worked out by hand
  (a prefix, then the range bits, for lines of B.1 to B.15 including the lower range, upper range and out-of-band
  lines), a user-defined table segment and three symbol ID code tables (with each of the run codes 32, 33 and 34) are
  built from bytes worked out by hand.
- **Streams from an independent encoder, and hand-written ones.** `Jbig2Fixtures/jbig2enc/` holds five streams written
  by **jbig2enc** 0.29 (Apache-2.0; the Ubuntu `jbig2` package, run under WSL) from three bitmaps drawn for this
  project (`text.png`, `text-noisy.png`, `shapes.png`, committed beside them): a generic region, a generic region with
  typical prediction (`-d`), the text page as a generic region, and the text page in symbol mode (`-s`, a global symbol
  dictionary and a text region), clean and with one stray pixel on some glyphs. The generic streams and the clean text
  stream decode to the source bitmap; the noisy one is lossy (the strays are lost), so its expected bitmap is the
  agreed output of pdf.js and poppler. jbig2enc's refinement mode (`-r`) is broken in release 0.29 (it says so and
  writes nothing), so there is no independent refinement stream. A Huffman symbol dictionary and text region
  (standard tables B.1, B.2, B.4, B.6, B.8, B.11) written by hand from the standard, bit by bit, without the test
  encoder, is in `Jbig2FixtureTests` as byte arrays with the derivation in its remarks; pdf.js and poppler decode it to
  the page derived by hand.
- **Real-encoder streams (development evidence, not committed).** Streams from other tools were also compared pixel for
  pixel with poppler and pdf.js: a 2550 x 3300 template 0 arithmetic region and a 431 x 359 template 0 region combined
  with XOR (both from public PDF test suites), and the generic-region segments of the ITU-T T.88 Annex H conformance
  stream, an MMR region and a typical-prediction (TPGDON) arithmetic region, which decode to the same bitmap. Four
  text-mode JBIG2 images from public PDF test suites (a 2528 x 3312 page with a global symbol dictionary, a 132 x 14
  image, a 431 x 359 image and a 2550 x 3300 page) decode to the same bitmaps as pdf.js and poppler, and a 3296 x 2551
  text page with a global dictionary (an image mask, which pdf.js cannot extract) is the exact complement of poppler's
  rendering of the mask. These files are not in the repository (their licenses were not checked for redistribution). The
  typical-prediction contexts of templates 1 to 3 and the context bit order of every template were additionally read
  against a published open-source decoder's source (read, not copied).
- **Exhaustive structure.** Every template is run with and without typical prediction against six kinds of bitmap
  (noise, sparse, structured, text-like, blank, black), relocated adaptive pixels at the extremes of their range, and
  sizes around the byte boundaries of a row; the 65 text vectors cover the combinations the fixtures do not.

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
`Jbig2Codec_Decode_Jbig2EncStream_MatchesTheOracleBitmap` (`[Theory]`),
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

**Tests**: `Jbig2Codec_Decode_UnsupportedSegmentType_ReportsTheTypeByName` (`[Theory]` over the pattern dictionary and
the three halftone types and two unknown types), `Jbig2Codec_Decode_UnsupportedSegmentInGlobals_IsReported`,
`Jbig2Codec_Decode_UnsupportedSegmentWithMissingData_IsStillReportedByName`,
`Jbig2Codec_Decode_ExtendedTemplateAndColor_AreReported`, `Jbig2Codec_Decode_FileHeader_IsReported`,
`Jbig2Codec_Decode_SecondPage_IsReported`

Asserts the feature token and the exact message that names the type, and that no inner exception is attached.

##### CanvasNet-Codecs-Jbig2Codec-SymbolDictionaries: Symbol Dictionaries

**Tests**: `Jbig2Codec_Decode_EncodedVector_ReproducesTheRenderedPage` (`[Theory]`: 65 vectors),
`Jbig2Codec_Decode_IndependentlyDecodedFixture_MatchesTheOracleBitmap` (`[Theory]`),
`Jbig2Fixtures_CommittedStreams_AreReproducibleFromTheirDefinitions` (`[Theory]`),
`Jbig2Codec_Decode_ZeroSizeSymbols_DrawNothing` (`[Theory]`),
`Jbig2Codec_Decode_Jbig2EncStream_MatchesTheOracleBitmap` (`[Theory]`),
`Jbig2Codec_Decode_HandCraftedHuffmanSymbolDictionaryAndTextRegion_DrawsTheDerivedPage`,
`PdfDocument_Jbig2_TextFixtures_RenderTheOracleBitmaps`,
`PdfImageDecoder_Decode_Jbig2TextFixtures_DecodeTheOracleBitmaps`

Every vector is a dictionary and a text region: the dictionary templates 0 to 3 with relocated pixels, Huffman coding
with uncompressed and MMR collective bitmaps and with each table selection, user-defined tables, a dictionary of one
symbol and a symbol of no width, dictionaries that refine one symbol or aggregate several (both refinement templates,
relocated pixels, arithmetic and Huffman coded), a dictionary that imports another's symbols and exports a pattern of
imported and new ones, a dictionary that continues from the retained contexts of another (the retained-context fixture
is verified by PDFium alone: pdf.js does not decode it and poppler's comparison of context sizes never accepts the
retained contexts), and a dictionary that is global. The text region draws from the result and the page must equal the
renderer's.

##### CanvasNet-Codecs-Jbig2Codec-TextRegions: Text Regions

**Tests**: `Jbig2Codec_Decode_EncodedVector_ReproducesTheRenderedPage`,
`Jbig2Codec_Decode_IndependentlyDecodedFixture_MatchesTheOracleBitmap`,
`Jbig2Codec_Decode_Jbig2EncStream_MatchesTheOracleBitmap` (`[Theory]`),
`Jbig2Codec_Decode_HandCraftedHuffmanSymbolDictionaryAndTextRegion_DrawsTheDerivedPage`,
`Jbig2Codec_Decode_InstancesFarOutsideTheRegion_AreClipped` (`[Theory]`),
`Jbig2Decoder_ReadSymbolCodeTable_HandDerivedLengthsWithAZeroRun_GivesTheCanonicalCodes`,
`Jbig2Decoder_ReadSymbolCodeTable_RepeatPreviousLength_FillsTheRun`,
`Jbig2Decoder_ReadSymbolCodeTable_LongZeroRun_LeavesUnusedSymbols`,
`Jbig2Decoder_ReadSymbolCodeTable_BadRuns_AreRejected` (`[Theory]`),
`PdfDocument_Jbig2_TextFixtures_RenderTheOracleBitmaps`,
`PdfImageDecoder_Decode_Jbig2TextFixtures_DecodeTheOracleBitmaps`

The four reference corners plain and transposed (the transposed corners at the bottom and right differ in pdf.js, which
places them differently from poppler, PDFium and the standard's text), strips of 1, 2, 4 and 8 rows with the T offset,
the S delta offset (negative and positive), the four operators on overlapping instances, a black default pixel, regions
at an offset and partly outside the page, instances partly outside the region on its left and top and billions of pixels
away (the 32-bit ranges of the arithmetic integers and the Huffman upper and lower range lines), Huffman coding with
each table selection (including the user-defined ones) and symbol ID codes of unequal lengths with the three run codes,
refinement of instances in both modes, and the intermediate (type 4) and lossless (type 7) types.

##### CanvasNet-Codecs-Jbig2Codec-HuffmanTables: Huffman Tables

**Tests**: `Jbig2HuffmanTable_Standard_MatchesTheTabulatedLinesAndCodes` (`[Theory]`: 15 tables),
`Jbig2HuffmanTable_Standard_DecodesHandDerivedCodes` (`[Theory]`),
`Jbig2HuffmanTable_Decode_UndefinedCodeOrTruncatedData_IsRejected`, `Jbig2HuffmanTable_Standard_UnknownTable_Throws`
(`[Theory]`), `Jbig2HuffmanTable_Parse_HandDerivedSegment_HasTheExpectedLinesAndCodes`,
`Jbig2HuffmanTable_Parse_NegativeLowAndOutOfBand_DecodesBothEnds`, `Jbig2HuffmanTable_Parse_InvalidSegment_IsRejected`
(`[Theory]`: six scenarios), `Jbig2HuffmanTable_Parse_TooManyLines_RaisesTheLimitError`,
`Jbig2HuffmanTable_Parse_SpecialLines_CountAgainstTheLimit` (`[Theory]`),
`Jbig2HuffmanTable_FromCodeLengths_InvalidLengths_AreRejected`,
`Jbig2BitReader_Reads_BitsAcrossBytesAlignsAndStopsAtTheEnd`

Compares every line and prefix code of B.1 to B.15 with the tabulated standard, decodes codes derived by hand, and
builds a user-defined table from bytes derived by hand (with and without an out-of-band line and a negative low value).

##### CanvasNet-Codecs-Jbig2Codec-RefinementRegions: Refinement Regions

**Tests**: `Jbig2Codec_Decode_EncodedVector_ReproducesTheRenderedPage`,
`Jbig2Codec_Decode_IndependentlyDecodedFixture_MatchesTheOracleBitmap`,
`Jbig2Codec_Decode_BaselineRefinementStream_Decodes`, `Jbig2Codec_Decode_RefinementOfADictionary_IsRejected`,
`PdfDocument_Jbig2_TextFixtures_RenderTheOracleBitmaps`,
`PdfImageDecoder_Decode_Jbig2TextFixtures_DecodeTheOracleBitmaps`

Refinement of the page area (both templates, relocated pixels, with typical prediction, with the operator REPLACE and
XOR), of an intermediate generic region and of an intermediate text region, and a chain of an intermediate generic
region refined by an intermediate refinement region refined again. The typical-prediction fixtures are verified by
PDFium alone (poppler decodes the typical-prediction bit once per pixel, not once per row; pdf.js does not decode
typical rows).

##### CanvasNet-Codecs-Jbig2Codec-Malformed: Malformed Data

**Tests**: `Jbig2Codec_Decode_EveryTruncation_FailsClosed`, `Jbig2Codec_Decode_MalformedStructure_IsRejected`
(`[Theory]`, 21 scenarios, each asserting its own message),
`Jbig2Codec_Decode_CorruptedStreams_OnlyDocumentedExceptionsEscape`,
`Jbig2Codec_Decode_ArithmeticDataEndingEarly_IsRejected` (`[Theory]`: data cut after 8 to 200 coded bytes, in every
template, with and without typical prediction), `Jbig2Codec_Decode_SegmentReferencesAndPages_AreValidated` (`[Theory]`:
unknown, self and forward references, a duplicate number, too many references, retain flags beyond the references, a
reference from a region, and regions or stripes of another page or of the globals),
`Jbig2Codec_Decode_NullArguments_Throw`, `Jbig2Codec_Decode_BadSymbolDictionary_IsRejected` (`[Theory]`: 13 scenarios),
`Jbig2Codec_Decode_TruncatedSymbolDictionaryData_IsRejected` (`[Theory]`), `Jbig2Codec_Decode_BadTextRegion_IsRejected`
(`[Theory]`: 10 scenarios), `Jbig2Codec_Decode_RegionBeforeThePage_IsRejected` (`[Theory]`),
`Jbig2Codec_Decode_BadRefinementRegion_IsRejected` (`[Theory]`: 8 scenarios),
`Jbig2Codec_Decode_SegmentThatMayNotRefer_IsRejected` (`[Theory]`),
`Jbig2Codec_Decode_ReservedFlagsAndOperators_AreRejectedBeforeCharging` (`[Theory]`: nine scenarios),
`Jbig2Codec_Decode_RegionWithValidFlagsOverTheLimit_IsChargedAndRejected`,
`Jbig2Codec_Decode_IntermediateRefinementWithoutReference_IsRejected`,
`Jbig2Codec_Decode_RefinementOfAnImmediateRegion_IsRejected` (`[Theory]`),
`Jbig2Codec_Decode_DictionaryOfAnotherPage_IsRejected` (`[Theory]`),
`Jbig2Codec_Decode_DictionaryReferringToARegion_IsRejected`,
`Jbig2Codec_Decode_RegionFarOutsideThePage_IsClipped`,
`Jbig2Codec_Decode_DamagedKnownAnswerStreams_FailOnlyAsMalformedOrUnsupported`

Cuts a valid stream at every length, sets every byte of three streams (arithmetic, MMR, typical prediction) to 0x00,
0xFF and a seeded random value, and requires the result to be a page or one of the two documented exceptions, with
tight limits so that a mutated size cannot allocate much. The symbol tests change one field of a valid dictionary,
text region or refinement region at a time (a reserved flag, a count, a table selection, a reference, an export count,
an adaptive pixel, a size) and assert the specific message; the last test damages seeded copies of every text vector
(40 each, bytes and cuts, in the stream and in the globals) within tightened limits. The references of every segment
are checked in one place against T.88 sections 7.3.1 and 7.3.2: a dictionary or text region may refer only to
dictionaries and code tables, a refinement region to at most one intermediate region and an intermediate refinement
region to exactly one (the page bitmap is no reference for it), and a dictionary may belong to no page (the globals)
or to the page of the segment that uses it; one test per rule. Reserved region flag bits, generic region flag bits,
the page flag bit 7 and the combination operators 5 to 7 are rejected before the region is charged (shown with a
region-pixel limit the region would exceed, and the same region with valid flags hitting that limit). A development
run of 40000
damaged streams under the default limits (not part of the test run) produced no other exception and no decode over
17 ms.

##### CanvasNet-Codecs-Jbig2Codec-ResourceLimits: Resource Limits

**Tests**: `Jbig2Codec_Decode_Limits_AreEnforced` (`[Theory]`, one limit at a time),
`Jbig2Codec_Decode_PageGrowth_IsBounded`, `Jbig2Codec_Decode_StripeEndBeyondLimit_IsRejected`,
`Jbig2Codec_Decode_PageWithoutRows_IsRejected`, `Jbig2DecoderLimits_InvalidValues_AreRejected`,
`Jbig2Codec_Decode_SymbolLimits_RaiseTheirOwnErrors` (`[Theory]`: eight limits),
`Jbig2Codec_Decode_TooManyRetainedContextSets_IsRejected`, `Jbig2Codec_Decode_InvalidSymbolLimits_AreRejectedUpFront`
(`[Theory]`), `Jbig2Codec_Decode_ManyCodeTables_ReachTheCumulativeBudget`,
`Jbig2Codec_Decode_ManyDictionaries_ReachTheCumulativeSymbolBudget`,
`Jbig2Codec_Decode_RepeatedHuffmanTextRegions_AreChargedTheirTableWork`,
`Jbig2Codec_Decode_LimitErrors_AreDeterministic`

Asserts the limit error message of each limit and that the same stream passes with the default limits. The new limits
(symbols of a dictionary and of a text region, symbol pixels, text instances, symbol height and width, the work total,
code table lines, retained context sets) each fail with their own message before the memory or work they guard is spent;
the same failure gives the same message twice. The cumulative budgets are shown by streams of many small items: code
tables reach the retained line budget (the table that would exceed it fails with that error even when its data is
invalid, so it is charged before it is parsed), dictionaries reach the retained symbol budget, and repeated Huffman text
regions are charged the work of their symbol ID tables, shown by the least work limit that decodes one region and six
(found by bisection, no timing). No test measures time: the work is bounded by the deterministic total of
region and symbol pixels and table entries.
