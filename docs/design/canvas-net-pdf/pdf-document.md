## PdfDocument

![CanvasNetPdf Structure](CanvasNetPdfView.svg)

`PdfDocument` is distributed as the separate `DemaConsulting.CanvasNet.Pdf` NuGet package (namespace
`DemaConsulting.CanvasNet.Pdf`), which references the core `DemaConsulting.CanvasNet` package and the PdfKit Shared
Package (`DemaConsulting.PdfKit.Core`).

The `PdfDocument` class is one of the two software units of the `CanvasNetPdf` system (the other is `PdfImageDecoder`,
see *PdfImageDecoder Unit Design*, `pdf-image-decoder.md`). It is divided between PdfKit and
this unit as follows:

- **PdfKit** (see *PdfKit Shared Package Integration Design*, `../shared/pdf-kit.md`) is the only PDF parser: it
  opens the file (all cross-reference forms, repair of damaged files, the page tree and its inheritable attributes),
  decrypts it, decodes streams through the `/Filter` pipeline, tokenizes and interprets content streams, and
  resolves font dictionaries (encodings, glyph names, CMaps, widths, Type 3 glyph procedures).
- **This unit** keeps the rasterizer and everything that turns PDF objects into pixels: an adapter that implements
  PdfKit's `PdfContentDevice` and paints each event onto a `Surface`, an object-model bridge that presents PdfKit's
  objects as this unit's internal `PdfObject`, the readers of color spaces (device, CIE-based, ICCBased, Separation,
  DeviceN, Indexed, Pattern), functions (types 0, 2, 3 and 4), shadings (types 2 to 7), tiling patterns, image
  dictionaries and pixel decoders (raw samples, DCT, JPX, CCITT Group 3 and Group 4, JBIG2), glyph outlines from
  embedded font programs, font fallback, blend modes, transparency groups and soft masks.

The unit's public surface is `Open` (stream, path and open-PdfKit-document overloads), `PageCount`, `GetPageInfo`,
`Render` and `Dispose`, plus `PdfPageInfo` and `PdfRenderOptions`; `PdfImageSource` is the `IImageSource` for `.pdf`
files (see *Image Source*). The only PdfKit type on the public API is the argument of
`Open(PdfKit.PdfDocument)`, which wraps a PdfKit document the caller keeps owning.

### Purpose

`PdfDocument` lets callers open a PDF document exactly once (from a stream or a file path), inspect its page count
and each page's display size and rotation, and request a render of any page into a `Surface` of a caller-chosen
pixel size. It is an instantiable, disposable class because opening a document is comparatively expensive and a
caller typically renders several pages of the same document.

### Data Model

- **`_kit` (PdfKit document)** — the PdfKit document, kept for the lifetime of this instance; indirect
  objects are resolved through it on demand. **`_ownsKit` (`bool`)** — whether `Dispose` disposes it: `true` for a
  document opened from bytes (`Open(Stream, ...)`, `Open(string, ...)`), `false` for one the caller opened and keeps
  owning (`Open(PdfKit.PdfDocument)`, and the throw-away host `PdfImageDecoder` creates with `CreateImageHost`, which
  also reads no page list).
- **`_kitCache` (`PdfInterpreterCache`)** — one PdfKit font and font-stream cache shared by every interpreter run of
  the render in progress (the page run and every nested run), so a font used in a tiling cell and on the page is decoded
  once per render. It is created at the start of each `Render` and dropped at its end, so it does not hold parsed
  content or resolved resources and no decoded font outlives its render.
- **`_pages` (`IReadOnlyList<PdfPageInfo>`)** and **`_pageBoxes`** — each page's reported size and rotation (the
  CropBox clipped to the MediaBox, rotation-swapped) and the box origin and size `Render` needs to derive the base
  transformation matrix. Both are built once by `BuildPageList` during `Open`; a document with no page fails `Open`.
- **`PdfPageInfo`** (public `readonly record struct`) — `Width` and `Height` (already swapped for a rotation of 90 or
  270 degrees) and `Rotation` (0, 90, 180 or 270). `Rotation` is reported separately because the base matrix needs
  the rotation itself.
- **`PdfRenderOptions`** (public `sealed class`) — the page-rendering configuration; currently `BackgroundColor`
  (opaque white by default).
- **`ContentIssues`** (internal) — the issues PdfKit reported for tolerated defects during the renders so far
  (operand mismatches, missing resources, malformed fonts, and so on), kept for diagnostics and tests; they never
  cause an exception unless they are one of the limit issues described under *Error Handling*.
- **`RenderNotes`** (internal, `PdfDocument.RenderNotes.cs`, `PdfRenderNote`) — the objects this unit's own readers
  could not read during the most recent render, each skipped alone: a severity (`Unsupported` with the reader's feature
  token as the code, or `Warning` with `pdf-{kind}-malformed`, the kind being `font`, `image`, `image-mask`, `shading`,
  `pattern`, `color-space`, `soft-mask` or `group`) and a message. The list is cleared when a render starts, has each
  distinct note once and holds at most 100, besides the first `Unsupported` note, which is kept even when the list is
  full so a strict `PdfImageSource` request still stops at it. It is read through `InternalsVisibleTo` (the test project
  and the viewer assembly, whose PDF page source reports the notes as diagnostics) and by `PdfImageSource`;
  `PdfDocument` has no public diagnostics API. `PdfRenderLimitException` (public, sealed, with the stable `Code`
  `pdf-render-limit-exceeded`) marks a limit raised inside the adapter so that the skip sites, which catch only reader
  failures, let it through to `Render`, which reports it as an `InvalidDataException` whose `InnerException` is the
  `PdfRenderLimitException`, so a caller can tell a spent limit from unreadable content by type.
- **Render state** (`PdfDocument.Paint.cs`, `PdfDocument.GraphicsState.cs`) — the destination surface, the current
  resources, the page's initial transformation matrix (pattern matrices are anchored to it), the adapter-owned clip
  stack, the current paint state mirrored from PdfKit's graphics state (colors, opacities, blend mode, soft mask,
  line parameters) and the layer pool for blended objects. It is reset at the start of every `Render` call.
- **Render budget** (internal, `PdfDocument.PdfKit.Budget.cs`) — one `PdfInterpreterBudget` of PdfKit, created at the
  start of each `Render` call with the totals of `RenderLimits` and given to every interpreter of the render
  (`PdfInterpreterOptions.SharedBudget`: the page run, each tiling cell, soft-mask group and Type 3 glyph procedure), so
  nesting cannot multiply the limits (see *Resource Limits*). PdfKit counts the operations, glyphs, images, shadings,
  path segments, decoded content bytes, parsed content values and font stream bytes; this unit adds only the image-work
  count of inline images and stencil masks, which PdfKit does not see. The totals the render consumed are kept as
  `LastRenderStatistics` (`PdfRunStatistics`) for tests.
