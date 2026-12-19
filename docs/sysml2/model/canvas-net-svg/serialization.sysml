package CanvasNetSvg_SerializationSubsystem {
    private import SoftwareItemMetadata::*;
    public import CanvasNetSvg_SvgReader::*;
    public import CanvasNetSvg_SvgCssCascade::*;
    public import CanvasNetSvg_SvgWriter::*;

    part def SerializationSubsystem {
        doc /* Loads SVG text into the typed model and writes the model back as standard SVG (internal, reached through the public entry points of SvgDocument): the reader (SvgReader) streams the document through a hardened XML reader into a flat arena under deterministic load budgets and binds typed nodes with the CSS cascade resolved, the cascade (SvgCssCascade) parses style sheets and orders the declarations that apply to an element, and the writer (SvgWriter) emits the model with an XmlWriter as deterministic standard SVG with presentation attributes. Round-trip fidelity is semantic: the written text reads back to an equal model. */

        metadata info : SoftwareInfo {
            testFiles = ("test/DemaConsulting.CanvasNet.Svg.Tests/Serialization/SerializationTests.cs");
            designFiles = ("docs/design/canvas-net-svg/serialization.md");
            verificationFiles = ("docs/verification/canvas-net-svg/serialization.md");
            requirementFiles = ("docs/reqstream/canvas-net-svg/serialization.yaml");
        }

        part svgReader : SvgReader;
        part svgCssCascade : SvgCssCascade;
        part svgWriter : SvgWriter;
    }
}