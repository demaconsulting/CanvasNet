package CanvasNetSvg_SvgDocumentModel {
    private import SoftwareItemMetadata::*;

    part def SvgDocumentModel {
        doc /* The sealed-record nodes of an SVG document (root viewport, groups, switch, defs, symbol, nested svg, use, rect, circle, ellipse, line, polyline, polygon, path, text, tspan, textPath, image, linear and radial gradients with stops, pattern, clip path, mask, marker, and the opaque tombstone of an unrepresented element), the value types they use (EquatableArray with sequence equality, SvgLength with units and symbolic expressions, view box, preserve aspect ratio, typed id reference, classified href, path data over the core Path with structural equality, the producer tag that equality ignores), the keyword tables shared by reader and writer, and SvgDocument with its load findings and an id index in which the first node of an id wins. Immutable and thread-safe. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet.Svg/Model/EquatableArray.cs",
                "src/DemaConsulting.CanvasNet.Svg/Model/SvgValues.cs",
                "src/DemaConsulting.CanvasNet.Svg/Model/SvgKeywords.cs",
                "src/DemaConsulting.CanvasNet.Svg/Model/SvgNodes.cs",
                "src/DemaConsulting.CanvasNet.Svg/Model/SvgDocument.cs"
            );
            testFiles = ("test/DemaConsulting.CanvasNet.Svg.Tests/Model/SvgDocumentModelTests.cs");
            designFiles = ("docs/design/canvas-net-svg/model/svg-document-model.md");
            verificationFiles = ("docs/verification/canvas-net-svg/model/svg-document-model.md");
            requirementFiles = ("docs/reqstream/canvas-net-svg/model/svg-document-model.yaml");
        }

        // A path element holds its geometry as the core Path, and the specified values use the core Rgba32 and Matrix3x2
        dependency usesGeometry from SvgDocumentModel to CanvasNet_GeometrySubsystem::Geometry;

        // Every element carries an interned style, and the style references nodes by id
        dependency usesStyleModel from SvgDocumentModel to CanvasNetSvg_SvgStyleModel::SvgStyleModel;
    }
}