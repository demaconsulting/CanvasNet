### FeatureCatalog Unit Verification Design

This document describes the unit-level verification strategy for the `FeatureCatalog` unit in the
`DemaConsulting.CanvasNet.VegaLite.SpecModel` namespace: the internal static `FeatureCatalog` class (`Visit`,
`IsRemoteDataUrl`, and `LocalPathOfFileUri`), the `FeatureReport` record, and the `FeatureReportKind` enumeration. The
catalog walks a parsed
specification tree and reports every recognized construct that this release does not draw, each with a stable
lower-case `vl-*` identifier, a message, the JSON pointer, and the one-based line and column of the construct, plus the
warnings about the schema version and empty data.

#### Verification Approach

The unit is verified by parsing small, original specification strings with the real `SpecParser` and asserting on the
list of reports returned by `Visit`: the identifier, the pointer, and the kind of each report, in document order. The
assertions are written as lists of `(identifier, pointer)` pairs so that the whole expected output of a specification
is visible in the test; the expected lists are derived by hand from the identifier table in the design (the supported
subset is the complement of what is reported). Constructs that are supported or silently ignored (for example the
`tooltip` and `href` channels, an unknown channel that the parser already warns about, `bind` in a parameter) are
asserted to produce no report, so that a feature which becomes supported in a later release has to change a test. The
unit's dependencies are the parser's tree types, including the compiled expressions of the tree (the catalog reports
the unsupported constructs that they list), so no mocking or stubbing is required; the internal types
are reached through the test assembly's `InternalsVisibleTo` access.

Several scenarios are xUnit theories whose data rows cover each form (every mark type, every autosize type, every
schema version, every URL shape); this document lists each test method once. The shared helper `Visit` in
`FeatureCatalogTests` parses a specification and returns the reports as `(identifier, pointer)` pairs; the Phase 8
class `FeatureCatalogTimeTests` has its own `Visit` and `VisitView` helpers of the same kind.

Unit tests reside in `FeatureCatalogTests.cs`, `FeatureCatalogTimeTests.cs`, `FeatureCatalogLayerTests.cs` (the layer
scenarios of Phase 10), and `FeatureCatalogCompositeTests.cs` (the composite mark scenarios of Phase 10, with the two
configuration-default tests of the composite marks), and `FeatureCatalogLabelExprAndOffsetTests.cs` (the label
expressions and the offset channels) within the `DemaConsulting.CanvasNet.VegaLite.Tests` project, in the `SpecModel`
folder; the test of the channels that a mark does not draw is in `MarkChannelGatingTests.cs` in the `Scales` folder,
which owns the support table that the catalog follows. Time is supported since Phase 8, so the tests of the earlier
phases that asserted that a temporal field, a time unit, a custom date format, the `timeUnit` transform, or a time
predicate was reported were changed to assert that nothing is reported (the identifiers that were retired are asserted
absent), and the expression tests that used `datetime` and `timeFormat` as an example of an unsupported function now use
`geoArea` and `gradient`, which are still outside the function table.

The line, area, trail, text, and arc marks are drawn since Phase 9, so the tests that used one of them as the
example of an unsupported mark were migrated: the sentinel of the unsupported mark is now `geoshape` (with
`longitude` for the channel that no mark draws, reported as `vl-channel-geo`), and `image` (which stays unsupported)
replaces `text` where a second unsupported mark is needed. The migrated assertions are the `geoshape` and the
`longitude` and `latitude` of the stable-identifier specification, the mark list of the mark theory (`arc`, `area`,
`line`, `text`, and `trail` are silent), the nested marks of the composition test (`geoshape` and `image`), and the
mark of the document-order test; the test that listed `vl-channel-detail` and `vl-channel-order` among the reported
channels no longer does, because every mark accepts those two. The new tests of the phase are the
`FeatureCatalog_Report_` tests, whose expected values are lists of identifiers and pointers (and kinds) written by hand
from the identifier table: they assert the whole report of each mark, channel, and property, and that what the renderer
draws is silent.

The statistical transforms are computed since Phase 13, so the tests that used `regression`, `loess`, `density`,
`quantile`, or `extent` as the example of an unsupported transform were migrated: the sentinel of an unsupported
transform is now a `lookup` from a parameter (`vl-transform-lookup-param`) and, where the identifier list of the
stable-identifier specification needed one, the `projection` (`vl-projection`); the tests of the old reports assert that
nothing is reported (the identifiers `vl-transform-regression`, `-loess`, `-density`, `-quantile`, `-extent`, and
`vl-transform-pivot-op` are retired and asserted absent). The warning `vl-param-extent-static` is produced by the
`ExpressionReferenceFolder` and verified with it (see *ExpressionReferenceFolder Unit Verification Design*).

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None required
- **Isolation**: Each test parses its own source strings; no files are read

#### Acceptance Criteria

A unit-level test run passes when every scenario below passes without error or exception beyond those explicitly
asserted. Any missing report, extra report, wrong identifier, wrong pointer, wrong line or column, wrong kind, or
wrong order constitutes a failure.

#### Unit-Level Test Scenarios

##### Supported Specification Has No Reports

**Tests**: `FeatureCatalogTests.FeatureCatalog_Visit_SupportedSpecificationHasNoReports`

Asserts that an original specification that uses only supported constructs (a title with subtitle and anchor, a fixed
width and a `step` height, padding, autosize `pad`, a background, inline data, a `bar` mark with a color, a band scale
with padding, axis labels with an angle and no title, a descending sort, a linear scale with `zero`, `nice`, an
explicit domain and range, an axis with a tick count and a format, value and datum channels, legends switched off,
a `null` scale, and the silently ignored `tooltip`, `href`, `description`, and `key` channels) produces no reports
at all.

##### Recognized Unsupported Constructs Return Stable Identifiers

**Tests**: `FeatureCatalogTests.FeatureCatalog_Visit_RecognizedUnsupportedPropertiesReturnsStableIds`,
`FeatureCatalogTests.FeatureCatalog_Visit_ReportsAreInDocumentOrder`,
`FeatureCatalogTests.FeatureCatalog_Visit_MarkReportCarriesLineAndColumn`

