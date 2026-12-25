# CanvasNet PDF Package

## API Reference

### PdfDocument

`PdfDocument` is distributed via the separate `DemaConsulting.CanvasNet.Pdf` NuGet package
(namespace `DemaConsulting.CanvasNet.Pdf`), which references the core `DemaConsulting.CanvasNet`
package - see the Installation section of the project README.

The `PdfDocument` sealed class opens a PDF document through the PdfKit package (`DemaConsulting.PdfKit.Core`, MIT
licensed, a dependency that is restored automatically), which reads its cross-references (repairing a damaged file),
page tree, encryption, stream filters, content streams and font dictionaries, and reports each page's displayed
(rotation-adjusted) size and its page count. **Page size**: a page's size is its `/CropBox` clipped to its `/MediaBox` -
the area a viewer displays - and `Render` shows exactly that region. **Leniency**: `PdfDocument` renders whatever can be
rendered; a malformed operator or operand, an undefined font, XObject or ExtGState, a damaged or truncated stream, a
malformed font dictionary or a self-referencing form is skipped instead of failing the whole page. The same goes for
data this library's own readers cannot handle: **only the single object concerned is left out** and the rest of the page
is still painted. An image (an unsupported filter, color space or bit depth, or malformed or truncated samples), a
shading, a pattern fill or a run of text in an embedded font program that cannot be loaded (or in a symbolic font that
is not embedded) is not drawn; a color space that cannot be read is replaced by the device space with the same number of
components (gray, RGB or CMYK) when its components are device colors (`/ICCBased`, `/CalGray`, `/CalRGB`) and otherwise
paints nothing; and a soft mask that cannot be read - an image's `/SMask` or an ExtGState `/SMask` - is ignored, so the
content is painted as if there were no mask (the specification names no other fallback). A transparency group whose
geometry cannot be read is painted as plain content, without its group effects. Each skipped object is **noted
internally**: the public `Render` methods have no diagnostics channel, so the notes are kept in an internal list per
render that a future diagnostics API can read; `PdfImageSource` (see *Using As An Embedded Image*) and the `canvasnet`
tool and viewer already report them. `PdfDocument` throws **only** for the five fail-closed cases: a missing or wrong
password, an exhausted limit (a decompression bomb, excessive nesting, or an operation, glyph, image, shading or
path-segment budget, which counts the whole render including nested pattern and mask content), a file that cannot be
opened at all, a document with no usable pages, and a page index that does not exist; every other defect is tolerated.
`Render` interprets a page's content stream, painting real path geometry, device color (`rg`/ `g`/`k`/`cs`/`sc` and
related operators, including `/Pattern`-color-space shading and tiling pattern fills/strokes - axial/radial/mesh
(`/ShadingType 2`-`7`) shading patterns driven by `/FunctionType 0` (including multi-input), `2`, `3` and `4`
(PostScript calculator) functions, and colored/uncolored (`/PaintType 1`/`2`) tiling patterns rendering a repeating
tile), placed image XObjects (`Do`), and text shown with a (`Tf`/`Td`/`Tj` and the other `BT`/`ET` text operators) in
simple `/TrueType` and `/Type1` (embedded classic or Type 1C), composite `/Type0` (`/Identity-H` with a `/CIDFontType2`
or `/CIDFontType0` descendant) and procedure-painted `/Type3` fonts onto the returned `Surface`. A font with an embedded
font program (`/FontDescriptor` `/FontFile`, `/FontFile2` or `/FontFile3`) is always used directly; a font with no
embedded font data is instead automatically substituted, fully silently (no new API, no "fallback occurred" indicator):
first with the closest-matching font actually installed on the host operating system (matched by family name and
bold/italic/serif/fixed-pitch style), and, when nothing on the host machine matches, with a Liberation
Sans/Serif/Mono font from the DemaConsulting.Fonts packages that the `DemaConsulting.CanvasNet` package depends on, and
which is therefore always available. A
recognized Standard-14 name (`Helvetica`, `Times-Roman`, `Courier`, and their bold/italic variants, and so on) is
classified by a fixed, built-in table; any other non-embedded font's style is derived from its `/FontDescriptor`
flags/weight/angle. `Symbol` and `ZapfDingbats` (matched by exact `/BaseFont` name) instead resolve via a dedicated
Noto substitute font: `Symbol` tries Noto Sans (Greek letters and general symbols), then
Noto Sans Math (mathematical operators), then Noto Sans Symbols 2 (Private-Use-Area-adjacent/rare
symbols), then Noto Sans Symbols (angle brackets), in that priority order; `ZapfDingbats` tries
Noto Sans Symbols 2 and then Noto Sans Symbols (arrows, circled digits, and crosses) - using the
Symbol/ZapfDingbats built-in encoding (PDF 32000-1 Appendix D) rather than treating them like any other Latin-text font.
Together these fonts cover every mapped codepoint of both encodings (163 for Symbol, 202 for ZapfDingbats). Zapf
Dingbats glyph names (`a1`-`a206`, Adobe's published glyph list) are also resolved in an `/Encoding/Differences` array,
for any font. Any other font whose `/FontDescriptor` marks it as a symbolic, non-Latin-text glyph set is never
substituted this way, since a symbol/dingbat glyph set with no substitute has no meaningful generic-family
equivalent - its text is not drawn (and noted as `pdf-font-symbolic-not-embedded`), exactly as for a font program that
cannot be loaded, rather than being painted with an unrelated font. A character that neither the matched font nor the
Liberation Sans covers (for example `∝`, U+221D, via `/Differences /uni221D`) is then taken from the rest of the
standard font chain of DemaConsulting.Fonts (Noto Sans, Noto Sans Math, Noto Sans Symbols and Symbols 2, and the
monochrome Noto Emoji; an addition to the candidate list of a
non-embedded, non-Symbol font; the first font that covers the character wins) instead of painting the font's
missing-glyph box; a character nothing covers still paints it, silently. A shading pattern's `/Extend` is honored per
end (PDF 32000-1 §8.7.4.5.2): an extended end repeats its end color beyond the defining geometry, while a non-extended
end (the default) paints nothing past it; stitching-function boundaries render as sharp transitions, and a mesh
shading's `/Function` is applied to the interpolated parametric value (through a 4096-entry color table whose entries
are each converted from the function output at their exact parameter, so nonlinear color spaces are converted after
evaluation). A function-less mesh in `/CalGray`, `/CalRGB` or `/Lab` interpolates the vertex components in that space
and converts per pixel; other mesh color spaces (including `/DeviceCMYK`, `/Separation`, `/DeviceN`) convert each vertex
first and blend the RGB result, an approximation. Axial and radial shadings convert up to 256 samples exactly and blend
only between adjacent samples (within about 3 color levels of direct conversion for `/Lab`). A non-integral `/N` of an
`/ICCBased` space or `/Hival` of an `/Indexed` space is rejected as malformed. The `sh` operator and generic path
clipping (`W`/`W*`) are supported. A clip made only of axis-aligned rectangles (including the union of several) is
applied geometrically, so a fill or image whose edge coincides with a clip edge keeps its full ink; any other clip is
applied as an antialiased coverage mask. Placed images are resampled once to the device window they cover (area
averaging when shrinking, bicubic when enlarging), so thin features such as one-pixel rules are attenuated rather than
dropped. An image's `/Mask` color-key array (ranges compared against the raw samples in the image's own
`/BitsPerComponent` units, or the palette index for an `/Indexed` image) makes the matching pixels transparent (an
`/SMask` takes precedence; a malformed array is ignored; a `/Mask` stencil-mask stream and `/Matte` are not consulted;
the color key is applied to images decoded from raw samples - uncompressed or through the `FlateDecode`, `LZWDecode`,
ASCII and `RunLengthDecode` filters - and is ignored, so the image renders unmasked, for `DCTDecode`, `JPXDecode`,
`CCITTFaxDecode` and `JBIG2Decode` images), and a PNG predictor (`/Predictor 10`-`15`) honors the filter-type tag byte
at the start of every row. `CCITTFaxDecode` images are decoded as Group 4 (`/K` below 0) and Group 3, one-dimensional
(`/K 0`) and mixed one- and two-dimensional (`/K` above 0), with `/Columns`, `/Rows` (or the rows the data holds, up to
the image's `/Height`, when it is absent), `/EndOfLine`, `/EncodedByteAlign`, `/EndOfBlock`, `/BlackIs1` and
`/DamagedRowsBeforeError` (with `/EndOfLine true`, a damaged Group 3 row within the limit is replaced by the row above,
found by resynchronizing at the next `EOL`, and noted; any other damage skips the image, noted as malformed).
`JBIG2Decode` images (also with `/JBIG2Globals`, as stencil masks and as inline images) are decoded when they use
generic regions, symbol dictionaries and text regions (arithmetic or Huffman coded, with refinement) or refinement
regions, which covers the lossless encoders and the text-mode (symbol-coded) encoders of scanned documents, including
the symbol dictionaries that a document shares through `/JBIG2Globals`; a page that uses pattern dictionaries and
halftone regions is not drawn, and the note names the segment type it needs (for example
`JBIG2 segment type 16 (pattern dictionary) is not supported.`). The declared `/Width` and `/Height` bound the decode.
Device, `/CalGray`, `/CalRGB`, `/Lab`, `/ICCBased`, `/Indexed`, `/Separation`, `/DeviceN` and `/Pattern` color spaces
are supported; `/CalGray`, `/CalRGB` and `/Lab` color spaces are converted to sRGB through a CIE XYZ pipeline.
`/ICCBased` spaces are resolved by their `/N` component count (or a matching `/Alternate`); the ICC profile data itself
is not applied. An image in a `/Lab` color space with an explicit `/Decode` array is not drawn (noted with feature
`pdf-image-lab-decode`). `/Separation` and `/DeviceN` colors (operators, images, `/Indexed` palettes and shadings) are
evaluated through their tint-transform function (types 0 including multi-input, 2, 3 and 4 PostScript calculator, under
hard resource limits) and converted via the alternate space; `/None` colorants paint nothing, and an alternate that is
itself Pattern/Indexed/Separation/DeviceN is unsupported, so nothing is painted with that color space. A multi-component
`/DeviceN` image has a bounded per-image tint-evaluation budget; an image whose distinct pixels would exceed it is not
drawn (noted with feature `pdf-image-tint-budget`). ICC profile data is never applied - only `/N`/`/Alternate` are
used - and this is silent (nothing is noted). The `gs` operator applies a named `/ExtGState` entry: the constant
opacities `/ca` (fills, text, images, shadings and patterns) and `/CA` (strokes), clamped to 0-1 and saved and restored
by `q`/`Q`; the blend mode `/BM` (a name, or an array of which the first recognized name is used) with all of
`Normal`/`Compatible`, `Multiply`, `Screen`, `Overlay`, `Darken`, `Lighten`, `ColorDodge`, `ColorBurn`, `HardLight`,
`SoftLight`, `Difference`, `Exclusion`, `Hue`, `Saturation`, `Color` and `Luminosity` (an unknown name means `Normal`);
and the line parameters `/LW`, `/LC`, `/LJ`, `/ML` and `/D`. A malformed entry, or a name with no `/ExtGState` entry, is
ignored without an error. **Transparency groups**: a Form XObject whose `/Group` dictionary has `/S /Transparency` is
rendered into a separate transparent layer, clipped to its `/BBox`, and composited onto the page (or the enclosing
group) as one object with the `/ca` opacity and `/BM` blend mode in effect where the form is drawn; inside the group the
opacity and blend mode start at 1 and `Normal`, and groups may nest. Overlapping content in a group therefore does not
show through itself. Every group is treated as isolated and non-knockout and blending happens in device RGB, so the `/I`
(non-isolated), `/K` (knockout) and `/CS` entries are accepted but not honored, and a page-level `/Group` is ignored. A
Form XObject without a transparency `/Group` is painted directly onto the page, and every Form XObject, group or not, is
clipped to its `/BBox` (a missing or malformed `/BBox` adds no clip). **Soft masks**: an ExtGState `/SMask` dictionary
with `/S /Luminosity` or `/S /Alpha` and a `/G` transparency-group form multiplies the alpha of everything painted while
it is in effect - fills, strokes, text, images, shadings, patterns and groups - by the mask value, on top of the
`/ca`/`/CA` opacity and the blend mode. The mask group is rendered under the matrix current when the `gs` ran (not at
paint time), the mask is saved and restored by `q`/`Q`, and `/SMask /None` clears it. A luminosity mask is the
`0.30 R + 0.59 G + 0.11 B` luminosity of the group composited over its `/BC` backdrop color (in the group's color space,
black by default), which also fills the area outside the group's `/BBox`; an alpha mask is the group's alpha and is zero
outside it. An optional `/TR` transfer function (type 0, 2, 3 or 4) is applied; `/Identity` or a function that cannot be
evaluated means no transfer. A malformed mask dictionary (unknown `/S`, missing or non-Form `/G`) is ignored and treated
as no mask. **Transparency limitations**: a knockout (`/K`) mask or group renders as non-knockout, and a non-isolated
one (`/I false`) as isolated, and masks are evaluated in device RGB; the other ExtGState entries (`/AIS`, overprint,
transfer functions, `/Font`) are ignored. **Documented scope boundaries**: function-based shadings (`/ShadingType 1`)
and `JBIG2Decode` images that need pattern dictionaries or halftone regions are not drawn (each is skipped and noted as
an unsupported feature) rather than being mis-rendered; `/UserUnit`, annotations and AcroForms are not rendered or
applied. **Inline images**: an inline image (`BI ... ID ... EI`) is painted exactly like an image XObject, with every
color space, bit depth, filter and `/Decode` an XObject supports; a color space named by the image resolves against the
resources of the content that draws it (the page, a Form, a pattern cell or a Type 3 glyph procedure), an `/SMask` is
not allowed inline and is ignored, `JPXDecode` is not allowed inline, and an inline image that cannot be read (too
little data, an unknown color space name) is skipped and noted. **Stencil masks**: an image mask (`/ImageMask true`, as
an image XObject or an inline image) is painted with the current fill color or pattern through its 1-bit samples (a
sample of 0 paints, or 1 with `/Decode [1 0]`), with the fill opacity, blend mode, soft mask and clip in effect, so
scanned text, bitmap Type 3 fonts and stencil-drawn graphics take the color of the surrounding content. Stencils are
resampled like other images (`/Interpolate` is not consulted), and any 1-bit filter works (Flate and LZW with
predictors, `RunLengthDecode`, CCITT Group 3 and 4, JBIG2). A stencil with a `/ColorSpace`, a `/BitsPerComponent` other
than 1 or too little data is skipped and noted.

```csharp
using var doc = PdfDocument.Open("file.pdf");
var info = doc.GetPageInfo(0);
using var surface = doc.Render(0, info.Width, info.Height);
```

#### PdfDocument Methods

##### PdfDocument.Open(Stream stream, string? password = null)

```csharp
public static PdfDocument Open(Stream stream, string? password = null)
```

Reads the entirety of an open, readable stream into an in-memory buffer and parses it into a new
`PdfDocument`. Does not take ownership of, and does not dispose, the caller's `stream`.

The optional `password` parameter defaults to `null`. A `null` or empty password opens a document whose **empty password
works as either the user password or the owner password** (so a document protected only by an owner password or by
permission flags opens without a password). A non-empty password is tried first as the **user password**, then - if that
does not authenticate - as the **owner password** (ISO 32000-1 Algorithm 3 for RC4/AES-128 documents; the owner-password
variant of ISO 32000-2 Algorithm 2.A for AES-256/R5/R6 documents). Decryption (RC4 40-128 bit, AES-128, AES-256 R5/R6)
is performed by PdfKit. A password that is not valid for the document's encryption revision (for example one with
characters PdfKit cannot encode) simply fails to authenticate.

