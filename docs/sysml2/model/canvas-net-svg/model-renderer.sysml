package CanvasNetSvg_ModelRendererSubsystem {
    private import SoftwareItemMetadata::*;
    public import CanvasNetSvg_SvgModelRenderer::*;
    public import CanvasNetSvg_SvgModelFeatures::*;

    part def ModelRendererSubsystem {
        doc /* Renders the typed SVG document model onto a Surface with the pixels of SvgCodec (internal in this step, used only by tests): the renderer (SvgModelRenderer) walks model nodes where SvgCodec walks XML elements and reuses the SvgCodec helpers that need no XML element, and the feature gate (SvgModelFeatures) lists the differences of meaning that keep a document out of the comparison. The first part of the port of issue #184 covers the root viewport, structure, transforms, shapes, path data, solid, gradient, and dashed fill and stroke, the render budgets, and the arrowhead hints; the second adds patterns, clip paths and masks with the effects pipeline, markers, and images (a nested svg is skipped as SvgCodec skips it); the third adds text and the font cascade, filters, position bindings, and font-relative lengths, completing the port; the dual-path parity harness of its tests renders a corpus through both paths and compares the pixels exactly. Production still loads through SvgCodec. */

        metadata info : SoftwareInfo {
            testFiles = (
                "test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/ModelRendererTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/SvgLegacyGoldenTests.cs"
            );
            designFiles = ("docs/design/canvas-net-svg/model-renderer.md");
            verificationFiles = ("docs/verification/canvas-net-svg/model-renderer.md");
            requirementFiles = ("docs/reqstream/canvas-net-svg/model-renderer.yaml");
        }

        part svgModelRenderer : SvgModelRenderer;
        part svgModelFeatures : SvgModelFeatures;
    }
}
