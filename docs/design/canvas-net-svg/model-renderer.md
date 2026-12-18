## ModelRenderer

![ModelRenderer Structure](CanvasNetSvgModelRendererView.svg)

The `ModelRenderer` subsystem draws the typed SVG document model onto a `Surface`: it is the one SVG renderer of the
library (issue #184). Every load of `SvgCodec` reads the document into the `Model` with the `Serialization` subsystem's
reader and draws it here, so the document readers of the other packages, the image source, the PPTX `svgBlip` rendering,
the Viewer, the tool, and the flattener all render through this subsystem. It is internal; the public face is
`SvgCodec`.

### Overview

The renderer walks the typed nodes of the `Model` subsystem, so that SVG built by a producer (a diagram, a chart) can be
drawn without ever becoming XML; `SvgCodec` is a facade over `SvgReader` and `SvgModelRenderer`. The earlier renderer,
which walked an `XElement` tree and parsed every attribute again each time it visited an element, has been deleted. The
goal of the renderer is to be compliant, not to follow a private dialect: it follows SVG 2 (SVG 1.1 where SVG 2 is
silent), CSS Cascade 4, CSS Values 4, CSS Color 4, CSS Masking 1, Filter Effects 1, the URL Standard, and what Chromium
and Firefox do; the cases where it departs from the earlier renderer are the compliance table of the verification
document. A change of its output is caught by the golden regression tests over a corpus of documents.

### Units

- **SvgModelRenderer** - the renderer: the root viewport, structure, transforms, `display`, shapes, path data, paint
  (colors, `currentColor`, gradients, patterns), stroke, clip paths and masks, markers, images, filters, text and the
  font cascade, position bindings, the reports of what is not drawn, budgets, deferred faults, and the arrowhead hint;
  see *SvgModelRenderer Unit Design* (`model-renderer/svg-model-renderer.md`).

### Interfaces

The subsystem exposes only `internal` types:
`SvgModelRenderer.Render(document, width, height, options, diagnostics, fonts)` returning a new `Surface`,
`SvgModelRenderer.RenderOnto` (the render that `SvgCodec` uses on a surface it allocated first, so that an invalid size
is reported before the document is read), and the size helpers `ResolveViewBoxOrSize` and `RootSizeDependsOnFont` (used
by `GetInfo`). It consumes the `Model` subsystem (the nodes and the specified styles, and `SvgDocument.ParentOf`, which
resolves a property that inherits through the document tree for content reached by a reference), the internal
`SvgRenderSupport` helpers (length resolution, the viewport fit, shape outlines, the stroke outliner, the budgets, the
hint collector, `SvgLoadOptions`, and the `RenderDiagnostics` counters), and the core `Canvas`, `Geometry`, and
`Drawing` subsystems.

### Design

**One path.** `SvgCodec.LoadCore` allocates the surface (an invalid size is the caller's error and is reported first),
reads the stream with `SvgReader.Read`, and calls `SvgModelRenderer.RenderOnto`; `GetInfo` reads the root start tag with
`SvgReader.ReadRoot` (the whole document only for a root size in a font-relative unit, with a start-tag-only fallback
when the body cannot be read) and resolves the size with the renderer's own `ResolveViewBoxOrSize`. There is no other
renderer in the assembly.

**Shared helpers.** The pixel code exists once. The renderer calls the `SvgRenderSupport` helpers, which take plain
values (length resolution, the viewport fit, shape outlines, the stroke outliner, the budgets, the marker placement, the
tile and image sampling, the filter primitives and chain, the text placement and white-space processing, the font
resolution, the unsupported-feature collector, and the position-binding matching and report), which take plain values.

**Computed state.** `ModelState` carries the inherited computed properties down the walk: the paints (with
`currentColor` kept as the keyword and resolved against the `color` of the element that paints), the opacities,
`fill-rule`, `clip-rule`, `color`, the stroke properties, the markers, the image-rendering hint, and the
length-resolution basis. Content that is reached by a reference does not inherit from the referencing element: a marker,
a pattern, a mask, and a clip path start from the initial values and apply the styles of their own ancestors
(`ContentState`), and a gradient stop, a filter primitive, and a marker's `overflow: inherit` find their place with
`SvgDocument.ParentOf`. The stops and the children a gradient or a pattern takes through its `href` are children of the
referenced paint server, the host of the shadow tree (SVG 2, Paint Servers 14.1.1), so they inherit from it and not from
the template they are written in. `display: none` has its normal effect on an instance of a `use` but never reaches it
from an ancestor of the referenced element, and does not apply to a `symbol` (SVG 2, Rendering Model 3.2.4; Structure
5.9).

**Golden regression.** The tests render a corpus through the public `SvgCodec` API (the reader, the model, and
`SvgModelRenderer`) and compare each document with its recorded golden: the SHA-256 of the pixels (byte for byte, no
tolerance), the effects work counters, the hints, the reports of what is not drawn, the position-binding reports and the
requests made to a deterministic image resolver, or the message of a rejection. The corpus is the fixture files of the
test project, the inline round-trip documents, baseline documents for each broad area, focused documents per feature
area and per compliance case (including malformed and budget-breaking ones), and a generated matrix of shapes against
strokes, every `preserveAspectRatio` against three raster shapes, and transforms. The test checks the exact number of
documents and that the golden file records them all, so it cannot pass empty. The goldens are regenerated, after a
reviewed change of output, by running the tests with `CANVASNET_UPDATE_GOLDENS=1`; the verification document describes
the corpus.

**Deliberate decisions.** A deferred fault the reader stored (a malformed geometry attribute of a shape, `d`, `points`,
`transform`, the root `viewBox`) is thrown when the walk reaches the node, even for an attribute that would draw nothing
anyway (the radius of an empty `rect`); an invalid CSS property value is not an error but a dropped declaration. A
nested `svg` is drawn in the viewport it establishes (its `SvgNestedSvg` node carries the position, size, `viewBox`, and
`preserveAspectRatio`; its effects are laid out in the user space of its content, as in Chromium), `visibility` hides a
shape, a text run, and an image without taking them out of the layout or the bounding boxes, and `paint-order` orders
the fill, the stroke, and the markers. The exception type of a rejection is always `InvalidDataException`; the budget
messages are stable and the message of a free-form fault is the reader's.
