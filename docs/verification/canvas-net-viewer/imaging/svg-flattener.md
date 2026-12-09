
### SvgFlattener

#### Verification Approach

`SvgFlattener` is verified with unit tests in `SvgFlattenerTests.cs` (the operation), `SvgFlattenerLinkTests.cs` (the
link scanner and the rebasing), and `SvgFlattenerSelfContainedTests.cs` (the self-contained copies) in the Viewer test
project. The tests write small SVG drawings to a temporary
directory next to copies of the Mermaid diagram and the OpenSCAD model of the fixtures, the PDF of the fixture factory,
and solid PNG files, call `SvgFlattener.Execute` on the probed drawing, and examine the copy as text: the data URIs are
decoded and their PNG headers read for the sizes, and putting the original link back over the data URI must give the
input byte for byte. Nothing is mocked; the drawing of the pictures is the resolver of render, verified with
`SourceLoader` and the core resolver. The tests assert outcomes only (bytes, sizes, codes), never time.

#### Test Environment

N/A - standard test environment; the tests write only to temporary directories that each test deletes.

#### Acceptance Criteria

- All unit tests pass with zero failures.
- Exactly the links to files only CanvasNet draws (and nested SVG files that link one) are replaced, at their placement
  size times the scale, and every other byte of the drawing is kept.
- Nothing is written when nothing is replaced; a link the drawing never shows is the warning
  `svg-flatten-image-not-drawn`.
- The file-access policy of the request and the limits of render apply, a copy over the limit is `size-limit`, and
  every refused input or output has its documented code.
- With `SelfContained`, every local raster and SVG file is embedded with its documented media type (PNG, JPEG, GIF,
  and WebP byte for byte, a PNG, JPEG, or GIF file only once it decodes and a WebP file after its signature alone;
  BMP, TIFF, and JPEG 2000 as PNG of their own size; SVG recursively), the links that are not
  local and the files of an unknown kind stay as written, the limits of the embedding (64 different files, 4 levels,
  cycles, the pixel budget, the output limit) leave a link with its note or refuse the copy, the copy is written
  exactly when the drawing has a local link, and without `SelfContained` the result is unchanged.

#### Test Scenarios

**SvgFlattener_Execute_MermaidImage_ReplacedWithPngDataUri**: a 60 by 40 placement of a diagram becomes one PNG of 60 by
40 pixels, the link is gone, and the result reports the size of the copy.

**SvgFlattener_Execute_PlantUmlImage_ReplacedWithPngDataUri**: a 60 by 40 placement of a PlantUML sequence diagram is
replaced the same way, with the format `plantuml`, one PNG of 60 by 40 pixels, the link gone, and no note.

**SvgFlattener_Execute_MathMlImage_ReplacedWithPngDataUri**: a 120 by 40 placement of a MathML equation is replaced the
same way, with the format `mathml`, one element, one PNG of 120 by 40 pixels, the link gone, and no note.

**SvgFlattener_Execute_ReplacedLink_OnlyAttributeValueChanges** and
**SvgFlattener_Execute_BomAndLineEndings_Preserved**: a comment that contains an `image` tag, an unknown element,
character data, odd spacing around `=`, single quotes, a byte order mark, and CRLF and lone CR line breaks are kept; the
copy is the input with only the value changed.

**SvgFlattener_Execute_ViewBoxTransformAndScale_RenderAtPlacementSize**,
**SvgFlattener_Execute_RotatedPlacement_UsesEdgeLengths**, and
**SvgFlattener_Execute_LargeDrawing_PictureKeepsFullPlacementSize**: a placement scaled by a group and by the scale, a
rotated placement (its edge lengths), and a placement in a drawing larger than the detection canvas get their exact
sizes.

**SvgFlattener_Execute_PlainRasterAndPlainSvg_NothingWritten** and
**SvgFlattener_Execute_DataUriAndFragmentLinks_LeftUntouched**: a raster, an SVG file that links only a raster, a data
URI, and a `#` link are kept, and with nothing to replace nothing is written.

