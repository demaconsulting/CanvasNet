package CanvasNetTool_FlattenCommand {
    private import SoftwareItemMetadata::*;

    part def FlattenCommand {
        doc /* The flatten command: writes a copy of an SVG drawing in which every image link that only CanvasNet can draw (a Mermaid or PlantUML diagram, a MathML equation, an OpenSCAD model, a Vega-Lite chart, a page of a PDF, PPTX, or VSDX document, or a nested SVG file that links one) is replaced by the picture (a diagram or an equation as vector graphics spliced in, every other kind a PNG picture of its placement size), so any SVG reader shows it. It declares its options (output, scale, and the strict, file-access, allow-root, and no-clobber options of render), probes the one input, calls the SvgFlattener of the Viewer library, and reports the result as one text line (the output, its size, and each replaced link) with the notes on standard error, or as one JSON document with the input, the scale, flattened, the replaced and rebased links, the output, the diagnostics, and the echo. When there is nothing to flatten it writes nothing and exits with code 0. It also declares --file-access and --allow-root of render, builds the policy with RenderCommand.ReadFileAccess, and passes it to the probe and as FlattenRequest.FileAccess, so a denied link is the warning image-access-denied (file-access-denied with --strict). When the drawing has position bindings, the JSON result has bindings {resolved, unresolved} after rebased, and the text summary counts the bindings resolved. The flag --self-contained (the constant SelfContainedOption, which the Pandoc filter passes too) asks for FlattenRequest.SelfContained: the JSON result then has inlined[] {href, format, mediaType, elements, bytes} after rebased, the text summary names the embedded files, and a drawing with no local link says nothing to flatten; without the flag the output is unchanged. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.CanvasNet.Tool/Commands/FlattenCommand.cs");
            testFiles = ("test/DemaConsulting.CanvasNet.Tool.Tests/Commands/FlattenCommandTests.cs");
            designFiles = ("docs/design/canvas-net-tool/commands/flatten-command.md");
            verificationFiles = ("docs/verification/canvas-net-tool/commands/flatten-command.md");
            requirementFiles = ("docs/reqstream/canvas-net-tool/commands/flatten-command.yaml");
        }
    }
}
