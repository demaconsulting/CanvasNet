### SvgStyleModel Unit Verification Design

This document describes the unit-level verification strategy for the `SvgStyleModel` unit.

#### Verification Approach

`SvgStyleModelTests.cs` builds styles with object initializers and exercises the pool directly. The color type is
the core `Rgba32`. Nothing is parsed and nothing is mocked.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None
- **Isolation**: Each test builds its own styles and pool

#### Acceptance Criteria

A unit test run passes when every scenario below passes on every target framework in the CI matrix.

#### Test Scenarios

##### CanvasNetSvg-Model-SvgStyleModel-SpecifiedValues: Values Keep How They Were Specified

**Tests**: `SvgValue_Kinds_AreDistinctAndDefaultIsUnspecified`,
`SvgStyle_Equals_SameValues_AreEqualAndWithCopyIsIndependent`, `SvgStyle_Equals_ListValuedProperties_CompareByContent`,
`SvgPaint_Equals_ComparesContent`, `SvgFontWeight_Equals_ComparesKindAndNumber`

Asserts the four value kinds and that the default is unspecified; asserts two equal styles are equal with equal hash
codes and that a copy changed afterwards with `with` leaves the original unchanged; compares font family lists, colors,
and paint references with fallbacks, and font weights.

##### CanvasNetSvg-Model-SvgStyleModel-Interning: Equal Styles Share One Instance

**Tests**: `SvgStylePool_Intern_EqualStyles_ShareOneInstance`,
`SvgStylePool_Intern_EmptyStyle_ReturnsEmptySingleton`, `SvgFactory_Share_EqualStyles_ShareOneInstance`,
`SvgStyleShareCache_Share_EqualStyles_ShareOneInstance_AndAFullCacheReturnsTheGivenStyle`,
`SvgStyleShareCache_Share_ConcurrentDistinctStyles_NeverExceedTheCapacity`

Interns two equal styles and a different one and asserts the first two are the same instance and the pool holds two;
interns an empty style and asserts the shared empty instance is returned and nothing is stored; asserts that
`SvgFactory.Share` returns an equal style, is idempotent, and rejects null, whatever the fill level of the process-wide
cache (the test never fills it); and, against a private `SvgStyleShareCache` with a small capacity, asserts that equal
styles share one instance, that a full cache returns the given style unshared, and that 16 parallel workers sharing far
more distinct styles than the capacity (no timing involved) leave exactly the capacity in the cache.
