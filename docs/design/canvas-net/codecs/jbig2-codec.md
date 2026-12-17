### Jbig2Codec

![Codecs Structure](CodecsView.svg)

The `Jbig2Codec` class is a software unit of CanvasNet's `Codecs` subsystem. It provides a hand-rolled,
decode-only implementation of the lossless part of JBIG2 (ITU-T T.88 | ISO/IEC 14492) in the embedded
stream organization that PDF uses for the `/JBIG2Decode` filter (ISO 32000-1 section 7.4.7): the segments
of one page are decoded into a `Jbig2Image`, a bilevel bitmap of packed rows.

#### Purpose

Scanned PDF pages are commonly JBIG2 images. `Jbig2Codec` lets the PDF layer decode them without a native
library, and lets any caller that holds the segments of a JBIG2 page read it. It is implemented entirely
against the .NET base class library. Like `GifCodec` and `Jpeg2000Codec` it is decode-only. Unlike them it
has no `Load` method and no `GetInfo`: JBIG2 has no stand-alone file use in CanvasNet (the file header is not
supported), and the PDF layer already knows an image's size from its dictionary.

This is the first of three planned steps (issue #234). It decodes the segment structure and immediate
generic regions. Symbol dictionaries and text regions, then refinement and halftone regions, follow; until
then a stream that uses them is rejected with a message that names the segment type.

The class is a `static` class with the public surface in `Codecs/Jbig2Codec.cs`. The work is done by the
internal `Jbig2Decoder` (one instance per decode), split by concern across the files in `Codecs/Jbig2/`:

| File | Responsibility |
| ------------------------------ | --------------------------------------------------------------------------------- |
| `Jbig2Decoder.cs` | Segment headers, dispatch, page information, end of stripe, final page assembly |
| `Jbig2Decoder.GenericRegion.cs` | Immediate generic regions: templates, MQ and MMR decoding, unknown-length segments |
| `Jbig2Bitmap.cs` | Packed bilevel bitmap: growth, row copy and the five combination operators |
| `Jbig2DecoderLimits.cs` | Public resource limits applied before any allocation |
| `Jbig2Image.cs` | Public decoded-page result type |

Two helpers shared with other units carry the entropy coding: `MqArithmeticDecoder` (`Codecs/MqArithmeticDecoder.cs`),
the MQ coder of T.88 Annex E that is the same coder as `Jpeg2000Codec`'s (T.800 Annex C) and is shared with it, and
`CcittFaxCoding` with `CcittBitReader` (`Codecs/CcittFaxCoding.cs`, `Codecs/CcittBitReader.cs`), the T.4/T.6 code tables
and line decoders shared with the PDF `CCITTFaxDecode` filter.

#### Public API

- `Decode(byte[] data, byte[]? globals = null)` and `Decode(byte[] data, byte[]? globals, Jbig2DecoderLimits limits)`
  return a `Jbig2Image`. `data` holds the segments of the image; `globals` holds the global segments (a PDF
  `/JBIG2Globals` stream), decoded first as one sequence of segments with the image's own.
- `Jbig2Image` has `Width`, `Height`, `Stride`, `Bits` (packed rows, most significant bit first, a set bit is black,
  padding bits zero), `GetRow(y)` and `IsBlack(x, y)`.
- `Jbig2DecoderLimits` is a public record of resource limits (below); `Default` follows `Surface.MaxDimension`.

#### Decoding Pipeline

1. **Segments.** Each segment header is read (T.88 section 7.2) and validated: the segment number (unique), the type,
   the count of referred-to segments in the short or long form with the retain bits (the flags of the unused bits must
   be zero), the referred-to numbers (one, two or four bytes each by the segment's own number; each must be the
   number of a segment read earlier, and the count cannot exceed the segments that precede), the page association
   (one or four bytes) and the data length. The segments that make the page (page information, generic regions,
   end of stripe, end of page) take no references; profiles and extensions may refer to earlier segments. The data is
   bounds-checked against the buffer before it is used. A stream that starts with the eight-byte file identification
   string is reported, not misread.
2. **Dispatch.** Page information, immediate generic regions (types 38 and 39) and end of stripe are decoded; end
   of page, profiles and extensions (comments) do not change the page and are skipped; end of file stops the
   decoding. Every other type, including intermediate and refinement regions and custom tables, is rejected by
   `UnsupportedImageFeatureException` with the feature `jbig2-segment-type-N` and a message such as
   `JBIG2 segment type 0 (symbol dictionary) is not supported.`, before its data is looked at. A region, end of
   stripe or end of page must be associated with the page (its association equals that of the page information);
   one that belongs to another page, or to no page (0, the global segments), is `InvalidDataException`.
3. **Page.** The page information gives the width and height (or the unknown height `0xFFFFFFFF`), the default
   pixel value, the default combination operator (OR, AND, XOR or XNOR) and whether a region may use another
   operator. A page of unknown height starts empty and grows geometrically as regions and end-of-stripe segments
   reach further down; its final height is the last end-of-stripe row plus one, or else the extent of its regions.
   A second page is `UnsupportedImageFeatureException` (`jbig2-multiple-pages`).
4. **Generic region.** The region segment information (size, position, external combination operator) and the
   generic region flags (MMR, template, typical prediction, extended template) are read, the size is charged to
   the limits, and the bitmap is decoded:
   - *MMR*: each row is decoded with `CcittFaxCoding.Decode2DLine` against the row above and its changing elements
     are painted black. The EOFB, when present, is not read.
   - *Arithmetic*: each pixel is decoded with `MqArithmeticDecoder` in a context formed from its neighbors. The
     context bit order is the standard's, so the typical-prediction contexts (`0x9B25`, `0x0795`, `0x00E5`,
     `0x0195`) apply. The fixed neighbors come from three sliding windows (the current row and the two above); the
     adaptive pixels (A1 to A4, offsets validated to be already decoded) are looked up one by one and enter the
     context at their fixed bit positions wherever they are placed. With typical prediction one bit per row says that
     the row repeats the one above. The MQ decoder is started with a bound of eight fill bytes (see *Error
     Handling*).
   - A region of unknown data length (type 38 only) is found by its end marker (`0xFFAC` for arithmetic, `0x0000`
     for MMR) followed by a row count that replaces the declared height. The scan starts after the adaptive pixel
     bytes, which are parsed first (their values, such as `0xFF 0xAC`, are not markers), and stops where the
     marker and the four-byte row count would exceed `MaxSegmentDataBytes`; rows beyond the row count keep the
     page's value.
