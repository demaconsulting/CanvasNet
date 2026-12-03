## TextLint Verification

This document provides the verification evidence for the `TextLint` OTS software item.

### Required Functionality

DemaConsulting.TextLint.Tool reports misspelled words in the files configured in `.textlint.yaml`,
accepting the words of its technical-term dictionary. `lint.ps1` runs it in the CI quality-checks job, so a
successful pipeline run is evidence that the repository passed the spell check.

### Verification Approach

The quality-checks job runs `dotnet textlint --validate --results artifacts/textlint-self-validation.trx`,
exercising the tool's built-in self-validation suite and recording the results for ReqStream. The same job
then runs `lint.ps1 -All`, which spell-checks the repository and fails the build on any reported issue.

### Test Scenarios

#### TextLintTool_CheckCleanFile

**Scenario**: Self-validation checks a correctly spelled file.

**Expected**: No issue is reported.

**Requirement coverage**: `CanvasNet-OTS-TextLint-SpellCheck`.

#### TextLintTool_CheckMisspelling

**Scenario**: Self-validation checks a file with a misspelled word.

**Expected**: The misspelling is reported.

**Requirement coverage**: `CanvasNet-OTS-TextLint-SpellCheck`.

#### TextLintTool_CheckSettingsFile

**Scenario**: Self-validation checks files with a settings file.

**Expected**: The settings of the file apply.

**Requirement coverage**: `CanvasNet-OTS-TextLint-SpellCheck`.

#### TextLintTool_CheckTechnicalTerms

**Scenario**: Self-validation checks a file that uses words of the technical-term dictionary.

**Expected**: The dictionary words are accepted.

**Requirement coverage**: `CanvasNet-OTS-TextLint-SpellCheck`.

### Requirements Coverage

- **`CanvasNet-OTS-TextLint-SpellCheck`**: TextLintTool_CheckCleanFile, TextLintTool_CheckMisspelling,
  TextLintTool_CheckSettingsFile, TextLintTool_CheckTechnicalTerms
