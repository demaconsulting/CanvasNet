### SvgDocumentModel Unit Verification Design

This document describes the unit-level verification strategy for the `SvgDocumentModel` unit.

#### Verification Approach

Four test classes in `test/DemaConsulting.CanvasNet.Svg.Tests/Model/` cover the unit:

- `SvgDocumentModelTests.cs` builds nodes and documents directly with object initializers (nothing is read from a file
  or parsed) and tests the internals: the immutable list, path data equality and conversion, `with` copies, hrefs, the
  id index, and the defaults. The unit uses the real core `PathBuilder` (a sibling in-house unit), so nothing is mocked.
- `SvgDocumentApiTests.cs` tests the entry points and the construction helpers: `SvgFactory`, `SvgPathBuilder`,
  `SvgPaint.Parse`, the implicit `double` to `SvgLength` conversion, `SvgFactory.Share`, save and load as text, stream,
  and file, rendering, and the document walks.
- `SvgPublicApiTests.cs` is the consumer's view: it uses **only public members** to build a diagram (a gradient, a
  marker, a group with a transform, shapes, a path, text), write it, read it back, compare the models, and draw both,
  so it proves the public API is enough for the whole path from construction to pixels.
- `SvgPublicSurfaceTests.cs` reads the assembly through reflection: the model namespace is public and not experimental,
  the reader, binder, renderer, writer, limits, list, keyword tables, and side table stay internal, the public records
  have no mutable member, and every node is sealed or an abstract base with no accessible constructor. The API baseline
  (`PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt`) is checked by the build itself, which fails on a public
  member that is not listed.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None
- **Isolation**: Each test builds its own values; the file round trip uses a unique temporary file that the test deletes

#### Acceptance Criteria

A unit test run passes when every scenario below passes on every target framework in the CI matrix.

#### Test Scenarios

##### CanvasNetSvg-Model-SvgDocumentModel-ValueEquality: Records Compare By Content

**Tests**: `SvgList_Equals_SameElements_AreEqualWithSameHash`,
`SvgPathData_Equals_SameCommands_AreEqualAndDifferentAreNot`,
`SvgPathData_Equals_CurvesArcsAndClose_CompareEveryField`,
`SvgNode_With_ChangesCopyOnly_AndEqualContentIsEqual`,
`SvgNode_With_LeavesTheOriginalUnchanged_AndEqualContentIsEqual`, `SvgValues_Defaults_AreSpecDefaults`

Compares equal and different lists; compares path data built twice, with a curve, an arc, and a close against variants
that differ in the large-arc flag and in closing, and rejects a null argument; changes one property with `with` and
asserts the original is untouched; asserts the default aspect ratio and unit-less lengths.

##### CanvasNetSvg-Model-SvgDocumentModel-ImmutableLists: Lists Are Copies That Compare By Content

**Tests**: `SvgList_Empty_NullAndEmptyInput_AreTheSharedEmptyList`,
`SvgList_Access_ExposesElementsInOrder_AndListPropertiesCompareByContent`,
`SvgContainer_Children_CompareByContentAndAreCopiedFromTheCaller`

Asserts that no list, an empty list, and the shared empty list are one value; that the elements read in order; that two
nodes whose list properties were set from different collection types are equal; and that changing the list a caller
kept after building a container does not change the container.

##### CanvasNetSvg-Model-SvgDocumentModel-IdIndex: The Index Finds The First Node Of An Id

**Tests**: `SvgDocument_FindAndResolve_FirstIdWinsAndWrongTypeIsNull`, `SvgDocument_Equals_ComparesRootNotDiagnostics`,
`SvgDocument_Descendants_VisitsInDocumentOrder_AndFindsParents`,
`SvgNode_DescendantsAndSelf_DeepTree_DoesNotOverflowTheStack`

Builds a tree with a duplicated id and asserts the first node is returned, that a typed reference resolves to its
node, to `null` for a node of another kind, and to `null` for a missing id; asserts two documents with the same root and
different findings are equal, and that a null root is rejected; walks a tree and asserts the document order and the
parents; walks a very deep tree without overflowing the stack.

