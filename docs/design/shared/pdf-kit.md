## PdfKit

### Purpose

PdfKit (`DemaConsulting.PdfKit.Core`, MIT licensed, produced by a sibling repository of the same program) is a
PDF reading library. CanvasNet.Pdf uses it as its only PDF parser, so that the structure, security, filter,
content-stream and font handling is implemented and maintained once, in PdfKit, while CanvasNet keeps the
rasterizer, the pixel decoders and the readers that turn PDF objects into drawing instructions.

### Features Used

- **Document structure** (`CanvasNet-Shared-PdfKit-DocumentStructure`): `PdfDocument.Open` with classic,
  stream, object-stream and hybrid cross-references, and repair of damaged or missing cross-reference data;
  `GetObject` for indirect-object access; `PdfException`, `PdfFormatException` and
  `PdfUnsupportedFeatureException` for failures.
- **Page tree** (`CanvasNet-Shared-PdfKit-PageTree`): `Pages` with the inherited `MediaBox`, `CropBox`,
  `Rotation` and `Resources`.
- **Encryption** (`CanvasNet-Shared-PdfKit-Encryption`): the Standard security handler (RC4, AES-128, AES-256
  R5/R6), the user or owner password (an empty password accepted when it authenticates as either), and
  `PdfPasswordException` for a missing or wrong password.
- **Stream filters** (`CanvasNet-Shared-PdfKit-StreamFilters`): `PdfStream.Decode` with its decoded-size
  budget, returning the partially decoded data and the `RemainingFilters` (DCT, JPX, CCITT, JBIG2) that
  CanvasNet's own pixel decoders handle.
- **Content interpretation** (`CanvasNet-Shared-PdfKit-ContentInterpretation`): `PdfContentInterpreter` with
  `PdfInterpreterOptions` (operation, nesting and recursion limits) driving a `PdfContentDevice`, which reports
  path, paint, clip, image, shading, text and Type 3 glyph events, and the `PdfContentIssue` records for
  tolerated defects.
- **Fonts** (`CanvasNet-Shared-PdfKit-Fonts`): font dictionary resolution (simple, Type 0, CID and Type 3
  fonts, encodings, the Adobe Glyph List, CMaps, widths and `/ToUnicode`), exposed through the interpreter's
  text events.

### Integration Pattern

PdfKit is referenced as an ordinary `PackageReference` of `DemaConsulting.CanvasNet.Pdf`
(`DemaConsulting.PdfKit.Core`, pinned in `src/DemaConsulting.CanvasNet.Pdf/DemaConsulting.CanvasNet.Pdf.csproj`),
and flows to consumers as a transitive dependency. Its types are internal to the Pdf package: `PdfDocument`
(the unit) opens the file with PdfKit and keeps it for the lifetime of the document. An adapter (the
`PdfDocument.PdfKit*.cs` partial files) implements `PdfContentDevice` and converts each event into the
rasterizer's existing drawing operations, and an object-model bridge presents PdfKit's objects as CanvasNet's
own `PdfObject` model for the readers that remain CanvasNet's (color spaces, functions, shadings, patterns,
image dictionaries, glyph outlines, font fallback). PdfKit exceptions are mapped to CanvasNet's documented
exception contract (`InvalidDataException`, `UnsupportedImageFeatureException`), and issues PdfKit reports for
tolerated defects are collected but never thrown, apart from the limit-exhaustion issues, which fail closed.
No PdfKit type is exposed in the public API of the Pdf package.
