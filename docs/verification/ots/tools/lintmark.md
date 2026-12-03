## LintMark Verification

This document provides the verification evidence for the `LintMark` OTS software item.

### Required Functionality

DemaConsulting.LintMark reports Markdown files that violate the rules configured in `.lintmark.yaml` and
rewrites fixable problems in place. `lint.ps1` runs it in the CI quality-checks job, so a successful pipeline
run is evidence that every Markdown file of the repository passed LintMark.

### Verification Approach

The quality-checks job runs `dotnet lintmark --validate --results artifacts/lintmark-self-validation.trx`,
exercising the tool's built-in self-validation suite and recording the results for ReqStream. The same job
then runs `lint.ps1 -All`, which lints every Markdown file of the repository and fails the build on any
finding.

### Test Scenarios

#### LintMark_CleanFileNoFindings

**Scenario**: Self-validation lints a clean file.

**Expected**: No finding is reported.

**Requirement coverage**: `CanvasNet-OTS-LintMark-Lint`.

#### LintMark_ViolationsReported

**Scenario**: Self-validation lints a file with rule violations.

**Expected**: The violations are reported.

**Requirement coverage**: `CanvasNet-OTS-LintMark-Lint`.

#### LintMark_ConfigurationHonored

**Scenario**: Self-validation lints with a configuration file.

**Expected**: The settings of the configuration file apply.

**Requirement coverage**: `CanvasNet-OTS-LintMark-Lint`.

#### LintMark_FixRewritesToCanonicalForm

**Scenario**: Self-validation runs fix mode on a file with fixable problems.

**Expected**: The problems are rewritten to the canonical form.

**Requirement coverage**: `CanvasNet-OTS-LintMark-Fix`.

### Requirements Coverage

- **`CanvasNet-OTS-LintMark-Lint`**: LintMark_CleanFileNoFindings, LintMark_ViolationsReported,
  LintMark_ConfigurationHonored
- **`CanvasNet-OTS-LintMark-Fix`**: LintMark_FixRewritesToCanonicalForm