- **`_disposed` (`bool`)** — `false` until `Dispose()`, then permanently `true`; every other public member checks it
  with `ObjectDisposedException.ThrowIf`.
- **Font cache** — resolved fonts (embedded program, glyph-name map, fallback substitute) are cached per render by
  PdfKit font identity, so selecting the same font repeatedly within a render does not re-parse its program. They are
  dropped when the render ends (a font is rebuilt by the next render that shows it); the bridged object graphs are
  dropped by `Dispose`.

### Key Methods

- **`Open(Stream, string?)` / `Open(string, string?)`** — validate the arguments (`ArgumentNullException`,
  `ArgumentException`), fully buffer the input (an indirect object may be anywhere in the file), and open it
  through PdfKit. An omitted password and an empty password are alike: both are passed to PdfKit as no password, so
  an encrypted document opens when the empty password authenticates as either the user or the owner password (the
  same document opens whether or not the caller supplies `""`). A non-empty password is tried as the user password
  and then as the owner password. PdfKit exceptions are mapped as described under *Error Handling*, and a document
  with no usable pages is rejected.
- **`Open(PdfKit.PdfDocument)`** — validates the argument (`ArgumentNullException`) and wraps a PdfKit document the
  caller has already opened, building the page list from it exactly as the other overloads do (a disposed document
  surfaces PdfKit's `ObjectDisposedException`; a document without usable pages is `InvalidDataException`). The wrapper
  does not own the PdfKit document (`_ownsKit` is `false`), so `Dispose` leaves it open and the caller disposes it. Page
  indices are zero-based and index `i` is PdfKit's `Pages[i]`, the page order every overload reports. The page list is
  read once: pages added to or removed from the PdfKit document afterwards are not reflected. PdfKit's rule of one
  thread per document applies to the wrapped document as well.
- **`PageCount` / `GetPageInfo(int)`** — O(1) lookups into `_pages`; an out-of-range index throws
  `ArgumentOutOfRangeException`.
- **`Render(int, int, int, PdfRenderOptions?)`** — validates `pageIndex`, then the explicit `width` and `height`
  (each must be 1 to `Surface.MaxDimension`; the `ArgumentOutOfRangeException` names the argument and the limit and is
  thrown before anything is allocated), allocates the surface, fills the background, builds the base matrix
  (`BuildBaseCtm`), and runs PdfKit's `PdfContentInterpreter` over the page with `KitRenderDevice` as the device. The
  caller owns the returned surface.
- **`Render(int, float, PdfRenderOptions?)`** — computes the pixel size from the displayed page size times `dpi / 72`.
  When the longer side would exceed `Surface.MaxDimension`, both sides are multiplied by the same factor so that the
  longer side is exactly the limit and the aspect ratio is kept; each side is then rounded and held to at least one
  pixel, so a very thin page never rounds a side to zero. The size of the returned surface therefore shows the scale
  that was used. It then delegates to the width and height overload.
- **`BuildBaseCtm`** — maps the page's box (the CropBox clipped to the MediaBox, origin at its lower-left corner)
  to the surface: a scale of `width / boxWidth` and `height / boxHeight`, a vertical flip (PDF's y axis points up), and
  the page's rotation. `/UserUnit` is not applied: sizes are in points (1/72 inch), as before.
- **`Dispose`** — idempotent; marks the document disposed, releases the PdfKit document (only when `_ownsKit` is set; a
  document wrapped by `Open(PdfKit.PdfDocument)` stays open and owned by the caller), then drops the PdfKit caches,
  the bridged object graphs (`_kitResolved`, `_kitDictionaries`, `_kitBridged`), the resolved-font, color and soft-mask
  caches, the render budget, the pooled layers, the page list and the recorded content issues, so nothing of the
  document stays reachable from the instance. A second call is a no-op, and every other public member throws
  `ObjectDisposedException` afterwards, also for a document that has rendered pages.

### Page Size from the CropBox

The page size is the `/CropBox` (inheritable, as is the `/MediaBox`), clipped to the `/MediaBox`, which is the area
viewers display; PdfKit supplies each page's crop box already defaulted to (when absent) and clipped to the media
box. The
rotation then swaps width and height for 90 and 270 degrees. `PdfPageInfo` reports this size and `Render` maps
exactly this region to the surface, so content outside the crop box is not shown.

A `/MediaBox` that is missing or is not a rectangle of four numbers is replaced by US Letter (`[0 0 612 792]`) by
PdfKit. One that is a valid rectangle with no width or no height (for example `[0 0 0 0]`) is not, so
`ResolveDisplayBox` in this unit replaces it with the same US Letter box, as other readers do. The crop box rule then
applies to the substitute: PdfKit limited the crop box to the empty box, so the crop box entry is
read again and clipped to US Letter: the effective entry is the page's own or that of the nearest ancestor `/Pages` node
(`/CropBox` is inheritable), and the array or its numbers may be indirect. PdfKit does not expose the raw entry, so the
`/Parent` chain is walked, bounded in depth and stopping at a node already visited. A media box declared by the page
itself always wins over an inherited one, even when it is empty, so such a page is US Letter and never the size an
ancestor declares; a page that declares none inherits one (PdfKit). A crop box that is empty or does not overlap US
Letter is ignored, and so is an empty one when the media box is usable. `PdfPageInfo` therefore never reports a size
of zero for such a page, and `Render` can draw it.

### PdfKit Adapter (`PdfDocument.PdfKit*.cs`)

`KitRenderDevice` implements `PdfContentDevice`; every event calls into this unit's painting code:

- `PaintPath` fills and strokes the device-space path with the event's graphics state (`KitPaintPath`); an undeclared
  or unselectable pattern paints nothing.
- `Clip` intersects a path, a form `/BBox` or the glyph outlines of a text clip into the clip. A Type 3 glyph in a text
  clip contributes the shapes its glyph procedure fills: the procedure is run once per distinct glyph and clip against a
  collecting device (PdfKit never runs the procedure of a glyph that only clips) and placed by the glyph's text
  rendering matrix.
- `SaveState` and `RestoreState` save and restore the clip, and `KitSyncState` mirrors PdfKit's graphics state
  (colors resolved lazily at the first paint, opacities, blend mode, soft mask, line parameters) into the paint state.
- `ShowGlyph` draws the glyph outline — from the embedded font program (`TrueTypeFont`, Type 1, Type 1C or CFF,
  selected by PdfKit's glyph id or glyph name; a composite CFF font that PdfKit gives no glyph id is selected by the
  CID, through the charset of a CID-keyed program and as the glyph index itself otherwise) or from a substitute font
  chosen by the Unicode value — under PdfKit's text-rendering matrix.
- `PaintImage` decodes an image XObject or an inline image through the pixel decoders, fed with the data PdfKit
  partially decoded and its `RemainingFilters` (DCT, JPX, CCITT, JBIG2; see *Inline Images* below). A remaining filter
  that no decoder handles (an unknown name) is not drawn and is noted as unsupported, and so is a JBIG2 image that uses
  a segment type the codec does not support. A stencil mask (`/ImageMask true`, an image XObject
  or an inline image) is painted with the fill paint (see *Stencil Masks* below).
- `PaintShading` paints the `sh` operator through the shading reader.
- `BeginContent` and `EndContent` make a scope's effective resources current; a transparency group renders into a
  scratch layer and is composited with the opacity, blend mode and soft mask of the invoking state.
- `ReportIssue` records the issue and, for a limit issue, throws (see *Error Handling*).

A tiling-pattern cell and a soft-mask group run in a second interpreter over the same cache, device and render budget
with their own run state (`RunKitNested`); the cell is run with `RunForm` as a Form made from the pattern stream without
its placement entries (`ExecuteTilingCell`), so PdfKit decodes, parses and charges it like any other content. A
soft-mask group, nested Form or tiling cell that declares no `/Resources` of its own is given the resources in effect
where it was selected (the `inheritedResources` argument of `RunForm`), so the names it uses (ExtGState, XObject, and so
on) resolve against the invoking resources instead of an empty set.

### Object-Model Bridge (`PdfDocument.ObjectModel.cs`)

PdfKit objects are converted to the internal `PdfObject` tagged union on demand (references stay lazy and resolve
through PdfKit; `Resolve`/`TryResolve` follow them), so the unchanged readers of color spaces, functions, shadings,
patterns and image dictionaries operate as before. A stream keeps its PdfKit stream; `GetStreamDecodedBytes` returns
PdfKit's decoded bytes, and an image stream is bridged with the partially decoded bytes and its `/Filter` and
`/DecodeParms` rewritten to the remaining image-specific filters.

### Leniency and the Fail-Closed Boundary

The unit renders whatever can be rendered, and fails closed only for the conditions on a single, exhaustive list. The
two sets are disjoint: a condition on the fail-closed list is never tolerated, and every condition that is not on it
is tolerated.

**Fail-closed list (exhaustive).** These, and only these, make `Open`, `GetPageInfo` or `Render` throw:

1. a missing or wrong password (`UnsupportedImageFeatureException`, features `pdf-encrypted-password-required` and
   `pdf-encrypted-incorrect-password`), and unsupported encryption (`pdf-unsupported`);
2. an exhausted resource limit — PdfKit's operation, graphics-state depth and recursion-depth limits, the decoded-size
   budget, the render-wide totals of operations, glyphs, images, shadings, path segments, content bytes and values,
   image work and
   font bytes, and this unit's own form,
   soft-mask and pattern nesting depth (see *Resource Limits*) — as `InvalidDataException`;
3. data PdfKit cannot open at all (no `%PDF-` header, or no catalog even after repair) as `InvalidDataException`;
4. a document with no usable page as `InvalidDataException`;
5. a page index that does not exist as `ArgumentOutOfRangeException`.

**Skipped, not thrown (a reader failure).** The readers that turn PDF objects into pixels belong to this unit, not to
PdfKit, and throw `InvalidDataException` for malformed input and `UnsupportedImageFeatureException` for an unsupported
construct (feature tokens in the system design). That exception is the reader's signal, not the render's outcome:
the adapter catches it at the object that needed the reader and skips that object alone —

- an image (`KitPaintImage`, including a remaining filter no decoder handles) is not drawn; a bad image `/SMask` is
  ignored and the image is drawn opaque (`image-mask`); a malformed stencil (see *Stencil Masks*) is not drawn;
- a glyph run whose font program cannot be built (a symbolic font without an embedded program, an unrecognized
  `/FontFile3`, a malformed Type 1 length, a CID-keyed CFF whose `FDArray`/`FDSelect` is malformed) draws no glyph; the
  failure is cached with the font, so it is noted once;
- a shading (`sh` or pattern fill) or a tiling pattern fill paints nothing;
- an unusable color space falls back to the device space of the same component count when the space is `ICCBased`,
  `CalGray`, `CalRGB` or unknown and the count is 1, 3 or 4 (`FallbackKitColor`), and otherwise (`Indexed`,
  `Separation`, `DeviceN`, `Lab`, `Pattern`, an unusable count) the paint is skipped;
- a soft mask whose group cannot be used paints as if no mask were set (the specification has no fallback; unmasked
  keeps the readable content visible), and a transparency group with an unusable matrix paints plainly;
- the limits that bound one object (mesh vertices, patches and raster work, tile size, tint-transform work, predictor
  row size, PostScript function caps) skip that object; the render-wide budgets and nesting depth are not reader
  failures and throw.

Each skip records a `RenderNote` (see above) and the rest of the page is drawn.

**Tolerated (everything else).** Defects PdfKit tolerates — a lexical error or malformed operand list (also a stream
with so many unclosed arrays or dictionaries that PdfKit stops attempting them and reads the rest as plain tokens: one
syntax issue without a limit code, the rest of the page is drawn), an operator out
of sequence, an unknown operator, an undefined font, XObject, shading, pattern or ExtGState name, a malformed or
unusable font dictionary or encoding, a damaged or truncated filter stream, an unbalanced `Q`, a self-referencing Form
XObject, glyph procedure or transparency group, a damaged cross-reference table, a cyclic or over-deep page tree below
a usable page — are skipped and recorded in `ContentIssues`; the rest of the page is drawn. An image whose Flate stream
is truncated or fails its Adler-32 checksum is not exported by this unit (PdfKit's PNG export, which validates the Flate
data, is not used): the renderer decodes the stream tolerantly, so a stream that is complete but
fails its checksum paints all of its samples, and one that is truncated yields too few samples and the image is skipped
with a `pdf-image-malformed` note. Where PdfKit supplies no
value, a defined default applies: a color whose component count does not match its color space takes the space's
initial color, and an undeclared pattern or shading paints nothing. A cyclic or over-deep page tree is tolerated only
while at least one page is reachable; when none is, the document has no usable page (item 4).

### Error Handling

The documented exception contract (see the XML documentation of `Open` and `Render`) maps each PdfKit exception or
content issue to a CanvasNet exception as follows. The mapping reads PdfKit's stable machine-readable codes
(`PdfException.Code` and `PdfContentIssue.Code`, constants of `PdfErrorCodes`) and the exception type, never the kind
or the text of a message. `MapKitException` implements the exception entries and `KitReportIssue` the issue entries; an
issue whose code is not a limit code is tolerated. Each entry gives the signal, the CanvasNet exception and the feature
token or message.

- **Argument checks** (before PdfKit is used): a `null` stream or path throws `ArgumentNullException`; an empty or
  whitespace path throws `ArgumentException`; a page index out of range throws `ArgumentOutOfRangeException`.
- **`PdfPasswordException` with code `encryption.password-required`** (no password, or only an empty one, was
  supplied) → `UnsupportedImageFeatureException`, feature `pdf-encrypted-password-required`, PdfKit's message.
- **`PdfPasswordException` with code `encryption.password-incorrect`** (a non-empty password was supplied and
  authenticates as neither the user nor the owner password) → `UnsupportedImageFeatureException`, feature
  `pdf-encrypted-incorrect-password`, PdfKit's message.
- **`PdfUnsupportedFeatureException`** (codes `encryption.unsupported-handler`, `encryption.unsupported-version`,
  `encryption.unsupported-method`: security handler, revision or crypt filter) → `UnsupportedImageFeatureException`,
  feature `pdf-unsupported`, PdfKit's message.
- **Any other `PdfException`** from `Open`, an object lookup or a stream decode (not a PDF, no catalog after repair) →
  `InvalidDataException`, PdfKit's message, the PdfKit exception as `InnerException`.
- **A `PdfException` raised while rendering with a limit code** (`limit.decoded-size`: a stream beyond the decoded-size
  budget; `limit.exceeded`: a spent object-model limit; `limit.nesting-depth`: structures nested too deeply) →
  `InvalidDataException`, PdfKit's message, as a `PdfRenderLimitException` that no skip site swallows
  (`MapKitRenderException`, `IsLimitCode`). Every other code maps as usual and is a failure the skip site may leave out,
  among them `format.predictor-row-size`, the bound on the row size of a stream's predictor parameters: one malformed
  object, rejected at once with no work spent, so it is skipped like any unreadable object and noted
  (`pdf-image-malformed` for an image), not a render failure.
- **Empty page list** → `InvalidDataException`, message `The document has no usable pages.`, with the stable code
  `pdf-no-pages` in `Data["Code"]` (`CreateNoPagesException`), so a caller can tell it from other unreadable-input
  failures without parsing the message. The same applies to all three `Open` overloads. The page list is empty for a
  tree that lists no page, and also for every outcome in which no page can be recovered: a tree that declares or lists
  pages of which none can be recovered (missing or non-dictionary kids, a cycle back to an ancestor), a file cut off
  before its page tree, a catalog without a readable page-tree root, and a missing catalog. PdfKit records the one
  `pages.none-recoverable` error (`PdfErrorCodes.PagesNoneRecoverable`) for each of them, whatever its cause
  (`PdfDocument.DeclaredPageCount` is null when the root cannot be read); a tree that is readable and legitimately
  empty (no kids, a count of 0 or none) records no such error. This unit maps all of them to the same fail-closed case
  ("no usable pages"), because a document that shows nothing is rejected rather than rendered as a blank page. The
  code needs no separate branch and no matching of issue codes or text: it follows from the empty page list, and the
  message is this unit's own, never PdfKit's. A file that is cut off before its first object has no catalog to read
  and is the "file that cannot be opened" case instead (no code). A tree that loses only some of its pages is not an
  error: the pages that can be read are the document, and a request for a lost page is a missing page
  (`ArgumentOutOfRangeException`).
- **A `PdfContentIssue` with a limit code** (`limit.exceeded`, `limit.decoded-size` or `limit.nesting-depth`) →
  `InvalidDataException`, message `[{Kind}] {issue message}`. The kinds that carry such a code are
  `OperationLimitReached` (an operation, glyph, image, shading or path-segment limit, also when only the shared render
  budget is spent), `StateDepthExceeded` and `RecursionDepthExceeded` (nesting), `UnreadableContent` (the decoded-size
  budget, `limit.decoded-size`, or the parsed-value budget, `limit.exceeded`) and `FontError` (the font-stream budget,
  `limit.exceeded`); the issue's `LimitName` (`MaxOperations`, `MaxContentBytes`, `MaxContentValues`, `MaxFontBytes`,
  and so on) is part of PdfKit's message. The issue that says more issues were found than allowed (`limit.issues`) is
  not a limit on the work a document can demand and is tolerated.
- **The render's image work** over `MaxImageWork` (this unit's own count) → `InvalidDataException`, message
  `[OperationLimitReached] The render exceeded the limit of {limit} image work units across the page and its nested
  content.`
