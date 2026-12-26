
### SvgFlattener

#### Verification Approach

`SvgFlattener` is verified with unit tests in `SvgFlattenerTests.cs` (the operation), `SvgFlattenerLinkTests.cs` (the
link scanner and the rebasing), `SvgFlattenerSelfContainedTests.cs` (the self-contained copies),
`SvgFlattenerVectorTests.cs` (the vector composition), `SvgFlattenerVectorIsolationTests.cs` (the host style),
`SvgFlattenerModelTests.cs` (the standard content that round-trips through the model, the content it drops, and the
guard that the viewer holds no XML tree), `SvgFlattenerVectorParityTests.cs` (the parity harness), and
`SvgPictureSplicerTests.cs` (the placement and the ids of a spliced picture, as a model subtree) in the Viewer test
project. The tests write small SVG drawings to a temporary directory next to copies of the Mermaid diagram and the
OpenSCAD model of the fixtures, the PDF of the fixture factory, and solid PNG files, call `SvgFlattener.Execute` on the
probed drawing, and examine the copy as text (the data URIs are decoded and their PNG headers read for the sizes) and
read it back into the model with `SvgReader` for the structure, the ids, and the references: the copy is standard SVG,
so it reads back without a finding, and, where a test compares it with the input, with the link as the only difference.
Nothing is mocked; the drawing of the pictures is the resolver of render, verified with `SourceLoader` and the core
resolver. The tests assert outcomes only (bytes, sizes, codes), never time.

#### Test Environment

N/A - standard test environment; the tests write only to temporary directories that each test deletes.

#### Acceptance Criteria

- All unit tests pass with zero failures.
- Exactly the links to files only CanvasNet draws (and nested SVG files that link one) are replaced, at their placement
  size times the scale, and every other standard SVG content of the drawing is kept (the copy is written from the model,
  so comments, whitespace, and content the model does not carry are not: each dropped element is a warning, and an error
  with the strict option).
- A diagram, a chart, or an equation is spliced in as vector graphics (text stays text, no PNG picture), mapped onto its
  box by its `viewBox` and the `preserveAspectRatio` of the element, clipped, with every id and reference prefixed so
  none collides, the attributes of the element carried over, and the copy within a pixel-comparison tolerance of the
  copy that embeds the PNG picture; every other kind stays a PNG picture, and a picture that cannot be placed falls back
  to the PNG picture with a warning.
- Nothing is written when nothing is replaced; a link the drawing never shows is the warning
  `svg-flatten-image-not-drawn`.
- The file-access policy of the request and the limits of render apply, a copy over the limit is `size-limit`, and
  every refused input or output has its documented code.
- With `SelfContained`, every local raster is embedded with its documented media type (PNG, JPEG, GIF,
  and WebP byte for byte, a PNG, JPEG, or GIF file only once it decodes and a WebP file after its signature alone;
  BMP, TIFF, and JPEG 2000 as PNG of their own size), every local SVG file is spliced in with its own links embedded,
  the links that are not
  local and the files of an unknown kind stay as written, the limits of the embedding (64 different files, 4 levels,
  cycles, the pixel budget, the output limit) leave a link with its note or refuse the copy, the copy is written
  exactly when the drawing has a local link, and without `SelfContained` the result is unchanged.

#### Test Scenarios

**SvgFlattener_Execute_MermaidImage_SplicedAsVector**, **SvgFlattener_Execute_PlantUmlImage_SplicedAsVector**, and
**SvgFlattener_Execute_MathMlImage_SplicedAsVector**, and **SvgFlattener_Execute_VegaLiteImage_SplicedAsVector**: a 60
by 40 placement of a diagram (120 by 40 of an equation, 160 by 100 of a Vega-Lite chart) is replaced by its SVG: the
mode is `vector`, the size is that of the placement, the copy has `text` and `path` elements and no PNG data URI, the
link is gone, and no note is given.

**SvgFlattener_Execute_ModelImage_ReplacedWithPngDataUri**: a 60 by 40 placement of an OpenSCAD model becomes one PNG of
60 by 40 pixels, in the mode `raster`.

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
**SvgFlattener_Execute_HrefAndXlinkHref_OnlyEffectiveLinkKept**: `xlink:href="doc.pdf#page=1"` is replaced and
reported as written; when an element has both attributes only the effective one (`href`) is read and the copy holds one.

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

