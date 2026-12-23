# System Design

This document provides the system-level design for CanvasNetPdf.

![CanvasNetPdf Structure](CanvasNetPdfView.svg)

## Architecture

CanvasNetPdf is a .NET library providing PDF page-rendering support, distributed as its own
NuGet package (`DemaConsulting.CanvasNet.Pdf`, namespace `DemaConsulting.CanvasNet.Pdf`),
independent of, but depending on, the core `CanvasNet` system (its own separate package,
`DemaConsulting.CanvasNet`) and on the PdfKit Shared Package (`DemaConsulting.PdfKit.Core`) — see the
Dependencies section below. The system consists of two implemented units:

- **PdfDocument** (namespace `DemaConsulting.CanvasNet.Pdf`, folder
  `src/DemaConsulting.CanvasNet.Pdf/`, flat — no further nesting): a PDF page-rendering codec that opens a
  PDF document once through PdfKit (or wraps a PdfKit document the caller already opened) and reports its page
  count/size/rotation, then rasterizes a requested page into a
  `DemaConsulting.CanvasNet.Canvas.Surface` pixel buffer. See *PdfDocument Unit Design*
  (`canvas-net-pdf/pdf-document.md`).
- **PdfImageDecoder** (same namespace and folder): a public static class that decodes one image PdfKit lists on a page
  (an image XObject or an inline image) into a PNG file, or passes faithful JPEG bytes through, running the pixel
  pipeline `PdfDocument` paints images with and reporting every problem as a result instead of an exception. See
  *PdfImageDecoder Unit Design* (`canvas-net-pdf/pdf-image-decoder.md`).

`CanvasNetPdf` is modeled as its own top-level software system (rather than as a further unit of
the `CanvasNet` system's `Codecs` subsystem) because it is distributed as its own
independently-versioned NuGet package — per `software-items.md`'s rule that a software package
contains exactly one software system, a system whose entire content ships in a distinct package
must itself be modeled as a distinct system, not folded into the package it depends on.
`CanvasNetPdf` contains two units that are peers (the decoder runs the document unit's image pipeline through a
host instance, and neither is a part of the other), so no Subsystem tier is interposed between the system and its
units, mirroring `CanvasNetSvg`'s own flat precedent (see
*CanvasNetSvg System Design*, `docs/design/canvas-net-svg.md`).

**Division of labor.** PdfKit is the only PDF parser. It opens the file (every cross-reference form, with repair of
damaged files), reads the page tree, decrypts the document, decodes the stream filters, interprets content streams and
resolves font dictionaries. CanvasNetPdf adapts PdfKit's content events to its rasterizer and keeps the readers that
turn PDF objects into pixels: color spaces, functions, shadings, tiling patterns, image dictionaries and pixel decoders
(raw samples, `DCTDecode`, `JPXDecode`, `CCITTFaxDecode` Groups 3 and 4, `JBIG2Decode` generic, symbol dictionary, text
and refinement regions), glyph outlines of embedded font programs, font fallback, opacity and blend modes, transparency
groups and soft masks.

**Leniency and fail-closed behavior.** CanvasNetPdf renders whatever can be rendered. It fails closed — with
`InvalidDataException`, `Codecs.UnsupportedImageFeatureException` or `ArgumentOutOfRangeException` — only for the
following exhaustive list of conditions, and tolerates every other defect:

1. a missing or wrong password (and unsupported encryption);
2. an exhausted resource limit (operation count, nesting depth, decoded size, and the render-wide totals of operations,
   glyphs, images, shadings, path segments, content bytes and values and font bytes, which count the page and every
   nested pattern and mask run together);
3. data PdfKit cannot open at all;
4. a document with no usable page;
5. a requested page that does not exist (`ArgumentOutOfRangeException`).

Everything else — a malformed operator or operand list, an unknown operator, an undefined resource, a missing or
malformed font, a damaged stream filter, an unbalanced `Q`, a self-referencing form, a damaged cross-reference table,
and an image, color space, function, shading, pattern, image filter or embedded font program that CanvasNetPdf's own
readers cannot interpret — is skipped and recorded rather than reported as an exception, and the rest of the page is
drawn. The skip is per object: only the one glyph run, image, shading, pattern fill or paint that cannot be read is
left out. Each skip records a note (`PdfRenderNote`: a severity, a code and a message) in an internal list on
`PdfDocument`; `PdfImageSource` surfaces it as `ImageSourceDiagnostic`s, and there is no public notes API on
`PdfDocument`.

