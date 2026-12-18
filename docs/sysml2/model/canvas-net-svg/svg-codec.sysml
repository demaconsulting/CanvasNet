package CanvasNetSvg_SvgCodec {
    private import SoftwareItemMetadata::*;

    part def SvgCodec {
        doc /* Decode/rasterize-only loader for a common real-world subset of SVG documents, rasterizing them into Surface pixel buffers. The codec itself performs no file or network I/O: an image element's external href is loaded only through the explicit, opt-in SvgLoadOptions.ImageResolver (an IImageResolver of the core ImageSources subsystem), whose calls are charged against the shared work budget and whose pictures are never cached; a data URI is decoded by the codec itself. Every SVG length accepts CSS units (px, pt, pc, in, cm, mm, Q, em, ex, ch, rem, lh, rlh, vw, vh, vmin, vmax), percentages and calc()/min()/max()/clamp(), resolved to user units by one shared resolver (SvgRenderSupport.Lengths.cs) under a three-class malformed-value policy (strict for geometry, tolerant for the root size and paint servers, ignored for font properties); font-size, line-height and the font shorthand are resolved in SvgRenderSupport.FontSize.cs. The SvgImageSource unit-level class is the IImageSource for .svg files: it draws a linked SVG file at the size of its placement over a transparent background and resolves that file's own images through the scoped resolver of the request. An internal (non-public) RenderDiagnostics/LoadWithDiagnostics seam lets tests observe rendering decisions without changing the public API. Position bindings (attributes in the namespace https://demaconsulting.com/canvasnet: x1y1 and x2y2 on a line, center on a circle or an ellipse, xy on a text, valued #imageId selector) are resolved by a pre-pass before painting (SvgRenderSupport.Bindings.cs): each bound image is loaded once through IImagePositionResolver at the device size the painter requests and that same surface is painted, the single matching position is mapped through the painter's placement and the inverse of the element's transforms, and the numbers are written into the element; a binding that fails keeps the written numbers and is reported with a stable svg-binding code through SvgLoadOptions.BindingHandler as an SvgPositionBinding. A closepath is a real segment for markers, as in SVG 2: a closed subpath gets a closing vertex at its first point, so the marker-end of a closed path or a polygon is drawn there, oriented by bisecting the closing and the first segment. Marker content is clipped to its markerWidth by markerHeight viewport unless the marker's overflow is visible or auto, as in browsers. When SvgLoadOptions.HintHandler is set, the codec reports authoring hints as SvgHint records after painting (SvgRenderSupport.Hints.cs), at most once per code per document with a count: svg-arrowhead-shape for a filled triangle or notched head drawn by hand on an unmarked end of a stroked connector, ignoring templates, marker, pattern, mask, and clip-path content, and content drawn through use; a hint never changes the pixels or fails the render. A text is laid out as styled, positioned runs (SvgRenderSupport.TextLayout.cs), shared by painting, the filter bounds pre-pass and clip-path text: tspan and a take their own cascade, x/y/dx/dy lists place characters, an absolute position starts a text chunk anchored by the text-anchor of its first character, baseline-shift moves a run, and white space collapses as in browsers; a is drawn like a group and switch draws its first child that does not need foreignObject. When SvgLoadOptions.UnsupportedFeatureHandler is set, the codec reports SvgUnsupportedFeature records after painting (SvgRenderSupport.Unsupported.cs), at most once per code with a count: svg-text-not-drawn for text it does not draw and svg-text-unsupported for text drawn without a feature it uses; a report never changes the pixels or fails the render, and SvgImageSource returns the reports of a linked file as Unsupported notes, or throws UnsupportedImageFeatureException when the request asks to. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet.Svg/SvgCodec.cs",
                "src/DemaConsulting.CanvasNet.Svg/SvgFontFace.cs",
                "src/DemaConsulting.CanvasNet.Svg/SvgFontStyle.cs",
                "src/DemaConsulting.CanvasNet.Svg/SvgLoadOptions.cs",
                "src/DemaConsulting.CanvasNet.Svg/SvgImageSource.cs",
                "src/DemaConsulting.CanvasNet/Codecs/ImageInfo.cs",
                "src/DemaConsulting.CanvasNet.Svg/SvgPositionBinding.cs",
                "src/DemaConsulting.CanvasNet.Svg/SvgHint.cs",
                "src/DemaConsulting.CanvasNet.Svg/SvgUnsupportedFeature.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Attributes.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Bindings.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.ClippingAndMasking.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Core.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Elements.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Filters.Blend.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Filters.ColorMatrix.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Filters.ComponentTransfer.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Filters.Convolution.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Filters.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Filters.DisplacementMap.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Filters.DropShadow.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Filters.FeImage.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Filters.Lighting.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Filters.Morphology.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Filters.Tile.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Filters.Turbulence.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Fonts.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.FontSize.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Gradients.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Hints.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Image.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Lengths.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Markers.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Paint.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Parsing.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.PathRender.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Patterns.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.PreserveAspectRatio.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Shapes.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Text.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.TextLayout.cs",
                "src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgRenderSupport.Unsupported.cs"
            );
            testFiles = (
                "test/DemaConsulting.CanvasNet.Svg.Tests/SvgCodecTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/SvgFixtureTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/SvgSystemIntegrationTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/SvgImageResamplingTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/SvgImageResolverTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/SvgImageSourceTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/SvgPatternTileSmoothingTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/SvgDefaultFontTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/SvgLengthUnitTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/SvgFontSizeTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/SvgLengthTestSupport.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/SvgPositionBindingTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/SvgArrowTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/SvgTextLayoutTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/SvgUnsupportedFeatureTests.cs"
            );
            designFiles = ("docs/design/canvas-net-svg/svg-codec.md");
            verificationFiles = ("docs/verification/canvas-net-svg/svg-codec.md");
            requirementFiles = ("docs/reqstream/canvas-net-svg/svg-codec.yaml");
        }
        comment /* src/DemaConsulting.CanvasNet/Codecs/ImageInfo.cs: cross-package: shared header-only probe result type in the core DemaConsulting.CanvasNet package */

        // The codec decodes and returns image headers with the codecs, fills and strokes paths, resolves the fonts of text, and loads the images that an SVG links through the image sources
        dependency usesCodecs from SvgCodec to CanvasNet_CodecsSubsystem::Codecs;
        dependency usesDrawing from SvgCodec to CanvasNet_DrawingSubsystem::Drawing;
        dependency usesFonts from SvgCodec to CanvasNet_FontsSubsystem::Fonts;
        dependency usesImageSources from SvgCodec to CanvasNet_ImageSourcesSubsystem::ImageSources;
        // Every load reads the document into the typed model and renders the model: the one render path
        dependency usesSerialization from SvgCodec to CanvasNetSvg_SerializationSubsystem::SerializationSubsystem;
        dependency usesModelRenderer from SvgCodec to CanvasNetSvg_ModelRendererSubsystem::ModelRendererSubsystem;
    }
}
