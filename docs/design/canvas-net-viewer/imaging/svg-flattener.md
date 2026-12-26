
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
single responsibility is to decide which links to replace, at what size, and how, and to make exactly those changes to
the drawing; the drawing of the pictures is the resolver of the render operation (`SourceLoader.SvgImages` over
`CanvasNetViewer.CreateImageResolver`), the placement sizes are those the SVG renderer computes, the placement of a
vector picture in its box is `SvgPictureSplicer`, and the publishing is `ImageWriter`. It is the library form of the
`flatten` command of the `canvasnet` tool. On request (`FlattenRequest.SelfContained`) it also embeds every local file
the drawing links, so that the copy needs no other file: this is the copy for a drawing that is itself embedded as a
`data:` URI (Pandoc embeds an SVG picture this way), in which a relative link has nothing to be relative to; an SVG file
it links is spliced in as vector graphics too.

**One SVG representation.** The flatten reads the drawing into the typed SVG model (`SvgReader`), finds the `image`
elements in the model, draws the model with the SVG renderer (`SvgModelRenderer`) to learn which links it shows and how
large, edits the model (an `image` becomes a group that holds the model of its picture, or gets a new link, and a
resolved position binding becomes the coordinates of its element), and writes the model once (`SvgWriter`). The pictures
the producers write (MathML, Mermaid, PlantUML, Vega-Lite) are already typed models and are spliced as they are, with no
text written and read again; a linked SVG file is read into a model, flattened as a model, and spliced as a model. No
XML tree (`XElement`, `XDocument`, the DOM) and no text edit is involved, and the viewer assembly refers to no type of
the XML readers, writers, or trees (a test reads its metadata); the XML reader and writer are inside `SvgReader` and
`SvgWriter`. The model holds the resolved, specified values of every element, keeps no style sheet, and drops what it
does not represent, so the copy is the **standard SVG** of what the drawing says, not the bytes of what was written:

- Kept (round trip): shapes, paths, text, `use`, `symbol`, nested `svg`, gradients, patterns, clip paths, masks,
  markers, filters, `title` and `desc`, the `id` and classes, transforms, `xml:space`, conditional-processing
  attributes, and every presentation property the model carries (`visibility` and `paint-order` among them), a group's
  `opacity`, with the style sheet and the `style` attribute resolved
  onto the elements (written as presentation attributes, with no `style` element).
- Dropped, with a warning for each element (`svg-unsupported-element` for a `metadata`, a script, a `foreignObject`, or
  an animation; `svg-unknown-element` and `svg-foreign-namespace` for an element of another namespace such as the
  `sodipodi:namedview` of Inkscape), with its line, and an error under `FlattenRequest.Strict` (`unsupported-feature`,
  before anything is written): the element. Also dropped, with one aggregated warning (`svg-dropped-attributes`) for
  each namespace and for each kind of element, with the count, some names, and the line of the first, and the same error
  under `Strict`: the attributes the model does not use on the elements it keeps (the `inkscape:` and `sodipodi:`
  attributes of an editor, `data-*`, `role`, properties the model does not carry, and the `href` of an `a` element); the
  declarations `xmlns`, the version information of the root (`version`, `baseProfile`), and the attributes of a dropped
  element are not counted. Dropped without a note: comments, the formatting and the order of attributes, and a byte
  order mark kept apart.
- Rewritten: the writer gives every link as `xlink:href`, and the document has the SVG and XLink namespaces only
  (plus the CanvasNet one while a binding remains).

The unit is the static partial class `SvgFlattener` in `SvgFlattener.cs` (the records, the orchestration, and the
reading and writing of the drawing), `SvgFlattener.Links.cs` (the `image` links of the model and the rebasing),
`SvgFlattener.Compose.cs` (the edit of the model), `SvgFlattener.Recorder.cs` (the recording resolver),
`SvgFlattener.Inline.cs` (the embedding of the self-contained copy), and `SvgFlattener.Vector.cs` (the vector
composition of a linked SVG file), with the internal classes `SvgPictureSplicer` (`SvgPictureSplicer.cs`, with
`.Ids.cs`, `.Style.cs`, and `.Safety.cs`) and `VectorSink` (`VectorSink.cs`).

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

