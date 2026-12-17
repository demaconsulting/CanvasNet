package CanvasNetViewer_ImageRenderer {
    private import SoftwareItemMetadata::*;

    part def ImageRenderer {
        doc /* The render operation of the library: given the facts of a probed source and a request, it checks everything that needs no pixels first (the page, the plan of the outputs, the output format, and every output path against the input and the overwrite policy), opens the source once, loads each requested page, applies the operations of the request with the ImagePipeline, maps the anchors of a model through the applied steps, encodes each page to a temporary file with the ImageWriter, and only when every page was encoded publishes all the outputs together, so a failure leaves no new or partial output. It reports for each page its number, the facts of the source, the diagnostics, the printed text of a model, the operations applied, the file written, and the anchors. The unit includes the RenderRequest, RenderedPage, and RenderResult records. It is the library form of the render command and of the verb commands crop, resize, rotate, flip, and pad of the canvasnet tool. A page that the fragment of the input names (the Selection of its SourceInfo) replaces the page of the options and is the only page rendered, whatever AllPages says. When the request asks for feature positions (SourceOptions.Positions), RenderedPage.Positions carries the positions of the loaded page mapped by the ImagePipeline through the applied steps into the written image, and RenderedPage.PositionsTruncated tells whether matches were left out. For an SVG output format (SvgOutput, in ImageRenderer.SvgOutput.cs) it writes the SVG of a MathML equation, a Mermaid diagram, a PlantUML diagram, a Vega-Lite chart, or an SVG drawing that the SourceLoader produces through the typed SVG model, in place of pixels, with the same output checks and the same all-or-nothing publication; the picture size and the facts of the source are those of the raster picture (a Mermaid picture whose node pictures enlarge the layout reports the drawn size), pixel operations are refused, and any other kind is an unsupported-format error. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet.Viewer/Imaging/ImageRenderer.cs",
                "src/DemaConsulting.CanvasNet.Viewer/Imaging/ImageRenderer.SvgOutput.cs"
            );
            testFiles = (
                "test/DemaConsulting.CanvasNet.Viewer.Tests/Imaging/ImageRendererTests.cs",
                "test/DemaConsulting.CanvasNet.Viewer.Tests/Imaging/ImageRendererSvgOutputTests.cs",
                "test/DemaConsulting.CanvasNet.Viewer.Tests/Imaging/ImageRendererSvgOutputPlantUmlTests.cs",
                "test/DemaConsulting.CanvasNet.Viewer.Tests/Imaging/ImageRendererSvgOutputMermaidTests.cs",
                "test/DemaConsulting.CanvasNet.Viewer.Tests/Imaging/ImageRendererSvgOutputVegaLiteTests.cs"
            );
            designFiles = ("docs/design/canvas-net-viewer/imaging/image-renderer.md");
            verificationFiles = ("docs/verification/canvas-net-viewer/imaging/image-renderer.md");
            requirementFiles = ("docs/reqstream/canvas-net-viewer/imaging/image-renderer.yaml");
        }
    }
}
