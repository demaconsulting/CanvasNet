# Introduction

This document provides the verification design for CanvasNet, a .NET library
providing a canvas-based drawing and rendering API.

## Purpose

The purpose of this document is to serve as the verification design entry point and document how
requirements will be tested across all software items in the CanvasNet system. This
documentation enables formal review by mapping every requirement to named test scenarios, supports
compliance auditing by providing clear traceability from requirements through verification design
to tests, and ensures test completeness can be assessed without reading implementation code.

This document is intended for:

- Software developers implementing and maintaining tests
- Code reviewers validating test completeness against requirements
- Compliance auditors tracing requirements through verification design to tests
- Quality assurance teams validating test coverage and scenario adequacy

## Scope

This document covers the verification design for the CanvasNet system and its
constituent software items, specifically:

- **CanvasNet (System)** — The complete .NET library system
- **Canvas (Subsystem)** — Pixel-buffer primitives: the `Surface` unit (mutable, in-memory
  32-bit RGBA pixel buffer with span-based row access) with its `SurfaceAdjustments` and `SurfaceTransforms` parts, the
  `Rgba32` unit, and the `CssColor` unit
  (the shared CSS color parser)
- **Codecs (Subsystem)** — Image format codecs: `BmpCodec`, `PngCodec`, `TiffCodec`, `JpegCodec`, `GifCodec`,
  `Jpeg2000Codec`, `Jbig2Codec`, and `ImageDecoder`; the first four convert to and from a `Surface` pixel buffer,
  `GifCodec` and `Jpeg2000Codec` are decode-only loaders, `Jbig2Codec` is the decode-only decoder of PDF's embedded
  JBIG2 streams, and `ImageDecoder` is the format-recognition and dispatch facade over them
- **Geometry (Subsystem)** — Vector-geometry primitives: `Rect`, `Path`, `BezierFlattening`,
  `SvgArcConverter`, and `CornerRoundEffect`
- **Drawing (Subsystem)** — Vector rasterization and stroke conversion: `PathFiller`,
  `PathStroker`, `GradientPaint`, and `TilePaint`
- **Fonts (Subsystem)** — TrueType (`glyf`-based) SFNT font loading and glyph-outline extraction, and the bridge to the
  DemaConsulting.Fonts Shared Package: `TrueTypeFont`, `FontFaceCache` and `FontChain`
- **Files (Subsystem)** — Access to referenced files: the `FileReferenceResolver`, `FileAccessPolicy`, and `RealPath`
  units and their supporting types
- **ImageSources (Subsystem)** — Linked-picture support: the `ImageSourceContract`, `FolderImageResolver`, and
  `RasterImageSource` units and their supporting types
- **Positions (Subsystem)** — Feature positions of a rendered picture: the `ImagePosition`, `PositionSelector`, and
  `PositionCollector` units and their supporting types
- **CanvasNetSvg (System)** — A separate, independently-distributed software system providing
  SVG (Scalable Vector Graphics) rasterization, containing a single unit, `SvgCodec` — see
  *CanvasNetSvg System Verification* (`canvas-net-svg.md`)
- **CanvasNetPdf (System)** — A separate, independently-distributed software system providing
  PDF page-rendering support, containing two units, `PdfDocument` and `PdfImageDecoder` — see
  *CanvasNetPdf System Verification* (`canvas-net-pdf.md`)
- **CanvasNetCharts (System)** — A separate, independently-distributed software system providing
  chart support, being delivered incrementally. The current release ships two subsystems:
  `ChartModel`, containing the `ChartDocument` and `ChartRenderer` units, and `OpenXmlChart`,
  containing the `OpenXmlChartParser` unit — see *CanvasNetCharts System Verification*
  (`canvas-net-charts.md`)
- **CanvasNetPptx (System)** — A separate, independently-distributed software system providing
  PowerPoint (`.pptx`) presentation-rendering support, containing a single unit,
  `PptxDocument` — see *CanvasNetPptx System Verification* (`canvas-net-pptx.md`)
- **CanvasNetVsdx (System)** — A separate, independently-distributed software system providing
  Microsoft Visio (`.vsdx`) diagram-rendering support, containing a single unit,
  `VsdxDocument` — see *CanvasNetVsdx System Verification* (`canvas-net-vsdx.md`)
