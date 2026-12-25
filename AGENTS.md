# Project Overview

- **project-name**: `CanvasNet`
- **organization**: `DEMA Consulting`
- **project-tagline**: `Canvas rendering library for .NET`
- **description**: CanvasNet is a family of .NET libraries and a command-line tool built around a span-based 32-bit
  RGBA canvas: image codecs (PNG, JPEG, JPEG 2000, TIFF, BMP, GIF), TrueType text, and vector drawing in the core,
  with packages that render SVG, PDF, PowerPoint (with charts), Visio, OpenSCAD 3D models, Vega-Lite charts,
  Mermaid and PlantUML diagrams, and MathML equations onto it, a viewer that loads any of them, and the `canvasnet`
  tool that drives them all.
- **languages**: `C#`
- **technologies**: `.NET` (libraries and tool: net10.0, net11.0),
  System.Numerics.Tensors
- **packages**: `DemaConsulting.CanvasNet`, `DemaConsulting.CanvasNet.{Name}` for Charts, Layout, MathMl, Mermaid, Pdf,
  PlantUml, Pptx, Render3D, Scad, Svg, VegaLite, Viewer, and Vsdx; `DemaConsulting.CanvasNet.Tool` → `canvasnet`
- **dotnet**: libraries and tool `net10.0;net11.0` (.NET 10 or later); the tool also sets `RollForward`
  `LatestMajor`
- **tests**: `xUnit v3`, `Microsoft.Testing.Platform`, one `test/DemaConsulting.CanvasNet.{Name}.Tests` project per
  source project, `{Unit}Tests.cs` (split as `{Unit}Tests.{Topic}.cs`); `[Trait("Category", "Platform")]` marks
  the Platform subset
- **naming**: `{System}-{Subsystem|Unit}-{Feature}` (e.g. `CanvasNetCharts-ChartModel-ChartConstruction`; OTS
  `CanvasNet-OTS-{Tool}`); `{Class}_{Method}_{Scenario}_{Result}`
- **self-hosted-tool**: `canvasnet` is built in this repository and is not pinned in `.config/dotnet-tools.json`; run
  its fresh build with `dotnet run --project src/DemaConsulting.CanvasNet.Tool --framework net10.0 --`, and wherever
  shared files (such as the `canvasnet` skill) say `dotnet canvasnet` or that it is pinned, run that command instead;
  never add it to the manifest (CI installs the tool from the package of the build job for the Pandoc filter test,
  the README image check, and `docs/user_guide/render-pictures.ps1`)

# Project Structure

```text
├── docs/
│   ├── build_notes/
│   ├── code_quality/
│   ├── code_review_plan/
│   ├── code_review_report/
│   ├── design/
│   ├── requirements_doc/
│   ├── requirements_report/
│   ├── reqstream/
│   ├── sysml2/
│   ├── theme/
│   ├── user_guide/
│   └── verification/
├── scripts/
├── src/
│   ├── DemaConsulting.CanvasNet/
│   ├── DemaConsulting.CanvasNet.Charts/
│   ├── DemaConsulting.CanvasNet.Layout/
│   ├── DemaConsulting.CanvasNet.MathMl/
│   ├── DemaConsulting.CanvasNet.Mermaid/
│   ├── DemaConsulting.CanvasNet.Pdf/
│   ├── DemaConsulting.CanvasNet.PlantUml/
│   ├── DemaConsulting.CanvasNet.Pptx/
│   ├── DemaConsulting.CanvasNet.Render3D/
│   ├── DemaConsulting.CanvasNet.Scad/
│   ├── DemaConsulting.CanvasNet.Svg/
│   ├── DemaConsulting.CanvasNet.Tool/
│   ├── DemaConsulting.CanvasNet.VegaLite/
│   ├── DemaConsulting.CanvasNet.Viewer/
│   └── DemaConsulting.CanvasNet.Vsdx/
├── test/
│   └── DemaConsulting.CanvasNet.{Name}.Tests/ (one per source project; the core is DemaConsulting.CanvasNet.Tests)
└── tools/
    └── DemaConsulting.CanvasNet.VegaLite.Benchmarks/
```

# Language and Spelling (ALL Agents)

Always use **US English** spelling in all output (code, comments, documentation,
commit messages, and reports).

# Reference Template

This repository follows a reference template for structure and file conventions.