**Exceptions:**

- `ArgumentNullException`: Thrown when `stream` is null.
- `InvalidDataException`: Thrown when the stream does not contain a PDF PdfKit can open (it is not a PDF, or its
  structure cannot be read even after repair), or when the document has no usable pages (a page tree that lists no page,
  or that declares or lists pages of which none can be read, a file cut off before its page tree, or a page tree that
  cannot be read at all; a tree that loses only some of its pages opens with the pages that can be read). The no-pages
  case is told apart from the others by the stable code `pdf-no-pages` in the exception's `Data` under the key `"Code"`
  (`exception.Data["Code"] as string == "pdf-no-pages"`), so a host can say "the document has no pages" instead of "the
  document is unreadable" without parsing the message; the other failures carry no code.
- `UnsupportedImageFeatureException`: Thrown when the document is encrypted and cannot be opened: the document requires
  a password and none (or only an empty one) was supplied (feature `pdf-encrypted-password-required`), a supplied
  `password` does not authenticate as either the user or the owner password (feature
  `pdf-encrypted-incorrect-password`), or the security handler is not supported (feature `pdf-unsupported`). A document
  encrypted with the Standard security handler and an empty user or owner password - the vast majority of
  "owner password"/permission-restricted real-world PDFs - opens and renders
  normally with `password` left at its default `null`; its permission flags are not enforced (this
  library only ever reads for rendering, so copy/print restrictions do not apply).

