### ScadFileResolver

The `ScadFileResolver` unit is the fourth software unit in the `ScadEvaluation` subsystem. It comprises three
source files in the `DemaConsulting.CanvasNet.Scad.Evaluation` namespace, all `internal`:

- `ScadFileResolver.cs` — `ScadFileResolver` (sealed partial class): the phase A driver — expansion, library
  loading from a work queue, and the cycle, depth, count, and statement limits
- `ScadFileResolver.Paths.cs` — the bridge to the core `FileReferenceResolver` (see *FileReferenceResolver Unit
  Design*, `canvas-net/files/file-reference-resolver.md`): decoding and parsing of the file it returns, the
  per-file cache, display names, and the OpenSCAD wording of each refusal (`Translate`)
- `ScadSourceUnit.cs` — `ScadSourceUnit`: a source file after `include` expansion plus the libraries it
  imports with `use`

#### Purpose

`ScadFileResolver` resolves the `include` and `use` directives of a document **before any evaluation** and
produces an immutable, include-expanded `ScadSourceUnit` for the main document together with the library units
it imports. It is the only code in the library that touches the file system or calls the caller's file
resolver callback, and it does so only through the core `FileReferenceResolver`, under the file-access policy of
`ScadOpenOptions.FileAccess` (`FileAccessPolicy.AllowAll` by default, like OpenSCAD itself), because a document may
come from an untrusted source and only the host knows which files it may read. The file-access mechanics (path
validation, the policy decision on the real path of the open file, the regular-file check, open and bounded read,
callback mode, cache) are implemented and verified once in the core `Files` subsystem; this unit keeps what is specific
to OpenSCAD:
the search context, cycles and limits, decoding, naming, and wording. Doing all file access in one phase on the calling
thread keeps the evaluator pure and restartable (a
restart repeats no I/O and never calls the callback again) and makes missing-file warnings precede any output.
The resolution policy and the file-access rules are original decisions of the CanvasNetScad dialect (see
*CanvasNetScad System Design*, Clean-Room Provenance); no OpenSCAD source or manual text was consulted.

The unit's behavior is specified by the `CanvasNetScad-ScadEvaluation-ScadFileResolver-*` requirements
(`Include`, `Use`, `Resolution`, `FileAccess`, `ResolverCallback`, `FileSystem`, `Cycles`, `AliasCycle`, `DepthLimit`,
`FileCountLimit`, `MissingFiles`, `NoBase`, `SyntaxErrors`, `SourceLimit`, and `Cancellation`) in
`docs/reqstream/canvas-net-scad/scad-evaluation/scad-file-resolver.yaml`.

#### Data Model

**`ScadSourceUnit`** holds the display name of the file (the name carried by its source locations), the
**expanded statements** (the file-scope statements with every `include` replaced, in place, by the included
file's own recursively expanded statements, keeping their original locations, with the directives removed), and
**`Uses`**, the libraries imported by the file or by any file it includes, in order of **last** use (a later
`use` of the same library moves it to the end). A unit is filled in by the resolver and is immutable in practice
afterwards. Library units may reference each other (libraries may `use` one another), so `Uses` can form a
cycle; the evaluator handles that. `FromProgram(program, name)` builds a unit without resolution (directives
dropped) for evaluating a program in isolation.

**Resolver state.** One instance per `Load` call, holding the effective `ScadOpenOptions`, the `ScadLimits`, the
`ScadEvaluationSink` (for missing-file warnings), the cancellation token, one core `FileReferenceResolver` (created
from the options: `BaseDirectory`, `LibraryPaths` as the search paths, `FileResolver`, `FileAccess` as the policy, and a
byte limit of four bytes per character of the source limit plus a byte-order mark), the per-file cache keyed by the
file's path (each distinct path is parsed once, because its display name, and so every location in it, depends on the
path), the library cache keyed by the file's identity (its real path, or its path when the real path is unknown), the
library work queue, and the counters
for inclusions and expanded statements. The caches are **per call**: nothing is shared across calls, so concurrent
evaluations of one document cannot influence each other.