**SvgFlattener_Execute_LinkReadWithReducedGuarantees_IsFlattenedWithAWarning**: a link whose file the engine read with
reduced guarantees (a network share a roots policy accepted, simulated by the internal seam) is flattened and is the one
`image-reduced-guarantees` warning naming the link as written and no host directory.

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

**SvgFlattener_FindImageLinks_\*** (`SvgFlattenerLinkTests.cs`): the link and the line of the element are found with
tabs, line breaks, and spaces around `=`, characters outside the basic plane before it, and lone CR line breaks; the
link is the decoded, trimmed value, and `href` wins over `xlink:href`; markup in comments and character data and an
image inside a `foreignObject` are not found; and images in a `defs`, a `symbol`, a pattern, a marker, a nested `svg`,
and a group, all prefixed `s:`, are found in document order.

**SvgFlattener_RebaseLink_\*** (`SvgFlattenerLinkTests.cs`): sibling and parent folders give relative paths with `/`,
the query and the fragment are kept as written (the writer escapes them), a space is percent-encoded, and a data URI, a
network URL, a `#` link, a rooted path, and an empty link are left alone; a path with a null character is left alone,
and a path too long for the file system does not throw. **SvgFlattener_IsWindowsRootedPath_\*** and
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

**SvgFlattener_Execute_SelfContainedNestedSvgLinkingPng_SplicedWithPngEmbedded**: `board.svg` links `parts/panel.svg`,
which links `photo.png` beside it; the copy has the text of the panel spliced in (mode `vector`, nothing in
`Inlined`) whose own link is the data URI of the photo's bytes, with no `data:image/svg+xml` URI and no note.

**SvgFlattener_Execute_SelfContainedDataFragmentAndNetworkLinks_LeftAsWritten** and
**SvgFlattener_Execute_SelfContainedNoLocalLinks_NothingWritten**: a data URI, a `#` link, an `https:` link, a
`//server` link, and a `file:` URI with a host are kept as written while a local PNG beside them is embedded; a drawing
with only such links has nothing to flatten, writes nothing, and reports nothing.

**SvgFlattener_Execute_SelfContainedWithDiagram_DiagramReplacedAndRasterEmbedded**: a Mermaid diagram is spliced in as
vector graphics at its 60 by 40 placement while a PNG beside it is embedded; neither link is left.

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
**SvgFlattener_Execute_SelfContainedMissingRasterInNestedSvg_ReportedOnce**: an SVG file that links itself keeps its own
link, so it is not spliced (it refers outside itself): it is embedded as a PNG picture, with one cycle warning with the
origin `["loop.svg"]` and the warning `svg-flatten-vector-fallback`; a chain of five nested
files stops with the warning `more than 4 levels deep`; a missing PNG in a shown nested file, which the resolver and the
flatten of the nested file both find, is reported once (and the file, which still links it, is a PNG picture with the
fallback warning).

**SvgFlattener_Execute_SelfContainedOverOutputLimit_ThrowsSizeLimitAndWritesNothing** and
**SvgFlattener_Execute_SelfContainedRasterWithWrongSignature_ThrowsCorruptInput**: a 64 by 64 PNG under a 2000-byte
limit is `size-limit` with no file; a `.png` that holds text is `corrupt-input` starting
`'board.svg' embeds 'logo.png': ` with no file.
**SvgFlattener_Execute_SelfContainedBigPhotoOverTheDocumentBudget_IsWrittenAndReadBack**: a noise PNG whose data
URI is about 7.7 million characters, more than the reader's document budget and far below its image budget, is embedded
(the copy is over 5,000,000 bytes) and the copy is read and drawn by the codec.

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

**SvgFlattener_Execute_ImageAttributes_AreCarriedToTheGroup** and
**SvgPictureSplicer_Splice_HostAttributes_AreCarriedOver**: `id`, `class`, `opacity`, `transform`, `clip-path`, a title,
and the conditions of the `image` element are on the group that holds the diagram (the style without
`image-rendering`), which has no link, width, or height.

**SvgFlattener_Execute_TwoCopiesAndHostIds_AllIdsUniqueAndReferencesResolve**: an SVG file with a gradient, a clip path,
and a marker, linked twice (self-contained) into a drawing that defines the same ids and one that looks like the id
prefix of the splice, gives a copy that reads back into the model with every id unique, the ids of the drawing
unchanged, the picture's ids prefixed in each copy, and every reference (paint, clip path, marker) finding an id.

