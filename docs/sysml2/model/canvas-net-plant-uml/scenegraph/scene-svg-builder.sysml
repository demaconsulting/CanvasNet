package CanvasNetPlantUml_PlantUmlSceneSvgBuilder {
    private import SoftwareItemMetadata::*;
    private import CanvasNetPlantUml_PlantUmlSceneModel::*;
    private import CanvasNetPlantUml_PlantUmlTextLayout::*;
    private import CanvasNetPlantUml_PlantUmlScenePainter::*;

    part def PlantUmlSceneSvgBuilder {
        doc /* The internal static SceneSvgBuilder of the PlantUML Scenegraph subsystem (SceneSvgBuilder.cs): the producer of the typed SVG document of a diagram, the second producer of the internal typed model of the Svg package. It reads the scene that ScenePainter paints and the same placement and builds an SvgDocument of the picture size (width, height, and a matching view box, with the title of the diagram as the title): the background of the call as the first rectangle unless it is transparent, then one group that holds the items in the units of the scene with the placement as its transform (none for the identity). Each path item becomes an SvgPath with its geometry, fill or none, and, when the painter would draw a stroke, the stroke color, width, miter limit 10, and the dash pattern the painter would not draw solid, with its role as the class; each text item becomes an SvgText at the start of the line on its baseline with preserved white space, with one SvgTspan and an explicit x per run for a line of several runs, the bundled Liberation font family first and then its installed equivalents and a CSS generic family (Liberation Sans, Arial, Helvetica, sans-serif; Liberation Serif, Times New Roman, Times, serif; Liberation Mono, Courier New, Courier, monospace), the size, weight (700 for bold), style, and fill; an underlined or struck run adds an SvgRect bar of the painter's geometry. What the painter does not draw is not written; a character that XML cannot carry is written as U+FFFD with the warning plantuml-text-missing-glyph; an item of an unknown kind fails with plantuml-render-failed; cancellation is checked before every item. Styles are interned per document. Stateless and thread-safe; the entry points are PlantUmlDocument.RenderSvg (the same pipeline, size, and fit as Render, without the painted-pixel limit) and the record PlantUmlSvgPicture that writes the document through the SvgWriter. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.CanvasNet.PlantUml/Scenegraph/SceneSvgBuilder.cs");
            testFiles = (
                "test/DemaConsulting.CanvasNet.PlantUml.Tests/Scenegraph/SceneSvgBuilderTests.cs",
                "test/DemaConsulting.CanvasNet.PlantUml.Tests/PlantUmlSvgExportTests.cs",
                "test/DemaConsulting.CanvasNet.PlantUml.Tests/PlantUmlSvgParityTests.cs"
            );
            designFiles = ("docs/design/canvas-net-plant-uml/scenegraph/scene-svg-builder.md");
            verificationFiles = ("docs/verification/canvas-net-plant-uml/scenegraph/scene-svg-builder.md");
            requirementFiles = ("docs/reqstream/canvas-net-plant-uml/scenegraph/scene-svg-builder.yaml");
        }

        // The builder draws the items of the scene with the placement and the drawing rules of the painter, and the font face of the text layout
        dependency usesSceneModel from PlantUmlSceneSvgBuilder to PlantUmlSceneModel;
        dependency usesScenePainter from PlantUmlSceneSvgBuilder to PlantUmlScenePainter;
        dependency usesTextLayout from PlantUmlSceneSvgBuilder to PlantUmlTextLayout;

        // The document it builds and the text it writes are the internal typed model of the Svg package (friend access)
        dependency usesSvgDocumentModel from PlantUmlSceneSvgBuilder to CanvasNetSvg_SvgDocumentModel::SvgDocumentModel;
        dependency usesSvgStyleModel from PlantUmlSceneSvgBuilder to CanvasNetSvg_SvgStyleModel::SvgStyleModel;
        dependency usesSvgWriter from PlantUmlSceneSvgBuilder to CanvasNetSvg_SvgWriter::SvgWriter;

        // Colors come from the core canvas, and the outline of a path is a core path
        dependency usesCanvas from PlantUmlSceneSvgBuilder to CanvasNet_CanvasSubsystem::Canvas;
        dependency usesGeometry from PlantUmlSceneSvgBuilder to CanvasNet_GeometrySubsystem::Geometry;
    }
}