**Search locations.** The base directory of the options and each library path, or, in resolver mode, the logical
paths handed to the callback, are where a relative path is looked up; they are search locations, not boundaries. A
policy that confines includes must list each of them among its roots
(`FileAccessPolicy.UnderRoots(baseDirectory, library1, ...)`).

#### Key Methods

##### `Load(ScadProgram main, string? mainName)`

Polls cancellation, creates the main unit, expands the main program's statements, and then expands the
registered libraries from a **work queue** (not recursively, so a long chain of libraries cannot deepen the
stack). The main file is the first entry of the include stack, so a file that includes the main file is a cycle.

##### Include semantics

`include <p>` is **textual inclusion**: the included file's top-level statements — assignments, definitions,
module instantiations, `echo`, and everything else — replace the directive and keep their own source
locations (so a diagnostic names the included file). Nested includes are expanded recursively, with paths
resolved relative to the *including* file. A file included several times is **expanded each time but read and
parsed once** (a missing file is remembered too, so the callback sees each candidate path at most once). The
`use` directives found in an included file are collected into the `Uses` of the including file.

##### Use semantics

`use <p>` loads the file as its **own** `ScadSourceUnit` with its own root scope; it is not expanded into the
including file. The library's own includes are expanded inside the library, and the libraries it uses are
recorded in the library's own `Uses`, private to it. A library is loaded **once** per resolved file (by real path, so
a library reached again through a link is the same library);
the cache entry is registered before the library is expanded, so libraries that use each other (or themselves)
terminate. What a library contributes at evaluation time is described in *ScadEvaluator Unit Design* (the
imports semantics).

##### Resolution policy

The environment is never consulted: `OPENSCADPATH` and all other environment variables are ignored. For path
text `p`, backslashes are first normalized to `/`; the candidates are, in order, **the directory of the
including file**, then **each library path**, in order; an absolute path (or a drive path on Windows) names one
candidate. The base directory comes from the open options or, for
a document opened from a file, is the folder of that file; a document parsed from a string or a stream has
none, so it needs a library path or a resolver to use `include` or `use`. Two spellings of one path (for
example `a/../b.scad` and `b.scad`) are one file; file-name case is significant on Linux and insensitive on
Windows and macOS (the platform comparer is used for the file keys and the root checks).

- **File-system mode** (no `FileResolver`): `..`, absolute and drive paths and symbolic links or junctions are
  followed; whether the file they reach may be read is decided by `ScadOpenOptions.FileAccess`, which the core engine
  asks about the **real path of the opened file** before a byte is read (the policy, the fail-closed
  `RealPathUnavailable` rule and the chain origin are specified at the core units: *FileReferenceResolver Unit Design*
  and *FileAccessPolicy Unit Design*). Because the decision is made on the open handle, a directory swapped for a link
  after any earlier check cannot redirect the read. The default `AllowAll` reads every regular local file;
  `FileAccessPolicy.Combine(FileAccessPolicy.UnderRoots(...), FileAccessPolicy.NoSymlinks)` restores the confinement
  of earlier versions. A denial raises `Include file '…' was denied by the file-access policy '<name>': <reason>`, and a
  restrictive policy that cannot learn the real path raises `Include file '…' cannot be checked: its real path cannot be
  determined on this system, so the file-access policy '<name>' cannot be applied`; the shown name is the path relative
  to the base directory when the file is under it, otherwise the path as written, never a host directory the author did
  not write. A **directory in place of a file** is a located `Include file '…' is not a regular file` error, and any
  file that exists but cannot be opened is a located `Include file '…' cannot be read` error, never a silently missing
  file; a dangling link is a missing file. **Residual risk (documented, accepted):** hard links cannot be told from the
  file itself; a host that confines includes must keep hard links to outside files out of its roots. Files are opened
  read-only with shared access. The bytes the engine returns are decoded by
  `ScadDocument` with the shared bounded rules (UTF-8 with byte-order mark detection, at most 4,194,304 characters).
