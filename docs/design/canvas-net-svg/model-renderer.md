## ModelRenderer

![ModelRenderer Structure](CanvasNetSvgModelRendererView.svg)

The `ModelRenderer` subsystem draws the typed SVG document model onto a `Surface` with the pixels of `SvgCodec`: the
third and last part of the port of the renderer from an XML tree to the model (issue #184, step 3). It is internal and used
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

- **SvgModelRenderer** - the renderer: the root viewport, structure, transforms, shapes, path data, paint (colors,
  gradients, patterns), stroke, clip paths and masks, markers, images, filters, text and the font cascade, position
  bindings, the reports of what is not drawn, the nested `svg` the element renderer skips, budgets, deferred faults, and
  the arrowhead hint; see *SvgModelRenderer Unit Design*
  (`model-renderer/svg-model-renderer.md`).
- **SvgModelFeatures** - the gate: the features of a document the renderer does not draw yet, so a caller knows
  whether a render can match; see *SvgModelFeatures Unit Design* (`model-renderer/svg-model-features.md`).

### Interfaces

The subsystem exposes only `internal` types: `SvgModelRenderer.Render(document, width, height, options, diagnostics, fonts)`
returning a new `Surface`, and `SvgModelFeatures.FindPending(document)` returning feature codes. It consumes the
`Model` subsystem (the nodes and the specified styles), the internal helpers of `SvgCodec` (length resolution, the
viewport fit, shape outlines, the stroke outliner, the budgets, the hint collector, `SvgLoadOptions`, and the
`RenderDiagnostics` counters), and the core `Canvas`, `Geometry`, and `Drawing` subsystems.

### Design

**Porting plan.** The port proceeds by feature area. The first part ported the root viewport and `viewBox` fit,
`preserveAspectRatio`, `g`, `a`, `switch`, `symbol`, `defs`, and `use`, transforms, `rect`, `circle`, `ellipse`, `line`,
`polyline`, `polygon`, `path`, fill and stroke (solid colors, `fill-rule`, opacities, dashes, caps, joins, miter
limits), linear and radial gradients, the render budgets, and the arrowhead hint. This part ports `pattern` paints
(units, transform, `viewBox`, content through an `href` chain), `clip-path` and `mask` with the effects pipeline on
shapes, groups, `switch`, `symbol`, and `use` (the offscreen buffer, the bounds pre-pass, the cumulative effects and
pre-pass budgets), `marker-start`, `marker-mid`, and `marker-end` (`orient` including `auto-start-reverse`,
`markerUnits`, `viewBox`, `overflow` clipping), and `image` (base64 raster data URIs and the host's resolver). A
nested `svg` is not drawn by `SvgCodec`, so parity means skipping it (its viewport, modeled as `SvgNestedSvg`, becomes
meaningful with the vector composition of step 5). The last part ports the remaining areas: the font cascade and the
font-relative lengths (`em`, `ex`, `ch`, `rem`, `lh`, `rlh`), text (`text`, `tspan`, and an `a` inside text; position
lists, anchors, baseline shift, spacing, white space, font choice, and the unsupported-text reports, with `textPath`
still reported as not drawn, issue #267), filters (all 17 primitives, the filter region and units, the primitive
units and subregions, named results, and the surfaces and work they charge), and position bindings (a binding
rewrites the element it positions before the document is painted). No area is reported as not yet ported any more.
What remains before production can load through the reader and this renderer is the switch itself: delete the
element renderer and its CSS partials and make `SvgCodec` a facade over the reader and this renderer, with the
deliberate differences below accepted or removed.

**Shared helpers.** The pixel code exists once. For the last part the filter primitives, the filter chain, the text
placement and anchoring, the white-space processing, the font resolution, the unsupported-feature collector, and the
position-binding matching and report were changed the same way; for the second part the `SvgCodec` helpers of the effects pipeline (region
conversion, the clip and mask buffers, the work formula, the composite), patterns (tile size, content transform, tile
sampling), markers (vertices, angles, the placement transform, the viewport clip plan), and images (data URI
parsing, decoding, the device size, the resolver call, the resampling) were changed to take plain values; the
element-based entry points call them, and `SvgLegacyGoldenTests` pins the unchanged output of `SvgCodec` with hashes
recorded from `origin/main` (and, for filters and text, from the code before they were refactored) for documents that
use each area, with the reports of what is not drawn in the hash.

**Parity harness.** The tests render a corpus through `SvgCodec` (the XML tree) and through the reader, the model, and
`SvgModelRenderer`, and compare the pixels byte for byte (no tolerance), the hints, the effects work counters, the
reports of what is not drawn, the position-binding reports, and the requests made to a deterministic image resolver. A
document is compared only when `SvgModelFeatures` reports nothing for it; a document it reports for a feature that is
not drawn is counted as not yet ported, and one it reports only for a difference of meaning the model keeps on purpose
is counted apart as by design, but only as a whole when the difference cannot be localized: the harness removes the
elements that own the difference (children first, an element goes when its removal lowers
`SvgModelFeatures.CountOccurrences`) from the document text, and renders and compares the remainder exactly through both
paths, so that a local difference never hides a mismatch elsewhere in the document. The harness asserts that every
compared document is identical (or rejected by both paths with the same limit message, a quoted value in the message
being ignored), that a minimum number of documents is compared, and that no document is not yet ported, so the test
cannot pass empty or slip back. The corpus is the fixture files of the test project, the inline round-trip documents,
focused documents per feature area (including malformed and budget-breaking ones: over 190 documents for patterns, clip
paths, masks, markers, images, nested `svg`, and group effects, and over 230 for text, fonts, filters, and position
bindings), and a generated matrix of shapes against strokes, every `preserveAspectRatio` against three raster shapes,
and transforms. The coverage is printed in the test output and recorded in the verification document.

**Deliberate differences.** Differences by design are kept out of the comparison or documented: a deferred fault the
reader stored (a malformed geometry attribute) is thrown when the walk reaches the node, even for an attribute the
element renderer would not have read (the radius of an empty `rect`; a `line` child of a clip path is handled the other
way and its geometry is never read, as there); the model honors the CSS-wide keyword `initial` and drops an invalid
value so that a lower cascade source applies, which the element renderer does not (both reported by `SvgModelFeatures`,
as is a document with `inherit` or `unset`, which the element renderer takes as the model does, and an inherited marker
reference, an inherited marker `overflow`, which would need the parent the model does not keep, and a pattern template
chain it cannot follow as the element renderer does); a filter whose child elements the reader dropped, a flood or lighting color set by a style sheet or a `style` attribute (the element renderer reads the attribute alone), a `line-height` attribute (the element renderer reads that property from style sheets alone), and a fractional `font-weight` (the element renderer drops it) are reported as differences of meaning (`differing-semantics`); a marker `orient` written with an angle unit (`deg`, `grad`,
`rad`, or `turn`) is an angle in the model and `0` in the element renderer, so the reader flags the unit and the model
renderer follows the element renderer; an `image` reference is kept as written (`SvgHref.Source`) because the element
renderer classifies the trimmed text but decodes the raw attribute, so white space in front of a data URI defeats it in
both paths; a keyword the reader matches without regard to case or white space (`clip-rule`, `fill-rule`,
`stroke-linecap`, and the like), which the element renderer matches exactly, is reported with the invalid values; and
the messages of an `InvalidDataException` differ where the reader names the fault, while the exception type and the
budget messages are the same. The reader was made to agree with the element renderer where its behavior had differed
without a reason: a number beyond 1,000,000 in magnitude in a number list, a points list, path data, or a transform is
malformed, a points list has no length limit of its own, and a style sheet resumes after a rule without its closing
brace. The model also gained what the renderer needs to agree: a marker's `preserveAspectRatio` is `null` when omitted
(the element renderer fits an omitted one by a plain scale), and the reader records the length of the `points` and `d`
text (outside equality) that the bounds pre-pass charges.