- **Any other `PdfContentIssue`** (operand mismatch, undefined resource, malformed font, recursive form, and so on) →
  no exception; tolerated and recorded in `ContentIssues`.
- **An image filter left in `RemainingFilters` that no decoder supports** (an unknown name) → no exception; the image
  is skipped and an `Unsupported` note with the feature `pdf-filter-{name}` is recorded. A JBIG2 image with an
  unsupported segment type is skipped the same way, with the codec's feature `jbig2-segment-type-{n}`.
- **An image, color space, function, shading, pattern or font program this unit's readers cannot interpret** → no
  exception; the object is skipped and an `Unsupported` note (the reader's feature token: `pdf-colorspace-*`,
  `pdf-shading-*`, `pdf-pattern-*`, `pdf-functiontype-*`, `pdf-font-*`, `pdf-jpx-*`, `pdf-ccittfax-*`, and so on) or a
  `Warning` note `pdf-{kind}-malformed` is recorded. When PdfKit raised the failure, the note's message ends with
  PdfKit's code in brackets (for example `[format.stream-invalid]`). A tiling pattern whose own content stream PdfKit
  could not read (an `UnreadableContent` issue of the cell's root content, with no operation) is noted the same way
  (`pdf-pattern-malformed`, ending `[content.unreadable]`): PdfKit does not tell an unsupported filter from malformed
  data in that issue's code, so it is always a `Warning`.

### Resource Limits

`PdfDocument` parses a potentially adversarial document, so every unbounded resource is capped and exhausting a cap
fails closed, except for the caps that bound one object, which skip that object (see *Leniency and the Fail-Closed
Boundary*):

- PdfKit bounds decoded stream size (decompression bombs), interpreter operations, graphics-state depth, form and
  pattern recursion and page-tree depth; the unit maps exhaustion to `InvalidDataException`.
- **Render-wide budgets.** PdfKit's limits bound one interpreter run, and a tiling cell, a soft-mask group or a Type 3
  glyph procedure is a run of its own, so every interpreter of a render is given the same `PdfInterpreterBudget`
  (`PdfInterpreterOptions.SharedBudget`, created at the start of `Render` with the totals of `RenderLimits`) and all of
  them share one `PdfInterpreterCache`. PdfKit charges each decode, parse, operation, glyph, image, shading and path
  segment of every run to the budget as well as to the run's own limit, the effective limit of a run being the smaller
  of what is left of the budget and the run's limit, and a spent budget is reported exactly like a spent run limit
  (same issues, codes and `LimitName`), so the render fails as soon as any total exceeds its limit and nesting cannot
  multiply the limits: a page with many pattern cells or mask groups that is valid run by run is still refused when the
  whole render does too much work. PdfKit counts every total itself, from the work it does, so this unit does not decode
  or parse content or fonts a second time to measure them:
  - *operations, glyphs, images, shadings, path segments* — counted by PdfKit as it executes and reports them (the
    device is not asked to report every operation: `ReportOperations` is off);
  - *content bytes and values* — the decoded length and parsed size of the page, of the root of every nested run (a
    pattern cell is run with `RunForm`, so its stream is decoded and parsed by PdfKit like any Form) and of every Form
    or Type 3 glyph procedure a run draws, once per run;
  - *font bytes* — the decoded length of a font's streams, charged to the budget when the font is loaded into the
    render's cache. The cache is created for each render and dropped at its end, so every render is charged for the
    fonts it shows (a font loaded by an earlier render is charged again, which keeps the limit a per-render bound and
    keeps decoded fonts from accumulating across the pages of a document). A font whose streams the budget refused is
    loaded without them and reported with the limit code, which fails the render;
  - *image work* — the one total PdfKit does not count, kept by this unit: one unit per pixel an inline image or a
    stencil mask declares (`/Width` x `/Height`, resolved through
    indirect references, charged before anything is decoded or allocated, at every draw), per byte PdfKit decodes for an
    inline image (charged the moment the decode returns, whether or not the image is then accepted; PdfKit offers no
    budget-limited decode for an inline image but bounds each filter's output at 64 MiB, so one decode is bounded and
    a spent budget stops the render at the next), and per pixel of the
    region a stencil paints (its footprint limited to the page and the clip, charged before the stencil is decoded, so
    a stencil wholly outside the page is not decoded at all). The limit (`MaxImageWork`, 2^28 units)
    fails the render like the others, so a Form, pattern cell or Type 3 glyph procedure that draws an inline image
    thousands of times, or a stencil that declares a huge size, cannot multiply allocation and decoding without bound
    (the count of images alone does not bound bytes). Image XObjects that are not stencils are bounded by the image
    count.

  `PdfRunStatistics` reports exactly what the render consumed (`budget.Consumed`, kept as `LastRenderStatistics` for
  tests), so the deterministic tests assert the totals over the page and every nested run directly.
- This unit caps the Form XObject nesting it drives itself (`MaxFormNestingDepth`), soft-mask nesting
  (`MaxSoftMaskNestingDepth`), the scratch-layer pool (at most four idle layers, one per distinct target size), tiling
  pattern cell size (`MaxTileSurfaceDimension`), mesh shadings (1,048,576 vertices, 65,536 patches, 2^28 raster-work
  units), function evaluation (recursion depth, calculator instruction and stack limits, sample counts), the
  tint-transform work of images, predictor row sizes and CCITT dimensions.

### Color Spaces, Functions and Images

Color-space, function and image reading is this unit's own code and is unchanged by the move to PdfKit: device,
`CalGray`/`CalRGB`/`Lab`, `ICCBased` (resolved through `/N` or `/Alternate`; profile data is never applied),
`Separation`/`DeviceN` (through the tint transform), `Indexed` and `Pattern` spaces; sampled, exponential, stitching
and PostScript calculator functions; image XObjects with `/Decode`, `/Mask` color-key arrays, `/SMask` soft masks,
DCT through `Codecs.JpegCodec` (baseline and progressive; gray, YCbCr or RGB, CMYK and YCCK, honoring
`/DecodeParms /ColorTransform`, `/Decode` and the color space), JPX through `Codecs.Jpeg2000Codec` (including
`/SMaskInData`) and CCITT Group 3 and Group 4 (see *CCITT Fax Decoding*) and JBIG2 (see *JBIG2 Decoding*).
These readers throw `InvalidDataException` for malformed input and `UnsupportedImageFeatureException` for
unsupported features, as documented in the requirements; the adapter catches those exceptions and skips the one object
(see *Leniency and the Fail-Closed Boundary*).

Every nested color-space resolution (a name looked up in `/Resources/ColorSpace`, an `ICCBased` `/Alternate`, an
`Indexed` base, a `Separation`/`DeviceN` alternate, a `Pattern` base) goes through one guarded resolver. It counts the
nesting depth against a limit of 32, and it keeps the set of color-space values being resolved on the current path, so
a color space that refers back to itself, directly or through a cycle, is caught at the first repeat. Either failure is
an `InvalidDataException`, which the adapter notes as malformed data and skips (the name-cycle case above). One case is
not a failure: an `ICCBased` `/Alternate` that cycles or nests too deeply counts as "no usable /Alternate", and the
space resolves to the device space implied by `/N`. Functions (including stitching functions that refer to
sub-functions), tiling patterns, soft-mask groups and Form XObjects have their own nesting limits; shading color spaces
and soft-mask group `/CS` entries use the same guarded resolver.

### Inline Images (`PdfDocument.InlineImages.cs`)

An inline image (`BI ... ID ... EI`) is painted by the same `KitPaintImage` as an image XObject. `BridgeInlineImage`
rebuilds it in the shape an XObject has: a stream whose entries are the image dictionary PdfKit lists (abbreviated keys
and names already expanded, so `/CS /RGB`, `/F /AHx` and an abbreviated Indexed array need no special handling) and
whose data is what PdfKit leaves after the general-purpose filters, with `/Filter` and `/DecodeParms` rewritten to the
remaining image codecs. `DecodeImageXObject` then applies every color space, bit depth, filter and `/Decode` it applies
to an XObject, and `PaintImageWithState` applies the constant opacity, blend mode, soft mask and clip. The color space
of an inline image may be a name of the drawing content's resources; the resources current when the image is drawn are
the ones of the page, the Form, the pattern cell or the Type 3 glyph procedure that contains it, so the name resolves
there and not against the page. The specification forbids `/SMask` and `JPXDecode` inline: `/SMask` is dropped and
`JPXDecode` makes the image malformed. An inline image that cannot be read (too little data, an unknown color space
name, a PdfKit decode failure that is not a spent limit) is skipped with a note like any image, and the data of inline
images is counted by PdfKit's content-value total (one unit per 32 bytes) and by the image work below). PdfKit
decodes an inline image afresh at every draw, so the bridged image is kept per parsed operation (by identity, at most 64
images and 32 MiB of decoded data per render, dropped when the render ends): a Form, pattern cell or Type 3 glyph
procedure drawn many times decodes its inline image once. Every draw is still charged the image's declared pixels to
the render's image work before the image is allocated, and a decode charges the bytes it produces the moment it returns
(also for an image rejected afterwards, such as one that uses `JPXDecode`), so repeating an
image cannot multiply work without bound (see *Resource Limits*). An inline stencil mask takes the stencil path (see
below) over the same bridge.

### Stencil Masks (`PdfDocument.Stencil.cs`)

A stencil mask (`/ImageMask true`; ISO 32000-1 section 8.9.6.2) is an image with no color of its own: its 1-bit samples
choose where the current fill paint is applied (a sample of 0 under the default `/Decode [0 1]`, of 1 under
`[1 0]`) and leave the backdrop alone elsewhere. `KitPaintImage` hands every PdfKit image event with `IsImageMask` to
`KitPaintStencil` — an image XObject, or an inline image, whose expanded dictionary and decoded
data are bridged exactly like an XObject's — and the work reuses the fill path instead of painting itself:

1. `DecodeStencilForPaint` rejects a malformed stencil with `InvalidDataException` — a `/ColorSpace` present, a
   `/BitsPerComponent` that is not exactly the number 1 (1.5 is not 1), a non-integral `/Width` or `/Height`, a DCT or
   JPX filter, or a CCITT stencil whose `/Columns` differs from its `/Width` or whose `/Rows` exceeds its `/Height`
   (the CCITT decoder sizes its buffers from those, so the declared, charged size would not bound the allocation) — and
   otherwise decodes through the gray pipeline, the same one `PdfImageDecoder` uses
   (`DecodeStencilSurface`), so `/Decode` and every 1-bit-producing filter (Flate and LZW with predictors,
   `RunLengthDecode`, ASCII filters, CCITT Group 3 and 4) apply; the result is black and opaque where the stencil marks.
   `/SMask`, `/Mask` and `/Interpolate` are not consulted.
2. `KitPaintStencil` computes the pixel region the unit square covers under the CTM, limited to the page and the current
   clip, and charges its pixel count to the render's image work first; then the stencil's declared pixels are charged
   (before the data is decoded, by the bridge) and only then is the stencil decoded and allocated. A stencil wholly
   outside the page or clip is neither charged nor decoded. `PaintStencil` then paints the region in horizontal bands of
   at most 4 Mpx (`StencilBandPixels`): each band resamples the stencil onto a band-sized scratch surface with
   `CompositeImageOntoSurface` (the compositor every image uses: area averaging when shrinking, bicubic when enlarging,
   bilinear when rotated or skewed) and reads its alpha back as coverage, so memory is bounded by the band, not the
   page; a small stencil on a large page costs only its own region. `/Interpolate` is treated as it is for any other
   image: it is not honored, the resampling is the same. A band boundary can move the float rounding of a rotated
   stencil's hard edge by a pixel.
3. Each band's coverage becomes a dense `ClipMask` (`ClipMask.FromCoverage`), intersected with the current clip, and
   the band's pixel-aligned rectangle is filled with `PaintFill`. Solid colors in every color space, tiling and shading
   patterns, constant opacity `/ca`, the blend mode, soft masks, transparency groups and Type 3 glyphs (a `d1` glyph
   procedure paints with the text's fill color) therefore apply exactly as they do to any fill. The band is a
   whole-pixel rectangle so the stencil's edge is attenuated once, by its coverage.

A stencil that cannot be read — a color space present, a bit depth other than 1, data too short, a filter failure — is
skipped with a `pdf-image-malformed` (or the feature code of an unsupported filter) note, like any image, and the page
carries on; an exhausted resource limit (including the image work) still fails the render. The decoded stencil is
bounded by the same `/Width` x `/Height` limits as any image and by the image work. A fill that cannot be resolved, or a
pattern fill whose pattern cannot be selected, paints nothing, as for a path.

### CCITT Fax Decoding

`PdfDocument.CcittFax.cs` decodes `CCITTFaxDecode` image data (ISO 32000-2 section 7.4.6, ITU-T T.4 and T.6) for the
renderer and for `PdfImageDecoder` alike. The image XObject branch resolves `/K`, `/Columns` (default 1728), `/Rows`,
`/BlackIs1`, `/EncodedByteAlign`, `/EndOfLine` and `/DamagedRowsBeforeError` into a `CcittOptions` and calls
`DecodeCcittFax`, which returns the gray samples (0 or 255), the row count and the number of repaired rows; the samples
then go through the general `/ColorSpace` pipeline (so `/Decode`, `/ImageMask` and `/BlackIs1` act the same for every
`/K`).

- **Row coding.** A row is read one-dimensionally (`CcittFaxCoding.Decode1DLine`: alternating white and black runs, each
  a chain of make-up codes ending in a terminating code, the extended make-up codes 1792 to 2560 included) or
  two-dimensionally (`CcittFaxCoding.Decode2DLine`: pass, horizontal and vertical modes against the changing elements of
  the row above, the first row being compared with an all-white line). Group 4 (`/K < 0`) rows are all two-dimensional;
  `/K = 0` rows are all one-dimensional; with `/K > 0` the tag bit after each `EOL` selects the coding of the next row
  (`1` one-dimensional). `Decode2DLine` is shared by Group 4 and the two-dimensional rows of mixed Group 3. The code
  tables, the bit reader and the two line decoders live in the core `Codecs` subsystem (`CcittFaxCoding`,
  `CcittBitReader`), because the JBIG2 MMR generic region (see *JBIG2 Decoding*) uses the same T.6 coding; this unit
  keeps the row framing, repair and packing. A row must cover exactly `/Columns` pixels: a run past the end of the row,
  a vertical mode code pointing outside it, a code no table accepts and data that ends inside the row all make the row
  damaged.
- **Row framing.** `FrameGroup3Row` finds where the next row starts: an `EOL` is eleven or more zero bits (the extra
  zeros are fill bits) and a one bit, recognized whether or not `/EndOfLine` announces it (the parameter only says that
  it is required). With `/EndOfBlock` true, six in a row, each with a tag bit of `1` for `/K > 0`, are the `RTC` and end
  the block (six `EOL` codes with another tag are not an `RTC` and are skipped like any `EOL`; a missing `RTC` is
  tolerated); with `/EndOfBlock` false the pattern is not a terminator. A row with no
  `EOL` before it starts on the next byte boundary when `/EncodedByteAlign` is true (the tag bit of mixed coding
  precedes the row even without an `EOL`); a row after an `EOL` starts right after it (and its tag bit), because an
  aligned `EOL` is filled so that the row data begins on a byte boundary. Fill bits followed by a code that starts with
  zeros (an extended make-up code, or the tag bit and a two-dimensional mode code) can look like an `EOL` in
  byte-aligned data without `EOL` codes; while no `EOL` has been seen, the aligned reading is kept as an alternative
  start and is used when the `EOL` reading does not decode as a row. `FrameGroup4Row` aligns when `/EncodedByteAlign` is
  true and, with `/EndOfBlock` true, stops at the `EOFB` (two `EOL` codes; a lone `EOL` after the alignment is a
  truncated `EOFB`), otherwise only at the end of the data (an `EOFB` is then unreadable row data); trailing zero bits
  are padding.
- **Row count.** A declared `/Rows` is authoritative: decoding stops after that many rows, whatever follows (an
  `RTC` or `EOFB` is never read), and data that ends before them is `InvalidDataException`. When `/Rows` is absent
  the rows are those the data holds, up to the image's `/Height`, ending at the `RTC`/`EOFB` (only with `/EndOfBlock`
  true) or the end of the data; the image is then `/Columns` by that many rows.
- **Damaged rows.** As ISO 32000-2 section 7.4.6 limits `/DamagedRowsBeforeError` to `/EndOfLine` true, a damaged row
  is repaired only for Group 3 with `/EndOfLine` true, and only while the count is within `/DamagedRowsBeforeError`
  (default 0): the reader resynchronizes at the next `EOL` after the row's start and the previous row (all white for
  the first) is repeated, without changing the reference line of the next row. Without an `EOL` to resynchronize at
  (Group 4, or `/EndOfLine` false) every damaged row, a row of the wrong length included, is `InvalidDataException`, as
  is any damaged row beyond the limit (the existing fail-closed path: the
  renderer skips the image with a `pdf-image-malformed` note, the decoder returns `Invalid`/`invalid-image-data`). A
  truncated last row when `/Rows` is absent is a damaged row too (repaired only with `/EndOfLine` true). Repairs are
  reported: `PdfImageDecoder` adds the
  `ccitt-damaged-rows-repaired` conversion, the renderer records the warning note
  `pdf-image-ccitt-damaged-rows-repaired`.
