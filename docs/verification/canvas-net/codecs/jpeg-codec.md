### JpegCodec Unit Verification Design

This document describes the unit-level verification strategy for the `JpegCodec` class.

#### Verification Approach

The `JpegCodec` unit is verified through unit tests that exercise `Load` and `Save` in isolation,
using `MemoryStream` for all in-memory round-trip and malformed-stream checks. Several tests build
raw JPEG-like byte streams by hand, using independent test-only marker, segment, and entropy-data
helpers rather than `JpegCodec`'s own encoder, so malformed-stream rejection paths are exercised
against JPEG marker structure itself rather than only by round-tripping production output. Because
`JpegCodec`'s only documented dependency is `Surface` (a sibling in-house unit, not an external
service), no mocking or stubbing is required.

Unit tests reside in `JpegCodecTests.cs` within the `DemaConsulting.CanvasNet.Tests` project; the tests of the EXIF
orientation reader reside in `JpegCodecExifTests.cs`, and the tests of CMYK, YCCK and RGB-component files (and the
internal raw component decode) in `JpegCodecColorModelTests.cs`, which writes its files with the test-only
`TestSupport\JpegTestEncoder.cs` and reads two real-encoder CMYK fixtures.
Conformance testing against the `JpegFixtures` corpus (five real-world files generated with
ImageMagick from the PngSuite corpus) resides separately in `JpegFixtureTests.cs`
within the same
project (see `JpegFixtures\README.md` for corpus provenance).

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None required; `JpegCodec`'s only dependency is the in-house `Surface` unit
- **Isolation**: Each test method builds its own `Surface` and/or JPEG byte array; no shared state
  between tests

#### Unit-Level Test Scenarios

##### CanvasNet-Codecs-JpegCodec-SaveLoadBaseline420: Baseline 4:2:0 Save Then Load Stays Within Tolerance

**Tests**: `JpegCodec_SaveThenLoad_AlignedCanvas_RoundTripsWithinTolerance`,
`JpegCodec_SaveThenLoad_OddSizedCanvas_RoundTripsWithinTolerance`,
`JpegCodec_SaveThenLoad_QualityEndpoints_Succeed`

Saves synthetic surfaces through the only encoder path (baseline, 3-component YCbCr, 4:2:0),
loads them back, and asserts the decoded dimensions remain correct and the RGB channels stay
within the documented per-channel tolerance, including odd image sizes and the documented quality
endpoints 1 and 100.

##### CanvasNet-Codecs-JpegCodec-LoadBaseline444: Baseline 4:4:4 Fixtures Decode Within Tolerance

**Tests**: `JpegCodec_Load_Fixture_ReturnsCanvasWithExpectedDimensions`,
`JpegCodec_Load_ColorFixture_MatchesSourcePngWithinTolerance`

Loads the baseline 4:4:4 fixture from `JpegFixtures`, asserting the expected dimensions and that
its decoded RGB pixels remain within the documented tolerance of the PngSuite source image.

##### CanvasNet-Codecs-JpegCodec-LoadBaseline422: Baseline 4:2:2 Fixtures Decode Within Tolerance

**Tests**: `JpegCodec_Load_Fixture_ReturnsCanvasWithExpectedDimensions`,
`JpegCodec_Load_ColorFixture_MatchesSourcePngWithinTolerance`

Loads the baseline 4:2:2 fixture from `JpegFixtures`, asserting the expected dimensions and that
its decoded RGB pixels remain within the documented tolerance of the PngSuite source image.

##### CanvasNet-Codecs-JpegCodec-LoadProgressive: Progressive JPEG Fixtures Decode Within Tolerance

**Tests**: `JpegCodec_Load_Fixture_ReturnsCanvasWithExpectedDimensions`,
`JpegCodec_Load_ColorFixture_MatchesSourcePngWithinTolerance`

Loads the progressive 4:2:0 fixture from `JpegFixtures`, asserting the expected dimensions and
that the completed multi-scan decode remains within the documented tolerance of the PngSuite
source image.

##### CanvasNet-Codecs-JpegCodec-LoadGrayscale: Grayscale JPEG Expands to Equal RGB Channels

