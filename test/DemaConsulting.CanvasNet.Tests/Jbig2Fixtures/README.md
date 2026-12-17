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
