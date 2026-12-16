### SvgFilterModel Unit Verification Design

This document describes the unit-level verification strategy for the `SvgFilterModel` unit.

#### Verification Approach

`SvgFilterModelTests.cs` builds each primitive directly, twice, through a local factory, so equality is proved between
independent instances. Nothing is parsed and nothing is mocked.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None
- **Isolation**: Each test builds its own values

#### Acceptance Criteria

A unit test run passes when every scenario below passes on every target framework in the CI matrix.

#### Test Scenarios

##### CanvasNetSvg-Model-SvgFilterModel-PrimitiveRecords: Every Primitive Is A Typed Record

**Tests**: `SvgFilterPrimitive_Equals_EveryPrimitiveComparesByContent`,
`SvgFilterPrimitive_Defaults_MatchTheSpecification`, `SvgLightSource_And_FilterInput_CompareByValue`

Builds all sixteen primitive kinds twice with the same parameters and asserts equal values and hash codes, that
sixteen distinct types were built, and that a different parameter makes a primitive differ; asserts the specification
defaults of the convolve order, displacement channels, drop shadow deviation, surface scale, and octaves; compares light
sources and filter inputs.

##### CanvasNetSvg-Model-SvgFilterModel-Children: Composite Primitives Enumerate Their Children

**Tests**: `SvgFilterPrimitive_GetChildren_CompositesEnumerateTheirChildren`,
`SvgFilter_Primitives_AreEnumeratedInOrder`

Asserts the child counts of a merge, a component transfer, and a lighting primitive with and without a light, and that
a leaf has none; asserts a filter enumerates its primitives in order.
