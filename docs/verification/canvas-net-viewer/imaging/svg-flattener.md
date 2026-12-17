
### SvgFlattener

#### Verification Approach

`SvgFlattener` is verified with unit tests in `SvgFlattenerTests.cs` (the operation), `SvgFlattenerLinkTests.cs` (the
link scanner and the rebasing), `SvgFlattenerSelfContainedTests.cs` (the self-contained copies),
`SvgFlattenerVectorTests.cs` (the vector composition), `SvgFlattenerVectorParityTests.cs` (the parity harness), and
`SvgPictureSplicerTests.cs` (the placement and the ids of a spliced picture) in the Viewer test project. The tests write
small SVG drawings to a temporary directory next to copies of the Mermaid diagram and the OpenSCAD model of the
fixtures, the PDF of the fixture factory, and solid PNG files, call `SvgFlattener.Execute` on the probed drawing, and
examine the copy as text (or as XML for the ids): the data URIs are decoded and their PNG headers read for the sizes,
and, for the pictures that stay pixels, putting the original link back over the data URI must give the input byte for
byte (the byte-for-byte tests use an OpenSCAD model, which cannot be written as SVG). Nothing is mocked; the drawing of
the pictures is the resolver of render, verified with `SourceLoader` and the core resolver. The tests assert outcomes
only (bytes, sizes, codes), never time.

#### Test Environment

N/A - standard test environment; the tests write only to temporary directories that each test deletes.

#### Acceptance Criteria

- All unit tests pass with zero failures.
- Exactly the links to files only CanvasNet draws (and nested SVG files that link one) are replaced, at their placement
  size times the scale, and every other byte of the drawing is kept.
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

**SvgFlattener_FindImageLinks_Elements_AreLocatedFromTagToEnd**: an empty element, one with an end tag and a child, a
prefixed one, and one with a `>` in a value are each found from the `<` of their start tag to the end of their end tag,
with the prefix and namespace recorded, and an `image` without a link is not found.

**SvgFlattener_ReadPlacement_Element_BoxAspectAndCarriedAttributes**,
**SvgFlattener_ReadPlacement_BoxNotAbsoluteNumbers_HasNoPlacement**, and
**SvgFlattener_ReadPlacement_PrefixedElement_GroupKeepsPrefixAndDeclaresNamespace**: the box of an element in `in`,
`mm`, and plain numbers, its `preserveAspectRatio`, and the attributes carried over exactly as written (everything but
the box, the aspect, `image-rendering`, `crossorigin`, and the links); a percentage, a font-relative size, a missing or
zero size, and a malformed start tag have no placement; a prefixed element keeps its prefix and declares the default
namespace.

**SvgFlattener_Execute_ImageAttributes_AreCarriedToTheGroup**: `id`, `class`, `opacity`, `transform`, and `clip-path` of
the `image` element are on the group that holds the diagram, which has no link, width, or height.

**SvgFlattener_Execute_TwoCopiesAndHostIds_AllIdsUniqueAndReferencesResolve**: an SVG file with a gradient, a clip path,
and a marker, linked twice (self-contained) into a drawing that defines the same ids and one that looks like the id
prefix of the splice, gives a copy that is well-formed XML in which every id is unique, the ids of the drawing are
unchanged, the picture's ids are prefixed in each copy, and every reference finds an id.

**SvgFlattener_Execute_UnplaceableElement_FallsBackToPngAndWarns** and
**SvgFlattener_Execute_OnlyUnplaceableElements_IsRaster**: an element sized in percent keeps the PNG picture with the
warning `svg-flatten-vector-fallback`, so a link used by it and by a placeable element has the mode `mixed` and one PNG
data URI, and a link used only by it has the mode `raster`.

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
`image`, the group of the picture sets the fill to `#000`, the stroke to `none`, and the font size to `initial` in its
inline `style`, and carries no `fill` attribute.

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
pictures are identical pixel by pixel (without the properties stated, 200 to 24,000 pixels differ; a shape that a `use`
instantiates differed by 549 until it inherited with the `inherit` keyword).
**SvgFlattener_Execute_VectorSplice_RenamesTheClassesOfThePicture**: no element of the picture keeps a class a rule of
the drawing names.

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
unknown value as the default; **SvgPictureSplicer_Splice_TallPictureInWideBox_IsCenteredAndClippedToItself**,
**SvgPictureSplicer_Splice_ViewBoxOrigin_IsTranslatedAway**,
**SvgPictureSplicer_Splice_RootViewportWithOtherAspect_FitsTheViewBoxFirst** (a square `viewBox` in a 200 by 100
viewport is twice its size, centered, and clipped to what it covers), and
**SvgPictureSplicer_Splice_WidthAndHeightWithUnits_AreUserUnits** (`2in` is 192 units; a missing side follows the
`viewBox`).

**SvgPictureSplicer_Splice_PictureThatCannotBePlaced_ThrowsSpliceException** and
**SvgPictureSplicer_Validate_UsableAndUnusablePictures**: a root that is not `svg`, no size, a percentage, an unusable
`viewBox`, malformed XML, and a box with no area are refused with the reason, and a usable root passes without the rest
being read.

**SvgPictureSplicer_Splice_Content_IsClippedByAClipPath**: the `clipPath` has the id of the prefix and a group clips to
it.

**SvgPictureSplicer_Splice_IdsAndReferences_ArePrefixedConsistently**,
**SvgPictureSplicer_Splice_TwoCopiesAndHostIds_ShareNoId**, and
**SvgPictureSplicer_Rewrite_Attribute_PrefixesIdsAndReferences**: the ids of a gradient, marker, clip path, mask,
filter, pattern, group, and the root are prefixed; every `url(#id)` (with quotes and spaces), `#id` link in `href` and
`xlink:href`, and `aria-*` list is rewritten; a link to another file, a `data:` URI, and a URL with a file are left
alone; two copies share no id.

