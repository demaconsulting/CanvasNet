### JpegCodec

![Codecs Structure](CodecsView.svg)

The `JpegCodec` class is a software unit of CanvasNet's `Codecs` subsystem, and depends on `Surface` exactly as
`BmpCodec`, `PngCodec`, and `TiffCodec` do. It provides hand-rolled loading and saving of a
common real-world subset of JPEG (ITU-T T.81 / ISO/IEC 10918-1) files to and from `Surface` pixel
buffers.

#### Purpose

`JpegCodec` lets callers persist a `Surface` as a JPEG file (or stream) and load a JPEG file (or
stream) back into a `Surface`. It is implemented entirely against the .NET base class library, with
no third-party JPEG or imaging library dependency. `Load` supports baseline sequential DCT (SOF0)
and progressive DCT (SOF2) frames, 1-component grayscale, 3-component YCbCr (or RGB) and
4-component CMYK/YCCK images, arbitrary
1x1 or 2x2 sampling factors per component (covering 4:4:4, 4:2:2, and 4:2:0 chroma
subsampling), restart markers, and both 8-bit and 16-bit quantization tables. `Save` writes a
baseline-only, 3-component YCbCr, 4:2:0 chroma-subsampled JPEG using the standard ITU-T Annex K
example quantization and Huffman tables scaled by a caller-supplied quality value. 12-bit samples,
arithmetic coding, hierarchical and lossless frames, and any SOF marker other than SOF0/SOF2 are
explicitly out of scope and are rejected with `System.IO.InvalidDataException` rather than silently
producing incorrect pixels.

`JpegCodec` is a `static` class: JPEG encoding and decoding carry no instance state, so a static
utility shape was chosen over an object with nothing to construct or configure, matching
`BmpCodec`, `PngCodec`, and `TiffCodec`.

#### Data Model

##### JPEG marker/segment stream

| Marker | Name | Written by `Save` | Consumed by `Load` | Notes |
| ------ | ---- | ----------------- | ------------------ | ----- |
| `0xFFD8` | SOI | Yes | Yes | Required start-of-image marker. |
| `0xFFDB` | DQT | Yes | Yes | One or more quantization tables, 8-bit or 16-bit on load. |
| `0xFFC0` | SOF0 | Yes | Yes | Baseline sequential frame header. |
| `0xFFC2` | SOF2 | No | Yes | Progressive frame header. |
| `0xFFC4` | DHT | Yes | Yes | Huffman tables embedded in the file. |
| `0xFFDD` | DRI | No | Yes | Restart interval for restart-marked files. |
| `0xFFEE` | APP14 (Adobe) | No | Yes | Color transform byte (0 none, 1 YCbCr, 2 YCCK); see Color models. |
| `0xFFDA` | SOS | Yes | Yes | Scan header; progressive files may have multiple scans. |
| `0xFFD0`-`0xFFD7` | RST0-RST7 | No | Yes | Restart markers inside entropy-coded data. |
| `0xFFD9` | EOI | Yes | Yes | Required end-of-image marker. |

Other APPn/COM and unknown length-prefixed segments are skipped on load. `Save` intentionally does
not emit an APP0/JFIF segment because the codec's decoder does not depend on it and the ITU-T T.81
base JPEG syntax does not require it.

##### SOF and SOS payload fields

| Segment | Field | Description |
| ------- | ----- | ----------- |
| SOF0 / SOF2 | Precision | Must be 8 on load; `Save` always writes 8-bit samples. |
| SOF0 / SOF2 | Height / Width | Pixel dimensions of the decoded image. |
| SOF0 / SOF2 | Component count | `Load` accepts 1 (grayscale), 3 (YCbCr or RGB) or 4 (CMYK or YCCK) components. |
| SOF0 / SOF2 | Component identifiers | Distinguish RGB (`R`, `G`, `B`) from YCbCr when there is no Adobe segment. |
| SOF0 / SOF2 | Sampling factors | Per-component horizontal/vertical sampling, restricted to 1 or 2. |
| SOF0 / SOF2 | Quantization selector | Index of the DQT table used by that component. |
| SOS | Component selectors | Associates each scan component with DC and AC Huffman tables. |
| SOS | `Ss`, `Se`, `Ah`, `Al` | Progressive-only scan controls; baseline files use `0, 63, 0, 0`. |

