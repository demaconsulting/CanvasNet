### SvgReader Unit Verification Design

This document describes the unit-level verification strategy for the `SvgReader` unit.

#### Verification Approach

`SvgReaderTests.cs` loads the inline corpus documents and short inline strings (wrapped in a standard root by
`SvgModelTestSupport.LoadBody`) and asserts on the typed nodes and values that come out. `SvgReaderTests.Limits.cs`
loads inputs built by repetition (100,000 elements, 100 nested groups, a 1,000,000 character attribute, a 100,000
character text run, paths of 400,000 commands) one unit under and one unit over each limit and asserts that the
exact document loads and the next one fails with the limit's message. No test measures time or memory: the bounds are
proved by the specific limit error, as the repository's testing exceptions require. The reader uses the real core
`SafeXml`, `CssColor`, and `PathBuilder`, so nothing is mocked.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None
- **Isolation**: Each test builds its own input; a write-only stream is a local test double for the argument check

#### Acceptance Criteria

A unit test run passes when every scenario below passes on every target framework in the CI matrix.

#### Test Scenarios

##### CanvasNetSvg-Serialization-SvgReader-TypedLoad: Constructs Arrive Typed

**Tests**: `SvgReader_Read_Shapes_ProducesTypedNodes`, `SvgReader_Read_PathData_NormalizesRelativeAndShorthandCommands`,
`SvgReader_Read_PathData_DrawingAfterCloseStartsNewSubpathAtStart`,
`SvgReader_Read_Transform_ComposesFunctionsOutermostFirst`, `SvgReader_Read_Transform_AllFunctionsParse`,
`SvgReader_Read_Lengths_KeepUnitsAndExpressions`, `SvgReader_Read_Structure_LoadsGroupsUsesAndMetadata`,
`SvgReader_Read_Href_PrefersPlainOverXlink`, `SvgReader_Read_Text_KeepsRunsSpansAndWhiteSpace`,
`SvgReader_Read_ImageAndBindings_KeepHrefClassAndRawBindings`,
`SvgReader_Read_PaintServersAndResources_LoadWithUnitsAndTemplates`,
`SvgReader_Read_ReferenceProperties_LoadAsTypedReferences`, `SvgReader_Read_Filters_LoadEveryPrimitiveAsTypedRecord`,
`SvgReader_Read_Turbulence_LoadsParameters`, `SvgReader_Read_PointsWithOddNumberCount_DropsTrailingNumber`,
`SvgReader_Read_RootWithoutNamespace_IsAccepted`, `SvgReader_Read_FontFamily_IsQuoteAndEscapeAware`,
`SvgReader_Read_MarkerAspectRatio_KeepsOmittedApartFromExplicitDefault`,
`SvgReader_Read_GeometryText_RecordsItsLengthApartFromEquality`,
`SvgReader_Read_ImageDeferAndLine_AreKeptAndWritten`,
`SvgReader_Read_AttributesTheModelDoesNotUse_AreListedByNamespaceAndElement`,
`SvgReader_Read_RootTransform_IsBoundAndRoundTrips`,
`SvgReader_Read_RootPreserveAspectRatio_KeepsWhetherItWasSpecified`

Loads the corpus documents and asserts node types in order, lengths with their units and expressions, composed
transform results at a probe point, absolute path commands with arcs kept, merged text runs with white space untouched,
template references, units, typed filter parameters, and raw bindings; asserts that a marker keeps an omitted
preserveAspectRatio apart from the explicit default through a write and a read, and that a path, polyline, and polygon
record the length of their source text without it taking part in equality; that the `transform` of the root is bound and
written back, that a root `preserveAspectRatio` that states the default (`xMidYMid meet`) is told apart from none and an
unreadable one, with the attribute written back for the stated default; that an image keeps its `defer` keyword and
line; and that the attributes the model did not use are listed once for each namespace and element name, with the count,
the first names, and the first line, and not for declarations, the root's version, or a dropped element.

##### CanvasNetSvg-Serialization-SvgReader-TextPath: textPath Is Modeled

**Test**: `SvgReader_Read_TextPath_IsModeledWithHrefAndOffset`

Asserts the path reference, the percentage offset, the content, that the reference resolves to a path, and that the
load produced no findings.

##### CanvasNetSvg-Serialization-SvgReader-StyleResolution: One Interned Style Per Element

**Tests**: `SvgReader_Read_EqualStyles_ShareOneInstance`,
`SvgReader_Read_PresentationProperties_EachAttributeHasATypedHome`, `SvgReader_Read_CssWideKeywords_LoadAsKinds`,
`SvgReader_Read_InvalidStyleValue_LowerTierApplies`, `SvgReader_Read_RevertKeywords_RollBackToTheUserAgentValue`,
`SvgReader_Read_FontShorthandRevert_RevertsEveryLonghand`, `SvgReader_Read_MediaRule_IsEvaluatedForTheStaticRendering`,
`SvgReader_Read_MediaRule_UsesTheSizeOfTheDocument`, `SvgReader_Read_NestedMediaRules_ApplyInSourceOrder`,
`SvgReader_Read_MediaQueryThatIsNotEvaluated_IsReported`,
`SvgReader_Read_AtRulesThatAreNotApplied_AreReportedOncePerKind`