##### PdfDocument.Open(string path, string? password = null)

```csharp
public static PdfDocument Open(string path, string? password = null)
```

Opens its own internal `FileStream` for the file at `path`, reads it fully, closes that stream
synchronously within `Open` (mirroring `PngCodec.Load(string)`'s open/consume/close pattern), then
parses the buffered content identically to the `Stream` overload above, with the same `password`
parameter and semantics.

**Exceptions:**

- `ArgumentNullException`: Thrown when `path` is null.
- `ArgumentException`: Thrown when `path` is an empty or whitespace-only string.
- `InvalidDataException`: Thrown for the same conditions as `Open(Stream, string?)`.
- `UnsupportedImageFeatureException`: Thrown for the same reasons as `Open(Stream, string?)`.

##### PdfDocument.Open(DemaConsulting.PdfKit.PdfDocument document)

```csharp
public static PdfDocument Open(DemaConsulting.PdfKit.PdfDocument document)
```

Wraps a PdfKit document you have already opened, so a file that you also read with PdfKit (for text extraction, for
example) is parsed once, and PdfKit and this package can never disagree about whether it is readable or how many pages
it has. The returned `PdfDocument` renders the pages of `document`; **it does not own it**: `Dispose` leaves `document`
open, and you dispose it yourself, after you have finished with the returned instance. Page numbers are zero-based like
everywhere else in this class, and page `i` is PdfKit's `document.Pages[i]`. The page list is read once, so pages added
to or removed from `document` afterwards are not reflected. PdfKit's rule of one thread per document applies: do not use
`document` while a render is running.

**Exceptions:**

- `ArgumentNullException`: Thrown when `document` is null.
- `ObjectDisposedException`: Thrown when `document` has been disposed.
- `InvalidDataException`: Thrown when the document has no usable pages (with `Data["Code"]` `pdf-no-pages`, see
  `Open(Stream, string?)`).

##### PdfDocument.PageCount

```csharp
public int PageCount { get; }
```

The total number of pages in the document's page tree.

**Exceptions:**

- `ObjectDisposedException`: Thrown when accessed after `Dispose()` has been called.

##### PdfDocument.GetPageInfo(int pageIndex)

```csharp
public PdfPageInfo GetPageInfo(int pageIndex)
```

Returns the specified page's displayed (rotation-adjusted) width/height, plus its normalized
clockwise rotation (0/90/180/270). The size is that of the page's `/CropBox` clipped to its `/MediaBox` (the media box
when there is no crop box), swapped when rotation is 90 or 270; `/UserUnit` is not applied. A leaf page inherits
`/MediaBox`/`/CropBox`/`/Rotate` from its page-tree ancestors when it does not declare its own. A page whose
`/MediaBox` is missing, is not a rectangle of four numbers, or is empty (no width or no height) is reported as US
Letter, 612 x 792 points, and the crop box rule is applied to that; it can be rendered like any other page.