The scan controls of a progressive scan must satisfy ITU-T T.81 section G.1.1.1.1, as in libjpeg: `Ss <= Se <= 63`, a DC
scan (`Ss = 0`) has `Se = 0`, an AC scan has one component, a refinement scan has `Al = Ah - 1`, and `Ah <= 13` and
`Al <= 13`. A scan that violates them, or names no component, is rejected with `InvalidDataException` before any
coefficient is decoded.

For decoding, the component sampling factors determine each component's MCU-grid block dimensions,
chroma upsampling ratio, and plane size before conversion back to RGB.

##### Color models

The component planes are interpreted by the color transform, which is decided in this order:

1. the first valid Adobe APP14 segment's transform byte (`0` none, `1` YCbCr, `2` YCCK), where "valid"
   means the `Adobe` identifier and at least 14 bytes of segment (a shorter or foreign APP14 segment is
   skipped like any other); a transform byte above 2, or a segment length that runs past the end of the
   file, is rejected with `InvalidDataException`; it always decides when present. `GetInfo` applies the same
   check (through the shared `ParseAdobeTransform`) to the APP14 segments that precede the frame header, so it
   throws for a transform byte above 2 instead of reporting a file that `Load` rejects as decodable;
2. otherwise a caller's request (`DecodeComponents`' `colorTransform`: `0` none, anything else the
   transform), which the PDF project passes from `/DecodeParms /ColorTransform` and so applies only to a
   JPEG without an Adobe segment;
3. otherwise three components are YCbCr unless their identifiers are `R`, `G`, `B` (the libjpeg
   heuristic for RGB written without a marker), and four components are plain CMYK.

| Components | Transform | Meaning |
| ---------- | --------- | ------- |
| 1 | n/a | Grayscale, expanded to R = G = B. |
| 3 | on | YCbCr to RGB (ITU-R BT.601). |
| 3 | off | The components are RGB. |
| 4 | on | YCCK: YCbCr to RGB on the first three components, then inverted to CMY; K unchanged. |
| 4 | off | The components are CMYK. |

