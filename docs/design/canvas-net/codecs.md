## Codecs

![Codecs Structure](CodecsView.svg)

The `Codecs` subsystem is the second software subsystem in CanvasNet. It groups six
hand-rolled image-format codecs — `BmpCodec`, `PngCodec`, `TiffCodec`, `JpegCodec`, `GifCodec`,
and `Jpeg2000Codec` — and the `ImageDecoder` facade that recognizes an image's format and
dispatches to them. Four raster codecs (`BmpCodec`, `PngCodec`, `TiffCodec`, and `JpegCodec`) each
convert to and from a `DemaConsulting.CanvasNet.Canvas.Surface` pixel buffer; `GifCodec` is
decode-only — it loads a `Surface` from the first frame of a GIF file but has no `Save` method;
`Jpeg2000Codec` is likewise decode-only — it loads a `Surface` from a JPEG 2000 (JP2 or raw
codestream) image and also exposes the decoded color space and opacity channel via `Decode`.
`Jbig2Codec` is decode-only too, but returns a bilevel `Jbig2Image` from the embedded JBIG2 stream a PDF
`/JBIG2Decode` image holds.

Note: SVG rasterization is not part of this subsystem; it is provided by the separate
`CanvasNetSvg` system (its own package, `DemaConsulting.CanvasNet.Svg`)
— see *CanvasNetSvg System Design* (`../canvas-net-svg.md`) and *SvgCodec Unit Design*
(`../canvas-net-svg/svg-codec.md`).

### Purpose

The `Codecs` subsystem groups the software units responsible for reading and writing pixel data
in standard image file formats. The seven codec units are flat: none of them depends on another.
`BmpCodec`, `PngCodec`, `TiffCodec`, `JpegCodec`, `GifCodec`, and `Jpeg2000Codec` depend only on the `Canvas`
subsystem's `Surface` unit for their in-memory pixel representation. `Jbig2Codec` (the embedded-stream decoder for PDF's
`/JBIG2Decode`, which has no file format of its own and returns a bilevel `Jbig2Image`, not a `Surface`) is likewise
independent of the other codecs; the two internal helpers it shares, `MqArithmeticDecoder` (with `Jpeg2000Codec`) and
`CcittFaxCoding`/`CcittBitReader` (with the PDF `CCITTFaxDecode` filter), are not units of their own but parts of it.
`ImageDecoder` is the one unit
that depends on the others: it adds no decoding logic, only format recognition and dispatch to each
codec's `Load(Stream)`.

### Units

- **BmpCodec** — hand-rolled loader/saver for uncompressed 24-bit and 32-bit Windows BMP files;
  see *BmpCodec Unit Design* (`codecs/bmp-codec.md`)
- **PngCodec** — hand-rolled saver for 8-bit-per-channel Truecolor and Truecolor-with-alpha, non-interlaced PNG files,
  and hand-rolled loader for every spec-valid PNG color type/bit depth combination, non-interlaced or Adam7-interlaced;
  see *PngCodec Unit Design* (`codecs/png-codec.md`)
- **TiffCodec** — hand-rolled loader/saver for 8-bit-per-sample RGB, RGBA, and Grayscale,
  strip-based TIFF 6.0 files; see *TiffCodec Unit Design* (`codecs/tiff-codec.md`)
- **JpegCodec** — hand-rolled loader/saver for a common real-world subset of JPEG files; see
  *JpegCodec Unit Design* (`codecs/jpeg-codec.md`)
- **GifCodec** — hand-rolled, decode-only loader for a common real-world subset of GIF files
  (first frame only); `GetInfo` additionally reports the file's true total frame count; see
  *GifCodec Unit Design* (`codecs/gif-codec.md`)
- **Jpeg2000Codec** — hand-rolled, decode-only JPEG 2000 Part 1 decoder (JP2 and raw
  codestreams); `Decode` additionally exposes the decoded color space and opacity channel, and
  is used by the PDF renderer for `/JPXDecode` images; see *Jpeg2000Codec Unit Design*
  (`codecs/jpeg2000-codec.md`)