5. **Composition.** The region is combined onto the page at its position with OR, AND, XOR, XNOR or REPLACE, clipped
   to the page. The region's operator applies only when the page information allows an override (flag bit 6);
   otherwise every region uses the page's default operator (T.88 section 7.4.8.5). Whole bytes are combined at a time
   when the position is byte aligned.

#### Resource Limits

`Jbig2DecoderLimits` bounds what hostile data can ask for, each limit checked against a header field before the
memory or work it guards is spent:

- `MaxInputBytes` (256 MiB), `MaxSegments` (65536) and `MaxSegmentDataBytes` (64 MiB) bound the input and its structure.
- `MaxWidth` and `MaxHeight` (`Surface.MaxDimension`) and `MaxPixels` (2^26) bound the page and every region bitmap,
  also while a page of unknown height grows.
- `MaxRegionPixels` (2^28) bounds the total pixels decoded over all regions, which is the work limit: an
  arithmetic-coded region is not bounded by the length of its data (a blank region of millions of pixels codes in a
  few bytes), so the total is what stops a stream that repeats a large region.

A limit error is an `InvalidDataException` that names the limit. The PDF layer passes the image's declared
`/Width` and `/Height` as `MaxWidth` and `MaxHeight`.

#### Error Handling

Every structural field is validated where it is read and fails with `InvalidDataException` and a specific message
(`Invalid JBIG2 data: ...`) and no inner exception. The shared MQ decoder is fed the `0xFF` fill that the standard
specifies once its segment is exhausted (or at the end marker): a JPEG 2000 code-block may legitimately be decoded far
into it, so by default it is unbounded, but the JBIG2 decoder starts it with a bound of eight fill bytes. A correctly
terminated region needs at most four (the code register looks ahead two bytes plus the bits counted in CT; the unit
tests assert the observed maximum), so data cut short, which would otherwise decode to noise, fails deterministically
with `InvalidDataException` ("an arithmetic-coded generic region ends before all of its pixels are decoded"). A blank
tail may still be cut: it decodes from fill without consuming more. A last-resort `Guard` converts an
`IndexOutOfRangeException` or `OverflowException` into `InvalidDataException` (with the original as the inner
exception); other exception types indicate defects and propagate. Null arguments throw `ArgumentNullException`, invalid
limits `ArgumentOutOfRangeException`.

#### Deliberately Lenient Behavior

- The page information's association is taken as the page number even when it is 0 or not 1; the page segments
  must then carry the same number.
- The end-of-page segment is optional; a page without it decodes.
- Extension segments (comments) and profiles are skipped without being interpreted.

#### Dependencies

The unit depends on the `Canvas` subsystem's `Surface` only for `Surface.MaxDimension` (the default limits), on
`UnsupportedImageFeatureException` for unsupported features, and on the shared `MqArithmeticDecoder`,
`CcittFaxCoding` and `CcittBitReader` helpers of the `Codecs` subsystem.

#### Conformance Testing

The unit tests (`Jbig2CodecTests.cs`, `Jbig2ValidationTests.cs`) round-trip streams made by the test-only
`Jbig2TestEncoder`, which forms its contexts from explicit neighbor lists, independently of the decoder's sliding
windows; `Jbig2FixtureTests.cs` decodes committed streams (`Jbig2Fixtures/`) whose expected bitmaps came from pdf.js and
poppler, and two MMR regions derived by hand. See the *Jbig2Codec Unit Verification Design*.

#### Callers

`PdfDocument` (the renderer and `PdfImageDecoder`) decodes `/JBIG2Decode` image XObjects, stencil masks and inline
images through `Jbig2Codec.Decode`; see *PdfDocument Unit Design*.
