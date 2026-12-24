### SourceLoader

#### Verification Approach

`SourceLoader` is verified with unit tests in
`SourceLoaderTests.cs`, `SourceLoaderVectorTests.cs` (the page-based sources), `SourceLoaderScadTests.cs` (the
OpenSCAD models), `SourceLoaderVegaLiteTests.cs` (the Vega-Lite charts), and `SourceLoaderMermaidTests.cs` and
`SourceLoaderMermaidImageTests.cs` (the Mermaid diagrams and the pictures of their nodes),
`SourceLoaderPlantUmlTests.cs`
(the PlantUML diagrams), `SourceLoaderMathMlTests.cs` (the MathML equations), `SourceLoaderTexTests.cs` (the TeX math
equations), and
`SourceLoaderPositionTests.cs` (the feature positions of diagrams and charts); the reading and the
application of the EXIF orientation are core operations (`JpegCodec.ReadExifOrientation` and
`Surface.ApplyExifOrientation`) verified in the core
test project, and here only their use by the loader is. The
tests generate their inputs: rasters are written in memory
with the CanvasNet codecs (a gradient that differs at every pixel and channel, so a mirroring, rotation, or offset
changes it), the GIF with a small encoder in the test project (the libraries have none), EXIF segments are injected
into a codec-written JPEG in either byte order, and a PNG that declares an oversized image but holds no pixels is
built from its header. The documents are written by the test project (`FixtureFactory.Pdf.cs`, `.Pptx.cs`, and
`.Vsdx.cs`): a two-page PDF with a rotated second page, and a two-slide presentation and a two-page drawing built
with `System.IO.Compression`, each with a few filled rectangles and no text so that the pixels do not depend on
installed fonts; variants add an EMF picture, an unsupported shape, an unsupported geometry row, malformed content,
an unsupported encryption handler, and a broken part. Charts are JSON text written by the tests
(`FixtureFactory.VegaLite.cs`) with inline data and no custom font, plus a two-bar chart whose rows are in a CSV file
(`TwoBarFileChart` and `TwoBarCsv`, written beside the specification in a temporary folder, so that the chart facts, the
file-access policy, and the data errors are verified with real files); one original chart is a fixture file
(`baskets.vl.json`). Diagrams are the fixture files `Fixtures/mermaid/flow.mmd` (a small flowchart),
`shipping.mermaid` (a flowchart with frontmatter, an accessible title, a subgraph, and a class), `sequence.mmd` (a
two-participant sequence diagram), `class.mmd` (a class diagram of two classes and one relation), and `journey.mmd` (a
user journey, a type this version does not draw), plus Mermaid text written by the tests; the expected node fills
are the colors of Mermaid's default and dark themes. PlantUML diagrams are the fixture files
`Fixtures/plantuml/sequence.puml` (two participants, two messages, and a title), `activity.plantuml` (an activity
diagram with an if/else), `class.pu` (a class diagram of two classes and one composition), `legacy.pu` (a legacy
activity diagram, a type this version does not draw), and `included.puml` with
`parts/people.iuml` (a diagram whose participants come from an include), plus PlantUML text written by the tests; the
expected fills are the participant (`#E2E2F0`) and action (`#F1F1F1`) colors of PlantUML's default look. MathML
equations are the fixture file `Fixtures/mathml/quadratic.mml` (the quadratic formula in display mode, with a text
alternative) plus MathML text written by the tests; the expected sizes are those `MathMlDocument.Measure` gives, and the
ink is counted as dark opaque pixels. The other
fixture files are an original SVG
drawing and a JPEG 2000
image copied from the
repository's own codec fixtures (see `Fixtures/README.md`). Expected pixels come from the codecs and document
libraries themselves or from the generator, never from the loader. The tests use real files in a temporary
directory that each test deletes.

Error mapping is verified in four ways: directly, by feeding `Read` each allow-listed exception and a set of
unexpected ones (which must propagate unchanged); by loading, for every supported format, files that are empty, one
byte, a header only, half, and short by one byte, and garbage of the file's own length, and requiring that each
either loads or raises a `ViewerException` with an expected code - an unexpected exception type fails the test, which
is how gaps in the allow-list are found; by doing the same for each document with eight prefix lengths, a dropped
tail, and an overwritten or zeroed middle, probing and loading every page; and by loading garbage with each known
extension and requiring `corrupt-input` (`scad-error` for a model, `vega-lite-error` for a chart, `mermaid-error` for a
Mermaid diagram, `plantuml-error` for a PlantUML diagram; the shared sweeps
include the chart
fixture and also accept `vega-lite-error`). The models have their own sweep in
`SourceLoaderScadTests.cs`, because a model is text and a cut one is
usually still a valid, shorter model: a model with several kinds of statement is cut after every seventh character,
garbage of four sizes is added, and some forty stress models probe the library for exceptions that are not mapped; a
one-off sweep during development (about 950 truncations and random byte
changes per document kind) raised only expected errors, so the allow-list needed no extension for PDF, PPTX, or VSDX.
The diagrams have their own sweep in `SourceLoaderMermaidTests.cs` for the same reason: every prefix of a diagram is
loaded, and the mapping of the library's failures is verified both with real failures (invalid text, more edges than
the limit, a text longer than the limit, a diagram wider than the largest image) and directly, by handing
`RenderDiagram` the library's exceptions. The PlantUML diagrams have the same kind of sweep in
`SourceLoaderPlantUmlTests.cs` (every prefix of the activity fixture and 200 bytes of garbage), and `MapPlantUml` is
handed the library's exceptions directly; the MathML equations likewise in `SourceLoaderMathMlTests.cs` (every prefix
of the quadratic fixture and 200 bytes of garbage), with `MapMathMl` handed the library's exceptions directly.

#### Test Environment

N/A - standard test environment; the tests need no network and write only to temporary directories. The
file-symbolic-link scenarios skip where file links cannot be created (Windows without the privilege).

#### Acceptance Criteria

- All unit tests pass with zero failures.
- Every supported format is recognized by its signature or its package entries, and the content wins over the
  extension.
- The header facts of every format are reported without decoding, including every page of a document.
- Lossless rasters load with exactly their pixels; SVG renders at the requested size over white.
- A page of a document is chosen by its number from 1, rendered at 96 dpi or the resolution given, with the pixels
  the library renders, over white or the background given, and a page that does not exist is `page-out-of-range`.
- Skipped pictures and approximated constructs are reported with their page, or are `unsupported-feature` in strict
  mode.
- The size policy follows the documented rules; a side beyond 8192 pixels is `size-limit`, before decoding.
- A model is drawn from the named view chosen (iso by default, top for a model that is entirely 2D, the view the model
  sets with its own viewport variables when it sets one) at 800x800 pixels unless a size is given; a view name, azimuth,
  or elevation that was given always wins, and the operation reports the view that was drawn; with the variables, time,
  default color, and triangle limit given, the same picture every time; its include and use files are read under the
  file-access policy given; a missing include, a syntax error, and a failed assertion are `scad-error`, an exceeded
  limit is `budget-exceeded`, and an unsupported feature is a note or, in strict mode, an error.
- A chart (`.vl.json`, `.vl`, or a `.json` with a Vega-Lite `$schema` in its first 4 KiB, never taken for an SVG) is
  probed
  by parsing and measuring it (the laid-out size, four channels, the marks, data references, parameters, title, and
  schema version) and drawn at that size or the size given, over its own background or the one given, with the bundled
  fonts and UTC dates, with the bars where the layout puts them and the warnings and unsupported features as notes (or,
  in strict mode, `unsupported-feature`); plain Vega and other JSON files are `unsupported-format` with a hint; an
  invalid
  specification (including nesting deeper than, or a string longer than, the limit of the parser, as the nesting limit
  of
  the SCAD parser is a `scad-error`) is `vega-lite-error`, an exceeded limit of the library while the chart is laid out
  or drawn `budget-exceeded`, a specification file longer than the limit of the library `corrupt-input` (as an overlong
  model is), and a chart larger than 8192 pixels `size-limit` (no other failure to measure is `size-limit`).
- A chart whose rows are in a local file (CSV, TSV, or JSON named by a `url`) is measured and drawn with the file
  resolved relative to the folder of its specification (never the current directory, and no network), exactly like the
  same chart with inline rows; a local file that is missing or not valid text is a `vega-lite-error` in lenient and
  strict mode alike (never an empty chart); a file the file-access policy denies is `file-access-denied`, whether the
  chart is probed with the policy or loaded; remote data is only a diagnostic (an `unsupported-feature` error
  with strict mode) and is never fetched; and a data limit of the library (rows or bytes) is `budget-exceeded`.
- A JPEG is turned upright by its EXIF orientation unless switched off, and the size applies to the upright image.
- A diagram (`.mmd` or `.mermaid`, never taken for an SVG and never recognized by its content) is probed by parsing and
  measuring it without its pictures (the laid-out size, four channels, and the type, whether it is drawn, the
  direction, the titles, and the numbers of nodes, edges, and subgraphs), with a natural size above 8192 pixels
  reported rather than refused; it is drawn at its natural size times the scale or fitted into the size given, over
  white, the background given, or transparent, in the theme of the options (a theme fragment of the input wins, and a
  name that is not a theme is a `usage-error`), with each warning a `mermaid-warning` note with its detail and location
  and each construct it does not draw an unsupported note (a type that is not drawn is one note and an empty
  picture), or, in strict mode, `unsupported-feature`; invalid text is `mermaid-error` with the location and the hint of
  the library, a limit of the library `budget-exceeded`, an overlong text `corrupt-input`, and a target size above the
  maximum `size-limit`; a cut or damaged diagram is an expected error or a shorter diagram that loads.
- A PlantUML diagram (`.puml`, `.plantuml`, or `.pu`, never taken for an SVG, never recognized by its content, and
  never an `.iuml` include fragment) is probed by parsing and measuring it (the laid-out size, four channels, and the
  type, whether it is drawn, the title, and the numbers of nodes, edges, and subgraphs); it is drawn at its natural size
  times the scale or fitted into the size given, over its own white background or the background given, with its
  `!include` files read under the file-access policy (a denied include is `file-access-denied`), a theme fragment
  reported as an unknown parameter, each warning a `plantuml-warning` note with its detail and location and each
  construct it does not draw an unsupported note (a type that is not drawn is one note and an empty 20 by 20 picture),
  or, in strict mode, `unsupported-feature`; invalid text, an unknown `@start` tag, and a missing include are
  `plantuml-error` with the location, a limit of the library `budget-exceeded`, an overlong text `corrupt-input`; a cut
  or damaged diagram is an expected error or a shorter diagram that loads.
- A MathML equation (`.mml` in any case, never taken for an SVG, never recognized by its content, and `.mathml` not
  recognized) is probed by parsing and measuring it (the laid-out size, four channels, and the display mode, the
  element count, the text alternative, the annotation encodings, and the baseline); it is drawn at its natural size
  times the scale or fitted into the size given, over white or the background given (transparent with a zero-alpha
  one), in the display mode of the options or of the `display=` fragment of the input (`block` or `inline` in any case;
  another value `image-fragment-invalid`, an undefined option value `usage-error`, a theme fragment an unknown
  parameter), each warning a `mathml-warning` note with its detail and location and each construct it does not draw an
  unsupported note, or, in strict mode, `unsupported-feature`; text that is not well-formed MathML (an empty or blank
  text included, located at line 1) is `mathml-error` with the location, the detail code, and a hint, a limit of the
  library `budget-exceeded`, an overlong text `corrupt-input`; a cut or damaged equation is an expected error or a
  shorter equation that loads.
- The pictures of the nodes of a diagram are drawn through the resolver of the folder of the diagram under the
  file-access policy of the load (a raster fills its box), listed once each as `embed` operations, a link the policy
  denies is one `image-access-denied` warning (`file-access-denied` in strict mode), an unresolvable link or a cycle is
  one `svg-image-unresolved` warning (an error in strict mode), and a broken picture is an error naming both files; a
  picture node without `w` and `h` that enlarges a diagram drawn at its natural size is charged at the drawn size
  (refused when that does not fit) and reported with the drawn natural size.
- A damaged file of any format is an expected error; an unexpected exception type is never mapped.
- With position selectors, a diagram or a chart reports the positions they match in the pixels of the loaded surface,
  filtered before the cap of 1,000 and flagged when more matched; a selector that matched nothing is a
  `positions-unmatched` warning that names it, or, in strict mode, a `ViewerException` with that code; every other kind
  of file, and the pictures an SVG file embeds, report no position and no warning.

#### Test Scenarios

