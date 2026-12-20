### RealPath

![Files Structure](FilesView.svg)

The `RealPath` unit is the only place in CanvasNet that talks to `DemaConsulting.FileScope` (FileScope) about files, and
it keeps no operating-system call of its own: the P/Invoke code of earlier releases is gone. It comprises three
internal source files in the `DemaConsulting.CanvasNet.Files` namespace:

- `RealPath.cs` - `RealPath` (internal static partial class): the open of a referenced file through a FileScope scope
  (`Open`), the real location of a folder (`TryGetFolderLocation`), the on-disk spelling of a path (`ExactSpelling`) and
  the real path of a path by name for diagnostics (`TryGetRealPathForDiagnostics`); the internal `ContainmentPlan`
  (record), `OpenFailure` (enum) and `OpenAttempt` (record) types that carry the request and the outcome of an open
- `RealPath.Paths.cs` - the managed, pure-text part of `RealPath` that FileScope does not offer: the comparison of real
  paths and of paths as written, the deepest shared folder, the Windows device names and namespaces, and whether a
  path is a Windows network location
- `FileOpenHooks.cs` - `FileOpenHooks` (internal sealed class): the test seams around the open (`BeforeOpen`,
  `AfterOpen`, `RealPathOf`, `DirectoryLocationOf`, `CreateScope`, `ReducedGuaranteesOf`) and the ambient hooks a
  resolver created without hooks of its own uses (`Current`, set only by `Scoped` and `ScopedReducedGuarantees` in a
  test's asynchronous flow)

#### Purpose

A file-access decision is free of races only when it is made about the file that is read, so the real path must come
from the open handle rather than from the name, and a link that is swapped in between a check and the open must not
redirect the open. .NET 10 and 11 have no API for either (`FileSystemInfo.LinkTarget` and `ResolveLinkTarget` work by
name, and the path of a `SafeFileHandle` is internal), so this unit obtains them from FileScope: `Scope.OpenRead` opens
a regular file and reports its final path from the handle, and a contained scope (`Scope.Contained`) walks the path one
name at a time from a held root handle without following links and decides on the opened handle. The unit maps what
the scope reports to the outcomes of the `Files` subsystem (`OpenFailure`), so that the resolver and the policies never
see a FileScope type except `LinkMode`. It keeps the managed path rules that FileScope does not offer. Because real
paths are compared exactly (a folder may be case-sensitive on every platform), the final path FileScope reports for an
open file is trusted to be in the letter case stored on disk, and the unit gives written paths in that spelling
(`FsPath.GetOnDiskCase`) for comparison.

The unit's behavior is specified by the `CanvasNet-Files-RealPath-*` requirements (`FinalPath`, `Unavailable`,
`RegularFile`, `NonBlockingOpen`, `ContainedOpen`, `CanonicalDirectory`, `NetworkLocation`, `Comparison`, and
`ExactCase`) in `docs/reqstream/canvas-net/files/real-path.yaml`. The FileScope package itself is described in
*DemaConsulting.FileScope OTS Integration Design* (`ots/file-scope.md`).

#### Data Model

**`ContainmentPlan`** (internal sealed record): `Roots` (the folders as written, at least one; a root may itself be a
link, which is trusted) and `LinkMode` (FileScope's `LinkMode.Within`: follow a link that stays inside a root and refuse
one that leaves it; `LinkMode.Block`: refuse every link below a root). A `null` plan means a trusted open.

**`OpenFailure`** (internal enum): `None` (the file was opened), `Missing` (the file or a folder above it does not
exist, a dangling link included), `NotRegularFile` (a directory, a device, a named pipe), `Refused` (the scope
refused the file, see *Refusals*), `InvalidPath` (the scope refuses the path form itself, a `PathException`) and
`Unreadable` (the operating system refused or failed the open of an existing file).

**`OpenAttempt`** (internal sealed record): `File` (the FileScope `ScopedFile` when the file was opened, with `Stream`,
`FinalPath` and `Length`; the caller disposes it), `Failure`, `Reason` and `Hint` (for `Refused`: a sentence fragment
without a trailing period that names no host path, and the one fix suggested or `null`), and `Cause` (the underlying
exception). `OpenAttempt.Opened` and `OpenAttempt.Failed` create the two forms.