**Exceptions:**

- `ArgumentOutOfRangeException`: Thrown when `pageIndex` is negative or `>= PageCount`.
- `ObjectDisposedException`: Thrown when called after `Dispose()` has been called.

##### PdfDocument.Render(int pageIndex, int width, int height, PdfRenderOptions? options = null)

```csharp
public Surface Render(int pageIndex, int width, int height, PdfRenderOptions? options = null)
```

Returns a new `Surface` of the caller-specified `width` x `height` for the given page, cleared to
`options.BackgroundColor` (opaque white by default, when `options` is `null`) and then painted
with the page's interpreted content-stream geometry (path construction/painting with real device
color, placed image XObjects, and text shown with a resolved font - `/TrueType`, `/Type1`, `/Type0` (`/Identity-H`)
or `/Type3`; an embedded font program is used directly and a non-embedded simple font is automatically substituted,
see *PdfDocument* above). A page with no
`/Contents` simply returns the cleared, unpainted background surface. The `width`/`height` used
is exactly as given - it is not clamped or derived from the page's own crop box size. To
reproduce the pre-`PdfRenderOptions` fully transparent background, pass
`new PdfRenderOptions { BackgroundColor = new(0, 0, 0, 0) }`.

**Exceptions:**

- `ArgumentOutOfRangeException`: Thrown when `pageIndex` is negative or `>= PageCount`, or when
  `width` or `height` is less than 1 or greater than `Surface.MaxDimension` (8192); the exception names the argument
  and the limit.
