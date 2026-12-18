# JBIG2 Known-Answer Fixtures

These fixtures give `Jbig2Codec` evidence that does not depend on the in-tree decoder. Each is a small JBIG2
embedded stream (the segments only, as a PDF `/JBIG2Decode` stream holds them) whose expected bitmap was produced by
**independent decoders**, never by `Jbig2Codec`. No third-party image content is used: the streams are written by
this project's test-only encoder (`Jbig2TestEncoder`) from deterministic synthetic bitmaps (`Jbig2CodecTests.Bitmap`),
so there are no external licensing constraints beyond the repository's own license. They are not copies of any
vector in ITU-T T.88.

## Files

| File | Description |
| ------ | ------------- |
| `{name}.jb2` | The stream of a vector (page information, regions, end of stripe/page) |
| `{name}.globals.jb2` | The global segments of the vector, only for `globals` (a PDF `/JBIG2Globals` stream) |
| `{name}.pbm` | The expected page as a binary PBM (`P4`): one bit per pixel, a set bit is black, rows padded to bytes |

The vectors are listed and built by `Jbig2KnownAnswerVectors.cs`; `Jbig2FixtureTests` checks that the committed
streams are byte-identical to what that code builds (so the fixtures can be regenerated and reviewed) and that
`Jbig2Codec` decodes each to its `.pbm`. In `unknown-length-ffac` the adaptive pixel bytes are `0xFF 0xAC`, the end
marker, which must not end the region.

| Vector | Covers |
| ------ | ------ |
| `generic-t0` to `generic-t3` | Arithmetic regions, each template, nominal adaptive pixels |
| `tpgd-t0` to `tpgd-t3` | The same with typical prediction (TPGDON) |
| `at-t0`, `at-t0-tpgd`, `at-t1` to `at-t3` | Relocated adaptive pixels |
| `mmr-text`, `mmr-no-eofb`, `mmr-wide` | MMR with and without end-of-block; make-up codes |
| `tiny-1x1`, `odd-width-9` | Sizes around the byte boundaries of a row |
| `page-black-xor`, `page-white-xnor` | Default pixel, region offset, XOR and XNOR |
| `page-white-replace`, `page-override-and` | The same, REPLACE and a page-level override |
| `striped` | A striped page with end-of-stripe segments, MMR and arithmetic stripes |
| `unknown-length-ffac`, `unknown-length-mmr` | Regions of unknown data length (see below) |
| `globals` | Global segments (page information and a region) plus a region of the image's own |

## How the expected bitmaps were obtained

The streams were written to a scratch folder and wrapped by a throwaway script into one-image PDFs
(`/ColorSpace /DeviceGray /BitsPerComponent 1 /Filter /JBIG2Decode`, with `/JBIG2Globals` for `globals`) outside the
repository. Two unrelated decoders then decoded each PDF:

1. **pdf.js** (`pdfjs-dist` 4.x, Apache-2.0, run under Node.js 22): `page.getOperatorList()`, then the image object the
   `paintImageXObject` operation names (1 bit per pixel, 1 = white), converted to black = 1.
2. **poppler** (`pdfimages -png`, then ImageMagick `magick x.png pbm:x.pbm`).

The two decoders and `Jbig2Codec` agreed pixel for pixel on every vector except where an oracle cannot decode the
vector: pdf.js does not support the XNOR and REPLACE operators (`page-white-xnor`, `page-white-replace`) nor regions of
unknown data length (`unknown-length-*`); for these the poppler bitmap is the expected one (and `Jbig2Codec` agrees).
Streams of a page of *unknown* height, regions whose coded rows are fewer than the declared height, and a page that
disallows the region's combination operator were tried too and are **not** committed: pdf.js and poppler either do not
decode them or, for the page default operator, ignore the page flag that ITU-T T.88 section 7.4.8.5 defines; those
behaviors are verified by tests that compute the expected pixels from the standard's rules instead
(`Jbig2CodecTests`).

Also compared during development, not committed: two real-encoder streams (a 2550 x 3300 and a 431 x 359 template 0
region) and the generic regions of the T.88 Annex H conformance stream.

