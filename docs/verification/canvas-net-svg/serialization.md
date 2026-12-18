## Serialization Subsystem Verification Design

This document describes the subsystem-level verification strategy for the `Serialization` subsystem (the
`SvgReader`, `SvgCssCascade`, and `SvgWriter` units).

### Verification Approach

The subsystem is verified by `SerializationTests.cs` in `test/DemaConsulting.CanvasNet.Svg.Tests/Serialization/`,
which runs the reader, the cascade, and the writer together: every SVG fixture file and every inline corpus document
(`SvgModelCorpus.cs`: shapes, structure, text, paint servers, CSS, all filter primitives, images, and position
bindings) is loaded, written, and loaded again, and the two models are compared for equality; a second write of the
reloaded model is compared byte for byte with the first. The unit tests of the three units
(`SvgReaderTests`, `SvgReaderTests.Limits`, `SvgCssCascadeTests`, `SvgWriterTests`) cover each unit in isolation.

### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None; every dependency is a real in-house unit or the base class library
- **Fixtures**: the SVG files of `SvgFixtures/` (copied to the test output; the real-world `InkscapeFilters.svg` among
  them) and the inline corpus strings; no file is written and no network is used
- **Time**: no test asserts elapsed time or uses a timer; the load limits are proved with inputs sized one unit over a
  limit and the limit error each produces

### Acceptance Criteria

The subsystem's verification passes when every requirement-tagged test named in this document and in the unit
verification designs (`serialization/svg-reader.md`, `serialization/svg-css-cascade.md`,
`serialization/svg-writer.md`) passes on every target framework in the CI matrix.

### Test Scenarios

#### CanvasNetSvg-Serialization-RoundTrip: Write Then Read Gives An Equal Model

**Tests**: `Serialization_RoundTrip_FixtureCorpus_ReloadsEqualModel`,
`Serialization_RoundTrip_InlineCorpus_ReloadsEqualModel`, `Serialization_RoundTrip_SecondWrite_IsByteStable`,
`Serialization_WriteAndRead_Stream_RoundTrips`, `Serialization_Read_CurrentColorAndColor_AreValues`,
`Serialization_RoundTrip_CurrentColorColorAndDisplay_AreKept`

Loads each fixture and inline document, writes it, loads the text, and asserts model equality; writes the reloaded
model and asserts the text is identical to the first write; writes to a stream and reads the stream back; reads
`currentColor` (as a paint, a paint fallback, and a color keyword), the `color` property (where `color: currentColor`
is `inherit`), and `display` as values with no finding, ignoring `paint-order` silently; and round-trips a style that
holds them.

#### CanvasNetSvg-Serialization-CascadeResolvedAtLoad: The Style Sheet Becomes Attributes

**Test**: `Serialization_RoundTrip_Stylesheet_BecomesPresentationAttributes`

Writes a document styled by a style sheet, classes, an id, and an inline style, and asserts the text has no `style`
element or attribute, carries the important declaration's value as a presentation attribute, and that the element's
model holds the winning inline value.

#### CanvasNetSvg-Serialization-DroppedContent: Unrepresented Content Is Reported And Not Written

**Tests**: `Serialization_RoundTrip_UnknownContent_IsDroppedWithDiagnostics`

Reads a document with an unknown element and an element in a foreign namespace and asserts the two finding codes, that
the written text mentions neither, and that the reloaded model has no tombstone and no findings.

#### CanvasNetSvg-Serialization-TextPathModeled: textPath Round-Trips

**Test**: `Serialization_RoundTrip_TextPath_KeepsHrefOffsetAndContent`

Round-trips a document with a `textPath` and asserts the reloaded node's reference, percentage start offset, and
content, and model equality.

#### CanvasNetSvg-Serialization-UntrustedInput: Bounded And Hardened Loading

No scenario of its own at subsystem level: it is proved by the unit scenarios of `SvgReader`
(`serialization/svg-reader.md`: hardened XML, load budgets, deferred faults) and `SvgCssCascade`
(`serialization/svg-css-cascade.md`: style budgets).
