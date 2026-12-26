# System Design

This document provides the system-level design for CanvasNetSvg.

![CanvasNetSvg Structure](CanvasNetSvgView.svg)

## Architecture

CanvasNetSvg is a .NET library providing a public SVG document model (build, load, save, and render) and SVG
rasterization,
distributed as its own NuGet package (`DemaConsulting.CanvasNet.Svg`, namespace
`DemaConsulting.CanvasNet.Svg`), independent of, but depending on, the core `CanvasNet` system
(its own separate package, `DemaConsulting.CanvasNet`) — see the Dependencies section below. The
system consists of the following items:

- **SvgCodec** (namespace `DemaConsulting.CanvasNet.Svg`, folder
  `src/DemaConsulting.CanvasNet.Svg/`, the `SvgCodec*.cs` and support files directly in the folder): a hand-rolled,
  rasterizing codec for a common real-world subset of SVG documents, drawing them
  directly into a `DemaConsulting.CanvasNet.Canvas.Surface` pixel buffer. Unlike the `CanvasNet`
  system's own raster codecs (`BmpCodec`, `PngCodec`, `TiffCodec`, `JpegCodec`), `SvgCodec` has no
  `Save` method: an SVG document is XML markup, not pixel data, so there is no meaningful inverse
  operation that would turn an arbitrary `Surface` back into equivalent vector markup. To write SVG, use the document
  model of the `Model` subsystem. See
  *SvgCodec Unit Design* (`canvas-net-svg/svg-codec.md`).
- **Model** (subsystem, namespace `DemaConsulting.CanvasNet.Svg.Model`, folder
  `src/DemaConsulting.CanvasNet.Svg/Model/`): the typed, immutable, value-comparable, spec-shaped object model of an
  SVG document (nodes, cascade-resolved styles, filter primitives, path data, and the document with its id and parent
  indexes) and the helpers that build it. Public API: callers and the four diagram producers build, load, save, and
  render documents with it. See *Model Subsystem Design* (`canvas-net-svg/model.md`).
- **Serialization** (subsystem, namespace `DemaConsulting.CanvasNet.Svg.Serialization`, folder
  `src/DemaConsulting.CanvasNet.Svg/Serialization/`): the reader that loads an SVG document into the model (hardened
  XML read, CSS cascade, load budgets) and the writer that emits the model as standard SVG text. Internal. See
  *Serialization Subsystem Design* (`canvas-net-svg/serialization.md`).
- **ModelRenderer** (subsystem, namespace `DemaConsulting.CanvasNet.Svg.ModelRenderer`, folder
  `src/DemaConsulting.CanvasNet.Svg/ModelRenderer/`): the one renderer of the library (the `SvgModelRenderer` unit).
  Internal. See *ModelRenderer Subsystem Design* (`canvas-net-svg/model-renderer.md`).

`SvgCodec` is the one-call public facade over the reader and the renderer, and the `Model` is the public document API
(`SvgDocument.Render` draws through the same path). Every load (`Load`, `LoadWithFontFaces`) reads the document with
the `Serialization` reader into the `Model` and draws it with the `ModelRenderer`, and `GetInfo` reads the root start
tag through the same reader (and the body only when a font-relative root size needs a style sheet); `SvgImageSource`,
the PPTX `svgBlip` rendering, the Viewer, the tool, and the flattener reach the renderer through these entry points, so
there is one render path and a compliance fix applies to all of them. The renderer follows SVG 2 (SVG 1.1 where SVG 2 is
silent), CSS Cascade 4, CSS Values 4, CSS Color 4, CSS Masking 1, Filter Effects 1, the URL Standard, and mainstream
browser behavior, not a private dialect; the cases where it departs from the earlier XML-tree renderer are the
compliance table of the verification document. The helpers that take plain values (length resolution, the viewport fit,
the shape outlines, the stroke outliner, the budgets, the marker, pattern, image, text, and filter code) are the
internal `SvgRenderSupport` class of the `SvgCodec` unit, in the `ModelRenderer` folder. The earlier renderer, which
walked an `XElement` tree, has been deleted: there is one renderer and no second path to keep compliant.