- **CanvasNetRender3D (System)** — A separate, independently-distributed, format-agnostic software
  system providing a pure-managed 3D mesh/scene rasterizer, containing three subsystems:
  `SceneModel` (units `DoublePrecisionMath`, `Mesh`, and `SceneGraph`), `Tessellation` (units
  `PrimitiveTessellator`, `PolygonTriangulator`, `Extruder`, `ConvexHull`, and `MinkowskiSum`), and
  `SceneRendering` (units `Camera`, `Lighting`, `TriangleRasterizer`,
  `FragmentBuffer`, `CsgResolver`, and `SceneRenderer`), including constructive solid geometry
  (union, difference, intersection) through per-pixel fragment lists and polygon extrusion — see *CanvasNetRender3D
  System Verification* (`canvas-net-render3d.md`)
- **CanvasNetScad (System)** — A separate software system providing a clean-room front end for the
  OpenSCAD language that parses, evaluates, builds the geometry of, and renders models, containing a single
  direct unit, `ScadDocument` (the public parse, evaluate, build, and render API, options, limits, locations, and
  exceptions), an internal `ScadLanguage` subsystem with the units `ScadLexer` and `ScadParser`, an internal
  `ScadEvaluation` subsystem with the units `ScadValue`, `ScadEvaluator`, `ScadBuiltinFunctions`, and
  `ScadFileResolver`, and an internal `ScadGeometry` subsystem with the units `ScadGeometryBuilder`,
  `ScadPrimitives`, `ScadTransforms`, `ScadExtrusions`, and `ScadTextGeometry` —
  see *CanvasNetScad System Verification* (`canvas-net-scad.md`)
- **CanvasNetVegaLite (System)** — A separate software system providing a Vega-Lite chart renderer that parses a
  Vega-Lite JSON specification and measures and renders the supported chart subset to a `Surface`, containing a single
  direct unit, `VegaLiteDocument` (the public parse, open, measure, and render API, options, limits, locations, and
  exceptions), and nine internal subsystems: `SpecModel` (units `SpecParser`, `FeatureCatalog`, and `ConfigResolver`),
  `Data` (units `DataTable`, `DataLoader`, `DataFileResolver`, `DelimitedTextParser`, `TimeCalendar`, the calendar, the
  d3-time intervals, the Vega-Lite time units, and the datetime objects, and `TimeFormat`, the d3-time-format formatter
  and parser and the `Date.parse` rules), `Expressions` (units `ExpressionParser`, `ExpressionEvaluator`, and
  `ExpressionFunctions`, the supported subset of the Vega expression language), `Transforms` (units `RowTransforms`, the
  row transforms `calculate`, `filter`, `fold`, `flatten`, `sample`, `pivot` (with every aggregate operation), and
  `lookup` and the static parameters; `AggregateTransforms`, the grouped transforms `aggregate`, `joinaggregate`,
  `window`, `bin`, `stack`, and `impute`; `EncodingPlan`, the implicit bin, time unit, aggregate, impute, and stack of
  the encoding; `TimeUnitTransform`, the `timeUnit` transform and the start and end of the time unit of a date; and
  `StatTransforms`, the `regression`, `loess`, `density`, `quantile`, and `extent` transforms), `Scales` (units
  `ScaleModel`, `ScaleResolver`, `Ticks`, `NumberFormat`, `ColorSchemes`, and `ColorInterpolator`), `Guides` (units
  `TextMeasurer`, `TitleBuilder`, `AxisBuilder`, `LabelOverlap`, `LegendBuilder`, and `TimeLabels`), `Layout` (units
  `ViewLayout` and `LegendLayout`), `Marks` (units `MarkBuilder`, the bar, rect, symbol, rule, tick, line, area, trail,
  text, and arc marks, and `CurveBuilder`, the d3-shape curves), and `Scenegraph` (units `SceneModel`, `ScenePainter`,
  `ArcGeometry`, the d3-shape arc, `CssPaint`, `SymbolPathParser`, the custom symbol paths, and `ScenePositions`, the
  feature positions) — see
  *CanvasNetVegaLite System Verification*
  (`canvas-net-vega-lite.md`)
