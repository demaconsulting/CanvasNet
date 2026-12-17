package CanvasNetVegaLite_VegaLiteSceneSvgBuilder {
    private import SoftwareItemMetadata::*;
    private import CanvasNetVegaLite_VegaLiteSceneModel::*;
    private import CanvasNetVegaLite_ScenePainter::*;

    part def VegaLiteSceneSvgBuilder {
        doc /* The internal SceneSvgBuilder of the VegaLite Scenegraph subsystem (a sealed partial class in SceneSvgBuilder.cs, SceneSvgBuilder.Paint.cs, SceneSvgBuilder.Text.cs, and SceneSvgBuilder.Images.cs): the producer of the typed SVG document of a chart, the fourth producer of the internal typed model of the Svg package. It reads the scene that ScenePainter paints and the same placement and builds an SvgDocument of the picture size (width, height, and a matching view box, with the title of the chart as the title): a defs with the clip paths and gradients, the background of the scene as the first rectangle unless it is transparent, then one group that holds the items in the units of the scene with the placement as its transform (none for the identity). Each scene group becomes a group with its translation, its background (a box filled and stroked as the painter draws it) first, and, with a clip, its children inside a group whose clip-path is a clipPath of the clip rectangle; each rectangle becomes an SvgRect (an SvgPath for per-corner radii), each rule an SvgLine, each path of points an SvgPolyline or SvgPolygon and each path of commands an SvgPath of the painter's geometry, each arc an SvgPath of the arc geometry translated to its center, each trail one SvgPath of the capsules of all its runs, and each symbol an SvgCircle or an SvgPath placed by its position and rotation, with the fill (the opacities folded into the alpha, or a linear gradient in the user space of the item placed on the bounding box of its geometry as the painter places it), the stroke (width, cap, join, miter limit, and the dash pattern and offset the painter would not draw solid), and its role as the class; each line of a text item becomes an SvgText on its baseline with preserved white space, the anchor of the scene, the bundled Liberation font family of the face the measurer chose first and then its installed equivalents and a CSS generic family, the size, weight (700 for bold), style, and fill, and a rotated item is a group that turns about its position; each picture of an image mark becomes an SvgImage of the box the painter draws it in with the opacity of the item and a PNG data URI of the picture the resolver gave, the pixels counted against the painted-pixel limit. What the painter does not draw is not written, nor is a number that is not finite as a single; a character that XML cannot carry is written as U+FFFD with the warning vl-text-missing-glyph; a picture the resolver does not give is reported by the loader as vl-mark-image-unresolved; an item of an unknown kind fails with a located VegaLiteRenderException; cancellation is checked before every item. Styles are interned per document. One build per instance; the entry points are VegaLiteDocument.RenderSvg (the same pipeline, size, and fit as Render) and the record VegaLiteSvgPicture that writes the document through the SvgWriter. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet.VegaLite/Scenegraph/SceneSvgBuilder.cs",
                "src/DemaConsulting.CanvasNet.VegaLite/Scenegraph/SceneSvgBuilder.Paint.cs",
                "src/DemaConsulting.CanvasNet.VegaLite/Scenegraph/SceneSvgBuilder.Text.cs",
                "src/DemaConsulting.CanvasNet.VegaLite/Scenegraph/SceneSvgBuilder.Images.cs"
            );
            testFiles = (
                "test/DemaConsulting.CanvasNet.VegaLite.Tests/Scenegraph/SceneSvgBuilderTests.cs",
                "test/DemaConsulting.CanvasNet.VegaLite.Tests/VegaLiteSvgExportTests.cs",
                "test/DemaConsulting.CanvasNet.VegaLite.Tests/VegaLiteSvgParityTests.cs",
                "test/DemaConsulting.CanvasNet.VegaLite.Tests/VegaLiteSvgCharts.cs"
            );
            designFiles = ("docs/design/canvas-net-vega-lite/scenegraph/scene-svg-builder.md");
            verificationFiles = ("docs/verification/canvas-net-vega-lite/scenegraph/scene-svg-builder.md");
            requirementFiles = ("docs/reqstream/canvas-net-vega-lite/scenegraph/scene-svg-builder.yaml");
        }

        // The builder draws the items of the scene with the placement, the geometry, and the drawing rules of the painter
        dependency usesSceneModel from VegaLiteSceneSvgBuilder to VegaLiteSceneModel;
        dependency usesScenePainter from VegaLiteSceneSvgBuilder to ScenePainter;

        // The document it builds and the text it writes are the internal typed model of the Svg package (friend access)
        dependency usesSvgDocumentModel from VegaLiteSceneSvgBuilder to CanvasNetSvg_SvgDocumentModel::SvgDocumentModel;
        dependency usesSvgStyleModel from VegaLiteSceneSvgBuilder to CanvasNetSvg_SvgStyleModel::SvgStyleModel;
        dependency usesSvgWriter from VegaLiteSceneSvgBuilder to CanvasNetSvg_SvgWriter::SvgWriter;

        // Colors come from the core canvas, the outline of a path is a core path, and the pictures are encoded as PNG
        dependency usesCanvas from VegaLiteSceneSvgBuilder to CanvasNet_CanvasSubsystem::Canvas;
        dependency usesGeometry from VegaLiteSceneSvgBuilder to CanvasNet_GeometrySubsystem::Geometry;
        dependency usesFonts from VegaLiteSceneSvgBuilder to CanvasNet_FontsSubsystem::Fonts;
        dependency usesCodecs from VegaLiteSceneSvgBuilder to CanvasNet_CodecsSubsystem::Codecs;
    }
}
