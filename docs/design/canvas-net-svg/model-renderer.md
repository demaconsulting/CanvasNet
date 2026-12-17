## ModelRenderer

![ModelRenderer Structure](CanvasNetSvgModelRendererView.svg)

The `ModelRenderer` subsystem draws the typed SVG document model onto a `Surface` with the pixels of `SvgCodec`: the
first part of the port of the renderer from an XML tree to the model (issue #184, step 3). It is internal and used
only by tests in this step; production still loads through `SvgCodec`.

### Overview

`SvgCodec` walks the `XElement` tree of a document and parses every attribute again each time it visits an element.
The port replaces that walk, area by area, with a walk over the typed nodes of the `Model` subsystem that the
`Serialization` subsystem's reader produces, so that SVG built by a producer (a diagram, a chart) can be drawn
without ever becoming XML. The port is incremental and kept honest by two rules: the pixel code is shared, not
copied (the model renderer calls the `SvgCodec` helpers that never needed an XML element, after those helpers were
changed to take plain values), and every document the port claims to handle is rendered through both paths and
compared exactly.

### Units

- **SvgModelRenderer** - the renderer: the root viewport, structure, transforms, shapes, path data, paint, stroke,
  gradients, budgets, deferred faults, and the arrowhead hint; see *SvgModelRenderer Unit Design*
  (`model-renderer/svg-model-renderer.md`).
- **SvgModelFeatures** - the gate: the features of a document the renderer does not draw yet, so a caller knows
  whether a render can match; see *SvgModelFeatures Unit Design* (`model-renderer/svg-model-features.md`).

### Interfaces

The subsystem exposes only `internal` types: `SvgModelRenderer.Render(document, width, height, options, diagnostics)`
returning a new `Surface`, and `SvgModelFeatures.FindPending(document)` returning feature codes. It consumes the
`Model` subsystem (the nodes and the specified styles), the internal helpers of `SvgCodec` (length resolution, the
viewport fit, shape outlines, the stroke outliner, the budgets, the hint collector, `SvgLoadOptions`, and the
`RenderDiagnostics` counters), and the core `Canvas`, `Geometry`, and `Drawing` subsystems.

### Design

**Porting plan.** The port proceeds by feature area. This part ports the root viewport and `viewBox` fit,
`preserveAspectRatio`, `g`, `a`, `switch`, `symbol`, `defs`, and `use`, transforms, `rect`, `circle`, `ellipse`, `line`,
`polyline`, `polygon`, `path`, fill and stroke (solid colors, `fill-rule`, opacities, dashes, caps, joins, miter
limits), linear and radial gradients, the render budgets, and the arrowhead hint. The areas that remain, each reported
by `SvgModelFeatures` until it is ported, are: patterns; clip paths and masks with the effects pipeline
(`ApplyEffectsAndComposite`, group bounds, the filter work budgets); filters (the 17 primitives keep their pixel code
and change only their input extraction); markers; `image` with the image resolver and position bindings; text (the font
cascade, layout, the unsupported-text reports, and the font-relative `ex`/`ch` units); and nested `svg`. When the last
area is ported the element renderer and its CSS partials are deleted and `SvgCodec` becomes a facade over the reader and
this renderer.

**Parity harness.** The tests render a corpus through `SvgCodec` (the XML tree) and through the reader, the model,
and `SvgModelRenderer`, and compare the pixels byte for byte (no tolerance), the hints, and the effects work
counters. A document is compared only when `SvgModelFeatures` reports nothing for it; a document it reports is
counted as not yet ported and its features are listed. The harness asserts that every compared document is
identical (or rejected by both paths) and that a minimum number of documents is compared, so the test cannot pass
empty. The corpus is the fixture files of the test project, the inline round-trip documents, focused documents per
feature area (including malformed and budget-breaking ones), and a generated matrix of shapes against strokes, every
`preserveAspectRatio` against three raster shapes, and transforms. The coverage is printed in the test output and
recorded in the verification document.

**Deliberate differences.** Three differences are by design and are kept out of the comparison or documented:
a deferred fault the reader stored (a malformed geometry attribute) is thrown when the walk reaches the node, even
for an attribute the element renderer would not have read (the radius of an empty `rect`); the model honors the
CSS-wide keyword `initial` and drops an invalid value so that a lower cascade source applies, which the
element renderer does not (both reported by `SvgModelFeatures`; the element renderer takes `inherit` and `unset` as the
model does); and the messages of an `InvalidDataException`
differ where the reader names the fault, while the exception type and the budget messages are the same. The reader
was made to agree with the element renderer where its behavior had differed without a reason: a number beyond
1,000,000 in magnitude in a number list, a points list, path data, or a transform is malformed, a points list has no
length limit of its own, and a style sheet resumes after a rule without its closing brace.
