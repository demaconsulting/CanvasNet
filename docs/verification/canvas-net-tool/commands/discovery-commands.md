### DiscoveryCommands

#### Verification Approach

`DiscoveryCommands` is verified with unit tests in `DiscoveryCommandsTests.cs` and
`DiscoveryCommandsDocumentTests.cs` (the page options and the documents), and `DiscoveryCommandsModelTests.cs` (the
description of an OpenSCAD model and the link between the format table and the loader), and
`DiscoveryCommandsChartTests.cs` (the listing of the chart format and the description of a Vega-Lite chart), and
`DiscoveryCommandsDiagramTests.cs` (the listing of the diagram format and the description of a Mermaid diagram), and
`DiscoveryCommandsPlantUmlTests.cs` and `DiscoveryCommandsMathMlTests.cs` (the listing and the description of a
PlantUML diagram and of a MathML equation). The
`formats` command is run in-process with fixed versions (through its `internal` constructor) so that the output does not
depend on the build version; the JSON output is compared byte for byte with a golden document. The `info` command is run
in-process on files generated in a temporary directory (rasters written with the codecs, an EXIF segment injected
into a JPEG, and the PDF, presentation, and drawing that the shared test support writes) and on the original SVG
fixture, and
its JSON output is compared with the exact expected document. The
format tables are checked against `SourceKind`, `OutputFormat`, `SourceLoader.ExtensionKinds`, and
`ImageWriter.ExtensionFormats`, so a listed format is one the code knows. The tests create a `Context` with
controlled arguments and capture the console with the `ToolHost` helper.

#### Test Environment

N/A - standard test environment. The tests belong to the "Sequential" collection because they redirect the
console.

#### Acceptance Criteria

- All unit tests pass with zero failures.
- The text listing shows the input and output formats, the limits, and the versions.
- The JSON document equals the golden document exactly.
- A stray argument or option is a usage error.
- The format tables name exactly the source kinds and output formats the code implements, in order.
- The listing names the `vega-lite` format (kind `chart`, extensions `.vl.json` and `.vl`) in text and JSON, and `info`
  describes a chart as one text line and as the `image` and `chart` objects.
- The listing names the `mermaid` format (kind `diagram`, extensions `.mmd` and `.mermaid`, help topic `mermaid`) in
  text and JSON, and `info` describes a diagram as one text line and as the `image` and `diagram` objects, with
  `supported` false for a type that is not drawn and the counts named participants, messages, and boxes for a
  sequence diagram (a class diagram counts its classes, relations, and namespaces as nodes, edges, and subgraphs, and a
  mindmap its nodes, the edges to them, and no subgraphs, a packet diagram its blocks as written, and a git graph its
  commits and the links to their parents); a
  theme fragment is checked and does not change the description.
- The listing names the `mathml` format (kind `equation`, extension `.mml`, help topic `mathml`) in text and JSON,
  and `info` describes an equation as one text line and as the `image` and `equation` objects (display, elements,
  baseline, the text alternative only when there is one, and the annotation encodings), in the display a
  `display=` fragment names.
- `info` describes every readable kind as one text line and as JSON, reports the EXIF orientation only when the file
  has one, describes the pages of a document, and reports a bad input as an expected error.

#### Test Scenarios

**DiscoveryCommands_Formats_Metadata_DescribesCommand**: the command is named `formats`, has no aliases and no
options, and has a usage line with examples.

**DiscoveryCommands_Formats_TextOutput_ListsFormatsLimitsAndVersions**: the text has both sections, representative
rows (PNG as a single-page raster, PDF as a multi-page scalable document, JPEG as an output with quality), the
limits, and both versions, and contains no JSON.

**DiscoveryCommands_Formats_JsonOutput_MatchesGoldenDocument**: with `--json` the output is exactly the golden
document (each input format with its `helpTopic`) followed by a line ending.

**DiscoveryCommands_Formats_HelpTopics_ResolveAndAreListed**: every input format of the JSON document has a
`helpTopic` that `HelpTopics.Find` resolves and that is a format topic; the text table lists the same topic as
`help <topic>` on the row of the format; and the text ends with the footer that names `canvasnet help <topic>` and
the example `canvasnet help vega-lite`.

**CommandHelp_SeeAlso_PointsToTheHelpTopics**: `formats --help`, `render --help`, `convert --help`, and `info --help`
exit with 0 and end with a See also paragraph that names `canvasnet help <topic>`, every topic, and
`canvasnet help topics`.

