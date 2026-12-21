## PdfDocument Unit Verification Design

This document describes the unit-level verification strategy for the `PdfDocument` class.

`PdfDocument` is distributed as the separate `DemaConsulting.CanvasNet.Pdf` NuGet package
(namespace `DemaConsulting.CanvasNet.Pdf`), which references the core `DemaConsulting.CanvasNet`
package; its unit tests live in the sibling `DemaConsulting.CanvasNet.Pdf.Tests` project.

### Verification Approach

The `PdfDocument` unit is verified through unit tests that exercise its PdfKit adapter, readers and public API. PdfKit
(a Shared Package, verified through these same tests - see `../shared/pdf-kit.md`) does the parsing, so there are no
tests of a tokenizer, object parser, cross-reference reader or filter decoder in this repository; the tests drive the
public API and observe pixels and exceptions. Content tests (graphics-state stack, path-construction, path-painting)
build small, in-memory, single-page PDFs via a private test helper (`BuildSinglePagePdf`) parameterized by `/MediaBox`
size, optional `/Rotate`, and an arbitrary content-stream string, then call `Render` through the public API and assert
specific pixel colors at specific `Surface` coordinates - every expected coordinate was independently confirmed against
the real rasterizer (not merely hand-derived) before being fixed into an assertion, since stroke/curve antialiasing and
the PDF-to-device y-axis flip make hand derivation error-prone. Tests of damaged documents use a helper,
`BuildPdfWithPageEntries`, that writes a document without a cross-reference table (PdfKit repairs it) so a page's
entries (`/CropBox`, `/Rotate`) can be varied. Device-color, stream-filter, and image-XObject tests additionally use a
second private test helper, `BuildSinglePagePdfWithResources`, extending the same in-memory construction with a page
`/Resources` dictionary and 0 or more extra indirect objects (color-space arrays, image-XObject streams) the resources
reference by number - used whenever a test needs a named `/Resources/ColorSpace` or `/Resources/XObject` entry that a
bare content-stream string cannot express. Cross-reference form, repair, page-tree
traversal/inheritance/cycle-rejection, `/Encrypt` detection, and public-API
(`Open`/`PageCount`/`GetPageInfo`/`Render`/`Dispose`) tests exercise the same hand-authored, byte-exact fixture files
under `PdfFixtures/` (see `PdfFixtures/README.md` for provenance) through the public API only. Font-resolution/encoding/
text-operator tests build a minimal synthetic embedded TrueType font in-memory (via the shared `SyntheticFontBuilder`
test helper, linked from `DemaConsulting.CanvasNet.Tests`) whenever a test only needs controlled glyph outlines/`cmap`
mappings; the one required end-to-end, real-font pixel-level test instead reuses the shared, unmodified
`OpenSans-Regular.ttf` fixture (the same file `DemaConsulting.CanvasNet.Svg.Tests` links in), re-deriving its expected
device-pixel positions from the font's own outline/metrics rather than hardcoded numbers. Because `PdfDocument`'s
dependencies (`Canvas.Surface`, `Codecs.UnsupportedImageFeatureException`, `Geometry.PathBuilder`,
`Drawing.PathFiller`/`PathStroker`, `Fonts.TrueTypeFont` and PdfKit) are all in-house or package types, not external
services, no mocking or stubbing is required. Tests assert on `PageCount`/`PdfPageInfo` field values, on `Surface`
pixel/dimension values, and on thrown exception types for the five fail-closed cases. A test of tolerated behavior
asserts that `Render` returns, and - where it can - what was still painted, or the issue recorded in `ContentIssues`, so
every test can actually fail if the implementation is wrong. A test of an object the library's own readers cannot read
(an unsupported image, font, color space, shading, pattern or function, or malformed data in one) renders the object
beside other content through the test helper `PdfRenderOutcome` (`PdfRenderOutcome.cs`), which returns the surface and
the internal `RenderNotes` of that render, and asserts that the object's area is unpainted, that the other content is
painted, and the note's severity and code (an `Unsupported` note carries the feature token); the notes are internal
(read through `InternalsVisibleTo`) and are public only through `PdfImageSource`'s diagnostics. Encrypted-document tests
(`PdfDocumentEncryptionTests.cs`) build minimal, valid, encrypted single-page PDFs entirely in-memory using test-only
helper methods that independently re-derive the ISO 32000-1 Algorithm 1/2/3/4/5 and ISO 32000-2 Algorithm 2.A steps
directly from the specification text (a hand-rolled RC4 KSA/PRGA, plus `Aes.Create()`-based AES-CBC encryption) -
deliberately independent of PdfKit's own implementation, so that a shared bug could not silently mask itself by passing
against its own mirrored mistake. Some fixtures use the empty user password, others real, non-empty, and - for the
owner-password tests - distinct user/owner passwords, exercising the user-then-owner authentication order and the
empty-password rule (an empty or omitted password opens a document whose empty password is its owner password)
end-to-end.

Unit tests reside in `PdfDocumentTests.cs` within the `DemaConsulting.CanvasNet.Pdf.Tests`
project; encryption-specific tests reside in the sibling `PdfDocumentEncryptionTests.cs`.
The private `CompositeImageOntoSurface` image-alpha-compositing regression test resides in its
own sibling `PdfDocumentImageCompositingTests.cs`, which invokes that private method directly via
reflection against a `PdfDocument` instance created with
`System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject` (bypassing its private
constructor, which requires a real, parseable PDF byte buffer) since `CompositeImageOntoSurface`
only reads/writes the instance's own `_surface` field, which the test sets directly - the same
reflection-based internals-testing approach `PdfDocumentSymbolicEncodingTests.cs` already
established for a private static field. The surface-ownership regression tests reside in the sibling
`PdfDocumentSurfaceOwnershipTests.cs`; they render small in-memory PDFs that fail after a surface is
allocated and call the private sample-conversion helper via the same reflection approach.

### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None required; `PdfDocument`'s dependencies are all in-house or package types
  (`Canvas.Surface`, `Codecs.UnsupportedImageFeatureException`, `Geometry.PathBuilder`,
  `Drawing.PathFiller`/`PathStroker`, PdfKit)
- **Isolation**: Each test method builds its own byte sequence, its own in-memory single-page PDF
  (content-stream interpreter tests), or opens its own fixture file from `PdfFixtures/`; no shared
  state between tests

### Unit-Level Test Scenarios

#### CanvasNetPdf-PdfDocument-ImageSource: The Image Source Claims .pdf Files

**Test**: `PdfImageSource_Properties_NameExtensionAndNoSchemes`

`PdfImageSourceTests.cs` calls `PdfImageSource.Render` with requests built by hand over a one-page PDF written by the
test (144 by 96 points, a red rectangle top-left and a blue one bottom-right, no text and no font); the scenarios
that follow describe what each image-source requirement's tests assert. This one asserts the name, the extension `.pdf`
and the absence of URI schemes.

#### CanvasNetPdf-PdfDocument-ImageSourceNaturalSize: The Page Is Drawn at Its Natural Size

**Test**: `PdfImageSource_Render_NoRequestedSize_DrawsNaturalSizeOnTransparentBackground`

Asserts the natural size of 192 by 128 pixels (96 dots per inch), the red and blue pixels and a transparent pixel, and
no diagnostics.

#### CanvasNetPdf-PdfDocument-ImageSourceFit: The Page Is Fitted Inside the Requested Box

**Test**: `PdfImageSource_Render_RequestedSize_FitsPageInsideBoxKeepingAspectRatio`

A requested 96 by 96 box gives 96 by 64 and so does a requested width of 96.

#### CanvasNetPdf-PdfDocument-ImageSourcePageFragment: page=N Chooses the Page

**Tests**: `PdfImageSource_Render_PageFragment_DrawsTheChosenPage`, `PdfImageSource_FragmentParameters_DeclaresPage`

The fragment tests build a two-page document and assert that no fragment draws page 1 and `page=2` draws page 2 at the
size of that page, and that the source declares exactly `page`.

#### CanvasNetPdf-PdfDocument-ImageSourceBudgetRefusal: An Oversized Request Is Refused Before Drawing

**Test**: `PdfImageSource_Render_SizeBeyondRemainingPixels_IsRefusedBeforeDrawing`

A 4000 by 4000 box against a budget of 1000 pixels is refused with `ImageSourceBudgetException` (the pixels of the
fitted size and the remainder on the exception) before drawing, with an allocation far below the 64 MB of the picture,
while a budget of exactly 96 by 64 pixels draws.

#### CanvasNetPdf-PdfDocument-ImageSourcePageOutOfRange: A Missing Page Is Refused

**Test**: `PdfImageSource_Render_PageBeyondTheLast_IsRefusedWithPageOutOfRange`

`page=3` of a two-page document is refused with `ImageSourceRefusedException` (code `image-page-out-of-range`).

#### CanvasNetPdf-PdfDocument-ImageSourceInvalidPageValue: An Invalid Page Value Is Refused Before Reading

**Test**: `PdfImageSource_Render_InvalidPageValue_IsRefusedWithInvalidFragmentBeforeReading`

`0`, `abc`, `2.5`, and an empty value are refused with `image-fragment-invalid` before the document is read.

#### CanvasNetPdf-PdfDocument-ImageSourceUnreadableContent: Content That Is Not a PDF Fails

**Test**: `PdfImageSource_Render_NotAPdf_ThrowsInvalidDataException`

Four arbitrary bytes are rejected with `InvalidDataException`.

#### CanvasNetPdf-PdfDocument-ImageSourceNoFile: A Request Without a File Fails

**Test**: `PdfImageSource_Render_RequestWithoutFile_ThrowsInvalidOperationException`

A request with only an `Href` and no file content is rejected with `InvalidOperationException`. The related
`PdfImageSource_Render_InvalidInput_Throws` test also covers the null request (`ArgumentNullException`).

#### CanvasNetPdf-PdfDocument-ImageSourceCanceled: A Canceled Request Fails

**Test**: `PdfImageSource_Render_CanceledRequest_ThrowsOperationCanceledException`

A request with an already canceled token is rejected with `OperationCanceledException`.

#### CanvasNetPdf-PdfDocument-ImageSourceUnsupportedNote: An Unsupported Object Is Reported as a Note

**Test**: `PdfImageSource_Render_UnreadableObject_ReportsNoteAndDrawsTheRest`

The test builds a page whose bottom-right quarter is an image with an unsupported bit depth and asserts that the page
is still returned (the red rectangle drawn, the image's quarter transparent) with exactly one note: `Unsupported`,
source `pdf`, code `pdf-image-bitdepth-3`, `Page` 1 and a message that says an image was not drawn.

#### CanvasNetPdf-PdfDocument-ImageSourceMalformedNote: Malformed Data Is Reported as a Warning

**Test**: `PdfImageSource_Render_MalformedObjectWithThrowOnUnsupportedFeature_ReportsWarningAndDraws`

Truncated image data is a `Warning` with the code `pdf-image-malformed` that is never an error, even with
`ThrowOnUnsupportedFeature`.

#### CanvasNetPdf-PdfDocument-ImageSourceThrowOnUnsupported: A Strict Request Throws at an Unsupported Feature

**Test**: `PdfImageSource_Render_UnsupportedObjectWithThrowOnUnsupportedFeature_Throws`

An unsupported feature with `ThrowOnUnsupportedFeature` throws `UnsupportedImageFeatureException` (after drawing) with
the feature code `pdf-image-bitdepth-3`.

#### CanvasNetPdf-PdfDocument-CropBoxPageSize: Page Size Is the CropBox Clipped to the MediaBox

**Tests**: `PdfDocument_PageTree_CropBox_DeterminesThePageSize`,
`PdfDocument_PageTree_CropBoxBeyondTheMediaBox_IsClippedToTheMediaBox`

Builds small in-memory documents whose pages declare a `/CropBox` inside, and extending beyond, the `/MediaBox` and
asserts `GetPageInfo` reports the crop box size clipped to the media box. PdfKit owns the clipping (see
`../shared/pdf-kit.md`); these tests are its downstream evidence. The system-level scenarios (a crop box inside and a
crop box beyond the media box) are in `../canvas-net-pdf.md`.

#### CanvasNetPdf-PdfDocument-PageRotationSwap: Width and Height Swap for a Quarter-Turn Rotation

**Tests**: `PdfDocument_PageTree_Inheritance_Rotation90SwapsDisplayedWidthAndHeight`,
`PdfDocument_PageTree_CropBoxWithRotate_SwapsTheCropBoxSize`

Opens a `/Rotate 90` page and a cropped `/Rotate 90` page and asserts the reported width and height are exchanged
relative to the media box and to the crop box respectively, with `Rotation` 90.

#### CanvasNetPdf-PdfDocument-CropBoxRender: Rendering Shows Only the CropBox Region

**Test**: `PdfDocument_Render_CropBox_ShowsOnlyTheCropBoxRegion`

Renders a page whose crop box is the middle of a 200 by 200 media box that holds a red square in the crop box's
lower-left quarter and a blue square outside it; asserts the red square lands in the lower-left quarter of the surface
and nothing else is painted.

#### CanvasNetPdf-PdfDocument-UserUnitIgnored: UserUnit Does Not Change the Page Size

**Test**: `PdfDocument_PageTree_UserUnit_DoesNotChangeThePageSize`

Opens a page with `/UserUnit 4` and asserts the reported size is that of the media box.

#### CanvasNetPdf-PdfDocument-CtmDerivation: Base Matrix From the Crop Box Origin and Rotation

**Tests**: `PdfDocument_Render_RotatedPage_MapsGeometryToCorrectPixelPosition`,
`PdfDocument_Render_CropBox_ShowsOnlyTheCropBoxRegion`

Renders a `/Rotate 90` page holding an asymmetric rectangle and asserts the rectangle's interior pixel is black at the
mathematically rotated position while the pixel a 270-degree error would paint is untouched; the crop box scenario above
proves the origin offset.

#### CanvasNetPdf-PdfDocument-Open: The Two Overloads Open the Same Document

**Test**: `PdfDocument_Open_StreamAndPath_OpenTheSameDocument`

Opens the same multi-page fixture through `Open(Stream)` and `Open(string)` and asserts equal page counts and page
sizes.

#### CanvasNetPdf-PdfDocument-OpenStreamOwnership: A Caller's Stream Stays Open

**Test**: `PdfDocument_Open_Stream_LeavesCallerStreamOpen`

Opens a document from a `MemoryStream` and asserts the stream is still readable after `Open` and after the document is
disposed.

#### CanvasNetPdf-PdfDocument-OpenFromPdfKit: A PdfKit Document the Caller Opened Is Wrapped

**Tests**: `PdfDocument_OpenKit_ReportsPagesWithZeroBasedIndices`, `PdfDocument_OpenKit_Render_MatchesOpeningTheBytes`,
`PdfDocument_OpenKit_SharedWithImageDecoder_BothWorkOnTheOneDocument`

`PdfDocumentOpenKitTests.cs` opens a two-page document (100 x 50 and 40 x 80 points, a red square on the second) with
PdfKit and wraps it. Asserts that the page count and each page's size equal the PdfKit document's, with index `i` being
PdfKit's `Pages[i]`; that rendering page 1 gives pixels identical to rendering the same page of a document opened from
the same bytes; and that `PdfImageDecoder` and the wrapper work on the one document in turn.

#### CanvasNetPdf-PdfDocument-OpenFromPdfKitArgumentValidation: Null and Disposed Documents Are Rejected

**Tests**: `PdfDocument_OpenKit_NullDocument_ThrowsArgumentNullException`,
`PdfDocument_OpenKit_DisposedDocument_ThrowsObjectDisposedException`

A null document is `ArgumentNullException` and a disposed one `ObjectDisposedException`.

#### CanvasNetPdf-PdfDocument-OpenFromPdfKitOwnership: The Caller's Document Stays Open

**Test**: `PdfDocument_OpenKit_Dispose_DoesNotDisposeTheCallersDocument`

Disposing the wrapper leaves the PdfKit document open and usable: its pages are still reachable and a second wrapper
renders from it.

#### CanvasNetPdf-PdfDocument-OpenArgumentValidation: Null and Empty Arguments Are Rejected

**Tests**: `PdfDocument_Open_NullStream_ThrowsArgumentNullException`,
`PdfDocument_Open_NullPath_ThrowsArgumentNullException`,
`PdfDocument_Open_EmptyOrWhitespacePath_ThrowsArgumentException`

Calls `Open` with a null stream, a null path, and an empty and a whitespace path and asserts `ArgumentNullException`
and `ArgumentException` respectively, before any parsing.

#### CanvasNetPdf-PdfDocument-LenientRendering: Defects Not on the Fail-Closed List Are Skipped, Not Thrown

**Tests**: `PdfDocument_PathOps_MalformedOperandCount_IsTolerated`, `PdfDocument_PathOps_DrawBeforeMoveTo_IsTolerated`,
`PdfDocument_Text_MalformedOperandCount_IsTolerated`, `PdfDocument_Text_ShowText_NoFontSelected_IsTolerated`,
`PdfDocument_Images_DoOperator_UndefinedXObjectName_IsTolerated`,
`PdfDocument_Images_DoOperator_SelfReferencingFormXObject_IsSkipped`, `PdfDocument_Fonts_UndefinedFontName_IsTolerated`,
`PdfDocument_Fonts_Type0_MissingDescendantFonts_IsTolerated`,
`PdfDocument_Fonts_Type3_MalformedFontDictionary_IsTolerated`,
`PdfDocument_Filters_Ascii85Decode_MissingEodMarker_IsTolerated`, and
`PdfDocument_Render_ManyMalformedArrayOpeners_ReportsSyntaxIssueAndStillPaints`

Each test renders a page containing one defect (a malformed operand list, a path operator before any `m`, text before
any `Tf`, an undefined XObject or font, a composite font without descendants, a malformed Type 3 dictionary, a
self-referencing form, an ASCII85 stream without its end marker, 20,000 array openers that never close) and asserts that
`Render` returns without throwing; the helper `AssertToleratedAndBlank` also asserts a page whose only content is the
defect renders blank, and the tests that pair the defect with valid content assert that content still paints. The
many-openers test also asserts that the syntax-error issue PdfKit reports when it stops attempting containers carries no
limit code, so it is recorded in `ContentIssues` and is not a fail-closed limit. The fail-closed list is exhaustive
(five cases, the scenarios that follow), so every defect not on it is tolerated, including an object the library's own
readers cannot read (see `CanvasNetPdf-PdfDocument-UnreadableObjectSkipped`); the system-level lenient and fail-closed
scenarios are in `../canvas-net-pdf.md`.

#### CanvasNetPdf-PdfDocument-ResourceLimitFailure: A Spent Nesting or Decoded-Size Limit Throws

**Tests**: `PdfDocument_GraphicsState_ExcessiveQNestingDepth_ThrowsInvalidDataException`,
`PdfDocument_Filters_FlateDecode_OutputExceedsMaxSize_ThrowsInvalidDataException`,
`PdfDocument_Patterns_TilingPattern_NestingDepthExceeded_ThrowsInvalidDataException`,
`PdfDocument_Render_ResourceLimitInsideAPatternCell_StillFailsTheRender`

A `q` nesting beyond the limit (PdfKit's `StateDepthExceeded`), a decompression bomb (the decoded-size budget, reported
as unreadable content that names a limit) and a tiling pattern whose cell content selects another pattern deeply enough
to exceed the nesting guard each throw `InvalidDataException`. `..._ResourceLimitInsideAPatternCell_StillFailsTheRender`
proves a limit is never mistaken for an unreadable object: a tiling pattern whose cell nests 400 graphics states is an
object the render would otherwise skip, yet the render still throws `InvalidDataException` naming `StateDepthExceeded`.

#### CanvasNetPdf-PdfDocument-RenderWideLimits: Totals Count the Whole Render

**Tests**: `PdfDocument_Patterns_ManyTilingCells_CombinedOperationsExceedLimit_ThrowsInvalidDataException`,
`PdfDocument_Render_ManySoftMaskGroups_CombinedOperationsExceedLimit_ThrowsInvalidDataException`,
`PdfDocument_Patterns_ManyTilingCells_CombinedContentBytesExceedLimit_ThrowsInvalidDataException`,
`PdfDocument_Patterns_ManyTilingCells_CombinedContentValuesExceedLimit_ThrowsInvalidDataException`,
`PdfDocument_Patterns_ManyTilingCellsWithFonts_CombinedFontBytesExceedLimit_ThrowsInvalidDataException`,
`PdfDocument_Render_ManySoftMaskGroups_CombinedContentBytesExceedLimit_ThrowsInvalidDataException`,
`PdfDocument_Render_ManySoftMaskGroups_CombinedContentValuesExceedLimit_ThrowsInvalidDataException`,
`PdfDocument_Patterns_ManyTilingCells_StatisticsCountPageAndEveryCell`,
`PdfDocument_Render_ManySoftMaskGroups_StatisticsCountPageAndEveryGroup`,
`PdfDocument_Text_Type3ClipGlyphProcedures_CountInRenderWideOperationBudget`

With one render limit lowered at a time (operations, decoded content bytes, parsed content values, font stream bytes),
a page whose pattern fills have many cells, and a page that selects many mask groups, are each valid run by run (the
page and every cell or group stay under the limit; for fonts one cell with one font renders under the same limit) but
exceed it in total. Asserts `InvalidDataException` whose message names the limit (PdfKit's `OperationLimitReached`
issue for operations, and the limit names `MaxContentBytes`, `MaxContentValues` and `MaxFontBytes`) across the page and
its nested content, and that the same page renders with the limit raised, proving the totals are counted across the page
run and every nested run rather than per run. Two further tests read the statistics of an unrestricted render (PdfKit's
`PdfRunStatistics` of the shared budget) and assert that the decoded content bytes, parsed values and operations exceed
what the page alone consumes, so each nested run is seen to add to the totals. A page that clips with a Type 3 glyph
(text mode 7, so the separate Type 3 clip interpreter runs the glyph procedure) is rendered with the operation limit one
below, and at, the total the statistics report, and the page without the clip (mode 3) consumes less: the procedures
count toward the same budget. The deterministic sizes involved (bytes
and value units of the page and of each cell or group) are stated in each test.

#### CanvasNetPdf-PdfDocument-UnreadableDocumentRejection: Data PdfKit Cannot Open Throws

**Tests**: `PdfDocument_Open_NotAPdf_ThrowsInvalidDataException`,
`PdfDocument_Open_ClassicXref_NonIntegerObjectNumberHeader_ThrowsInvalidDataException`,
`PdfDocument_Open_CompressedObjectNonIntegerNumber_ThrowsInvalidDataException`,
`PdfDocument_Open_LinearScanFallback_CompressedObjectNonIntegerNumber_ThrowsInvalidDataException`,
`PdfDocument_Open_LinearScanFallback_ObjectStreamNonIntegerCount_ThrowsInvalidDataException`

Data without a PDF header, and documents whose object headers, compressed-object numbers or object-stream counts are
not integers (so no catalog can be recovered, with or without repair), throw `InvalidDataException` from `Open`.

#### CanvasNetPdf-PdfDocument-NoUsablePagesRejection: A Document Without a Page Throws

**Tests**: `PdfDocument_Open_DocumentWithoutPages_ThrowsInvalidDataException`,
`PdfDocument_Open_DocumentWithoutPagesFromStream_CarriesNoPagesCode`,
`PdfDocument_Open_DocumentWithoutPagesFromPath_CarriesNoPagesCode`,
`PdfDocument_Open_DocumentWithoutPagesFromPdfKitDocument_CarriesNoPagesCode`,
`PdfDocument_Open_DeclaredPagesNoneRecoverable_CarriesNoPagesCode`,
`PdfDocument_Open_PageTreeUnrecoverable_CarriesNoPagesCode`,
`PdfDocument_Open_FileCutBeforePageTree_FailsClosedWithNoPage`,
`PdfDocument_Open_SomeDeclaredPagesLost_OpensWithTheRecoveredPages`,
`PdfDocument_Open_NotAPdf_CarriesNoNoPagesCode`,
`PdfDocument_PageTree_CycleRejection_ThrowsInvalidDataException`

A catalog whose page tree is empty, and `PdfFixtures/cyclic-page-tree.pdf` (a `/Kids` entry that references an
ancestor, so no page is reachable), throw `InvalidDataException` from `Open`. The empty page tree is opened through the
stream, path and PdfKit-document overloads, and each exception carries the stable code `pdf-no-pages` in
`Data["Code"]`; a file that is not a PDF at all carries no code. Page trees that declare or list pages of which none can
be recovered (a kid that does not exist, a kid that is not a dictionary, a kid that points back to its own node; PdfKit
records its `pages.none-recoverable` error and `DeclaredPageCount`, which the test reads from PdfKit to prove the case
is the new one) are the same fail-closed case with the same code, through the stream and PdfKit-document overloads;
so is every other outcome without a page (a catalog without a page tree, a page-tree root that is not a dictionary, a
missing catalog, a file cut off anywhere after its catalog and before its page tree: PdfKit records the same error with
no declared count), and the exception's message is exactly the sentence of this unit, once, ending with a period; a cut
before the first object is the unreadable-file failure and carries no code;
a tree that loses only one of two declared pages opens with the one page that can be read, renders it, and a request for
the lost page is `ArgumentOutOfRangeException`.

#### CanvasNetPdf-PdfDocument-MissingPageRejection: A Page That Does Not Exist Throws

**Tests**: `PdfDocument_Render_OutOfRangePageIndex_ThrowsArgumentOutOfRangeException`,
`PdfDocument_RenderWithDpi_OutOfRangePageIndex_ThrowsArgumentOutOfRangeException`,
`PdfDocument_GetPageInfo_OutOfRangeIndex_ThrowsArgumentOutOfRangeException`

A negative index and an index at or beyond `PageCount` throw `ArgumentOutOfRangeException` from `GetPageInfo`, `Render`
and the dpi overload.

#### CanvasNetPdf-PdfDocument-UnreadableObjectSkipped: An Object the Library's Own Readers Cannot Read Is Skipped Alone

**Tests**: `PdfDocument_Color_UnsupportedNamedColorSpace_SkipsPaintAndNotesUnsupportedFeature`,
`PdfDocument_Images_UnsupportedFilter_SkipsImageAndNotesUnsupportedFeature`,
`PdfDocument_Patterns_ShadingPattern_UnsupportedShadingType_SkipsFillAndNotesUnsupportedFeature`,
`PdfDocument_Patterns_ShadingPattern_UnsupportedFunctionType_SkipsFillAndNotesUnsupportedFeature`,
`PdfDocument_Render_SeveralUnreadableObjects_AreSkippedAndEveryOtherObjectIsPainted`

An unrecognized color space, an image filter no decoder handles, a shading type outside 2-7 and a function type outside
0, 2, 3 and 4 each leave nothing painted where the object would have been, with an `Unsupported` note carrying the
feature token of the construct; `Render` does not throw.
`..._SeveralUnreadableObjects_AreSkippedAndEveryOtherObjectIsPainted` renders a page of a red, a blue and a green square
around an image with an unsupported bit depth, a shading of type 8 and text in a font whose program cannot be loaded,
and asserts that the three squares are painted at their expected pixels, that the image's area and the pixels where the
text and the shading would have painted are still `default`, and that three notes were recorded. The password cases are
asserted by `CanvasNetPdf-PdfDocument-MissingPasswordRejection` and
`CanvasNetPdf-PdfDocument-IncorrectPasswordRejection`. The reader-level behavior behind each skip (what makes an object
unreadable) is verified under the requirement of that object (images, color spaces, functions, shadings, patterns,
fonts).

#### CanvasNetPdf-PdfDocument-RenderNotes: Each Skipped Object Is Noted Internally, Once, Within a Bound

**Tests**: `PdfDocument_Render_SeveralUnreadableObjects_AreSkippedAndEveryOtherObjectIsPainted`,
`PdfDocument_Render_UnreadableFontShownManyTimes_IsNotedOnce`,
`PdfDocument_Render_Twice_NotesAreClearedForTheNextRender`, `PdfDocument_Render_NothingUnreadable_RecordsNoNotes`,
`PdfDocument_Render_MoreDistinctProblemsThanTheCap_KeepsOnlyTheFirstHundredNotes`,
`PdfDocument_Render_UnsupportedFeatureAfterTheCapIsFull_IsStillNotedAndStopsAStrictRequest`

`PdfRenderOutcome` (a test helper) renders a page and returns the surface with the internal `RenderNotes` of that
render. The tests assert the code and severity of each note (`Unsupported` with the feature code, `Warning` with
`pdf-{kind}-malformed`), that a font shown by three text runs is noted once, that the notes are cleared when the next
render starts (the same single problem is noted for each of two renders, not two for the second), that a page with
nothing unreadable has no notes, and that 150 images each with its own unsupported bit depth produce exactly 100 notes.
A further test shows 120 fonts, each with its own name and an unreadable program (so 100 distinct warnings fill the
list), followed by an image with an unsupported bit depth: the unsupported note is still recorded (the one note kept
beyond the bound), and a `PdfImageSource` request with `ThrowOnUnsupportedFeature` throws with that feature code.
The list is internal (`internal`, read through `InternalsVisibleTo`), so no public API is asserted.

#### CanvasNetPdf-PdfDocument-UnreadableColorSpaceFallback: An Unreadable Device-Like Color Space Becomes a Device Space

**Tests**: `PdfDocument_ColorSpace_IccBased_UnusableSpaceWithRgbOperands_FallsBackToDeviceRgb`,
`PdfDocument_ColorSpace_MalformedCalibratedDictionary_FallsBackToDeviceSpaceAndNotesMalformedData`

An `/ICCBased` space with an unusable `/N` and three color operands paints the red the operands name (the space is
replaced by `DeviceRGB`, noted as unsupported); a malformed `CalGray`/`CalRGB` dictionary paints the square in the
device color of the same component count (black for the initial color) with a `pdf-color-space-malformed` warning.

#### CanvasNetPdf-PdfDocument-UnreadableColorSpaceSkipsPaint: An Unreadable Color Space With No Device Default Paints Nothing

**Test**: `PdfDocument_Color_UnsupportedNamedColorSpace_SkipsPaintAndNotesUnsupportedFeature` (`[Theory]`)

An unknown color-space family and an `/ICCBased` space with neither `/N` nor `/Alternate` (selected without operands)
paint nothing, because their components are not device colors, and are noted as an unsupported feature.

#### CanvasNetPdf-PdfDocument-ColorSpaceSelfReferenceSkipsPaint: A Self-Referencing Color-Space Name Paints Nothing

**Test**: `PdfDocument_Color_SelfReferentialNamedColorSpace_SkipsPaintAndNotesMalformedData` (`[Theory]`)

A color-space name that resolves back to itself, directly or through a cycle of names, paints nothing and is noted as
malformed data, instead of recursing until the call stack is exhausted.

#### CanvasNetPdf-PdfDocument-CyclicColorSpacesEndCleanly: Cyclic and Over-Deep Color Spaces End Cleanly

**Tests**: `PdfDocument_ColorSpace_IccBasedSelfAlternate_FallsBackToDeviceGrayFromN`,
`PdfDocument_ColorSpace_IccBasedAlternateCycle_FallsBackToDeviceRgbFromN`,
`PdfDocument_ColorSpace_IccBasedAlternateChainTooDeep_FallsBackToDeviceGrayFromN`,
`PdfDocument_ColorSpace_NestedColorSpaceCycle_NotesMalformedData` (`[Theory]`),
`PdfDocument_ColorSpace_TintTransformStitchingCycle_NotesMalformedData`,
`PdfDocument_ColorSpace_SoftMaskGroupSelfReferencingCs_RendersWithoutOverflow`

An `/ICCBased` space whose `/Alternate` is the space itself, a cycle of two such spaces, or a chain of 40 of them
paints with the device space implied by `/N` (gray `64` for `0.25` in `DeviceGray`, blue for `0 0 1` in `DeviceRGB`)
and records no note. An `/Indexed` base, a `/Separation` or `/DeviceN` alternate and a `/Pattern` base that refer to
themselves or to each other, and a tint transform that is a stitching function naming itself, end with a
`pdf-color-space-malformed` note. A soft-mask group whose `/CS` refers to itself renders to the end.

#### CanvasNetPdf-PdfDocument-TransparencyGroupMalformedGeometry: A Group With an Unreadable Matrix Is Painted Plainly

**Test**: `PdfDocument_Render_TransparencyGroupWithMalformedMatrix_PaintsContentWithoutGroupEffects`

A transparency-group Form XObject with a `/Matrix` of two numbers paints its red square (the content is not lost) and
records one `pdf-group-malformed` note.

#### CanvasNetPdf-PdfDocument-ClassicXref: Classic Xref Table Resolves Root and Page

**Test**: `PdfDocument_Open_ClassicXref_ResolvesRootAndPage`

Opens `PdfFixtures/classic-xref-single-page.pdf` (a classic `xref` table + `trailer`) through the
public API. Asserts `PageCount` and the single page's `GetPageInfo` size/rotation match the
fixture's known content.

#### CanvasNetPdf-PdfDocument-ClassicXrefRepair: A Table With Wrong Entries Is Repaired

**Tests**: `PdfDocument_Open_ClassicXref_EntryOffsetBeyondInt32Range_IsRepaired`,
`PdfDocument_Open_ClassicXref_EntryPointingAtWrongObjectHeader_IsRepaired`

`..._EntryOffsetBeyondInt32Range_IsRepaired` corrupts an entry's declared offset (the real offset plus 2^32, still
representable in the ten fixed-width digits of the format) and asserts the document still opens with the page's known
size. `..._EntryPointingAtWrongObjectHeader_IsRepaired` points the page object's entry at a second, independently
well-formed `/Type /Page` object appended after the document's own `%%EOF` and asserts the real page (not the decoy) is
the one reported.

#### CanvasNetPdf-PdfDocument-XrefStream: Xref Stream Resolves Root and Page

**Test**: `PdfDocument_Open_XrefStream_ResolvesRootAndPage`

Opens `PdfFixtures/xref-stream-single-page.pdf` (a `/Type /XRef` cross-reference stream, no
classic table) through the public API. Asserts `PageCount` and the single page's `GetPageInfo`
size match the fixture's known content.

#### CanvasNetPdf-PdfDocument-ObjectStream: Object Stream Decompresses and Resolves Compressed Page

**Test**: `PdfDocument_Open_ObjectStream_DecompressesAndResolvesCompressedPage`

Opens `PdfFixtures/object-stream.pdf` (a `/Type /ObjStm` compressed-object stream holding the page
dictionary) through the public API. Asserts `PageCount` and the compressed page's `GetPageInfo`
size match the fixture's known content, confirming FlateDecode decompression and per-object
resolution within the stream both work correctly.

#### CanvasNetPdf-PdfDocument-HybridXref: Hybrid Xref Resolves Compressed Entry via XRefStm

**Test**: `PdfDocument_Open_HybridXref_ResolvesCompressedEntryViaXRefStm`

Opens `PdfFixtures/hybrid-xref.pdf` (a classic trailer whose own table marks one object free, plus
an `/XRefStm` link to a supplementary cross-reference stream that alone describes that object)
through the public API. Asserts `PageCount` and the page's `GetPageInfo` size match the fixture's
known content, confirming a hybrid entry correctly overrides a classic "free" marker for the same
object number.

#### CanvasNetPdf-PdfDocument-LinearScanFallback: Malformed Startxref Falls Back to Linear Scan

**Test**: `PdfDocument_Open_MalformedStartxref_FallsBackToLinearScan`

Opens `PdfFixtures/malformed-startxref.pdf` (no `startxref`/`xref`/`trailer` at all) through the
public API. Asserts `PageCount` and the page's `GetPageInfo` size match the fixture's known
content, confirming the linear-scan fallback successfully reconstructs an object-offset table and
locates the catalog without any cross-reference section present.

The recovery is PdfKit's, so the regression tests of the damaged shapes it must survive (the
`PdfDocument_Open_LinearScanFallback_*`, `PdfDocument_Open_Encrypted_LinearScanFallback_*` and
`..._ClassicXref_*Startxref*` tests) are evidence of the shared requirements `CanvasNet-Shared-PdfKit-DocumentRepair*`
(one per damaged shape), which are described in `../shared/pdf-kit.md`. A document whose
objects cannot be recovered at all is the `CanvasNetPdf-PdfDocument-UnreadableDocumentRejection` scenario below.

#### CanvasNetPdf-PdfDocument-PageTreeTraversal: Page Tree Traversal Reports All Pages

**Test**: `PdfDocument_PageTree_Traversal_ReportsAllPagesInDocumentOrder`

Opens `PdfFixtures/multi-page-mixed-mediabox-rotate.pdf` (three pages) through the public API.
Asserts `PageCount` equals 3, confirming every `/Type /Page` leaf in the page tree is reported.

#### CanvasNetPdf-PdfDocument-PageTreeInheritance: MediaBox/Rotate Inheritance

**Tests**: `PdfDocument_PageTree_Inheritance_ExplicitMediaBoxAndNoRotationIsUnchanged`,
`PdfDocument_PageTree_Inheritance_MediaBoxInheritedFromPagesNodeWhenPageOmitsIt`

Opens `PdfFixtures/multi-page-mixed-mediabox-rotate.pdf` through the public API and calls
`GetPageInfo` for its pages. Asserts: a page with its own explicit `/MediaBox` and
no `/Rotate` reports that box unchanged; a page declaring no `/MediaBox` of its own inherits its ancestor `/Pages`
node's box. The quarter-turn swap is verified by `CanvasNetPdf-PdfDocument-PageRotationSwap`.

#### CanvasNetPdf-PdfDocument-PageTreeCycleRejection: A Damaged Page Tree Is Traversed Within Bounds

**Tests**: `PdfDocument_PageTree_CycleRejection_ThrowsInvalidDataException`,
`PdfDocument_PageTree_NestingDepth_OpensWithinTheLimitAndFailsClosedBeyondIt`

Opens `PdfFixtures/cyclic-page-tree.pdf` (a `/Kids` entry referencing an ancestor, so no page is reachable) and
asserts the traversal ends with `InvalidDataException` (the no-usable-page rule) instead of looping. Builds trees of
distinct, never-repeated `/Pages` nodes nested within and beyond the supported depth and asserts the first opens and
the second ends the same way, without overflowing the stack.

#### CanvasNetPdf-PdfDocument-EncryptDetection: Unsupported Encryption Throws the pdf-unsupported Feature

**Tests**: `PdfDocument_Open_EncryptedTrailer_ThrowsUnsupportedImageFeatureException`,
`PdfDocument_Open_EncryptedAesV3_UnknownRevision_ThrowsUnsupportedImageFeatureException`

Opens `PdfFixtures/encrypted-trailer.pdf` (a trailer containing an `/Encrypt` key whose `/Filter`
is `/Adobe.PubSec`, not `/Standard`) through the public API and asserts
`UnsupportedImageFeatureException` is thrown with `Feature == "pdf-unsupported"` (the system-level copy of this
assertion is in `../canvas-net-pdf.md`). Separately builds an in-memory `/V 5`/`/R 7` document and
asserts the same feature (only AES-256 `/R 5` and `/R 6` are supported).

#### CanvasNetPdf-PdfDocument-MissingPasswordRejection: A Document That Needs a Password Throws pdf-encrypted-password-required

