## SonarScanner

This document describes the integration and usage design for the `SonarScanner` OTS software item.

### Purpose

SonarScanner for .NET (`dotnet-sonarscanner`) submits the static analysis and code coverage of the build to
SonarCloud, whose quality gate, issues, and hotspots SonarMark reports in the Code Quality document.

### Features Used

- The `begin` step, which configures the build to collect analyzer results and the OpenCover coverage files
- The `end` step, which uploads the analysis data to SonarCloud and writes a `report-task.txt` file that
  identifies the submitted analysis task

### Integration Pattern

SonarScanner is consumed as a dotnet tool restored from the tool manifest. On the coverage leg of the CI
build job (windows-latest, net10.0), the job runs `dotnet dotnet-sonarscanner begin` before the build and
`end` after the tests, authenticated by the `SONAR_TOKEN` secret. The tool has no self-validation, so the job
then runs `dotnet fileassert sonarscanner`, which asserts that `report-task.txt` exists under `.sonarqube/`
and names the analysis task, and stores the results as OTS evidence.
