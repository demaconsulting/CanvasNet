# CanvasNet Fuzz Testing

This folder holds the fuzz testing of CanvasNet: a harness with six targets, the seed corpora, three libFuzzer
dictionaries, and `run.ps1`, which builds, instruments, and runs one target. The harness is deliberately outside
`CanvasNet.slnx` and outside the project roots of `build.ps1`, so the normal build and test runs never build it. What
the normal build does run is the replay of every committed seed (`Fuzz/FuzzCorpusReplayTests.cs` in six test
projects).

## Approach

CanvasNet decodes, parses, and renders files that it does not control. A *target* is one real code path of CanvasNet
driven by one input, a span of bytes:

- A target returns normally when the input was handled, including when CanvasNet rejects it with one of the exceptions
  that its API documents for malformed, unsupported, or over-budget input (`InvalidDataException`,
  `UnsupportedImageFeatureException`, `PptxUnsupportedFeatureException`, `VsdxUnsupportedFeatureException`).
- A target throws when CanvasNet threw anything else. An unexpected exception type is a defect, and libFuzzer saves
  the input.
- A hang, an out-of-memory condition, and a stack overflow cannot be caught. They are found by the limits of the driver
  (`-timeout=10` seconds, `-rss_limit_mb=2048`, and the .NET heap limit, all set by `run.ps1`).

**SharpFuzz** instruments the assemblies under test (the CanvasNet libraries and PdfKit), so that **libFuzzer**
(`libfuzzer-dotnet`) can mutate inputs toward new branches. The assembly that holds the loop
(`DemaConsulting.CanvasNet.Fuzz`) must never be instrumented: that crashes the process at start-up. The target code is
therefore in the harness and the code under test is in the instrumented libraries.

## Targets

Every target is a separate libFuzzer entry point over bytes. The render sizes are small (128 to 256 pixels) and the
load budgets are set low, so that an execution is cheap.

- `codecs`: `ImageDecoder.Load` (the format is sniffed): PNG, JPEG, JPEG 2000, TIFF, BMP, and GIF. An image whose
  header declares more than 2048 x 2048 pixels is not decoded (the documented `GetInfo` triage). Handled by design:
  `InvalidDataException` and `UnsupportedImageFeatureException`.
- `svg`: `SvgCodec.Load` at 128 x 128 with `SvgReadOptions` budgets far below the defaults, no system fonts, and a
  `FolderImageResolver` whose file-access policy denies every file. Handled by design: `InvalidDataException`.
- `office`: `PptxDocument` or `VsdxDocument`: open and render the first slide or page at 160 x 120. The first byte
  selects the reader (even: PowerPoint, odd: Visio). Handled by design: `InvalidDataException`,
  `PptxUnsupportedFeatureException`, and `VsdxUnsupportedFeatureException`.
- `fonts`: `TrueTypeFont.Load` and the glyph rasterizer: a fixed string is measured and drawn at 24 px. Handled by
  design: `InvalidDataException`.
- `pdf`: `PdfDocument.Open` (PdfKit) and `Render` of page 0 at 36 dpi, lowered so that no side exceeds 256 pixels.
  Handled by design: `InvalidDataException` and `UnsupportedImageFeatureException`.
- `tex`: `MathMlDocument.ParseTex` (the bytes are read as UTF-8; the first byte selects the display mode, even: inline,
  odd: block), then the render to SVG at 10 px with `MathMlLimits` far below the defaults. Handled by design:
  `MathMlSyntaxException`, `MathMlRenderException`, and `InvalidDataException`.

## Running one target, with the guardrails

```text
pwsh ./fuzz/run.ps1 -Help
pwsh ./fuzz/run.ps1 -Mode Replay -Target All          # the committed seeds and saved crashes, no fuzzer, any OS
pwsh ./fuzz/run.ps1 -Target svg                       # one target for the default 180 seconds
pwsh ./fuzz/run.ps1 -Target pdf -MaxTotalTime 30      # one target for 30 seconds
pwsh ./fuzz/run.ps1 -Mode Build                       # only publish and instrument the harness
```

The machine that runs the fuzzer is usually shared with other people, agents, and builds, so the script enforces these
guardrails; they cannot be switched off for a local run:

- **One target per run.** Fuzz mode refuses `All`; run the targets one after the other, never side by side.
- **One job, one worker:** libFuzzer runs with `-jobs=1 -workers=1`.
- **Limits:** `-rss_limit_mb=2048`, `-timeout=10` seconds per input, and `-max_total_time` (the `-MaxTotalTime`
  parameter, default 180 seconds). The managed heap of the target is capped at 1.5 GiB (`DOTNET_GCHeapHardLimit`), so a
  runaway allocation is an exception (a crash artifact) instead of a stalled machine. `-rss_limit_mb` measures the
  native driver only, because `libfuzzer-dotnet` runs the target as a child process, and is a backstop.