Adobe-written four-component data (an APP14 segment is present) is stored inverted (`255` is no ink,
Photoshop's convention), so `Load` inverts all four values after the YCCK conversion; four components
without an APP14 segment are ink amounts as they are. CMYK is converted to RGB by the internal
`CmykConversion.ToRgb` (`Codecs/CmykConversion.cs`): `R = 255 * (1 - C) * (1 - K)` (and the same for
`G`/`B` from `M`/`Y`), the naive, uncalibrated formula that is the one CMYK conversion in CanvasNet:
`Jpeg2000Codec` and the PDF project (for `DeviceCMYK` colors and images) call the same method, so a CMYK
JPEG, a CMYK JPEG 2000 image and a PDF `DeviceCMYK` color agree. `Load` applies it through a 64 KiB table
(red, green and blue each depend on one ink and the black alone), which gives exactly the formula's results.

`CmykConversion` has a floating-point overload (fractions of ink, clamped to `[0, 1]`) and an integer
overload for 8-bit ink amounts that gives identical bytes (the product `(255 - C) * (255 - K) / 255` never
falls exactly halfway between two integers, so rounding half up equals the floating-point rounding).
TIFF CMYK is not decoded (`TiffCodec` rejects photometric interpretation 5), and no other package
converts device CMYK, so there is no other conversion to unify.

##### Raw component decode (internal)

`JpegCodec.DecodeComponents(byte[] file, int? colorTransform, bool enforceMaxDimension = true)` is internal (visible to
the `DemaConsulting.CanvasNet.Pdf` friend assembly) and shares all the parsing and entropy decoding with `Load`. It
returns a `JpegComponentImage`: the width, height, component count, the full-resolution interleaved samples
(`width * height * components` bytes, so four bytes per pixel for CMYK) with the color transform applied, and whether an
Adobe segment was present and whether a transform was applied. CMYK samples are returned as stored (not un-inverted): a
PDF image undoes Adobe's inversion with its `/Decode` array and chooses the final conversion by its color space. A
caller that holds the samples itself, not in a surface, and bounds the frame size by its own pixel limit (the PDF image
decoder, for a single image larger than a surface) passes `enforceMaxDimension: false`: the frame is then not limited
per side by `Surface.MaxDimension`, only by the memory its blocks and samples need (a sample count beyond an array
overflows the checked product and fails).

##### Huffman table construction

Each DHT segment supplies 16 code-length counts followed by a flat symbol list. `JpegCodec` builds
canonical Huffman tables from that data using the `minCode`/`maxCode`/`valPtr` structure described
in ITU-T T.81 Annex F; every scan then decodes coefficients strictly from the file's own embedded
DC/AC tables. No implicit “standard” table is assumed to exist in the input stream.

`Save` uses the ITU-T Annex K default luminance/chrominance DC and AC Huffman tables. Those tables
are serialized into the output DHT segments and then reused by the encoder's entropy writer.

##### Quantization tables and zigzag order

JPEG coefficients are stored in zigzag order rather than natural 8x8 row-major order. `JpegCodec`
maintains the standard 64-entry zigzag mapping (ITU-T T.81 Figure A.6) so that:

- `Load` dequantizes each coefficient from zigzag order back into its natural 8x8 position before
  applying the separable inverse DCT.
- `Save` performs the forward DCT in natural order, quantizes with scaled luminance or chrominance
  tables, then reorders coefficients into zigzag order before Huffman encoding.

The encoder starts from the ITU-T Annex K example luminance and chrominance quantization tables,
then applies the usual libjpeg-style quality scaling formula for caller-supplied qualities 1-100.

#### Key Methods

##### Load(Stream stream)

Reads a JPEG image from an open stream by buffering the remaining bytes into memory, validating the
SOI marker, parsing DQT/DHT/DRI/SOF/SOS segments, and decoding one or more baseline or progressive
scans into coefficient blocks. Immediately after parsing the SOF segment, and before any MCU-grid
width/height arithmetic used to size the coefficient buffers, validates that the frame's width and
height are positive and do not exceed `Surface.MaxDimension` (8192). After entropy decoding, it
dequantizes, performs a separable float IDCT, upsamples chroma as required by the frame's sampling
factors, applies the color transform (YCbCr to RGB, or none for RGB components; YCCK to CMYK for four
components), converts CMYK to RGB, and writes fully opaque pixels into a new `Surface` (see Color models).

**Architectural decision:** `Load` supports both baseline (SOF0) and progressive (SOF2) JPEG, and
builds every Huffman and quantization table from the file's own DHT/DQT segments rather than
assuming any implicit standard tables are present.

**Throws:**

- `ArgumentNullException` — `stream` is null
- `InvalidDataException` — the stream does not begin with SOI; an unsupported SOF marker,
  arithmetic-coded variant, or unsupported component count is encountered; a frame width or height
  that is non-positive or exceeds `Surface.MaxDimension`; a referenced DHT/DQT table is missing; a
  mandatory SOF/DHT/DQT/SOS segment is missing; the marker/segment structure is malformed; the
  stream ends before all header or entropy-coded data has been read; or the pre-SOF marker-segment
  walk exceeds `MaxProbeHeaderBytesHardLimit` (16 MiB) or `MaxProbeSegmentCount` (512 segments)
  without a SOF0/SOF2 marker ever being found — the same two ceilings `GetInfo` enforces, described
  further below

##### Load(string path)

Opens `path` as a read-only `FileStream` and delegates to `Load(Stream)`.

**Architectural decision:** the path overload is a thin convenience wrapper over `Load(Stream)`, so
all JPEG parsing, progressive/baseline handling, and malformed-data rejection remain in one decode
path.

**Throws:**

- `ArgumentNullException` — `path` is null
- `ArgumentException` — `path` is an empty string
- `InvalidDataException` — see `Load(Stream)`
- Underlying file-system exceptions (`FileNotFoundException`, `DirectoryNotFoundException`,
  `UnauthorizedAccessException`, `IOException`) propagate uncaught

##### Save(Surface surface, Stream stream, int quality = 90)

Writes `surface` to `stream` as a baseline (SOF0), 3-component YCbCr, 4:2:0 chroma-subsampled JPEG
with the requested quality. The encoder converts RGB to YCbCr, pads partial MCUs by edge
replication, downsamples chroma by 2x2 box filtering, performs a separable float FDCT, quantizes
with quality-scaled Annex K tables, Huffman-encodes the zigzag-ordered coefficients, and writes
the required SOI/DQT/SOF0/DHT/SOS/EOI segments.

**Architectural decision:** because JPEG is a lossy format, round-trip verification for `Save`
compares decoded pixels to the source within a tolerance rather than exact equality.

**Architectural decision:** `Save` always writes 3-component YCbCr with 4:2:0 chroma subsampling,
using the standard Annex K default Huffman tables and Annex K example quantization tables scaled
by the libjpeg-style quality formula; it never writes progressive scans or APP0/JFIF metadata.

**Throws:**

- `ArgumentNullException` — `surface` or `stream` is null
- `ArgumentOutOfRangeException` — `quality` is less than 1 or greater than 100

##### Save(Surface surface, string path, int quality = 90)

Creates or overwrites `path` as a `FileStream` and delegates to `Save(Surface, Stream, int)`.

**Architectural decision:** the path overload deliberately shares the exact same encoder as the
stream overload, so quality scaling, 4:2:0 baseline output, and all argument validation behavior
stay synchronized across both public entry points.

**Throws:**

- `ArgumentNullException` — `surface` or `path` is null
- `ArgumentException` — `path` is an empty string
- `ArgumentOutOfRangeException` — see `Save(Surface, Stream, int)`
- Underlying file-system exceptions (`UnauthorizedAccessException`, `DirectoryNotFoundException`,
  `IOException`) propagate uncaught

##### GetInfo(Stream stream)

Reports a JPEG's width, height, and component count without ever entropy-decoding scan data (and
therefore without requiring an SOS segment, restart markers, or any entropy-coded bytes to be
present at all). `Decoder.ProbeDimensions(Stream)` scans the stream incrementally: validating the
SOI marker, then repeatedly reading a marker and, for any marker other than a supported SOF
(SOF0/SOF2), an unsupported SOF/frame marker (see below), or SOS, skipping over its
length-prefixed segment (reusing the same `SkipLengthPrefixedSegment` helper `Load`'s own marker
loop uses) without inspecting its payload, until a supported SOF is found and fully parsed
(reusing `Load`'s own `ReadSof` helper with `enforceMaxDimension: false`) or the scan's outer
safety cap is reached. Because scanning stops the instant a supported SOF has been fully parsed —
before ever reaching an SOS marker or any entropy-coded byte — a stream containing only
SOI/DQT/DHT/SOF and nothing else is a fully valid input to `GetInfo`. `Channels` is the SOF
frame's component count (1 for grayscale, 3 for YCbCr or RGB, 4 for CMYK or YCCK); `CanDecode` stays
`true` for all of them; `HasAlpha` is always `false`, since JPEG
has no alpha channel.

**Architectural decision (unsupported SOF/frame markers rejected identically to `Load`):**
`ProcessSegment` (used by `Load`/`Decode`) and `ProbeDimensions` (used by `GetInfo`) both call a
single shared `ThrowUnsupportedSofOrFrameMarker` helper whenever an SOF variant other than
SOF0/SOF2, or an arithmetic-coded/JPG-extension marker, is encountered. Previously,
`ProbeDimensions` treated every marker it did not specifically recognize (including these
unsupported SOF/frame markers) as a generic, harmless segment to skip over - so a file with, say,
an SOF1 marker followed by a valid SOF0 marker would be rejected by `Load` but wrongly *accepted*
by `GetInfo`, which would report the dimensions from the later, valid SOF0. Sharing one rejection
helper between both call sites makes this divergence structurally impossible rather than merely
untested.

**Architectural decision (incremental scanning, not full-budget up-front buffering, with a soft
rather than hard cap):**
`GetInfo` used to unconditionally read a full `MaxProbeHeaderBytes` (1 MiB) buffer from the stream
before scanning a single marker, so even a file whose SOF appears in its first few dozen bytes
still forced up to 1 MiB of stream reads. `ProbeDimensions` now reads from the stream
incrementally, in small growing chunks, via an internal `IncrementalProbeBuffer` helper, and stops
issuing further reads the moment the target SOF segment has been fully materialized - only a file
with no SOF anywhere near the start (or leading filler segments before the SOF) causes it to
approach `MaxProbeHeaderBytes` (internal, not private, so the test project can reference it
directly).

Unlike `BmpCodec`/`PngCodec` (whose headers have a small, fixed maximum size) and unlike
`TiffCodec` (which can seek directly to its IFD), a JPEG's SOF marker can in principle be preceded
by an unbounded run of APPn/COM segments (each up to 65,533 bytes). `MaxProbeHeaderBytes` was
previously treated as a hard outer cap: reaching it caused `GetInfo` to throw, even for a
perfectly well-formed JPEG that `Load` would decode successfully without any size limit of its
own — violating the cross-codec invariant documented on `ImageInfo` ("GetInfo never throws for an
input that Load would successfully decode"). `MaxProbeHeaderBytes` is now instead a *soft* cap on
`IncrementalProbeBuffer`'s fast chunked-read growth strategy only: once satisfying the next
requested length would exceed it, `TryEnsureLength` keeps reading past the cap in larger chunks
(for efficiency) but strictly bounded to exactly the requested length - never further - so
`ProbeDimensions`'s segment-by-segment scanning loop continues past the cap exactly as it does
below it, one marker segment at a time, and stops issuing further reads the instant a SOF0/SOF2
marker is found. This never bulk-reads or drains the remainder of the stream merely because the
cap was crossed, so `GetInfo` never reads entropy-coded scan data.

**Architectural decision (a separate hard limit bounds the post-soft-cap fallback scan):**
Continuing to scan past `MaxProbeHeaderBytes` with no upper bound at all (other than genuine
end-of-stream) reintroduces a denial-of-service vector: a malformed, adversarial, or
effectively-infinite stream that never presents a SOF0/SOF2 marker would let
`IncrementalProbeBuffer` grow its buffer and read from the stream without bound. `MaxProbeHeaderBytesHardLimit`
(16 MiB, 16x `MaxProbeHeaderBytes`, internal like `MaxProbeHeaderBytes` so the test project can
reference it directly) is a genuine, non-negotiable ceiling on the *total* amount of leading
marker-segment data `IncrementalProbeBuffer.TryEnsureLength` will ever request from the stream:
a request for more than that many total bytes is refused outright (`HardLimitExceeded`) without
attempting to read it, rather than being satisfied. Once that ceiling is reached without a SOF0/SOF2
marker ever being found, `ProbeDimensions` throws `InvalidDataException` — "JPEG SOF0/SOF2 marker
not found within the 16777216-byte header probe hard limit." — rather than continuing to read or
buffer data indefinitely. Sized generously (16x the soft cap) so that the real-world files with
unusually large leading ICC/XMP metadata that motivated the soft-cap-continuation behavior above
still probe successfully, this hard limit means `GetInfo` now throws `InvalidDataException` in
exactly two cases: the stream genuinely ends before a supported SOF marker is found (same message
as before), or the hard limit is reached first for a stream that never yields one.

**Architectural decision (a second, independent hard limit bounds the number of segments
scanned):** The byte-based `MaxProbeHeaderBytesHardLimit` bounds the total *data volume*
`ProbeDimensions` can read past the soft cap, but does not, by itself, cheaply bound the number of
loop iterations: a JPEG marker segment can be as small as 4 bytes (a 2-byte marker code plus a
2-byte length field), so a malformed or adversarial stream composed entirely of minimal-size
segments could still force on the order of `MaxProbeHeaderBytesHardLimit / 4` (roughly four
million) scan iterations before the byte ceiling is ever reached. `MaxProbeSegmentCount` (512,
internal like the other probe constants so the test project can reference it directly) closes
this gap as a second, independent defense-in-depth ceiling: `ProbeDimensions` counts each
non-terminating marker segment it scans past (stray restart markers and the general
APPn/COM/DQT/DHT/etc. fallback path), and once more than `MaxProbeSegmentCount` such segments have
been scanned without a SOF0/SOF2 marker ever being found, throws `InvalidDataException` —
"JPEG SOF0/SOF2 marker not found within the 512-segment header probe limit." — rather than
scanning further. Whichever of the two independent ceilings (this one, or
`MaxProbeHeaderBytesHardLimit`) is reached first triggers the throw. Critically, the segment-count
check is applied only to segments the scan continues *past* — never to the terminating SOF0/SOF2
marker segment itself — so a well-formed file whose SOF marker happens to land exactly on what
would otherwise be the `MaxProbeSegmentCount + 1`-th segment still probes successfully, preserving
the same "`GetInfo` never throws for an input `Load` would successfully decode" invariant that
motivates the soft cap's continuation behavior. Sized at 512, comfortably above both the ~20-30
segments realistic files with rich EXIF/ICC/XMP/APP14/COM metadata might need, and the roughly 260
maximal-length segments it takes to reach `MaxProbeHeaderBytesHardLimit`, the two ceilings remain
genuinely independent rather than one silently overriding the other.

**Architectural decision (`Load` shares the same two hard ceilings as `GetInfo`, achieving true
parity rather than a documented exception):** `Load`'s own pre-SOF marker-segment walk (in
`Decoder.Decode`) enforces the identical `MaxProbeHeaderBytesHardLimit` (16 MiB) and
`MaxProbeSegmentCount` (512 segments) ceilings that `GetInfo`'s `ProbeDimensions` enforces,
throwing the same `InvalidDataException` (via the same `BuildHardLimitException`/
`BuildSegmentCountLimitException` helpers, so the message text is identical regardless of which
public entry point triggers it) once either ceiling is reached without a SOF0/SOF2 marker ever
being found. An earlier round of this work considered instead documenting the divergence as a
deliberate, narrow, accepted exception to the "`GetInfo` never throws for an input `Load` would
successfully decode" invariant on `ImageInfo` — reasoning that a matching cap on `Load`'s own
segment walk would re-open a separate, previously deferred concern about `Load`'s overall
unbounded-size `ReadAllBytes` read. On further review, sharing the same two ceilings between
`Load` and `GetInfo` was chosen instead: it resolves the parity concern without any exception
language, without touching `Load`'s separate (and still out-of-scope) overall file-size behavior,
and without weakening either ceiling's DoS-prevention rationale — both ceilings remain sized
generously enough (16 MiB of legitimate leading metadata, or 512 legitimate leading segments) that
no realistic real-world JPEG is ever affected by either; only a pathological, adversarial, or
effectively-infinite input triggers either throw, and it now does so identically for `Load` and
`GetInfo`. See `JpegCodec_GetInfoVsLoad_LeadingMetadataExceedsHardLimit_BothThrowConsistently` and
`JpegCodec_GetInfoVsLoad_LeadingSegmentCountExceedsLimit_BothThrowConsistently` for the regression
tests proving both methods throw consistently for the same over-ceiling input, for each of the two
independent ceilings respectively. See also
`JpegCodec_GetInfoVsLoad_SofSegmentStraddlesHardLimit_BothThrowConsistently`, which proves the
byte-based ceiling applies unconditionally to every byte read - including the SOF0/SOF2 segment's
own bytes, not merely the leading filler that precedes it - guarding against a narrower regression
where gating the check on post-segment state (rather than the state immediately before the current
segment is processed) would wrongly exempt the one segment whose own bytes cross the ceiling. See
also `JpegCodec_GetInfoVsLoad_SosBeforeSofAtSegmentCountBoundary_BothThrowSosMessageNotSegmentLimit`,
which proves the segment-count ceiling excludes an SOS-before-SOF marker (in addition to the
terminating SOF0/SOF2 marker) from its count, exactly as `ProbeDimensions`' segment-count check
does, so `Load` and `GetInfo` never diverge on which specific `InvalidDataException` message a
given byte sequence produces.

**Throws:**

- `ArgumentNullException` — `stream` is null
- `InvalidDataException` — the stream does not begin with SOI; an unsupported SOF/frame marker
  (any SOF variant other than SOF0/SOF2, or an arithmetic-coded/JPG-extension marker) or
  unsupported component count is encountered; an SOS marker is encountered before any SOF0/SOF2
  marker; the marker/segment structure is malformed; the stream genuinely ends (even after
  continuing to scan past the soft cap described above) before an SOF0/SOF2 marker is found; the
  `MaxProbeHeaderBytesHardLimit` hard ceiling is reached without an SOF0/SOF2 marker ever being
  found; or the `MaxProbeSegmentCount` segment-count ceiling is reached without an SOF0/SOF2
  marker ever being found (same contract as `Load`, except the `Surface.MaxDimension` check is
  skipped and entropy-coded scan data is never required or read)

##### GetInfo(string path)

Opens `path` as a read-only `FileStream` and delegates to `GetInfo(Stream)`.

**Throws:**

- `ArgumentNullException` — `path` is null
- `ArgumentException` — `path` is an empty string
- `InvalidDataException` — see `GetInfo(Stream)`
- Underlying file-system exceptions propagate uncaught

##### ReadExifOrientation(Stream stream)

Reads the EXIF `Orientation` (tag `0x0112`) of a JPEG without decoding it, in the partial class file
`Jpeg/JpegCodec.Exif.cs`. A camera stores the pixels as the sensor delivered them and records in this tag how the image
has to be turned to be viewed upright; `Load` ignores it (`Surface.ApplyExifOrientation` applies a value to pixels). The
reader checks the start-of-image bytes `FF D8` (the `MarkerPrefix` and `MarkerSoi` constants `Load` also uses) and then
walks the marker segments in front of the image data, at most 64 (`MaxExifSegments`), stopping at end-of-image or
start-of-scan (`MarkerEoi`, `MarkerSos`): a marker without a length (TEM and the restart markers `MarkerRst0` to
`MarkerRst7`) is passed, any other segment is skipped by its two-byte length, and the first APP1 segment (`MarkerApp1`,
`0xE1`) that starts with `Exif\0\0` is read and parsed as TIFF: the byte-order mark `II` or `MM`, the magic number 42,
and the first directory, in which the orientation is the entry with tag `0x0112` of type SHORT and count 1 (the value is
in the first two bytes of its value field). An APP1 segment that is not EXIF (for example XMP) is skipped. The value is
returned only when it is 1 to 8. The whole read is bounded by a **byte budget** of `MaxProbeHeaderBytes` (1 MiB) taken
after the signature: every marker byte (a run of `0xFF` fill bytes included), every segment length, and every segment
payload, whether read or skipped, is counted for seekable and forward-only streams alike, and the method returns `null`
when it is used up, so a stream of fill bytes or of huge segments cannot make it read without end. Only forward reads
and, when the stream can seek, a seek over a skipped segment are used, so the stream may be forward-only; the stream is
not disposed.

**Returns:** the orientation 1 to 8, or `null` when the data is not a JPEG, has no EXIF segment, has no or an invalid
orientation entry, or is truncated or malformed in any way. It never throws for malformed data.

**Throws:**

- `ArgumentNullException` — `stream` is null
- Underlying stream exceptions propagate uncaught

##### ReadExifOrientation(string path)

Opens `path` as a read-only `FileStream` and delegates to `ReadExifOrientation(Stream)`.

**Throws:**

- `ArgumentNullException` — `path` is null
- Underlying file-system exceptions (for example `FileNotFoundException`) propagate uncaught

#### Error Handling

All argument validation happens at the start of each public method, before any image data is read
or written. `Load` validates the marker stream incrementally, failing immediately for unsupported
SOF markers, component counts other than 1, 3 or 4, an Adobe transform byte above 2, an APP14 segment
whose length runs past the end of the file, missing DHT/DQT/SOF/SOS segments, malformed entropy-coded
structure, or truncated data. A truncated or foreign APP14 segment is not an error: it is ignored.
Memory is bounded before anything is allocated: the width and height are checked against
`Surface.MaxDimension` while the frame header is read (unless the internal `DecodeComponents` is asked not to), so the
coefficient blocks, planes and the
`DecodeComponents` sample buffer (at most four bytes per pixel) of a frame are never larger than the
8192 x 8192 pixel ceiling allows; a caller that sets a smaller pixel limit (the PDF project's
`MaxPixels`) checks the pixel count from `GetInfo` or its own header read before decoding. There is no
local recovery or retry logic inside `JpegCodec`; every
validation failure results in an exception that propagates directly to the caller. `Save` validates
`surface`, `stream`/`path`, and `quality` before the encoder writes any bytes, so an invalid call
fails fast without producing a partial JPEG. `ReadExifOrientation` is the exception to this rule for the content of the
data: it validates `stream` or `path`, then treats every malformed, truncated, or unusable input as "no orientation" and
returns `null` instead of throwing.

#### Dependencies

`JpegCodec` depends on `Surface` (constructing surfaces in `Load` and reading rows via
`Surface.GetRowSpanBytes` in `Save`), using only `Surface`'s existing public API exactly as
`BmpCodec`, `PngCodec`, and `TiffCodec` do. No new public members were added to `Surface` or
`Rgba32` to support this codec. `JpegCodec` also depends on the `Codecs` subsystem's shared
`ImageInfo` record struct as the return type of `GetInfo` — see *Codecs Subsystem Design*
(`../codecs.md`). Beyond `Surface` and `ImageInfo`, `JpegCodec` uses only the .NET base class
library's `System.IO` namespace (`Stream`, `FileStream`, `MemoryStream`,
`InvalidDataException`) and `System.Numerics.Vector<T>` for optional vector acceleration in the
IDCT/FDCT dot-product and YCbCr-to-RGB hot paths. No new runtime NuGet package is introduced.