`CanvasNetSvg` is modeled as its own top-level software system (rather than as a further unit of the `CanvasNet`
system's `Codecs` subsystem, as it was in an earlier revision of this design) because it is distributed as its own
independently-versioned NuGet package — per `software-items.md`'s rule that a software package contains exactly one
software system, a system whose entire content ships in a distinct package must itself be modeled as a distinct system,
not folded into the package it depends on. The `Model`, `Serialization`, and `ModelRenderer` subsystems are interposed
because they are cohesive groups of units with their own boundaries and their own dependency direction (`Serialization`
and `ModelRenderer` depend on `Model`, never the reverse; `ModelRenderer` also uses the internal helpers of `SvgCodec`),
and `SvgCodec` stays a direct unit of the system so that its documents do not move.

## External Interfaces

The system exposes the following public API to external consumers: the static `SvgCodec` class and the document model
of the `Model` namespace (`SvgDocument` and the records it holds, listed last below). The `SvgCodec` members are:

- **SvgCodec.Load(Stream stream, int width, int height, fonts)** /
  **SvgCodec.Load(string path, int width, int height, fonts)**: Loads a `Surface` by rasterizing
  a supported SVG document from a stream or file path into a caller-requested `width`x`height`
  raster, with an optional single-font-per-family `fonts` dictionary. Throws
  `ArgumentNullException` for a null `stream`/`path`, `ArgumentException` for an empty/whitespace
  `path`, `InvalidDataException` for malformed or unsupported SVG data, and
  `ArgumentOutOfRangeException` (propagated, unwrapped, from `Surface`'s own constructor) for a
  non-positive `width`/`height` or a `width`/`height` exceeding `Surface.MaxDimension` (8192).
- **SvgCodec.LoadWithFontFaces(Stream stream, int width, int height, fontFaces)** /
  **SvgCodec.LoadWithFontFaces(string path, int width, int height, fontFaces)**: The richer
  loading entry point, accepting more than one registered `SvgFontFace` (weight/style variant)
  per font-family, matching each text element's own cascaded font-weight/font-style to the
  closest registered face. Same exception contract as `Load` above. A text whose family has no
  registered face is drawn with the default font, whose face is chosen by the cascaded
  `font-weight` itself (the nearest weight by the CSS Fonts 4 rule), so `font-weight: 300` and `800`
  draw the Light and ExtraBold faces of a family that has them (Montserrat is bundled).
- **SvgCodec.Load(..., fonts, SvgLoadOptions options)** /
  **SvgCodec.LoadWithFontFaces(..., fontFaces, SvgLoadOptions options)**: Additive overloads
  (stream and path forms) taking a required `SvgLoadOptions`, whose `UseSystemFonts` property
  (default `true`) controls whether text not satisfied by a caller-registered font may use fonts
  installed on the host. Setting it to `false` makes text output reproducible across hosts. Same
  exception contract as above, plus `ArgumentNullException` for a null `options`.
- **SvgLoadOptions.ImageResolver** (`IImageResolver?` of the core `ImageSources` subsystem, default `null`): An
  opt-in resolver, set through the options overloads above, that loads the picture an `image` element's
  external `href` names - a model, a chart, another SVG, a raster - and returns it as a `Surface`
  (which the codec draws through the same placement and effects pipeline as a `data:` raster and
  then disposes) or `null` (a no-op). `Resolve(href, pixelWidth, pixelHeight)` receives the raw `href` and
  the placement size in device pixels: the placement's own width and height scaled by the largest stretch of the
  transform, so the request keeps the placement's aspect under a skew or a non-uniform scale. Default `null` is
  exactly the previous
  behavior: only `data:` URIs are drawn and the library performs no file or network I/O; with a
  resolver, the only I/O is whatever the resolver does (`FolderImageResolver` of the core package reads under
  its `FileAccessPolicy`: `AllowAll` by default, confinement opt-in with `UnderRoots`/`NoSymlinks`). The codec never
  caches a picture: the resolver is asked again for every element and every
  load. A resolver exception propagates unchanged; its calls are bounded by the shared work budget.
- **Position bindings** (`SvgLoadOptions.BindingHandler`, `Action<SvgPositionBinding>?`, default `null`): attributes
  in the namespace `https://demaconsulting.com/canvasnet` (`cn:x1y1`, `cn:x2y2` on a line, `cn:center` on a circle
  or an ellipse, `cn:xy` on a text) whose value `#imageId selector` binds a coordinate pair to a feature of the
  picture an `image` of the same document draws. When the resolver is an `IImagePositionResolver`, the codec loads
  each bound image once before painting, writes the mapped numbers into the element, and paints the same surface; a
  binding it cannot resolve keeps the written numbers and is reported with a stable `svg-binding-*` code. The handler
  receives every binding in document order (see *SvgCodec Design*, *Position Bindings*).
- **Authoring hints** (`SvgLoadOptions.HintHandler`, `Action<SvgHint>?`, default `null`): after painting, the codec
  reports constructs that draw but are likely mistakes, at most once per code per document with a count. The one code
  is `svg-arrowhead-shape` (`SvgHint.ArrowheadShapeCode`), a filled triangle drawn by hand on an unmarked connector
  end instead of a `marker`. Hints never change the pixels or fail the render, and no analysis runs without a handler
  (see *SvgCodec Design*, *Authoring Hints*).
- **Unsupported-feature reports** (`SvgLoadOptions.UnsupportedFeatureHandler`, `Action<SvgUnsupportedFeature>?`, default
  `null`): after painting, the codec reports text it does not draw (`svg-text-not-drawn`, for example `textPath` or the
  HTML of a `foreignObject`) and text drawn without a feature it uses (`svg-text-unsupported`, for example `rotate` or
  a character no font covers), at most once per code per document with the number of elements. Reports never change
  the pixels or fail the render, and no checks run without a handler (see *SvgCodec Design*, *Unsupported-Feature
  Reports*).
- **Text layout**: `tspan` and `a` inside a `text` are drawn as runs in their own cascaded style, placed by the
  `x`/`y`/`dx`/`dy` lists and `baseline-shift`, with each text chunk anchored by its `text-anchor` and white space
  collapsed as browsers do; `a` is drawn like a group and `switch` draws its first child that does not need
  `foreignObject` (see *SvgCodec Design*, *Text Layout*).
- **Closed-path markers**: a closepath is a real segment, as in SVG 2, so the `marker-end` of a closed path or a
  `polygon` is drawn at its first point, oriented by bisecting the closing and the first segment.
- **SvgImageSource** (`IImageSource`, claims `.svg`): The Svg package's image source, so that an SVG file can
  be embedded in another document through the shared `FolderImageResolver`: it draws the file at the size of its
  placement over a transparent background and resolves the file's own `image` elements through the resolver
  scoped to the request; the features the codec reports are `Unsupported` notes of the result, or
  `UnsupportedImageFeatureException` when the request asks to throw (see *SvgCodec Design*, *Image Source*).
- **Text font resolution**: A `text` element is rendered even when the caller registers no font:
  caller-registered fonts first, then (per family in the `font-family` list) generic keywords
  mapped to the Liberation fonts of the standard `DemaConsulting.Fonts` chain and installed fonts matched by exact
  family name, then Liberation Sans - see *SvgCodec Unit Design*.
- **Length units and font-size**: Every SVG length accepts CSS units (`px`, `pt`, `pc`, `in`, `cm`,
  `mm`, `Q`, `em`, `ex`, `ch`, `rem`, `lh`, `rlh`, `vw`, `vh`, `vmin`, `vmax`), percentages and
  `calc()`/`min()`/`max()`/`clamp()`, converted to user units at 1in = 96px; `font-size` is read from
  an attribute, a style, a stylesheet rule or the `font` shorthand, with keywords and CSS-wide
  keywords; a malformed length follows a documented three-class policy (strict for geometry, tolerant
  for root size and paint servers, ignored for font properties) - see *SvgCodec Unit Design*, *Length
  Units and font-size*.
- **SvgCodec.GetInfo(Stream stream)** / **SvgCodec.GetInfo(string path)**: Reports an SVG
  document's resolved intrinsic width, height, channel count (always 4), and alpha presence
  (always true) via the shared `Codecs.ImageInfo` record struct, given a stream or a file path,
  without rasterizing the document, falling back from `viewBox` to `width`/`height` to a
  300x150 CSS default. Throws `ArgumentNullException` for a null `stream`/`path`,
  `ArgumentException` for an empty/whitespace `path`, and `InvalidDataException` for malformed
  SVG data.

Each interface, with its direction and format, and its constraints:

- **`SvgCodec.Load(...)`** (Inbound/Outbound; Method call / `Surface` return): Valid SVG stream or path;
  `0 < width, height <= 8192`.
- **`SvgCodec.LoadWithFontFaces(...)`** (Inbound/Outbound; Method call / `Surface` return): Valid SVG stream or path;
  `0 < width, height <= 8192`.
- **`SvgCodec.GetInfo(...)`** (Inbound/Outbound; Method call / `ImageInfo` return): Valid SVG stream or path.

- **`SvgDocument`** (`Model` namespace; Inbound/Outbound; Method call): `Parse`, `Load` (hardened, budgeted read; the
  budgets are fixed), `ToSvgString`, `Save`, `Render`, `RenderOnto`, and `Descendants`; built with `SvgFactory` and
  `SvgPathBuilder`. Rendering applies the options and limits of `SvgCodec`, which loads through the same path.

See *SvgCodec Unit Design* (`canvas-net-svg/svg-codec.md`) for the complete in-scope SVG feature
subset (shapes, path data, transforms, gradients, patterns, filters, clip-path/mask, markers,
image, text, and CSS styling) and every method's full parameter and exception detail.

The `Model` subsystem is public API (see its design); the plumbing of `Model` (the list, keyword, and side-table types),
the `Serialization` subsystem (reader, binder, emitter, limits), and the `ModelRenderer` subsystem are `internal`,
except `SvgWriterOptions`. They are visible to the test assembly and, for the rewriting the viewer does on a loaded
document (flatten, splice, montage), to the `DemaConsulting.CanvasNet.Viewer` package and its test assembly. The
producers (`MathMl`, `PlantUml`, `Mermaid`, and `VegaLite`) and their tests use the public API only.

## Dependencies

`CanvasNetSvg` depends on the separate `CanvasNet` system (its own package,
`DemaConsulting.CanvasNet`, referenced via a project reference from
`src/DemaConsulting.CanvasNet.Svg/DemaConsulting.CanvasNet.Svg.csproj`), specifically:

- The `Canvas` subsystem's `Surface` unit — constructing the destination raster and compositing
  filled/stroked pixels into it
- The `Geometry` subsystem's `Path`/`PathBuilder` (assembling transformed shape/glyph outlines)
  and `SvgArcConverter` (converting elliptical arc path commands to Bezier curves)
- The `Drawing` subsystem's `PathFiller`/`PathStroker` (rasterizing the already-transformed,
  pixel-space paths `SvgCodec` builds) and `Gradient`/`LinearGradient`/`RadialGradient`/
  `GradientStop`/`GradientSpread` (representing resolved gradient paint)
- The `Fonts` subsystem's `TrueTypeFont` (glyph outline/metrics/kerning lookup for text
  rendering) and its internal `FontChain` (the standard `DemaConsulting.Fonts` fallback chain, a resolver over it,
  the parsed fonts of the resolved faces, and the missing-glyph check), used with the `FontResolver`,
  `FontResolverOptions` and `GenericFontFamilies` of the `DemaConsulting.Fonts` package to resolve a `text`
  element's font when the caller registers none
