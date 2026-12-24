# Contributing to CanvasNet

Thank you for your interest in contributing to CanvasNet! We welcome contributions from the community and
appreciate your help in making this project better.

## Code of Conduct

This project adheres to a [Code of Conduct][code-of-conduct]. By participating, you are expected to uphold this code.
Please report unacceptable behavior through GitHub.

## How to Contribute

### Reporting Bugs

If you find a bug, please create an issue on GitHub with the following information:

- **Description**: Clear description of the bug
- **Steps to Reproduce**: Detailed steps to reproduce the issue
- **Expected Behavior**: What you expected to happen
- **Actual Behavior**: What actually happened
- **Environment**: Operating system, .NET version, CanvasNet version
- **Logs**: Any relevant error messages or logs

### Suggesting Features

We welcome feature suggestions! Please create an issue on GitHub with:

- **Feature Description**: Clear description of the proposed feature
- **Use Case**: Why this feature would be useful
- **Proposed Solution**: Your ideas on how to implement it (optional)
- **Alternatives**: Any alternative solutions you've considered (optional)

### Submitting Pull Requests

We follow a standard GitHub workflow for contributions:

1. **Fork** the repository
2. **Clone** your fork locally
3. **Create a branch** for your changes (`git checkout -b feature/my-feature`)
4. **Make your changes** following our coding standards
5. **Test your changes** thoroughly
6. **Commit your changes** with clear commit messages
7. **Push** to your fork
8. **Create a Pull Request** to the main repository

## Development Setup

### Prerequisites

- [.NET SDK][dotnet-download] 11.0 (required to build every target framework)
- .NET 10.0 runtime (or SDK) to run the tests on every .NET target (the libraries and the `canvasnet` tool
  target `net10.0` and `net11.0`)
- Git
- A code editor (Visual Studio, VS Code, or Rider recommended)

### Getting Started

1. Clone the repository:

   ```bash
   git clone https://github.com/demaconsulting/CanvasNet.git
   cd CanvasNet
   ```

2. Restore dependencies:

   ```bash
   dotnet tool restore
   dotnet restore
   ```

3. Build the project:

   ```bash
   dotnet build --configuration Release
   ```

4. Run unit tests:

   ```bash
   dotnet test --configuration Release
   ```

The build, the tests, the linters, and every CI job need only the .NET SDK and the local tools of
`.config/dotnet-tools.json`; no Python, Node.js, or npm.

### Maintainer Tools (Not Used by CI)

A few developer scripts regenerate reference data and documentation pictures by hand. CI never runs them, and nothing
else in the repository depends on them:

- **Reference oracles (Node.js 20 or later and npm)**: `package.json` pins `mermaid` and `@mermaid-js/mermaid-cli`
  (with its headless Chrome) for the scripts in `tools/visual-diff/`, which draw the reference pictures and generate the
  Mermaid test vectors and layout goldens and the MathML reference layouts that the tests compare against, and which
  compare CanvasNet with Vega-Lite and Mermaid visually. Run `npm install` in the repository root once before using
  them; see `tools/README.md` and `tools/visual-diff/README.md`.
- **Documentation picture inputs (Python 3)**: `docs/images/hero/make-drawing.py` (standard library only) and
  `docs/images/showcase/make-slide.py` (needs `python-pptx`) regenerate the Visio and PowerPoint inputs of the README
  pictures; see `docs/images/README.md`.

## Coding Standards

### General Guidelines

