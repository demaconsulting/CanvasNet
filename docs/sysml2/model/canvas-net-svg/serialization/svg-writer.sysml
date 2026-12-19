package CanvasNetSvg_SvgWriter {
    private import SoftwareItemMetadata::*;

    part def SvgWriter {
        doc /* Writes the typed model as standard SVG text through an XmlWriter (UTF-8 without a byte order mark or XML declaration), deterministically: fixed attribute order, numbers as the shortest text that reads back to the same float, transforms as translate, scale or matrix, path commands as the model keeps them, colors through the core CssColor, the resolved style as presentation attributes (no style attribute or element), attributes equal to their defaults omitted, and indentation that never touches text content. The public SvgWriterOptions (indentation, xlink:href) select the output. Deferred faults and anything the reader dropped are not written. Fails with InvalidOperationException for a non-finite number. Internal, reached through SvgDocument.ToSvgString and Save. Stateless and thread-safe. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet.Svg/Serialization/SvgWriter.cs",
                "src/DemaConsulting.CanvasNet.Svg/SvgWriterOptions.cs",
                "src/DemaConsulting.CanvasNet.Svg/Serialization/SvgEmitter.cs",
                "src/DemaConsulting.CanvasNet.Svg/Serialization/SvgEmitter.Style.cs",
                "src/DemaConsulting.CanvasNet.Svg/Serialization/SvgEmitter.Filters.cs",
                "src/DemaConsulting.CanvasNet.Svg/Serialization/SvgValueFormatter.cs"
            );
            testFiles = ("test/DemaConsulting.CanvasNet.Svg.Tests/Serialization/SvgWriterTests.cs");
            designFiles = ("docs/design/canvas-net-svg/serialization/svg-writer.md");
            verificationFiles = ("docs/verification/canvas-net-svg/serialization/svg-writer.md");
            requirementFiles = ("docs/reqstream/canvas-net-svg/serialization/svg-writer.yaml");
        }

        // The writer walks the typed model
        dependency usesDocumentModel from SvgWriter to CanvasNetSvg_SvgDocumentModel::SvgDocumentModel;
        dependency usesStyleModel from SvgWriter to CanvasNetSvg_SvgStyleModel::SvgStyleModel;
        dependency usesFilterModel from SvgWriter to CanvasNetSvg_SvgFilterModel::SvgFilterModel;

        // Colors are formatted by the core CSS color formatter and path data is read from the core Path
        dependency usesCanvas from SvgWriter to CanvasNet_CanvasSubsystem::Canvas;
        dependency usesGeometry from SvgWriter to CanvasNet_GeometrySubsystem::Geometry;
    }
}