Asserts that one original specification that deliberately uses a version 4 schema, an expression title (a static site
that is evaluated once, so it is silent), autosize `fit` (silent since Phase 11), a variable and a selection parameter,
a projection, file data with a `csv` format and a `parse` map that holds a custom date format and a plain `number`,
three transforms (`calculate`, `filter`, `regression`; only `regression` is reported, since Phase 11 the other two are
computed for the drawn root view), a `geoshape` mark, a temporal `x` with a time unit (supported, so it is silent), a
`y` with aggregate, bin, stack, sort, and condition, a color with `bin` (supported, so it is silent), a log scale on a
nominal field with a scheme (which cannot use the type, so it is the warning `vl-scale-type-ignored`), a legend with
`encode`, a `longitude` and a `latitude` channel yields exactly eleven reports whose `(identifier, pointer)` list is
asserted in document order (for example `vl-encoding-condition` at `/encoding/y/condition` and `vl-mark-geoshape` at
`/mark`; the custom date format at `/data/format/parse/d`, the temporal type and time unit of `x` (`vl-type-temporal`
and `vl-encoding-timeunit` of the earlier phases, now retired), the local file, the plain `number`, the variable
parameter of the root view, the expression strings of the `calculate` and `filter` transforms, and the `aggregate`,
`bin`, `stack`, and `sort` of `y` are silent, and no `vl-expr-calculate`, `vl-expr-filter`, `vl-param-variable`,
`vl-encoding-aggregate`, `vl-encoding-stack`, or `vl-encoding-sort` is produced for them), that the schema version, the
ignored sort, and the ignored scale type are the only warnings while every other report is an unsupported feature, that
all carry a file, line, column, and message (the schema report is at line 2, column 14), and that the supported
`tooltip` channel is absent; that reports are sorted by position in the text and not by the order in which the
constructs are visited (an encoding written before the mark, a nested view before the parent's later properties); and
that the location of a mark report is the value of the `mark` property, with its line and column.

##### Marks And Channels

**Tests**: `FeatureCatalogTests.FeatureCatalog_Visit_UnsupportedMarkReportsMarkId`,
`FeatureCatalogTests.FeatureCatalog_Visit_ChannelsReportExceptSupportedAndIgnored`,
`FeatureCatalogTests.FeatureCatalog_Visit_ShapeAngleAndDashChannelsAreReportedForMarksThatDoNotDrawThem`,
`FeatureCatalogTests.FeatureCatalog_Visit_UnknownChannelIsNotReported`,
`MarkChannelGatingTests.FeatureCatalog_Visit_ReportsChannelsThatTheMarkDoesNotDraw`,
`MarkChannelGatingTests.FeatureCatalog_Visit_ShapeOfAPathMarkWithAPointOverlayIsNotReported`,
`MarkChannelGatingTests.FeatureCatalog_Visit_ReportsFollowTheEffectiveConfiguration`,
`MarkChannelGatingTests.FeatureCatalog_Visit_VisitsTheDefinitionOfAChannelThatAnOverlayDraws`

Asserts, as a theory over seventeen mark types, that `bar`, `rect`, `point`, `circle`, `square`, `rule`, `tick`, `arc`,
`area`, `line`, `text`, `trail`, `boxplot`, `errorbar`, and `errorband` are silent (written as a string and as a
definition, in two layers; the composite marks are drawn since Phase 10 and `vl-mark-boxplot`, `vl-mark-errorbar`, and
`vl-mark-errorband` are asserted absent) and that `image` and `geoshape` each report `vl-mark-<type>` at the mark; that
on a `point` mark every channel except `x`, `y`, `theta`, `radius`, `theta2`, `radius2`, `text`, `color`, `fill`,
`stroke`, `size`, `opacity`, `shape`, `strokeWidth`, `strokeDash`, `fillOpacity`, `strokeOpacity`, and `angle` reports
`vl-channel-<name>` (the test shows `x2`, `text`, and `row`, while the geographic `longitude` and `latitude2` share the
one identifier `vl-channel-geo`; `xOffset` is a supported channel, whose report is `vl-offset-position` when it has no
nominal or ordinal `x` (or temporal `x` with a supported time unit)) while `tooltip`, `href`, `description`, and `key`
are accepted silently, and so are `detail` and `order` (every mark accepts them, so neither identifier exists any more),
with the exception of the secondary position channels, which are reported when the mark cannot draw the range (see the
encoding rules below), as the `x2` of a point mark shows; that, as a theory over nine marks and channels, `shape` is
silent for a `point` and reported with its own identifier (and ignored) for a `circle` or a `bar`, `angle` is silent for
a `point` and a `square` and reported for a `tick`, and `strokeDash` is silent for a `bar` and a `rule` and reported for
a `rect`; that an unknown channel name is not reported again by the catalog (the parser warns about it once); and that
the channels that a mark does not draw are reported at the channel and ignored, by the table of the marks that draw each
channel: a `size` on an `area` (a field) or on an `arc` (a value) reports `vl-channel-size`, a `strokeDash` on a
`trail`, on a `text`, and on an `area` reports `vl-channel-strokedash`, a `shape` on a `line` with `point: false` (the
overlay off) reports `vl-channel-shape` and an `angle` on a `line` reports `vl-channel-angle` (with a message that says
that only a point overlay would draw it, when the line has one), while a `shape` on a `line`, `trail`, `rule`, or `area`
that has a point overlay (`point` true, an object, or `"transparent"`, an `area` with a `line` overlay, the
`config.line.point` of the specification, or no `point` at all, which the shape switches on) is silent, and a `shape` on
a `bar` or an `arc` is reported (`FeatureCatalog_Visit_ShapeOfAPathMarkWithAPointOverlayIsNotReported`); the drawn
channels are silent (a `size` and a `strokeDash` on a `line`, a `size` and an `angle` on a `text`, a `size` on a
`trail`, a `size` and a `strokeDash` on a `bar`, and a `size` on a `rect`, which is the long-standing exception that the
catalog does not report). The overlay of an area is counted too: a size or a dash on an area with a `line` overlay names
the line overlay, with both overlays "point and line overlays", and a trail or an area without overlay says that the
channel is ignored. With the effective configuration (`FeatureCatalog.Visit(tree, config)`, with the caller's
`config.line.point` or `config.area.line`) the messages follow what is drawn, the specification alone reports the
channels as ignored, and a shape is silent either way (`FeatureCatalog_Visit_ReportsFollowTheEffectiveConfiguration`).
The definition of a channel that an overlay draws is still visited (a custom shape path of a shape, or the unsupported
`bin` of an angle, is reported with the channel's own identifier), while that of a channel that nothing draws is not
(`FeatureCatalog_Visit_VisitsTheDefinitionOfAChannelThatAnOverlayDraws`).

##### Data

**Tests**: `FeatureCatalogTests.FeatureCatalog_Visit_RemoteUrlsRemainVlDataRemoteUrl`,
`FeatureCatalogTests.FeatureCatalog_IsRemoteDataUrl_ClassifiesUrls`,
`FeatureCatalogTests.FeatureCatalog_LocalPathOfFileUri_ReturnsThePathOfAUriWithoutHost`,
`FeatureCatalogTests.FeatureCatalog_Visit_LocalUrlsAndPhase4FormatsAreSupported`,
`FeatureCatalogTests.FeatureCatalog_Visit_CustomDateFormatIsSupportedAndReportsNothing`,
`FeatureCatalogTests.FeatureCatalog_Visit_DataSourcesReportTheirOwnIdentifiers`

Asserts that remote data (a scheme other than a local `file:` URI, a `file:` URI with a host, and a network path)
reports `vl-data-remote-url` at the data object, never as a warning, and that a local path (relative, absolute, a drive
path, or a `file:` URI without a host) reports nothing; that, as a theory, `http`, upper-case `HTTPS`, `data`,
`javascript`, and `ftp` URLs, a `file:` URI with a host (`FILE://host/...` and `file://localhost/...`), a
protocol-relative path, a UNC path, and a URL with leading blanks are remote on every host operating system, while
`file:///` and `file:/` URIs, a drive letter path (`C:\`, `C:name`, and `d:/`), a Unix absolute path (`/etc/hosts`,
`/`, also with leading blanks), a backslash-rooted path, `a.csv`, `data/a.csv`, `../a.csv`, `a b.csv`, the empty
string, and `1:2.csv` are local; that the local path of a `file:` URI without a host is its percent-decoded path (also
with leading blanks), while a URI with a host, a relative path, and a plain path have none; that local urls, the csv,
tsv, dsv, and json format types
(with a delimiter, a `property` path, and `parse` maps of `date`, `number`, `boolean`, and `string`, `"auto"`, and
`null`), a named dataset, and a sequence are supported and report nothing, so that strict mode accepts them; that a
custom date format of a parse map (`date:'...'`, `utc:'...'`) is supported (the data stage applies it), so the catalog
reports nothing for it and the retired identifier `vl-data-parse-date-format` never appears, which means that strict
mode does not stop at it; and that empty or sourceless inline data warns with `vl-data-empty` while the recognized
sources that are not read have their own identifiers (`vl-data-values-text` for text values or a referenced text
dataset, and `vl-data-geo` for object values, `sphere`, a `topojson` format, or a referenced object dataset) and a
referenced array dataset is silent. The retired identifiers (`vl-data-file`, `vl-data-named`, `vl-data-sequence`,
`vl-data-parse`, `vl-data-format-<type>`, and `vl-data-property`) are not produced for any of these.

##### Schema Version

**Tests**: `FeatureCatalogTests.FeatureCatalog_Visit_SchemaVersionWarnsOutsideFiveAndSix`

Asserts as a theory that schema URLs for versions 5, 6, and 5.17.0 are silent and that version 4, version 7, and a
URL that is not a Vega-Lite schema produce a `vl-schema-version` warning at `/$schema`.

##### Encoding, Scale, And Axis Rules

**Tests**: `FeatureCatalogTests.FeatureCatalog_Visit_EncodingPropertiesReportOnlyWhenTheyChangeTheChart`,
`FeatureCatalogTests.FeatureCatalog_Visit_ImplicitBarStackIsNotReported`,
`FeatureCatalogTests.FeatureCatalog_Visit_OrderChannelIsAcceptedForEveryMark`,
`FeatureCatalogTests.FeatureCatalog_Visit_SecondaryPositionChannelsAreAcceptedForRanges`,
`FeatureCatalogTests.FeatureCatalog_Visit_StackOnANonLinearScaleIsReported`,
`FeatureCatalogTests.FeatureCatalog_Visit_ScaleTypesAndPropertiesReportOutsideTheSupportedSubset`,
`FeatureCatalogTests.FeatureCatalog_Visit_LogPowSqrtAndSymlogScalesAreSupported`,
`FeatureCatalogTests.FeatureCatalog_Visit_BinOnScaleChannelsAndTheBinOrdinalScaleAreSupported`,
`FeatureCatalogTests.FeatureCatalog_Visit_ContinuousColorsAndSchemesAreSupported`,
`FeatureCatalogTests.FeatureCatalog_Visit_CubehelixInterpolationIsNotReported`,
`FeatureCatalogTests.FeatureCatalog_Visit_InvalidPathShapesAreReported`,
`FeatureCatalogTests.FeatureCatalog_Visit_ShapeAngleAndDashChannelsAreReportedForMarksThatDoNotDrawThem`,
`FeatureCatalogTests.FeatureCatalog_Visit_ScaleTypeIgnoredWarnsAboutTypesThatCannotBeUsed`,
`FeatureCatalogTests.FeatureCatalog_Visit_SchemeNamesAreNotReported`,
`FeatureCatalogTests.FeatureCatalog_Visit_AxisPropertiesReportOnlyTheUnsupportedOnes`

Asserts that the encoding identifiers that remain (`vl-encoding-bin` for `bin: "binned"` on a channel other than `x` and
`y`, and `vl-encoding-bandposition`, which is narrowed by Phase 8: see the band position scenario below;
`vl-encoding-impute` is retired in Phase 13: the impute of any other channel is silent, see the path mark scenario
below) are reported only
when the property changes the chart (`bin: false` and `null`, `stack: false` and `null`, a `null` aggregate, an
ascending sort shorthand, a `null` sort, an array sort, and a sort that names an `encoding` are silent, as are
`timeUnit: null` and `impute: null`), and that the identifiers of the features that are computed
(`vl-encoding-aggregate`, `vl-encoding-stack`, and the supported forms of `vl-encoding-sort`) are not produced; that, as
a theory over five specifications, no bar chart is reported for being stacked implicitly, whatever its channels (a
color, a horizontal bar with a detail channel, a size channel, an explicit `stack: null`, and a `y2` channel); that the
`order` channel is accepted without a report by every mark, as a theory over nine specifications shows (the renamed
test: it said before that the channel is accepted only when it orders a stack): a vertical bar with a color, an array of
order fields with a descending one, a bar with an explicit `stack: null`, a `point` mark with and without a stack, a bar
with two measures that Vega-Lite reads as vertical, a horizontal bar, a `line` with a detail channel, and a `tick` with
an `order` that is a null value and a detail channel, so that neither `vl-channel-order` nor `vl-channel-detail` is
produced; that a secondary position channel is silent for a `bar`, `rect`, `rule`, or `area` that has the channel it
extends (the area rows are the Phase 9 addition: an area with `y` and `y2`) and is reported as `vl-channel-x2` or
`vl-channel-y2` for a `line`, a `point`, or a `tick`, for an area without the primary channel, or for a bar without the
primary channel; that an explicit `stack` on a log scale reports `vl-encoding-stack-nonlinear` at the stack (and nothing
else: the log type is supported, and the message says that the marks are not stacked); that the unsupported scale type
`identity` and the property `bins` report `vl-scale-<type>` and `vl-scale-property-<name>` while the supported subset
does not, that the `bin` of a color, fill, stroke, size, opacity, stroke width, and the other channels that have a scale
and the `bin-ordinal` scale type of a binned quantitative color report nothing, that `bin: "binned"` on a channel other
than `x` and `y` and a `bin` of a secondary channel report `vl-encoding-bin` at the `bin`, and that a `bin-ordinal` type
on a field that is not binned, on a nominal field, and on a size, shape, or opacity warns `vl-scale-type-ignored`, and
that the log, pow, sqrt, and symlog types with their `base`, `exponent`, and `constant` (on position, size, color, and
opacity channels) produce no report at all; that continuous color scales, the color schemes of every kind, and the
scheme object, `domainMid`, `domainMin`, `domainMax`, `rangeMin`, `rangeMax`, and `interpolate` produce no report (the
identifier `vl-scale-color-ramp` is retired), and the cubehelix interpolations, as a string and as an object with a
`gamma`, are drawn and not reported (`vl-scale-interpolate-cubehelix` is retired in Phase 13); a shape that is neither
a symbol name nor path data that parses (`M0,0L`, `M1,x`, in the mark and in the scale range at index 2, and the value
`M0,0L1` of a channel) is the **warning** `vl-shape-path-invalid` (of kind `Warning`, with a message that names the
parameter error), path data without a command (`fgi`) is reported with a message that says that nothing is drawn, and
every symbol name and the valid paths `M0,0L1,1Z` and `M-1,-1 h2 v2 h-2 z` are silent (`vl-shape-path` is
retired); that the shape, angle, and stroke dash channels are silent for the marks that draw them (`point`;
`point`, `circle`, `square`, and `text`; every mark but `rect`, `area`, `trail`, `text`, and `arc`) and reported and
ignored for the others (the rows of the theory are the Phase 8 ones; the gating of the Phase 9 marks follows the support
table and is asserted in the scenario of the marks and channels above); that an explicit scale type that the channel or
the field type cannot use warns `vl-scale-type-ignored` (a quantitative field on `shape` or `strokeDash` as well) while
accepted types and types reported otherwise do not; that guide `encode`, `formatType`, and the unsupported function of
a `labelExpr` are reported while the static axis properties, which are drawn since Phase 13 (`labelBound`, `tickBand`,
`tickExtra`, `bandPosition`, `translate`, `titleX`, `titleY`, and `position`), are silent (`vl-guide-axis-<name>` is
retired); and that the `labelExpr` of an axis is evaluated, so
it reports only the function that the engine does not have (`vl-expr-function-luminance` at
`/encoding/y/axis/labelExpr`, in place of the retired `vl-expr-label`).

##### Legends

**Tests**: `FeatureCatalogTests.FeatureCatalog_Visit_LegendsAreDrawnAndOnlyTheirUnsupportedPropertiesAreReported`

Asserts that legends are not reported (the identifier `vl-guide-legend` is retired), that the legend properties that are
not drawn are reported once each at the exact property (`vl-expr-function-luminance`
(for a `labelExpr` that calls a color function, which
the engine does not have; the retired `vl-expr-label` is never produced), `vl-format-type-custom` (for a format type
that is not `number`, `time`, or `utc`: the test uses `myFormat`), and
`vl-guide-encode`), in document order, and that a `clipHeight` (drawn since Phase 14, `vl-guide-legend-clipheight` is
retired; the test uses `encode` where it used `clipHeight` before), a `titleOrient` of any value (`left` and `top` in
the test, drawn since
Phase 13, `vl-guide-legend-titleorient` is retired), a `symbolType` that is a valid path (`M0,0L1,1`) or a symbol
name, a
`null` legend, a null scale, and a legend
object on a position channel produce no report.

##### Transforms, Expressions, Parameters, Compositions, And Autosize

**Tests**: `FeatureCatalogTests.FeatureCatalog_Visit_TransformsExpressionsAndParametersAreReported`,
`FeatureCatalogTests.FeatureCatalog_Visit_ConcatFacetAndRepeatAreDrawnAndNestedViewsExamined`,
`FeatureCatalogTests.FeatureCatalog_Visit_AutosizeTypesAreNotReported`

Asserts, on a view that is drawn, that expression references in properties that are not evaluated (a `width` that is an
expression, which Vega-Lite's schema does not allow) report `vl-expr-ref` while the row-bound color expression of an
encoding value and the mark `size` of a bar (a static site, evaluated once) are silent, that the selection parameter
(drawn in its initial state since Phase 12) is silent, as is the variable parameter (with its `bind`, which is ignored),
that a `filter` on a field predicate is silent and so is the `timeUnit` transform of a drawn view (computed since Phase
8, so the former `vl-transform-timeunit` is not produced for it; the `joinaggregate` of the same list is computed and
silent), and that the width is the only expression reference reported; that a specification with `hconcat`, a nested
`vconcat`, `concat`, `facet`, `spec`, `repeat`, `resolve`, and `projection` reports only the `projection` (a `facet`, a
concatenation and a repeat are drawn, so `vl-composition-facet`, `-hconcat`, `-vconcat`, `-concat`, and `-repeat` are
never produced) and also examines the views nested at any depth (`/hconcat/0/mark`, `/hconcat/1/vconcat/0/mark`,
`/spec/mark`); and that, as a theory, no autosize type is reported (`pad`, `none`, `fit`, `fit-x`, `fit-y`, also in
object form and with a container `width`): the family `vl-layout-autosize-<type>` is retired in Phase 11 and never
produced.

##### Supported Phase 5 Transforms, Parameters, And Expressions Are Silent

**Tests**: `FeatureCatalogTests.FeatureCatalog_Visit_SupportedPhase5TransformsAndParametersAreNotReported`

Asserts that an original specification that uses a variable parameter with a value and one with an expression and a
`bind`, the transforms `calculate`, `filter` (an expression, and a predicate composed of `and`, `not`, `range`, `oneOf`,
and a `param`), `fold`, `flatten`, `sample`, `pivot` with the `sum` operation, and a `lookup` in a named dataset with a
default, and row-bound expression references in the mark color, size, opacity, and stroke width and in the color, size,
and opacity channel values produces no reports at all, so strict mode accepts them. The grouped transforms are covered
by the Phase 6 scenario below.

##### Unsupported Expression Constructs Are Reported At The Expression

**Tests**: `FeatureCatalogTests.FeatureCatalog_Visit_UnsupportedExpressionConstructsAreReportedAtTheExpression`,
`FeatureCatalogTests.FeatureCatalog_Visit_DifferentlyCasedFunctionNames_ShareOneLowerCaseIdentifier`

Asserts that the constructs that the compiled expressions list are reported once each, in document order, at the string
value of the expression (the pointer of the `expr`, `calculate`, or `filter` string, and of an expression inside a
predicate such as `/transform/4/filter/or/0`), as unsupported features with the message form "… (at expression offset
N)": `vl-expr-function-geoarea`, `vl-expr-function-gradient`, `vl-expr-function-rgb`, and `vl-expr-function-luminance`
(the name lower-cased; the message of the `gradient` report names it as written; the date and time functions that the
first three phases used for this example, `datetime` and `timeFormat`, are in the function table since Phase 8, and the
number `format` that a later phase used is in it since the label expression follow-up, so none of them is reported any
longer); `vl-expr-view-state` for `signal` and `event` in one filter and an undeclared `height` while `width`, which the
specification declares as a parameter, is silent; and `vl-expr-construct-bitwise-and` and `vl-expr-construct-in`. It
asserts that the first report is at line 2 (the parameter's expression) and that the message of the view-state report
names `'height'`. A second scenario calls `gradient`, `GRADIENT`, and `Gradient` in one expression and asserts three
reports with the one identifier `vl-expr-function-gradient`, in order of appearance, with three distinct messages that
name each spelling as written (so nothing is merged or lost).

##### Every Transform Is Accepted, Conditions And Selections Stay Silent

**Tests**: `FeatureCatalogTests.FeatureCatalog_Visit_EveryTransformOfTheDrawnViewIsAcceptedWithoutAReport`

Asserts that a drawn view with a selection parameter and the twelve transforms `aggregate`, `joinaggregate`, `window`,
`bin`, `stack`, `impute`, `timeUnit`, `regression`, `loess`, `density`, `quantile`, and `extent` reports nothing: the
six aggregating transforms, the `timeUnit` transform (computed since Phase 8; the former `vl-transform-timeunit` is not
produced), the five statistical transforms (computed since Phase 13; `vl-transform-regression`, `-loess`, `-density`,
`-quantile`, and `-extent` are retired and never produced), the selection parameter, and the condition on it are silent
(since Phase 12 `vl-param-selection` and `vl-encoding-condition-param` are retired).

##### Phase 6 Features Are Silent And The Remaining Parts Are Reported

**Tests**: `FeatureCatalogTests.FeatureCatalog_Visit_Phase6FeaturesAreNotReportedAndRemainingPartsAre`,
`FeatureCatalogTests.FeatureCatalog_Visit_NestedViewAggregatingTransformsAreAppliedInConcatAndFacet`

Asserts that a bar with a binned `x` whose bin extent is a parameter, an aggregated and normalized `y` on a linear
scale, a binned color, a size sorted by the `encoding` `y`, an `x2` range, and an `order` field reports nothing (the
extent that is a parameter sets the span of the bins since Phase 12 and `vl-encoding-bin-extent-param` is retired; the
binned color is supported and silent; the `x2` draws a range, the `order` orders the stack, and the aggregate, the
stack, and the sort are computed); and that the aggregating transforms of a view in an `hconcat`, in a `facet`, and of
a drawn view are computed and report nothing, a `bin` transform whose extent is a parameter included
(`vl-transform-bin-extent-param` is retired).

##### Unsupported Parts Of Supported Transforms Are Reported

**Tests**: `FeatureCatalogTests.FeatureCatalog_Visit_UnsupportedPartsOfSupportedTransformsAreReported`

Asserts that a filter on a selection parameter (`param`) and the legacy `selection` are evaluated and not reported
(`vl-transform-filter-param` is retired in Phase 12), no report for a pivot with any aggregate operation
(`vl-transform-pivot-op` is retired in Phase 13), the reports `vl-transform-lookup-param` at a lookup from a parameter,
and `vl-data-remote-url` at the data object of a lookup whose source is a remote URL, each at the pointer of the part,
in document order. Since Phase 8 a time unit and a date-time object in a predicate are evaluated, so neither
`vl-transform-filter-timeunit` (at the `timeUnit` of a predicate) nor `vl-transform-filter-datetime` (at a date object
in `oneOf` and in `equal`) is produced; instead the same transform list asserts the time reports at the exact value:
`vl-predicate-timeunit-part` at the `timeUnit` of a filter with the unit `yearweek` (`/transform/9/filter/timeUnit`),
while a filter with `{"maxbins": 10}` or with a binned object unit, a `timeUnit` transform with the name
`binnedyearmonth`, and one with `{"maxbins": 10}` are silent (Phase 14 retired `vl-timeunit-maxbins` and
`vl-timeunit-binned`: they are applied).

##### Nested Views Apply Their Transforms And Report Their Variable Parameters

**Tests**: `FeatureCatalogTests.FeatureCatalog_Visit_NestedViewTransformsAreAppliedAndVariableParametersAreReported`

Asserts that, in a view of an `hconcat` and in the `spec` of a `facet` (both drawn since Phase 11), the variable
parameter of a nested view reports `vl-param-variable` (Vega-Lite compiles only the variable parameters of the
top-level view, so the report says that a nested one is ignored) and the transforms of
the nested view are computed, so a `calculate` is silent and a `lookup` reports only the part that is not supported
(`vl-transform-lookup-param` at the `param` of its `from`, at `/hconcat/0/transform/1/from/param` and at
`/spec/transform/1/from/param`); and that the variable parameter of the root reports nothing.

##### Expression References Are Reported Only Where They Are Not Evaluated

**Tests**: `FeatureCatalogTests.FeatureCatalog_Visit_ExpressionReferencesAreReportedOnlyWhereTheyAreNotEvaluated`,
`FeatureCatalogTests.FeatureCatalog_Visit_ExpressionReferencesInASelectionAreReported`,
`FeatureCatalogTests.FeatureCatalog_VisitCallerConfig_ReportsEveryExpressionReferenceAtItsPointer`,
`VegaLiteParamsIntegrationTests.CanvasNetVegaLite_SystemIntegration_Params_AnExpressionReferenceInTheCallerConfigIsReported`

Asserts that `vl-expr-ref` is reported, in document order, for the font size of a title whose expression reads `datum`
(a static site is evaluated once and has no row, so the reference is ignored) and for a width (Vega-Lite's schema allows
no expression there), while the title text, the mark `size` of a bar (a static site), the mark `fill` with an
expression, and the color, position, and size channel values with an expression are silent (their functions,
`toString` and `regexp`, are in the function table, so no construct of an evaluated site is reported either).

Asserts also that the `Config` text of the caller's render options is scanned: every `{"expr": ...}` in it (through
objects and arrays, also inside a property named `expr` whose value is an object) is one unsupported `vl-expr-ref` with
the JSON pointer (escaped) in the message and no location, in document order; an `expr` that is not a string is not a
reference; a text without a reference, an empty text and null give nothing; and, through the public API, a measure with
such a `Config` delivers exactly the references of the caller's text to the handler (the specification's own `config`
is evaluated and not reported).

Asserts also that an `{"expr": ...}` inside a selection is reported as an unsupported `vl-expr-ref` at its own pointer,
in document order, with a message that names the schema rule: in the `select` of a parameter (`mark.fill`,
`mark.strokeWidth` reading `datum`, `on`), in its initial `value`, in an entry of the legacy `selection`, and in
`config.selection.interval.mark`; a plain value beside them (`"stroke": "blue"`, `"toggle": true`) is silent.

##### Sort By A Field Is Reported Only For Unsupported Forms

**Tests**: `FeatureCatalogTests.FeatureCatalog_Visit_SortByFieldIsReportedOnlyForUnsupportedForms`

Asserts, as a theory of sixteen sort forms, that `ascending`, an array, a sort object with an orderable `op` (`sum`,
`count`, `median`, `valid`, or `q1`) and an optional field and order (also an `order` of null), a sort object with only
a `field`, the `encoding` form that names a channel of the encoding (`y`), and the channel shorthands `-y` and `x` are
silent, and that the forms that the scale resolver does not compute — an `encoding` that names a channel the encoding
does not have (`color`), the operations `values` and `exponential`, and the shorthand `-color` — report
`vl-encoding-sort`.

##### Sort Diagnostics: A Missing Channel Is Named And A Continuous Scale Ignores The Sort

**Tests**: `FeatureCatalogTests.FeatureCatalog_Visit_SortOfAMissingChannelNamesTheChannel`,
`FeatureCatalogTests.FeatureCatalog_Visit_SortOnAContinuousScaleIsIgnoredWithAWarning`

Asserts, as a theory of five encodings, that a sort that refers to a channel the encoding lacks (`{"encoding":"y"}`
without a `y`, `"-y"` when `y` has only a `value`, the shorthand `color`, and `{"encoding":"size"}` with a `size` that
has only a `value`) is one unsupported `vl-encoding-sort` at `/encoding/x/sort` whose message says that the sort refers
to the named channel and that the categories are sorted ascending, and that an operation that cannot order categories
(`values`) keeps the operation message; and, as a theory of thirteen definitions, that a sort array (also an empty one),
a channel shorthand, and a sort object with a field or an operation on a quantitative field with a continuous scale (or
an explicit `linear` scale) are one `vl-encoding-sort-ignored` warning at the sort, while `ascending`, `descending`,
`null`, an object that has only an order, a nominal or ordinal field, and a quantitative field with a `band` scale type
are not reported.

##### Conditional Encodings Are Reported Only Where They Are Not Applied

**Tests**: `FeatureCatalogTests.FeatureCatalog_Visit_ConditionsWithATestAreNotReported`,
`FeatureCatalogTests.FeatureCatalog_Visit_ParameterConditionsAreNotReported`,
`FeatureCatalogTests.FeatureCatalog_Visit_DoesNotExpandAnOverBudgetPredicate`,
`FeatureCatalogTests.FeatureCatalog_Visit_TimeUnitAndDateTestsAreSupported`,
`FeatureCatalogTests.FeatureCatalog_Visit_ConditionOnAChannelThatTakesNoneIsReported`,
`FeatureCatalogTests.FeatureCatalog_Visit_ConditionExpressionsAndFieldPropertiesAreVisited`

Assert, as a theory of five color definitions, that a condition with an expression test, with a predicate object, with a
composition of a range and a negated set, with a field, and an array of conditions on a field are not reported; that a
condition on a selection `param` (alone, in an array with `empty: false`, inside a composition of a range and a `param`,
and in the legacy `selection` form) is evaluated and not reported (`vl-encoding-condition-param` is retired in Phase
12); that a `timeUnit` and a date object inside an `or` are supported and not reported (the identifier
`vl-encoding-condition-test` is retired), that the `yearweek` unit of a predicate is the warning
`vl-predicate-timeunit-part` at the `timeUnit` of the test (`/encoding/color/condition/test/timeUnit`), and that a
binned unit (including `binnedyearweek`) is silent (it builds no part); that a condition on `x` is
`vl-encoding-condition` at the
condition; and that a function outside the list in a test or in a `value.expr` is `vl-expr-function-now` at the text, a
`temporal` field in a field condition is silent (the former `vl-type-temporal` is retired), and a `geojson` field is
`vl-type-geojson` at its `type`. The over-budget test asserts that visiting a color condition whose test is a
100,000-character field name with 100 members (10 million characters as an expression, which the parser compiles)
reports nothing and allocates less than 8 MB on the calling thread, where writing the text again to ask whether it can
be evaluated allocated 41 MB.

##### Selections Are Drawn And Only What Is Not Modeled Is Reported

**Tests**: `FeatureCatalogTests.FeatureCatalog_Visit_SelectionsThatAreNotModeledAreReported`

Asserts that a selection with a timer in `on`, and one that projects the `time` encoding, are
`vl-param-selection-animation` at the parameter (`/params/0`; the legacy form at `/selection/t`); that a point selection
with a scalar `value` and no fields or encodings is `vl-param-selection-id` at the parameter; that a top-level interval
selection of a layered view whose two layers both receive it is `vl-param-selection-layer` at the parameter, and is
silent when `views` names only one of them; and that a point selection with `fields`, `on`, `clear`, `toggle`,
`nearest`, a `value`, and a widget `bind`, an interval with `bind: "scales"`, and a bare point selection are not
reported at all.

##### The Row-Identity Finding Follows The Effective Configuration

**Tests**: `FeatureCatalogTests.FeatureCatalog_Visit_RowIdentityFindingFollowsTheEffectiveConfiguration`

Asserts, with the configuration that `ConfigResolver.Resolve` builds (the defaults, the specification's, then the
caller's), that a point selection with a `value` and no projection is `vl-param-selection-id` when nothing names
a projection, is not reported when the caller's `selection.point` names `fields` (or an empty `fields` with
`encodings`), is reported when the caller puts a specification's `selection.point.fields` back on `_vgsid_`, and is not
reported when only the specification names the fields.

##### Time Is Supported: Temporal Fields, Units, Scales, And Predicates Report Nothing

**Tests**: `FeatureCatalogTimeTests.FeatureCatalog_Visit_TemporalFieldsAndTimeUnitsAreSupported`,
`FeatureCatalogTimeTests.FeatureCatalog_Visit_NestedTimeUnitTransformIsAppliedInConcatAndFacetAndRemovedIdsAreGone`

Asserts that one original specification that uses the whole supported time subset produces no reports at all, so strict
mode accepts it: two `timeUnit` transforms (`yearmonth`, and an object unit with a step and `utc`), a filter with a
`timeUnit` and a `range`, a filter with a date-time object in `oneOf`, a bar with a temporal `x` with the unit
`yearmonth`, the scale type `utc`, a `nice` of `month`, a domain of two date-time objects, an axis `tickCount` object
and a format, and a temporal color with a `time` scale and a legend `tickCount` of `year`. The identifiers that said
that time was not supported are retired and must not appear: a second specification that uses a temporal `x` with a
unit, a filter with a unit, a filter with a date-time object, and a condition with a unit predicate produces no report
at all (so none of `vl-type-temporal`, `vl-encoding-timeunit`, `vl-transform-timeunit` for a drawn view,
`vl-transform-filter-timeunit`, `vl-transform-filter-datetime`, `vl-encoding-condition-test`,
`vl-data-parse-date-format`, `vl-scale-time`, and `vl-scale-utc`); and a `timeUnit` transform in a nested view of an
`hconcat` and in the `spec` of a `facet` is applied and silent since Phase 11.

##### Time Unit Reports: Binned And Maxbins Are Applied

**Tests**: `FeatureCatalogTimeTests.FeatureCatalog_Visit_BinnedTimeUnitIsNotReported`,
`FeatureCatalogTimeTests.FeatureCatalog_Visit_MaxBinsTimeUnitIsNotReported`,
`FeatureCatalogTimeTests.FeatureCatalog_Visit_WeekAndDayOfYearPartsOfPredicatesAreWarnings`,
`FeatureCatalogTimeTests.FeatureCatalog_Visit_TimeIdsAreDeliveredAndStrictModeThrows`

Asserts that a binned unit, by the name `binnedyearmonth` or by the object `{"unit":"yearmonth","binned":true}`, reports
nothing in an encoding and in the `timeUnit` transform (Phase 14 retired `vl-timeunit-binned`), as `binned: false`; that
the `{"maxbins": 10}` form reports nothing in an encoding, in the `timeUnit` transform, and in a predicate (retired
`vl-timeunit-maxbins`: a predicate compares the field as it is); that a predicate whose unit has a `week` or `dayofyear`
part (`yearweek` in a filter, `dayofyear` inside an `and`) is the warning `vl-predicate-timeunit-part` at the `timeUnit`
of the predicate (`/transform/0/filter/timeUnit` and `/transform/1/filter/and/0/timeUnit`), of kind `Warning`, while
`yearmonth` in a predicate and `yearweek` in an encoding are silent. Through the public API, a strict render of a
specification with an unsupported part that is still reported (`axis.encode`, `vl-guide-encode`) throws a
`VegaLiteUnsupportedFeatureException` whose `Feature` is that identifier, the same specification rendered leniently
delivers exactly one report `vl-guide-encode /encoding/x/axis/encode` to the unsupported-feature handler (the
identifiers of the binned and `maxbins` units are retired), and the `yearweek` predicate is delivered as a warning (its
message names the week) and does not throw in strict mode.

##### Band Position, Datum, And Interval Reports

**Tests**: `FeatureCatalogTimeTests.FeatureCatalog_Visit_BandPositionIdentifiers`,
`FeatureCatalogTimeTests.FeatureCatalog_Visit_DatumDatetimeIsReported`,
`FeatureCatalogTimeTests.FeatureCatalog_Visit_IntervalsOnScalesThatAreNotTimeScales`

Asserts that a `bandPosition` of 0.25 on the bar of a field with a time unit is `vl-encoding-bandposition-rect` at
`/encoding/x/bandPosition`, while 0.5 and the same value on a point are silent; that a `timeUnitBandPosition` that is
not 0.5 is reported at the place that sets it, in the mark definition of a `rect`
(`/mark/timeUnitBandPosition`), in `config.bar` (`/config/bar/timeUnitBandPosition`), or in `config.mark`
(`/config/mark/timeUnitBandPosition`), and a tick is silent; and that the narrowed `vl-encoding-bandposition` remains
for a `bandPosition` on a quantitative field and on a binned field (`/encoding/x/bandPosition`). It asserts that a
date-time object as the `datum` of a channel is `vl-encoding-datum-datetime` at the object (`/encoding/x/datum`), while
a number and the repeat reference `{"repeat":"column"}` are silent. It also asserts that an interval on a channel that
has no time scale is a warning that the default is used: on a quantitative `x` and color, a `nice` of `month` is
`vl-scale-nice-interval` at `/encoding/x/scale/nice`, and the `tickCount` objects of the axis and the legend are
`vl-guide-axis-tickcount-interval` at `/encoding/x/axis/tickCount` and `/encoding/color/legend/tickCount`, while the
same properties on a temporal field with the type `time` or with the default scale are silent, a number `nice` and
`tickCount` are silent, and a temporal field with the type `linear` reports only `vl-scale-type-ignored` at the type.

##### Scale Types And Zero Of Temporal Fields

**Tests**: `FeatureCatalogTimeTests.FeatureCatalog_Visit_TimeAndUtcScaleTypesFollowVegaLite`,
`FeatureCatalogTimeTests.FeatureCatalog_Visit_ZeroOnATimeScaleIsAWarning`

Asserts that a temporal field accepts only the `time` and `utc` scale types: `utc` and `time` on `x`, `y`, and color
are silent, while `band`, `sequential`, and `quantile` on temporal `x`, color, and size are each
`vl-scale-type-ignored` at the type (`/encoding/x/scale/type`, `/encoding/color/scale/type`, and
`/encoding/size/scale/type`), a temporal field on `shape` is `vl-scale-type-ignored` at the scale type when it names
`time` and at the field `type` (`/encoding/shape/type`) when it names none (a channel that shows categories gets an
ordinal scale), and `time` or `utc` on a nominal, ordinal, or quantitative field is the same warning. It also asserts
that a `scale.zero` on a temporal field whose scale type is absent or `utc` is the warning `vl-scale-zero-ignored` at
`/encoding/x/scale/zero` and `/encoding/y/scale/zero` (Vega-Lite drops it for a time scale), that `zero` on a
quantitative field is silent, and that a temporal field with the type `linear` and `zero` reports only the ignored type.

##### Format Types Are Narrowed

**Tests**: `FeatureCatalogTimeTests.FeatureCatalog_Visit_FormatTypesNumberTimeAndUtcAreEvaluated`

Asserts, as a theory of five format types on the axis and on the legend of a temporal field, that `number`, `time`, and
`utc` report nothing and that `custom` and the wrongly cased `Time` report `vl-format-type-custom` at the `formatType`
(`/encoding/x/axis/formatType` and `/encoding/color/legend/formatType`), and that the static
`FeatureCatalog.IsEvaluatedFormatType` agrees with each row. The legend scenario of the earlier phases was changed to
use the format type `myFormat` for its report, because `time` is evaluated now.

##### Path Marks Are Drawn, And Their Remaining Parts Are Reported

**Tests**: `FeatureCatalogTests.FeatureCatalog_Report_LineAreaTrailAreSupportedAndGeoshapeImageAreNot`,
`FeatureCatalogTests.FeatureCatalog_Report_ChannelGatingFollowsTheSupportTable`,
`FeatureCatalogTests.FeatureCatalog_Report_InvalidShowDomainsAndBundleAreaIds`,
`FeatureCatalogTests.FeatureCatalog_Report_ConfigValuesOfInvalidAndInterpolateAreReportedAtTheConfig`,
`FeatureCatalogTests.FeatureCatalog_Report_ImputeOutsideXAndYIsNotReported`,
`FeatureCatalogTests.FeatureCatalog_Report_StackImputeBinWarnsAboutABinnedDimension`

Asserts that a `line`, an `area`, and a `trail`, written with every property that the mark builder reads (`interpolate`,
`tension`, `invalid` of `break-paths-show-path-domains`, `order: false`, a stroke dash and its offset, the cap, the
join, the miter limit, a `point` object, and `line: true`) and bare, produce no report, while `geoshape` and `image` are
reported once, as `vl-mark-<type>` at `/mark` (and nothing for the `invalid` and `interpolate` that they carry; the
composite marks, which Phase 9 still reported, are drawn since Phase 10). As a table of eighteen mark and channel pairs,
with the encoding of a quantitative `x` and a `y` without a stack, it asserts that an `area` with a `y2` or an `x2` is
silent while a `line` with a `y2` is `vl-channel-y2` and a `trail` with an `x2` is `vl-channel-x2`; that a `size` is
`vl-channel-size` on an `area` and silent on a `line` and a `trail`; that a `strokeDash` is silent on a `line` and
`vl-channel-strokedash` on an `area` and a `trail`; that a `shape` on a `line` and an `angle` on an `area` are reported;
that `detail` and `order` (an array, a field, and a null value) are silent on a `line`, an `area`, and a `trail`, and a
`detail` on a bar; and that a `text` and a `theta` on a `line` are `vl-channel-text` and `vl-channel-theta`. It asserts
that the invalid mode `show` of a line and the `null` of an area are drawn and not reported (`vl-mark-invalid-show` is
retired in Phase 13); that `filter` and `break-paths-filter-domains` are `vl-mark-invalid-domains`, of kind `Warning`,
at the
same place; that `break-paths-show-domains` and `break-paths-show-path-domains` are silent; and that the `bundle`
interpolation of an area is `vl-mark-interpolate-bundle-area`, unsupported, at `/mark/interpolate`, while the same
interpolation of a line and the `step` interpolation of an area are silent. The configuration scenario writes the mark
with no property of its own and gives the value in the configuration, and asserts the same reports at the value in the
configuration: `show` at `/config/line/invalid`, a null at `/config/mark/invalid` (for an area written as a mark
definition), `filter` of `config.mark` on a trail as the warning `vl-mark-invalid-domains`, the bundle interpolation of
an area from `config.area` and `config.mark` as `vl-mark-interpolate-bundle-area`, and an `interpolate` of `zigzag` (a
line, from `config.line`) or `catmull-rom-open` (an area, from `config.mark`) as `vl-mark-interpolate-unknown`; silence
for the configuration of another mark type, for the bundle of a line, for an unknown name on a trail, a bar, or a
number, and for a mode that keeps the domains; the precedence mark definition over `config.line` over `config.mark`, a
`config.style` entry of the mark's `style` over those (the later style of an array winning) and the entry named by the
mark type itself, as the mark builder reads them; that a value in `config.mark` used by a `line` and a `point` of a
layer is reported once; and that an unsupported mark is reported at the mark only. For the impute it asserts, on a bar
chart so that no mark report is mixed in, that an impute object on `x` and on `y` (with `value`, `method`, and
`keyvals`) is silent because the pipeline runs it, that the one on a `color` and the `impute: null` on a `size` are
silent too
(`FeatureCatalog_Report_ImputeOutsideXAndYIsNotReported`: Vega-Lite's `ImputeNode` reads `x` and `y` only, and
`vl-encoding-impute` is retired). For the
stack impute it asserts that the warning `vl-encoding-stack-impute-bin` is reported, of kind `Warning`, at the dimension
definition (`/encoding/x` for an area with a binned `x`, a color layer, and a quantitative measure, and for a line whose
`y` has `stack: "zero"`; `/encoding/y` for an area whose binned dimension is `y`), with a message that names the binned
`x` channel, and is not reported without the bin, without a layer, with `impute: null` or `stack: null` on the measure,
for a bar, or for a line that is not stacked, while an impute object on the stacked channel does not switch the warning
off.

##### The Text Mark Is Drawn And Its Channels Are Gated

**Tests**: `FeatureCatalogTests.FeatureCatalog_Report_TextIsSupportedAndItsChannelsAreGated`

Asserts that the `text` mark produces no report, as a string and as a definition with its own properties (`text` as a
list, `lineBreak`, `limit`, and a numeric `fontWeight`), that a text mark with a size field, an angle value, and a
`text` channel with a number format and a `bin` is silent, as are a temporal `text` with the format type `utc` and a
`text` value that is a list; that each of the ten other marks that carry encodings (point, circle, square, bar, rect,
tick, rule, line, area, and trail) reports `vl-channel-text` at `/encoding/text` and ignores the channel; that a custom
format type of the `text` channel reports `vl-format-type-custom` at the `formatType` (`/encoding/text/formatType`)
while the types `number`, `time`, and `utc` report nothing; and that a `bin: "binned"` on a `text` channel reports
`vl-encoding-bin` at the `bin` while a plain `bin` is silent.

##### The Arc Mark Is Drawn And The Polar Channels Are Gated

**Tests**: `FeatureCatalogTests.FeatureCatalog_Report_ArcIsSupportedAndPolarChannelsAreGated`

Asserts that the `arc` mark produces no report, as a string and as a definition with `innerRadius`, `outerRadius`,
`radius`, `radius2`, `theta`, `theta2`, `padAngle`, and `cornerRadius`, and with a stacked `theta`, a `radius` with a
`sqrt` scale (`zero` and `rangeMin`), a `theta2` value, a `radius2` field, and a color; that a text mark draws `theta`
and `radius` silently but reports `vl-channel-theta2` and `vl-channel-radius2` (at `/encoding/theta2` and
`/encoding/radius2`); that each of the ten other marks reports all four channels at their pointers in document order,
`vl-channel-theta`, `vl-channel-radius`, `vl-channel-theta2`, and `vl-channel-radius2`; that an arc with a `size`, a
`strokeDash`, and a `longitude` reports `vl-channel-size`, `vl-channel-strokedash`, and `vl-channel-geo`; that the
`bandPosition` of a stacked `theta` of a text mark (0.25, with a color layer) is silent because it places the label in
its slice, and is `vl-encoding-bandposition` at `/encoding/theta/bandPosition` for a text mark whose `theta` has
`stack: false` and for the `theta` of an arc; and that an explicit `stack: true` on a `radius` with a `sqrt` scale is
`vl-encoding-stack-nonlinear` at `/encoding/radius/stack`, as a stack on a `sqrt` `y` is.

##### Layers, Concatenations And Facets Are Drawn And Their Transforms Are Not Reported

**Tests**: `FeatureCatalogLayerTests.FeatureCatalog_Visit_TopLevelTransformOfLayerSpecIsNotReported`,
`FeatureCatalogLayerTests.FeatureCatalog_Visit_LayerCompositionIsNeverReported`,
`FeatureCatalogLayerTests.FeatureCatalog_Visit_LayerTransformsReportOnlyTheirUnsupportedParts`,
`FeatureCatalogLayerTests.FeatureCatalog_Visit_StatisticalTransformsAreComputedAndNotReported`,
`FeatureCatalogLayerTests.FeatureCatalog_Visit_TransformOfComposedViewIsAppliedAndNotReported`,
`FeatureCatalogLayerTests.FeatureCatalog_Visit_TransformOfFacetViewIsAppliedAndNotReported`,
`FeatureCatalogLayerTests.FeatureCatalog_Visit_TransformOfLayerInsideConcatAndFacetIsApplied`

The regression of the reported defect: a layered specification with a top-level `calculate` produces no report at all
(in particular no `vl-transform-calculate`), and neither the `layer` property, a nested layered view, nor a layered view
with `geoshape` is reported as a composition, so `vl-composition-layer` is never produced. Asserts that the transforms
of a layered view and of its layers are visited as drawn, so that only their unsupported parts are reported (a call of
`luminance`, outside the function table, in the top-level `calculate` and in the `calculate` of a layer:
`vl-expr-function-luminance` at `/transform/0/calculate` and `/layer/0/transform/0/calculate`), and, as a theory over
the five statistical transforms (and a regression with an `extent` option), that a statistical transform in a layer is
computed and nothing is reported (no `vl-transform-<name>`). As a theory over `concat`, `hconcat`, `vconcat`, and
`repeat`, asserts that a transform of a view inside the composition is applied and nothing is reported (Phase 11 draws
them; the earlier message that said the transform was not applied is retired); that a transform of a view inside a
`facet` is applied as well and nothing is reported, a `loess` in the facet included (the retired text "The '\<name>'
transform is not applied: the view is a 'facet' composition, which is not supported yet." is never produced); and that a
layered view inside a concatenation or a facet is drawn, so that nothing is reported for the transforms of the layered
view and of its layers, a `regression` in a layer of a facet included.

##### Compositions Warn About The Properties They Ignore

**Tests**: `FeatureCatalogCompositionTests.FeatureCatalog_Visit_ConcatAndRepeatAreNotReported`,
`FeatureCatalogCompositionTests.FeatureCatalog_Visit_FacetAndFacetedUnitViewAreNotReported`,
`FeatureCatalogCompositionTests.FeatureCatalog_Visit_RowColumnChannelInLayerOrFacetSpecStillReported`,
`FeatureCatalogCompositionTests.FeatureCatalog_Visit_FacetFieldTransformIsNotReported`,
`FeatureCatalogCompositionTests.FeatureCatalog_Visit_FacetSortByAggregateIsNotReported`,
`FeatureCatalogCompositionTests.FeatureCatalog_Visit_HeaderOrientExprAndFormatTypeAreReported`,
`FeatureCatalogCompositionTests.FeatureCatalog_Visit_CompositionPropertiesIgnoredAreWarnedAbout`,
`FeatureCatalogCompositionTests.FeatureCatalog_Visit_NestedViewPropertiesIgnoredAreWarnedAbout`,
`FeatureCatalogCompositionTests.FeatureCatalog_Visit_ConcatChildEncodingIsVisitedOnce`,
`FeatureCatalogCompositionTests.FeatureCatalog_Visit_RepeatedUnitEncodingIsVisitedPerCopy`,
`FeatureCatalogCompositionTests.FeatureCatalog_Visit_TreeWarningsAreLeftToTheRenderer`

Asserts that `concat`, `hconcat`, `vconcat`, and a repeat of values, of rows and columns, and of layers produce no
report; that a `facet` (a field, or `row` and `column`), and a unit view with a `row`, `column`, or `facet` channel
(which is a facet), are drawn and produce no report, also with a `sort` that is descending or an array, a `header` with
an angle and a title of null, and a transform on the view (`vl-composition-facet` is retired); that the faceting
channels of a unit that cannot be faceted (a layer, a channel that a layered view passes to its layers, and the `spec`
of a facet) are still `vl-channel-row`, `-column`, and `-facet` at the channel, with a message that says the channel
only facets a unit view that is not a layer or the spec of a facet; that a `bin`, an `aggregate`, and a `timeUnit` of a
facet field (a unit, a binned unit, and the `maxbins` form), in the operator and in
the channel of a unit view, are silent (Phase 14 retired `vl-facet-field-transform`; `bin: false`, `timeUnit: null`, and
`aggregate: null` report nothing as well); that a `sort` by a field and an operation (`mean`), by the operation
`count` with an order, `null`, `descending`, and an array are all silent (`vl-facet-sort` is retired); that
`header.labelExpr` is evaluated and reports only
what its
expression cannot do (`vl-expr-function-luminance` at `/facet/row/header/labelExpr`), a custom
`header.formatType` is `vl-format-type-custom` and a `labelOrient` or `titleOrient` that the channel does not honor (a
row's label on top, a column's title on the left, a wrapped facet's title on the right) is `vl-header-orient`, while a
row's title on the right, a column's label at the bottom and a wrapped facet's label on the left are honored and silent;
that the warning `vl-composition-property-ignored` is produced at the `width`, the `height` and an `autosize` other than
`pad` (at the `type` of an object) of a concatenation or a repeat of rows or columns, and not for `pad` or for the
`width` of a repeat of layers (a layered view); that it is produced at the `"container"` width of a view inside a
concatenation and at its `padding`, `background`, `config`, `datasets` and `autosize` (and at the `padding` of the
`spec` of a repeat), but not for the `height` that is a number; that the unit view that is a child of a concatenation is
visited once (a `longitude` channel is `vl-channel-geo` once, at its place) and so is the channel that a layered child
passes to its layers; that the four copies of a repeat of two rows and two columns report the `labelBound` of the
template's axis once; and that the three warnings that the renderer produces from the view tree
(`vl-concat-axis-shared`, `vl-composition-columns-ignored`, and `vl-repeat-ref-unresolved`) are never produced by the
catalog, so that each is delivered once.

##### Inherited Encodings Are Visited Per Layer, And Ignored Layer Properties Warn

**Tests**: `FeatureCatalogLayerTests.FeatureCatalog_Visit_InheritedEncodingIsVisitedPerLayerAndReportedOnce`,
`FeatureCatalogLayerTests.FeatureCatalog_Visit_LayerPropertiesOfTheTopLevelViewAreWarnedAboutInALayer`

Asserts that the encoding of a layered view is judged with the mark of each layer it is merged into: a top-level `shape`
channel
that no `bar` draws is reported once, at `/encoding/shape`, although two bar layers inherit it, and a top-level `x2`
that the
`point` layer cannot draw is `vl-channel-x2` at `/encoding/x2` (the `point` draws the shape), each at the location where
the
construct is written; and that a view inside a layered view that sets a
`title`, `width`, `height`, `background`, `padding`, `autosize`, `config`, or `datasets` gets one warning
`vl-layer-property-ignored` at each property, in that order, while the same properties on the top-level view are silent.

##### Composite Marks Are Drawn, And The Grouping And Error Channels Are Gated

**Tests**: `FeatureCatalogCompositeTests.FeatureCatalog_Visit_BoxPlotIsSupportedWithItsChannels`,
`FeatureCatalogCompositeTests.FeatureCatalog_Visit_BinOrTimeUnitOrAggregateOfAGroupingChannelIsNotReported`,
`FeatureCatalogCompositeTests.FeatureCatalog_Visit_TimeUnitOfAGroupingChannelIsNotReported`,
`FeatureCatalogCompositeTests.FeatureCatalog_Visit_GroupingFormsAreNotReportedWhateverTheOrientationAndLayers`,
`FeatureCatalogCompositeTests.FeatureCatalog_Visit_UndecidableBoxPlotAndRetiredIdentifier`,
`FeatureCatalogCompositeTests.FeatureCatalog_Visit_ErrorBarAndErrorBandAreSupportedWithTheirChannels`,
`FeatureCatalogCompositeTests.FeatureCatalog_Visit_ErrorChannelsOfOtherMarksAreReported`,
`FeatureCatalogCompositeTests.FeatureCatalog_Visit_ErrorBarReportsTheChannelsItDoesNotDraw`,
`FeatureCatalogCompositeTests.FeatureCatalog_Visit_ErrorBarGroupingIsNotReported`

Asserts that a plain `boxplot`, `errorbar`, and `errorband` (also with the range `x2` and `y2` and the errors `xError`
and `yError2` that the error marks use, and the `shape` and `size` channels that the outliers and the box draw) produce
no report and that the retired identifiers are never produced; that a `bin` (also of an ordinal channel), a `maxbins`
and a
binned `timeUnit`, and an `aggregate`, on a channel that groups the rows are silent (Phase 14 retired
`vl-composite-grouping`), as is a `timeUnit` with parts (`year`) on a grouping
channel of a `boxplot`, an `errorbar`, and an `errorband`
(`FeatureCatalog_Visit_TimeUnitOfAGroupingChannelIsNotReported`), and a bin of the measure and the tooltip is the
ordinary bin of the channel; that the grouping forms report nothing whatever the orientation of the mark (a horizontal
box plot) and the layers (a channel inherited from the layer above); and that an orientation that cannot be decided
adds no report (the render fails with a specification error instead);
that, for an error mark, the orientation comes from the range or error channels when they are given; that the error
channels are reported on a mark that does not use them (`vl-channel-xerror`, `-xerror2`, `-yerror`, and `-yerror2`, once
at each channel) while `x2` and `y2` are still reported for a mark that has no range; and that the `size` channel of an
`errorbar` is reported as not drawn (Vega-Lite drops it), as are a `shape` or an `angle`, while the stroke dash of the
rule is drawn.

##### Label Expressions Report Only What They Cannot Do

**Tests**: `FeatureCatalogLabelExprAndOffsetTests.FeatureCatalog_Visit_SupportedLabelExpressionsAreNotReported`,
`FeatureCatalogLabelExprAndOffsetTests.FeatureCatalog_Visit_LabelExpressionConstructsAreReportedAtTheText`,
`FeatureCatalogLabelExprAndOffsetTests.SpecParser_Parse_LabelExpressionErrorIsASpecExceptionAtTheText`,
`FeatureCatalogLabelExprAndOffsetTests.FeatureCatalog_Visit_ConfigLegendLabelExprIsIgnored`

Asserts that a `labelExpr` that uses only supported functions reports nothing in an axis, a legend, a header, or the
configuration; that an unsupported function or view state is reported at the expression text with the identifier of the
construct (`vl-expr-function-now` at `/encoding/x/axis/labelExpr`, `vl-expr-view-state` at
`/encoding/color/legend/labelExpr`, `vl-expr-function-luminance` at `/config/axisBand/labelExpr`, and
`vl-expr-view-state` at `/config/headerColumn/labelExpr`) and that the retired `vl-expr-label` is never produced; that a
syntax error or an unknown parameter in an axis, legend, header, or `config` `labelExpr` (`datum.label +`, `(`, `1 +`,
and `datum.label + unknownParam`) is a `VegaLiteSpecException` located at the text when the document is parsed; and that
`config.legend.labelExpr` is neither compiled nor reported.

##### Offset Channels Report Only When They Are Not Drawn

**Tests**: `FeatureCatalogLabelExprAndOffsetTests.FeatureCatalog_Visit_OffsetsAreReportedOnlyWhenTheyAreNotDrawn`,
`FeatureCatalogLabelExprAndOffsetTests.FeatureCatalog_Visit_PointScaleOnAPositionWithOffsetWarns`,
`FeatureCatalogLabelExprAndOffsetTests.FeatureCatalog_Visit_PointScaleOnADiscreteTimeUnitPositionWithOffsetWarns`,
`FeatureCatalogLabelExprAndOffsetTests.SpecParser_Parse_StepForMustBePositionOrOffset`

Asserts that an `xOffset` over a nominal `x` of a bar is not reported, and neither is one over a nominal `x` with a time
unit (a bar or a `rect`: an ordinary band parent); that an offset whose position is quantitative, is
missing, or is temporal with the unit `day`, a `maxbins` unit, or on a `rect`
mark is
`vl-offset-position` at `/encoding/xOffset` (and at `/encoding/yOffset` for `yOffset`), while a temporal `x` with the
unit `year` has no report (the offset is drawn inside the unit); that a quantitative offset of a bar over a nominal `x`
(a ranged offset, drawn since Phase 14) has no report and a temporal offset of the same bar is `vl-offset-ranged` at
`/encoding/xOffset` (the identifier is narrowed to the continuous offsets that are not ranged); that an explicit
`point` scale type on a position that holds
an offset (also a nominal one with a time unit) is the warning `vl-scale-type-ignored` at
`/encoding/x/scale/type`; and that the `for` of a width step accepts
`position` and `offset` and any other value is a `VegaLiteSpecException` located at `/width/for`.

##### Unreadable Scale Invalid Entries Are Reported

**Tests**: `FeatureCatalogLabelExprAndOffsetTests.FeatureCatalog_Visit_UnreadableScaleInvalidEntriesAreReported`

Asserts, for a specification whose `config.scale.invalid` has the entries `x: "zero-or-min"`, `y: {"value": 5}`, and
`color: {"value": "#aaa"}` (readable, not reported), `size: {"value": {"expr": "1"}}` (an expression reference, reported
by the generic check as `vl-expr-ref` at `/config/scale/invalid/size/value` and not twice), and
`opacity: {"value": null}`, `fill: {"value": true}`, `stroke: "other"`, `angle: 3`, and `shape: {"value": [1]}` (not
readable), that `vl-scale-invalid-value` is reported exactly five times, once at each unreadable entry
(`/config/scale/invalid/opacity`, `/fill`, `/stroke`, `/angle`, and `/shape`), in document order, and that the readable
entries produce no `vl-scale-invalid-value` report. The system test
`VegaLitePhase14SystemTests.CanvasNetVegaLite_SystemIntegration_ScaleInvalid_AnUnreadableEntryIsReported` asserts the
report, with its location and strict mode, from a specification text.

##### The Image Mark And Its Channels Are Reported Only When They Cannot Be Drawn

**Tests**: `FeatureCatalogImageTests.FeatureCatalog_Visit_ImageMark_IsReportedOnlyWithoutAResolver`,
`FeatureCatalogImageTests.FeatureCatalog_Visit_UrlChannel_IsSupportedOnlyOnImage`,
`FeatureCatalogImageTests.FeatureCatalog_Visit_SecondEndChannel_IsSupportedOnImage`,
`FeatureCatalogImageTests.FeatureCatalog_Visit_ImageMark_IsCheckedLikeADrawnMark`,
`FeatureCatalogImageTests.FeatureCatalog_Visit_ImageLayers_AreAllSilencedByAResolver`

Asserts that an image mark written as a string, as an object, in a layer and in a concatenation is reported as
`vl-mark-image` at `/mark`, `/layer/0/mark`, and `/hconcat/0/mark` without a resolver and not with one; that the `url`
channel is not reported on an image and is `vl-channel-url` on a bar; that `x2` and `y2` are accepted on an image and
`vl-channel-x2` and `vl-channel-y2` are reported on a point; that an image with `invalid: "filter"` reports only
`vl-mark-invalid-domains` with a resolver, and that an image with a resolver and a condition of the `url` channel
reports `vl-encoding-condition`; and that
the image layers of a layered view are silenced together by a resolver.

##### A Field Without A Type Is Noted For Information Only When Asked

**Tests**: `FeatureCatalogTests.FeatureCatalog_Visit_FieldWithoutType_ReportsInferredTypeWhenAsked`

Asserts, for the chart of issue #165 (a `bar` whose `x` channel is `{"field": "a"}`), that `Visit` without
`reportInferredTypes` returns no report, and that with it the single report is `vl-type-inferred` of the kind `Info` at
`/encoding/x`, whose message names the field `'a'`, the `'x'` channel, and the inferred type `nominal`; and, for a chart
whose `x` is a field with the time unit `month` and no type, whose `x2` is a field without a type, whose `y` writes the
type, whose `color` is a datum, and whose `tooltip` is a field without a type, that the only report is the note at
`/encoding/x` and that it names the inferred type `temporal` (a secondary channel, a written type, a datum, and an
ignored channel are not reported).
