package CanvasNetCharts {
    private import SoftwareItemMetadata::*;
    public import CanvasNetCharts_ChartModelSubsystem::*;
    public import CanvasNetCharts_OpenXmlChartSubsystem::*;

    part def CanvasNetChartsSystem {
        doc /* CanvasNetCharts is a chart data-model, pixel-rendering, and OOXML-chart-parsing system, distributed as the separate DemaConsulting.CanvasNet.Charts NuGet package, which depends on the core CanvasNet system's Canvas, Drawing, Geometry, Fonts, and Rendering subsystems only. */

        metadata info : SoftwareInfo {
            designFiles = ("docs/design/canvas-net-charts.md");
            verificationFiles = ("docs/verification/canvas-net-charts.md");
            requirementFiles = ("docs/reqstream/canvas-net-charts.yaml");
        }

        comment /* CanvasNetCharts depends on the sibling CanvasNet system's Canvas (Rgba32 color type and the Surface pixel buffer ChartRenderer paints onto and returns), Drawing (path filling/stroking), Geometry (transforms/rectangles), Fonts (TrueType text layout/metrics), and Rendering (the text renderer, with the Liberation Sans of the standard DemaConsulting.Fonts chain as the default font) subsystems only - modeled on the units that use them as non-owning `dependency` relationships to those existing subsystem parts (not an ordinary `part` usage, which would incorrectly model them as owned children of CanvasNetChartsSystem), since both systems live in this same git repository (though each is distributed as its own separate NuGet package - CanvasNetCharts is not folded into the CanvasNet package) rather than being third-party (OTS) or Shared Package dependencies (both of which are reserved for a package produced by a different repository). CanvasNetCharts must never reference CanvasNetPptx, CanvasNetPdf, CanvasNetSvg, or CanvasNetVsdx - this is a hard architectural constraint, not a phase-specific limitation - see the CanvasNetCharts System Design document's Dependencies section. */

        part chartModel : ChartModel;
        part openXmlChart : OpenXmlChart;
    }
}