**SvgFlattener_Execute_NestedSvgLinkingDiagram_ReplacedAsWhole** and
**SvgFlattener_Execute_DeeplyNestedComposite_ReplacedAtTopLevel**: an SVG file that links a diagram, directly or through
another SVG file, is replaced as a whole.

**SvgFlattener_Execute_XlinkHrefWithFragment_FragmentApplied** and
**SvgFlattener_Execute_HrefAndXlinkHref_OnlyEffectiveAttributeRewritten**: `xlink:href="doc.pdf#page=1"` is replaced and
reported as written; when an element has both attributes only `href` is rewritten.

**SvgFlattener_Execute_PercentEncodedExtension_ClassifiedAsResolverReadsIt**: `flow%2Emmd` is classified from the path
the resolver reads (cut, then percent-decoded), so it is replaced as a Mermaid diagram of its placement size, and a
hidden `flow%2emmd#theme=dark` is the warning `svg-flatten-image-not-drawn`.

**SvgFlattener_Execute_SameHrefTwice_BothReplacedAtLargestSize**: one link in two placements gives one entry with two
elements and the larger size in both.

**SvgFlattener_Execute_SameHrefSmallThenLarge_ChargesImageCountOnce**: one link shown small, then 63 other diagrams,
then the same link large (64 different links) replaces all 64 with no diagnostic, the repeated one at the larger size,
so a repeated link counts once against the limit of 64 pictures.

**SvgFlattener_Execute_SameHrefSmallThenLarge_ChargesPixelBudgetOnce**: one link shown at 5700 and then at 5800 pixels
square (whose sum, but not the larger alone, exceeds the budget of 64,000,000 pixels) is drawn once at 5800 by 5800
pixels with no `svg-image-too-large` warning, so the smaller placement is never drawn.

**SvgFlattener_Execute_HiddenDiagram_ReportsNotDrawnAndWritesNothing**: a diagram in an unused definition is the warning
`svg-flatten-image-not-drawn` with the file and line, and nothing is written.

**SvgFlattener_Execute_HiddenDiagramInNestedSvg_ReportsNotDrawnWithOrigin** and
**SvgFlattener_Execute_ShownDiagramInNestedSvg_NotReported**: a diagram in an unused definition of `parts/inner.svg`,
which the drawing shows, is the warning `svg-flatten-image-not-drawn` with `parts/inner.svg`, line 2 as its location and
`["parts/inner.svg"]` as its origin, and nothing is written; a diagram a nested file shows is flattened and not
reported.

**SvgFlattener_Execute_MissingLinkedFile_ReportsUnresolved**,
**SvgFlattener_Execute_MissingLinkedFileStrict_ThrowsUnsupportedFeature**,
**SvgFlattener_Execute_SvgCycle_StopsWithoutReplacingTheCycle**, and
**SvgFlattener_Execute_MoreThan64Images_ExtraLinksStayAndAreReported**: a missing file, a cycle, and the 65th picture
are reported as `svg-image-unresolved` and stay links; with strict a missing file is `unsupported-feature`.

**SvgFlattener_Execute_LinkOutsideTheRoots_IsNotFlattened**,
**SvgFlattener_Execute_LinkInTheParentFolder_IsFlattenedByDefault**, and
**FlattenMontageAndSourceOptions_FileAccess_DefaultToAllowAllAndRejectNull**: with
`FlattenRequest.FileAccess = UnderRoots(sub)` (and the drawing probed with that policy) a link to `../flow.mmd` is the
one `image-access-denied` warning naming the link and nothing is flattened, the drawing probed under the default
policy is refused with `usage-error`, while under the default policy the same link is flattened (in strict mode); and
`FlattenRequest`, `MontageRequest`, and `SourceOptions` carry `AllowAll` by default and refuse `null`.

**SvgFlattener_Execute_OutputOverLimit_ThrowsSizeLimitAndWritesNothing** and
**SvgFlattener_Execute_OutputInOtherFolder_RebasesRemainingRelativeLinks**: a copy over a 1000-byte limit is
`size-limit` with no file; a copy in a sub folder rewrites `my logo.png` to `../my%20logo.png`.

