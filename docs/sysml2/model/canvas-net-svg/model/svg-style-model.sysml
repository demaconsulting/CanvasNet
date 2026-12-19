package CanvasNetSvg_SvgStyleModel {
    private import SoftwareItemMetadata::*;

    part def SvgStyleModel {
        doc /* The cascade-resolved specified presentation properties of one element as a public, flat, immutable record (one SvgValue per property: paint, stroke, font, text, effects, and colors, among them visibility and paint-order) where a value is unspecified, a CSS-wide keyword (inherit, initial), currentColor, or an explicit typed value (typed font size and baseline shift, enumerations, lengths, colors), the paints (none, currentColor, color, paint server reference with fallback, built by SvgPaint.FromColor, FromServer, and Parse), and the SvgFactory.Share helper, with an internal per-load pool in the reader, that makes equal styles share one instance. List values are normalized into the immutable list so styles compare by content. The reader fills an internal mutable builder and creates the style once. Not modeled yet by decision: color-interpolation-filters and the font shorthand. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet.Svg/Model/SvgStyle.cs",
                "src/DemaConsulting.CanvasNet.Svg/Model/SvgStyleValues.cs"
            );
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