**DiscoveryCommands_Formats_DefaultVersions_ReportsRunningVersions**: the default constructor reports
`Program.Version` and a non-empty library version.

**DiscoveryCommands_FormatTables_AreWellFormed**: format names are unique; extensions are lower case, start with a
dot, and are unique within a table; every input kind is one of the six documented kinds (`raster`, `vector`, `document`,
`model`, `chart`, and `diagram`).

**DiscoveryCommands_Formats_PositionalArgument_ThrowsUsageError** and
**DiscoveryCommands_Formats_UnknownOption_ThrowsUsageError**: a stray argument or an unknown option is a
`usage-error` naming the command.

**DiscoveryCommands_Formats_NullArguments_ThrowsArgumentNullException**: null arguments are rejected.

**DiscoveryCommands_FormatTables_InputFormatsMatchSourceKinds**,
**DiscoveryCommands_FormatTables_OutputFormatsMatchOutputFormatsOfWriter**,
**DiscoveryCommands_FormatTables_QualityRangeMatchesWriter**, and
**DiscoveryCommands_FormatTables_EveryListedInputFormatIsReadable**: the input table has one row per `SourceKind`, in
order,
with the extensions the loader maps to that kind (and, for the chart, the suffix `.vl.json`); the output table has
one row per `OutputFormat`, in order, with the
extensions the writer accepts, and only JPEG is lossy; the quality range and default are the writer's; a file of each
listed input kind (including the model) is probed by the loader as the kind the row names, only documents are
multi-page, the `model` row is the model kind, and the model row is a vector, single-page `.scad` format; the golden
document includes the `vega-lite`, `mermaid`, `plantuml`, and `mathml` rows (the last of the kind `equation`, listing
`.mml`, with the help topic `mathml`), and every row has one of the kinds `raster`, `vector`, `document`, `model`,
`chart`, `diagram`, and `equation`.

**DiscoveryCommands_Info_Metadata_DescribesCommand** and **DiscoveryCommands_Info_DefaultRegistry_RegistersInfo**: the
command is named `info`, has no aliases and the two page options, and has a usage line with examples; the default
registry offers it.

**DiscoveryCommands_Info_TextOutput_DescribesFile**: one line for a PNG (`png, 12x8 px, 4 channels with alpha`, the
byte count) and one for the SVG fixture (`svg, 100x80 px (intrinsic size)`).

**DiscoveryCommands_Info_JsonOutput_MatchesGoldenDocument**: the JSON for the SVG fixture is exactly the documented
document.

**DiscoveryCommands_Info_JpegOrientation_IsReportedOnlyWhenPresent** and
**DiscoveryCommands_Info_EachKind_ReportsFormatAndSize**: a JPEG with an EXIF orientation reports it in text and JSON,
one without has no such key, three channels, and no alpha; each readable kind reports its format name, a size, and
that it can be decoded.

**DiscoveryCommands_Info_PdfText_DescribesFileAndFirstPage** and
**DiscoveryCommands_Info_PageOptions_ChoosePagesToDescribe**: the text for the two-page PDF is exactly the file line and
the line of page 1 (pixels at 96 dpi, points, rotation 0); `--page 2` describes only the rotated second page;
`--all-pages` of a presentation lists its slides (called slides) and of a drawing its pages with their names.

**DiscoveryCommands_Info_DocumentJson_ListsPageCountAndPages**: a document has a `document` object and no `image`
object; the default is the first page, `--all-pages` lists both, `--page 2` of the drawing lists the page with its
name and no rotation, each page object equal to the exact text.

**DiscoveryCommands_Info_BadPageOptions_ThrowExpectedErrors** and
**DiscoveryCommands_Info_PageOptionsOnImage_DescribeTheImage**: a page that does not exist (for a document or for a PNG)
is `page-out-of-range`; both options together are a usage error; a PNG described with `--page 1` or `--all-pages` gives
the same text as without.