**Page size.** A page's size is its `/CropBox` clipped to its `/MediaBox`, the area viewers display, swapped for a
`/Rotate` of 90 or 270; PdfKit owns the clipping (the crop box it reports for a page is already limited to the media
box, and a crop box that does not overlap the media box is ignored), CanvasNetPdf reads that box. A media box that is
missing, invalid or empty is replaced by US Letter (612 by 792 points) and the crop box rule is applied to it.
`PdfPageInfo` reports the size and `Render` maps exactly that region to the surface.

**Encryption.** Documents protected by the Standard security handler (RC4, AES-128, AES-256 R5/R6) are decrypted by
PdfKit. An omitted or empty password opens the document when the empty password works as either the user or the owner
password; a non-empty password is tried as the user password and then as the owner password.

**Current limitations of rendering.** `/Mask` stencil-mask streams, `/Matte`, knockout (`/K`) and non-isolated
(`/I false`) group semantics, a page-level `/Group`, overprint, transfer functions, `/UserUnit` and ICC profile data are
not applied when a page is rendered; function-based shadings (`/ShadingType 1`) are unsupported, so the shading that
needs them is skipped and noted, and so is a `JBIG2Decode` image that uses pattern dictionary or halftone segments
(generic, symbol dictionary, text and refinement regions are decoded); annotations and AcroForms are not rendered.
Inline images are painted like image XObjects, and stencil masks (`/ImageMask true`, image XObjects and inline images)
are painted with the current fill paint (see *Inline Images* and *Stencil Masks* in the *PdfDocument Unit Design*).
`PdfImageDecoder` also applies explicit masks and `/Matte` to the images it extracts (see *PdfImageDecoder Unit
Design*); the page renderer does not.

**Image decoding.** `PdfImageDecoder` is the only part of the system that exposes PdfKit types (`PdfDocument` and
`PdfPageImage`) on its public API, which ties the versions of the two packages together; this is accepted because PdfKit
is the PDF foundation of the package. It never throws for content (a status, a stable reason code and a reason are
returned instead), shares the renderer's sample, color-space and mask pipeline through a host `PdfDocument` that does
not own the caller's PdfKit document, and is stateless, so concurrent calls on different PdfKit documents are safe.

## External Interfaces

The system exposes its public API to external consumers on two types: the sealed `PdfDocument` class (page rendering)
and the static `PdfImageDecoder` class (single-image decoding, listed after the `PdfDocument` members below, with its
options and result types). The `PdfDocument` members are:

- **PdfDocument.Open(Stream stream, string? password = null)** / **PdfDocument.Open(string path,
  string? password = null)**: Opens a PDF document exactly once, from a stream or a
  file path, buffering the input fully in memory. `Open(Stream, ...)` never takes ownership of
  (or disposes) the caller's stream. `Open(string, ...)` opens, reads, and closes its own
  internal `FileStream` before returning. The optional `password` is consulted only for an
  encrypted document: when `null` or empty, the document opens if the empty password works as the
  user or the owner password; otherwise the password is tried first as the user password,
  then as the owner password. Throws `ArgumentNullException` for a null `stream`/`path`,
  `ArgumentException` for an empty/whitespace-only `path`, `InvalidDataException` for a file that is
  not a readable PDF or has no usable pages (that case carries the stable code `pdf-no-pages` in `Data["Code"]`), and
  `Codecs.UnsupportedImageFeatureException` for an
  encrypted document using an unsupported security handler, or whose correct password was not
  supplied (see *PdfDocument Unit Design* for the exception mapping).
- **PdfDocument.Open(DemaConsulting.PdfKit.PdfDocument document)**: Wraps a PdfKit document the caller has already
  opened, reading its page list once. The wrapper never owns the document: `Dispose` leaves it open, and the caller
  disposes it. Page indices are zero-based and index `i` is PdfKit's `Pages[i]`. Throws `ArgumentNullException` for a
  null document, `ObjectDisposedException` for a disposed one and `InvalidDataException` for a document with no usable
  page.
