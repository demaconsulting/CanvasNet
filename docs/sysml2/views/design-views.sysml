// Views rendered into docs/design/generated/ for the Design document.
// Declares the CanvasNetDesignViews package and imports each system's facade package so each
// 'expose' statement can reference its target part def directly, except CanvasNetViewer: its
// facade re-exports a unit part def that is also named CanvasNetViewer, so the Viewer views
// expose their targets by qualified name instead. Per SysML2Tools syntax, 'expose' is only valid
// inside a named 'view' usage (not a 'view def' definition), and it - not
// 'render' - is what scopes the rendered diagram content. Every view is typed by a
// standard view definition of sysml2tools: an untyped view has its notation
// inferred from its name, so a name ending in 'SequenceView' or 'StateView' (such as
// 'MermaidSequenceView' and 'MermaidStateView') was drawn as a behavior diagram and rendered
// empty for a structural part def.
package CanvasNetDesignViews {
    private import StandardViewDefinitions::*;
    private import CanvasNet::*;
    private import CanvasNetCharts::*;
    private import CanvasNetLayout::*;
    private import CanvasNetMathMl::*;
    private import CanvasNetMermaid::*;
    private import CanvasNetPdf::*;
    private import CanvasNetPlantUml::*;
    private import CanvasNetPptx::*;
    private import CanvasNetRender3D::*;
    private import CanvasNetScad::*;
    private import CanvasNetSvg::*;
    private import CanvasNetTool::*;
    private import CanvasNetVegaLite::*;
    private import CanvasNetVsdx::*;

    // Several systems, so an interconnection view draws each system part def as a frame with its
    // direct subsystem and unit usages. Documentation is filtered out so the overview stays
    // readable. sysml2tools lays the exposed frames side by side in one row and has no option to
    // wrap them, so this view is wide; SoftwareDependencyView below draws the same systems compactly.
    view SoftwareStructureView : InterconnectionView {
        expose CanvasNet::CanvasNetSystem;
        expose CanvasNetSvg::CanvasNetSvgSystem;
        expose CanvasNetPdf::CanvasNetPdfSystem;
        expose CanvasNetPptx::CanvasNetPptxSystem;
        expose CanvasNetCharts::CanvasNetChartsSystem;
        expose CanvasNetVsdx::CanvasNetVsdxSystem;
        expose CanvasNetRender3D::CanvasNetRender3DSystem;
        expose CanvasNetScad::CanvasNetScadSystem;
        expose CanvasNetVegaLite::CanvasNetVegaLiteSystem;
        expose CanvasNetViewer::CanvasNetViewerSystem;
        expose CanvasNetLayout::CanvasNetLayoutSystem;
        expose CanvasNetMermaid::CanvasNetMermaidSystem;
        expose CanvasNetPlantUml::CanvasNetPlantUmlSystem;
        expose CanvasNetMathMl::CanvasNetMathMlSystem;
        expose CanvasNetTool::CanvasNetToolSystem;
        filter not (@SysML::Documentation);
    }

    // The dependencies between the systems: a general view draws each system part def as a box
    // and every dependency whose two ends are both exposed as a dashed arrow. Dependencies belong
    // to the units that use a system, so the units that originate a dependency on another system
    // are exposed next to the system boxes. Part usages are filtered out, or the general view
    // draws each one as its own box; the system boxes still list their parts. Documentation is
    // filtered out as in the overview.
    view SoftwareDependencyView : GeneralView {
        doc /* The dependencies between the CanvasNet systems, drawn from the units that declare them
         * (PptxDocument, ScadDocument, MermaidDocument, PlantUmlSvekLayout, CanvasNetViewer,
         * SourceLoader, Program, RenderCommand, PandocFilterEngine, and DependencyHasher) to the
         * systems they use. The dependencies on the subsystems of the core CanvasNet system (Canvas,
         * Codecs, Geometry, Drawing, Fonts, Rendering, Files, ImageSources, Positions, and
         * Packaging), which nearly every system uses, are omitted: those subsystems are not exposed,
         * so those edges are not drawn. */
        expose CanvasNetPptx_PptxDocument::PptxDocument;
        expose CanvasNetScad_ScadDocument::ScadDocument;
        expose CanvasNetMermaid_MermaidDocument::MermaidDocument;
        expose CanvasNetPlantUml_PlantUmlSvekLayout::PlantUmlSvekLayout;
        expose CanvasNetViewer_CanvasNetViewer::CanvasNetViewer;
        expose CanvasNetViewer_SourceLoader::SourceLoader;
        expose CanvasNetTool_Program::Program;
        expose CanvasNetTool_RenderCommand::RenderCommand;
        expose CanvasNetTool_PandocFilterEngine::PandocFilterEngine;
        expose CanvasNetTool_DependencyHasher::DependencyHasher;
        expose CanvasNet::CanvasNetSystem;
        expose CanvasNetSvg::CanvasNetSvgSystem;
        expose CanvasNetPdf::CanvasNetPdfSystem;
        expose CanvasNetPptx::CanvasNetPptxSystem;
        expose CanvasNetCharts::CanvasNetChartsSystem;
        expose CanvasNetVsdx::CanvasNetVsdxSystem;
        expose CanvasNetRender3D::CanvasNetRender3DSystem;
        expose CanvasNetScad::CanvasNetScadSystem;
        expose CanvasNetVegaLite::CanvasNetVegaLiteSystem;
        expose CanvasNetViewer::CanvasNetViewerSystem;
        expose CanvasNetLayout::CanvasNetLayoutSystem;
        expose CanvasNetMermaid::CanvasNetMermaidSystem;
        expose CanvasNetPlantUml::CanvasNetPlantUmlSystem;
        expose CanvasNetMathMl::CanvasNetMathMlSystem;
        expose CanvasNetTool::CanvasNetToolSystem;
        filter not (@SysML::Documentation);
        filter not (@SysML::PartUsage);
    }

    view CanvasNetView : InterconnectionView {
        expose CanvasNetSystem::**;
    }

    view CanvasNetSvgView : InterconnectionView {
        expose CanvasNetSvgSystem::**;
    }

    view CanvasNetSvgModelView : InterconnectionView {
        expose ModelSubsystem::**;
    }

    view CanvasNetSvgSerializationView : InterconnectionView {
        expose SerializationSubsystem::**;
    }

    view CanvasNetSvgModelRendererView : InterconnectionView {
        expose ModelRendererSubsystem::**;
    }

    view CanvasNetPdfView : InterconnectionView {
        expose CanvasNetPdfSystem::**;
    }

    view CanvasNetPptxView : InterconnectionView {
        expose CanvasNetPptxSystem::**;
    }

    view CanvasNetChartsView : InterconnectionView {
        expose CanvasNetChartsSystem::**;
    }

    view CanvasNetVsdxView : InterconnectionView {
        expose CanvasNetVsdxSystem::**;
    }

    view CanvasNetRender3DView : InterconnectionView {
        expose CanvasNetRender3DSystem::**;
    }

    view SceneModelView : InterconnectionView {
        expose SceneModel::**;
    }

    view TessellationView : InterconnectionView {
        expose Tessellation::**;
    }

    view SceneRenderingView : InterconnectionView {
        expose SceneRendering::**;
    }

    view CanvasNetScadView : InterconnectionView {
        expose CanvasNetScadSystem::**;
    }

    view CanvasNetVegaLiteView : InterconnectionView {
        expose CanvasNetVegaLiteSystem::**;
    }

    view CanvasNetViewerView : InterconnectionView {
        expose CanvasNetViewer::CanvasNetViewerSystem::**;
    }

    view VegaLiteSpecModelView : InterconnectionView {
        expose VegaLiteSpecModel::**;
    }

    view VegaLiteDataView : InterconnectionView {
        expose VegaLiteData::**;
    }

    view VegaLiteExpressionsView : InterconnectionView {
        expose VegaLiteExpressions::**;
    }

    view VegaLiteTransformsView : InterconnectionView {
        expose VegaLiteTransforms::**;
    }

    view VegaLiteScalesView : InterconnectionView {
        expose VegaLiteScales::**;
    }

    view VegaLiteGuidesView : InterconnectionView {
        expose VegaLiteGuides::**;
    }

    view VegaLiteLayoutView : InterconnectionView {
        expose VegaLiteLayout::**;
    }

    view VegaLiteMarksView : InterconnectionView {
        expose VegaLiteMarks::**;
    }

    view VegaLiteScenegraphView : InterconnectionView {
        expose VegaLiteScenegraph::**;
    }

    view CanvasNetLayoutView : InterconnectionView {
        expose CanvasNetLayoutSystem::**;
    }

    view LayoutGraphlibView : InterconnectionView {
        expose LayoutGraphlib::**;
    }

    view LayoutDagreView : InterconnectionView {
        expose LayoutDagre::**;
    }

    view CanvasNetMermaidView : InterconnectionView {
        expose CanvasNetMermaidSystem::**;
    }

    view MermaidSyntaxView : InterconnectionView {
        expose MermaidSyntax::**;
    }

    view MermaidConfigurationView : InterconnectionView {
        expose MermaidConfiguration::**;
    }

    view MermaidRenderingView : InterconnectionView {
        expose MermaidRendering::**;
    }

    view MermaidScenegraphView : InterconnectionView {
        expose MermaidScenegraph::**;
    }

    view MermaidFlowchartView : InterconnectionView {
        expose MermaidFlowchart::**;
    }

    view MermaidSequenceView : InterconnectionView {
        expose MermaidSequence::**;
    }

    view MermaidClassView : InterconnectionView {
        expose MermaidClass::**;
    }

    view MermaidStateView : InterconnectionView {
        expose MermaidState::**;
    }

    view MermaidErView : InterconnectionView {
        expose MermaidEr::**;
    }

    view MermaidPieView : InterconnectionView {
        expose MermaidPie::**;
    }

    view MermaidGanttView : InterconnectionView {
        expose MermaidGantt::**;
    }

    view MermaidMindmapView : InterconnectionView {
        expose MermaidMindmap::**;
    }

    view MermaidCoseView : InterconnectionView {
        expose MermaidCose::**;
    }

    view MermaidPacketView : InterconnectionView {
        expose MermaidPacket::**;
    }

    view MermaidGitGraphView : InterconnectionView {
        expose MermaidGitGraph::**;
    }

    view CanvasNetPlantUmlView : InterconnectionView {
        expose CanvasNetPlantUmlSystem::**;
    }

    view PlantUmlSyntaxView : InterconnectionView {
        expose PlantUmlSyntax::**;
    }

    view PlantUmlStylingView : InterconnectionView {
        expose PlantUmlStyling::**;
    }

    view PlantUmlScenegraphView : InterconnectionView {
        expose PlantUmlScenegraph::**;
    }

    view PlantUmlSequenceView : InterconnectionView {
        expose PlantUmlSequence::**;
    }

    view PlantUmlActivityView : InterconnectionView {
        expose PlantUmlActivity::**;
    }

    view PlantUmlSvekView : InterconnectionView {
        expose PlantUmlSvek::**;
    }

    view PlantUmlClassView : InterconnectionView {
        expose PlantUmlClass::**;
    }

    view PlantUmlStateView : InterconnectionView {
        expose PlantUmlState::**;
    }

    view PlantUmlDescriptionView : InterconnectionView {
        expose PlantUmlDescription::**;
    }

    view CanvasNetMathMlView : InterconnectionView {
        expose CanvasNetMathMlSystem::**;
    }

    view MathMlSyntaxView : InterconnectionView {
        expose MathMlSyntax::**;
    }

    view MathMlLayoutView : InterconnectionView {
        expose MathMlLayout::**;
    }

    view MathMlTexView : InterconnectionView {
        expose MathMlTex::**;
    }

    view CanvasNetToolView : InterconnectionView {
        expose CanvasNetToolSystem::**;
    }

    view CommandsView : InterconnectionView {
        expose Commands::**;
    }

    view PandocFilterView : InterconnectionView {
        expose PandocFilter::**;
    }

    view ImagingView : InterconnectionView {
        expose CanvasNetViewer::Imaging::**;
    }

    view HelpView : InterconnectionView {
        expose CanvasNetViewer::Help::**;
    }

    view ScadLanguageView : InterconnectionView {
        expose ScadLanguage::**;
    }

    view ScadEvaluationView : InterconnectionView {
        expose ScadEvaluation::**;
    }

    view ScadGeometryView : InterconnectionView {
        expose ScadGeometry::**;
    }

    view ChartModelView : InterconnectionView {
        expose ChartModel::**;
    }

    view OpenXmlChartView : InterconnectionView {
        expose OpenXmlChart::**;
    }

    view CanvasView : InterconnectionView {
        expose Canvas::**;
    }

    view CodecsView : InterconnectionView {
        expose Codecs::**;
    }

    view GeometryView : InterconnectionView {
        expose Geometry::**;
    }

    view DrawingView : InterconnectionView {
        expose Drawing::**;
    }

    view FontsView : InterconnectionView {
        expose Fonts::**;
    }

    view RenderingView : InterconnectionView {
        expose Rendering::**;
    }

    view FilesView : InterconnectionView {
        expose Files::**;
    }

    view ImageSourcesView : InterconnectionView {
        expose ImageSources::**;
    }

    view PositionsView : InterconnectionView {
        expose Positions::**;
    }

    view PackagingView : InterconnectionView {
        expose Packaging::**;
    }

    // The OTS tools that build, test, and document the repository (none of them ships).
    view ToolchainView : InterconnectionView {
        expose OtsTools::Toolchain;
        filter not (@SysML::Documentation);
    }
}
