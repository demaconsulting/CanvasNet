### Jbig2Codec

![Codecs Structure](CodecsView.svg)

The `Jbig2Codec` class is a software unit of CanvasNet's `Codecs` subsystem. It provides a hand-rolled,
decode-only implementation of JBIG2 (ITU-T T.88 | ISO/IEC 14492) in the embedded stream organization that PDF
uses for the `/JBIG2Decode` filter (ISO 32000-1 section 7.4.7): the segments of one page are decoded into a
`Jbig2Image`, a bilevel bitmap of packed rows. It decodes the lossless generic regions and the text mode of the
scanned-document encoders (symbol dictionaries, text regions and generic refinement regions).

#### Purpose

Scanned PDF pages are commonly JBIG2 images. `Jbig2Codec` lets the PDF layer decode them without a native
library, and lets any caller that holds the segments of a JBIG2 page read it. It is implemented entirely
against the .NET base class library. Like `GifCodec` and `Jpeg2000Codec` it is decode-only. Unlike them it
has no `Load` method and no `GetInfo`: JBIG2 has no stand-alone file use in CanvasNet (the file header is not
supported), and the PDF layer already knows an image's size from its dictionary.

This covers the first two of three planned steps (issue #234): the segment structure and immediate generic regions,
then symbol dictionaries, text regions and generic refinement regions. Pattern dictionaries and halftone regions
(the third step) are still rejected with a message that names the segment type.

The class is a `static` class with the public surface in `Codecs/Jbig2Codec.cs`. The work is done by the
internal `Jbig2Decoder` (one instance per decode), split by concern across the files in `Codecs/Jbig2/`:

- `Jbig2Decoder.cs`: segment headers, dispatch, page information, end of stripe, final page assembly.
- `Jbig2Decoder.GenericRegion.cs`: region information and composition onto the page; generic regions (templates, MQ and
  MMR decoding, unknown-length segments).
- `Jbig2Decoder.SymbolDictionary.cs`: symbol dictionaries (height classes, collective bitmaps, refinement and aggregate
  symbols, export flags, retained contexts).
- `Jbig2Decoder.TextRegion.cs`: text regions (strips, symbol instances, reference corners, transposition, the symbol ID
  code table).
- `Jbig2Decoder.Refinement.cs`: generic refinement decoding, refinement region segments and intermediate regions.
- `Jbig2ArithmeticState.cs`: the MQ decoder with the context layout of a segment, and the arithmetic integer and symbol
  ID decoders (T.88 Annex A).
- `Jbig2HuffmanTable.cs` and `Jbig2StandardTables.cs`: Huffman tables (T.88 Annex B): lines, canonical prefix codes, the
  tables B.1 to B.15 and code table segments.
- `Jbig2BitReader.cs`: bounded most-significant-bit-first bit reader for the Huffman-coded parts.
- `Jbig2Bitmap.cs`: packed bilevel bitmap with growth, row copy and the five combination operators.
- `Jbig2DecoderLimits.cs`: the public resource limits, applied before any allocation.
- `Jbig2Image.cs`: the public decoded-page result type.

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
2. **Dispatch.** Page information, immediate and intermediate generic regions (types 36, 38 and 39), symbol dictionaries
   (0), code tables (53), text regions (4, 6 and 7), generic refinement regions (40, 42 and 43) and end of stripe are
   decoded; end of page, profiles and extensions (comments) do not change the page and are skipped; end of file stops
   the decoding. Pattern dictionaries, halftone regions and unknown types are rejected by
   `UnsupportedImageFeatureException` with the feature `jbig2-segment-type-N` and a message such as
   `JBIG2 segment type 16 (pattern dictionary) is not supported.`, before their data is looked at. A region, end of
   stripe or end of page must be associated with the page (its association equals that of the page information); one
   that belongs to another page, or to no page (0, the global segments), is `InvalidDataException`. Dictionaries and
   code tables may be global (association 0) or belong to the page. Of the segments that are decoded only the symbol
   dictionaries, text regions and refinement regions may refer to others; the decoder keeps the symbol dictionaries, the
   code tables and the intermediate region bitmaps by segment number, and a referred-to number must be one of the right
   kind (a cycle is impossible: a segment can only refer to earlier segments). The references are validated in one place
   (`ValidateReferences`, T.88 sections 7.3.1 and 7.3.2) when the header is read, from the type and the page
   association kept for every earlier segment: a dictionary or text region refers only to symbol dictionaries and code
   tables, a refinement region to no more than one intermediate region (types 4, 20, 36 and 40; an immediate region is
   no reference), an intermediate refinement region (40) to exactly one, a dictionary or table to the page of its user
   or the global segments, and an intermediate region to the page of its user. Reserved flag bits (the region flags 4
   to 7, the generic region flags 5 to 7, the page flag 7) and the combination operators 5 to 7 are rejected as soon as
   the flags are read, before the region is charged to the limits or any bitmap is allocated.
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
   to the page (the position and the clipping are worked out in 64 bits, so a region near 2^32 is clipped, never
   mistaken for one inside the page). The region's operator applies only when the page information allows an override
   (flag bit 6); otherwise every region uses the page's default operator (T.88 section 7.4.8.5). Whole bytes are
   combined at a time when the position is byte aligned. Every kind of region (generic, text, refinement) goes through
   the same reading of the region information and the same composition; an intermediate region (types 4, 36 and 40) is
   kept by segment number instead of being composed, for the refinement region that refers to it.
6. **Arithmetic state and integers.** A symbol dictionary or text region decodes with one `MqArithmeticDecoder` whose
   contexts are laid out in one array (`Jbig2ArithmeticState`): the generic region contexts, the refinement contexts,
   thirteen sets of 512 contexts for the arithmetic integer procedures (IADH, IADW, IAEX, IAAI, IADT, IAFS, IADS, IAIT,
   IARI, IARDW, IARDH, IARDX, IARDY; T.88 Annex A.2: a sign, a prefix that selects 2, 4, 6, 8, 12 or 32 value bits and
   an offset, the out-of-band value being a negative zero) and the symbol ID contexts (IAID, `2^SBSYMCODELEN`). They are
   reset at the start of a segment and shared by everything the segment decodes, as the standard says.
7. **Huffman tables.** `Jbig2HuffmanTable` holds the lines of a table (low value, prefix length, range bits, normal,
   lower range, upper range or out-of-band) and assigns the canonical prefix codes (T.88 section B.3), checking that
   the lengths can be a prefix code (no more codes of a length than fit, none longer than 32 bits). The fifteen standard
   tables B.1 to B.15 are defined by their lines only (`Jbig2StandardTables`); no code value is typed in, and a test
   compares every assigned code with the standard's tabulated one. A user-defined table is read from a code table
   segment (flags, HTLOW and HTHIGH, then a prefix length and range length per line until HTHIGH is reached, bounded by
   the data and by `MaxHuffmanTableLines`). The symbol ID table of a Huffman text region is built from the 35 run code
   lengths and the run-length coded symbol code lengths (run codes 32 to 34).
8. **Symbol dictionary.** The flags select Huffman or arithmetic coding, refinement or aggregation, the generic and
   refinement templates and the retained-context behavior; the adaptive pixels, the exported and new symbol counts and
   the Huffman table selections follow, the user-defined tables being taken from the referred-to code tables in the
   order of the standard. The input symbols are those the referred-to dictionaries export, in order. New symbols are
   decoded by height class: a height delta, then widths until out of band. Arithmetic coding decodes each symbol as a
   generic region in the shared contexts; Huffman coding decodes the widths of the class and then one collective bitmap
   (uncompressed, or MMR coded of the byte count the stream gives) that is cut into the symbols. With refinement or
   aggregation each symbol is either a refinement of one earlier symbol (its ID, offset and, for Huffman coding, the
   byte count of the arithmetic-coded refinement that follows) or a small text region over the symbols so far with the
   fixed parameters of T.88 table 17. The run lengths of the export flags then select the exported symbols, whose count
   must equal the declared one. A dictionary may retain its generic and refinement contexts; the next dictionary that
   says it uses them starts from those of the last dictionary it refers to (the templates must match, and at most 256
   dictionaries may retain contexts).
9. **Text region.** The flags and counts give the Huffman and refinement modes, the strip size, the reference corner,
   transposition, the combination operator, the default pixel, the S delta offset and the refinement template; the
   symbols are those of the referred-to dictionaries. Strips are decoded as in T.88 section 6.4.5: a strip delta T, the
   first S delta of the strip, then for each instance its T offset within the strip (when strips are larger than one
   row), its symbol ID, its refinement flag and refinement data, and the S delta to the next instance, ended by out of
   band. The instance's bitmap is placed with its reference corner at (S, T), or (T, S) when transposed; S is moved to
   the trailing edge before the instance for a right (or, transposed, bottom) corner and to the leading edge after it
   for the others. Placements are worked out in 64 bits and clipped by the composition, so the 32-bit ranges of the
   numbers cannot overflow. After the last instance the out-of-band S delta of the strip is read.
10. **Refinement.** A refinement (T.88 section 6.3) decodes a bitmap in the context of a reference bitmap at an offset
    with the 13-pixel (template 0, one adaptive pixel in each bitmap) or 10-pixel (template 1) template; the context bit
    order places the typical-prediction context (TPGRON, one bit per row that makes pixels with a uniform 3 x 3
    reference neighborhood implicit) at the pixel pattern of the standard's figures 14 and 15. A refinement region
    segment refines the intermediate region it refers to (which must have its size) or else the part of the page it
    covers. Refinement in a Huffman-coded text region or dictionary reads the byte count of its arithmetic-coded data,
    starts the shared MQ decoder on those bytes (keeping the refinement contexts) and moves the bit reader behind them.

#### Resource Limits

`Jbig2DecoderLimits` bounds what hostile data can ask for, each limit checked against a header field before the
memory or work it guards is spent:

- `MaxInputBytes` (256 MiB), `MaxSegments` (65536) and `MaxSegmentDataBytes` (64 MiB) bound the input and its structure.
- `MaxWidth` and `MaxHeight` (`Surface.MaxDimension`) and `MaxPixels` (2^26) bound the page and every region bitmap,
  also while a page of unknown height grows; they bound every symbol's width and height as well.
- `MaxRegionPixels` (2^28) bounds the total pixels decoded over all regions, which is the work limit: an
  arithmetic-coded region is not bounded by the length of its data (a blank region of millions of pixels codes in a
  few bytes), so the total is what stops a stream that repeats a large region. Every symbol's pixels, every symbol
  instance's pixels (at least one each), every refinement and every collective bitmap are charged to the same total
  before they are decoded, so a dictionary or text region cannot do more work than a region of that size.
- `MaxSymbols` (2^18) bounds the symbols of one dictionary (input and new) and of one text region, before the arrays
  and the `2^SBSYMCODELEN` symbol ID contexts are allocated; `MaxSymbolPixels` (2^27) bounds the pixels of all the
  symbols decoded, including those a dictionary does not export and the collective bitmap of a height class (which may be
  wider than a page); `MaxTextInstances` (2^22) bounds the instance count a text region declares; `MaxHuffmanTableLines`
  (65536) bounds the lines of a user-defined table, its lower range, upper range and out-of-band lines included (each line also takes at least two bits of the data). Per-item limits have cumulative counterparts, since a stream can hold many items: `MaxRetainedTableLines` (2^20) bounds the lines of all the code tables together, each charged before it is parsed at the most lines its data can hold; `MaxRetainedSymbols` (2^22) bounds the symbols all the dictionaries define and export, charged before they are decoded; and the shared work counter (`MaxRegionPixels`) is charged for the lines of a table, for building the symbol ID table of every Huffman text region (one pass over the code lengths, a counting sort, so the cost is the symbols plus the longest prefix), for gathering the symbols of the dictionaries a region or dictionary refers to, besides the pixels of regions, symbols and instances.
- Two bounds are fixed: at most 256 dictionaries may retain coding contexts (each keeps up to 80 KB), and a height class
  may not be empty more often than the dictionary has symbols (so a stream of empty classes cannot loop). There is no
  recursion: aggregate symbols draw only on symbols that are already decoded, and refinement is a loop, so no refinement
  depth limit is needed.

A limit error is an `InvalidDataException` that names the limit. The PDF layer passes the image's declared
`/Width` and `/Height` as `MaxWidth` and `MaxHeight`.

#### Error Handling

Every structural field is validated where it is read and fails with `InvalidDataException` and a specific message
(`Invalid JBIG2 data: ...`) and no inner exception. The shared MQ decoder is fed the `0xFF` fill that the standard
specifies once its segment is exhausted (or at the end marker): a JPEG 2000 code-block may legitimately be decoded far
into it, so by default it is unbounded, but the JBIG2 decoder starts it with a bound of eight fill bytes. A correctly
terminated region needs at most four (the code register looks ahead two bytes plus the bits counted in CT; the unit
tests assert the observed maximum), so data cut short, which would otherwise decode to noise, fails deterministically
with `InvalidDataException` ("an arithmetic-coded generic region ends before all of its pixels are decoded"; the same
for symbol dictionaries, text regions and refinement regions). A blank tail may still be cut: it decodes from fill
without consuming more. Huffman-coded data is read through a bit reader bounded by its segment, so cut-short data is
`InvalidDataException` too; every count, flag, table selection, symbol ID, segment reference and export is validated
where it is read (a symbol ID must name a symbol that exists, an export run may not pass the symbols, the exported
symbols must equal the declared count, a refinement may only refine a region of its own size, a text region may not draw
more instances than it declares). A last-resort `Guard` converts an `IndexOutOfRangeException` or `OverflowException`
into `InvalidDataException` (with the original as the inner exception); other exception types indicate defects and
propagate. Null arguments throw `ArgumentNullException`, invalid limits `ArgumentOutOfRangeException`.

#### Not Supported

Pattern dictionaries and halftone regions (types 16, 20, 22 and 23) are reported by segment type: they are the third
planned step. The extended generic template, the color extension, a stream of more than one page, the stand-alone file
header and the random-access organization (PDF never uses them) are reported by their own feature tokens.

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

The unit tests (`Jbig2CodecTests.cs`, `Jbig2ValidationTests.cs`, `Jbig2SymbolValidationTests.cs`,
`Jbig2HuffmanTests.cs`, `Jbig2TextRegionTests.cs`) round-trip streams made by the test-only `Jbig2TestEncoder` (generic
regions, which forms its contexts from explicit neighbor lists, independently of the decoder's sliding windows) and
`Jbig2TextTestEncoder` (symbol dictionaries, text regions and refinement regions, which codes numbers with the
standard's tabulated prefix codes of `Jbig2StandardTableData` and places instances by their reference corner coordinates
in its own renderer); `Jbig2FixtureTests.cs` decodes committed streams (`Jbig2Fixtures/`) whose expected bitmaps came
from pdf.js, poppler and PDFium, and two MMR regions derived by hand; the Huffman tests check the standard tables line
by line and decode codes worked out by hand. See the *Jbig2Codec Unit Verification Design*.

#### Callers

`PdfDocument` (the renderer and `PdfImageDecoder`) decodes `/JBIG2Decode` image XObjects, stencil masks and inline
images through `Jbig2Codec.Decode`; see *PdfDocument Unit Design*.
