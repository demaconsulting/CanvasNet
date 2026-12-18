## PdfKit

### Purpose

PdfKit (`DemaConsulting.PdfKit.Core`, MIT licensed, produced by a sibling repository of the same program) is a
PDF reading library. CanvasNet.Pdf uses it as its only PDF parser, so that the structure, security, filter,
content-stream and font handling is implemented and maintained once, in PdfKit, while CanvasNet keeps the
rasterizer, the pixel decoders and the readers that turn PDF objects into drawing instructions.

### Features Used

- **Document structure** (`CanvasNet-Shared-PdfKit-DocumentStructure`, `-DocumentRepair` and the `-DocumentRepair*`
  capabilities): `PdfDocument.Open` with classic, stream, object-stream and hybrid cross-references, and repair of
  damaged or missing cross-reference data by recovering the objects from the file itself. The repair capabilities used
  are: ignoring decoy object headers (inside stream payloads, dictionary values, multiline strings, token suffixes,
  names and hex strings), ignoring a decoy `stream` keyword in a dictionary value, ignoring decoy `trailer` keywords
  (in payloads, comments, names and after a hash byte, also with many payloads before the real trailer), ignoring decoy
  `startxref` markers (token suffix, name), finding stream and object ends despite a false `endstream` (also with an
  indirect length), a comment before `endstream` or `endobj`, or an unterminated comment at the scan bound,
  resolving objects whose header is off the line start, has a comment inside it or follows an unterminated string
  (including a long run of them), and recovering object streams (also of an encrypted document), continuing past an
  object stream with an unsupported filter and letting a later compressed definition supersede an earlier direct one;
  `GetObject` for indirect-object access; `PdfException`, `PdfFormatException` and
  `PdfUnsupportedFeatureException` for failures.
- **Page tree** (`CanvasNet-Shared-PdfKit-PageTree`, `-PageTreeInheritance`, `-PageTreeCropBox`,
  `-PageTreeCycleTolerance`): `Pages` with the inherited `MediaBox`, `Rotation` and `Resources`, and the effective
  `CropBox`. **Ownership of the crop box:** PdfKit owns the clipping of a page's `/CropBox` to its `/MediaBox` — the
  `CropBox` it reports defaults to the media box, is limited to its overlap with the media box, and is ignored when it
  does not overlap — and CanvasNet.Pdf only reads that box and swaps its width and height for a rotation of 90 or 270.
  CanvasNet.Pdf does not clip a second time. The boundary is evidenced downstream by
  `PdfDocument_PageTree_CropBoxBeyondTheMediaBox_IsClippedToTheMediaBox` and the system test
  `CanvasNetPdf_SystemIntegration_PdfGetPageInfo_CropBoxBeyondMediaBox_ReportsClippedSize`.
- **Encryption** (`CanvasNet-Shared-PdfKit-Encryption`, `-EncryptionEmptyPassword`, `-EncryptionPasswordRejection`,
  `-EncryptionUnsupportedHandler`): the Standard security handler (RC4, AES-128, AES-256 R5/R6), the user or owner
  password (an empty password accepted when it authenticates as either), `PdfPasswordException` for a missing or
  wrong password and `PdfUnsupportedFeatureException` for an unsupported handler, revision or crypt filter — two
  distinct PdfKit exception types, which CanvasNet.Pdf maps to `UnsupportedImageFeatureException` with the distinct
  features `pdf-encrypted-password-required` / `pdf-encrypted-incorrect-password` (told apart by the exception's
  `Code`) and `pdf-unsupported`.
- **Stream filters** (`CanvasNet-Shared-PdfKit-StreamFilters`, `-StreamPredictors`, `-StreamDecodedSizeBound`,
  `-StreamRemainingFilters`): `PdfStream.Decode` with its decoded-size budget, returning the partially decoded data
  and the `RemainingFilters` (DCT, JPX, CCITT, JBIG2) that CanvasNet's own pixel decoders handle.
