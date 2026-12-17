## PdfImageDecoder

`PdfImageDecoder` is distributed in the `DemaConsulting.CanvasNet.Pdf` NuGet package (namespace
`DemaConsulting.CanvasNet.Pdf`), next to `PdfDocument`, and is the second software unit of the `CanvasNetPdf` system.
It is a public static class that takes one image PdfKit lists on a page (`PdfPageImage`, an image XObject or an inline
image) and the PdfKit `PdfDocument` it came from, and delivers the image as a PNG file or as its own JPEG bytes. It runs
the sample, color-space and mask pipeline that `PdfDocument` paints images with (`PdfDocument.Images.cs`) instead of
duplicating it, and puts PdfKit's `PdfDocument` and `PdfPageImage` types on the public API of the package (accepted,
because PdfKit is the PDF foundation of the package; see *PdfKit Shared Package Integration Design*,
`../shared/pdf-kit.md`).

The unit consists of the static class `PdfImageDecoder` and its supporting types `PdfImageDecodeOptions`,
`PdfImageDecodeResult`, `PdfImageDecodeStatus` and `PdfImageConversion` (the public contract), the internal JPEG header
reader `PdfJpegHeader`, the internal pixel holder `ImageRaster`, and the decode-for-export part of the shared pipeline,
`PdfDocument.ImageExport.cs` and `PdfDocument.ImageExport.MaskScaling.cs`, which are partial files of the `PdfDocument`
class but belong to this unit.

### Purpose

Tools that extract the images of a PDF (for a reader or a multimodal model) need each embedded image as a file
(PNG or JPEG) without rendering the page, and need to learn why an image could not be delivered. `PdfImageDecoder`
provides exactly that, with a contract that differs on purpose from `PdfDocument.Render`: it never throws for content.

### Data Model

- **`PdfImageDecodeOptions`** — immutable options: `AllowJpegPassthrough` (default `true`), `ApplyMasks` (default
  `true`) and `MaxPixels` (`long?`, `null` for 8192 x 8192 = 67,108,864 pixels). `MaxPixels` limits the pixel *count*
  only; there is no limit per side (the renderer's 8192-pixel `Surface.MaxDimension` applies to page rendering, not to
  decoding one image).
- **`PdfImageDecodeResult`** — immutable outcome: `Status` (`PdfImageDecodeStatus`: `Decoded`, `Passthrough`,
  `Unsupported`, `Invalid`, `TooLarge`), `Data` (the complete file, only for `Decoded` and `Passthrough`), `MediaType`
  (`image/png` or `image/jpeg`), `Width` and `Height` of the produced image, `ReasonCode` and `Reason` (only for a
  failure) and `Conversions` (never `null`). Only the unit creates instances (internal factories). The failure factory
  `Failed` ends every `Reason` with a period (`EndWithPeriod`), whatever text the failing component supplied, so the
  form is uniform for every failure path.
- **`PdfImageConversion`** — a record of a stable `Code` and a plain-language `Text`. The codes are `cmyk-to-rgb`,
  `cie-to-srgb`, `tint-transform-to-rgb`, `icc-profile-not-applied`, `icc-profile-dropped`, `bit-depth-reduced`,
  `stencil-drawn-black`, `mask-scaled`, `matte-removed`, `soft-mask-ignored`, `mask-ignored`,
  `color-key-mask-ignored`, `ccitt-damaged-rows-repaired` and `jpeg-colorspace-ignored`.
- **Reason codes** — `unsupported-filter`, `unsupported-color-space`, `unsupported-bit-depth`, `unsupported-jpeg`,
  `unsupported-jpx`, `unsupported-jbig2`, `unsupported-feature`, `invalid-image-data`, `invalid-compressed-data`,
  `invalid-pdf-data`, `document-disposed`, `image-too-large`, `limit-exceeded` and `out-of-memory`. The codes are
  stable: a code is never renamed or reused for another cause. A document with no usable page is reported by
  `PdfDocument.Open` (not by this unit) with the code `pdf-no-pages` in the exception's `Data["Code"]`, from the same
  family of codes.
