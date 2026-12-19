package CanvasNetViewer_MontageBuilder {
    private import SoftwareItemMetadata::*;

    part def MontageBuilder {
        doc /* The montage operation of the library: given the probed facts of several sources and a request, it plans one cell for each source (or for each page of a document when every page is asked for), calculates the layout with the ContactSheet (refusing a sheet larger than the maximum size before any source is decoded), checks the output against the inputs, opens each source in turn, loads its page into its cell (a vector source rendered at the cell size, a raster source fitted), adds it to the sheet with its label (the file name, and the page number of a document page), disposes it before the next, and publishes the finished sheet with the ImageWriter, so the memory in use is the sheet and one source. It reports the layout, the file written, and the position, size, label, and mode (vector or raster) of every cell. The unit includes the MontageRequest, MontageCell, and MontageResult records. It is the library form of the montage command of the canvasnet tool. An input with a fragment (the Selection of its SourceInfo) is drawn with the page, the model variables and view, and the chart parameters of that fragment over the options of the request, a page the fragment names is the one cell of the input, and the label of the cell shows the fragment (file name, number sign, fragment, and no page number when the fragment names the page). When the output is an SVG (the extension, or the format of the write options) the same plan and layout are written as one SVG through the typed SVG model and its writer: an input that can be written as SVG (a MathML equation, a Mermaid or PlantUML diagram, a Vega-Lite chart, an SVG drawing flattened self-contained) is spliced into its cell as vector graphics by the splicer of the SvgFlattener unit, with the ids prefixed per cell, and every other input, and every input that cannot be spliced (a warning), is a PNG picture of the pixels its cell has in the sheet of pixels; labels are text at the position, size, and color of the pixel labels; the size of the sheet is charged against the output limit of the request as it grows, and the elements and depth stay within those of the SVG reader. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet.Viewer/Imaging/MontageBuilder.cs",
                "src/DemaConsulting.CanvasNet.Viewer/Imaging/MontageBuilder.Svg.cs"
            );
            testFiles = (
                "test/DemaConsulting.CanvasNet.Viewer.Tests/Imaging/MontageBuilderTests.cs",
                "test/DemaConsulting.CanvasNet.Viewer.Tests/Imaging/MontageBuilderSvgTests.cs",
                "test/DemaConsulting.CanvasNet.Viewer.Tests/Imaging/MontageBuilderSvgParityTests.cs"
            );
            designFiles = ("docs/design/canvas-net-viewer/imaging/montage-builder.md");
            verificationFiles = ("docs/verification/canvas-net-viewer/imaging/montage-builder.md");
            requirementFiles = ("docs/reqstream/canvas-net-viewer/imaging/montage-builder.yaml");
        }

        // The layout, the pixels of a cell, and the label placement are those of the contact sheet
        dependency usesContactSheet from MontageBuilder to CanvasNetViewer_ContactSheet::ContactSheet;

        // Each source is opened, loaded into its box, and written as SVG through the loader
        dependency usesSourceLoader from MontageBuilder to CanvasNetViewer_SourceLoader::SourceLoader;

        // The sheet is published all or nothing through the writer (the pixels, or the staged SVG text)
        dependency usesImageWriter from MontageBuilder to CanvasNetViewer_ImageWriter::ImageWriter;

        // A vector cell is spliced by the splicer of the flatten, and an SVG file is flattened self-contained for it
        dependency usesSvgFlattener from MontageBuilder to CanvasNetViewer_SvgFlattener::SvgFlattener;

        // The SVG sheet is built and written as the public document model of the Svg package, with friend access to its side table
        dependency usesSvgModel from MontageBuilder to CanvasNetSvg::CanvasNetSvgSystem;
    }
}