Loads equal styles written three ways and asserts one instance; loads each of the 41 properties as an attribute and as
an inline declaration and asserts the typed value and that both spellings give equal styles; asserts `unset` follows
inheritance; asserts that `revert` and `revert-layer` (in any case) override the attribute below them and read as
`inherit` or `initial` by inheritance, leave `overflow` unspecified, and that `font: revert` reverts the five font
longhands; asserts that an invalid inline value is dropped with a finding and the attribute value remains; evaluates a
table of `@media` queries against a document of 200 by 100 (the types, `not`, `only`, and the comma, the size, aspect
ratio, orientation, resolution, color, and the preferences of a light static screen) and asserts that the rule of the
block applies exactly when the query matches, with no finding; that the size is the `viewBox`, else an absolute width
and height, else 300 by 150; that nested blocks apply in source order and a block that does not match is not read; that
a query the evaluation does not understand (range syntax, an unknown feature, a stray word) leaves its rules out and is
one finding each with the line of the `style` element; and that `@import` (also with a semicolon in its string),
`@font-face` (two of them, one finding with the count), `@keyframes`, `@supports`, and `@page` are one finding each
while `@charset` and `@namespace` are none and the rules around them apply.

##### CanvasNetSvg-Serialization-SvgReader-HardenedXml: Untrusted XML Is Refused Safely

**Tests**: `SvgReader_Read_DocumentWithDtd_ThrowsInvalidData`, `SvgReader_Read_ExternalEntity_ThrowsInvalidData`,
`SvgReader_Read_MalformedXml_ThrowsWithLocation`, `SvgReader_Read_EmptyInputOrWrongRoot_ThrowsInvalidData`,
`SvgReader_Read_NullOrUnreadableInput_ThrowsArgumentException`,
`SvgReader_Read_DocumentOverCharacterCap_ThrowsInvalidData`, `SvgReader_Read_StreamAndString_AreEqual`,
`SvgReader_Read_OversizedString_IsRefusedBeforeEncoding`, `SvgReader_Read_EndlessStream_StopsAtTheByteLimit`,
`BoundedReadStream_Read_PastLimit_ThrowsInvalidData`

Asserts `InvalidDataException` for an internal entity DOCTYPE, an external DTD (nothing is fetched), a mismatched end
tag (message names line 2), empty input, an `html` root, and a root in another namespace; asserts the argument
exceptions; asserts font-family reading honors quotes, escapes, and unquoted multi-word names; asserts a text longer
than the two budgets together (documents and image data) is refused before it is encoded (allocation measure, with
lowered budgets), that an endless stream is never read past the byte limit, and that the counting wrapper fails at its
limit.

##### CanvasNetSvg-Serialization-SvgReader-LoadBudgets: Limits Are Exact And Deterministic

**Tests**: `SvgReader_Read_ElementCount_AcceptsLimitAndRejectsOneMore`,
`SvgReader_Read_NestingDepth_AcceptsLimitAndRejectsOneMore`,
`SvgReader_Read_AttributeLength_AcceptsLimitAndRejectsOneMore`,
`SvgReader_Read_TextRunLength_AcceptsLimitAndRejectsOneMore`, `SvgReader_Read_TextMergedFromCData_IsChargedAsOneRun`,
`SvgReader_Read_GeometryWork_OverDocumentBudget_ThrowsInvalidData`,
`SvgReader_Read_NumberListOverLimit_IsDeferredFault`,
`SvgReader_Read_PointsBeyondNumberListLimit_LoadUpToTheGeometryBudget`,
`SvgValueParser_TryParsePathData_OverBudget_StopsBeforeBuildingGeometry`,
`SvgReader_Read_PathPastDocumentBudget_FailsTheLoadWithTheBudgetMessage`,
`SvgValueParser_TryParsePoints_OverBudget_StopsBeforeStoringThePoint`,
`SvgReader_Read_PointsPastDocumentBudget_FailsTheLoadWithTheBudgetMessage`,
`SvgReader_Read_HugePointsList_FailsWithTheBudgetMessageWithoutAllocatingForThePoints`,
`SvgValueParser_TryParsePoints_AffordableList_AllocatesOnlyTheExactArray`,
`SvgValueParser_TryParsePoints_SurroundingWhiteSpace_IsIgnoredAsIfTrimmed`,
`SvgReader_Read_ForeignNamespaceAttributeOverLimit_ThrowsInvalidData`