**SourceLoader_Detect_EachKind_ReturnsKind**, **SourceLoader_Detect_SignatureAndExtensionDisagree_TrustsSignature**,
**SourceLoader_Detect_SvgTextWithoutExtension_ReturnsSvg**,
**SourceLoader_Detect_UnrecognizedContent_FallsBackToExtension**, **SourceLoader_Detect_ZipPackage_UsesExtension**,
**SourceLoader_Detect_ZipPackages_UsesEntriesOverExtension**,
**SourceLoader_Detect_OtherSignatures_ReturnsKind**, **SourceLoader_Detect_TextStartingWithBm_IsNotBmp**, and
**SourceLoader_ExtensionKinds_AreWellFormed**: each supported kind is recognized by its content; a PNG named
`.jpg` is a PNG and SVG text named `.png` is an SVG; SVG text is recognized without an extension, after a byte
order mark, a prolog, and a comment; content that matches nothing keeps the kind of its extension; a damaged ZIP
signature is a presentation or a drawing by extension, while a readable archive is told by its entries (a presentation
named `.vsdx` is a presentation, one with no extension is a presentation, and a Word-like archive named `.pptx` is
`unsupported-format`); PDF, a raw JPEG 2000 codestream, and both TIFF byte orders are
recognized; text that starts with `BM` is not a bitmap; the extension table is lower case with a dot and covers
every kind.

**SourceLoader_Detect_UnknownFormat_ThrowsUnsupportedFormat** and
**SourceLoader_Detect_MissingFileOrDirectory_ThrowsInputError**: an unknown file is
`unsupported-format` with a hint; a missing file is `input-not-found` and a directory `input-unreadable`.

**SourceLoader_Detect_VegaLiteSuffixesAndSchema_ReturnsVegaLite**: a file named `.vl.json` (in lower and upper
case), `.vl`, or
`.json` with a top-level Vega-Lite `$schema` (version 5 or 6) in its first 4 KiB is a chart, also when its text contains
an SVG start
tag; a PNG named like a chart is still a PNG (the signature wins); the kind has the format name `vega-lite`, is a
vector kind,
and is neither a model nor a document.

**SourceLoader_Detect_VegaSchema_IsUnsupported**: a `.json` file whose `$schema` is the plain Vega address is
`unsupported-format` with the hint "Vega is not supported"; a `.json` file with no schema, with another schema, or
with the
Vega-Lite schema only after the first 4 KiB is `unsupported-format` with a hint that names the `.vl.json` suffix.

**SourceLoader_Detect_SchemaMustBeATopLevelProperty**: a `.json` file that has the Vega-Lite address in another property
(`description`), in a nested object (`config`), as an array element, or as a `$schema` that is not a string is
`unsupported-format` ("not a Vega-Lite chart"); a plain Vega `$schema` is "Vega is not supported" even when another
property holds the Vega-Lite address; and a top-level `$schema` is a chart wherever it is among the properties (after a
nested value too), with comments, a trailing comma, a byte order mark, or an escaped property name, and also when the
document is cut off by the end of the 4 KiB header after the property.

**SourceLoader_Detect_ScadMentioningSvg_ReturnsScad**: a file named `.scad` whose comment contains the text of an SVG
start tag is a model, not an SVG, while the same text without the `.scad` extension is still taken for an SVG.

**SourceLoader_Detect_MermaidMentioningSvg_ReturnsMermaid**: a diagram whose first line and one label hold the text of
an SVG element, named `flow.mmd` and `Flow.MERMAID`, is a Mermaid diagram, and so is SVG content with the extension
`.mmd`; a Markdown file (`flow.md`) that holds the text of a diagram is `unsupported-format` (no content sniffing); the
kind is a vector kind and a diagram (`IsDiagram`), not a chart, and its format name is `mermaid`. The fallback theory
(**SourceLoader_Detect_UnrecognizedContent_FallsBackToExtension**) also maps unrecognized content named `.mmd` and
`.MERMAID` to `mermaid`, and named `.mml` and `.MML` to `mathml`.

**SourceLoader_Probe_EachKind_ReportsHeaderFacts**, **SourceLoader_Probe_PngAndSvg_ReportChannelsAndAlpha**, and
**SourceLoader_Probe_JpegWithExif_ReportsOrientation**: for each kind the format, path, byte count, size, decodability,
frame count, and page facts are right (a document has two pages and lists them; a model is 800x800 with one module,
`block`, one function, `half`, and no directives); a PNG with transparency and an SVG
report four channels with alpha; a JPEG with an EXIF segment reports its orientation and its stored size.

**SourceLoader_Probe_VegaLite_ReportsChartFacts**: a chart with a title, a layer of a `bar` and a `rule`, a parameter,
and
inline and named data is probed; the size equals the library's own `Measure` and is larger than the data rectangle,
there are
four channels with alpha, one page, and no module, function, or directive, and the chart facts list the marks `bar`
and `rule`,
the data references `inline` (2 rows) and `name`, the parameter, the title, and schema version 5.

**SourceLoader_Probe_VegaLiteFacet_ReportsTheMeasuredSizeAndTheMarkOfItsCells**: a bar chart faceted into one column for
each value of a field (two cells) is probed; the size equals the library's own `Measure` and the chart facts list the
mark `bar` of its cells.

**SourceLoader_Probe_VegaLiteLargerThanMaximum_IsSizeLimit**: a chart whose data rectangle is 9000 pixels wide is a
`size-limit` error on one line with a hint, not an unexpected exception.

**SourceLoader_Probe_ModelWithDirectives_ListsModulesFunctionsAndDirectives**: a model with an `include`, a `use`, two
modules, and a function declared twice lists the names in source order (the repeated name kept) and the two directives
with their lines, although the files they name do not exist (probing opens no other file); it has one page, no pages
list, and the natural size 800x800.

**SourceLoader_Probe_SyntaxError_ThrowsScadErrorWithLocation**,
**SourceLoader_Load_FailedAssert_ThrowsScadError**, **SourceLoader_Probe_SourceTooLong_ThrowsCorruptInput**, and
**SourceLoader_Probe_DeeplyNestedExpression_ThrowsScadError**: a syntax error is a `scad-error` of one line that
starts with "SCAD syntax error", names the file, line, and column, and keeps the library's exception as its cause; a
failed `assert` is a `scad-error` with the message and the position; a model one character over the 4,194,304 the
library reads is `corrupt-input` ("exceeds the maximum length"); parentheses nested 400 deep are a `scad-error`.

**SourceLoader_Load_VegaLite_RendersInlineChartWithExpectedPixels**: the two-bar chart (a 200x100 data rectangle)
loads at the
laid-out size as a vector source of one page with no notes and a `render` operation (`width`, `height`, `timeZone`); the
corner is white, the bars have the default mark color `#4c78a8` at the points the layout puts them (computed from the
5-pixel padding and the 100-pixel bands, no pixel read back from the library), the pixel above the shorter bar and the
gap
between the bars are white; a scale of 2 doubles the size; a background replaces the white and is reported.

**SourceLoader_Load_VegaLiteComposition_DrawsEveryCellAtTheProbedSizeWithoutDiagnostics**: an `hconcat` of two 200x100
bar charts (more than 400 pixels wide with the axes of both) and a bar chart faceted into two columns (more than 200
pixels wide) are probed and loaded (also with strict mode): the picture has the probed size, there is no diagnostic
(strict mode has nothing to refuse), and bars in the default mark color are drawn in the left half and in the right half
of the picture, so every cell was drawn.

**SourceLoader_Load_VegaLite_MapsDiagnosticsAndStrictErrors**: a chart with an unknown property and a `geoshape` mark
with a `longitude` channel returns the
`vega-lite-warning` note and the `vl-mark-geoshape` and `vl-channel-geo` unsupported notes, each on one line with the
file, the
position, and the pointer; with strict mode the load is `unsupported-feature` naming `vl-mark-geoshape` and keeping the
library's
exception as its cause; malformed JSON is a `vega-lite-error` that starts with "Vega-Lite specification error", names
the
file, and keeps the library's exception; plain Vega named like a chart is a `vega-lite-error`; a missing file is
`input-not-found`.

**SourceLoader_Load_FieldWithoutType_ReportsInfoNoteAndStrictPasses**: the chart of issue #165 (a `bar` whose `x` is a
field without a type), loaded in strict mode, is drawn and returns exactly one note: source `vega-lite`, severity
`info`, code `vega-lite-info`, detail `vl-type-inferred`, the pointer `/encoding/x` as its location, and a message that
names the file, the field `'a'`, the `'x'` channel, and the inferred type `nominal`.

**SourceLoader_Load_VegaLite_MapsLimitFailuresToBudgetExceeded**: real failures of the library with a row limit of 1
and a
scene-item limit of 2, and one that is not a limit, are mapped: a limit is `budget-exceeded` with a hint and the
exception as
its cause, anything else is a `vega-lite-error` ("Vega-Lite render error: ...") without a hint; this pins the texts of
the
library that the mapping recognizes.

**SourceLoader_Load_VegaLite_MapsPaintLimitFailureToBudgetExceeded**: a real failure of the library for a chart that
paints more than a `MaxPaintedPixels` of 10 (whose message names `VegaLiteLimits.MaxPaintedPixels`) is
`budget-exceeded` with a hint and the exception as its cause, and not an error of the chart; this pins the text of the
paint limit that the mapping recognizes.

**SourceLoader_Load_VegaLite_MapsCompositionLimitFailuresToBudgetExceeded**: a real failure of the library for an
`hconcat` of two charts and for a facet of two cells, each with a view limit of 1 (whose message names
`the limit (MaxViews)`), is `budget-exceeded` with a hint and the exception as its cause; this pins the second text form
that the mapping recognizes.

**SourceLoader_Probe_VegaLiteLocalDataIsMeasuredFromSpecFolder**: a chart whose rows are in `bars.csv` in a sub folder
beside
its specification (the current directory being another folder) is probed and loaded from its path; it has the same
natural
size and the same pixels as the same chart with inline rows, no diagnostic, and the chart facts name the data as a `url`
reference to `bars.csv`.

**SourceLoader_Load_VegaLiteMissingDataMapsToVegaLiteError**: charts that name a missing file and a file of invalid
UTF-8 are each a `vega-lite-error` ("Vega-Lite render error: ...", "was not found", "is not valid UTF-8") on one line,
keeping the
library's `VegaLiteRenderException` as the cause, whether the chart is probed, loaded, or loaded in strict mode (never
an
empty chart); and a chart with an `https` URL loads with only the `vl-data-remote-url` diagnostic, nothing fetched,
while
strict mode makes it an `unsupported-feature` error naming the feature.

**SourceLoader_Load_VegaLiteDataOutsideTheRoots_ThrowsFileAccessDenied** and
**SourceLoader_Load_VegaLiteDataInTheParentFolder_IsReadByDefault**: a chart whose data is `../secret.csv` (which
exists) is, under `UnderRoots(charts)`, the error `file-access-denied` ("denied by the file-access policy 'roots'") on
one line with the library's `VegaLiteRenderException` as the cause, for `Probe(path, policy)`,
`Probe(InputReference, policy)`, a load, and a strict load, so the probe, which measures the chart and so reads its
data, is judged by the policy too; under the default policy the same chart is probed and loaded in strict mode with no
diagnostic.

**SourceLoader_VegaLiteDataOutsideTheRoots_IsNeverOpenedUnderThePolicy**: through the public APIs, the same chart
under `UnderRoots(charts)` is denied (`file-access-denied`) by `Probe(path, policy)`, by a load with the policy and by
`CanvasNetViewer.Render` with the policy, each with a `FileReferenceException` of kind `AccessDenied` and no real path
in its chain (a real path is set only once a file is open); on Windows the data file is held open without sharing
meanwhile, so any open attempt would fail differently. Facts probed under the default policy and loaded with the
restrictive one are refused with `usage-error`; the facts carry the policy they were probed with (`AllowAll` for
`Probe(path)`, the given instance for `Probe(path, policy)`).