- **`PdfJpegHeader`** — an internal record read from a JPEG without decoding any scan: the frame marker, precision,
  width, height and component count, and the transform byte of an Adobe `APP14` marker; it derives
  `IsCommonEncoding` (baseline or progressive Huffman DCT with 8-bit samples), `HasRgbComponentIds` (three components
  identified `R`, `G`, `B`) and `OwnColorTransform` (the Adobe marker's, else for three components RGB when
  identified `R`, `G`, `B` and YCbCr otherwise).
- **`ImageExportContext`** — an internal, per-decode object (in `PdfDocument.ImageExport.cs`) holding the pixel limit,
  the `ApplyMasks` setting, the cancellation token, the conversions reported so far (each code once) and the color
  space of the image proper (needed to convert a `/Matte`). Its `CheckSize` enforces the pixel limit (and the most
  pixels one raster can hold) and no limit per side. Nothing is shared between decodes; the unit has no static
  mutable state.
- **`ImageRaster`** — an internal pixel holder (`ImageRaster.cs`) that is either a `Surface` (what the renderer
  composites, so it keeps the 8192-pixel ceiling) or a plain row-major `Rgba32[]` of at most `MaxLargePixels` (the most
  four-byte pixels one array holds, 536,870,897) with no limit per side (what the decoder uses). Both are read and
  written one row at a time (`GetRowSpan`), so the shared sample pipeline serves both.

### Key Methods

- **`PdfImageDecoder.Decode(document, image, options, cancellationToken)`** — validates the arguments (a `null` one
  throws `ArgumentNullException`; an already canceled token throws `OperationCanceledException`), then:
  1. decodes the image data through PdfKit (`PdfPageImage.Decode`), which undoes the general-purpose filters and
     stops at the first image codec;
  2. if passthrough is allowed and the JPEG is faithful on its own (see below), returns it unchanged as `image/jpeg`;
  3. otherwise creates a throw-away **host**, a `PdfDocument` that wraps the caller's PdfKit document without owning
     it (`PdfDocument.CreateImageHost`), bridges the image dictionary and its data into the pipeline's object model
     (`BridgeImage`, with the image's source resources so a named color space resolves against the content that drew
     the image) and runs `DecodeImageForExport`;
  4. writes the raster with `PngCodec.SaveRows`, an internal row-by-row PNG writer of the core (RGB when every pixel
     is opaque, otherwise RGBA; the same fixed settings and bytes as `PngCodec.Save`, no timestamps) and returns it with
     the reported conversions. The decoder never creates a `Surface` for the image, so an image wider or taller than
     8192 pixels decodes as long as its pixel count is within `MaxPixels`. If the image comes out short of samples and
     its first filter is `FlateDecode`, the encoded stream is inflated strictly (only on this failure path, reading no
     more than PdfKit decoded plus a margin); a stream that is not a valid zlib stream is reported as
     `Invalid`/`invalid-compressed-data` ("The image's FlateDecode data is corrupt.") instead of as truncated samples,
     because PdfKit's tolerant Flate decoder reports nothing for damaged data.
  Any exception other than `OperationCanceledException` is mapped by `MapFailure` to a failed result.
- **Passthrough rule** (`TryPassThrough`) — the JPEG bytes are returned unchanged only when `DCTDecode` is the only
  remaining image filter; the image is not a stencil mask; there is no `/Decode` other than the identity; there is no
  `/SMask`, `/Mask` or `/SMaskInData` (unless `ApplyMasks` is off); the color space is DeviceGray, DeviceRGB or ICCBased
  with `/N` 1 or 3 and the JPEG has the matching component count; the JPEG is baseline or progressive 8-bit
  (`PdfJpegHeader.IsCommonEncoding`); for a JPEG without an Adobe marker (the marker decides the transform and makes
  `/ColorTransform` irrelevant), a `/ColorTransform` decode parameter does not differ from the file's own transform
  (`OwnColorTransform`, three-component data only); and the frame size equals `/Width` and `/Height`. A CMYK or YCCK
  JPEG never has a matching color space here, so it is always decoded. An ICCBased JPEG reports `icc-profile-dropped`. A
  passed-through image decodes no pixels, so `MaxPixels` does not apply to it.
