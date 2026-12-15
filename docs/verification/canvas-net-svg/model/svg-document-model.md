### SvgDocumentModel Unit Verification Design

This document describes the unit-level verification strategy for the `SvgDocumentModel` unit.

#### Verification Approach

`SvgDocumentModelTests.cs` builds nodes and documents directly with object initializers; nothing is read from a file or
parsed. Equality tests build two instances independently and compare them; the path tests build `Geometry.Path`
values with `PathBuilder`. The unit uses the real core `PathBuilder` (a sibling in-house unit), so nothing is mocked.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None
- **Isolation**: Each test builds its own values

#### Acceptance Criteria

A unit test run passes when every scenario below passes on every target framework in the CI matrix.

#### Test Scenarios

##### CanvasNetSvg-Model-SvgDocumentModel-ValueEquality: Records And Arrays Compare By Content

**Tests**: `EquatableArray_Equals_SameElements_AreEqualWithSameHash`, `EquatableArray_Empty_DefaultAndEmptyArray_AreEqual`,
`EquatableArray_Access_ExposesElementsInOrder`, `SvgPathData_Equals_SameGeometry_AreEqualAndDifferentAreNot`,
`SvgPathData_Equals_CurvesArcsAndClose_CompareEveryField`, `SvgNode_With_ChangesCopyOnly_AndEqualContentIsEqual`,
`SvgTag_Equals_IgnoresValue`, `SvgOpaqueElement_Equals_ComparesNameAndTextLength`, `SvgValues_Defaults_AreSpecDefaults`

Compares equal and different arrays (including `default` and an empty array, and a null argument); compares paths
built twice, a path with a curve, an arc and a close against variants that differ in the large-arc flag and in
closing; changes one property with `with` and asserts the original is untouched; gives two nodes different tags and
asserts equality; asserts the default aspect ratio and unit-less lengths.

##### CanvasNetSvg-Model-SvgDocumentModel-IdIndex: The Index Finds The First Node Of An Id

**Tests**: `SvgDocument_FindAndResolve_FirstIdWinsAndWrongTypeIsNull`, `SvgDocument_Equals_ComparesRootNotDiagnostics`

Builds a tree with a duplicated id and asserts the first node is returned, that a typed reference resolves to its
node, to `null` for a node of another kind, and to `null` for a missing id; asserts two documents with the same root and
different findings are equal, and that a null root is rejected.

##### CanvasNetSvg-Model-SvgDocumentModel-HrefClassification: Hrefs Are Classified, Not Loaded

**Test**: `SvgHref_Parse_ClassifiesFragmentDataAndExternal`

Parses a fragment (with surrounding white space), a data URI in upper case, and a file name, and asserts the kind and the
trimmed text.