**SvgFlattener_Execute_NonAsciiHrefAtOutputLimit_CountsUtf8Bytes**: a replaced link of twelve three-byte CJK characters
is flattened under a limit of exactly the size of the copy, and is `size-limit` with no file under one byte less, so the
check while the copy is built counts UTF-8 bytes as the final check does.

**SvgFlattener_Execute_OutputInOtherFolder_InvalidLinkPathLeftAsWritten**: a link `x%00.png` is kept as written and not
rebased, and the copy is written.

**SvgFlattener_Execute_NotSvg_ThrowsUnsupportedFormat**, **SvgFlattener_Execute_Doctype_ThrowsCorruptInput**,
**SvgFlattener_Execute_InvalidUtf8_ThrowsCorruptInput**,
**SvgFlattener_Execute_NonUtf8Declaration_ThrowsUnsupportedFeature**,
**SvgFlattener_Execute_OutputIsInput_ThrowsSameInputOutput**,
**SvgFlattener_Execute_NoClobberExisting_ThrowsOutputExists**,
**SvgFlattener_Execute_BrokenLinkedModel_ThrowsScadErrorNamingBothFiles**, and
**SvgFlattener_Execute_ScaleOutOfRange_ThrowsUsageError**: each refused input, output, or option has its code, and an
existing output is left as it was.

**SvgFlattener_Execute_SameInputTwice_WritesIdenticalBytes**: two flattens of one drawing write the same bytes.

**SvgFlattener_FindImageLinks_\*** (`SvgFlattenerLinkTests.cs`): the value is found exactly with tabs, line breaks, and
spaces around `=`, characters outside the basic plane before it, lone CR line breaks, and a byte order mark; the span
is the raw value with its entities while the link is decoded; markup in comments and character data is not found; and a
prefixed `s:image` with `x:href` is found.

**SvgFlattener_RebaseLink_\*** (`SvgFlattenerLinkTests.cs`): sibling and parent folders give relative paths with `/`,
the query and the fragment are kept and escaped for the quote, a space is percent-encoded, and a data URI, a network
URL, a `#` link, a rooted path, and an empty link are left alone; a path with a null character is left alone, and a path
too long for the file system does not throw. **SvgFlattener_IsWindowsRootedPath_\*** and
**SvgFlattener_RebaseLink_WindowsDriveOrUncLink_UntouchedOnEveryPlatform** (regressions, on every platform): a drive
path (`C:\x.png`, `C:/x.png`, `c:x.png`, `Z:`), a UNC path, and a backslash-rooted path are Windows rooted paths, while
relative paths, POSIX rooted paths, `//server/share/x.png`, `1:x.png`, a lone letter, and the empty path are not; and
such a link, plain or percent-encoded and with a fragment, is left as written when the copy goes to another folder.

**SvgFlattener_Execute_ResolvedBinding_IsBaked**, **SvgFlattener_Execute_MissingCoordinates_AreInserted**,
**SvgFlattener_Execute_UnresolvedBinding_IsKeptAndWarned**,
**SvgFlattener_Execute_StrictUnresolvedBinding_WritesNothing**, **SvgFlattener_Execute_BindingToUsedImage_IsKept**, and
**SvgFlattener_Execute_BindingToUnpaintedImage_IsNotCaptured** (`SvgFlattenerBindingTests.cs`; the requirement
`CanvasNetViewer-Imaging-SvgFlattener-Bindings`): a 400 by 200 drawing places a two-node flowchart at 20,30 in a 300 by
120 box. A line bound with `cn:x2y2='#pic node:B'` (under the prefix `cn` and, in a second case, `q`) is baked: the copy
is the drawing with only the link, the two numbers, the binding attribute, and the namespace declaration changed, and
the numbers equal the pixel of `B` when the diagram is rendered alone at the size of the PNG picture of the copy, fitted
`xMidYMid meet` into the box plus 20,30, rounded to 3 decimals (computed by the test, not by the flattener); the result
counts one resolved binding and is flattened. A circle without `cx` and `cy` gets them inserted with the quote of the
binding. A binding to `node:Zed` keeps its attribute, its numbers, and the namespace declaration while a second binding
is baked, and is the one warning `svg-binding-unmatched` with the counts 1 and 1; with the strict option it is the error
`svg-binding-failed` and no file is written. A binding to an image that a `use` draws again is kept and is the warning
`svg-binding-unsupported`. A binding to an image in a `scale(0)` group is not painted, so its picture is not captured:
nothing is replaced, the binding is unresolved with the warning `svg-binding-unavailable`, and no file is written.

