# OTS Integration Design

This document describes the overall Off-The-Shelf (OTS) integration strategy for the CanvasNet
repository.

## Overview

CanvasNet's OTS items fall into two categories:

- **Runtime OTS items** are linked into, and shipped with, the CanvasNet packages. They are parts of the systems
  that ship them in `docs/sysml2/model/ots.sysml`, and each unit that uses one declares a dependency on it.
- **OTS tools** build, test, and document the repository but never ship. They are parts of the `Toolchain` in
  `docs/sysml2/model/tools.sysml`, and their documents are in `ots/tools/`.

Apart from the runtime OTS items below, every unit of the packages is implemented against the .NET Base Class
Library only.

## Runtime OTS Items

| OTS Item | Shipped With | Used By |
| --- | --- | --- |
| System.Numerics.Tensors | Core package (bundled in the tool) | Surface and PathFiller (bulk pixel arithmetic) |
| DemaConsulting.FileScope | Core package (bundled in the tool) | Files (confined open), Viewer and Tool (outputs) |
| DemaConsulting.HelpCards | Viewer and tool packages | CanvasNetHelp, HelpTopics, CommandRegistry, Validation |
| DemaConsulting.TestResults | Tool package | Validation (TRX and JUnit results) |

Each runtime item's design document (`docs/design/ots/{ots-name}.md`) records its Purpose, Features Used, and
Integration Pattern; its requirements and verification evidence are in `docs/reqstream/ots/{ots-name}.yaml` and
`docs/verification/ots/{ots-name}.md`.

## OTS Tools

Each OTS tool provides one stage of the documentation, requirements-traceability, testing, linting, and
quality-reporting pipeline invoked by `build.ps1`, `lint.ps1`, `fix.ps1`, and the `.github/workflows/build.yaml`
CI workflow. None of them is linked into, or shipped with, the compiled packages.

![OTS Tools](ToolchainView.svg)

| OTS Tool | Purpose |
| --- | --- |
| BuildMark | Generates build-notes documentation from GitHub Actions metadata |
| FileAssert | Validates generated documents (PDF) against acceptance criteria |
| LibFuzzer | Generates the inputs of the fuzz campaign and saves every input that crashes, hangs, or exhausts memory |
| LintMark | Lints and auto-fixes the Markdown files |
| PrintMark | Compiles the Markdown documentation, with its pictures, to PDF |
| ReqStream | Enforces requirements-to-test traceability |
| ReviewMark | Enforces file review coverage and currency |
| SarifMark | Converts CodeQL SARIF results into a markdown report |
| SbomMark | Embeds, verifies, checks, and reports the SBOMs of the packages |
| SharpFuzz | Instruments the assemblies under test for the fuzz campaign and connects the fuzz targets to LibFuzzer |
| SonarMark | Generates a SonarCloud quality report |
| SonarScanner | Submits the static analysis and coverage of the build to SonarCloud |
| SysML2Tools | Validates the SysML2 architecture model and renders its views to SVG |
| TextLint | Spell-checks the documentation, configuration, and source files |
| VersionMark | Captures and publishes tool-version information |
| xUnit | Discovers and executes unit and integration tests |
| YamlLint | Lints and auto-fixes the YAML files |

The repository's own `canvasnet` tool, which draws the committed README images and the few User Guide pictures that
PrintMark can draw only as pixels, is the product itself, built and installed from this repository's package; it is
not an OTS tool. Pandoc (`DemaConsulting.PandocTool`) and WeasyPrint (`DemaConsulting.WeasyPrintTool`) stay in the
tool manifest only as the host programs of the end-to-end test of the Pandoc filter that the tool ships
(`docs/filters/test-canvasnet.ps1`): they are the environment that product feature is verified in, a failure of
either shows as a failed check of that test, and no document or package of the repository is made with them, so they
are not OTS tools of the repository.

Each tool's design document is `docs/design/ots/tools/{tool-name}.md`; its requirements and verification evidence
are in `docs/reqstream/ots/tools/{tool-name}.yaml` and `docs/verification/ots/tools/{tool-name}.md`.
