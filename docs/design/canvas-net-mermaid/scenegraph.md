## Scenegraph

![Scenegraph Structure](MermaidScenegraphView.svg)

### Overview

The `Scenegraph` subsystem (namespace `DemaConsulting.CanvasNet.Mermaid.Scenegraph`, folder
`src/DemaConsulting.CanvasNet.Mermaid/Scenegraph/`) is the last stage of the pipeline and the only one that produces
pixels, in two steps: an immutable scene that describes what to draw in Mermaid's SVG coordinates (the **assertion
surface** of the tests and of the reference comparison) and a painter that draws a scene onto a core `Surface`. It is
**internal**: its types are visible only to the other subsystems of the system and, through `InternalsVisibleTo`, to
the test assembly. It contains four units:

- **SceneModel** - the scene records in `SceneModel.cs`: `Scene` (the view box, the items, the picture loader, and the
  helpers `Walk`, `BoundsOf`, and `ToPath`), the items `SceneItem`, `SceneGroup`, `ScenePath`, `SceneText`, and
  `SceneImage`, and their parts `SceneRect`, `SceneSegment` and `SceneSegmentKind`, `SceneStroke`, `SceneShadow`,
  `SceneFont`, `SceneTextRun` (which may be underlined), `SceneTextAnchor`, and `SceneRotation` (the turn of a text line
  about a point), and the internal position tag `ScenePositionTag` that an item carries in its internal `Position`; see
  *SceneModel Unit Design*
  (`scenegraph/scene-model.md`)
- **ScenePainter** - the painter `ScenePainter` (a partial class in `ScenePainter.cs`, `ScenePainter.Shadow.cs`,
  `ScenePainter.Text.cs`, and `ScenePainter.Images.cs`), the placement `ScenePlacement`, and the picture-loader
  contract `ISceneImageLoader`: fills, strokes and dashes, drop shadows, text in the standard fonts (filled and, when
  it has a stroke, stroked, an underlined run with a bar under its baseline, and a rotated line turned about its
  pivot), pictures, the painted-pixel limit, and cancellation; see *ScenePainter Unit Design*
  (`scenegraph/scene-painter.md`)
- **SceneSvgBuilder** - the class `SceneSvgBuilder` (a partial class in `SceneSvgBuilder.cs`,
  `SceneSvgBuilder.Text.cs`, `SceneSvgBuilder.Shadow.cs`, and `SceneSvgBuilder.Images.cs`): the typed SVG document of a
  scene, with the same items in the same order and the same rules for what is drawn as the painter: groups, paths with
  their fills, strokes, and dashes, drop shadows as filters, text with measured runs, rotation, strokes, and underline
  bars, and pictures embedded as PNG; see *SceneSvgBuilder Unit Design* (`scenegraph/scene-svg-builder.md`)
- **ScenePositions** - the static class `ScenePositions` in `ScenePositions.cs`: the feature positions of a laid-out
  scene (the tagged items merged by kind and id, their box, their attachment pixel, their order, and the mapping by the
  placement), reported to the `PositionHandler` of the render options; see *ScenePositions Unit Design*
  (`scenegraph/scene-positions.md`)

The subsystem's namespace documentation is in `Scenegraph/NamespaceDoc.cs`. Its behavior is specified by the
`CanvasNetMermaid-Scenegraph-*` requirements in `docs/reqstream/canvas-net-mermaid/scenegraph.yaml`. The SysML2 model
names the subsystem `MermaidScenegraph` and its units `MermaidSceneModel`, `MermaidScenePainter`,
`MermaidSceneSvgBuilder`, and `MermaidScenePositions`, because the
`CanvasNetVegaLite` system already has a scene model, a scene painter, and scene positions in the shared model (see
*CanvasNetMermaid System Design*).

The subsystem is original work of this repository; it ports no upstream code. It reproduces the drawing rules of the
SVG that Mermaid produces (the path commands, the fill rules, the dash rules of browsers, the bounding box of
`getBBox`, the `preserveAspectRatio="none"` of Mermaid's node pictures, the `drop-shadow` filter of the boxes and
menus of sequence diagrams, blurred as the SVG specification approximates the Gaussian blur, the
`text-decoration: underline` of the static members of a class box, and the `rotate(angle, cx, cy)` of the rotated
commit labels and tags of a git graph).