- Follow the [C# Coding Conventions][csharp-conventions]
- Use clear, descriptive names for variables, methods, and classes
- Write XML documentation comments for all public, internal, and private members
- Keep methods focused and single-purpose
- Write tests for new functionality

### Code Style

This project enforces code style through `.editorconfig`. Key requirements:

- **Indentation**: 4 spaces for C#, 2 spaces for YAML/JSON/XML
- **Line Endings**: LF (Unix-style)
- **Encoding**: UTF-8
- **Namespaces**: Use file-scoped namespace declarations
- **Braces**: Required for all control statements
- **Naming Conventions**:
  - Interfaces: `IInterfaceName`
  - Classes/Structs/Enums: `PascalCase`
  - Methods/Properties: `PascalCase`
  - Parameters/Local Variables: `camelCase`

### XML Documentation

All members require XML documentation with proper indentation:

```csharp
/// <summary>
///     Brief description of what this does.
/// </summary>
/// <param name="parameter">Description of the parameter.</param>
/// <returns>Description of the return value.</returns>
public int ExampleMethod(string parameter)
{
    // Implementation
}
```

Note the spaces after `///` for proper indentation in summary blocks.

### Public API Baseline

Every library under `src/` (all except the `canvasnet` tool, which is an executable that nothing references) has a
public API baseline: `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt` next to its project file, checked by
`Microsoft.CodeAnalysis.PublicApiAnalyzers`. With warnings as errors, a public or protected type or member that is
missing from the baseline (`RS0016`), or listed there but no longer public (`RS0017`), fails the build, so a change of
the public API is always a deliberate edit of the baseline that shows up in review.

- `PublicAPI.Shipped.txt` is the API of the last release. It is never edited by hand except at a release.
- `PublicAPI.Unshipped.txt` is the API added or changed since the last release. Add a line for a new public member,
  delete the line of a removed one, and replace the line of a changed one (a changed signature is a removal plus an
  addition). Until the first stable release the whole API is in the unshipped file.
- To get the exact lines, build the project: each `RS0016` warning names the symbol, and the IDE quick fix
  ("Add to public API baseline files") writes the line in the right format. Keep each file sorted case-insensitively
  and start it with `#nullable enable`.
- The two target frameworks (`net10.0`, `net11.0`) share one baseline, because the public API does not differ between
  them. If an API ever has to differ by target framework, use `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt`
  in per-framework subfolders wired with `Condition="'$(TargetFramework)' == '...'"` instead.
- At a release, move the contents of `PublicAPI.Unshipped.txt` into `PublicAPI.Shipped.txt` (keeping the sort order)
  and leave `PublicAPI.Unshipped.txt` with only the `#nullable enable` line. A line removed after a release is written
  in `PublicAPI.Unshipped.txt` as `*REMOVED*` followed by the original line.
- Do not suppress `RS0016` or `RS0017`. The overload-ambiguity rules `RS0026` and `RS0027` are suppressed once for all
  libraries in `src/Directory.Build.props`, because the helpers deliberately default trailing arguments to null and
  the baseline already makes every signature change visible.

## Testing Guidelines

### Test Framework

We use MSTest v4 for unit and integration tests.

### Test Naming Convention

Use the pattern: `ClassName_MethodUnderTest_Scenario_ExpectedBehavior`

Examples:

- `Program_Main_NoArguments_ReturnsSuccess`
- `Context_Create_WithInvalidFlag_ThrowsArgumentException`
- `Validation_Run_AllTests_ReturnsSuccess`

### Writing Tests

- Write tests that are clear and focused
- Use modern MSTest v4 assertions:
  - `Assert.HasCount(expectedCount, collection)`
  - `Assert.IsEmpty(collection)`
  - `Assert.DoesNotContain(item, collection)`
- Always clean up resources (use `try/finally` for console redirection)
- Link tests to requirements in `requirements.yaml` when applicable

### Running Tests

#### Unit Tests

```bash
# Run all unit tests
dotnet test --configuration Release

# Run specific unit test
dotnet test --filter "FullyQualifiedName~YourTestName"

# Run with coverage
dotnet test --collect "XPlat Code Coverage"
```

#### Platform Subset

The CI build runs the full suite on .NET 10 (LTS) on Windows, Linux, and macOS, and only the Platform subset on
.NET 11 (STS): the tests tagged `[Trait("Category", "Platform")]`. The subset holds every test that a
framework-filtered platform requirement cites (`net11.0@TestName` in a `platform-requirements.yaml`) and a few fast
exact-pixel render tests of each package, which catch floating-point differences between the runtimes. The
release build and the weekly scheduled build run the full suite on every framework. To run the subset of one
framework after a Release build:

```bash
dotnet test --test-modules "test/*/bin/Release/net11.0/*.Tests.dll" --filter-trait "Category=Platform"
```

When a platform requirement cites a new test with a framework filter, tag the test `Platform`. Keep limit and
budget tests out of the subset. Each test project needs at least one `Platform` test, because a test module that
runs no test fails the CI step.

#### Fuzz Testing

The decoders and parsers are also fuzz tested (SharpFuzz and libFuzzer) with six targets: `codecs`, `svg`, `office`,
`fonts`, `pdf`, and `tex`. The harness is in `fuzz/`, outside the solution, so the normal build never builds it; what
the normal build does run is the replay of every committed seed (`Fuzz/FuzzCorpusReplayTests.cs` in six test projects),
so a defect that the fuzzer found once cannot return.

```bash
pwsh ./fuzz/run.ps1 -Help                            # the guardrails and every option
pwsh ./fuzz/run.ps1 -Target svg -MaxTotalTime 30     # ONE target, for 30 seconds
```

The script runs one target per call, with one job and one worker, a 2 GiB memory limit, a 10-second limit per input,
and, because the machine is usually shared, Idle priority on one core (`nice -n 19 taskset -c 0` on Linux). Do not run
it at the same time as a build or a test run. A weekly workflow (`.github/workflows/fuzz.yaml`) runs longer; it does
not run on pull requests. When the fuzzer finds a defect, keep the input and follow the triage steps in
[`fuzz/README.md`](fuzz/README.md): the minimized input becomes `fuzz/corpus/{target}/regression-{description}.seed`
together with a unit test for the fix.

## Documentation

### Markdown Guidelines

All markdown files must follow these rules (enforced by LintMark, `dotnet lintmark`):

- Maximum line length: 120 characters
- Use ATX-style headers (`# Header`)
- Lists must be surrounded by blank lines
- Use reference-style links: `[text][ref]` with `[ref]: url` at document end
- **Exceptions**:
  - `README.md` uses absolute URLs (it's included in the NuGet package)
  - AI agent markdown files (`.github/agents/*.agent.md`) use inline links
    `[text](url)` so URLs are visible in agent context

### Spell Checking

All files are spell-checked using TextLint (`dotnet textlint`). **Never** add a word to the `.textlint.yaml` word list
in order to silence a spell-checking failure. Doing so defeats the purpose of spell-checking and reduces the quality
of the repository.

- If TextLint flags a word that is **misspelled**, fix the spelling in the source file.
- If TextLint flags a word that is a **genuine technical term** (tool name, project identifier, etc.) and is spelled
  correctly, raise a **proposal** (e.g. comment in a pull request) explaining why the word should be added. The
  proposal must be reviewed and approved before the word is added to the list.

## Quality Checks

Before submitting a pull request, ensure all quality checks pass:

While developing, the scripts can limit themselves to what your change affects (compared with `origin/main`,
including uncommitted files). Each script requires a scope and prints its usage with `-Help`; run the full
`-All` checks below before submitting:

```pwsh
pwsh ./build.ps1 -Changed    # build and test only the affected test projects
pwsh ./fix.ps1 -Changed      # auto-fix only the changed file types
pwsh ./lint.ps1 -Changed     # run only the lint checks whose inputs changed
```

### 1. Build and Test

```bash
# Build the project
dotnet build --configuration Release

# Run unit tests
dotnet test --configuration Release
```

All tests must pass with zero warnings. The script equivalent is `pwsh ./build.ps1 -All`.

### 2. Linting

```pwsh
# After making changes: applies dotnet format, markdown (LintMark), and YAML fixes silently
pwsh ./fix.ps1 -All

# Before submitting a pull request: all linters must pass
pwsh ./lint.ps1 -All
```

### 3. Code Coverage

Maintain or improve code coverage. Use the `--collect "XPlat Code Coverage"` option when running tests.

## Commit Messages

Write clear, concise commit messages:

- Use present tense ("Add feature" not "Added feature")
- Use imperative mood ("Move cursor to..." not "Moves cursor to...")
- Limit first line to 72 characters
- Reference issues and pull requests when applicable

Examples:

- `Add support for custom report headers`
- `Fix crash when results file path is invalid`
- `Update documentation for --report-depth option`
- `Refactor argument parsing for better testability`

## Pull Request Process

1. **Update Documentation**: Update relevant documentation for your changes
2. **Add Tests**: Include tests that cover your changes
3. **Run Quality Checks**: Ensure all linters, tests, and builds pass
4. **Submit PR**: Create a pull request with a clear description
5. **Code Review**: Address feedback from maintainers
6. **Merge**: Once approved, a maintainer will merge your PR

### Pull Request Template

When creating a pull request, include:

- **Description**: What changes does this PR introduce?
- **Motivation**: Why are these changes needed?
- **Related Issues**: Link to any related issues
- **Testing**: How have you tested these changes?
- **Checklist**:
  - [ ] Tests added/updated
  - [ ] Documentation updated
  - [ ] All tests pass
  - [ ] Code follows style guidelines
  - [ ] No new warnings introduced

## Requirements Management

CanvasNet uses [DemaConsulting.ReqStream][reqstream] for requirements traceability:

- All requirements are defined in `requirements.yaml`
- Each requirement should be linked to test cases
- Run `dotnet reqstream` to generate requirements documentation
- Use the `--enforce` flag to ensure all requirements have test coverage

## Release Process

Releases are managed by project maintainers. The process includes:

1. Version bump in project files
2. Tag the release in Git
3. Build and test across all supported platforms
4. Publish NuGet package
5. Create GitHub release with artifacts and release notes

## Getting Help

- **Questions**: Use [GitHub Discussions][discussions]
- **Bugs**: Report via [GitHub Issues][issues]
- **Security**: See [SECURITY.md][security] for vulnerability reporting

## License

By contributing to CanvasNet, you agree that your contributions will be licensed under the MIT License.

Thank you for contributing to CanvasNet!

[code-of-conduct]: https://github.com/demaconsulting/CanvasNet/blob/main/CODE_OF_CONDUCT.md
[dotnet-download]: https://dotnet.microsoft.com/download
[csharp-conventions]: https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/coding-style/coding-conventions
[reqstream]: https://github.com/demaconsulting/ReqStream
[discussions]: https://github.com/demaconsulting/CanvasNet/discussions
[issues]: https://github.com/demaconsulting/CanvasNet/issues
[security]: https://github.com/demaconsulting/CanvasNet/blob/main/SECURITY.md