**`PathComparison`**: `OrdinalIgnoreCase` on Windows and macOS, `Ordinal` elsewhere; used only for paths as written
(the lexical pre-check of a policy, Windows drive roots), never for a decision about a real path and never for cache
keys (the resolver caches use ordinal keys). Real paths are always compared with `StringComparison.Ordinal` (on macOS
after both sides are brought into Unicode composed form), because Windows per-directory case sensitivity and
case-sensitive APFS make two names that differ only in letter case two different folders. The unit is stateless:
`ScopeBase` (the root of the system drive on Windows, `/` elsewhere) is the one constant, the base folder of every
scope; every path given to a scope is a full path, so the base never resolves one, and it only has to be fully
qualified and an ordinary path whatever device-namespace form a file's path has. The process working directory is never
read.

#### Key Methods

- `Open(fullPath, plan)` - opens a regular file for reading and reports the outcome. A scope is created for the call
  (`Scope.Trusted(ScopeBase)` when `plan` is `null`, else `Scope.Contained(ScopeBase, plan.Roots, plan.LinkMode)`) and
  disposed before it returns, so no root handle outlives the call (a root folder can be deleted as soon as the file is
  closed). The path is a full path as written (`.` and `..` collapsed). `scope.OpenRead(fullPath)` opens it without
  blocking on a named pipe, reports its final path from the handle, and, in a contained scope, walks the path from the
  held root handle and decides on the opened handle, so a link swapped in below a root after the caller's checks is
  refused at the open and the file behind it is never opened. The stream of the returned file reads the entry that was
  opened and checked. When a contained scope refuses the path, the entry is asked about by name through a trusted scope
  (`TryGetInfo`, which reads nothing) before the refusal is reported: an entry that cannot be reached (a dangling link)
  is `Missing` and one that is not a file (a directory, a device) is `NotRegularFile`, under every policy; an existing
  regular file stays `Refused`. A scope that cannot be created (a root that does not exist, or one on a file system
  FileScope does not know to be local, which on macOS is everything but APFS, such as `/dev`) is classified the same way
  before the file is refused.
- `TryGetFolderLocation(fullPath)` - the real location of an existing folder in the letter case stored on disk (a linked
  folder reports its target): `Scope.TryGetRealPath` on a trusted scope, accepted only when the result is a directory.
  A missing folder, a file, a path the scope refuses, and a folder the process may search but not read (execute-only on
  Linux and macOS, which FileScope must read to resolve) have no location (`null`); the policies treat a folder without
  a location as unknown and fail closed.
- `ExactSpelling(fullPath)` - the path in the on-disk spelling (`FsPath.GetOnDiskCase`): every existing component in the
  letter case stored on disk. A path with a component that does not exist, that matches several entries ignoring case
  (and none spelled exactly), or whose folder cannot be listed is returned as written, so it can then only fail to
  match; an exception of FileScope is never propagated. It resolves by name, so it is called before a file is opened and
  only rewrites the text a real path is compared with. The short (8.3) names that exist are expanded first
  (`FileAccessPolicy.LongSpelling` / `RealPath.ExpandShortNames`, through `Path.GetFullPath`, which the framework does
  for a Windows path that contains a tilde); FileScope itself refuses a
  short name in a contained scope.
- `TryGetRealPathForDiagnostics(fullPath)` - the real path of a file or folder by name (`Scope.TryGetRealPath`), for the
  diagnostics of a refusal only; a decision is never made from it, because the name may name something else by the time
  it is used. `null` when it cannot be resolved.
