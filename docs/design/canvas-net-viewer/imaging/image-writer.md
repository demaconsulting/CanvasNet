### ImageWriter

![Imaging Structure](ImagingView.svg)

#### Purpose

`ImageWriter` writes pixels to a file. Its single responsibility is the output side of the tool: choose the format,
encode, and put the file in place safely. The unit consists of the static class `ImageWriter` and the supporting
records `WriteOptions` and `WriteResult`.

#### Data Model

**WriteOptions** (record, no positional members): the `init` properties `Format` (an `OutputFormat?`; `null` means from
the extension), `Quality` (JPEG, 1 to 100; `ImageWriter.DefaultQuality`, 90), `NoClobber` (off), and
`FlattenBackground` (the color a JPEG is flattened over; opaque white). `WriteOptions.Default` is a default instance:
format from the extension, quality 90, overwrite, and white.

**WriteResult** (record): `Path` (as given), `Format`, `Width`, `Height`, `Bytes` (the size of the file written),
and `Flattened` (transparency was flattened for JPEG).

**ExtensionFormats**: the output format of each extension (`.png`, `.jpg`, `.jpeg`, `.bmp`, `.tif`, `.tiff`, `.svg`,
case-insensitive; a read-only view that cannot be changed, not even through a cast); the `formats` command lists the
same extensions and a test keeps the two consistent. The extension `.svg` is the format `OutputFormat.Svg`, which only
the render operation writes (see `StageSvg`). The `--format` option accepts `png`, `jpeg`, `jpg`, `bmp`, `tiff`, `tif`,
and `svg` (the same SVG output as the extension, for the render operation only). The constants `MinQuality` (1),
`MaxQuality` (100), and `DefaultQuality` (90) are the quality range.

#### Key Methods

**ResolveFormat(outputPath, formatOption)**: the option wins when given (an unknown name is a `usage-error`);
otherwise the extension decides (a missing or unknown extension is a `usage-error` that says how to choose).

**ResolvePixelFormat(outputPath, formatOption)** (internal): `ResolveFormat` for every writer of pixels (`Stage`, the
pixel contact sheet, the comparison): an output whose format is `Svg` is a `usage-error` that says only `render` and
`montage` write SVG, so the mistake is reported before any input is loaded. The montage resolves the format first and
calls this only for a format that is not `Svg`.

**StageSvg(svg, width, height, outputPath, inputPathForGuard, options)** (internal): checks the target as `Stage`
does and writes the text as UTF-8 without a byte-order mark to the same kind of temporary file through the shared
`StageEncoded`; the `WriteResult` has the format `Svg`, the size of the picture, and `Flattened` false. Only
`NoClobber` of the options applies.

**CheckTarget(outputPath, inputPath, noClobber)**: throws `same-input-output` when the two paths are identical after
full-path normalization and symbolic link or junction resolution: the same full path, or links in either path (to a
file, or to any folder on the way, including a link whose target itself goes through a link, as `/var` does on macOS)
lead to the same file (compared ignoring case on Windows and macOS, whose file systems are case-insensitive by default -
which can only refuse more, never less). It compares path names, not file identity, so a hard link to the input is not
detected; that is safe because the input is read and decoded completely before any output is written, and an output is
written to a new temporary file that is moved over the target name, which replaces that directory entry instead of
writing into the existing file - a hard-linked output name gets a new file and the input keeps its content. Platform
file-identity checks would need operating-system-specific APIs and add no data safety. `CheckTarget` also throws
`output-write-failed` when the output is an existing directory, is not a valid path (empty, a null character, too long,
a format the system does not support), or has a file where one of its folders should be (a folder that does not exist is
fine: `Write` creates it), and `output-exists` when it exists and `noClobber` is set. The operations call it before
loading the input so that an output mistake is reported before any work is done; `Write` calls it again.

**CheckTargets(outputPaths, inputPaths, noClobber)**: the check of a command with several outputs and inputs, without
writing anything. For each output, in order: the path must be usable (`output-write-failed`), must not be the same
file as any input (`same-input-output`, by the same `IsSameFile` comparison as `CheckTarget`), must not be an existing
directory (`output-write-failed`) and, with `noClobber`, must not exist (`output-exists`); then it must not be the same
file as an output before it (`usage-error`: two outputs cannot share a file). Null arguments or elements throw
`ArgumentNullException`. `CheckTarget` and `CheckTargets` share the private helpers that make these checks.

