### RealPath Unit Verification Design

This document describes the unit-level verification strategy for the internal `RealPath` unit (`RealPath` and
`FileOpenHooks`) in the `DemaConsulting.CanvasNet.Files` namespace.

#### Verification Approach

The unit is verified against the real operating system through the real `DemaConsulting.FileScope` package, because its
purpose is to put the guarantees of that package at the service of the `Files` subsystem: real temporary files and
folders are opened with `RealPath.Open` (with no plan, and with a `ContainmentPlan` in the within and the block mode),
and the outcomes (`OpenAttempt.Failure`, `Reason`, `File.FinalPath`, and the stream) and the answers of
`RealPath.TryGetFolderLocation` and `RealPath.ExactSpelling` are compared with what the test created. FileScope itself
is not mocked and not re-verified here: its guarantees are asserted only as far as the unit relies on them (see
*DemaConsulting.FileScope Verification*, `ots/file-scope.md`). The tests reach the internal unit through the core
assembly's `InternalsVisibleTo` grant. Every scenario that exists on one operating system only runs there and skips
elsewhere with the reason; the CI matrix (Windows, Linux, and macOS on Arm64, each with .NET 10 in every build and with
.NET 10 and 11 in the release and weekly full-matrix builds) runs each of them, and the requirements link them with
source filters, so only runs on the right system count:

| Scenario | Windows | Linux | macOS |
| --- | --- | --- | --- |
| Plain file, file through a directory link, linked folder | runs (junction) | runs | runs |
| Missing file, missing folder, directory | runs | runs | runs |
| `/dev/null` and a named pipe are not regular files and never block | skips | runs | runs |
| Within mode: a link inside a root is followed, a link or path outside is refused | runs (junction) | runs | runs |
| Block mode: every link below the root is refused, a linked root is trusted | runs (junction) | runs | runs |
| Hard-linked file: refused when contained, read when trusted | runs | runs | runs |
| Missing root is refused and never opened unconfined | runs | runs | runs |
| Execute-only folder: no location, a contained open fails closed | skips | runs (not as root) | runs (not as root) |
| Case-insensitive temporary folder: stored letter case of a path and a folder | runs | skips | runs |
| Missing tail and ambiguous name are kept as written | runs | runs | runs |
| Case-sensitive temporary folder: both case variants exist | skips | runs | skips |
| Volume GUID real paths compared exactly | runs | skips | skips |
| Network classification of UNC and local paths | runs | skips | skips |

Whether the temporary folder ignores letter case is probed by creating a file and looking for it in upper case; no test
changes a setting of the file system (no per-directory case sensitivity, no disk image), so the case-insensitive
scenarios run where the default temporary folder is case-insensitive (Windows, macOS) and the case-sensitive ones where
it is case-sensitive (Linux). A directory link is a directory symbolic link or, on Windows, an NTFS junction, which
needs no privilege, so the link scenarios run everywhere. A hard link is created with the scratch-folder helper of
FileScope, and the scenario skips with the reason where the host cannot create one.

The named-pipe open runs on the test thread with no time limit and no duration is asserted: an open that blocked would
never return, which the time limit of the CI job reports. What the unit does not verify, because the system cannot be
set up on CI, is the refusal of a network share, of a file system not known to be local, and of another mounted file
system, and the mapped-network-drive branch of `IsNetworkLocation`: those refusals are the guarantees of FileScope and
are covered by its own verification and by review.

Unit tests reside in `RealPathTests.cs` in the `Files` folder of the `DemaConsulting.CanvasNet.Tests` project; the
seams in `FileOpenHooks` are exercised by the resolver tests (see *FileReferenceResolver Unit Verification Design*).

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline on each operating system
- **Package**: `DemaConsulting.FileScope`, restored with the core project; no other external service
- **Files**: per-test temporary directories, deleted by the test (the scratch folder of FileScope for the hard-link
  scenario); `/dev/null` on Linux and macOS
- **Tools**: `mkfifo` (Linux and macOS) for named pipes; Unix file modes (Linux and macOS) for the execute-only folder;
  directory links with `cmd.exe` junctions (Windows)

