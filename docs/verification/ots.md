# OTS Verification Evidence

This document describes the overall Off-The-Shelf (OTS) verification strategy for the CanvasNet
repository.

## Overview

Each OTS item is verified according to its category:

- **Runtime OTS items** ship with the packages and have no CLI to self-validate, so they are verified indirectly
  by the unit and integration tests of the units that use them.
- **OTS tools** never ship and are verified by the evidence they produce in CI: their own self-validation results
  (where the tool supports `--validate`), FileAssert assertions on the documents or files they produce, or, for a
  test framework such as xUnit, the test run itself.

Each item's individual verification document records the detailed approach and named test scenarios.

## Runtime OTS Items

| OTS Item | Verification Approach |
| ------------- | ----------------------------------------------------------------------------- |
| System.Numerics.Tensors | Indirect evidence via `Surface` unit tests of every `TensorPrimitives` method used |
| DemaConsulting.FileScope | Indirect evidence via the tests of the units that use it (open, same-file, writes) |
| DemaConsulting.TestResults | Indirect evidence via tests that run the self-validation and check the results files |
| DemaConsulting.HelpCards | Indirect evidence via tests that build, render, and validate the real help cards |

## OTS Tools

The verification evidence of the OTS tools is in `ots/tools/`:

| OTS Tool | Verification Approach |
| --- | --- |
| BuildMark | Self-validation CLI suite plus pipeline evidence via build-notes document |
| FileAssert | Self-validation CLI suite plus transitive evidence from document assertions |
| LibFuzzer | Indirect evidence: the replay of every committed fuzz seed (and regression seed) by the unit tests |
| LintMark | Self-validation CLI suite plus the lint gate of `lint.ps1 -All` |
| Pandoc | Pipeline evidence: FileAssert assertions on each generated HTML document |
| ReqStream | Self-validation CLI suite plus pipeline evidence via --enforce traceability |
| ReviewMark | Self-validation CLI suite plus pipeline evidence via review plan/report |
| SarifMark | Self-validation CLI suite plus pipeline evidence via SARIF markdown report |
| SbomMark | Self-validation CLI suite plus FileAssert assertions on the SBOMs embedded in the packages |
| SharpFuzz | Indirect evidence: the unit tests replay the fuzz targets that it instruments over the committed seeds |
| SonarMark | Self-validation CLI suite plus pipeline evidence via SonarCloud report |
| SonarScanner | Pipeline evidence: FileAssert assertion on the submitted analysis task file |
| SysML2Tools | Self-validation CLI suite plus pipeline evidence via lint and rendered SVGs |
| TextLint | Self-validation CLI suite plus the lint gate of `lint.ps1 -All` |
| VersionMark | Self-validation CLI suite plus pipeline evidence via version data |
| WeasyPrint | Pipeline evidence: FileAssert assertions on each generated PDF document |
| xUnit | Self-validation via discovery, execution, and TRX reporting of tests |
| YamlLint | Self-validation CLI suite plus the lint gate of `lint.ps1 -All` |
