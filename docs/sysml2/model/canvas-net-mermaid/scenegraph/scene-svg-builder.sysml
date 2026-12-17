package CanvasNetMermaid_MermaidSceneSvgBuilder {
    private import SoftwareItemMetadata::*;
    private import CanvasNetMermaid_MermaidSceneModel::*;
    private import CanvasNetMermaid_MermaidScenePainter::*;

    part def MermaidSceneSvgBuilder {
        doc /* The internal SceneSvgBuilder of the Mermaid Scenegraph subsystem (a sealed partial class in SceneSvgBuilder.cs, SceneSvgBuilder.Text.cs, SceneSvgBuilder.Shadow.cs, and SceneSvgBuilder.Images.cs): the producer of the typed SVG document of a diagram of every type this version draws, the third producer of the internal typed model of the Svg package. It reads the scene that ScenePainter paints and the same placement and builds an SvgDocument of the picture size (width, height, and a matching view box, with the title of the diagram as the title): a defs with the shadow filters, the background of the call as the first rectangle unless it is transparent, then one group that holds the items in the units of the scene with the placement as its transform (none for the identity). Each scene group becomes a group with its translation; each path item becomes an SvgPath with its geometry, fill or none, fill rule, and, when the painter would draw a stroke, the stroke color, width, cap, join, and the dash pattern and offset the painter would not draw solid, with its role as the class; a drop shadow becomes an feDropShadow filter of the offset, blur, and color of the scene over a region that holds the shape and the moved shadow with the reach of the painter's blur, which the path refers to; each text item becomes an SvgText on its baseline with preserved white space, the anchor of the scene for one run or one SvgTspan at the measured start of each run for several, the bundled Liberation font family of the face the call's font resolver chose first and then its installed equivalents and a CSS generic family (Liberation Sans, Arial, Helvetica, sans-serif; Liberation Serif, Times New Roman, Times, serif; Liberation Mono, Courier New, Courier, monospace), the size, weight (700 for bold), style, fill, and the stroke of the line; an underlined run adds an SvgPath bar of the painter's geometry and a rotated line is a group that turns about the pivot; each picture becomes an SvgImage of the box the painter fills (not preserving the aspect ratio) with the opacity of the item and a PNG data URI of the picture that the loader of the scene gives at that device size, the pixels counted against the painted-pixel limit before the picture is loaded. What the painter does not draw is not written; a character that XML cannot carry is written as U+FFFD with the warning mermaid-text-missing-glyph; a picture that cannot be written is reported as mermaid-image-unresolved; an item of an unknown kind fails with mermaid-render-failed; cancellation is checked before every item. Styles are interned per document. One build per instance; the entry points are MermaidDocument.RenderSvg (the same pipeline, size, and fit as Render) and the record MermaidSvgPicture that writes the document through the SvgWriter. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet.Mermaid/Scenegraph/SceneSvgBuilder.cs",
                "src/DemaConsulting.CanvasNet.Mermaid/Scenegraph/SceneSvgBuilder.Text.cs",
                "src/DemaConsulting.CanvasNet.Mermaid/Scenegraph/SceneSvgBuilder.Shadow.cs",
                "src/DemaConsulting.CanvasNet.Mermaid/Scenegraph/SceneSvgBuilder.Images.cs"
            );
            testFiles = (
                "test/DemaConsulting.CanvasNet.Mermaid.Tests/Scenegraph/SceneSvgBuilderTests.cs",
                "test/DemaConsulting.CanvasNet.Mermaid.Tests/MermaidSvgExportTests.cs",
                "test/DemaConsulting.CanvasNet.Mermaid.Tests/MermaidSvgParityTests.cs"
            );
            designFiles = ("docs/design/canvas-net-mermaid/scenegraph/scene-svg-builder.md");
            verificationFiles = ("docs/verification/canvas-net-mermaid/scenegraph/scene-svg-builder.md");
            requirementFiles = ("docs/reqstream/canvas-net-mermaid/scenegraph/scene-svg-builder.yaml");
        }

        // The builder draws the items of the scene with the placement and the drawing rules of the painter
        dependency usesSceneModel from MermaidSceneSvgBuilder to MermaidSceneModel;
        dependency usesScenePainter from MermaidSceneSvgBuilder to MermaidScenePainter;

        // The document it builds and the text it writes are the internal typed model of the Svg package (friend access)
        dependency usesSvgDocumentModel from MermaidSceneSvgBuilder to CanvasNetSvg_SvgDocumentModel::SvgDocumentModel;
        dependency usesSvgFilterModel from MermaidSceneSvgBuilder to CanvasNetSvg_SvgFilterModel::SvgFilterModel;
        dependency usesSvgStyleModel from MermaidSceneSvgBuilder to CanvasNetSvg_SvgStyleModel::SvgStyleModel;
        dependency usesSvgWriter from MermaidSceneSvgBuilder to CanvasNetSvg_SvgWriter::SvgWriter;

        // Colors come from the core canvas, the outline of a path is a core path, the runs are measured with the fonts and the rendering text measure, and the pictures are encoded as PNG
        dependency usesCanvas from MermaidSceneSvgBuilder to CanvasNet_CanvasSubsystem::Canvas;
        dependency usesGeometry from MermaidSceneSvgBuilder to CanvasNet_GeometrySubsystem::Geometry;
        dependency usesFonts from MermaidSceneSvgBuilder to CanvasNet_FontsSubsystem::Fonts;
        dependency usesRendering from MermaidSceneSvgBuilder to CanvasNet_RenderingSubsystem::Rendering;
        dependency usesCodecs from MermaidSceneSvgBuilder to CanvasNet_CodecsSubsystem::Codecs;
    }
}