**SvgFlattener_Execute_SelfContainedPngJpegGif_EmbeddedAsOriginalBytes** (`SvgFlattenerSelfContainedTests.cs`, a
theory over PNG, JPEG, and GIF): a raster linked twice, once with each quote, becomes in both elements the data URI
whose decoded bytes equal the file and whose media type is `image/png`, `image/jpeg`, or `image/gif`; `Inlined` holds
one entry with two elements and the size of the file, nothing is replaced, and nothing is reported.

**SvgFlattener_Execute_SelfContainedBmpTiffJpeg2000_EmbeddedAsPngAtNativeSize** (a theory over BMP, TIFF, and JPEG
2000): a raster placed at 3 by 2 units is embedded as `image/png` whose PNG header gives the width and height of the
file itself (not of its placement), with its own format name.

**SvgFlattener_Execute_SelfContainedNestedSvgLinkingPng_EmbeddedRecursively**: `board.svg` links `parts/panel.svg`,
which links `photo.png` beside it; the copy has one `image/svg+xml` data URI whose decoded text keeps the nested text
and whose own link is the data URI of the photo's bytes, with no `.png'` link left and no note.

**SvgFlattener_Execute_SelfContainedDataFragmentAndNetworkLinks_LeftAsWritten** and
**SvgFlattener_Execute_SelfContainedNoLocalLinks_NothingWritten**: a data URI, a `#` link, an `https:` link, a
`//server` link, and a `file:` URI with a host are kept as written while a local PNG beside them is embedded; a drawing
with only such links has nothing to flatten, writes nothing, and reports nothing.

**SvgFlattener_Execute_SelfContainedWithDiagram_DiagramReplacedAndRasterEmbedded**: a Mermaid diagram is still a PNG
picture of its 60 by 40 placement while a PNG beside it is embedded; neither link is left.

**SvgFlattener_Execute_DefaultModeRasterOnly_UnchangedNothingWritten**: the drawing of a present and a missing PNG,
flattened without `SelfContained`, writes nothing, embeds nothing, and reports nothing, as before the option existed.

**SvgFlattener_Execute_SelfContainedMissingRaster_WarnsAndLeavesLink**,
**SvgFlattener_Execute_SelfContainedMissingRasterStrict_ThrowsUnsupportedFeature**, and
**SvgFlattener_Execute_SelfContainedDeniedRaster_WarnsAndStrictThrowsFileAccessDenied**: a missing PNG is the warning
`image 'gone.png' was not drawn: the file was not found` and keeps its link while the copy is written for a present PNG;
with strict it is `unsupported-feature` naming `'board.svg' embeds 'gone.png'` and nothing is written; a PNG outside the
roots of the policy is the one `image-access-denied` warning naming the link, and with strict `file-access-denied` with
nothing written.

**SvgFlattener_Execute_SelfContainedSvgCycle_StopsWithWarning**,
**SvgFlattener_Execute_SelfContainedDeepNesting_StopsAtFourLevels**, and
**SvgFlattener_Execute_SelfContainedMissingRasterInNestedSvg_ReportedOnce**: an SVG file that links itself is embedded
once with its own link left as written and one cycle warning with the origin `["loop.svg"]`; a chain of five nested
files stops with the warning `more than 4 levels deep`; a missing PNG in a shown nested file, which the resolver and the
embedding both find, is reported once.

