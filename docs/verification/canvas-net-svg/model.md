## Model Subsystem Verification Design

This document describes the subsystem-level verification strategy for the `Model` subsystem (the `SvgDocumentModel`,
`SvgStyleModel`, and `SvgFilterModel` units).

### Verification Approach

The subsystem is verified by `ModelTests.cs` in `test/DemaConsulting.CanvasNet.Svg.Tests/Model/`, which builds
documents by hand from the three units together (a gradient with stops, a filter with a merge, text with a span, a
`use`, a style) and asserts equality, inequality, and id lookup across the whole tree. The unit tests of the three
units (`SvgDocumentModelTests`, `SvgStyleModelTests`, `SvgFilterModelTests`) cover each unit in isolation. The
equality and index scenarios need no reader or writer: building the tree directly is the point. The public-API
scenarios are the consumer's view: `SvgPublicApiTests.cs` uses only public members to build a diagram, write it, read it
back, and draw it, and `SvgPublicSurfaceTests.cs` checks the published surface by reflection; these scenarios do use the
reader, the writer, and the renderer, because the subsystem's public entry points call them, and nothing is mocked.

### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None; the model is plain data
- **Isolation**: Each test builds its own documents; no shared state and no files

### Acceptance Criteria

The subsystem's verification passes when every requirement-tagged test named in this document and in the unit
verification designs (`model/svg-document-model.md`, `model/svg-style-model.md`, `model/svg-filter-model.md`) passes
on every target framework in the CI matrix.

### Test Scenarios

#### CanvasNetSvg-Model-ImmutableValueModel: Documents Compare By Content

**Tests**: `Model_Equality_IndependentlyBuiltDocuments_AreEqual`,
`Model_Equality_ChangeDeepInTree_MakesDocumentsDiffer`, `Model_StyleEquality_EqualStylesInNodes_CompareEqual`

Builds the same document twice from independent instances and asserts equality and equal hash codes; changes a stop
offset three levels down with `with` expressions and asserts the documents differ; builds two nodes with separately
constructed equal styles and asserts the nodes are equal although the style instances are not the same.

#### CanvasNetSvg-Model-DocumentIndex: Every Node Kind Is Reachable By Id

**Test**: `Model_IdIndex_ReachesStopsPrimitivesAndTextSpans`

Looks up a gradient stop, a filter primitive, and a text span by id and asserts the node kinds, and resolves a typed
filter reference and a wrongly typed one.

#### CanvasNetSvg-Model-PublicDocumentApi: The Model Is A Public API That Is Enough On Its Own

**Tests**: `SvgDocument_SaveThenParse_RoundTripsABuiltDiagram`,
`SvgDocument_Render_DrawsGradientMarkerAndTransformedGroup`,
`SvgPublicSurface_ModelNamespace_IsPublishedAndNotExperimental`, `SvgPublicSurface_Internals_StayInternal`

Builds a diagram from the node records and the helpers, writes it, reads it back to an equal document that writes the
same text, and draws a gradient, a marker, and a transformed group; asserts by reflection that the model namespace is
public and not experimental and that the reader, the writer, the renderer, and the side table are not visible outside
the assembly.

#### CanvasNetSvg-Model-LoadSideInformation: What A Load Adds Is Beside The Tree

**Tests**: `SvgDocument_Parse_ReportsDroppedContentAsDiagnostics`,
`SvgDocument_Render_MalformedGeometryOfALoadedDocument_ThrowsWhenDrawn`

Loads a document with an unknown element, a `foreignObject`, and a foreign attribute and asserts the findings with
stable codes and lines on the document, that the nodes that were kept hold no trace of them, and that a malformed
geometry attribute fails the draw of its node but not the load.