### Interfaces

**Exposed** (internal only): the immutable scene types (among them `SceneTextRun` with its `Underline` and `SceneText`
with its `Rotation`, a `SceneRotation`, and the internal `SceneItem.Position`, a `ScenePositionTag`);
`Scene.Walk`, `Scene.BoundsOf` (and its internal overload with a translation), and `Scene.ToPath`;
`SceneRect.Union` and `Offset`; the `SceneSegment` factories `Move`, `Line`, `Quadratic`, `Cubic`, `Arc`, and
`Close`; `ScenePainter(FontResolver, ISceneImageLoader?, long)`, `ScenePainter.CreateFontResolver`, and
`ScenePainter.Paint(Scene, int, int, ScenePlacement, Rgba32?, CancellationToken)`; `ScenePlacement.Uniform` and
`ScenePlacement.Fit`; the interface `ISceneImageLoader.Load(string, int, int)`; and
`ScenePositions.Report(Scene, ScenePlacement, MermaidRenderOptions)` and `ScenePositions.Collect(Scene, ScenePlacement,
Func<string, bool>?)`; and `SceneSvgBuilder.Build(Scene, ScenePlacement, int, int, Rgba32?, string?, FontResolver, long,
MermaidReportSink, CancellationToken)` and `SceneSvgBuilder.Families`.

**Consumed**: the public `MermaidLocation`, `MermaidRenderException`, `MermaidDiagnosticCodes`, `MermaidLimits`, and
`MermaidRenderOptions` (its `PositionHandler` and `PositionKindFilter`) of the system's public API; the public SVG
document model of the Svg package (`SvgDocument`, its nodes, styles, and filters, through its public API); and the core
`CanvasNet` public API: `Surface` and `Rgba32` (`Canvas`), `PathFiller`, `PathStroker`, `StrokeStyle`, `FillRule`,
`LineCap`, and `LineJoin` (`Drawing`), `Path`, `PathBuilder`, `BezierFlattening`, and `SvgArcConverter` (`Geometry`),
`TrueTypeFont` and the internal `FontChain` (`Fonts`), `TextRenderer` (`Rendering`), and `ImagePosition`,
`PositionBox`, `PositionPoint`, and `PositionValue` (`Positions`); and the `FontResolver`, `FontResolverOptions`, and
`ResolvedFont` of DemaConsulting.Fonts.

**Consumers**: the units of the `Rendering` subsystem (`ShapeLibrary`, `EdgeBuilder`, `LabelBuilder`, and
`ClusterLayout`) build the items of a scene, and `ClusterLayout.RenderDiagram` builds the whole scene of a flowchart, a
class diagram, a state diagram, or an entity relationship diagram, which the `FlowchartModel` unit of the `Flowchart`
subsystem, the `ClassModel` unit of the `Class` subsystem, the `StateModel` unit of the `State` subsystem, and the
`ErModel` unit of the `Er` subsystem return (the class box marks the runs of a static member `Underline`, and a note
group of a state diagram is an unpainted path that only gives the cluster its box); the `SequenceLayout` and
`SequenceRenderer` units of the `Sequence` subsystem build the items of a scene; the `GitGraphRenderer` unit of the
`GitGraph` subsystem builds the scene of a git graph, turning its rotated commit labels and tags with `SceneRotation`;
`NodeImages` of the `Rendering` subsystem implements `ISceneImageLoader` and is carried by the scene; and the
`MermaidDocument` unit creates the font resolver of a call with `ScenePainter.CreateFontResolver`, lays the diagram out
into a scene, reports its positions with `ScenePositions.Report`, and paints it with `ScenePlacement.Uniform` for the
natural size or `ScenePlacement.Fit` for an exact size, or builds the SVG of the scene with `SceneSvgBuilder.Build` (the
internal `RenderSvg`). The renderers (`ClusterLayout` and `EdgeBuilder` of the `Rendering` subsystem,
`SequenceRenderer`, `GanttRenderer`, `PieRenderer`, `MindmapRenderer`, `PacketRenderer`, and `GitGraphRenderer`) set the
position tags of the items that draw a feature.