**SvgFlattener_Execute_SelfContainedOverOutputLimit_ThrowsSizeLimitAndWritesNothing** and
**SvgFlattener_Execute_SelfContainedRasterWithWrongSignature_ThrowsCorruptInput**: a 64 by 64 PNG under a 2000-byte
limit is `size-limit` with no file; a `.png` that holds text is `corrupt-input` starting `'board.svg' embeds
'logo.png': ` with no file.

**SvgFlattener_Execute_SelfContainedTruncatedRaster_ThrowsCorruptInput** (a theory over PNG, JPEG, and GIF): a valid
file cut to its first half, which keeps its signature and header, is decoded before it is embedded and is
`corrupt-input` starting `'board.svg' embeds 'source.png': ` (or `.jpg`, `.gif`) with no file written, as render reports
a broken linked file.

**SvgFlattener_Execute_SelfContainedTruncatedPngInNestedSvg_ThrowsCorruptInput**: a PNG file cut to its first half,
linked from an unused definition of a nested SVG file `parts/panel.svg` (so the drawing pass never decodes it and only
the decode of the embedding finds the damage), is `corrupt-input` starting `'parts/panel.svg' embeds 'photo.png': `,
naming the nested file and the link it holds, with no file written.

**SvgFlattener_Execute_SelfContainedTooManyFiles_LeavesTheRestWithWarning**: 65 different one-pixel PNG files, each
linked once from an unused definition (so the resolver of render draws none and the limit met is the embedding's own),
give 64 embedded links in document order, the 65th link `p64.png` kept as written, and the one warning
`image 'p64.png' was not drawn: more than 64 different files are embedded`; with strict it is `unsupported-feature`
naming `'p64.png'`, and nothing is written.

**SvgFlattener_Execute_SelfContainedOverPixelBudget_WarnsTooLarge**: a 54-byte BMP header that declares 9000 by 9000
pixels and holds no pixel data, linked from an unused definition, is not decoded (a decode would be `corrupt-input`):
its link stays, nothing is embedded, and the one warning is `svg-image-too-large` with the message `image 'big.bmp' was
not drawn: it needs 81000000 pixels but only 64000000 of the budget of 64000000 pixels remain`; with strict it is
`unsupported-feature` naming `'big.bmp'`, and nothing is written.

**SvgFlattener_Execute_SelfContainedGifOverPixelBudget_WarnsTooLargeWithoutDecoding**: a 13-byte GIF header that
declares 9000 by 9000 pixels and holds no picture, linked from an unused definition, is charged to the same budget
before it would be decoded to be checked: it is not decoded (a decode would be `corrupt-input`), its link stays,
nothing is embedded, and the one warning is `svg-image-too-large` with the message `image 'big.gif' was not drawn: it
needs 81000000 pixels but only 64000000 of the budget of 64000000 pixels remain`.

**SvgFlattener_Execute_SelfContainedWebp_EmbeddedAsOriginalBytes** and
**SvgFlattener_Execute_SelfContainedWebpInNestedSvg_EmbeddedWithoutWarning**: a WebP file (RIFF header, `WEBP`, and a
lossless chunk) linked by the drawing is embedded as the `image/webp` data URI of its own bytes, with the format `webp`,
one element, and its size, and with no note, also with strict (the resolver's note that it cannot draw a WebP file is
left out); the same file linked by a nested SVG file is embedded in the nested copy, also with strict and with no note.

**SvgFlattener_Execute_SelfContainedMissingWebp_WarnsNotFound** and
**SvgFlattener_Execute_SelfContainedWebpWithWrongSignature_ThrowsCorruptInput**: a missing `.webp` file is the one
warning `image 'gone.webp' was not drawn: the file was not found` (not the unknown-format note of the resolver) and
keeps its link; a PNG file named `.webp` is `corrupt-input` starting `'board.svg' embeds 'photo.webp': ` and naming the
WebP signature, with no file written.

**SvgFlattener_Execute_SelfContainedOutputInOtherFolder_EmbedsInsteadOfRebasing**: with the copy in a sub folder, the
embedded PNG is not rebased while the missing one is rebased to `../gone.png`.