**SourceLoader_Load_VegaLiteDataLimitMapsToBudgetExceeded**: real failures of the library for a file-backed chart opened
from its path, with a row limit of 1, a byte limit of 3, and no data folder at all (a chart parsed from a string), are
mapped by `MapVegaLiteRender`: the row and byte limits are `budget-exceeded` that name the limit (`MaxDataRows` and
`MaxDataBytes`) and keep the exception as the cause, and the chart without a data folder is a `vega-lite-error` ("no
base
directory, data path or file resolver"); this pins the texts of the library that the mapping recognizes.

**SourceLoader_Probe_VegaLiteSourceBeyondLimit_IsCorruptInput**: a chart one character over the limit of the library is
`corrupt-input` naming the limit, as for a model (the parity with SCAD that the design keeps on purpose).

**SourceLoader_Probe_VegaLiteParserLimits_AreSpecificationErrors**: a specification nested ten levels deeper than the
default depth limit and one with a string ten characters over the default string limit are each a `vega-lite-error`
that starts with "Vega-Lite specification error", names the limit, is on one line, and keeps the library's
`VegaLiteSpecException` as its cause; neither is `budget-exceeded`, as the SCAD nesting limit is a `scad-error`.

**SourceLoader_RenderAndMeasureChart_MapArgumentFailures**: an `ArgumentException` and an
`ArgumentOutOfRangeException` thrown by a render are `vega-lite-error` ("Vega-Lite render error: ...") that keeps the
exception as its cause; the same two thrown by a measure are `vega-lite-error`, except an
`ArgumentOutOfRangeException` for the parameter `options` (the size check of the library), which is `size-limit` with a
hint; a `VegaLiteRenderException` that reports a limit is still `budget-exceeded` through the render.

**SourceLoader_Probe_VegaLiteOverflowingDomain_IsNotSizeLimit**: a chart whose quantitative data runs from -1e308 to
1e308 (a domain whose span overflows a double, so that it has no ticks) is probed and measured at a size within the
image limits, so that it is neither `size-limit` nor an unexpected exception.

**SourceLoader_Probe_Mermaid_ReportsDiagramFacts**: `shipping.mermaid` is probed as the `Mermaid` kind with one page,
four channels, and transparency, at exactly the size `MermaidDocument.Measure` gives, with the facts `flowchart`,
supported, `TB`, the title `Shipping`, the accessible title `Shipping steps`, three nodes, two edges, and one subgraph,
and no chart facts or modules.

**SourceLoader_Load_Mermaid_DrawsAtTheNaturalSizeOverWhite**: `flow.mmd` loaded in strict mode is a vector source at the
probed size with a white corner, more than 500 pixels of the default node fill, no note, and the one operation `render`
with the fields `width`, `height`, and `background` `#FFFFFF`, in that order.

**SourceLoader_Load_MermaidSequence_ProbesAndDraws**: `sequence.mmd` is probed with the facts `sequence`, supported,
no direction or titles, two nodes (the participants), one edge (the message), and no subgraph; loaded in strict mode it
is drawn at the probed size with a white corner, more than 2,000 pixels of the default participant fill, and no note.

**SourceLoader_Load_MermaidClass_ProbesAndDraws**: `class.mmd` is probed with the facts `class`, supported, the
direction `TB`, no titles, two nodes (the classes), one edge (the relation), and no subgraph; loaded in strict mode it
is drawn at the probed size with a white corner, more than 2,000 pixels of the default node fill (the class boxes), and
no note.

**SourceLoader_Load_MermaidPie_ProbesAndDraws**: a pie chart titled `Pets` with three sections is probed with the
facts `pie`, supported, no direction, the title `Pets`, no accessible title, three nodes (the slices), no edge, and no
subgraph; loaded in strict mode it is drawn at the probed size with a white corner, exactly the pixels the library draws
over white, more than a tenth of its pixels not white, and no note.

**SourceLoader_Load_MermaidGantt_ProbesAndDrawsWithoutAClock**: a gantt chart of two sections with a dated task and a
critical task `after` it is probed with the facts `gantt`, supported, no direction, no titles, two nodes (the tasks),
no edge, and two subgraphs (the sections), 784 pixels wide; loaded in strict mode it is drawn with exactly the pixels
the library draws without a clock (no today line), and no note.

**SourceLoader_Load_MermaidMindmap_ProbesAndDraws**: a mindmap with the circle root `Garden`, the children `Soil` (with
`Compost`) and `Plants` (with the rectangle `Beans`) is probed with the facts `mindmap`, supported, no direction, no
titles, five nodes, four edges, and no subgraph; loaded in strict mode it is drawn at the probed size, which is the
library's size, with a white corner, exactly the pixels the library draws over white, more than a twentieth of its
pixels not white, and no note.

**SourceLoader_Load_MermaidPacket_ProbesAndDraws**: a `packet-beta` diagram titled `Frame` with the blocks `0-15`, `16`,
`+24` (split across the end of the first row), and `+7` is probed with the facts `packet`, supported, no direction, the
title `Frame`, no accessible title, four nodes (the blocks as written), no edge, and no subgraph, at 1026 by 141 pixels;
loaded in strict mode it is drawn at the probed size, which is the library's size, with a white corner, exactly the
pixels the library draws over white, more than a quarter of its pixels not white, and no note.

**SourceLoader_Load_MermaidGitGraph_ProbesAndDraws**: a `gitGraph BT:` git graph titled `History` with the commit `A`,
the branch `dev` with the commit `B`, and a cherry-pick of `B` onto `main` is probed with the facts `gitGraph`,
supported, the direction `BT`, the title `History`, no accessible title, three nodes (the commits, the cherry-pick
included), three edges (the links to their parents, two of them from the cherry-pick), and no subgraph, at 174 by 258
pixels; loaded in strict mode it is drawn at the probed size, which is the library's size, with a white corner, exactly
the pixels the library draws over white, more than a twentieth of its pixels not white, and no note.

**SourceLoader_Load_MermaidSizeAndBackground_FollowTheOptions**: a scale of 2 doubles both sides, a width of 300 keeps
the aspect ratio (the height rounded half away from zero), a 400 by 400 box is exactly that size with white above the
fitted diagram, and a background with zero alpha leaves the corner transparent while the nodes keep the default fill.

**SourceLoader_Load_MermaidTheme_IsAppliedAndValidated**: the theme `dark` draws more than 500 pixels of the dark node
fill and none of the default fill and lists `theme` `dark` in the operation; `Dark` (not the canonical name) is a
`usage-error` whose hint lists `default, base, dark, forest, neutral`, and `midnight` is a `usage-error` before a
missing file is looked for.

**SourceLoader_Load_MermaidUnsupportedType_IsOneNoteThenStrictError**: `journey.mmd` is probed with the facts
`journey`, not supported, no direction or titles, and zero counts; it loads as a 16 by 16 picture (twice the diagram
padding) that is white, with exactly one note (source `mermaid`, severity `unsupported`, code
`mermaid-diagram-unsupported`, on one line, at line 1) that says the type is not drawn by this version, that journey
diagrams are not supported, and that flowcharts are drawn; in strict mode it is `unsupported-feature` naming the
code, with a hint that says the type is not supported and mentions strict mode, and the library's
`MermaidUnsupportedFeatureException` as its cause.

**SourceLoader_Load_Mermaid_MapsWarningsAndUnsupportedFeatures**: a flowchart with a style declaration outside the
supported subset and a Font Awesome icon in a label has one warning (source `mermaid`, code `mermaid-warning`, detail
`mermaid-style-ignored`, a location after line 1 that the message names as `noisy.mmd:line:`) and one unsupported note
(code `mermaid-icon-unsupported`, no detail), each on one line.

**SourceLoader_Probe_MermaidInvalidText_IsMermaidError**: an unclosed bracket, an unknown diagram keyword (`drawing`),
and an unknown shape name are each a `mermaid-error` whose one-line message starts with "Mermaid syntax error: ", names
`bad.mmd:` and the library's code (`mermaid-syntax-error`, `mermaid-unknown-diagram`, `mermaid-shape-unknown`), with a
hint and the library's `MermaidSyntaxException` as the cause.

**SourceLoader_Probe_MermaidLimits_AreBudgetExceededAndCorruptInput**: a chain of one edge more than the default edge
limit is `budget-exceeded` naming `mermaid-limit-exceeded`, with a hint, and a diagram text longer than the default
text limit is `corrupt-input` naming the file.

**SourceLoader_MapMermaid_MapsByCode**: a `MermaidRenderException` with the limit code thrown by a render is
`budget-exceeded` with the library's hint and the exception as the cause; one with the render-failed code is the
`mermaid-error` "Mermaid render error: a.mmd:2:3: mermaid-render-failed: the layout failed" without a hint; and an
`ArgumentException` of a render is a `mermaid-error`.

**SourceLoader_Load_MermaidLargerThanMaximum_NeedsASizeOption**: a chain of 120 nodes from left to right is probed with
a natural width above 8192 pixels (the size read from the library's message, whose text this test pins), is `size-limit`
with a hint that names the scale that fits when it is loaded without a size option, and loads at a scale of 0.25 at a
quarter of the natural width with the default node fill.

**SourceLoader_Load_MermaidTruncatedOrDamaged_IsExpectedErrorOrLoads**: every prefix of `shipping.mermaid`, the empty
one included, either loads or is a `mermaid-error` or `corrupt-input`, never another exception, and 200 bytes of
garbage named `.mmd` are a `mermaid-error`.

**SourceLoader_Detect_PlantUmlExtensions_ReturnPlantUml**: the same text, whose message label holds an SVG element,
named
`seq.puml`, `Seq.PLANTUML`, and `seq.pu` is a PlantUML diagram, and so is SVG content with the extension `.puml`; an
include fragment named `part.iuml` is `unsupported-format`; the kind is a vector kind and a diagram, not a chart or a
document, and its format name is `plantuml`. The fallback theory maps garbage named `.puml`, `.PlantUML`, and `.pu` to
`plantuml`.

**SourceLoader_Probe_PlantUmlSequence_ReportsDiagramFacts**: `sequence.puml` is probed as the `PlantUml` kind with one
page, four channels, and transparency, at exactly the size `PlantUmlDocument.Measure` gives, with the facts `sequence`,
supported, no direction, the title `Order`, no accessible title, 2 participants, 2 messages, and no box.

**SourceLoader_Load_PlantUmlSequence_DrawsAtTheNaturalSizeOverWhite**: `sequence.puml` loaded in strict mode is a vector
source at the probed size with a white corner, more than 200 pixels of the participant fill, no note, and one `render`
operation with the width and the height only.

**SourceLoader_Load_PlantUmlActivity_ProbesAndDraws**: `activity.plantuml` is probed with the facts `activity`,
supported, and the counts of the library (at least five nodes), and loaded in strict mode with more than 200 pixels of
the action fill and no note.

**SourceLoader_Load_PlantUmlSizeAndBackground_FollowTheOptions**: a scale of 2 doubles both sides, a width of 300 keeps
the aspect ratio, a 400 by 400 box is exact, and a background with zero alpha gives a transparent corner with the
participants still drawn and the background in the `render` operation.

**SourceLoader_Load_PlantUmlClass_ReportsFactsAndDraws**: `class.pu` is probed with the facts `class`, supported, 2
nodes, 1 edge, and no subgraph, and loaded in strict mode with more than 200 pixels of the class fill and no note.

**SourceLoader_Load_PlantUmlState_ReportsFactsAndDraws**: `state.puml` (a composite state with its own start) is probed
with the facts `state`, supported, 5 nodes, 5 edges, and 1 subgraph, and loaded in strict mode with more than 200
pixels of the state fill, more than 50 pixels of the start and end color, and no note.

**SourceLoader_Load_PlantUmlDescription_ReportsFactsAndDraws**: `usecase.puml`, `component.puml`, and
`deployment.puml` are probed with the facts `usecase` (3 nodes, 3 edges), `component` (4 nodes, 3 edges), and
`deployment` (3 nodes, 2 edges), each supported with 1 subgraph (its container), and loaded in strict mode with more
than 200 pixels of the element fill, more than 100 dark pixels of the outlines and texts, and no note.

**SourceLoader_Load_PlantUmlUnsupportedType_IsOneNoteThenStrictError**: `legacy.pu` is probed with the facts
`activity-legacy`, not supported, and zero counts, is an empty 20 by 20 picture with exactly one located one-line note
(source `plantuml`, severity `unsupported`, code `plantuml-diagram-unsupported`), and in strict mode is
`unsupported-feature` naming the code, with a hint that names strict mode and the library's
`PlantUmlUnsupportedFeatureException` as its cause.

**SourceLoader_Load_PlantUml_MapsWarningsAndUnsupportedFeatures**: a diagram with `!theme cerulean` and an ignored
`skinparam` has one warning (source `plantuml`, code `plantuml-warning`, detail `plantuml-skinparam-ignored`, line 3,
named `noisy.puml:3:` in its message) and one unsupported note (`plantuml-theme-unsupported`, line 2), each on one line.

**SourceLoader_Probe_PlantUmlInvalidText_IsPlantUmlError**: a statement no parser accepts, an unknown `@startDrawing`
tag, and a missing include are each a `plantuml-error` whose one-line message starts with "PlantUML syntax error: ",
names `bad.puml:` and the library's code (`plantuml-syntax-error`, `plantuml-unknown-diagram`,
`plantuml-include-failed`), with
the library's `PlantUmlSyntaxException` as the cause.

**SourceLoader_Load_PlantUmlInclude_FollowsTheFileAccessPolicy**: `included.puml`, whose participants come from
`parts/people.iuml`, is probed with two participants and one message and drawn in strict mode with the participant
fill; a diagram under `site/` that includes `../outside.iuml` is `file-access-denied` ("PlantUML include denied") with
a hint when the policy allows only `site/`.

**SourceLoader_Probe_PlantUmlLimits_AreBudgetExceededAndCorruptInput**: one message more than the default edge limit is
`budget-exceeded` naming `plantuml-limit-exceeded`, with a hint, and a diagram whose statements are longer than the
default text limit is `corrupt-input` naming the file.

**SourceLoader_MapPlantUml_MapsByCode**: a `PlantUmlRenderException` with the limit code is `budget-exceeded` with the
library's hint and the exception as its cause; one with the render-failed code is the `plantuml-error` "PlantUML render
error: a.puml:2:3: plantuml-render-failed: the layout failed" without a hint.

**SourceLoader_Load_PlantUmlTruncatedOrDamaged_IsExpectedErrorOrLoads**: every prefix of `activity.plantuml`, the empty
one included, either loads or is a `plantuml-error` or `corrupt-input`, never another exception, and 200 bytes of
garbage named `.puml` are a `plantuml-error`.

**SourceLoader_Detect_MathMlExtension_ReturnsMathMl**: an equation whose text holds an SVG element, named `eq.mml` and
`Eq.MML`, is a MathML equation, and so is SVG content with the extension `.mml`; the same kind of text named
`eq.mathml` is `unsupported-format` (no content sniffing and no long extension); the kind is a vector kind and an
equation (`IsEquation`), not a diagram, a chart, or a document, a PlantUML diagram is not an equation, its format name
is `mathml`, and the extension table maps `.mml` to it.

**SourceLoader_Probe_MathMlEquation_ReportsEquationFacts**: `quadratic.mml` is probed as the `MathMl` kind with one
page, four channels, and transparency, at exactly the size `MathMlDocument.Measure` gives, with the facts `block`, the
element count of the document, the measured baseline, the text alternative ("x equals minus b ..."), no annotation
encodings, and no diagram or chart facts; an equation in its own (inline) display mode with two annotations reports
`inline`, the encodings `application/x-tex` and the empty one, and no text alternative.

**SourceLoader_Load_MathMlEquation_DrawsAtTheNaturalSizeOverWhite**: `quadratic.mml` loaded in strict mode is a vector
source of the probed size, with an opaque white corner, more than 100 ink pixels, no note, and the one operation
`render` with only the width and the height.

**SourceLoader_Load_MathMlSizeAndBackground_FollowTheOptions**: a scale of 3 gives exactly the size the library
measures at that scale, with more ink; a box of 400 by 300 with a yellow background is exactly that size with yellow in
the margin and the `background` field `#FFFF00` in its operation; a zero-alpha background leaves the corner
transparent.

**SourceLoader_ProbeInputReference_MathMlDisplayFragment_ChoosesTheDisplay**: a summation with limits, which is inline
by default, is drawn at the probed size inline and taller with the display mode `block` (the operation names
`display` `block` and the facts of the load say `block`); `#display=BLOCK` probes the input in block mode, at the size
of the block render, with `MathMlDisplay.Block` in its selection; an undefined display value in the options is
`usage-error`.

**SourceLoader_Load_MathMl_MapsWarningsAndUnsupportedFeatures**: an equation with a length without a unit and an
`mfenced` on line 2 has one warning (source `mathml`, code `mathml-warning`, detail `mathml-attribute-invalid`, the file
and line 2) and one unsupported note (`mathml-element-unsupported`, line 2, naming `mfenced`), and is still drawn.

**SourceLoader_Load_MathMlUnsupportedElementStrict_IsUnsupportedFeature**: the same `mfenced` loaded in strict mode is
`unsupported-feature` with the detail code `mathml-element-unsupported`, the file and line 2, the library's
`MathMlUnsupportedFeatureException` as its cause, and the strict-mode hint.

**SourceLoader_Probe_MathMlInvalidText_IsMathMlError**: a mismatched end tag, an unknown entity on line 2, a root
that is not `math`, an empty text, and a blank text are each a `mathml-error` with the detail code
`mathml-syntax-error`, the file and the line (1, 2, 1, 1, 1), a message that starts with "MathML syntax error: ", a
hint, and the library's `MathMlSyntaxException` as the cause.

**SourceLoader_ProbeInputReference_MathMlInvalidDisplay_IsImageFragmentInvalid**: `#display=wide` is
`image-fragment-invalid` naming the parameter and the value; `#theme=dark` is probed as the equation, with no display in
the selection and the one warning `image-fragment-unknown-parameter`.

**SourceLoader_Probe_MathMlLimits_AreBudgetExceededAndCorruptInput**: an equation nested 300 rows deep is
`budget-exceeded` naming `mathml-limit-exceeded` and `MaxNestingDepth`, with a hint, and a text one character longer
than the default text limit is `corrupt-input` naming the file and `MaxTextSize`.

**SourceLoader_MapMathMl_MapsByCode**: a `MathMlRenderException` with the limit code is `budget-exceeded` with the
library's hint (or "Simplify the equation." without one), the detail code, and the exception as its cause; one with the
render-failed code is the `mathml-error` "MathML render error: a.mml:2:3: mathml-render-failed: the layout failed" with
the location and without a hint.

**SourceLoader_Load_MathMlTruncatedOrDamaged_IsExpectedErrorOrLoads**: every prefix of `quadratic.mml`, the empty one
included, either loads or is a located `mathml-error`, never another exception; 200 bytes of garbage named `.mml` are
a `mathml-error`, and the whole text loads.

**SourceLoader_Detect_TexExtension_ReturnsMathMl**: an equation whose text holds an SVG element, named `eq.tex` and
`Eq.TEX`, is a MathML equation, so is SVG content with the extension `.tex`, and the extension table maps `.tex` to the
kind.

**SourceLoader_KindOfFile_TexEquation_IsNotALinkKind**: the kind of a link to `eq.tex` or `Eq.TEX`, also with a
fragment, is unknown, while a link to `eq.mml` still names the equation kind.

**SourceLoader_Probe_TexEquation_ReportsEquationFacts**: a quadratic formula in a `.tex` file without delimiters is
probed as the `MathMl` kind with one page, four channels, and transparency, at exactly the size `MathMlDocument.Measure`
gives for the same text in block display, with the display `block`, the baseline, more than ten elements, and the
annotation encoding `application/x-tex`.

**SourceLoader_Probe_TexDelimiters_SetTheDisplay**: the text `x^2` without delimiters, between `$`, `\(`, `$$`, and
`\[`, and with white space and line breaks around the delimiters is probed with the display `block`, `inline`, `inline`,
`block`, `block`, `inline`, and `block`; the size is that of the text without delimiters in the same display and the
number of elements is the same.

**SourceLoader_StripMathDelimiters_KeepsEveryPosition**: the four delimiter pairs are replaced by spaces and the length
of the text and every position stay; a closing `$` that a backslash escapes, a lone `$`, an empty text, and a text
without delimiters stay as written and are block equations.

**SourceLoader_Load_TexDisplayFragment_OverridesTheDisplay**: a summation with limits in a `.tex` file is block, the
`display=inline` fragment probes and draws it inline and lower than the block picture, the inline picture has the size
of the probe, and the render operation names the display.

**SourceLoader_Load_TexEquation_DrawsAtTheNaturalSizeOverWhite**: the Gaussian integral between `$$` loaded in strict
mode is a vector picture of the probed size, white in the corner, with ink and without a note, and a scale of 2 lays it
out again at about twice the size.

**ImageRenderer_Execute_TexToSvg_WritesTheEquationAtThePictureSize**: a fraction in a `.tex` file written to a `.svg`
output is one page of the SVG format at the probed size, without a note, well-formed SVG with text and a rectangle for
the bar.

**SourceLoader_Load_TexGalleryExamples_RenderStrictWithoutDiagnostics**: every `tex-*.tex` file of the user guide
gallery (at least five) loads in strict mode without a diagnostic and with ink.

**SourceLoader_Probe_TexSyntaxError_IsMathMlErrorLocatedInTheFile**: a fraction that is not closed, on line 2 of a file
between `$$` signs, is a `mathml-error` with the detail code `mathml-tex-syntax-error`, the file name in the message, a
hint, and the location at line 2 (the delimiters kept their places).

**SourceLoader_Probe_TexInvalidUtf8_IsMathMlErrorLocatedAtTheMalformedByte**: a file with a byte-order mark, a line, a
multibyte letter and then a byte that is not valid UTF-8 is a `mathml-error` with the detail code `mathml-syntax-error`,
the file name and `UTF-8` in the message, a hint, and the location at the malformed byte (line 2, column 5, the mark
and the multibyte letter counted as characters), never replacement characters in the equation; the same file with a mark
and a valid letter is read.

**SourceLoader_Load_TexUnsupportedCommand_IsNoteOrStrictError**: `\color` in a row is drawn with one unsupported note
named `mathml-tex-command-unsupported` at line 1, and in strict mode is `unsupported-feature`.

**SourceLoader_Probe_TexLimits_AreCorruptInputAndBudgetExceeded**: a TeX text one character longer than the default text
limit is `corrupt-input` naming the file and `MaxTextSize`, and a text of 2,000 nested groups is `budget-exceeded`
naming `mathml-limit-exceeded`.

**SourceLoader_Probe_Pdf_ListsPagesWithSizeAndRotation**, **SourceLoader_Probe_Pptx_ListsSlidesWithPresentationSize**,
and **SourceLoader_Probe_Vsdx_ListsPagesWithNamesAndSizes**: the PDF lists 144x96 and (rotated) 96x144 points with the
rotation, the presentation two slides of 360x270 points, and the drawing the pages `First` and `Second` with their
own sizes; each in pixels at 96 dpi as well.

**SourceLoader_Load_LosslessRaster_KeepsEveryPixel** and **SourceLoader_Load_GifJpegAndJpeg2000_MatchTheCodecs**:
PNG, BMP, and TIFF load with exactly the generated pixels; the GIF loads with its palette image; the JPEG and the
JPEG 2000 image equal what their codecs decode; none reports operations, diagnostics, or echo.

**SourceLoader_Load_FirstPage_RendersOverWhiteAt96Dpi**, **SourceLoader_Load_SecondPage_RendersThatPage**, and
**SourceLoader_OpenPages_EveryPage_MatchesLoadingEachAlone**: each document renders its first page at 96 dpi with its
rectangles where the document puts them and white elsewhere (vector, one `render` operation, no notes); page 2 is the
rotated PDF page (displayed size, yellow square at the top left), the second slide, and the second drawing page of
its own size; both pages loaded in reverse order from one opened source equal the pages loaded alone.

**SourceLoader_Load_PageThatDoesNotExist_ThrowsPageOutOfRange**: page 0 and page 3 of a document, and page 2 of a PNG
and of an SVG, are `page-out-of-range` with a message naming the page and the file.

**SourceLoader_Load_Dpi_SizesThePage**, **SourceLoader_Load_Dpi_MatchesTheLibraryRender**, and
**SourceLoader_Load_DpiNotUsable_ThrowsUsageError**: resolutions from 48 to 192 dpi give the documented pixel sizes for
each document (with rounding half away from zero), the dpi is recorded in the `render` operation, the PDF at 120 dpi
equals the library's own render at 120 dpi pixel for pixel; zero and not-a-number are `usage-error`, and so is a
fractional resolution for a drawing.

**SourceLoader_Load_SizeOptions_ActOnTheNaturalSize** and **SourceLoader_Load_WidthAndHeight_FitsThePageInsideTheBox**:
scale, width, and height act on the page's size at the resolution; two sides given together fit the page inside that
box without stretching it, centered over the background (white or green), recording a `fit` operation, and need no
fitting when the box has the page's aspect ratio.

**SourceLoader_BoxOptions_VectorKinds_SetBoxAndClearScale**, **SourceLoader_BoxOptions_RasterKinds_AreUnchanged**,
**SourceLoader_BoxOptions_NullArguments_ThrowArgumentNullException**, and
**SourceLoader_Load_VectorWithBox_RendersNativelyAtBox**:
for each vector kind the box options carry the box and no scale and keep every other option; for each raster kind the
very same options come back; null arguments throw; an SVG loaded with the box options is exactly the box, and a 480x360
slide loaded into a 300x300 box is 300x225 centered with bands of the background above and below.

The fit of a raster into a box is the core `Surface.FitInto`, verified by its own tests (see *SurfaceTransforms Unit
Verification Design*, `canvas/surface-transforms.md`); the loader's tests above check that the options it builds
and the pixels it fits agree with it.

**SourceLoader_Load_Background_IsWhatThePageIsRenderedOver**: a transparent background leaves an unpainted pixel
transparent and black gives black, for each document; the `render` operation names the background.

**SourceLoader_Load_DefaultOptions_DrawsIsometricOrthographicAt800** and
**SourceLoader_Load_DefaultOptions_MatchesTheLibraryRender**: the model fixture loads at 800x800 as a vector source
with no notes and one `render` operation (view `iso`, azimuth 45, the library's isometric elevation, `orthographic`,
the size, and `#FFFFFF`), white in the corner and covered in the middle; at 64x64 the pixels equal the library's own
render of the same model with an orthographic projection.

**SourceLoader_Load_EachNamedView_IsDistinctAndDeterministic**, **SourceLoader_ScadViews_HaveTheDocumentedAngles**,
**SourceLoader_Load_OppositeViews_HaveMirroredSilhouettes**,
**SourceLoader_Load_AzimuthAndElevationOverride_ReplaceTheViewAngles**,
**SourceLoader_Load_ViewName_IsCaseInsensitiveAndValidated**, and
**SourceLoader_Load_Perspective_DiffersFromOrthographic**:
a model that looks different from every side (a slab with a tower near one corner and a sphere near the opposite one)
is drawn from each of the seven views twice; each picture is neither empty nor full, the same both times, and no
two views give the same picture; the table has the angles iso (45 and the isometric elevation), front (0, 0), back
(180, 0), left (270, 0), right (90, 0), top (0, 90), and bottom (0, -90) in the order of the help; the covered pixels
of front and back, and of left and right, are mirror images of each other to within a twentieth of the covered area;
an azimuth of 90 on the front view equals the right view, an elevation of 90 equals the top view, and an override
alone starts from `iso`; the name is accepted in any case and another name is a `usage-error` whose hint lists the
views; a perspective view differs from the orthographic one and says so in its operation.

**ScadViewOptions_IsViewExplicit_FollowsTheRules**: a default `ScadViewOptions`, one with the view named `ISO` (any
case), and one that only asks for a perspective projection are not explicit; one with `ViewGiven` set (which the
command line
sets for every `--view`, even `--view iso`), one with an azimuth of 0, one with an elevation of 0, and one with a view
named `top` are explicit. Only an explicit view is passed to the library, so these rules decide who chooses the view.

**SourceLoader_Load_FlatModel_UsesTheTopViewUnlessAViewIsChosen**: a model that is entirely 2D (a centered 20 by 10
square) loaded with the default options reports the view `top` with azimuth 0 and elevation 90 in its `render`
operation, and its center pixel is exactly the flat gray (180, 180, 180, 255); loaded with `ViewGiven` set (the
isometric
view asked for) it reports `iso` and is a different picture; loaded with the view `front` it reports `front`.

**SourceLoader_Load_SizeOptions_FollowTheNaturalSize**, **SourceLoader_Load_Background_IsWhiteColoredOrTransparent**,
**SourceLoader_Load_DefaultColor_ColorsUncoloredSurfaces**, and
**SourceLoader_Load_ModelWithoutGeometry_IsTheBackground**:
a scale of 0.1 gives 80x80, a width of 50 gives 50x50, two sides are exact, and a width over the limit is
`size-limit`; the background is white by default, blue when given, and transparent when it has no alpha (the corner
is clear and the middle covered), each named in the operation; a plain cube is gray, red with a default color, and a
cube the model colors blue stays blue; an empty model, a model of only comments, and one that only defines things
draw nothing but the background.

**SourceLoader_Load_Defines_ChangeTheModel**, **SourceLoader_Load_Defines_AreDescribedByNameAndType**,
**SourceLoader_Load_DefineWithInvalidName_ThrowsUsageError**, and **SourceLoader_Load_Time_SetsTheSpecialVariable**: a
number, a flag, and a text each replace the assignment in a parametric model and give four different pictures; the
operation lists them as `name=value` in name order with text in quotes; a name with a dollar sign in the middle is
a `usage-error` that mentions the model definition; `$t` changes the model and is listed only when given.

**SourceLoader_Load_EchoWarningAndUnsupported_AreReturned** and
**SourceLoader_Load_UnsupportedFeatureInStrictMode_ThrowsUnsupportedFeature**: a model that echoes, calls a module
that does not exist, and uses `surface` returns the echo line with its `ECHO:` prefix, a `scad-warning` note with the
position, and an `unsupported` note whose code is `scad-module-surface`, and the picture is still drawn; with strict
mode
the same model is an `unsupported-feature` error that names the feature and the position in one line, with a hint
that mentions strict mode.

**SourceLoader_Load_TriangleLimitExceeded_ThrowsBudgetExceeded**, **SourceLoader_Load_TriangleLimitLargeEnough_Loads**,
**SourceLoader_Load_EvaluationLimitExceeded_ThrowsBudgetExceeded**, and
**SourceLoader_MapScadEvaluation_LimitAndOtherFailures_MapToTheirCodes**: a limit of one triangle is `budget-exceeded`
with "Triangle limit exceeded (limit 1)", the position, and a hint that names `ScadViewOptions.MaxTriangles`; a limit of
100,000 loads and is recorded in the operation; runaway recursion and a loop of a billion iterations are
`budget-exceeded` with a hint that the limit cannot be raised; a library failure worded with a limit, or caused by the
renderer's budget, maps to `budget-exceeded`, and any other failure to `scad-error`.

**SourceLoader_Load_IncludeAndUse_AreReadFromTheModelFolderAndBelow**,
**SourceLoader_Load_NestedInclude_IsRelativeToTheIncludingFile**, **SourceLoader_Load_MissingInclude_ThrowsScadError**,
**SourceLoader_Load_IncludeOutsideTheRoots_ThrowsFileAccessDenied**,
**SourceLoader_Load_IncludeOutsideTheModelFolder_IsReadByDefault**, and
**SourceLoader_Load_IncludeCycleAndBrokenInclude_ThrowScadError**: a model that includes a module from a subfolder and
uses a function from another file draws the same picture as the same model in one file, with no notes; an include
inside an included file is relative to that file; an `include` and a `use` of a file that does not exist are a
`scad-error` that starts with "SCAD include not found", names the position, and has the hint that a file is looked up
relative to the folder of the file that names it; an include of an existing file next to the model's folder is drawn
in strict mode under the default policy and, under `UnderRoots(model)`, is the error `file-access-denied` ("denied by
the file-access policy 'roots'") with a hint; an include cycle and a syntax error in an included file are
`scad-error`, the latter naming the
included file and the position.

**SourceLoader_Read_ScadExceptions_AreMappedToErrorCodes**: the library's syntax and evaluation exceptions map to
`scad-error`, an evaluation exception worded with a limit to `budget-exceeded`, and its unsupported-feature exception
to `unsupported-feature`; each keeps the position in one line and the exception as its cause.

**SourceLoader_Load_TruncatedAndGarbageModels_GiveAPictureOrToolException** and
**SourceLoader_Load_StressModels_GiveAPictureOrToolException**: a model with several kinds of statement (a variable,
a function, a module, a boolean, a loop, an echo) cut after every seventh character, garbage of four sizes, and some
forty stress models (huge numbers, a negative or zero size, wrong argument types, extrusions and hulls of nothing,
unsupported modules such as `import` and `surface`, runaway recursion, a list of a million elements, a byte-order
mark, a NUL byte, non-ASCII names, modifier characters) are probed and drawn at 16x16 pixels; each either gives a
picture or raises a `ViewerException` - any other exception type fails the test, which is how a gap in the allow-list
would be found. None was found.

**SourceLoader_Load_SizeBeyondMaximum_ThrowsSizeLimit**: a resolution or a width that makes a page larger than 8192
pixels is `size-limit`.

**SourceLoader_Load_PptxMetafilePicture_IsSkippedAndReported**,
**SourceLoader_Load_PptxMetafilePictureStrict_ThrowsUnsupportedFeature**,
**SourceLoader_Load_PptxUnsupportedShape_IsSkippedAndReported**,
**SourceLoader_Load_PptxUnsupportedShapeStrict_ThrowsUnsupportedFeature**,
**SourceLoader_Load_VsdxUnsupportedRow_IsReportedAndStrictRefuses**,
**SourceLoader_Load_PdfWithUnreadableFont_IsReportedAndStrictRefuses**, and
**SourceLoader_Load_PdfWithNothingLeftOut_HasNoDiagnosticsEvenWhenStrict**: an EMF picture is skipped with one `pptx`
note (code `pptx-image-metafile`, page 1) and the rest of the slide is drawn, with none on slide 2; strict mode makes it
`unsupported-feature` naming the file; a shape with a preset that does not exist is skipped with one `pptx` note (code
`pptx-preset-geometry`, page 1, one line naming the slide), and is `unsupported-feature` with the feature token in the
message when strict; an unknown geometry row is one `vsdx` note
(`vsdx-geometry-row-FutureRowKind`) with the page drawn, and `unsupported-feature` when strict; a PDF page that shows
text in a font whose `/FontFile3` is not a font is drawn with one `pdf` note (code
`pdf-font-fontfile3-unrecognized-shape`, page 1, naming the font `Broken` and the reason) and is `unsupported-feature`
when strict; a PDF with nothing left out has no notes and strict mode changes nothing.

**SourceLoader_Load_SvgBackground_TransparentKeepsAlphaColorFlattens** and
**SourceLoader_Load_Svg_RendersNaturalSizeOverWhite** and
**SourceLoader_Load_SvgWithSizeOptions_RendersAtRequestedSize**: the SVG fixture renders at 100x80 with the red
and blue squares where the drawing puts them, white where it is empty, and the half-transparent green flattened to
light green; scale, width, height, and exact sizes render at that size (the drawing is at the proportional place
when the aspect ratio is kept); a transparent background keeps alpha and a given color replaces white; the
operations list says what happened.

**SourceLoader_Load_SvgEmbeddingPng_DrawsPictureAndListsEmbedOperation**,
**SourceLoader_Load_SvgEmbeddingScad_DrawsModelOverTransparentBackground**,
**SourceLoader_Load_SvgEmbeddingVegaLite_KeepsChartBackgroundOpaque**,
**SourceLoader_Load_SvgEmbeddingNestedSvg_ListsOnlyTheOuterEmbedOperation**,
**SourceLoader_Load_SvgEmbeddedSvgUnderSkew_FillsItsPlacement**, and
**SourceLoader_Load_SvgEmbeddingByFileName_DrawsListedTypesAndSkipsOthers** (`SourceLoaderSvgImageTests.cs`; each test
writes the files beside a 40 by 40 red SVG in a temporary folder): a green PNG is drawn in its placement with red
around it, no notes, and one `embed` operation (`href`, `format` `png`, and its natural width of 4); the model fixture
is
drawn at the size of its placement (80 pixels at `--scale 2`) with the red diagram at the corner (a transparent
background); the chart fixture is opaque white in its placement, red below it, and drawn at the size of the
placement; `sub/inner.svg` draws `sub/img.png` although the outer folder has no such file, and only the outer
`sub/inner.svg` is an `embed` operation (the picture it embeds is not listed); a nested SVG file that is green over its
whole 20 by 10 viewBox, placed 20 by 10 under `skewX(30)` and under `scale(1,2)` at `--scale 2`, is green near the four
corners and at the center of each transformed placement and red just outside each side, with no notes (as in Edge,
the nested file fills its placement and is not drawn smaller or squashed); a PDF named `.pdf` and a chart named
`.vl.json` are drawn (formats `pdf` and `vega-lite`) while the same contents named `.bin` and `.json` are two
`svg-image-unresolved` warnings (the type is decided by the file name).

**SourceLoader_Load_SvgEmbeddingEscapingReference_IsUnresolvedWarning** (two references: a drive path that does not
exist, or is not valid on Linux and macOS, and an `https` URL, with a valid picture one folder above the SVG; the many
forms of reference are tested in the core `FolderImageResolver` tests),
**SourceLoader_Load_SvgEmbeddingParentReference_UnderRoots_IsAccessDeniedWarning**,
**SourceLoader_Load_SvgEmbeddingParentReference_Default_IsDrawn**,
**SourceLoader_Load_SvgEmbeddingSymbolicLink_NoSymlinks_IsAccessDeniedWarning**,
**SourceLoader_Load_SvgEmbeddingSymbolicLink_Default_IsDrawn** (both skipped where a file link cannot be created), and
**SourceLoader_Load_SvgEmbeddingMissingAndUnknownFiles_AreWarnings**: each unresolvable reference is the one
`svg-image-unresolved` warning (source `svg`, severity `warning`) naming the reference, nothing is drawn, and there
is no `embed` operation; `../secret.png` is drawn under the default policy and, under `UnderRoots(site)`, is the one
`image-access-denied` warning naming the reference with nothing drawn and the error `file-access-denied` in strict
mode; a reference through a file symbolic link is drawn by default and is the `image-access-denied` warning under
`NoSymlinks`; a missing file and a text file are two warnings. The file-access policy, the dispatch, the cycle, depth,
and count limits, and the file URI rules are verified by the `ImageSources` subsystem tests and the Viewer tests.

**SourceLoader_Load_SvgEmbeddingUnderRootsWrittenInAnotherLetterCase_IsDrawn** (Windows, macOS): in a temporary folder
that ignores letter case, a picture beside the SVG file in `site` is drawn in strict mode, with no diagnostic, under
`UnderRoots` given `site` in upper case: the real path of the picture and the real location of the root are compared
exactly, both in the letter case stored on disk. The scenario probes the folder and skips where it compares letter
case.

**SourceLoader_Load_SvgEmbeddingTooLargePicture_IsWarningThenStrictError**: a 33-byte PNG that only declares 9000 by
9000
pixels in a 10 by 10 placement is the one warning `svg-image-too-large` (source `svg`, severity `warning`), not an
`svg-image-unresolved` warning, with the diagram unchanged; with strict mode it is an `unsupported-feature` error with
the message `'diagram.svg' embeds 'huge.png', which was not drawn: ...` and a hint naming `svg-image-too-large`.

**SourceLoader_Load_SvgEmbeddingModelWithNotes_MergesDiagnosticsAndEcho**,
**SourceLoader_Load_SvgEmbeddingStrict_UnresolvedAndUnsupportedAreErrors**,
**SourceLoader_Load_SvgEmbeddingBrokenFile_FailsWithItsCodeNamingBothFiles**,
**SourceLoader_Load_SvgEmbeddingBrokenFileInNestedSvg_NamesTheNestedFile**,
**SourceLoader_Load_SvgEmbeddingOuterOptions_DoNotReachEmbeddedFiles**, and
**SourceLoader_Load_SvgWithoutEmbeddedFiles_ReportsNothingExtra**: a model that echoes and uses `offset` gives an
`unsupported` note from `scad` whose message starts with `part.scad:` and keeps the echo line; with strict mode a
missing reference and the unsupported feature are `unsupported-feature` errors (the first with the message
`'missing.svg' embeds 'nothing.png', which was not drawn: ...` and the hint naming the code) while an SVG file without
references is unchanged; a truncated PNG, a model with a syntax error, and a chart with a missing data file are errors
with
`corrupt-input`, `scad-error`, and `vega-lite-error` whose messages name both `diagram.svg` and the embedded file; a
model with a syntax error inside `inner.svg`, which `outer.svg` embeds, names `'inner.svg' embeds 'bad.scad'`; a
scale of 3 and an unknown view name do not reach the embedded files (the raster keeps 4 pixels, the model is drawn at
30 pixels without a `usage-error`); the SVG fixture with strict mode has no notes, no echo, and no `embed` operation.

**SourceLoader_Load_SvgHandDrawnArrowhead_IsAWarningThatNeverFails**: an SVG file with a filled triangle drawn by hand
on the end of a line loads with and without strict mode, each time with one `svg` `warning` note with the code
`svg-arrowhead-shape` whose one-line message contains `'canvasnet help svg arrows'`.

**SourceLoader_Load_SvgTextNotDrawn_IsUnsupportedAndStrictFails**: an SVG file with a text on a `textPath` loads with
one `svg` `unsupported` note with the code `svg-text-not-drawn` that names `textPath`; with strict mode the load fails
with `unsupported-feature` and a message that names the code.

**SourceLoader_Load_NestedSvgTextNotDrawn_IsReportedForTheLink**: an SVG file that embeds an SVG file whose text is on
a `textPath` loads with an `unsupported` `svg-text-not-drawn` note; with strict mode the load fails with
`unsupported-feature`.

**SourceLoader_ComputeTargetSize_SizeOptions_FollowsPolicy** and
**SourceLoader_Load_RasterWithWidth_ResizesKeepingAspectRatio**: the size policy for none, scale, width, height, and
both, with rounding and the one-pixel minimum; a raster is resized and the operation recorded.

**SourceLoader_ComputeTargetSize_BeyondMaximum_ThrowsSizeLimit**,
**SourceLoader_Load_PngLargerThanMaximum_ThrowsSizeLimitBeforeDecoding**, and
**SourceLoader_Load_SvgWithHugeNaturalSize_NeedsSizeOption**: exact, scaled, aspect-derived, and natural sizes beyond
8192 are `size-limit` with messages and hints that say which size is too large; a size that follows the natural size (no
option, or a scale) names the scale that fits in the message, the hint
(`Use a scale of 12 or less, or a smaller width or height.`, which names no option of the command-line tool), and the
exception's `Data`, while an exact size has the hint `Use a smaller scale, width, or height.`; 8192 itself is allowed; a
PNG header declaring 9000x9000 is refused for its size (not as corrupt) while probing still reports it; an SVG of
100000x50 is refused at its natural size and renders at a width that is allowed.

**SourceLoader_FitScale_NaturalSize_RoundsDownToTwoDigits**: the scale that fits is the maximum over the larger side
rounded down to two significant digits without trailing zeros (14374 pixels wide or tall gives `0.56`, 20000 gives
`0.4`, 8193 gives `0.99`, 1000000 gives `0.0081`, 640 gives `12`), and the larger side at that scale fits.

**SourceLoader_Load_RasterBackground_FlattensOnlyWhenAsked** and
**SourceLoader_FormatColor_OpaqueAndTranslucent_FormatsHex**:
a raster keeps its transparency by default and with a transparent background, and is flattened when a color is
given; colors are written `#RRGGBB` or `#RRGGBBAA`.

**SourceLoader_Load_JpegWithExif_AppliesOrientationUnlessDisabled** and
**SourceLoader_Load_JpegWithExifAndWidth_SizesTheOrientedImage**: orientations 6 and 8 swap the size, 3 keeps it, 1
changes nothing, and `AutoOrient = false` leaves the stored image; the operation is recorded; a requested width
applies to the upright image and the result equals orient-then-resize. (The reading of every orientation and the
mapping of the pixels are verified by `JpegCodecExifTests.cs` and `SurfaceExifOrientationTests.cs` in the core test
project.)

**SourceLoader_Load_DamagedFile_ThrowsToolExceptionOrLoads**,
**SourceLoader_Load_DamagedDocument_ThrowsToolExceptionOrLoads**,
**SourceLoader_Load_GarbageWithKnownExtension_ThrowsCorruptInput**,
**SourceLoader_Load_MalformedSvg_ThrowsCorruptInput**, **SourceLoader_Load_PackageWithBrokenPart_ThrowsCorruptInput**,
**SourceLoader_Read_AllowListedExceptions_AreMappedToErrorCodes**,
**SourceLoader_Read_MultiLineMessage_IsReducedToOneLine**, and **SourceLoader_Read_UnexpectedExceptions_Propagate**: the
error-mapping checks described above; in addition a valid archive whose slide, page, or presentation part is not valid
is `corrupt-input`. For a PDF the damage sweep distinguishes input PdfKit repairs from input it cannot open: a PDF that
lost only its tail (a longer cut) or whose cross-reference data is damaged is repaired and loads, while a PDF cut inside
its header and first objects is `corrupt-input`.
**SourceLoader_Load_PdfWithBadContentOrEncryption_ToleratesContentAndRejectsEncryption**: a PDF whose page has a
rectangle operator with too few operands is tolerated by PdfKit and loads (nothing is painted for the damaged operator),
while a PDF that declares an unsupported encryption handler is `unsupported-feature`. Garbage in a file named `.scad` is
a `scad-error` rather than `corrupt-input`, and garbage or a truncation of a chart is a `vega-lite-error`, garbage in a
file named `.mmd` a `mermaid-error`, garbage in a file named `.puml` a `plantuml-error`, and garbage in a file named
`.mml` a `mathml-error`, the kinds whose damage is a syntax error (a diagram and an equation are left out of the shared
truncation sweep, as a model is, because a cut one is usually still valid; each has its own sweep);
**SourceLoader_OpenPages_UnhandledKind_IsNotAToolException**: facts that name a kind the loader has no case for raise an
`InvalidOperationException`, which is a defect and not an expected error.

**SourceLoader_Load_SourceErrors_CarryLocationAndDetailCode**: the shared mapping fills in the location and the detail
code of a source error for a file the command-line tool loads: a Mermaid syntax error (`mermaid-error`,
`mermaid-syntax-error`, line 2), a PlantUML message without a target (`plantuml-error`, `plantuml-syntax-error`, line
3), an OpenSCAD syntax error (`scad-error`, `scad-syntax-error`, line 2), and a truncated chart (`vega-lite-error`, with
a line and no detail code, because the library gives a chart error none) each carry the location the library reports,
and malformed SVG markup (`corrupt-input`) carries the path of the file with the line and column of the XML error, no
detail code, and the codec's `InvalidDataException` inside; a MathML closing tag that does not match (`mathml-error`,
`mathml-syntax-error`, line 2) carries the path of the file and the line of the XML error; a chart with a `geoshape`
mark loaded in strict mode is `unsupported-feature` with the detail code `vl-mark-geoshape`; a missing file
(`input-not-found`) has neither.

**SourceLoader_PublicMethods_NullArguments_ThrowArgumentNullException** and
**SourceLoader_OpenPages_NullArguments_ThrowArgumentNullException**: each null argument throws.

**SourceLoader_Load_ModelWithAnchors_CollectsThemWithPixelPositions**: a 20 by 20 by 4 box centered on the origin, with
two anchors at `[0, 0, 2]` and `[1, 0, 2]` and a malformed one, is loaded from the top at 100 by 100; the loaded source
has the two anchors in order with their world points, the first at the pixel `(50, 50)` (the center of the picture) and
the second to its right, and the malformed declaration is a `scad-warning` note that contains `scad-anchor-invalid:`;
a model without anchors has none.

**SourceLoader_ExtensionKinds_CannotBeChangedThroughACast**, **SourceLoader_ScadViews_CannotBeChangedThroughACast**, and
**SourceLoader_ScadViewOptionsDefaultDefines_CannotBeChangedThroughACast**: the table of extensions, the list of the
seven
views, and the default `Defines` of a `ScadViewOptions` are not a `Dictionary`, an array, or a `List`; adding,
replacing,
removing, and clearing through `IDictionary` or `IList` throw `NotSupportedException`; and the table and the list are
unchanged afterwards (`.PNG` still means PNG, and there are still seven views).

**SourceLoader_Load_SvgEmbeddingModelWithNotes_NotesCarryTheEmbeddedFileAsOrigin**: an SVG file that embeds a model
that reports a note has that note with the origin `["part.scad"]` (the model file), and a link of the SVG file itself
that is not drawn has an empty origin.

**SourceLoader_Load_SvgEmbeddingNestedSvgWithMissingFile_OriginIsTheNestedFile**: an SVG file that embeds a second SVG
file whose own link does not resolve reports a note with the origin `["inner.svg"]`, the file that holds the link.

**SourceLoader_Load_ScadAnchorWarning_CarriesDetailAndLocation**,
**SourceLoader_Load_ScadGenericWarning_HasNoDetailButHasLocation**,
**SourceLoader_Load_ScadUnsupportedFeature_CarriesLocation**, **SourceLoader_Load_VegaLiteNotes_CarryDetailAndPointer**,
**SourceLoader_Load_DocumentNote_HasNoLocation**,
**SourceLoader_Load_SvgEmbeddingModel_NotesKeepOriginDetailAndLocation**,
and **ImageDiagnostic_Equals_ComparesDetailAndLocation** (`SourceLoaderDiagnosticDetailTests.cs`): a malformed anchor is
a `scad-warning` whose `Detail` is `scad-anchor-invalid` and whose `Location` has the file, line, and column; a warning
whose library code is the generic one has a location and no detail; an unsupported construct keeps its feature as the
code
and gets a location; a chart note has the `vl-*` detail and a JSON pointer; a presentation note has a page and no
location; the notes of an embedded model keep the detail, the location, and the origin; and two notes are equal only
when
the new members are equal. The notes of a diagram are verified by
**SourceLoader_Load_Mermaid_MapsWarningsAndUnsupportedFeatures** (above): a warning is `mermaid-warning` with the
`mermaid-*` code of the library as its detail and the line and column as its location.

**SourceLoader_InputFromMemory_LoadsLikeTheFile**,
**SourceLoader_SourceInput_FileAndMemory_ExposeNameFolderLengthAndStream**,
**SourceLoader_LoadContext_Charge_IsCalledOnceWithTheSizeOfTheSurface**,
**SourceLoader_LoadContext_ChargeRefused_StopsBeforeDecoding**,
**SourceLoader_LoadContext_CanceledToken_ThrowsOperationCanceled**,
**SourceLoader_LoadContext_ScopedResolver_LoadsNestedPicturesAndAddsNoNotes**,
**SourceLoader_LoadContext_ScopedResolverNull_LeavesLinksUnresolved**, and
**SourceLoader_LoadContext_ReturnFittedPage_SkipsTheMargin**
(`SourceLoaderInputTests.cs`): a file loaded from memory gives the kind, size, pixels, and notes of the same file loaded
from disk for every format; the input exposes its name, folder, length, and a fresh stream; the charge hook is called
once per surface with its size before it is decoded, a refusal stops the load before decoding, a canceled token throws,
a scoped resolver draws the nested pictures and adds no notes of its own while a null one leaves the links unresolved,
and
a document page comes back at its fitted size without the margin.

**SourceLoader_Limits_ApplyToTheProbeAndTheLoad** (`SourceLoaderInputTests.cs`, for a Vega-Lite chart, a Mermaid
diagram, a PlantUML diagram, and a MathML equation): a small source that the default probe accepts is refused with
`budget-exceeded` by a probe given a lower limit (`MaxDataRows` 2 for three rows, `MaxNodes` 2 for three nodes,
`MaxNodes` 1 for two participants, `MaxElements` 2 for four elements), and by a load whose `LoadContext.Limits` has that
limit after a probe with the defaults, so each of the two uses the limits it is given; the default context keeps
`SourceLimits.Default`, the defaults of the libraries that the command line uses.

**SourceLoader_Load_InvalidOptionsAndMissingFile_ThrowsUsageErrorBeforeTouchingTheFile**,
**SourceLoader_LoadAndOpenPagesOfInfo_InvalidOptions_ThrowUsageErrorBeforeTouchingTheFile**,
**SourceLoader_FindOptionProblem_BoundaryOptions_AreAccepted**,
**SourceLoader_Load_WidthAboveTheMaximum_IsStillSizeLimit**,
**SourceLoader_Load_PageBeyondTheLast_IsStillPageOutOfRange**,
**SourceLoader_FindOptionProblem_UnknownView_NamesTheViewAndListsTheViews**,
and **SourceLoader_MaxDpi_Is2400** (`SourceLoaderOptionsValidationTests.cs`): a table of malformed options (an undefined
filter, a width or height of 0 or below, a scale of 0, a negative one, NaN, infinity, 0.0009, and 8193, a resolution of
0, a negative one, NaN, infinity, and 2401, an elevation of 91 or -91, a time of 2e9, a triangle limit of 0, an unknown
view, a bad variable name) is a `usage-error` from `Load(path)`, `Load(info)`, and `OpenPages` even when the file does
not
exist; the values at the boundaries are accepted; a width of 9000 is still `size-limit` and a page beyond the last still
`page-out-of-range`; the unknown-view message names the views; and the maximum resolution is 2400. A Mermaid theme that
is not one of the canonical theme names is checked the same way, before the file is touched
(**SourceLoader_Load_MermaidTheme_IsAppliedAndValidated**, above).

**SourceLoader_Load_StrictWithFragmentProblems_FailsOnlyForRefusedLinks** and
**SourceLoader_Load_FragmentProblems_AreNotesOfTheDocument**
(`CanvasNetViewerFragmentTests.cs`): an SVG file with a link to a page that does not exist or with an invalid page value
fails with `unsupported-feature` in strict mode, while an unknown or duplicate parameter is only a note; without strict
mode
the four codes are notes of the document, with the embedding file as origin where the link is in an embedded file.

**SourceLoader_Load_VegaLiteImagePngAndScad_DrawsBothAndListsEmbedOperations**,
**SourceLoader_Load_VegaLiteImagePdfPage_DrawsTheChosenPage**,
**SourceLoader_Load_VegaLiteImageNestedChart_ResolvesFromItsFolder**,
**SourceLoader_Load_VegaLiteImageSelfCycle_IsUnresolved**,
**SourceLoader_Load_VegaLiteImageUnresolvedLink_IsOneWarningAndNothingIsDrawn**,
**SourceLoader_Load_VegaLiteImageOutsideTheRoots_IsOneAccessDeniedWarning**,
**SourceLoader_Load_VegaLiteImageInTheParentFolder_IsDrawnByDefault**,
**SourceLoader_Load_VegaLiteImageStrict_UnresolvedLinkIsAnError**,
**SourceLoader_Load_VegaLiteImagePageOutOfRange_IsWarningThenStrictError**,
**SourceLoader_Load_VegaLiteImageBrokenFile_FailsWithItsCodeNamingBothFiles**,
**SourceLoader_Load_VegaLiteImageMoreThanTheLimit_IsBudgetExceeded**,
**SourceLoader_Load_SvgEmbeddingChartWithImage_DrawsTheChartsPicture**, and
**SourceLoader_Probe_VegaLiteImageChart_ReadsTheSizeWithoutThePictures** (`SourceLoaderVegaLiteImageTests.cs`): charts
with
an image mark are loaded from a temporary folder through the real resolver of the viewer. A chart that shows a
generated green PNG (`logo.png`) and the model of the fixtures (`part.scad`) in two 40 by 40 boxes draws the PNG in its
box
(20 to 60 across and 30 to 70 down: green inside, white at the pixels next to it) and a model picture in the other box
(not
all white; white between and beside the boxes) in strict mode without notes and with one `embed` operation for each
file,
`logo.png` and `part.scad`; a link `report.pdf#page=2` draws the green middle of page 2 and lists the link with its
fragment; a chart that shows `sub/inner.vl.json`, whose own picture `logo.png` lies in `sub`, draws the inner chart's
white paper and green picture in the middle; a chart that shows itself is the warning `svg-image-unresolved` (cycle)
and,
in strict mode, an `unsupported-feature` error naming the chart and the link. A missing file, `C:/secret.png` (a drive
path that does not exist, or is not valid on Linux and macOS), and `https://example.invalid/secret.png` are each exactly
one note, the resolver's `svg-image-unresolved` (no
`vl-mark-image-unresolved` next to it), nothing is drawn and no operation is listed; `../secret.png` (an existing
picture one folder up) is drawn with an `embed` operation under the default policy and, under `UnderRoots(site)`, is
the one `image-access-denied` warning of the resolver naming the link, with nothing drawn and the error
`file-access-denied` in strict mode; strict mode fails naming the chart
and
the link with the code in the hint; a page 9 is `image-page-out-of-range` and an error when strict; a truncated PNG is
`corrupt-input` and a model with a syntax error `scad-error`, both naming the chart and the file; 257 rows with distinct
missing links are `budget-exceeded` naming `MaxImages`; an SVG diagram that shows a chart whose picture lies beside the
chart
draws it through the resolver of the diagram; and probing a chart whose picture does not exist reads its size (100 by
100)
and its mark types.

