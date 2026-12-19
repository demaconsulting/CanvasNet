package CanvasNetSvg_SvgDocumentModel {
    private import SoftwareItemMetadata::*;

    part def SvgDocumentModel {
        doc /* The public, spec-shaped document model of SVG: the sealed-record nodes of a document (root viewport, groups, switch, defs, symbol, nested svg, use, rect, circle, ellipse, line, polyline, polygon, path, text, tspan, textPath, image, linear and radial gradients with stops, pattern, clip path, mask, and marker, each with the properties SVG defines, a title, a description, and conditional-processing attributes), the value types they use (SvgLength with units and the text of a CSS math function, view box, preserve aspect ratio with defer, typed id reference, classified href, all numbers single-precision floats), typed path data (a list of path command records kept as written, converted to the core Path on demand), the immutable list behind every list property (sequence equality), the keyword tables shared by reader and writer, SvgDocument with its load findings, an id index in which the first node of an id wins, a parent index, and the entry points to parse, load (with optional caller-tightened read budgets, SvgReadOptions), write, save, and render a document, and the construction helpers (SvgFactory, including the shared-style helper, and SvgPathBuilder). Unknown, unsupported, and foreign elements are dropped with a finding; the node base is open to future kinds and the keyword enumerations to new members. What a load adds that SVG does not define (deferred faults, source lines, position bindings) lives in an internal per-document side table, never on a node. The public surface is listed in an API baseline that the build checks. Immutable and thread-safe. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet.Svg/Model/SvgValues.cs",
                "src/DemaConsulting.CanvasNet.Svg/Model/SvgKeywords.cs",
                "src/DemaConsulting.CanvasNet.Svg/Model/SvgNodes.cs",
                "src/DemaConsulting.CanvasNet.Svg/Model/SvgDocument.cs",
                "src/DemaConsulting.CanvasNet.Svg/Model/SvgList.cs",
                "src/DemaConsulting.CanvasNet.Svg/Model/SvgPathData.cs",
                "src/DemaConsulting.CanvasNet.Svg/Model/SvgPathBuilder.cs",
                "src/DemaConsulting.CanvasNet.Svg/Model/SvgFactory.cs",
                "src/DemaConsulting.CanvasNet.Svg/Model/NamespaceDoc.cs",
                "src/DemaConsulting.CanvasNet.Svg/SvgReadOptions.cs",
                "src/DemaConsulting.CanvasNet.Svg/PublicAPI.Shipped.txt",
                "src/DemaConsulting.CanvasNet.Svg/PublicAPI.Unshipped.txt"
            );
            testFiles = (
                "test/DemaConsulting.CanvasNet.Svg.Tests/Model/SvgDocumentModelTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/Model/SvgDocumentApiTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/Model/SvgPublicApiTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/Model/SvgPublicSurfaceTests.cs"
            );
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