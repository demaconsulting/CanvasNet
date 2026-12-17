package CanvasNetSvg_SvgModelRenderer {
    private import SoftwareItemMetadata::*;

    part def SvgModelRenderer {
        doc /* Renders a typed SvgDocument onto a new Surface with the semantics and the pixels of SvgCodec. It walks model nodes (root viewport fitted by viewBox and preserveAspectRatio, g, a, switch, symbol, defs, use with the viewport of a symbol, rect, circle, ellipse, line, polyline, polygon, path, and image) with a computed state that cascades the typed paint, stroke, marker, image-rendering, and opacity properties, and paints fill and stroke with solid colors, linear and radial gradients, and patterns. An element with a clip-path or a mask is painted into an offscreen buffer sized by a bounds pre-pass, clipped and masked, and composited with its opacity applied once; markers are placed, oriented, fitted, and clipped as SvgCodec does; an image decodes a raster data URI or asks the host's resolver; a nested svg is skipped as SvgCodec skips it. It reuses the SvgCodec helpers that need no XML element (length resolution, the viewport fit, the shape outlines, the stroke outliner, the effects region and work formulas, the pattern tile, the marker placement, the image decoding and sampling, the magnitude checks, the budgets) so the pixel code exists once. It applies the render budgets of SvgCodec (element depth, total elements, use and marker depth, geometry work charged for every visit of a path or point list, the cumulative effects work, and the cumulative bounds pre-pass work) with the same messages, throws a deferred fault the reader stored on a node when the walk reaches it, and reports the hand-drawn arrowhead hint through the same collector. Text, filters, position bindings, and font-relative lengths are not drawn yet. Stateless and thread-safe; internal, used only by tests in this step. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgModelRenderer.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgModelRenderer.Style.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgModelRenderer.Shapes.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgModelRenderer.Gradients.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgModelRenderer.Effects.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgModelRenderer.Patterns.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgModelRenderer.Markers.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgModelRenderer.Images.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgModelRenderer.Hints.cs"
            );
            testFiles = (
                "test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/SvgModelRendererTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/SvgModelRendererEffectsTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/ModelRendererTestSupport.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/ParityImageResolver.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/SvgParityHarness.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/SvgParityCorpus.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/SvgParityEffectsCorpus.cs"
            );
            designFiles = ("docs/design/canvas-net-svg/model-renderer/svg-model-renderer.md");
            verificationFiles = ("docs/verification/canvas-net-svg/model-renderer/svg-model-renderer.md");
            requirementFiles = ("docs/reqstream/canvas-net-svg/model-renderer/svg-model-renderer.yaml");
        }

        // The renderer walks the nodes of the typed model
        dependency usesDocumentModel from SvgModelRenderer to CanvasNetSvg_SvgDocumentModel::SvgDocumentModel;
        dependency usesStyleModel from SvgModelRenderer to CanvasNetSvg_SvgStyleModel::SvgStyleModel;

        // It reuses the helpers of the element renderer, and rasterizes with the core drawing and geometry subsystems
        dependency usesSvgCodec from SvgModelRenderer to CanvasNetSvg_SvgCodec::SvgCodec;
        dependency usesDrawing from SvgModelRenderer to CanvasNet_DrawingSubsystem::Drawing;
        dependency usesGeometry from SvgModelRenderer to CanvasNet_GeometrySubsystem::Geometry;
    }
}