- **Resolver mode** (`FileResolver` supplied): **no file-system access at all, and no policy.** Each candidate is a
  normalized **logical path** (forward slashes, no leading `/`, `..` collapsed) handed to the callback; the first
  non-null stream wins; the engine reads it with its bounded reader and then disposes of it. Library paths
  are used as logical prefixes; entries that
  are not valid logical paths (rooted, a colon, `..` escaping, control characters) are silently ignored; the
  base directory plays no role. An absolute or drive path and `..` above the logical root are errors in this mode. An
  exception thrown by the callback (or by its stream) is a located
  `Include file '…' cannot be read` error, without the callback's own text; a cancellation raised by the callback
  passes through unchanged.
- **Never-allowed paths** — an empty path, a control character (including NUL, and C1 characters), a network path
  (UNC, `//host`), a device path, an alternate data stream or another stray colon — are refused under every policy
  before anything is touched: `Include path 'p' is not allowed: <reason>`. In resolver mode the refusal is raised
  **before** the callback is asked, so the callback only ever sees normalized logical paths. A configured base directory
  or library path that is not a valid path is a located
  `A configured directory (BaseDirectory or LibraryPaths) is not a valid path` error. `Translate` maps every one of
  the eleven `FileReferenceFailureKind` values, and every located error keeps the `FileReferenceException` as its
  `InnerException`.
- **Display names** of loaded files are the logical path (resolver mode), otherwise the path relative to the base
  directory with `/`, with leading `..` segments for a file outside it (`../shared/lib.scad`), and the file name alone
  when there is no base directory or the file is on another drive. A source location therefore never names a host
  directory, also when a file-access denial is raised inside such a file. The name of a refused file in a message is
  the path relative to the base directory when the file is under it, and otherwise the reference as written.

##### Limits

- **Depth**: nesting of `include` deeper than `MaxIncludeDepth` (default 16, at most 64) →
  `Include nesting too deep (limit N)`. Expansion recursion is bounded by this limit, so it is trivially
  stack-safe even on a small stack.
- **Cycles**: a file already on the active include stack → `Include cycle: a → b → a` (with the arrows
  U+2192 and the chain of display names). A file is on the stack when its path or its real path matches an entry, so
  a file reached again through a link or another spelling is a cycle; the main file opened by path keeps its lexical
  key, so an alias of the main file is caught one include later. A *diamond* (one file included along two paths) is
  not a cycle.
- **File count**: the total number of resolved inclusions plus each distinct library loaded exceeding
  `MaxIncludedFiles` → `Included file limit exceeded (limit N)`; this stops a diamond blow-up.
- **Expanded statements**: the total number of statements produced by include expansion exceeding
  `MaxInstances` → `Included statement limit exceeded (limit N)`. Repeated inclusion copies statement
  references, and `MaxIncludedFiles` times the file size could otherwise exhaust memory in phase A, before
  any step accounting exists.
- **Source size**: each file at most 4,194,304 characters (`InvalidDataException`).
- **Cancellation**: polled at entry, between files, and at each library dequeue.

#### Error Handling

- **Warning**: a file that cannot be found (in any candidate; a dangling link included) is `Can't open include file
  'p'` — the same
  text for `include` and `use` — located at the directive; the directive is dropped, and no library unit is
  created for a missing `use`. The warning carries the code `ScadDiagnosticCodes.IncludeNotFound`
  (`ScadDiagnostic.Code`), so callers can recognize it without matching the message text.
- **`ScadEvaluationException`** (located at the directive, with the `FileReferenceException` as its inner exception
  for a file refusal): never-allowed paths, a denial of the file-access policy, a real path a restrictive policy cannot
  determine, a file that is not a regular file or cannot be read, and an invalid configured directory; cycles, the
  depth, count, and
  statement limits, and `Cannot resolve 'p': the document has no base directory, library path or file resolver`
  when a directive is found and there is nowhere to look.
