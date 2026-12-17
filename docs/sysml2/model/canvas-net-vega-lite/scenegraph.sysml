package CanvasNetVegaLite_VegaLiteScenegraphSubsystem {
    private import SoftwareItemMetadata::*;
    public import CanvasNetVegaLite_VegaLiteSceneModel::*;
    public import CanvasNetVegaLite_ScenePainter::*;
    public import CanvasNetVegaLite_ArcGeometry::*;
    public import CanvasNetVegaLite_CssPaint::*;
    public import CanvasNetVegaLite_SymbolPathParser::*;
    public import CanvasNetVegaLite_VegaLiteScenePositions::*;
    public import CanvasNetVegaLite_VegaLiteSceneSvgBuilder::*;

    part def VegaLiteScenegraph {
        doc /* The internal subsystem in the DemaConsulting.CanvasNet.VegaLite.Scenegraph namespace where a chart becomes pixels in two steps. The VegaLiteSceneModel unit is the immutable scene that is the assertion surface of the tests: Scene (canvas size, background, root group), the items SceneGroup (a coordinate system with its own background, border, and optional clip), SceneRect, SceneRule, ScenePath (points, or absolute segments of moves, lines, cubic Beziers, and closes), SceneSymbol, SceneText, SceneArc, and SceneTrail, each with a stable role and paints as CSS color strings, SceneBounds, and the SceneBudget that bounds the item count (charged before each item is created); enumeration is iterative in drawing order. The ScenePainter unit draws a scene onto a core Surface with the public CanvasNet drawing API only (fills, strokes, dashes, miter limits, opacity, rotation, a uniform scale and fit-and-center placement, fractional-coverage clipping through a transparent layer, symbols, paths with curved segments, arcs, trails, and filled text), deterministically and in the item's own units. The ArcGeometry unit builds the d3-shape outline of an arc (sector, ring, full circle, pad angle, and corner radius) as a core Path centered at the origin; the painter translates it to the center of each SceneArc. The CssPaint unit resolves a chart paint and an opacity to a core color (none, unparseable, and fully transparent paints draw nothing) with the shared CSS color grammar of the core CssColor unit, without throwing for bad text. The SymbolPathParser unit parses the SVG path data of a custom symbol shape the way vega-scenegraph does and draws it scaled by the symbol radius with its bounds; a path that does not parse is reported as vl-shape-path-invalid and drawn as a circle by the painter. The VegaLiteScenePositions unit reports the positions of the titles, views, axes, legends, and marks of a laid-out chart from the tags of the scene (the ScenePositionTag of a guide group, the recorded row of a mark item, the context of its marks group, and the vertices of a path or trail): canonical view paths, deterministic ids, the normalized values and data fields of a mark, and the box and attachment pixel of each mark type, mapped by the placement. The VegaLiteSceneSvgBuilder unit writes the same scene as the typed SVG document of the Svg package (rectangles, lines, paths, text, clip paths, gradients, and embedded pictures, with the placement as one group transform) with the drawing rules and the geometry of the painter. The subsystem is internal; its entry points are called by the builders and by VegaLiteDocument, which paints the scene or writes it as SVG. As of this release, its constituent units are VegaLiteSceneModel, ScenePainter, ArcGeometry, CssPaint, SymbolPathParser, VegaLiteScenePositions, and VegaLiteSceneSvgBuilder. */

        metadata info : SoftwareInfo {
            testFiles = (
                "test/DemaConsulting.CanvasNet.VegaLite.Tests/Scenegraph/SceneModelTests.cs",
                "test/DemaConsulting.CanvasNet.VegaLite.Tests/Scenegraph/ScenePainterTests.cs",
                "test/DemaConsulting.CanvasNet.VegaLite.Tests/Scenegraph/ScenePainterPathTests.cs",
                "test/DemaConsulting.CanvasNet.VegaLite.Tests/Scenegraph/ArcGeometryTests.cs",
                "test/DemaConsulting.CanvasNet.VegaLite.Tests/Scenegraph/CssPaintTests.cs",
                "test/DemaConsulting.CanvasNet.VegaLite.Tests/Scenegraph/SymbolPathParserTests.cs",
                "test/DemaConsulting.CanvasNet.VegaLite.Tests/Scenegraph/ScenePositionsTests.cs",
                "test/DemaConsulting.CanvasNet.VegaLite.Tests/Scenegraph/SceneSvgBuilderTests.cs"
            );
            designFiles = ("docs/design/canvas-net-vega-lite/scenegraph.md");
            verificationFiles = ("docs/verification/canvas-net-vega-lite/scenegraph.md");
            requirementFiles = ("docs/reqstream/canvas-net-vega-lite/scenegraph.yaml");
        }

        comment /* Within the CanvasNetVegaLite system the ScenePainter and ArcGeometry units of this subsystem are the only units that draw with or build the geometry of the core CanvasNet system (Surface, Rgba32, and CssColor of Canvas, PathFiller and PathStroker of Drawing, Path and PathBuilder of Geometry, TextRenderer of Rendering); the VegaLiteSceneModel unit depends on nothing but the base class library and the public location and exception types, and CssPaint needs only Rgba32 and CssColor. See the CanvasNetVegaLiteSystem dependencies. */

        part vegaLiteSceneModel : VegaLiteSceneModel;
        part scenePainter : ScenePainter;
        part arcGeometry : ArcGeometry;
        part cssPaint : CssPaint;
        part symbolPathParser : SymbolPathParser;
        part vegaLiteScenePositions : VegaLiteScenePositions;
        part vegaLiteSceneSvgBuilder : VegaLiteSceneSvgBuilder;
    }
}