**SvgPictureSplicer_Splice_InheritedProperties_AreResetAndRootAttributesApply**,
**SvgPictureSplicer_Splice_PresentationAttributes_BecomeInlineStyleAndClassesAreRenamed**,
**SvgPictureSplicer_Splice_HostProperties_AreStatedOnTheElements**,
**SvgPictureSplicer_FindHostProperties_FindsThePropertiesOfTheStyleSheets**,
**SvgPictureSplicer_Splice_TextAndAttributes_AreEscapedAndCommentsDropped**, and
**SvgPictureSplicer_Splice_PrefixedHost_DeclaresTheDefaultNamespace**: the group resets the inherited properties (as
inline style) and the root attributes of the picture override and add to them; the presentation attributes of the
elements become inline style merged with a `style` attribute (which wins), with a bare number in `font-size` as pixels,
and each class gets the prefix; for the properties a style sheet sets (found with the `font` shorthand as its longhands,
in a CDATA section and a media block) every element states `inherit` for an inherited property and the initial value
for `opacity`; a `style` sheet and a
`script` are dropped; text, CDATA, and attribute values are escaped and comments dropped; a prefixed host declares the
SVG namespace, and `xmlns:xlink` is declared only when the picture uses it.

**SvgPictureSplicer_Splice_HostPropertiesOfEveryElement_AreStated**: with rules for stops, markers, patterns, clip
paths, `defs`, text, `feFlood`, `symbol`, and everything, the stops state `stop-color` and `stop-opacity`, the content
of a marker, a pattern, and a clip path and the `defs` state `fill` as `inherit`, a marker and a symbol state
`overflow: hidden`, text states `visibility:inherit`, `mix-blend-mode:normal`, `text-decoration:none`, and
`display:inline`, `feFlood` keeps its `flood-color` attribute and writes it as style with `flood-opacity:1`, an
attribute `visibility` and `dominant-baseline` are also written as style, the group resets `visibility`, `color`, and
`paint-order`, and a shape in `defs` that a `use` instantiates states `fill:inherit`.

**SvgPictureSplicer_Splice_PictureWithClipId_DoesNotCollideWithTheClipPath**: a picture with elements `clip` and `clip1`
keeps them (prefixed), and the clip path the splice adds takes the first id the picture does not use (`p-clip2`), which
the clip group references. **SvgPictureSplicer_Splice_XmlId_IsPrefixedAndReferencesFollow**: an `xml:id` is prefixed
like an `id` and a `use` of it follows. **SvgPictureSplicer_Splice_PrefixUsedByARootAttribute_IsDeclared**: a prefix
used only by an attribute of the root the group carries (`inkscape:label`) is declared on the group, so the result is
well-formed. The `Rewrite` cases also cover `URL(#a)` and `Url('#a')` (any case of `url(`) and `xml:id`.

**SvgFlattener_Execute_PrefixedImageWithOtherDefaultNamespace_KeepsThePictureInTheSvgNamespace**: for an `s:image` that
declares `xmlns='urn:host'`, the group does not carry that declaration, so no element of the copy is in `urn:host` and
the picture's text is in the SVG namespace. **SvgFlattener_Execute_VectorPictures_AreChargedAgainstThePixelBudget**: two
different diagrams shown 6000 by 6000 (36,000,000 pixels each) do not fit the budget of 64,000,000 together: the first
is vector, the second gets the warning `svg-image-too-large` and stays a link.

**SvgPictureSplicer_Splice_RootTransform_IsComposedIntoTheContentTransform** and
**SvgPictureSplicer_Splice_InvalidRootTransform_ThrowsSpliceException**: a root with `translate(10 0)`, `rotate(90)`,
`skewX(30) scale(0.5, 2)`, or `matrix(1 0 0 1 5 6)` has a content transform of the placement (`translate(10 70)
scale(2)` for the 100 by 50 picture in the 200 by 200 box at 10,20), the root transform, and the viewBox into the
viewport, with the box as the clip; a root transform with a non-number is refused.

**SvgPictureSplicer_Splice_DeferredAspect_UsesTheRootAspectOfThePicture**: an `image` aspect of `defer xMaxYMax slice`
with a root `xMinYMin meet` is placed as `xMinYMin meet` (10,20, scale 2, clip 10,20,200,100); without a root aspect as
`xMaxYMax slice` (-190,20, scale 4); a bare `defer` with a root `xMaxYMax meet` as that; and without `defer` the value
of the `image` wins over the root's.

**SvgPictureSplicer_Splice_ExternalReference_ThrowsSpliceException** and
**SvgPictureSplicer_Splice_InternalReferences_AreKept**: an `image` of an `https` URL, of a file, and of a
`data:image/svg+xml` URI, a `use` of `other.svg#shape`, an `feImage` of a URL, a `url()` with a file or a URL in a
`style`, a `filter`, or a `fill` (also with spaces and quotes), and a `foreignObject` each make both `Splice` and
`CheckSelfContained` throw a `SpliceException`; fragments (`url(#g)`, `href="#g"`), a raster `data:` URI, and the link
of an `a` element are kept, and a `style` element with an `@import` and a font face is dropped.

**SvgPictureSplicer_TryParseLength_ReadsAbsoluteLengthsOnly** and
**SvgPictureSplicer_ParseAspect_ReadsAlignmentAndSlice**: the absolute units of CSS are read to user units, a
percentage, a font-relative unit, and an overflow are not; the alignment and `slice` of a `preserveAspectRatio` are
read, anything else is `xMidYMid meet`.