**ImageLink** (internal record): the link of one `image` element of the model as the renderer asks the resolver for it
(`SvgHref.Raw`: the value with white space and control characters trimmed) and the line of the element in the drawing
(`SvgImage.SourceLine`, which the reader keeps for the elements a report about a link names; the model has no column).
**Drawing** (private record): the typed model of a drawing and whether its file started with a byte order mark.
**Capture** (internal record): the format, size, PNG size, and data URI of a kept picture, and its `Vector` (a
**VectorPicture**: the typed model of the picture, its size, and the length of its SVG text) when it was kept as vector;
a capture can have both. **EmbeddedLink** (internal record): the data URI, format, media type, and size of an embedded
file.

#### Key Methods

**Execute(info, request)**: refuses a null argument or `Output` and a `MaxOutputBytes` that is not positive as defects
of the caller, a scale out of range with `usage-error` (the validator of `SourceLoader`), an input that is not SVG with
`unsupported-format`, and an unusable output (`ImageWriter.CheckTarget`) before anything is read. It then:

1. reads the file (at most 84,000,000 bytes: four for each of the 5,000,000 characters of the document and one for each
   of the 67,108,864 characters of embedded image data the SVG reader accepts) and checks its encoding as strict UTF-8,
   remembering a byte order mark; invalid UTF-8 or a null character is `corrupt-input`, and a declared encoding other
   than UTF-8 or US-ASCII is `unsupported-feature` unless every byte is ASCII; it then reads the bytes into the typed
   model (`SvgReader`; a drawing that is not well-formed, declares a DTD, or breaks a limit of the reader is
   `corrupt-input` with the line and column), and reports what the model dropped as warnings with their lines
   (`SourceLoader.SvgFlattenNotes`: the findings of the reader and the attributes it did not use,
   `SvgDocument.DroppedAttributes`); under `Strict` that is the error `unsupported-feature` (**DroppedContent**);
2. draws the model once with the SVG renderer (`SvgModelRenderer.RenderOnto`) on a canvas of its natural size times the
   scale (shrunk evenly to at most 2048 by 2048 pixels, the placement sizes enlarged by the same factor), with the
   **Recorder** as the image resolver;
3. applies the strict policy of render (`SvgImages.ThrowForUnresolved`) to the notes of the resolver (**ResolverNotes**:
   all of them, but with `SelfContained` not the unknown-format notes of local WebP links, which the copy embeds);
4. finds the `image` links of the model (**FindImageLinks**), and reports each link to a file only CanvasNet draws that
   the drawing never asked for as the warning `svg-flatten-image-not-drawn` with its line; then does the same for each
   SVG file the drawing showed at any depth (**NotDrawnNested**), see below;
5. with `SelfContained` only, embeds the local files of the drawing (**Inliner**, see *Self-Contained Copies*), adds its
   notes, and under `Strict` applies the strict policy of render to them (`SvgImages.ThrowForUnresolved` with the name
   of the file that holds the link), after the checks of steps 3 and 4 and of the bindings;
6. edits the model (**Compose**, see below) and, when at least one link was replaced or a binding baked, or with
   `SelfContained` when the drawing has at least one local link (**IsLocalLink**), writes the model with `SvgWriter`
   (with the byte order mark of the input), checks it against `MaxOutputBytes` (`size-limit`) and against the budgets of
   the SVG reader (`CheckReadable`: no more than 5,000,000 characters that are not embedded image data and 67,108,864
   characters of embedded image data, counted as the reader counts them, `size-limit`), writes it to a temporary
   file next to the output (created exclusively through FileScope's `Scope.CreateNew`, which also creates the missing
   folders and never follows a link), and publishes it with `ImageWriter.PublishAll`. Otherwise nothing is written.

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