**SvgFlattener_Execute_UnplaceableElement_FallsBackToPngAndWarns** and
**SvgFlattener_Execute_OnlyUnplaceableElements_IsRaster**: an element sized in percent keeps the PNG picture with the
warning `svg-flatten-vector-fallback`, so a link used by it and by a placeable element has the mode `mixed` and one PNG
data URI, and a link used only by it has the mode `raster`.

**SvgFlattener_Execute_PictureThatWouldMakeTheCopyTooDeep_FallsBackToPng**: a Mermaid diagram linked at depth 98 of a
drawing would make the copy deeper than the SVG reader accepts (100), so the recorder also draws its pixels
(predicted by `NeedsPixels`) and the copy keeps the PNG picture with the warning `svg-flatten-vector-fallback` that says
how deep it would be, and the copy reads back with no finding.

**SvgFlattener_Execute_VectorOverOutputLimit_ThrowsSizeLimitAndWritesNothing** and
**SvgFlattener_Execute_ManyElementsOfOnePicture_CheckedAsTheCopyGrows**: a diagram over the output limit is `size-limit`
with no file, and two elements of one diagram are charged twice: a limit that fits two copies lets both through and one
that fits one and a little more refuses.

**SvgFlattener_Execute_PlainSvgFile_SplicedOnlyWhenSelfContained**: a plain linked SVG file with a script is left as a
link (nothing written) by default; self-contained, it is spliced (mode `vector`, format `svg`) with its circle, without
the script, with no `data:` URI, and the finding of the typed model for the script is reported with the origin
`["badge.svg"]`.

**SvgFlattener_Execute_CompositeSvgFile_SplicedWithItsDiagramsAsVector**,
**SvgFlattener_Execute_CompositeSvgFileWithModel_KeepsTheModelAsSharpPng**, and
**SvgFlattener_Execute_CompositeSvgFileThatCannotBePlaced_FallsBackToPngWithWarning**: an SVG file that links a diagram,
linked twice, is spliced twice with the diagram's text and unique ids and no data URI; a file that links a model keeps
it as a PNG of 200 by 200 pixels when the drawing is flattened at scale 2; a file whose size is a percentage is a PNG
picture of the placement with the warning `svg-flatten-vector-fallback` naming the reason.

**SvgFlattener_Execute_InheritedFillAroundTheImage_DoesNotReachThePicture**: with a `fill="none"` group around the
`image`, the content group of the picture, read back from the copy, has the fill set to black, the stroke to `none`,
and the font size to `initial`.

**SvgFlattener_Execute_HostStyle_DoesNotChangeASplicedPicture** (`SvgFlattenerVectorIsolationTests`): a drawing with a
`<style>` sheet (`text`, `path`, `rect`, `g`, `tspan`, `*`, `.node`, `.mermaid-node`, and id rules for the fill, stroke,
opacity, font, and line properties; `stop`, `marker`, `pattern`, `clipPath`, `defs`, `symbol`, and `feFlood` rules for
the stop color and opacity, the flood color, and the fill, stroke, and stroke width of resource content; and rules on
`text`, `tspan`, `path`, `circle`, `line`, `polygon`, and `use` for `visibility`, `paint-order`, `color`,
`text-decoration`, `mix-blend-mode`, `dominant-baseline`, `display`, `shape-rendering`, `text-rendering`, the spacing
and weight, `text-anchor`, `clip-path`, and `mask`) and a group around the `image` that inherits a fill, stroke, stroke
width, font family and size, weight, and text anchor, and the same drawing without them, each with a Mermaid diagram, a
PlantUML diagram, a MathML equation, and a linked SVG file with a gradient, a marker, a pattern, a clip path, and a
`use` of a shape in `defs` (flattened self-contained), are drawn with the SVG renderer with the bundled fonts only: the
pictures are identical pixel by pixel, and the copy has no `style` element.
**SvgFlattener_Execute_VectorSplice_RenamesTheClassesOfThePicture**: the class of the picture is `cnv1-node` and no
element keeps the class a rule of the drawing names. **SvgFlattener_Execute_HostStyleSheet_IsResolvedAndNotWritten**:
the rules of a drawing's style sheet are resolved onto its own elements (a `.host` rectangle holds its fill), the copy
has no `style` element, and every class of the picture has the prefix. Measured against the same drawings flattened
before the model (the text splice, 148 cases of placements, kinds, linked SVG files, composites, bindings, and bindings
baked): the copies drawn at three times their size are identical in all but the five drawings with a host
`g{opacity:.5}` rule, which differ by at most 23 levels because the old copy kept the style sheet and its `g` rule also
matched the group that replaced the `image` (the opacity applied twice); the new copy is the one nearer to the drawing
drawn directly (0 to 35 pixels over 16 levels against 2,547 to 12,846).