- **Limits.** The declared (or `/Height`) size is checked before anything is allocated (`/Columns` and `/Rows` at most
  `Surface.MaxDimension`, and the decoder's `MaxPixels`); a line that produces more than `2 * Columns + 16` changing
  elements is rejected; a run that exceeds the line is rejected as its codes arrive, so a hostile chain of make-up codes
  cannot overflow the sum. With `/Rows` absent the rows are accumulated one by one, never beyond `/Height`, so
  data that is shorter than the declared height allocates only for the rows it holds. The packed rows and the gray
  samples are allocated by the decoded row count.

### JBIG2 Decoding

`PdfDocument.Jbig2.cs` decodes `JBIG2Decode` image data (ISO 32000-1 section 7.4.7) through the core `Jbig2Codec` (see
*Jbig2Codec Unit Design*) for the renderer and for `PdfImageDecoder` alike, in the same branch of the pixel pipeline as
CCITT: an image whose only remaining filter is `JBIG2Decode` goes to `DecodeJbig2ImageXObject`, and one that combines
it with another remaining image filter is malformed. Image XObjects, stencil masks (which are bridged as gray 1-bit
images, so `/ImageMask` needs no code of its own) and inline images (`/F [/AHx /JBIG2Decode]`; an inline image cannot
name globals) all arrive there.

- **Globals.** `/DecodeParms /JBIG2Globals` must be a stream (otherwise the image is malformed); its data is decoded of
  its own filters and passed to the codec, which decodes it before the image's segments, so the symbol dictionaries
  (and code tables) it holds are available to the text regions of the image.
- **Size.** The declared `/Width` and `/Height` are the codec's `MaxWidth` and `MaxHeight`, and their product (limited
  to 2^34) its `MaxPixels`, so the decode cannot spend more than what the renderer or the export has already charged: a
  page larger than declared is a limit error (malformed data), a smaller one is taken as it is, as the decoded size of a
  `DCTDecode` or `CCITTFaxDecode` image is. An export has no per-side ceiling, so a page wider than
  `Surface.MaxDimension` is delivered when its pixel count is within `MaxPixels`. The symbol, instance and table limits
  keep their defaults (`Jbig2DecoderLimits`), which suit scanned documents.
