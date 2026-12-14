# System Verification Design

This document describes the system-level verification strategy for CanvasNetPdf.

## Verification Approach

The CanvasNetPdf system is verified through system-level integration tests that exercise the
library as a whole from the perspective of a consumer. Tests instantiate the library using its
public API and assert on observable outputs, without relying on knowledge of internal
implementation details. No mocking or stubbing is required at the system level — the entire
integrated system is exercised as it would be used by a real caller.

System tests reside in `PdfSystemIntegrationTests.cs` within the
`DemaConsulting.CanvasNet.Pdf.Tests` project.

## Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Dependencies**: No external services, databases, or network access required
- **Isolation**: Each test method constructs its own test fixtures; no shared state between tests

## External Interface Simulation

The system has no external network or service interfaces requiring simulation - no HTTP calls,
databases, or remote services are involved. It does support local file-path-based I/O through its
public API (`Open(string path)` reads a PDF document from a local file path), which system tests
exercise against the hand-authored fixture files in `PdfFixtures/`. System tests call the public
API directly with controlled inputs and verify returned values and thrown exceptions.

## System-Level Test Scenarios

### Integration: Pdf Open Returns Expected Page Count

**Test**: `CanvasNetPdf_SystemIntegration_PdfOpen_ReturnsExpectedPageCount`

Exercises end-to-end system behavior for `Open`/`PageCount`/`GetPageInfo`/`Render`: opens a
multi-page fixture once through the public API, asserts `PageCount`, then calls `GetPageInfo` for
two different pages and `Render` for two different pages against the *same* opened instance.
Confirms the "parse once, reused across every subsequent call" property — one no stateless
design could express — and serves as the shared platform-proof test referenced by every
`CanvasNetPdf-Platform-*` requirement.

### Integration: Pdf Get Page Info Reports Rotated Dimensions

**Test**: `CanvasNetPdf_SystemIntegration_PdfGetPageInfo_ReportsRotatedDimensions`

Exercises end-to-end system behavior for rotation-adjusted page sizing: opens a fixture
containing a page with a non-zero `/Rotate` value through the public API, then calls
`GetPageInfo`. Asserts the reported `Width`/`Height` are swapped relative to the page's raw
`/MediaBox` and `Rotation` reports the effective normalized value, confirming page-tree
inheritance and rotation normalization integrate correctly with the public API.

### Integration: Pdf Render Returns Opaque White Sized Surface

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_ReturnsOpaqueWhiteSizedSurface`

Exercises end-to-end system behavior for `Render`: calls the public `Render` API for a valid page
index and caller-chosen size, against a fixture with no `/Contents`. Asserts the returned
`Surface` has exactly the requested dimensions and every pixel is opaque white, confirming the
documented "a page with no content renders at its default background color" behavior (opaque
white, matching most real-world PDF renderers) is honored at the system's own public entry
point.

### Integration: Pdf Render Filled Rectangle And Stroked Line Paints Expected Pixels

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_FilledRectangleAndStrokedLine_PaintsExpectedPixels`

Exercises end-to-end system behavior for the Phase 2 content-stream interpreter: calls the public
`Render` API against a hand-authored fixture containing a filled rectangle and a stroked vertical
line. Asserts specific opaque-black pixels inside the rectangle and along the stroked line, and
specific fully-transparent pixels away from both, confirming real path geometry is rasterized to
the correct device-pixel positions through the system's own public entry point (not merely that
"something non-blank" was painted).

### Integration: Pdf Render Rotated Page Maps Geometry To Correct Pixel Position

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_RotatedPage_MapsGeometryToCorrectPixelPosition`

Exercises end-to-end system behavior for the base CTM's rotation handling: calls the public
`Render` API against a hand-authored, `/Rotate 90` fixture containing a deliberately asymmetric
filled rectangle, at the fixture's own rotation-swapped display size. Asserts the rectangle's
interior is opaque black at its mathematically correct rotated position, and asserts a specific
pixel where a 270-instead-of-90 rotation-sign regression would incorrectly paint it is untouched,
confirming `/MediaBox`/`/Rotate`-to-device-pixel-space correctness through the system's own public
entry point.

### Integration: Pdf Validation Null Null Stream Throws Argument Null Exception

**Test**: `CanvasNetPdf_SystemIntegration_PdfValidationNull_NullStreamThrowsArgumentNullException`

Exercises end-to-end system behavior for null-argument validation: calls the public `Open` API
with a null stream. Asserts `ArgumentNullException` is thrown, confirming the documented
validation contract is honored at the system's own public entry point, before any parsing is
attempted.

### Integration: Pdf Dispose Object Disposed Exception After Dispose

**Test**: `CanvasNetPdf_SystemIntegration_PdfDispose_ObjectDisposedExceptionAfterDispose`

Exercises end-to-end system behavior for disposal: opens a fixture through the public API, calls
`Dispose()` twice (confirming idempotency), then calls `PageCount`, `GetPageInfo`, and `Render`.
Asserts each throws `ObjectDisposedException`, confirming the documented disposal contract is
honored across every other public member.

### Integration: Pdf Encrypt Detection Encrypted Trailer Throws Unsupported Image Feature Exception

**Test**: `CanvasNetPdf_SystemIntegration_PdfEncryptDetection_EncryptedTrailerThrowsUnsupportedImageFeatureException`

Exercises end-to-end system behavior for unsupported-encryption detection: calls the public `Open` API
against a fixture whose trailer contains an `/Encrypt` key naming a security handler that is not
`/Standard`. Asserts `Codecs.UnsupportedImageFeatureException` is thrown with
`Feature == "pdf-unsupported"`, confirming an unsupported encrypted document is rejected, distinguishably from a
missing or wrong password, rather than silently mis-parsed at the system's own public entry point.

### Integration: Pdf Open Encrypted Rc4 Correct User Password Decrypts And Renders Expected Pixels

**Test**: `CanvasNetPdf_SystemIntegration_PdfOpen_EncryptedRc4_CorrectUserPassword_DecryptsAndRendersExpectedPixels`

Exercises end-to-end system behavior for genuinely successful decryption: a synthetic, in-memory
RC4 128-bit (`/V 2`/`/R 3`) encrypted PDF is built with a file key derived from a real, non-empty
user password, then opened through the public `Open(Stream, string?)` API with that correct
password supplied and rendered through the public `Render` API. Asserts the encrypted content
stream's rectangle-fill operator actually painted the expected opaque-black device pixel (and a
pixel outside its footprint remains transparent), confirming the encrypted bytes were genuinely
decrypted to real plaintext content and rendered - not merely that `Open` accepted the password
without throwing.

### Integration: Pdf Render Colored Rectangle Fill Paints Expected Rgb Pixels

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_ColoredRectangleFill_PaintsExpectedRgbPixels`