- **Image listing** (`CanvasNet-Shared-PdfKit-ImageListing`, `-ImageMaskModel`): `PdfImageExtractor` and `PdfPageImage`
  — every image XObject and inline image of a page with its dictionary (an inline image's keys and names already
  expanded), the resources of the content stream it came from (so a named color space resolves), the typed
  `ColorSpace`, the data with only the non-image filters removed (`Decode`, `RemainingFilters`), and the masking
  entries (`IsImageMask`, `SoftMask`, `Mask`, `SMaskInData`). `PdfImageDecoder` decodes one such image.
- **Content interpretation** (`CanvasNet-Shared-PdfKit-ContentInterpretation`, `-ContentLeniency`, `-ContentLimits`):
  `PdfContentInterpreter` with `PdfInterpreterOptions` (operation, nesting and recursion limits) driving a
  `PdfContentDevice`, which reports path, paint, clip, image, shading, text and Type 3 glyph events, and the
  `PdfContentIssue` records for tolerated defects and spent limits.
- **Render-wide limits** (`CanvasNet-Shared-PdfKit-SharedBudget`, `-RunStatistics`, `-DistinctLimitCodes`): the
  `PdfInterpreterBudget` every interpreter of one render shares through `PdfInterpreterOptions.SharedBudget` (with one
  `PdfInterpreterCache`), so that the page and every nested run (tiling cells, soft-mask groups, Type 3 glyph
  procedures) draw on one set of totals; the exact consumption (`PdfContentInterpreter.Statistics`,
  `PdfInterpreterBudget.Consumed`, `PdfRunStatistics`); and the codes that tell a spent budget (`limit.exceeded`,
  `limit.decoded-size`, `limit.nesting-depth`) from the malformed predictor row size (`format.predictor-row-size`), so
  that no failure is classified by its message.
- **Fonts** (`CanvasNet-Shared-PdfKit-Fonts`, `-FontsGlyphNames`, `-FontsComposite`, `-FontsType3`,
  `-FontsMalformedTolerance`): font dictionary resolution (simple, Type 0, CID and Type 3 fonts, encodings, the Adobe
  Glyph List, CMaps, widths and `/ToUnicode`), exposed through the interpreter's text events.

### Integration Pattern

PdfKit is referenced as an ordinary `PackageReference` of `DemaConsulting.CanvasNet.Pdf` (`DemaConsulting.PdfKit.Core`,
pinned in `src/DemaConsulting.CanvasNet.Pdf/DemaConsulting.CanvasNet.Pdf.csproj`), and flows to consumers as a
transitive dependency. Its types are internal to the Pdf package except in two places: `PdfDocument` (the unit) opens
the file with PdfKit and keeps it for the lifetime of the document, and a PdfKit document the caller opened can be
wrapped (`PdfDocument.Open(PdfKit.PdfDocument)`, not owned by the wrapper); `PdfImageDecoder` takes PdfKit's
`PdfDocument` and `PdfPageImage` as arguments and decodes one listed image through a host that does not own the
document. Putting PdfKit types on the public API ties the versions of the two packages together, which is accepted
because PdfKit is the PDF foundation of the package. An adapter (the `PdfDocument.PdfKit*.cs` partial files) implements
`PdfContentDevice` and converts each event into the rasterizer's existing drawing operations, and an object-model bridge
presents PdfKit's objects as CanvasNet's own `PdfObject` model for the readers that remain CanvasNet's (color spaces,
functions, shadings, patterns, image dictionaries, glyph outlines, font fallback). PdfKit exceptions are mapped to
CanvasNet's documented exception contract (`InvalidDataException`, `UnsupportedImageFeatureException`), and issues
PdfKit reports for tolerated defects are collected but never thrown, apart from the limit-exhaustion issues, which fail
closed. The two public members that take PdfKit types are described above. PdfKit also reports every outcome that leaves
a document without a page (a tree whose pages cannot be recovered, a file cut off before its page tree, an unreadable
catalog or page-tree root) with one code (`pages.none-recoverable`, an `Error` issue of the document); the page list of
that document is empty, so it is the same "no usable pages" case as an empty tree and needs no separate handling, and
the message of the failure is this package's own, never PdfKit's issue text. The package uses none of PdfKit's text
extraction, layout, hidden-text detection, PDF/A checking or font-measurement (kerning) features: it renders page
content through the content interpreter only. PdfKit's PNG export (`TryExportFile`, which validates the Flate data) is
not used: the package builds its own PNG files from decoded pixels. The exact exception and issue mapping is in the
*Error Handling* table of the PdfDocument unit design (`../canvas-net-pdf/pdf-document.md`).