- **PdfImageDecoder.Decode(PdfKit.PdfDocument document, PdfKit.PdfPageImage image, PdfImageDecodeOptions? options =
  null, CancellationToken cancellationToken = default)**: Decodes one image PdfKit lists on a page into a
  `PdfImageDecodeResult` (a PNG file, or the image's own JPEG bytes when faithful, or a status with a stable reason code
  and reason). Throws only `ArgumentNullException` for a null `document` or `image` and `OperationCanceledException`
  for a canceled token; every content problem is returned in the result. See *PdfImageDecoder Unit Design*
  (`canvas-net-pdf/pdf-image-decoder.md`) for the options, the result, the conversions and the reason codes.
- **PdfDocument.PageCount**: Reports the document's page count. Throws
  `ObjectDisposedException` once the document has been disposed.
- **PdfDocument.GetPageInfo(int pageIndex)**: Reports the given page's display
  (CropBox-based, rotation-adjusted) width/height and normalized effective rotation as a `PdfPageInfo`. Throws
  `ArgumentOutOfRangeException` for `pageIndex < 0 || pageIndex >= PageCount`, and
  `ObjectDisposedException` once disposed.
- **PdfDocument.Render(int pageIndex, int width, int height, PdfRenderOptions? options = null)**: Returns a `Surface` of
  the caller-specified `width`x`height` for the given page, painted with the page's interpreted content (path
  construction/painting with real device color, solid fills or shading/tiling pattern fills, placed image XObjects,
  nested Form XObjects and transparency groups, and shown text drawn from embedded fonts or an automatically substituted
  system font or standard-chain (DemaConsulting.Fonts) fallback font). Validates `pageIndex` the same way as
  `GetPageInfo`, throws `ArgumentOutOfRangeException` naming `width` or `height` and the limit when either is outside 1
  to `Surface.MaxDimension`, tolerates damaged content (see *Leniency and fail-closed behavior*), throws
  `InvalidDataException` or `Codecs.UnsupportedImageFeatureException` for the five fail-closed conditions, and throws
  `ObjectDisposedException` once disposed. An object CanvasNetPdf cannot read is skipped rather than thrown (see
  *Leniency and fail-closed behavior*).
- **PdfDocument.Render(int pageIndex, float dpi, PdfRenderOptions? options = null)**: Convenience overload preserving
  the page's own aspect ratio: reads `GetPageInfo(pageIndex)`'s rotation-adjusted point-space width/height,
  scales both by `dpi / 72`, rounds to the nearest pixel, and delegates to
  `Render(int, int, int, PdfRenderOptions?)`. A page whose longer side would exceed `Surface.MaxDimension` pixels is
  scaled down uniformly so that the longer side fits and the aspect ratio is kept (the returned surface's size shows
  the scale used), and a side is never less than one pixel. Throws `ArgumentOutOfRangeException` for a
  non-positive/non-finite `dpi` (and never for the size of a page).
- **PdfDocument.Dispose()**: Idempotent; releases the buffered document state. No other
  public member may be called afterward without throwing `ObjectDisposedException`.

Each interface, with its direction and format, and its constraints:

- **`PdfDocument.Open(...)`** (Inbound/Outbound; Method call / `PdfDocument` return): Valid PDF stream or path; optional
  `password` for an encrypted document; or an open PdfKit document, which stays owned by the caller.
- **`PdfImageDecoder.Decode(...)`** (Inbound/Outbound; Method call / `PdfImageDecodeResult` return): A PdfKit document
  that is still open and one of its `PdfPageImage` objects; optional options and a cancellation token; one thread per
  PdfKit document.
- **`PdfDocument.PageCount`** (Outbound; Property read / `int` return): Not disposed.
- **`PdfDocument.GetPageInfo(...)`** (Inbound/Outbound; Method call / `PdfPageInfo` return):
  `0 <= pageIndex < PageCount`; not disposed.
- **`PdfDocument.Render(...)`** (Inbound/Outbound; Method call / `Surface` return): `0 <= pageIndex < PageCount`;
  `0 < width, height <= 8192`; not disposed.
- **`PdfDocument.Render(int, float)`** (Inbound/Outbound; Method call / `Surface` return): `0 <= pageIndex < PageCount`;
  `dpi` positive and finite; not disposed.