- **Jbig2Codec** — hand-rolled, decode-only JBIG2 decoder for the embedded stream organization of PDF (`/JBIG2Decode`):
  the segment structure, the page and its stripes, immediate generic regions (MMR and arithmetic), symbol dictionaries,
  text regions and generic refinement regions (arithmetic and Huffman coded); it returns a bilevel `Jbig2Image`, reports
  pattern dictionaries and halftone regions by segment type, and is used by the PDF renderer for `/JBIG2Decode` images;
  see *Jbig2Codec Unit Design* (`codecs/jbig2-codec.md`)
- **ImageDecoder** — public `ImageFormat` enum, `ImageFormats.Detect`/`FromMediaType` recognizers
  (signature and media type), and `ImageDecoder.Load` dispatcher that decodes a stream or byte span
  of any of the six formats into a `Surface`; see *ImageDecoder Unit Design*
  (`codecs/image-decoder.md`)

### Shared Types

#### ImageInfo

`ImageInfo` is a `public readonly record struct` shared by all six codecs' `GetInfo` methods:

```csharp
public readonly record struct ImageInfo(int Width, int Height, int Channels, bool HasAlpha)
{
    public bool CanDecode { get; init; } = true;
    public int FrameCount { get; init; } = 1;
}
```

It reports a candidate image's declared width, height, channel count, and alpha presence without requiring the caller to
decode (or even fully read) the file. It is the return type of every `{Codec}.GetInfo(Stream)` /
`{Codec}.GetInfo(string)` method across `BmpCodec`, `PngCodec`, `TiffCodec`, `JpegCodec`, `GifCodec`, and
`Jpeg2000Codec` (the `CanvasNetSvg` system's `SvgCodec` unit also returns this same shared type, referencing this
section rather than duplicating it). For each format `Channels`/`HasAlpha` report the file's declared encoding; for
`Jpeg2000Codec` `Channels` is the number of color channels the decoder would return (after any JP2 palette or
channel-definition box) plus one when an opacity channel is present, and `HasAlpha` is `true` only when the file
declares an opacity channel. `CanDecode` and `FrameCount` are both declared as `init`-only properties outside the
primary constructor (rather than positional parameters) specifically to avoid changing the compiler-emitted
constructor/`Deconstruct` signature — a binary-compatibility concern, since an additional positional parameter would
break any pre-compiled caller's IL even though source would still compile unchanged. `CanDecode` defaults to `true` and
is set to `false` by `GifCodec.GetInfo` when the first Image Descriptor's compressed data fails the same LZW decode
`Load` itself performs for that frame (a well-formed container with an undecodable payload) — see below and *GifCodec
Unit Design* (`codecs/gif-codec.md`) for the exact rationale. `FrameCount` defaults to `1` and is overridden only by
`GifCodec.GetInfo`, the only codec whose file format can legitimately declare more than one frame (an animation); it
reports the file's true total Image Descriptor count by walking the file's block structure, never resolving any frame's
decoded pixels into a `Surface` — see *GifCodec Unit Design* (`codecs/gif-codec.md`) for the exact walk. Because
`ImageInfo` is a record struct, `CanDecode` and `FrameCount` both participate in its generated value equality like every
other member.

#### PNG Filter and LZW Decoder (internal)

`PngFilter` (`Codecs/PngFilter.cs`) and `LzwDecoder` (`Codecs/LzwDecoder.cs`) are `internal static`
helpers; like `ZlibHelper` they are not software units of their own and are not part of the public
API. Each replaces copies that had been written separately in the core and in the `CanvasNetPdf`
package, and is shared with `CanvasNetPdf` through the core assembly's existing
`InternalsVisibleTo` grant.

- `PngFilter.DefilterRow(filterType, filtered, previousRow, output, bpp)` reverses one PNG
  scanline filter (None, Sub, Up, Average, Paeth). It is used by `PngCodec` for every scanline and
  by the PDF package's `/Predictor 10`-`15` reversal, whose per-row algorithm was a byte-for-byte
  copy. Unknown filter types throw `InvalidDataException`.
- `LzwDecoder.Decode(data, earlyChange, maxOutputBytes)` decodes the MSB-first, 9-12 bit LZW
  variant common to TIFF (`earlyChange: true`, TIFF 6.0 section 13) and the PDF `LZWDecode` filter
  (`/EarlyChange`, default early). It is **hard-bounded**: output beyond `maxOutputBytes` is rejected
  before it is written, and the output buffer starts at `min(maxOutputBytes, max(4 KiB, 4 *
  compressedLength))` bytes and doubles (capped at the limit) only when really filled, so a tiny
  crafted stream cannot expand past the limit (`TiffCodec` passes the strip's expected size, the PDF
  package its 64 MiB cap). The leading Clear code is optional for the shared decoder; `TiffCodec`
  enforces its own rule that one must be present. The GIF LZW variant (LSB-first, different code
  widths, no early change) is a different algorithm and is deliberately not shared.

