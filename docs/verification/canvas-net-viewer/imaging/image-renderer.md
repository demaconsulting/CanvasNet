### ImageRenderer

#### Verification Approach

`ImageRenderer` is verified with unit tests in `ImageRendererTests.cs` in the Viewer test project. The tests write real
files (a gradient PNG, and the two-page PDF of the fixture factory) to a temporary directory, probe them with
`SourceLoader`, and call `ImageRenderer.Execute` with request records built by the test; nothing is mocked, because the
unit is the chain of the real loader, pipeline, and writer. The pixels of a written file are compared with the
expected surface (`SurfaceAssert`), and the failure cases assert the error code and that the input is unchanged and no
file or temporary file is left. The positions of a written page are verified with a two-node flowchart written by
`ImageRenderer_Execute_Positions_FollowCropAndPad` and, end to end, by the system test that renders a bar chart with a
pad (see *CanvasNetViewer System Verification*).

#### Test Environment

N/A - standard test environment; the tests write only to temporary directories that each test deletes.

#### Acceptance Criteria

- All unit tests pass with zero failures.
- A single image is written as a copy at its own size and reported page by page; the operations are applied in the order
  given and reported after those of the loader.
- Every page of a document is written to a directory under a name made of the input and the page number.
- An output that is the input, an unknown extension, an existing output with the no-clobber policy, and a page that does
  not
  exist are refused with their codes before anything is written.
- A failing operation leaves no output and no temporary file.
- The positions of a page are mapped through the operations into the written image.

#### Test Scenarios

**ImageRenderer_Execute_SingleImage_WritesCopyAndReportsPage**: a gradient PNG rendered without operations gives one
page numbered 1 whose file has the size and exactly the pixels of the input, and the result carries the path of the
input.

**ImageRenderer_Execute_Operations_AreAppliedInOrderAndReported**: a request with a crop to 8 by 4 and a resize to 4 by
2
gives a file of 4 by 2, and the last two operations of the page are `crop` and `resize`, in that order.

**ImageRenderer_Execute_AllPagesIntoDirectory_NamesEachPageAfterTheInput**: the PDF rendered with every page into a
folder that does not exist yet writes `source-1.png` and `source-2.png`, and reports the pages 1 and 2.

**ImageRenderer_Execute_OutputIsInput_ThrowsSameInputOutput**: an output that is the input is `same-input-output` and
the input keeps its bytes.

**ImageRenderer_Execute_UnknownExtension_ThrowsUsageError**: an output extension that no format claims is `usage-error`
and nothing is written.

**ImageRenderer_Execute_NoClobberExistingOutput_ThrowsOutputExists**: an existing output with no-clobber is
`output-exists` and keeps its content.

**ImageRenderer_Execute_PageOutOfRange_ThrowsPageOutOfRange**: a page beyond the last is `page-out-of-range`.

**ImageRenderer_Execute_OperationFails_LeavesNothingBehind**: a crop that starts outside the image is `usage-error`, an
existing output keeps its old content, and the directory holds nothing but the input and that output (no temporary
file).

**ImageRenderer_Execute_ExplicitFormatAndExtensionlessOutput_WritesThatFormat**: with JPEG in the write options an
output named `out` is written as a JPEG (it starts with FF D8) and reported as one.

**ImageRenderer_Execute_NullRequestMember_ThrowsArgumentNullException** and
**ImageRenderer_Execute_NullOperationElement_ThrowsArgumentNullException**: a request without the output, the source
options, the write options, or the operations throws `ArgumentNullException` that names the member, and so does a null
operation in the list (for `operations`); the folder holds nothing but the input.

**Operations_InputWithPageFragment_UseThePageAndTheLabel** (`InputSelectionTests.cs`, with the montage and inspector
scenarios): for a two-page PDF probed as `source.pdf#page=2`, `Execute` with `AllPages` renders exactly one page, the
second, to the one output.

**ImageRenderer_Execute_InvalidOperationValue_ThrowsUsageErrorBeforeDecodeOrWrite**: a resize to 0x0 is a `usage-error`
naming the operation even though the probed file was deleted (so decoding would fail with another code), and nothing is
written.