- **CanvasNetLayout (System)** — A separate software system providing the shared graph layout of the diagram packages
  (a port of graphlib and of the dagre layered layout of dagre-d3-es, with a work budget, cancellation, and
  determinism), containing no direct unit and two internal subsystems: `Graphlib` (units `Graph` and
  `GraphAlgorithms`) and `Dagre` (units `DagreLayout`, `DagreAcyclic`, `DagreRanker`, `DagreNesting`,
  `DagreNormalizer`, `DagreOrdering`, `DagrePositioning`, `DagreCoordinateSystem`, and `LayoutWorkMeter`) — see
  *CanvasNetLayout System Verification* (`canvas-net-layout.md`)
- **CanvasNetMermaid (System)** — A separate software system providing a Mermaid diagram renderer that parses Mermaid
  text, describes, measures, and renders flowcharts, sequence diagrams, class diagrams, state diagrams, entity
  relationship diagrams, pie charts, gantt charts, mindmaps, packet diagrams, and git graphs with Mermaid's own layout
  and look, and
  reports the other diagram types as unsupported, containing a single direct unit, `MermaidDocument` (the public parse,
  open, measure, and render API, options, limits, locations, report codes, exceptions, the image source, and the
  layout work meter with Mermaid's failures), and fifteen internal subsystems:
  `Syntax` (units `Preprocessor`, `DiagramDetector`, `YamlSubsetParser`, `SourceScanner`, and `HtmlSanitizer`),
  `Configuration` (units `MermaidConfigResolver`, `ThemeResolver`, `ColorMath`, and `StyleDeclarations`),
  `Rendering` (units `ClusterLayout`, `ShapeLibrary`, `EdgeBuilder`, `LabelBuilder`, and `NodeImages`), `Scenegraph`
  (units `SceneModel`, `ScenePainter`, and `ScenePositions`), `Flowchart` (units `FlowchartParser` and
  `FlowchartModel`), `Sequence`
  (units `SequenceParser`, `SequenceModel`, `SequenceLayout`, and `SequenceRenderer`), `Class` (units `ClassParser`
  and `ClassModel`), `State` (units `StateParser` and `StateModel`), `Er` (units `ErParser` and `ErModel`), `Pie`
  (units `PieParser` and `PieRenderer`), `Gantt` (units `GanttParser`, `GanttModel`, `GanttRenderer`, and
  `TimeAxis`), `Mindmap` (units `MindmapParser` and `MindmapRenderer`), `Cose` (unit `CoseLayout`), `Packet` (units
  `PacketParser` and `PacketRenderer`), and `GitGraph` (units `GitGraphParser` and `GitGraphRenderer`) — see
  *CanvasNetMermaid System Verification* (`canvas-net-mermaid.md`)
- **CanvasNetPlantUml (System)** — A separate software system providing a PlantUML diagram renderer that parses PlantUML
  text, draws sequence diagrams and activity diagrams (the new syntax) with PlantUML's own layout and look and class,
  object, state, use case, component, and deployment diagrams with PlantUML's shapes over a layered layout, recognizes
  every other PlantUML diagram type and reports it as unsupported, containing a single direct unit, `PlantUmlDocument`
  (the public API and the image source), and eight internal subsystems: `Syntax` (units `Preprocessor` and
  `DiagramDetector`), `Styling` (units `SkinTheme` and `SkinParams`), `Scenegraph` (units `SceneModel`, `TextLayout`,
  and `ScenePainter`), `Sequence` (units `SequenceParser`, `SequenceModel`, `SequenceLayout`, and `SequenceRenderer`),
  `Activity` (units `ActivityParser`, `ActivityModel`, `ActivityLayout`, and `ActivityRenderer`), `Svek` (units
  `SvekModel`, `SvekSyntax`, `SvekLayout`, `SvekGeometry`, and `SvekRenderer`), `Class` (units `ClassParser`,
  `ClassModel`, and `ClassRenderer`), and `State` (units `StateParser`, `StateModel`, and `StateRenderer`) — see
  *CanvasNetPlantUml System Verification* (`canvas-net-plant-uml.md`)
- **CanvasNetMathMl (System)** — A separate software system providing a MathML Core equation renderer that parses MathML
  text with the full W3C set of named character references, draws the token elements, the rows, the operators (spaced
  by the operator dictionary, stretched, and large), fractions, radicals, scripts, under- and overscripts, and tables
  (with the MathML 3 table attributes as Firefox draws them) with the Noto Sans Math font
  (DemaConsulting.Fonts.NotoMath) and its OpenType
  `MATH` table, draws linked `.mml` files through its image source, and lays out every element outside MathML Core as a
  row with a report,
  containing two
  direct units, `MathMlDocument` (the public API) and `MathMlPainter`, and two internal subsystems: `Syntax` (units
  `MathMlReader`, `CharacterReferences`, `MathTree`, and `AttributeValues`) and `Layout` (units `LayoutEngine`,
  `StyleResolver`, `MathFont`, `MathBox`, `TokenLayout`, `RowLayout`, `FractionLayout`, `RadicalLayout`,
  `ScriptLayout`, `UnderOverLayout`, `TableLayout`, `OperatorDictionary`, and `StretchyGlyphs`) — see
  *CanvasNetMathMl System Verification* (`canvas-net-math-ml.md`)
- **CanvasNetViewer (System)** — A separate software system, distributed as the
  `DemaConsulting.CanvasNet.Viewer` package, that lists the image sources of every format, creates the image resolver
  that lets an SVG document embed them, renders any file as a picture, and is the library form of the `canvasnet` tool,
  containing two direct units, `CanvasNetViewer` (with `ViewerRenderOptions` and `ViewerImage`) and `ViewerException`
  (with `ErrorCodes`), and an `Imaging` subsystem with the `SourceLoader`, `ImagePipeline`, `ImageWriter`,
  `ImageComparison`, `ContactSheet`, `GridOverlay`, `ImageRenderer`, `ImageInspector`, `ImageComparer`,
  `MontageBuilder`, and `SvgFlattener` units, and a `Help` subsystem with the `CanvasNetHelp` unit (the help cards
  about the formats) — see *CanvasNetViewer System Verification* (`canvas-net-viewer.md`)
- **CanvasNetTool (System)** — A separate software system shipped as the `DemaConsulting.CanvasNet.Tool` dotnet
  tool package (command `canvasnet`), containing six direct units, `Program`, `Context`, `ArgumentReader`,
  `ResultWriter`, `Validation`, and `PathHelpers`, and a `Commands` subsystem with the `CommandRegistry`, `HelpTopics`,
  `DiscoveryCommands`, `RenderCommand`, `CompareCommand`, `MontageCommand`, `InspectCommand`, `FlattenCommand`, and
  `PandocFilterCommand` units, and a `PandocFilter` subsystem (the Pandoc filter) with the `PandocAst`, `FilterPaths`,
  `PictureAttributes`, `DependencyHasher`, `FilterSettings`, `PictureCache`, `PandocFilterEngine`, and
  `PandocFilterShim` units; the tool is a
  thin shell over the `Imaging` subsystem of the Viewer — see *CanvasNetTool System
  Verification* (`canvas-net-tool.md`)

The following OTS items are also covered (see *OTS Verification Evidence* (`ots.md`)):

- Runtime OTS items, shipped with the packages:
  - **System.Numerics.Tensors** — vectorized bulk pixel-arithmetic runtime library
  - **DemaConsulting.FileScope** — safe file and path access runtime library (confined open with a link policy, real
    path of an open file, same-file by identity, atomic writes)
  - **DemaConsulting.TestResults** — self-validation result recording and TRX/JUnit serialization library of the
    tool package
  - **DemaConsulting.HelpCards** — help-card library of the Viewer and tool packages
- Shared Packages, produced by other repositories of the same program (see *Shared Package Verification Evidence*
  (`shared.md`)):
  - **PdfKit** (`DemaConsulting.PdfKit.Core`) — the PDF reading library the Pdf package uses as its only PDF parser
  - **Fonts** (`DemaConsulting.Fonts` and the data packages `.Liberation`, `.NotoSans`, `.NotoMath`, `.NotoSymbols`
    and `.NotoEmoji`) — the fonts, the font selection and the glyph fallback that the core package uses for every
    text path
- OTS tools, parts of the Toolchain (never shipped):
  - **BuildMark** — build-notes documentation tool
  - **FileAssert** — document assertion tool
  - **LibFuzzer** — fuzzing driver (`libfuzzer-dotnet`)
  - **LintMark** — Markdown lint and auto-fix tool
  - **Pandoc** — Markdown-to-HTML conversion tool
  - **ReqStream** — requirements traceability tool
  - **ReviewMark** — file review enforcement tool
  - **SarifMark** — SARIF report conversion tool
  - **SbomMark** — package SBOM generation and checking tool
  - **SharpFuzz** — assembly instrumentation and fuzz-target library for fuzz testing
  - **SonarMark** — SonarCloud quality report tool
  - **SonarScanner** — SonarCloud static analysis scanner
  - **SysML2Tools** — architecture model lint and diagram rendering tool
  - **TextLint** — spell-checking tool
  - **VersionMark** — tool-version documentation tool
  - **WeasyPrint** — HTML-to-PDF conversion tool
  - **xUnit** — unit-testing framework
  - **YamlLint** — YAML lint and auto-fix tool

This verification documentation covers the same software items as the design documentation.

Version applicability: This verification design applies to all versions of CanvasNet.

The following topics are explicitly excluded from this verification documentation:

- Build pipeline and CI/CD process testing
- Infrastructure and hosting environment testing

## Companion Artifact Structure

Each software item covered by this document has corresponding artifacts in parallel directory
trees. In-house items have artifacts in these parallel locations:

- Requirements: `docs/reqstream/{system}/.../{item}.yaml` (kebab-case)
- Design docs: `docs/design/{system}/.../{item}.md` (kebab-case)
- Verification design: `docs/verification/{system}/.../{item}.md` (kebab-case)
- Source code: `src/{System}/.../{Item}.cs` (PascalCase for C#)
- Tests: `test/{System}.Tests/.../{Item}Tests.cs` (PascalCase for C#)

For example, the unit `ScaleResolver` of the `Scales` subsystem of the CanvasNetVegaLite system has the requirements
`docs/reqstream/canvas-net-vega-lite/scales/scale-resolver.yaml`, the design
`docs/design/canvas-net-vega-lite/scales/scale-resolver.md`, this verification design
`docs/verification/canvas-net-vega-lite/scales/scale-resolver.md`, the source
`src/DemaConsulting.CanvasNet.VegaLite/Scales/ScaleResolver.cs`, and the tests
`test/DemaConsulting.CanvasNet.VegaLite.Tests/Scales/ScaleResolverTests.cs`. The system-level tests of that system are
in `VegaLiteSystemIntegrationTests.cs` and `VegaLiteChartIntegrationTests.cs` in the root of its test project (with
`VegaLiteAggregationIntegrationTests.cs`, `VegaLiteTimeIntegrationTests.cs`, `VegaLiteLineAreaIntegrationTests.cs`, and
`VegaLiteArcTextIntegrationTests.cs`), and its original-work specification fixtures (including the data-file chart, its
CSV file, and the nested JSON rows), with their provenance statement, are in
`test/DemaConsulting.CanvasNet.VegaLite.Tests/Fixtures/`. The file-backed data tests of the `Data` subsystem use the
helpers in `test/DemaConsulting.CanvasNet.VegaLite.Tests/Data/DataTestSupport.cs` (per-test temporary directories, an
in-memory file set behind the file callback, and an endless stream); the time units of that subsystem (`TimeCalendar`
and `TimeFormat`) have the verification designs `data/time-calendar.md` and `data/time-format.md` and the tests
`Data/TimeCalendar*Tests.cs`, `Data/TimeUnitSpec*Tests.cs`, `Data/DateTimeObjectTests.cs`, `Data/TimeFormat*Tests.cs`,
and `Data/JsDateParserTests.cs`, which build every time zone with `TimeZoneInfo.CreateCustomTimeZone` in the helper
`Data/TimeTestSupport.cs` and never read the host's zone, clock, or culture. The units of the `Expressions` and
`Transforms` subsystems follow the same pattern, for example the verification design
`docs/verification/canvas-net-vega-lite/expressions/expression-parser.md` and
`docs/verification/canvas-net-vega-lite/transforms/row-transforms.md`, the requirements
`docs/reqstream/canvas-net-vega-lite/expressions/expression-parser.yaml` and
`docs/reqstream/canvas-net-vega-lite/transforms/row-transforms.yaml`, the sources
`src/DemaConsulting.CanvasNet.VegaLite/Expressions/ExpressionParser.cs` and
`src/DemaConsulting.CanvasNet.VegaLite/Transforms/RowTransforms.cs`, and the tests
`test/DemaConsulting.CanvasNet.VegaLite.Tests/Expressions/ExpressionParserTests.cs` and
`test/DemaConsulting.CanvasNet.VegaLite.Tests/Transforms/RowTransformsTests.cs`; the units `AggregateTransforms` and
`EncodingPlan` of the same subsystem have the verification designs `transforms/aggregate-transforms.md` and
`transforms/encoding-plan.md` and the tests `Transforms/AggregateTransformsTests.cs` (with its companion test classes
for the measures, the bin algorithm, and the window, stack, impute, and joinaggregate transforms) and
`Transforms/EncodingPlanTests.cs` (with `Transforms/EncodingTransformsTests.cs`); the unit `TimeUnitTransform` has the
verification design `transforms/time-unit-transform.md` and the tests `Transforms/TimeUnitTransformTests.cs` and
`Transforms/TemporalFieldsTests.cs`; the unit `StatTransforms` has the verification design
`transforms/stat-transforms.md` and the tests `Transforms/StatTransforms*Tests.cs` (with the tests of `RegressionFit`,
`CurveSampler`, `LoessFit`, `KernelDensity`, and `StatisticsPrimitives`), and the unit `TimeLabels` of the `Guides`
subsystem has the verification design `guides/time-labels.md` and the tests `Guides/TimeLabelsTests.cs`; the units added
for the line, area, trail, text, and arc marks follow the same pattern: `CurveBuilder` of the `Marks` subsystem has the
verification design `marks/curve-builder.md` and the tests `Marks/CurveBuilderTests.cs`,
`Marks/CurveBuilderSplineTests.cs`, and `Marks/CurveBuilderAreaTests.cs`, `ArcGeometry` of the `Scenegraph` subsystem
has `scenegraph/arc-geometry.md` and `Scenegraph/ArcGeometryTests.cs`, `SymbolPathParser` has
`scenegraph/symbol-path-parser.md` and `Scenegraph/SymbolPathParserTests.cs`, and the existing units `MarkBuilder` and
`ScenePainter` have the new test classes `Marks/MarkBuilder{Path,Order,Overlay,Text,Arc,PolarText}Tests.cs` and
`Scenegraph/ScenePainterPathTests.cs`, with the expected values of all of them derived by hand and the helper
`Marks/PathText.cs`; the expression tests share the helpers in
`test/DemaConsulting.CanvasNet.VegaLite.Tests/Expressions/ExpressionTestSupport.cs`, and the composite values of the
expression engine are tested in `test/DemaConsulting.CanvasNet.VegaLite.Tests/Data/DataCompositeValueTests.cs`. Only
original fixtures are used: no Vega-Lite example, gallery chart, documentation snippet, or `vega-datasets` data set is
copied.

For example, the unit `DagreRanker` of the `Dagre` subsystem of the CanvasNetLayout system has the requirements
`docs/reqstream/canvas-net-layout/dagre/dagre-ranker.yaml`, the design
`docs/design/canvas-net-layout/dagre/dagre-ranker.md`, this verification design
`docs/verification/canvas-net-layout/dagre/dagre-ranker.md`, the source
`src/DemaConsulting.CanvasNet.Layout/Dagre/DagreRanker.cs`, and the tests
`test/DemaConsulting.CanvasNet.Layout.Tests/Dagre/DagreRankerTests.cs`. Each subsystem of that system has a
subsystem test class `{Subsystem}Tests.cs` in its test folder (`Dagre/DagreTests.cs` with the dagre stage goldens of
`Fixtures/upstream-vectors/dagre-layouts.json`, and `Graphlib/GraphlibTests.cs`), and its system tests are
`LayoutSystemIntegrationTests.cs` in the root of its test project.

For example, the unit `FlowchartParser` of the `Flowchart` subsystem of the CanvasNetMermaid system has the requirements
`docs/reqstream/canvas-net-mermaid/flowchart/flowchart-parser.yaml`, the design
`docs/design/canvas-net-mermaid/flowchart/flowchart-parser.md`, this verification design
`docs/verification/canvas-net-mermaid/flowchart/flowchart-parser.md`, the source
`src/DemaConsulting.CanvasNet.Mermaid/Flowchart/FlowchartParser.cs`, and the tests
`test/DemaConsulting.CanvasNet.Mermaid.Tests/Flowchart/FlowchartParserTests.cs`. Each subsystem of that system has a
subsystem test class `{Subsystem}Tests.cs` in its test folder; the system tests are `MermaidSystemIntegrationTests.cs`,
`MermaidFlowchartIntegrationTests.cs`, `MermaidReferenceLayoutTests.cs`, `MermaidSequenceIntegrationTests.cs`,
`MermaidSequenceReferenceLayoutTests.cs`, `MermaidClassIntegrationTests.cs`, `MermaidStateIntegrationTests.cs`,
`MermaidErIntegrationTests.cs`, `MermaidPieIntegrationTests.cs`, `MermaidGanttIntegrationTests.cs`,
`MermaidChartReferenceLayoutTests.cs`, `MermaidMindmapIntegrationTests.cs`, `MermaidMindmapReferenceLayoutTests.cs`,
`MermaidPacketIntegrationTests.cs`, `MermaidGitGraphIntegrationTests.cs`, `MermaidGitGraphReferenceLayoutTests.cs`,
`MermaidGalleryTests.cs`, `MermaidHardeningTests.cs`, and
`MermaidUnsupportedDiagramTests.cs` in the root of its test project. Its original flowchart, sequence, class, state,
entity relationship, pie, gantt, mindmap, packet, and git graph fixtures are in `Fixtures/flowchart/`,
`Fixtures/sequence/`, `Fixtures/class/`, `Fixtures/state/`, `Fixtures/er/`, `Fixtures/pie/`, `Fixtures/gantt/`,
`Fixtures/mindmap/`, `Fixtures/packet/`, and `Fixtures/gitgraph/`, the
expected results of the pinned upstream
packages for original inputs in `Fixtures/upstream-vectors/`, and the mermaid-cli reference layouts with their
provenance README in `Fixtures/reference/`; they are generated by the developer scripts in `tools/visual-diff/`
and never in CI.

For example, the unit `CharacterReferences` of the `Syntax` subsystem of the CanvasNetMathMl system has the requirements
`docs/reqstream/canvas-net-math-ml/syntax/character-references.yaml`, the design
`docs/design/canvas-net-math-ml/syntax/character-references.md`, this verification design
`docs/verification/canvas-net-math-ml/syntax/character-references.md`, the source
`src/DemaConsulting.CanvasNet.MathMl/Syntax/CharacterReferences.cs`, and the tests
`test/DemaConsulting.CanvasNet.MathMl.Tests/Syntax/CharacterReferencesTests.cs`. Each subsystem of that system has a
subsystem test class in its test folder (`Syntax/SyntaxTests.cs` and `Layout/LayoutTests.cs`); the system tests are
`MathMlSystemIntegrationTests.cs`, `MathMlReferenceLayoutTests.cs`, `MathMlHardeningTests.cs`, and
`MathMlGalleryTests.cs` in the root of its test project, and the original fixtures with their Chrome reference layouts
and provenance README are in `Fixtures/reference/`; they are generated by the developer script
`tools/visual-diff/update-mathml-goldens.ps1` and never in CI.

OTS items have parallel artifacts in:

- Requirements: `docs/reqstream/ots/{ots-name}.yaml` (runtime OTS) and `docs/reqstream/ots/tools/{tool-name}.yaml`
  (OTS tools), kebab-case
- Verification: `docs/verification/ots/{ots-name}.md` (runtime OTS) and `docs/verification/ots/tools/{tool-name}.md`
  (OTS tools), kebab-case

Review-sets: defined in `.reviewmark.yaml`

## References

- CanvasNet User Guide — the compiled User Guide document for this repository.
- CanvasNet Repository — the CanvasNet source repository hosted on
  GitHub.
