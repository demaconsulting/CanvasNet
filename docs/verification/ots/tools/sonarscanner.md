## SonarScanner Verification

This document provides the verification evidence for the `SonarScanner` OTS software item.

### Required Functionality

SonarScanner for .NET submits the static analysis and coverage of the build to SonarCloud, where SonarMark
reads the quality gate for the Code Quality document.

### Verification Approach

SonarScanner has no self-validation, so it is verified by the evidence of its CI run. After the
`dotnet dotnet-sonarscanner end` step on the coverage leg, the CI build job runs
`dotnet fileassert --results artifacts/fileassert-sonarscanner-{os}.trx sonarscanner`, which asserts that the
scanner wrote its `report-task.txt` file with the identifier of the analysis task it submitted to SonarCloud.
SonarMark then reports the quality gate of that analysis in the Code Quality document.

### Test Scenarios

#### SonarScanner_AnalysisSubmitted

**Scenario**: The CI build job runs the SonarScanner `begin` and `end` steps around the build and tests, with
network access to SonarCloud and a valid `SONAR_TOKEN`.

**Expected**: `.sonarqube/**/report-task.txt` exists and contains `ceTaskId=`.

**Requirement coverage**: `CanvasNet-OTS-SonarScanner-Analysis`.

### Requirements Coverage

- **`CanvasNet-OTS-SonarScanner-Analysis`**: SonarScanner_AnalysisSubmitted