- `InvalidDataException`: Thrown for an exhausted limit (an operation, glyph, image, shading or path-segment budget
  across the page and its nested content, excessive graphics-state or form nesting, or a decompression bomb) and when
  PdfKit cannot interpret the page at all. For an exhausted limit the `InnerException` is a `PdfRenderLimitException` (a
  public, sealed type whose `Code` is `pdf-render-limit-exceeded`), so test
  `ex.InnerException is PdfRenderLimitException` to tell a spent limit from a document that cannot be read. An object
  this library's own readers cannot read (an image, color space, function, shading, pattern, embedded font program or
  soft mask) does **not** throw, and neither does malformed content that PdfKit tolerates - a bad operator or operand
  list, an undefined font or XObject name, a damaged filter stream, a malformed font dictionary, a self-referencing
  form: the defective part is skipped and the rest of the page is rendered.
- `ObjectDisposedException`: Thrown when called after `Dispose()` has been called.

##### PdfDocument.Render(int pageIndex, float dpi, PdfRenderOptions? options = null)

```csharp
public Surface Render(int pageIndex, float dpi, PdfRenderOptions? options = null)
```

Convenience overload of `Render(int, int, int, PdfRenderOptions?)` for the common "render at a
given resolution" case: reads `GetPageInfo(pageIndex)`'s rotation-adjusted width/height (in
points, 1/72 inch), scales both by `dpi / 72`, rounds to the nearest pixel, and renders at that
size - preserving the page's own aspect ratio, unlike the four-argument overload, and forwarding
`options` unchanged. Use `Render(int, int, int, PdfRenderOptions?)` directly instead when
independent X/Y scaling (non-square pixels, or an exact pixel size regardless of aspect ratio) is
needed.