### Design

**An immutable scene is the contract between layout and painting.** The layout never draws: it produces records with
resolved geometry (SVG path commands in absolute scene units), resolved colors (the opacity already folded into the
alpha), and resolved fonts (a CSS family list, a size, and a style), grouped as Mermaid's SVG groups them, with the
view box of the diagram. Every item carries a stable role (`node`, `edge`, `edge-label`, `cluster`, `marker`,
`label`, and so on), Mermaid's element id where there is one, and the location of its construct in the original text,
so a test or the reference comparison finds an item and compares its geometry with a number instead of comparing
pixels, and a failure while painting an item points at its construct. `Scene.BoundsOf` gives bounds as Mermaid gets
them from `getBBox` (curves exactly, strokes and drop shadows excluded); the layout uses it for the bounds of the edge
paths, which enter the view box of the diagram.

**The painter adds only what the scene leaves open.** It fills the surface with the background, then draws the items
in list order, parents before children, translated by their groups and transformed by the placement (device = scene x
scale + offset). Paths are converted with `Scene.ToPath`, filled with the core path filler, and stroked in device space
with the width and dashes scaled, so a diagram looks the same at every scale; a path's drop shadow is painted under
it first, the silhouette moved by the scaled offset and blurred with three box blurs. Text is drawn with the face that
the font resolver of the call resolves - the same resolver the layout measured the labels with, so measuring and
painting agree - and the resolver maps the common family names (Mermaid's `"trebuchet ms", verdana, arial`) to the
Liberation families and never uses the fonts installed on the machine; a line with a stroke has its glyph
outlines stroked over the fill, and an underlined run gets a bar under its baseline across its advance, in its color,
at the underline position and thickness of the face's metrics (the `post` table of the face); a line with a
rotation is laid out as without it, then its glyph outlines and underline bars are turned about the device point of its
pivot, and the box of its turned box is charged. Pictures are
asked from the loader that the
scene carries (the same `NodeImages` that measured them, so the `MaxImages` budget is shared) at the device size of
their box and stretched to it.

**Painting is bounded.** Every coordinate is checked before it is drawn: an item with a value that is not finite or
beyond 32,768 device pixels is skipped, so flattening one item costs a bounded amount. Before an item or its drop
shadow is drawn, the device pixels of its box, clipped to the surface, are charged to `MermaidLimits.MaxPaintedPixels`;
the item that
would pass the limit fails the call with a located `mermaid-limit-exceeded` before any of its pixels is painted. The
cancellation token is checked before every item, and the surface that the painter created is released on any failure.

**Positions come from the same scene and placement.** A renderer marks the items that draw a feature with an internal
`ScenePositionTag` (kind, source id, text, ends, location, and the attachment rule); the tag never changes the pixels.
Before the painting, `ScenePositions` merges the tagged items by kind and id, takes the union of their geometry bounds
as the box, aims at the explicit aim point, the arc-length midpoint of an edge or message path, or the box center,
orders the features by kind (structural features first), source line, and drawing order, numbers the parallel edges and
messages, and maps everything by the placement the painter uses, so the positions are those of the returned surface at
any scale or exact size. A kind the filter of the options rejects is skipped before its geometry is computed.

**Determinism.** The scene types are immutable and safe for concurrent use. A painter holds the count of the pixels of
one painting, so an instance paints one scene on one thread; `ScenePositions` is stateless; the same scene, size, and
placement always give the same pixels and the same positions.

**The SVG builder writes the same scene as a typed document.** `SceneSvgBuilder` reads the scene and the placement that
the painter would use and builds an `SvgDocument` of the picture size, with the scene items in the units of the scene
inside one group whose `transform` is the placement, a `g` with a `translate` for each scene group, and the rules of the
painter for what is drawn (shared through internal members of the painter), so the two outputs are one scene drawn
twice. A shadow is an `feDropShadow` filter on its path, each run of a line of several runs is written at the start the
measured advances give, and a picture is an embedded PNG; the font-family of the text names the face that was
measured first.