- **`ScadSyntaxException`** — a syntax error in an included or used file propagates unchanged; its location
  names that file (the parser is called with the file's display name).
- **`InvalidDataException`** — a file longer than 4,194,304 characters (also when the engine's byte bound is hit first).
- **`OperationCanceledException`** — never wrapped.
- The parser's own stack-safety fallback applies to each included file (`ScadParser.Parse` has its own gate);
  the parser's gate and the evaluator's gate are never held at the same time, because phase A finishes before
  phase B starts, so there is no lock-ordering hazard.

**Behavior change from the removed folder sandbox.** Moving from the former core `SandboxedFileResolver` to
`FileReferenceResolver` changed the default: includes are no longer confined to the base directory and library paths,
`..`, absolute paths and links are followed under the default `AllowAll` policy, and a host restores the confinement
with `FileAccessPolicy.Combine(FileAccessPolicy.UnderRoots(...), FileAccessPolicy.NoSymlinks)`. A dangling link is a
missing file (a warning) rather than a link error, a directory in place of a file is `is not a regular file`, every
located file error keeps the core refusal as its inner exception, and cycles and the library cache compare real paths. A
C1 control character, a failing callback, and an invalid configured directory stay located errors, files are opened with
shared access, and the open (not an existence check) decides missing versus unreadable.

#### Dependencies

- **`FileReferenceResolver`**, **`FileReferenceOptions`**, **`FileReference`**, **`FileReferenceException`**,
  **`FileReferenceFailureKind`**, and **`FileAccessPolicy`** — the public types of the core `Files` subsystem that
  perform all file access.
- **`ScadOpenOptions`** (the `ScadDocument` unit) — `BaseDirectory`, `LibraryPaths`, `FileResolver`, `FileAccess`.
- **`ScadDocument.DecodeBounded`** — the shared bounded UTF-8 decoder (internal and static).
- **`ScadLanguage` subsystem** — `ScadParser.Parse(string, string?)` and the syntax tree (`ScadProgram`,
  `ScadDirectiveStatement`).
- **`ScadEvaluationSink`** — receives the missing-file warnings. **`ScadLimits`** — the limits.
- **.NET base class library** — `System.IO` (`Path`, `MemoryStream`), and `System.Collections.Generic`.

#### Callers

`ScadEvaluator.Evaluate(ScadDocument, …)` is the only production caller: it creates a resolver over the
document's `Options`, `Program`, and `SourceName` on the calling thread before the evaluation pass. The tests
in `test/DemaConsulting.CanvasNet.Scad.Tests/Evaluation/ScadFileResolver*Tests.cs` call `Load` directly through
`InternalsVisibleTo`, using the in-memory `ScadVirtualFiles` resolver (which records every path requested, so a
test can assert that no other path is ever asked for) and, for file-system tests, a per-test temporary
directory (`ScadTempDirectory`). The file-access mechanics (the policy decision on the open handle, the fail-closed
real-path rule, the open rules) are verified on every platform at the core unit through its internal open seams;
this unit's tests prove the wording, location and inner exception of each refusal (`Translate`) and, with real links
(a junction, which needs no privilege on Windows, or a symbolic link, whose tests skip themselves where the host does
not permit creating one), that the default policy follows a link, `NoSymlinks` and `UnderRoots` deny it as a located
error,
a dangling link is missing, and an include cycle through a link is found by real path.

#### Resolver Mode

`ScadOpenOptions.Resources` (a FileScope `IResourceResolver`) with `Referrer` (the logical location of the main
document) is the third way to find files, next to the base directory with library paths and the callback. The engine is
created with `FileReferenceOptions { Resources, Referrer }`, so a relative `include` or `use` is looked up in the folder of
the file that contains it, starting at the referrer, and the resolver decides what may be read; the core engine rejects
the combination with the other options with `ArgumentException` (`CanvasNet-Files-FileReferenceResolver-Resources`).
File keys are logical locations (`IsLogical` covers the callback and the resolver), so display names, include stacks
and cycle detection use them directly; the key of the main document is the referrer's path, so a file that includes it
is a cycle. The identity of a loaded file is `FileReference.Identity`, the same value in every mode. A refusal is
translated as in the other modes, with the `FileReferenceException` (and its `Fault`) as the inner exception.
`ScadDocument.Open(path)` uses the folder of the path as the base directory only without `Resources`.