The PDF package's `FlateDecode` zlib helper is **not** shared with `ZlibHelper`: it tolerates a
wrong Adler-32 trailer, a bad header check value, and preset dictionaries that `ZlibHelper`
rejects, and it is bounded by a fixed global cap rather than a per-stream expected size, so unifying
them would change behavior on real-world PDFs.

#### Zlib Helper (internal)

`ZlibHelper` (`Codecs/ZlibHelper.cs`) is an `internal static` helper shared by `PngCodec` and
`TiffCodec`; it is not a software unit of its own and is not part of the public API. It replaces
two formerly copy-pasted private zlib implementations and provides Adler-32 checksum computation,
zlib-stream compression (`Compress`), and **hard-bounded** zlib-stream decompression
(`Decompress(byte[] zlibData, long maxOutputBytes, string formatName)`).

`Compress` writes level 6 with the default strategy through `ZLibStream` (header `78 9C`). Empty
input is special-cased because the runtimes disagree on what an unwritten stream emits (net10.0
nothing, net11.0 an empty final block) and "nothing" is not a valid DEFLATE stream: it always
returns the fixed, valid 8-byte stream `78 9C 03 00 00 00 00 01` (header, empty final fixed block,
Adler-32 of no data), identical on every runtime.

`Decompress` exists to defend the decoders against "decompression bombs" — a tiny crafted
compressed payload that would otherwise inflate to gigabytes. The caller must supply
`maxOutputBytes`, derived from the image's own declared dimensions (PNG: exactly
`height * (1 + rowBytes)` from `IHDR`; TIFF: `rowBytes * min(RowsPerStrip, ImageLength)` per strip),
never from an attacker-controlled length field. The helper validates the zlib header (method,
FCHECK, no preset dictionary), then inflates into an output buffer that is **grown on demand, in
proportion to the output actually produced, and never beyond `maxOutputBytes`**: it starts at
`min(maxOutputBytes, max(64 KiB, 4 * compressedLength))` bytes and doubles (capped at
`maxOutputBytes`) only when the inflater has filled it and a one-byte probe shows more output
follows, inflating directly into the buffer's free tail (`Read(buffer, total, buffer.Length -
total)`). When the buffer is full at exactly `maxOutputBytes`, the one-byte probe either proves
the stream ended or throws `InvalidDataException`, so the excess is never stored. There is no
`MemoryStream` growth and no final `ToArray()` copy; `Decompress` returns a `Memory<byte>` slice
of the buffer. **Allocation bound**: a truncated or malformed stream allocates only in
proportion to what it actually inflates (a few-KiB `IDAT` on a declared 8192x8192 RGBA16 image
allocates ~64 KiB, not 512 MiB); the total output-buffer allocation over the call (the initial
buffer plus each growth step) is at most 2 x the final capacity, which is at most `maxOutputBytes`
(itself bounded by `Surface.MaxDimension`) and less than 2 x the actual output unless the initial
size or the limit applies, and the live peak (old plus new buffer while growing) is at most
1.5 x the final capacity, plus the inflater's fixed, size-independent working memory (a few tens
of KB), regardless of the stream's expansion ratio. An overload reports the cumulative
output-buffer allocation (`out long outputBytesAllocated`), which the tests assert on rather than
on thread-wide GC counters. A stream that legally inflates to fewer bytes (a TIFF strip) yields a
shorter view without another copy. Output of exactly `maxOutputBytes` is accepted. A
`maxOutputBytes` value that is negative or larger than the maximum .NET array length is rejected
with `InvalidDataException`, as is any output that exceeds `maxOutputBytes`. The trailing Adler-32
is validated against the decompressed bytes. (The separate `CanvasNetPdf` package has its own
FlateDecode implementation, which is bounded by a fixed global cap instead, since a PDF stream
carries no per-stream expected size.)

The other decoders were reviewed for the same class of problem: `GifCodec`'s LZW decoder already
writes into a buffer of exactly the Image Descriptor's declared index count and rejects any code
that would exceed it (and the frame region is bounded by the canvas, itself bounded by
`Surface.MaxDimension`); `Jpeg2000Codec` enforces explicit `Jpeg2000DecoderLimits`; TIFF's LZW and
PackBits strip decoders are now bounded by the same per-strip limit as Deflate.

### Header-Only Probing (`GetInfo`)

Each of the six codecs, in addition to its existing `Load` method (and, for four of the six
raster codecs — all but the decode-only `GifCodec` and `Jpeg2000Codec` — `Save`), exposes a pair
of `GetInfo`
overloads (`Jpeg2000Codec.GetInfo` reads only the container and SIZ header, always reports
`CanDecode == true` and, like `GifCodec`, does not enforce `Surface.MaxDimension`):

```csharp
public static ImageInfo GetInfo(Stream stream);
public static ImageInfo GetInfo(string path);
```

`GetInfo` exists so callers can triage an untrusted or unknown-source image (for example, before
allocating a `Surface`) by inspecting only its declared dimensions and channel layout, comparing
them against `Surface.MaxDimension` (now public — see *Surface Unit Design*,
`canvas/surface.md`) and rejecting suspiciously large images, without paying the cost of decoding
pixel data that will only be thrown away. Deliberately, **`GetInfo` never enforces
`Surface.MaxDimension` itself** — it always reports the raw header-declared dimensions, even when
they exceed the maximum a `Surface` can hold, so that
callers can make exactly this before-you-allocate decision themselves; `Load` on the same bytes
still enforces the limit as before, via `Surface`'s own constructor. `GifCodec` is the one
exception to the "without paying the cost of decoding pixel data" claim above: its `GetInfo`
scans the entire file's block structure and, bounded conditions permitting, also LZW-decodes the
first frame's compressed pixel data solely to validate `CanDecode` — see this section's `GifCodec`
paragraph below for the exact scope and the bound that keeps this attempt from ever costing more
than a well-formed, `Surface.MaxDimension`-sized frame would. (The `CanvasNetSvg` system's
`SvgCodec` unit applies the same shared `ImageInfo` contract with its own document-resolved
fallback policy — see *SvgCodec Unit Design* (`../canvas-net-svg/svg-codec.md`) — rather than this
header-parsing pattern, since its `Load` overloads take the requested output raster size as an
ordinary caller-supplied parameter, not a value decoded from the file.)

Each of `BmpCodec`, `PngCodec`, `TiffCodec`, and `JpegCodec` shares a single internal
header-parsing helper between `Load` and `GetInfo` (a `bool enforceMaxDimension` parameter selects
whether the `Surface.MaxDimension` check is applied), so `GetInfo` can never drift out of sync
with `Load`'s understanding of a well-formed header. `PngCodec` formerly threaded a second,
orthogonal `bool validateDecodability` parameter through the same shared helper to gate its
Adam7-interlacing rejection; it was removed when Adam7 decoding was added, so every header-validity
check is now unconditional — see
*PngCodec Unit Design* (`codecs/png-codec.md`) for the exact rationale; the other three raster
codecs likewise use only the single `enforceMaxDimension` flag, since none of them has a
feature-based `Load` refusal that is independent of header well-formedness. `GifCodec` shares its
per-frame structural-validation helpers (region bounds, minimum code size range, color table
resolution) between `Load` and `GetInfo`'s frame-counting walk, but with no boolean flag at all:
unlike the other four raster codecs, `GifCodec.GetInfo` never enforces `Surface.MaxDimension`
under any circumstance; every frame's own per-frame bounds-check arithmetic is bounded, and its
budget-capped sub-block buffer (see `MaxTotalSubBlockBytes`) is its only allocation proportional
to file size for every frame after the first — see *GifCodec Unit Design* (`codecs/gif-codec.md`)
for the exact rationale, including how `GetInfo` never invokes the LZW decoder for any frame after
the first, but does attempt an LZW decode of the first frame's compressed data (reusing `Load`'s
own decoder, discarding its decoded output) purely to determine `CanDecode`, so a first-frame
compressed-data corruption that makes `Load` throw is reflected as `CanDecode == false` rather
than making `GetInfo` throw. Because the first frame's declared width/height is not itself bounded
by `Surface.MaxDimension` here, this first-frame decode attempt *does* allocate an index buffer
proportional to that declared size — but only when their product (computed with widened
arithmetic to avoid overflow) does not exceed `Surface.MaxDimension` squared; a pathologically
large declared first frame instead skips this validation attempt entirely, leaving `CanDecode` at
its default of `true` rather than risking an overflow or an unbounded allocation. Every `GetInfo`
overload uses the same exception contract as the corresponding `Load`
overload (`ArgumentNullException` for a null stream/path, `ArgumentException` for an empty path,
`InvalidDataException` for malformed/unparseable source data) — see each codec's own unit design
document for the exact header-parsing strategy and any format-specific nuance (in particular
`TiffCodec.GetInfo(Stream)`'s seek-based fast path with a buffering fallback for a non-seekable
stream, and `JpegCodec`'s incremental marker scan continuing past its soft cap segment-by-segment
rather than giving up) - see the
*ImageInfo* section above for the cross-codec invariant these fallbacks exist to uphold: GetInfo
never throws for an input Load would successfully decode.

**Well-formed but unsupported/undecodable: `UnsupportedImageFeatureException` and `ImageInfo.CanDecode == false`.**
`Jpeg2000Codec` throws `UnsupportedImageFeatureException` for well-formed features it does not implement (the other
codecs conflate "unsupported" and "malformed", so they do not throw it; PNG Adam7 interlacing, formerly the case that
introduced this type, is now decoded). `GifCodec` is a related case: a multi-frame GIF is well-formed and `Load` never
refuses it — it decodes only the first frame, by design, so a well-formed multi-frame GIF is not, by itself, a
`CanDecode == false` case. However, `GifCodec.GetInfo` does report `CanDecode == false` when the first frame's
compressed data is corrupt enough that `Load`'s LZW decoder would reject it — a well-formed container with an
undecodable payload, detected by `GetInfo` attempting (and discarding the result of) that same first-frame LZW decode —
see *GifCodec Unit Design*, `codecs/gif-codec.md`, for the full rationale. `UnsupportedImageFeatureException` lets a
caller distinguish "well-formed but unsupported" from "malformed" without string-matching `Exception.Message`. This type
derives from `IOException` rather than `InvalidDataException`, because `System.IO.InvalidDataException` is `sealed` in
.NET. Note that `InvalidDataException` itself derives directly from `SystemException`, not `IOException` — `IOException`
is **not** a common base a caller can catch to handle both "malformed" (`InvalidDataException`) and "well-formed but
unsupported" (`UnsupportedImageFeatureException`) cases together; a caller that wants to handle both cases must add two
explicit catch clauses, one per type.

The `Codecs` subsystem depends on the `Canvas` subsystem's `Surface` unit (constructing surfaces
when loading and reading/writing rows via `Surface.GetRowSpanBytes` when saving) — see *Canvas
Subsystem Design* (`canvas.md`). Beyond this, the `Codecs`
subsystem's units use only the .NET base class library (`System.IO`,
`System.IO.Compression.DeflateStream`, and
`System.Numerics.Vector<T>` for optional SIMD acceleration in `JpegCodec`), available on every one
of CanvasNet's target frameworks with no new runtime NuGet dependency. (The separate
`CanvasNetSvg` system's `SvgCodec` unit additionally depends on this system's `Geometry`,
`Drawing`, and `Fonts` subsystems, and on `System.Xml.Linq` — see *CanvasNetSvg System Design*
(`../canvas-net-svg.md`)'s Dependencies section.)

### Callers

Each codec unit of the `Codecs` subsystem is a public API entry point, invoked directly by consumers of
the CanvasNet package, as is `ImageDecoder`. `ImageDecoder`/`ImageFormats` are additionally called by
the `CanvasNetSvg` (`data:` URI images), `CanvasNetPptx` (picture media parts), and `CanvasNetTool`
(signature detection) packages, and the internal `PngFilter` and `LzwDecoder` helpers by the
`CanvasNetPdf` package's stream filters. Within the `Codecs` subsystem the codec units do not call one
another: `ImageDecoder` is the only unit that dispatches to the six codecs, and `PngCodec` (`PngFilter`)
and `TiffCodec` (`LzwDecoder`) call only the internal helpers.