**FindImageLinks(document)**: walks the model in document order and takes, for each `SvgImage` that has a link, the link
and its line. The reader already took the unprefixed `href`, or the `xlink:href` when there is none, as the SVG library
does, from every element named `image` in the SVG namespace (with any prefix), so comments, character data, and an
element the model does not keep (inside a `foreignObject`) are never taken for a link. An `image` in a `defs`, a
`symbol`, a pattern, a marker, a mask, or a nested `svg` is found like any other.

**Compose** edits the model of the drawing; the model is immutable, so the edit rebuilds only the nodes on the way from
the root to a changed element and shares everything else with the model of the drawing (**Composer**, **MapChildren**).
For each `image` in document order it makes one of: the group that holds the model of the picture of a link that was
kept as vector and whose element gives its box as absolute numbers (`SvgPictureSplicer.TryReadBox`; see *Vector
Composition*); else the element with the data URI of a kept picture; else the element with the URI of an embedded file;
else, when the output folder is not the folder of the input, the element with its relative link rebased by
**RebaseLink**; a link that was meant as vector and could not be spliced is the warning `svg-flatten-vector-fallback`
and falls back to the PNG picture, or is left as a link when no PNG picture was drawn (the Recorder draws it when a
splice is predicted to fail, see *Vector Composition*). The size of the copy is counted as it grows (**Charge**): each
new link by the UTF-8 bytes it adds, each splice by the length of the SVG text of the picture, before the picture is
copied, so a picture linked many times reaches the output limit before it can use the memory; the written copy is
checked again exactly. A resolved position binding is baked into its element in the same pass (*Position Bindings*). The
result is a new `SvgDocument` of the new root with the findings of the drawing. **RebaseLink(href, inputFolder,
outputFolder)** leaves a link with a URI scheme, a `#` link, an empty link, and a rooted path alone, and so is a Windows
drive or UNC path (`C:\x.png`, `C:/x.png`, `\\server\share\x.png`, `\x.png`) on every platform, because
`IsWindowsRootedPath` classifies it without the platform's own path rules (on Linux and macOS `Path.IsPathRooted` reads
it as a relative file name) and it is not a portable URL reference (and a path with a null character, or one the file
system cannot resolve, such as one that is too long, since it names no file); otherwise it resolves the path (cut at the
first `?` or `#` and percent-decoded, as the resolver reads it) against the input folder and writes it relative to the
output folder with each segment percent-encoded (a `file:` URI when there is no relative path), followed by the query
and the fragment as written (the writer escapes them).

**IsLocalLink(href)**: a link is local when it is not empty, does not start with `#`, has no URI scheme other than
`file:` (`HasScheme`; a drive letter is not a scheme), and `FolderImageResolver.ToReferencePath` gives it a path (a
`file:` URI with a host, and a link that is only a query or a fragment, have none) that is not a network path (`//` or
`\\`). It is the rule by which the resolver looks for a file, so flatten and render agree; the `DependencyHasher` of the
Pandoc filter applies the same rule.

#### Vector Composition

`SvgFlattener.Vector.cs`, `SvgPictureSplicer.cs` (with its `.Ids.cs`, `.Style.cs`, and `.Safety.cs` parts), and
`VectorSink.cs` keep a picture of a kind that can be written as SVG as vector graphics. Requirement:
`CanvasNetViewer-Imaging-SvgFlattener-VectorComposition`.

