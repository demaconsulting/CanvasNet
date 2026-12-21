### ImageWriter

#### Verification Approach

`ImageWriter` is verified with unit tests in `ImageWriterTests.cs`. Surfaces are generated in memory (an opaque
gradient and one with transparency), written into a temporary directory, and decoded again with the codec of the
output format, so the expected pixels come from the generator and the decode from the codec, never from the writer.
The overwrite and atomic-write behavior is checked by looking at the directory contents after success and after
failure, and a failing write is provoked by putting a file where the output's directory would have to be. The
same-file rule is checked with real links (a junction on Windows, symbolic links and hard links where the system
allows them) in a scratch folder; the temporary files are created by the OTS library FileScope, so a test never
substitutes a fake file system.

#### Test Environment

N/A - standard test environment; the tests write only to temporary directories that each test deletes.

#### Acceptance Criteria

- All unit tests pass with zero failures.
- The format follows the option, then the extension; mistakes are usage errors.
- PNG, BMP, and TIFF outputs decode to exactly the pixels written, including alpha; JPEG outputs are close.
- Transparency is flattened over the background for JPEG only.
- An existing output is overwritten by default and kept with no-clobber; an output that is the input is refused.
- The targets of a command with several outputs and inputs are checked in one step, without writing.
- No temporary file is ever left behind; the same pixels give the same bytes.

#### Test Scenarios

**ImageWriter_ResolveFormat_Extension_SelectsFormat**, **ImageWriter_ResolveFormat_FormatOption_WinsOverExtension**,
**ImageWriter_ResolveFormat_UnknownFormat_ThrowsUsageError**, **ImageWriter_ExtensionFormats_AreWellFormed**, and
**ImageWriter_Write_FormatOption_EncodesThatFormat**: every extension (in any case, also in a directory name with
dots) selects its format; the option, with its short names and surrounding spaces, wins over an unrelated extension;
an unknown name, no extension, and an unknown extension are usage errors that say what to do; the table is lower
case with a dot and covers every format; an output named `.dat` is encoded as the format named.

**ImageWriter_Write_LosslessFormat_KeepsEveryPixelIncludingAlpha**: PNG, BMP, and TIFF outputs of an image with
transparency decode to exactly the same pixels, and the result reports the path, size, and file length.

**ImageWriter_Write_JpegOfOpaqueImage_IsCloseAndNotFlattened**,
**ImageWriter_Write_JpegOfTransparentImage_FlattensOverBackground**, **ImageWriter_Write_JpegQuality_ChangesFileSize**,
**ImageWriter_WriteOptionsDefault_HasDocumentedDefaults**, and **ImageWriter_Write_InvalidArguments_Throw**: a JPEG
of an opaque image is close and not flattened; a fully transparent image becomes white or black as the flatten
background says, is reported as flattened, and the source surface is unchanged; a high quality gives a larger file
than a low one; the defaults are the documented ones; null arguments and a quality outside 1 to 100 throw.

**ImageWriter_Write_ExistingOutput_IsOverwrittenWithoutLeftovers**, **ImageWriter_Write_MissingDirectory_IsCreated**,
and **ImageWriter_Write_DirectoryCannotBeCreated_ThrowsOutputWriteFailed**: an existing file is replaced by the new
image and the directory then holds only the output; a missing directory path is created; a blocked directory (a file
where a folder should be) is `output-write-failed` naming the output and the file in the way.

**ImageWriter_PublishAll_FailureOnStep_RestoresEverything**,
**ImageWriter_PublishAll_FailureAfterNameIsOccupied_ReplacesOccupantWithBackup**,
**ImageWriter_PublishAll_SameTargetTwiceAndFailure_RestoresOriginal**,
**ImageWriter_PublishAll_FailureOnMove_KeepsTheOldContentAndLeavesNoTemporaryFiles** and
**ImageWriter_PublishAll_Success_ReplacesAllAndLeavesNoBackups**: with three staged outputs, of which the first and
third exist, a failure injected (through the internal seam) on the move of the first, second or third output, or on the
backup rename of the first or third, is reported as `output-write-failed`; the two existing files are byte-identical to
before at their original names, the new second file is gone, and no temporary or backup file remains. When the move
fails after something else (a partial file) took the target name, the backup still replaces it; a target listed twice
is restored to its original content; when every move succeeds all outputs are the new image and no backup remains. A
single staged output whose move fails (`ImageWriter_PublishAll_FailureOnMove_...`) keeps the old content of its target
and leaves only the target in the folder: the temporary file that FileScope created is deleted, and no backup is left.
_Not verified, by design:_ a failure to restore a backup itself (the error then names the backup file). The publication
(the backup rename, the move without overwrite, the rollback) is CanvasNet code, because FileScope has no atomic
no-clobber publish and no commit of several files; these tests are its evidence.

**ImageWriter_PublishAll_BackupCannotBeRemoved_IsReportedAndTheOutputsStayPublished** and
**ImageWriter_PublishAll_FailureAndTemporaryCannotBeRemoved_NamesTheFileWithoutMaskingTheCause**: the internal seam
fails the removal of the backup (after every output was published) and of the temporary file (after a failed move). In
the first, the call fails with `output-write-failed`, its message says the outputs were written and names the one
backup, the new image is in place and the backup holds the previous content; in the second, the error keeps the move
failure as its cause and message, adds that the temporary file could not be removed and names it, the file is still
there, and the old output is intact. The message of each names the reason the removal failed, in parentheses after the
file.