- The `Codecs` subsystem's shared `ImageInfo` record struct (the return type of `GetInfo`) — see
  *Codecs Subsystem Design* (`docs/design/canvas-net/codecs.md`)
- The `Packaging` subsystem's `SafeXml` (the hardened, bounded XML reader behind both document
  parses of `SvgCodec` and the reader of `Serialization`) — see *Packaging Subsystem Design*
  (`docs/design/canvas-net/packaging.md`)
- The `Geometry` subsystem's `Path` (the geometry of a `path` element in the model) and the `Canvas` subsystem's
  `Rgba32` and `CssColor` (the colors of the model), for the `Model` and `Serialization` subsystems

**`CanvasNetSvg` must never reference `DemaConsulting.CanvasNet.Pptx`, `DemaConsulting.CanvasNet.Pdf`,
`DemaConsulting.CanvasNet.Charts`, or a future `DemaConsulting.CanvasNet.Vsdx`.** This is a hard
architectural constraint, not a phase-specific limitation: `CanvasNetSvg` is designed to be a
reusable SVG rasterization library any consumer of the core `CanvasNet` system can use directly,
independent of any specific document format. `CanvasNetPptx` depends on `CanvasNetSvg` as of its
own "Phase 2 Follow-Up: SVG-Only Picture Blip Rendering" (the opposite direction), the same way it
already depends on `CanvasNetCharts` and the core `CanvasNet` system — never the other way around;
see `docs/design/canvas-net-pptx.md`'s own Dependencies section for that integration's details.