Exercises end-to-end system behavior for the Phase 3 device-color operators: calls the public
`Render` API against a hand-authored fixture using `rg` to fill a rectangle opaque red. Asserts a
specific interior pixel is opaque red and a specific exterior pixel remains transparent,
confirming real device color (not merely solid opaque black) is rasterized through the system's
own public entry point.

### Integration: Pdf Render Image X Object Placement Composites Expected Pixels

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_ImageXObjectPlacement_CompositesExpectedPixels`

Exercises end-to-end system behavior for the Phase 3 image-XObject pipeline: calls the public
`Render` API against a hand-authored fixture placing a 2x2 `DeviceRGB` `FlateDecode` image
XObject via `cm`/`Do`. Asserts the four composited device pixels match the fixture's known source
image quadrants, and a pixel outside the placed image's device-space footprint remains
transparent, confirming stream decoding, sample-to-color conversion, and unit-square-to-device
compositing all integrate correctly through the system's own public entry point.

### Integration: Pdf Render Form X Object Paints Nested Content Stream

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_FormXObject_PaintsNestedContentStream`

Exercises end-to-end system behavior for the `/Subtype /Form` XObject pipeline: calls the public
`Render` API against a synthetic, in-memory fixture whose page content stream invokes `/Fm0 Do`,
where `/Fm0` is a genuine `/Type /XObject /Subtype /Form` XObject carrying its own nested
rectangle-filling content stream. Asserts the Form's nested content actually painted the expected
opaque-black device pixel (and a pixel outside its footprint remains transparent), confirming the
Form XObject is genuinely executed end-to-end through the system's own public entry point - not
merely that `Do` fails to throw.

### Integration: Pdf Render ExtGState Opacity And Blend Mode Paints Expected Pixels

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_ExtGStateOpacityAndBlendMode_PaintsExpectedPixels`

Exercises the `gs` operator end-to-end: calls the public `Render` API against a synthetic, in-memory fixture whose
page content stream fills a red square under a `/ca 0.5` ExtGState inside `q`/`Q`, then fills a cyan square and a
yellow square over it under a `/BM /Multiply` ExtGState. Asserts the red square reads about `(255, 128, 128)` over the
opaque white page and the overlap reads green, confirming opacity and blend mode reach the painted pixels through the
system's own public entry point.

### Integration: Pdf Render Transparency Group Composites As One Object

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_TransparencyGroup_CompositesAsOneObject`

Exercises transparency groups end-to-end: calls the public `Render` API against a synthetic, in-memory fixture whose
page content stream draws, under a `/ca 0.5` ExtGState, a Form XObject with `/Group << /S /Transparency /I true >>` that
fills two overlapping opaque red squares. Asserts a pixel in one square and a pixel in the overlap both read about
`(255, 128, 128)` (the group composites as one object, so the overlap is not darker) and a pixel outside the group stays
white, through the system's own public entry point.

### Integration: Pdf Render Soft Mask Limits Paint To Masked Area

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_SoftMask_LimitsPaintToMaskedArea`

Exercises ExtGState soft masks end-to-end: calls the public `Render` API against a synthetic, in-memory fixture whose
page content stream fills the upper half red under an `/SMask` luminosity mask (a transparency-group Form that is white
on the left half and black on the right) inside `q`/`Q`, then fills the lower half red after the `Q`. Asserts the upper
fill reads red on the left and white on the right while the lower fill reads red on both sides, through the system's own
public entry point.

### Integration: Pdf Render Self Referencing Form X Object Is Skipped

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_SelfReferencingFormXObject_IsSkipped`

