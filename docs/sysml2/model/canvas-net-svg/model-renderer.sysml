package CanvasNetSvg_ModelRendererSubsystem {
    private import SoftwareItemMetadata::*;
    public import CanvasNetSvg_SvgModelRenderer::*;
    
    part def ModelRendererSubsystem {
        doc /* Renders the typed SVG document model onto a Surface: the one SVG renderer of the library (issue #184). Every SvgCodec load reads the document with the reader and draws it here (internal; SvgCodec is the public face). The renderer (SvgModelRenderer) walks model nodes and follows SVG 2, CSS Cascade 4, CSS Values 4, CSS Color 4, CSS Masking 1, Filter Effects 1, and the URL Standard (currentColor and display among them), and builds on the internal SvgRenderSupport helpers that take plain values (lengths, the viewport fit, shape outlines, the stroke outliner, budgets, the marker placement, the tile and image sampling, the filter primitives). The golden tests hold the output of this one renderer to its recorded results. */

        metadata info : SoftwareInfo {
            testFiles = (
                "test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/SvgGoldenTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/SvgSpecConformanceTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/SvgSpecConformanceSymbolAndTemplateTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/SvgSpecConformanceDisplayTests.cs"
            );
            designFiles = ("docs/design/canvas-net-svg/model-renderer.md");
            verificationFiles = ("docs/verification/canvas-net-svg/model-renderer.md");
            requirementFiles = ("docs/reqstream/canvas-net-svg/model-renderer.yaml");
        }

        part svgModelRenderer : SvgModelRenderer;
    }
}
