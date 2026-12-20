## Files

![Files Structure](FilesView.svg)

The `Files` subsystem is the seventh software subsystem in CanvasNet. It reads the files that documents reference
(an SVG image link, an OpenSCAD include, a Vega-Lite data URL): it finds the file, refuses what is never safe,
lets the host decide which files may be read, and reads a bounded number of bytes. It consists of three units:
`FileReferenceResolver` and `FileAccessPolicy` (the public referenced-file engine and its policy hook), and the
internal `RealPath` unit (the open of a file through `DemaConsulting.FileScope`, and the path rules).

### Overview

The `Files` subsystem exists so that the rules for files named by documents are implemented, tested, and reviewed
once, instead of in every format package. It is public core API, not an internal helper: a library user that reads
files named by documents can apply exactly the rules the CanvasNet packages use.

The **policy model** (`FileReferenceResolver` with a `FileAccessPolicy`) follows
references the way Pandoc does - relative, dot-dot and absolute paths and symbolic links - and lets the host restrict
them with a policy that is asked about the **real path of the opened file**, so a decision cannot be raced by
another process that changes the directory tree. A restrictive policy also **confines the open itself**: the file is
opened through a FileScope scope that walks the path from the allowed folders one name at a time without following a
link, so a link swapped in after the lexical check is refused at the open and the file behind it is never opened. The
policy model is what the `ImageSources` subsystem and the
`CanvasNetVegaLite` and `CanvasNetScad` systems use, each under the policy its caller chose (`AllowAll` by default,
so the folder of a document is the base of its relative references, not a boundary). A host that must confine
untrusted relative paths to folders and refuse links uses
`FileAccessPolicy.Combine(FileAccessPolicy.UnderRoots(...), FileAccessPolicy.NoSymlinks)`; the folder sandbox of
earlier versions (`SandboxedFileResolver`) was removed.

Whatever the model or policy, the subsystem refuses network paths (UNC and `//host`), device paths (on Windows also a
path with a reserved device name such as `NUL`, `CON`, `COM1` or `NUL.txt` in any component), alternate data
streams, control characters, and anything that is not a regular file (a directory, a device, a named pipe, which the
open never blocks on), and it keeps every resource limit: the byte limit of one file
(`MaxFileBytes`, 16 MiB by default) and an optional limit on the number of distinct files one resolver opens
(`MaxFiles`). Any other limit (include depth, cycles, text length) belongs to the caller.