- **One core, lowest priority.** On Windows the script sets its own process to Idle priority with
  `ProcessorAffinity = 1` before it starts the driver, and the driver and the target process inherit both. On Linux and
  WSL the driver runs under `nice -n 19 taskset -c 0`.
- **Never run it at the same time as a build or a test run.** The script builds first and fuzzes afterwards, in
  sequence, and warns when it sees an MSBuild process.

`-Unthrottled` lifts the priority and the one-core limit. It exists only for the scheduled workflow, whose runner
belongs to the job; do not use it on a shared machine.

The script publishes the harness to `fuzz/bin/plain` with `-p:TargetFrameworks=net10.0` (mandatory: the CanvasNet
projects multi-target `net10.0` and `net11.0`, and a machine without the .NET 11 SDK cannot restore them otherwise; the
property is harmless on a machine that has it), instruments a copy in `fuzz/bin/instrumented` with the `sharpfuzz` tool
pinned in `.config/dotnet-tools.json`, downloads the pinned `libfuzzer-dotnet` release into `fuzz/.tools` (the tag and
the SHA-256 are in the script; a mismatch stops it), and fuzzes the target with a working corpus under
`fuzz/work/corpus/{target}` that starts from the committed seeds. Crash artifacts are saved under
`fuzz/work/crashes/{target}`, the log under `fuzz/work/{target}.log`. The exit code is 1 when an artifact was saved, and
the script prints the exact `replay` command for each.

Where to run it: **Windows** (the script uses the Windows release of the driver) and **Linux or WSL** (clone the
repository on the WSL file system, not under `/mnt/c`); both need the .NET 10 SDK or later. **GitHub Actions**: the
scheduled workflow `.github/workflows/fuzz.yaml` runs weekly (Sunday, 03:00 UTC) and on demand, one runner per target,
20 minutes each by default. It does not run on pull requests. **macOS**: only `-Mode Replay` and `-Mode Build`; the
driver has no macOS release.

## Seeds and crash inputs

- `fuzz/corpus/{target}/*.seed` are the starting seeds, built from the tiny valid files of the test data of the
  repository (PngSuite, JPEG, GIF, TIFF, JPEG 2000, SVG, PPTX, VSDX, font, and PDF fixtures); the `tex` seeds are short
  equations written in the seed generator. Nothing is downloaded. The `office` seeds start with their selector byte. The
  BMP seeds are made by the BMP codec, because the repository has no BMP file. Regenerate them with
  `dotnet fuzz/bin/plain/DemaConsulting.CanvasNet.Fuzz.dll seed . fuzz/corpus` (the seeds named `regression-*` are
  kept). The seeds are binary: `.gitattributes` marks them `binary`, and they must stay small and free of secrets.
- `fuzz/crashes/{target}/` holds the **open findings**: the input that libFuzzer saved for a defect that is not fixed
  yet, committed as `open-{description}.crash`. The folder exists for every target. `-Mode Replay` replays it (an open
  finding fails until it is fixed); the unit tests do not, because they must pass.
- A **fixed** finding is kept as a regression test: `git mv` the (preferably minimized) input to
  `fuzz/corpus/{target}/regression-{description}.seed`, and add a named unit test for the fix. The replay tests of the
  normal build run every seed of the corpus, including the regression seeds, through the same target code that the
  fuzzer drives (the test projects compile the target source files). An empty or missing corpus fails the test.

The replay tests are in `test/DemaConsulting.CanvasNet.Tests/Fuzz` (`codecs`, `fonts`),
`test/DemaConsulting.CanvasNet.Svg.Tests/Fuzz` (`svg`), `test/DemaConsulting.CanvasNet.Pptx.Tests/Fuzz` and
`test/DemaConsulting.CanvasNet.Vsdx.Tests/Fuzz` (`office`, each its own format), and
`test/DemaConsulting.CanvasNet.Pdf.Tests/Fuzz` (`pdf`), and
`test/DemaConsulting.CanvasNet.MathMl.Tests/Fuzz` (`tex`).

## Without the script

The equivalent commands, for a machine where PowerShell is not available (Linux shown):