**SourceLoader_Load_MermaidScadAndVegaLitePictures_DrawsBothAndListsEmbedOperations**,
**SourceLoader_Load_MermaidPngPicture_FillsItsBox**, **SourceLoader_Load_MermaidSelfCycle_IsUnresolved**,
**SourceLoader_Load_MermaidPictureUnresolvable_IsRefused**,
**SourceLoader_Load_MermaidPictureOutsideTheRoots_IsAccessDeniedAndStrictFails**,
**SourceLoader_Load_MermaidPictureInTheParentFolder_IsDrawnByDefault**,
**SourceLoader_Load_MermaidBrokenPicture_FailsWithItsCodeNamingBothFiles**,
**SourceLoader_Load_SvgEmbeddingDiagramWithPicture_DrawsTheDiagramsPicture**,
**SourceLoader_Load_MermaidPictureEnlargingTheLayout_ChargesAndReportsTheDrawnSize**,
**SourceLoader_Load_MermaidPictureEnlargingTheLayout_IsRefusedBeyondTheBudget**, and
**SourceLoader_Load_MermaidPictureEnlargingTheLayout_ReportsTheUnscaledDrawnSize** (`SourceLoaderMermaidImageTests.cs`):
diagrams with picture nodes (`@{ img: ... }`) are loaded from a temporary folder through the real resolver of the
viewer. A flowchart whose two nodes show the model of the fixtures (`part.scad`, 120 by 120) and the two-bar chart
(`chart.vl.json`) draws more than 500 pixels of the bar color and changes more than 500 pixels of the half that holds
the model, in strict mode without a note, and lists exactly one `embed` operation for each file, in order (`part.scad`
with the format `scad` and the drawn size 120 by 120, then `chart.vl.json`); the same diagram in a folder without the
files has the same size, no bar color, no `embed` operation, and exactly two notes, each the resolver's
`svg-image-unresolved` (source `svg`) and not also the library's `mermaid-image-unresolved`. A generated 4 by 4 green
PNG in a 60 by 60 node fills its box (between 50 by 50 and 61 by 61 green pixels) with one `embed` operation and no
note. A diagram that shows itself is the warning `svg-image-unresolved` that names the cycle and, in strict mode, an
`unsupported-feature` error whose message says that `'loop.mmd' embeds 'loop.mmd', which was not drawn`. Each of
`https://example.invalid/secret.png`, `C:/secret.png` (a drive path that does not exist, or is not valid on Linux and
macOS), and `missing.png` is exactly one `svg-image-unresolved` warning of the resolver (source `svg`) that names the
link, draws nothing green, lists no `embed` operation, and is an `unsupported-feature` error naming the diagram and the
link in strict mode. `../secret.png` (an existing picture one folder up) is drawn and listed as embedded under the
default policy and, under `UnderRoots(site)`, is the one `image-access-denied` warning naming the link with nothing
green drawn and the error `file-access-denied` in strict mode. A model with a
syntax error shown by a node is a `scad-error` whose message names both the diagram and the model. And an SVG file
that places `sub/flow.mmd` (whose picture `logo.png` lies in `sub`) over a red rectangle draws the green picture through
the resolver of the SVG file, keeps the red where the diagram is transparent, reports nothing in strict mode, and lists
the one `embed` operation `sub/flow.mmd`. A diagram whose one picture node has no `w` and `h` and shows a 400 by 300
PNG, loaded at its natural size with a recording `Charge` hook, returns a surface larger than the probed size, the
charges add up to exactly the pixels of that surface, and the natural size of the result equals the surface size. The
same diagram under a `Charge` hook that holds a budget of 10 000 pixels (more than the probed size, less than the drawn
one) throws `ImageSourceBudgetException` whose requested pixels are the pixels of the surface drawn without a budget and
whose remaining pixels are the whole 10 000 (the charge before the draw given back), and the hook holds only the probed
size. Loaded at a scale of 2 and of 1.5, the same diagram reports the natural size of the diagram drawn at a scale of 1
and returns a surface of that size times the scale, rounded.