**Getting the model.** The Recorder draws the link through the same resolver as for pixels, so the file-access policy,
the fragment rules, the limits, and the notes are the resolver's. It arms a **VectorSink** for that one call; the
built-in `LoaderImageSource` of a kind that `SourceLoader.CanWriteSvg` accepts (not SVG itself), when it is asked for a
link with no position selectors, claims the sink (the first claim wins, so the pictures a diagram shows are drawn as
pixels), produces the picture with `SourceLoader.LoadSvgOutput(info, options, input, context)` using the very options it
would draw the pixels with (the placement size, the fragment's theme or display mode, strict, the file-access policy,
the transparent background, the resolver of the embedding drawing for the pictures of a diagram's nodes), stores the
**typed model** the producer built (`SvgOutputPage.Document`; the producers write their picture to the model, and the
text is only what the output limit is counted in) and returns a surface of one pixel for the contract. The Recorder
takes the picture as a **VectorPicture**; its size is the size its raster picture would have. A kind that gains an SVG
producer is picked up through `CanWriteSvg` with no change here. A link whose bindings ask for positions is also drawn
as pixels, since positions are positions in pixels; so is a link whose splice is predicted to fail (**NeedsPixels**): at
least one element places it where a splice cannot read (`TryReadBox`), or the copy would be deeper or have more elements
than the SVG reader accepts (`SvgLimits.MaxDepth` and `MaxElements`, by `SvgPictureSplicer.Measure` of the picture and
the depth and the number of the elements that use the link). A picture whose model cannot be placed
(`SvgPictureSplicer.Validate`) or refers outside itself (`CheckSelfContained`) falls back to the PNG picture with the
warning `svg-flatten-vector-fallback`.

**Placing it.** **SvgPictureSplicer.TryReadBox(image)** reads the box of an `SvgImage`: `x` and `y` (0 when absent),
`width`, and `height` in absolute lengths (`px`, `pt`, `pc`, `in`, `cm`, `mm`, `Q`; a percentage, a font-relative unit,
an expression, or no size has no placement). **SvgPictureSplicer.Splice(picture, host, box, idPrefix)** builds, from the
model of the picture and the `SvgImage` it replaces, a group (`SvgGroup`): it carries over what is not about the picture
itself (the id, the classes, the transform, `xml:space`, the style of the element without `image-rendering`, which holds
the opacity, `clip-path`, `mask`, and `filter`, the title and description, and the conditional-processing attributes);
it holds a `clipPath` of the visible region (the viewBox as placed, within the viewport of the picture, within the box)
and a group that clips to it and holds the content group, which maps the picture with one transform: the viewBox into
the viewport (`width` and `height`, with the root `preserveAspectRatio`), then the viewport into the box (the
`preserveAspectRatio` of the element, `xMidYMid meet` by default; when the element's value starts with `defer`
(`SvgAspectRatio.Defer`), the `preserveAspectRatio` of the picture's own root applies when the root states one
(`SvgRoot.AspectRatio` is not `null`, so a root that states the default explicitly counts), and the value after the
keyword otherwise). A `transform` on the root of the model of the picture, as the reader binds it, lies between the two
(SVG 2): the content's transform is the viewBox into the viewport, then the root transform, then the placement, and the
picture is then clipped to the box only, so the copy draws the file as the renderer draws it alone. The model of the
picture is not changed (it is immutable); the children of its root are rewritten as they are copied (**IdMapper**):
every `id` is prefixed (`cnv{n}-`, with an `n` for which no id of the drawing starts with the prefix: the **Composer**
collects the ids of the model of the drawing once, which the reader has decoded, so an id written with character
references, `cnv&#49;-x`, counts as `cnv1-x`) and every reference to one is rewritten, all of them typed in the model:
the `fill` and `stroke` paint servers, `clip-path`, `mask`, `filter`, and the markers of a style; the `href` of a `use`,
a `textPath`, a gradient, a pattern, an `image`, and an `feImage` that names an element; and the `#id` of a position
binding; two copies of one picture get two prefixes. The classes are prefixed too. The clip path the splice adds takes
an id the picture does not use (`cnv1-clip`, else `cnv1-clip1`, and so on). The copy must stay a drawing the SVG reader
accepts, so a splice that would make it deeper than `SvgLimits.MaxDepth` or give it more than `SvgLimits.MaxElements` is
refused (`SpliceException`) and falls back like any other. The picture is charged to the pixel budget of the resolver as
its placement size (`LoaderImageSource`), as a raster picture is.

**Nothing outside the document.** A spliced picture refers to nothing outside the drawing that holds it, so a reader of
the copy loads nothing it was not shown. `SvgPictureSplicer.CheckSelfContained` refuses (with a `SpliceException` naming
the reference) a picture with an `image` or an `feImage` whose link is not a fragment (`#id`) or a `data:` URI of a PNG,
JPEG, GIF, or WebP picture (so a file, a network link, and a `data:image/svg+xml` document are refused), and a paint
whose `url()` names another document. What the model does not represent is not in the model of the picture: a
`foreignObject`, a script, a style sheet's `@import`, a `use` of another file, and the `href` of an `a` were dropped
when the picture was read (a `use` link to another file is the finding `svg-unsupported-href`), so a linked SVG file
that has them is spliced without them and the findings are its notes. The Recorder runs `Validate` (a size that can be
placed, and `CheckSelfContained`) on the model of a diagram and `CheckSelfContained` on a flattened linked SVG file, so
a picture that fails is not kept as vector but embedded as a PNG picture with the warning `svg-flatten-vector-fallback`
naming the reference (a linked SVG file that still links something the self-contained flatten could not embed, a missing
file or a cycle, is such a picture).

**Isolation from the drawing's styles.** Nothing of a style sheet of the drawing reaches the picture, structurally: the
model holds the resolved, specified values of each element and no style sheet, and the writer writes them as
presentation attributes, so the copy has no rule that can match an element of a spliced picture (the old text splice
needed a rule-by-rule protection, and a drawing's rule such as `g{opacity:.5}` also matched the group that replaced the
`image`; the copy now has that rule applied to the elements it matched in the drawing only). What still reaches the
picture is inheritance from the groups around the `image` element, so the content group states every inherited property
as the picture would have it as a separate document (**PinnedStyle**: `color`, `fill`, `fill-opacity`, `fill-rule`,
`stroke` and its properties, `clip-rule`, `image-rendering`, the markers, the text properties, and the font properties
as `initial`, except that a relative `font-weight` of the root, which would otherwise be relative to the drawing around
the picture, is the number it has against the initial weight of 400: `bolder` is 700 and `lighter` is 100), the values
of the root of the picture come after them, and `inherit` on a property of the root is the initial value (in a separate
document there is nothing to inherit from). The classes are renamed with the prefix (`cnv1-node`), so a style sheet
another tool adds to the copy later does not match them either. A drawing that embeds the copy in a page with its own
sheet that names SVG elements (`g`, `path`) is the one limit, which no file can prevent.

**Limits.** The SVG text counts against `MaxOutputBytes` when it is kept and again for each splice as the copy grows
(**Compose**), so a picture linked many times is bounded deterministically; the copy is also checked, as it is written,
against the budgets of the SVG reader (`CheckReadable`, with `SvgReadBudget`: 5,000,000 characters that are not embedded
image data, and 67,108,864 characters of embedded image data), as is each SVG file a self-contained copy embeds, so that
every copy that is written can be read back by the library, a big embedded photo included; the image count, depth, and
cycle limits are the resolver's.

**Linked SVG files.** An SVG file that links a file only CanvasNet draws (any depth), or any linked SVG file with
`SelfContained`, is flattened by `Run` at the scale of its placement with `SelfContained` always on (once spliced it has
no folder, so every local link must be embedded; its own SVG files are spliced the same way, recursively), through a
`NestedContext` that bounds the chain by the resolver's depth, a cycle, and its file count. `Run` reads it into the
typed model, so what the model drops (`script`, event handlers, `foreignObject`) is reported as the notes of the file,
each with the file as its origin (`SourceLoader.SvgFlattenNotes` with the severity `warning`); under `Strict` such a
loss fails the flatten (`unsupported-feature` naming the file), as does any other `unsupported-feature` or
`file-access-denied` error of the flatten of the file, instead of becoming a fallback. The result of the flatten of the
file is a model, spliced as it is. The notes the resolver gave while it drew the file are the drawing's; the flatten of
the file adds the findings of the model and the fallbacks. When the file cannot be spliced (a cycle, a limit, a broken
file, or a size that needs a context) today's embedding is kept: the composite is a PNG picture, a plain file a `data:`
URI (which CanvasNet's own renderer does not draw), with the warning `svg-flatten-vector-fallback` unless the embedding
reports the reason itself. Without `SelfContained` a plain SVG file is not replaced.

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
  the drawing itself (**ReadDrawing** on its bytes: strict UTF-8, no null character, the declared encoding; then the
  typed model; then `FindImageLinks`), its own local links are embedded by the same **Embed** at the next depth,
  relative to the file, and set in its model (**ReplaceLinks**, which counts the size as it grows); the model is written
  by the SVG writer, so what the model does not carry is dropped, as for the drawing, and reported as a warning with the
  file as its origin (an error under `Strict`: **Inliner.ModelNotes**), and nothing is rebased (the copy has no folder).
  The copy is embedded as `data:image/svg+xml;base64`. A link in it to a file only CanvasNet draws stays as written (the
  Recorder would have replaced the nested file as one picture had it drawn one) and is reported as
  `svg-flatten-image-not-drawn` when the resolver never asked for it in that file. A file that is not a well-formed
  UTF-8 drawing is `corrupt-input` or `unsupported-feature` naming both files. CanvasNet's own SVG library does not draw
  a `data:image/svg+xml` picture, so only other readers (browsers, WeasyPrint) show an embedded SVG file; render of the
  copy shows its rasters.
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
by the per-edit check of **Compose**, so a file linked many times is counted for each use.

**AddNotesTo** adds the notes of the embedding to the result: a note is left out when the resolver already gave one with
the same code for the same link (the link parsed from `image '...' was not drawn:`) in the same file (it drew a nested
SVG file the copy embeds, and found the same missing photo), and a not-drawn warning when the same warning is already
there. `SourceNotes` holds every note for the strict policy.

#### Position Bindings

The composition (`SvgFlattener.Compose.cs`) bakes the position bindings of the drawing (`cn:x2y2="#image selector"` and
the others). The model keeps them in the side table of the document, by node (`SvgNotes`, reached through friend
access), not on the element. The pictures are
drawn once: the recording resolver also implements `IImagePositionResolver`, so during detection it records, per link,
the union of the selectors the bindings ask for (at most `PositionSelection.MaxSelectors`), and `DrawRecorded` draws a
link with selectors through `ResolveWithPositions` and keeps the positions in its `Capture` (with the selectors and the
truncation flag). When the model has an element with a binding (**HasBindings**), `BindCaptures` draws the model once
more on the detection canvas with `CaptureResolver`: it serves each captured picture as a blank surface of the size of
the capture with the recorded positions (a link whose picture never reports positions, a raster or an SVG file, as a
one-pixel surface without positions; any other link as nothing), so the SVG renderer maps each binding through the
placement of its own `image` element exactly as an SVG reader places the PNG picture. Nothing is drawn or evaluated a
second time.

With the strict option, a binding that was not resolved is `svg-binding-failed` after the check of the links that were
not drawn, before anything is written. **Composer.Bake** finds the element of each resolved binding by the index the
reader recorded (`SvgPositionBinding.ElementIndex`: the 0-based index of the node in the model's document order, the
root being 0, the number the renderer's report names), writes the two numbers into its coordinates (`x1`/`y1` or
`x2`/`y2` of a `line`, `cx`/`cy` of a `circle` or an `ellipse`, `x` and `y` of a `text`, rounded to three decimals as
the binding reports them), and removes the binding from the element's notes (a rewrite that replaces a node carries the
notes of the original to the copy through `SvgNotes.Set`); the writer declares the CanvasNet namespace only while an
element still has a binding. `FlattenResult.ResolvedBindings` and `UnresolvedBindings` count the bindings of the
drawing; each unresolved one keeps its attribute and numbers and is a warning in `Diagnostics`; and `Flattened` is true
when a link was replaced or a binding was baked. A nested SVG file is replaced as one picture with its own bindings
drawn into it (by the loader); one kept as a link is not rewritten. Requirement:
`CanvasNetViewer-Imaging-SvgFlattener-Bindings`.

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
- **DemaConsulting.FileScope** (OTS) - `Scope.CreateNew`, which creates the staged copy; a `PathException` or
  `PathAccessException` of it is reported as `output-write-failed` like an `IOException`. In memory,
  `IResourceResolver`, `ContentLocation` and `Resource` (`TryOpen`, the stream, the identity), through which every file
  is read.
- **CanvasNetSvg** - the public document model (`SvgDocument` and its nodes, `SvgStyle`) and, through friend access,
  the side table (`SvgNotes`), `SvgLimits`, `SvgReader` and `SvgWriter` (the only reading and writing of a drawing),
  and `SvgModelRenderer` with `SvgLoadOptions.ImageResolver` and
  `BindingHandler` (the one renderer, which finds the placements and resolves the bindings).
- **CanvasNet core library** - `FolderImageResolver` (with its internal static `ToReferencePath`, `DescribeFailure`,
  `DescribeDenial`, and `DescribeUnknownFormat`, shared so that the notes of the embedding are those of the resolver),
  `FolderImageResolverOptions` (the default limits), `FileReferenceResolver` (the engine of the embedded files),
  `IImageResolver`, `PngCodec`, `BmpCodec`, `TiffCodec`, `Jpeg2000Codec`, and `Surface`.
- **ViewerException** and **ErrorCodes** - the expected-error contract.

#### Callers

- **FlattenCommand** (of the tool) - for `flatten`.
- **Library users** - make a drawing that embeds models, charts, diagrams, or document pages readable by other SVG
  readers, and, with `SelfContained`, a copy that needs no other file.
- **PandocFilterEngine** (of the tool, through `FlattenCommand`) - the self-contained copy of every SVG picture that
  links a local file.
- **SourceLoader.RenderCompositionFromMemory** (through `CanvasNetViewer.RenderPicture` and `RenderSvg`) - the flatten
  of a drawing in memory.

#### Flatten In Memory

`SvgFlattener.FlattenInMemory(bytes, name, location, resources, rasterScale, strict, maxDecodedPixels, limits, token)`
(`SvgFlattener.Memory.cs`, internal) is the self-contained flatten of a drawing that has no folder. It is not a second
implementation: `Run` takes an optional `MemoryRun` (the resolver, the logical location, the bytes, the token and the
limits of the options) and uses it at the only places the flatten of a file touches the file system, so the output of a
file does not change and the tests of the flatten of a file are the regression check:

- the bytes of the drawing come from the `MemoryRun` and its facts from `ProbeInput` of a resolver-mode `SourceInput`;
- the resolver of the pictures (`SvgImages`) is a resolver-mode `FolderImageResolver`, which names a linked file by its
  logical location, so the recorder passes that location to the flatten of a nested drawing as it passes a full path for
  a file;
- the embedded files are read by a `FileReferenceResolver` in resolver mode (`Resources` and the location as referrer),
  which resolves each link relative to the file that holds it, keys a file by its location and identifies it by the
  identity of the resource (`FileReference.Identity`, the real path of a file), so a cycle is found by identity;
- a nested drawing is read again through the resolver (`ReadLinkedBytes`, bounded to the size of a file of the engine)
  both to be spliced and to find the links it never shows;
- nothing is rebased (`Compose` receives no input path), because the copy has no folder: a link that could not be
  embedded stays as written.

`FlattenInMemory` always asks for a self-contained copy, so every picture is replaced or embedded, encodes the model
with the size and readability checks of a written copy and returns the text with the notes of the flatten.