- `IsUnder(path, root)` and `PathsEqual` - the deciding comparisons of real paths, under `Ordinal` on every platform
  (macOS: both sides in composed form): `PathsEqual` compares after `Path.TrimEndingDirectorySeparator`; `IsUnder` is
  true when the paths are equal after `Path.TrimEndingDirectorySeparator`, or when the path starts with the boundary,
  which is the root itself when it ends in a separator (`C:\`, `/`) and the root followed by
  `Path.DirectorySeparatorChar` otherwise. `Path.GetRelativePath` is never used for the decision, because it applies
  the platform's case rule. FileScope's own `FsPath.IsUnder` follows the platform rule, so it cannot replace these.
- `IsUnderAsWritten(path, root)` - the same boundary under `PathComparison`, for the written-path pre-check only.
- `CommonAncestor` - the deepest folder two full paths share: the roots are compared under `PathComparison` (a drive
  letter names the same drive in either case), the components under `Ordinal`, so two spellings that differ only in
  letter case share a shallower folder, which trusts less.
- `IsNetworkLocation` - Windows only (`false` elsewhere): a path that starts with `\\` and is not in a device
  namespace (`\\.\`, `\\?\`) is a UNC path, and so is `\\?\UNC\`; an ordinary extended-length drive path (`\\?\Z:\`) is
  classified by its drive; a path on a drive whose `DriveInfo.DriveType` is `Network` (a mapped network drive) is a
  network location too, so a host working on `Z:\` keeps working; a drive that cannot be asked is treated as local. A
  mapped drive cannot be created on CI, so that branch is covered by review only. FileScope reports a network share
  only as a refusal of a contained scope; it has no query of the file-system type of a path, which the trusted
  resolver needs to refuse a local path whose opened file lies on a share.
- `HasWindowsDeviceName` and `IsWindowsDeviceName` - pure text: a component is a reserved device name (`CON`, `PRN`,
  `AUX`, `NUL`, `COM0`-`COM9`, `LPT0`-`LPT9`, `COM` or `LPT` with a superscript 1, 2 or 3, `CONIN$`, `CONOUT$`) in any
  letter case, also with an extension, trailing spaces or dots, or a stream suffix. FileScope's `PortableName.IsValid`
  refuses the same reserved names but not `CONIN$`, `CONOUT$` or a stream suffix, so it cannot replace this rule.
- `IsWindowsDeviceNamespace` - pure text: the path starts with `\\.\`, `\\?\` or `\??\` (either slash).
- `IsOrdinaryExtendedPath` - pure text: `\\?\` followed by a drive (`\\?\C:` or `\\?\C:\...`) or a volume GUID
  (`\\?\Volume{GUID}` or `\\?\Volume{GUID}\...`, the GUID in the 36-character form); the one rule both resolvers use to
  exempt an extended-length directory, and that `UnderRoots` uses to reject any other device-namespace root.

**Refusals.** `Open` maps what the scope reports as follows; the reason phrases name no host path.

- `FileNotFoundException` and `DirectoryNotFoundException` are `Missing`.
- A `PathAccessException` with `PathFault.NotRegularFile` is `NotRegularFile`.
- `PathFault.OutsideRoots` is `Refused`: "its real path is outside the allowed roots".
- `PathFault.LinkRefused` is `Refused`: "its real path differs from the path as written, so the path passes through a
  symbolic link or junction".
- `PathFault.HardLinkRefused` is `Refused`: "the file has more than one hard link, so it may be another name for a file
  outside the allowed folders".
- `PathFault.NetworkRefused` and `PathFault.MountCrossing` are `Refused`: "the file is on a network share, on a file
  system that is not known to be local, or on another mounted file system than the folder it is in".
- Any other `PathAccessException` is `Refused`: "the file-access scope refused the file".
- A scope that cannot be created because of a `PathException` or `PathAccessException` (a root that does not exist, or
  one on a network share or a file system not known to be local) makes the file `Refused`: "the allowed folder cannot
  be confined: it does not exist or is not on a known local file system".
- A scope that cannot be created because of an `IOException` or `UnauthorizedAccessException` makes the file `Refused`:
  "the allowed folder cannot be opened to confine the file".
- Any other `PathException` is `InvalidPath`.
- An `IOException`, `UnauthorizedAccessException` or `NotSupportedException` is `Unreadable`.

A scope is created with `AcceptReducedGuarantees` only when the plan carries the consent of the host (`UnderRoots` names
its roots itself) and FileScope refused the strict scope with `PathFault.NetworkRefused`: `CreateScope` first creates
the strict scope and creates it again with the acceptance only then (the internal `FileOpenHooks.CreateScope` replaces
both in tests), so local roots keep every guarantee, and the open reports `OpenAttempt.ReducedGuarantees` from the
`ScopedFile`. Otherwise a policy that confines files fails closed where the scope cannot give the guarantee: a root that
does not exist, an execute-only folder, a network share or a file system FileScope does not know to be local under a
plan without consent (`NoSymlinks` alone: the reason says the folder the reference starts from cannot be confined, and
the hint names `--allow-root` with `roots,no-symlinks`, and `--file-access any`), another mounted file system inside a
root, and a file with more than one hard link (a hard link inside a root can name a file outside every root); the last
is not detected on a file system that is accepted with reduced guarantees. Where a scope cannot be created or refuses a
path, `Classify` still tells a missing or non-regular entry from a refused file. The hint of a link refusal is
"reference the file at its real location, or use a policy that follows links"; of an outside-roots refusal "add the
folder the file is in to the allowed roots"; of a hard link "reference a copy of the file, or use a policy that does not
confine files"; of a network refusal "name the share folder as an allowed root (...) to read it with reduced guarantees,
or use the default policy (--file-access any)"; of a mount refusal "use files on a local file system inside the allowed
folders".

**Behavior of FileScope that the unit and its callers rely on.** A trusted scope follows links and enforces no roots;
its file is still opened without blocking and reported with its final path. FileScope opens files with read and write
sharing but without delete sharing, so on Windows another process cannot rename or delete a file while it is read. It
refuses every device-namespace spelling except the extended-length drive form (`\\?\C:\`): a path in the
`\\?\Volume{GUID}\` form is `InvalidPath`. It refuses short (8.3) names inside a contained scope
(`PathFault.ShortName`).

**Gaps.** FileScope has no public query of the file-system type of a path (so `IsNetworkLocation` stays), no exact
(ordinal) lexical comparison and no reserved-name test that knows `CONIN$`, `CONOUT$` and stream suffixes (so the path
rules stay), no resolution of an execute-only folder (so such a folder cannot be a root or an anchor), no delete sharing
on `OpenRead`, no atomic no-clobber publish, no multi-file commit, no public folder creation and no rename or move
(these matter to the Viewer and the Tool, not to this unit). Where it has none of these, the unit keeps managed code or
accepts the limit and fails closed.

#### Error Handling

`Open` never throws for a file-system failure: every outcome is an `OpenAttempt`, so callers tell a missing file
(`Missing`, the next candidate is tried) from a refusal (`Refused`), a path form that is never opened (`InvalidPath`), a
type that is not a file (`NotRegularFile`) and an unreadable file (`Unreadable`, which ends the search). The cause is
kept for the inner exception of the caller's failure. `TryGetFolderLocation`, `ExactSpelling` and
`TryGetRealPathForDiagnostics` never throw for a platform failure (`PathException`, `PathAccessException`,
`IOException`, `UnauthorizedAccessException`, `ArgumentException`, `NotSupportedException`): they yield no location, the
name as written, or no path, and the caller decides (fail closed for a restrictive policy). An unknown real path is
never treated as a match.

#### Dependencies

- **DemaConsulting.FileScope** (OTS) - `Scope.Trusted`, `Scope.Contained`, `Scope.OpenRead`, `Scope.TryGetRealPath`,
  `ScopedFile`, `LinkMode`, `FsPath.GetOnDiskCase`, `PathFault`, `PathException` and `PathAccessException`; see
  *DemaConsulting.FileScope OTS Integration Design* (`ots/file-scope.md`).
- **.NET base class library** - `System.IO` (`Path`, `Directory`, `DriveInfo`) and `System.Text` (Unicode
  normalization).

#### Callers

`FileReferenceResolver` (the open, the real location of the trusted folders of a policy, the on-disk spelling of the
written path, the real path for the diagnostics of a refusal, the network-location test), `FileAccessPolicy` (the
containment plan types, the comparison rules, the real location of a root in its on-disk letter case and the on-disk
spelling of a written path). The tests reach the unit through the core assembly's `InternalsVisibleTo` grant.
