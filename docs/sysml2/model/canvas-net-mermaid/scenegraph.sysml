package CanvasNetMermaid_MermaidScenegraphSubsystem {
    private import SoftwareItemMetadata::*;
    public import CanvasNetMermaid_MermaidSceneModel::*;
    public import CanvasNetMermaid_MermaidScenePainter::*;
    public import CanvasNetMermaid_MermaidSceneSvgBuilder::*;
    public import CanvasNetMermaid_MermaidScenePositions::*;

    part def MermaidScenegraph {
        doc /* The internal subsystem in the DemaConsulting.CanvasNet.Mermaid.Scenegraph namespace that is the last stage of the Mermaid pipeline and the only one that produces pixels, in two steps. The MermaidSceneModel unit is the immutable scene of a laid-out diagram in Mermaid's SVG coordinates and the assertion surface of the tests: Scene (the view box, the items in paint order, and the picture loader of the scene) with the items SceneGroup (translated children), ScenePath (SVG path commands with fill, fill rule, and stroke with dashes), SceneText (one line of styled runs at an anchor), and SceneImage (a picture filling a box), each with a role, Mermaid's element id, and the location of its construct; Scene.BoundsOf gives bounds as an SVG bounding box does and Scene.ToPath converts geometry to a core Path. The MermaidScenePainter unit draws a scene onto a core Surface over a background at a uniform or fitted placement with the public CanvasNet drawing API: anti-aliased fills (nonzero or even-odd), strokes with scaled width and dashes (an invalid or too fine pattern drawn solid), text in the standard fonts only (common family names mapped to the Liberation families, no installed fonts), and pictures from the scene's loader at device size stretched to their box; it charges every item to the painted-pixel limit before painting it (a located mermaid-limit-exceeded beyond it), skips geometry that is not finite or far outside every surface, and observes cancellation. The MermaidScenePositions unit reports the positions of the features that the renderers tag on the items of a scene (SceneItem.Position): the items of one kind and id merged into one feature with the union of their geometry bounds, aimed at an explicit aim, the arc-length midpoint of an edge or a message, or the center of the box, ordered by kind, source line, and drawing order, and mapped by the placement to the pixels of the surface. The MermaidSceneSvgBuilder unit writes the same scene as the typed SVG document of the Svg package (paths, text, shadow filters, and embedded pictures, with the placement as one group transform) with the drawing rules of the painter, for every diagram type. The subsystem is original work and is internal; the Rendering and Flowchart subsystems build scenes and MermaidDocument paints them (or writes them as SVG) and reports their positions. As of this release, its constituent units are MermaidSceneModel, MermaidScenePainter, MermaidSceneSvgBuilder, and MermaidScenePositions. */

        metadata info : SoftwareInfo {
            testFiles = ("test/DemaConsulting.CanvasNet.Mermaid.Tests/Scenegraph/ScenegraphTests.cs");
            designFiles = ("docs/design/canvas-net-mermaid/scenegraph.md");
            verificationFiles = ("docs/verification/canvas-net-mermaid/scenegraph.md");
            requirementFiles = ("docs/reqstream/canvas-net-mermaid/scenegraph.yaml");
        }

        part mermaidSceneModel : MermaidSceneModel;
        part mermaidScenePainter : MermaidScenePainter;
        part mermaidSceneSvgBuilder : MermaidSceneSvgBuilder;
        part mermaidScenePositions : MermaidScenePositions;
    }
}