- **Samples.** JBIG2 black (1) becomes the `DeviceGray` sample 0 and white 255 (1 and 0 for an `/Indexed` image, whose
  samples are palette indices), one row at a time, so the image is never held as a byte per pixel; `/Decode` is applied
  to the row and each pixel goes through `SamplesToColor`. `/ColorSpace` defaults to `DeviceGray` and must have one
  component (`pdf-jbig2-colorspace` otherwise, reported by the decoder as `unsupported-color-space`).
- **Failures.** A codec `UnsupportedImageFeatureException` (feature `jbig2-segment-type-N`, `jbig2-file-header`, ...)
  skips the image and is noted with its own feature as the code and the message that names the segment type; the
  decoder reports it as `Unsupported` with the reason code `unsupported-jbig2`. Damaged data is `InvalidDataException`:
  the renderer notes `pdf-image-malformed`, the decoder returns `Invalid` with `invalid-image-data`.

**Tint-transform work and caches.** A multi-component `/DeviceN` image converts each pixel through the tint transform.
The converter charges every uncached evaluation its estimated cost against a per-image budget of 2^30 cost units and
makes the image unreadable (`UnsupportedImageFeatureException`, feature `pdf-image-tint-budget`) when it is exceeded; it
memoizes results per distinct raw sample tuple in a cache capped at 65,536 entries, whose output is identical to
uncached evaluation; and sampled (`/FunctionType 0`) functions read byte-aligned samples through a fast path that
returns the same values as the bitwise reader. The cache and the fast path are performance properties verified by
regression tests (`PdfDocument_Tint_DeviceNImageCache_*`,
`PdfDocument_Tint_SampledFunctionReadSample_FastPathMatchesBitwise`), not requirements; the budget is evidenced by
`CanvasNetPdf-PdfDocument-TintImageWorkBound`.

