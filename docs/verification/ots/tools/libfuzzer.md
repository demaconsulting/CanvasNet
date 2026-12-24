## LibFuzzer Verification

This document provides the verification evidence for the `LibFuzzer` OTS software item. Requirements for this OTS item
are defined in the LibFuzzer OTS Software Requirements document.

### Required Functionality

LibFuzzer, as `libfuzzer-dotnet`, drives the instrumented fuzz targets with generated inputs, and saves every input that
makes a target crash, hang, or exhaust its memory, as a file that reproduces the defect.

### Verification Approach

LibFuzzer has no self-validation and runs only when a developer runs `fuzz/run.ps1` and in the scheduled fuzz workflow,
which is not part of the build and has no pass or fail result that a requirement can name. The evidence that the build
records is that seeds of exactly the form that LibFuzzer saves (a file of bytes that one fuzz target reads) are replayed
through every fuzz target, including the `regression-*.seed` files that are the inputs of earlier findings, so that a
finding that LibFuzzer made once cannot return unnoticed. The scheduled campaign adds supplementary evidence that is not
part of the trace matrix: the crash artifacts and the log of each run, and the open findings of the first smoke run
(`fuzz/README.md`), which show that the driver, the instrumentation, and the target work together end to end.

**Limitation**: as for SharpFuzz, the scheduled workflow does not run in a pull request and is not linked to a
requirement; a reviewer must check that it has run recently when this item is reviewed.

### Test Scenarios

#### FuzzCorpus_Replay_Codecs_EveryInputIsHandled

**Scenario**: Every seed of `fuzz/corpus/codecs`, including the regression seeds, is run through the codecs target.

**Expected**: Every seed is handled; no seed exposes a defect.

**Requirement coverage**: `CanvasNet-OTS-LibFuzzer-CrashDetection`.

#### FuzzCorpus_Replay_Fonts_EveryInputIsHandled

**Scenario**: Every seed of `fuzz/corpus/fonts`, including the regression seeds, is run through the fonts target.

**Expected**: As for the codecs target.

**Requirement coverage**: `CanvasNet-OTS-LibFuzzer-CrashDetection`.

#### FuzzCorpus_Replay_Svg_EveryInputIsHandled

**Scenario**: Every seed of `fuzz/corpus/svg`, including the regression seeds, is run through the svg target.

**Expected**: As for the codecs target.

**Requirement coverage**: `CanvasNet-OTS-LibFuzzer-CrashDetection`.

#### FuzzCorpus_Replay_OfficePptx_EveryInputIsHandled

**Scenario**: Every presentation seed of `fuzz/corpus/office`, including the regression seeds, is run through the office
target.

**Expected**: As for the codecs target.

**Requirement coverage**: `CanvasNet-OTS-LibFuzzer-CrashDetection`.

#### FuzzCorpus_Replay_OfficeVsdx_EveryInputIsHandled

**Scenario**: Every drawing seed of `fuzz/corpus/office`, including the regression seeds, is run through the office
target.

**Expected**: As for the codecs target.

**Requirement coverage**: `CanvasNet-OTS-LibFuzzer-CrashDetection`.

#### FuzzCorpus_Replay_Pdf_EveryInputIsHandled

**Scenario**: Every seed of `fuzz/corpus/pdf`, including the regression seeds, is run through the pdf target.

**Expected**: As for the codecs target.

**Requirement coverage**: `CanvasNet-OTS-LibFuzzer-CrashDetection`.

#### FuzzCorpus_Replay_Tex_EveryInputIsHandled

**Scenario**: Every seed of `fuzz/corpus/tex`, including the regression seeds, is run through the tex target.

**Expected**: As for the codecs target.

**Requirement coverage**: `CanvasNet-OTS-LibFuzzer-CrashDetection`.

### Requirements Coverage

- **`CanvasNet-OTS-LibFuzzer-CrashDetection`**: FuzzCorpus_Replay_Codecs_EveryInputIsHandled,
  FuzzCorpus_Replay_Fonts_EveryInputIsHandled, FuzzCorpus_Replay_Svg_EveryInputIsHandled,
  FuzzCorpus_Replay_OfficePptx_EveryInputIsHandled, FuzzCorpus_Replay_OfficeVsdx_EveryInputIsHandled,
  FuzzCorpus_Replay_Pdf_EveryInputIsHandled, FuzzCorpus_Replay_Tex_EveryInputIsHandled