For each limit loads the document exactly at the limit and asserts it loads, then one over and asserts the message names
the limit; asserts two paths of 400,000 commands load and three do not; asserts a 10,001 number list is a fault; asserts
path parsing stops before building geometry the remaining budget cannot afford and that a path past the document budget
fails the load; asserts that four polygons of 245,000 points load and a fifth fails the load with the budget message,
that counting a 245,000-point list against a budget of 10 allocates under 4 KB (nothing is stored for points the budget
cannot afford, and no trimmed copy of the text is made), that parsing an affordable list of 100,000 points allocates
no more than its exact array (8 bytes a point, no list growth), and that surrounding white space (including a no-break
space) is ignored while a leading comma or an interior no-break space is malformed, as when the text was trimmed.

##### CanvasNetSvg-Serialization-SvgReader-ImageDataBudget: Embedded Pictures Have A Budget Of Their Own

**Tests** (`SvgReaderTests.ImageData.cs`): `SvgReader_Read_EmbeddedPictureOverTheDocumentBudget_IsReadAndDrawn`,
`SvgReader_Read_ContentOverTheDocumentBudget_IsRefusedWhateverTheImageData`,
`SvgReader_Read_ImageDataBudget_AcceptsLimitAndRejectsOneMore`,
`SvgReader_Read_ManySmallDataUris_SumAgainstTheImageBudget`,
`SvgReader_Read_HugeNonImageAttributeAndOversizedStream_FailDeterministically`,
`SvgReader_Read_NonAsciiText_IsCountedInCharacters`

A PNG of noise whose data URI is about 8 million characters (more than the document budget) in an `image` loads, is a
`Data` link of that length, and is drawn by the codec. A comment of 6,000,000 characters fails with the document budget
message alone and beside a picture of 1,000,000 characters (the picture does not pay for it). With the budgets lowered
(`SvgReadLimits`) a picture of exactly the image budget loads and one character more fails naming the budget, a value
with leading white space and an upper case scheme counts as a data URI, 99 pictures of 100 characters load under a
budget of 9,999 and 100 fail with the same message every time, an attribute of 2,000,000 characters that is not a data
URI fails the attribute limit (it is not image data), a stream over four bytes for each document character plus one for
each image character fails at that byte count, a text over both budgets together is refused before it is encoded, and
600 two-byte characters under a document budget of 1,000 characters load (characters are counted, not bytes, also with a
byte order mark).

##### CanvasNetSvg-Serialization-SvgReader-DeferredFaults: Bad Attributes Do Not Fail The Load

**Tests**: `SvgReader_Read_MalformedGeometry_IsDeferredFaultNotException`,
`SvgReader_Read_MalformedTransformAndPath_AreDeferredFaults`,
`SvgReader_Read_RootViewBoxAndSize_FollowTheirErrorClasses`, `SvgReader_Read_TolerantAttributes_FallBackWithDiagnostic`,
`SvgReader_Read_NonFiniteNumbers_AreRejectedAsMalformed`, `SvgReader_Read_CoordinateBeyondBound_IsDeferredFault`

Asserts the fault text and the unchanged neighbors for a bad rectangle and for an unreferenced bad circle in `defs`;
asserts the fault of each malformed transform and path; asserts the root view box is a fault and the root width a
finding; asserts tolerant attributes of gradients and filters fall back with at least six findings; asserts `1e999` and
`NaN` are faults and `1.5e2` is 150.

##### CanvasNetSvg-Serialization-SvgReader-DroppedContent: Unrepresented Content Is Reported

**Tests**: `SvgReader_Read_UnknownElement_DroppedWithDiagnosticAndTombstone`,
`SvgReader_Read_ForeignObjectAndForeignNamespace_AreHandledDistinctly`,
`SvgReader_Read_MisplacedAndIgnoredElements_AreDroppedAsDocumented`,
`SvgReader_Read_UnsupportedElementsInContainers_AreReported`,
`SvgReader_Read_UseWithExternalHref_DroppedWithDiagnostic`, `SvgReader_Read_ManyFindings_AreCappedAndFlaggedTruncated`,
`SvgReader_Read_DroppedChildren_AreAlwaysReported`

Asserts the finding code, element, and line and the tombstone text count for an unknown element; asserts a
`foreignObject` is a tombstone with an `svg-unsupported-element` finding and a foreign-namespace element its own
finding; asserts misplaced stops, primitives, and a rectangle inside text are findings, that metadata, script, and
animation elements are `svg-unsupported-element` findings (also inside text, a group, a gradient, and a filter), and
that title, desc, and style are silent; asserts an external `use` href is dropped with a finding; asserts 1,500 findings
are capped at 1,000 with the flag set; asserts every dropped child of a gradient, stop, filter, merge, transfer, light,
and leaf element is reported (foreign-namespace and stray alike).
