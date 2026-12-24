### FileReferenceResolver Unit Verification Design

This document describes the unit-level verification strategy for the `FileReferenceResolver` unit: the public
`FileReferenceResolver` and its `FileReferenceOptions`, `FileReference`, `FileReferenceException`, and
`FileReferenceFailureKind` types, in the `DemaConsulting.CanvasNet.Files` namespace.

#### Verification Approach

The unit is verified by calling `FileReferenceResolver.Resolve` (and the internal `ResolveTopLevel`) directly and
asserting on the returned `FileReference` (key, real path, directory, bytes), on the requests that reached the policy
and the callback, on the paths that were opened, and on the `FileReferenceException`s thrown (kind, reference, reason,
hint, policy name, paths, inner exception, message). Real temporary files and folders (`SandboxTempDirectory`) are used
for the file system, the in-memory `SandboxVirtualFiles` for callback mode, `RecordingPolicy` and
`FileAccessPolicy.FromDelegate` for policies whose answers the test controls, and the built-in policies where their
real behavior matters.

The internal `FileOpenHooks` seams, supplied through an internal constructor that the test project reaches through the
core assembly's `InternalsVisibleTo` grant, make the open deterministic without any privilege, lock or timing:
`BeforeOpen` records the paths that are opened and changes the directory tree just before the open, `AfterOpen` changes
it between the open and the check, `RealPathOf` replaces the real path reported for the open file (an outside path or
none), and `DirectoryLocationOf` replaces the real location captured for a trusted folder (none, or a volume GUID
path). The open itself is real: it goes through `DemaConsulting.FileScope`, so the refusals of the confined open (a link
swapped in below an allowed folder, a hard-linked file) are produced by the package, not injected.

The race-free check is proven without timing in `FileReferenceResolverRaceTests`: inside `BeforeOpen` a folder below the
roots is replaced by a junction or symbolic link to an outside folder, and the open refuses the link (the `AfterOpen`
seam that would have swapped the tree after the open is shown never to run); the root itself is renamed and replaced by
such a link (a root is trusted, so the open reaches the outside file), and the policy denies the opened file against the
real location captured earlier; inside `AfterOpen` the opened file is moved away and its folder replaced by a link to an
outside folder, or a link to an outside folder is replaced by a real inside folder, and the decision still follows the
file that was opened. The after-open move scenario skips on Windows, because FileScope opens a file without delete
sharing, so an open file cannot be moved there. Real links are created in `FileReferenceResolverLinkTests` with a
directory symbolic link or, on Windows without the privilege, an NTFS junction (`mklink /J`), so these scenarios run on
every system; only the file-link scenario skips on Windows when the host cannot create one, and its decision is also
covered on every system by the injected real-path scenarios. A hard link is created with the scratch-folder helper of
FileScope and the scenario skips where the host cannot create one.

Limits are verified at their exact boundary, the endless stream with a stream that never ends, and cancellation with a
token that is already canceled. The named-pipe scenario resolves on the test thread with no time limit and no duration
is asserted: an open that blocked would never return, which the time limit of the CI job reports.

Unit tests reside in `FileReferenceResolverTests.cs`, `FileReferenceResolverLinkTests.cs`,
`FileReferenceResolverRaceTests.cs`, and `FileReferenceExceptionTests.cs` in the `Files` folder of the
`DemaConsulting.CanvasNet.Tests` project, with helpers in `FileTestSupport.cs` and `SandboxTestSupport.cs`.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline on Windows, Linux, and macOS
- **Mocking**: None; the in-memory file set, the temporary directories, the recording policy, and the open hooks are
  real implementations of the unit's seams, and the open goes through the real `DemaConsulting.FileScope`
- **Files**: per-test temporary directories, deleted by the test (the scratch folder of FileScope for hard links)
- **Operating-system scenarios**: `/dev/null` and named pipes created with `mkfifo` (Linux and macOS), the volume GUID
  base directory (Windows), a case-insensitive temporary folder (Windows and macOS) and the move of an open file (Linux
  and macOS; Windows has no delete sharing); each skips on the other systems and is linked with a source filter where
  its requirement needs the evidence of one system

