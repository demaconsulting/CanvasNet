package CanvasNetSvg_SvgStyleModel {
    private import SoftwareItemMetadata::*;

    part def SvgStyleModel {
        doc /* The cascade-resolved specified presentation properties of one element (41 properties: paint, stroke, font, text, effects, and colors) as SvgValue (unspecified, inherit, initial, or an explicit value), the paints (none, color, paint server reference with fallback), the property enumerations, and the SvgStyleInterner that makes equal styles share one instance. A style is filled in by the reader through internal setters and never changed once interned. Not modeled yet by decision: display, visibility, currentColor, paint-order, color-interpolation-filters, and the font shorthand. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.CanvasNet.Svg/Model/SvgStyle.cs");
            testFiles = ("test/DemaConsulting.CanvasNet.Svg.Tests/Model/SvgStyleModelTests.cs");
            designFiles = ("docs/design/canvas-net-svg/model/svg-style-model.md");
            verificationFiles = ("docs/verification/canvas-net-svg/model/svg-style-model.md");
            requirementFiles = ("docs/reqstream/canvas-net-svg/model/svg-style-model.yaml");
        }

        // Colors are the core Rgba32
        dependency usesCanvas from SvgStyleModel to CanvasNet_CanvasSubsystem::Canvas;

        // Lengths, arrays and the node types that references point at are declared by the document model
        dependency usesDocumentModel from SvgStyleModel to CanvasNetSvg_SvgDocumentModel::SvgDocumentModel;
    }
}