### FileAccessPolicy

![Files Structure](FilesView.svg)

The `FileAccessPolicy` unit is the hook through which a host decides which referenced files may be read. It comprises
six source files in the `DemaConsulting.CanvasNet.Files` namespace:

- `FileAccessPolicy.cs` - `FileAccessPolicy` (public abstract partial class): the contract, the factories, and the
  internal `RequiresRealPath`, `PreCheck`, `PlanFor`, `AnchorsOf`, and `AnchoredAt` members
- `FileAccessPolicy.BuiltIns.cs` - the private built-in policies (`AllowAllPolicy`, `UnderRootsPolicy`,
  `NoSymlinksPolicy`, `CombinedPolicy`, `DelegatePolicy`, `AnchoredPolicy`) and the internal link match
  `MatchesWithoutLinks` of `NoSymlinks`
- `FileAccessRequest.cs` - `FileAccessRequest` (public sealed record): the facts a policy decides about
- `FileAccessDecision.cs` - `FileAccessDecision` (public sealed record): the answer

#### Purpose

Which files a document may read depends on the host: a desktop converter reads what its user can, a build server
confines documents to the repository, a service may refuse links. `FileAccessPolicy` expresses that rule once, as an
immutable, thread-safe object that `FileReferenceResolver` asks after it opened a file and before it reads it, and that
also tells the resolver how the open itself is to be confined, so that a link swapped in after the lexical check is
refused at the open. Built-in
policies cover the common rules and compose; a host with another rule derives a class or wraps a function.

The unit's behavior is specified by the `CanvasNet-Files-FileAccessPolicy-*` requirements (`AllowAll`, `UnderRoots`,
`NoSymlinks`, `Combine`, `FromDelegate`, and `Decision`) in `docs/reqstream/canvas-net/files/file-access-policy.yaml`.

#### Data Model