#### Acceptance Criteria

A unit-level test run passes when every scenario below passes without error or exception beyond those explicitly
asserted. A byte read before the policy allowed it, a denial that does not stop the search, a refusal reported as
missing, a host directory in an exception message, a wrong kind, or a blocked open constitutes a failure.

#### Unit-Level Test Scenarios

##### CanvasNet-Files-FileReferenceResolver-Candidates: Search Order, Dot-Dot, and Absolute References

**Tests**: `FileReferenceResolver_Resolve_RelativePathUsesReferrerThenBaseThenSearchPaths`,
`FileReferenceResolver_Resolve_DotDotLeavingTheBase_IsReadUnderAllowAll`,
`FileReferenceResolver_Resolve_AbsolutePath_IsASingleCandidateAndIsRead`,
`FileReferenceResolver_Resolve_BackslashesAndDotSegments_NameOneFile`,
`FileReferenceResolver_Resolve_DrivePath_IsAbsoluteOnWindowsAndInvalidElsewhere`

The base directory wins over the search paths, a later search path is used when earlier ones miss, a referring file's
directory comes first, and the result carries the key and directory; `..` leaving the base directory is read; an
absolute reference is read and, when missing, opened once and not looked up on the search paths; backslashes and dot
segments give the same instance; a drive path is absolute on Windows and invalid on Linux and macOS.

##### CanvasNet-Files-FileReferenceResolver-PathText: Text That Is Never Allowed

**Tests**: `FileReferenceResolver_Resolve_HostilePathText_IsRejectedWithoutAnyAccess`,
`FileReferenceResolver_Resolve_NullPath_ThrowsArgumentNullException`,
`FileReferenceResolver_Resolve_LegacyDeviceName_IsInvalidPathAndNoDeviceIsOpened` (Windows),
`FileReferenceResolver_Resolve_LegacyDeviceNameWithExtendedLengthBaseDirectory_IsInvalidPathAndNoDeviceIsOpened`
(Windows), `FileReferenceResolver_Resolve_DeviceNamespaceBaseDirectory_IsInvalidPathAndNothingIsOpened` (Windows),
`FileReferenceResolver_Resolve_VolumeGuidBaseDirectory_IsInvalidPathWhileTheDriveFormIsRead` (Windows),
`RealPath_IsWindowsDeviceName_RecognizesEveryReservedSpelling`,
`RealPath_IsOrdinaryExtendedPath_AcceptsOnlyDriveAndVolumeRoots`

A theory over empty and white-space text, NUL, a line feed, DEL, a C1 control, an alternate data stream, a
drive-relative path, UNC paths in both slash styles, and `\\?\` and `\\.\` device paths asserts the matching kind in
file-system and callback mode, a printable reference, a message that says the path is not allowed, and that nothing was
opened or requested. A null reference is an `ArgumentNullException`. On Windows a theory over reserved device names in a
component - `NUL`, `x/NUL`, a trailing space, `nul.txt`, `Nul .txt`, `AUX.tar.gz`, `PRN.`, `CON`, `COM1`, `lpt9`,
`COM¹`, `LPT³.txt`, `CONIN$`, `conout$`, and `NUL` as a folder (`NUL/a.txt`) - asserts `InvalidPath` with the reason
"the path names a device" and, through the `BeforeOpen` seam, that nothing at all was opened, whether or not the running
Windows version rewrites the path to `\\.\`. A theory over single components (on every system, the check is pure text)
asserts the reserved spellings - every letter case, an extension, trailing spaces or dots, a stream suffix, `COM0` to
`COM9`, the superscript digits, the console names - and that similar names (`NULL`, `CONSOLE`, `COM10`, `a.NUL`, a
leading space) are not reserved. With an extended-length base directory (`\\?\` in front of the temporary directory), a
theory over the absolute references `C:/x/NUL` and `C:/x/nul` (trailing space), which the system maps to `\\.\NUL`,
asserts `InvalidPath` with the reason "the path names a device", that a file under the base directory is still read, and
that a reserved name under the extended-length base directory (`NUL.txt`) is an ordinary (missing) file, because `\\?\`
paths map no device names; only `\\?\` paths are opened. With a base directory in any other device namespace
(`\\?\GLOBALROOT\Device\HarddiskVolume1\docs`, `\\?\UNC\server\share\docs`, `\\?\pipe\docs`, `\\.\C:\docs`), a relative
reference and one climbing with `..` are `InvalidPath` ("the path names a device") and nothing is opened. With a base
directory spelled with the volume GUID of the temporary folder's drive (from `mountvol`), a reference is `InvalidPath`,
because FileScope refuses every device-namespace spelling except the extended-length drive form, while the same
folder given as `\\?\` followed by its drive path is read. A theory over
spellings (pure text, every system) asserts that only `\\?\` followed by a drive or a 36-character volume GUID is an
ordinary extended-length path, and that `\\?\`, `\\.\`, `\??\` and `//?/` paths are in a device namespace while drive,
UNC and Unix paths are not.