**DiscoveryCommands_Info_BadInput_ThrowsToolException**,
**DiscoveryCommands_Info_TruncatedDocument_ThrowsCorruptInput**,
**DiscoveryCommands_Info_CommandLineMistakes_ThrowUsageError**, and
**DiscoveryCommands_Info_NullArguments_ThrowsArgumentNullException**: a missing file, a truncated PNG, a PDF with no
pages, and a text file are `input-not-found`, `corrupt-input`, `corrupt-input`, and `unsupported-format`; a PDF cut
after 40 bytes (inside its header and first objects, which PdfKit cannot repair; a longer PDF cut is repaired and still
opens) and a presentation and a drawing cut after 300 bytes are `corrupt-input`; no input, two inputs, and an unknown
option are usage errors; null arguments
throw.

**DiscoveryCommands_Info_ModelText_ListsModulesFunctionsAndDirectives**,
**DiscoveryCommands_Info_ModelWithoutDeclarations_DescribesCounts**,
**DiscoveryCommands_Info_ModelJson_HasModelObject**, and
**DiscoveryCommands_Info_BrokenModelAndPageTwo_ThrowExpectedErrors**: the text for a model with two modules, a function,
an include, and a use is exactly the counts line (`2 modules, 1 function, 2 include/use directives`) and one line for
each module, function, and directive with its line; a model with nothing declared has zero counts, and one module is `1
module`; the JSON is exactly the documented document, with the `model` object (modules, functions, and directives with
kind, path, and line) and no `image` or `document` object; a model with a syntax error is a `scad-error` and page 2 of a
model is `page-out-of-range`.

**DiscoveryCommands_Formats_IncludesVegaLiteChart**: the table row is the `chart` kind, a vector, single-page format
with the extensions `.vl.json` and `.vl`; the JSON listing has the same row and the text listing shows it as a
single-page, scalable chart; a file of the kind is probed by the loader as a chart.

**DiscoveryCommands_Info_VegaLiteWritesChartObject**: for a chart with a title, a layer of a `bar` and a `rule` mark, a
parameter, and an inline and a named data source, the JSON is exactly the documented document - the `image` object with
the laid-out size, four channels, and alpha, then the `chart` object with the title, the schema major version, the
marks, the data references (kind, row count, and line), and the parameters, and no `model` or `document` object - and
the text is one line with the size, the counts, the title, the schema version, and the byte count.

**DiscoveryCommands_Info_ChartWithoutOptionalFacts_OmitsThemAndReportsErrors** and
**DiscoveryCommands_InfoUsage_NamesVegaLite**: a chart of one `tick` mark with no data, schema, or title has no
`title` and no
`schemaMajorVersion` key, empty data and parameter lists, and zero counts in the text; a malformed chart is a
`vega-lite-error`
and page 2 of a chart is `page-out-of-range`; the usage text names Vega-Lite charts and has a chart example.

**DiscoveryCommands_Formats_IncludesMermaidDiagram**: the table row `mermaid` is the `diagram` kind, a vector,
single-page format with the extensions `.mmd` and `.mermaid` (in that order) and the help topic `mermaid`; the JSON
listing has the same row and the text listing shows `mermaid  diagram  .mmd .mermaid  single  yes  help mermaid`; and
the `mermaid` source of the shared fixtures is probed by the loader as the `Mermaid` kind.

**DiscoveryCommands_Info_Flowchart_ReportsTheDiagramObject**: for a flowchart with frontmatter (the title `Shipping`),
an accessible title (`Shipping steps`), three nodes, two edges, and a subgraph, the JSON names the `mermaid` format, has
the `image` object with the probed size, and the `diagram` object with exactly the members `type`, `supported`,
`direction`, `title`, `accTitle`, `nodes`, `edges`, and `subgraphs`, in that order (`flowchart`, true, `TB`, the
two titles, 3, 2, 1); the text is exactly one line
`<path>: mermaid, WxH px (laid out), flowchart TB, 3 nodes, 2 edges, 1 subgraph, title "Shipping", accTitle
"Shipping steps", <bytes> bytes`.

**DiscoveryCommands_Info_JourneyDiagram_IsNotSupported**: a user journey is described with the type `journey`,
`supported` false, no `direction` and no `title` member, and zero nodes, and its text line says
`journey (not drawn by this version), 0 nodes`.

**DiscoveryCommands_Info_SequenceDiagram_ReportsParticipantsAndMessages**: a sequence diagram with the title `Talk`, a
box, two participants, and two messages is described with the type `sequence`, `supported` true, no `direction`
member, the title `Talk`, and 2 nodes, 2 edges, and 1 subgraph; its text line is exactly
`<path>: mermaid, WxH px (laid out), sequence, 2 participants, 2 messages, 1 box, title "Talk", <bytes> bytes`, the
counts named for a sequence diagram.

