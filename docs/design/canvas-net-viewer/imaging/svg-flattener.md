
### SvgFlattener

![Imaging Structure](ImagingView.svg)

#### Purpose

`SvgFlattener` is the flatten operation of the library: it writes a copy of an SVG drawing in which every `image` link
that only CanvasNet can draw (a Mermaid or PlantUML diagram, a MathML equation, an OpenSCAD model, a Vega-Lite chart, a
page of a PDF, PPTX, or VSDX document, with or without a fragment, and a nested SVG file that links one at any depth) is
replaced by the picture, so that any SVG reader (a browser, WeasyPrint) shows the drawing as `canvasnet render` draws
it. A picture of a kind that `SourceLoader.CanWriteSvg` says can be written as SVG (a MathML equation, a Mermaid
diagram, a PlantUML diagram, a Vega-Lite chart, and every kind that gains an SVG producer) is **spliced into the copy as
vector graphics** in place of its `image` element, its text staying text, so a drawing of such pictures is one SVG made
of vector graphics; every other kind is a PNG picture of its placement size, as a `data:image/png;base64,...` URI. Its
single responsibility is to decide which links to replace, at what size, and how, and to change exactly their elements
or attribute values; the drawing of the pictures is the resolver of the render operation (`SourceLoader.SvgImages` over
`CanvasNetViewer.CreateImageResolver`), the placement sizes are those the SVG library computes, the placement of a
vector picture in its box is `SvgPictureSplicer`, and the publishing is `ImageWriter`. It is the library form of the
`flatten` command of the `canvasnet` tool. On request (`FlattenRequest.SelfContained`) it also embeds every local file
the drawing links, so that the copy needs no other file: this is the copy for a drawing that is itself embedded as a
`data:` URI (Pandoc embeds an SVG picture this way), in which a relative link has nothing to be relative to; an SVG file
it links is spliced in as vector graphics too. The unit is the static partial class `SvgFlattener` in `SvgFlattener.cs`
(the records and the orchestration), `SvgFlattener.Links.cs` (the link scanner, the rewrite, and the rebasing),
`SvgFlattener.Recorder.cs` (the recording resolver), `SvgFlattener.Inline.cs` (the embedding of the self-contained
copy), and `SvgFlattener.Vector.cs` (the vector composition), with the internal classes `SvgPictureSplicer`
(`SvgPictureSplicer.cs`) and `VectorSink` (`VectorSink.cs`).

#### Data Model

**FlattenRequest** (record): the required `Output` (positional) and the `init` properties `Scale` (1; 0.001 to 8192),
`Strict` (off), `FileAccess` (the `FileAccessPolicy` of the links of the drawing and the files they read in turn,
passed to `SvgImages` as `SourceOptions.FileAccess`; `FileAccessPolicy.AllowAll` by default, like `canvasnet render`;
`null` refused with `ArgumentNullException`), `NoClobber` (off), and `MaxOutputBytes` (`DefaultMaxOutputBytes`, 64
MiB), and `SelfContained` (off; a copy that also embeds the local files the drawing links). A link the policy denies is
not flattened: it is the warning `image-access-denied`, and with `Strict` the error `file-access-denied`.

**FlattenedImage** (record): `Href` (as the SVG library reads it), `Format` (the format name of the linked file, `svg`
for a nested drawing), `Width` and `Height` of the picture (the PNG picture, or the size the SVG picture was written
at), `Elements` (the `image` elements that use the link), `Bytes` (the size of the PNG, or of the SVG text), and the
`init` property `Mode` (`vector` when every element was replaced by the SVG of the picture, `raster` when every one
holds a PNG picture, `mixed` for both; `raster` by default, so the positional constructor is unchanged).
**RebasedLink** (record): `Href` and `NewHref`. **InlinedImage** (record): `Href`,
`Format` (the format name of the linked file: `png`, `jpeg`, `gif`, `webp`, `bmp`, or `tiff`, `jpeg2000`; an SVG file is
spliced and is in `Replaced`),
`MediaType` (of the `data:` URI: `image/png`, `image/jpeg`, `image/gif`, or `image/webp`), `Elements`,
and `Bytes` (what was
embedded, before base64). **FlattenResult** (record): `Info`, `Output` (`null` when nothing was written), `Bytes`,
`Replaced`, `Rebased`, `Diagnostics`, `Echo`, the `init` property `Inlined` (empty unless `SelfContained`; the drawing's
own links only, in order of first appearance; the positional constructor is unchanged), and the derived `Flattened`
(`Output` is not `null`: the copy was written).