- **`DecodeImageForExport`** (`PdfDocument.ImageExport.cs`) — checks the declared size against the limits; decodes a
  stencil mask (`/ImageMask true`) as a one-bit gray image forced to `DeviceGray` and paints it black on transparent;
  decodes any other image with `DecodeImageSamples` (shared with the renderer; see below); then applies the masks:
  `/SMask` (decoded through the same pipeline, multiplied into the alpha channel by `ApplySoftMaskOpacity`, which scales
  a mask on another grid with the surface resampler's bilinear filter tile by tile, so neither the image nor the mask is
  limited to a surface (`PdfDocument.ImageExport.MaskScaling.cs`; with both grids within a surface it is one tile and
  the result of `Surface.Resize`), then `/Matte` is removed by
  `c = m + (c' - m) / alpha` with the matte converted to RGB through the image's color space), otherwise an explicit
  `/Mask` stencil stream (scaled to the image grid with nearest-neighbor sampling). A mask that cannot be read is
  left out and reported (`soft-mask-ignored`, `mask-ignored`); a mask beyond the limits fails the decode.
- **Sharing with the renderer** — `DecodeImageSamples` (`PdfDocument.Images.cs`) takes an optional `ImageExportContext`.
  Without it the renderer's behavior is unchanged. With it: sizes are checked against the limits before pixels are
  allocated; the cancellation token is observed between stages; the color space and bit depth the pipeline resolved are
  reported as conversions; the `/Mask` color key and JPEG 2000 opacity apply only when masks apply; a JPEG's header is
  checked with `PdfJpegHeader` (size against the limits, and non-baseline or non-8-bit encodings are `Unsupported`) and
  its samples are routed through the image's `/ColorSpace` and color key (the renderer's own path does so only for a
  four-component JPEG); CCITT data (Group 3 and Group 4, see the `PdfDocument` design, *CCITT Fax Decoding*) is decoded
  the same way, a repair of damaged rows is reported as `ccitt-damaged-rows-repaired`, and damage beyond
  `/DamagedRowsBeforeError`, truncated data and garbage are `InvalidDataException` (`Invalid`/`invalid-image-data`);
  JBIG2 data (generic, symbol dictionary, text and refinement regions, with `/JBIG2Globals`; see the `PdfDocument`
  design, *JBIG2 Decoding*) is decoded the same way, bounded by the declared size, a segment type the codec does not
  support is `Unsupported`/`unsupported-jbig2` with a reason that names it, and damaged data is
  `Invalid`/`invalid-image-data`; and a `/Mask` color key that cannot be applied to JPEG 2000 or CCITT data is reported
  as `color-key-mask-ignored`. The renderer shares `ApplyImageSoftMask`, the PdfKit image-stream bridging
  (`ApplyImageDecodeResult`) and the sample/raster conversions (`ConvertSamplesToRaster`, `SamplesToRaster`,
  `FinishDctSamples`) with the decoder. The renderer asks for surface-backed rasters and keeps the per-side limit of
  `Surface.MaxDimension` (`ValidateImageDimensions`, `JpegCodec.DecodeComponents` with its dimension check, the JPEG
  2000 limits and the CCITT bounds); an export asks for array-backed ones and passes the limits it enforces itself: the
  JPEG decoder's dimension check is turned off (`enforceMaxDimension: false`) and the JPEG 2000 limits have no per-side
  maximum and sample budgets that follow `MaxPixels`.
- **JPEG decoding** (`DecodeDctImageXObject`, shared) — reads the header with `JpegCodec.GetInfo`, resolves `/Decode`,
  and calls the internal `JpegCodec.DecodeComponents` with the `/DecodeParms /ColorTransform` value (0 or 1). The color
  transform is decided in this order (ISO 32000-1, Table 8, and pdf.js): the Adobe `APP14` marker's transform byte (0
  none, 1 YCbCr, 2 YCCK), which always decides when present, so `/ColorTransform` is then ignored; otherwise
  `/ColorTransform` (0 none, 1 YCbCr or YCCK); otherwise the `R`, `G`, `B` component identifiers (RGB, no transform);
  otherwise the default, YCbCr for three components and none for four. The returned samples are the stored ones: an
  Adobe JPEG stores CMYK inverted and the PDF does not undo that on its own, so `/Decode [1 0 1 0 1 0 1 0]` (what
  producers write) does. `FinishDctSamples` applies `/Decode` in place, then chooses the color space: the image's
  `/ColorSpace` (DeviceCMYK, ICCBased with `/N` 4 resolved to DeviceCMYK, or a four-component Separation or DeviceN
  through the tint transform) converts four-component data, with any space of another component count replaced by
  DeviceCMYK (`jpeg-colorspace-ignored` on export); `DeviceCMYK` converts through `CmykConversion.ToRgb` (the formula
  shared with the core JPEG and JPEG 2000 codecs). A CMYK, YCCK or RGB-component JPEG is therefore never passed through.
  The pixel limit (`MaxPixels`) is checked from the JPEG header before the four-component planes are allocated.