**DiscoveryCommands_Info_ClassDiagram_ReportsClassesAndRelations**: a class diagram with the direction `LR`, a
namespace `Zoo` holding the class `Duck`, the inheritance `Animal <|-- Duck`, the lollipop `Duck --() Swimmer`, and a
note for `Duck` is described with the type `class`, `supported` true, the direction `LR`, and 2 nodes, 2 edges, and 1
subgraph (the classes, the relations, and the namespace; the note and the lollipop interface are not counted); its
text line is exactly `<path>: mermaid, WxH px (laid out), class LR, 2 nodes, 2 edges, 1 subgraph, <bytes> bytes`.

**DiscoveryCommands_Info_PieChart_ReportsTheSlicesAsNodes**: a pie chart titled `Pets` with the sections `Dogs`, `Cats`,
and `Dogs` again is described with the type `pie`, `supported` true, no `direction`, the title `Pets`, and 2 nodes (the
legend entries; the repeated label is not counted), 0 edges, and 0 subgraphs, and its text line has the same facts.

**DiscoveryCommands_Info_GanttChart_ReportsTasksAndSections**: a gantt chart with two tasks, a vertical marker, and a
section without tasks is described with the type `gantt`, `supported` true, no `direction`, and 3 nodes (the tasks, the
marker included), 0 edges, and 2 subgraphs (the drawn sections), laid out 784 pixels wide, the width Mermaid takes in
the page of `mmdc`, and its text line has the same facts.

**DiscoveryCommands_Info_Mindmap_ReportsNodesAndEdges**: a mindmap under the frontmatter title `Garden`, with the circle
root `Garden`, the child `Soil` (with `Compost`), and the child `Plants`, is described with the type `mindmap`,
`supported` true, no `direction`, the title `Garden` (the frontmatter title, as a mindmap declares none of its own), 4
nodes, 3 edges, and 0 subgraphs, and its text line is exactly `<path>: mermaid, WxH px (laid out), mindmap, 4 nodes, 3
edges, 0 subgraphs, title "Garden", <bytes> bytes`.

**DiscoveryCommands_Info_Packet_ReportsBlocks**: a packet diagram titled `Frame` with `accTitle: A frame` and the blocks
`0-23`, `+16` (split across the end of the first row), and `+8` is described with the type `packet`, `supported` true,
no `direction`, the title `Frame`, the accessible title `A frame`, 3 nodes (the block split across two rows counted
once), 0 edges, and 0 subgraphs, laid out at 1026 by 141 pixels (two rows and the title row), and its text line is
exactly
`<path>: mermaid, WxH px (laid out), packet, 3 nodes, 0 edges, 0 subgraphs, title "Frame", accTitle "A frame", <bytes> bytes`.

**DiscoveryCommands_Info_GitGraph_ReportsCommitsAndParentLinks**: a `gitGraph TB:` git graph titled `History` with
`accTitle: A history`, a commit, the branch `dev` with a commit, and a merge of `dev` into `main` tagged `v1` is
described with the type `gitGraph`, `supported` true, the direction `TB`, the title `History`, the accessible title
`A history`, 3 nodes (the commits, the merge included), 3 edges (the links to their parents, two of them from the
merge), and 0 subgraphs, laid out at 202 by 237 pixels, and its text line is exactly `<path>: mermaid, WxH px (laid
out), gitGraph TB, 3 nodes, 3 edges, 0 subgraphs, title "History", accTitle "A history", <bytes> bytes`.

**DiscoveryCommands_Info_ThemeFragment_IsCheckedAndIgnored**: `info` of the flowchart with `#theme=forest` gives the
same `diagram` object as without the fragment and echoes `theme=forest` as the `fragment` of the `input` object, and
`#theme=sunset` returns exit code 1 with an `Error: image-fragment-invalid:` line.

**DiscoveryCommands_Formats_IncludesPlantUmlDiagram** (`DiscoveryCommandsPlantUmlTests.cs`): the `plantuml` row of the
table has the kind `diagram`, is a vector format, is not multi-page, lists `.puml`, `.plantuml`, and `.pu`, and has the
help topic `plantuml`; the JSON listing has the row with the kind `diagram`, and the text listing a matching line.