**ImageLink** (internal record): the start and length of the raw attribute value in the text, its quote, the value as
the SVG library reads it (entities decoded, trimmed), the line and column of the attribute, and the `Element`
(**ImageElement**: where the whole `image` element is, from its `<` to the end of its end tag or `/>`, whether it is in
the SVG namespace, and whether its name has a prefix; `null` when it cannot be located). **Capture** (internal
record): the format, size, PNG size, and data URI of a kept picture, and its `Vector` (a **VectorPicture**: the SVG text
and size of the picture) when it was kept as vector; a capture can have both. **EmbeddedLink** (internal record): the
data URI, format, media type, and size of an embedded file.

#### Key Methods

**Execute(info, request)**: refuses a null argument or `Output` and a `MaxOutputBytes` that is not positive as defects
of the caller, a scale out of range with `usage-error` (the validator of `SourceLoader`), an input that is not SVG with
`unsupported-format`, and an unusable output (`ImageWriter.CheckTarget`) before anything is read. It then:

1. reads the file (at most 20,000,000 bytes, four for each of the 5,000,000 characters the SVG library reads) and
   decodes it as strict UTF-8, remembering a byte order mark; invalid UTF-8 or a null character is `corrupt-input`, and
   a declared encoding other than UTF-8 or US-ASCII is `unsupported-feature` unless every byte is ASCII, so that the
   text is exactly what the XML reader sees;
2. draws the drawing once with the SVG library on a canvas of its natural size times the scale (shrunk evenly to at most
   2048 by 2048 pixels, the placement sizes enlarged by the same factor), with the **Recorder** as the image resolver;
3. applies the strict policy of render (`SvgImages.ThrowForUnresolved`) to the notes of the resolver (**ResolverNotes**:
   all of them, but with `SelfContained` not the unknown-format notes of local WebP links, which the copy embeds);
4. finds the link attributes (**FindImageLinks**), and reports each link to a file only CanvasNet draws that the drawing
   never asked for as the warning `svg-flatten-image-not-drawn` with its line and column; then does the same for each
   SVG file the drawing showed at any depth (**NotDrawnNested**), see below;
5. with `SelfContained` only, embeds the local files of the drawing (**Inliner**, see *Self-Contained Copies*), adds its
   notes, and under `Strict` applies the strict policy of render to them (`SvgImages.ThrowForUnresolved` with the name
   of the file that holds the link), after the checks of steps 3 and 4 and of the bindings;
6. rewrites the text (**Rewrite**) and, when at least one link was replaced or a binding baked, or with `SelfContained`
   when the drawing has at least one local link (**IsLocalLink**), encodes it (with the byte order mark of the input),
   checks it against `MaxOutputBytes` (`size-limit`), writes it to a temporary file next to the output, and publishes it
   with `ImageWriter.PublishAll`. Otherwise nothing is written. Without `SelfContained` the steps and the bytes written
   are exactly those of a flatten before the option existed.

**NotDrawnNested(path, requested)**: the links an embedded SVG file shows are asked of the resolver's scopes, not of the
Recorder, so they are read from `FolderImageResolver.Requested`: each entry that was drawn (it has a `Name`) and is an
SVG file by a file link is one shown nested file, whose origin is the entry's origin followed by its name. Each such
origin is checked once: the file (the folder of the drawing joined with its folder-relative name) is read and its links
found as for the drawing (one that cannot be read or parsed is skipped, since the SVG library already drew it), and each
link to a file only CanvasNet draws that no entry of that origin asked for is the warning `svg-flatten-image-not-drawn`
with the folder-relative name, line and column as its location and the origin as its `Origin`, as the resolver's own
notes about links of an embedded file carry it.