Exercises the Form XObject recursion handling end-to-end: calls the public `Render` API against a synthetic, in-memory
fixture whose page invokes a transparency-group Form that invokes itself. Asserts `Render` returns normally (PdfKit
skips the recursive form) rather than overflowing the stack, through the system's own public entry point.

### Integration: Pdf Render Form X Object BBox Clips Content

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_FormXObjectBBox_ClipsContent`

Exercises Form `/BBox` clipping end-to-end for a Form with no `/Group`: a full-page red fill from a Form whose `/BBox`
covers the left half. Asserts the left half reads red and the right half stays white.

### Integration: Pdf Render Transparency Group BBox Clips Content

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_TransparencyGroupBBox_ClipsContent`

The same fixture with a `/Group << /S /Transparency >>` on the Form. Asserts the same clipped result, so the clip
applies to groups as well as plain Forms.

### Integration: Pdf Render Transparency Group Blend Mode Blends Group With Backdrop

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_TransparencyGroupBlendMode_BlendsGroupWithBackdrop`

A cyan page, then a yellow group of two overlapping squares drawn under `/BM /Multiply`. Asserts the group (including
the overlap) reads green and the page outside it stays cyan.

### Integration: Pdf Render Transparency Group Graphics State Starts With Opaque Normal

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_TransparencyGroupGraphicsState_StartsWithOpaqueNormal`

A group drawn at `/ca 0.5` whose left half is painted with no `gs` and whose right half is painted after an inner
`/ca 0.5`. Asserts the left half reads `(255,128,128)` (opacity reset to 1 inside, applied once to the group) and the
right half `(255,191,191)` (inner 0.5 then group 0.5).

### Integration: Pdf Render Nested Transparency Groups Composite As One Object

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_NestedTransparencyGroups_CompositeAsOneObject`

An outer group draws an inner group of two overlapping red squares at `/ca 0.5`. Asserts the squares and their overlap
all read `(255,128,128)`, so the inner group composited as one object into the outer group's layer.

### Integration: Pdf Render Transparency Group Attributes Render Isolated Non Knockout

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_TransparencyGroupAttributes_RenderIsolatedNonKnockout`

A group declaring `/I false /K true /CS /DeviceRGB` holding two overlapping squares each painted at `/ca 0.5`. Asserts
the render succeeds and the overlap accumulates (`(255,64,64)` against `(255,128,128)` elsewhere), as an isolated,
non-knockout group does.

### Integration: Pdf Render Form Without Transparency Group Paints Directly

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_FormWithoutTransparencyGroup_PaintsDirectly`

Two Forms of overlapping squares drawn at `/ca 0.5`, one with no `/Group` and one whose `/Group` has `/S /Other`.
Asserts the overlap of each reads `(255,64,64)` while the rest reads `(255,128,128)`: neither is composited as a group.

### Integration: Pdf Render Page Group Is Ignored

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_PageGroup_IsIgnored`

A page carrying a page-level transparency `/Group` paints two overlapping squares at `/ca 0.5`. Asserts the render
succeeds and the overlap accumulates (`(255,64,64)`), exactly as it does without the page group.

### Integration: Pdf Render Alpha Soft Mask Uses Group Alpha

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_AlphaSoftMask_UsesGroupAlpha`

An `/Alpha` soft mask whose group paints only the left half, in black. Asserts a full-page red fill shows on the left
(where the group has alpha, although black) and not on the right.

### Integration: Pdf Render Luminosity Soft Mask Backdrop Decides Mask Outside Group

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_LuminositySoftMaskBackdrop_DecidesMaskOutsideGroup`

A luminosity mask whose white group is bounded to the left half and whose `/BC` is `[1]`. Asserts a full-page red fill
shows on both halves, the right half taking the white backdrop's luminosity.

### Integration: Pdf Render Soft Mask Transfer Remaps Mask

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_SoftMaskTransfer_RemapsMask`

A white-left, black-right luminosity mask with an inverting `/TR` (type 2). Asserts the fill shows on the right and
not on the left.

### Integration: Pdf Render Soft Mask None Removes Mask

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_SoftMaskNone_RemovesMask`

A soft mask set and then cleared with `/SMask /None` before a full-page red fill. Asserts both halves read red.

### Integration: Pdf Render Soft Mask Applies To Strokes Images And Groups

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_SoftMask_AppliesToStrokesImagesAndGroups`

Under a white-left, black-right luminosity mask: a blue stroked band, a red 1x1 image stretched across a band, and a
red transparency group. Asserts each shows on the left half and is hidden on the right.

### Integration: Pdf Render Malformed Soft Mask Is Ignored

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_MalformedSoftMask_IsIgnored`

Two soft-mask entries, one with an unknown `/S` and one with no `/G`, each followed by a red fill of half the page.
Asserts the render succeeds and both halves read red (unmasked).

### Integration: Pdf Render Self Referencing Soft Mask Is Bounded

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_SelfReferencingSoftMask_IsBounded`

A mask group that sets itself as its own soft mask. Asserts the render completes and the fill still shows on the left
(where the group is white) and not on the right.

### Integration: Pdf Render ExtGState Stroke Opacity Paints Expected Pixels

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_ExtGStateStrokeOpacity_PaintsExpectedPixels`