**SvgFlattener_Execute_EncodedHostIds_ReserveTheirPrefix**: a drawing with the ids `cnv&#49;-x` and `cnv&#x32;-y` (which
are `cnv1-x` and `cnv2-y`) and a Mermaid diagram gives a vector copy in which the picture's ids start with `cnv3-`, no
id but the two of the drawing starts with `cnv1-` or `cnv2-`, every id is unique, and every reference finds an id.

**SvgFlattener_Execute_LinkedSvgWithExternalReference_IsEmbeddedAsPngWithoutTheReference**: a linked SVG file (flattened
self-contained) with an `image` of a network URL and a `use` of another file is a PNG picture (mode `raster`, one PNG
data URI) with the warning `svg-flatten-vector-fallback` that says the reference is not part of the document, and the
copy holds neither the URL nor the file name.

**SvgFlattener_Execute_VectorSplice_MatchesTheEmbeddedPngPicture** and
**SvgFlattener_VectorParityHarness_DetectsAPictureShiftedByOnePixel** (`SvgFlattenerVectorParityTests`): for a MathML
equation at its natural size and twice it, for the Vega-Lite chart `baskets.vl.json` at its natural size and in a wide
and a tall box (no pixel differs by more than 16 levels), and for every Mermaid and PlantUML fixture of the Viewer test
project that draws something (the Mermaid `journey` fixture is a placeholder that draws nothing and was replaced by
`shipping`) at its natural size and fitted into a wide and a tall box (38 cases), a drawing flattened with the picture
spliced as vector and the same drawing with the PNG picture a flatten embedded before are drawn with the SVG renderer
with the bundled fonts only (`UseSystemFonts = false`) and compared over white. Each case must have ink: at least 0.5%
of the placement is not white in the splice, in the picture drawn alone, and in the PNG picture, so a blank case fails.
The splice equals the picture's SVG drawn alone within 2 levels on at most 0.1% of the pixels (measured: 0 pixels in all
35 cases); no pixel of a diagram differs from the PNG picture by more than 64 levels (measured: 0) and at most 0.3% by
more than 16 (measured worst: 121 pixels, 0.16%, a PlantUML use case diagram at its natural size); an equation: at most
1.5% by more than 64 (measured: 0.23% at its natural size and 0.87% at twice it), its glyphs being placed by the text
layout of the SVG renderer; and the same drawing shifted by one pixel is far outside the tolerance. The limits are about
twice the worst measured value.

**SvgPictureSplicer_Splice_PreserveAspectRatio_PlacesThePictureInTheBox** and the tests of its other placements: a
100 by 50 picture in a 200 by 200 box at 10,20 has the translation, scale, and clip rectangle of `xMidYMid meet` (10,70,
scale 2, clip 10,70,200,100), the other alignments with `meet` and `slice`, `none` (scale 2 by 4), `defer`, and an
unknown value as the default, read from the content transform (a matrix) and the clip rectangle of the model;
**SvgPictureSplicer_Splice_TallPictureInWideBox_IsCenteredAndClippedToItself**,
**SvgPictureSplicer_Splice_ViewBoxOrigin_IsTranslatedAway**,
**SvgPictureSplicer_Splice_RootViewportWithOtherAspect_FitsTheViewBoxFirst** (a square `viewBox` in a 200 by 100
viewport is twice its size, centered, and clipped to what it covers), and
**SvgPictureSplicer_Splice_WidthAndHeightWithUnits_AreUserUnits** (`2in` is 192 units; a missing side follows the
`viewBox`; a picture shown at its own size has no transform).

