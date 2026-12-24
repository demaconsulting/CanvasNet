## SharpFuzz Verification

This document provides the verification evidence for the `SharpFuzz` OTS software item. Requirements for this OTS item
are defined in the SharpFuzz OTS Software Requirements document.

### Required Functionality

SharpFuzz instruments the CanvasNet assemblies and the PdfKit assemblies so that a coverage-guided fuzzer can see which
branches an input reaches, and its library connects the fuzz targets of the harness to the fuzzing driver.

### Verification Approach

SharpFuzz has no self-validation, and the instrumentation and the fuzzing run only when a developer runs `fuzz/run.ps1`
and in the scheduled fuzz workflow, which is not part of the build and has no pass or fail result that a requirement can
name. The evidence that the build records is therefore indirect but complete in what it can claim: the fuzz targets are
the code that SharpFuzz instruments and drives, and the corpus replay tests compile the same target source files into
the test projects and run every committed seed through its target, on every build and on every supported platform and
runtime. A seed that exposes a defect, a target that was renamed or removed, or a target without a seed fails the build.
The replay enforces no time limit, because tests never depend on the clock; a hang and memory exhaustion are found by
the limits of the libFuzzer driver (`-timeout=10`, `-rss_limit_mb=2048`) and the .NET heap limit that `fuzz/run.ps1`
sets for the target process (`DOTNET_GCHeapHardLimit`, 1.5 GiB), because libFuzzer runs the .NET target as a child
process and its `-rss_limit_mb` option measures only the native driver.

The scheduled campaign adds supplementary evidence that is not part of the trace matrix: the workflow instruments the
assemblies with the pinned `sharpfuzz` tool, runs each target with LibFuzzer, and records the log (executions per
second, the coverage features that grew) and any crash artifacts. A campaign in which the coverage features of a target
do not grow shows that the instrumentation is not effective, which is investigated before the campaign result is
accepted.

**Limitation**: the scheduled workflow does not run in a pull request and is not linked to a requirement. If it were
disabled, the build would still replay the corpora and pass; a reviewer must therefore check that the workflow has run
recently when this item is reviewed.

### Test Scenarios

#### FuzzCorpus_Replay_Codecs_EveryInputIsHandled

**Scenario**: Every seed of `fuzz/corpus/codecs` is run through the codecs target (`ImageDecoder.Load`).

**Expected**: Every seed is handled: it decodes, or it is rejected with `InvalidDataException` or
`UnsupportedImageFeatureException`.

**Requirement coverage**: `CanvasNet-OTS-SharpFuzz-Instrumentation`.

#### FuzzCorpus_Replay_Fonts_EveryInputIsHandled

**Scenario**: Every seed of `fuzz/corpus/fonts` is run through the fonts target (`TrueTypeFont.Load` and the glyph
rasterizer).

**Expected**: Every seed is handled: no exception other than `InvalidDataException` escapes.

**Requirement coverage**: `CanvasNet-OTS-SharpFuzz-Instrumentation`.

#### FuzzCorpus_Replay_Svg_EveryInputIsHandled

**Scenario**: Every seed of `fuzz/corpus/svg` is run through the svg target (`SvgCodec.Load` with low read budgets and
file access denied).

**Expected**: No exception other than `InvalidDataException` escapes.

**Requirement coverage**: `CanvasNet-OTS-SharpFuzz-Instrumentation`.

#### FuzzCorpus_Replay_OfficePptx_EveryInputIsHandled

**Scenario**: Every seed of `fuzz/corpus/office` whose selector byte selects a presentation is run through the office
target (`PptxDocument.Open` and the render of slide 0).

**Expected**: No exception other than `InvalidDataException` or `PptxUnsupportedFeatureException` escapes.

**Requirement coverage**: `CanvasNet-OTS-SharpFuzz-Instrumentation`.

#### FuzzCorpus_Replay_OfficeVsdx_EveryInputIsHandled

**Scenario**: Every seed of `fuzz/corpus/office` whose selector byte selects a drawing is run through the office target
(`VsdxDocument.Open` and the render of page 0).

**Expected**: No exception other than `InvalidDataException` or `VsdxUnsupportedFeatureException` escapes.

**Requirement coverage**: `CanvasNet-OTS-SharpFuzz-Instrumentation`.

#### FuzzCorpus_Replay_Pdf_EveryInputIsHandled

**Scenario**: Every seed of `fuzz/corpus/pdf` is run through the pdf target (`PdfDocument.Open`, which opens the file
with PdfKit, and the render of page 0).

**Expected**: No exception other than `InvalidDataException` or `UnsupportedImageFeatureException` escapes.

**Requirement coverage**: `CanvasNet-OTS-SharpFuzz-Instrumentation`.

#### FuzzCorpus_Replay_Tex_EveryInputIsHandled

**Scenario**: Every seed of `fuzz/corpus/tex` is run through the tex target (`MathMlDocument.ParseTex`, the measure, and
the SVG export with low limits).

**Expected**: No exception other than `MathMlSyntaxException`, `MathMlRenderException`, or `InvalidDataException`
escapes.

**Requirement coverage**: `CanvasNet-OTS-SharpFuzz-Instrumentation`.

#### FuzzCorpus_Seeds_Codecs_CoverEveryFormat

**Scenario**: The signature of every seed of `fuzz/corpus/codecs` is detected.

**Expected**: All six formats of the decoder (PNG, JPEG, GIF, BMP, TIFF, JPEG 2000) are present, so that no decoder is
fuzzed from a mutation of another format only.

**Requirement coverage**: `CanvasNet-OTS-SharpFuzz-Instrumentation`.

#### FuzzCorpus_Replay_TargetThrows_ReportsDefectNamingSeed

**Scenario**: The replay runs a seed through a target that handles it and through a target that throws an exception that
no API documents.

**Expected**: The first replay reports nothing; the second reports one defect that names the seed and the exception, so
that a seed that exposes a defect fails the replay tests.

**Requirement coverage**: `CanvasNet-OTS-SharpFuzz-Instrumentation`.

### Requirements Coverage

- **`CanvasNet-OTS-SharpFuzz-Instrumentation`**: FuzzCorpus_Replay_Codecs_EveryInputIsHandled,
  FuzzCorpus_Replay_Fonts_EveryInputIsHandled, FuzzCorpus_Replay_Svg_EveryInputIsHandled,
  FuzzCorpus_Replay_OfficePptx_EveryInputIsHandled, FuzzCorpus_Replay_OfficeVsdx_EveryInputIsHandled,
  FuzzCorpus_Replay_Pdf_EveryInputIsHandled, FuzzCorpus_Replay_Tex_EveryInputIsHandled,
  FuzzCorpus_Seeds_Codecs_CoverEveryFormat, FuzzCorpus_Replay_TargetThrows_ReportsDefectNamingSeed