##### CanvasNetSvg-Model-SvgDocumentModel-HrefClassification: Hrefs Are Classified, Not Loaded

**Test**: `SvgHref_Parse_ClassifiesFragmentDataAndExternal`

Parses a fragment (with surrounding white space), a data URI in upper case, and a file name, and asserts the kind and
the trimmed text.

##### CanvasNetSvg-Model-SvgDocumentModel-PublicSurface: The Model Is A Public, Immutable API

**Tests**: `SvgPublicSurface_ModelNamespace_IsPublishedAndNotExperimental`,
`SvgPublicSurface_Internals_StayInternal`, `SvgPublicSurface_ModelTypes_AreImmutableValues`,
`SvgPublicSurface_NodeTypes_AreSealedOrAbstractRecords`

Asserts by reflection that the document, the nodes, the style, the values, the path data, and the helpers are public and
carry no experimental or obsolete attribute; that each internal type listed (the side table, the list, the keyword
tables, the reader, the writer, the binder, the style builder, the style pool, the limits, and the renderer) is not
visible outside the assembly; that no public type has a public field or a set accessor that is not an `init` accessor;
and that every node is a sealed record or an abstract base that cannot be derived from outside the assembly.

##### CanvasNetSvg-Model-SvgDocumentModel-BuildSaveLoadRender: A Document Can Be Built, Written, Read, And Drawn

**Tests**: `SvgDocument_SaveThenParse_RoundTripsABuiltDiagram`, `SvgDocument_SaveThenParse_KeepsPathCommands`,
`SvgDocument_Render_DrawsGradientMarkerAndTransformedGroup`,
`SvgDocument_Render_LoadedDocumentDrawsTheSamePixelsAsTheBuiltOne`, `SvgDocument_Parse_MalformedDocument_Throws`,
`SvgDocument_SaveAndLoad_RoundTripsTextStreamAndFile`, `SvgDocument_Load_InvalidInput_Throws`,
`SvgDocument_Render_DrawsTheDocumentFittedToTheSurface`, `SvgDocument_RenderOnto_KeepsExistingPixelsUnderTheDrawing`,
`SvgDocument_Render_InvalidSize_Throws`

Builds a diagram with the public API only and asserts that the reloaded document equals it, that writing it again gives
the same text, and that the path commands read back as built (relative and absolute as written); draws it and asserts
the gradient from red to blue, the marker at the end of the line, and the transformed group, and that the loaded
document draws the same pixels as the built one; asserts that saving and loading through text, a stream, and a file
agree, that a malformed document and a bad argument throw the documented exceptions, that a document is fitted to the
surface, that `RenderOnto` leaves earlier pixels under the drawing, and that an invalid surface size throws.

##### CanvasNetSvg-Model-SvgDocumentModel-ConstructionHelpers: Helpers Build Common Nodes

**Tests**: `SvgFactory_Document_SizesRootAndViewBox`, `SvgFactory_Style_SpecifiesOnlyGivenProperties`,
`SvgFactory_Transforms_ComposeLikeTheSvgTransformList`, `SvgLength_ImplicitConversion_FromDouble_IsUserUnits`,
`SvgPaint_Parse_ReadsEachKindOfPaint`, `SvgPathBuilder_Build_KeepsTheCommandsAsWritten`,
`SvgFactory_Share_EqualStyles_ShareOneInstance`

Asserts the root size and view box of a factory document, that a factory style specifies only the properties it is
given, that the translate, scale, and rotate helpers compose as an SVG transform list does, that a number converts to a
length in user units, that paint text parses to each paint kind and an invalid text does not, that the path builder
keeps its commands, and that `SvgFactory.Share` returns one instance for equal styles (the empty style stays the shared
empty singleton) and rejects a null style.

##### CanvasNetSvg-Model-SvgDocumentModel-ReadBudgets: A Caller Can Bound A Load