This is an ordinary, same-repository, system-to-system dependency: both `CanvasNet` and `CanvasNetSvg` are produced by
this repository, so it is neither an OTS Software Item (not a third-party/external-program dependency) nor a Shared
Package (that category is scoped to a package produced by a *different* repository within the same program). Beyond
`CanvasNet`, `SvgCodec` uses only the .NET base class library's `System.Numerics` (`Matrix3x2`/`Vector2`) namespace,
and the `Serialization` subsystem uses
`System.Xml` (`XmlReader`/`XmlWriter`) and `System.Numerics`, available on every one of CanvasNetSvg's target frameworks
with no new runtime NuGet dependency. `CanvasNetSvg` has no runtime OTS dependency; the OTS tools that build and verify
the repository are parts of the Toolchain — see *OTS Integration Design* (`docs/design/ots.md`).

**Image sources.** The package takes the core `ImageSources` subsystem's `IImageResolver` in
`SvgLoadOptions.ImageResolver` and ships `SvgImageSource`, an `IImageSource` for `.svg` files (see *ImageSources
Subsystem Design*, `canvas-net/image-sources.md`). It uses only the public contract types of the core package, so the
package still references no other format package: a nested SVG file recurses through the resolver of the request, which
the core `FolderImageResolver` bounds, and models, charts, documents, and rasters are drawn by the sources of their own
packages. The separate `CanvasNetViewer` system references this package one-way, and nothing in this package refers to
it.

