### SvgWriter Unit Verification Design

This document describes the unit-level verification strategy for the `SvgWriter` unit.

#### Verification Approach

`SvgWriterTests.cs` writes documents (loaded from the inline corpus, or built by hand for the formatting and error
cases) and asserts on the text: parsed with `XDocument` for structure and namespaces, and compared as substrings for
attribute order, number formats, transforms, and path data. Every formatting test also reads the text back and
compares the model, so a format that does not round-trip fails. The writer uses the real `XmlWriter`; nothing is
mocked.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: None
- **Isolation**: Each test builds its own document and a fresh `MemoryStream` where a stream is needed

#### Acceptance Criteria

A unit test run passes when every scenario below passes on every target framework in the CI matrix.

#### Test Scenarios

##### CanvasNetSvg-Serialization-SvgWriter-StandardSvg: The Output Is Standard SVG

**Tests**: `SvgWriter_Write_Output_IsStandardSvgXml`, `SvgWriter_Write_XlinkHrefOptionOff_UsesPlainHref`,
`SvgWriter_Write_TitleDescriptionConditionsAndBindings_AreWritten`,
`SvgWriter_Write_Stream_IsUtf8WithoutBomAndStaysOpen`

Parses the output and asserts the SVG namespace, no XML declaration, the title child, `xlink:href`, `xml:space`;
asserts the plain `href` spelling and equality after reading back with the option off; asserts title, description,
conditions, and a binding in the `cn` namespace declared once; asserts UTF-8 without a byte order mark with
non-ASCII text intact and the stream open.

##### CanvasNetSvg-Serialization-SvgWriter-Deterministic: The Same Model Gives The Same Text

**Tests**: `SvgWriter_Write_Attributes_AreInFixedOrderWithDefaultsOmitted`,
`SvgWriter_Write_SameDocument_IsDeterministic`, `SvgWriter_Write_Numbers_AreShortestRoundTripAndNegativeZeroIsZero`,
`SvgWriter_Write_Transforms_UseShortestFaithfulForm`, `SvgWriter_Write_PathData_WritesAbsoluteCommands`,
`SvgWriter_Write_StyleKeywords_UseTheRightInitialSpelling`, `SvgWriter_Write_ColorsWithAlpha_RoundTrip`,
`SvgWriter_Write_FontFamilyNames_RoundTripThroughQuotingAndEscapes`

Asserts the exact attribute sequence of a rectangle; asserts two writes of the same document are equal; asserts `0.1`,
`0px` for negative zero, `1234567`, a unit, and a negative percentage; asserts `translate`, `scale`, an identity
`matrix`, a general `matrix`, and a rotation matrix, each read back to the same matrix; asserts the path data text of
every command kind; asserts `inherit`, `initial`, `none`, `normal`, and a quoted font family, read back equal; asserts
colors with alpha survive; asserts font families with commas, quotes, backslashes, control characters, and reserved
words read back unchanged.

##### CanvasNetSvg-Serialization-SvgWriter-ContentFidelity: Content Is Never Altered

**Tests**: `SvgWriter_Write_IndentOption_DoesNotAlterTextContent`,
`SvgWriter_Write_TombstonesFaultsAndTags_AreNotWritten`, `SvgWriter_Write_LineBreaksInText_AreWrittenAsLineFeeds`,
`SvgWriter_Write_ProgrammaticModel_ReadsBackEqual`

Asserts an indented document keeps a text run's white space byte for byte and reads back equal; asserts a tombstone, a
faulted attribute value, and a tag value do not appear in the text; asserts a carriage return and line feed in text are
written as one line feed; builds a model by hand with no reader and asserts it reads back equal.

##### CanvasNetSvg-Serialization-SvgWriter-Errors: Bad Input Fails Loudly

**Tests**: `SvgWriter_Write_NonFiniteNumber_ThrowsInvalidOperation`, `SvgWriter_Write_NullArguments_ThrowArgumentNull`

Asserts NaN and infinity in a length throw `InvalidOperationException` and null arguments throw
`ArgumentNullException`.