**Recorder.Resolve(href, width, height)**: the SVG library calls it for every link it shows (never for a `data:` URI or
a `#` link), with the device size of the placement through the `viewBox` and every transform (the edge lengths of a
rotated placement). It records the link and draws nothing; a link whose kind (`SourceLoader.SvgImages.KindOfName`, the
rule of the render error mapping, which takes the extension of `FolderImageResolver.DecodeReference`: the path the
resolver chooses its source by, the query and the fragment cut off and then percent-decoded, so `flow%2Emmd` is a
Mermaid diagram for both) is a raster or unknown is not drawn at all. The not-drawn checks classify the links the same
way; a nested file is classified by its file name (`KindOfFile`), which is not a link. For a link of a CanvasNet-only
kind, or an SVG file, it keeps the largest placement (the most pixels, the first of equal ones) times the enlargement,
and the order in which the links were first shown. It always returns `null`: the drawing itself is not needed.

**Recorder.DrawRecorded()**: called once the SVG library has drawn the drawing, it draws each recorded link exactly
once, in the order first shown, with the resolver of render at its largest placement, so the image count and the pixel
budget of the resolver are charged once per link (a smaller placement drawn first can never use up what the larger one
needs). A link of a kind that is kept as vector is drawn with the sink armed (see *Vector Composition*); the others are
drawn as pixels. An SVG file is kept only when the pictures the resolver drew for it (`FolderImageResolver.Embedded`,
nested before outer) include one of another format than a raster or SVG at depth 1 or more, or, with `SelfContained`,
always; it is then flattened and kept as vector, or as a PNG picture when that fails. A kept PNG picture is encoded as
PNG, and the sum of the data URIs and of the SVG texts is checked against `MaxOutputBytes` as they are kept.

**FindImageLinks(bytes, text)**: reads the bytes with the hardened XML reader of the SVG library
(`SafeXml.CreateReader`, no DTD, at most 5,000,000 characters) and, for each element whose local name is `image`, takes
the unprefixed `href`, or the `xlink:href` when there is none, as the SVG library does. The reader reports the line and
the column of the attribute name; the value is found from there in the raw text (a table of line starts that counts
`\r\n`, `\r`, and `\n` as one break each, then white space, `=`, white space, and the quote), so a comment, character
data, or the text of another attribute is never taken for a link. A position that does not match the text is a defect
(`InvalidOperationException`).

**Rewrite**: copies the text and replaces, link by link in document order, a link that was kept as vector and whose
element can be read by the whole element (see *Vector Composition*), else the raw value of a kept link by its data URI,
else the raw value of an embedded link by the URI of its file, else, when the output folder is not the folder of the
input, the raw value of a relative link that is left by **RebaseLink**; the edits are applied by **ApplySplices**, which
the copies of embedded SVG files share, and the size of the copy is checked as it grows, in UTF-8 bytes (the byte count
of the new value minus that of the old one, with the strict UTF-8 encoding the copy is written with), so a link with
other than ASCII characters is counted as it will be written. An edit that falls inside a replaced element (the baked
binding of the element itself) is applied to its group instead. **RebaseLink(href, quote, inputFolder, outputFolder)**
leaves a link with a URI scheme, a `#` link, an empty link, and a rooted path alone, and so is a Windows drive or UNC
path (`C:\x.png`, `C:/x.png`, `\\server\share\x.png`, `\x.png`) on every platform, because `IsWindowsRootedPath`
classifies it without the platform's own path rules (on Linux and macOS `Path.IsPathRooted` reads it as a relative file
name) and it is not a portable URL reference (and a path with a null character, or one the file system cannot resolve,
such as one that is too long, since it names no file); otherwise it resolves the path (cut at the first `?` or `#` and
percent-decoded, as the resolver reads it) against the input folder and writes it relative to the output folder with
each segment percent-encoded (a `file:` URI when there is no relative path), followed by the query and the fragment
escaped for the attribute.

**IsLocalLink(href)**: a link is local when it is not empty, does not start with `#`, has no URI scheme other than
`file:` (`HasScheme`; a drive letter is not a scheme), and `FolderImageResolver.ToReferencePath` gives it a path (a
`file:` URI with a host, and a link that is only a query or a fragment, have none) that is not a network path (`//` or
`\\`). It is the rule by which the resolver looks for a file, so flatten and render agree; the `DependencyHasher` of the
Pandoc filter applies the same rule.

#### Vector Composition