## Risk Control Measures

`SvgCodec`'s `Load`/`LoadWithFontFaces` operations parse externally-supplied, potentially
untrusted SVG documents (XML markup that may embed references, gradients, filters, and
base64-encoded raster images). Risk control for this untrusted-input parsing is segregated
entirely within the single `SvgCodec` unit and falls into two distinct categories, each with its
own consistently-applied behavior:

- **Tolerantly skipped, no-effect constructs** — a document containing one of these continues to
  render the rest of its content rather than failing outright: a dangling `url(#id)` reference
  (gradient, pattern, filter, clip-path, or mask) that resolves to no element (a `fill` or `stroke`
  paints the fallback color written after the reference, if any), a well-formed but
  out-of-scope/unrecognized element, an external (non-`data:`) `image` `href`
  when the caller supplied no `ImageResolver` (the library itself never performs file or network
  I/O: the resolver is an explicit, opt-in `IImageResolver` whose calls are charged against the shared
  work budget before they are made), and a nested `data:image/svg+xml` document.
- **Rejected reference cycles** — an unbounded self- or mutually-referencing chain (a `use`
  element referencing itself directly or indirectly, a `marker` referencing a marker that
  eventually references it again, a `mask`/`pattern` whose own content resolves back to itself)
  is explicitly detected and rejected with a thrown `InvalidDataException`, rather than being
  tolerated or silently skipped: recursing into a genuine cycle would otherwise never terminate.

Beyond these two categories, explicit DTD/external-entity hardening (rejecting any document containing a DOCTYPE
declaration) and bounded element-nesting depth, total-element, geometry-work, and attribute-length budgets likewise
reject the offending document with a thrown `InvalidDataException` once exceeded, rather than tolerating it — see
*SvgCodec Unit Design* (`canvas-net-svg/svg-codec.md`) for the budgets and fallback behaviors (the load budgets are
those of the reader, the render budgets those of the renderer). The `Serialization` subsystem's reader applies the
hardening and the document-wide load budgets (elements, depth, attribute and text size, style rules, selector-matching
work, and geometry work) that fail the load with a named limit error; it builds no `XElement` tree, never resolves an
external resource, and performs no I/O beyond the stream it is given — see *Serialization Subsystem Design*
(`canvas-net-svg/serialization.md`). No other segregation is required at the system level: the untrusted-input parsing
is contained in `SvgCodec` and in the `SvgReader` unit (IEC 62304 §5.3.3).