**`FileAccessRequest`**: `Reference` (as written), `Referrer` (the referring document or `null`), `BaseDirectory` (the
host-chosen directory the chain of references started from: the configured base directory, or the search path under
which the first file of the chain was found; never a referring document's folder, so it is trusted), `RequestedPath`
(the full path as written, links not resolved), and `RealPath` (the final path of the open file, `ScopedFile.FinalPath`;
when the resolver builds the request, in the letter case stored on disk, which the resolver trusts FileScope to report).

**`FileAccessDecision`**: `IsAllowed`, `Reason` and `Hint` (sentence fragments without a trailing period). `Allow` is
one shared instance; `Deny(reason, hint)` requires a non-empty reason and drops an empty hint.

**`FileAccessPolicy`**: the abstract `Name` and `Check(request)`; the internal virtual `RequiresRealPath` (`true`
except for `AllowAll`), `PreCheck(requestedPath)` (`null` except for `UnderRoots`), `PlanFor(requestedPath,
baseDirectory)` (the `ContainmentPlan` of the open; `null`, a trusted open, except for the policies below), `AnchorsOf`,
and `AnchoredAt(origin)`. External subclasses keep the defaults, so a custom policy always gets a real path or fails
closed, and its files are opened by a scope that follows links.

**Built-in policies** (all immutable and thread-safe):

| Factory | Name | Rule | Confinement of the open (`PlanFor`) |
| --- | --- | --- | --- |
| `AllowAll` | `any` | allows every request; no real path needed | none (trusted open) |
| `UnderRoots(roots)` | `roots` | written and real path each inside a root | the roots that existed, `Within`, consent |
| `NoSymlinks` | `no-symlinks` | real path equals the written path below the anchor | the anchor, `Block` |
| `Combine(policies)` | parts joined with `+` | every part allows; first denial wins | the merged plans of the parts |
| `FromDelegate(name, check)` | the given name | the function decides | none (trusted open) |

**`UnderRootsPolicy`** keeps each root as its lexical full path and its real location in its on-disk letter case
(`RealPath.TryGetFolderLocation`), both captured when the policy is created and never looked up again. A root
that does not exist then (or whose real location cannot be determined) has no captured location and allows no file, even
once it exists (fail closed; the denial says so and hints to create the folder first). This closes the root
rename-and-replace race: a root renamed and replaced by a link after creation leads an open elsewhere, and the real path
no longer lies under the captured location.

**Confining the open (`PlanFor`).** Besides judging the opened file, a built-in policy tells the resolver how to open
it, as a `ContainmentPlan` (the roots and a FileScope `LinkMode`) that `RealPath.Open` gives to a contained scope, which
walks the path from the held root handle without following a link:

- `UnderRoots`: all the roots that existed when the policy was created, as written, with `LinkMode.Within`: a link is
  followed only while it stays inside a root, so a link to an outside folder swapped in below a root after the pre-check
  is refused at the open ("its real path is outside the allowed roots").
- `NoSymlinks`: the anchor (the deepest folder shared by the written path and the chain origin) as the only root, with
  `LinkMode.Block`: every link below it is refused at the open ("its real path differs from the path as written, so the
  path passes through a symbolic link or junction"); the anchor itself and everything above it are trusted.
- `Combine`: the plans of the parts merged into one: `Block` when any part blocks, else `Within`, rooted at the deepest
  plan root that holds the written path (the first root when none does). A part whose folder lies above that root still
  judges the opened file afterwards. A part without a plan (`AllowAll`, a function) adds nothing.
- `AnchoredPolicy`: the plan of the inner policy computed from the outer chain origin, as `Check` and `AnchorsOf` do.
- `AllowAll` and `FromDelegate` give no plan: the file is opened by a trusted scope that follows links, so a hard-linked
  file is read and a link is judged only by what the policy says about the real path.

The scope also refuses, as `AccessDenied` before the policy is asked, a file with more than one hard link, a file on
another mounted file system than the folder it is in, and a root it cannot confine (see *RealPath Unit Design*); a file
on a network share or a file system it does not know to be local is refused too, unless the plan carries the consent
described next. The policy is still asked about the opened file, so it
remains the final decision; the scope only refuses earlier and without following a link that was swapped in. A denial
of the open names no real path of the opened file, because the file behind the link is never opened: the resolver adds
a real path resolved by name for the diagnostics only.

**Network shares under named roots (`ContainmentPlan.AcceptReducedGuarantees`).** The roots of `UnderRoots` are named by
the host, which is consent to read a file on a network share or a file system FileScope does not know to be local (on
macOS every file system but APFS) with reduced guarantees. `UnderRoots.PlanFor` therefore sets the plan's
`AcceptReducedGuarantees`; `RealPath.Open` first creates the strict scope and, only when FileScope refuses it with
`PathFault.NetworkRefused` and the plan carries the consent, creates it again with
`ScopeOptions.AcceptReducedGuarantees` (no network detection of its own). A plan whose roots are local is never created
with the acceptance, so local roots keep every guarantee, and the containment under the roots still applies. `Combine`
carries the consent when a consenting part has a root that holds the merged root (the deepest root holding the written
path), so a folder another part chose (the anchor of `NoSymlinks` outside every allowed root) is never accepted on a
share. `NoSymlinks` alone carries none: its anchor is only where a reference starts, so a share there is refused with
the reason "the folder the reference starts from is on a network share or a file system that is not known to be local"
and the hint to name the folder as an allowed root (`--file-access roots,no-symlinks --allow-root <folder>`,
`FileAccessPolicy.UnderRoots`) or to use the default policy (`--file-access any`). The file the scope opened reports
`ReducedGuarantees`; the resolver carries it on the public `FileReference.ReducedGuarantees`, and every consumer that
has a warning channel reports each such read there, in its own code pattern (`image-` for pictures, `scad-`,
`plantuml-`, `vl-` for the libraries; the file is used in every case and strict mode never makes it an error):
`FolderImageResolver` and the viewer's SVG flattener give `image-reduced-guarantees`
(`FolderImageResolver.ReducedGuaranteesCode`, which names the link and no host path; the detail holds them),
`ScadFileResolver` gives `scad-include-reduced-guarantees` (`ScadDiagnosticCodes.IncludeReducedGuarantees`) at the
directive, the PlantUML preprocessor gives `plantuml-include-reduced-guarantees`
(`PlantUmlDiagnosticCodes.IncludeReducedGuarantees`) as a pending report at the directive, and the Vega-Lite
`DataLoader` gives `vl-data-reduced-guarantees` at the `url`. Mermaid, MathML, PDF, PPTX and SVG documents read files
only through `FolderImageResolver`, so their pictures are covered by it. The internal `FileOpenHooks` can replace the
scope factory and the reported flag, and a test sets them for every resolver created in its asynchronous flow
(`FileOpenHooks.Scoped`, `ScopedReducedGuarantees`; the core grants `InternalsVisibleTo` to the test projects of the
consumers), so the tests simulate a share (CI has none); production code never sets them.

**Pre-open snapshot.** A built-in policy never resolves a folder by name after a file was opened. The internal
`AnchorsOf(requestedPath, baseDirectory)` names the trusted folders a policy compares against (`NoSymlinks`: its anchor;
`Combine`: the union of its parts; others: none). `FileReferenceResolver` captures their real locations in their on-disk
letter case (once per resolver, keyed exactly, before the first file below them is opened) and the on-disk spelling of
the written path (`ExactSpelling`: every existing component in its stored letter case) before every open, and passes
them as the internal `FileAccessRequest.Snapshot`. A request without a snapshot (built by other code, with no open in
progress) is evaluated by resolving now.

#### Key Methods

- `UnderRoots(...)` - validates the roots (null list or entry: `ArgumentNullException`; no root, an empty, white-space
  or invalid root: `ArgumentException`) and captures their real locations. `PreCheck` denies a written path outside
  every root, in the root's given or captured real spelling (`the path as written is outside the allowed roots`), and
  any path inside a root that did not exist at creation and inside no root that did (the dead-root denial: the allowed
  root it is in did not exist when the policy was created, so it allows nothing, whatever other roots exist), so
  nothing is opened to find out. `Check`
  repeats the written-path test (with the on-disk spelling from the snapshot) and then requires the real path inside the
  captured real location of a root (`its real path is outside the allowed roots`); a path inside a root that did not
  exist at creation gets the dead-root denial. The written-path tests use `RealPath.IsUnderAsWritten` (platform case
  rule, the separator as the boundary): they are a lexical pre-filter that never allows a file on its own. The real-path
  test uses `RealPath.IsUnder`, which compares exactly (`Ordinal`, letter case included; Unicode composed form on
  macOS) against the root's real location in its on-disk letter case, so a folder whose name differs from a root only in
  letter case is outside it. `PlanFor` gives the open the roots that existed at creation with `LinkMode.Within`.
- `NoSymlinks.Check` - the anchor is `RealPath.CommonAncestor(RequestedPath, BaseDirectory)` (the drive root when they
  share none); the anchor and everything above it are trusted. The expected real path is the anchor's real location from
  the snapshot joined with the written path below the anchor; the file is allowed when it equals the real path
  (`RealPath.PathsEqual`, exact). When it does not and the snapshot's on-disk spelling differs from the written path
  (another letter case than the stored one), the comparison is repeated with the same number of trailing
  components of the on-disk spelling; this only rewrites the expected text, so a link still shows up as a different real
  path, and a link named like its target in another letter case (on a case-sensitive folder) is kept as written by the
  on-disk spelling (the exact entry wins), so it is denied. `CommonAncestor` compares components exactly, so a folder
  that differs from the base directory's only in letter case is never the trusted anchor. `Path.GetRelativePath` only
  computes the text expected below the anchor (the anchor is a component prefix of the written path); it never decides.
  An anchor whose real location is unknown, or was not captured, is a denial. The comparison itself is the internal
  static `MatchesWithoutLinks(anchor, canonicalAnchor, requestedPath, exactRequestedPath, realPath)`, which resolves
  nothing and answers `true` (no link below the anchor), `false` (a link), or `null` (the anchor's real location is
  unknown). `PlanFor` gives the open the anchor with `LinkMode.Block`, so a link below the anchor is normally refused
  by the open before `Check` sees the file; `Check` remains the final decision. Inside a `FromDelegate` policy the
  resolver does not know the anchor, so `NoSymlinks` there denies (compose with `Combine` instead).
- `Combine(...)` - validates the list, flattens nested combinations, returns a single policy unchanged.
  `RequiresRealPath` is true when any part needs it; `PreCheck` returns the first part's denial; `PlanFor` merges the
  plans of the parts (see *Confining the open*); `Check` returns the first denial and treats a part that returns `null`
  as a failure (`InvalidOperationException`), which the resolver turns into a denial.
- `FromDelegate(name, check)` - validates the name and the function; the policy needs a real path and gives no plan.
- `AnchoredAt(origin)` (internal) - the same policy judged from a fixed chain origin, for the files a nested document
  reads itself through its own resolver (a linked model's includes, a linked chart's data). That resolver's base
  directory is the folder of the nested file, which may have been swapped for a link after the outer check; without
  an anchor, `NoSymlinks` would trust it. The private `AnchoredPolicy` keeps the inner policy's `Name`,
  `RequiresRealPath` and `PreCheck`, hands every request to it with `BaseDirectory` replaced by the origin, and answers
  `AnchorsOf` and `PlanFor` with the inner policy's for that same origin, so the nested resolver captures, before its
  open, exactly the folder the anchored check compares against and confines the open to the same anchor (otherwise
  `NoSymlinks` would deny every nested file). A policy that needs no real path (`AllowAll`) is returned as it is, and an
  anchored policy returns itself, so the outermost origin wins. `FolderImageResolver` sets
  `ImageSourceRequest.FileAccess` to its policy anchored at the origin of the chain.

#### Error Handling

Factories throw `ArgumentNullException` / `ArgumentException` for invalid arguments. `Check` never throws for a valid
request of the built-ins; a request that is `null` is an `ArgumentNullException`. Exceptions and `null` decisions of
custom policies are handled by the caller (`FileReferenceResolver` denies the file). `PlanFor` never throws; the
refusals of the open it asks for (an outside link, a hard link, a share, a root that cannot be confined) are reported
by the resolver as `AccessDenied` with the scope's reason and hint (see *FileReferenceResolver Unit Design*).

**Exact letter case.** A folder may be case-sensitive on every platform (a Windows directory with case sensitivity
enabled, a case-sensitive APFS volume), where `ALLOWED` next to `allowed` is another folder. The built-in policies
therefore decide on real paths compared exactly, letter case included, and compare them in the letter case stored on
disk: the roots and anchors are captured in it (`TryGetFolderLocation`), the written path is given in it
(`ExactSpelling`), and the resolver hands over the real path of the open file as FileScope reports it, which it trusts
to be in that case. On a case-insensitive volume a root, a base directory or a reference written in another letter case
still works, because every side is compared in the stored spelling. Fail-closed cases: a root missing when the policy is
created allows nothing; a root or anchor whose real location cannot be determined (an execute-only folder, for example)
allows nothing, and a contained open under it is refused; a component whose folder cannot be listed, or that matches
several entries ignoring case, is kept as written and can then only fail to match. A host that calls `Check` directly
must pass `RealPath` in its on-disk letter case.

#### Dependencies

- **RealPath** (same subsystem) - `IsUnder`, `IsUnderAsWritten`, `PathsEqual`, `CommonAncestor`,
  `TryGetFolderLocation`, `ExactSpelling`, and the `ContainmentPlan` type.
- **DemaConsulting.FileScope** (OTS) - the `LinkMode` type (`Within`, `Block`) that a `ContainmentPlan` carries; see
  *DemaConsulting.FileScope OTS Integration Design* (`ots/file-scope.md`).
- **.NET base class library** - `System.IO.Path` and LINQ.

#### Callers

`FileReferenceResolver` asks the policy for every opened file. `FolderImageResolver` (`ImageSources`) anchors
its policy with `AnchoredAt` for each request it hands to a source. Host applications create policies through the
factories or subclass the type and pass them as the `FileAccess` option of `FolderImageResolverOptions`,
`ScadOpenOptions`, `VegaLiteOpenOptions` and the Viewer options.

#### Resolver Adapter

`ToResolver(baseDirectory)` is the bridge from a policy to a FileScope `IResourceResolver`, for a host that holds a
policy and wants every format library to read through a resolver. A policy is split by `Collect` (a virtual method; the
combined policy forwards to its parts) into the confinement plans a scope enforces on the open (`PlanFor(base, base)`:
roots and link mode) and the policies that are asked after the open. The default policy yields a trusted scope; a roots
policy a contained scope over its existing roots (`LinkMode.Within`, with the host's naming of a root as consent to
reduced guarantees); no-symlinks a contained scope over the base directory (`LinkMode.Block`); a combination the roots
of its first roots policy with `Block` when any part blocks; a further roots policy, a function policy and any derived
class are applied with `Filter` after the open, with a `FileAccessRequest` whose real path is the identity of the open
resource (the real path of the file). A policy that throws or answers nothing denies; a roots policy without an existing
root yields a trusted scope behind a deny-all filter. Only a policy that names its roots
(`ContainmentPlan.AcceptReducedGuarantees`) gives its scope the consent to read a network share or a file system that is
not known to be local with reduced guarantees (`MapToScope` copies the flag of the plan; no-symlinks alone never has
it); when the scope cannot be made on the base directory for that reason (`PathAccessException`), the resolver is a
trusted scope behind a filter that refuses every reference with the reason of the scope, which is the refusal of the
file mode and not an exception of the adapter. The result, `PolicyResourceResolver`, owns the scope and disposes it.

The mapping is an approximation, documented in the migration notes: no-symlinks is anchored at the base directory once
(the file mode anchors it per file at the folder it shares with the chain's origin, so a `..` above the base directory
is refused by the resolver and trusted by the file mode), the locations of a resolver are ordinal and case-sensitive,
and the request a custom policy sees has the logical referrer and the full path of the location below the base
directory. The file mode and the policy as `FileReferenceOptions.FileAccess` are unchanged; a policy cannot be derived
from a scope, so no inverse adapter exists.
