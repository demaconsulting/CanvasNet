package CanvasNetSvg_ModelSubsystem {
    private import SoftwareItemMetadata::*;
    public import CanvasNetSvg_SvgDocumentModel::*;
    public import CanvasNetSvg_SvgStyleModel::*;
    public import CanvasNetSvg_SvgFilterModel::*;

    part def ModelSubsystem {
        doc /* Typed, immutable, value-comparable, spec-shaped object model of an SVG document, public API: the node records of the structure, shapes, text, images, paint servers, clip paths, masks and markers with typed lengths, transforms, view boxes and typed path data, and the document with its load findings, id index, and the entry points to parse, load, write, save, and render it, with the construction helpers SvgFactory and SvgPathBuilder (SvgDocumentModel); the cascade-resolved specified style of each element and the public style pool (SvgStyleModel); and the filter and its primitives (SvgFilterModel). Models reference each other by id, never by pointer. Equality is structural, so a write-then-read round trip is proved by comparing models. What a load adds beyond SVG lives in the document's findings and an internal side table, not on the nodes. */

        metadata info : SoftwareInfo {
            testFiles = (
                "test/DemaConsulting.CanvasNet.Svg.Tests/Model/ModelTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/Model/SvgPublicApiTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/Model/SvgPublicSurfaceTests.cs"
            );
            designFiles = ("docs/design/canvas-net-svg/model.md");
            verificationFiles = ("docs/verification/canvas-net-svg/model.md");
            requirementFiles = ("docs/reqstream/canvas-net-svg/model.yaml");
        }

        part svgDocumentModel : SvgDocumentModel;
        part svgStyleModel : SvgStyleModel;
        part svgFilterModel : SvgFilterModel;
    }
}