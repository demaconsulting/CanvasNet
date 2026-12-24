### FileReferenceResolver

![Files Structure](FilesView.svg)

The `FileReferenceResolver` unit is the engine that reads the files documents reference. It comprises seven source files
in the `DemaConsulting.CanvasNet.Files` namespace, all `public`:

- `FileReferenceResolver.cs` - `FileReferenceResolver` (sealed partial class): the entry point, the per-candidate
  pipeline (pre-check, cache, file limit, confined open, network-target check, policy, read), the callback boundary,
  and the shared bounded read
- `FileReferenceResolver.Paths.cs` - the text rules that hold under every policy, candidate generation, logical paths,
  and the configured directories
- `FileReferenceOptions.cs` - `FileReferenceOptions` (sealed record): base directory, referrer path, search paths,
  resolver callback, file-access policy, and limits
- `FileReference.cs` - `FileReference` (sealed class): the result
- `FileReferenceException.cs` - `FileReferenceException` (sealed class): the failure
- `FileReferenceFailureKind.cs` - `FileReferenceFailureKind` (enum): the reasons for a failure

#### Purpose

`FileReferenceResolver` turns a path that a document references into the bytes of a regular file after a
host-chosen `FileAccessPolicy` approved the file that was actually opened. It follows references the way Pandoc does -
relative paths, dot-dot segments, absolute paths, and symbolic links - and leaves every restriction to the policy,
except for the references that are never safe (network, device and alternate-data-stream paths, control characters,
and files that are not regular files; on Windows also reserved device names in any path component and a link from a
local path to a network share) and the resource limits, which hold under every policy. These refusals apply to the
files a document references; the top-level file a caller names (`ResolveTopLevel`) is opened as given, because the
threat they address is a document making the host reach a device or an attacker's share, not the operator's own
choice. The decision is made
about the open file, so it cannot be raced by another process that changes the directory tree between a check and
the open, and a restrictive policy also confines the open itself, so a link swapped in meanwhile never leads it outside
the allowed folders.

The unit's behavior is specified by the `CanvasNet-Files-FileReferenceResolver-*` requirements (`Candidates`,
`PathText`, `MissingFiles`, `PolicyEvaluation`, `ChainOrigin`, `NetworkTarget`, `RaceFree`, `ConfinedOpen`,
`ExactCase`, `RealPathUnavailable`, `RegularFile`, `Reading`, `Limits`, `Cache`, `Callback`, `Cancellation`,
`Failures`, `FileUri`, and `TopLevelFile`) in `docs/reqstream/canvas-net/files/file-reference-resolver.yaml`.

#### Data Model

**`FileReferenceOptions`** (immutable record): `BaseDirectory` (where a relative reference of the top-level document
starts; a starting point, not a boundary), `ReferrerPath` (the top-level document, passed to the policy as the
referrer), `SearchPaths` (search locations, not roots; copied when the resolver is created), `FileResolver` (a
`Func<string, Stream?>` that replaces the file system), `FileAccess` (the policy; default `FileAccessPolicy.AllowAll`),
`MaxFileBytes` (default 16 MiB, positive), and `MaxFiles` (optional, not negative).

**`FileReference`** (immutable): `Key` (the full path as written, `.` and `..` collapsed, links not resolved; or the
logical path in callback mode), `RealPath` (the final path of the open file as FileScope reports it, in the letter case
stored on disk, or `null` in callback mode and where it is unavailable; the identity for cycle checks), `Directory`
(the directory as written, where nested references
start), `Content` (`ReadOnlyMemory<byte>`), `ReducedGuarantees` (public: `true` when the file was read with reduced
guarantees, that is, it or a root of the policy is on a network share or a file system FileScope does not know to be
local and the host accepted that by naming the root; a consumer that reports to a user warns about it), the internal
`IsLogical` flag, and the internal `Origin` (the full path of
the host-chosen base directory or search path where the chain of references that reached the file started; `null` in
callback mode). A file reached again through another chain is the same instance and keeps the origin of the chain that
first read it; every origin is host-chosen, so either is trusted. In resolver mode Location is the ContentLocation the
resource was found at (the root otherwise), Key its path, Directory the path of its folder, and Identity (public in
every mode) the identity the resolver gave the opened resource; otherwise it is RealPath ?? Key, the value to use for
cycle and include-once checks.