`SvgFlattener.Vector.cs`, `SvgPictureSplicer.cs`, and `VectorSink.cs` keep a picture of a kind that can be written as
SVG as vector graphics. Requirement: `CanvasNetViewer-Imaging-SvgFlattener-VectorComposition`.

**Getting the SVG.** The Recorder draws the link through the same resolver as for pixels, so the file-access policy, the
fragment rules, the limits, and the notes are the resolver's. It arms a **VectorSink** for that one call; the built-in
`LoaderImageSource` of a kind that `SourceLoader.CanWriteSvg` accepts (not SVG itself), when it is asked for a link with
no position selectors, claims the sink (the first claim wins, so the pictures a diagram shows are drawn as pixels),
writes the SVG with `SourceLoader.LoadSvgOutput(info, options, input, context)` using the very options it would draw the
pixels with (the placement size, the fragment's theme or display mode, strict, the file-access policy, the transparent
background, the resolver of the embedding drawing for the pictures of a diagram's nodes), stores it in the sink, and
returns a surface of one pixel for the contract. The Recorder takes the picture; the SVG is the size its raster picture
would have. A kind that gains an SVG producer is picked up through `CanWriteSvg` with no change here. A link whose
bindings ask for positions, and a link that at least one element places where a splice cannot read (`UnplaceableLinks`),
is also drawn as pixels, since positions are positions in pixels and such an element keeps the PNG picture; a picture
whose SVG cannot be placed (`SvgPictureSplicer.Validate`) or refers outside itself (`CheckSelfContained`) falls back to
the PNG picture with the warning
`svg-flatten-vector-fallback`.

**Placing it.** `FindImageLinks` locates each `image` element (`ImageElement`). **ReadPlacement** reads its start tag
with a small reader (not the XML reader: it works on the text of the element after the baked bindings were applied to
it): the box from `x`, `y` (0 when absent), `width`, and `height` in absolute lengths (`px`, `pt`, `pc`, `in`, `cm`,
`mm`, `Q`; a percentage, a font-relative unit, or no size has no placement), the `preserveAspectRatio`, and the
attributes to carry over (all but `x`, `y`, `width`, `height`, `preserveAspectRatio`, `image-rendering`, `crossorigin`,
`decoding`, `referrerpolicy`, and the links), as written. **SvgPictureSplicer.Splice(svg, box, aspect, idPrefix, host)**
reads the picture with the hardened XML reader and writes a group with the name and prefix of the element: it carries
the attributes and declares the SVG namespace when the element has a prefix; it holds a `clipPath` of the visible region
(the viewBox as placed, within the viewport of the picture, within the box) and a group that clips to it and, with the
initial values of the inherited paint, stroke, and text properties (so a `fill="none"` around the element does not reach
the picture) and the root's own presentation attributes, maps the picture with `translate` and `scale`: the viewBox into
the viewport (`width` and `height`, with the root `preserveAspectRatio`), then the viewport into the box (the
`preserveAspectRatio` of the element, `xMidYMid meet` by default; when the element's value starts with `defer`, the
`preserveAspectRatio` of the picture's own root applies when it has one, and the value after the keyword when it has
none). A `transform` on the root of the picture lies between the two: the content's transform is the placement, then the
root transform, then the viewBox into the viewport (and the picture is then clipped to the box only); a root transform
that is not a list of numeric transform functions cannot be placed. Every `id` is prefixed (`cnv{n}-`, with an `n` for
which no effective id of the drawing starts with the prefix: `NextIdPrefix` reads the `id` and `xml:id` attributes of
the drawing with the hardened XML reader, once per drawing, so an id written with character references, `cnv&#49;-x`,
counts as `cnv1-x`; a drawing that cannot be read as XML is searched as text) and every reference to one is rewritten:
`url(#id)` in any attribute, `href` and `xlink:href` to `#id`, and the lists of ids of the `aria-*` attributes; two
copies of one picture get two prefixes. A `style` or `script` element is dropped. An `xml:id` is prefixed like an `id`,
`url(` is read in any case, the clip path the splice adds takes an id the picture does not use (`cnv1-clip`, else
`cnv1-clip1`, and so on), a namespace prefix is declared on the group when the content or a carried root attribute uses
it, and the default namespace declaration of the `image` element is not carried to the group (the group declares the SVG
namespace itself when the element is prefixed or not in it). The picture is charged to the pixel budget of the resolver
as its placement size (`LoaderImageSource`), as a raster picture is.

**Nothing outside the document.** A spliced picture refers to nothing outside the drawing that holds it, so a reader
of the copy loads nothing it was not shown. `SvgPictureSplicer.Splice` refuses (with a `SpliceException` naming the
reference) a picture with a `foreignObject`, a link (`href` or `xlink:href`) of any element but `a` that is not a
fragment (`#id`) or a `data:` URI of a PNG, JPEG, GIF, or WebP picture (so an `image`, a `use` of another file, an
`feImage`, and a `data:image/svg+xml` document are refused), and a `url()` in any attribute or `style` that is not a
fragment. A link of an `a` element only navigates and is kept; a `style` element (an `@import` or a font) is dropped.
`SvgPictureSplicer.CheckSelfContained` makes the same check on the whole picture without placing it; the Recorder runs
it on the SVG of a diagram and on a flattened linked SVG file, so a picture that fails it is not kept as vector but
embedded as a PNG picture with the warning `svg-flatten-vector-fallback` naming the reference (a linked SVG file that
still links something the self-contained flatten could not embed, a missing file or a cycle, is such a picture).

**Isolation from the drawing's styles.** Nothing of a style sheet of the drawing reaches the picture. The presentation
properties the SVG library cascades (paint, stroke, font, text anchor, opacity, markers, `clip-path`, `mask`, `filter`,
`overflow`, stops, baseline shift, and the like) are written as inline `style` declarations on the elements of the
picture and on the groups that hold it, which an author style sheet does not override. The group states every inherited
property with its initial value (the font properties as `initial`; and `visibility`, `color`, `paint-order`,
`shape-rendering`, `text-rendering`, `font-stretch`, `font-variant`, `direction`, `writing-mode`, and `white-space`), so
no inheritance from the groups around the `image` leaks in. Each class is renamed with the prefix (`cnv1-node`), so a
class selector cannot match. **SvgPictureSplicer.FindHostProperties(svg)** finds the properties the drawing's `<style>`
elements set (the `font`, `marker`, and `all` shorthands as their longhands), and `Splice` takes them as
`hostProperties` and states each on every element of the picture that does not set it, so no rule of the drawing finds
anything to change: an inherited property as `inherit` (on the elements that paint and on the containers whose children
inherit from them: `svg`, `marker`, `pattern`, `clipPath`, `mask`, and `defs`), and a property that is not inherited as
its initial value on the elements it applies to (`opacity`, `clip-path`, `mask`, `filter`, `mix-blend-mode`,
`isolation`, `display` on the elements that are drawn, `overflow` on the elements that clip, the text baseline
properties and `text-decoration` on text, `stop-color` and `stop-opacity` on stops, `flood-*` on `feFlood` and
`feDropShadow`, and `lighting-color` on the lighting primitives). An attribute of such a property that the SVG library
reads only as an attribute (`flood-color`, `lighting-color`, `visibility`, and the others) is kept and also written as
style. The SVG library accepts the CSS-wide keywords `inherit` and `unset` on the properties it cascades (`SvgCodec`),
so a shape in `defs` that a `use` instantiates inherits from the `use`, as it does in a browser. A rule marked
`!important` in the drawing still wins in a browser (an inline declaration does not beat it); that is the one limit.

**Limits.** The SVG text counts against `MaxOutputBytes` when it is kept and again for each element as the copy grows
(`ApplySplices`), so a picture linked many times is bounded deterministically; the image count, depth, and cycle limits
are the resolver's.

**Linked SVG files.** An SVG file that links a file only CanvasNet draws (any depth), or any linked SVG file with
`SelfContained`, is flattened by `Run` at the scale of its placement with `SelfContained` always on (once spliced it has
no folder, so every local link must be embedded; its own SVG files are spliced the same way, recursively), through a
`NestedContext` that bounds the chain by the resolver's depth, a cycle, and its file count. The result is read into the
typed SVG model and written back (`SvgReader`, `SvgWriter`), which drops what the model does not carry (`script`, event
handlers, `foreignObject`) with each finding reported as an `svg-unsupported-element` or `svg-unknown-element` note
whose origin is the file; under `Strict` such a loss is a reason not to splice. The notes the resolver gave while it
drew the file are the drawing's; the flatten of the file adds the findings of the model and the fallbacks. When the file
cannot be spliced (a cycle, a limit, a broken file, a size that needs a context, or a loss under `Strict`) today's
embedding is kept: the composite is a PNG picture, a plain file a `data:` URI (which CanvasNet's own renderer does not
draw), with the warning `svg-flatten-vector-fallback` unless the embedding reports the reason itself. Without
`SelfContained` a plain SVG file is not replaced.

#### Self-Contained Copies

`SvgFlattener.Inline.cs` holds the **Inliner**, one per flatten. It owns one `FileReferenceResolver` based at the folder
of the drawing, under `FlattenRequest.FileAccess`, limited to 64 + 1 files (the drawing itself takes a slot through
`ResolveTopLevel`, which also gives its real path as the first identity of the cycle chain; when the engine cannot read
the drawing, for example because it is larger than the 16 MiB of a linked file, its full path is the identity). The
limits are the defaults of `FolderImageResolverOptions`: 64 files, depth 4, and 64,000,000 pixels for every picture
the embedding decodes (to check a PNG, JPEG, or GIF file, or to turn a BMP, TIFF, or JPEG 2000 file into PNG). The
budget is the embedding's own, separate from the one the resolver used to draw the drawing, as each render of a drawing
has one budget; a WebP file, which is not decoded, takes nothing from it.

**EmbedTopLevel(links, captures)** walks the links of the drawing once each, in document order, and skips a link the
Recorder captured (a picture wins), a link that is not local, and a link to a file only CanvasNet draws (it was drawn,
or reported by the resolver or as not drawn). **Embed(href, relativeTo, chain, depth, origin, holder)** then follows the
order of the resolver: the kind from the text (`KindOfName`, or WebP by the `.webp` extension of the decoded path; any
other unknown kind is `svg-image-unresolved` with the resolver's "not a format that can be drawn" reason, without
touching the file), the path (`ToReferencePath`),
the depth (a link at depth 4 or more: "files are embedded in each other more than 4 levels deep"), the engine
(`Resolve(path, relativeTo)`, relative to the file that holds the link; a denial is `image-access-denied` with the
resolver's message and detail from `DescribeDenial`, any other refusal `svg-image-unresolved` with `DescribeFailure`,
and a missing file "the file was not found"), and the cycle check on the chain of real-path identities ("the file
embeds itself (a cycle)"). Every note carries the folder-relative names of the embedded files that hold the link as its
`Origin`, as the resolver's notes do. An embedded file is cached by identity (an SVG copy by identity and chain, since
the depth and the cycles depend on the chain), so a file linked many times is read and encoded once.

The embedding depends on the kind:

- **PNG, JPEG, GIF**: the bytes of the file, unchanged, as `data:image/png`, `image/jpeg`, or `image/gif`. The signature
  is checked first (PNG `89 50 4E 47 0D 0A 1A 0A`, JPEG `FF D8 FF`, GIF `GIF87a` or `GIF89a`), so a misnamed file is
  named as such; then the bytes already read are decoded with the codec render uses (`PngCodec`, `JpegCodec`,
  `GifCodec`, through `SourceLoader.DecodeRaster`, the codec choice of a raster load), so a file that is cut off or
  broken after a valid signature fails as it does under render instead of being embedded. The decoded picture is only a
  check and is disposed at once. Its declared size is charged to the same pixel budget as the BMP, TIFF, and JPEG 2000
  files, before the decode, through the shared **TryCharge** (render too charges a linked picture to one budget before
  it decodes it); a file over the budget keeps its link with `svg-image-too-large`. A signature mismatch or a decode
  failure is `corrupt-input` (or the other code render's mapping gives, such as `unsupported-feature` for a JPEG feature
  the codec refuses) naming both files. A JPEG keeps its EXIF orientation and a GIF its animation, which a reader may
  show although render draws the upright first frame.
- **BMP, TIFF, JPEG 2000**: SVG readers seldom draw these formats, so the file is decoded with its codec (the first
  picture, no resampling, no change of orientation) and saved with `PngCodec` as `data:image/png`. The size the header
  declares (`SourceLoader.ReadDeclaredRasterSize`) is charged to the pixel budget before anything is decoded
  (**TryCharge**); a file over the budget, or wider or taller than `Surface.MaxDimension`, is `svg-image-too-large` and
  keeps its link. A decode failure is the error of render naming both files.
- **SVG**: an SVG file that is shown is spliced as vector graphics (see *Vector Composition*) and so is not embedded
  here. The rest of this item is the embedding that remains: the copy of an SVG file the drawing links where it was not
  shown (hidden, an unused definition) or that could not be spliced, and the fallback. The file is read by the rules of
  the drawing itself (`ReadDocument` on its bytes: strict UTF-8, no null character, the declared encoding; then
  `FindImageLinks`), its own local links are embedded by the same **Embed** at the next depth, relative to the file, and
  spliced into its text with **ApplySplices**; every other byte, a byte order mark included, is kept, and nothing is
  rebased (the copy has no folder). The copy is embedded as `data:image/svg+xml;base64`. A link in it to a file only
  CanvasNet draws stays as written (the Recorder would have replaced the nested file as one picture had it drawn one)
  and is reported as `svg-flatten-image-not-drawn` when the resolver never asked for it in that file. A file that is not
  a well-formed UTF-8 drawing is `corrupt-input` or `unsupported-feature` naming both files. CanvasNet's own SVG library
  does not draw a `data:image/svg+xml` picture, so only other readers (browsers, WeasyPrint) show an embedded SVG file;
  render of the copy shows its rasters.
- **WebP**: the bytes of the file, unchanged, as `data:image/webp`, after the signature alone is checked (`RIFF`, four
  bytes of size, `WEBP`; a mismatch is `corrupt-input` naming both files). CanvasNet has no WebP decoder, so a WebP file
  that is broken after its signature is embedded as it is (its readers report it), it takes nothing from the pixel
  budget, and render of the drawing reports the link as `svg-image-unresolved`; but a self-contained copy is made for
  other readers (browsers, WeasyPrint, Pandoc's `data:` URI), which draw WebP, and a WebP link left as written would
  find nothing there - the very bug the copy exists to fix. So the file is embedded, and the resolver's unknown-format
  note of a local WebP link (`IsWebPFormatNote`) is left out of the result and of the strict check (`ResolverNotes`);
  when the file cannot be embedded (missing, denied, over a limit) the embedding gives its own note. Its bytes count
  toward the output limit and the 64 different files like any other.
- **Any other kind** (unknown extensions): not embedded; the link stays with the warning render gives it.

The query and fragment of an embedded link are not kept: the `data:` URI holds the whole file (for a BMP, TIFF, or
JPEG 2000 file its first picture, as render draws it, since the raster sources take no fragment). For an SVG link with a
fragment (`sprite.svg#icon`, `#svgView(...)`), which a browser would honor, the copy embeds the whole file, so the
fragment's view is lost; appending the fragment to the `data:` URI was not done, because the decoded fragment would
have to be escaped again for the attribute and CanvasNet itself does not draw `data:image/svg+xml` to verify it.

**MakeDataUri** computes the length of each URI (`prefix + 4 * ceil(n / 3)`) and adds it to a running total, which
starts at the length of the pictures the Recorder kept, before the string is made, so a hostile drawing cannot exhaust
the memory before `size-limit` is thrown; the copies of SVG files are checked as they grow, and the copy of the drawing
by the per-edit check of **Rewrite**, so a file linked many times is counted for each use.

**AddNotesTo** adds the notes of the embedding to the result: a note is left out when the resolver already gave one with
the same code for the same link (the link parsed from `image '...' was not drawn:`) in the same file (it drew a nested
SVG file the copy embeds, and found the same missing photo), and a not-drawn warning when the same warning is already
there. `SourceNotes` holds every note for the strict policy.

#### Position Bindings

`SvgFlattener.Bindings.cs` bakes the position bindings of the drawing (`cn:x2y2="#image selector"` and the others).
The pictures are drawn once: the recording resolver also implements `IImagePositionResolver`, so during detection it
records, per link, the union of the selectors the bindings ask for (at most `PositionSelection.MaxSelectors`), and
`DrawRecorded` draws a link with selectors through `ResolveWithPositions` and keeps the positions in its `Capture`
(with the selectors and the truncation flag). When the text has an attribute in the CanvasNet namespace
(`FindBindingSites`, one hardened reader pass that records where every attribute of the elements with a binding, and
every `xmlns:p` declaration of the namespace, is in the text), `BindCaptures` draws the drawing once more on the
detection canvas with `CaptureResolver`: it serves each captured picture as a blank surface of the size of the capture
with the recorded positions (a link whose picture never reports positions, a raster or an SVG file, as a one-pixel
surface without positions; any other link as nothing), so the SVG library maps each binding through the placement of
its own `image` element exactly as an SVG reader places the PNG. Nothing is drawn or evaluated a second time.

With the strict option, a binding that was not resolved is `svg-binding-failed` after the check of the links that were
not drawn, before anything is written. `BindingSplices` turns each resolved binding into edits that are merged with the
link edits of `Rewrite` in one ordered pass (with the same size check): the new value of each existing coordinate
attribute, and the removal of the binding attribute from the white space before it to its closing quote, replaced by the
coordinate attributes that were missing (with the quote of the binding). When every attribute in the namespace was
consumed and no element is in it, its declarations are removed too. `FlattenResult.ResolvedBindings` and
`UnresolvedBindings` count the bindings of the drawing; each unresolved one keeps its attribute and numbers and is a
warning in `Diagnostics`; and `Flattened` is true when a link was replaced or a binding was baked. A nested SVG file is
replaced as one picture with its own bindings drawn into it (by the loader); one kept as a link is not rewritten.
Requirement: `CanvasNetViewer-Imaging-SvgFlattener-Bindings`.

#### Error Handling

`ViewerException` with `usage-error`, `unsupported-format`, `corrupt-input`, `unsupported-feature`,
`file-access-denied`, `size-limit`, `same-input-output`, `output-exists`, `output-write-failed`, and the codes of render
for a linked file that is found but broken (`SvgImages.Map`, naming both files; for an embedded file the same mapping
through `SourceLoader.Read`, with the message `'holder' embeds 'href': ...`). `ArgumentNullException` and
`ArgumentOutOfRangeException` for the defects of the caller. A link that cannot be drawn is a note of the resolver
(`svg-image-unresolved`, `image-access-denied`, `svg-image-too-large`, the fragment notes), an error only with `Strict`
(`file-access-denied` for a denied link). Nothing is written on any failure; the staged file is deleted.

#### Dependencies

- **SourceLoader** - `SvgImages` (the resolver of render, its notes, the strict policy, the error mapping, and
  `KindOfName`), `Read` (the mapping of library exceptions), `FindOptionProblem` (the scale), `CanWriteSvg` and
  `LoadSvgOutput` (the SVG of a picture, through `LoaderImageSource` and the `VectorSink`), and `SvgModelNotes`.
- **ImageWriter** - `CheckTarget`, `StagedOutput`, and `PublishAll`.
- **CanvasNetSvg** - `SvgCodec.LoadWithFontFaces` with `SvgLoadOptions.ImageResolver`, and the typed model
  (`SvgReader`, `SvgWriter`) that sanitizes a linked SVG file.
- **CanvasNet core library** - `FolderImageResolver` (with its internal static `ToReferencePath`, `DescribeFailure`,
  `DescribeDenial`, and `DescribeUnknownFormat`, shared so that the notes of the embedding are those of the resolver),
  `FolderImageResolverOptions` (the default limits), `FileReferenceResolver` (the engine of the embedded files),
  `IImageResolver`, `SafeXml`, `PngCodec`, `BmpCodec`, `TiffCodec`, `Jpeg2000Codec`, and `Surface`.
- **ViewerException** and **ErrorCodes** - the expected-error contract.

#### Callers

- **FlattenCommand** (of the tool) - for `flatten`.
- **Library users** - make a drawing that embeds models, charts, diagrams, or document pages readable by other SVG
  readers, and, with `SelfContained`, a copy that needs no other file.
- **PandocFilterEngine** (of the tool, through `FlattenCommand`) - the self-contained copy of every SVG picture that
  links a local file.