**Tests**: `JpegCodec_Load_Fixture_ReturnsCanvasWithExpectedDimensions`,
`JpegCodec_Load_GrayscaleFixture_HasEqualRgbChannels`

Loads the grayscale baseline fixture, asserts the expected dimensions, and verifies every decoded
pixel satisfies `R == G == B` with alpha forced to 255.

##### CanvasNet-Codecs-JpegCodec-SaveNullCanvas: Save Rejects a Null Surface

**Test**: `JpegCodec_SaveStream_NullCanvas_ThrowsArgumentNullException`

Calls `Save` with a null `surface` and asserts `ArgumentNullException` is thrown.

##### CanvasNet-Codecs-JpegCodec-SaveNullStream: Save Rejects a Null Stream

**Test**: `JpegCodec_SaveStream_NullStream_ThrowsArgumentNullException`

Calls `Save` with a valid surface and a null stream, and asserts `ArgumentNullException` is thrown.

##### CanvasNet-Codecs-JpegCodec-SaveNullPath: Save Rejects a Null Path

**Test**: `JpegCodec_SavePath_NullPath_ThrowsArgumentNullException`

Calls `Save` with a valid surface and a null path, and asserts `ArgumentNullException` is thrown.

##### CanvasNet-Codecs-JpegCodec-SaveEmptyPath: Save Rejects an Empty Path

**Test**: `JpegCodec_SavePath_EmptyPath_ThrowsArgumentException`

Calls `Save` with a valid surface and an empty path, and asserts `ArgumentException` is thrown.

##### CanvasNet-Codecs-JpegCodec-SaveInvalidQuality: Save Rejects Out-of-Range Quality Values

**Tests**: `JpegCodec_SaveStream_QualityBelowRange_ThrowsArgumentOutOfRangeException`,
`JpegCodec_SaveStream_QualityAboveRange_ThrowsArgumentOutOfRangeException`

Calls `Save` with quality values below 1 and above 100, and asserts
`ArgumentOutOfRangeException` is thrown in both cases.

##### CanvasNet-Codecs-JpegCodec-LoadNullStream: Load Rejects a Null Stream

**Test**: `JpegCodec_LoadStream_NullStream_ThrowsArgumentNullException`

Calls `Load` with a null stream and asserts `ArgumentNullException` is thrown.

##### CanvasNet-Codecs-JpegCodec-LoadNullPath: Load Rejects a Null Path

**Test**: `JpegCodec_LoadPath_NullPath_ThrowsArgumentNullException`

Calls `Load` with a null path and asserts `ArgumentNullException` is thrown.

##### CanvasNet-Codecs-JpegCodec-LoadEmptyPath: Load Rejects an Empty Path

**Test**: `JpegCodec_LoadPath_EmptyPath_ThrowsArgumentException`

Calls `Load` with an empty path and asserts `ArgumentException` is thrown.

##### CanvasNet-Codecs-JpegCodec-RejectMalformedMarker: Load Rejects a Missing SOI Marker

**Test**: `JpegCodec_Load_MissingSoiMarker_ThrowsInvalidDataException`

Builds a byte stream that does not begin with SOI and asserts `Load` throws
`InvalidDataException`.

##### CanvasNet-Codecs-JpegCodec-RejectUnsupportedSof: Load and GetInfo Reject Unsupported SOF Markers Identically

**Tests**: `JpegCodec_Load_UnsupportedSofMarker_ThrowsInvalidDataException` (`[Theory]` over
three unsupported markers), `JpegCodec_UnsupportedSofMarkerFollowedByValidSof0_BothLoadAndGetInfoThrow`
(`[Theory]` over SOF1 and SOF3)