- **template-url**: `https://github.com/demaconsulting/Agents/raw/refs/heads/template`
- **Repository map**: `{template-url}/repository-map.md`
- **Template files**: `{template-url}/{file-path}` for files described in the map; `AGENTS.md`, `.github/`, and
  `scripts/` come from the Agents release zip instead

# Codebase Navigation (ALL Agents)

When working with source code, design, or requirements artifacts, query the SysML2
architecture model under `docs/sysml2/` first (see the `sysml2tools-query` skill) to
understand software structure, purpose, and relationships. Fall back to
`docs/design/introduction.md` for the human-facing narrative, folder layout, and
companion artifact locations, and use it as the primary map when the model doesn't
yet cover something.

# Key Configuration Files

- **`.config/dotnet-tools.json`** - Local tool manifest for Continuous Compliance tools
- **`.editorconfig`** - Code formatting rules
- **`.clang-format`** - C/C++ formatting (if applicable)
- **`.textlint.yaml`** - Spell-check configuration and technical term dictionary (TextLint)
- **`.lintmark.yaml`** - Markdown formatting rules (LintMark)
- **`.yamllint.yaml`** - YAML lint rules (`dotnet yamllint`; see `dotnet yamllint help`)
- **`.reviewmark.yaml`** - File review definitions and tracking
- **`nuget.config`** - NuGet package sources (if .NET)
- **`requirements.yaml`** - Root requirements file with includes
- **`docs/sysml2/`** - SysML2 architecture model; authoritative source for software structure
- **`fix.ps1`** - Applies the auto-fixers (dotnet format, LintMark, YAML); a fixer run always exits 0.
  Requires a scope; see `pwsh ./fix.ps1 -Help`.
- **`build.ps1`** - Builds the solution and runs the tests. Requires a scope (`-All` is the full build);
  see `pwsh ./build.ps1 -Help`.
- **`lint.ps1`** - Runs the lint checks (`-All` is the CI merge gate). Requires a scope; see
  `pwsh ./lint.ps1 -Help`.
- **`AGENT-NOTES.md`** - Facts agents discovered in this repository; the orchestrator agent alone manages its entries
  (template-sync may only create the file or restore missing section headings).
- **`scripts/ProjectScripts.psm1`** - PowerShell module with the scoping logic the three scripts share.
  Delivered by the Agents release zip and shared verbatim across repositories: never edit it here
  (see *Project Scripts*).

# Standards Application (ALL Agents Must Follow)

Before any work, read and apply the relevant standards from `.github/standards/` per this matrix:

- **Any code**: `coding-principles.md`
- **C# code**: `coding-principles.md`, `csharp-language.md`
- **C++ code**: `coding-principles.md`, `cpp-language.md`
- **Any tests**: `testing-principles.md`
- **C# tests**: `testing-principles.md`, `csharp-testing.md`
- **C++ tests**: `testing-principles.md`, `cpp-testing.md`
- **Requirements**: `requirements-principles.md`, `software-items.md`, `reqstream-usage.md`
- **Design docs**: `software-items.md`, `design-documentation.md`, `technical-documentation.md`
- **Verification docs**: `software-items.md`, `verification-documentation.md`, `technical-documentation.md`
- **Review configuration**: `software-items.md`, `reviewmark-usage.md`
- **Software structure**: `sysml2-modeling.md`
- **Any documentation**: `technical-documentation.md`
- **Diagrams in documentation**: `diagram-documentation.md` (and the `canvasnet` skill for tooling)
- **Reading PDF or Office documents**: the `docdown` skill
- **Producing or restyling PDF documents** (`printmark.yaml`, themes, cover, TOC, PM diagnostics): the `printmark` skill
  (and `technical-documentation.md` for the document structure)
- **Project scripts** (changing `build.ps1`, `lint.ps1`, `fix.ps1`, or `scripts/`): `project-scripts.md`

Load only the standards your task needs.

# Repository-Specific Standards Exceptions

The files in `.github/standards/` and `.github/skills/` are shared verbatim across repositories. This repository
applies these accepted exceptions and additions on top of them:

## No Wall-Clock Dependence in Tests (`testing-principles.md`, `csharp-testing.md`)

Tests run on shared machines that are often heavily loaded (many agents build and test at once), so a test must
pass or fail the same way however fast or busy the machine is:

- Do not assert on elapsed time (`Stopwatch`, `DateTime.UtcNow` differences, "generous" limits, hang guards) and do
  not set per-test timeouts. A genuine hang is caught by the CI job, not by a per-test clock.
