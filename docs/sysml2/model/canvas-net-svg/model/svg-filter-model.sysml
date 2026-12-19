package CanvasNetSvg_SvgFilterModel {
    private import SoftwareItemMetadata::*;

    part def SvgFilterModel {
        doc /* The filter element and one public sealed record per supported filter primitive (flood, Gaussian blur, offset, composite, merge, blend, color matrix, component transfer, morphology, convolve matrix, displacement map, tile, drop shadow, image, diffuse and specular lighting with distant, point, and spot light sources, and turbulence), the primitive inputs, and the specification defaults of each parameter. List parameters are normalized into the immutable list so filters compare by content. Immutable and thread-safe. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.CanvasNet.Svg/Model/SvgFilterNodes.cs");
            testFiles = ("test/DemaConsulting.CanvasNet.Svg.Tests/Model/SvgFilterModelTests.cs");
            designFiles = ("docs/design/canvas-net-svg/model/svg-filter-model.md");
            verificationFiles = ("docs/verification/canvas-net-svg/model/svg-filter-model.md");
            requirementFiles = ("docs/reqstream/canvas-net-svg/model/svg-filter-model.yaml");
        }

        // A filter and its primitives are elements built from the document model's node and value types
        dependency usesDocumentModel from SvgFilterModel to CanvasNetSvg_SvgDocumentModel::SvgDocumentModel;
    }
}