A surface is at most `Surface.MaxDimension` (8192) pixels on a side. The size is exactly this. With `W` and `H` the
rotation-adjusted page width and height in points (`GetPageInfo`), `M` = 8192, `w = W * dpi / 72`, `h = H * dpi / 72`,
and `longest = max(w, h)`: when `longest > M`, both `w` and `h` are multiplied by `M / longest`, so the page is scaled
down uniformly, the longer side is exactly 8192 pixels, and the aspect ratio is kept. The final size is
`width = clamp(round(w), 1, M)` and `height = clamp(round(h), 1, M)`, where `round` rounds to the nearest integer and a
half rounds away from zero; the short side is therefore at least 1 pixel (a very thin page gets a one-pixel side). For
example, a 4000 x 400 point page at 150 dpi gives `w = 8333.33` and `h = 833.33`, which are scaled by `8192 / 8333.33`
to 8192 x 819.2 and rounded to 8192 x 819 pixels. The width and height of the returned surface show the scale that was
actually used, so compare them with `GetPageInfo` when the exact resolution matters.

**Exceptions:**

- `ArgumentOutOfRangeException`: Thrown when `pageIndex` is negative or `>= PageCount`, or when
  `dpi` is not a positive, finite number. A page that is too large for the resolution does not throw.
- Also throws every other exception `Render(int, int, int, PdfRenderOptions?)` can throw.

##### PdfDocument.Dispose()

```csharp
public void Dispose()
```

Releases the document's in-memory buffer and parsed state. Idempotent - safe to call more than
once. Every other public member throws `ObjectDisposedException` once called.

### PdfImageDecoder

`PdfImageDecoder` decodes **one image of a PDF page into a file** - a PNG, or the image's own JPEG bytes - without
rendering the page. PdfKit lists the images of a page (`PdfImageExtractor`: image XObjects and inline images) but never
decodes pixels; `PdfImageDecoder.Decode` takes one such `PdfPageImage` and the PdfKit `PdfDocument` it came from (which
resolves palettes, ICC profiles, function streams and masks), and runs the same decoders the page renderer uses.
PdfKit's `PdfDocument` and `PdfPageImage` types are therefore part of this package's public API (the two packages'
versions are tied together).

```csharp
public static PdfImageDecodeResult Decode(
    DemaConsulting.PdfKit.PdfDocument document,
    DemaConsulting.PdfKit.PdfPageImage image,
    PdfImageDecodeOptions? options = null,
    CancellationToken cancellationToken = default)
```

**It never throws for content.** A filter, color space or bit depth it cannot handle, corrupt data, an exceeded limit
and a PdfKit error while resolving the image's objects come back as a result with a `Status`, a stable `ReasonCode` and
a plain-language `Reason`; only a `null` argument (`ArgumentNullException`) and a canceled token
(`OperationCanceledException`) throw. This differs on purpose from `PdfDocument.Render`.

**The result** (`PdfImageDecodeResult`) has a `Status` (`Decoded`: a PNG; `Passthrough`: the original JPEG bytes;
`Unsupported`; `Invalid`; `TooLarge`), `Data` (the complete file, `null` for a failure), `MediaType` (`image/png` or
`image/jpeg`), the `Width` and `Height` of the produced image, `ReasonCode` and `Reason`, and `Conversions`: a list of
`PdfImageConversion` (a stable `Code` and a `Text`) for every change that was made to deliver the image.

`Reason` is a plain-language, single-line sentence that **always ends with a period**; its wording can change between
versions, so match on `ReasonCode` and show `Reason` to people. The reason codes are stable: a code is never renamed or
reused for another cause.

| Reason code | Meaning |
| --- | --- |
| `unsupported-filter` | an image filter with no decoder (`Foo is not supported.`) |
| `unsupported-color-space`, `unsupported-bit-depth` | a color space or bit depth that cannot be handled |
| `unsupported-jpeg` | a non-baseline JPEG encoding (12-bit, arithmetic-coded, lossless, hierarchical) |
| `unsupported-jpx` | an unsupported JPEG 2000 feature |
| `unsupported-jbig2` | a JBIG2 pattern dictionary or halftone region (named in the reason), or a file header |
| `unsupported-feature` | any other unsupported feature |
| `invalid-image-data`, `invalid-pdf-data` | malformed or short image data, or an object PdfKit could not read |
| `invalid-compressed-data` | the image's `FlateDecode` data is corrupt (not a valid zlib stream) |
| `document-disposed` | the PdfKit document has been disposed |
| `image-too-large`, `limit-exceeded`, `out-of-memory` | over `MaxPixels`, a limit was spent, or too little memory |