##### CanvasNet-Files-FileReferenceResolver-MissingFiles: Not Found Is Not a Failure

**Tests**: `FileReferenceResolver_Resolve_MissingFileAndDanglingLink_ReturnNull`,
`FileReferenceResolver_Resolve_MissingInTheFirstCandidate_TriesTheNextCandidate`,
`FileReferenceResolver_Resolve_NoSource_ReturnsNullAndHasSourceIsFalse`

A missing file and a dangling directory link are `null`, and with a search path that has the file the search falls
through to it; a file that is missing in the first candidate (the base directory) is a miss, so the next candidate
(a search path) is tried and read; a resolver without a source finds nothing.

##### CanvasNet-Files-FileReferenceResolver-PolicyEvaluation: What the Policy Is Asked and How Its Answer Is Used

**Tests**: `FileReferenceResolver_Resolve_PolicyDenial_IsAccessDeniedWithFactsAndNothingRead`,
`FileReferenceResolver_Resolve_PolicyDenial_StopsTheSearch`,
`FileReferenceResolver_Resolve_ThrowingOrNullPolicy_IsAccessDeniedAndCancellationPassesThrough`,
`FileReferenceResolver_Resolve_CachedFile_IsReCheckedOnEveryResolveButReadOnce`,
`FileReferenceResolver_Resolve_UnderRootsPreCheck_DeniesBeforeTheOpen`,
`FileReferenceResolver_Resolve_RealPathOnAVolumeWithoutADriveLetter_IsJudgedByNoSymlinks` (Windows)

The request carries the reference, the configured referrer (top level) or the referring file's key, the base directory
(the chain origin, also for the nested reference), the requested path, and the real path (the real location of the
folder plus the file name); a denial carries the reason, hint, policy name and both paths, and its message names the
policy but neither the temporary directory nor the reason; a denial ends the search; a throwing or `null`-returning
policy denies and a cancellation passes through; a cached file is opened once while the policy is asked on every resolve
and a later denial wins; a roots policy refuses a path written outside its roots before the open, which does not count
against the file limit. On Windows, with the starting folder and the real path of the file reported in the volume GUID
form of a volume without a drive letter (injected through the `DirectoryLocationOf` and `RealPathOf` seams), the
no-symlinks policy reads the file whose real path is that folder followed by the path as written, and denies the one
whose real path lies in another folder of the volume, with that real path.

##### CanvasNet-Files-FileReferenceResolver-ChainOrigin: The Policy's Base Directory Is the Chain Origin

**Tests**: `FileReferenceResolver_Resolve_ReferrerFolderSwappedForLinkAfterItWasRead_IsAccessDeniedUnderNoSymlinks`
(Windows, Linux and macOS), `FileReferenceResolver_Resolve_NestedReference_RequestBaseDirectoryIsTheChainOrigin`,
`FileReferenceResolver_Resolve_RelativeToFromAnotherResolver_ThrowsArgumentException`