```text
dotnet tool restore
dotnet publish fuzz/DemaConsulting.CanvasNet.Fuzz -c Release -p:TargetFrameworks=net10.0 -o fuzz/bin/plain
cp -r fuzz/bin/plain fuzz/bin/instrumented
ls fuzz/bin/instrumented/*.dll | grep -Ev '/(DemaConsulting.CanvasNet.Fuzz|SharpFuzz.*|System.*|Microsoft.*|dnlib).dll$' \
  | xargs -n1 dotnet sharpfuzz
mkdir -p fuzz/work/corpus/svg fuzz/work/crashes/svg && cp fuzz/corpus/svg/* fuzz/work/corpus/svg/
CANVASNET_FUZZ_TARGET=svg DOTNET_GCHeapHardLimit=0x60000000 nice -n 19 taskset -c 0 ./fuzz/.tools/libfuzzer-dotnet-ubuntu \
  -jobs=1 -workers=1 -max_total_time=30 -timeout=10 -rss_limit_mb=2048 -max_len=65536 -dict=fuzz/dict/svg.dict \
  -artifact_prefix=fuzz/work/crashes/svg/ --target_path=dotnet \
  --target_arg=$PWD/fuzz/bin/instrumented/DemaConsulting.CanvasNet.Fuzz.dll fuzz/work/corpus/svg fuzz/corpus/svg
dotnet fuzz/bin/plain/DemaConsulting.CanvasNet.Fuzz.dll replay svg fuzz/work/crashes/svg
```

## Triage of a finding

1. Reproduce it: `dotnet fuzz/bin/plain/DemaConsulting.CanvasNet.Fuzz.dll replay {target} {artifact}` (the script prints
   the command). The stack trace names the defect.
2. Keep the input as an open finding in `fuzz/crashes/{target}/open-{description}.crash`, and record it below.
3. Minimize it (libFuzzer with `-minimize_crash=1`, under the same guardrails, or by hand) and fix the defect.
4. Move it to `fuzz/corpus/{target}/regression-{description}.seed`, add the named unit test, and update the log below.

## Findings

There is no open finding: `fuzz/crashes/{target}/` is empty. Every defect that the harness found in CanvasNet is fixed
and kept as a regression seed that the replay tests run:

- `codecs`: `corpus/codecs/regression-jpeg-progressive-scan-parameters.seed` (602 bytes). A progressive JPEG scan header
  with a spectral selection end above 63 made the AC refinement index outside the 64-entry coefficient block
  (`IndexOutOfRangeException`). The root cause is that the scan parameters of a progressive scan were never validated.
  They are now checked as in T.81 section G.1.1.1.1 and libjpeg (`Ss <= Se <= 63`, a DC scan has `Se = 0`, an AC scan
  has one component, a refinement scan has `Al = Ah - 1`, `Al <= 13`), a scan with no component and a DC magnitude
  category above 16 are rejected as well, all with `InvalidDataException`. Unit tests:
  `JpegCodecProgressiveScanTests`.
- `fonts`: `corpus/fonts/regression-cff-charstring-draws-before-moveto.seed` (327 KB, a mutated OpenType/CFF font). A
  Type 2 charstring that draws before its first `moveto` made the path builder throw `InvalidOperationException`. Every
  line, curve, and flex operator now needs an open subpath and otherwise throws `InvalidDataException`, the loader's
  documented exception. Unit tests: `CffCharstringInterpreterTests`.
- `office`: `corpus/office/regression-encrypted-zip-entry.seed` (2.7 KB, a Visio drawing). A part with an unsupported
  encryption method made `ZipArchiveEntry.Open` throw `NotSupportedException` (.NET 11), which no layer of the Office
  readers documents. `OpcPackage` now maps it to `OpcFormatException`, which the PowerPoint and Visio readers report as
  `InvalidDataException`. Unit tests: `OpcPackageTests`. The same entry made the FileAssert fuzz campaign fail too.
- `pdf`: `corpus/pdf/regression-huge-media-box-matrix-overflow.seed` (1 KB). A `/MediaBox` with a coordinate of 1e100
  points is a finite number for PdfKit, but overflowed to infinity in single precision, so the base matrix was NaN and
  PdfKit's matrix constructor threw `ArgumentOutOfRangeException`. The bridge now treats a page box with a coordinate
  beyond one million points as unusable and substitutes US Letter, like it does for an empty box. Unit tests:
  `PdfDocumentPageSizeTests`. The defect was in the bridge, not in PdfKit.

None of the four was a stack overflow or an out-of-memory condition: libFuzzer reports every escaped exception as
`deadly signal`, and the replay command prints the managed stack.

After the fixes, the runs under the guardrails found nothing more: 60 seconds each for `codecs` (45,349 executions) and
`fonts` (125,554), and 120 seconds each for `office` (653,672) and `pdf` (272,553).

## Smoke run

The harness was verified with one run of 30 seconds per target (Windows, Idle priority, one core, the guardrails above):

| Target | Executions | Crashes |
| :----- | ---------: | ------: |
| `codecs` | 2,527 | 1 (fixed, see above; the run stops at the first crash) |
| `svg` | 44,024 | 0 |
| `office` | 16,827 | 0 |
| `fonts` | 3,231 | 1 (fixed, see above) |
| `pdf` | 12,842 | 0 |

The longer campaigns run later, separately: the scheduled workflow, or a run of `run.ps1` with a larger
`-MaxTotalTime`, one target at a time.