**SvgPictureSplicer_Splice_PictureThatCannotBePlaced_ThrowsSpliceException** and
**SvgPictureSplicer_Validate_UsableAndUnusablePictures**: no size, a percentage, a font-relative size, and a box with no
area are refused with the reason, an external link of an `image` is refused by `Validate`, and a null argument is a
defect.

**SvgPictureSplicer_Splice_Content_IsClippedByAClipPath**: the `clipPath` has the id of the prefix and a group clips to
it by a typed reference.

**SvgPictureSplicer_Splice_IdsAndReferences_ArePrefixedConsistently**,
**SvgPictureSplicer_Splice_TwoCopiesAndHostIds_ShareNoId**, and
**SvgPictureSplicer_Splice_BindingsAndImageFragments_FollowThePrefix**: the ids of a gradient, a gradient that uses it
as its template, a marker, a clip path, a mask, a filter, a pattern and its template, a group, and the root are
prefixed; every typed reference (the `fill` and `stroke` paint servers, `clip-path`, `mask`, `filter`, the marker, the
`href` of a `use`, a template, and an `feImage` or `image` that names a fragment, and the image id of a position
binding) is rewritten to the prefixed id and finds one; two copies share no id and none is the plain id of the drawing.

**SvgPictureSplicer_Splice_Classes_AreRenamedWithThePrefix**: the classes of the root and of every element get the
prefix. **SvgPictureSplicer_Splice_InheritedProperties_AreResetAndRootValuesApply**: the content group states each
inherited property with its value in a separate document (black fill, no stroke, a stroke width of 1, `initial` font
properties, markers `none`, and so on), the values of the root apply, `inherit` on the root is the initial value, and a
non-inherited property of the root (`display`) is kept.

**SvgPictureSplicer_Splice_PictureWithClipId_DoesNotCollideWithTheClipPath**: a picture with elements `clip` and `clip1`
keeps them (prefixed), and the clip path the splice adds takes the first id the picture does not use (`p-clip2`), which
the clip group references. **SvgPictureSplicer_Splice_LeavesThePictureAndTheHostUnchanged**: the model of the picture
and the element are not changed by a splice (they are immutable) and splicing twice gives equal groups.

