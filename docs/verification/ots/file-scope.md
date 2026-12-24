## DemaConsulting.FileScope Verification

This document provides the verification evidence for the `DemaConsulting.FileScope` OTS software item. Requirements
for this OTS item are defined in the DemaConsulting.FileScope OTS Software Requirements document.

### Required Functionality

`DemaConsulting.FileScope` is a shipped runtime dependency of the core library. The `Files` subsystem needs it to open a
referenced file through a trusted scope (follow links, no roots) or a contained scope (roots with the within or block
link mode), with the walk of the path made from a held root handle without following a link, the refusal of a
hard-linked file and of a file system it cannot confine, and the real path of the open file in its on-disk letter case.
The `Viewer` needs its same-file decision by file identity, and the `Viewer` and `Tool` need its atomic writes.

### Verification Approach

FileScope has no CLI or self-validation mode and no seam to mock in isolation, so it is verified indirectly, through its
observable effect in the units that use it: the tests below open real files in real temporary trees (with real
directory links: a junction on Windows, a symbolic link elsewhere, and hard links created by FileScope's own
`ScratchDirectory`) and assert the outcome. A passing run of each named scenario on each operating system of the CI
matrix is direct evidence that FileScope gives CanvasNet the guarantee the design relies on. The scenarios that need a
privilege or a capability of one system are skipped, with the reason, on the others.

### Test Scenarios

#### RealPath_Open_PlainFile_ReportsItsFinalPathAndAnOpenStream

**Scenario**: a trusted scope opens a plain file.

**Expected**: the file is opened, its final path is its full path in the letter case stored on disk, and its stream
reads the content.

**Requirement coverage**: `CanvasNet-OTS-FileScope-RealPath`.

#### RealPath_Open_FileThroughADirectoryLink_ReportsTheTarget

**Scenario**: a trusted scope opens a file through a directory link.

**Expected**: the file is opened and its final path is the real path of the target.

**Requirement coverage**: `CanvasNet-OTS-FileScope-RealPath`.

#### RealPath_Open_WithinMode_FollowsLinksThatStayInsideAndRefusesTheRest

**Scenario**: a contained scope in the within mode opens a file through a link inside the root, through a link that
leaves it, outside the roots, and with a dot-dot escape.

**Expected**: the first is opened; the other three are refused with the outside-roots reason, which names no host path.

**Requirement coverage**: `CanvasNet-OTS-FileScope-ConfinedOpen`.

#### RealPath_Open_BlockMode_RefusesEveryLinkBelowTheRootButTrustsTheRoot

**Scenario**: a contained scope in the block mode opens a plain file, a file through a link below the root, and a file
under a root that is itself a link.

**Expected**: the plain file and the file under the linked root are opened; the file through the link below the root is
refused with the link reason.

**Requirement coverage**: `CanvasNet-OTS-FileScope-ConfinedOpen`.

#### RealPath_Open_HardLinkedFile_IsRefusedWhenContainedAndReadWhenTrusted

**Scenario**: a file inside a root is a hard link to a file outside every root.

**Expected**: the contained open refuses it with the hard-link reason; the trusted open reads it.

**Requirement coverage**: `CanvasNet-OTS-FileScope-HardLinks`.

#### RealPath_Open_MissingRoot_IsRefusedAndNeverOpenedUnconfined

**Scenario**: a contained scope is asked for a root that does not exist.

**Expected**: the file is refused and never opened without the confinement (fail closed).

**Requirement coverage**: `CanvasNet-OTS-FileScope-ConfinedOpen`.

#### FileReferenceResolver_Resolve_FolderSwappedForOutsideLinkBeforeTheOpen_IsRefused

**Scenario**: a folder of the path is replaced by a link to an outside folder after the lexical pre-check and just
before the open, under the roots and the no-symlinks policies.

**Expected**: the scope meets the link while it walks the path from the root and the file is refused; the outside file
is never opened.

**Requirement coverage**: `CanvasNet-OTS-FileScope-ConfinedOpen`.

#### ImageWriter_CheckTarget_HardLinkToTheInput_IsSameFile

**Scenario**: an output is a hard link to the input, in another folder.

**Expected**: FileScope's same-file decision, made on the opened files, finds one file, so the output is refused;
another file in the same folder is not.

**Requirement coverage**: `CanvasNet-OTS-FileScope-SameFile`.

#### PictureCache_WriteTextAtomically_WriteFails_RaisesAnErrorAndLeavesNothingBehind

**Scenario**: a text file is written where a file stands in place of a folder of the path.

**Expected**: a located error is raised and no temporary file and no new file is left behind.

**Requirement coverage**: `CanvasNet-OTS-FileScope-AtomicWrite`.

#### Resolver of logical locations (FileReferenceResolver and the Viewer tests)

**Scenario**: references are opened through `MemoryResources` and through a `Scope.Contained` in both link modes, found,
missing, refused for each fault, nested, and outside the roots or behind a link.

**Expected**: a found file reports its location and identity, a miss is a null, every refusal is mapped to the kind and
wording of CanvasNet with the fault kept, a nested reference is relative to the file that holds it, the file outside the
roots is never opened, and a directory link under the root is followed with `Within` and refused with `Block`.

**Requirement coverage**: `CanvasNet-OTS-FileScope-ResourceResolver`.

### Requirements Coverage

- **`CanvasNet-OTS-FileScope-ConfinedOpen`**: RealPath_Open_WithinMode_FollowsLinksThatStayInsideAndRefusesTheRest,
  RealPath_Open_BlockMode_RefusesEveryLinkBelowTheRootButTrustsTheRoot,
  RealPath_Open_MissingRoot_IsRefusedAndNeverOpenedUnconfined,
  FileReferenceResolver_Resolve_FolderSwappedForOutsideLinkBeforeTheOpen_IsRefused
- **`CanvasNet-OTS-FileScope-HardLinks`**: RealPath_Open_HardLinkedFile_IsRefusedWhenContainedAndReadWhenTrusted
- **`CanvasNet-OTS-FileScope-RealPath`**: RealPath_Open_PlainFile_ReportsItsFinalPathAndAnOpenStream,
  RealPath_Open_FileThroughADirectoryLink_ReportsTheTarget
- **`CanvasNet-OTS-FileScope-SameFile`**: ImageWriter_CheckTarget_HardLinkToTheInput_IsSameFile
- **`CanvasNet-OTS-FileScope-AtomicWrite`**:
  PictureCache_WriteTextAtomically_WriteFails_RaisesAnErrorAndLeavesNothingBehind
- **`CanvasNet-OTS-FileScope-ResourceResolver`**: FileReferenceResolver_Resolve_ResourcesMode_FoundAndMissing,
  FileReferenceResolver_Resolve_ResourcesMode_NestedReferenceIsRelativeToTheFoundFile,
  FileReferenceResolver_Resolve_ResourcesMode_RefusalIsMapped,
  FileReferenceResolver_Resolve_ResourcesMode_ConfinedScopeKeepsOutsideFilesUnread,
  FileReferenceResolver_Resolve_ResourcesMode_LinkOutOfTheRootsIsRefused,
  CanvasNetViewer_RenderPicture_ConfinedScope_ReadsInsideAndRefusesOutside,
  CanvasNetViewer_RenderPicture_DirectoryLinks_FollowedWithinAndRefusedWhenBlocked