`Stage` and `StageSvg` share the private `StageEncoded`, which creates the directory and the temporary file and
reports a failure as `output-write-failed`.

**Write(surface, outputPath, inputPathForGuard, options)**: stages the output with `Stage` and commits it at once
(`Stage(...)` then `Commit()`), so a single output is written atomically.

**Stage(surface, outputPath, inputPathForGuard, options)**: validates the arguments (a quality outside 1 to 100 is
a defect of the caller and throws `ArgumentOutOfRangeException`), resolves the format, checks the target, flattens
the surface over `FlattenBackground` when the format is JPEG and any pixel is not opaque (using
`Surface.FlattenOver` and `Surface.HasTransparency`), creates the target directory when needed, and encodes into a
temporary file in the target
directory (a short fixed name with a new GUID, so a long target name cannot make the temporary name too long;
created with `CreateNew`). It returns a `StagedOutput` that holds the temporary file and the `WriteResult` (with
the size of the encoded file). A failure while staging deletes the temporary file and is reported as
`output-write-failed`.

**ImageWriter.PublishAll(outputs)**: publishes staged outputs all or nothing. For each target in order, an
existing target is renamed to a unique backup in the same directory (`.canvasnet-{guid}.bak`, a short fixed name like
the temporary files) and the temporary file is moved into place (a target that appeared under `--no-clobber` is
`output-exists`). When any step fails, every target that was touched is rolled back, including the one whose step
failed (its backup is restored over whatever now holds the name, a target that did not exist stays absent, and a failed
backup rename leaves nothing to restore): each published new file is deleted and its backup restored, every restore is
attempted even if another fails, the remaining temporary files are deleted, and the original error is reported
(`output-write-failed` or `output-exists`); on success
the backups are deleted, and failing to delete one is ignored. The residual case is a failure to restore a backup: the
error then also names the backup that still holds the previous content. **StagedOutput.Commit()** publishes one output
through `PublishAll` and returns the `WriteResult`. **StagedOutput.Dispose()**: deletes the temporary file unless
it was committed, so a staged output that is abandoned (because a later output failed) leaves nothing behind.
A command that writes several outputs stages all of them first and publishes them with `PublishAll` only when every
one was staged, so a failure while rendering or encoding leaves no new or partial output and every existing output
untouched, and a failure while publishing is rolled back. The encoders are PNG (RGBA), JPEG (at the quality), BMP (32
bits per pixel, with alpha), and TIFF (uncompressed, with alpha); all are deterministic, so the same pixels and options
give the same bytes. The surface passed in is never modified or disposed.

#### Error Handling

`ViewerException` with `usage-error` (format), `same-input-output`, `output-exists`, and `output-write-failed` (an
`IOException`, `UnauthorizedAccessException`, or `NotSupportedException` while creating the directory, writing the
file, or moving it; the cause is attached and the message names the output). An `IOException` after a successful
check while `NoClobber` is set and the target now exists (another process created it) is reported as
`output-exists`. Null arguments throw `ArgumentNullException`. Any other exception is a defect and propagates.

#### Dependencies

- **ViewerException** and **ErrorCodes** - the expected-error contract.
- **SourceLoader** (the format names) - `ToFormatName`.
- **CanvasNet core library** - `Surface` (including `FlattenOver` and `HasTransparency`), `Rgba32`, and the PNG, JPEG,
  BMP, and TIFF codecs.

#### Callers

- **ImageComparer** and **MontageBuilder** - check all their targets once with `CheckTargets` before loading anything.
- **ImageRenderer** - checks every target, stages each page's result, and publishes them all with
  `PublishAll` once every page has succeeded; **ImageComparer** does the same for its pictures, and **MontageBuilder**
  for its sheet.
- **SvgFlattener** - checks its target with `CheckTarget` before reading anything, and publishes the flattened copy,
  staged in a `StagedOutput` beside the target, with `PublishAll`.
- **Library users** - call `ResolveFormat` and `Write` to write a surface of their own.