**Function limits.** The function readers throw `InvalidDataException` for a self-referencing or more than 32 levels
deep stitching chain, and for a PostScript calculator program beyond the limits of 100 operand-stack entries, 8,192
instructions, 16 nesting levels, 65,536 executed instructions and 256 KiB of source. A multi-input sampled function
supports up to 8 inputs, sample widths of 1, 2, 4, 8, 12, 16, 24 and 32 bits, 2^22 samples and 32 outputs; the
single-input resolver rejects a multi-input function with `UnsupportedImageFeatureException` (feature
`pdf-function-multiinput`). These readers are reached through the shading and color-space readers, which skip the one
object that uses a function the readers reject.

### `/Pattern` Color Space (Shading and Tiling Patterns)

A `/Pattern` color space selects a pattern from `/Resources/Pattern` (PdfKit's `scn` event supplies the name and any
tint components). A `/PatternType 2` pattern resolves its `/Shading` (`/ShadingType` 2 axial, 3 radial, 4 to 7 mesh;
type 1 function-based shadings are unsupported) and paints an axial or radial gradient — the function sampled at
evenly spaced points across `/Domain` with an exact hard stop at every function breakpoint, `/Extend` honored per end,
the pattern's `/Matrix` composed with the page's initial matrix — or an offscreen mesh bitmap (type 4 and 5 triangles,
type 6 and 7 patches tessellated 16 by 16, barycentric interpolation, pixel-center sampling, vertices and patches on
byte boundaries). The `sh` operator paints the same shadings, composed with the current matrix and bounded by the
shading's `/BBox` or the surface. A `/PatternType 1` pattern renders one cell offscreen (sized from `/XStep` and
`/YStep` and the pattern-to-device scale, at most `MaxTileSurfaceDimension` pixels per side) through a nested
interpreter run and repeats it as a `Drawing.TilePaint`; an uncolored pattern (`/PaintType 2`) is recolored with the
tint while keeping each pixel's alpha. Malformed shading or pattern dictionaries (`InvalidDataException`) and
unsupported types, color spaces and per-object limits (`UnsupportedImageFeatureException`) make the reader throw; the
shading or pattern fill is then skipped and noted.