### Assumptions

CanvasNet.Pdf makes these assumptions about PdfKit; each is verified downstream (see
`../../verification/shared/pdf-kit.md`):

- **Advertised behavior only.** CanvasNet.Pdf relies only on the features stated in
  `docs/reqstream/shared/pdf-kit.yaml`, and PdfKit is the only PDF parser: the repository carries no second parser or
  scanner to fall back on.
- **Page boxes.** The `CropBox` PdfKit reports for a page is already limited to its `MediaBox` (and the media box when
  there is no crop box), so CanvasNet.Pdf does not clip it again; the `Rotation` it reports is 0, 90, 180 or 270.
- **Passwords.** `PdfDocument.Open` is given no password for an omitted or empty one and opens when the empty password
  authenticates as either the user or the owner password; a missing or wrong password is reported as
  `PdfPasswordException` (its `Code` is `encryption.password-required` or `encryption.password-incorrect`) and an
  unsupported handler, revision or crypt filter as `PdfUnsupportedFeatureException`, two distinct types; all other
  failures are `PdfException`s.
- **Error codes.** Every `PdfException` and every `PdfContentIssue` carries a stable `Code`, a `PdfErrorCodes`
  constant; CanvasNet.Pdf classifies failures by it, not by the message text or the issue kind, and no message text is
  read anywhere. A spent resource budget is reported with `limit.exceeded` or `limit.nesting-depth`, a decoded size
  beyond its limit with `limit.decoded-size`, and the bound on the row size of a stream's predictor parameters, which
  is malformed data and no budget, with `format.predictor-row-size`.
- **Leniency.** PdfKit tolerates a defective operator, operand list, resource name, font dictionary or filter stream
  and a damaged cross-reference table, reporting a `PdfContentIssue` instead of throwing, and a spent limit is reported
  with a limit code (and the `LimitName` of the spent limit) on the issue of whatever kind it belongs to.
- **Limits.** The limits in `PdfInterpreterOptions` apply to one interpreter run; CanvasNet.Pdf applies them across the
  whole render by giving every interpreter of it the same `PdfInterpreterBudget` (`PdfInterpreterOptions.SharedBudget`)
  and one `PdfInterpreterCache` per render: PdfKit charges the decoded and parsed content, the font streams (once per
  cache), the operations, glyphs, images, shadings and path segments of every run to the budget, reports a spent budget
  like a spent run limit, and reports what was consumed exactly (`PdfContentInterpreter.Statistics`,
  `PdfInterpreterBudget.Consumed`). PdfKit does not count the pixel work of inline images and stencil masks;
  CanvasNet.Pdf keeps its own count of that.
- **Codecs and readers stay with CanvasNet.** PdfKit does not decode `DCTDecode`, `JPXDecode`, `CCITTFaxDecode` or
  `JBIG2Decode` (they stay in `RemainingFilters`) and does not interpret color spaces, functions, shadings, patterns,
  image dictionaries or embedded font programs for painting; CanvasNet.Pdf owns those readers.
- **PdfKit types are on the public API, deliberately.** `PdfImageDecoder.Decode` takes PdfKit's `PdfDocument` and
  `PdfPageImage`, and `PdfDocument.Open(PdfKit.PdfDocument)` takes a PdfKit `PdfDocument`; every other PdfKit type stays
  in the internal adapter and bridge. This coupling is accepted because PdfKit is the PDF foundation of the package
  (issue #235): CanvasNet.Pdf and PdfKit are versioned together, a breaking change of either of those two PdfKit types
  is a breaking change of this package's API, and a consumer must reference the same PdfKit version CanvasNet.Pdf was
  verified with (the version pinned in the project file, which flows to the consumer transitively).
- **Package stability.** The version pinned in the project file is the one verified; an upgrade is re-verified by the
  downstream tests before it is adopted.
