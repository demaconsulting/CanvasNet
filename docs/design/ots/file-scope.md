## DemaConsulting.FileScope

### Purpose

`DemaConsulting.FileScope` (FileScope) provides safe, consistent file and path access for .NET tools: a scope with a
base folder and a link policy, through which a file is opened, queried, written, created, and deleted. It was chosen
so that the race-prone and operating-system-specific parts of file access (the handle-based walk of a path that does
not follow a link, the real path of an open file, hard-link and network refusal, atomic writes) are implemented, tested,
and reviewed once, in a dependency-free library that CanvasNet's own tools share with other DEMA Consulting tools,
instead of in about 1,700 lines of CanvasNet P/Invoke code.

### Features Used

- `Scope.Trusted(...)` - a scope that follows links and enforces no roots (the default policy `AllowAll`, the top-level
  file a host names, and every write of the tool and the viewer)
- `Scope.Contained(baseDirectory, roots, LinkMode.Within | LinkMode.Block)` - a scope confined to roots: `Within`
  follows a link that stays inside a root (`FileAccessPolicy.UnderRoots`), `Block` refuses every link below a root
  (`FileAccessPolicy.NoSymlinks`)
- `Scope.OpenRead` / `Scope.TryOpenRead` and `ScopedFile` (`Stream`, `FinalPath`, `Length`, `ReducedGuarantees`) - the
  race-safe open of a regular file and the real path of the open handle in its on-disk letter case
- `ScopeOptions.AcceptReducedGuarantees` with `Scope.Create` - used only for a roots policy whose root FileScope
  refused with `PathFault.NetworkRefused` (a network share or a file system not known to be local): the host's naming
  of the root is the consent, and the files read that way are reported as read with reduced guarantees
- `Scope.TryGetInfo` and `Scope.TryGetRealPath` - the real location of a folder, and the real path of a path that need
  not exist yet (used for diagnostics and for the same-file check of outputs that do not exist yet)
- `Scope.TryIsSameFile` - the same-file decision by file identity (volume and file index) of the opened entries
- `Scope.CreateNew`, `Scope.CreateOrReplace`, `Scope.WriteFile`, `Scope.TryDelete`, `Scope.TryReadAllBytes` - the
  exclusive creation of a staged output, the crash-safe log file, the atomic write of a file (a temporary file renamed
  into place, creating missing folders), the deletion of a file, and the read of a whole file
- `FsPath.GetOnDiskCase` - the on-disk spelling of a written path
- `ScratchDirectory` - the unique temporary folder of the tool's self-validation, deleted without following links
- `PathFault`, `PathException`, `PathAccessException` - the stable reasons a scope refuses a path, which CanvasNet maps
  to its own `FileReferenceFailureKind` values and to reason phrases that name no host path
- `IResourceResolver`, `Resource`, `ContentLocation`, `PathDecision`, `MemoryResources`, `Scope.TryOpen` and the
  combinators `Overlay`, `Filter`, `WithLimits`, `WithSearchFolders` and `Recording` (0.2.1) - the resolver of logical
  locations that `FileReferenceOptions.Resources` reads through: a reference is opened relative to the location of the
  file that holds it, a miss is a decision that `IsMissing`, every other refusal names its `PathFault` (mapped like the
  scope's own, with `RemoteRefused`, `TooLarge`, `TooMany` and `Hidden` added), and a resource reports its identity (the
  real path of a file on disk), which is the key of a cycle or an include-once check

### Integration Pattern

`DemaConsulting.FileScope` is referenced as a standard `PackageReference` (not `PrivateAssets="All"`) in
`src/DemaConsulting.CanvasNet/DemaConsulting.CanvasNet.csproj`, and is therefore **shipped as a transitive dependency of
the compiled NuGet package** (bundled in the tool). It is dependency-free and covers `net10.0` and `net11.0`. This
branch references the prerelease `0.2.1-dev.2` (the resolver types above), restored from a local feed named in
`nuget.config`; the version is the single `FileScopeVersion` property of `src/Directory.Build.props` and is swapped for
the released 0.2.1 before the release (a stable package cannot depend on a prerelease, which `dotnet pack` refuses). The
`Files` subsystem opens every referenced file through it (`RealPath.Open`, or `Resources.TryOpen` in resolver mode), the
`Viewer` creates its staged outputs and decides the same-file rule with it, and the `Tool` writes its log, shim, cache
texts, and Pandoc filter outputs with it. No CanvasNet unit calls the operating system for file facts any longer; where
FileScope has no equivalent the repository keeps its own managed code (the path text rules and exact comparison of real
paths, the Windows device names, the network-drive test, the all-or-nothing publish of several outputs, and the
no-clobber publish), and the gaps are recorded in the design of the units that keep it.

The license of the package is MIT, concluded in `src/Directory.Build.props` (`SbomMarkConclude`), so the SBOM of every
package that references the core records it.