### Opacity, Blend Modes, Transparency Groups and Soft Masks

PdfKit's graphics state carries the constant opacities (`/ca`, `/CA`), the blend mode (`/BM`), the soft mask
(`/SMask`) and the line parameters; the unit applies them.

- **Painting** (`PaintBlended`, `PdfDocument.Blend.cs`) is the choke point for every painted object. With the Normal
  blend mode and no soft mask the opacity is folded into the color's alpha; otherwise the object paints at full
  opacity onto a scratch layer, the layer's alpha is multiplied by the soft mask and the layer composites onto the
  target with ISO 32000-1 section 11.3.5's separable and non-separable blend functions on straight-alpha pixels.
  Fills and strokes of `B`, `b` and text render modes 2 and 6 composite separately.
- **Transparency groups** (`PdfDocument.TransparencyGroup.cs`) — a Form XObject with `/Group /S /Transparency` renders
  into a layer rented over the clipped region of its `/BBox`, with opacity, blend mode and soft mask reset inside the
  group, and the layer composites with the state current at `Do`. Groups render as isolated, non-knockout groups, the
  group color space is not consulted (blending is in device RGB), and a page-level `/Group` is ignored. Nesting is
  bounded by `MaxFormNestingDepth`.
- **Soft masks** (`PdfDocument.SoftMask.cs`) — a luminosity or alpha mask group renders lazily, once, to one byte per
  pixel of its region (`/BC` backdrop, `/TR` transfer table), shared by every copy of the graphics state, and is
  nested at most `MaxSoftMaskNestingDepth` levels. A mask group that cannot be used leaves the mask unapplied (noted).
  The mask group inherits the resources in effect where `gs` set the mask: the adapter remembers them when the mask is
  first met (at the latest when a Form is entered), so a Form drawn afterwards cannot supply its own.