## Data Flow

**SVG load/rasterize path:**

1. **Input**: An SVG document (stream or file path), the caller-requested output raster
   `width`/`height`, and an optional font dictionary
2. **Validation**: `Load`/`LoadWithFontFaces` reject a null `stream`/`path` with
   `ArgumentNullException`, an empty/whitespace `path` with `ArgumentException`, and malformed or
   resource-disproportionate SVG data (non-well-formed XML, a DOCTYPE declaration, a malformed
   `viewBox`/`transform`/path `d` attribute, or a budget exceeded) with `InvalidDataException`;
   a non-positive `width`/`height`, or a `width`/`height` exceeding `Surface.MaxDimension` (8192),
   propagates, unwrapped, as `Surface`'s own `ArgumentOutOfRangeException`
3. **Processing**: Reads the document with the hardened `SvgReader` (a budgeted `XmlReader` into an arena, then the
   binder, which resolves the CSS cascade into the typed `Model`), resolves the root
   `viewBox`/`width`/`height` into an intrinsic size and computes the
   `preserveAspectRatio`-driven fit transform into the requested raster, then walks the model with `SvgModelRenderer`
   — baking every composed transform directly into `Geometry.Path` points,
   resolving the computed style (inheritance, `currentColor`, `display`), gradients, patterns, clip-path/mask, and
   filters, and rasterizing each renderable element via `Drawing.PathFiller`/`Drawing.PathStroker`
   onto a new `Canvas.Surface`, with text elements shaped through `Fonts.TrueTypeFont` glyph
   outlines (the font being a caller-registered one, else an installed one or one of the standard
   `DemaConsulting.Fonts` chain, resolved by a `DemaConsulting.Fonts.FontResolver` over `Fonts.FontChain`)
4. **Output**: A new `Canvas.Surface` containing the rasterized pixels

**SVG GetInfo path:**

1. **Input**: An SVG document (stream or file path)
2. **Validation**: Rejects a null `stream`/`path` with `ArgumentNullException`, an empty/
   whitespace `path` with `ArgumentException`, and malformed SVG data (up to and including the
   root `svg` start-tag) with `InvalidDataException`
3. **Processing**: Reads the root `svg` start-tag's own attributes via `SvgReader.ReadRoot` (a forward-only,
   character-budget-capped `XmlReader` into a one-node arena, and the rest of the document only for a font-relative root
   size without a `viewBox`, for its stylesheet font, falling back to the start-tag when the body cannot be read),
   resolving intrinsic size with the renderer's own `ResolveViewBoxOrSize` by falling back from `viewBox` to
   `width`/`height` to a 300x150 CSS default
4. **Output**: A `Codecs.ImageInfo` record struct reporting the resolved width, height,
   `Channels = 4`, and `HasAlpha = true`

## Design Constraints

- **Simplicity**: Minimal functionality kept easy to understand and extend
- **Compliance**: All functionality must be traceable to requirements
- **Quality**: Zero warnings, full test coverage, complete documentation
- **Portability**: Compatible across supported .NET platforms
- **Decode-only**: `SvgCodec` provides no `Save`/encode direction (see Architecture above)

### Platform Support

The library targets the following frameworks, identical to the `CanvasNet` system it depends on,
enabling compatibility across modern .NET runtimes:

| Target Framework | Runtime / Environment |
| --- | --- |
| `net10.0` | .NET 10 LTS |
| `net11.0` | .NET 11 |

The library is supported on the following operating systems:

- **Windows** — primary developer and CI platform
- **Linux** — CI/CD and containerized environments
- **macOS** — developer workstations using Apple platforms

Portability is achieved by restricting the implementation exclusively to Base Class Library (BCL)
APIs and the `CanvasNet` system's own public API, available across all target frameworks. No
platform-specific native interop, OS-specific APIs, or framework-version-specific features are
used.

### Integration Patterns

- **NuGet Packaging**: Standard .NET library packaging and distribution, referencing the
  `CanvasNet` package as an ordinary NuGet dependency
- **CI/CD Integration**: Automated build, test, and quality validation
- **Requirements Traceability**: All features linked to passing tests
