package CanvasNetSvg_ModelSubsystem {
    private import SoftwareItemMetadata::*;
    public import CanvasNetSvg_SvgDocumentModel::*;
    public import CanvasNetSvg_SvgStyleModel::*;
    public import CanvasNetSvg_SvgFilterModel::*;

    part def ModelSubsystem {
        doc /* Typed, immutable, value-comparable object model of an SVG document (internal in this step): the node records of the structure, shapes, text, images, paint servers, clip paths, masks and markers with typed lengths, transforms, view boxes and path geometry (SvgDocumentModel, with the document, its load findings and its id index), the interned cascade-resolved specified style of each element (SvgStyleModel), and the filter and its primitives (SvgFilterModel). Models reference each other by id, never by pointer. Equality is structural, so a write-then-read round trip is proved by comparing models. */

        metadata info : SoftwareInfo {
            testFiles = ("test/DemaConsulting.CanvasNet.Svg.Tests/Model/ModelTests.cs");
            designFiles = ("docs/design/canvas-net-svg/model.md");
            verificationFiles = ("docs/verification/canvas-net-svg/model.md");
            requirementFiles = ("docs/reqstream/canvas-net-svg/model.yaml");
        }

        part svgDocumentModel : SvgDocumentModel;
        part svgStyleModel : SvgStyleModel;
        part svgFilterModel : SvgFilterModel;
    }
}