See *PdfDocument Unit Design* (`canvas-net-pdf/pdf-document.md`) for the adapter and bridge design and every
method's full parameter and exception detail.

## Dependencies

`CanvasNetPdf` depends on the separate `CanvasNet` system (its own package,
`DemaConsulting.CanvasNet`, referenced via a project reference from
`src/DemaConsulting.CanvasNet.Pdf/DemaConsulting.CanvasNet.Pdf.csproj`), specifically:

- The `Canvas` subsystem's `Surface` unit — the content-rendered destination raster `Render`
  returns, and `Rgba32` — the fill/stroke color and decoded image-pixel representation
- The `Codecs` subsystem's shared `UnsupportedImageFeatureException` type — reused, unmodified,
  to signal a well-formed-but-unsupported encrypted-document shape, color space, stream filter,
  pattern/shading shape, function type, or font program (see Risk Control Measures below)
- The `Codecs` subsystem's `JpegCodec`, `Jpeg2000Codec` and `PngCodec` units — decode an image XObject's `DCTDecode`
  (JPEG) and `JPXDecode` (JPEG 2000) data, and encode the PNG files `PdfImageDecoder` delivers
- The `Geometry` subsystem's `PathBuilder`/`Path` — accumulates each painted path and glyph outline
- The `Drawing` subsystem's `PathFiller`/`PathStroker`/`StrokeStyle`/`FillRule`/`LineCap`/
  `LineJoin` — rasterizes each finished path onto the destination `Surface` for every
  path-painting operator and every filled glyph outline
- The `Drawing` subsystem's `Gradient`/`LinearGradient`/`RadialGradient`/`GradientStop` and
  `TilePaint` types — `PathFiller`'s `Gradient` fill overload paints an axial/radial shading pattern built from the
  resolved `/Shading` function(s); its `TilePaint` fill overload paints a tiling pattern's pre-rendered repeating tile
  cell
- The `Fonts` subsystem's `TrueTypeFont` unit — loads an embedded TrueType (`/FontFile2`), classic Type 1
  (`/FontFile`) or Type1C/CFF (`/FontFile3`) program and resolves each shown glyph to an outline
- The `Fonts` subsystem's `FontChain` unit and the `DemaConsulting.Fonts` packages — the installed-font match of
  DemaConsulting.Fonts (an exact family, else the well-known generic families) locates the closest-matching installed
  font (or the Liberation fallback of the standard chain: Liberation, Noto Sans, Noto Sans Math, Noto Sans Symbols and
  Symbols 2, Noto Emoji) when a font declares no embedded font program, and
  `FontChain.Resolve` falls back per character