Exercises the `/CA` stroke opacity end-to-end: calls the public `Render` API against a synthetic, in-memory fixture
whose page content stream strokes a 20-wide blue line under a `/CA 0.5` ExtGState and then fills an opaque red square
(the fill opacity `/ca` stays at its default). Asserts the line reads about `(128, 128, 255)` over the opaque white
page and the red square stays `(255, 0, 0)`, confirming the stroke opacity reaches stroked pixels, and only stroked
pixels, through the system's own public entry point.

### Integration: Pdf Render ExtGState Line Parameters Paints Expected Pixels

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_ExtGStateLineParameters_PaintsExpectedPixels`

Exercises the ExtGState line parameters end-to-end: calls the public `Render` API against a synthetic, in-memory
fixture whose page content stream strokes a horizontal line under an ExtGState that sets `/LW 20`, `/LC 0` and
`/D [[20 20] 0]`. Asserts a pixel 8 rows from the centerline inside the first dash is black, a pixel in the first gap is
white, and a pixel 20 rows from the centerline is white, confirming the line width and dash pattern reach the stroked
pixels through the system's own public entry point.

### Integration: Pdf Render Embedded True Type Font Text Paints Glyph Strokes Not Counters

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_EmbeddedTrueTypeFontText_PaintsGlyphStrokesNotCounters`

Exercises end-to-end system behavior for the Phase 4 text-rendering pipeline: calls the public
`Render` API against a hand-authored fixture with a real, embedded (`/FontDescriptor/FontFile2`)
copy of the shared `OpenSans-Regular.ttf` production font, drawing `"HO"` at font size 60 with
the default `/WinAnsiEncoding` via `BT`/`Tf`/`Td`/`Tj`/`ET`. Rather than hardcoding font-specific
pixel numbers, the test independently loads the same real font through
`Fonts.TrueTypeFont` and re-derives the expected device-pixel positions of real glyph ink from
the font's own outline/metrics via the documented text-rendering-matrix formula. Asserts a pixel
inside `'H'`'s left stroke is opaque, a pixel at the exact center of `'O'`'s bounding box (its
hollow counter) is transparent, and the canvas's far corners remain transparent, confirming
font-dictionary resolution, `/Encoding` mapping, glyph-outline transformation, and glyph painting
all integrate correctly through the system's own public entry point with a real font file (not a
hand-rolled synthetic one).

### Integration: Render Text After Scaling Cm Only Paints When Scale Is Scoped By Q

**Test**: `CanvasNetPdf_SystemIntegration_RenderTextAfterScalingCm_OnlyPaintsWhenScaleIsScopedByQ`

A `[Theory]` over a synthetic, in-memory document that draws a scaled rectangle via `cm` and
then shows text, with the `cm` either wrapped in `q`/`Q` or left unbalanced. Asserts the text
paints ink when scoped and paints none when unscoped (the scale persists, PDF 32000-1 §8.4.2,
carrying the text off the page), confirming the renderer applies the persisted CTM to later
text exactly as the specification requires.

### Integration: Render Type0 Composite Font Paints Expected Glyph Ink

**Test**: `CanvasNetPdf_SystemIntegration_RenderType0CompositeFont_PaintsExpectedGlyphInk`