**Tests**: `PdfDocument_Open_Encrypted_NoUsableEmptyPassword_ThrowsPasswordRequired`,
`PdfDocument_Open_EncryptedAesV3_R6_NoPassword_ThrowsPasswordRequired`,
`PdfDocument_Open_EncryptedRc4_WrongUserPasswordHash_ThrowsUnsupportedImageFeatureException`,
`PdfDocument_Open_EncryptedAesV3_WrongValidationHash_ThrowsUnsupportedImageFeatureException`

Builds documents whose empty password authenticates as neither user nor owner password (an RC4 document with a
well-formed `/O` but a deliberately wrong `/U`, an AESV3/R5 document with a wrong `/U` validation hash, an RC4 document
with distinct non-empty user and owner passwords, and an independently generated AES-256 R6 fixture) and opens them with
no password; asserts `UnsupportedImageFeatureException` with `Feature == "pdf-encrypted-password-required"` (see
`CanvasNetPdf-PdfDocument-IncorrectPasswordRejection` below for the distinct feature thrown when a password *is*
supplied but fails).

#### CanvasNetPdf-PdfDocument-EncryptionRc4: RC4-Encrypted Documents With an Empty User Password Open and Render

**Tests**: `PdfDocument_Open_EncryptedRc4_40Bit_DecryptsAndRenders`,
`PdfDocument_Open_EncryptedRc4_128Bit_DecryptsAndRenders`

Builds minimal, in-memory, `/Filter /Standard` encrypted single-page PDFs for `/V 1`/`/R 2`
(40-bit) and `/V 2`/`/R 3` (128-bit) RC4, each with a test-computed `/O`/`/U` (the `/R 3` case's
`/U` deliberately carries non-zero, arbitrary trailing padding bytes in its last 16 of 32 bytes,
proving authentication compares only the first 16) and an RC4-encrypted `/Contents`
stream. Opens each through the public API with no password supplied and asserts `Render` produces
the expected opaque-black/transparent pixels for the plaintext content stream's filled rectangle,
proving the empty user password authenticated and the content decrypted correctly.

#### CanvasNetPdf-PdfDocument-EncryptedStringHandling: Strings Are Read Decrypted Except in the Encrypt Dictionary

**Tests**: `PdfDocument_Open_Encrypted_EncryptDictionaryStringsAreNeverDecrypted`,
`PdfDocument_Open_Encrypted_CatalogOwnStringIsDecrypted`,
`PdfDocument_Open_Encrypted_ObjStmContainedObjects_AreNeverDoubleDecrypted_DocumentedByDesign`

`..._EncryptDictionaryStringsAreNeverDecrypted` re-asserts the RC4 40-bit scenario standalone as a dedicated regression
anchor: the `/Encrypt` dictionary's own `/O`/`/U` strings are never decrypted (corrupted key material would make every
positive encryption test fail authentication). `..._CatalogOwnStringIsDecrypted` embeds an RC4-encrypted `/Lang
(en-US)` literal string in the Catalog, confirms the document opens and renders, and asserts the Catalog's `/Lang` reads
as the plaintext `"en-US"`.

`..._ObjStmContainedObjects_AreNeverDoubleDecrypted_DocumentedByDesign` constructs a synthetic `/Type /XRef`
cross-reference-stream-based encrypted PDF whose compressed object 6 (`<< /Greeting (Hello, Encrypted World!) >>`)
lives inside object 7's `/Type /ObjStm` container, itself RC4-encrypted as a whole (never re-encrypted per contained
object), and asserts both that the document still renders correctly (object 4's own encrypted `/Contents` stream
decrypts) and that the compressed object's own `/Greeting` string reads as the correct plaintext, proving a compressed
object is decrypted once, through its container, and not a second time.

#### CanvasNetPdf-PdfDocument-EncryptionAesV2: AES-128 (AESV2) Documents With an Empty Password

**Test**: `PdfDocument_Open_EncryptedAesV2_128Bit_DecryptsAndRenders`

Builds a minimal, in-memory, `/Filter /Standard`/`/V 4`/`/R 4`/`/CF/StdCF/CFM /AESV2` encrypted
single-page PDF with a test-computed `/O`/`/U` and an AES-128-CBC/PKCS7-encrypted `/Contents`
stream (a per-object key derived via Algorithm 1's `sAlT`-suffixed branch, with a leading 16-byte
initialization vector prepended to the ciphertext). Opens it through the public API with no
password supplied and asserts `Render` produces the expected pixel colors, proving the AES branch
of Algorithm 1 decrypts correctly end-to-end.

#### CanvasNetPdf-PdfDocument-EncryptionAesV3R5: AES-256 R5 (AESV3) Documents With an Empty Password

**Test**: `PdfDocument_Open_EncryptedAesV3_R5_DecryptsAndRenders`

Builds a minimal, in-memory, `/Filter /Standard`/`/V 5`/`/R 5`/`/CF/StdCF/CFM /AESV3` encrypted
single-page PDF with a test-computed `/U` (hash/validation-salt/key-salt) and `/UE` (the raw
32-byte file key, AES-256-CBC-wrapped with a zero initialization vector and no padding under the
password-derived intermediate key) per ISO 32000-2 Algorithm 2.A, and an AES-256-CBC/PKCS7
encrypted `/Contents` stream using the file key directly (no further per-object derivation, as R5
specifies). Opens it through the public API with no password supplied and asserts `Render`
produces the expected pixel colors, proving Algorithm 2.A's validation-salt authentication,
`/UE` unwrapping, and direct-file-key stream decryption all work correctly end-to-end.

#### CanvasNetPdf-PdfDocument-EncryptionAesV3R6: AES-256 R6 (Hardened Hash) Documents

**Tests**: `PdfDocument_Open_EncryptedAesV3_R6_EmptyUserPassword_DecryptsAndRenders`,
`PdfDocument_Open_EncryptedAesV3_R6_InMemoryEmptyUserPassword_DecryptsAndRenders`

Opens `PdfFixtures/encrypted-aes256-r6-empty-user-password.pdf`, generated independently with
pypdf (confirmed `/V 5`/`/R 6`; see the fixtures README) with an empty user password, and asserts
`Render` paints the expected blue rectangle - an independent implementation proves Algorithm 2.B
is not merely self-consistent. The in-memory test builds `/U`/`/UE` with a separately written
test-side Algorithm 2.B. Reverting the `/R 6` support makes every R6 test fail.

#### CanvasNetPdf-PdfDocument-UserPasswordAuthentication: Correct User Password Decrypts and Renders

**Tests**: `PdfDocument_Open_EncryptedRc4_CorrectUserPassword_DecryptsAndRenders`,
`PdfDocument_Open_EncryptedAesV2_CorrectUserPassword_DecryptsAndRenders`,
`PdfDocument_Open_EncryptedAesV3_CorrectUserPassword_DecryptsAndRenders`,
`PdfDocument_Open_EncryptedAesV3_R6_CorrectUserPassword_DecryptsAndRenders`,
`PdfDocument_Open_EncryptedAesV3_R6_Utf8UserPassword_DecryptsAndRenders`

The three non-fixture tests build RC4 (`/V 2`/`/R 3`), AES-128 (`/V 4`/`/R 4`/`/CFM /AESV2`), and AES-256 R5
(`/V 5`/`/R 5`/`/CFM /AESV3`) fixtures whose `/O`/`/U` (or `/U`/`/UE`) are derived from a real,
non-empty password (`"test"`) rather than the empty-password padding constant, then call
`PdfDocument.Open(stream, "test")` and assert `Render` produces the expected pixel colors -
proving the user-password authentication path correctly encodes/pads a real password's bytes
(Latin-1 for R2-R4, UTF-8 for R5) instead of always using the empty-password constant, across
every supported cipher.

#### CanvasNetPdf-PdfDocument-OwnerPasswordAuthentication: Correct Owner Password Decrypts and Renders

**Tests**: `PdfDocument_Open_EncryptedRc4_CorrectOwnerPassword_DecryptsAndRenders`,
`PdfDocument_Open_EncryptedAesV3_CorrectOwnerPassword_DecryptsAndRenders`,
`PdfDocument_Open_EncryptedAesV3_R6_CorrectOwnerPassword_DecryptsAndRenders`

The R6 owner test opens the pypdf `encrypted-aes256-r6-user-password.pdf` fixture with its owner
password (`owner-secret`).