- **`MapFailure`** — maps `PdfImageTooLargeException` to `TooLarge`/`image-too-large`, `PdfRenderLimitException` and
  PdfKit limit codes to `TooLarge`/`limit-exceeded`, `OutOfMemoryException` to `TooLarge`/`out-of-memory`,
  `ObjectDisposedException` to `Invalid`/`document-disposed`, `UnsupportedImageFeatureException` to `Unsupported` by
  the prefix of its feature code (`pdf-filter-X` gives `unsupported-filter` with the reason `X is not supported.`),
  PdfKit's `FilterUnsupported` to `Unsupported`/`unsupported-filter`, any other PdfKit exception through the
  `PdfDocument` exception mapping, `InvalidDataException` to `Invalid` (`invalid-pdf-data` with PdfKit's stable code
  appended (`... PdfKit error: <code>.`) when PdfKit raised it, otherwise `invalid-image-data`), and any other
  exception a codec raises on hostile data to `Invalid`/`invalid-image-data`.

### Error Handling

The unit never lets a content problem escape: the only exceptions are `ArgumentNullException` (a `null` document or
image) and `OperationCanceledException` raised because the caller's own token is canceled. The token is checked before
the call, right after PdfKit decoded the data (also on the JPEG passthrough path) and between the stages of the pixel
pipeline. A cancellation raised by a component while the caller's token is not canceled is not the caller's request: it
is mapped to an `Invalid` result (`invalid-image-data`). Every other
failure becomes a failed `PdfImageDecodeResult` (see *Key Methods*, `MapFailure`); a spent limit is never retried or
skipped. A soft mask or explicit mask that cannot be read does not fail the image: it is reported as a conversion and
the image is delivered without it (the renderer does the same for a soft mask and notes it). The pixel limit is applied
from the declared size, and for JPEG and JPEG 2000 data from the header of the data itself (`PdfJpegHeader` and
`Jpeg2000Codec.GetInfo`), before any pixel plane is allocated. The memory of a decode is bounded by the pixel limit: the
image's samples and its raster (four bytes per pixel), a mask's raster, and one tile of a mask scaling (at most a
surface) at a time; the PNG is compressed as it is written, so it needs only the compressed output and one row. Rasters
and masks are
released before the call returns, also on failure and cancellation. For deterministic tests the public `Decode`
delegates to the internal `DecodeObserved`, which invokes a callback just before each cancellation check.

### Dependencies

- **PdfKit Shared Package** — `PdfDocument` (resolves the objects the image refers to), `PdfPageImage` (dictionary,
  resources, typed color space, mask entries, `Decode`) and its exception types and `PdfErrorCodes`; see
  *PdfKit Shared Package Integration Design*, `../shared/pdf-kit.md`.
- **`PdfDocument` unit** — the pixel pipeline (`PdfDocument.Images.cs`, `PdfDocument.Color.cs`,
  `PdfDocument.Functions*.cs`, `PdfDocument.CcittFax.cs`, `PdfDocument.ObjectModel.cs`, `PdfDocument.PdfKit.cs`) through
  a host instance that does not own the PdfKit document.
- **`CanvasNet` system** — `Canvas` (`Surface`, `Rgba32`) and `Codecs` (`PngCodec`, `JpegCodec`, `Jpeg2000Codec`,
  `UnsupportedImageFeatureException`).

### Callers

None within this repository; the unit is a public entry point of the `DemaConsulting.CanvasNet.Pdf` package for
external tools that extract images from PDF documents. The system test and the unit tests call it through a PdfKit
document opened from synthetic PDFs.