Exercises end-to-end system behavior for the Phase 9 Type0/Identity-H/CIDFontType2 composite-font
text-rendering pipeline: calls the public `Render` API against a hand-authored fixture with a
real, embedded (descendant `/FontDescriptor/FontFile2`) copy of the shared `OpenSans-Regular.ttf`
production font, a non-identity `/CIDToGIDMap` stream remapping CID 1/2 to the glyph indices of
`'H'`/`'O'`, and an explicit `/W` array declaring their advance widths, drawing the 2-byte
Identity-H codes `0001 0002` at font size 60 via `BT`/`Tf`/`Td`/`Tj`/`ET`. Rather than hardcoding
font-specific pixel numbers, the test independently loads the same real font through
`Fonts.TrueTypeFont` and re-derives the expected device-pixel positions of real glyph ink from
the font's own outline, looked up directly by glyph index (bypassing `cmap` entirely, exactly as
the composite code path does), combined with the fixture's own declared `/W` advance widths
(composite fonts never fall back to the font's own metrics). Asserts a pixel inside `'H'`'s left
stroke is opaque, a pixel at the exact center of `'O'`'s bounding box (its hollow counter) is
transparent, a pixel one full CID-2 advance width past `'O'`'s own origin is transparent, and the
canvas's far corners remain transparent, confirming Type0 font-dictionary resolution,
`/CIDToGIDMap` remapping, `/W`-declared advance widths, 2-byte code decoding, glyph-outline
transformation, and glyph painting all integrate correctly through the system's own public entry
point with a real font file (not a hand-rolled synthetic one).

### Integration: Render Cid Font Type0 Composite Font Paints Expected Glyph Ink

**Test**: `CanvasNetPdf_SystemIntegration_RenderCidFontType0CompositeFont_PaintsExpectedGlyphInk`

Exercises end-to-end system behavior for the Phase 12 `/CIDFontType0` composite-font text-rendering
pipeline: calls the public `Render` API against a hand-authored, entirely synthetic
fixture whose descendant font's `/FontDescriptor/FontFile3` is a synthetic, non-CID-keyed,
`/OpenType`-wrapped CFF program (built via `SyntheticFontBuilder.Cff` - no third-party font
asset), with no `/CIDToGIDMap` declared (identity CID-to-glyph-index is used unconditionally for
this subtype). The content stream draws the 2-byte Identity-H code `0001` (CID 1, resolving to
GID 1, a filled square glyph) at font size 20 on a 100x100 `/MediaBox`. Asserts the glyph's
expected design-space square is painted as real ink at its correctly transformed device-pixel
position, and the canvas's far corners remain transparent, confirming `/CIDFontType0` resolution
and CFF/Type2-charstring outline decoding integrate correctly through the system's own public
entry point.

### Integration: Render Embedded Type1 Font Paints Expected Glyph Ink

**Test**: `CanvasNetPdf_SystemIntegration_RenderEmbeddedType1Font_PaintsExpectedGlyphInk`

Exercises end-to-end system behavior for the Phases B/C/D `/Subtype /Type1` simple-font text-rendering
pipeline: calls the public `Render` API against a hand-authored, entirely synthetic
fixture built via `SyntheticFontBuilder.Type1` (no third-party font asset), whose embedded
classic PostScript `/FontDescriptor/FontFile` program's `A` glyph is a filled square, drawn at
font size 20 on a 100x100 `/MediaBox` - deliberately matching the `/CIDFontType0` composite-font
scenario's own glyph design/placement convention. Asserts the glyph's expected design-space
square is painted as real ink at its correctly transformed device-pixel position, and the
canvas's far corners remain transparent, confirming embedded classic Type 1 font-program
resolution and Type 1 charstring outline decoding integrate correctly through the system's own
public entry point.

### Integration: Pdf Render Lzw Decode Content Stream Paints Expected Pixels

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_LzwDecodeContentStream_PaintsExpectedPixels`

Exercises end-to-end system behavior for the Phase 7 `LZWDecode` content-stream filter: calls the
public `Render` API against a hand-authored fixture whose `/Contents` stream is PDF-variant
LZW-compressed. Asserts the same interior-opaque-red/exterior-transparent pixel pattern as the
uncompressed device-color fixture, confirming the decoded operator text is parsed and rendered
identically to an uncompressed content stream through the system's own public entry point.

### Integration: Pdf Render Ascii85 Decode Content Stream Paints Expected Pixels

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_Ascii85DecodeContentStream_PaintsExpectedPixels`

Exercises end-to-end system behavior for the Phase 7 `ASCII85Decode` content-stream filter: calls
the public `Render` API against a hand-authored fixture whose `/Contents` stream is base-85
armored (terminated by `~>`). Asserts the same interior-opaque-red/exterior-transparent pixel
pattern, confirming `ASCII85Decode` decoding integrates correctly through the system's own public
entry point.

### Integration: Pdf Render Ascii Hex Decode Content Stream Paints Expected Pixels

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_AsciiHexDecodeContentStream_PaintsExpectedPixels`

Exercises end-to-end system behavior for the Phase 7 `ASCIIHexDecode` content-stream filter:
calls the public `Render` API against a hand-authored fixture whose `/Contents` stream is
hex-digit-pair armored (terminated by `>`). Asserts the same interior-opaque-red/
exterior-transparent pixel pattern, confirming `ASCIIHexDecode` decoding integrates correctly
through the system's own public entry point.

### Integration: Pdf Render Run Length Decode Content Stream Paints Expected Pixels

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_RunLengthDecodeContentStream_PaintsExpectedPixels`

Exercises end-to-end system behavior for the Phase 7 `RunLengthDecode` content-stream filter:
calls the public `Render` API against a hand-authored fixture whose `/Contents` stream is a
single PackBits-style literal run. Asserts the same interior-opaque-red/exterior-transparent
pixel pattern, confirming `RunLengthDecode` decoding integrates correctly through the system's
own public entry point.

### Integration: Render Standard14 Helvetica Without Embedded Font Paints Visible Glyph Ink

**Test**: `CanvasNetPdf_SystemIntegration_RenderStandard14HelveticaWithoutEmbeddedFont_PaintsVisibleGlyphInk`

Exercises end-to-end system behavior for the Phase 6 font-fallback substitution path: calls the
public `Render` API against a synthetic, in-memory single-page document declaring a
`/BaseFont /Helvetica` font resource with no embedded `/FontFile2`. Since the actual substitute
font (a matching system font, or the bundled Liberation Sans fallback) genuinely varies across
the Windows/Linux/macOS CI matrix, asserts the strongest platform-independent property: at least
one visibly-painted (non-transparent) pixel appears somewhere on the canvas, confirming the
fallback path genuinely renders a substitute glyph rather than merely not throwing.

### Integration: Render Symbol Font Without Embedded Font Paints Visible Glyph Ink

**Test**: `CanvasNetPdf_SystemIntegration_RenderSymbolFontWithoutEmbeddedFont_PaintsVisibleGlyphInk`

Exercises end-to-end system behavior for the Phase 6 font-fallback substitution path: calls the
public `Render` API against a synthetic, in-memory single-page document declaring a
`/BaseFont /Symbol` font resource with no embedded `/FontFile2` and no `/FontDescriptor` entries
at all (PDF 32000-1 §9.6.2.2 permits an entirely absent/empty descriptor). Since Symbol/
ZapfDingbats resolve via the bundled Noto substitute font
union, asserts the same platform-independent property as the Standard-14 Helvetica fallback test
above: at least one visibly-painted (non-transparent) pixel appears somewhere on the canvas,
confirming the Noto substitute glyph was actually rendered through the system's own public entry
point.

### Integration: Noto Sans Regular Bundled Font Resolves Symbol Alpha To Nonzero Glyph Index

**Test**: `CanvasNetPdf_SystemIntegration_NotoSansRegularBundledFont_ResolvesSymbolAlphaToNonzeroGlyphIndex`

Proves, via the full production round-trip (`SystemFontCatalog.LoadBundledFallback`'s
embedded-resource-loading path, loading `NotoSans-Regular.ttf` the same way
`PdfDocument.FontFallback.cs`'s `ResolveSymbolicNotoFallback` does for the `Symbol` substitute's
primary font) that Symbol code `0x61` ('alpha', per PDF 32000-1 Appendix D's Symbol encoding,
mapped to Unicode U+03B1) resolves to a nonzero, valid glyph index, confirming the bundled
substitute font genuinely carries a real Greek alpha glyph, not merely that the pipeline
declines to throw.

### Integration: Render Other Symbolic Font Without Embedded Font Skips The Text And Draws The Rest

**Test**:
`CanvasNetPdf_SystemIntegration_RenderOtherSymbolicFontWithoutEmbeddedFont_SkipsTheTextAndDrawsTheRest`

Regression guard exercising end-to-end system behavior for the Phase 6 font-fallback boundary: calls the public
`Render` API against a synthetic, in-memory single-page document declaring a non-Symbol/ZapfDingbats symbolic font
resource (`/FontDescriptor/Flags` declaring the `Symbolic` bit without also declaring `Nonsymbolic`) with no embedded
`/FontFile2`, showing text and then filling a blue square. Asserts `Render` does not throw, the text left no ink where
it would be (an unrelated font is never substituted), and the blue square after it is painted, confirming the
Symbol/ZapfDingbats Noto-substitution path did not loosen what is drawn for any other symbolic font, and that the
unreadable font costs only its own text, through the system's own public entry point.

### Integration: Pdf Render Unreadable Objects Are Skipped And The Rest Of The Page Is Drawn

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_UnreadableObjects_AreSkippedAndTheRestOfThePageIsDrawn`

The skip side of the boundary through the public API: a page with a red square, an image with an unsupported bit depth,
a blue square, a `sh` of an unsupported shading type and a green square. Asserts `Render` does not throw, the three
squares are painted at their expected pixels, and the area of the image and the rest of the page (where the shading
would have painted) are untouched.

### Integration: Pdf Validation Empty Path Empty Path Throws Argument Exception

**Test**: `CanvasNetPdf_SystemIntegration_PdfValidationEmptyPath_EmptyPathThrowsArgumentException`

Exercises end-to-end system behavior for empty-path-argument validation: calls the public
`Open(string)` API with `string.Empty`. Asserts `ArgumentException` is thrown, confirming the
documented validation contract is honored at the system's own public entry point, before any
file access is attempted.

### Integration: Pdf Lenient Content Malformed Content Stream Is Tolerated

**Test**: `CanvasNetPdf_SystemIntegration_PdfLenientContent_MalformedContentStreamIsTolerated`

Exercises end-to-end system behavior for content-stream-level leniency: calls the public `Render` API against a
hand-authored fixture whose otherwise well-formed document/xref/page-tree structure has a `/Contents` stream
containing a lexically malformed operator (a `re` given only 2 of its 4 required operands). Asserts `Render` returns a
surface of the requested size and that PdfKit's `OperandMismatch` issue is recorded in `ContentIssues`, confirming the
defective operator is skipped and reported rather than thrown at the system's own public entry point.

### Integration: Pdf Get Page Info Reports Crop Box Size

**Test**: `CanvasNetPdf_SystemIntegration_PdfGetPageInfo_ReportsCropBoxSize`

Exercises end-to-end page sizing from the crop box: opens an in-memory document whose page has a 200 by 200
`/MediaBox` and a `/CropBox` of `[50 50 150 100]` and asserts `GetPageInfo` reports a width of 100, a height of 50 and
a rotation of 0.

### Integration: Pdf Get Page Info Crop Box Beyond Media Box Reports Clipped Size

**Test**: `CanvasNetPdf_SystemIntegration_PdfGetPageInfo_CropBoxBeyondMediaBox_ReportsClippedSize`

Exercises the clipping of the crop box to the media box: opens an in-memory document whose page has a 200 by 200
`/MediaBox` and a `/CropBox` of `[-50 20 300 300]` that extends beyond it on three sides, and asserts `GetPageInfo`
reports the size of the clipped box `[0 20 200 200]` (200 by 180, rotation 0), not the raw 350 by 280. PdfKit owns the
clipping (see `docs/design/shared/pdf-kit.md`); this test is the system-level evidence that the boundary holds.

### Integration: Pdf Render Crop Box Shows Only The Crop Box Region

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_CropBox_ShowsOnlyTheCropBoxRegion`

A 200 by 200 media box cropped to `[50 50 150 150]` holds a red square in the lower-left quarter of the crop box and a
blue square outside it. Asserts the red square fills the lower-left quarter of a 100 by 100 surface and nothing else is
painted, so the crop box region is stretched to the surface and content outside it is left out.

### Integration: Pdf Render Dpi Sizes Surface From The Page Size

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_Dpi_SizesSurfaceFromThePageSize`

Renders a 100 by 50 point page at 144 dpi and asserts a 200 by 100 surface (the point size scaled by dpi/72, aspect
ratio kept), and that a resolution of 0 is rejected with `ArgumentOutOfRangeException`.

### Integration: Pdf Open Every Cross Reference Form Opens And Reports The Page Size

**Test**: `CanvasNetPdf_SystemIntegration_PdfOpen_EveryCrossReferenceForm_OpensAndReportsThePageSize`
(`[Theory]` over five fixtures)

Opens a document with a classic table, a cross-reference stream, an object stream, a hybrid table and a damaged
`startxref` (no usable cross-reference data, so the objects are recovered from the file) and asserts each has one page
of its known size.

### Integration: Pdf Open Stream And Path Open The Same Document And Leave The Stream Open

**Test**: `CanvasNetPdf_SystemIntegration_PdfOpen_StreamAndPath_OpenTheSameDocumentAndLeaveTheStreamOpen`

Opens the same multi-page fixture through `Open(Stream)` and `Open(string)` and asserts the same page count and page
sizes, and that the caller's stream is still readable after `Open` and after the document is disposed.

### Integration: Pdf Render Contents Array Concatenates Streams Into One Content

**Test**: `CanvasNetPdf_SystemIntegration_PdfRender_ContentsArray_ConcatenatesStreamsIntoOneContent`

Renders a page whose `/Contents` is an array of two streams (`10 10 40` and `40 re f`) and asserts the filled square
that only a space-separated concatenation produces.

### Integration: Pdf Lenient Undefined Resources And Unknown Operators Still Paint The Rest

**Test**: `CanvasNetPdf_SystemIntegration_PdfLenient_UndefinedResourcesAndUnknownOperators_StillPaintTheRest`

The lenient side of the boundary: a page whose content shows text in a font that is not declared, invokes an XObject
that is not declared, uses an unknown operator and an unbalanced `Q`, and then fills a red square. Asserts `Render` does
not throw, the red square is painted, and `ContentIssues` records the defects.

### Integration: Pdf Fail Closed Listed Conditions Throw The Documented Exceptions

**Test**: `CanvasNetPdf_SystemIntegration_PdfFailClosed_ListedConditionsThrowTheDocumentedExceptions`

The fail-closed side of the boundary, one assertion per listed condition (the five cases): data that is not a PDF and a
document with no page throw `InvalidDataException` from `Open`; a page that does not exist throws
`ArgumentOutOfRangeException` from `GetPageInfo` and `Render`; content that nests 400 graphics states throws
`InvalidDataException` from `Render`; and an RC4 document that needs a password throws
`UnsupportedImageFeatureException` with `pdf-encrypted-password-required` when none is supplied and
`pdf-encrypted-incorrect-password` for a wrong one. Unsupported encryption is covered by the encrypt-detection scenario;
an object the library's own readers cannot read is not a fail-closed condition, and is covered by the skip scenarios
above.

### Integration: Pdf Image Source Render Unreadable Object Reports A Note And Draws The Page

**Test**: `CanvasNetPdf_SystemIntegration_PdfImageSource_Render_UnreadableObject_ReportsANoteAndDrawsThePage`

Renders a one-page document through `PdfImageSource` whose bottom-right quarter is an image with an unsupported bit
depth. Asserts the result still holds the page (the red quarter drawn, the image's quarter transparent) and that
`Diagnostics` holds exactly one `Unsupported` note with the code `pdf-image-bitdepth-3` and `Page` 1.

### Integration: Pdf Image Source Render Fits Page Inside The Requested Box

**Test**: `CanvasNetPdf_SystemIntegration_PdfImageSource_Render_FitsPageInsideTheRequestedBox`

Exercises end-to-end system behavior of `PdfImageSource`, the package's source for the shared image resolver of the core
package: it renders a 100 by 100 point page from the bytes of a hand-built request for a 50 by 25 box and asserts a
25 by 25 picture (the page fitted inside the box without distortion) with its black square painted and the rest of the
page transparent. The full set of scenarios (natural size, transparency, page selection, a page that does not exist, an
invalid page value, notes, strict mode, the folder of the request, and invalid input) is in the unit verification design
(`canvas-net-pdf/pdf-document.md`).

### Integration: Pdf Image Decoder Decode Images Of A Page Deliver Files Or Reasons

**Test**: `CanvasNetPdf_SystemIntegration_PdfImageDecoder_Decode_ImagesOfAPage_DeliverFilesOrReasons`

Builds a one-page document that draws a gray image, a faithful JPEG, a JBIG2 image and an inline RGB image, opens it
with PdfKit, lists the page's images and decodes each with `PdfImageDecoder`. Asserts four results and no exception: the
gray image is `Decoded` at 2 x 1 pixels, the JPEG is `Passthrough` with the original bytes, the JBIG2 image is
`Unsupported` with the code `unsupported-filter`, and the inline image is `Decoded` with its exact color. The full set
of scenarios is in the unit verification design (`canvas-net-pdf/pdf-image-decoder.md`).

### Integration: Pdf Open From Open PdfKit Document Renders And Leaves It Open

**Test**: `CanvasNetPdf_SystemIntegration_PdfOpen_FromOpenPdfKitDocument_RendersAndLeavesItOpen`

Opens a one-page document with PdfKit, wraps it with `PdfDocument.Open(PdfKit.PdfDocument)`, asserts the page count
equals PdfKit's, renders the page and asserts the red square, then disposes the wrapper and asserts the PdfKit document
is still open. The full set of scenarios is in the unit verification design (`canvas-net-pdf/pdf-document.md`).

### Integration: Pdf Open Encrypted Empty User Password Opens With Null And Empty Password

**Test**: `CanvasNetPdf_SystemIntegration_PdfOpen_EncryptedEmptyUserPassword_OpensWithNullAndEmptyPassword`
(`[Theory]`: a `null` and an empty password)

Opens the independently generated AES-256 R6 fixture with an empty user password through `Open(string, string?)` with
a `null` and with an empty password, renders page 0 and asserts the fixture's blue rectangle is painted, confirming
both an omitted and an empty password open the document and decrypt its content.

### Integration: Pdf Get Page Info Validation Out Of Range Page Index Throws Argument Out Of Range Exception

**Test**: `CanvasNetPdf_SystemIntegration_PdfGetPageInfoValidation_OutOfRangePageIndexThrowsArgumentOutOfRangeException`

Exercises end-to-end system behavior for out-of-range-page-index validation: calls the public
`GetPageInfo` API against a single-page fixture with an out-of-range page index. Asserts
`ArgumentOutOfRangeException` is thrown, confirming the documented validation contract is honored
at the system's own public entry point.

### Integration: Axial Shading Pattern Fill Paints Visibly Varying Colors

**Test**: `CanvasNetPdf_SystemIntegration_AxialShadingPatternFill_PaintsVisiblyVaryingColors`

Exercises end-to-end system behavior for the Phase 14 `/Pattern` color-space axial-shading
pipeline: calls the public `Render` API against a synthetic, in-memory single-page PDF (no binary
fixture) declaring a `/Pattern`-color-space fill driven by a `/ShadingType 2` shading with a
`/FunctionType 2` (exponential interpolation) function interpolating black to white along its
axis (the general function evaluator also covers sampled type 0, stitching type 3 and PostScript
calculator type 4 functions, and multi-input functions - verified at the unit level under the
`FunctionType*` requirements). Asserts the painted gradient is near-black at the axis's start
coordinate and near-white at
its end coordinate, confirming `/Pattern` color-space resolution, axial-shading coordinate
mapping, and function evaluation all integrate correctly through the system's own public entry
point (not merely a single solid fill color).

### Integration: Colored Tiling Pattern Fill Paints Repeating Tile Colors

**Test**: `CanvasNetPdf_SystemIntegration_ColoredTilingPatternFill_PaintsRepeatingTileColors`

Exercises end-to-end system behavior for the Phase 14 `/Pattern` color-space colored-tiling
pipeline: calls the public `Render` API against a synthetic, in-memory single-page PDF (no binary
fixture) declaring a `/Pattern`-color-space fill driven by a `/PatternType 1`/`/PaintType 1`
10x10 pattern cell (left half opaque red, right half opaque blue) tiled across a 100x100 fill.
Asserts both tile colors appear at multiple repeated tile offsets at their exactly expected
device pixels, confirming tiling-pattern cell execution, `/XStep`/`/YStep` tile-offset repetition,
and the nested-execution machinery shared with `/Subtype /Form` XObjects all integrate correctly
through the system's own public entry point.

## Acceptance Criteria

A system-level test run passes when all scenarios above pass without error or exception beyond those explicitly
asserted. Any unexpected exception, wrong exception type, or wrong return value constitutes a failure. The scenarios
above are exactly the tests of `PdfSystemIntegrationTests.cs`, and each system requirement is linked to the scenarios
that exercise it: opening (every cross-reference form, repair, stream and path), page count, size (crop box clipped to
the media box, rotation, inheritance), rendering (surface, crop box region, dpi, rotation, contents arrays, paths,
device color), the five stream filters, image and Form XObjects, embedded TrueType, Type 1 and composite-font text with
substitution of non-embedded fonts, axial and mesh shadings and tiling patterns, opacity, blend modes, transparency
groups and soft masks, encrypted documents (RC4 and AES-256, user password, empty password), the image source (including
its notes for skipped objects), and the lenient (including the skipped unreadable objects) and fail-closed sides of the
boundary.

The finer-grained variations of each feature (the remaining color spaces, functions and shading types, image modes,
CCITT, JPX, predictors, RC4 key lengths, AES revisions, owner passwords and every limit) are verified at the unit level
in `canvas-net-pdf/pdf-document.md` and are not claimed by a system scenario.
