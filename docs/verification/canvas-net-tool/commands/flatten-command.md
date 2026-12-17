### FlattenCommand

#### Verification Approach

`FlattenCommand` is verified with unit tests in `FlattenCommandTests.cs`. The command is run in-process: the tests
create a `Context` (with `--json` when the JSON document is wanted), call `Run`, and capture the console with the
`ToolHost` helper; failures are asserted with `ToolHost.ExpectFailure` as the exception the command lets escape (a
`ViewerException` of the library or the tool's own `ToolException`). The drawings are written to a temporary directory
next to a copy of the Mermaid diagram of the fixtures. The behavior of the operation itself is verified with the
`SvgFlattener` unit; these tests verify the options, the text and JSON results, and the errors.

#### Test Environment

N/A - standard test environment. The tests belong to the "Sequential" collection because they redirect the console.

#### Acceptance Criteria

- All unit tests pass with zero failures.
- The command is registered under `flatten` with the options `--output`, `--scale`, `--strict`, and `--no-clobber`.
- The text line and the JSON document have the documented content and key order; nothing to flatten writes nothing.
- Every refused command line, input, and output has its documented code.

#### Test Scenarios

**FlattenCommand_Help_ShowsUsageAndOptions**: the name, the usage with its examples (one with `--self-contained`), and
the seven options in order (`--output`, `--scale`, `--self-contained`, `--strict`, `--file-access`, `--allow-root`,
`--no-clobber`), with `-o` as the alias of `--output` and `--self-contained` a flag that takes no value.

**FlattenCommand_Run_CompositeSvg_WritesCopyAndPrintsSummary** and **FlattenCommand_Run_Scale_DoublesReplacedSize**: the
line names the output, its size, and `flow.mmd 60x40 mermaid vector` (`120x80` with `--scale 2`), and the copy holds the
diagram's text and no PNG data URI.

**FlattenCommand_Run_Json_HasDocumentedShapeAndKeyOrder**: the keys are `schemaVersion`, `ok`, `command`, `tool`,
`input`, `scale`, `flattened`, `replaced`, `rebased`, `outputs`, `diagnostics`, and `echo`, in that order, and a
replaced entry has `href`, `format`, `width`, `height`, `elements`, `bytes`, and `mode`: `vector` for a diagram and
`raster` for a model in the same drawing.

**CanvasNetTool_Flatten_VectorComposite_KeepsDiagramsAsVectorAndPngAsRaster** (the tool run as a process): a drawing
that links a MathML equation, a PlantUML diagram, a Mermaid diagram, an SVG file, and a PNG file is flattened with
`--self-contained` into one SVG: the four vector pictures are `vector` in `replaced`, the PNG is in `inlined`, the copy
has `text`, `path`, and `circle` elements and no `image/svg+xml` URI, and its only PNG data URI is the photo's own bytes.

**FlattenCommand_Run_Json_LinkedDocumentNote_HasPage**: the note about the skipped picture on slide 1 of a linked
presentation has `page` 1 right after `message`.

**FlattenCommand_Run_PlainSvg_PrintsNothingToFlattenAndWritesNothing** and
**FlattenCommand_Run_Json_PlainSvg_FlattenedFalse**: a drawing without such links prints the nothing-to-flatten line,
or `flattened` false with empty `replaced` and `outputs`, and writes no file.

**FlattenCommand_Run_HiddenDiagram_WarnsOnStandardError**: a diagram in an unused definition is written to standard
error as `Warning: svg-flatten-image-not-drawn: ...`.

**FlattenCommand_Run_NoOutput_UsageError**, **FlattenCommand_Run_TwoInputs_UsageError**,
**FlattenCommand_Run_NotSvg_UnsupportedFormat**, **FlattenCommand_Run_NoClobber_OutputExists**, and
**FlattenCommand_Run_Strict_UnresolvedLink_FailsUnsupportedFeature**: each refused command line has its code, the hint
of a missing output names `-o`, and an existing output is kept with `--no-clobber`.

**FlattenCommand_Run_FileAccessRoots_DeniedLinkIsAWarningAndAnErrorWhenStrict**: a drawing in a sub folder that links a
Mermaid diagram in the folder above it, flattened with `--file-access roots --json`, reports one `image-access-denied`
note and `flattened` false; with `--strict` it fails with `file-access-denied` and writes no copy.

**FlattenCommand_Run_Bindings_AreCountedInJsonAndText** and **FlattenCommand_RenderText_ResolvedBindings_AreCounted**
(the requirement `CanvasNetTool-Commands-FlattenCommand-Bindings`): a drawing with two bindings that do not resolve (the
kind selector `node`, which matches several nodes, and `node:Zed`) has the key `bindings` after `rebased` with 0
resolved and 2 unresolved, and the diagnostics `svg-binding-ambiguous` and `svg-binding-unmatched`, and its text summary
says nothing about bindings; the summary of a result with one or three resolved bindings ends with `, 1 binding
resolved` or `, 3 bindings resolved`. The keys of a drawing without bindings are unchanged
(`FlattenCommand_Run_Json_HasDocumentedShapeAndKeyOrder`).

**FlattenCommand_Run_SelfContained_EmbedsRasterAndReportsInlined** and
**FlattenCommand_Run_SelfContainedNoLocalLinks_PrintsNothingToFlatten** (the requirement
`CanvasNetTool-Commands-FlattenCommand-SelfContained`): a drawing that links a Mermaid diagram and a PNG photo,
flattened with `--self-contained --json`, has the key `inlined` right after `rebased` with one entry `photo.png`, `png`,
`image/png`, one element, and the size of the photo, whose bytes are in the copy as a data URI; the text summary is
`wrote <output> (<bytes> bytes): 1 picture replaced (flow.mmd 60x40 mermaid), 1 file embedded (photo.png png)`. A
drawing with only a network link prints `nothing to flatten: <input> links no local file; <output> was not written`,
writes no file, and has `flattened` false with an empty `inlined`. Without the option the documented keys are unchanged
(`FlattenCommand_Run_Json_HasDocumentedShapeAndKeyOrder`).