- Approximations: knockout (`/K`) and non-isolated (`/I false`) group semantics, `/Matte`, stencil `/Mask` streams,
  overprint, transfer functions and ICC profile data are not implemented.

### Dependencies

- `DemaConsulting.PdfKit.Core` (Shared Package) — `PdfDocument.Open`, the page list and objects, `PdfStream.Decode`,
  `PdfContentInterpreter`, `PdfContentDevice`, `PdfInterpreterOptions`, `PdfInterpreterCache`, the graphics-state,
  color, soft-mask and font types, and the `PdfException` hierarchy; see `../shared/pdf-kit.md`
- `Canvas.Surface` and `Canvas.Rgba32` (core `CanvasNet`) — the `Render` result, every paint destination and color
- `Codecs.UnsupportedImageFeatureException`, `Codecs.JpegCodec`, `Codecs.Jpeg2000Codec` (core `CanvasNet`) — the
  exception the readers throw for an unsupported feature and the DCT and JPX pixel decoders
- `Geometry.PathBuilder`/`Path` and `Drawing.PathFiller`/`PathStroker`/`StrokeStyle`, `Drawing.Gradient` types and
  `Drawing.TilePaint` (core `CanvasNet`) — path construction, fills, strokes, gradients and tiles
- `Fonts.TrueTypeFont`, `Fonts.FontChain` (core `CanvasNet`, over the `DemaConsulting.Fonts` packages) — glyph outlines
  of embedded TrueType, Type 1, Type 1C and CFF programs, installed or standard-chain fallback fonts and per-character
  glyph fallback
- BCL `System.Numerics.Matrix3x2`/`Vector2` — transformation math

### Callers

None within this repository apart from `PdfImageSource`, which uses it, and `PdfImageDecoder`, which runs the image
pipeline of this unit on a throw-away host instance (`CreateImageHost`; see *PdfImageDecoder Unit Design*,
`pdf-image-decoder.md`). `PdfDocument` is otherwise a public entry point of the package for external callers.

### Image Source

`PdfImageSource` (`PdfImageSource.cs`) is the `IImageSource` of the package for `.pdf` files, so that a document can
link to a PDF file through the shared `FolderImageResolver`; it draws the **first page, or the page the fragment of the
link names** (`report.pdf#page=3`). The source implements `IFragmentImageSource` (`FragmentParameters` is `["page"]`)
and reads `request.Fragment.GetPositiveInt32("page")` before it reads the file, so an unusable value
(`image-fragment-invalid` through `ImageSourceRefusedException`) costs nothing. `Render(request)` opens the document
with `PdfDocument.Open(request.OpenContent())`, throws `ImageSourceRefusedException` with the code
`image-page-out-of-range` when the page is beyond `PageCount`, takes the displayed (rotation-adjusted, CropBox) size of
the chosen page from `GetPageInfo` at 96 dots per inch as the natural size (points times 96/72, rounded, reduced with
the aspect ratio kept when its longer side would exceed `Surface.MaxDimension`), asks
`request.SizeFor(naturalWidth, naturalHeight, fitInside: true)` for the largest size of the aspect ratio of the page
inside the requested box, charges that size with `request.EnsureWithinBudget(width, height)` (a size that does not fit
in the live budget is refused with `ImageSourceBudgetException` before any surface is allocated; the contract is on
`ImageSourceRequest`), and draws it with
`Render(index, width, height, new PdfRenderOptions { BackgroundColor = transparent })`, so the page is sharp at the size
of its placement, not distorted, and the embedding document shows through. The document cannot be canceled while it
draws, so the cancellation token is checked before the document is opened and before it is drawn. The page is drawn as
well as it can be: the notes the render recorded for the objects it skipped (see *Leniency and the Fail-Closed
Boundary*) are returned as `ImageSourceDiagnostic`s of the result — `Unsupported` with the feature code for a construct
the library does not support, `Warning` with `pdf-{kind}-malformed` for malformed data — each with the 1-based `Page`.
With `ThrowOnUnsupportedFeature` the source throws `UnsupportedImageFeatureException` (after drawing) at the first
`Unsupported` note; malformed data is never an error. The class is stateless, thread-safe, claims no URI scheme, and
references only the core package.

The behavior of the class is specified by the `CanvasNetPdf-PdfDocument-ImageSource` requirement and verified by
`PdfImageSourceTests.cs`. Its **callers** are the shared `FolderImageResolver` of the core package (through
`IImageSource`), the `CanvasNetViewer` system, which lists it with the other built-in sources, and applications. The
unit depends on the core package only through the `ImageSources` contract types.
