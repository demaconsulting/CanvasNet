package CanvasNetViewer_SvgFlattener {
    private import SoftwareItemMetadata::*;

    part def SvgFlattener {
        doc /* The flatten operation of the library: given the probed facts of an SVG drawing and a request, it reads the drawing into the typed SVG model (SvgReader; the one in-memory SVG representation of the library, which reads, composes, renders, and writes a drawing, so no XML tree and no text is edited), draws that model once with the SVG renderer and a recording image resolver over the resolver of the render operation (links relative to the folder of the drawing, under FlattenRequest.FileAccess, AllowAll by default, null refused; a link the policy denies is not flattened and is the warning image-access-denied, or with Strict the error file-access-denied; the limits of 64 pictures, 4 levels, cycles, fragments, and the pixel budget apply), and draws every link the drawing shows that names a Mermaid or PlantUML diagram, a MathML equation, an OpenSCAD model, a Vega-Lite chart, a page of a PDF, PPTX, or VSDX document, or an SVG file that links one at any depth, at its placement size through the viewBox and every transform times the scale of the request, keeping each as vector graphics spliced into the copy in place of its image element when its kind can be written as SVG (a MathML equation, a Mermaid diagram, a PlantUML diagram, a Vega-Lite chart, and every kind that gains an SVG producer: the resolver's source for the link produces the typed model with the options the pixels would be drawn with and hands it to a VectorSink; SvgPictureSplicer builds a group of model nodes that carries over what the element says about the picture, clips to the box, maps the viewBox with the preserveAspectRatio (defer included, kept by the model), states every inherited property as a separate document would have it, and prefixes every id and every typed reference to one) or as a PNG picture otherwise, and a linked SVG file that links such a file (or any linked SVG file in a self-contained copy) is flattened as a model and spliced the same way, with today's embedding as the fallback and the warning svg-flatten-vector-fallback; FlattenedImage.Mode reports each picture as vector, raster, or mixed. It finds the link of every image element of the model (href, else xlink:href, with its line), edits the model (the elements of the vector pictures become the groups and the links of the other pictures become PNG data URIs; when the copy is in another folder the relative links that are left are rebased), and writes the model once with SvgWriter, staged next to the output and moved into place; the copy is standard SVG, so what the model does not carry (a metadata element, a script, a foreignObject, the private elements of an editor) is dropped and reported as a warning with its line (an error with Strict), and comments, formatting, and a style sheet (its values are resolved onto the elements) are not kept. It writes nothing when nothing is replaced, reports a link to such a file that the drawing never shows as the warning svg-flatten-image-not-drawn, applies the strict policy of render, and refuses a copy over the output limit with size-limit. The unit includes the FlattenRequest, FlattenedImage, RebasedLink, and FlattenResult records. It is the library form of the flatten command of the canvasnet tool. Position bindings of the drawing are baked from the captured pictures (SvgFlattener.Compose.cs): the recorder draws each bound link once with the positions its bindings select, a binding pass of the SVG renderer over captured-size blank surfaces with the recorded positions resolves every binding through its own image placement without drawing any linked file again, the resolved numbers are written into the coordinates of the element of the model, the consumed binding is removed from it, FlattenResult counts ResolvedBindings and UnresolvedBindings, and with Strict a binding that fails is svg-binding-failed before anything is written. With FlattenRequest.SelfContained (SvgFlattener.Inline.cs) the copy also embeds every local file the drawing links, so it needs no other file: a PNG, JPEG, or GIF file as a data URI of its own bytes after its signature is checked and it decodes with the codec of render (a file broken after its signature is an error, as in render), a WebP file as a data URI of its own bytes after its signature alone is checked (CanvasNet cannot decode WebP, but the readers of the copy can, so the resolver's unknown-format note of a local WebP link is left out), a BMP, TIFF, or JPEG 2000 file as a PNG of its first picture at its own size, and an SVG file by splicing it into the copy as vector graphics with its own local links embedded the same way (the query and fragment of an embedded link are not kept); data URIs, same-document and network links, and a file of an unknown kind stay as written. The embedded files are read through one core FileReferenceResolver under the file-access policy, with at most 64 files, 4 levels, cycles stopped, and a pixel budget for the pictures it decodes to check or convert, a file that cannot be embedded keeps its link with the note of render (an error with Strict), FlattenResult.Inlined lists the embedded links, and the copy is written whenever the drawing has a local link; without the option nothing changes. In memory (SvgFlattener.Memory.cs, internal FlattenInMemory) the same flatten runs on a drawing given as bytes and a logical location with a FileScope resolver in place of the file system: the drawing, every linked file and every nested drawing are read through the resolver relative to the location of the file that holds the link, the copy is always self-contained, no link is rebased and the copy is returned as text and never written, so the flatten of a file is unchanged. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet.Viewer/Imaging/SvgFlattener.cs",
                "src/DemaConsulting.CanvasNet.Viewer/Imaging/SvgFlattener.Links.cs",
                "src/DemaConsulting.CanvasNet.Viewer/Imaging/SvgFlattener.Compose.cs",
                "src/DemaConsulting.CanvasNet.Viewer/Imaging/SvgFlattener.Recorder.cs",
                "src/DemaConsulting.CanvasNet.Viewer/Imaging/SvgFlattener.Inline.cs",
                "src/DemaConsulting.CanvasNet.Viewer/Imaging/SvgFlattener.Vector.cs",
                "src/DemaConsulting.CanvasNet.Viewer/Imaging/SvgFlattener.Memory.cs",
                "src/DemaConsulting.CanvasNet.Viewer/Imaging/SvgPictureSplicer.cs",
                "src/DemaConsulting.CanvasNet.Viewer/Imaging/SvgPictureSplicer.Ids.cs",
                "src/DemaConsulting.CanvasNet.Viewer/Imaging/SvgPictureSplicer.Safety.cs",
                "src/DemaConsulting.CanvasNet.Viewer/Imaging/SvgPictureSplicer.Style.cs",
                "src/DemaConsulting.CanvasNet.Viewer/Imaging/VectorSink.cs"
            );
            testFiles = (
                "test/DemaConsulting.CanvasNet.Viewer.Tests/Imaging/SvgFlattenerTests.cs",
                "test/DemaConsulting.CanvasNet.Viewer.Tests/Imaging/SvgFlattenerLinkTests.cs",
                "test/DemaConsulting.CanvasNet.Viewer.Tests/Imaging/SvgFlattenerBindingTests.cs",
                "test/DemaConsulting.CanvasNet.Viewer.Tests/Imaging/SvgFlattenerModelTests.cs",
                "test/DemaConsulting.CanvasNet.Viewer.Tests/Imaging/SvgFlattenerSelfContainedTests.cs",
                "test/DemaConsulting.CanvasNet.Viewer.Tests/Imaging/SvgFlattenerVectorTests.cs",
                "test/DemaConsulting.CanvasNet.Viewer.Tests/Imaging/SvgFlattenerVectorIsolationTests.cs",
                "test/DemaConsulting.CanvasNet.Viewer.Tests/Imaging/SvgFlattenerVectorParityTests.cs",
                "test/DemaConsulting.CanvasNet.Viewer.Tests/Imaging/SvgPictureSplicerTests.cs"
            );
            designFiles = ("docs/design/canvas-net-viewer/imaging/svg-flattener.md");
            verificationFiles = ("docs/verification/canvas-net-viewer/imaging/svg-flattener.md");
            requirementFiles = ("docs/reqstream/canvas-net-viewer/imaging/svg-flattener.yaml");
        }

        // The flatten resolves the pictures through the loader (the resolver of render, the SVG producers, and the notes)
        dependency usesSourceLoader from SvgFlattener to CanvasNetViewer_SourceLoader::SourceLoader;

        // The copy is published all or nothing through the writer of the render operation
        dependency usesImageWriter from SvgFlattener to CanvasNetViewer_ImageWriter::ImageWriter;

        // The drawing is read, edited, rendered, and written as the public document model of the Svg package, with friend access to its side table
        dependency usesSvgModel from SvgFlattener to CanvasNetSvg::CanvasNetSvgSystem;
    }

    // Creates the staged copy of the flattened drawing exclusively, without following a link
    dependency SvgFlattener to OtsDependencies::FileScope;
}