A document is read from `base/sub` under `NoSymlinks`; just before the referenced open (a `BeforeOpen` seam that fires
only for the referenced file), `base/sub` is replaced by a directory link to an outside folder holding the referenced
name: the nested reference is `AccessDenied` by `no-symlinks` and nothing is returned (had the anchor been taken from
the referrer's folder, which is the defect this test guards against, the reference would have been allowed). With a
base directory and a search
path, a file found under the search path and a reference relative to it both give the policy the search path as the
base directory, and the second request names the first file as the referrer. A file returned by one resolver is an
`ArgumentException` (parameter `relativeTo`) as the starting point of another resolver over the same tree, even one
that has read the same file, while that resolver's own file is accepted.

##### CanvasNet-Files-FileReferenceResolver-TopLevelFile: The Host's Top-Level File Is Not Judged

**Tests**: `FileReferenceResolver_ResolveTopLevel_DenyingPolicy_ReadsTheFileAndChecksItsReferences`,
`FileReferenceResolver_ResolveTopLevel_Directory_IsNotARegularFile`,
`FileReferenceResolver_ResolveTopLevel_TakesAFileSlot`,
`FileReferenceResolver_ResolveTopLevel_PathRefusedAsAReference_IsOpenedAsGiven` (Windows)

The internal `ResolveTopLevel` (reached through `InternalsVisibleTo`) reads a top-level file outside the base directory
under a policy that denies everything, returns the same instance for its absolute path, and returns `null` for a
missing file; a reference inside it and a reference back to it are `AccessDenied`, and the policy is asked only for
those two, with the top-level file's folder as the base directory. A directory is `NotARegularFile`. The top-level file
takes a slot of the file limit: with `MaxFiles = 2` it and one reference are read and a second reference is
`TooManyFiles` without being opened; callback mode has no top-level file (`InvalidOperationException`). On Windows an
extended-length spelling (`\\?\` in front of the full path of a file) written as a reference is `InvalidPath` with
nothing opened, while the same spelling named as the top-level file is opened as given and read: the device and
network refusals apply to referenced files only.

##### CanvasNet-Files-FileReferenceResolver-NetworkTarget: A Link to a Share Is Refused

**Tests**: `FileReferenceResolver_Resolve_LocalPathWhoseRealPathIsANetworkShare_IsNetworkPathUnderEveryPolicy`
(Windows)

A real local file whose real path is reported (through the `RealPathOf` seam) as `\\server\share\a.txt` is
`NetworkPath` under `AllowAll`, `NoSymlinks` and `UnderRoots`, with that real path, the reason "it leads to a network
location", and no temporary directory in the message; a second resolve fails the same way without opening the file
again. A real link to a share and a mapped network drive cannot be created on CI, so the exemption of a written path
that is itself a network location is covered by `RealPath-NetworkLocation` and by review.

##### CanvasNet-Files-FileReferenceResolver-FileUri: Classifying File URIs

**Tests**: `FileReferenceResolver_ParseFileUri_ClassifiesFileUris`,
`FileReferenceResolver_ParseFileUri_ShortAndLongFormGiveTheSamePath`

`a.png` and `http://h/a.png` are not `file:` URIs; `file:///tmp/a.png`, `file:/tmp/a.png`, `FILE:/tmp/a.png` and
`file:/C:/a.png` are local with a local path; `file://localhost/a.png`, `file://server/share/a.png` and
`file:////server/share/a.png` have a host and no local path; `file://[/a.png` and `file:` are malformed with no local
path. The short form `file:/tmp/a%20b.png` and the long form `file:///tmp/a%20b.png` give the same, percent-decoded
local path on every platform.

##### CanvasNet-Files-FileReferenceResolver-RaceFree: The Decision Follows the Open File

**Tests**: `FileReferenceResolver_Resolve_FileMovedAndFolderSwappedForOutsideLinkAfterOpen_IsAllowedWithOriginalBytes`
(Linux, macOS),
`FileReferenceResolver_Resolve_OutsideLinkReplacedByInsideFolderAfterOpen_IsDeniedByAFunctionPolicy`,
`FileReferenceResolver_Resolve_InjectedOutsideRealPath_IsAccessDenied`,
`FileReferenceResolver_Resolve_InjectedRealPath_IsTheOneInTheRequestAndTheResult`,
`FileReferenceResolver_Resolve_RootReplacedByOutsideLinkBeforeTheOpen_IsAccessDenied` (Windows, Linux, macOS),
`FileReferenceResolver_Resolve_AnchorLocationNotCaptured_IsAccessDeniedUnderNoSymlinks`,
`FileReferenceResolver_Resolve_CaseVariantLinkCreatedBeforeTheOpen_IsDeniedUnderNoSymlinks` (Linux)

After the open, the inside file is moved and its folder replaced by a link to the outside: the file is allowed, its
original bytes are returned, its real path is the one it was opened through (the path is read when the file is opened),
and by name the path now reads the outside file. The scenario skips on Windows, where an open file cannot be moved.
Under a policy made from a function, which cannot confine the open, an outside link is replaced by a benign inside
folder after the open: the file is denied on the real path of the opened file, which is the outside file, though the
name now reaches the benign one. On a plain tree, an injected outside real path is denied by both built-in policies, and
an injected real path is the one in the request and in the result. In the root rename-and-replace race, the root itself
is renamed away inside the `BeforeOpen` seam (after the pre-check) and replaced by a junction or symbolic link to an
outside folder; a root is trusted, so the open reaches the outside file, and under `UnderRoots` (whose root location was
captured when the policy was created) and under `NoSymlinks` (whose starting folder was captured before the open) the
file is denied with the outside real path. A starting folder whose location could not be captured (the
`DirectoryLocationOf` seam reports none) is denied under `NoSymlinks`. In a case-sensitive folder holding `target.txt`,
a symbolic link `Target.txt` to it created inside `BeforeOpen` (after the on-disk spelling of the written path was
captured) is denied under `NoSymlinks`: `Target.txt` named no entry when its spelling was captured, so it was kept as
written and the file the open reached through the link does not match it.

##### CanvasNet-Files-FileReferenceResolver-ConfinedOpen: The Open Is Confined by the Policy

**Tests**: `FileReferenceResolver_Resolve_OutsideLinkUnderUnderRoots_IsRefusedByTheOpenItself`,
`FileReferenceResolver_Resolve_OutsideLinkUnderNoSymlinks_IsRefusedByTheOpenItself`,
`FileReferenceResolver_Resolve_FolderSwappedForOutsideLinkBeforeTheOpen_IsRefused`,
`FileReferenceResolver_Resolve_HardLinkInsideTheRootToAnOutsideFile_IsRefusedUnderRoots`,
`FileReferenceResolver_Resolve_HardLinkedTopLevelFileReferencedAgain_IsRefusedUnderRoots`,
`FileReferenceResolver_Resolve_DirectoryLinkLeavingTheRoots_IsAccessDenied`,
`FileReferenceResolver_Resolve_DirectoryLinkUnderNoSymlinks_IsAccessDenied`,
`FileReferenceResolver_Resolve_DirectoryLinkStayingInsideTheRoots_IsAllowed`,
`FileReferenceResolver_Resolve_DirectoryLinkUnderAllowAll_IsFollowed`

A folder below the root that is a link to an outside folder when the open meets it is refused by the open itself: under
`UnderRoots` with `AccessDenied`, the reason "its real path is outside the allowed roots" and the policy name `roots`,
under `NoSymlinks` with a reason that names a symbolic link or junction and the policy name `no-symlinks`, and in both
cases the `AfterOpen` seam that follows the open never runs, so the open file was never delivered. In the swap theory
(both policies) a real folder `root/sub` is renamed away inside `BeforeOpen` and a link to an outside folder takes its
name, after the lexical pre-check passed: the file is `AccessDenied`, its real path (resolved by name for the
diagnostics only) is the outside file, and the message names no host directory. A hard link inside the root to a file
outside it is `AccessDenied` under `UnderRoots` with a reason that names a hard link, while the default policy reads the
same hard link. A directory link that stays inside the roots is allowed and one that leaves them is denied; under
`NoSymlinks` a directory link is denied, and under `AllowAll` it is followed.

##### CanvasNet-Files-FileReferenceResolver-NetworkShares: A Named Share Is Read With Reduced Guarantees

**Tests**: `FileReferenceResolver_Resolve_NetworkRootUnderRoots_IsReadWithReducedGuarantees`,
`FileReferenceResolver_Resolve_NetworkRootUnderRootsAndNoSymlinks_IsReadWithReducedGuarantees`,
`FileReferenceResolver_Resolve_LocalRootUnderRoots_StaysStrict`,
`FileReferenceResolver_Resolve_AllowAll_NeverCreatesAConfinedScope`

CI has no network share, so the internal scope factory of the open refuses the strict scope with the fault FileScope
reports for a share (`NetworkRefused`) and the reported guarantees are set by a seam; the scope with the guarantees
accepted is the real one (the mechanics are in the design). Under `UnderRoots`, alone or combined with `NoSymlinks`, the
file inside the share root is read and reports reduced guarantees. A local root is created once, strict, and reports no
reduced guarantees, and `AllowAll` never creates a confined scope.

##### CanvasNet-Files-FileReferenceResolver-NetworkSharesContainment: The Roots Still Confine a Share

**Tests**: `FileReferenceResolver_Resolve_NetworkRootUnderRoots_StillDeniesAFileOutsideTheRoots`

With the simulated share, a file outside the allowed roots is `AccessDenied` by `roots` before any scope is created.

##### CanvasNet-Files-FileReferenceResolver-NetworkSharesNoSymlinks: No-Symlinks Alone Refuses a Share

**Tests**: `FileReferenceResolver_Resolve_NetworkFolderUnderNoSymlinks_IsDeniedWithAHint`

Under `NoSymlinks` alone the strict scope is never replaced: the file is `AccessDenied` with a reason about the folder
the reference starts from, a hint that names `--allow-root` and `--file-access any`, and no host directory.

##### CanvasNet-Files-FileReferenceResolver-ExactCase: The Real Path in Its On-Disk Letter Case

**Tests**: `FileReferenceResolver_Resolve_RootWrittenInAnotherLetterCase_ReadsTheFile` (Windows, macOS),
`FileReferenceResolver_Resolve_CaseVariantSpelling_IsNotAnsweredFromTheCache`

In a folder that ignores letter case, a root and a base directory given in upper case under `UnderRoots` read a file
inside, whose real path is in the stored letter case. A spelling that differs from a resolved one only in letter case
is opened on its own (see *Cache*): a case-sensitive folder gives the other file's bytes, a case-insensitive one the
same file. The case-insensitive scenarios probe the temporary folder and skip where it compares letter case.

##### CanvasNet-Files-FileReferenceResolver-RealPathUnavailable: Fail Closed Without a Real Path

**Tests**: `FileReferenceResolver_Resolve_RestrictivePolicyWithoutRealPath_IsRealPathUnavailable`

With no real path reported (the `RealPathOf` seam answers none), `NoSymlinks` refuses the file as `RealPathUnavailable`
naming the policy, while the default policy reads it and the result has no real path.

##### CanvasNet-Files-FileReferenceResolver-RegularFile: Only Regular Files Are Read

**Tests**: `FileReferenceResolver_Resolve_DirectoryAtFilePath_IsNotARegularFile`,
`FileReferenceResolver_Resolve_DevNull_IsNotARegularFile` (Linux, macOS),
`FileReferenceResolver_Resolve_Fifo_IsNotARegularFileWithoutBlocking` (Linux, macOS)

A directory, `/dev/null`, and a named pipe without a writer are `NotARegularFile`; the pipe's resolve returns instead of
blocking. The message of the directory failure names no host directory.

##### CanvasNet-Files-FileReferenceResolver-Reading: Open Failures and Shared Access

**Tests**: `FileReferenceResolver_Resolve_OpenFailure_IsCannotReadAndStopsTheSearch`,
`FileReferenceResolver_Resolve_FileHeldOpenByWriter_IsStillRead`

An access or I/O failure of the open of an existing file is `CannotRead` with the cause and only the first candidate
opened: a sharing violation (the file held open by another stream with no sharing) on Windows, a file without read
permission on Linux and macOS (the scenario skips where permissions are not enforced). A file held open by a writer
with read and write sharing is read.

##### CanvasNet-Files-FileReferenceResolver-Limits: Bytes and Files

**Tests**: `FileReferenceResolver_Resolve_MaxFileBytesAtLimitAndOneOver`,
`FileReferenceResolver_Resolve_EndlessCallbackStream_StopsAtTheBound`,
`FileReferenceResolver_Resolve_MaxFiles_CountsOpenedFilesAndRefusesBeforeOpen`

Ten bytes are accepted and eleven are `TooLarge` for real and callback files; an endless stream stops within one chunk
past 20,000 bytes; with a limit of three, a denied, an oversized and a non-regular file count, a miss does not, the
fourth file is `TooManyFiles` and never opened, and the denied file asked again is denied again rather than refused by
the limit.

##### CanvasNet-Files-FileReferenceResolver-Cache: One Open per Path

**Tests**: `FileReferenceResolver_Resolve_SameFileTwice_IsOpenedOnceAndReturnsTheSameInstance`,
`FileReferenceResolver_KeyComparer_IsOrdinalInBothModes`,
`FileReferenceResolver_Resolve_CaseVariantSpelling_IsNotAnsweredFromTheCache`

A file and a miss are opened once, the same instance is returned, and a change to the file after its first read is
not seen; the key comparer is `StringComparer.Ordinal` in both modes, so `A.txt` and `a.txt` are two keys on every
system. After `a.txt` was resolved, `A.txt` is opened on its own and gives its own bytes, never the cached bytes of
`a.txt`: in a case-sensitive folder it is another file holding other bytes, in a case-insensitive folder it is the same
file read again under its own key; both keys are opened.

##### CanvasNet-Files-FileReferenceResolver-Callback: Callback Mode

**Tests**: `FileReferenceResolver_Resolve_CallbackMode_UsesLogicalPathsAndNeverConsultsThePolicy`,
`FileReferenceResolver_Resolve_CallbackMode_DotDotAboveRootAndAbsolutePath_AreInvalidPath`,
`FileReferenceResolver_Resolve_CallbackFailure_IsCannotReadAndCancellationPassesThrough`,
`FileReferenceResolver_Resolve_RelativeToFromTheOtherMode_ThrowsArgumentException`

The callback receives only normalized logical paths in order (referrer directory, then the valid search-path prefix),
a same-named file on disk is never read, a denying policy is never asked, and results have no real path; `..` above
the logical root and absolute references are `InvalidPath` without a request; callback failures (including a forged
`FileReferenceException`) are `CannotRead` with the cause and a cancellation passes through; a file of the other mode is
rejected as a starting point.

##### CanvasNet-Files-FileReferenceResolver-Cancellation: Cancellation

**Tests**: `FileReferenceResolver_Resolve_CanceledToken_StopsBeforeAnyAccess`

A canceled token throws `OperationCanceledException` before any request or open.

##### CanvasNet-Files-FileReferenceResolver-Failures: Exception Contract and Argument Validation

**Tests**: `FileReferenceException_Constructor_EveryKind_KeepsFactsAndHidesHostPath`,
`FileReferenceException_Constructor_NullReference_ThrowsArgumentNullException`,
`FileReferenceException_Constructor_ControlCharacters_AreReplacedInReferenceAndMessage`,
`FileReferenceResolver_Resolve_AbsoluteReferenceDenied_MessageEchoesItButNotTheRealPathOrBase`,
`FileReferenceResolver_Resolve_InvalidBaseDirectory_IsInvalidBaseDirectory`,
`FileReferenceResolver_Constructor_InvalidArguments_Throw`

For every kind the exception keeps its facts, its message is a sentence without the host folder, and only a path-text
failure states its rule; a null reference is rejected; a reference with control characters passed straight to the
constructor is stored and shown with each replaced by `?`; the message of a denied absolute reference contains the
reference exactly as written but neither the real path of the opened file (reported elsewhere through the `RealPathOf`
seam) nor the base directory, which stay in the properties; an invalid base directory or search path is
`InvalidBaseDirectory` naming the configured text (control characters replaced); null options, a null search-path list,
a null policy, a non-positive
byte limit, and a negative file limit are rejected at construction.

##### CanvasNet-Files-FileReferenceResolver-Resources: Resolver Mode

**Tests**: `FileReferenceResolver_Resolve_ResourcesMode_FoundAndMissing`,
`FileReferenceResolver_Resolve_ResourcesMode_NestedReferenceIsRelativeToTheFoundFile`,
`FileReferenceResolver_Resolve_ResourcesMode_SearchFolderAndCache`,
`FileReferenceResolver_Resolve_ResourcesMode_ThrowingResolverIsCannotRead`,
`FileReferenceResolver_Resolve_ResourcesMode_MaxFileBytesWithKnownAndUnknownLength`,
`FileReferenceResolver_Resolve_ResourcesMode_MaxFilesRefusesBeforeTheOpen`,
`FileReferenceResolver_Resolve_ResourcesMode_TwoNamesOfOneIdentityAreOneFile`,
`FileReferenceResolver_Resolve_ResourcesMode_TwoDifferentFilesAreNeverConflated`,
`FileReferenceResolver_Resolve_ResourcesMode_AliasedFileIsAValidReferrerAtItsFirstLocation`,
`FileReferenceResolver_Resolve_ResourcesMode_RootedReferenceAtTheLimitIsJudgedByIdentity`,
`FileReferenceResolver_Resolve_ResourcesMode_DisposesEveryOpenedResource`,
`FileReferenceResolver_Constructor_ResourcesWithAnotherMode_Throws`,
`FileReferenceResolver_Resolve_ResourcesMode_RelativeToFromAnotherModeThrows`

The scenarios run over FileScope's `MemoryResources` (with `WithSearchFolders` and `Recording`) and over a resolver
whose function the test controls (tracked and endless streams, a throwing resolver, and resources that map two names to
one identity). A found file carries its location, key, identity and folder, a miss is `null`, a nested reference is
resolved relative to the file that was found, a search folder is consulted and the same file is one cached instance, a
length above the limit is refused without reading and an endless stream stops at the limit, the file limit refuses a
location that was never opened before the resolver is asked (the recorded accesses do not grow) and a miss does not
count. One file with two names is one instance with the location of the first name, read once (the stream of the alias
is disposed unread) and counted once, so that the second file still fits under a limit of two, an alias that was seen
before is still served at the limit and a new location is refused before the open (which fails closed); a reference that
is relative to the alias starts from the first location; two files with the same bytes in different places are two
instances with two identities and two slots of the limit; and a rooted reference, which has no lexical location, is
judged after the open by identity (an alias of a counted file is served, a new file is refused with its stream disposed
unread). Every opened stream is disposed (also when the limit refuses it after the open), a throwing resolver is
`CannotRead` with the cause and a canceled token throws `OperationCanceledException`, each other mode combined with
`Resources` is an `ArgumentException`, and a file of another mode is rejected as a starting point.

##### CanvasNet-Files-FileReferenceResolver-ResourceRefusals: Resolver Refusals

**Tests**: `FileReferenceResolver_Resolve_ResourcesMode_RefusalIsMapped`,
`FileReferenceResolver_Resolve_ResourcesMode_TextRulesApplyBeforeTheResolver`,
`FileReferenceResolver_Resolve_ResourcesMode_ConfinedScopeKeepsOutsideFilesUnread`,
`FileReferenceResolver_Resolve_ResourcesMode_LinkOutOfTheRootsIsRefused`

A remote URL, a UNC path, a device path, an alternate stream and a `..` above the root each map to the expected kind
with the FileScope fault and CanvasNet's wording, and no access is recorded as allowed; an empty reference and one with
a NUL or a C1 control character fail with their kind and no fault before the resolver is asked. Over a real temporary
tree and a `Scope.Contained` in both link modes, a file inside the root is read, a `..` and a rooted reference to a
sentinel file outside the root are `AccessDenied` with a fault and the sentinel is never opened, a directory link out of
the root is refused in both modes, and a link that stays inside is read in `Within` and refused in `Block`.