Builds JPEG streams whose frame marker is not SOF0 or SOF2, and asserts `Load` throws
`InvalidDataException` for each unsupported marker. Separately builds a stream containing an
unsupported SOF marker (SOF1 or SOF3) immediately followed by a second, valid SOF0 segment, and
asserts that both `Load` and `GetInfo` throw `InvalidDataException` — the regression scenario for
the historical divergence where `GetInfo`'s marker scan would skip past the unsupported SOF marker
(since it wasn't a recognized SOF0/SOF2) and wrongly succeed against the later valid SOF0, using
the same shared rejection helper `Load` already relied on.

##### CanvasNet-Codecs-JpegCodec-RejectUnsupportedComponentCount: Load Rejects Unsupported Component Counts

**Test**: `JpegCodec_Load_TwoComponents_ThrowsInvalidDataException`

Writes a frame declaring two components (neither grayscale, three-component nor four-component) and
asserts `Load` and `GetInfo` both throw `InvalidDataException`.

##### CanvasNet-Codecs-JpegCodec-LoadCmyk: CMYK and YCCK JPEGs Decode to RGB

**Tests**: `JpegCodec_Load_CmykWithoutAdobeSegment_ConvertsInkAmountsToRgb` (`[Theory]`),
`JpegCodec_Load_AdobeCmyk_UndoesInvertedStorage` (`[Theory]`),
`JpegCodec_Load_Cmyk_MatchesTheSharedCmykToRgbFormula`, `JpegCodec_Load_AdobeYcck_ConvertsToCmykThenToRgb`,
`JpegCodec_Load_AdobeYcckWithSubsampledChroma_Decodes`, `JpegCodec_Load_ProgressiveCmyk_MatchesBaseline`,
`JpegCodec_Load_ProgressiveYcck_Decodes`, `JpegCodec_Load_CmykFixture_ReturnsTheQuadrantColors` (`[Theory]`
over the real-encoder baseline and progressive fixtures), `CmykConversion_ToRgb_FollowsTheNaiveFormula` (`[Theory]`)

Writes flat-block CMYK and YCCK files with the test-only encoder (baseline and progressive, with and
without an Adobe segment, with a 2x2 luma and black and 1x1 chroma layout) and loads two real Pillow
files, then compares the loaded colors with the expected RGB within a tolerance of one (exact for the
CMYK conversion, three or four for YCCK, whose expectation goes through the YCbCr rounding). The shared
formula is checked for the corner colors and for clamping.

##### CanvasNet-Codecs-JpegCodec-LoadRgbComponents: Three Components Stored as RGB Decode Without a YCbCr Transform

**Tests**: `JpegCodec_Load_AdobeTransformZeroThreeComponents_IsRgb`,
`JpegCodec_Load_AdobeTransformOneThreeComponents_IsYCbCr`, `JpegCodec_Load_RgbComponentIdsWithoutAdobeSegment_IsRgb`,
`JpegCodec_Load_ThreeComponentsWithoutMarkerOrRgbIds_IsYCbCr`, `JpegCodec_Load_AdobeYCbCrWithRgbIds_IsYCbCr`,
`JpegCodec_Load_ProgressiveRgbComponents_IsRgb`, `JpegCodec_DecodeComponents_AdobeCmyk_ReturnsStoredSamples`,
`JpegCodec_DecodeComponents_TransformRequestOnFourComponentsWithoutAdobe_AppliesYcck`,
`JpegCodec_DecodeComponents_AdobeSegmentWinsOverTransformRequest`,
`JpegCodec_DecodeComponents_TransformRequestWinsOverRgbIds`,
`JpegCodec_DecodeComponents_TransformZeroOnThreeComponents_ReturnsStoredSamples`,
`JpegCodec_DecodeComponents_Grayscale_OneSamplePerPixel`

Covers the order in which the transform is decided (Adobe segment, then a caller's request, then the
`R`/`G`/`B` identifiers, then the default) and the internal raw decode: samples are returned with the
transform applied but CMYK as stored, four bytes per pixel; a caller's request applies only without an
Adobe segment and beats the identifiers.

##### CanvasNet-Codecs-JpegCodec-GetInfoFourComponent: GetInfo Reports Four-Component JPEGs

**Tests**: `JpegCodec_GetInfo_FourComponents_ReportsFourChannelsAndCanDecode` (`[Theory]` over baseline and
progressive)

Reads the header of CMYK files and asserts the true component count (4), the dimensions, `CanDecode`
and `HasAlpha`.

##### CanvasNet-Codecs-JpegCodec-FourComponentLimits: Four-Component Frames Respect the Size Limits

**Tests**: `JpegCodec_Load_FourComponentsWiderThanMaxDimension_ThrowsBeforeAllocatingPlanes`,
`JpegCodec_DecodeComponents_FourComponentsAtMaxDimensionWidth_SizesSamplesAtFourBytesPerPixel`

Writes a four-component frame one pixel wider than `Surface.MaxDimension` and asserts `Load` and the raw
decode throw `InvalidDataException` while `GetInfo` still reports the declared width; writes one exactly
`Surface.MaxDimension` wide and asserts the raw samples are four bytes per pixel.

##### CanvasNet-Codecs-JpegCodec-AdobeSegmentHandling: Adobe APP14 Segments Are Parsed Strictly Where It Matters

**Tests**: `JpegCodec_Load_AdobeTransformThree_ThrowsInvalidDataException`,
`JpegCodec_GetInfo_AdobeTransformThree_ThrowsInvalidDataException`,
`JpegCodec_GetInfo_TruncatedAndForeignApp14Segments_AreIgnored`,
`JpegCodec_Load_TruncatedApp14Segment_IsIgnored`, `JpegCodec_Load_ForeignApp14Segment_IsIgnored`,
`JpegCodec_Load_TwoAdobeSegments_FirstWins`, `JpegCodec_Load_App14LengthPastEndOfFile_ThrowsInvalidDataException`

Writes APP14 segments with an undefined transform byte (rejected), too short to hold one or with another
identifier (ignored, so the file is plain CMYK), twice (the first wins) and with a length that runs past
the end of the file (rejected).

##### CanvasNet-Codecs-JpegCodec-RejectExceedsMaxDimension: Load Rejects Dimensions Exceeding Surface.MaxDimension

**Tests**: `JpegCodec_Load_WidthExceedsMaxDimension_ThrowsInvalidDataException`,
`JpegCodec_Load_HeightExceedsMaxDimension_ThrowsInvalidDataException`

Builds a SOF0 stream declaring a frame width one greater than `Surface.MaxDimension` (8192), and
separately a frame height one greater, and asserts `Load` throws `InvalidDataException` (not the
`ArgumentOutOfRangeException` that would otherwise escape from `Surface`'s constructor) in both
cases, confirming the dimension check happens immediately after parsing the SOF segment, before
any MCU-grid width/height arithmetic performed while decoding the scan.

##### CanvasNet-Codecs-JpegCodec-RejectMissingSegments: Load Rejects Streams Missing Mandatory Segments

**Tests**: `JpegCodec_Load_MissingSofSegment_ThrowsInvalidDataException`,
`JpegCodec_Load_MissingDhtSegment_ThrowsInvalidDataException`,
`JpegCodec_Load_MissingDqtSegment_ThrowsInvalidDataException`,
`JpegCodec_Load_MissingSosSegment_ThrowsInvalidDataException`

Builds streams missing SOF, DHT, DQT, or SOS in turn, and asserts `Load` throws
`InvalidDataException` for every missing mandatory segment case.

##### CanvasNet-Codecs-JpegCodec-RejectTruncatedStream: Load Rejects Truncated Header or Entropy Data

**Tests**: `JpegCodec_Load_TruncatedHeader_ThrowsInvalidDataException`,
`JpegCodec_Load_TruncatedEntropyData_ThrowsInvalidDataException`,
`JpegCodec_Load_TruncatedSegmentPayload_ThrowsInvalidDataException` (`[Theory]` over 4 truncated
DQT/DHT/SOF0/SOS segment payload cases)

Builds a stream truncated during marker/segment header parsing and separately a stream that ends
before entropy-coded scan data is complete, and asserts `Load` throws `InvalidDataException` for
both cases. Also builds streams whose DQT, DHT, SOF0, or SOS segment declares a length claiming
more payload bytes than are actually present in the stream, and asserts `Load` throws
`InvalidDataException` (rather than an unhandled `IndexOutOfRangeException`) for each truncated
segment payload case.

##### CanvasNet-Codecs-JpegCodec-RestartMarkers: Restart Markers Decode Identically to No Restart Markers

**Test**: `JpegCodec_Load_WithRestartMarkers_DecodesIdenticallyToWithoutRestartMarkers`

Builds two hand-constructed single-component JPEG streams encoding the same two-block image: one
with no DRI segment or restart markers, and one with a DRI segment declaring a restart interval of
one MCU and an RST0 marker inserted between the two entropy-coded blocks. Loads both streams and
asserts they decode to identical dimensions and pixel bytes, proving the DRI/RSTn restart-handling
code path (DC-predictor and end-of-block run reset) produces the same result as the equivalent
stream without restart markers.

##### CanvasNet-Codecs-JpegCodec-FixtureSupported: JpegFixtures Corpus Loads Successfully

**Tests**: `JpegFixtures_SourcePngDimensions_Are32x32`,
`JpegCodec_Load_Fixture_ReturnsCanvasWithExpectedDimensions` (`[Theory]` over 5 fixture files),
`JpegCodec_Load_ColorFixture_MatchesSourcePngWithinTolerance` (`[Theory]` over 4 color fixture
files), `JpegCodec_Load_GrayscaleFixture_HasEqualRgbChannels` (`[Theory]` over 1 grayscale
fixture file)

Confirms the PngSuite source image's actual dimensions programmatically (32x32), then loads every
file in the `JpegFixtures` corpus and asserts each loads successfully with the expected
dimensions; for color fixtures, asserts every decoded pixel matches the PngSuite source within the
fixture's documented tolerance (15 for 4:4:4 and 4:2:2, 30 for baseline/progressive 4:2:0); for
the grayscale fixture, asserts successful load, correct dimensions, and `R == G == B` per pixel.

##### CanvasNet-Codecs-JpegCodec-SimdMatchesScalar: Vectorized YCbCr Conversion Matches Scalar Reference

**Test**: `JpegCodec_ConvertYCbCrRowToRgb_VectorAndScalarRemainder_MatchesScalarReference`

Builds synthetic Y/Cb/Cr rows with both exact-vector and vector-plus-remainder lengths, runs both
the scalar and vectorized conversion paths, and asserts the resulting R/G/B byte rows are
identical.

##### CanvasNet-Codecs-JpegCodec-GetInfo: GetInfo Reports Dimensions/Components Without Entropy-Decoding

**Tests**: `JpegCodec_GetInfo_Grayscale_ReturnsExpectedInfoWithoutSosOrEntropyData`,
`JpegCodec_GetInfo_Color_ReturnsExpectedInfo`, `JpegCodec_GetInfoPath_ReturnsExpectedInfo`,
`JpegCodec_GetInfo_LargeStream_NeverReadsPastProbeLimit`,
`JpegCodec_GetInfo_SofNearStart_DoesNotReadFarBeyondWhatIsNeeded`,
`JpegCodec_GetInfo_NoSofAnywhereEvenBeyondProbeCap_ThrowsInvalidDataException`,
`JpegCodec_GetInfo_SofSegmentExtendsBeyondProbeCap_FailsForFormatReasonNotProbeCap`,
`JpegCodec_GetInfo_LargeLeadingAppSegments_SucceedsAndMatchesLoadResult`,
`JpegCodec_GetInfo_SofShortlyAfterProbeCap_StopsAtSofWithoutDrainingStream`,
`JpegCodec_GetInfo_NoSofEverFound_StopsAtHardLimitWithInvalidDataException`,
`JpegCodec_GetInfoVsLoad_LeadingMetadataExceedsHardLimit_BothThrowConsistently`,
`JpegCodec_GetInfoVsLoad_LeadingSegmentCountExceedsLimit_BothThrowConsistently`,
`JpegCodec_GetInfoVsLoad_SofSegmentStraddlesHardLimit_BothThrowConsistently`,
`JpegCodec_GetInfoVsLoad_SosBeforeSofAtSegmentCountBoundary_BothThrowSosMessageNotSegmentLimit`,
`JpegCodec_GetInfo_ManyMinimalSegmentsNoSof_StopsAtSegmentCountLimitBeforeByteLimit`,
`JpegCodec_GetInfo_SofAsSegmentImmediatelyAfterSegmentCountLimit_StillSucceeds`,
`JpegCodec_GetInfo_OversizedDimensions_NotRejected_ButLoadThrows`,
`JpegCodec_GetInfo_ZeroLengthSegment_TerminatesPromptlyWithInvalidDataException`,
`CanvasNet_SystemIntegration_JpegGetInfoWithLargeLeadingSegments_ReturnsExpectedInfo`

Builds a hand-crafted stream containing only SOI/DQT/DHT/SOF0 for a 1-component grayscale frame
(deliberately omitting SOS and all entropy-coded data), calls `GetInfo`, and asserts the returned
`ImageInfo` reports the correct width/height, `Channels == 1`, and `HasAlpha == false`; repeats for
a 3-component color frame. Confirms the file-path overload returns the same result as the stream
overload via a temporary file. Proves `GetInfo` never reads past `MaxProbeHeaderBytes`
(1 MiB) on its fast incremental path by building a stream several megabytes long with the SOF marker near the
start and asserting `stream.Position` after `GetInfo` returns is at most 1,048,576 even though
`stream.Length` is much larger. Proves `GetInfo` parses incrementally rather than upfront-buffering
the full 1 MiB budget: using a bounded-read test stream (`BoundedReadStream`) that fails the test if
more bytes are requested than a small margin beyond what the leading SOI/DQT/DHT/SOF0 segments
actually require, asserts `GetInfo` still succeeds and never triggers that bound. Proves that an
input with no SOF marker anywhere - even far beyond the soft cap - still terminates and throws
`InvalidDataException` (rather than looping or reading forever) once the stream genuinely ends:
builds several megabytes of filler bytes containing no SOF marker at all and asserts `GetInfo`
throws `InvalidDataException` with a message mentioning the SOF0/SOF2 marker never being found.
Proves the soft cap does not itself cause a spurious failure once an SOF0/SOF2 marker's declared
segment extends past where the cap would previously have stopped reading: pads a stream with
filler APPn segments up to just under the cap, appends an SOF0 marker whose payload happens to be
malformed in a way `Load` would also reject (sample precision 0), and asserts `GetInfo` throws
`InvalidDataException` whose message reports that genuine format problem (mentioning "sample
precision") rather than any wording referencing a probe limit - proving that continuing to scan
past the cap transparently supplies the extra bytes needed to reach and parse the SOF segment, so
the resulting failure is attributable only to the segment's own invalid content, not to the soft
cap. Proves that continuing to scan past the soft cap succeeds end-to-end for a well-formed file
whose leading segments exceed the cap: builds over 1 MiB of leading APP0 filler segments followed
by a genuinely valid, decodable minimal single-component JPEG, and asserts `GetInfo` succeeds and
reports the same `Width`/`Height` that `Load` on the identical bytes decodes - proving a large
leading run of filler no longer causes `GetInfo` to throw for an input `Load` would successfully
decode, upholding the cross-codec invariant documented on `ImageInfo`. Proves that once past the
soft cap, `GetInfo` still stops reading the instant the SOF0/SOF2 marker is found rather than
draining the stream to end-of-stream: builds a stream whose leading APP0 filler segments cross the
soft cap immediately followed by a normal SOF0 segment, then an unbounded, never-ending "entropy"
tail (`InfiniteTailStream`, wrapped in a `BoundedReadStream` so any attempt to read into that tail
fails fast rather than hanging the test), and asserts `GetInfo` still returns the correct
dimensions without the bound ever being tripped - this test fails against the previous
implementation, which drained the tail (and would hang against a genuinely unbounded stream) even
after the SOF marker had already been found. Proves that scanning past the soft cap is itself
bounded by a much larger, separate hard limit rather than being able to continue indefinitely:
builds well-formed, non-SOF APP0 filler segments comfortably exceeding that hard limit (with
margin), followed by an unbounded, never-ending zero-byte tail (`InfiniteTailStream`) that a
correct implementation must never reach, wrapped in a `BoundedReadStream` configured to throw a
distinct `InvalidOperationException` the instant more than the hard limit (plus a small slack) is
read - so the test fails loudly rather than hanging if the hard-limit protection were ever removed
again - and asserts `GetInfo` instead throws `InvalidDataException` referencing the hard limit.
Proves `Load` and `GetInfo` throw `InvalidDataException` consistently — true parity, not a
documented exception — once a JPEG's leading marker-segment data exceeds
`MaxProbeHeaderBytesHardLimit` before a SOF0/SOF2 marker is ever seen: builds well-formed,
non-SOF APP0 filler segments comfortably exceeding that hard limit before a valid SOF0/SOS/entropy
tail, and asserts both `Load` and `GetInfo` on the exact same bytes throw `InvalidDataException`
referencing the hard limit, rather than `Load` accepting the file while only `GetInfo` rejects it.
Proves the same true-parity behavior for the independent segment-count ceiling: builds many more
than `MaxProbeSegmentCount`'s worth of well-formed, minimal (4-byte) non-SOF APP0 filler segments —
totaling well under `MaxProbeHeaderBytesHardLimit`, so only the segment-count ceiling can be what
trips — followed by a valid SOF0/SOS/entropy tail, and asserts both `Load` and `GetInfo` on the
exact same bytes throw `InvalidDataException` referencing the segment limit, proving `Load`'s own
pre-SOF segment walk enforces the same segment-count ceiling `GetInfo` enforces. Proves the
byte-based hard ceiling applies unconditionally to every byte read, including the SOF0/SOF2
segment's own bytes, not merely the leading filler that precedes it: builds leading filler so the
cumulative byte count immediately before the SOF0 segment starts is just a few bytes under
`MaxProbeHeaderBytesHardLimit`, so consuming the SOF0 segment's own bytes is what pushes the
cumulative count past the ceiling, and asserts both `Load` and `GetInfo` on the exact same bytes
still throw `InvalidDataException` referencing the hard limit - guarding against a regression where
the check is gated on "has SOF0/SOF2 been found yet" using the state *after* processing the current
segment, which would wrongly skip the check specifically for the one segment whose own bytes cross
the ceiling. Proves that scanning past the soft cap is additionally bounded by a second, independent
segment-count ceiling that catches an attack shape the byte-based hard limit alone would take
millions of iterations to reach: builds many more than the segment-count limit's worth of
well-formed, minimal (4-byte) non-SOF APP0 filler segments - totaling only a few kilobytes,
nowhere near either byte-based cap - followed by an unbounded, never-ending zero-byte tail
(`InfiniteTailStream`), wrapped in a `BoundedReadStream` configured with a small, generous budget
(comfortably covering both the known prefix and the probe buffer's eager internal chunk reads,
while remaining a tiny fraction of the byte-based soft cap and hard limit), and asserts `GetInfo`
throws `InvalidDataException` referencing the segment limit well within that budget - proving the
segment-count cap, not the byte-based cap, is what catches this attack shape. Proves the
segment-count cap never rejects a well-formed file merely because its terminating SOF0/SOF2 marker
happens to land exactly on what would otherwise be the limit-exceeding segment: builds exactly the
segment-count limit's worth of non-SOF marker segments (minimal APP0 filler plus the DQT/DHT
segments `Load` itself needs) followed immediately by a normal SOF0 segment and SOS/entropy data,
and asserts `GetInfo` still succeeds and matches `Load`'s own decoded dimensions on the identical
bytes exactly - proving the segment-count check is applied only to non-terminating segments, never
to the SOF0/SOF2 marker itself. Proves the segment-count check also excludes an SOS-before-SOF
marker, not just the terminating SOF0/SOF2 marker, mirroring exactly which marker kinds
`ProbeDimensions`' segment-count check counts: builds exactly `MaxProbeSegmentCount` minimal
(4-byte) APP0 filler segments - which, if the following SOS marker were also counted, would push
that next segment past the ceiling - followed by an SOS marker with no SOF marker ever having
appeared, and asserts both `Load` and `GetInfo`, on the exact same bytes, throw
`InvalidDataException` referencing the SOS-before-SOF condition rather than the segment-count
limit message - guarding against a narrower regression where an SOS-before-SOF marker landing
exactly on the boundary segment would make `Load` throw the generic segment-count message while
`GetInfo` throws its own, more specific message for the same bytes. Proves `GetInfo`
does not enforce `Surface.MaxDimension` by building an SOF0 segment
declaring a width one greater than `Surface.MaxDimension`, asserting `GetInfo` returns that raw
oversized width without throwing, and then asserting `Load` on the exact same bytes still throws
`InvalidDataException`. Proves the previously-suspected zero-length-segment infinite loop is (and
remains) a false positive: builds a stream containing a marker segment that declares a length of
zero, calls `GetInfo` directly and synchronously, and asserts it throws `InvalidDataException`.
No timing measurement is used (consistent with this project's no-timing-based-tests policy);
termination is guaranteed structurally because the read position strictly advances on every
iteration, locking in that `GetInfo` already terminates promptly rather than looping forever
re-reading the same zero-length segment. The system-level test additionally exercises scanning
past the soft cap end-to-end through the public `JpegCodec.GetInfo` entry point against a
manually constructed, padded JPEG byte stream, per `docs/verification/canvas-net.md`'s
system-level evidence contract.

##### CanvasNet-Codecs-JpegCodec-GetInfoValidation: GetInfo Rejects Invalid Arguments and Malformed Headers

**Tests**: `JpegCodec_GetInfoStream_NullStream_ThrowsArgumentNullException`,
`JpegCodec_GetInfoPath_NullPath_ThrowsArgumentNullException`,
`JpegCodec_GetInfoPath_EmptyPath_ThrowsArgumentException`,
`JpegCodec_GetInfo_MissingSoiMarker_ThrowsInvalidDataException`,
`JpegCodec_GetInfo_TruncatedBeforeSofFound_ThrowsInvalidDataException`,
`JpegCodec_GetInfo_SosBeforeSof_ThrowsInvalidDataException`

Calls `GetInfo(Stream)` with a null stream, `GetInfo(string)` with a null path and separately an
empty path, and `GetInfo(Stream)` with a stream missing the SOI marker, a stream that ends before
any SOF0/SOF2 marker is found, and a stream presenting an SOS marker before any SOF marker,
asserting `ArgumentNullException`, `ArgumentNullException`, `ArgumentException`, and
`InvalidDataException` (three times) respectively — the same exception contract as the
corresponding `Load` scenarios, plus JPEG-specific malformed-ordering cases `Load` also rejects.

##### CanvasNet-Codecs-JpegCodec-ReadExifOrientation: ReadExifOrientation Reads the Orientation Safely

**Tests**: `JpegCodec_ReadExifOrientation_ExifSegment_ReturnsOrientation`,
`JpegCodec_ReadExifOrientation_NoExifSegment_ReturnsNull`, `JpegCodec_ReadExifOrientation_NotJpeg_ReturnsNull`,
`JpegCodec_ReadExifOrientation_ValueOutOfRange_ReturnsNull`,
`JpegCodec_ReadExifOrientation_TruncatedAtEveryLength_NeverThrows`,
`JpegCodec_ReadExifOrientation_AfterOtherSegmentsInForwardOnlyStream_ReturnsOrientation`,
`JpegCodec_ReadExifOrientation_Path_ReadsFile`,
`JpegCodec_ReadExifOrientation_EndlessFillBytes_ReturnsNullWithinBudget`,
`JpegCodec_ReadExifOrientation_NullArgument_ThrowsArgumentNullException` (in `JpegCodecExifTests.cs`)

A JPEG written by the codec (which writes no EXIF) has an EXIF segment injected right after its start-of-image marker by
a test-only helper that writes the TIFF structure by hand, in either byte order. All eight orientations are read in both
byte orders; a JPEG without the segment, garbage, and an empty stream give `null`; the values 0, 9, and 255 give `null`;
every prefix of the first 40 bytes is read without an exception and the whole segment is found; the segment is found
after an APP0 and a non-EXIF APP1 segment in a stream that cannot seek; the path overload reads a file and propagates
the `FileNotFoundException` of a missing one; a forward-only stream of a start-of-image marker followed by endless 0xFF
fill bytes (generated without allocating) gives `null` after reading no more than the 1 MiB budget; a null stream and a
null path throw `ArgumentNullException`.

#### Acceptance Criteria

A unit test run passes when all test methods above pass without error or unexpected exception; any
unexpected exception type or wrong return/value relationship constitutes a failure. Across
`JpegCodecTests.cs`, `JpegFixtureTests.cs`, and `JpegCodecExifTests.cs`, this totals 64 test methods (51 in
`JpegCodecTests.cs`, 4 in `JpegFixtureTests.cs`, and 9 in `JpegCodecExifTests.cs`); several of these are `[Theory]`
methods that
additionally expand to multiple executed xUnit test cases, plus the system-level integration
scenarios documented in `docs/verification/canvas-net.md`.