**ImageRenderer_Execute_Positions_FollowCropAndPad** and
**CanvasNetViewer_SystemIntegration_Positions_FollowThePipelineIntoTheWrittenImage** (the requirement
`CanvasNetViewer-Imaging-ImageRenderer-Positions`): a two-node flowchart rendered with the selector `node`, once without
operations and once with a crop at (5, 3) and a pad of 10 left and 20 top, reports the nodes `A` and `B` on the moved
page, not truncated, each pixel moved by (-5 + 10, -3 + 20) and each box width unchanged; and a bar chart rendered with
`mark:x=B` and a pad of 10 on every side reports one position whose pixel in the written PNG file has the bar color.

**ImageRenderer_Execute_MathMlToSvg_WritesTheEquationAtThePictureSize** and the other tests of
`ImageRendererSvgOutputTests.cs` (the requirement `CanvasNetViewer-Imaging-ImageRenderer-SvgOutput`): an equation
rendered to `quadratic.svg` is one page of the format `svg` with the natural size of the probe and the operation
`render` (with `format` = `svg`), the file is SVG with text, path, and rectangle elements and no script or style, and no
temporary file remains; the scale, a requested box, and the inline display fragment size it as they size the pixels, a
background is the first rectangle and none leaves it transparent; a PlantUML diagram
(`ImageRendererSvgOutputPlantUmlTests.cs`) rendered to `order.svg` is one page of the format `svg` with the natural size
of the probe, with paths, the text of its messages, its title, and the white background of the diagram as the first
rectangle; the scale and a requested box size it as they size the pixels, a background of the options replaces the
diagram's own and a transparent one leaves none; a diagram of a type that is not drawn is an `unsupported` note with an
empty picture (an `unsupported-feature` failure under strict, nothing written), a syntax error is `plantuml-error`, and
an include of the diagram is read; a Mermaid diagram (`ImageRendererSvgOutputMermaidTests.cs`) rendered to `flow.svg` is
one page of the format `svg` with the natural size of the probe, with paths, the text of its nodes, and no background
rectangle of the size of the picture (it is transparent), the scale and a requested box size it as they size the pixels,
a background of the options is the first rectangle and a transparent one leaves none, the theme is an operation field
and changes the file, a diagram of a type that is not drawn is an `unsupported` note with an empty picture (an
`unsupported-feature` failure under strict, nothing written), a syntax error is `mermaid-error`, feature positions are a
`usage-error` with nothing written, and the pictures of its nodes are embedded as PNG images with an `embed` operation
for each, a picture that is not there being a warning with no image (an `unsupported-feature` failure under strict); a
Vega-Lite chart (`ImageRendererSvgOutputVegaLiteTests.cs`) rendered to `bars.svg` is one page of the format `svg` with
the natural size of the probe, with its bars as rectangles, its text, and the white background of the chart as the first
rectangle, the scale and a requested box size it as they size the pixels, a background of the options replaces the
chart's and a transparent one leaves none, a parameter of the options is applied and named in the operation (the chart
being measured again with it), an unknown parameter is `vega-lite-error`, a construct that is not drawn is an
`unsupported` note (an `unsupported-feature` failure under strict, nothing written), feature positions are a
`usage-error` with nothing written, and the pictures of its image marks are embedded as PNG images with an `embed`
operation, a picture that is not there being a warning with no image (an `unsupported-feature` failure under strict); an
`mfenced` is an `unsupported` note (an `unsupported-feature` failure under strict, nothing written) and invalid text is
`mathml-error`; an SVG drawing with an unknown element is written back without it and with `svg` `unsupported` notes,
written again it has no note and the same text, strict mode refuses the drop, and malformed markup is `corrupt-input`; a
drawing whose only loss is a `foreignObject`, a script, metadata, or an animation element has one
`svg-unsupported-element` note and is refused under strict, while title, desc, and style give no note; a PNG is
`unsupported-format` naming `png` (also with an operation, which is judged after the kind), an equation with an
operation is `usage-error`, nothing is written in any failure; the input is never overwritten, no-clobber keeps an
existing file, an existing file is replaced, `{page}` names the page, and the extension in any case or the format `Svg`
chooses SVG while `Png` wins over the extension.