**Chart parameters** (`SourceLoader_Load_ChartOptions_AreAppliedAndReportedInTheOperation`,
`SourceLoader_Load_InvalidChartOptions_ThrowsUsageErrorBeforeTouchingTheFile`, and the tests of
`CanvasNetViewerParameterFragmentTests.cs` for an unknown name):
loading a chart with `cutoff` and `brush` in `SourceOptions.VegaLite` gives a `render` operation whose `params` field is
`["brush={\"y\":[2,4]}", "cutoff=4"]` (name order, JSON values), a page narrower than the same chart without the
options, and a `SourceInfo` whose width is that
of the page, while the render operation of the chart without options has no `params` field; an empty parameter name, a
value nested 40 levels deep and a null dictionary are
`usage-error` before a missing file is looked for; an unknown name is `vega-lite-error` naming the parameter and listing
`declared: brush, cutoff`, and the warning
`vl-param-unknown` with `WarnOnUnknownParameters`.

**InputReference_Parse_NoHash_IsThePath**, **InputReference_Parse_SplitsAtTheHashOnlyWhenNoFileHasTheName**,
**InputReference_Parse_NoFile_SplitsAtTheFirstHash**, **SourceLoader_ProbeInputReference_NoFragment_HasNoSelection**,
**SourceLoader_ProbeInputReference_Document_PageIsCheckedAndReplacesTheOption**,
**SourceLoader_ProbeInputReference_InvalidValue_IsImageFragmentInvalid**,
**SourceLoader_ProbeInputReference_OverTheLimitsOrMissing_Throws**,
**InputSelection_ApplyTo_Model_MergesVariablesAndReplacesTheView**,
**InputSelection_ApplyTo_Model_FragmentAnglesReplaceTheCommandAngles**,
**InputSelection_ApplyTo_Model_FragmentProjectionReplacesTheCommandProjection**,
**InputSelection_ApplyTo_Chart_MergesParametersByName**,
**InputSelection_ApplyTo_Diagram_FragmentThemeReplacesTheCommandTheme**,
**SourceLoader_ProbeInputReference_PlantUmlTheme_IsAnUnknownParameter** (a `#theme=dark` on a PlantUML diagram is probed
as the diagram, with no theme in the selection and the one warning `image-fragment-unknown-parameter`),
**SourceLoader_ProbeInputReference_MathMlDisplay_IsAppliedToTheRender** (`quadratic.mml`, which says `display="block"`,
is probed in block mode without a fragment and in inline mode, lower, with `#display=inline`, which is in the selection,
replaces the block display mode of a command's options, and is drawn at the probed inline size, with no note),
**InputSelection_Diagnostics_AreTheCodesOfALinkAndReportedOnce**,
**SourceLoader_Load_InputWithFragment_DrawsWhatTheOptionsWouldDraw**,
**SourceLoader_PublicMethods_NullArguments_ThrowArgumentNullException**, and
**CanvasNetViewer_Render_ScadViewportFragment_FixesTheCamera** (the fragment of an input path): the scenarios of
`InputSelectionTests.cs` use real files in a temporary folder. `Parse` of a text without a `#` is the path; with the
files `a.scad`, `a.scad#view=top` and `p#1.scad` on disk, `a.scad#def.width=3` splits into the file and `def.width=3`,
the real name `a.scad#view=top` is the path with no fragment, `p#1.scad` is a path and `p#1.scad#view=front&def.c=#ff0`
is that file with the fragment `view=front&def.c=#ff0` (a `#` inside the fragment is kept); and with no such file, the
first `#` splits (`missing.scad#view=top`, `missing#a#b`, `#only`, `trailing#`). Probing an input without a fragment
gives no `Selection` and `Specifier` is the path; a null argument is rejected. For
`part.scad#view=top&def.width=20&def.$vpt=[0,0,2]` the selection merged over `front`, azimuth 30 and the variables
`width=5`, `depth=9` has the view `top` (still given), the azimuth 30, `width=20`, `depth=9`, and the list `[0,0,2]`,
applying it twice gives the same, and a fragment with no view keeps `front`. Merged over the command options `front`,
azimuth 30, and elevation 5, `azimuth=-90&elevation=-10` gives the view `front`, the azimuth 270 (normalized), and the
elevation -10 with no notes, `elevation=20` alone keeps the azimuth 30, and `view=top&azimuth=10` gives the view `top`,
the azimuth 10, and the elevation 5. `projection=ORTHO` over a perspective command gives an orthographic view,
`projection=perspective` over an orthographic command (and over no model options) a perspective one with no notes and
without making the view explicit, and a fragment without `projection` (`def.width=3`) keeps the perspective of the
command. For a PDF `page=2` is the selection page (and replaces a page of 7), `page=3` is `page-out-of-range`, and
`slide=2` (a presentation parameter) is the warning `image-fragment-unknown-parameter` with no page. Each of
`def.width=[1,2`, `view=sideways`, `azimuth=abc`, `elevation=95`, `elevation=Infinity`, `projection=fisheye`,
`projection=`, `def.2x=1`, `param.cutoff={bad` and `page=x` is `image-fragment-invalid` whose message has the fragment
and that has a hint, and so is `theme=midnight` on a diagram and `display=sideways` on an equation; a fragment of 2,049
characters and one of 33 parameters are `image-fragment-invalid`; a missing file with a fragment is `input-not-found`
that says a file of that name does not exist either, and without a fragment it says nothing of the kind. The notes: a
model with `wide=1&def.width=1&def.width=2` has the unknown and the duplicate warning (source `input`, severity
`warning`, in that order); a chart with `param.cutoff=2&param.nope=1` has one `vl-param-unknown` that lists
`declared: cutoff` and a selection with only `cutoff`; a PDF with `extra=1` reports the warning with the first page that
is read and not with the second. A chart parameter of the fragment is merged over those of the command by name (the
fragment wins, the other one stays, `WarnOnUnknownParameters` stays false). For a diagram, `#theme=Dark&page=2` gives
the selection theme `dark` (the canonical name) and no page, with the one warning `image-fragment-unknown-parameter` (a
diagram takes no page); merged over the command theme `forest` it gives `dark`, while a fragment without a theme keeps
`forest`; and loading the probed input draws in `dark` (the `render` operation lists `theme` `dark`) and reports the
warning. A model probed with `view=top&def.width=20` and loaded into 64 by 64 pixels has exactly the pixels of the same
model loaded with those options and no fragment. In `CanvasNetViewerParameterFragmentTests.cs` the same variables, as
the fragment of a link in an SVG document, fix the camera: a red box of width 5 and one of width 20 drawn with
`def.$vpd=200` are as tall as each other and four times as wide (within a pixel), the same two without it are not as
tall as each other, and `def.$vpt=[10,0,0]` moves the box about 12 pixels to the left.

**SourceLoader_Load_MermaidWithPositions_ReportsMatchingPositions**,
**SourceLoader_Load_ChartOverTheCap_FiltersFirstThenCaps**,
**SourceLoader_Load_UnmatchedSelector_WarnsOrFailsWhenStrict**, and
**SourceLoader_Load_OtherKinds_IgnoreThePositions** (`SourceLoaderPositionTests.cs`; the requirement
`CanvasNetViewer-Imaging-SourceLoader-Positions`): a two-node flowchart loaded with `node:B` and `edge` reports `B` and
`L_A_B_0`, not truncated and with no `positions-unmatched` warning, the pixel of `B` within the loaded surface; a tick
chart of 1,500 rows loaded with `mark` and `title` reports 1,000 positions, the title first and then only marks, and is
truncated, with no `positions-unmatched` warning; the flowchart
loaded with `node:A` and `node:Zed` reports `A` and one `positions-unmatched` warning from the source `mermaid` with the
severity `warning` that names `'node:Zed'`, while in strict mode the load throws a `ViewerException` with that code, as
does a chart loaded with `axis:z` in strict mode, whose message names `'axis:z'`; and an SVG file that embeds the
flowchart, loaded with every selector in strict mode, reports no position and no warning.

**SourceLoader_Load_SvgBindingToMermaid_LandsOnTheNode**, **SourceLoader_Load_SvgBindingToVegaLite_LandsOnTheMark**,
**SourceLoader_Load_SvgBindingToScadAnchor_LandsOnTheAnchor**,
**SourceLoader_Load_SvgBindingUnmatched_WarnsOrFailsStrictly**,
**SourceLoader_Load_SvgBindingToDeniedPicture_KeepsAccessDenied**,
**SourceLoader_Load_SvgBindingToUnpaintedPicture_IsUnavailableWithoutOpeningIt**, and
**SourceLoader_Load_NestedSvgBinding_ResolvesOrFailsStrictly** (`SourceLoaderSvgBindingTests.cs`; the requirement
`CanvasNetViewer-Imaging-SourceLoader-SvgBindings`): an SVG file of 400 by 200 places a picture at 20,30 in a 300 by 120
box and binds a line to it. For a flowchart (`node:B`), a two-bar chart (`mark:x=B`), and a cube model with the anchor
`corner` (`anchor:corner`), the `bind` operation (with the fields element, attribute, image, selector, x, y) is within
1e-3 of the pixel the test reads from the picture loaded alone at 300 by 120 plus 20,30; the strict load of the
flowchart has no note (no `positions-unmatched`). A binding to `node:Zed` is one `svg` warning `svg-binding-unmatched`
with no `bind` operation, and the strict load throws `svg-binding-failed` naming the file. A diagram outside the only
allowed root gives the notes `image-access-denied` then `svg-binding-unavailable`, and the strict load throws
`file-access-denied`. The same denied diagram in a `scale(0)` group is not painted, so it is never opened: the only note
is `svg-binding-unavailable` (no `image-access-denied`), there is no `bind` operation, and the strict load throws
`svg-binding-failed`. A file that embeds an SVG file with a good binding loads strictly without a note; one that embeds
an SVG file whose binding matches nothing has the warning `svg-binding-unmatched` with the origin of the nested file,
and the strict load throws `svg-binding-failed` naming it.

**ImageRenderer_Execute_MathMlToSvg_WritesTheEquationAtThePictureSize**,
**ImageRenderer_Execute_PlantUmlToSvg_WritesTheDiagramAtThePictureSize**,
**ImageRenderer_Execute_MermaidToSvg_WritesTheDiagramAtThePictureSize**,
**ImageRenderer_Execute_MermaidToSvg_EmbedsThePicturesOfItsNodes**,
**ImageRenderer_Execute_MermaidToSvg_PictureEnlargingTheLayout_ReportsTheDrawnNaturalSize**,
**ImageRenderer_Execute_VegaLiteToSvg_WritesTheChartAtThePictureSize**,
**ImageRenderer_Execute_VegaLiteToSvg_EmbedsThePicturesOfItsImageMarks**,
**ImageRenderer_Execute_SvgToSvg_SanitizesReportsAndIsStable**, and
**ImageRenderer_Execute_OtherSources_AreUnsupportedFormat** (`ImageRendererSvgOutputTests.cs`,
`ImageRendererSvgOutputPlantUmlTests.cs`, `ImageRendererSvgOutputMermaidTests.cs`, and
`ImageRendererSvgOutputVegaLiteTests.cs`, which exercise the SVG output of the loader through the render operation; the
requirement `CanvasNetViewer-Imaging-SourceLoader-SvgOutput`): an equation is produced as SVG of its natural size
through the equation library, a PlantUML diagram as SVG of its natural size through the diagram library (over its own
white background, with its title), a Mermaid diagram as SVG of its natural size through the diagram library
(transparent, with its paths and text, and the pictures of its nodes through the resolver of its file embedded as PNG),
a Vega-Lite chart as SVG of its natural size through the chart library (with the white background of the chart, its
parameters, and the pictures of its image marks embedded as PNG), an SVG drawing with an unknown element is written back
clean with `svg` notes of severity `unsupported`, and a PNG is refused with `unsupported-format` that names the kind.

##### CanvasNetViewer-Imaging-SourceLoader-ResourceInput: Sources Read From Memory Through A Resolver

**Tests**: `CanvasNetViewer_RenderPicture_Links_AreReadOnlyThroughTheResolver`,
`CanvasNetViewer_RenderPicture_FragmentOnEveryFormat_UnknownParameterIsReported` (`CanvasNetViewerPictureTests.cs`,
`CanvasNetViewerPictureFragmentTests.cs`),
`SourceLoader_ResolvePictureSettings_MapsAttributesToOneFragmentAndTypedOptions`,
`SourceLoader_ResolvePictureSettings_HashFragmentWinsAndIsNotReinterpreted` (`CanvasNetViewerPictureFragmentTests.cs`)

A chart's data file, a diagram's include and a model's include are each read from `MemoryResources` through the
`SourceInput` of resolver mode (the recording of the resolver lists the references relative to the folder of the
location), and every format reads the fragment of the render through `InputSelection.Create(fragmentText, ...)`. The
mapper is asserted directly: the brace form wins over the attribute list, a class and an identifier are skipped,
`define-` and `param-` become `def.` and `param.`, values are percent-encoded, `scale` replaces a typed size, and a `#`
fragment follows the attributes as written and drops the attribute names it sets itself.

##### CanvasNetViewer-Imaging-SourceLoader-VsdmAlias: The Macro-Enabled Visio Extension

**Tests**: `CanvasNetViewer_Extensions_ListVsdmBesideVsdx`, `CanvasNetViewer_Render_VsdmFile_IsRenderedAsVisio`,
`CanvasNetViewer_RenderPicture_VsdmName_IsPixelsOfVisio`, `CanvasNetViewer_RenderPicture_SvgLinkingVsdm_EmbedsThePage`
(`CanvasNetViewerVsdmTests.cs`)

`.vsdm` (in any case) is in `SourceLoader.ExtensionKinds` and `CanvasNetViewer.Extensions` beside `.vsdx`; a Visio
package on disk named `.vsdm` is detected as `Vsdx` and renders with the format `vsdx` and the size of the same bytes
named `.vsdx`; the same bytes named `.vsdm` render from memory as `Pixels` of the format `vsdx`; and a drawing that
links `plan.vsdm#page=1` embeds the page as a PNG picture with no note.