- Do not use timers, sleeps, or delays (`CancelAfter`, `Thread.Sleep`, `Task.Delay`, timed `Wait`/`Join`) to make
  something happen at the right moment. Trigger it deterministically from inside the work (for example cancel when
  a known callback, echo, or step is reached), or use a pre-canceled token.
- Prove bounds with deterministic measures instead: the specific limit error, steps or items charged, allocated
  bytes, or the absence of further work after a cancellation point. Asserting these resource measures (allocated
  bytes, step, item, or work counts, limit errors) is allowed even where the shared rules favor observable behavior.
- Parity tests that compare checked-in documentation (the user guides) with the help cards, and byte-identity
  checks of generated checked-in files (the Pandoc shim), are allowed: they keep documentation and code from
  drifting apart.
- Performance is measured by profiling and benchmarks (`tools/`), never by unit tests.

## Public API Baselines (`csharp-language.md`)

Every library under `src/` (not the `canvasnet` tool) lists its public API in `PublicAPI.Shipped.txt` and
`PublicAPI.Unshipped.txt` beside the project file; `Microsoft.CodeAnalysis.PublicApiAnalyzers` fails the build (warnings
are errors) on any public or protected member that is missing from them (`RS0016`) or stale (`RS0017`):

- A change of the public API (adding, removing, renaming, or changing the signature of a public or protected type or
  member) must come with the matching edit of `PublicAPI.Unshipped.txt` in the same commit. Never suppress `RS0016` or
  `RS0017`, and never make a type public only to satisfy a test (use `InternalsVisibleTo`).
- Take the exact line from the `RS0016` warning (or the IDE quick fix) rather than writing it by hand; keep the file
  sorted case-insensitively under the `#nullable enable` header.
- The baselines move from `PublicAPI.Unshipped.txt` to `PublicAPI.Shipped.txt` only when a release is cut. See
  *Public API Baseline* in `CONTRIBUTING.md` and *Public API Baselines* in `docs/design/introduction.md`.

# Agent Delegation Guidelines

Handle simple tasks directly; delegate to specialized agents only for:

- **Pre-PR lint cleanup** (fix all lint issues before pull request) → Call the lint-fix agent
- **Scoped fixes with no new user-visible behavior** (PR review comments, doc
  corrections, known bug fixes with defined root cause) → Call the developer agent
- **Light quality checking** (basic validation) → Call the quality agent
- **Any change introducing new user-visible behavior** (features, enhancements,
  new commands or options) → Call the implementation agent
- **Formal bug resolution** (complex debugging, unknown root cause) → Call the implementation agent
- **Formal reviews** (compliance verification, detailed analysis) → Call the formal-review agent
- **Structural audit**: (repository layout vs. template) → Call the template-sync agent
- **Implementation planning only** (review a plan before committing to implementation) → Call the planning agent

# Agent Reporting (Specialized Agents Must Follow)

Specialized agents MUST generate a completion report:

1. Save to `.agent-logs/{agent-name}-{subject}-{unique-id}.md`
   where `{subject}` is a kebab-case task summary (max 5 words) and
   `{unique-id}` is a short unique suffix (e.g., 8-char hex or timestamp)
2. Start with `**Result**: (SUCCEEDED|FAILED|INCOMPLETE)` as the first metadata field
3. Include the agent-specific report sections defined in each agent's prompt
4. Return the summary to the caller, naming any surprise that cost effort (tool quirk, false positive, or a gap in
   the agents or standards) so the orchestrator can record it

Result semantics for orchestrator decision-making:

- **SUCCEEDED**: Work completed and all quality gates applicable to that agent's scope met
- **FAILED**: Work could not be completed or quality gates not met
- **INCOMPLETE**: Work cannot proceed without information only the user can
  provide (implementation, planning, and template-sync agents)

# Formatting (After Making Changes)

After making changes, run the auto-fix pass. It **always exits 0**; do not respond to its output.

```pwsh
pwsh ./fix.ps1 -Changed   # during development: only the fixers for the changed file types
pwsh ./fix.ps1 -All       # everything; run before the pull request
```

Full lint compliance is a **pre-PR step**: invoke the lint-fix agent once before the pull request.

## CI Quality Tools