`PdfDocument_Open_EncryptedRc4_CorrectOwnerPassword_DecryptsAndRenders` builds an `/R 3` RC4
fixture whose `/O` is computed from a distinct owner password and a different real user password
(ISO 32000-1 Algorithm 3's encrypt direction) while `/U` and the content stream are derived from
the real user password only; calling `Open(stream, ownerPassword)` necessarily fails the
user-password attempt first (the supplied string is not the real user password), then succeeds
via `RecoverPaddedUserPasswordAlgorithm3` recovering the padded user password from `/O` and
re-deriving/re-authenticating a candidate file key - proving the R2-R4 owner-password recovery
path end-to-end. `PdfDocument_Open_EncryptedAesV3_CorrectOwnerPassword_DecryptsAndRenders` builds
an R5 fixture whose `/U`/`/UE` are derived from an unrelated, empty user password (so the supplied
owner password fails the user-password attempt first) and whose `/O`/`/OE` are built via the
owner-password variant of ISO 32000-2 Algorithm 2.A - hashing/encrypting over
`password ‖ salt ‖ U` where `U` is the full 48-byte `/U` value - proving
`TryComputeFileKeyAlgorithm2AOwnerPassword` recovers the file key directly from `/OE` and that the
document then renders correctly.

#### CanvasNetPdf-PdfDocument-IncorrectPasswordRejection: Wrong Password Rejected With Distinguishable Feature

**Tests**: `PdfDocument_Open_Encrypted_IncorrectPassword_ThrowsUnsupportedImageFeatureException`,
`PdfDocument_Open_EncryptedAesV3_R6_WrongPassword_ThrowsIncorrectPassword`,
`PdfDocument_Open_EncryptedAesV3_R6_NoPassword_ThrowsPasswordRequired`,
`PdfDocument_Open_Encrypted_NonAsciiPassword_ThrowsIncorrectPassword`

(The two R6 tests use the pypdf user-password fixture: a wrong password throws
`pdf-encrypted-incorrect-password`; no password throws `pdf-encrypted-password-required`. The non-ASCII test supplies
a password containing a non-ASCII character to an R2 document and asserts it is reported as incorrect, not as an
encoding error.)

Builds a well-formed `/R 3` RC4 fixture with real, distinct, correct owner and user passwords,
then calls `Open(stream, "wrong-password")` and asserts `UnsupportedImageFeatureException` is
thrown with `Feature == "pdf-encrypted-incorrect-password"` - proving that a password which
authenticates as neither role is rejected with the new, distinguishable token (not the
null-password `"pdf-encrypted-password-required"` token, and not a silent wrong-key decrypt).

#### CanvasNetPdf-PdfDocument-EmptyPasswordAuthentication: An Empty Password Opens a Document When It Works as User or Owner Password

**Test**: `PdfDocument_Open_Encrypted_EmptyOwnerPassword_OpensWithEmptyPassword` (`[Theory]`: a `null` and an empty
password)

Builds an encrypted document whose empty password is its owner password (and whose user password is non-empty) and
opens it with a `null` and with an empty password, asserting it opens and renders. The empty-user-password AES-256 R6
fixture is opened with `null` and `""` by the system-level scenario in `../canvas-net-pdf.md`. The cases where the empty
password works as neither role are `CanvasNetPdf-PdfDocument-MissingPasswordRejection`.

#### CanvasNetPdf-PdfDocument-GetPageInfo: GetPageInfo Validates Page Index Range

**Test**: `PdfDocument_GetPageInfo_OutOfRangeIndex_ThrowsArgumentOutOfRangeException`
(`[Theory]`: a negative index and an index equal to `PageCount`)

Opens a single-page fixture and calls `GetPageInfo` with an out-of-range index. Asserts
`ArgumentOutOfRangeException` for both a negative index and one at/beyond `PageCount`.

#### CanvasNetPdf-PdfDocument-Render: Render Returns a Correctly Sized Surface Over the Configured Background

**Tests**: `PdfDocument_Render_ValidPageIndex_ReturnsCorrectlySizedOpaqueWhiteSurface`,
`PdfDocument_ContentStream_NoContents_RendersWithoutThrowing`,
`PdfDocument_Render_NoOptions_DefaultsToOpaqueWhiteBackground`,
`PdfDocument_Render_CustomBackgroundColor_ClearsSurfaceToThatColor`,
`PdfDocument_Render_TransparentBackgroundColor_ReproducesOldFullyTransparentBehavior`

Calls `Render` with a valid page index and caller-chosen size against a fixture with no
`/Contents`, asserting the returned `Surface` has exactly the requested dimensions and, with no
`options` argument supplied, every pixel is opaque white (`PdfRenderOptions.Default`'s
`BackgroundColor`) - the surface is cleared to that color before any content is painted over it. A dedicated
custom-color test passes a `PdfRenderOptions` with a distinct, non-white opaque `BackgroundColor` and asserts every
pixel matches it exactly, and a dedicated transparent-override test passes `new PdfRenderOptions { BackgroundColor =
new(0, 0, 0, 0) }` and asserts every pixel reproduces the fully transparent behavior `Render` had before this options
parameter was added.

#### CanvasNetPdf-PdfDocument-RenderSizeValidation: An Explicit Size Outside the Surface Limits Is Rejected

**Tests**: `PdfDocument_Render_InvalidWidth_PropagatesSurfaceArgumentOutOfRangeException`,
`PdfDocument_Render_ExplicitSizeAboveMaxDimension_ThrowsArgumentOutOfRangeException`

Calls `Render` with a non-positive width, and with a width and then a height one above `Surface.MaxDimension`
(`[Theory]`), and asserts `ArgumentOutOfRangeException`; for the oversized sizes it also asserts the exception names the
offending argument and states the limit.

#### CanvasNetPdf-PdfDocument-SurfaceOwnership: Surfaces Are Released on Every Path

**Tests**: `PdfDocument_Render_FailureAfterAllocation_ThrowsInvalidDataException`,
`PdfDocument_Render_AfterFailedRender_RepeatsOriginalFailure`,
`PdfDocument_Render_ImageDrawnTwice_PaintsBothPlacements`,
`PdfDocument_Render_TruncatedImageSamples_SkipsImageAndNotesMalformedData`,
`PdfDocument_Render_TruncatedFlateImage_SkipsImageAndNotesMalformedData`,
`PdfDocument_Render_FlateImageWithBadChecksum_StillPaintsAllSamples`,
`PdfDocument_ConvertSamplesToRaster_TruncatedGraySamples_ThrowsInvalidDataException`,
`PdfDocument_ConvertSamplesToRaster_TruncatedDeviceNSamples_ThrowsInvalidDataException`,
`PdfDocument_ConvertSamplesToRaster_CompleteGraySamples_ReturnsConvertedSurface`,
`PdfDocument_Render_AfterSuccessOrFailure_KeepsNoReferenceToTheSurface`

Exercise the paths on which `Render` releases a surface it allocated: a content stream that fails after the output
surface is allocated (graphics states nested beyond the limit) must throw `InvalidDataException` unwrapped, and a second
render of the same document must repeat that failure rather than an `ObjectDisposedException` or invalid-state error;
truncated image samples must skip the image with a note and still return a surface; an image whose Flate stream is cut
in half (the case PdfKit's PNG export refuses with `export.corrupt-data`, which this unit does not
use) must be skipped with `pdf-image-malformed`, while one whose only damage is the Adler-32 checksum must still paint
all of its samples with no note (the lenient policy); an image drawn twice must paint both placements (each decoded
image is released after compositing); and the private sample-conversion helper, invoked via reflection, must rethrow
`InvalidDataException` unwrapped for truncated gray and DeviceN samples while still converting complete samples; and
after both a successful and a failed render the document's private per-render surface field, read via reflection, must
be null, so neither the caller's surface nor a released one stays reachable through the document. `Surface` exposes no
disposed indicator, so the release itself is verified by code review; these tests pin the observable behavior around the
release handlers.

#### CanvasNetPdf-PdfDocument-RenderWithDpi: Render(int, float, PdfRenderOptions?) Scales by DPI/72

**Tests**: `PdfDocument_RenderWithDpi_ScalesPageSizeByDpiOver72`,
`PdfDocument_RenderWithDpi_PropagatesOptionsBackgroundColor`

Calls `Render(int, float, PdfRenderOptions?)` with several DPI values (`[Theory]`: 72, 36, and 144)
against a single-page fixture and asserts the returned `Surface`'s width/height exactly match the
page's own point-space size scaled by `dpi / 72` and rounded to the nearest pixel, confirming the
overload preserves the page's aspect ratio rather than requiring the caller to compute pixel
dimensions itself. Renders a blank single-page fixture via
`Render(int, float, PdfRenderOptions?)` with a custom `PdfRenderOptions.BackgroundColor` and
asserts every pixel equals that custom color rather than the opaque-white default, proving the
overload actually forwards its own `options` parameter through to
`Render(int, int, int, PdfRenderOptions?)` instead of silently dropping it.

#### CanvasNetPdf-PdfDocument-RenderWithDpiFit: A Page Too Large for the Resolution Is Drawn Smaller

**Tests**: `PdfDocument_RenderWithDpi_PageWiderThanMaxDimension_FitsLongerSideKeepingAspectRatio`,
`PdfDocument_RenderWithDpi_PageTooLargeAtPointResolution_Fits`,
`PdfDocument_RenderWithDpi_PathologicallyThinPage_KeepsShortSideAtLeastOnePixel`

Builds in-memory pages of 4000 by 400 points (rendered at 150 dpi) and 20000 by 1000 points (rendered at 72 dpi, so too
large even at the point resolution) and asserts the longer side of the surface is exactly `Surface.MaxDimension` and
the other side is in proportion; a page of 40000 by 1 points must keep a short side of one pixel. The fit of the image
source for the natural size of a page is verified by
`PdfImageSource_Render_PageLargerThanMaxDimension_KeepsAspectRatio` under
*CanvasNetPdf-PdfDocument-ImageSourceNaturalSize*.

#### CanvasNetPdf-PdfDocument-MediaBoxFallback: A Missing, Invalid or Empty MediaBox Is US Letter

**Tests**: `PdfDocument_GetPageInfo_EmptyMediaBox_ReportsUsLetterAndRendersContent`,
`PdfDocument_GetPageInfo_EmptyMediaBoxWithCropBox_ClipsCropBoxToUsLetter`,
`PdfDocument_GetPageInfo_InvalidMediaBox_ReportsUsLetter`,
`PdfDocument_GetPageInfo_EmptyMediaBoxWithAncestorCropBox_UsesTheInheritedCropBox`,
`PdfDocument_GetPageInfo_EmptyMediaBoxWithIndirectCropBox_UsesTheReferencedCropBox`,
`PdfDocument_GetPageInfo_EmptyMediaBoxWithAncestorMediaBox_ReportsUsLetter`,
`PdfDocument_GetPageInfo_InheritedMediaBox_IsUsedWhenThePageDeclaresNone`

Opens pages whose `/MediaBox` is `[0 0 0 0]` (with an empty `/CropBox`), is empty with a crop box that reaches beyond
the substitute, or has only three numbers, and asserts `GetPageInfo` reports 612 by 792 (or the crop box clipped to that
area). The crop box is also read when it is inherited from the `/Pages` node and when it is an indirect array with an
indirect number. An empty media box on the page is US Letter even when the `/Pages` node declares another, while a
page that declares none still inherits that of the node. For the first page it also renders at 72 dpi and asserts the
surface is 612 by 792 with the page's content painted.

#### CanvasNetPdf-PdfDocument-RenderDpiValidation: A Non-Positive or Non-Finite DPI Is Rejected

**Test**: `PdfDocument_RenderWithDpi_InvalidDpi_ThrowsArgumentOutOfRangeException`

Calls `Render(int, float, PdfRenderOptions?)` with a non-positive and a non-finite (`NaN`, `PositiveInfinity`) DPI
(`[Theory]`) and asserts `ArgumentOutOfRangeException`. The out-of-range page index and use-after-dispose cases of the
overload are verified under `CanvasNetPdf-PdfDocument-MissingPageRejection` and
`CanvasNetPdf-PdfDocument-ObjectDisposedException`.

#### CanvasNetPdf-PdfDocument-ContentStreamDispatch: Unknown Operators Are Skipped

**Test**: `PdfDocument_ContentStream_UnknownOperator_IsSkippedWithoutThrowing`

Renders a content stream containing a `gs` operator that names an ExtGState resource the page does not declare (ignored
leniently, see *CanvasNetPdf-PdfDocument-ExtGStateUnknownName*) immediately followed by a recognized stroke operator,
asserting the stroke still painted its expected pixel (proving the ignored operator did not abort the whole stream). The
system scenario that renders a real fixture containing a filled rectangle and a stroked line is in
`../canvas-net-pdf.md`.

#### CanvasNetPdf-PdfDocument-ContentsResolution: Contents Array Concatenates With a Space Separator

**Test**: `PdfDocument_ContentStream_ContentsArray_ConcatenatesStreamsWithSpaceSeparator`

Opens `PdfFixtures/contents-array-two-streams.pdf`, whose `/Contents` is a two-entry array (one
stream holding `"10 10 40"`, the other holding `"40 re f"`) deliberately chosen so an
omitted-separator regression would merge the two `"40"` tokens into `"4040"`, leaving `re` with too few operands (the
operator is then ignored and the page is blank). Asserts the expected filled-square pixel is opaque black and a pixel
outside it remains transparent, confirming the required space-separator concatenation.

#### CanvasNetPdf-PdfDocument-GraphicsStateStack: q/Q/cm Compose and Restore the Current Transform

**Tests**: `PdfDocument_GraphicsState_QPushCmThenQPop_RestoresPriorTransform`,
`PdfDocument_GraphicsState_NestedQQ_ComposesTransformsInOrder`,
`PdfDocument_GraphicsState_UnbalancedQWithNoMatchingPush_DoesNotThrow`,
`PdfDocument_GraphicsState_MalformedCmOperandCount_IsTolerated`,
`PdfDocument_GraphicsState_CmNonFiniteOperand_IsTolerated`

Renders a content stream that draws an identical line segment both inside a `q`/`cm`/`Q` block
and after the matching `Q`, asserting the post-`Q` segment lands at its unscaled device position
(proving the CTM was restored, not left scaled). Renders a nested `q`/`cm`/`q`/`cm`/`Q`/`Q` block
whose two `cm`s each scale a different single axis, asserting the drawn segment lands only at the
position both axes' composed scale produces, and explicitly asserting the two single-axis-only
positions a partial-composition bug would instead produce are *not* painted. Renders a stray `Q`
with no matching prior `q`, asserting no exception is thrown (a documented no-op leniency).
Renders a `cm` with a wrong operand count or a non-finite operand, asserting `Render` completes without throwing and
the transform is left unchanged. The `q` nesting limit is verified under
`CanvasNetPdf-PdfDocument-ResourceLimitFailure`.

#### CanvasNetPdf-PdfDocument-PathConstruction: Path-Construction Operators Build Documented Geometry

**Tests**: `PdfDocument_PathOps_MoveLineRectCurve_BuildExpectedGeometry`,
`PdfDocument_PathOps_MalformedOperandCount_IsTolerated` (`[Theory]`, one case per
`m`/`l`/`c`/`v`/`y`/`re`), `PdfDocument_PathOps_NonFiniteOperand_IsTolerated`,
`PdfDocument_PathOps_DrawBeforeMoveTo_IsTolerated`

Renders, in turn: an explicit `m`/`l`/`h`-built square (filled), a `re`-built rectangle (filled),
a full `c` cubic Bezier (stroked), a `v` shorthand curve (whose first control point defaults to
the current point, stroked), and a `y` shorthand curve (whose second control point defaults to
the endpoint, stroked) - asserting the mathematically exact Bezier-midpoint (or interior/exterior)
pixel each construction is expected to paint. A `[Theory]` exercises a too-few/too-many operand
count for each path-construction operator, and a non-finite operand, asserting `Render` completes without throwing and
the malformed operator paints nothing. Renders a bare `l` with no preceding `m`/`re`, asserting the same.

#### CanvasNetPdf-PdfDocument-LineStyleOperators: Line Width and Dash Pattern Operators Apply to Strokes

**Tests**: `PdfDocument_PathOps_Stroke_PaintsExpectedPixels`,
`PdfDocument_PathOps_DashDotPattern_RendersDistinctDotBetweenDashesAndGaps`

Strokes a line with a `w` width and asserts the covered pixels, and strokes a line with a `d` dash-dot pattern and
asserts a distinct dot lies between the dashes and the gaps.

#### CanvasNetPdf-PdfDocument-PathPainting: Path-Painting Operators Fill/Stroke/Clear as Documented

**Tests**: `PdfDocument_PathOps_FillNonZero_PaintsExpectedPixels`,
`PdfDocument_PathOps_FillEvenOdd_PaintsExpectedPixels`, `PdfDocument_PathOps_Stroke_PaintsExpectedPixels`,
`PdfDocument_PathOps_CloseAndFillAndStroke_PaintsExpectedPixels`,
`PdfDocument_PathOps_NoOp_DiscardsPathWithoutPainting`,
`PdfDocument_PathOps_PaintOperator_ClearsPathButPreservesGraphicsState`,
`PdfDocument_PathOps_StrokeOnlyClosedBezierCircle_RendersThinRingNotSolidDisc`,
`PdfDocument_PathOps_Stroke_ZeroWidth_RendersFullOpacityHairline`,
`PdfDocument_PathOps_Stroke_ThinNonzeroWidth_RendersLighterThanWideStroke`,
`PdfDocument_PathOps_Stroke_SubEpsilonWidth_RendersVisibleLine`

Renders a filled rectangle (`f`), asserting an interior pixel is opaque black and an exterior
pixel remains transparent. Renders two nested, same-winding rectangles (`f*`), asserting the outer
ring is filled but the doubly-covered inner region is left as an even-odd "hole". Renders a
stroked vertical line (`S`), asserting a pixel on the line is opaque black and a pixel beside it
is not. Renders an *open* triangle (no `h`) via `b`, asserting both the filled interior and the
implicit closing edge are painted - directly contrasted, at the same coordinate, against the same
triangle painted with a plain `S` (no closing), which leaves that coordinate untouched. Renders a
rectangle followed by `n`, asserting the entire surface remains fully transparent. Renders two
rectangles filled under the same scaled `cm`, asserting the second path's fill lands only in its
own expected region - proving the first path was cleared after its own `f` rather than
accumulating into the second, while the surrounding CTM was preserved across the clear.

`PdfDocument_PathOps_StrokeOnlyClosedBezierCircle_RendersThinRingNotSolidDisc` is a shared-library
regression guard (see `../canvas-net/drawing/path-stroker.md`'s "Inner-ring collapse" section and
`../../design/canvas-net-pdf/pdf-document.md`'s "Shared `StrokeOutliner` false-collapse
investigation" note): it strokes-only (no fill) a closed circular path built from four cubic
`c` Bezier curves, asserting the circle's own center pixel remains the (transparent) background -
proving the ring's own interior is not filled solid - while a pixel on the circle's own boundary is
opaque black, proving the ring itself still paints. This exercises the exact `PaintStroke` ->
`Drawing.PathStroker.Stroke` -> `Drawing.StrokeOutliner` code path shared with `PptxDocument`,
guarding PDF against the false inner-ring-collapse regression even though PDF's own
stroke-after-transform architecture made it unlikely to manifest for typical PDF device-space
coordinate magnitudes.

`PdfDocument_PathOps_Stroke_ZeroWidth_RendersFullOpacityHairline`,
`PdfDocument_PathOps_Stroke_ThinNonzeroWidth_RendersLighterThanWideStroke`, and
`PdfDocument_PathOps_Stroke_SubEpsilonWidth_RendersVisibleLine` together verify the
hairline-stroke device-width clamp regression fix (see `../../design/canvas-net-pdf/pdf-document.md`'s
"Hairline-stroke device-width clamp" note): the first renders a literal `0 w` stroke and asserts a
pixel straddling the centerline still reaches full opacity, proving the PDF specification's
"thinnest renderable line" rule is unaffected by the fix; the second renders a `0.25 w` stroke
alongside an otherwise-identical `2 w` stroke, asserting the thin stroke's average pixel coverage
across the same window is measurably lower than the wide stroke's, that at least one of its pixels
is genuinely partially transparent (true antialiased sub-pixel coverage, not a forced full-opacity
pixel), and that the wide stroke's own expected pixel is still painted fully opaque, unchanged;
the third renders a `0.001 w` stroke (below the numerical-safety floor) and asserts some pixel
still carries nonzero alpha, proving the floor avoids a degenerate/invisible stroke rather than
reintroducing the old full-opacity clamp.

`PdfDocument_ThinRules_ThinStrokedRules_InkMatchesGeometry`,
`PdfDocument_ThinRules_ThinFilledBar_InkMatchesGeometry`, and
`PdfDocument_ThinRules_ZeroWidthStroke_PaintsHairline` (in `PdfDocumentThinRuleInkTests.cs`) render
under the HTML-to-PDF CTM (`1 0 0 -1 0 792 cm 0.75 0 0 0.75 0 0 cm`) at 16 page sizes (so rule
edges land at many sub-pixel phases) and compare the summed alpha ("ink") against the geometric
area (`length * width * 0.5625` square points scaled to device pixels): 0.75 and 1 unit strokes at
fractional positions within 2 %, a 0.75 unit filled bar within 1 %, and a zero-width stroke paints
at least one full pixel per column (0.95 to 1.4 of the column count). They are deterministic
(no timing) and guard against both a minimum-width floor that over-inks thin strokes and any
under-inking.

`PdfDocument_Render_HairlineStrokeOfClosedOutlineWithTinyEdges_KeepsInteriorFilled` (in
`PdfDocumentHairlineStrokeTests.cs`) fills a closed clip-art outline with two sub-stroke-width
edges pale blue and then hairline strokes it black, asserting an interior pixel remains the fill
color (the stroke is not painted solid) while pixels on the outline are inked. It is deterministic
and asserts no timing.

#### CanvasNetPdf-PdfDocument-StrokeLineWidthFidelity: Stroke Width Reflects Resolved Device-Space Line Width

**Tests**: `PdfDocument_PathOps_Stroke_ZeroWidth_RendersFullOpacityHairline`,
`PdfDocument_PathOps_Stroke_ThinNonzeroWidth_RendersLighterThanWideStroke`,
`PdfDocument_PathOps_Stroke_SubEpsilonWidth_RendersVisibleLine`,
`PdfDocument_ThinRules_ThinStrokedRules_InkMatchesGeometry`,
`PdfDocument_ThinRules_ThinFilledBar_InkMatchesGeometry`,
`PdfDocument_ThinRules_ZeroWidthStroke_PaintsHairline`,
`PdfDocument_Render_HairlineStrokeOfClosedOutlineWithTinyEdges_KeepsInteriorFilled`

Proves that a literal (or effectively zero) user-space line width still paints a visible,
full-opacity, one-device-pixel line, while a genuinely positive thin width paints with its own
antialiased sub-pixel coverage (lighter than a wide stroke, with at least one partially
transparent pixel) rather than being floored to full opacity, that a sub-epsilon width still
carries nonzero alpha, that summed ink for thin rules and bars matches the geometric area at many
sub-pixel phases, and that a hairline stroke of a closed outline with tiny edges keeps its
interior fill. The tests are described in detail under
`CanvasNetPdf-PdfDocument-PathPainting` above; all are deterministic and assert no timing.

#### CanvasNetPdf-PdfDocument-ClippingPath: W/W* Clip, Enforce, and Scope the Active Clipping Path

**Tests**: `PdfDocument_Clipping_WThenFill_PaintsOnlyIntersectedRegion`,
`PdfDocument_Clipping_SetInsideQQ_DoesNotLeakPastQ`,
`PdfDocument_Clipping_WStar_UsesEvenOddFillRule`,
`PdfDocument_Clipping_NestedWOperators_IntersectRatherThanReplace`,
`PdfDocument_Clipping_ClipThenImageDo_RestrictsImageToClipRegion`,
`PdfDocument_Clipping_ClipThenShowText_RestrictsGlyphToClipRegion`,
`PdfDocument_Clipping_ManyFullPageRectangleClips_RenderIdenticalToUnclipped`,
`PdfDocument_ThinRules_DoubleRuleWithCoincidentClip_InkMatchesGeometry`,
`PdfDocument_ThinRules_DoubleRuleWithWiderClip_InkMatchesGeometry`,
`PdfDocument_ThinRules_DoubleRule_GapBetweenBarsRemainsTransparent`,
`PdfDocument_ThinRules_FooterRule_InkMatchesGeometry`,
`PdfDocument_ClipEdge_RectangleUnionClipCoincidentWithFillEdge_InkMatchesGeometry`,
`PdfDocument_ClipEdge_SingleRectangleClipCoincidentWithFillEdge_InkMatchesGeometry`,
`PdfDocument_ClipEdge_NestedIdenticalFractionalRectClips_InkMatchesGeometry`,
`PdfDocument_ClipEdge_OrthogonalFractionalRectClips_InkMatchesGeometry`,
`PdfDocument_ClipEdge_RectangleInsideTriangleClip_RestrictsToBoth`

Its children `CanvasNetPdf-PdfDocument-ThinBarInkFidelity` and
`CanvasNetPdf-PdfDocument-ClipGeometricCoverage` are verified at the end of this section.

The `PdfDocument_ClipEdge_*` tests (in `PdfDocumentClipEdgeInkTests.cs`, own minimal PDF builder)
render on white and compare summed darkness against the analytic area. They reproduce the
real-world header rule (an even-odd fill of four rectangles whose outer lower bar edge coincides with
the edge of a `W*` clip built from several rectangles, so a non-rectangular clip) at 1147x1484,
1020x1320, 1108x1434, 612x792 and 765x990 and require ink within [0.985, 1.03] of exact (before the
fix the rectangle-union clip gave 0.58-0.84 because the dense clip's edge coverage was multiplied
into the fill's); the single-rectangle variant pins agreement with the analytic rectangle clip;
nested identical and orthogonal fractional rectangle clips must yield the exact geometric area
(within 0.5 %); and a rectangle clip nested in a triangle clip must paint only inside both. All
are deterministic and assert no timing. Known residual: clips mixing curves or rotated edges
(true dense clips) still multiply coverage.

The `PdfDocument_ThinRules_*` tests (in `PdfDocumentThinRuleInkTests.cs`, with their own minimal
single-page PDF builder) reproduce a WeasyPrint-style `border: double` rule and a 1-unit footer
rule: a thin rectangular clip band (`m l l l W* n`) whose edges coincide with the edges of an
even-odd `f*` fill of nested rectangles, under the `1 0 0 -1 0 792 cm 0.75 0 0 0.75 0 0 cm` CTM.
Each renders at 16 page sizes (including 765x990, 1040x1345, 1303x1686) on a transparent
background and requires the summed alpha ("ink") to equal the analytic geometric area within 2 %
(1 % for the wider-clip variant, where no edges coincide), and the gap between the double rule's
bars to remain transparent. Before the fix these ratios were as low as 0.64 (footer) and 0.92
(double rule) because clip coverage was multiplied into the edge-pixel fill coverage; they also
exposed a related EvenOdd defect with coincident mid-row edges. All are deterministic and assert
no timing. Known residual: non-rectangular (dense) clips still multiply coverage.

Every test in this group reuses the existing `RenderContent`/`BuildSinglePagePdfWithResources`
helpers and asserts against the `Transparent` background sentinel exactly like the
`PathPainting` group above, so a clipped-away pixel is distinguishable from a painted one with no
new test infrastructure. `PdfDocument_Clipping_WThenFill_PaintsOnlyIntersectedRegion` issues
`W n` against a 50x50 rectangle, then fills the entire page, asserting a pixel inside the
intersection of the clip and the fill paints while a pixel inside the fill but outside the clip
remains background - proving `W`/`W*` are deferred (the `n` itself paints nothing) and enforced
against a later, unrelated paint operator. `PdfDocument_Clipping_SetInsideQQ_DoesNotLeakPastQ`
establishes and consumes a clip entirely inside `q ... Q`, then issues a second, full-page fill
after `Q`, asserting that fill paints everywhere - proving the clip is restored away by `Q` rather
than leaking past it. `PdfDocument_Clipping_WStar_UsesEvenOddFillRule` builds two overlapping
rectangles into one path and clips with `W*`, asserting the overlap (which `W*`'s even-odd
interpretation folds to a hole) is not painted by a subsequent full-page fill while each
rectangle's own non-overlapping region is - mirroring
`PathFiller_Fill_OverlappingSameWoundRectangles_NonZeroVsEvenOddDiverge`'s technique, but applied
to clip-path interpretation rather than ordinary fill.
`PdfDocument_Clipping_NestedWOperators_IntersectRatherThanReplace`
issues two sequential `re W n` clips (no intervening `q`/`Q`) with partially overlapping
rectangles, asserting only their geometric overlap is painted by a following full-page fill -
proving successive clips intersect rather than replace one another. Finally,
`PdfDocument_Clipping_ClipThenImageDo_RestrictsImageToClipRegion` and
`PdfDocument_Clipping_ClipThenShowText_RestrictsGlyphToClipRegion` each establish a clip narrower
than, respectively, a full-page image XObject placement and a glyph's own device bounding box,
asserting a pixel that would otherwise be painted by the image/glyph (compared directly against
the equivalent unclipped assertion in `PdfDocument_Images_DoOperator_DeviceGrayFlateDecode_PlacesExpectedPixels`/
`PdfDocument_Text_ShowText_PaintsGlyphAtComposedTextRenderingMatrix`) is suppressed instead -
proving the active clip is enforced at the two paint call sites (`Do`'s image compositing, and
glyph fill) that do not route through `Drawing.PathFiller`'s own clip-aware overloads the way
ordinary fill/stroke does. `PdfDocument_Clipping_ManyFullPageRectangleClips_RenderIdenticalToUnclipped`
wraps 200 fills in `q ... re W n ... Q` blocks whose clips cover the whole page (exactly, or
slightly larger) and asserts the page renders pixel-identically to the same fills with no clips
(full-surface rectangle clips are equivalent to no clip), then nests rectangle clips inside a
partial clip and asserts only the partial region paints; it asserts pixels only, never timing.

#### CanvasNetPdf-PdfDocument-ThinBarInkFidelity: Thin Bars and Even-Odd Stacks Keep Exact Ink At Every Size

**Tests**: `PdfDocument_ThinBar_HorizontalFill_InkMatchesGeometry`,
`PdfDocument_ThinBar_VerticalFill_InkMatchesGeometry`,
`PdfDocument_ThinBar_OverlappingEvenOddRects_InkMatchesEvenOddArea`,
`PdfDocument_ThinBar_OverlappingEvenOddRects_LuminanceInkMatchesEvenOddArea`

The `PdfDocument_ThinBar_*` tests (in `PdfDocumentThinBarInkTests.cs`, own minimal PDF builder) render
synthetic thin bars and four stacked even-odd rectangles sharing one left edge at 1147x1484,
1020x1320, 1108x1434, 765x990, 612x792, 919x1189, 1303x1686 and 500x647, with and without a
rectangle clip, and require the summed ink (alpha on transparent, and gray-over-white luminance) to be
within [0.985, 1.03] of the exact geometric area. Before the multi-edge-cell fix the stacked
rectangles measured 1.07-1.19 at several sizes because the shared left edge painted a full-height
column of ink wherever its x was not pixel-aligned. All are deterministic and assert no timing.

#### CanvasNetPdf-PdfDocument-ClipGeometricCoverage: Rectangle Clips Are Applied Geometrically To Fills And Images

**Tests**: `PdfDocument_ClipEdge_LargeRectangleUnionClipCoincidentWithFill_InkMatchesGeometry`,
`PdfDocument_ClipEdge_ImageCoincidentWithRectangleClip_InkEqualsUnclippedInk`,
`PdfDocument_ClipEdge_ImageCutByRectangleClip_InkMatchesGeometry`

A 40-rectangle `W*` union (beyond the former 32-subpath cap) with a coincident `f*` fill must keep
its exact ink; an axis-aligned image whose placement equals a fractional rectangle (or rectangle
union) clip must paint exactly as without the clip (before the fix it lost about 2 %); an image cut
by a rectangle clip at a fractional position must keep the exact fraction of its ink. The unit-level
`ClipMask_*` tests (`ClipMask_LargeRectangleUnion_HasPiecesAndMatchesDenseReference`,
`ClipMask_OverlappingRectangleUnion_DecompositionMatchesDenseReference`,
`ClipMask_GetCoverageWithinShape_*`, `ClipMask_GetRectsWithinShape_CurvedClip_ReturnsNullAndFallsBack`)
cover the decomposition and shape-aware helper. Known limits: curved or other dense clips,
rectangle unions beyond 256 subpaths or 1024 pieces, and rotated or skewed images keep the per-pixel
coverage product (edge pixels only).

#### CanvasNetPdf-PdfDocument-Dispose: Dispose Is Idempotent

**Test**: `PdfDocument_Dispose_CalledTwice_DoesNotThrow`

Calls `Dispose()` twice on the same instance. Asserts neither call throws.

#### CanvasNetPdf-PdfDocument-DisposeAfterRender: Dispose After a Render Is Idempotent and Rejects Further Use

**Test**: `PdfDocument_Dispose_AfterRender_IsIdempotentAndRejectsFurtherUse`

Renders a page (so the document holds decoded fonts and object caches), disposes the document twice, and asserts the
second `Dispose` does not throw and that `Render` (both overloads), `PageCount` and `GetPageInfo` throw
`ObjectDisposedException`; the caches are dropped by `Dispose` (see the design), and what is observable is that
releasing them leaves the contract intact.

#### CanvasNetPdf-PdfDocument-ObjectDisposedException: Every Other Public Member Throws After Dispose

**Tests**: `PdfDocument_PageCount_AfterDispose_ThrowsObjectDisposedException`,
`PdfDocument_GetPageInfo_AfterDispose_ThrowsObjectDisposedException`,
`PdfDocument_Render_AfterDispose_ThrowsObjectDisposedException`

Disposes an opened document, then calls `PageCount`, `GetPageInfo`, and `Render`. Asserts each
throws `ObjectDisposedException`.

#### CanvasNetPdf-PdfDocument-DeviceColorOperators: g/G/rg/RG Set the Fill/Stroke Color

**Tests**: `PdfDocument_Color_SetGrayFill_SetsExpectedRgbaColor`,
`PdfDocument_Color_SetGrayStroke_SetsExpectedRgbaColor`,
`PdfDocument_Color_SetRgbFill_SetsExpectedRgbaColor`,
`PdfDocument_Color_SetRgbStroke_SetsExpectedRgbaColor`

Renders a filled rectangle/stroked line after each of `g`/`G`/`rg`/`RG`, asserting the painted pixel matches the exact
expected RGBA value.

#### CanvasNetPdf-PdfDocument-DeviceColorCmykConversion: k/K Convert CMYK to RGB

**Tests**: `PdfDocument_Color_SetCmykFill_ConvertsToExpectedRgbaColor`,
`PdfDocument_Color_SetCmykStroke_ConvertsToExpectedRgbaColor`

Renders a filled rectangle/stroked line after `k`/`K`, asserting the painted pixel matches the exact expected RGBA
conversion (the `R = 255 * (1 - C) * (1 - K)` formula, hand-verified).

#### CanvasNetPdf-PdfDocument-DeviceColorComponentClamping: Out-Of-Range Components Are Clamped

**Test**: `PdfDocument_Color_ComponentValuesOutsideZeroToOne_AreClamped` (`[Theory]`)

Renders `rg` with several component values outside `[0, 1]`, asserting the painted color matches the clamped (not
rejected) result.

#### CanvasNetPdf-PdfDocument-DeviceColorOperandTolerance: A Malformed Color Operator Is Ignored

**Test**: `PdfDocument_Color_TooFewOrNonNumericOperands_AreIgnoredAndReported` (`[Theory]`: `g`/`G`/`rg`/`RG`/`k`/`K`
with too few operands, and with a name or string operand)

Sets a blue fill (or stroke) color, applies the malformed operator, then paints, asserting the paint is still blue (the
operator was ignored) and that `PdfDocument.ContentIssues` holds a PdfKit `OperandMismatch` issue; `Render` does not
throw. Surplus operands are not asserted (PdfKit applies, for example, `0.5 0.5 g`). The same test proves
*CanvasNetPdf-PdfDocument-ColorOperandCountTolerance* for too few operands to the color-space operators.

#### CanvasNetPdf-PdfDocument-ColorSpaceOperators: cs/CS Select the Color Space and Reset the Color

**Tests**: `PdfDocument_Color_SetColorSpaceFill_DeviceNames_ResetsColorToBlack` (`[Theory]`),
`PdfDocument_Color_SetColorSpaceStroke_DeviceNames_ResetsColorToBlack` (`[Theory]`)

Renders a red-filled (or red-stroked) path, then a `cs`/`CS` device-name switch (asserted, for all three device names,
to reset color to opaque black), then a second path - proving the reset. Named color spaces declared in
`/Resources/ColorSpace` are selected the same way by the tests of the individual color-space requirements below
(for example `/CS0 cs`).

#### CanvasNetPdf-PdfDocument-ColorComponentOperators: sc/SC/scn/SCN Set the Color From the Current Space

**Tests**: `PdfDocument_Color_SetColorFillUsingCurrentColorSpace_Sc_PaintsExpectedColor`,
`PdfDocument_Color_SetColorStrokeUsingCurrentColorSpace_SC_PaintsExpectedColor`,
`PdfDocument_Color_IndexedColorSpace_Scn_PaintsExpectedPaletteColor`

Sets color via `sc`/`SC` against the current (`DeviceRGB`) color space, asserting the expected painted color, and via
`scn` against an `/Indexed` space, asserting the palette entry the single operand selects. The system scenario that
renders `rg` over a real fixture is in `../canvas-net-pdf.md`.

#### CanvasNetPdf-PdfDocument-ColorOperandCountTolerance: Too Few Operands Leave the Color Unchanged

**Tests**: `PdfDocument_Color_TooFewOrNonNumericOperands_AreIgnoredAndReported` (`[Theory]`),
`PdfDocument_Tint_DeviceNOperandCountMismatch_IsTolerated`,
`PdfDocument_Tint_DeviceNOperandCountMismatch_PaintsInitialColor`

The shared `[Theory]` shows `cs`/`CS`/`sc`/`SC`/`scn`/`SCN` with no operands are ignored (the prior color paints) and
recorded as an operand mismatch. A `/DeviceN` space
with two colorants and a one-operand `sc` is rendered twice: once asserting only that `Render` completes, and once
asserting the painted pixel is the initial color (all tints 1.0, which the tint program maps to yellow), proving the
operator was ignored.

#### CanvasNetPdf-PdfDocument-ColorSpaceUndeclaredNameTolerated: An Undeclared Color-Space Name Is Tolerated

**Test**: `PdfDocument_Color_UndeclaredColorSpaceName_IsTolerated`

Selects `/Nope cs`, which no `/Resources/ColorSpace` entry declares, paints a rectangle, then paints a red rectangle
after `rg`; asserts `Render` completes and the red rectangle is painted.

#### CanvasNetPdf-PdfDocument-IccBasedColorSpace: /ICCBased Resolves via /N

**Tests**: `PdfDocument_Color_IccBasedN3_ResolvesAsDeviceRgb`,
`PdfDocument_ColorSpace_IccBased_N1AndN4_ResolveAsDeviceSpaces`

Declares `/CS0 [/ICCBased 5 0 R]` in `/Resources/ColorSpace`, where object `5` is a stream whose dictionary is
`<< /N 3 >>` (no `/Alternate`); selects it via `cs` and paints via `scn` with 3 operands, asserting the painted pixel
matches exactly what `DeviceRGB` would paint - proving `/N 3` resolves as `DeviceRGB` and the profile data is not
applied. `/N 1` and `/N 4` are checked against `DeviceGray` and `DeviceCMYK` the same way.

#### CanvasNetPdf-PdfDocument-IccBasedAlternate: /Alternate Is Used Only When Its Component Count Matches /N

**Tests**: `PdfDocument_Color_IccBasedWithAlternate_PrefersAlternateOverN`,
`PdfDocument_ColorSpace_IccBased_NMismatchesAlternate_PrefersN`,
`PdfDocument_ColorSpace_IccBased_LabAlternateWithN3_UsesLab`,
`PdfDocument_ColorSpace_IccBased_CalGrayAlternateWithN1_UsesCalGray`

`/N 3 /Alternate /DeviceRGB` (matching component count) paints red through the alternate; an alternate whose
component count differs from `/N` is ignored and `/N` wins; a Lab alternate with `/N 3` and a CalGray alternate with
`/N 1` resolve as Lab and CalGray (their colors differ from the device spaces').

#### CanvasNetPdf-PdfDocument-IccBasedUnusable: An /ICCBased Space With Neither a Usable /N nor /Alternate Is Unsupported

**Tests**: `PdfDocument_Color_IccBasedUnsupportedN_SkipsPaintAndNotesUnsupportedFeature`,
`PdfDocument_ColorSpace_IccBased_BogusN_SkipsPaintAndNotesUnsupportedFeature`,
`PdfDocument_ColorSpace_IccBased_FractionalN_NotedAsUnsupportedAndIntegralRealAccepted`

Declares object `5`'s dictionary as `<< /N 2 >>` (no `/Alternate`, and `2` maps to no device color space), a bogus
`/N`, and a fractional `/N` (an integral real such as `3.0` is still accepted); asserts the fill after `cs` is skipped
and an `Unsupported` note is recorded (with operands matching a device space, the paint falls back per
*CanvasNetPdf-PdfDocument-UnreadableColorSpaceFallback*).

#### CanvasNetPdf-PdfDocument-CalGrayColorSpace: CalGray Converts Through Its Gamma

**Tests**: `PdfDocument_ColorSpace_CalGray_EndpointsExactAndMidFollowsGamma`,
`PdfDocument_ColorSpace_CalGray_StrokeOperators_UseConversion`,
`PdfDocument_Load_CalibratedColorSpacesFixture_PaintsConvertedSwatches`

Black and white map exactly; the midtone follows the declared gamma; `CS`/`SC` use the same conversion as `cs`/`sc`.
The fixture `color-spaces-calibrated.pdf` paints a CalGray 0.5 (gamma 2.2) swatch as a neutral mid gray.

#### CanvasNetPdf-PdfDocument-CalRgbColorSpace: CalRGB Converts Through Its Calibration

**Tests**: `PdfDocument_Color_CalRgbColorSpace_AppliesCalibration` (`PdfDocumentTests.cs`),
`PdfDocument_ColorSpace_CalRgb_SrgbPrimaries_MatchDeviceRgb`,
`PdfDocument_ColorSpace_CalRgb_LinearGamma_AppliesSrgbTransferFunction`,
`PdfDocument_Load_CalibratedColorSpacesFixture_PaintsConvertedSwatches`

CalRGB with sRGB primaries is compared (within ±1) with `DeviceRGB`; linear gamma 0.5 yields 188. The fixture paints a
CalRGB `0 0 1` swatch as blue.

#### CanvasNetPdf-PdfDocument-LabColorSpace: Lab Converts to sRGB

**Tests**: `PdfDocument_ColorSpace_Lab_WhiteAndBlack_MapExactly`,
`PdfDocument_ColorSpace_Lab_ChromaticColor_MatchesReference`,
`PdfDocument_ColorSpace_Lab_OutOfRangeAB_ClampsToRange`,
`PdfDocument_Load_CalibratedColorSpacesFixture_PaintsConvertedSwatches`

Lab white and black are asserted exactly; chromatic Lab colors are compared (within ±2) with an independent reference
computed from published (Lindbloom) constants; an out-of-range a*/b* is clamped to `/Range`. The fixture paints Lab
`70 -50 60` as green-dominant.

#### CanvasNetPdf-PdfDocument-CalibratedColorSpaceInitialColor: Calibrated Spaces Start at Black

**Test**: `PdfDocument_ColorSpace_CalibratedSpaces_InitialColorIsBlack`

Selects each of CalGray, CalRGB and Lab via `cs` and paints without setting a color, asserting opaque black.

#### CanvasNetPdf-PdfDocument-CalibratedColorSpaceMalformed: A Malformed CalGray/CalRGB Dictionary Is Unreadable

**Test**: `PdfDocument_ColorSpace_MalformedCalibratedDictionary_FallsBackToDeviceSpaceAndNotesMalformedData`
(`[Theory]`)

Malformed dictionaries (missing `/WhitePoint`, bad `/Gamma`, `/Matrix`) make a `CalGray`/`CalRGB` paint fall back to
the device color of the same component count, with a malformed-data note.

#### CanvasNetPdf-PdfDocument-LabColorSpaceMalformed: A Malformed Lab Dictionary Paints Nothing

**Test**: `PdfDocument_ColorSpace_MalformedLabDictionary_SkipsPaintAndNotesMalformedData`

A malformed `Lab` dictionary makes the paint skipped, with a malformed-data note.

#### CanvasNetPdf-PdfDocument-CalibratedColorSpaceImages: Images in Calibrated Spaces Convert Like the Operators

**Tests**: `PdfDocument_ColorSpace_LabImage_DefaultDecode_MapsNormalizedSamples`,
`PdfDocument_ColorSpace_LabImage_ChromaticSample_MatchesReference`,
`PdfDocument_ColorSpace_CalGrayImage_ConvertsSamplesLikeOperator`,
`PdfDocument_ColorSpace_CalRgbImage_SrgbPrimaries_MatchesDeviceRgbEndpoints`

Raw image paths are checked against the operator path, including the 1-component lookup table and the CalRGB/Lab
previous-pixel memo.

#### CanvasNetPdf-PdfDocument-LabImageExplicitDecodeSkipped: A Lab Image With an Explicit /Decode Is Not Drawn

**Test**: `PdfDocument_ColorSpace_LabImage_ExplicitDecode_SkipsImageAndNotesUnsupportedFeature`

A Lab image with any explicit `/Decode` is skipped with an `Unsupported` note (feature `pdf-image-lab-decode`).

#### CanvasNetPdf-PdfDocument-CalibratedShadingColorSpace: Axial Shadings in Lab Interpolate in Natural Units

**Tests**: `PdfDocument_ColorSpace_AxialShadingInLab_InterpolatesNaturalUnits`,
`PdfDocument_ColorSpace_AxialShadingInLab_StaysNearDirectConversionOfInterpolatedComponents`

An axial shading in Lab is compared with the direct conversion of the interpolated components.

All calibrated-space tests are in `PdfDocumentColorSpaceTests.cs` except the CalRgb operator test
(`PdfDocumentTests.cs`) and the fixture test (`PdfFixtureTests.cs`, using `color-spaces-calibrated.pdf`). No timing
assertions are used.

#### CanvasNetPdf-PdfDocument-SeparationColorSpace: /Separation Evaluates Its Tint Transform

**Tests**: `PdfDocument_Tint_SeparationType2ToCmyk_MatchesDirectCmyk` (`[Theory]`),
`PdfDocument_Tint_SeparationStroke_MatchesDirectCmyk`,
`PdfDocument_Tint_SeparationType4ToRgb_EvaluatesProgram`,
`PdfDocument_Load_SeparationDeviceNFixture_PaintsTintsAndSkipsNone`

All tests but the fixture are in `PdfDocumentTintTests.cs`. Expected colors are obtained by painting the same color
through the alternate space directly (for example a Separation with a Type 2 tint to CMYK against `k`), or from the
spec formula of the tint program (a Type 4 program). The fixture `color-separation-devicen.pdf` is synthetic and paints
a Separation tint as red via CMYK. No timing assertions are used.

#### CanvasNetPdf-PdfDocument-DeviceNColorSpace: /DeviceN Evaluates Its Tint Transform

**Tests**: `PdfDocument_Tint_DeviceNType4_EvaluatesBothTints`,
`PdfDocument_Tint_DeviceNMultiInputSampled_InterpolatesMultilinearly` (`[Theory]`),
`PdfDocument_Tint_DeviceNTwelveColorants_ConvertsThroughTintTransform`,
`PdfDocument_Tint_DeviceNFiveColorants_ScTakesAllFiveOperands`,
`PdfDocument_Load_SeparationDeviceNFixture_PaintsTintsAndSkipsNone`

A two-colorant DeviceN with a Type 4 tint, a hand-built 2x2 two-input Type 0 grid interpolated multilinearly (within
±1), 12 colorants and 5 colorants (`sc` takes all five operands) are painted and compared with the program's output.

#### CanvasNetPdf-PdfDocument-SeparationDeviceNInitialColor: The Initial Color Is All Tints 1.0

**Test**: `PdfDocument_Tint_SetColorSpace_InitialTintIsOne`

Selects a Separation via `cs` and paints without operands, asserting the color of tint 1.0.

#### CanvasNetPdf-PdfDocument-SeparationNonePaintsNothing: /None Colorants Paint Nothing

**Tests**: `PdfDocument_Tint_SeparationNone_LeavesBackgroundUntouched`,
`PdfDocument_Tint_DeviceNAllNone_LeavesBackgroundUntouched`,
`PdfDocument_Load_SeparationDeviceNFixture_PaintsTintsAndSkipsNone`

A `/None` Separation and an all-`/None` DeviceN are asserted to leave the background pixel untouched.

#### CanvasNetPdf-PdfDocument-SeparationAllTintTransform: /All Is Evaluated Through Its Tint Transform

**Test**: `PdfDocument_Tint_SeparationAll_UsesTintTransform`

A Separation `/All` paints the tint-transform color.

#### CanvasNetPdf-PdfDocument-SeparationDeviceNUnsupportedAlternate: An Unsupported Alternate Paints Nothing

**Test**: `PdfDocument_Tint_UnsupportedAlternate_SkipsPaintAndNotesUnsupportedFeature`

A Pattern/Indexed alternate skips the paint with an `Unsupported` note.

#### CanvasNetPdf-PdfDocument-SeparationDeviceNMalformed: A Mismatched Transform Paints Nothing

**Test**: `PdfDocument_Tint_TransformOutputMismatch_SkipsPaintAndNotesMalformedData`

A tint transform whose output count differs from the alternate's component count skips the paint with a
malformed-data note.

#### CanvasNetPdf-PdfDocument-DeviceNTooManyColorants: Too Many Colorants Paints Nothing

**Test**: `PdfDocument_Tint_DeviceNTooManyColorants_SkipsPaintAndNotesMalformedData`

A DeviceN with 40 colorants skips the paint with a malformed-data note.

#### CanvasNetPdf-PdfDocument-SeparationDeviceNImages: Images in Separation/DeviceN Spaces Convert Through the Transform

**Tests**: `PdfDocument_Tint_SeparationImage_MatchesDirectCmyk`,
`PdfDocument_Tint_DeviceNImage_EvaluatesTransform`

A Separation image is compared with the same color through CMYK; a DeviceN image is compared with the program's output.

#### CanvasNetPdf-PdfDocument-SeparationShadingColorSpace: Axial Shadings in a Separation Space Convert Through the Transform

**Test**: `PdfDocument_Tint_AxialShadingInSeparation_MatchesDirectCmyk`

An axial shading in a Separation space is compared with the same shading in the alternate CMYK space.

#### CanvasNetPdf-PdfDocument-TintImageWorkBound: A Costly DeviceN Image Is Skipped

**Test**: `PdfDocument_Tint_NoisyDeviceNImage_ExceedsBudget_ThrowsUnsupportedImageFeatureException`

The test drives `TintImageConverter` directly with a Type 4 tint function. It grants exactly ten evaluations' worth of
cost and feeds distinct noisy pixels: the converter must throw feature `pdf-image-tint-budget` with `EvaluationCount`
equal to 10 (a deterministic work count, not timing); through `Render` that exception skips the one image and notes
it. The work budget itself, the memoization cache of tint results (65536 entries, output identical to uncached
evaluation) and the byte-aligned sample read of sampled functions are design properties (see the design document); their
regression tests (`PdfDocument_Tint_DeviceNImageCache_MatchesUncachedConversion`,
`PdfDocument_Tint_DeviceNImageCache_IsBounded`, `PdfDocument_Tint_SampledFunctionReadSample_FastPathMatchesBitwise`)
are not requirement evidence. No timing assertions are used.

#### CanvasNetPdf-PdfDocument-FunctionType4AndMultiInput: PostScript and Multi-Input Functions Evaluate

 PostScript and Multi-Input Functions Evaluate

**Tests**: `PdfDocument_Functions_Type4_Operator_ProducesSpecResult` (`[Theory]`),
`PdfDocument_Functions_Type4_StackOperators_ProduceSpecStack` (`[Theory]`),
`PdfDocument_Functions_Type4_OutputBeyondRange_IsClamped`,
`PdfDocument_Functions_Type4_NonFiniteArithmeticResult_ThrowsInvalidDataException`,
`PdfDocument_Functions_Type4_LargeFiniteResult_StillEvaluates`,
`PdfDocument_Functions_Type4_MalformedProgram_ThrowsInvalidDataException` (`[Theory]`),
`PdfDocument_Functions_Type4_ResourceCaps_ThrowInvalidDataException`,
`PdfDocument_Functions_Type4_NotAStream_ThrowsInvalidDataException`,
`PdfDocument_Tint_AxialShadingWithType4Function_EvaluatesProgram`,
`PdfDocument_Tint_DeviceNMultiInputSampled_InterpolatesMultilinearly`,
`PdfDocument_Tint_DeviceNMultiInputSampledFractionalSize_ThrowsInvalidDataException`

Resolves hand-built Type 4 streams through `ResolveFunctionGeneric` and evaluates operator
programs (`idiv`/`mod` with negatives, `atan` quadrants, round-half-up, `cvi`, `roll`/`copy`/`index`,
`if`/`ifelse`, boolean and bit operators), comparing against values derived from the specification.
Malformed programs (underflow, division by zero, domain error, unknown token, missing or extra
brace, a block without `if`/`ifelse`) and programs exceeding the stack, nesting or instruction/
execution caps throw `InvalidDataException`. A multi-input sampled function whose `/Size` holds a
fractional entry (`1.5 2`) is rejected with `InvalidDataException` rather than truncated to `1 2`.
No timing assertions are used.

#### CanvasNetPdf-PdfDocument-IndexedColorSpace: /Indexed Resolves as a Palette Lookup

**Tests**: `PdfDocument_Images_DoOperator_IndexedColorSpace_PlacesExpectedPaletteColors`,
`PdfDocument_Color_IndexedColorSpace_Scn_PaintsExpectedPaletteColor`

Places a 2x2 image XObject whose `/ColorSpace` is `[/Indexed /DeviceRGB 2 <...>]` (a 3-entry
red/green/blue palette) with `/BitsPerComponent 8` raw index samples (`0, 1, 2, 2`) via `Do`,
asserting the four composited device pixels match the corresponding palette RGB entries - proving
an image sample is interpreted as a raw, un-normalized palette index (not a `[0, 1]`-divided
component like every other supported `/ColorSpace`). Declares `/CS0 [/Indexed /DeviceRGB 1 <...>]`
(a 2-entry red/green palette) in `/Resources/ColorSpace`, selects it via `cs`, and paints a filled
rectangle via `scn 1` (1 numeric operand, the index), asserting the painted color is the green
palette entry - proving the same `/Indexed` resolution is shared identically between the image
XObject and `cs`/`scn` paths.

#### CanvasNetPdf-PdfDocument-IndexedOutOfRangeIndexClamped: An Out-Of-Range Index Selects the Highest Entry

**Test**: `PdfDocument_Color_IndexedColorSpace_OutOfRangeIndex_ClampsToHighestPaletteEntry`

Repeats the 2-entry palette with `scn 5` (an index past `Hival = 1`), asserting the painted color is still the green
(highest valid, `Hival`) palette entry rather than throwing.

#### CanvasNetPdf-PdfDocument-IndexedColorSpaceUnreadable: An Unsupported Base Paints Nothing

**Test**: `PdfDocument_Color_IndexedColorSpace_UnsupportedBase_SkipsPaintAndNotesUnsupportedFeature`

Declares `/CS0 [/Indexed [/Bogus /Spot] 1 <...>]` (an unsupported base color space); asserts the paint that needs it
is skipped with an `Unsupported` note, from the base color space's own resolution before `/Hival`/the lookup table are
ever consulted.

#### CanvasNetPdf-PdfDocument-IndexedHivalFractional: A Fractional Hival Paints Nothing

**Test**: `PdfDocument_ColorSpace_Indexed_FractionalHival_SkipsPaintAndNotesMalformedData`

A fractional `/Hival` skips the paint with a malformed-data note.

#### CanvasNetPdf-PdfDocument-IndexedHivalTooLarge: A Hival Above 255 Paints Nothing

**Test**: `PdfDocument_Color_IndexedColorSpace_HivalExceeds255_SkipsPaintAndNotesMalformedData`

A `/Hival` above 255 skips the paint with a malformed-data note.

#### CanvasNetPdf-PdfDocument-IndexedBaseColorSpaceConversion: Palette Entries Convert Through Calibrated and Tint Bases

**Tests**: `PdfDocument_ColorSpace_IndexedOverLab_Scn_NormalizesPaletteBytes`,
`PdfDocument_ColorSpace_IndexedOverCalRgb_Image_ConvertsPalette`,
`PdfDocument_Tint_IndexedOverSeparation_MatchesDirectCmyk`,
`PdfDocument_Tint_IndexedOverDeviceN_EvaluatesTransform`

Palettes over Lab (through `scn`), CalRGB (through an image), Separation and DeviceN are compared with the same color
painted through the base space directly.

#### CanvasNetPdf-PdfDocument-IndexedMeshShadingPalette: A Function-Less Indexed Mesh Paints the Palette Entry

**Test**: `PdfDocument_MeshShading_IndexedColorSpaceWithoutFunction_PaintsPaletteEntry`

A type 4 mesh in `[/Indexed /DeviceRGB 1 <000000FFFFFF>]` with every vertex at index 1 paints white inside the
triangle.

#### CanvasNetPdf-PdfDocument-IndexedShadingWithFunctionSkipped: An Indexed Shading With a Function Is Skipped

**Tests**: `PdfDocument_Tint_AxialShadingInIndexed_SkipsShadingAndNotesUnsupportedFeature`,
`PdfDocument_MeshShading_IndexedColorSpaceWithFunction_SkipsShadingAndNotesUnsupportedFeature`

An axial shading and a mesh shading in an Indexed space with a `/Function` are skipped with an `Unsupported` note
(`pdf-shading-colorspace-Indexed` for the mesh).

#### CanvasNetPdf-PdfDocument-FilterPipeline: Every Stream Is Decoded Through Its Filter Chain

**Tests**: `PdfDocument_Images_FlateDecodePngPredictor_DecodesExpectedPixels`,
`PdfDocument_Images_LzwDecodePngPredictor_DecodesExpectedPixels`

Places image XObjects whose data goes through a `FlateDecode` and an `LZWDecode` filter chain and asserts the decoded
pixels; the same pipeline decodes page contents (see the filter scenarios below and `../canvas-net-pdf.md`). The image
codecs (`DCTDecode`, `JPXDecode`, `CCITTFaxDecode`) are left to the pixel decoders, verified under their own
requirements.

#### CanvasNetPdf-PdfDocument-FilterPredictors: PNG Predictors Are Reversed

**Tests**: `PdfDocument_Images_FlateDecodePngPredictor_DecodesExpectedPixels`,
`PdfDocument_Images_FlateDecodePngFixedPredictor_DecodesExpectedPixels`,
`PdfDocument_Images_FlateDecodePngFixedPredictor_RowTagOverridesDeclaredPredictor`,
`PdfDocument_Images_FlateDecodePngFixedPredictor_SubByteMultiComponent_RoundsBytesPerPixelUp`,
`PdfDocument_Images_FlateDecodePngFixedPredictor_OneBitGray_DecodesExpectedPixels`,
`PdfDocument_Images_FlateDecodePngFixedPredictor_SixteenBitGray_DecodesExpectedPixels`,
`PdfDocument_Images_LzwDecodePngPredictor_DecodesExpectedPixels`

Builds a small (2x2 pixel), hand-computed `FlateDecode` stream with a PNG predictor (mixed
`None`/`Up` filter-type rows) as an image XObject, rendering it via `Do` and asserting every decoded pixel matches
the value independently hand-derived from the PNG specification's own defilter formulas (not
merely re-deriving the implementation's own output). The fixed-predictor cases prove that every
PNG predictor value `10`-`15` prefixes each row with a filter-type tag byte (ISO 32000-1
§7.4.4.4): a `/Predictor 12` (`Up`) stream decodes with tagged rows, a `/Predictor 10` stream
whose five rows carry the `None`/`Sub`/`Up`/`Average`/`Paeth` tags (hand-encoded in the test)
decodes to the raw pixels - the tag byte, not the declared value, selects each row's filter. Three further
cases prove the bytes-per-pixel step is rounded up from the bits per pixel (never down) for images below or above
8 bits per component: a 2x1 4-bit `DeviceRGB` image (12 bits per pixel, so a two-byte step) tagged `Sub` decodes to a
red and a green pixel (a floor-division one-byte step decodes it wrongly), a 2x1 1-bit gray image decodes to white and
black pixels, and a 2x1 16-bit gray image tagged `Sub` (a two-byte step) decodes to white and black pixels.
Repeats the PNG-predictor case with the raw
bytes compressed via `LZWDecode` instead of `FlateDecode` (using a test-only classic-LZW encoder,
never shipped in `src/`), proving predictor reversal is gated on filter name (`FlateDecode` or
`LZWDecode`) rather than merely on `/DecodeParms` presence.

#### CanvasNetPdf-PdfDocument-FilterPredictorTiff: The TIFF Predictor Is Reversed

**Test**: `PdfDocument_Images_FlateDecodeTiffPredictor_DecodesExpectedPixels`

Builds a small (2x2 pixel), hand-computed `FlateDecode` stream with a TIFF predictor (per-row horizontal-difference
encoding) as an image XObject, rendering it via `Do` and asserting every decoded pixel matches the independently
derived value.

#### CanvasNetPdf-PdfDocument-FilterPredictorMalformed: A Data Length Inconsistent With the Row Stride Skips the Image

**Tests**:
`PdfDocument_Images_FlateDecodePngFixedPredictor_LengthNotMultipleOfRowStride_SkipsImageAndNotesMalformedData`,
`PdfDocument_Images_FlateDecodeTiffPredictor_LengthNotMultipleOfRowStride_SkipsImageAndNotesMalformedData`

A tagged PNG stream and a TIFF stream whose decoded length is not a multiple of the row stride each leave the image's
area unpainted, with a `pdf-image-malformed` warning, while the content around the image is painted; `Render` does not
throw.

#### CanvasNetPdf-PdfDocument-FilterPredictorColumnsOverflow: Columns That Overflow the Row Stride Skip the Image

**Test**: `PdfDocument_Images_FlateDecodeTiffPredictor_ColumnsOverflowsRowStride_SkipsImageAndNotesMalformedData`

A TIFF predictor whose columns overflow the row stride leaves the image unpainted, with a `pdf-image-malformed`
warning.

#### CanvasNetPdf-PdfDocument-FilterPredictorZeroParameters: A Zero Colors or Columns Count Skips the Image

**Tests**: `PdfDocument_Images_FlateDecodeTiffPredictor_ZeroColors_SkipsImageAndNotesMalformedData`,
`PdfDocument_Images_FlateDecodeTiffPredictor_ZeroColumns_SkipsImageAndNotesMalformedData`

A TIFF predictor with zero `/Colors` or zero `/Columns` leaves the image unpainted, with a `pdf-image-malformed`
warning.

#### CanvasNetPdf-PdfDocument-FilterPredictorOversizedParameters: Oversized Colors and Columns Skip the Image

**Test**: `PdfDocument_Images_FlateDecodePngPredictor_HugeColorsAndColumns_SkipsImageAndNotesMalformedData`

A `/DecodeParms` declaring `/Colors` and `/Columns` of `2147483647` (whose bits-per-pixel x columns product overflows
even 64-bit arithmetic) leaves the image unpainted, with a `pdf-image-malformed` warning.

#### CanvasNetPdf-PdfDocument-UnsupportedFilterSkipped: An Image With a Filter No Decoder Supports Is Skipped

**Test**: `PdfDocument_Images_UnsupportedFilter_SkipsImageAndNotesUnsupportedFeature`

Renders an image XObject declaring an unsupported filter (an unknown `/FooDecode`; `/JBIG2Decode`, `/LZWDecode`,
`/CCITTFaxDecode` and `/JPXDecode` are all implemented) beside a painted square and asserts that
`Render` does not throw, the image's area is unpainted, the square is painted, and one `Unsupported` note was recorded.

#### CanvasNetPdf-PdfDocument-LzwDecodeFilter: LZWDecode Decodes the PDF-Variant Algorithm

**Tests**: `PdfDocument_Filters_LzwDecode_SpecExampleTable7_DecodesExpectedBytes`,
`PdfDocument_Filters_LzwDecode_ClearCodeMidStream_IsTolerated`,
`PdfDocument_Images_DoOperator_DeviceGrayLzwDecode_PlacesExpectedPixels`

Every unit test renders a `width`x1 `DeviceGray` image XObject scaled to exactly fill a `width`x1 device surface (a 1:1
nearest-neighbor byte-to-pixel mapping), so each decoded byte is directly inspectable as one device pixel. Decodes the
ISO 32000-1/2 section 7.4.4.2 `Table 7`/`EXAMPLE 2` worked vector (`80 0B 60 50 22 0C 0C 85 01`), asserting the exact
expected `"-----A---B"` bytes. Proves a mid-stream Clear code actually reinitializes the dictionary: a hand-packed
vector (`CLEAR, 'A', 'A', 'A', CLEAR, 'B', 260`) asserts `InvalidDataException`, since code `260` (which would still
mean `"AA"` if the table were *not* reset) is not yet present in a properly reset table. Places a plain (unpredicted)
`LZWDecode` `DeviceGray` image via `Do`, asserting the composited pixels. The system scenario that decodes a real page
`/Contents` stream is in `../canvas-net-pdf.md`.

#### CanvasNetPdf-PdfDocument-LzwEarlyChange: /EarlyChange Selects When the Code Width Grows

**Tests**: `PdfDocument_Filters_LzwDecode_EarlyChangeDefault_GrowsCodeWidthOneCodeEarly`,
`PdfDocument_Filters_LzwDecode_EarlyChangeZero_GrowsCodeWidthOneCodeLater`

Decodes a synthetic (not spec-provided), deterministically generated 320-byte vector - long enough for the dictionary
to cross dynamic code 511, the 9-to-10-bit code-width growth boundary - encoded once with the default (`EarlyChange`
absent, meaning `1`) timing and once with `/EarlyChange 0`, asserting each round-trips correctly with its matching
timing and that decoding the same bytes with the opposite timing throws `InvalidDataException` (proving the two timings
are genuinely different, not merely two names for the same behavior).

#### CanvasNetPdf-PdfDocument-LzwMissingEodTolerated: A Missing LZW EOD Is Decoded as Far as It Goes

**Test**: `PdfDocument_Filters_LzwDecode_MissingEodCode_IsTolerated`

Asserts a bit stream truncated before an EOD code is decoded as far as it goes without throwing.

#### CanvasNetPdf-PdfDocument-LzwInvalidCodeSkipped: An Invalid LZW Code Skips the Image

**Test**: `PdfDocument_Filters_LzwDecode_InvalidCode_SkipsImageAndNotesMalformedData`

An invalid/out-of-range code in an image leaves the image unpainted with a `pdf-image-malformed` warning.

#### CanvasNetPdf-PdfDocument-AsciiDecodeFilters: ASCII85Decode Decodes Per Spec

**Tests**: `PdfDocument_Filters_Ascii85Decode_ZeroGroup_DecodesToFourZeroBytes`,
`PdfDocument_Filters_Ascii85Decode_FullGroup_DecodesExpectedBytes`,
`PdfDocument_Filters_Ascii85Decode_PartialFinalGroup_AppliesPaddingRule`,
`PdfDocument_Filters_Ascii85Decode_WhitespaceIgnored_DecodesExpectedBytes`

Using the same `width`x1 `DeviceGray`-image inspection technique as the LZWDecode tests above, decodes the `z`
all-zero-group shorthand; a full 5-character group and the self-derived (per the spec's own section 7.4.3 formula, since
the ISO 32000-1 text has no isolated numbered ASCII85 example) `00 01 02 03` → `!!*-'` vector; the final-partial-group
padding rule via the self-derived 2-byte (`4D 61` → `9jn`) and 3-byte (`4D 61 6E` → `9jqo`) vectors; and that
interspersed PDF white-space characters are ignored. The system scenarios that decode a real page `/Contents` stream
with each filter are in `../canvas-net-pdf.md`.

#### CanvasNetPdf-PdfDocument-Ascii85Malformed: Malformed ASCII85 Data Skips the Image

**Tests**: `PdfDocument_Filters_Ascii85Decode_ZInMiddleOfGroup_SkipsImageAndNotesMalformedData`,
`PdfDocument_Filters_Ascii85Decode_ValueExceedsRange_SkipsImageAndNotesMalformedData`

An image whose data has a `z` occurring mid-group, or a 5-character group whose base-85 value exceeds `2^32 - 1`
(`uuuuu`, all-`u` digits), is skipped with a `pdf-image-malformed` warning.

#### CanvasNetPdf-PdfDocument-Ascii85MissingEodTolerated: A Missing ASCII85 EOD Marker Ends the Stream

**Test**: `PdfDocument_Filters_Ascii85Decode_MissingEodMarker_IsTolerated`

A missing `~>` EOD marker is tolerated (the end of the data ends the stream).

#### CanvasNetPdf-PdfDocument-AsciiHexDecodeFilter: ASCIIHexDecode Decodes Hex-Digit Pairs

**Tests**: `PdfDocument_Filters_AsciiHexDecode_HexDigitPairs_DecodesExpectedBytes`,
`PdfDocument_Filters_AsciiHexDecode_OddTrailingDigit_PadsWithZeroNibble`,
`PdfDocument_Filters_AsciiHexDecode_WhitespaceIgnored_DecodesExpectedBytes`

Same inspection technique: decodes digit pairs, an odd trailing digit (implicitly padded with a zero nibble), and
interspersed whitespace.

#### CanvasNetPdf-PdfDocument-AsciiHexMalformed: An Invalid ASCIIHex Character Skips the Image

**Test**: `PdfDocument_Filters_AsciiHexDecode_InvalidCharacter_SkipsImageAndNotesMalformedData`

An image with an invalid character is skipped with a `pdf-image-malformed` warning.

#### CanvasNetPdf-PdfDocument-AsciiHexMissingEodTolerated: A Missing ASCIIHex EOD Marker Ends the Stream

**Test**: `PdfDocument_Filters_AsciiHexDecode_MissingEodMarker_IsTolerated`

A missing `>` marker is tolerated (the end of the data ends the stream).

#### CanvasNetPdf-PdfDocument-RunLengthDecodeFilter: RunLengthDecode Implements the PackBits Scheme

**Tests**: `PdfDocument_Filters_RunLengthDecode_LiteralRun_CopiesBytesVerbatim`,
`PdfDocument_Filters_RunLengthDecode_RepeatRun_RepeatsSingleByte`,
`PdfDocument_Filters_RunLengthDecode_EodMarker_StopsDecoding`

Using the same `width`x1 `DeviceGray`-image inspection technique, decodes a literal run (length
byte 0-127 copies the following `length + 1` bytes verbatim) and a repeat run (length byte
129-255 repeats the following single byte `257 - length` times), and asserts the `128` EOD length
byte stops decoding and ignores any trailing bytes after it. The system scenario that decodes a
real page `/Contents` stream is in `../canvas-net-pdf.md`.

#### CanvasNetPdf-PdfDocument-RunLengthTruncatedTolerated: A Truncated RunLength Run Is Decoded as Far as It Goes

**Test**: `PdfDocument_Filters_RunLengthDecode_TruncatedRun_IsTolerated`

Asserts a literal run that declares more bytes than remain (truncated, no EOD reached) is decoded as far as it goes
without throwing.

#### CanvasNetPdf-PdfDocument-RunLengthDecodeOutputCap: Oversized Expansion Fails Closed Before Full Decode

**Test**: `PdfDocument_Filters_RunLengthDecode_OutputExceedsMaxSize_ThrowsInvalidDataException`

Builds a RunLengthDecode-filtered stream of crafted repeat runs whose fully-expanded output would
exceed the fixed maximum decoded-output size, asserting `InvalidDataException` is thrown -
proving the output-size budget is checked before appending each run (not only after the entire
stream has already been expanded into memory), closing the decompression-bomb-style resource-exhaustion
attack surface a 64x-amplifying filter like RunLengthDecode would otherwise expose.

#### CanvasNetPdf-PdfDocument-CcittFaxDecodeFilter: CCITTFaxDecode Implements T.6 Group 4 MMR

**Tests**: `PdfDocument_Images_DoOperator_CcittFaxGroup4_PlacesExpectedPixels`,
`PdfDocument_Images_DoOperator_CcittFaxNonByteAlignedColumns_DecodesExpectedRowPadding`,
`PdfDocument_Images_DoOperator_CcittFaxPassModeElement_PlacesExpectedPixels`,
`PdfDocument_Filters_CcittFaxRunLengthTables_RoundTripEveryCode`,
`PdfDocument_Filters_CcittFaxModeCodeTable_RoundTripEveryCode`,
`PdfDocument_Images_CcittFaxPatterns_PlacesExpectedPixels`, `PdfDocument_Images_CcittFaxWideRuns_PlacesExpectedPixels`,
`PdfDocument_Images_CcittFaxGroup4HandDecoded_EndOfLineFlagIgnored_PlacesFourWhiteThenFourBlack`

Uses a small test-only Group 4 (T.6) MMR encoder (parameterized over an arbitrary `bool[,]` pixel
grid, mirroring the existing test-only classic-LZW encoder's precedent) to produce trustworthy
encoded bytes, cross-checked against a hand-derived, bit-level-documented literal encoding of a
known small pattern (see the code comment at the literal byte array's declaration for the full
worked-through reasoning) so that the round-trip tests cannot merely be checking an encoder bug
against a matching decoder bug. `PdfDocument_Images_DoOperator_CcittFaxGroup4_PlacesExpectedPixels`
places a Group-4-encoded image XObject via `cm`/`Do` and asserts the full-page-rendered device
pixels match the known source black/white pattern at specific `(x, y)` coordinates.
`..._CcittFaxNonByteAlignedColumns_DecodesExpectedRowPadding` uses `/Columns` values (`10`, `20`)
that do not divide evenly into whole bytes, asserting every decoded row is still exactly
`(Columns + 7) / 8` packed bytes and that the unused trailing padding bits of the final byte do
not leak into the next row's pixels. `PdfDocument_Filters_CcittFaxRunLengthTables_RoundTripEveryCode`
is an internals-only table self-consistency test (enabled by `InternalsVisibleTo`): for every
(run length, code bits, code length) entry in both the White and Black Modified Huffman
run-length code tables, it writes the code's bits through `CcittBitReader` and asserts
`ReadVariableLengthCode` recovers the exact same run length, proving the prefix-free code tables
are internally consistent (no entry is a prefix of, or shares a prefix with a different length
than, another) independently of whether any single encoded test image happens to exercise that
particular code. `PdfDocument_Filters_CcittFaxModeCodeTable_RoundTripEveryCode` mirrors that same
internals-only table self-consistency pattern for `ModeCodeTable` (also made `internal` for this
purpose): for all nine `(mode code bits, code length)` entries (Pass, Horizontal, V0, VR1-3,
VL1-3), it writes the code's bits through `CcittBitReader` and asserts `ReadMode` recovers the
exact same mode, closing the gap that `VR1`, `VR3`, `VL2`, and `VL3` were otherwise never
exercised by any rendered test image.
`PdfDocument_Images_DoOperator_CcittFaxPassModeElement_PlacesExpectedPixels` uses a dedicated,
hand-derived literal encoded byte array (independently re-verified via a from-scratch Python
re-implementation of `ReadMode`/`FindB1B2`/`Decode2DLine`, stepped through to confirm it
actually decodes a `Pass` mode element) for an 8x2 pattern whose second row has no changing
element of its own, forcing the decoder down the `Pass` branch, and asserts the rendered pixels
match the known pattern.

#### CanvasNetPdf-PdfDocument-CcittFaxGroup3: CCITTFaxDecode Implements T.4 Group 3

**Tests**: `PdfDocument_Images_CcittFaxLayoutMatrix_PlacesExpectedPixels`,
`PdfDocument_Images_CcittFaxPatterns_PlacesExpectedPixels`, `PdfDocument_Images_CcittFaxWideRuns_PlacesExpectedPixels`,
`PdfDocument_Images_CcittFaxHandWrittenGroup3_PlacesExpectedPixels`,
`PdfDocument_Images_CcittFaxRowsAbsent_InfersRowsFromData`, `PdfDocument_Images_CcittFaxRowsDeclared_IgnoresLaterRows`,
`PdfDocument_Images_CcittFaxFillBitsBeforeExtendedMakeup_AreNotAnEol`,
`PdfDocument_Images_CcittFaxMixedWithoutEol_ReadsTagBits`,
`PdfDocument_Images_CcittFaxEndOfBlock_DecidesWhetherMarkerEndsData`,
`PdfDocument_Images_CcittFaxGroup4EndOfBlock_DecidesWhetherEofbEndsData`,
`PdfDocument_Images_CcittFaxSixEolsWithTwoDimensionalTags_AreNotAnRtc`

The test project holds a test-only CCITT encoder (`CcittTestEncoder`: T.4 one-dimensional and two-dimensional rows, `/K`
of any sign, optional `EOL` with fill bits and tag bit, byte alignment, `RTC`/`EOFB`, and per-row replacement by raw
bits to damage a row), written separately from the decoder's line coding (only the run-length code tables are shared;
they have their own every-code round-trip tests). Known black-and-white images (text-like runs with rows that nearly
repeat the row above, all white, all black, alternating pixels, 70 pixel stripes that need make-up codes, a 2600 pixel
wide image with runs up to 2600 that need extended make-up codes) are encoded, placed 1:1 by a page the size of the
image and compared pixel by pixel. The layout matrix covers `/K` of -1, 0, 1 and 4 against `/EndOfLine` true and false
(for `/K 0`, with data that really has `EOL` codes or not, so the parameter is also tested against the opposite data),
`/EncodedByteAlign`, `/EndOfBlock`, and `/Rows` given or absent, on an image 37 pixels wide. Hand-written vectors
derived bit by bit from the recommendation (two one-dimensional rows with `EOL`, the same two rows as mixed coding with
tag bits and `V0` codes, and an all-white row of the default 1728 columns) cross-check the encoder and the decoder
against each other's mistakes. The absent-`/Rows` tests declare a height larger or smaller than the rows of the data,
with and without an end-of-block marker. The fill-bit test encodes byte-aligned one-dimensional rows without `EOL` codes
whose rows start with an extended make-up code, so that the fill bits and the first seven zero bits of the code look
like an `EOL` and the decoder must fall back to the aligned reading; the mixed-without-`EOL` test does the same with tag
bits.

`PdfDocument_Images_CcittFaxEndOfBlock_DecidesWhetherMarkerEndsData` encodes three rows and an `RTC` followed by two
more rows (Group 3, `/Rows` absent): with `/EndOfBlock true` three rows are decoded, with `false` the `RTC` is not a
terminator and all five are. `PdfDocument_Images_CcittFaxGroup4EndOfBlock_DecidesWhetherEofbEndsData` shows an `EOFB`
ending the data with `/EndOfBlock true` and, with `false`, being unreadable row data (the image is skipped).
`PdfDocument_Images_CcittFaxSixEolsWithTwoDimensionalTags_AreNotAnRtc` writes six `EOL` codes with tag bits of `0` by
hand, followed by a row, and asserts that the row is decoded (six `EOL`
codes are an `RTC` only with tag bits of `1`).

#### CanvasNetPdf-PdfDocument-CcittFaxDamagedRows: Damaged Rows Are Repaired Within the Limit

**Tests**: `PdfDocument_Images_CcittFaxDamagedRowsWithinLimit_AreRepairedAndNoted`,
`PdfDocument_Images_CcittFaxWrongLengthRowWithEol_IsRepairedAndNoted`,
`PdfDocument_Images_CcittFaxShortRow_IsRepairedAtNextEol`,
`PdfDocument_Images_CcittFaxDamagedRowWithoutEndOfLine_SkipsImage`,
`PdfDocument_Images_CcittFaxDamagedRowsBeyondLimit_SkipsImage`

Rows of encoded images are replaced by raw bits (a code no table accepts, a row longer than the line, a row shorter than
the line) in one-dimensional and mixed data with `EOL` codes and `/EndOfLine true`, and the expected pixels repeat the
row above (all white for the first row), so that the rows after them, coded against the repaired row, also prove the
reference line is kept. Each repaired image is painted and records exactly one `pdf-image-ccitt-damaged-rows-repaired`
warning note. More damaged rows than `/DamagedRowsBeforeError`, a limit of 0, and any damaged row without
`/EndOfLine true` (data without `EOL` codes, including a complete row that is too long; data with `EOL` codes under
`/EndOfLine false`; Group 4) leave the image unpainted with a `pdf-image-malformed` note, because a row is repaired only
by resynchronizing at the next `EOL`.

#### CanvasNetPdf-PdfDocument-CcittFaxMalformedData: Truncated or Garbage Data Skips the Image

**Tests**: `PdfDocument_Images_CcittFaxTruncatedData_SkipsImage`, `PdfDocument_Images_CcittFaxGarbage_SkipsImage`

Valid data cut at several points (inside the rows, inside a row, completely empty) and data that is not CCITT data (all
zero bits and pseudo-random bytes from a fixed seed) leave the image unpainted with a `pdf-image-malformed` note.

#### CanvasNetPdf-PdfDocument-CcittFaxBlackIs1: /BlackIs1 Selects the Pixel Polarity

**Tests**: `PdfDocument_Images_DoOperator_CcittFaxBlackIs1Default_MapsZeroBitToBlack`,
`PdfDocument_Images_DoOperator_CcittFaxBlackIs1True_InvertsPolarity`,
`PdfDocument_Images_CcittFaxGroup3Output_AppliesPolarityDecodeAndStencil`

The default (`/BlackIs1` absent or `false`) and explicit `/BlackIs1 true` cases each produce the opposite pixel
polarity for the identical encoded bit stream, proving `/BlackIs1` is honored rather than ignored; the Group 3 test
asserts the same for `/K` of 0, 1 and 4, that `/Decode [1 0]` inverts them, and that `/ImageMask` paints the fill color.

#### CanvasNetPdf-PdfDocument-CcittFaxEncodedByteAlign: /EncodedByteAlign Skips the Row Padding Bits

**Tests**: `PdfDocument_Images_DoOperator_CcittFaxEncodedByteAlignTrue_SkipsRowPaddingBits`,
`PdfDocument_Images_CcittFaxLayoutMatrix_PlacesExpectedPixels`,
`PdfDocument_Images_CcittFaxFillBitsBeforeExtendedMakeup_AreNotAnEol`,
`PdfDocument_Images_CcittFaxMixedWithoutEol_ReadsTagBits`

Reuses the pass-mode pattern's bit encoding but inserts deliberately non-zero garbage padding bits between row 0 and
row 1 and sets `/EncodedByteAlign true`, asserting the decoder still recovers the exact same expected pixels - proving
the row alignment is actually applied to skip the garbage bits before each row, rather than the implementation
coincidentally tolerating zero padding only. The layout matrix covers the alignment for every coding (Group 3 fill bits
before each `EOL` so that it ends on a byte boundary, or before each row without `EOL` codes).

#### CanvasNetPdf-PdfDocument-CcittFaxCombinedFilterMalformed: CCITTFaxDecode Combined With Another Filter Skips the Image

**Test**: `PdfDocument_Images_CcittFaxCombinedWithAnotherFilter_SkipsImageAndNotesMalformedData`

Asserts a `/Filter` array naming `CCITTFaxDecode` alongside another filter skips the image with a malformed-data note,
mirroring the equivalent `DCTDecode`-combined-with-another-filter check.

#### CanvasNetPdf-PdfDocument-CcittFaxMultiComponentColorSpace: A Multi-Component Color Space Skips the Image

**Test**: `PdfDocument_Images_CcittFaxMultiComponentColorSpace_SkipsImageAndNotesUnsupportedFeature`

Declares a valid Group 4 image with `/ColorSpace /DeviceRGB` (3 components) and asserts the image's area is unpainted
and an `Unsupported` note is recorded.

#### CanvasNetPdf-PdfDocument-CcittFaxInvalidDimensions: A Zero or Negative /Columns Skips the Image Before Allocation

**Tests**: `PdfDocument_Images_CcittFaxZeroColumns_SkipsImageAndNotesMalformedData`,
`PdfDocument_Images_CcittFaxNegativeColumns_SkipsImageAndNotesMalformedData`

A `/Columns` of zero or a negative value leaves the image unpainted with a `pdf-image-malformed` warning, before the
decoder allocates its output buffer.

#### CanvasNetPdf-PdfDocument-CcittFaxOversizedDimensions: Oversized /Columns or /Rows Skips the Image Before Allocation

**Test**: `PdfDocument_Images_CcittFaxOversizedDimensions_SkipsImageBeforeDecoding`

`/Columns` and `/Rows` of `1000000` leave the image unpainted with a `pdf-image-malformed` warning (the test also
asserts the message names the maximum supported size), before the decoder allocates its output buffer.

#### CanvasNetPdf-PdfDocument-Jbig2DecodeFilter: JBIG2Decode Renders the Encoded Pixels

**Tests**: `PdfDocument_Jbig2_GenericRegionEncodings_RenderEncodedPixels`,
`PdfDocument_Jbig2_DecodeAndImageMask_ApplyPolarity`, `PdfDocument_Jbig2_IndexedColorSpace_UsesPixelsAsIndices`,
`PdfDocument_Jbig2_PageSize_IsBoundedByTheDeclaredSize`, `PdfDocument_Jbig2_InlineImage_RendersEncodedPixels`,
`PdfDocument_Jbig2_IndependentlyDecodedFixtures_RenderTheOracleBitmaps` (`[Theory]`),
`PdfDocument_Jbig2_TextFixtures_RenderTheOracleBitmaps` (`[Theory]`) Builds PDFs whose page is the size of the image (so
a rendered pixel is a decoded pixel) from streams of the test-only JBIG2 encoder (a text-like picture shared with the
CCITT tests) and asserts every pixel: every template and MMR render black as black; `/Decode [1 0]` inverts and
`/ImageMask true` paints black over a transparent page; an `/Indexed` palette of red and blue gets index 0 for black; a
page smaller than the declared size is accepted while a larger one is skipped; an inline image
(`/F [/AHx /JBIG2Decode]`) renders like an XObject. Seven of the committed generic-region known-answer streams of the
codec (decoded to their expected bitmaps by pdf.js and poppler, see the fixture README) are also rendered through the
PDF pipeline, globals included, and compared with the oracle bitmaps; so are eight of the symbol dictionary, text region
and refinement fixtures (arithmetic, Huffman with user-defined tables, refinement, an aggregate dictionary, an
intermediate text region refined, and a dictionary that comes from `/JBIG2Globals`). The test encoder and the decoder
(`Jbig2Codec`) are verified in *Jbig2Codec Unit Verification Design*.

#### CanvasNetPdf-PdfDocument-Jbig2Globals: /JBIG2Globals Is Decoded First

**Tests**: `PdfDocument_Jbig2_Globals_AreDecodedBeforeTheImageSegments`, `PdfDocument_Jbig2_BadGlobals_SkipTheImage`,
`PdfDocument_Jbig2_TextFixtures_RenderTheOracleBitmaps`

The page information and a first region are in a Flate-compressed globals stream and a second region is XORed over it by
the image's own segments; the page must show the XOR. A globals entry that is a number, and a globals stream that is not
JBIG2 data, skip the image with a `pdf-image-malformed` note. The fixtures `text-global-dictionary` and
`dict-inputs-export` keep their symbol dictionaries in the globals stream, so the text regions of the image draw from
them.

#### CanvasNetPdf-PdfDocument-Jbig2Unsupported: Unsupported and Unusable JBIG2 Images Are Skipped

**Tests**: `PdfDocument_Jbig2_PatternDictionary_NotesTheUnsupportedSegmentType`,
`PdfDocument_Jbig2_UnusableImages_AreSkippedWithANote`

A page and a pattern dictionary with a halftone region leave the page blank with one `Unsupported` note whose code is
`jbig2-segment-type-16` and whose message contains `JBIG2 segment type 16 (pattern dictionary) is not supported.`. A
truncated stream, arithmetic data cut short and a `JBIG2Decode` combined with `CCITTFaxDecode` leave it blank with
`pdf-image-malformed`, and a `/DeviceRGB` image with `pdf-jbig2-colorspace`.

#### CanvasNetPdf-PdfDocument-ImageDownscale: Shrunk Images Are Filtered, Enlarged Images Stay Exact

**Tests**: `Render_ShrunkImageWithOnePixelLines_KeepsEveryLine`,
`Render_ShrunkFlippedImage_KeepsEveryLine`, `Render_ShrunkRotatedImage_KeepsEveryLine`,
`Render_EnlargedImage_IsSmoothlyInterpolated`

`PdfDocumentImageDownscaleTests.cs` builds a synthetic in-memory PDF with a 1940x4 raw gray image
containing one-pixel black lines every 24 source pixels, drawn full-page and rendered at 765,
1020, 1108 and 1303 pixels wide (non-integer reduction ratios), mirrored, and rotated 90 degrees.
Every line must leave at least 70% of its area-proportional darkness within two pixels of its
mapped column (point sampling leaves some lines at zero). A 4x1 image enlarged 100x must be
smoothly interpolated (centers keep the source values, boundaries blend, the ramp is monotone).
`PdfImageResamplingTests.cs` renders a 1940-pixel-wide synthetic grid at nine output sizes (765 to 3672
pixels wide) and requires that no line goes missing and the ink per line tracks the scale. No timing is asserted.

> **Note on tolerances**: before smooth resampling, image tests compared sampled pixels exactly. Smooth
> resampling (Catmull-Rom when enlarged, area averaging when shrunk) only alters pixels at or beside a
> source-pixel boundary or the image edge, so those tests now assert interior samples with a small per-channel
> tolerance (2 to 4 levels, from sampling slightly off a source pixel center) and use a larger tolerance
> (16 levels) only for the one soft-mask edge-adjacent sample. The expected colors themselves are unchanged.

#### CanvasNetPdf-PdfDocument-ImageColorConversion: Samples Convert Without Per-Pixel Allocation

**Tests**: `PdfDocument_ImageColor_DeviceGray_ConvertsEachSampleExactly`,
`PdfDocument_ImageColor_DeviceRgb_ConvertsEachSampleExactly`,
`PdfDocument_ImageColor_DeviceCmyk_ConvertsEachSampleExactly`,
`PdfDocument_ImageColor_Indexed_LooksUpEachPaletteEntryExactly`

`PdfDocumentImageColorConversionTests.cs` draws a 4x1 image 1:1 for each color space and asserts
every output pixel against its hand-computed color. No timing is asserted.

#### CanvasNetPdf-PdfDocument-ImageSmoothResample: Axis-Aligned Images Are Resampled Once Per Draw

**Tests**: `Render_GridImage_NoLineMissingAtAnySize`, `Render_ShrunkRotatedImage_KeepsEveryLine`

`PdfImageResamplingTests.cs` renders a synthetic one-pixel-line grid at nine output sizes and
asserts that no line is missing and that the ink per line stays within a band around the
area-proportional value; the rotated case exercises the inverse-mapped bilinear fallback. No timing is
asserted.

#### CanvasNetPdf-PdfDocument-ImageXObjects: Do Composites Raw Device-Color Images

**Tests**: `PdfDocument_Images_DoOperator_DeviceGrayFlateDecode_PlacesExpectedPixels`,
`PdfDocument_Images_DoOperator_DeviceRgbFlateDecode_PlacesExpectedPixels`,
`PdfDocument_Images_DoOperator_DeviceCmykFlateDecode_PlacesExpectedPixels`

Places a small, raw 8-bit `DeviceGray`/`DeviceRGB`/`DeviceCMYK` `FlateDecode` image XObject via
`cm`/`Do`, asserting the four composited device pixels match the image's four known source
pixels (proving both the sample-to-color conversion and the unit-square-to-device-space mapping,
including the PDF image-space row-0-is-top convention). The system scenario that places a real, hand-authored
fixture's 2x2 image is in `../canvas-net-pdf.md`.

#### CanvasNetPdf-PdfDocument-ImageDctDecode: Do Decodes and Composites a DCTDecode Image

**Test**: `PdfDocument_Images_DoOperator_DctDecodeJpeg_PlacesExpectedPixels`

Places a bare `DCTDecode` (JPEG) image XObject (an 8x8 solid-color surface encoded via `Codecs.JpegCodec.Save` at
test-run time, quality 100 - a flat color block's DCT has only a DC coefficient, so the round-trip reproduces it within
a small per-channel tolerance), asserting the decoded/composited pixel matches within that tolerance.

#### CanvasNetPdf-PdfDocument-ImageRawBitDepths: Raw Samples Are Read at 1, 2, 4, 8 and 16 Bits

**Tests**: `PdfDocument_Images_RawOneBitGray_UnpacksSamples`,
`PdfDocument_Images_RawFourBitRgb_UnpacksComponents`,
`PdfDocument_Images_RawSixteenBit_UsesHighBytes` (16-bit gray and RGB base images),
`PdfDocument_Images_RawFourBitIndexed_LooksUpPalette`

A 1-bit gray image proves MSB-first unpacking and full-range scaling; a 4-bit `DeviceRGB` image keeps three components
per pixel; 16-bit gray and RGB images keep the high byte of each sample; a 4-bit `/Indexed` image looks up raw nibble
indices in the palette.

#### CanvasNetPdf-PdfDocument-ImageRowPadding: Each Row Begins on a Byte Boundary

**Tests**: `PdfDocument_Images_RawOneBitMultiRowPadding_UnpacksEachRowFromItsOwnByte` (width 9, height 2),
`PdfDocument_Images_RawTwoBitRgbTwoRows_PadsEachRow`

A 1-bit image whose rows do not fill whole bytes reads each row from its own byte (padding bits ignored); a 2-bit
`DeviceRGB` image pads each one-pixel row to a byte.

#### CanvasNetPdf-PdfDocument-ImageUnsupportedBitDepth: An Unsupported Bit Depth Skips the Image

**Tests**: `PdfDocument_Images_UnsupportedBitsPerComponent_SkipsImageAndNotesUnsupportedFeature`,
`PdfDocument_Images_IndexedSixteenBit_SkipsImageAndNotesUnsupportedFeature`

An image with `/BitsPerComponent 3` and a 16-bit `/Indexed` image each leave their area unpainted, with an
`Unsupported` note (`pdf-image-bitdepth-3`, `pdf-image-bitdepth-16`); `Render` does not throw.

#### CanvasNetPdf-PdfDocument-ImageUnsupportedColorSpace: An Unsupported Color Space Skips the Image

**Test**: `PdfDocument_Images_UnsupportedColorSpace_SkipsImageAndNotesUnsupportedFeature`

An image whose `/ColorSpace` is the unknown family `[/Bogus /Spot]` leaves its area unpainted, with an `Unsupported`
note `pdf-colorspace-Bogus`; `Render` does not throw.

#### CanvasNetPdf-PdfDocument-ImageMissingColorSpace: A Missing Color Space Skips the Image

**Test**: `PdfDocument_Images_MissingColorSpace_SkipsImageAndNotesMalformedData`

A 1x1 raw image with no `/ColorSpace` leaves its area unpainted, with a `pdf-image-malformed` warning.

#### CanvasNetPdf-PdfDocument-ImageTruncatedSamples: Truncated Sample Data Skips the Image

**Tests**: `PdfDocument_Images_DoOperator_TruncatedSampleData_SkipsImageAndNotesMalformedData`,
`PdfDocument_Images_RawOneBitTruncated_SkipsImageAndNotesMalformedData`

An image whose data is shorter than its dimensions require, and a short sub-byte buffer, leave their area unpainted,
with a `pdf-image-malformed` warning.

#### CanvasNetPdf-PdfDocument-ImageOversizedDimensions: Oversized Dimensions Skip the Image

**Test**: `PdfDocument_Images_DoOperator_WidthExceedsMaxDimension_SkipsImageAndNotesMalformedData`

An image whose `/Width` is beyond the dimension limit leaves its area unpainted, with a `pdf-image-malformed`
warning.

#### CanvasNetPdf-PdfDocument-ImageDoOperandTolerance: A Malformed Do Is Tolerated

**Tests**: `PdfDocument_Images_DoOperator_UndefinedXObjectName_IsTolerated`,
`PdfDocument_Images_DoOperator_MalformedOperandCount_IsTolerated` (`[Theory]`)

Renders `Do` with a name undeclared in `/Resources/XObject`, asserting `Render` completes without throwing and paints
nothing for it; a `[Theory]` renders `Do` with a malformed operand count/type, asserting the same.

#### CanvasNetPdf-PdfDocument-ImageAlphaCompositing: Image Pixels Are Alpha-Blended Over the Destination

**Test**: `CompositeImageOntoSurface_SourceImageWithAlphaChannel_AlphaBlendsOntoExistingBackground`

A dedicated regression test (regression guard for a confirmed real-world raw-overwrite alpha-compositing bug,
invoking the private `CompositeImageOntoSurface` method directly via reflection, which isolates the compositing
formula from image decoding) proves each sampled source pixel is alpha-blended "over" the existing destination
pixel - a fully transparent source pixel with a non-matching stored RGB leaves the background
completely unchanged, a fully opaque source pixel exactly replaces it, and a partially
transparent source pixel blends to the exact expected bytes per the documented Porter-Duff "over"
formula.

#### CanvasNetPdf-PdfDocument-ImageSoftMask: /SMask Images Become the Base Image's Alpha

**Tests**: `PdfDocument_Images_SMaskOnRawImage_AppliesLuminanceAsAlpha`,
`PdfDocument_Images_SMaskOnDctImage_AppliesLuminanceAsAlpha`,
`PdfDocument_Images_Jpx_JpxSMask_AppliesLuminanceAsAlpha`,
`PdfDocument_ColorSpace_DeviceGrayImage_AsSoftMask_StillApplies`

`PdfDocumentJpxTests.cs` builds minimal PDFs at test-run time. A 1x1 raw gray image, an 8x8
`DCTDecode` image and a JPX image each carry an `/SMask`; the rendered pixel's alpha equals the
mask luminance (the JPX case uses a 2x1 mask over an 8x8 base to prove smooth (bilinear)
resampling of the mask). A `DeviceGray` image used as an `/SMask` is still applied.

#### CanvasNetPdf-PdfDocument-ImageSoftMaskBitDepths: Soft Masks Are Read at Every Supported Bit Depth

**Tests**: `PdfDocument_Images_SMaskOneBit_AppliesBinaryAlpha`,
`PdfDocument_Images_SMaskSixteenBit_AppliesHighByteAsAlpha`,
`PdfDocument_Images_SMaskFourBitWithDecode_InvertsMask`

A 1-bit 2x1 mask yields alpha `0` and `255`, a 16-bit mask contributes its high byte (`0x8000` gives alpha `128`), and
a 4-bit mask with `/Decode [1 0]` yields `204`, proving every bit depth flows through the shared sample path instead of
failing the page.

#### CanvasNetPdf-PdfDocument-ImageSoftMaskOwnSMaskIgnored: A Soft Mask's Own /SMask Is Ignored

**Test**: `PdfDocument_Images_SMaskWithOwnSMask_IgnoresTheMasksOwnSMask`

A mask of luminance `128` carries its own `/SMask` (a gray image of `0`, which would make the alpha `0` if honored);
the rendered alpha is `128`.

#### CanvasNetPdf-PdfDocument-ImageSoftMaskNotAStream: A Non-Stream /SMask Is Ignored

**Test**: `PdfDocument_Images_SMaskNotAStream_IgnoresMaskAndNotesMalformedData`

An `/SMask` referring to a plain dictionary renders the base image as if it had no mask (opaque; the spec has no
fallback for an unreadable mask, and dropping the whole image would lose readable content), with a
`pdf-image-mask-malformed` warning.

#### CanvasNetPdf-PdfDocument-ImageSoftMaskNotImageSubtype: A Non-Image /SMask Stream Is Ignored

**Test**: `PdfDocument_Images_SMaskNotImageSubtype_IgnoresMaskAndNotesMalformedData`

An `/SMask` stream whose `/Subtype` is not `/Image` (a gray `/Form` stream) renders the base image opaque, with a
`pdf-image-mask-malformed` warning.

#### CanvasNetPdf-PdfDocument-ImageSoftMaskNotDeviceGray: A Non-DeviceGray /SMask Image Is Ignored

**Tests**: `PdfDocument_Images_SMaskNotGray_IgnoresMaskAndNotesMalformedData`,
`PdfDocument_ColorSpace_CalGrayImage_AsSoftMask_IgnoresMaskAndNotesMalformedData`,
`PdfDocument_Tint_SeparationImageAsSoftMask_IgnoresMaskAndNotesMalformedData`,
`PdfDocument_Render_UnreadableImageSoftMask_PaintsImageWithoutMask`

An `/SMask` image in `DeviceRGB`, `CalGray` or a `Separation` space renders the base image opaque, with a
`pdf-image-mask-malformed` warning. `PdfDocument_Render_UnreadableImageSoftMask_PaintsImageWithoutMask` asserts the
image's pixels are fully opaque, the content around it is painted, and a readable gray mask beside it still limits its
image.

#### CanvasNetPdf-PdfDocument-ImageDecodeArray: /Decode Inverts and Remaps Raw Samples

**Test**: `PdfDocument_Images_RawWithDecode_InvertsSamples`

`/Decode [1 0]` inverts a raw gray image (sample `55` paints `200`).

#### CanvasNetPdf-PdfDocument-ImageDecodeArrayIndexed: /Decode Remaps Indexed Palette Indices

**Test**: `PdfDocument_Images_DoOperator_IndexedWithDecode_RemapsIndices`

`/Decode [2 0]` over a 2-bit `/Indexed` image maps raw indices `0`/`3` to palette entries `2`/`0`.

#### CanvasNetPdf-PdfDocument-ImageDecodeArraySoftMask: /Decode Applies to Soft-Mask Images

**Tests**: `PdfDocument_Images_SMaskRawWithDecode_InvertsMask`,
`PdfDocument_Images_SMaskFourBitWithDecode_InvertsMask`

`/Decode [1 0]` inverts a raw soft-mask image (alpha `255 - 64`) and a 4-bit one.

#### CanvasNetPdf-PdfDocument-ImageDecodeArrayJpx: /Decode Applies to JPXDecode Images

**Tests**: `PdfDocument_Images_Jpx_DecodeArray_InvertsSamples`,
`PdfDocument_Images_Jpx_JpxSMaskWithDecode_InvertsMask`

`/Decode [1 0]` inverts a JPX image and a JPX soft-mask image.

#### CanvasNetPdf-PdfDocument-ImageDecodeArrayCcitt: /Decode Applies to CCITTFaxDecode Images

**Test**: `PdfDocument_Images_DoOperator_CcittFaxWithDecode_InvertsPixels`

`/Decode [1 0]` swaps black and white in a CCITT image.

#### CanvasNetPdf-PdfDocument-ImageDecodeArrayDct: /Decode Applies to Gray, RGB and CMYK JPEG Images

**Tests**: `PdfDocument_Images_DctRgbWithDecode_InvertsSamples`,
`PdfDocument_Images_DctGrayWithDecode_InvertsSamples`,
`PdfDocument_Images_AdobeCmykJpegWithDecodeInversion_PaintsIntendedColor`,
`PdfDocument_Images_AdobeCmykJpegWithoutDecode_PaintsStoredSamples`,
`PdfDocument_Images_AdobeRgbJpegWithDecode_InvertsComponents`

A 3-channel JPEG (`/Decode [1 0 1 0 1 0]`, compared with the undecoded render and the exact expected inverted color)
and a 1-channel real-encoder grayscale JPEG fixture (`/Decode [1 0]`) are remapped exactly. An Adobe CMYK JPEG
(stored inverted) with `/Decode [1 0 1 0 1 0 1 0]` paints the intended cyan, the same file without `/Decode` paints the
stored samples (black), and an RGB-component JPEG is inverted component by component.

#### CanvasNetPdf-PdfDocument-ImageDecodeArrayDctFourChannelSkipped: A Four-Component JPEG That Cannot Be Decoded Is Skipped

**Tests**: `PdfDocument_Images_DctFourChannelWithDecode_SkipsImageAndNotesMalformedData`,
`PdfDocument_Images_TruncatedCmykJpeg_SkipsImageAndNotesMalformedData`,
`PdfDocument_Images_TwelveBitCmykJpeg_SkipsImage`

A hand-built 4-component JPEG header with no scan (with a `/Decode`), a CMYK JPEG cut off inside its scan, and a
12-bit CMYK JPEG each skip the image (the page still renders, blank) with a note.

#### CanvasNetPdf-PdfDocument-DctCmykYcck: CMYK and YCCK JPEG Images Are Painted

**Tests**: `PdfDocument_Images_CmykJpegDeviceCmyk_PaintsConvertedColor`,
`PdfDocument_Images_ProgressiveCmykJpeg_PaintsConvertedColor`,
`PdfDocument_Images_CmykJpegIccBasedFourComponents_PaintsConvertedColor`,
`PdfDocument_Images_CmykJpegDeviceNFourColorants_PaintsThroughTintTransform`,
`PdfDocument_Images_AdobeYcckJpegWithDecodeInversion_PaintsIntendedColor`

Flat-color CMYK files written by the test-only JPEG encoder are rendered through a one-page PDF; the pixel at the page
center is compared with the expected color (DeviceCMYK, progressive, ICCBased `/N 4`, a four-colorant DeviceN with an
identity PostScript tint function, and Adobe YCCK with `/Decode`).

#### CanvasNetPdf-PdfDocument-DctColorTransform: /ColorTransform and RGB-Component JPEG Data

**Tests**: `PdfDocument_Images_FourComponentsWithColorTransformOne_ConvertsYcck`,
`PdfDocument_Images_AdobeYcckWithColorTransformZero_AdobeMarkerWins`,
`PdfDocument_Images_ColorTransformOne_AppliesOnlyWithoutAdobeMarker`,
`PdfDocument_Images_AdobeTransformThree_SkipsImage`,
`PdfDocument_Images_AdobeRgbJpeg_PaintsRgbComponents`,
`PdfDocument_Images_ThreeComponentsWithColorTransformZero_PaintsRgbComponents`,
`PdfDocument_Images_RgbComponentIds_PaintRgbComponents`

The transform is decided by the Adobe marker's transform byte, then `/DecodeParms /ColorTransform`, then the default
(see the design). `/ColorTransform 1` makes four unmarked components YCCK; an Adobe YCCK marker beats
`/ColorTransform 0`, and an Adobe RGB marker beats `/ColorTransform 1`; without a marker `/ColorTransform 1` beats the
identifiers `R`, `G`, `B`; and three components stored as RGB (Adobe transform 0, `/ColorTransform 0`, identifiers
`R`, `G`, `B`) paint without a YCbCr conversion.

#### CanvasNetPdf-PdfDocument-ImageDecodeArrayInvalid: Malformed /Decode Skips the Image

**Tests**: `PdfDocument_Images_RawWithWrongLengthDecode_SkipsImageAndNotesMalformedData`,
`PdfDocument_Images_Jpx_DecodeArrayWrongLength_SkipsImageAndNotesMalformedData`

A `/Decode` array of the wrong length on a raw and on a JPX image each skip the image with a `pdf-image-malformed`
warning.

#### CanvasNetPdf-PdfDocument-ImageStencilFillColor: Stencil Masks Paint the Fill Color

**Tests**: `PdfDocument_Images_StencilMask_PaintsFillColorWhereSamplesAreZero`,
`PdfDocument_Images_StencilMask_UnmarkedSamplesLeaveBackdropUnchanged`,
`PdfDocument_Images_StencilMaskWithInvertedDecode_PaintsTheOtherSamples`,
`PdfDocument_Images_StencilMaskWithDecodeAndInterpolate_PaintsLikeTheDefault`,
`PdfDocument_Images_StencilMaskWithCmykFill_PaintsTheCmykColor`,
`PdfDocument_Images_StencilMaskWithSeparationFill_PaintsTheSpotColor`,
`PdfDocument_Images_InlineStencilMask_PaintsFillColorWhereSamplesAreZero`,
`PdfDocument_Images_InlineStencilMaskWithDecode_PaintsTheOtherSamples`,
`PdfDocument_Images_Type3BitmapGlyph_PaintsInTheTextFillColor`,
`PdfDocument_Images_StencilMaskWithFilter_PaintsTheSameStencil`,
`PdfDocument_Images_CcittStencilMask_PaintsFillColor`,
`PdfDocument_Images_CcittFaxGroup3Output_AppliesPolarityDecodeAndStencil`

An 8 x 8 checker stencil is placed one sample per device pixel, so every pixel is a sample and is asserted exactly: a
red fill paints red where the sample is 0 and leaves a white (or a transparent) backdrop elsewhere, `/Decode [1 0]`
swaps the two sets, and an explicit `/Decode [0 1]` with `/Interpolate true` changes nothing. DeviceCMYK and Separation
fills paint exactly the pixel a plain fill with the same operators paints. Inline masks (with `/IM` and the expanded
spelling, `/D [1 0]`) paint like XObject masks, and a Type 3 glyph procedure (`d1`) that draws an inline mask paints in
the color of each text run. The same stencil encoded with Flate, Flate with a PNG Sub predictor, LZW, RunLength and
ASCIIHex paints identically, and CCITT Group 3 and Group 4 stencils (and their `/Decode` and `/BlackIs1` variants) paint
the fill color where the encoded pixels are black.

#### CanvasNetPdf-PdfDocument-ImageStencilPatternFill: Stencil Masks Paint Patterns

**Tests**: `PdfDocument_Images_StencilMaskWithTilingPattern_PaintsThePatternThroughTheStencil`,
`PdfDocument_Images_StencilMaskWithUncoloredTilingPattern_UsesTheTint`,
`PdfDocument_Images_StencilMaskWithShadingPattern_PaintsTheGradientThroughTheStencil`

A colored tile that is red left of a pixel column and blue right of it shows each color at the painted samples on its
own side; an uncolored tile takes the tint of the `scn` operands; an axial shading from red to blue shows the color at
the center of each painted sample (within 4 levels), and unpainted samples stay transparent.

#### CanvasNetPdf-PdfDocument-ImageStencilCompositing: Stencil Masks Obey Transparency and the Clip

**Tests**: `PdfDocument_Images_StencilMaskWithConstantAlpha_BlendsWithTheBackdrop`,
`PdfDocument_Images_StencilMaskWithBlendMode_BlendsWithTheBackdrop`,
`PdfDocument_Images_StencilMaskWithSoftMask_AppliesTheMask`,
`PdfDocument_Images_StencilMaskInsideSoftMaskGroup_ShapesTheMask`,
`PdfDocument_Images_StencilMaskInsideTransparencyGroup_UsesTheGroupOpacity`,
`PdfDocument_Images_StencilMaskUnderClip_PaintsOnlyInsideTheClip`

On a white backdrop, `/ca 0.5` gives the 50 percent red, a 50 percent gray luminosity soft mask gives the same, and a
transparency group drawn with `/ca 0.5` composites a red stencil at that opacity. `/BM /Multiply` of red over a green
backdrop gives black at the painted samples and leaves the green elsewhere. A stencil drawn in white inside a luminosity
soft-mask group shapes the mask, so a full-page red fill shows only at its painted samples. A clip over the left half of
the stencil removes the painted samples of the right half.

#### CanvasNetPdf-PdfDocument-ImageStencilPlacement: Stencil Masks Follow the CTM

**Tests**: `PdfDocument_Images_StencilMaskWithFlippedMatrix_PlacesTheMarkedSample`,
`PdfDocument_Images_StencilMaskWithRotatedMatrix_PaintsTheRotatedSquare`,
`PdfDocument_Images_StencilMaskWithSkewedMatrix_PaintsTheParallelogram`,
`PdfDocument_Images_StencilMaskEnlarged_KeepsSampleCenters`

A 2 x 2 stencil that paints only its top-left sample lands in the quadrant each of four flip matrices puts that sample.
A one-sample stencil under a 45 degree rotation and under a skew paints the transformed square: points inside it are
fully painted and points outside it are untouched. An 8 x 8 checker enlarged to 10 pixels per sample keeps its marked
sample centers painted and the others empty within the bicubic resampling's few percent of overshoot, the same
resampling other images get.

#### CanvasNetPdf-PdfDocument-ImageStencilMalformed: Malformed Stencils Are Skipped

**Tests**: `PdfDocument_Images_StencilMaskWithWrongBitsPerComponent_IsSkippedWithNote`,
`PdfDocument_Images_StencilMaskWithColorSpace_IsSkippedWithNote`,
`PdfDocument_Images_StencilMaskWithShortData_IsSkippedWithNote`,
`PdfDocument_Images_InlineStencilMaskWithColorSpace_IsSkippedWithNote`,
`PdfDocument_Images_StencilMaskWithNonIntegerEntry_IsSkippedWithNote`,
`PdfDocument_Images_CcittStencilMaskWithInconsistentSize_IsSkippedWithNote`,
`PdfDocument_Images_CcittStencilMaskWithConsistentSize_IsPainted`

A stencil with `/BitsPerComponent 8`, with a `/ColorSpace` (as an XObject and as an inline image) and with half of its
rows leaves its area unpainted with a `pdf-image-malformed` note; after the short-data stencil a following rectangle is
still painted. A `/BitsPerComponent 1.5` or `(1)`, and a `/Width` or `/Height` of 8.5, are not accepted as integers. A
CCITT stencil whose `/Columns` is 16 for a `/Width` of 8, or whose `/Rows` is 10 for a `/Height` of 2, is skipped with a
note naming the size before its data is read, while a consistent one decodes and paints without a note.

#### CanvasNetPdf-PdfDocument-InlineImagePaint: Inline Images Are Painted Like Image XObjects

**Tests**: `PdfDocument_Images_InlineRgb_PaintsTheSamples`, `PdfDocument_Images_InlineGrayBitDepths_PaintTheSamples`,
`PdfDocument_Images_InlineWithDecode_InvertsTheSamples`,
`PdfDocument_Images_InlineIndexedWithLiteralPalette_PaintsPaletteColors`, `PdfDocument_Images_InlineDct_PaintsTheJpeg`,
`PdfDocument_Images_InlineCmyk_PaintsTheCmykColor`

Inline images written with abbreviated keys and `ASCIIHexDecode` data are placed one sample per device pixel and every
pixel is asserted: a 2 x 2 RGB image, gray images of 1, 4 and 8 bits, `/D [1 0]`, an Indexed image with a literal
palette, a JPEG (`[/AHx /DCT]`, within 12 levels) and a CMYK image whose pixel equals that of a `k` fill.

#### CanvasNetPdf-PdfDocument-InlineImageResources: Inline Color Space Names Resolve Against the Drawing Content

**Tests**: `PdfDocument_Images_InlineWithColorSpaceNamedInPageResources_UsesThePageResources`,
`PdfDocument_Images_InlineWithColorSpaceNamedInFormResources_UsesTheFormsResources`,
`PdfDocument_Images_InlineInsideTilingPatternCell_PaintsTheImage`,
`PdfDocument_Images_InlineInsideType3Glyph_PaintsTheImage`

An Indexed image names `/CS0`: defined in the page's resources it uses that palette; drawn by a Form that defines `/CS0`
differently from the page, it uses the Form's palette; drawn in a tiling pattern cell or a Type 3 glyph procedure
whose own resources define it (the page does not), it paints that palette.

#### CanvasNetPdf-PdfDocument-InlineImageCompositing: Inline Images Obey Transparency and the Clip

**Tests**: `PdfDocument_Images_InlineWithConstantAlpha_BlendsWithTheBackdrop`,
`PdfDocument_Images_InlineWithBlendMode_BlendsWithTheBackdrop`, `PdfDocument_Images_InlineWithSoftMask_AppliesTheMask`,
`PdfDocument_Images_InlineUnderClip_PaintsOnlyInsideTheClip`

On a white backdrop `/ca 0.5` and a 50 percent luminosity soft mask each give 50 percent red; `/BM /Multiply` of red
over green gives black; a clip over the first column removes the second.

#### CanvasNetPdf-PdfDocument-InlineImageMalformed: Unreadable Inline Images Are Skipped

**Tests**: `PdfDocument_Images_InlineWithShortData_IsSkippedWithNote`,
`PdfDocument_Images_InlineWithUnknownColorSpaceName_IsSkippedWithNote`,
`PdfDocument_Images_InlineWithJpxDecode_IsSkippedWithNote`

A 4 x 4 RGB image with 6 bytes, an unknown color space name and a `JPXDecode` inline image leave their area unpainted
with a note (`pdf-image-malformed` for the data and the filter); after the short-data image a following rectangle is
still painted.

#### CanvasNetPdf-PdfDocument-InlineImageWorkLimit: Repeated Inline Images Are Decoded Once and Bounded

**Tests**: `PdfDocument_Images_InlineImageInRepeatedType3Glyph_DecodesOnceAndChargesEachDraw`,
`PdfDocument_Images_InlineImageInRepeatedForm_DecodesOnceAndChargesEachDraw`,
`PdfDocument_Images_InlineImageRepeatedPastImageWorkLimit_ThrowsInvalidDataException`,
`PdfDocument_Images_InlineImageDeclaringHugeSize_ThrowsBeforeDecoding`,
`PdfDocument_Images_RejectedInlineImage_ChargesItsDecodedBytes`,
`PdfDocument_Images_RenderingTwice_ResetsTheRenderScopedCounters`

A 10 x 10 inline gray image drawn by a Type 3 glyph shown 50 times, and by a Form drawn 30 times, is decoded once (an
internal decode counter) and the render's image work is exactly the draws times 100 declared pixels plus the 100 decoded
bytes. Lowering the limit to one unit below that fails the render with `InvalidDataException` naming the image work, and
the exact amount passes. An inline image that declares 20,000 x 20,000 pixels with one byte of data is refused by the
limit before any decode. A 1 x 1 inline image with `JPXDecode` (rejected as malformed) still charges its 4 decoded bytes
(5 units in all), and a limit of 4 fails the render. Rendering the same document twice starts the decode counter and the
work from zero each time. The tests assert work counts and limit errors, never time or memory.

#### CanvasNetPdf-PdfDocument-StencilRegionBound: Stencil Work Is Bounded by Its Region

**Tests**: `PdfDocument_Images_SmallStencilOnLargePage_ChargesOnlyItsRegion`,
`PdfDocument_Images_StencilRegionPastImageWorkLimit_ThrowsInvalidDataException`,
`PdfDocument_Images_StencilDeclaringHugeSize_ThrowsBeforeDecoding`,
`PdfDocument_Images_MalformedStencilCoveringPage_ChargesRegionBeforeDecoding`,
`PdfDocument_Images_StencilOutsideThePage_IsNotChargedOrDecoded`,
`PdfDocument_Images_StencilWithIndirectHugeSize_ThrowsBeforeDecoding`,
`PdfDocument_Images_StencilWithUnresolvableSize_IsSkippedWithNote`,
`PdfDocument_Images_StencilPaintedInBands_MatchesPaintingAtOnce`,
`PdfDocument_Images_RotatedStencilPaintedInBands_DiffersOnlyByRoundingNoise`

An 8 x 8 stencil on a 1,000 x 1,000 pixel render is charged its 64 pixels plus its 84 x 84 region and nothing for the
rest of the page. A stencil covering the 100 x 100 page is charged 64 + 10,000 and fails the render when the limit is
5,000. A stencil XObject declaring 20,000 x 20,000 pixels, directly or through indirect `/Width` and `/Height`
references, is refused before decoding; a size that cannot be resolved charges nothing and the stencil is skipped with a
note. A malformed stencil (a `/ColorSpace`) covering the page still spends its 10,000 pixel region and 64 declared
pixels (a limit of 5,000 fails the render before any decode), and a stencil wholly outside the page is neither charged
nor decoded. Painting with the band size forced to 100 pixels gives exactly the pixels of one band for axis-aligned
placements, and for a rotated one differs by at most one level except on a few hard-edge pixels.

#### CanvasNetPdf-PdfDocument-RenderLimitException: A Spent Limit Is a Public Inner Exception

**Tests**: `PdfDocument_Images_MalformedStencilCoveringPage_ChargesRegionBeforeDecoding`,
`PdfRenderLimitException_Constructors_KeepMessageInnerExceptionAndCode`

Rendering the malformed stencil that covers the 100 x 100 page with the image work limit at 5,000 fails with
`InvalidDataException` (as before), and the `InnerException` of that exception is a `PdfRenderLimitException`, a public
type, whose `Code` is `pdf-render-limit-exceeded` (`PdfRenderLimitException.LimitCode`). The constructor test builds the
exception with no argument (a default message that names a resource limit), with a message (no inner exception), and
with a message and an inner exception (kept as given); all three carry the stable code, and the type derives from
`InvalidOperationException`. The assertions are on types, codes, and text, never on time.

#### CanvasNetPdf-PdfDocument-ImageColorKeyMask: /Mask Color-Key Arrays Make Matching Pixels Transparent

**Tests**: `PdfDocument_Images_ColorKeyMask_Rgb_MasksPixelsInRangeInclusive`

Paints a blue page background, then places a 2x2 8-bit RGB image over it with `/Mask [250 255 0 5 0 5]` and samples
one device pixel per image pixel: the pixels `(255,0,0)` and `(252,3,5)` (inclusive range edges) show the background
through, while `(0,255,0)` and `(255,0,6)` (one component one level outside) stay opaque.

#### CanvasNetPdf-PdfDocument-ImageColorKeyMaskRawUnits: Color-Key Ranges Compare Raw Sample Units

**Tests**: `PdfDocument_Images_ColorKeyMask_Indexed_MasksIndexRange`,
`PdfDocument_Images_ColorKeyMask_OneBitGray_ComparesRawSampleUnits`

An `/Indexed` image with `/Mask [1 2]` masks exactly palette indices `1` and `2`. A 1-bit gray image with `/Mask [1 1]`
masks the white (raw sample `1`) pixels and keeps the black ones, proving the comparison uses raw `/BitsPerComponent`
units rather than the 8-bit-scaled samples.

#### CanvasNetPdf-PdfDocument-ImageColorKeyMaskSoftMaskPrecedence: An /SMask Overrides the Color Key

**Tests**: `PdfDocument_Images_ColorKeyMask_WithSMask_SoftMaskTakesPrecedence`

An image with both a matching `/Mask` and a fully opaque `/SMask` stays opaque at every pixel (the soft mask wins).

#### CanvasNetPdf-PdfDocument-ImageColorKeyMaskMalformed: A Malformed Color Key Is Ignored

**Tests**: `PdfDocument_Images_ColorKeyMask_WrongLengthArray_RendersUnmasked`,
`PdfDocument_Images_ColorKeyMask_NonNumberEntry_RendersUnmasked`,
`PdfDocument_Images_ColorKeyMask_FractionalEntry_RendersUnmasked`

An RGB image whose `/Mask` array has two numbers instead of six, one whose six-entry array ends in a name, and one
with a fractional entry (`[0.9 1.1 ...]`, which must not be truncated into a different range) each
render fully unmasked (every pixel opaque) rather than failing.

#### CanvasNetPdf-PdfDocument-ImageColorKeyMaskEncodedImages: DCTDecode Images Ignore the Color Key

**Tests**: `PdfDocument_Images_ColorKeyMask_DctDecodeImage_RendersUnmasked`

An 8x8 solid red `DCTDecode` image over the blue background, declared with a `/Mask` array matching red, renders solid
red (within a small JPEG tolerance): the color key is documented as applying only to raw-sample images, so a
`DCTDecode` image is never masked. The `JPXDecode` and `CCITTFaxDecode` paths return through the same special-filter
branch as `DCTDecode` and are covered by that structure rather than by their own scenario.

#### CanvasNetPdf-PdfDocument-JpxDecode: JPXDecode Images Are Decoded and Composited

**Test**: `PdfDocument_Images_Jpx_RealEncoderFixture_RendersCloseToSourcePixels`

`PdfDocumentJpxTests.cs` embeds JPEG 2000 streams produced by the test-only `Jpeg2000TestEncoder`
(linked into the PDF test project from `DemaConsulting.CanvasNet.Tests/Codecs`, not duplicated)
and asserts the composited pixel. `PdfDocument_Images_Jpx_RealEncoderFixture_RendersCloseToSourcePixels`
embeds a gray JP2 generated by ImageMagick/OpenJPEG (`Jpeg2000Fixtures/gray.jp2`, linked from the
core test project) and asserts the rendered page matches its source PNG within a mean-absolute-difference
bound (the renderer resamples) with the area outside the image left transparent.

#### CanvasNetPdf-PdfDocument-JpxColorSpace: An Explicit /ColorSpace Overrides the JP2 Color Space

**Tests**: `PdfDocument_Images_Jpx_ExplicitDeviceRgb_HonorsColorSpace`,
`PdfDocument_Images_Jpx_ExplicitDeviceCmyk_HonorsColorSpace`,
`PdfDocument_Images_Jpx_IccBasedColorSpace_ResolvesByComponentCount`,
`PdfDocument_Images_Jpx_IndexedColorSpace_OverridesJp2ColorSpace`

Explicit `DeviceRGB`/`DeviceCMYK`, `ICCBased` (by component count) and `Indexed` color spaces assert `/ColorSpace`
overrides the JP2's own.

#### CanvasNetPdf-PdfDocument-JpxOwnColorSpace: Without /ColorSpace the JP2 Color Space Is Used

**Tests**: `PdfDocument_Images_Jpx_GrayWithoutColorSpace_UsesJp2ColorSpace`,
`PdfDocument_Images_Jpx_RgbWithoutColorSpace_UsesJp2ColorSpace`,
`PdfDocument_Images_Jpx_CmykWithoutColorSpace_UsesJp2ColorSpace`

Gray, RGB and CMYK streams without `/ColorSpace` assert the JP2's own color space is used.

#### CanvasNetPdf-PdfDocument-JpxSMaskInDataAlpha: /SMaskInData 1 Applies the Opacity Channel

**Test**: `PdfDocument_Images_Jpx_SMaskInDataOne_AppliesAlphaChannel`

A four-component JP2 with a `cdef` opacity channel is painted with `/SMaskInData 1`; the rendered alpha equals the
channel.

#### CanvasNetPdf-PdfDocument-JpxSMaskInDataIgnored: /SMaskInData 0 Ignores the Opacity Channel

**Test**: `PdfDocument_Images_Jpx_SMaskInDataZero_IgnoresAlphaChannel`

The same JP2 painted with `/SMaskInData 0` renders fully opaque.

#### CanvasNetPdf-PdfDocument-JpxSMaskInDataUnpremultiply: /SMaskInData 2 Un-Premultiplies the Color

**Tests**: `PdfDocument_Images_Jpx_SMaskInDataTwo_UnpremultipliesColor`,
`PdfDocument_Images_Jpx_SMaskInDataTwoCmyk_UnpremultipliesBeforeConversion`

The CMYK case premultiplies a full-strength cyan by alpha 128 and asserts the result is the exact cyan of the
unpremultiplied sample, which would not hold if the un-premultiply ran after the CMYK to RGB conversion.

#### CanvasNetPdf-PdfDocument-JpxSMaskPrecedence: An Explicit /SMask Wins Over /SMaskInData

**Test**: `PdfDocument_Images_Jpx_SMaskAndSMaskInData_SMaskWins`

An image with both an explicit `/SMask` and `/SMaskInData 1` takes its alpha from the `/SMask`.

#### CanvasNetPdf-PdfDocument-JpxLeadingFilters: JPXDecode After Another Filter Still Decodes

**Test**: `PdfDocument_Images_Jpx_CombinedWithAnotherFilter_DecodesAfterLeadingFilters`

A JP2 stream armored with `/Filter [/ASCIIHexDecode /JPXDecode]` is decoded after the leading filter.

#### CanvasNetPdf-PdfDocument-JpxMalformedData: Garbage JPXDecode Data Skips the Image

**Test**: `PdfDocument_Images_Jpx_GarbageData_SkipsImageAndNotesMalformedData`

Garbage data leaves the image unpainted with a `pdf-image-malformed` warning and paints the rest of the page.

#### CanvasNetPdf-PdfDocument-JpxTruncatedData: Truncated JPXDecode Data Skips the Image

**Test**: `PdfDocument_Images_Jpx_TruncatedData_SkipsImageAndNotesMalformedData`

Truncated JPEG 2000 data leaves the image unpainted with a `pdf-image-malformed` warning and paints the rest of the
page.

#### CanvasNetPdf-PdfDocument-JpxOversizedDimensions: An Oversized JPX Header Skips the Image

**Test**: `PdfDocument_Images_Jpx_OversizedHeader_SkipsImageAndNotesMalformedData`

A codestream header patched to 100000x100000 is rejected by the explicit decoder limits before any plane is allocated;
the image is skipped with a `pdf-image-malformed` warning.

#### CanvasNetPdf-PdfDocument-JpxPatternColorSpace: A /Pattern /ColorSpace Skips the JPX Image

**Test**: `PdfDocument_Images_Jpx_PatternColorSpace_SkipsImageAndNotesMalformedData`

A `/Pattern` `/ColorSpace` skips the image with a `pdf-image-malformed` warning.

#### CanvasNetPdf-PdfDocument-JpxColorSpaceComponentMismatch: A Component-Count Mismatch Skips the JPX Image

**Test**: `PdfDocument_Images_Jpx_ColorSpaceComponentMismatch_SkipsImageAndNotesMalformedData`

A `/ColorSpace` whose component count differs from the decoded data skips the image with a `pdf-image-malformed`
warning.

#### CanvasNetPdf-PdfDocument-JpxInvalidSMaskInData: An Invalid /SMaskInData Skips the JPX Image

**Test**: `PdfDocument_Images_Jpx_InvalidSMaskInData_SkipsImageAndNotesMalformedData`

An `/SMaskInData` outside 0, 1 and 2 skips the image with a `pdf-image-malformed` warning.

#### CanvasNetPdf-PdfDocument-JpxUnsupportedCombination: A /ColorSpace Over a JP2 Palette Skips the Image

**Test**: `PdfDocument_Images_Jpx_ColorSpaceOverJp2Palette_SkipsImageAndNotesUnsupportedFeature`

A `/ColorSpace` over JP2 data with its own palette skips the image with an `Unsupported` note; the palette alone (no
override) renders.

#### CanvasNetPdf-PdfDocument-JpxIndexedNonEightBit: An Indexed JPX Image Over Non-8-Bit Samples Skips the Image

**Test**: `PdfDocument_Images_Jpx_IndexedColorSpaceNonEightBit_SkipsImageAndNotesUnsupportedFeature`

An `Indexed` space over 4-bit samples (the decoder scales samples to 8 bits) skips the image with an `Unsupported`
note.

#### CanvasNetPdf-PdfDocument-JpxIndexedSMaskInDataUnpremultiply: Indexed With /SMaskInData 2 Skips the JPX Image

**Test**: `PdfDocument_Images_Jpx_SMaskInDataTwoIndexed_SkipsImageAndNotesUnsupportedFeature`

An `Indexed` space with `/SMaskInData 2` (premultiplied indices are meaningless) skips the image with an `Unsupported`
note.

#### CanvasNetPdf-PdfDocument-FormXObjects: Do Executes Nested Form XObject Content Streams

**Tests**: `PdfDocument_Images_DoOperator_FormXObject_PaintsNestedContentStream`,
`PdfDocument_Images_DoOperator_FormXObjectWithMatrix_AppliesMatrixToNestedContent`,
`PdfDocument_Images_DoOperator_FormXObjectWithoutOwnResources_FallsBackToInvokingResources`,
`PdfDocument_Images_DoOperator_FormXObjectWithOwnResources_TakesPrecedenceOverInvokingResources`,
`PdfDocument_Images_DoOperator_NestedFormXObjects_RestoresGraphicsStateAfterReturn`,
`PdfDocument_Images_DoOperator_SelfReferencingFormXObject_IsSkipped`

Places a `/Subtype /Form` XObject whose own content stream fills a rectangle, asserting the
rectangle's device footprint is painted and a pixel outside it remains blank - proving the Form's
decoded content bytes are actually executed, not skipped. Places a Form XObject declaring its own
`/Matrix` (a translation), asserting the rectangle lands at the matrix-translated device position
and that its un-translated position is left unpainted - proving `/Matrix` is concatenated into the
CTM using the same left-multiply convention as `cm`. Places a Form XObject with no `/Resources` of
its own that references a `/ColorSpace` name declared only in the invoking page's `/Resources`,
asserting the expected color is painted - proving resource-scope fallback. Places a Form XObject
whose own `/Resources` declares the same color-space name differently (a different
component-count color space) than the invoking page's `/Resources`, asserting the Form's own
definition is used (a wrong-arity `sc` would otherwise be ignored) - proving
resource-scope precedence. Places a two-level-deep nested Form XObject (an outer Form invoked by
the page, itself invoking an inner Form, with a `cm` scale applied along the way), asserting the
inner Form's content paints at the correctly compounded transform and that the invoking page's own
painting performed after the outer `Do` returns lands at its own normal, unscaled position -
proving the nested CTM mutations do not leak back out.

#### CanvasNetPdf-PdfDocument-FormSelfReferenceSkipped: A Self-Referencing Form Is Skipped

**Test**: `PdfDocument_Images_DoOperator_SelfReferencingFormXObject_IsSkipped`

Renders a Form XObject that invokes itself by name (falling back to the invoking page's `/Resources/XObject`) and
asserts `Render` returns normally, with the form's own content before the cycle painted, rather than hanging, crashing
the test process or throwing (PdfKit reports the recursive form and CanvasNet.Pdf records it).

#### CanvasNetPdf-PdfDocument-FontResolution: Font Resolution Prefers the Embedded Program, Substitutes Otherwise

**Tests**: `PdfDocument_BuildResolvedFont_EmbeddedFontFileTakesPriorityOverFallback`,
`PdfDocument_Fonts_Type1_DispatchesToSimpleFontResolution_PaintsGlyphInk`,
`PdfDocument_Fonts_Type1_NoFontFile_ResolvesViaFallback`,
`PdfDocument_Fonts_SimpleFont_NoFontDescriptorAtAll_ResolvesViaFallback`

Builds a `/Subtype /TrueType` font dictionary with both an embedded `/FontFile2` stream and a deliberately unmatched
`/BaseFont` name, asserting the embedded synthetic font's own known glyph shape is what gets rendered - not a fallback
font's differently-shaped glyph - proving an embedded font always wins over fallback substitution. A `/Type1` font
dictionary paints its embedded Type 1 program's own glyph ink, and a `/Type1` font with no `/FontFile` is substituted
exactly like an equivalent `/TrueType` font (see `CanvasNetPdf-PdfDocument-Type1FontResolution` and
`CanvasNetPdf-PdfDocument-FontFallback`). A font dictionary with no `/FontDescriptor` entry at all (as PDF 32000-1
§9.6.2.2 permits for the standard 14 fonts, and several real-world producers - for example ReportLab - emit) is
substituted rather than rejected.

#### CanvasNetPdf-PdfDocument-FontResolutionTolerance: Unusable or Undeclared Fonts Do Not Fail the Page

**Tests**: `PdfDocument_Fonts_MultipleMasterSubtype_IsRenderedLeniently`,
`PdfDocument_Fonts_UndefinedFontName_IsTolerated`

A `/MMType1` font, and a `Tf` that names a font absent from `/Resources/Font`, are rendered; asserts `Render` completes
without throwing (the font is substituted, or the text skipped) and the rest of the page still paints.

#### CanvasNetPdf-PdfDocument-CompositeFontDispatch: Type0/Identity-H Text Is Drawn Through Its Descendant

**Test**: `PdfDocument_ShowText_Type0_TwoByteCodes_ShowsEachGlyphAtCorrectPosition`

Shows two 2-byte codes via `Tj` and asserts each glyph is painted at the position its own declared/default width
determines - proving the shared 2-byte decode and descendant-font dispatch is validated and exercised independently of
which descendant font subtype is ultimately resolved.

#### CanvasNetPdf-PdfDocument-CompositeFontTolerance: A Damaged Composite Font Is Skipped, Not Thrown

**Tests**: `PdfDocument_Fonts_Type0_NonIdentityHEncoding_IsTolerated`,
`PdfDocument_Fonts_Type0_MissingDescendantFonts_IsTolerated`,
`PdfDocument_Fonts_Type0_DescendantFontsNotSingleElement_IsTolerated`,
`PdfDocument_ShowText_Type0_OddByteLengthString_IsTolerated`

A `[Theory]` declares `/Encoding` as an arbitrary other name and, separately, `/Identity-V`; a Type0 font with no
`/DescendantFonts` and one with a two-element `/DescendantFonts` array are declared; and an odd-byte-length string is
shown against a composite font via `Tj`. In every case `Render` completes without throwing and the text that cannot be
decoded is skipped.

#### CanvasNetPdf-PdfDocument-CidFontType2FontResolution: CIDFontType2 TrueType Descendant Resolves via CIDToGIDMap

**Tests**: `PdfDocument_Fonts_Type0_IdentityHCidFontType2_ResolvesEmbeddedFont`,
`PdfDocument_Fonts_Type0_CidToGidMapIdentity_UsesCidAsGid`,
`PdfDocument_Fonts_Type0_CidToGidMapStream_RemapsCidToGid`,
`PdfDocument_Fonts_Type0_CidToGidMapStream_OutOfRangeCid_MapsToNotdef`,
`PdfDocument_Fonts_Type0_NoEmbeddedFontFile_IsTolerated`

Builds a `/Subtype /Type0`/`/Encoding /Identity-H` font dictionary naming a single
`/Subtype /CIDFontType2` descendant font with an embedded `/FontFile2`, asserting resolution
succeeds and the embedded font is what gets used. Declares a descendant `/CIDToGIDMap` of the
name `/Identity`, asserting a shown CID maps to the identical glyph index; separately declares a
`/CIDToGIDMap` stream remapping a CID to a different glyph index, asserting the remapped (not
identical) glyph index is used, and that a CID beyond the stream's own table length maps to glyph
`0`/`.notdef`. Declares a descendant font with no embedded `/FontFile2` (still `/CIDFontType2`),
asserting `Render` completes without throwing (the descendant is drawn with a substitute font). The system scenario
opens a hand-authored fixture (`text-composite-truetype-identity-h.pdf`) declaring a real embedded Open Sans descendant
font with a deliberately non-identity `/CIDToGIDMap`, independently reloads the same font, and asserts specific
stroke/counter/corner pixels (see `../canvas-net-pdf.md`).

#### CanvasNetPdf-PdfDocument-CidFontType0FontResolution: CIDFontType0 CFF Descendant Resolves via Shape Sniffing

**Tests**: `PdfDocument_Fonts_Type0_CidFontType0_NoFontFile3_IsTolerated`,
`PdfDocument_Fonts_Type0_CidFontType0_OpenTypeCff_ResolvesEmbeddedFont`,
`PdfDocument_Fonts_Type0_CidFontType0_NonStandardCidToGidMap_IsIgnored`,
`PdfDocument_Fonts_Type0_CidFontType0_MismatchedSubtype_SfntBytes_ResolvesEmbeddedFont`,
`PdfDocument_Fonts_Type0_CidFontType0_MissingFontFile3Subtype_ResolvesEmbeddedFont`,
`PdfDocument_Fonts_Type0_CidFontType0_UnrecognizedFontFile3Bytes_SkipsTextAndNotesUnsupportedFont`,
`PdfDocument_Fonts_Type0_CidFontType0_MalformedCidKeyedCff_SkipsTextAndNotesTheReason`

Declares a `/Subtype /CIDFontType0` descendant whose `/FontDescriptor` has only `/FontFile2` (no `/FontFile3`),
asserting `Render` completes without throwing (a substitute font is used; the subtype itself is supported and only the
missing embedded font program is tolerated). Builds a synthetic, non-CID-keyed, `/OpenType`-wrapped CFF `/FontFile3`
(via `SyntheticFontBuilder.Cff`) on a `/CIDFontType0` descendant, asserting resolution succeeds and real glyph ink
paints via identity CID-to-glyph-index; separately declares a non-standard `/CIDToGIDMap /Identity` entry on such a
descendant, asserting it is ignored (the identity map is used regardless, since `/CIDToGIDMap` is not a valid key for
this subtype). `LoadCidFontType0Font` sniffs the `/FontFile3` stream's own decoded bytes for a recognized SFNT container
or a structurally plausible bare CFF header rather than gating on the stream's declared `/Subtype`: a `[Theory]` builds
a well-formed, SFNT-wrapped (`'OTTO'`) CFF program and declares the `/FontFile3` stream's own `/Subtype` as `/Type1C`
and, separately, `/CIDFontType0C` - a deliberate mismatch between the declared name and the stream's actual SFNT-wrapped
shape - asserting resolution still succeeds and real glyph ink paints; a further test omits the `/Subtype` key from the
`/FontFile3` stream entirely (same SFNT-wrapped bytes), asserting the same successful resolution (a missing `/Subtype`
is no longer treated any differently than a mismatched one, since the declared name is never consulted for dispatch). A
separate test supplies decoded bytes that are neither a recognized SFNT container nor a structurally plausible bare CFF
header (a short synthetic literal byte sequence, not derived from any real-world font), asserting the text is skipped
(its area is unpainted) with an `Unsupported` note - the one shape genuinely still unreadable. Builds an
`/OpenType`-wrapped `/FontFile3` whose embedded CFF program's Top DICT declares `ROS` but has no `FDArray` (a malformed
CID-keyed CFF, via `SyntheticFontBuilder.Cff(..., includeRos: true)`), asserting the text is skipped, and that the
single `pdf-font-malformed` warning names the font and carries the reason (`FDArray`): the loader's
`InvalidDataException`, from `Fonts.CffTable.Parse`, is caught once per font by the font cache and never silent. The
system scenario opens an entirely synthetic fixture (`text-composite-cff-cidfonttype0-identity-h.pdf`) whose
`/CIDFontType0` descendant embeds a synthetic, non-CID-keyed, `/OpenType`-wrapped CFF program with no `/CIDToGIDMap`
declared, and asserts real glyph ink paints at the analytically-known position of its hand-designed square glyph (see
`../canvas-net-pdf.md`).

#### CanvasNetPdf-PdfDocument-CidKeyedCffFontResolution: CID-Keyed CFF Descendants Map CIDs Through the Charset

**Tests**: `PdfDocument_Fonts_Type0_CidFontType0C_BareCidKeyedCff_MapsCidThroughCharset`,
`PdfDocument_Fonts_Type0_CidFontType0_OpenTypeCidKeyedCff_MapsCidThroughCharset`,
`PdfDocument_Load_TextCompositeCidFontType0CSubsetFixture_DrawsBodyTextWithoutNotes`

Builds a synthetic CID-keyed CFF program (`SyntheticCidKeyedCff.Build`: `ROS`, one Font DICT, an `FDSelect` and a
`charset`) whose glyph 1 is a filled square with CID 7 and whose glyph 2 is empty with CID 1, and embeds it on a
`/CIDFontType0` descendant as a bare `/FontFile3` with `/Subtype /CIDFontType0C` and, separately, as the `CFF` table of
an `OTTO` font. A `[Theory]` shows CID 7 and asserts the square paints at the analytically known position, then shows
CID 1 and asserts the same pixel is unpainted: an identity CID-to-glyph-index mapping would draw nothing for CID 7
(glyph 7 does not exist) and the square for CID 1, so both rows fail unless the charset is used. Each asserts no render
note is recorded. The fixture scenario renders the real-world PrintMark page
`text-cidfonttype0c-subset-source-sans.pdf` (two subsetted Source Sans 3 fonts, bare CID-keyed CFF,
non-contiguous CIDs; see `PdfFixtures/README.md` for provenance and license) at one pixel per point, asserts no note is
recorded and that the body paragraph's rows hold about 2,100 painted pixels (the range 1,500 to 3,000), where the
paragraph was blank before CID-keyed CFF support.

#### CanvasNetPdf-PdfDocument-CompositeFontWidths: Shared /DW//W Width Resolution Across Descendant Subtypes

**Tests**: `PdfDocument_Fonts_Type0_Widths_DwDefault1000_DeterminesAdvance`,
`PdfDocument_Fonts_Type0_Widths_WArrayIndividualForm_DeterminesAdvance`,
`PdfDocument_Fonts_Type0_Widths_WArrayRangeForm_DeterminesAdvance`,
`PdfDocument_Fonts_Type0_Widths_MalformedWArray_IsTolerated`,
`PdfDocument_Fonts_Type0_CidFontType0_Widths_WArrayIndividualForm_DeterminesAdvance`

Declares a descendant font with no `/W` array, asserting the shown code's advance matches the default `/DW` of `1000`;
separately declares a `/W` array using the `c [w1 w2 ... wn]` individual-width sub-form and, separately, the
`cFirst cLast w` range sub-form, asserting the shown code's advance matches the declared width in each case; declares a
malformed `/W` array shape, asserting `Render` completes without throwing (the malformed entry is ignored). A further
test repeats the individual-width sub-form assertion against a `/CIDFontType0` descendant - proving the same `/DW`/`/W`
width-resolution logic applies identically regardless of which descendant-font outline flavor is resolved.

#### CanvasNetPdf-PdfDocument-Type1FontResolution: Embedded Classic Type 1 FontFile Resolves, a Malformed One Is Skipped

**Tests**: `PdfDocument_Fonts_Type1_DispatchesToSimpleFontResolution_PaintsGlyphInk`,
`PdfDocument_Fonts_Type1_EmbeddedFontFileTakesPriorityOverFallback`,
`PdfDocument_Fonts_Type1_NoFontFile_ResolvesViaFallback`,
`PdfDocument_Fonts_Differences_Uni03BCName_ResolvesViaEnrichedEmbeddedType1FontGlyphMap`,
`PdfDocument_Load_TextEmbeddedType1FontFixture_PaintsVisibleGlyphInk`,
`PdfDocument_Load_TextStandard14Type1NoFontFileFixture_PaintsVisibleSubstituteGlyphInk`

Builds a `/Subtype /Type1` font dictionary with an embedded, entirely synthetic, classic PostScript
`/FontDescriptor/FontFile` program (via `SyntheticFontBuilder.Type1`, declaring `.notdef`/`space`/`A` glyphs, `A` a
filled square outline), asserting the embedded font's own square glyph paints at the position its font-design-space
coordinates and text-space placement determine - proving `LoadType1Font`'s decode/`Fonts.TrueTypeFont.LoadType1`/
`ResolveEncoding`-via-`CodepointToStandardGlyphName` pipeline resolves end to end. A second test builds the same
embedded program under a deliberately unmatched `/BaseFont` family name, asserting the embedded font's own known glyph
shape (not a fallback font's differently-shaped glyph) is what gets painted - proving an embedded `/FontFile` always
wins over fallback substitution, exactly like the `/FontFile2` precedent. A `/Subtype /Type1` font dictionary with a
recognized Standard-14 `/BaseFont` and no `/FontFile`/`/FontFile2`/`/FontFile3` at all asserts resolution succeeds via
`ResolveFallbackFont` and paints visible substitute glyph ink, mirroring the `/TrueType` equivalent in
`CanvasNetPdf-PdfDocument-FontFallback`. As of Phase C, a `/Subtype /Type1` descriptor declaring only `/FontFile3` (no
`/FontFile`/`/FontFile2`) is no longer unreadable here at all; see `CanvasNetPdf-PdfDocument-Type1CFontResolution`
immediately below for its own resolution and skipped cases. An embedded `/FontFile` stream declaring only `/Length2` (no
`/Length1` at all) asserts the text is skipped with a malformed-font note; separately, a
`BuildEmbeddedType1FontResources(omitLength2: true)` stream declaring only `/Length1` does the same; separately, a
stream declaring a non-numeric `/Length2` value (`/NotANumber`) does as well - proving all three malformed-length cases
skip the font, and that both lengths are read from the `/FontFile` stream's own dictionary (never the descriptor's). A
further test, `PdfDocument_Fonts_Differences_Uni03BCName_ResolvesViaEnrichedEmbeddedType1FontGlyphMap`, proves this
classic `/FontFile` path's own call into `LoadType1Font` also receives the font dictionary's enriched
codepoint-to-glyph-name map: a `/Differences` array names a code `/uni03BC`, and the embedded classic Type 1 program's
own charstrings spell their one non-`.notdef` glyph with that exact literal name, so the glyph paints only because
`LoadType1Font` is passed (and consults) the enriched map rather than the generic `CodepointToStandardGlyphName` reverse
map alone - the same enrichment proven for the Type1C/CFF path by `CanvasNetPdf-PdfDocument-Type1CFontResolution`'s own
matching test below, now proven for the classic `/FontFile` path too. Two fixture-conformance tests open the new
hand-authored, entirely synthetic `text-embedded-type1-font.pdf` and `text-standard14-type1-no-fontfile.pdf` fixtures
(see `PdfFixtures\README.md`) and assert visible painted ink from each. The system scenario opens a synthetic Type 1
fixture and asserts the analytically-known painted-pixel position of its hand-designed square glyph (see
`../canvas-net-pdf.md`).

#### CanvasNetPdf-PdfDocument-Type1FontMalformedSkipped: A Malformed Type 1 Program's Text Is Skipped

**Tests**: `PdfDocument_Fonts_Type1_FontFileMissingLength1_SkipsTextAndNotesMalformedFont`,
`PdfDocument_Fonts_Type1_FontFileMissingLength2_SkipsTextAndNotesMalformedFont`,
`PdfDocument_Fonts_Type1_FontFileNonNumericLength2_SkipsTextAndNotesMalformedFont`

An embedded `/FontFile` stream declaring only `/Length2`, one declaring only `/Length1`, and one declaring a non-numeric
`/Length2` (`/NotANumber`) each leave the text unpainted, with one `pdf-font-malformed` warning, while a square painted
beside the text is still painted; both lengths are read from the `/FontFile` stream's own
dictionary (never the descriptor's).

#### CanvasNetPdf-PdfDocument-Type1CFontResolution: Type1C/CFF FontFile3 Resolves via Shape Sniffing, Unrecognized Bytes Skip the Text

**Tests**: `PdfDocument_Fonts_Type1_FontFile3Type1C_ResolvesEmbeddedFont_PaintsGlyphInk`,
`PdfDocument_Fonts_Type1_MismatchedSubtype_BareCffBytes_ResolvesEmbeddedFont`,
`PdfDocument_Fonts_Type1_MissingFontFile3Subtype_ResolvesEmbeddedFont`,
`PdfDocument_Fonts_Type1_UnrecognizedFontFile3Bytes_SkipsTextAndNotesUnsupportedFont`,
`PdfDocument_Fonts_Differences_ThinspaceName_ResolvesAndPaintsEmbeddedGlyph`,
`PdfDocument_Fonts_Differences_Uni03BCName_ResolvesViaEnrichedEmbeddedFontGlyphMap`,
`PdfDocument_Load_TextType1CDifferencesAglLigaturesFixture_PaintsVisibleGlyphInk`

Builds a `/Subtype /Type1` font dictionary with an embedded, entirely synthetic, bare Type1C/CFF
`/FontDescriptor/FontFile3` stream (via `SyntheticFontBuilder.Cff`, declaring a `/Subtype
/Type1C` stream dictionary, a custom charset mapping a filled-square `A` glyph, and no SFNT/
OpenType wrapper of any kind), asserting the embedded font's own square glyph paints at the
position its font-design-space coordinates and text-space placement determine - proving
`LoadType1CFont`'s decode/`Fonts.TrueTypeFont.LoadType1C`/`ResolveEncoding`-via-`CodepointToStandardGlyphName`
pipeline resolves end to end, reached only because `/FontFile` is
absent (`LoadType1Font`'s own loader never runs). As of Phase 18, `LoadType1CFont` sniffs the
`/FontFile3` stream's own decoded bytes for a recognized SFNT container or a structurally
plausible bare CFF header rather than gating on the stream's declared `/Subtype`: a `[Theory]`
builds the same well-formed, bare (non-SFNT-wrapped) CFF program and declares the `/FontFile3`
stream's own `/Subtype` as `/OpenType` and, separately, `/CIDFontType0C` - a deliberate mismatch
between the declared name and the stream's actual bare-CFF shape - asserting resolution still
succeeds and the embedded square glyph's own ink paints, exactly like the matching-subtype case
above; a further test omits `/Subtype` from the `/FontFile3` stream entirely (same bare-CFF
bytes), asserting the same successful resolution (a missing `/Subtype` is no longer treated any
differently than a mismatched one, since the declared name is never consulted for dispatch) -
mirroring `CanvasNetPdf-PdfDocument-CidFontType0FontResolution`'s own shape-sniffing tests for
`/CIDFontType0`. A separate test supplies decoded bytes that are neither a recognized SFNT
container nor a structurally plausible bare CFF header (a short synthetic literal byte sequence,
not derived from any real-world font), asserting the text is skipped with an `Unsupported` note whose feature is
`pdf-font-fontfile3-unrecognized-shape` - the one shape genuinely still unreadable, regardless of
the stream's declared `/Subtype`.

A later pair of tests, `PdfDocument_Fonts_Differences_ThinspaceName_ResolvesAndPaintsEmbeddedGlyph`
and `PdfDocument_Fonts_Differences_Uni03BCName_ResolvesViaEnrichedEmbeddedFontGlyphMap`, prove
`LoadType1CFont` no longer passes the same generic, document-independent
`CodepointToStandardGlyphName` reverse map every embedded Type1/Type1C font previously received
regardless of its own font dictionary's `/Encoding`: each builds a `BuildEmbeddedType1CFontResources`
font whose own CFF charset names its one non-`.notdef` glyph with a literal, non-generic name
(`"thinspace"`, `"uni03BC"`) matching a `/Differences` array that remaps code `65` to that exact
name, and asserts the embedded font's square glyph still paints - the `uni03BC` case specifically
proves the fix's enrichment step is load-bearing (not merely the new Adobe Glyph List `uniXXXX`
hex-codepoint fallback alone), since `StandardGlyphNames`'s own pre-existing `"mu"` entry maps to
`U+00B5` (MICRO SIGN) rather than `U+03BC` (GREEK SMALL MU), so the generic reverse map has no
name at all for codepoint `U+03BC` for the embedded-font loader to find on its own; only because
`BuildResolvedSimpleFont` now builds this per-font-dictionary enriched map - from the generic map,
then overwritten with each of this font's own `/Differences`-declared literal names, per
codepoint, before either embedded-font loader runs - does the loader ever see `"uni03BC"` at all.
A real-world fixture-conformance test,
`PdfDocument_Load_TextType1CDifferencesAglLigaturesFixture_PaintsVisibleGlyphInk`, opens the
trimmed, genuinely real-world `text-type1c-differences-agl-ligatures.pdf` fixture (see
`PdfFixtures\README.md`) - two actual embedded, subsetted Type1C fonts (`Gotham-Bold`/
`Gotham-Book`) whose own `/Differences` arrays name glyphs (`/uni03BC`, `/thinspace`) this exact
regression previously left unresolved - and asserts visible glyph ink paints; this fixture's
content stream also genuinely contains an `/f_f` ligature-glyph name (an AGL underscore-ligature
decomposition naming the "ff" ligature glyph) against real body text, which this fix also allows
to resolve via `TryResolveLigatureUnderscoreName` - but this broad fixture test only asserts "some
ink paints somewhere" on the whole page (a page that already painted ink before this fix, from the
unrelated text surrounding the ligature), so it cannot by itself distinguish a resolved `/f_f`
glyph from an unresolved tofu glyph; the dedicated, isolated proof that the mechanism itself works
is `PdfDocument_Fonts_Differences_LigatureUnderscoreName_ResolvesViaEnrichedEmbeddedFontGlyphMap`
above, which pixel-asserts the specific glyph position against a synthetic embedded font built
for exactly that purpose.

#### CanvasNetPdf-PdfDocument-Type1CFontUnrecognizedSkipped: Unrecognized FontFile3 Bytes Skip the Text

**Test**: `PdfDocument_Fonts_Type1_UnrecognizedFontFile3Bytes_SkipsTextAndNotesUnsupportedFont`

Supplies `/FontFile3` bytes that are neither a recognized SFNT container nor a structurally plausible bare CFF header
and asserts the text is not drawn and one `Unsupported` note is recorded, whatever the stream's declared `/Subtype`;
`Render` does not throw.

#### CanvasNetPdf-PdfDocument-Type3FontResolution: Type3 Fonts Resolve Required Fields, Widths Scale Through FontMatrix

**Tests**: `PdfDocument_Fonts_Type3_MinimalFont_DifferencesAndCharProcs_PaintsGlyphInk`,
`PdfDocument_Fonts_Type3_Widths_ScaledViaFontMatrix_DeterminesAdvance`,
`PdfDocument_Fonts_Type3_UnmappedCode_NoDifferencesEntry_PaintsNothingButAdvances`,
`PdfDocument_Fonts_Type3_MappedGlyphNameAbsentFromCharProcs_PaintsNothingButAdvances`

Builds a minimal synthetic `/Subtype /Type3` font (via the new `BuildType3FontResources` helper,
mirroring `BuildEmbeddedType1CFontResources`'s own established pattern) declaring a single glyph
(code `65`/`'A'`, mapped via an inline `/Encoding`/`/Differences` entry to glyph name `/Square`,
whose `/CharProcs` content stream paints a filled design-space rectangle) and asserts `Tj` paints
that rectangle's ink at the device location its default `/FontMatrix`
(`[0.001 0 0 0.001 0 0]`) scales it to - the identical pixel assertion the embedded Type1/
TrueType font tests already use for the same design-space rectangle, proving `BuildResolvedFont`'s
`/Type3` dispatch and `PaintType3Glyph`'s basic glyph-procedure execution end to end. A second
test shows two glyphs in one `Tj` under a deliberately non-conventional `/FontMatrix`
(`[0.0025 0 0 0.001 0 0]`) and a `/Widths` entry of `1000`, asserting the second glyph's device
position reflects the first glyph's `/FontMatrix`-scaled advance (`1000 * 0.0025 * 20pt = 50`
units) and explicitly asserting the second glyph does *not* appear at the position a
`/1000`-divided-width convention (the simple/composite-font convention) would have produced
instead - proving `ResolvedType3Font.Resolve`'s width computation is genuinely `/FontMatrix`-
scaled, not merely accepting and ignoring `/FontMatrix` in favor of the ordinary `/1000`
convention. Two further tests each show an unmapped glyph (one via a character code entirely
absent from `/Differences`, one via a code mapped to a glyph name absent from `/CharProcs`)
followed by a second, correctly-mapped glyph, asserting no exception is thrown, nothing paints
for the unmapped glyph, and the second glyph's device position still reflects the unmapped code's
own declared `/Widths` advance - proving both missing-glyph leniency cases advance correctly
without painting. The malformed-dictionary cases are verified by `CanvasNetPdf-PdfDocument-Type3FontTolerance` below
(a `[Theory]` over a missing `/FontMatrix`, a missing `/CharProcs`, a `/FontMatrix` of the wrong length or with a
non-number entry, and a `/CharProcs` that is not a dictionary: `Render` returns without throwing and the glyph is not
painted).

#### CanvasNetPdf-PdfDocument-Type3FontTolerance: A Malformed Type 3 Dictionary Skips the Glyph

**Test**: `PdfDocument_Fonts_Type3_MalformedFontDictionary_IsTolerated`

Builds `/Subtype /Type3` fonts with a missing `/FontMatrix`, a missing `/CharProcs`, a `/FontMatrix` of the wrong length
(5 or 7 elements) or with a name in place of a number, and `/CharProcs 42` (not a dictionary); in every case `Render`
returns without throwing and the affected glyph is not painted.

#### CanvasNetPdf-PdfDocument-Type3GlyphPainting: Glyph Procedures Paint via FontMatrix and Font-Scoped Resources

**Tests**: `PdfDocument_Fonts_Type3_NonDefaultFontMatrix_ScalesGlyphGeometry`,
`PdfDocument_Fonts_Type3_NoOwnResources_FallsBackToOuterPageResources`,
`PdfDocument_Fonts_Type3_OwnResourcesTakePrecedenceOverPageResources_UsesFontResources`

Builds the same single-glyph filled-rectangle `/Subtype /Type3` font as
`CanvasNetPdf-PdfDocument-Type3FontResolution`'s own minimal-font test, but under a deliberately
non-default, anisotropic `/FontMatrix` (`[0.002 0 0 0.0015 0 0]` - different horizontal and
vertical scales, neither of which is the conventional `0.001`), asserting the rectangle paints at
the device location this `/FontMatrix` (empirically verified against the implementation's own
rasterization) scales it to, and explicitly asserting a device pixel that lies inside the region
the rectangle *would* occupy under the conventional (but, for this font, wrong) `0.001`
`/FontMatrix` scale - yet outside this font's own correctly-scaled region - is left blank: the
highest-risk proof in this feature's test suite, per the implementation plan, since it
distinguishes "`/FontMatrix` genuinely consulted for glyph-matrix composition" from "`/FontMatrix`
accepted but silently ignored in favor of a hardcoded assumption". A further test declares a
glyph procedure that invokes a Form XObject (`/Fm0`) declared only in the invoking page's own
`/Resources` (the Type 3 font itself declares no `/Resources` of its own), asserting the Form's
own content paints at the expected glyph-matrix-transformed location - proving `PaintType3Glyph`
falls back to the invoking content stream's own `/Resources` exactly like a `/Subtype /Form`
XObject with no `/Resources` of its own already does. A final test declares both the Type3 font's
own `/Resources` and the invoking page's own `/Resources` with an XObject of the same name
(`/Fm0`) painting different colors, asserting the glyph procedure's `/Fm0 Do` paints the font's
own color (not the page's) - proving `PaintType3Glyph`'s `_resources = font.Resources ?? _resources`
fallback's non-null branch (the font's own `/Resources` taking precedence) is exercised, distinct
from the preceding test's null-branch (fallback) proof.

#### CanvasNetPdf-PdfDocument-Type3GlyphStateIsolation: Glyph Procedure Graphics State Does Not Leak Out

**Test**: `PdfDocument_Fonts_Type3_GlyphProc_GraphicsStateIsolated_DoesNotLeakOut`

Uses a glyph procedure that applies `2 0 0 2 0 0 cm 1 0 0 rg` before painting its own rectangle
(under an identity `/FontMatrix`, so the glyph's own content-stream coordinates map 1:1 onto the
same device space a Form XObject's own BBox-space coordinates would), then asserts the page's
own, separately-painted rectangle - painted immediately after `Tj` returns, in the page's own
default black fill color, at its own normal unscaled position - is unaffected by the glyph
procedure's `cm`/`rg` mutations, mirroring
`PdfDocument_Images_DoOperator_NestedFormXObjects_RestoresGraphicsStateAfterReturn`'s own Form-XObject
state-isolation proof applied to `PaintType3Glyph`'s re-entrant execution instead.

#### CanvasNetPdf-PdfDocument-Type3GlyphNestingDepthGuard: Self-Referencing Glyph Procedures Are Skipped

**Test**: `PdfDocument_Fonts_Type3_SelfReferencingGlyphProc_IsTolerated`

Declares a glyph procedure for code 65 that itself re-shows code 65 via a bare `(A) Tj` (legal,
since the nested graphics-state clone inherits the outer `Tf`-selected font), asserting
`Render` returns without throwing - PdfKit skips the recursive glyph procedure at the cycle and CanvasNet.Pdf records
it, so the bounded recursion neither overflows the call stack nor hangs.

#### CanvasNetPdf-PdfDocument-Type3RenderMode3Invisible: Render Mode 3 Skips Painting but Still Advances

**Test**: `PdfDocument_Fonts_Type3_RenderMode3_SkipsGlyphProcedureButStillAdvances`

Selects render mode `3` (invisible) via `Tr` before showing two glyphs, then switches back to
render mode `0` before showing a third, asserting no ink paints at either invisible glyph's own
would-be-painted device location while the third, visible glyph paints at the origin fully
advanced by both invisible glyphs' declared widths - proving `ShowGlyph`'s render-mode-3 guard
skips `PaintType3Glyph` entirely while the shared, unconditional advance logic still runs.

#### CanvasNetPdf-PdfDocument-Type3D0D1Operators: d0/d1 Operands Parsed and Discarded, Never Affect Advance

**Tests**: `PdfDocument_Fonts_Type3_D0Operator_ParsedButDoesNotAffectAdvanceWidth`,
`PdfDocument_Fonts_Type3_D1Operator_ParsedButDoesNotAffectAdvanceWidth`,
`PdfDocument_Fonts_Type3_StrayD0D1OutsideGlyphProc_NoExceptionNoEffect`

A test declares a glyph procedure beginning `2000 0 d0` (a `wx` operand wildly different from
the font's own declared `/Widths` entry) before painting, shows the same glyph twice in one
`Tj`, and asserts the second glyph's device position reflects the font's `/Widths`-declared
advance, not a d0-driven one - proving `OpType3SetWidth` validates and discards its operands
without feeding `wx` back into layout. A further test declares a glyph procedure using the `d1`
operator (6 operands: `wx wy llx lly urx ury`) with a `wx` wildly different from the font's own
declared `/Widths` entry, mirroring the existing `d0` test's own structure, and asserts the
second of two shown glyphs lands at the `/Widths`-correct (not `d1`-driven) advance - proving
`d1`'s own 6-operand path is parsed and discarded exactly like `d0`'s. A companion test issues a
stray `d0`/`d1` pair directly in an ordinary, non-Type3 page content stream (no font ever
selected), asserting no exception and that a subsequent filled rectangle paints normally -
proving the shared `d0`/`d1` dispatch of the interpreter's device is unconditional, not gated on "currently
inside a Type3 glyph procedure".

#### CanvasNetPdf-PdfDocument-FontFallback: Non-Embedded TrueType Fonts Are Substituted

**Tests**: `PdfDocument_BuildResolvedFont_Standard14NoEmbeddedFont_ResolvesViaFallback`,
`PdfDocument_BuildResolvedFont_NonStandard14FlagsOnlyUnmatchedFamily_ResolvesViaBundledFallback`

Builds a `/Subtype /TrueType` font dictionary with a recognized Standard-14 `/BaseFont` (for example `Helvetica`) and no
`/FontFile2`, asserting `BuildResolvedFont` returns a resolved font whose underlying `Fonts.TrueTypeFont` is non-null
rather than throwing. Builds a font dictionary with a `/BaseFont` unmatched by any Standard-14 name or any plausible
system font, relying only on `/FontDescriptor/Flags`, asserting resolution still succeeds via the bundled Liberation
fallback. The system scenario (a Standard-14 Helvetica with no embedded font paints visible ink) is in
`../canvas-net-pdf.md`.

#### CanvasNetPdf-PdfDocument-SymbolicFontSkipped: Other Symbolic Fonts Without an Embedded Program Are Not Drawn

**Test**: `PdfDocument_BuildResolvedFont_SymbolicFlagWithoutEmbeddedFont_SkipsTextAndNotesIt`

Builds a font dictionary whose `/FontDescriptor/Flags` declares the `Symbolic` bit without the `Nonsymbolic` bit (and
whose `/BaseFont` is deliberately not `Symbol`/`ZapfDingbats`, so it cannot divert to the Noto substitution path) and
that the font's text is not drawn, that `Render` does not throw and that one `Unsupported` note with the feature
`pdf-font-symbolic-not-embedded` is recorded (no unrelated font is substituted); the system scenario in
`../canvas-net-pdf.md` asserts the same with other content on the page still painted. `Symbol` and `ZapfDingbats`
themselves resolve via `CanvasNetPdf-PdfDocument-SymbolFallbackFonts` and
`CanvasNetPdf-PdfDocument-ZapfDingbatsFallbackFonts`.

#### CanvasNetPdf-PdfDocument-FontFallbackGlyphCoverage: A Character the Substitute Does Not Cover Falls Through

**Tests**: `PdfDocument_BuildResolvedFont_PrimaryMatchMissesCodepoint_FallsBackToBundledLiberationSans`,
`PdfDocument_BuildResolvedFont_CharacterOutsideLiberation_FallsBackToBundledNotoMath`,
`PdfDocument_ResolveFallbackFont_OrdinaryFont_DoesNotMaterializeNotoChain`

`PdfDocument_BuildResolvedFont_PrimaryMatchMissesCodepoint_FallsBackToBundledLiberationSans`
proves the ordinary (non-Symbol/non-ZapfDingbats) substitution path's extended candidate
list (primary match, then the bundled Liberation fallback; the bundled Noto chain is consulted lazily on a
miss) actually resolves a codepoint the
primary match itself does not cover, rather than painting `.notdef`. Renders two fixtures and
asserts pixel-identity between them - "any pixel was painted" is deliberately **not** sufficient
here, since a real/synthetic `.notdef` glyph commonly has its own non-empty (visible box) outline,
so that weaker assertion would pass even without this fix. The "actual" fixture uses an unmatched
fixed-pitch family name (deliberately diverting `Fonts.SystemFontCatalog.FindBestMatchCore`'s
tier-2 generic-family matching to whichever monospace font the host provides) with
`/Encoding/Differences [1 /uni0237]` mapping code `1` to U+0237 (LATIN SMALL LETTER DOTLESS J) - a
codepoint present in the bundled `LiberationSans-Regular.ttf` but absent from
`LiberationMono-Regular.ttf`/`LiberationSerif-Regular.ttf` (confirmed via `fontTools`), so a
fixed-pitch request's likely system substitute (for example Courier New, itself also missing
U+0237) must fall through to the bundled Liberation Sans fallback to resolve it at all. The
"reference" fixture sidesteps `Fonts.SystemFontCatalog.FindBestMatch`'s own host-dependent
behavior entirely by embedding the bundled `LiberationSans-Regular.ttf` bytes directly as its own
`/FontFile2` (read via reflection over `Fonts.SystemFontCatalog`'s embedded-resource assembly),
guaranteeing a deterministic, environment-independent rendering of that exact glyph to compare
against. This test was deliberately verified (via a temporary `git stash` of the production fix,
rebuild, and re-run) to fail without the fix and pass with it, confirming it is a meaningful
regression guard and not a vacuously-passing assertion.

`PdfDocument_BuildResolvedFont_CharacterOutsideLiberation_FallsBackToBundledNotoMath` covers the
third step of the same list: a fixed-pitch unmatched family whose code `1` is U+221D (PROPORTIONAL
TO), a code point that neither the host's monospace substitute nor Liberation Sans covers. It renders
the fixture, a fixture with U+E000 (the missing-glyph box that nothing covers), and a reference
fixture that embeds the bundled `NotoSansMath-Regular.ttf` bytes as its `/FontFile2`, and asserts that
the U+221D render is pixel-identical to the Noto Sans Math reference and not equal to the box render.

`PdfDocument_ResolveFallbackFont_OrdinaryFont_DoesNotMaterializeNotoChain` proves the lazy loading: the substitute list
that `ResolveFallbackFont` returns for an ordinary non-embedded font has exactly two elements (the primary match and the
plain Liberation Sans) and none of them is one of the four bundled Noto fonts (`NotoSans-Regular`,
`NotoSansMath-Regular`, `NotoSansSymbols2-Regular`, `NotoSansSymbols-Regular`), so a document whose text those two fonts
cover never lists, and so never consults or loads, the Noto chain (it is reached only through
`ResolvedSimpleFont.UseGlyphFallbackChain` on a miss, which the Noto Sans Math render above exercises). The test
recognizes the Noto fonts by identity: it obtains them through `SystemFontCatalog.LoadBundledFallbackCore`, the cache by
file name through which the chain loads its fonts too (the core assembly grants `InternalsVisibleTo` to the Pdf test
assembly for this), and compares by reference. It therefore never reads `GlyphFallback.BundledFonts` or the lazily
created process-wide chain, so it is deterministic whatever tests ran before it or run in parallel.

#### CanvasNetPdf-PdfDocument-SymbolFallbackFonts: Symbol Resolves via the Bundled Noto Priority List

**Tests**: `PdfDocument_BuildResolvedFont_SymbolFont_ResolvesViaNotoSubstituteWithoutThrowing`,
`PdfDocument_Symbol_Codes_DrawGlyphInk`

`PdfDocument_BuildResolvedFont_SymbolFont_ResolvesViaNotoSubstituteWithoutThrowing` builds a `/BaseFont /Symbol` font
dictionary with no embedded `/FontFile2` and asserts it resolves via the bundled Noto substitutes without throwing.
`PdfDocument_Symbol_Codes_DrawGlyphInk` (`PdfDocumentSymbolicEncodingTests.cs`, a `[Theory]` over `a`, `A` and `S`)
shows alpha, Alpha and Sigma through the Symbol font and asserts ink is painted, so those codes do not paint nothing or
a missing-glyph box. The system scenarios (a Symbol font with no descriptor paints visible ink, and the bundled Noto
Sans font resolves Symbol alpha to a non-zero glyph index) are in `../canvas-net-pdf.md`.

#### CanvasNetPdf-PdfDocument-ZapfDingbatsFallbackFonts: ZapfDingbats Resolves via Noto Sans Symbols 2 Then Noto Sans Symbols

**Tests**: `PdfDocument_ZapfDingbats_Codes_DrawGlyphInk`,
`PdfDocument_Fonts_ZapfDingbatsCircledDigits_PaintDistinctGlyphs`,
`PdfDocument_BuildResolvedFont_ZapfDingbatsFont_ResolvesViaNotoSubstituteWithoutThrowing`

`PdfDocument_ZapfDingbats_Codes_DrawGlyphInk` (a `[Theory]` over `!`, `4` and `l`) shows a1, a checkmark and a black
circle through the ZapfDingbats font and asserts ink is painted.
`PdfDocument_Fonts_ZapfDingbatsCircledDigits_PaintDistinctGlyphs` renders `a120` and `a150`, which only
`NotoSansSymbols-Regular.ttf` covers, and asserts that both paint ink and differ from each other (two missing-glyph
boxes would be identical). `PdfDocument_BuildResolvedFont_ZapfDingbatsFont_ResolvesViaNotoSubstituteWithoutThrowing`
builds a `/BaseFont /ZapfDingbats` font dictionary with no embedded `/FontFile2` and asserts it resolves without
throwing.

#### CanvasNetPdf-PdfDocument-SymbolZapfDingbatsBuiltInEncoding: Symbol/ZapfDingbats Use Their Built-In Encodings

**Tests**: `PdfDocument_Symbol_Codes_DrawGlyphInk`, `PdfDocument_ZapfDingbats_Codes_DrawGlyphInk`

The two theories show codes of the Symbol and ZapfDingbats built-in (Appendix D) encodings with no `/Encoding` entry and
assert ink is painted: a decoding through `/WinAnsiEncoding` would select Latin glyphs the substitute fonts do not carry
at those codes (or none), so painted ink at these codes is evidence that the built-in encoding was applied.

#### CanvasNetPdf-PdfDocument-FontEncoding, -FontEncodingDifferences and -FontEncodingTolerance: Base Encodings, Differences Overrides and Tolerated Names

**Tests**: `PdfDocument_Fonts_DefaultEncoding_IsWinAnsiEncoding`,
`PdfDocument_Fonts_StandardEncoding_DiffersFromWinAnsiEncoding`,
`PdfDocument_Fonts_StandardEncoding_Absent_DefaultWinAnsiDoesNotPaintQuoteright` (`-FontEncoding`);
`PdfDocument_Fonts_Differences_OverridesBaseEncodingCode`,
`PdfDocument_Fonts_Differences_Absent_LeavesBaseEncodingCodeUnmapped`,
`PdfDocument_Fonts_Differences_FfFfiFflLigatureNames_DoNotThrow`,
`PdfDocument_Fonts_Differences_NacuteName_DoesNotThrow`,
`PdfDocument_Fonts_Differences_ThinspaceName_ResolvesAndPaintsEmbeddedGlyph`,
`PdfDocument_Fonts_Differences_Uni03BCName_ResolvesViaEnrichedEmbeddedFontGlyphMap`,
`PdfDocument_Fonts_Differences_LigatureUnderscoreName_ResolvesViaEnrichedEmbeddedFontGlyphMap`
(`-FontEncodingDifferences`); `PdfDocument_Fonts_UnrecognizedEncoding_IsTolerated`,
`PdfDocument_Fonts_Differences_UnrecognizedGlyphName_FallsBackToBaseEncoding`,
`PdfDocument_Fonts_Differences_UnrecognizedUnderscoreName_FallsBackToBaseEncoding`,
`PdfDocument_Fonts_Differences_SurrogateRangeUniHexName_FallsBackToBaseEncoding`,
`PdfDocument_Fonts_Differences_LigatureComponentSurrogateRange_FallsBackToBaseEncoding`,
`PdfDocument_Fonts_Differences_NameBeforeStartingCode_IsTolerated` (`-FontEncodingTolerance`)

The three requirements share their fixtures. The `-FontEncoding` tests, `-FontEncodingDifferences` tests and
`-FontEncodingTolerance` tests are the groups above; the prose below describes the scenarios.

Selects a font declaring an unrecognized `/Encoding` base-encoding name, asserting it is tolerated (the font renders
with its default encoding). Selects a font with no `/Encoding` key at all, showing the byte code `0xE0`
through a synthetic font whose `cmap` maps only U+00E0 to a real glyph, asserting the
default-encoding case paints ink (`WinAnsiEncoding` maps `0xE0` to U+00E0; the MacRoman table is PdfKit's) - proving the
default table is actually consulted.
Declares an `/Encoding/Differences` array remapping a code to glyph name `agrave` (U+00E0) and
shows that code through a font whose `cmap` maps only U+00E0, asserting ink is painted where the
base encoding alone would not have resolved to that codepoint; separately shows a code with no
`/Differences` override present, asserting it keeps its base-encoding mapping unchanged. Declares
a `/Differences` array containing an unrecognized glyph name, asserting the affected code is
tolerated and falls back to its base-encoding mapping rather than rejecting the document (ink
still paints via the embedded font's own `cmap` mapping for the unchanged codepoint); a further
test declares a
`/Differences` array naming the `ff`/`ffi`/`ffl` Latin ligature glyphs (found via a real-world
pdfLaTeX Computer Modern font - previously only `fi`/`fl` were present in `StandardGlyphNames`),
asserting no exception; separately declares a
`/Differences` array beginning with a glyph name before any starting code number, asserting it
is tolerated (no exception). A further test declares a
`/Differences` array naming the `nacute` (Polish/Czech "ń") Latin Extended-A accented letter
(found via the same real-world pdfLaTeX Computer Modern font), asserting no exception. A
`/Differences` array naming a glyph via the Adobe Glyph List's own generic `uniXXXX`/`uXXXX`
hex-codepoint naming convention (for example `/uni03BC`, a name `StandardGlyphNames` does not
itself cover by any direct lookup entry) now also resolves to its literal codepoint rather than
falling back to the base encoding's own mapping, via the new `TryResolveGlyphNameToCodepoint`
helper `ApplyDifferences` now calls instead of consulting `StandardGlyphNames` directly - see
`CanvasNetPdf-PdfDocument-Type1CFontResolution` above for the dedicated regression tests proving
this resolves end to end against an actual embedded font (both `ApplyDifferences`'s own codepoint
resolution and the embedded-font loader's own synthetic-cmap-equivalent glyph-name lookup must
agree on the same codepoint for a glyph to paint, so those tests exercise the full pipeline, not
only this requirement's own codepoint-resolution half). A further theory,
`PdfDocument_Fonts_Differences_LigatureUnderscoreName_ResolvesViaEnrichedEmbeddedFontGlyphMap`,
proves the AGL's own underscore ligature-naming convention (two or more underscore-separated
component glyph names, for example `f_i`, `f_l`, `f_f`, `f_f_i`, `f_f_l` - a real-world spelling
several PDF producers, for example XeTeX/LuaTeX-derived toolchains, use for a subsetted font's own
ligature glyphs, as distinct from `StandardGlyphNames`'s own dedicated `fi`/`fl`/`ff`/`ffi`/`ffl`
names) resolves end to end against an actual embedded Type1C font whose own CFF charset literally
spells its only non-`.notdef` glyph with that exact underscore name: the new
`TryResolveLigatureUnderscoreName` helper resolves each component recursively (so a component may
itself use the `uniXXXX`/`uXXXX` hex convention), concatenates the resolved characters, and looks
the concatenated string up as an AGL glyph name in its own right - `f` + `i` concatenates to `fi`,
which `StandardGlyphNames` already maps to U+FB01. This is the real-world regression a PDF
producer's `/Differences` array naming ligature glyphs this way previously rendered as
missing/tofu glyphs. A companion test,
`PdfDocument_Fonts_Differences_UnrecognizedUnderscoreName_FallsBackToBaseEncoding`, declares an
underscore-joined name whose concatenation (`"foobar"`) is not any recognized AGL ligature name,
asserting it is tolerated identically to any other unrecognized `/Differences` name (falling back
to the base encoding) rather than throwing or fabricating a codepoint. Two further tests prove
`TryParseUppercaseHexDigits` also rejects a value in the UTF-16 surrogate range
(`0xD800`-`0xDFFF`), not only a value above `0x10FFFF`: a lone surrogate is not a valid Unicode
scalar value on its own, and - unlike every other unresolved codepoint, which is merely tolerated

- would otherwise reach `TryResolveLigatureUnderscoreName`'s `char.ConvertFromUtf32` call and
throw `ArgumentOutOfRangeException` instead of failing closed.
`PdfDocument_Fonts_Differences_SurrogateRangeUniHexName_FallsBackToBaseEncoding` declares
`/uniD800` directly (the generic hex-codepoint path, with no ligature involved), asserting no
exception and a base-encoding fallback exactly like the above-`0x10FFFF` case;
`PdfDocument_Fonts_Differences_LigatureComponentSurrogateRange_FallsBackToBaseEncoding` declares
`/uniD800_i` (a ligature-underscore name whose first component is the surrogate-range value),
asserting the same no-exception fallback - proving the surrogate rejection is load-bearing for
the ligature path specifically, not merely a defensive check that happens to also work there. As of
Phase B, a font explicitly
declaring `/StandardEncoding` and showing byte code `0x27` (which diverges between the two base
encodings - `StandardEncoding` maps it to U+2019 "quoteright", `WinAnsiEncoding` maps it to
U+0027 "quotesingle" instead) through a synthetic font whose `cmap` maps only U+2019 to a real
glyph, asserts ink is painted; a companion test proves that without an explicit `/Encoding` entry
(the default `/WinAnsiEncoding` applies instead), the same code paints nothing against the same
font - proving `/StandardEncoding` and `/WinAnsiEncoding` genuinely resolve code `0x27`
differently, not merely that some encoding resolved.

#### CanvasNetPdf-PdfDocument-ZapfDingbatsGlyphNames: Zapf Dingbats Glyph Names Resolve in /Differences

**Tests**: `PdfDocument_Fonts_ZapfDingbatsDifferencesGlyphName_PaintsSameGlyphAsBuiltInEncoding`

Renders a standard-14 `/BaseFont /ZapfDingbats` glyph three ways: through the built-in encoding at the glyph's own code
(for example `!` for `a1`), through `/Encoding << /Differences [65 /a1] >>` on code 65, and code 65 through the built-in
encoding (U+2721, which only the bundled Noto Sans Symbols font covers). The test asserts the first two are
pixel-identical and paint ink, and that the named glyph differs from the code-65 base-encoding glyph, for `a1`, `a35`,
`a71`, `a120`, and `a150`. The glyph-name list itself is PdfKit's.

#### CanvasNetPdf-PdfDocument-FontWidths: Advance-Width Resolution Follows the Documented Priority

**Tests**: `PdfDocument_Fonts_Widths_ExplicitEntry_DeterminesAdvance`,
`PdfDocument_Fonts_Widths_MissingWidthFallback_DeterminesAdvance`

Shows two glyphs from a font declaring an explicit `/Widths` entry for the first code, asserting
the second glyph's painted device-x position matches the explicit width, not the font's own
metric. Declares a font whose `/Widths` array omits a shown code but whose `/FontDescriptor`
declares `/MissingWidth`, asserting the second glyph's position matches the `/MissingWidth`
value. The widths a font declares neither of (the font's own metrics) are resolved by PdfKit.

#### CanvasNetPdf-PdfDocument-TextObjectState: BT/ET Reset Only Tm/Tlm; q/Q Save/Restore Text State

**Tests**: `PdfDocument_Text_BeginText_ResetsTextMatrixButPreservesFontAndTextState`,
`PdfDocument_Text_PushPopGraphicsState_RestoresFontSize`

Selects a font and size, moves the text position, ends the text object (`ET`), begins a new one
(`BT`) without re-selecting the font, and shows a glyph at a freshly-set position - asserting the
previously selected font/size is still in effect (painted ink appears, proving `Tf` was not lost)
while the text position reset to identity is honored (the glyph appears at the new position, not
offset by the first text object's position). Selects a font size, pushes the graphics state
(`q`), changes the font size, pops it (`Q`), and shows a glyph - asserting the glyph's painted
size matches the original (pre-`q`) font size, proving `q`/`Q` saves/restores text state exactly
like every other graphics-state parameter.

#### CanvasNetPdf-PdfDocument-TextStateOperators: Tc/Tw/Tz Apply Their Documented Spacing/Scaling Formulas

**Tests**: `PdfDocument_Text_Tc_AddsToGlyphAdvance`, `PdfDocument_Text_Tw_AppliesOnlyToCode32`,
`PdfDocument_Text_Tz_ScalesHorizontalShapeAndAdvance`,
`PdfDocument_ShowText_Type0_WordSpacingCode32_IsNotAppliedToCompositeFont`

Sets a nonzero `Tc` and shows two glyphs, asserting the second glyph's device-x position is
offset by the additional character spacing beyond its own advance width. Sets a nonzero `Tw` and
shows a string containing a code-32 (space) byte followed by a non-space byte, asserting only the
byte immediately after the space is offset by the word spacing (a non-space code is never
affected). Sets `Tz` to a value other than the default `100` and shows two glyphs, asserting both
each glyph's own painted horizontal shape (narrower/wider) and its advance are scaled
accordingly, while the vertical shape (unaffected by `Th`) is unchanged. Sets a large `Tw` against
a composite `/Type0`/`/Identity-H` font whose first 2-byte code numerically equals `32`, asserting
the following glyph lands at its ordinary (un-spaced) advance position rather than being displaced
far off-canvas - proving word spacing is gated on the font's code-byte-width, not merely the
decoded code's numeric value.

#### CanvasNetPdf-PdfDocument-Tf: Tf Resolves the Named Font Resource and Selects Its Size

**Tests**: `PdfDocument_Text_ShowText_PaintsGlyphAtComposedTextRenderingMatrix`

Selects a font and size via `Tf`, then shows a glyph and asserts its painted device-pixel
position/size matches the composed text-rendering matrix formula independently re-derived from
the same font's own metrics (see this class's own pixel-math derivation, confirmed empirically
against the real rasterizer before being fixed into every position-dependent test's assertions).

#### CanvasNetPdf-PdfDocument-Tr: Tr Supports Fill/Stroke/Fill+Stroke/Invisible and Clip Modes

**Tests**: `PdfDocument_Text_RenderMode3_Invisible_DoesNotPaintGlyph`,
`PdfDocument_Text_RenderMode3_Invisible_StillAdvancesTextPosition`,
`PdfDocument_Text_RenderMode1_Stroke_PaintsStrokedOutlineNotSolidFill`,
`PdfDocument_Text_RenderMode2_FillAndStroke_PaintsBothFillAndStroke`,
`PdfDocument_Text_RenderMode1_StrokePattern_PaintsPatternStroke`,
`PdfDocument_Fonts_Type3_RenderMode1Or2_BehavesLikeRenderMode0`,
`PdfDocument_Text_RenderMode_ClipModes_AcceptedByTr`,
`PdfDocument_Text_RenderMode7_ClipOnly_ClipsSubsequentFillToGlyph`,
`PdfDocument_Text_RenderMode7_ClipOnly_PaintsNoGlyphInk`,
`PdfDocument_Text_RenderMode4_FillAndClip_FillsThenClips`,
`PdfDocument_Text_RenderMode4_FillAndClip_PaintsGlyphFill`,
`PdfDocument_Text_RenderMode5_StrokeAndClip_StrokesThenClips`,
`PdfDocument_Text_RenderMode6_FillStrokeClip_PaintsBothThenClips`,
`PdfDocument_Text_RenderMode7_ClipAccumulatesAcrossMultipleGlyphs`,
`PdfDocument_Text_RenderMode7_ClipIntersectsWithExistingClip`,
`PdfDocument_Text_RenderMode7_ClipNotAppliedUntilEndText`,
`PdfDocument_Text_RenderMode7_ClipRestoredByRestoreState`,
`PdfDocument_Text_RenderMode7_ClipWithCompositeFont`,
`PdfDocument_Text_RenderMode_ClipModes_Type3Font_RendersWithoutThrowing`,
`PdfDocument_Text_RenderMode_ClipModes_Type3Font_ClipsSubsequentFillToGlyphShape`,
`PdfDocument_Text_RenderMode7_NoGlyphsShown_DoesNotChangeClip`,
`PdfDocument_Text_RenderMode7_NestedFormXObjectText_DoesNotClobberOuterClip`,
`PdfDocument_Text_RenderMode_OutOfDefinedRange_IsTolerated`

Sets `Tr 3` (invisible) and shows a glyph, asserting no ink is painted at its expected position. Sets `Tr 3`, shows a
first glyph, then shows a second glyph with `Tr 0` (fill), asserting the second glyph's position reflects the first
(invisible) glyph's own advance - proving invisible text still moves the text position. Sets `Tr 1` (stroke) with
distinct fill/stroke colors and shows a glyph, asserting a stroke-colored pixel appears along the outline's edge while
the glyph's geometric center (which fill would otherwise paint) remains unpainted - proving mode `1` strokes without
filling. Sets `Tr 2` (fill, then stroke) with distinct fill/stroke colors and shows a glyph, asserting the center is
filled and the edge is stroked on top of the fill, matching the path-painting operators' own fill-then-stroke paint
order. Sets `Tr 1` with a `/Pattern` stroke color space resolving to a colored tiling pattern and shows a glyph,
asserting the stroked edge takes the pattern's own tile color rather than a flat stroke color - proving the glyph stroke
step shares the path-painting operators' own `/Pattern`-aware stroke-paint logic. A `[Theory]` shows a Type3 glyph under
`Tr 1` and `Tr 2` in turn, asserting its own content-stream procedure's ink paints identically to `Tr 0` - proving Type3
glyphs (which have no outline and so no fill/stroke distinction) are unaffected by the new mode-aware outline paint
logic. A `[Theory]` sets `Tr` to each clip mode (`4`/`5`/`6`/`7`) alone, asserting it is accepted. Mode `7` tests show a
glyph then fill the page, asserting only the glyph area receives the later fill and that mode `7` itself paints nothing;
modes `4`/`5`/`6` assert their fill/stroke ink plus the clip. Further tests assert the clip accumulates the union of
several glyphs, intersects an existing `W n` clip, is not applied until `ET`, is undone by `Q`, works with a composite
font, and is unchanged when no glyph is shown. A test invokes a Form XObject mid-`BT` of an outer mode `7` block, the
Form running its own mode `7` `BT`...`ET`, asserting the outer accumulation is not clobbered (only the outer glyph
survives as the clip). A `[Theory]` shows a Type 3 glyph under each clip mode, asserting `Render` completes without
throwing (the glyph renders like its non-clip mode); a second `[Theory]` shows a Type 3 glyph whose procedure fills a
square under each clip mode and then fills the page with red, asserting red appears only inside the glyph's square (the
shapes the glyph procedure fills are added to the text clip; an empty clip would hide the fill everywhere); a separate
`[Theory]` sets `Tr` to
a value outside the specification's defined `0`-`7` range, asserting the operator is tolerated (ignored) and `Render`
completes without throwing.

#### CanvasNetPdf-PdfDocument-TextPositioning: Td/TD/Tm/T* Compose the Text and Line Matrices Correctly

**Tests**: `PdfDocument_Text_Td_OffsetsLineMatrixNotLastTextMatrix`,
`PdfDocument_Text_TD_SetsLeadingToNegativeTy`, `PdfDocument_Text_Tm_ReplacesTextAndLineMatrix`,
`PdfDocument_Text_TStar_UsesCurrentLeading`

Issues two `Td` calls in sequence and shows a glyph after each, asserting the second glyph's
position reflects both displacements measured from the (unmoved) line matrix, not accumulated
relative to the first `Td`'s resulting text matrix. Issues `TD` and shows a glyph, then issues
`T*` (with no intervening `TL`) and shows a second glyph, asserting the second glyph's vertical
position reflects the leading `TD` implicitly set (`Leading = -ty`). Issues `Tm` with an explicit
matrix and shows a glyph, asserting its position matches that matrix directly (a replacement, not
a composition with any prior text/line matrix). Sets `TL` explicitly, issues `T*`, and shows a
glyph, asserting its position matches exactly `0 -TL Td`'s own effect.

#### CanvasNetPdf-PdfDocument-TextShowing: Tj/'/"/TJ Paint the Correct Glyphs at the Correct Positions

**Tests**: `PdfDocument_Text_ShowText_PaintsGlyphAtComposedTextRenderingMatrix`,
`PdfDocument_Text_TJ_AppliesPositionAdjustments`,
`PdfDocument_Text_TJ_ArrayEntryNotStringOrNumber_IsTolerated`,
`PdfDocument_Text_QuoteOperator_MovesToNextLineThenShows`,
`PdfDocument_Text_DoubleQuoteOperator_SetsSpacingThenMovesAndShows`,
`PdfDocument_Load_CombinedVectorTextImageFixture_RendersHoTextInItsOwnRegion`

Shows a string via `Tj`, asserting the painted glyph's device-pixel position/size matches the
composed text-rendering matrix. Shows a `TJ` array containing a numeric position adjustment
between two strings, asserting the second string's glyphs are shifted by exactly that
adjustment's thousandths-of-text-space amount (scaled by `Tfs`/`Th`), beyond the preceding
glyph's own advance. A `TJ` array containing an element that is neither a string nor a number
is tolerated (the page renders without throwing). Issues `Td` then `'`, asserting the shown text is positioned
exactly as `T*` followed by `Tj` would place it. Issues `"` with explicit word/character spacing
operands, asserting both spacing parameters are applied to the subsequently shown text exactly as
setting `Tw`/`Tc` then issuing `'` would. The system scenario that renders a real, hand-authored fixture embedding the
real `OpenSans-Regular.ttf` production font, re-deriving the expected ink/counter/background pixel positions from the
font's own outline metrics, is in `../canvas-net-pdf.md`.

The combined-fixture test renders `combined-vector-text-image.pdf` (rect, line, image and `"HO"`
text) and asserts the text band above every other construct holds only black ink (at least 100
painted and 20 fully opaque pixels, none left of the text origin), re-derives from the font's
own outline that `'H'`'s left stem is painted and `'O'`'s counter is not, and that the rect and
image remain painted. It guards against a text draw silently landing off the page: the fixture's
image-placement `cm` is scoped by `q`/`Q`, because an unscoped `cm` legitimately persists in the
graphics state (PDF 32000-1 §8.4.2) and scales/translates all later text out of the page. The system scenario that
shows text after a scaling `cm`, scoped by `q`/`Q` and unscoped, is in `../canvas-net-pdf.md`.

#### CanvasNetPdf-PdfDocument-TextErrorHandling: No-Font-Selected and Malformed-Operand Text Operators Are Tolerated

**Tests**: `PdfDocument_Text_ShowText_NoFontSelected_IsTolerated`,
`PdfDocument_Text_MalformedOperandCount_IsTolerated`,
`PdfDocument_Images_DoOperator_UndefinedXObjectName_IsTolerated`,
`PdfDocument_Images_DoOperator_MalformedOperandCount_IsTolerated`

A `[Theory]` shows text via each of `Tj`/`'`/`"` with no preceding `Tf` call, asserting `Render` completes without
throwing and paints nothing. A large `[Theory]` supplies a malformed operand count/type
to each text operator in turn (including a trailing garbage-operand `ET`, a wrong-arity `Tf`, and
out-of-range operand counts for `Td`/`Tm`), asserting `Render` completes without throwing in every case; `Do` with an
undefined XObject name or a malformed operand is likewise tolerated.

#### CanvasNetPdf-PdfDocument-FunctionType0: A Single-Input Sampled Function Interpolates Between Samples

**Test**: `PdfDocument_Functions_Type0_NonIntegerSampleIndex_InterpolatesBetweenAdjacentSamples`

Every `/FunctionType 0` test resolves a hand-built function stream (an indirect object appended to
a minimal single-page document, mirroring the `/ToUnicode` CMap tests' own "build a minimal
document, open it, resolve a reference into it" convention) via `ResolveFunction`, then calls
`SampledFunction.Evaluate` directly (unit-level, not through the content-stream interpreter).
This test asserts a sample-index position that falls between two samples linearly interpolates between them.

#### CanvasNetPdf-PdfDocument-FunctionType0DomainClamp: Inputs Are Clamped Into the Domain

**Test**: `PdfDocument_Functions_Type0_InputOutsideDomain_ClampsToBoundary`

An input below/above `/Domain` clamps to the domain boundary before sample-index mapping.

#### CanvasNetPdf-PdfDocument-FunctionType0Encode: /Encode Maps the Input Into Sample-Index Space

**Tests**: `PdfDocument_Functions_Type0_EncodeAbsent_DefaultsToZeroToSizeMinusOne`,
`PdfDocument_Functions_Type0_ExplicitEncode_MapsDomainToCustomSampleIndexRange`

An absent `/Encode` defaults to `[0, Size - 1]`, correctly mapping a domain midpoint to a fractional sample index; an
explicit `/Encode` overrides that default, selecting a different (non-zero-valued) pair of samples than the default
would have selected.

#### CanvasNetPdf-PdfDocument-FunctionType0Decode: /Decode Maps the Interpolated Sample to the Output

**Test**: `PdfDocument_Functions_Type0_Decode_MapsRawSampleToCustomOutputRange`

`/Decode` linearly remaps a raw sample value into its own declared range, distinct from (though still clipped to) a
wider `/Range`.

#### CanvasNetPdf-PdfDocument-FunctionType0SampleWidths: Samples Are Read at 8 and 16 Bits

**Tests**: `PdfDocument_Functions_Type0_EightBitSamples_EvaluatesCorrectly`,
`PdfDocument_Functions_Type0_SixteenBitSamples_EvaluatesCorrectly`

Both widths read their raw sample values correctly (16-bit via 2-byte big-endian packing).

#### CanvasNetPdf-PdfDocument-FunctionType0MultiInputUnsupported: A Multi-Input Sampled Shading Function Is Skipped

**Tests**: `PdfDocument_Patterns_ShadingPattern_MultiInputSampledFunction_SkipsFillAndNotes`,
`PdfDocument_Functions_Type0_MultiInputDomain_ThrowsUnsupportedImageFeatureException`

An axial shading pattern whose `/Function` is a 2-input `/FunctionType 0` function leaves the fill unpainted with an
`Unsupported` note. The unit test resolves the same function (a 4-element `/Domain`) through the single-input resolver
and asserts `Codecs.UnsupportedImageFeatureException` (feature `pdf-function-multiinput`); multi-input sampled functions
are evaluated for `/DeviceN` color spaces, as verified under `CanvasNetPdf-PdfDocument-FunctionMultiInputSampled`.

#### CanvasNetPdf-PdfDocument-FunctionType0InvalidSize: A Fractional or Non-Finite /Size Is Rejected

**Tests**: `PdfDocument_Patterns_ShadingPattern_FunctionFractionalSize_SkipsFillAndNotesMalformedData`,
`PdfDocument_Functions_Type0_FractionalSize_ThrowsInvalidDataException`,
`PdfDocument_Functions_Type0_IntegralRealSize_StillAccepted`,
`PdfDocument_Functions_Type0_SizeElementNonFinite_ThrowsInvalidDataException`

A shading whose sampled function has `/Size [1.5]` leaves the fill unpainted with a `pdf-shading-malformed` warning;
the unit tests assert a fractional or non-finite `/Size` throws `InvalidDataException` instead of being truncated,
while an integral real `/Size` (`2.0`) is still accepted.

#### CanvasNetPdf-PdfDocument-FunctionType0FractionalBitsPerSample: A Fractional /BitsPerSample Is Rejected

**Tests**: `PdfDocument_Patterns_ShadingPattern_FunctionFractionalBitsPerSample_SkipsFillAndNotesMalformedData`,
`PdfDocument_Functions_Type0_FractionalBitsPerSample_ThrowsInvalidDataException`

A shading whose sampled function has `/BitsPerSample 8.5` leaves the fill unpainted with a malformed-data warning; the
unit test asserts `InvalidDataException`.

#### CanvasNetPdf-PdfDocument-FunctionType0SampleTableOverflow: An Overflowing Sample Table Is Rejected

**Test**: `PdfDocument_Functions_Type0_SampleTableDimensionsOverflowBitOffset_ThrowsInvalidDataException`

A sampled function whose declared dimensions overflow the addressable sample range throws `InvalidDataException`.

#### CanvasNetPdf-PdfDocument-FunctionTypeUnsupported: An Unsupported Function Type Is Rejected

**Tests**: `PdfDocument_Functions_UnknownFunctionType_ThrowsUnsupportedImageFeatureException`,
`PdfDocument_Patterns_ShadingPattern_UnsupportedFunctionType_SkipsFillAndNotesUnsupportedFeature`

A `/FunctionType 5` function resolved through `ResolveFunctionGeneric` throws `Codecs.UnsupportedImageFeatureException`
(feature `pdf-functiontype-5`), and a shading pattern using it leaves the fill unpainted with the same `Unsupported`
note. (`PdfDocument_Functions_Type0_UnsupportedFunctionType_ThrowsUnsupportedImageFeatureException`, a `[Theory]` of the
narrow single-input resolver, is a regression test and not requirement evidence.)

#### CanvasNetPdf-PdfDocument-FunctionType2: /FunctionType 2 Evaluates the Exponential Formula

**Test**: `PdfDocument_Functions_Type2_Exponential_EvaluatesExpectedInterpolatedOutput` (`[Theory]`)

The type 2 and 3 tests resolve a hand-built function stream via `ResolveFunctionGeneric` (through a
`ResolveTestFunctionGeneric` helper mirroring `ResolveTestFunction`'s convention), then call `Evaluate` directly. The
`[Theory]` resolves a `/FunctionType 2` function with `C0=[0]`/`C1=[1]` at both a linear (`N=1`) and a quadratic
(`N=2`) exponent, asserting the literal spec formula's expected interpolated output at a known input.

#### CanvasNetPdf-PdfDocument-FunctionType3Stitching: /FunctionType 3 Stitches Sub-Functions

**Tests**: `PdfDocument_Functions_Type3_Stitching_EvaluatesExpectedSubFunctionOutput` (`[Theory]`),
`PdfDocument_Functions_Type3_Stitching_EqualBounds_AreAcceptedAndEvaluateAsHardStop`,
`PdfDocument_Functions_Type3_Stitching_MatchingOutputCounts_AreAccepted`

A `[Theory]` resolves a stitching function with 2 `/FunctionType 2` sub-functions split at a single `/Bounds`
partition point, asserting the correct sub-function is selected (and its own `/Encode` remap applied) for inputs
falling in each of the 2 partitions. Equal consecutive bounds (a hard color stop) are accepted and evaluate to the
sub-function starting at the shared bound; matching multi-component counts are accepted and return every component.

#### CanvasNetPdf-PdfDocument-FunctionType3Malformed: Invalid Stitching Bounds Are Rejected

**Tests**: `PdfDocument_Patterns_ShadingPattern_StitchingBoundsOutsideDomain_SkipsFillAndNotesMalformedData`,
`PdfDocument_Functions_Type3_Stitching_InvalidBoundsOrDomain_ThrowsInvalidDataException`,
`PdfDocument_Functions_Type3_Stitching_NonFiniteBound_ThrowsInvalidDataException`

A shading whose stitching function has `/Bounds [2]` over `/Domain [0 1]` leaves the fill unpainted with a
malformed-data warning; the unit tests assert `InvalidDataException` for `/Bounds` that are non-finite, decreasing or
outside `/Domain` (or a reversed `/Domain`).

#### CanvasNetPdf-PdfDocument-FunctionType3NonFiniteEncode: A Non-Finite Stitching /Encode Is Rejected

**Test**: `PdfDocument_Functions_Type3_Stitching_NonFiniteEncode_ThrowsInvalidDataException`

A non-finite `/Encode` element throws `InvalidDataException` (message mentioning "finite").

#### CanvasNetPdf-PdfDocument-FunctionType3MismatchedOutputs: Sub-Functions With Differing Output Counts Are Rejected

**Tests**: `PdfDocument_Patterns_ShadingPattern_StitchingMismatchedOutputCounts_SkipsFillAndNotesMalformedData`,
`PdfDocument_Functions_Type3_Stitching_MismatchedOutputCounts_ThrowsInvalidDataException`

A shading whose stitching function joins a 3-output and a 1-output sub-function leaves the fill unpainted with a
malformed-data warning; the unit test asserts `InvalidDataException` (message mentioning the output count).

#### CanvasNetPdf-PdfDocument-FunctionType3NestingLimit: A Self-Referencing or Too-Deep Stitching Chain Is Rejected

**Tests**: `PdfDocument_Patterns_ShadingPattern_SelfReferencingStitching_SkipsFillAndNotesMalformedData`,
`PdfDocument_Functions_Type3_Stitching_NestingDepthExceeded_ThrowsInvalidDataException`

A shading whose stitching function lists itself as a sub-function leaves the fill unpainted with a malformed-data
warning, rather than the process' call stack being exhausted. The unit test resolves a self-referencing
`/FunctionType 3` object through `ResolveFunctionGeneric` and asserts `InvalidDataException` once the
`MaxFunctionRecursionDepth` (32) bound is reached.

#### CanvasNetPdf-PdfDocument-FunctionType4Unreadable: A Non-Stream PostScript Function Is Unreadable

**Tests**: `PdfDocument_Patterns_ShadingPattern_PostScriptFunctionNotAStream_SkipsFillAndNotesMalformedData`,
`PdfDocument_Functions_Type4_NotAStream_ThrowsInvalidDataException`

A shading whose `/FunctionType 4` function is a plain dictionary leaves the fill unpainted with a malformed-data
warning, and the rest of the page is painted (see `CanvasNetPdf-PdfDocument-UnreadableObjectSkipped` and
`CanvasNetPdf-PdfDocument-MeshShadingFunctionUnreadableSkipped`). The unit test asserts the function reader throws
`InvalidDataException`.

#### CanvasNetPdf-PdfDocument-FunctionType4MalformedProgram: A Malformed PostScript Program Is Unreadable

**Tests**: `PdfDocument_Patterns_ShadingPattern_PostScriptMalformedProgram_SkipsFillAndNotesMalformedData`,
`PdfDocument_Functions_Type4_MalformedProgram_ThrowsInvalidDataException` (`[Theory]`)

A shading whose program underflows its stack (`{ add add }`) leaves the fill unpainted with a malformed-data warning.
The unit `[Theory]` asserts `InvalidDataException` for underflow, division by zero, domain error, unknown token, missing
or extra brace and a block without `if`/`ifelse`.

#### CanvasNetPdf-PdfDocument-FunctionType4NonFiniteResult: A Non-Finite PostScript Result Is Unreadable

**Tests**: `PdfDocument_Patterns_ShadingPattern_PostScriptNonFiniteResult_SkipsFillAndNotesMalformedData`,
`PdfDocument_Functions_Type4_NonFiniteArithmeticResult_ThrowsInvalidDataException`

A shading whose program repeatedly squares a large value until it overflows leaves the fill unpainted with a
malformed-data warning; the unit test asserts `InvalidDataException`.

#### CanvasNetPdf-PdfDocument-FunctionType4ProgramLimits: An Oversized PostScript Program Is Unreadable

**Tests**: `PdfDocument_Patterns_ShadingPattern_PostScriptProgramBeyondLimits_SkipsFillAndNotesMalformedData`,
`PdfDocument_Functions_Type4_ResourceCaps_ThrowInvalidDataException`

A shading whose program holds 6000 `1 pop` pairs (far beyond the instruction limit) leaves the fill unpainted with a
malformed-data warning. The unit test asserts programs that exceed the stack, instruction, nesting and source-size caps
each throw `InvalidDataException`; the cap values are design parameters (see the design document).

#### CanvasNetPdf-PdfDocument-FunctionMultiInputSampled: Multi-Input Sampled Functions Interpolate Multilinearly

**Test**: `PdfDocument_Tint_DeviceNMultiInputSampled_InterpolatesMultilinearly` (`[Theory]`)

A multi-input sampled tint transform is evaluated by multilinear interpolation.

#### CanvasNetPdf-PdfDocument-FunctionMultiInputSampledFractionalSize: A Fractional Multi-Input /Size Is Rejected

**Test**: `PdfDocument_Tint_DeviceNMultiInputSampledFractionalSize_SkipsPaintAndNotesMalformedData`

A fractional `/Size` makes the paint that needs the color space skip, with a malformed-data note, rather than being
truncated.

#### CanvasNetPdf-PdfDocument-PatternColorSpace: /Pattern Is a Selectable Color Space

**Tests**: `PdfDocument_Color_PatternColorSpace_Cs_ResolvesToPatternFamily`,
`PdfDocument_Color_PatternColorSpace_ArrayWithBase_ResolvesPatternBase`

Every pattern color-space test builds a minimal single-page PDF (via `BuildSinglePagePdfWithResources`) with a
content stream selecting the `/Pattern` color space (`cs`, or a named `/CS0` resource entry for
the 2-element array form, since `cs`/`CS` only accept a single `Name` operand - an inline array
is not legal content-stream syntax), then calls `scn` and renders. Asserts bare `/Pattern cs`
resolves without throwing, and that the `[/Pattern /DeviceRGB]` array form resolves its base.

#### CanvasNetPdf-PdfDocument-PatternColorSpaceMalformed: An Unsupported /Pattern Array Paints Nothing

**Test**: `PdfDocument_Color_PatternColorSpace_TooManyArrayElements_SkipsPaintAndNotesUnsupportedFeature`

A 3-element `[/Pattern /DeviceRGB /DeviceGray]` array skips the paint with an `Unsupported` note (feature
`pdf-colorspace-Pattern`).

#### CanvasNetPdf-PdfDocument-PatternColorSpaceNestedBase: A Nested /Pattern Base Paints Nothing

**Test**: `PdfDocument_Color_PatternColorSpace_NestedPatternBase_SkipsPaintAndNotesUnsupportedFeature`

A nested `[/Pattern /Pattern]` array skips the paint with an `Unsupported` note, feature
`pdf-colorspace-Pattern-nested`.

#### CanvasNetPdf-PdfDocument-PatternOperandResolution: scn/SCN Resolve the Named Pattern

**Tests**: `PdfDocument_Color_Scn_ColoredPatternOperand_NameAlone_ResolvesPattern`,
`PdfDocument_Color_Scn_ColoredPatternOperand_DeclaredBaseIgnored_ResolvesPattern`

Asserts a bare pattern name (no base space, 0 leading numeric operands) resolves successfully, and that a colored
pattern selected while a base space is declared still resolves.

#### CanvasNetPdf-PdfDocument-PatternOperandMalformedTolerated: A Malformed Pattern Operand List Is Ignored

**Tests**: `PdfDocument_Color_Scn_UncoloredPatternOperand_WrongComponentCount_IsTolerated`,
`PdfDocument_Color_Scn_PatternOperand_MissingTrailingName_IsTolerated`

Asserts a declared base space with the wrong leading numeric operand count is tolerated (the operator is ignored and
the initial color applies), and that an all-numeric-operand `scn` call (no trailing pattern name) is tolerated the same
way.

#### CanvasNetPdf-PdfDocument-PatternUndeclaredName: An Undeclared Pattern Name Paints Nothing

**Test**: `PdfDocument_Color_Scn_PatternOperand_UndeclaredPatternName_PaintsNothing`

Asserts an undeclared pattern name is tolerated: nothing is painted.

#### CanvasNetPdf-PdfDocument-PatternTypeUnsupported: An Unsupported /PatternType Skips the Fill

**Test**: `PdfDocument_Color_Scn_PatternOperand_UnsupportedPatternType_SkipsFillAndNotesUnsupportedFeature`

Asserts a `/PatternType 3` pattern skips the fill with an `Unsupported` note (feature `pdf-pattern-type-3`, a
regression guard against any future `/PatternType` other than 1/2).

#### CanvasNetPdf-PdfDocument-ShadingPatternFill: Axial/Radial Shading Patterns Paint a Gradient

**Tests**: `PdfDocument_Patterns_ShadingPattern_AxialFunctionType2_FillsVisiblyVaryingGradient`,
`PdfDocument_Patterns_ShadingPattern_RadialFunctionType2_FillsVisiblyVaryingGradient`

Every unit test builds a minimal single-page PDF with a declared `/Pattern`
resource (`/PatternType 2`) and renders a filled rectangle. Asserts an axial (`/ShadingType 2`) pattern
driven by a single `/FunctionType 2` black-to-white function paints near-black at one axis
endpoint and near-white at the other. Asserts a radial (`/ShadingType 3`) pattern with the same
function shape paints a visibly different color at the center versus the edge. The system scenario that
proves the same axial-gradient fill through the public `Render` API with a fully synthetic, in-memory PDF is in
`../canvas-net-pdf.md`.

#### CanvasNetPdf-PdfDocument-ShadingFunctionArray: A /Function Array Gives One Function per Component

**Tests**: `PdfDocument_Patterns_ShadingPattern_FunctionArrayForm_ThreeOneOutputFunctions_BuildsRgbGradient`,
`PdfDocument_Patterns_ShadingPattern_FunctionArraySubFunctionDomain_ClampsInputToOwnDomain`,
`PdfDocument_Shading_FunctionArrayWithDifferentDomains_ClampsEachElementIndependently`

The `/Function [fn0 fn1 fn2]` array-of-1-output-functions form builds a correct RGB gradient, and a sub-function
narrower than the shading `/Domain` clamps its input to its own domain, each element independently.

#### CanvasNetPdf-PdfDocument-ShadingDomain: /Domain Maps Onto the Function Input

**Tests**: `PdfDocument_Patterns_ShadingPattern_NonDefaultDomain_RespectsDomainBoundsWhenSampling`,
`PdfDocument_Patterns_ShadingPattern_FunctionArrayWithWideDomain_ShadingDomainMapsToFunctionInput`

A non-default `/Domain [0.2 0.8]` makes both ends of the gradient less extreme than the default would; a wider shading
`/Domain` maps linearly onto the function input.

#### CanvasNetPdf-PdfDocument-ShadingPatternMatrix: A Shading Pattern Is Positioned by Its /Matrix

**Test**: `PdfDocument_Patterns_ShadingPattern_PatternMatrix_ShiftsTheGradient`

A pattern `/Matrix` translating by 50 moves the start of an unextended axial gradient from the page's left edge to
x = 50: nothing is painted left of it, the gradient is dark just after it and brightens to the right.

#### CanvasNetPdf-PdfDocument-ShadingExtend: /Extend Is Honored Per End

**Tests**: `PdfDocument_Patterns_ShadingPattern_AxialNoExtend_LeavesOutsideUnpainted`,
`PdfDocument_Patterns_ShadingPattern_AxialExtendBoth_HoldsEndColors`,
`PdfDocument_Patterns_ShadingPattern_AxialExtendOneEnd_ExtendsOnlyThatEnd`,
`PdfDocument_ShadingOperator_Axial_ExtendHonored`,
`PdfDocument_Patterns_ShadingPattern_RadialExtendEnd_PaintsOutsideOuterCircleOnlyWhenExtended`,
`PdfDocument_Patterns_ShadingPattern_RadialExtendStart_FillsInsideStartCircle`,
`PdfDocument_Shading_RadialShrinkingRadius_ExtendsPerEnd`

The `/Extend` tests assert that an unextended axial/radial shading leaves pixels outside its
geometry transparent, that `[true true]` (and each single-end variant, also through `sh`) holds
the end colors, that a radial start extension fills down to the cone vertex, and that a radial
shading whose radius shrinks extends its start outward and its end inward independently.

#### CanvasNetPdf-PdfDocument-ShadingExtendMalformed: A Malformed /Extend Skips the Fill

**Test**: `PdfDocument_Patterns_ShadingPattern_MalformedExtend_SkipsFillAndNotesMalformedPattern`

A malformed `/Extend` skips the fill with a `pdf-pattern-malformed` warning.

#### CanvasNetPdf-PdfDocument-ShadingStitchingBounds: Stitching Bounds Are Exact Hard Transitions

**Tests**: `PdfDocument_Shading_StitchingBound_IsAnExactHardTransition`,
`PdfDocument_Shading_NestedStitchingBound_IsAnExactHardTransition`,
`PdfDocument_Patterns_ShadingPattern_LongGradient_UsesAdaptiveSampleCount`

The long-gradient test uses a hard-step stitching function over a 1000 px gradient and asserts the step is resolved
within a few pixels (only possible with more than 32 stops); no timing is asserted. The stitching-bound tests render a
1000 px gradient (uniform sample spacing of about 3.9 px) whose black/white switch falls between two uniform samples and
assert the last pixel before the bound is pure black and the first after is pure white, also for a nested stitching
function's inner bound.

#### CanvasNetPdf-PdfDocument-ShadingPatternUnsupportedSkipped: An Unsupported Shading Type Skips the Pattern Fill

**Test**: `PdfDocument_Patterns_ShadingPattern_UnsupportedShadingType_SkipsFillAndNotesUnsupportedFeature` (`[Theory]`)

A `[Theory]` asserts `/ShadingType 0`/`1`/`8` each leave the filled rectangle unpainted, with an `Unsupported` note
(feature `pdf-shading-type-{n}`) and no exception from `Render`. A square painted before the fill is still painted.

#### CanvasNetPdf-PdfDocument-ShadingColorSpaceUnsupported: An Unsupported Shading Color Space Skips the Pattern Fill

**Test**: `PdfDocument_Patterns_ShadingPattern_UnsupportedColorSpace_SkipsFillAndNotesUnsupportedFeature`

A shading whose `/ColorSpace` is the unknown family `[/Bogus /Spot]` leaves the fill unpainted with an `Unsupported`
note (`pdf-colorspace-Bogus`) and no exception from `Render`.

#### CanvasNetPdf-PdfDocument-ShadingFunctionUnsupported: An Unsupported Shading Function Skips the Pattern Fill

**Test**: `PdfDocument_Patterns_ShadingPattern_UnsupportedFunctionType_SkipsFillAndNotesUnsupportedFeature`

A `/Function` entry resolving to an unknown `/FunctionType` (5) leaves the fill unpainted with an `Unsupported` note
(feature `pdf-functiontype-5`) when reached through a shading pattern, not only through a direct function-resolution
call.

#### CanvasNetPdf-PdfDocument-ShadingOperator: sh Paints a Named Shading Directly

**Tests**: `PdfDocument_ShadingOperator_Axial_NoPrecedingPath_PaintsGradientAcrossFullPage`,
`PdfDocument_ShadingOperator_Radial_NoPrecedingPath_PaintsGradientAcrossFullPage`

Asserts `sh`, issued with no preceding path/fill operator and no `/Pattern` color-space selection at all (content stream
is just `/Sh1 sh`), paints an axial (`/ShadingType 2`) shading's gradient directly, near-black at one end and near-white
at the other - proving the operator paints without constructing or consuming "the current path", unlike the
`scn`/`SCN` + `/Pattern` + `/PatternType 2` path `CanvasNetPdf-PdfDocument-ShadingPatternFill` already covers. A second
test proves the same for a radial (`/ShadingType 3`) shading (center color differs from edge color). The
system scenario reproduces the reported bug shape through the public `Render` API (see `../canvas-net-pdf.md`): a solid
black fallback rectangle painted first across the whole page, then a light-blue-to-white axial gradient painted directly
over the identical region via `sh`, asserting the resulting pixels show the gradient and not solid black.

#### CanvasNetPdf-PdfDocument-ShadingOperatorClip: sh Honors the Clipping Path

**Test**: `PdfDocument_ShadingOperator_WithPrecedingClip_RestrictsGradientToClipRegion`

`sh` composes with a preceding `W`/`W* n` clip exactly like an ordinary fill already does: a pixel inside the clipped
region shows gradient-varied color while a pixel outside it (even though the gradient's own `/Coords` span the full
page) remains the background sentinel.

#### CanvasNetPdf-PdfDocument-ShadingOperatorBBox: sh Honors the Shading /BBox

**Test**: `PdfDocument_ShadingOperator_BBoxNarrowerThanPage_RestrictsGradientToBBox`

`sh`, issued with no active clip at all, falls back to bounding the painted region to the shading's own `/BBox`
(narrower than the full page) rather than ever painting unboundedly across the whole page/surface: a pixel outside the
declared `/BBox` remains background while a pixel inside it shows the gradient.

#### CanvasNetPdf-PdfDocument-ShadingOperatorUndeclaredName: An Undeclared sh Shading Name Is Tolerated

**Test**: `PdfDocument_ShadingOperator_UndeclaredShadingName_IsTolerated`

An undeclared shading name paints nothing and `Render` completes without throwing.

#### CanvasNetPdf-PdfDocument-ShadingOperatorUnsupported: An Unsupported Shading Reached Through sh Is Noted

**Test**: `PdfDocument_ShadingOperator_UnsupportedShadingType_SkipsShadingAndNotesUnsupportedFeature`

An unsupported shading type reached through `sh` paints nothing and records an `Unsupported` note (feature
`pdf-shading-type-{n}`) - the same note (not a second implementation) the `scn`/`SCN` + `/Pattern` path records for the
identical condition, so an unsupported shading is never replaced by a silent solid-color fallback.

#### CanvasNetPdf-PdfDocument-MeshShadingFill: A Mesh Shading Pattern Paints Where Path and Mesh Overlap

**Tests**: `PdfDocument_MeshShading_Type4_Pattern_PaintsOnlyInsideFillAndMesh`,
`PdfDocument_MeshShading_PatternStroke_PaintsThroughMesh`

Every mesh test builds a synthetic single-page PDF whose mesh stream is bit-packed in the test
(`PdfDocumentMeshShadingTests.cs`). A type 4 pattern fill of the left half of the page paints only where both the
rectangle and the triangle cover; stroking with the pattern paints the stroke through the mesh and nowhere else.

#### CanvasNetPdf-PdfDocument-MeshShadingType4FreeForm: Type 4 Paints Interpolated Triangles With Edge Flags

**Tests**: `PdfDocument_MeshShading_Type4_ShOperator_InterpolatesVertexColors`,
`PdfDocument_MeshShading_Type4_Flag1_ContinuesStrip`,
`PdfDocument_MeshShading_Type4_Flag2_ContinuesFan`

Asserts a type 4 triangle interpolates its vertex colors (the centroid is mid gray; corners are close to the vertex
colors; outside pixels are untouched), flag 1 reuses the previous triangle's second and third vertices (a strip), and
flag 2 its first and third (a fan, distinct from flag 1).

#### CanvasNetPdf-PdfDocument-MeshShadingType5Lattice: Type 5 Paints a Lattice of Triangles

**Tests**: `PdfDocument_MeshShading_Type5_Lattice_RendersAllCells`,
`PdfDocument_MeshShading_Type5_NonByteAlignedVertices_AreByteAligned`

A 3x2 lattice renders its four triangles with interpolated colors, and 12-bit vertices are padded to a byte boundary
(spec-literal per-vertex alignment).

#### CanvasNetPdf-PdfDocument-MeshShadingType6Coons: Type 6 Paints Bezier-Edged Coons Patches

**Tests**: `PdfDocument_MeshShading_Type6_FlatPatch_BilinearCornerColors`,
`PdfDocument_MeshShading_Type6_CurvedEdge_CoversAreaBeyondChord`

A flat-edged patch blends its four corner colors bilinearly; a patch with a bulged edge covers area beyond the chord
between its corners.

#### CanvasNetPdf-PdfDocument-MeshShadingType7Tensor: Type 7 Uses the Tensor Interior Points

**Test**: `PdfDocument_MeshShading_Type7_CoonsInteriorPoints_EqualsType6`

A type 7 patch whose interior points are the Coons-derived ones renders like the equivalent type 6 patch (within a
small summed-channel difference), and moving one interior point changes the rendering.

#### CanvasNetPdf-PdfDocument-MeshShadingPatchContinuation: Patch Edge Flags 1-3 Inherit the Shared Edge

**Test**: `PdfDocument_MeshShading_PatchContinuation_InheritsEdgeAndColors` (`[Theory]`: types 6 and 7, flags 1-3)

The new patch is painted at its center, and its two inherited corners carry the previous patch's colors.

#### CanvasNetPdf-PdfDocument-MeshShadingBitSizes: Mesh Data Decodes at Every Bit Size

**Test**: `PdfDocument_MeshShading_Type4_BitSizeMatrix_RendersSame` (`[Theory]`, a 45-case coordinate/component/flag
bit-size matrix)

Every combination renders the same triangle, including non-byte-aligned vertex records.

#### CanvasNetPdf-PdfDocument-MeshShadingFunction: A Mesh /Function Is Applied to the Interpolated Parameter

**Tests**: `PdfDocument_MeshShading_Type4_Function_MapsParametricValue`,
`PdfDocument_MeshShading_Function_NonlinearFunctionAppliedToInterpolatedParameter`,
`PdfDocument_MeshShading_Function_LookupTableTracksSteepRampClosely`,
`PdfDocument_MeshShading_Function_NonlinearCalGray_ConvertsFunctionOutputAtParameter`

`/Function` maps the parametric value through `/Decode`. A nonlinear function (`f(t) = t^2`) test, in both a unit and
a system form (see `../canvas-net-pdf.md`), asserts the function is applied to the interpolated parameter (midpoint
maps to about 0.25, not the 0.5 of a vertex-color blend). A steep stitched ramp, probed at a parameter halfway between
two table entries, asserts the 4096-entry color table still lands within one level of the exact function value. A
nonlinear `/CalGray` (gamma 0.5) mesh with a linear function asserts the mid-parameter pixel is the converted gray of
f(t) (about 219) rather than the 129 midway between converted endpoints.

#### CanvasNetPdf-PdfDocument-MeshShadingDeviceColorSpaces: Gray and CMYK Meshes Convert to RGB

**Test**: `PdfDocument_MeshShading_GrayAndCmykColorSpaces_Render`

A `DeviceGray` triangle of value 0.5 paints mid gray; a `DeviceCMYK` triangle of cyan paints `0, 255, 255`.

#### CanvasNetPdf-PdfDocument-MeshShadingLabColorSpace: Lab Meshes Interpolate Before Conversion

**Tests**: `PdfDocument_MeshShading_LabColorSpace_VertexColorsAreNaturalUnits` (`[Theory]`),
`PdfDocument_MeshShading_LabColorSpace_InterpolatesComponentsBeforeConversion`

Vertex components are read in natural Lab units (L 0-100) and converted to sRGB; halfway between L* = 0 and L* = 100
the color is L* = 50 (about 119 gray), not the 128 a blend of converted vertex colors gives.

#### CanvasNetPdf-PdfDocument-MeshShadingBackground: /Background Paints Beneath a Mesh Pattern Only

**Test**: `PdfDocument_MeshShading_Background_AppliesToPatternsOnly`

`/Background [0 0 1]` fills the uncovered area of a pattern fill with blue and leaves the same area untouched under
`sh`.

#### CanvasNetPdf-PdfDocument-MeshShadingPatternMatrix: A Mesh Pattern Is Positioned by Its /Matrix

**Test**: `PdfDocument_MeshShading_PatternMatrix_ShiftsMesh`

A pattern `/Matrix` translating by 30 shifts the painted triangle.

#### CanvasNetPdf-PdfDocument-MeshShadingOperator: sh Paints Mesh Shadings

**Test**: `PdfDocument_MeshShading_Type4_ShOperator_InterpolatesVertexColors`

Asserts `sh` paints a type 4 mesh directly with interpolated vertex colors. The system scenario opens
`PdfFixtures/shading-mesh-types-4-5-6-7.pdf` (one quadrant per shading type 4, 5, 6 and 7) and
asserts the expected corner/vertex colors in every quadrant, unpainted pixels outside the type 4
triangle, and that the type 7 interior control points change the interior color relative to the
type 6 patch with the same boundary (see `../canvas-net-pdf.md`).

#### CanvasNetPdf-PdfDocument-MeshShadingOperatorClip: sh Honors the Clipping Path

**Test**: `PdfDocument_MeshShading_ShOperator_HonorsBBoxAndClip`

After `0 0 100 50 re W n`, `sh` paints inside the clip and leaves the area outside it untouched.

#### CanvasNetPdf-PdfDocument-MeshShadingOperatorBBox: sh Honors the Shading /BBox

**Test**: `PdfDocument_MeshShading_ShOperator_HonorsBBoxAndClip`

With `/BBox [0 0 50 100]`, `sh` paints inside the box and leaves the area outside it untouched.

Each of the following "skipped" tests renders a mesh shading (through `sh`) beside a painted square and asserts that
`Render` does not throw, the shading's area is unpainted, the square is painted, and one note is recorded. The
per-mesh limits bound one mesh and are therefore per-object (skipped); the render-wide budgets stay fail-closed
(`CanvasNetPdf-PdfDocument-RenderWideLimits`).

#### CanvasNetPdf-PdfDocument-MeshShadingMalformedParameters: A Missing Required Entry Skips the Mesh

**Test**: `PdfDocument_MeshShading_MissingEntry_SkipsShadingAndNotesMalformedData` (`[Theory]`: each of
`/BitsPerCoordinate`, `/BitsPerComponent`, `/BitsPerFlag`, `/Decode` and `/VerticesPerRow` left out, for the types that
need it)

A mesh lacking a required entry is a `Warning` note (`pdf-shading-malformed`).

#### CanvasNetPdf-PdfDocument-MeshShadingIllegalParameters: An Illegal Bit Size or Decode Skips the Mesh

**Test**: `PdfDocument_MeshShading_IllegalBitSizeOrDecode_SkipsShadingAndNotesMalformedData`

An illegal bit size or `/Decode` array is a `Warning` note (`pdf-shading-malformed`).

#### CanvasNetPdf-PdfDocument-MeshShadingBadLattice: A Bad Lattice Skips the Mesh

**Test**: `PdfDocument_MeshShading_Type5_BadLattice_SkipsShadingAndNotesMalformedData`

A type 5 mesh with a `/VerticesPerRow` that cannot form a lattice is a `Warning` note (`pdf-shading-malformed`).

#### CanvasNetPdf-PdfDocument-MeshShadingNotAStream: A Non-Stream Mesh Is Skipped

**Test**: `PdfDocument_MeshShading_NotAStream_SkipsShadingAndNotesMalformedData`

A mesh shading given as a plain dictionary is a `Warning` note (`pdf-shading-malformed`).

#### CanvasNetPdf-PdfDocument-MeshShadingTruncatedSkipped: Truncated Vertex Data Skips the Mesh

**Test**: `PdfDocument_MeshShading_TruncatedData_SkipsShadingAndNotesMalformedData`

Truncated vertex records are a `Warning` note (`pdf-shading-malformed`).

#### CanvasNetPdf-PdfDocument-MeshShadingPatchCutShort: A Patch Cut Short Skips the Mesh

**Test**: `PdfDocument_MeshShading_PatchCutShort_SkipsShadingAndNotesMalformedData`

A last patch cut short is a `Warning` note (`pdf-shading-malformed`).

#### CanvasNetPdf-PdfDocument-MeshShadingInvalidFlagsSkipped: Invalid Edge Flags Skip the Mesh

**Test**: `PdfDocument_MeshShading_BadFlags_SkipsShadingAndNotesMalformedData`

Bad edge flags are a `Warning` note (`pdf-shading-malformed`).

#### CanvasNetPdf-PdfDocument-MeshShadingReservedFlagInInitialTriangle: A Continuation Flag on the First Triangle Skips the Mesh

**Test**: `PdfDocument_MeshShading_Type4_ReservedFlagInInitialTriangleVertices_SkipsShadingAndNotesMalformedData`

A reserved flag on the 2nd or 3rd vertex of a flag-0 type 4 record is a `Warning` note (`pdf-shading-malformed`).

#### CanvasNetPdf-PdfDocument-MeshShadingFunctionUnreadableSkipped: A Mesh /Function With the Wrong Output Count Skips the Mesh

**Test**: `PdfDocument_MeshShading_FunctionProblems_SkipShadingAndNoteIt`

A function with the wrong output arity is a `Warning` note (`pdf-shading-malformed`).

#### CanvasNetPdf-PdfDocument-MeshShadingFunctionTypeUnsupported: An Unsupported Mesh /Function Type Skips the Mesh

**Test**: `PdfDocument_MeshShading_FunctionProblems_SkipShadingAndNoteIt`

The same test also asserts that an unknown function type is an `Unsupported` note (`pdf-functiontype-5`).

#### CanvasNetPdf-PdfDocument-MeshShadingTooManyVertices: Too Many Vertices Skip the Mesh

**Test**: `PdfDocument_MeshShading_TooManyVertices_SkipsShadingAndNotesUnsupportedFeature`

A mesh with one more vertex than the limit is an `Unsupported` note, feature `pdf-shading-mesh-too-many-vertices`.

#### CanvasNetPdf-PdfDocument-MeshShadingTooManyPatches: Too Many Patches Skip the Mesh

**Test**: `PdfDocument_MeshShading_TooManyPatches_SkipsShadingAndNotesUnsupportedFeature`

A mesh with one more patch than the limit is an `Unsupported` note, feature `pdf-shading-mesh-too-many-patches`.

#### CanvasNetPdf-PdfDocument-MeshShadingTooComplex: Too Much Rasterization Work Skips the Mesh

**Test**: `PdfDocument_MeshShading_TooMuchRasterWork_SkipsShadingAndNotesUnsupportedFeature`

A mesh of page-covering triangles that exceeds the rasterization-work budget is an `Unsupported` note, feature
`pdf-shading-mesh-too-complex`.

#### CanvasNetPdf-PdfDocument-TilingPatternFill: Colored Tiling Patterns Paint a Repeating Tile

**Test**: `PdfDocument_Patterns_TilingPattern_ColoredPaintType1_FillsRepeatingTile`

Every unit test builds a minimal single-page PDF with a declared `/Pattern` resource
(`/PatternType 1`) and renders a filled rectangle spanning multiple tile repetitions. Asserts a
`/PaintType 1` (colored) 2-color tile paints both of its own colors at multiple, correctly offset
sample points (proving actual repetition, not merely 1 painted color). The system scenario proves the same colored
tiling-pattern fill through the public `Render` API using a fully synthetic, in-memory
PDF (no binary fixture), asserting both tile colors appear at multiple expected-offset device
pixel positions (see `../canvas-net-pdf.md`).

#### CanvasNetPdf-PdfDocument-TilingPatternUncolored: Uncolored Tiling Patterns Take the Supplied Tint

**Test**: `PdfDocument_Patterns_TilingPattern_UncoloredPaintType2_AppliesSuppliedTintPreservingAlpha`

Asserts a `/PaintType 2` (uncolored) tile whose own content paints partial-coverage ink takes the `scn`-supplied
tint's RGB on painted pixels while unpainted/transparent cell regions remain untouched (proving alpha is
preserved, not merely overwritten).

#### CanvasNetPdf-PdfDocument-TilingPatternMalformed: A Zero Step Skips the Fill

**Test**: `PdfDocument_Patterns_TilingPattern_ZeroXStep_SkipsFillAndNotesMalformedPattern`

A zero `/XStep` skips the fill with a `pdf-pattern-malformed` warning (malformed, not merely unsupported).

#### CanvasNetPdf-PdfDocument-TilingPatternInvalidPaintType: An Invalid Paint Type Skips the Fill

**Test**: `PdfDocument_Patterns_TilingPattern_InvalidPaintType_SkipsFillAndNotesMalformedPattern`

A `/PaintType 3` skips the fill with a `pdf-pattern-malformed` warning.

#### CanvasNetPdf-PdfDocument-TilingPatternUnreadableContent: An Unreadable Cell Stream Is Noted

**Tests**: `PdfDocument_Patterns_TilingPattern_UndecodableContentStream_SkipsFillAndNotesMalformedPattern`,
`PdfDocument_Patterns_TilingPattern_UndecodableContentStream_DoesNotStopTheRestOfThePage`

A pattern whose content stream names a filter the data does not match (ASCII85 data with an invalid character) paints
nothing, and the render notes carry a `pdf-pattern-malformed` warning ending with PdfKit's code `[content.unreadable]`:
the note is built from the unreadable-content issue PdfKit reports for the cell's own stream (an issue with no
operation, belonging to the cell's root content). A red rectangle drawn after the failing fill is still painted.

#### CanvasNetPdf-PdfDocument-TilingPatternTileTooLarge: An Oversized Tile Skips the Fill

**Test**: `PdfDocument_Patterns_TilingPattern_OversizedTileDimensions_SkipsFillAndNotesUnsupportedFeature`

Asserts a pathological `/XStep`/`/YStep` combined with an extreme CTM scale that would allocate a tile surface
exceeding `MaxTileSurfaceDimension` skips the fill with an `Unsupported` note (feature
`pdf-pattern-tile-too-large`).

#### CanvasNetPdf-PdfDocument-TilingPatternNestingLimit: Excessive Tiling Nesting Fails the Render

**Test**: `PdfDocument_Patterns_TilingPattern_NestingDepthExceeded_ThrowsInvalidDataException`

Asserts a tiling pattern whose own content stream nests tiling-pattern cell rendering deeply enough to exceed the
existing (reused, not duplicated) `MaxFormNestingDepth` guard throws `InvalidDataException` (no
dedicated correctness test of deep nested rendering itself - only that the guard still fires
through this new call path).

#### CanvasNetPdf-PdfDocument-ExtGStateFillOpacity: /ca Applies to Path Fills

**Tests**: `PdfDocument_Render_FillAlpha_MixesPaintIntoBackdrop`

`PdfDocumentTransparencyTests.cs` builds minimal single-page PDFs with an `/ExtGState` resource and renders them over an
opaque white background, asserting device pixels (tolerance of at most 2 levels). A red square filled at `/ca 0.5`
reads `(255,128,128)` and the page outside it stays white. No timing is asserted. The system-level tests that prove
opacity, blend modes and line parameters end-to-end through the public `Render` API are described in the CanvasNetPdf
system verification design.

#### CanvasNetPdf-PdfDocument-ExtGStateTextFillOpacity: /ca Applies to Text Fills

**Tests**: `PdfDocument_Render_FillAlpha_AppliesToText`

Shows a 100-point red capital `I` in a non-embedded Helvetica (resolved through the bundled fallback font) at `/ca 0.5`.
Rather than hard-coding a font-specific pixel, asserts that at least 100 pixels read half-opacity red `(255,128,128)`
and that no pixel anywhere has a green channel below 126 (nothing is more opaque than the constant opacity allows).

#### CanvasNetPdf-PdfDocument-ExtGStateImageOpacity: /ca Applies to Images

**Tests**: `PdfDocument_Render_FillAlpha_AppliesToImages`

A solid red 2x2 image XObject placed under `/ca 0.5` reads `(255,128,128)` inside its footprint and white outside.

#### CanvasNetPdf-PdfDocument-ExtGStateShadingOpacity: /ca Applies to sh Shadings

**Tests**: `PdfDocument_Render_FillAlpha_AppliesToShadings`

A solid red axial shading painted by `sh` inside a clip under `/ca 0.5` reads `(255,128,128)` inside the clip and white
outside it.

#### CanvasNetPdf-PdfDocument-ExtGStatePatternFillOpacity: /ca Applies to Pattern Fills

**Tests**: `PdfDocument_Render_FillAlpha_AppliesToPatternFills`

A theory fills a square with a solid red colored tiling pattern (a red 10x10 tile) and, separately, with a solid red
shading pattern, each under `/ca 0.5`: the interior reads `(255,128,128)` and the page outside the square stays white.

#### CanvasNetPdf-PdfDocument-ExtGStateStrokeOpacity: /CA Applies to Strokes Independently of /ca

**Tests**: `PdfDocument_Render_StrokeAlpha_AppliesOnlyToStrokes`,
`PdfDocument_Render_FillAndStroke_UseTheirOwnOpacities`

A blue stroke at `/CA 0.5` (with `/ca 0` proving the fill opacity does not apply to it) reads `(128,128,255)`; a `B`
paint under `/ca 0.5 /CA 1` keeps its half-opacity fill `(255,128,128)` and its opaque blue stroke apart.

#### CanvasNetPdf-PdfDocument-ExtGStateTextStrokeOpacity: /CA Applies to Text Strokes

**Tests**: `PdfDocument_Render_StrokeAlpha_AppliesToTextStroke`

Shows a 100-point capital `I` in the stroke-only render mode (`1 Tr`, 8-unit line width, blue) under `/CA 0.5 /ca 0`:
asserts at least 100 pixels read half-opacity blue `(128,128,255)` and that no pixel has a red channel below 126.

#### CanvasNetPdf-PdfDocument-ExtGStateOpacityClamp: Out-of-Range Opacities Are Clamped

**Tests**: `PdfDocument_Render_AlphaOutOfRange_IsClamped`

`/ca 2` paints fully opaque and `/ca -1` paints nothing.

#### CanvasNetPdf-PdfDocument-ExtGStateOpacityRestore: q/Q Restores the Constant Opacities

**Tests**: `PdfDocument_Render_AlphaSetInsideQ_IsRestoredByQ`

An opacity set inside `q` paints the inner fill at half opacity, and the fill after `Q` is exactly opaque.

#### CanvasNetPdf-PdfDocument-ExtGStateBlendNormal: Normal and Compatible Paint Source-Over

**Tests**: `PdfDocument_Render_NormalBlendMode_PaintsSourceOverBackdrop`

Expected colors in this and the following blend scenarios are derived by hand from the ISO 32000-1 section 11.3.5
formulas, never from another viewer. A theory paints the source `(0.4, 0.6, 0.5)` onto the backdrop `(0.8, 0.2, 0.5)`
in `Normal` and `Compatible` and asserts the source color `(102,153,128)` replaces the backdrop (within 3 levels).

#### CanvasNetPdf-PdfDocument-ExtGStateBlendSeparable: Separable Blend Modes Match Their Formulas

**Tests**: `PdfDocument_Render_BlendMultiply_YellowOverCyan_IsGreen`,
`PdfDocument_Render_SeparableBlendMode_MatchesFormula`

Yellow multiplied onto cyan reads exactly green `(0,255,0)` and the page outside the square keeps the cyan. A theory
paints the source `(0.4, 0.6, 0.5)` onto the backdrop `(0.8, 0.2, 0.5)` in each of `Multiply`, `Screen`, `Overlay`,
`Darken`, `Lighten`, `ColorDodge`, `ColorBurn`, `HardLight`, `SoftLight`, `Difference` and `Exclusion` and compares each
channel to the formula's hand-derived value (within 3 levels); the source and backdrop are chosen so the
`ColorDodge`/`ColorBurn` clamps, the two `HardLight` branches and both `SoftLight` branches (including the low-backdrop
polynomial) are exercised.

#### CanvasNetPdf-PdfDocument-ExtGStateBlendNonSeparable: Non-Separable Blend Modes Match Their Formulas

**Tests**: `PdfDocument_Render_NonSeparableBlendMode_MatchesFormula`,
`PdfDocument_Render_HueAndSaturationModes_KeepBackdropLuminosity`

`Luminosity` (red backdrop, gray source) and `Color` (gray backdrop, red source) both give `(1.2, 0.2, 0.2)` before
clipping and `(255, 73, 73)` after `ClipColor`, proving the clip step; `Hue` and `Saturation` are checked to keep the
backdrop's luminosity.

#### CanvasNetPdf-PdfDocument-ExtGStateBlendWithOpacity: Blend Mode and Opacity Combine

**Tests**: `PdfDocument_Render_BlendWithAlpha_MixesBlendResultIntoBackdrop`

Multiply at `/ca 0.5` of yellow over cyan reads `(0,255,128)`, halfway between the backdrop and the product.

#### CanvasNetPdf-PdfDocument-ExtGStateBlendArray: A /BM Array Selects Its First Recognized Name

**Tests**: `PdfDocument_Render_BlendModeArray_UsesFirstRecognizedName`

`/BM [/Bogus /Multiply /Screen]` multiplies (yellow over cyan is green, not the Screen result).

#### CanvasNetPdf-PdfDocument-ExtGStateBlendUnknown: An Unknown /BM Selects Normal

**Tests**: `PdfDocument_Render_UnknownBlendMode_SelectsNormal`

An unknown name (alone or an array of unknown names), applied after a Multiply, resets painting to Normal: the yellow
source reads `(255,255,0)` exactly.

#### CanvasNetPdf-PdfDocument-ExtGStateBlendClip: Blending Stays Within the Clip and Each Object

**Tests**: `PdfDocument_Render_BlendMode_RespectsClip`,
`PdfDocument_Render_SuccessiveBlendedFills_AreIndependent`

A Multiply fill of the whole page inside a small clip leaves the area outside the clip untouched, and four successive
blended fills (reusing the pooled scratch layer, the last one overlapping the first) each leave exactly their own
result and no residue from an earlier one.

#### CanvasNetPdf-PdfDocument-ExtGStateBlendStrokes: Blend Modes Apply to Strokes

**Tests**: `PdfDocument_Render_BlendMode_AppliesToStrokes`

A Multiply yellow stroke over cyan reads green, like a fill.

#### CanvasNetPdf-PdfDocument-ExtGStateBlendRestore: q/Q Restores the Blend Mode

**Tests**: `PdfDocument_Render_BlendSetInsideQ_IsRestoredByQ`

A Multiply fill inside `q`/`Q` over cyan reads green; a yellow fill painted after `Q` reads plain yellow `(255,255,0)`,
proving the blend mode was restored to Normal.

#### CanvasNetPdf-PdfDocument-TransparencyGroupOpacity: A Group Composites as One Object at /ca

**Tests**: `PdfDocument_Render_TransparencyGroup_WithFillAlpha_CompositesAsOneObject`,
`PdfDocument_Render_TransparencyGroup_DirectPaintingOverlapIsDarker`

Two overlapping opaque red squares inside a transparency-group Form drawn with `/ca 0.5` read `(255,128,128)`
everywhere, including the overlap. The same squares painted directly at `/ca 0.5` read `(255,128,128)` where they do not
overlap and `(255,64,64)` where they do, which is the difference a group makes.

#### CanvasNetPdf-PdfDocument-TransparencyGroupBlendMode: A Group Blends as One Object

**Tests**: `PdfDocument_Render_TransparencyGroup_WithBlendMode_BlendsAsOneObject`

A group of a yellow square overlapped by a magenta square, drawn in Multiply over a cyan page: the yellow-only part
reads green `(0,255,0)` and the overlap reads blue `(0,0,255)` (magenta times cyan, since the magenta replaces the
yellow inside the group); blending each square separately would leave the overlap black.

#### CanvasNetPdf-PdfDocument-TransparencyGroupStateReset: Group Content Starts With Opacity 1

**Tests**: `PdfDocument_Render_TransparencyGroup_ResetsFillAlphaInsideGroup`,
`PdfDocument_Render_TransparencyGroup_OpacityInsideGroup_CombinesWithGroupOpacity`

A group drawn at `/ca 0.5` whose content sets no opacity reads `(255,128,128)`, not the `(255,191,191)` that applying
0.5 twice would give. With `/ca 0.5` set inside the group as well, a single square reads `(255,191,191)` and the overlap
inside the group reads `(255,159,159)` (alpha 0.75 times 0.5).

#### CanvasNetPdf-PdfDocument-TransparencyGroupNested: Nested Groups Compose Innermost First

**Tests**: `PdfDocument_Render_TransparencyGroup_NestedGroups_CompositeInnermostFirst`

An inner group of overlapping squares drawn at 0.5 inside an outer group drawn at 0.5 reads `(255,191,191)` uniformly,
including the overlap.

#### CanvasNetPdf-PdfDocument-TransparencyGroupAttributes: /I, /K and /CS Are Accepted

**Tests**: `PdfDocument_Render_TransparencyGroup_GroupAttributes_AreAccepted`

Groups with `/K true`, `/I false`, and `/I true /K true /CS /DeviceRGB` all render the uniform isolated, non-knockout
result `(255,128,128)` for the overlap.

#### CanvasNetPdf-PdfDocument-TransparencyGroupBBoxClip: Group Content Is Clipped to /BBox and the Outer Clip

**Tests**: `PdfDocument_Render_TransparencyGroup_ClipsContentToBBox`,
`PdfDocument_Render_TransparencyGroup_RespectsOuterClip`

A page-covering red square in a group with a 40 by 40 `/BBox` paints only inside the box. A page-covering group drawn
under a left-half clip paints only the left half.

#### CanvasNetPdf-PdfDocument-TransparencyGroupNothingToPaint: Invisible Groups Paint Nothing

**Tests**: `PdfDocument_Render_TransparencyGroup_OutsideSurface_PaintsNothing`,
`PdfDocument_Render_TransparencyGroup_OutsideClip_PaintsNothing`,
`PdfDocument_Render_TransparencyGroup_ZeroFillAlpha_PaintsNothing`,
`PdfDocument_Render_SoftMask_FullyClippedGroup_DoesNotEvaluateMask`

A group whose `/BBox` is off the page, a group drawn under a clip that excludes it, and a group drawn at `/ca 0` each
leave all 10,000 pixels white. A group whose `/BBox` lies outside the clip, drawn under a soft mask whose mask group
fails when rendered (its content nests graphics states beyond the limit), paints nothing and the render succeeds because
the mask is never computed; the same group drawn unclipped needs the mask and the failure surfaces as
`InvalidDataException`.

#### CanvasNetPdf-PdfDocument-TransparencyLayerReuse: Pooled Layers Are Transparent Where They Are Used

**Tests**: `PdfDocument_Render_TransparencyGroup_SmallGroupThenLargerEmptyGroup_LeavesNoStalePixels`,
`PdfDocument_Render_TransparencyGroup_BlendedStrokeThenLargerEmptyGroup_LeavesNoStalePixels`

A small half-opacity group with red artwork followed by a page-sized group that paints nothing leaves only the first
group's artwork (`(255,128,128)`) and every other pixel white. A small `/BM /Multiply` stroke followed by a page-sized
empty group renders pixel-for-pixel like the stroke alone.

#### CanvasNetPdf-PdfDocument-TransparencyGroupSelfReference: A Self-Referencing Group Is Skipped

**Test**: `PdfDocument_Render_TransparencyGroup_SelfReference_IsSkipped`

A group that draws itself is skipped at the cycle (as a plain Form is): `Render` completes without throwing and the
group's own content before the cycle is still painted, so the recursion neither overflows the stack nor fails the
render. The depth failure of content inside a group (graphics states nested past the limit) is verified under
`CanvasNetPdf-PdfDocument-ResourceLimitFailure`, and the layer release after such a failure by the next scenario.

#### CanvasNetPdf-PdfDocument-TransparencyGroupFailureRelease: A Failed Group Render Releases Its Layer

**Test**: `PdfDocument_Render_TransparencyGroup_AfterFailedRender_RendersCleanly`

A document whose group content nests graphics states beyond the limit is rendered twice; both renders throw
`InvalidDataException` the same way, proving no pooled-layer state leaks from the first failed render into the second.

#### CanvasNetPdf-PdfDocument-FormWithoutTransparencyGroup: Plain Forms Are Painted Directly

**Tests**: `PdfDocument_Render_FormWithoutGroup_PaintsDirectlyClippedToBBox`,
`PdfDocument_Render_NonTransparencyGroupEntry_PaintsDirectly`

A Form with no `/Group`, or with a `/Group` whose `/S` is not `Transparency`, drawn at `/ca 0.5` paints the overlapping
squares directly (the overlap reads `(255,64,64)`), not as a group; the part of the second square outside the Form's
`/BBox` stays white.

#### CanvasNetPdf-PdfDocument-FormXObjectBBoxClip: Every Form Is Clipped to Its /BBox

**Tests**: `PdfDocument_Images_DoOperator_FormXObject_ClipsContentToBBox`,
`PdfDocument_Images_DoOperator_FormXObjectWithScaleMatrix_ClipsToTransformedBBox`,
`PdfDocument_Images_DoOperator_FormXObjectWithSkewMatrix_ClipsToParallelogram`,
`PdfDocument_Images_DoOperator_NestedFormXObjects_ClipToIntersectionOfBBoxes`,
`PdfDocument_Images_DoOperator_FormXObjectWithoutUsableBBox_PaintsUnclipped`,
`PdfDocument_Render_FormWithoutGroup_PaintsDirectlyClippedToBBox`,
`PdfDocument_Render_TransparencyGroup_BBoxBeyondFloatRange_IsTreatedAsAbsent`

A non-group Form whose content fills far beyond its `/BBox` paints only inside the box. A Form with a `/Matrix` scale
clips to the scaled box, and a skewed Form clips to the transformed parallelogram (a pixel inside the parallelogram's
axis-aligned bounds but outside the parallelogram stays blank). Two nested Forms with overlapping `/BBox` entries paint
only the intersection. A Form with no `/BBox`, or one that is not an array of four numbers, paints unclipped (the whole
page is painted), because a missing or malformed `/BBox` is treated as absent. A group (and a plain Form) whose `/BBox`
holds the finite number 1e39, which overflows single precision, is treated the same way: the artwork paints unclipped
(`(255,128,128)` for the half-opacity group, blue for the plain Form) instead of failing or clipping to garbage.

#### CanvasNetPdf-PdfDocument-PageGroupIgnored: A Page /Group Has No Effect

**Tests**: `PdfDocument_Render_PageGroup_IsIgnored`

A page with `/Group << /S /Transparency /CS /DeviceRGB /I true >>` and a half-opacity red fill reads `(255,128,128)`
inside the square and white outside, as without the `/Group`.

#### CanvasNetPdf-PdfDocument-SoftMaskLuminosity: A Luminosity Mask Scales Alpha by the Group's Luminosity

**Tests**: `PdfDocument_Render_LuminosityMask_ShowsFillWhereMaskIsWhite`,
`PdfDocument_Render_LuminosityMask_MidGray_ShowsHalfPaint`, `PdfDocument_Render_LuminosityMask_UsesLumFormula`

A red page fill under a mask group that is white on the left half and black on the right half reads `(255,0,0)` on the
left and white on the right. A 50% gray group leaves `(255,127,127)`, and a pure green group (luminosity 0.59) leaves
`(255,105,105)`.

#### CanvasNetPdf-PdfDocument-SoftMaskAlpha: An Alpha Mask Scales Alpha by the Group's Alpha

**Tests**: `PdfDocument_Render_AlphaMask_UsesGroupAlpha`

A mask group painting its left half in dark gray at `/ca 0.5` leaves `(255,127,127)` on the left (half coverage,
whatever the gray) and white on the right.

#### CanvasNetPdf-PdfDocument-SoftMaskBackdrop: The Backdrop Decides the Mask Outside the Group

**Tests**: `PdfDocument_Render_LuminosityMask_BackdropColorAppliesOutsideBBox`,
`PdfDocument_Render_LuminosityMask_BackdropInGroupColorSpace`,
`PdfDocument_Render_LuminosityMask_BackdropNamedColorSpaceFromGroupResources`,
`PdfDocument_Render_LuminosityMask_BackdropNamedColorSpaceFromPageResourcesIsIgnored`,
`PdfDocument_Render_LuminosityMask_BackdropWithFailingTintTransform_FallsBackToBlack`,
`PdfDocument_Render_AlphaMask_IsZeroOutsideBBox`, `PdfDocument_Render_MaskGroupOffPage_IsUniform`

A white mask group bounded to the left half: right of it a luminosity mask shows nothing with no `/BC` (black), the full
fill with `/BC [1]`, and half with `/BC [0.5]`; an RGB group with `/BC [1 0 0]` shows `(255,178,178)` (luminosity 0.30).
A group color space named in the group's own `/Resources` (and absent from the page's) resolves there, while a name only
the page declares is not found and leaves the black backdrop. A `/BC` in a Separation space whose tint transform fails
when evaluated (a PostScript program dividing by zero) also leaves the black backdrop, and the page still renders.
An alpha mask is zero outside the group whatever `/BC` says. A group lying wholly off the page yields a uniform mask:
zero for alpha, the backdrop luminosity otherwise.

#### CanvasNetPdf-PdfDocument-SoftMaskNone: /SMask /None Clears the Mask

**Tests**: `PdfDocument_Render_SoftMaskNone_ClearsMask`

After `/GS gs /None gs`, a red page fill reads `(255,0,0)` on both halves.

#### CanvasNetPdf-PdfDocument-SoftMaskGraphicsState: The Mask Follows q/Q and Captures the CTM at gs

**Tests**: `PdfDocument_Render_SoftMask_IsSavedAndRestoredByQ`, `PdfDocument_Render_SoftMask_CapturesCtmAtGs`,
`PdfDocument_Render_SoftMask_ComputedMidPaint_KeepsInterpreterState`

A mask set inside `q`/`Q` does not affect a fill after the `Q`, and a clear inside `q`/`Q` is undone by the `Q`. A mask
set under a 50-unit shift whose shift is undone before painting shows the fill on the right half, where the group was
rendered at `gs` time (not on the left, where the paint-time matrix would put it). A stroke-and-fill (`B`) that is the
first paint to need the mask still paints the page's own square, so the interpreter's path state survives the mask
computation.

#### CanvasNetPdf-PdfDocument-SoftMaskPaintOperations: The Mask Applies to Every Painting Operation

**Tests**: `PdfDocument_Render_SoftMask_AppliesToStrokes`, `PdfDocument_Render_SoftMask_AppliesToImages`,
`PdfDocument_Render_SoftMask_AppliesToShadings`, `PdfDocument_Render_SoftMask_AppliesToPatternFills`,
`PdfDocument_Render_SoftMask_AppliesToText`, `PdfDocument_Render_SoftMask_AppliesToTransparencyGroupOnce`,
`PdfDocument_Render_SoftMask_LimitsTransparencyGroup`, `PdfDocument_Render_SoftMask_CombinesWithFillAlpha`,
`PdfDocument_Render_SoftMask_AppliesToEveryLaterPaint`

A stroke, an image, a `sh` shading and a shading-pattern fill each show only on the left half under the white-left mask;
text is hidden by an all-black mask and shown by an all-white one. A transparency group under a mid-gray mask reads
`(255,127,127)` (masked once, not twice), and a group of two squares is cut at the mask boundary. `/ca 0.5` together
with the mask reads `(255,128,128)` on the left (opacity and mask each applied once), and two successive fills both obey
the one mask.

#### CanvasNetPdf-PdfDocument-SoftMaskMalformed: A Malformed Mask Is Ignored

**Tests**: `PdfDocument_Render_MalformedSoftMask_IsIgnored`,
`PdfDocument_Render_MalformedSoftMaskAfterValid_FollowsLeniency`,
`PdfDocument_Render_SoftMaskWithUnusableGroup_PaintsContentAsIfNoMask`

Mask dictionaries with an unknown `/S`, no `/S`, no `/G`, a `/G` that is a content stream without `/Subtype /Form`, a
`/G` that does not resolve, a Form with a malformed `/Matrix`, or no entries at all leave the page painted unmasked
without error. After a valid mask, a malformed dictionary clears it, while an `/SMask` that is neither a name nor a
dictionary leaves it unchanged. A group the library cannot read (for example a mask Form whose color-space dictionary
is malformed) paints the content as if no mask were set, with a `pdf-soft-mask-malformed` note; a dictionary that is
readable but unusable (here a `/G` that is not a Form) is noted the same way:
`PdfDocument_Render_SoftMaskWithUnusableGroup_PaintsContentAsIfNoMask` asserts the content's pixels are fully painted
and that the single `pdf-soft-mask-malformed` warning is present.
The ISO 32000 specification has no fallback for an unreadable mask, so the unmasked paint is the documented choice: it
keeps the readable content visible.

#### CanvasNetPdf-PdfDocument-SoftMaskTransfer: /TR Remaps the Mask Values

**Tests**: `PdfDocument_Render_SoftMaskTransferIdentity_IsAccepted`,
`PdfDocument_Render_SoftMaskTransferFunction_RemapsMask`, `PdfDocument_Render_SoftMaskTransferUnsupported_IsIgnored`

`/TR /Identity` and an unsupported function type leave the mask unchanged; an inverting type 2 function swaps the shown
and hidden halves.

#### CanvasNetPdf-PdfDocument-SoftMaskNestingLimit: Self-Referencing Masks Are Bounded

**Tests**: `PdfDocument_Render_SelfReferencingSoftMask_IsBounded`

A mask group whose own resources set the same mask completes without error, and the page's fill still shows on the left
half only.

#### CanvasNetPdf-PdfDocument-SoftMaskResourceInheritance: A Mask Group Without Resources Uses the Invoking Resources

**Tests**: `PdfDocument_Render_SoftMaskGroupWithoutResources_InheritsExtGStateFromInvokingResources`,
`PdfDocument_Render_SoftMaskGroupWithoutResources_InheritsXObjectFromInvokingResources`,
`PdfDocument_Render_SoftMaskWithoutResourcesSetInPageScope_UsesPageResourcesNotTheFormsOwn`

Each test selects an alpha or luminosity soft mask whose group has no `/Resources` entry at all and names a resource
that exists only in the invoking page's `/Resources`. In the first, the mask group applies a page ExtGState (`/H`, half
opacity) with `gs`, and the masked red fill reads `(255,127,127)` on the mask's covered half and white elsewhere. In the
second, the mask group paints the page's `/Fm` form with `Do`, and the fill shows on the left half and not on the right.
Both outcomes are only possible if the mask group resolved the name through the invoking resources.
A third test sets the mask with `gs` in the page scope and then draws a transparency-group Form that defines the same
color-space name differently from the page; the mask group (no `/Resources`) must resolve the name through the page,
where it is white, so the Form's red square is painted rather than hidden by the Form's own definition.

#### CanvasNetPdf-PdfDocument-ExtGStateLineWidth: /LW Sets the Line Width

**Tests**: `PdfDocument_Render_LineWidthEntry_SetsStrokeWidth`

A line stroked after `/LW 20` covers pixels 8 rows from its centerline (black) and not 20 rows from it (white).

#### CanvasNetPdf-PdfDocument-ExtGStateDashPattern: /D Sets the Dash Pattern

**Tests**: `PdfDocument_Render_DashEntry_SetsDashPattern`

`/D [[20 20] 0]` on a 10-wide line leaves the first dash painted and the first gap white.

#### CanvasNetPdf-PdfDocument-ExtGStateLineCap: /LC Sets the Line Cap

**Tests**: `PdfDocument_Render_CapEntry_SetsLineCap`

A theory strokes a 20-wide line from x 30 to x 70 and samples 7 units past the end point: `/LC 0` (butt) leaves it
white, while `/LC 1` (round) and `/LC 2` (projecting square) cover it.

#### CanvasNetPdf-PdfDocument-ExtGStateLineJoin: /LJ Sets the Line Join

**Tests**: `PdfDocument_Render_JoinEntry_SetsLineJoin`

A right-angle corner stroked 20 wide with `/ML 10`: with `/LJ 0` (miter) the outer corner point (8 units diagonally
out from the corner) is covered, while with `/LJ 2` (bevel) it is white.

#### CanvasNetPdf-PdfDocument-ExtGStateMiterLimit: /ML Sets the Miter Limit

**Tests**: `PdfDocument_Render_MiterLimitEntry_SetsMiterLimit`

The same right-angle corner (miter ratio about 1.41) with `/LJ 0`: with `/ML 10` the miter tip is covered, with `/ML 1`
the join falls back to a bevel and the tip is white.

#### CanvasNetPdf-PdfDocument-ExtGStateLineParametersRestore: q/Q Restores the Line Parameters

**Tests**: `PdfDocument_Render_LineParametersSetInsideQ_AreRestoredByQ`

An ExtGState setting `/LW 20` and a dash pattern is applied inside `q`/`Q`; a line stroked after `Q` is the default
solid 1-wide line (a pixel at the would-be dash gap is painted, and a pixel 8 rows from the centerline is white).

#### CanvasNetPdf-PdfDocument-ExtGStateInvalidEntries: Wrong-Typed or Out-of-Range Entries Are Ignored

**Tests**: `PdfDocument_Render_InvalidEntries_AreIgnored`,
`PdfDocument_Render_NonDictionaryExtGStateEntry_IsIgnored`,
`PdfDocument_Render_FractionalOrOutOfRangeCap_IsIgnored`,
`PdfDocument_Render_FractionalOrOutOfRangeJoin_IsIgnored`

One ExtGState whose `/ca`, `/CA`, `/BM`, `/LW`, `/LC`, `/LJ`, `/ML` and `/D` entries all have wrong-typed or
out-of-range values leaves the next fill fully opaque and normally blended; an `/ExtGState` entry that is a number
rather than a dictionary does the same. A fractional (`1.5`) or out-of-range (`3`, `-1`) `/LC` or `/LJ` is ignored
rather than truncated into a cap or join style.

#### CanvasNetPdf-PdfDocument-ExtGStateUnknownName: A gs Name Without an Entry Is Ignored

**Tests**: `PdfDocument_Render_UnknownExtGStateName_IsIgnored`

A `gs` naming an entry that is not declared, and a `gs` on a page with no `/ExtGState` resource at all, each leave the
next fill fully opaque.

#### CanvasNetPdf-PdfDocument-ExtGStateInvalidOperands: A gs Without Exactly One Name Is Ignored

**Tests**: `PdfDocument_Render_InvalidGsOperands_AreIgnored`

A `gs` with a number operand, no operand, or two name operands leaves the next fill fully opaque.

#### CanvasNetPdf-PdfDocument-ExtGStateValidEntriesStillApplied: Valid Entries Survive an Invalid Neighbor

**Tests**: `PdfDocument_Render_MixedValidAndInvalidEntries_AppliesValidOnes`

A dictionary with an invalid `/CA` and a valid `/ca 0.5` still paints the fill at half opacity.

## Acceptance Criteria

A unit-level test run passes when all scenarios above pass without error or exception beyond
those explicitly asserted. Any unexpected exception, wrong exception type, or wrong return/field
value constitutes a failure.
