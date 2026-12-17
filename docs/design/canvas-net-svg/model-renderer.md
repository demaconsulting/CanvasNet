## ModelRenderer

![ModelRenderer Structure](CanvasNetSvgModelRendererView.svg)

The `ModelRenderer` subsystem draws the typed SVG document model onto a `Surface`: it is the one SVG renderer of the
library (issue #184). Every load of `SvgCodec` reads the document into the `Model` with the `Serialization` subsystem's
reader and draws it here, so the document readers of the other packages, the image source, the PPTX `svgBlip` rendering,
the Viewer, the tool, and the flattener all render through this subsystem. It is internal; the public face is
`SvgCodec`.

### Overview

The element-tree renderer that `SvgCodec` used to be walked the `XElement` tree of a document and parsed every attribute
again each time it visited an element. The port replaced that walk, area by area, with a walk over the typed nodes of
the `Model` subsystem, so that SVG built by a producer (a diagram, a chart) can be drawn without ever becoming XML, and
the switch made the model the only path: `SvgCodec` is a facade over `SvgReader` and `SvgModelRenderer`. The goal of the
renderer is to be compliant, not to reproduce the dialect of the walker: it follows SVG 2 (SVG 1.1 where SVG 2 is
silent), CSS Cascade 4, CSS Values 4, CSS Color 4, CSS Masking 1, Filter Effects 1, the URL Standard, and what Chromium
and Firefox do, and where the walker differed the renderer was fixed toward the specification; the differences are the
compliance table of the verification document. The walker stays compiled for the parity harness only, so a regression is
seen as a difference, until it is deleted.

### Units

- **SvgModelRenderer** - the renderer: the root viewport, structure, transforms, `display`, shapes, path data, paint
  (colors, `currentColor`, gradients, patterns), stroke, clip paths and masks, markers, images, filters, text and the
  font cascade, position bindings, the reports of what is not drawn, budgets, deferred faults, and the arrowhead hint;
  see *SvgModelRenderer Unit Design* (`model-renderer/svg-model-renderer.md`).
- **SvgModelFeatures** - the list of places where the renderer follows the specifications and the retired walker does
  something else, one code each, so the parity harness knows which documents to compare as a whole; see
  *SvgModelFeatures Unit Design* (`model-renderer/svg-model-features.md`).

### Interfaces

The subsystem exposes only `internal` types:
`SvgModelRenderer.Render(document, width, height, options, diagnostics, fonts)` returning a new `Surface`,
`SvgModelRenderer.RenderOnto` (the render that `SvgCodec` uses on a surface it allocated first, so that an invalid size
is reported before the document is read), the size helpers `ResolveViewBoxOrSize` and `RootSizeDependsOnFont` (used by
`GetInfo`), and `SvgModelFeatures.FindPending(document)` returning feature codes. It consumes the `Model` subsystem (the
nodes and the specified styles, and `SvgDocument.ParentOf`, which resolves a property that inherits through the document
tree for content reached by a reference), the internal helpers of `SvgCodec` (length resolution, the viewport fit, shape
outlines, the stroke outliner, the budgets, the hint collector, `SvgLoadOptions`, and the `RenderDiagnostics` counters),
and the core `Canvas`, `Geometry`, and `Drawing` subsystems.

### Design

**One path.** `SvgCodec.LoadCore` allocates the surface (an invalid size is the caller's error and is reported first),
reads the stream with `SvgReader.Read`, and calls `SvgModelRenderer.RenderOnto`; `GetInfo` reads the root start tag with
`SvgReader.ReadRoot` (the whole document only for a root size in a font-relative unit, with a start-tag-only fallback
when the body cannot be read) and resolves the size with the renderer's own `ResolveViewBoxOrSize`. The walker is
reachable through one `internal` entry point named for its only user, the parity harness; a test walks the IL of the
assembly and fails when anything else calls it.

**Shared helpers.** The pixel code exists once. The renderer calls the `SvgCodec` helpers that never needed an XML
element (length resolution, the viewport fit, shape outlines, the stroke outliner, the budgets, the marker placement,
the tile and image sampling, the filter primitives and chain, the text placement and white-space processing, the font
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

**Parity harness.** The tests render a corpus through the walker (the XML tree) and through the reader, the model, and
`SvgModelRenderer`, and compare the pixels byte for byte (no tolerance), the hints, the effects work counters, the
reports of what is not drawn, the position-binding reports, and the requests made to a deterministic image resolver. A
document with a finding of `SvgModelFeatures` is compared with the elements that own the difference removed (children
first, an element goes when its removal lowers `SvgModelFeatures.CountOccurrences`), through both paths, so that a local
difference never hides a mismatch elsewhere in the document; the harness asserts that every compared document is
identical (or rejected by both paths with the same limit message, a quoted value in the message being ignored) and that
a minimum number of documents is compared, so the test cannot pass empty. The corpus is the fixture files of the test
project, the inline round-trip documents, focused documents per feature area and per compliance case (including
malformed and budget-breaking ones), and a generated matrix of shapes against strokes, every `preserveAspectRatio`
against three raster shapes, and transforms. The coverage is printed in the test output and recorded in the verification
document.

**Deliberate decisions.** A deferred fault the reader stored (a malformed geometry attribute of a shape, `d`, `points`,
`transform`, the root `viewBox`) is thrown when the walk reaches the node, even for an attribute the walker would not
have read (the radius of an empty `rect`); an invalid CSS property value is not an error but a dropped declaration. A
nested `svg` is not drawn (its viewport, modeled as `SvgNestedSvg`, becomes meaningful with the vector composition of a
later step). `display: contents`, `visibility`, and `paint-order` are not read. The messages of an
`InvalidDataException` differ where the reader names the fault, while the exception type and the budget messages are the
same.