#### Acceptance Criteria

A unit-level test run passes on an operating system when every scenario that runs there passes. A wrong or missing
final path where the system can tell it, a directory, device or pipe delivered as a file, a blocked open, a link that
leaves the roots followed, a link below a block-mode root followed, a hard-linked file delivered through a contained
open, a root that does not exist ignored, a real path compared ignoring letter case, or a wrong on-disk spelling
constitutes a failure.

#### Unit-Level Test Scenarios

##### CanvasNet-Files-RealPath-FinalPath: The Real Path of an Open File

**Tests**: `RealPath_Open_PlainFile_ReportsItsFinalPathAndAnOpenStream`,
`RealPath_Open_FileThroughADirectoryLink_ReportsTheTarget` (Windows, Linux, macOS each)

A trusted open of `Folder/File.txt` succeeds, reports the real location of the temporary folder joined with the stored
spelling `Folder/File.txt` as its final path (compared exactly), a length of 7 and a stream that reads `content`; a file
opened through a directory link reports the path below the link's target.

##### CanvasNet-Files-RealPath-Unavailable: No Location Rather Than a Wrong One

**Tests**: `RealPath_Open_MissingRoot_IsRefusedAndNeverOpenedUnconfined`,
`RealPath_ExecuteOnlyFolder_HasNoLocationAndAContainedOpenFailsClosed` (Linux, macOS)

A contained open whose root does not exist is `Refused` and delivers no file. A folder made execute-only (mode 0100: it
may be searched but not listed) has no real location (FileScope reads a folder to resolve it), a contained open with it
as the root is `Refused`, and a trusted open of a file inside it is still read; the test restores the mode afterwards
and skips when permissions are not enforced (a process running as root).

##### CanvasNet-Files-RealPath-RegularFile: Only a Regular File Is Delivered

**Tests**: `RealPath_Open_MissingAndNonRegularEntries_AreToldApart`,
`RealPath_Open_RootThatCannotBeConfined_StillClassifiesDirectoriesAndMissingEntries`,
`RealPath_Open_FifoAndDevice_AreNotRegularFilesAndNeverBlock` (Linux, macOS),
`RealPath_Open_ContainedRefusals_KeepTheMissingAndNotAFileClassification` (Linux, macOS)

A missing file and a missing folder are `Missing`; a file used as a folder is `Missing` or `InvalidPath`, depending on
what the system reports; a directory is `NotRegularFile`. On Linux and macOS `/dev/null` and a named pipe are
`NotRegularFile`. When a contained open refuses the path, a link that leads nowhere is still `Missing` and a directory
is still `NotRegularFile` (the entry is asked about by name first); a regular file stays `Refused`.

##### CanvasNet-Files-RealPath-NonBlockingOpen: Named Pipes and Missing Files

**Tests**: `RealPath_Open_FifoAndDevice_AreNotRegularFilesAndNeverBlock` (Linux, macOS),
`RealPath_Open_MissingAndNonRegularEntries_AreToldApart`

A named pipe without a writer is reported as not a regular file at once, and a missing file or folder is told from an
entry that exists.

##### CanvasNet-Files-RealPath-ContainedOpen: The Open Confined to Folders

**Tests**: `RealPath_Open_WithinMode_FollowsLinksThatStayInsideAndRefusesTheRest`,
`RealPath_Open_BlockMode_RefusesEveryLinkBelowTheRootButTrustsTheRoot`,
`RealPath_Open_HardLinkedFile_IsRefusedWhenContainedAndReadWhenTrusted` (Windows, Linux, macOS each),
`RealPath_Open_MissingRoot_IsRefusedAndNeverOpenedUnconfined`,
`RealPath_ExecuteOnlyFolder_HasNoLocationAndAContainedOpenFailsClosed` (Linux, macOS)