CI runs `lint.ps1 -All` which checks: lintmark, textlint, yamllint, dotnet format,
reqstream, versionmark, reviewmark, and sysml2tools.

# Efficient Validation (ALL Agents)

Full `build.ps1 -All` and `lint.ps1 -All` runs can take many minutes: run them once, not after every edit.

- **While iterating**, use `-Changed` (or `build.ps1 -Project`, `lint.ps1`/`fix.ps1 -Check`) so only
  the affected work runs; add `-DryRun` to see the selection without running anything
- **Before handing back**, run the full gates your agent requires once (`build.ps1 -All`,
  `lint.ps1 -All`); re-run them only if you change files after they pass
- **Documentation-only changes** need no build
- Scripts and DEMA tools are self-describing: run a script with no arguments (e.g. `pwsh ./build.ps1`) for its
  options, and `dotnet <tool> --help` / `dotnet <tool> help <topic>` before reading tool source; never guess
- Never report a targeted check as the full gate - state which full gates ran in your report

# Scoped Validation (ALL Agents Must Follow)

The solution has fifteen source projects and fifteen test projects, so scope matters here. `-DryRun` also
tells you which test projects a change affects.

- **Documentation-only changes** (`docs/`, `README.md`, agent files) need no build or test run
  (`build.ps1 -Changed` reports nothing to build); run `pwsh ./fix.ps1 -Changed` and `pwsh ./lint.ps1 -Changed`,
  then `pwsh ./lint.ps1 -All` before the pull request.
- **Changes that affect everything** (solution file, project files, `global.json`, `.editorconfig`, package
  or build configuration, `build.ps1`, `scripts/ProjectScripts.psm1`) make `build.ps1 -Changed` fall back to
  the full build.
- **Keep `$RuntimeReads` in `build.ps1` in step.** Repository files that tests read at run time (the user
  guides the help-card parity tests compare, and the checked-in Pandoc shim) select their test projects
  through that map; update it when a test starts reading another repository file.

# Scope Discipline (ALL Agents Must Follow)

- Never read, lint, or modify files in a `generated/` folder (build outputs)
- Modify only files the task requires; list them before changing anything and justify any file outside that list
- No speculative refactoring or drive-by fixes: report pre-existing issues in files you are not modifying

# Right-Sized Work (ALL Agents)

Work in steps, one pull request each unless the user combines them. A step is one coherent capability that can be tried,
reviewed and accepted alone (never a layer, file, or chore), built and verified in one agent pass: typically a few
hundred to a few thousand changed lines including tests and docs; at most one subsystem of new design. Merge steps
whose process (planning, gates, review) outlasts their work or that are not usable alone; split only steps too big for
one pass or mixing independent capabilities. A YAML linter is 2-4 steps (parser + rule engine + first rules + CLI;
remaining rules; fix/format mode; config compatibility and docs), not 20; a multi-user GUI operating system is dozens.

# Protected Configuration Files

Modify these only when the task requires it, preserving the design intent documented in their header comments:

- `.reviewmark.yaml`, `.textlint.yaml`, `.editorconfig`
- `.lintmark.yaml`, `.yamllint.yaml`
- `requirements.yaml`

# Project Scripts

`build.ps1`, `lint.ps1`, and `fix.ps1` belong to the project: extend them as it grows. Add project-specific
steps, update tool versions, and add optional parameters that focus a run (for example one library in a
multi-library repository, or headless tests without GUI automation). Two rules keep them trustworthy:

- No arguments must still print the usage and exit 1, and `-All` must still do the script's full job (CI and the
  agents rely on that); slow or environment-dependent test tiers may be opt-in switches of `build.ps1`.
- Never remove or weaken a check to make lint or tests pass.

The shared scoping logic lives in `scripts/ProjectScripts.psm1`, delivered by the Agents release zip (extracted into the
repository root; source of truth: `src/scripts/ProjectScripts.psm1` in the Agents repository) and byte-identical to
that copy: never edit it in a repository. Repository-specific behavior belongs in the scripts' `[PROJECT-SPECIFIC]`
blocks (here the `$RuntimeReads` map in `build.ps1`). See `project-scripts.md`.

# Continuous Compliance Overview

This repository follows the [Continuous Compliance](https://github.com/demaconsulting/ContinuousCompliance)
approach. Tools: **ReqStream** (requirements traceability), **ReviewMark** (file review enforcement),
**BuildMark** (tool versions), **VersionMark** (version tracking).
