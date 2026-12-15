## Model Subsystem Verification Design

This document describes the subsystem-level verification strategy for the `Model` subsystem (the `SvgDocumentModel`,
`SvgStyleModel`, and `SvgFilterModel` units).

### Verification Approach

The subsystem is verified by `ModelTests.cs` in `test/DemaConsulting.CanvasNet.Svg.Tests/Model/`, which builds
documents by hand from the three units together (a gradient with stops, a filter with a merge, text with a span, a
`use`, a style) and asserts equality, inequality, and id lookup across the whole tree. The unit tests of the three
units (`SvgDocumentModelTests`, `SvgStyleModelTests`, `SvgFilterModelTests`) cover each unit in isolation. The
subsystem needs no reader or writer: building the tree directly is the point.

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

**Tests**: `Model_Equality_IndependentlyBuiltDocuments_AreEqual`, `Model_Equality_ChangeDeepInTree_MakesDocumentsDiffer`,
`Model_StyleEquality_EqualStylesInNodes_CompareEqual`

Builds the same document twice from independent instances and asserts equality and equal hash codes; changes a stop
offset three levels down with `with` expressions and asserts the documents differ; builds two nodes with separately
constructed equal styles and asserts the nodes are equal although the style instances are not the same.

#### CanvasNetSvg-Model-DocumentIndex: Every Node Kind Is Reachable By Id

**Test**: `Model_IdIndex_ReachesStopsPrimitivesAndTextSpans`

Looks up a gradient stop, a filter primitive, and a text span by id and asserts the node kinds, and resolves a typed
filter reference and a wrongly typed one.