- `DemaConsulting.PdfKit.Core` (a package of the separate PdfKit repository, referenced as a NuGet package
  and modeled as a Shared Package; see *PdfKit Shared Package Integration Design*, `docs/design/shared/pdf-kit.md`) —
  the only PDF parser: document structure and repair, page tree, encryption, stream filters, content-stream
  interpretation (with the interpreter budget it shares across a render's nested runs, the run statistics and the
  distinct limit codes that this unit's resource-limit handling relies on) and font resolution

The dependency on `CanvasNet` is an ordinary, same-repository, system-to-system dependency: both `CanvasNet` and
`CanvasNetPdf` are produced by this repository, so it is neither an OTS Software Item nor a Shared Package. PdfKit is
produced by a different repository of the same program, so it is a Shared Package rather than an OTS Software Item.
Beyond these, `PdfDocument` uses only the .NET base class library. `CanvasNetPdf` has no runtime OTS dependency; the
OTS tools that build and verify the repository are parts of the Toolchain — see *OTS Integration Design*
(`docs/design/ots.md`).

**Image sources.** The package also ships `PdfImageSource`, an implementation of the core `ImageSources` subsystem's
`IImageSource` for `.pdf` files (the first page), so that a document can link to a PDF file through the shared
`FolderImageResolver` (see *ImageSources Subsystem Design*, `canvas-net/image-sources.md`). It uses only the public
contract types of the core package, so the package still references no other format package; the separate
`CanvasNetViewer` system references this package one-way, to list the source with the other built-in ones, and nothing
in this package refers to it.

## Risk Control Measures

`PdfDocument.Open` and `Render` process an externally-supplied, potentially untrusted PDF document (a binary
format whose cross-reference tables, object offsets, page-tree references, streams and content may be malformed,
inconsistent, or adversarially constructed). Risk control is segregated within the `PdfDocument` and `PdfImageDecoder`
units and the PdfKit Shared Package they use, and falls into two categories:

- **Tolerated defects** — damaged cross-reference data is repaired by PdfKit's scan; every defect that is not on the
  fail-closed list below (operators, operands, names, fonts, filters, self-referencing forms, an unbalanced `Q`) is
  skipped and recorded rather than thrown, so a partly damaged document still renders what it can.
- **Failing closed** — exactly the five conditions under *Leniency and fail-closed behavior*: a missing or wrong
  password (including an unsupported security handler), an exhausted limit (PdfKit's operation budget, graphics-state
  and recursion depth, decoded-size budget, the render-wide totals, and this unit's own form and pattern nesting depth),
  a file PdfKit cannot open, a document without usable pages, and a page that does not exist all throw. The
  still-encrypted bytes of a document are never interpreted as content:
  authentication happens before any content is read, and a failed authentication throws.

Out-of-scope constructs that CanvasNetPdf's own readers meet are not drawn rather than silently mis-rendered: the
reader throws `Codecs.UnsupportedImageFeatureException` (or `InvalidDataException` for malformed data), the object
that needed it is skipped, and an `Unsupported` note (or a `Warning` note with the code `pdf-{kind}-malformed` for
malformed data) is recorded. The two password features are the exception: they are thrown from `Open`. Each
carries a distinct, descriptive `Feature` string so a caller (or this repository's own tests) can distinguish exactly
which construct was encountered — the complete current set (note codes for unsupported constructs) is:
`pdf-encrypted-password-required` (a missing password when a non-empty one is required),
`pdf-encrypted-incorrect-password`, `pdf-unsupported` (an unsupported feature PdfKit reports, such as a
non-`/Standard` security handler), `pdf-colorspace-{name}` (an unrecognized or undeclared color-space name),
`pdf-colorspace-{name}-alternate` (a `Separation`/`DeviceN` alternate of an unsupported family),
`pdf-colorspace-Pattern`, `pdf-colorspace-Pattern-nested`, `pdf-colorspace-ICCBased`, `pdf-image-lab-decode`,
`pdf-image-tint-budget`, `pdf-filter-{name}` (a remaining image filter no decoder handles), `pdf-jbig2-colorspace`,
`jbig2-segment-type-{n}` and other `jbig2-*` features (a JBIG2 segment type or feature the codec does not support),
`pdf-image-bitdepth-{n}`, `pdf-jpx-colorspace`, `pdf-jpx-palette-colorspace`, `pdf-jpx-indexed-bit-depth`,
`pdf-jpx-smaskindata-indexed`, `pdf-pattern-not-declared`, `pdf-pattern-type-{n}`, `pdf-pattern-tile-too-large`,
`pdf-shading-type-{n}`, `pdf-shading-colorspace-{family}`, `pdf-shading-mesh-too-many-vertices`,
`pdf-shading-mesh-too-many-patches`, `pdf-shading-mesh-too-complex`, `pdf-functiontype-{n}`,
`pdf-function-multiinput`, `pdf-function-bitspersample-{n}`, `pdf-font-symbolic-not-embedded` (`Symbol`/`ZapfDingbats`
descriptor flags without an embedded font program, other than the Noto-based Symbol and ZapfDingbats substitutes),
`pdf-font-fontfile3-unrecognized-shape` and
`pdf-ccittfax-colorspace`. `/Annots` (annotations) and AcroForms are simply not processed — page rendering silently
ignores them — since this is an unimplemented feature, not a skipped unreadable object. `PdfImageDecoder` applies the
same discipline to the single images it decodes, with a different outcome: it reports an unsupported feature, a
malformed object or a spent limit as a result with a stable reason code (never an exception), and it checks the size of
every image and mask against a pixel limit before decoding pixels. The risk control of each unit is contained within
it (IEC 62304 §5.3.3).

Beyond skipping out-of-scope constructs, every unbounded resource is capped (see *Resource Limits* in
`PdfDocument`'s own unit design), closing a class of decompression-bomb and resource-exhaustion risks without
rejecting any legitimate document. The limits that bound one object (a mesh's vertices, patches or raster work, a
tiling pattern's tile size, a tint transform's work, a predictor's row size) skip that object; the limits that bound the
whole render (operations, glyphs, images, shadings and path segments in total, and nesting depth) throw.

## Data Flow

**PDF open path:**

1. **Input**: A PDF document (stream or file path) and an optional password
2. **Validation**: `Open` rejects a null `stream`/`path` with `ArgumentNullException` and an
   empty/whitespace `path` with `ArgumentException`
3. **Processing**: Fully buffers the input into memory and opens it through PdfKit, which resolves the
   cross-reference data (repairing it when damaged), authenticates and decrypts an encrypted document (passing an
   empty password as no password), and builds the page tree with inherited `/MediaBox`, `/CropBox`, `/Rotate` and
   `/Resources`; PdfKit failures map to `InvalidDataException` or `Codecs.UnsupportedImageFeatureException`; the
   page list (CropBox size, rotation) is built, and a document with no page fails
4. **Output**: A new `PdfDocument` instance whose `PageCount`/`GetPageInfo` reflect the resolved page tree — opened
   once, reused across every subsequent call on that instance

**PDF render path:**

1. **Input**: A `pageIndex` and a caller-requested output `width`/`height`
2. **Validation**: Rejects an out-of-range `pageIndex` with `ArgumentOutOfRangeException`
   (identically to `GetPageInfo`); a non-positive `width`/`height`, or a `width`/`height`
   exceeding `Surface.MaxDimension` (8192), propagates, unwrapped, as `Surface`'s own
   `ArgumentOutOfRangeException`
3. **Processing**: Builds the page's base current transformation matrix from its crop-box origin, effective
   `/Rotate`, and the requested `width`/`height`; runs PdfKit's content interpreter over the page, whose paint, clip,
   glyph, image and shading events are painted onto the surface by the adapter (images through the pixel decoders,
   glyphs from embedded or substituted fonts, patterns, shadings, groups and soft masks through the unit's own
   readers); tolerated defects are recorded and skipped; an unreadable image, color space, function, shading, pattern or
   font program is skipped alone and noted; a limit issue throws
4. **Output**: A new `Canvas.Surface` of exactly the requested size, painted with the page's content (or a plain
   background, when the page declares no `/Contents` at all)

## Design Constraints

- **Simplicity**: Minimal functionality kept easy to understand and extend
- **Compliance**: All functionality must be traceable to requirements
- **Quality**: Zero warnings, full test coverage, complete documentation
- **Portability**: Compatible across supported .NET platforms
- **One-time open, reused across calls**: `Open` performs the full open exactly once;
  `PageCount`/`GetPageInfo`/`Render` all read from that already-resolved state rather than
  re-opening on every call — a design property a stateless (static-method-only) API could not
  express, and the direct motivation for `PdfDocument` being an instantiable, disposable class
  rather than a set of static methods like `SvgCodec`
- **Decode-only**: `PdfDocument` provides no encode/`Save` direction, matching every other
  decode-only codec in this repository

### Platform Support

The library targets the following frameworks, identical to the `CanvasNet` system it depends on,
enabling compatibility across modern .NET runtimes:

| Target Framework | Runtime / Environment |
| --- | --- |
| `net10.0` | .NET 10 LTS |
| `net11.0` | .NET 11 |

The library is supported on the following operating systems:

- **Windows** — primary developer and CI platform
- **Linux** — CI/CD and containerized environments
- **macOS** — developer workstations using Apple platforms

Portability is achieved by restricting the implementation exclusively to Base Class Library (BCL)
APIs, the `CanvasNet` system's own public API and the managed PdfKit package, available across all target
frameworks. No platform-specific native interop, OS-specific APIs, or framework-version-specific features are
used.

### Integration Patterns

- **NuGet Packaging**: Standard .NET library packaging and distribution, referencing the
  `CanvasNet` and PdfKit packages as ordinary NuGet dependencies
- **CI/CD Integration**: Automated build, test, and quality validation
- **Requirements Traceability**: All features linked to passing tests