Two hand-computed vectors (a one-row and a two-row MMR region, derived by hand from ITU-T T.6 and T.4) are in
`Jbig2CodecTests` as byte arrays.

## Symbol dictionary, text region and refinement fixtures

The streams below are written by `Jbig2TextTestEncoder` and defined by `Jbig2TextVectors` (`Fixtures()`); each
stream is a 120 x 80 page (or a smaller one named by its vector) with a symbol dictionary, a text region and the end of
the page, with the dictionary in `{name}.globals.jb2` when the vector says so. The glyphs are deterministic synthetic
bitmaps, so no third-party content is used.

- `sym-arith-t0` to `sym-arith-t3`, `sym-arith-at`, `sym-arith-at-t1` to `-t3`: arithmetic dictionaries, every
  template, nominal and relocated adaptive pixels.
- `text-corner0` to `text-corner3`, `text-transposed-corner0` to `-corner3`: every reference corner, plain and
  transposed.
- `text-strips2`, `-strips4`, `-strips8`, `text-delta-offset-neg`, `text-delta-offset-pos`: strip sizes with the T
  offset; the S delta offset.
- `text-op0` to `text-op3`, `text-default-black`: OR, AND, XOR and XNOR over overlapping instances; the default pixel.
- `text-region-offset`, `text-region-clipped`, `text-clip-negative`: a region at an offset, partly outside the page,
  instances clipped on the left and top.
- `text-global-dictionary`, `text-single-symbol`, `huff-single-symbol`: a dictionary in `/JBIG2Globals`; a dictionary of
  one symbol (a symbol ID of no bits).
- `huff-uncompressed`, `huff-mmr`, `huff-strips4`: Huffman coding, uncompressed and MMR collective bitmaps, strips.
- `huff-tables-b5-b3-b7-b9-b12`, `huff-tables-b10-b13`: the other standard table selections.
- `huff-custom-tables`: user-defined tables in code table segments (type 53) for the dictionary and the text region.
- `huff-id-codes`, `huff-id-codes-runs`: symbol ID codes of unequal lengths; runs of unused symbols (run codes 32, 33,
  34).
- `text-refine-t0`, `-t1`, `-at`, `-strips-corner`: refinement of instances, both templates, relocated pixels.
- `huff-refine-t0`, `huff-refine-t1`: refinement of instances in a Huffman-coded region.
- `dict-aggregate-t0`, `-t1`, `-at`, `dict-aggregate-huff`: dictionaries of refined and aggregate symbols, arithmetic
  and Huffman.
- `dict-inputs-export`: imported symbols and an export pattern.
- `dict-retained-contexts`: retained and used bitmap coding contexts.
- `refine-region-page-t0`, `-t1`, `-at`, `-typical-t0`, `-typical-t1`: refinement regions of the page, with typical
  prediction.
- `refine-region-intermediate-generic`, `-intermediate-text`: refinement of an intermediate generic and text region.

The oracles were run as for the generic fixtures (one-image PDFs written by a throwaway script outside the repository),
with a third one: **PDFium** (`pypdfium2`, rendering the page at 72 dpi, one pixel per pixel). `pdfjs-dist` 4.10 does
not decode every vector, and every disagreement was traced; the committed bitmap is the one the decoders that decode the
vector agree on, as follows.

- **pdf.js, poppler and PDFium agree** on all arithmetic and Huffman text vectors except those below (and `Jbig2Codec`
  agrees with them).
- **Transposed text regions** (`text-transposed-corner0`, `-corner2`, `-corner3`): poppler and PDFium agree with each
  other and with `Jbig2Codec`; pdf.js places instances of a transposed region at the bottom or right corners differently
  (only the top left corner, `-corner1`, matches). The poppler bitmap is the expected one.
