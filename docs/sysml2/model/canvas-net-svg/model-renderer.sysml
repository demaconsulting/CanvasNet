package CanvasNetSvg_ModelRendererSubsystem {
    private import SoftwareItemMetadata::*;
    public import CanvasNetSvg_SvgModelRenderer::*;
    public import CanvasNetSvg_SvgModelFeatures::*;

    part def ModelRendererSubsystem {
        doc /* Renders the typed SVG document model onto a Surface: the one SVG renderer of the library (issue #184). Every SvgCodec load reads the document with the reader and draws it here (internal; SvgCodec is the public face). The renderer (SvgModelRenderer) walks model nodes, follows SVG 2, CSS Cascade 4, CSS Values 4, CSS Color 4, CSS Masking 1, Filter Effects 1, and the URL Standard where the retired element-tree walker did not (currentColor and display among them), and reuses the SvgCodec helpers that need no XML element. The list (SvgModelFeatures) names each place where it differs from the walker, which stays compiled for the dual-path parity harness of the tests, reachable from nothing else (a test guards that), until it is deleted. */

        metadata info : SoftwareInfo {
            testFiles = (
                "test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/ModelRendererTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/SvgLegacyGoldenTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/SvgSpecConformanceTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/SvgSingleRendererGuardTests.cs"
            );
            designFiles = ("docs/design/canvas-net-svg/model-renderer.md");
            verificationFiles = ("docs/verification/canvas-net-svg/model-renderer.md");
            requirementFiles = ("docs/reqstream/canvas-net-svg/model-renderer.yaml");
        }

        part svgModelRenderer : SvgModelRenderer;
        part svgModelFeatures : SvgModelFeatures;
    }
}
