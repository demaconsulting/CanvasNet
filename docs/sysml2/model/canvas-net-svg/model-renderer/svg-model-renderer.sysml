package CanvasNetSvg_SvgModelRenderer {
    private import SoftwareItemMetadata::*;

    part def SvgModelRenderer {
        doc /* Renders a typed SvgDocument onto a Surface: the one SVG renderer of the library, which every SvgCodec load uses after SvgReader read the document. It follows SVG 2, CSS Cascade 4, CSS Values 4, CSS Color 4, CSS Masking 1, Filter Effects 1, and the URL Standard (currentColor and the inherited color, display none, an inherited clip-rule, orient angle units, content of markers, patterns, masks, and clip paths inheriting from its own ancestors, marker overflow inherit through the parent). It walks model nodes (root viewport fitted by viewBox and preserveAspectRatio, g, a, switch, symbol, defs, use with the viewport of a symbol, rect, circle, ellipse, line, polyline, polygon, path, and image) with a computed state that cascades the typed paint, stroke, marker, image-rendering, and opacity properties, and paints fill and stroke with solid colors, linear and radial gradients, and patterns. An element with a clip-path or a mask is painted into an offscreen buffer sized by a bounds pre-pass, clipped and masked, and composited with its opacity applied once; markers are placed, oriented, fitted, and clipped as SvgCodec does; an image decodes a raster data URI or asks the host's resolver; a nested svg is not drawn. It reuses the SvgCodec helpers that need no XML element (length resolution, the viewport fit, the shape outlines, the stroke outliner, the effects region and work formulas, the pattern tile, the marker placement, the image decoding and sampling, the magnitude checks, the budgets) so the pixel code exists once. It applies the render budgets of SvgCodec (element depth, total elements, use and marker depth, geometry work charged for every visit of a path or point list, the cumulative effects work, and the cumulative bounds pre-pass work) with the same messages, throws a deferred fault the reader stored on a node when the walk reaches it, and reports the hand-drawn arrowhead hint through the same collector. It also lays out and draws text (the shared placement of SvgCodec, font selection through a FontEnvironment of bundled and optionally system fonts, the font cascade and the font-relative lengths), applies all filter primitives through the shared pixel code with the filter region, units, and work guards, resolves position bindings through the host's resolver, and reports what is not drawn (textPath and the unsupported text properties) with the codes and messages of SvgCodec. Stateless and thread-safe; internal (SvgCodec is the public face). */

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
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgModelRenderer.Hints.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgModelRenderer.Text.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgModelRenderer.Filters.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgModelRenderer.Bindings.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgModelRenderer.Color.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/FontEnvironment.cs"
            );
            testFiles = (
                "test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/SvgModelRendererTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/SvgModelRendererEffectsTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/SvgModelRendererTextTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/SvgModelRendererFilterTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/ModelRendererTestSupport.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/ParityImageResolver.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/SvgParityHarness.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/SvgParityCorpus.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/SvgParityEffectsCorpus.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/SvgParityTextCorpus.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/SvgParityFilterCorpus.cs"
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
        dependency usesFonts from SvgModelRenderer to CanvasNet_FontsSubsystem::Fonts;
        dependency usesImageSources from SvgModelRenderer to CanvasNet_ImageSourcesSubsystem::ImageSources;
    }
}