On Windows, `FileReferenceResolver` also refuses, under every policy, a referenced file whose path as written is local
but whose opened file lies on a network share (a symbolic link to a UNC target); a path the host itself placed on a
mapped network drive or share is not affected. Opening the file is what follows the link, so the open itself may already
contact the share (and offer the user's credentials) before the check refuses the file; Windows evaluates
local-to-remote symbolic links according to `fsutil behavior set SymlinkEvaluation` (local-to-remote is enabled by
default). Hosts that let untrusted parties create symbolic links in folders documents are read from should disable it
(`L2R:0`). Junctions cannot target a share, and creating a symbolic link needs a privilege or Developer Mode. A
contained policy (`UnderRoots`, `NoSymlinks`) refuses a share at the open itself (see below), which `AllowAll` cannot.

Contained policies (`UnderRoots`, `NoSymlinks`, and a `Combine` of them) fail closed where the scope cannot give its
guarantee: they refuse a file with more than one hard link (a hard link inside an allowed folder can be another name for
a file outside it; `AllowAll` and a function policy still read such a file), a file on a network share or on a file
system FileScope does not know to be local, a file on another mounted file system than the folder it is in, a root that
does not exist or cannot be resolved (including an execute-only folder, which FileScope cannot resolve), and a short
(8.3) name. A scope is created with reduced guarantees only for a root the host named in `UnderRoots` that is on a
network share or a file system FileScope does not know to be local (the host's naming of the root is the consent); every
other file in this list is `AccessDenied` instead of being read unconfined. A file read that way is reported (the
warning `image-reduced-guarantees` of `FolderImageResolver`), and `NoSymlinks` alone, which names no root, still refuses
a share.

Exact letter case: the real path of an opened file is compared with the allowed folders exactly, letter case included,
on every platform, because a folder may be case-sensitive even on Windows (per-directory case sensitivity) and macOS
(case-sensitive APFS); a sibling folder whose name differs from a root only in letter case is outside it. Every side of
the comparison is in the letter case stored on disk (the real locations of roots and anchors, the on-disk spelling of
the written path, and the final path FileScope reports for the open file, which is trusted to be in that case), so on
a case-insensitive volume a root or reference written in another letter case still works. Only the lexical pre-check of
a path as written keeps the platform rule (case-insensitive on Windows and macOS).

The final path of an open file is read when the file is opened: a file moved afterwards keeps the path it was opened
through. FileScope opens files with read and write sharing but without delete sharing, so on Windows another process
cannot rename or delete a file while it is read. A base directory or reference in the `\\?\Volume{GUID}\` form is
`InvalidPath` (FileScope refuses every device-namespace spelling except the extended-length drive form).

### Units

- **FileReferenceResolver** - the public engine (`FileReferenceResolver`) with its options (`FileReferenceOptions`),
  result (`FileReference`), and failure reporting (`FileReferenceException`, `FileReferenceFailureKind`): validates
  the reference text, finds the candidates, opens the file (confined as the policy asks), has the policy asked about
  the open file, and reads from the same open file; supports a caller-supplied callback instead of the file system; see
  *FileReferenceResolver Unit Design* (`files/file-reference-resolver.md`)
- **FileAccessPolicy** - the public hook (`FileAccessPolicy`) with its request (`FileAccessRequest`) and decision
  (`FileAccessDecision`) and the built-in policies `AllowAll`, `UnderRoots`, `NoSymlinks`, `Combine`, and
  `FromDelegate`, which also say how the open of a file is confined (the internal `PlanFor`); see *FileAccessPolicy Unit
  Design* (`files/file-access-policy.md`)
- **RealPath** - the internal unit that opens a file through `DemaConsulting.FileScope` (a trusted scope, or a scope
  confined to folders with a link mode) and reports why no file was delivered, the real path of the open file, the real
  location of a folder and the on-disk spelling of a path, and keeps the managed path comparison rules and Windows
  name rules; it contains no operating-system call; see *RealPath Unit Design* (`files/real-path.md`)

### Interfaces

The subsystem exposes the public types listed above in the `DemaConsulting.CanvasNet.Files` namespace. It consumes
the .NET base class library and, through the `RealPath` unit and the `LinkMode` type used by the policies, the
`DemaConsulting.FileScope` package; no unit of the subsystem calls the operating system itself.

### Design

The units collaborate in one direction:

```mermaid
flowchart LR
    Caller --> FileReferenceResolver
    FileReferenceResolver --> FileAccessPolicy
    FileReferenceResolver --> RealPath
    FileAccessPolicy --> RealPath
```

`FileReferenceResolver` validates the text, builds the candidates, lets the policy refuse a path as written before
the open, asks the policy how the open is to be confined (`PlanFor`), opens the candidate through `RealPath` (a
FileScope scope that is trusted, or confined to the policy's folders with its link mode), maps what the open reports
(missing, not a regular file, refused, invalid path, unreadable) to its outcomes, asks the policy about the real path of
the open file, and reads from the same open file. The policy's base directory is the host-chosen directory the chain of
references started
from, never a referring document's folder: a source that reads its own files for a linked document receives the
policy anchored at the origin of the outer chain (the internal `FileAccessPolicy.AnchoredAt`). The internal
`FileReferenceResolver.ResolveTopLevel` reads the top-level file a host named (the document being rendered) without
judging it by the policy; its references are judged from its own folder. The built-in policies use `RealPath` to
compare paths and to find the real location of a root or anchor folder.

### Dependencies

The `Files` subsystem depends on the .NET base class library (`System.IO` and `System.Collections.Generic`), available
on every CanvasNet target framework, and on the `DemaConsulting.FileScope` package (OTS), through which the `RealPath`
unit opens files and answers the real path and the on-disk spelling, and whose `LinkMode` type the policies use to
describe a confinement; see *DemaConsulting.FileScope OTS Integration Design* (`ots/file-scope.md`). It has no
operating-system call of its own. It has no dependency on the `Canvas`, `Codecs`, `Geometry`,
`Drawing`, `Fonts`, or `Rendering` subsystems. Its only core consumer is the `ImageSources` subsystem (its
`FolderImageResolver` unit resolves every link of a document with `FileReferenceResolver` under the caller's
policy); its other
consumers are outside the core package: the `CanvasNetVegaLite`, `CanvasNetScad`, and `CanvasNetPlantUml` systems
depend on it through its public API (see *Callers*).

### Callers

`FileReferenceResolver` and `FileAccessPolicy` are public API entry points, invoked
directly by consumers of the CanvasNet package. `FileReferenceResolver` is also used internally by the
`ImageSources` subsystem (the `FolderImageResolver` unit resolves every file link of a document relative to its
folder, reads the top-level file of a render by path with `ResolveTopLevel`, and maps a denial to the warning
`image-access-denied` and every other `FileReferenceException` to an unresolved-link warning) and by three satellite
packages: `CanvasNetVegaLite`'s `DataFileResolver` unit (every local data file of a chart), `CanvasNetScad`'s
`ScadFileResolver` unit (every `include` and `use`), and `CanvasNetPlantUml`'s `PlantUmlPreprocessor` unit (every
`!include`, `!include_once`, and `!include_many` file). Each of those units keeps its own exception types, message
wording, locations, limits, and text decoding and translates every `FileReferenceException` it receives, keeping it
as the inner exception.