**DiscoveryCommands_Info_PlantUmlSequence_ReportsParticipantsAndMessages** (`DiscoveryCommandsPlantUmlTests.cs`): a
sequence
diagram titled `Talk` with a box around one of two participants and two messages is described in JSON with the
`plantuml` format, the laid-out width, and the `diagram` members `type`, `supported`, `title`, `nodes`, `edges`, and
`subgraphs` (no `direction` or `accTitle`), `sequence`, true, `Talk`, 2, 2, and 1, and as the one text line
`{path}: plantuml, {w}x{h} px (laid out), sequence, 2 participants, 2 messages, 1 box, title "Talk", {bytes} bytes`.

**DiscoveryCommands_Info_PlantUmlActivityClassAndLegacy_ReportTypeAndSupport** (`DiscoveryCommandsPlantUmlTests.cs`):
an activity diagram with a decision (`.plantuml`) is described as `activity`, supported, with the node, edge, and
subgraph counts of the library (at least five nodes); a class diagram with a package (`.pu`) as `class`, supported,
with 2 nodes, 1 edge, and 1 subgraph and the text `class, 2 nodes, 1 edge`; and a legacy activity diagram (`.puml`) as
`activity-legacy`, not supported, with zero nodes and the text `activity-legacy (not drawn by this version), 0 nodes`.

**DiscoveryCommands_Info_PlantUmlState_ReportsStatesTransitionsAndComposites** (`DiscoveryCommandsPlantUmlTests.cs`):
a state diagram with a composite state (`.puml`) is described as `state`, supported, with 5 nodes (the states and
the start and end circles), 4 edges, and 1 subgraph (the composite state), and the text `state, 5 nodes, 4 edges`.

**DiscoveryCommands_Info_PlantUmlDescription_ReportsElementsLinksAndContainers** (`DiscoveryCommandsPlantUmlTests.cs`):
a use case diagram (an actor and two use cases in a rectangle, three links, and a note) is described as `usecase`,
supported, with 3 nodes, 3 edges (the note's link not counted), and 1 subgraph; a component diagram (two components
in a package, a database, an interface named only by a link, and a hidden link) as `component` with 4 nodes, 4 edges
(the hidden link counted), and 1 subgraph; and a deployment diagram (a node that holds an artifact, a database, and a
cloud) as `deployment` with 3 nodes, 2 edges, and 1 subgraph; each with the text `<type>, <n> nodes, <m> edges, 1
subgraph`.

**DiscoveryCommands_Formats_IncludesMathMlEquation** (`DiscoveryCommandsMathMlTests.cs`): the `mathml` row of the
table has the kind `equation`, is a vector format, is not multi-page, lists `.mml`, and has the help topic `mathml`;
the JSON listing has the row with the kind `equation`, and the text listing a matching line.

**DiscoveryCommands_Info_MathMlEquation_ReportsDisplayElementsAndBaseline** (`DiscoveryCommandsMathMlTests.cs`): a
block equation `x = 1` with a text alternative is described in JSON with the `mathml` format, the natural size of a
probe, and the `equation` members `display`, `elements`, `baseline`, `altText`, and `annotations` in that order
(`block`, 4, the probe's baseline inside the picture, `x equals 1`, and an empty array), and as the one text line
`{path}: mathml, {w}x{h} px (laid out), equation, block, 4 elements, baseline {b}, alttext "x equals 1", {bytes} bytes`;
with `#display=inline` the display is `inline`, the `fragment` of the `input` object is `display=inline`, and the
width is the width of an inline probe; the usage text names MathML equations and the example
`canvasnet info quadratic.mml --json`.

**DiscoveryCommands_Info_MathMlAnnotations_ListsAltTextAndEncodings** (`DiscoveryCommandsMathMlTests.cs`): an inline
equation in `semantics` with a LaTeX annotation and an annotation without an encoding has the display `inline`, no
`altText` member, and the annotations `application/x-tex` and the empty string, in order; its text line holds
`, 2 annotations (application/x-tex, no encoding), ` and no `alttext`.

**InputFragment_TextResultAndInfo_NameTheFragment** (`InputFragmentTests.cs`): `info source.pdf#page=2 --all-pages
--json` describes only page 2 (the fragment wins over `--all-pages`) and its `input` object has the `path` and the
`fragment` `page=2`.