**`FileReferenceException`** (immutable): `Kind`, `Reference` (as written, control characters replaced by `?`),
`Reason` (the broken text rule or the policy's reason), `RequestedPath`, `RealPath`, `PolicyName`, `Hint`, and the
cause as the inner exception. `Message` is computed from the kind, the reference and the policy name only; it never
contains a host directory nor a policy reason, which may name host paths.

**`FileReferenceFailureKind`**: `EmptyPath`, `ControlCharacter`, `InvalidPath`, `NetworkPath` (the reference itself;
`NetworkPath` also for a Windows link from a local path to a share),
`AccessDenied`, `RealPathUnavailable`, `NotARegularFile`, `CannotRead`, `TooLarge`, `InvalidBaseDirectory`, and
`TooManyFiles`.

**`FileReferenceResolver`** is created for one operation with the options, a cancellation token and (internally) the
`FileOpenHooks` test seams (a resolver created without hooks uses the ambient `FileOpenHooks.Current`, which only a test
sets, so the format libraries' tests reach the seams of the resolvers they create). It holds the outcome of every key
that was looked up (a file, a remembered failure, or a miss; a file read by `ResolveTopLevel` is flagged `Exempt`) and
the set of keys counted against `MaxFiles`. **It is not thread-safe**: one instance per operation. A candidate (private
record `Candidate`) carries its `Key` and its `Origin`: the base directory or search path of the candidate, or the
origin of the referring file (in callback mode the logical directory, which no policy sees).

**Invariants**: no byte of a referenced file is read before the policy (when it needs the real path) allowed the open
handle (the top-level file of `ResolveTopLevel` is not judged; a reference that reaches it later is);
the bytes come from the handle the policy was asked about; a key is opened at most once per instance except after a
policy denial (a denial is not cached, so the policy is asked again); no more than `MaxFileBytes` bytes are read of any
file; with `MaxFiles` set, no more than that many distinct keys are opened or requested.

#### Key Methods

- `Resolve(reference, relativeTo)` - validates the text (`ValidateText`), rejects with `ArgumentException` a
  `relativeTo` of the other mode or one this instance did not return (the cached outcome of its key must hold that very
  instance), returns `null` when no source is configured, and walks the candidates, returning the first file that
  exists.
- `ResolveTopLevel(path)` (internal) - reads the top-level file a host named itself (the document being rendered,
  for `FolderImageResolver.Render(path)`). The host chose it, so the text rules, the pre-check, the network-target
  check and the policy are skipped; the open, the regular-file check, the size limit, a `MaxFiles` slot and the cache
  apply. The path is made full against the base directory (or the current directory); an invalid path is
  `InvalidPath`, and callback mode is an `InvalidOperationException`. The candidate's origin is the file's own folder,
  so its references are judged from there. The outcome is flagged `Exempt`; a later `Resolve` that reaches the same
  key applies the skipped checks (`CheckExemptFile`: the network target, `RealPathUnavailable` for a restrictive
  policy without a real path, and, for a policy with a confinement plan, a confined open of the file again, which
  sees a hard link or a link swapped in since that the path-based policy check cannot, followed by the policy check
  of that open file).
- `DescribeInvalidText` - backslashes become forward slashes; refuses an empty text, a control character, a device
  path (`//?/`, `//./`), a network path (a leading `//`), and a colon anywhere except the drive of an absolute Windows
  path (`C:/`); in callback mode also an absolute or drive path.
- `Candidates` - in file-system mode an absolute reference (`Path.IsPathRooted`) is one candidate, resolved with
  `Path.GetFullPath(text, start)` so a rooted path without a drive takes the drive of the starting directory; a relative
  reference yields the referring file's directory (or the base directory) and then each search path. Each candidate
  carries its origin: the base directory or the search path itself, or, relative to a referring file, that file's origin
  (never its directory); an absolute reference keeps the referring file's origin or starts at the first configured
  directory. `FullCandidate` refuses on Windows a full path in a device namespace (`RealPath.IsWindowsDeviceNamespace`:
  `\\.\`, `\\?\`, `\??\`, for example `\\.\NUL` mapped from a legacy device name) or with a reserved device name in any
  component, with `InvalidPath` before the open. The only exemption is an ordinary extended-length path
  (`RealPath.IsOrdinaryExtendedPath`: `\\?\X:\` or `\\?\Volume{GUID}\`, where no names are mapped) under an ordinary
  extended-length configured directory with the same root (`Path.GetPathRoot`, compared under
  `RealPath.PathComparison`). Any other root (`\\?\GLOBALROOT\`, `\\?\UNC\`, `\\?\pipe\`, `\\.\`) gets no exemption, so
  every reference under such a base directory is refused, and an absolute reference such as `C:/x/NUL` cannot reach a
  device through an extended-length directory. The exemption only skips the device-name refusal: the open itself
  refuses the volume GUID form (`InvalidPath`). In callback mode the logical candidates
  collapse `.` and `..` and refuse a `..` above the logical root.
- `LoadFile` - the per-candidate pipeline: (1) `policy.PreCheck(key)` may deny the path as written before anything is
  opened (not counted; skipped for the exempt top-level file); (2) a cached outcome answers, after the policy is asked
  again for a cached file (or `CheckExemptFile` runs for a file first read as the top-level file); (3) the file
  limit refuses a new key before the open; (4) `OpenCheckAndRead`, which skips the network-target check, the policy and
  the confinement of the open for the exempt top-level file.
- `OpenCheckAndRead` - captures what the policy compares against (`CaptureBeforeOpen`), runs the `BeforeOpen` seam, and
  opens the key with `RealPath.Open(key, plan)`, where the plan is `policy.PlanFor(key, origin)` (`null`, a trusted
  open, for the exempt top-level file). The outcome of the open is mapped as follows; from the open on (every outcome
  but `Missing`), the key counts against `MaxFiles`:
  - `Missing` - a miss (`null`): the next candidate is tried (a dangling link and a missing folder included).
  - `NotRegularFile` - `NotARegularFile` under every policy (a directory, a device, a named pipe, which the open never
    blocks on), remembered per key.
  - `Refused` - `AccessDenied` with the scope's reason and hint, the policy name, the requested path and a real path
    resolved by name for the diagnostics only (`RealPath.TryGetRealPathForDiagnostics`; the file behind a refused link
    is never opened, so there is no opened file's real path), not remembered (the policy is asked again next time). The
    reasons are an outside link or path, a refused link, a hard-linked file, a network share or file system the scope
    cannot confine (only under a plan without the consent of named roots: a roots policy reads such a root with reduced
    guarantees, which the opened file reports and `FileReference.ReducedGuarantees` carries), another mounted file
    system, and a root that cannot be confined; no host path is in the text.
  - `InvalidPath` - `InvalidPath` with the reason "the path form is not permitted", remembered per key.
  - `Unreadable` - `CannotRead` with the cause, which ends the search, remembered per key.

  When the file was opened, the `AfterOpen` seam runs, and the real path is the final path of the open file read at open
  time (or the `RealPathOf` seam's replacement; a `null` replacement means unavailable); a file moved afterwards keeps
  the path it was opened through. On Windows, a real path that is a network location (`RealPath.IsNetworkLocation`)
  while the key is not is `NetworkPath` under every policy, before the policy. When the policy needs the real path and
  it is unknown, `RealPathUnavailable` (fail closed); otherwise `CheckPolicy` runs and the file is read from the same
  open stream (`Read`), which is disposed with the open file. A contained policy has already refused the file at the
  open in the cases above; `CheckPolicy` is still the final decision about the opened file.
- `CaptureBeforeOpen` - for a policy that needs the real path, captures before every open the real location of each
  folder the policy names (`AnchorsOf`) in its on-disk letter case (`RealPath.TryGetFolderLocation`, or the
  `DirectoryLocationOf` seam), once per resolver in a dictionary keyed exactly (`StringComparer.Ordinal`: on a
  case-sensitive folder two spellings that differ in letter case are two folders), and the on-disk spelling of the key
  (`FileAccessPolicy.ExactSpelling`).
- `CheckPolicy` - builds the `FileAccessRequest` (reference, referrer = `relativeTo.Key` or `ReferrerPath`, base
  directory = the candidate's origin, requested path, real path) and asks the policy. An exception other than
  `OperationCanceledException`, or a `null` decision, is a denial with the reason `the file-access policy failed`; a
  denial throws `AccessDenied` with the policy's name, reason and hint and both paths.
- `ReadBounded` (internal static) - checks a reported length first, then reads in
  8 KiB chunks, stops as soon as the running length exceeds the limit, and observes the token after each chunk.
- `ParseFileUri(text, out localPath)` (internal static) with the nested `FileUriKind` - classifies a text as a `file:`
  URI for the consumers that accept one: `NotFileUri` (no `file:` prefix, case-insensitive), `Local` (no host; the
  local path is `Uri.LocalPath`, percent-decoded), `HasHost` (any host, `localhost` included, and the UNC forms that
  `System.Uri` maps to a host; never read), or `Malformed` (the text does not parse as a file URI). The short form
  `file:/x` has no authority, which `System.Uri` rejects on Windows, so it is written out as `file:///x` first and
  parses alike on every platform. The text is not trimmed. Its consumers are `FolderImageResolver` (image links) and
  `FeatureCatalog.LocalPathOfFileUri` (`CanvasNetVegaLite`, through the core assembly's `InternalsVisibleTo` grant),
  so the `file:` rules of image links and data URLs are one implementation and cannot drift apart.
- `LoadLogical` and `ReadFromCallback` - callback mode: the callback, the bounded read and the disposal form one
  boundary whose every failure except a cancellation is `CannotRead`; the policy is never asked.

**Preconditions and postconditions**: `reference` is untrusted text; on return the file is a regular file that the
policy allowed (or the policy needs no real path), its bytes are within the limit, or `null` was returned because no
candidate exists, or an exception was thrown and nothing was read.

- `ResolveResource` (resolver mode, `FileReferenceResolver.Resources.cs`) - the whole pipeline of a reference when
  `Resources` is set; no candidates are generated and the policy is never asked. The referrer is the `Location` of
  `relativeTo` (the file that was found) or the `Referrer` option. The text rules are reduced to the empty and
  control-character checks (`char.IsControl`: C0, DEL and C1), with CanvasNet's wording, before anything is asked; every
  other form (remote, network, device, stream, rooted) is classified by the resolver. The file limit counts files by
  `Resource.Identity` (the files that were opened) and refusals by the logical path of the reference. It is checked
  before the open when the location of a relative reference can be worked out lexically (`referrer.TryResolve`) and was
  never opened (a location that was opened before is a counted file, and `_identityOfPath` remembers it), and after the
  open, by identity, for a rooted reference, whose resource is then disposed unread. A new spelling of a counted file
  that was never seen before is therefore refused at the limit, which fails closed. `IResourceResolver.TryOpen` answers:
  a refusal with `NotFound` or `Hidden` (`IsMissing`) is a miss (`null`); any other refusal is a
  `FileReferenceException` mapped by `Refused`; an exception thrown by the resolver is `CannotRead` (a cancellation
  passes through). The opened `Resource` is always disposed. The cache (`_outcomes`) is keyed by `Resource.Identity`, so
  one file reached by two names (a link inside a root, a custom resolver that maps two locations to one resource) is
  read once, counted once and delivered as one instance whose `Location` is the first one it was found at (the referrer
  of its own relative references; `relativeTo` is validated by identity), while two different files are never conflated;
  a refusal is not cached. Downstream caches that key by `FileReference.Key` (the data and include caches) therefore see
  one key for one file. A reported `Resource.Length` above `MaxFileBytes` is `TooLarge` without reading, and the bounded
  read applies to a stream without a length.
- `Refused` (resolver mode) - maps `PathFault` to the failure kind and keeps the fault: `OutsideRoots`, `Escapes`,
  `Rooted`, `RootRelative`, `LinkRefused`, `HardLinkRefused`, `MountCrossing`, `Denied`, `Changed` and `Ambiguous` are
  `AccessDenied` (reason and hint of the decision, policy name `Resources`); `NetworkRefused` and `RemoteRefused` are
  `NetworkPath` ("network paths are not permitted", "remote locations are not permitted"); `DeviceNamespace`,
  `ReservedName`, `AlternateStream`, `DriveRelative`, `InvalidName`, `ShortName`, `TooLong` and `Unsupported` are
  `InvalidPath` with the wording of the file mode where one exists; `NotRegularFile`, `TooLarge` and `TooMany` map to
  `NotARegularFile`, `TooLarge` and `TooManyFiles`; anything else is `CannotRead`.

#### Error Handling

Every refusal and read failure is a `FileReferenceException`; a missing file is `null`. Text failures are thrown before
any access. A denial (`AccessDenied`), `RealPathUnavailable`, `NotARegularFile`, `CannotRead`, and `TooLarge` end the
search (no fall-through to the next candidate). `NotARegularFile`, `RealPathUnavailable`, `CannotRead`, `TooLarge`, an
`InvalidPath` reported by the open, and a `NetworkPath` found after the open are remembered per key; a denial is not, so
the policy decides again on the next resolve. A refusal of the open (an outside or refused link, a hard-linked file, a
share, a root that cannot be confined) is such a denial: its text comes from the scope and names no host path, and the
underlying exception is the inner exception. A canceled token is an `OperationCanceledException` (never wrapped, also
when the policy or the callback raises it). Invalid options are `ArgumentNullException` /
`ArgumentOutOfRangeException`; an invalid configured directory is `InvalidBaseDirectory` on first use.

#### Design Decisions

- **Resolver mode adds a mode, it does not replace the file mode.** The file mode and the callback mode (the
  `FileAccessPolicy` pipeline) stay as they are, because their rules are not provably identical to FileScope's (the
  classifier refuses the C0 controls and DEL, CanvasNet also the C1 range, and the wording differs), and the format
  libraries' tests pin that behavior. A host that wants a resolver passes `Resources` (or
  `FileAccessPolicy.ToResolver`); re-implementing the file mode on `Scope` is a possible later simplification.
- **The chain origin, not the referrer's folder, is the policy's base directory.** A referring document's folder can be
  swapped for a link to another folder after the document was read; anchoring `NoSymlinks` there would trust that link
  (its real location would become the expected one), so a nested reference could reach any file. The origin is always
  a folder the host configured, and its anchor (the deepest folder shared with the path as written) is an
  ancestor-or-self of it, which the threat model trusts. The ownership check in `Resolve` keeps a file from another
  resolver, which carries another resolver's origin, from becoming a starting point.
- **A link to a share is refused under every policy for a referenced file.** A document reaching the network through a
  local path is never
  expected. A contained policy refuses a share already at the open (the scope refuses a network share);
  under `AllowAll` and a function policy the open itself follows the link and may already contact the share before the
  check refuses the file
  (see the subsystem design for the `SymlinkEvaluation` advice). A key that is itself a network location (a UNC base
  directory or a mapped network drive) is exempt from the network-target check, so a host working on a share keeps
  working under the default policy; a contained policy refuses a file on a share whatever its path, because the scope
  cannot confine it.
- **A restrictive policy confines the open, and still judges the opened file.** The scope refuses a link swapped in
  below a root at the open, but the policy decision on the final path stays: a custom policy may refuse for reasons the
  scope does not know, and the policies of the subsystem stay the one decision about the file that was opened.
- **A refusal of the open has no opened file.** Its real path is resolved by name for the diagnostics only and never
  decides anything.

**Volumes without a drive letter**: the built-in policies compare a real path, and the real location of a trusted
folder, in the volume GUID form (`\\?\Volume{GUID}\...`) exactly like any other real path (verified with injected real
paths); FileScope refuses a base directory or reference written in that form (every device-namespace spelling except
the extended-length drive form), so it is `InvalidPath`.

**Known limits**: where the final path is unavailable, the default policy reads the file without the network check
(a restrictive policy fails closed with `RealPathUnavailable`); a SUBST or DFS path whose drive is local but whose
target is remote is refused (fail closed). The final path of a file is trusted to be in the letter case stored on
disk; the earlier confirmation of that spelling by file identity, and the denial of a spelling that could not be
confirmed, no longer exist. The keys of the cache
(`KeyComparer`) use ordinal comparison in both modes, letter case included, because a folder may be case-sensitive on
every platform: in such a folder `a.txt` and `A.txt` are two files, and an ignore-case cache would hand the bytes of
one out for the other. On a case-insensitive volume two spellings of one file that differ in letter case are
therefore two keys: each is opened, checked and counted against `MaxFiles` on its own, and a consumer that keys by
`FileReference.Key` (the PlantUML `!include_once` list, the Vega-Lite data cache, the OpenSCAD include cache, the
cycle check of `FolderImageResolver`) treats them as two files; this costs an extra read and fails safe. Earlier
releases compared full-path keys ignoring letter case on Windows and macOS.

#### Dependencies

- **FileAccessPolicy** (same subsystem) - the policy that decides, including its lexical pre-check and the plan that
  confines the open.
- **RealPath** (same subsystem) - the open through FileScope and its outcomes, the real location of the trusted folders,
  the on-disk spelling of the written path, the real path for the diagnostics of a refusal, and the network-location
  and Windows name rules.
- **.NET base class library** - `System.IO` (`Path`, `Stream`) and `System.Collections.Generic`.

#### Callers

`FileReferenceResolver` is a public API entry point for consumers of the CanvasNet package. Inside the library it is
used by `FolderImageResolver` (`ImageSources`; every file link, and `ResolveTopLevel` for the file of a render by
path), by `DataFileResolver` (`CanvasNetVegaLite`) and by `ScadFileResolver` (`CanvasNetScad`), each with the policy
its caller chose; `FolderImageResolver` and the
Vega-Lite `FeatureCatalog` share its `ParseFileUri`. The tests in
`test/DemaConsulting.CanvasNet.Tests/Files/` call it
directly and reach the internal hooks constructor through the core assembly's `InternalsVisibleTo` grant to the test
project.