- **AND and XNOR** (`text-op1`, `text-op3`): pdf.js does not support them; poppler and PDFium agree.
- **Refinement regions** (`refine-region-*`) and **Huffman-coded refinement** (`huff-refine-*`, `dict-aggregate-huff`):
  pdf.js has no refinement region and no Huffman refinement. poppler decodes all of them but the typical-prediction ones
  (`-typical-*`: its decoder reads the typical-prediction bit for every pixel instead of every row, which no encoder
  writes); PDFium decodes those and the page refinements, but disagrees with poppler and `Jbig2Codec` on the
  Huffman-coded refinement vectors. The poppler bitmap is the expected one for `huff-refine-*` and
  `dict-aggregate-huff`, the PDFium bitmap for `refine-region-page-typical-*`. poppler's refinement of the page only
  agrees when the region starts and ends on byte boundaries (its combination of unaligned regions loses pixels at the
  last byte), so those vectors do.
- **Retained contexts** (`dict-retained-contexts`): pdf.js does not decode it, poppler never uses the retained contexts
  (it compares the number of contexts with the number of context bits), PDFium decodes it. The PDFium bitmap is the
  expected one.

Also compared during development, not committed: four text-mode JBIG2 images of public PDF test suites (with and without
a global dictionary) against pdf.js and poppler, and damaged copies of every stream (see the verification design). The
vectors that `Jbig2TextVectors.RoundTripOnly()` adds are not committed: they combine the same modes in ways the oracles
above cannot all decode.

## Streams written by an independent encoder (`jbig2enc/`)

The vectors above are all written by this project's test-only encoder. The streams in `jbig2enc/` are not: they were
written by **jbig2enc** 0.29 (Apache-2.0; the Ubuntu 24.04 `jbig2` package, version 0.29-2.1build1, with its encoder
library, run under WSL), an encoder with no shared code with this project, from bitmaps drawn for this
project (the `.png` files in that folder: seven glyph shapes of a 5 x 7 pixel font written for the purpose, scaled by 3,
laid out in three lines of text, `text.png` 290 x 100; `text-noisy.png`, the same with one extra black pixel on some
glyphs; and `shapes.png` 130 x 90, a ring, a diagonal bar and a row of ticks). No third-party content is used. All were
encoded as PDF-ready embedded streams (`jbig2 -p`):

- `shapes-generic`: `jbig2 -p shapes.png`: a generic region (arithmetic, template 0).
- `shapes-tpgd`: `jbig2 -p -d shapes.png`: the same with typical prediction (TPGDON).
- `text-generic`: `jbig2 -p text.png`: the text page as a generic region.
- `text-symbol` (`.jb2` and `.globals.jb2`): `jbig2 -p -s -b text text.png`: symbol mode: a symbol dictionary (the
  `.sym` file, which a PDF puts in `/JBIG2Globals`) with seven symbols and a text region (the `.0000` file).
- `text-symbol-noisy` (`.jb2` and `.globals.jb2`): the same for `text-noisy.png`: jbig2enc matches the glyphs with a
  stray pixel to the clean symbols, so the page it codes is not the source (the encoding is lossy).

`jbig2 -r` (refinement) prints that refinement is broken in recent releases and writes nothing, so there is no
independent refinement stream; those are covered by the vectors above and the PDFium comparison described there.

Expected bitmaps (`{name}.pbm`): the generic streams are lossless, so the expected page is the source image thresholded
at 50 percent (ImageMagick), and pdf.js and poppler decode the streams to exactly that. `text-symbol` decodes to the
source image too (each of its glyph instances equals its symbol). The page of `text-symbol-noisy` is the decode of
pdf.js, which poppler reproduces byte for byte.
`Jbig2FixtureTests.Jbig2Codec_Decode_Jbig2EncStream_MatchesTheOracleBitmap` decodes each stream (with its globals) and
compares it with its `.pbm`.

## Hand-written stream

`Jbig2FixtureTests.Jbig2Codec_Decode_HandCraftedHuffmanSymbolDictionaryAndTextRegion_DrawsTheDerivedPage` holds, as
bytes, a Huffman symbol dictionary (three symbols in two height classes; tables B.4, B.2, B.1) and a Huffman text region
(a symbol ID table with run codes; tables B.6, B.8, B.11, four instances in two strips), written bit by bit from the
rules of ITU-T T.88 without any encoder; the derivation is in the remarks of the test. The expected 16 x 8 page was
worked out by hand from the placement rules; pdf.js and poppler decode the same bytes to the same page.