In the within mode with `root` as the only root, a file below a link `root/in` to `root/real` is opened, and a file
below a link `root/out` to an outside folder, a file in the outside folder named directly, and a dot-dot escape from the
root are `Refused` with the reason "its real path is outside the allowed roots", which does not contain the temporary
directory. In the block mode a plain file below the root is opened, a file below the link `root/in` is `Refused` with
the reason that names a symbolic link or junction, and a file below the root reached through a link to the root
(`linked-root`, which is the trusted root itself) is opened. A hard link inside the root to a file outside it is
`Refused` with the reason that names a hard link under a plan, while the same hard link is opened by a trusted open. A
missing root and an execute-only root are refused and never opened unconfined.

##### CanvasNet-Files-RealPath-CanonicalDirectory: The Real Location of a Folder

**Tests**: `RealPath_TryGetFolderLocation_LinkedDirectory_ReturnsTheTarget` (Windows, Linux, macOS each),
`RealPath_ExactSpelling_FolderAndFileInAnotherCase_GiveTheStoredCase` (Windows, macOS)

A linked folder reports the same real location as its target, which ends with the target's name; a missing folder and a
file report none. In a case-insensitive folder, a folder written in upper case reports the location in the stored letter
case.

##### CanvasNet-Files-RealPath-NetworkLocation: Network Locations

**Tests**: `RealPath_IsNetworkLocation_UncAndLocalPaths_AreClassified` (Windows)

A UNC path and an extended-length UNC path (`\\?\UNC\server\share`) are network locations; a local temporary file, an
extended-length local path (`\\?\C:\x`), a `\\?\GLOBALROOT\` path and a device path (`\\.\NUL`) are not. A mapped
network drive cannot be created on CI, so that branch is covered by review.

##### CanvasNet-Files-RealPath-Comparison: Comparison Rules

**Tests**: `RealPath_IsUnder_BoundaryIsTheSeparator`

A folder contains itself and what lies below its separator (also with a trailing separator) but not a sibling that
shares its name as a prefix; the system root contains everything; trailing separators do not change equality; the
deepest shared folder is found by whole components.

**Tests**: `RealPath_IsUnder_ComparesLetterCaseExactly`, `RealPath_CommonAncestor_ComparesComponentsExactly`,
`RealPath_IsUnder_VolumeGuidPaths_ComparedExactly` (Windows)

Pure text, on every system, with `C:\work\allowed` (Windows) or `/work/allowed` (elsewhere): `...\ALLOWED\x` is outside
the root and `PathsEqual` of the two case variants is false, while `...\allowed\x`, the root itself, a root with a
trailing separator and a path with a trailing separator are inside, and the sibling `allowed2` is outside. The
written-path test (`IsUnderAsWritten`) of the case variant is inside on Windows and macOS and outside on Linux. The
deepest shared folder of `...\ALLOWED\x` and `...\allowed` is the parent; on Windows a drive letter in either case is
the same root. On Windows a file below `\\?\Volume{GUID}\Docs` is under that folder and under the volume root, and not
under `\\?\Volume{GUID}\docs` or the same folder on another volume.

The Windows text rules that the resolver applies (`IsWindowsDeviceName`, `IsOrdinaryExtendedPath`, and
`IsWindowsDeviceNamespace`) are pure text and are verified, on every system, with the resolver (see
*FileReferenceResolver Unit Verification Design*, `CanvasNet-Files-FileReferenceResolver-PathText`).

##### CanvasNet-Files-RealPath-ExactCase: The Letter Case Stored on Disk

**Tests**: `RealPath_ExactSpelling_FolderAndFileInAnotherCase_GiveTheStoredCase` (Windows, macOS),
`RealPath_ExactSpelling_MissingTailAndAmbiguousName_AreKeptAsWritten`,
`RealPath_ExactSpelling_BothCaseVariantsExist_KeepsTheNameAsWritten` (Linux)

In a case-insensitive folder a temporary `Folder/File.txt` asked as `FOLDER/file.TXT` is given as `Folder/File.txt`. A
path with a missing component (`Folder/missing.txt`) is returned as written, on every system. In a case-sensitive
folder holding `a.txt` and `A.TXT`, the name `a.txt` is kept (the exact entry wins) and `A.txt`, which matches both
ignoring case and neither exactly, is kept as written (it can then only fail to match).