A PDF with no usable page never reaches the decoder: `PdfDocument.Open` reports it with the stable code `pdf-no-pages`
(in the exception's `Data["Code"]`, see *PdfDocument.Open*).

| Conversion code | Meaning |
| --- | --- |
| `cmyk-to-rgb` | CMYK colors converted to RGB |
| `cie-to-srgb` | CalGray, CalRGB or Lab colors converted to sRGB |
| `tint-transform-to-rgb` | Separation or DeviceN colors converted through the tint transform |
| `icc-profile-not-applied` | an ICC profile was approximated by its alternate or device space |
| `icc-profile-dropped` | an ICC profile was lost because the JPEG was passed through |
| `bit-depth-reduced` | 16-bit samples were reduced to 8 bits |
| `stencil-drawn-black` | a stencil mask (`/ImageMask true`) was drawn black on transparent |
| `mask-scaled` | a mask was scaled to the image's pixel grid |
| `matte-removed` | a soft mask's `/Matte` color was removed from the image |
| `soft-mask-ignored`, `mask-ignored` | a mask could not be read and was left out |
| `color-key-mask-ignored` | a color key on JPEG 2000 or CCITT data cannot be applied |
| `ccitt-damaged-rows-repaired` | damaged CCITT rows, within `/DamagedRowsBeforeError`, were replaced by the row above |
| `jpeg-colorspace-ignored` | the JPEG's components do not match `/ColorSpace`; its own were used |

**Passthrough rule.** With `AllowJpegPassthrough` (the default) the image's own `DCTDecode` bytes are returned
unchanged, as `image/jpeg`, only when that is faithful on its own: `DCTDecode` is the only image filter, there is no
`/Decode` inversion, `/SMask`, `/Mask` or `/SMaskInData`, the color space is DeviceGray, DeviceRGB or ICCBased with `/N`
1 or 3, the JPEG is baseline or progressive 8-bit data (a CMYK or YCCK JPEG is never passed through), and, for a JPEG
without an Adobe marker, a `/ColorTransform` decode parameter does not differ from what a viewer of the file assumes
(YCbCr, or RGB for the identifiers `R`, `G`, `B`); with an Adobe marker the marker decides and the parameter is
ignored. The JPEG's frame size must equal `/Width`
and `/Height`. Otherwise the image is decoded to a PNG. JPEG 2000 is always decoded to a PNG (`image/jp2` is not
readable by most consumers).

**CMYK, YCCK and RGB-component JPEG.** These decode to a PNG like any other JPEG. The color transform is decided in
this order: the Adobe `APP14` marker's transform byte (`0` none, `1` YCbCr, `2` YCCK), with `/DecodeParms
/ColorTransform` then ignored (the PDF specification lets the marker win); otherwise `/ColorTransform` (`0` none, `1`
YCbCr, or YCCK for four components); otherwise three components are RGB when identified `R`, `G`, `B` and YCbCr when
not, and four components are CMYK. CMYK samples are used as stored: Adobe
JPEGs store them inverted, which PDF producers undo with `/Decode [1 0 1 0 1 0 1 0]` (honored; without it the stored
samples are taken as they are). The result is converted through the image's color space (`DeviceCMYK`, `ICCBased`
with `/N` 4, or a four-component `Separation`/`DeviceN`), reporting `cmyk-to-rgb`; a color space with another component
count is replaced by `DeviceCMYK` and reported as `jpeg-colorspace-ignored`. The page renderer draws them the same way.

**Options** (`PdfImageDecodeOptions`): `AllowJpegPassthrough` (default `true`); `ApplyMasks` (default `true`: soft masks
with `/Matte`, explicit `/Mask` streams, `/Mask` color keys and JPEG 2000 `/SMaskInData` become the PNG's alpha channel;
`false` delivers the image opaque); `MaxPixels` (`null`, the default, is 8192 x 8192 = 67,108,864 pixels; an image or
mask with more pixels is `TooLarge`).

**Large images.** `MaxPixels` is the one limit you control, and it limits the pixel *count*, not the width or height: an
image of 9000 x 1, 1 x 9000 or 20000 x 14000 pixels decodes, in any color space and with its masks, as long as its pixel
count is within `MaxPixels` (`new PdfImageDecodeOptions { MaxPixels = 400_000_000 }` for the last one). The renderer's
limit of 8192 pixels per side applies to drawing a page, not to decoding one image, which never draws on a surface. The
PNG is written row by row; the memory a decode needs is a few times `MaxPixels` in bytes (the decoded image is held at
four bytes per pixel, plus its samples and a mask's pixels), so set the limit to what the host can afford. One decoded
image can never exceed 536,870,897 pixels, whatever `MaxPixels` is. A PNG wider or taller than 8192 pixels is a valid
PNG file, but `PngCodec.Load` refuses it (read its size with `PngCodec.GetInfo`).

**Determinism and threads.** For one version of this library and one .NET runtime the same input gives byte-identical
output (fixed PNG settings, no timestamps). The compressed PNG bytes may differ across .NET versions or platforms,
because the PNG encoder uses the runtime's zlib: deduplicate and golden-test on the decoded pixels (or the passthrough
bytes), not on the PNG file bytes. The class is stateless: concurrent calls on different PdfKit documents are safe;
calls on the same document follow PdfKit's rule of one thread per document. The decoder never disposes or modifies the
document.

**Not supported:** `JBIG2Decode` images that use pattern dictionaries or halftone regions
(reported as `unsupported-jbig2`), a CCITT or JBIG2 image in a multi-component color space,
12-bit, arithmetic-coded, lossless and hierarchical JPEG data (reported as `unsupported-jpeg`), and a full ICC
transform (the profile's `/Alternate` or `/N` is used).

### Using As An Embedded Image

`PdfImageSource` is the image source of this package for `.pdf` files. With it a document that links to a PDF file draws
**page 1, or the page the fragment of the link names** (`report.pdf#page=3`, counted from 1), through a
`FolderImageResolver` of the core package (or `CanvasNetViewer.CreateImageResolver` of the Viewer package). The page is
fitted, without distortion, inside the size of its placement (its natural size is the displayed page size of that page
at 96 dots per inch) over a transparent background. The source implements `IFragmentImageSource` and declares `page`; a
page that does not exist is reported as `image-page-out-of-range` and a value that is not a whole number from 1 as
`image-fragment-invalid` (nothing is drawn), and any other parameter is the warning `image-fragment-unknown-parameter`
(see the core user guide, *Linked Images*). The page is drawn as well as it can be: an object the PDF library cannot
read (an image with an unsupported filter, an embedded font that cannot be loaded, a shading or pattern it cannot
evaluate, a soft mask) is left out and the rest of the page is still drawn, and each such object is reported as a note
of the page in `ImageSourceResult.Diagnostics` (with the 1-based `Page`): an unsupported feature is an `Unsupported`
note whose `Code` is the feature (for example `pdf-image-bitdepth-3`), and malformed data is a `Warning` note with the
code `pdf-{kind}-malformed` (`kind` is `font`, `image`, `image-mask`, `shading`, `pattern`, `color-space`, `soft-mask`
or `group`). With `ImageSourceRequest.ThrowOnUnsupportedFeature` the source throws `UnsupportedImageFeatureException`
after drawing, at the first unsupported feature; malformed data is never an error. A missing or wrong password, a file
that cannot be opened, a document without pages and an exhausted limit still throw.

```csharp
// An SVG document that links to files of this kind, drawn through the resolver
var resolver = new FolderImageResolver("assets", [new PdfImageSource()]);
var options = new SvgLoadOptions { ImageResolver = resolver };
using var surface = SvgCodec.Load("assets/diagram.svg", 800, 600, fonts: null, options);
```

## Examples

### Example 19: Rendering a PDF Page

```csharp
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Pdf;

using var pdf = PdfDocument.Open("document.pdf");
Console.WriteLine(pdf.PageCount);

// Render the first page at 150 DPI onto a transparent background.
var options = new PdfRenderOptions { BackgroundColor = new Rgba32(0, 0, 0, 0) };
using var page = pdf.Render(0, 150f, options);
PngCodec.Save(page, "page1.png");
```

### Example 83: Extracting the Images of a PDF Page

```csharp
using DemaConsulting.CanvasNet.Pdf;
using Kit = DemaConsulting.PdfKit;

// Open the file once with PdfKit and list the images of the first page
using var document = Kit.PdfDocument.Open(File.ReadAllBytes("document.pdf"));
var images = Kit.PdfImageExtractor.Extract(document.Pages[0]);

for (var i = 0; i < images.Count; i++)
{
    // Decode never throws for content: check the status instead
    var result = PdfImageDecoder.Decode(document, images[i]);
    if (result.Data is null)
    {
        Console.WriteLine($"image {i + 1} could not be delivered: {result.Reason} ({result.ReasonCode})");
        continue;
    }

    var extension = result.MediaType == "image/jpeg" ? "jpg" : "png";
    File.WriteAllBytes($"image-{i + 1}.{extension}", result.Data);
    foreach (var conversion in result.Conversions)
    {
        Console.WriteLine($"image {i + 1}: {conversion.Text}");
    }
}

// The same open document can also render the page: page indices are zero-based, as in PdfKit
using var pdf = PdfDocument.Open(document);
using var page = pdf.Render(0, 96f);
```

### Example 42: Drawing a PDF Page in a Pandoc Document

The Pandoc filter `docs/filters/canvasnet.lua` draws one page of a `.pdf` file; `page` counts from 1 and `dpi` sets the
resolution. The page below is the original `docs/images/showcase/mesh-shading.pdf` of this repository, a copy of a
hand-authored test fixture. This guide is compiled with PrintMark, which has CanvasNet built in and draws the page at
its own resolution, so the picture below is written without `dpi`.

```markdown
![A PDF page with mesh shading](mesh-shading.pdf){page=1 dpi=96 width=40%}
```

![A PDF page with mesh shading](mesh-shading.pdf){page=1 width=40%}