**Tests**: `SvgDocument_Parse_OverACallerBudget_FailsNamingTheBudget`,
`SvgReadOptions_Budgets_CanOnlyBeTightened_AndTheCodecHonorsThem`

For each budget (elements, depth, attribute length, image data, geometry work, document characters) loads a document
that is within the default budgets through `Parse` and asserts that, with that one budget tightened, `Parse`, `Load`
of a stream, and `Load` of a file all throw `InvalidDataException` with the same message that names the budget; asserts
that a zero budget and a budget above the ceiling throw `ArgumentOutOfRangeException`, that the defaults are the
ceilings, and that `SvgCodec` honors `SvgLoadOptions.ReadOptions`.

##### CanvasNetSvg-Model-SvgDocumentModel-AdditiveEvolution: Unknown Content Is Dropped, And The Surface Can Grow

**Tests**: `SvgReader_Read_UnknownElement_DroppedWithDiagnostic`,
`SvgPublicSurface_NodeTypes_AreSealedOrAbstractRecords`

Loads an unknown element and asserts it is dropped with the `svg-unknown-element` finding; asserts that every node is
a sealed record or an abstract record with no accessible constructor, so that a new node kind derives from the same
base without changing an existing type. That children are typed as `SvgNode` and that there is no exhaustive-switch
helper are properties of the signatures, which the API baseline guards.

##### CanvasNetSvg-Model-SvgDocumentModel-LoadDiagnostics: A Load Keeps Its Findings Beside The Tree

**Tests**: `SvgDocument_Parse_ReportsDroppedContentAsDiagnostics`,
`SvgDocument_Render_MalformedGeometryOfALoadedDocument_ThrowsWhenDrawn`,
`SvgDocument_Equals_ComparesRootNotDiagnostics`, `SvgReader_Read_MalformedGeometry_IsDeferredFaultNotException`,
`SvgReader_Read_ImageDeferAndLine_AreKeptAndWritten`, `SvgReader_Read_ImageAndBindings_KeepHrefClassAndRawBindings`,
`SvgReader_Read_UnknownElement_DroppedWithDiagnostic`,
`SvgReader_Read_ForeignObjectAndForeignNamespace_AreHandledDistinctly`

Loads a document with an unknown element, a `foreignObject`, and a foreign attribute and asserts the stable codes, the
lines, and the dropped attribute group; loads a document with a malformed geometry attribute, asserts that the load
succeeds and that drawing the node throws; asserts that the deferred fault, the source line of an image, and the
position bindings are in the side table of the document and not on a node (the reader unit scenarios), and that findings
take no part in equality.

##### CanvasNetSvg-Model-SvgDocumentModel-PathData: Path Data Is Kept As Written

**Tests**: `SvgPathData_Equals_SameCommands_AreEqualAndDifferentAreNot`,
`SvgPathData_Equals_CurvesArcsAndClose_CompareEveryField`, `SvgPathData_ToPath_ResolvesRelativeAndShorthandCommands`,
`SvgPathBuilder_Build_KeepsTheCommandsAsWritten`, `SvgDocument_SaveThenParse_KeepsPathCommands`

Parses relative commands with shorthand lines and a close and asserts that the text reads back as written, that the
first command is relative, and that the converted geometry is absolute with the expected start, end point, and
closed flag; builds the same path with the builder and asserts the commands; asserts that a write and a read keep the
relative and absolute commands.

##### CanvasNetSvg-Model-SvgDocumentModel-NumericType: Numbers Are Floats, Narrowed Once

**Tests**: `SvgLength_ImplicitConversion_FromDouble_IsUserUnits`, `SvgFactory_Style_SpecifiesOnlyGivenProperties`,
`SvgFactory_Document_SizesRootAndViewBox`,
`SvgModelRenderer_Render_UnitLengthAtTheMagnitudeLimit_AcceptsAndRejectsExactly`

Assigns `double` values to lengths and passes them to the factory and asserts the `float` values that result;
renders lengths on each side of the 1,000,000 user unit limit and asserts that the ones at or under it render and the
ones over it are rejected with the magnitude message.