**SvgFlattener_Execute_VisibilityPaintOrderNestedSvgAndGroupOpacity_RoundTrip** and
**SvgPictureSplicer_Splice_VisibilityAndPaintOrder_ArePinnedLikeOtherInheritedProperties**: a drawing with a hidden
rectangle, a text with a `paint-order`, a nested `svg`, and a group with an `opacity`, and a linked SVG file with a
hidden rectangle, a path with `paint-order="markers stroke fill"`, a nested `svg` (with a `collapse` rectangle), and a
group with an `opacity`, spliced self-contained into a hidden group with a paint order on an `image` that says
`visibility="visible"`, are flattened with no note; the copy reads back with no finding and no dropped attribute, every
value is where it was (the file's with its ids prefixed), and the group of the content states `visible` and `normal`
again, so the picture is neither hidden nor stroked first by the drawing around it; the splicer pins both properties as
it does the other inherited ones, keeps the root's own values, and takes `inherit` as the initial value.
**SvgPictureSplicer_Splice_RelativeRootFontWeight_IsPinnedAgainstTheInitialWeight**: a picture whose root says
`font-weight="bolder"` or `lighter`, spliced into a drawing around which any weight may be inherited, states the number
that the keyword has in a separate document (700 and 100, against the initial 400), an absolute `300` is kept, and
`inherit` and no value are the initial value.
**SvgFlattener_Execute_LinkedSvgWithFontWeights_KeepsWeightsAndDrawsTheSameFaces**: a linked SVG file with a Montserrat
line of weight 300 and one of weight 800, flattened self-contained at its own size, is spliced as vector graphics, the
copy reads back with two texts of the weights 300 and 800 and the family `Montserrat`, and the copy drawn with
`UseSystemFonts = false` has exactly the pixels of the file drawn the same way, so the Light and ExtraBold faces survive
the flatten. **SvgFlattener_Execute_PrefixedImageWithOtherDefaultNamespace_IsSplicedIntoTheSvgNamespace**: an `s:image`
that declares `xmlns='urn:host'` is spliced like any `image`, the copy reads back with the diagram's text, and holds no
`urn:host`. **SvgFlattener_Execute_VectorPictures_AreChargedAgainstThePixelBudget**: two different diagrams shown 6000
by 6000 (36,000,000 pixels each) do not fit the budget of 64,000,000 together: the first is vector, the second gets the
warning `svg-image-too-large` and stays a link.

**SvgPictureSplicer_Splice_RootTransform_IsComposedIntoTheContentTransform**: a picture whose root has the transform
`translate(10 0)`, `rotate(90)`, `skewX(30) scale(0.5, 2)`, or `matrix(1 0 0 1 5 6)` (as the reader binds it) has a
content transform of the viewBox into the viewport, the root transform, and the placement (scale 2 and translate 10,70
for the 100 by 50 picture in the 200 by 200 box at 10,20), with the box as the clip.

**SvgFlattener_Execute_RootTransformOfALinkedSvgFile_IsAppliedInTheCopy**: a linked file of 20 by 20 units whose root
has `translate(5 2) scale(1.5)` is spliced as vector with the content transform of scale 3 and translate 10,4, and the
copy drawn at 40 by 40 is pixel for pixel the file drawn alone at 40 by 40.

**SvgPictureSplicer_Splice_DeferredAspect_UsesTheRootAspectOfThePicture**: an `image` aspect of `defer xMaxYMax slice`
with a root `xMinYMin meet` is placed as `xMinYMin meet` (10,20, scale 2, clip 10,20,200,100); without a root aspect as
`xMaxYMax slice` (-190,20, scale 4); a bare `defer` with a root `xMaxYMax meet` as that; and without `defer` the value
of the `image` wins over the root's; a root that states the default (`xMidYMid meet`) counts as stating one.

**SvgFlattener_Execute_DeferWithExplicitDefaultAspectOfTheFile_UsesTheFilesAspect**: a file that states `xMidYMid meet`
is centered in its 40 by 20 box under an `image` of `defer xMinYMin meet` (translate 10,0), and a file that states none
is placed by the `image` aspect (translate 0,20 for the second box).

**SvgPictureSplicer_CheckSelfContained_ExternalReference_ThrowsSpliceException** and
**SvgPictureSplicer_CheckSelfContained_InternalReferences_AreKept**: an `image` of an `https` URL, of a file, and of a
`data:image/svg+xml` URI, an `feImage` of a URL, and a `fill` or `stroke` with a `url()` of a URL or a file each make
`CheckSelfContained` and `Validate` throw a `SpliceException` that says the reference is not part of the document;
fragments (`url(#g)`, `href="#g"`), a raster `data:` URI, and an unrelated `a` element's link are kept.
**SvgPictureSplicer_Splice_WhatTheModelDropped_IsNotInTheGroup**: a style sheet with an `@import`, a script, `metadata`,
a `use` of `other.svg#shape`, and a `foreignObject` are dropped when the picture is read (with findings), so the picture
is not refused for them and the group holds nothing of them.

**SvgPictureSplicer_TryResolve_ReadsAbsoluteLengthsOnly** and
**SvgPictureSplicer_TryReadBox_RequiresAbsolutePositiveSize**: the absolute units of CSS are read to user units; a
percentage, a font-relative unit, a viewport unit, and an expression are not; a box needs absolute numbers and a
positive size. **SvgPictureSplicer_Measure_CountsElementsAndDepth**: the elements (a title and a description counted)
and the depth of a picture.

**SvgFlattener_Execute_ReplacedLink_RestOfTheDrawingIsKeptAsStandardSvg**: a drawing with a comment that contains an
`image` tag, an element of another namespace, a style sheet, a `title`, a rectangle, odd spacing around `=`, and an
`image` of a model reads back, after the flatten, into the model of the input with only the link replaced; there is no
comment, no `style` element, and no `foo`, the title stays, the rectangle holds the fill the sheet gave it, and the
foreign element is the one warning `svg-foreign-namespace` with its line.
**SvgFlattener_Execute_ByteOrderMark_KeptAndLineBreaksNormalized**: a byte order mark is kept, no carriage return is
left, and the copy reads back to its rectangle and a PNG picture.

**SvgFlattener_Execute_StandardContent_RoundTripsThroughTheModel**: a drawing with a title and description, linear and
radial gradients (one by `href`), a pattern, a clip path, a mask, a marker, a filter, a symbol and a `use`, a path with
a dash array and a marker, text with a `tspan`, a nested `svg`, and an `image` with
`preserveAspectRatio="defer xMinYMin slice"` is flattened self-contained: the copy reads back to the model of the input
with only the link of the image a data URI of the PNG file, with the `defer` keyword kept, and with no finding.

**SvgFlattener_Execute_ContentTheModelDoesNotCarry_IsDroppedWithWarnings** and
**SvgFlattener_Execute_ContentTheModelDoesNotCarry_StrictIsAnError**: an Inkscape drawing with a `sodipodi:namedview`,
`metadata`, a script, a `foreignObject`, a style sheet, and `inkscape:` and `sodipodi:` attributes is flattened without
all of them, with the title, the description, and the resolved fill kept, one warning for the named view
(`svg-foreign-namespace`) and one each for the metadata, the script, and the `foreignObject`
(`svg-unsupported-element`) with the lines they are on and the severity `warning`, and the copy reads back with no
finding; with the strict option the same drawing is `unsupported-feature` and nothing is written. The `inkscape:` and
`sodipodi:` attributes of the rectangle are two further warnings (`svg-dropped-attributes`, one for each namespace).

**SvgFlattener_Execute_StrictLossInALinkedSvgFile_IsAnErrorNotAFallback**: a linked file that links a diagram (so that
it would otherwise be kept as a PNG picture) and holds a `metadata` element, or an attribute the model does not use, is
spliced as vector with a warning that has the file as its origin; with the strict option the same flatten is
`unsupported-feature` naming the file and nothing is written.
**SvgFlattener_Execute_AttributesTheModelDoesNotCarry_AreReportedPerNamespaceAndElement** and
**SvgFlattener_Execute_AttributesTheModelDoesNotCarry_StrictIsAnError**: Inkscape attributes on the root, a group, a
rectangle, and a path (one warning for the namespace with the count 5 and four names, on the line of the first), a
private namespace (one warning), unknown attributes on a group, two rectangles (count 3), and a path (one warning for
each kind of element, in document order, with the first line), and none for the `xmlns` declarations, the `version` and
`baseProfile` of the root, and the attributes of a dropped `metadata` element; none of them is in the copy; with the
strict option an unused attribute alone is `unsupported-feature` naming its namespace with nothing written, a drawing
with only declarations and a version is flattened with no note, and the unused attribute of a nested SVG file is a
warning whose origin is the file.

**SvgFlattener_Execute_TwoRuns_WriteIdenticalBytes** and **SvgFlattener_Execute_SameInputTwice_WritesIdenticalBytes**:
the same input gives the same bytes. **ViewerAssembly_ReferencesNoXmlTreeOrXmlReaderWriter**: the metadata of the viewer
assembly refers to no type of `System.Xml` but `XmlException` (no `XElement`, `XDocument`, DOM node, reader, or writer),
so no XML tree is edited anywhere in the viewer.

##### CanvasNetViewer-Imaging-SvgFlattener-InMemory: The Flatten With A Resolver In Place Of The File System

**Tests**: `CanvasNetViewer_RenderPicture_SvgCompositionOfEveryKind_IsVectorWithMixedPictures`,
`CanvasNetViewer_RenderPicture_NestedSvg_ResolvesLinksRelativeToItself`,
`CanvasNetViewer_RenderPicture_SvgCompositionOverScope_RefusesLinksOutsideTheRoots`
(`CanvasNetViewerPictureCompositionTests.cs`),
`SvgFlattener_Execute_SelfContainedNestedSvgLinkingPng_SplicedWithPngEmbedded`,
`SvgFlattener_Execute_SelfContainedSvgCycle_StopsWithWarning` (`SvgFlattenerSelfContainedTests.cs`)

A drawing given as bytes with a location is flattened through a `MemoryResources` (with `Recording`): every link of
every level is asked for relative to the location of the file that holds it, the vector kinds are spliced and the others
embedded, a link outside a confined scope is a note and is never opened, and no file system path appears in the result.
The tests of the flatten of a file, which run the same code with no `MemoryRun`, are unchanged and pass, which is the
proof that the file route is not altered: a drawing that links a drawing that links a PNG is spliced with the PNG
embedded, and a drawing that links itself stops with a warning.