#### Conformance Testing

In addition to hand-built malformed-stream tests and synthetic round-trip checks, `JpegCodec` is
validated against the `JpegFixtures` corpus (see `test/DemaConsulting.CanvasNet.Tests/JpegFixtures/README.md`):
five JPEG files generated with ImageMagick from the PngSuite `basn2c08.png` source image,
covering baseline 4:4:4, baseline 4:2:2, baseline 4:2:0, progressive 4:2:0, and grayscale
baseline files. Every fixture must load successfully with the expected 32x32 dimensions; color
fixtures are compared against the source PNG using the exact per-channel tolerances from
`JpegFixtureTests.cs` — 15 for `baseline_422.jpg` and `baseline_444.jpg`, and 30 for
`baseline_420.jpg` and `progressive_420.jpg`; the grayscale fixture is checked for successful
loading, correct dimensions, and exact `R == G == B` expansion. The in-memory round-trip tests in
`JpegCodecTests.cs` additionally enforce a 15-per-channel tolerance on synthetic quality-90 save
then load scenarios.

Color models beyond YCbCr and grayscale are validated by `JpegCodecColorModelTests.cs`, which builds its
files with the test-only `TestSupport/JpegTestEncoder.cs` (baseline or progressive, any component count,
identifiers and sampling, any Adobe transform byte, flat blocks so decoded samples are exact) and by two
real-encoder fixtures, `cmyk_baseline.jpg` and `cmyk_progressive.jpg` (Pillow/libjpeg, Adobe-inverted CMYK;
provenance in the fixtures README).

#### Callers

`JpegCodec` is a public API entry point invoked directly by consumers of the CanvasNet package; it
is not called by any other unit within the core library. The `DemaConsulting.CanvasNet.Pdf` project
(an `InternalsVisibleTo` friend) calls the internal `DecodeComponents` to decode `DCTDecode` images
and shares `CmykConversion.ToRgb` for `DeviceCMYK`. `JpegCodec` calls into `Surface` (see *Dependencies*
above) but nothing else in the core library calls into it. The command-line tool's `SourceLoader` calls
`ReadExifOrientation` to find the orientation that `Surface.ApplyExifOrientation` then applies.