**ImageWriter_Write_ReadOnlyOutput_IsRefusedAndNothingChanges**, **ImageWriter_CheckTarget_ReadOnlyOutput_IsRefused**,
**ImageWriter_PublishAll_ReadOnlyTarget_TouchesNothing**,
**ImageRenderer_Execute_ReadOnlyOutput_IsRefusedAndNothingChanges**,
**SvgFlattener_Execute_ReadOnlyOutput_IsRefusedAndNothingChanges**, and
**MontageBuilder_Execute_ReadOnlyOutput_IsRefusedAndNothingChanges**: an existing output that is read-only (the
read-only attribute; on Linux and macOS the same call removes every write permission, and the scenario skips itself
where the user can write anyway, as root) is refused with `output-write-failed` and a message that says the existing
file is read-only; the content and the read-only state are unchanged and the folder holds only the files it held before
(no backup, no temporary file). This is checked for PNG, JPEG, BMP, and TIFF through `Write`, for the check a command
runs before it loads anything (`CheckTarget` and `CheckTargets`; with no-clobber the existing output is still
`output-exists`), for a render to PNG and to SVG, for a flatten, and for a contact sheet as PNG and as SVG. With two
staged outputs, the second over a read-only file, `PublishAll` renames and moves nothing (the test seam sees no backup
or move step), so the first target keeps its content too. After the read-only state is cleared the same write replaces
the output. No clock is used.

**ImageWriter_Write_NoClobberAndExistingOutput_ThrowsOutputExistsAndKeepsFile** and
**ImageWriter_Write_NoClobberAndNewOutput_WritesFile**: no-clobber refuses an existing file, leaves it untouched and
leaves no temporary file, and still writes a new one.

**ImageWriter_Write_OutputIsInput_ThrowsSameInputOutput** and **ImageWriter_CheckTarget_Problems_AreReported**: an
output named through a different spelling of the input path is refused and the input is untouched;
`CheckTarget` reports the input as output, an existing directory, and (with no-clobber) an existing file, and accepts a
fresh path and a file it may overwrite.

**ImageWriter_CheckTarget_LinkedDirectory_IsSameFile**, **ImageWriter_CheckTarget_LinkTargetThroughLink_IsSameFile**,
and **ImageWriter_CheckTarget_HardLinkToTheInput_IsSameFile**: an output reaching the input through a symbolic link
to its folder, through a link whose stored target itself goes through another link (as `/var` does on macOS), or
through a hard link in another folder is refused as `same-input-output` (the same file identity, read by FileScope
from the opened files, which a comparison of names cannot see; a hard-linked output is also a `usage-error` as the
second of two outputs), while another name in the same folder is accepted; the symbolic link tests skip themselves
only where the operating system refuses to create symbolic links, and the hard link test where it refuses hard links.

**ImageWriter_CheckTargets_NewOutputsThroughALinkedFolder_AreTheSameFile**: two outputs that do not exist yet, one
named directly and one through a link to its folder (a junction on Windows, a symbolic link elsewhere), have no file
identity but the same real path, so they are a `usage-error` as two outputs for one file, while a different name
through the link is accepted.

**ImageWriter_CheckTarget_UnusablePath_IsOutputWriteFailed**: an empty path, a path with a null character, and a path
below a file are `output-write-failed` (the last names the file that is in the way); a folder that does not exist is
accepted.

**ImageWriter_CheckTargets_OutputIsAnyInput_ThrowsSameInputOutput**,
**ImageWriter_CheckTargets_TwoOutputsSameFile_ThrowsUsageError**, **ImageWriter_CheckTargets_DistinctPaths_Passes**, and
**ImageWriter_CheckTargets_NoClobberAndExistingOutput_ThrowsOutputExists**: an output that is the first, middle, or last
of three inputs (spelled with a dot segment) is `same-input-output`; two outputs that are one file (a dot segment, and
another case where the file system ignores case) are a `usage-error`; distinct outputs, an existing output that may be
overwritten, and an empty output list pass; with no-clobber an existing output is `output-exists` (and is untouched),
and a directory is `output-write-failed`.

**ImageWriter_Write_LongFileName_IsWritten**: a file name of 244 characters is written and the folder holds only the
output, because the temporary file does not take its name from the target.

**ImageWriter_Write_SamePixelsTwice_WritesIdenticalBytes**: the same image written twice as each format gives the
same bytes.

**ImageWriter_ExtensionFormats_CannotBeChangedThroughACast**: the table of extensions is not a `Dictionary`, adding,
replacing, removing, and clearing through `IDictionary` throw `NotSupportedException`, and the table still resolves
`.PNG` to PNG.

**ImageWriter_ResolveFormat_SvgExtensionAndName_AreSvg**, **ImageWriter_Write_SvgOutput_IsRefusedAsPixels**,
**ImageWriter_StageSvg_WritesUtf8TextOnCommit**, and **MontageBuilder_Execute_SvgOutput_WritesAnSvgSheet**
(`ImageWriterSvgOutputTests.cs`; the requirement `CanvasNetViewer-Imaging-ImageWriter-SvgOutput`): `.svg` in any case
resolves to the format `Svg`, which has exactly one extension and the format name `svg` (`png` with the name `svg`
resolves to `Svg` too); `ResolvePixelFormat` and `Write` refuse an `.svg` output or the name `svg` with a `usage-error`
that says SVG (and names `render` and `montage` as the commands that write it), and write nothing; text with a
supplementary character staged by `StageSvg` is absent until it is
committed, an abandoned stage leaves no file, and the committed file is the UTF-8 text without a byte-order mark with
the size and format of the result; a contact sheet with an `.svg` output is written as an SVG sheet (it does not go
through the pixel path); and
**ImageComparer_Execute_SvgTarget_ThrowsUsageErrorBeforeWriting** (`ImageComparerTests.cs`): a comparison whose diff
target is named `.svg`, or is written with the SVG format, is a `usage-error` that names SVG, with nothing written.
