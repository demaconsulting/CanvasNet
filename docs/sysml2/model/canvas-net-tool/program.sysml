package CanvasNetTool_Program {
    private import SoftwareItemMetadata::*;

    part def Program {
        doc /* The tool's entry point and top-level dispatcher. Main delegates to Execute, which creates the Context, runs the program logic, and applies the error policy: an ArgumentException, an InvalidOperationException (including the ToolException supporting type, which carries a stable error code, an optional hint, the command name, and optional result fields for the JSON failure document), is an expected failure reported as a concise message on standard error with exit code 1 (and, when the command line contains --json, also as a JSON failure document on standard output, even with --silent, which silences only human-readable output); any other exception is reported as an unexpected error and re-thrown. Run dispatches in priority order - version query, help, self-validation, the selected command through the command registry - and prints the banner only for help, self-validation, and an empty command line. The ToolException and ErrorCodes supporting types are documented inline in the Program design. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet.Tool/Program.cs",
                "src/DemaConsulting.CanvasNet.Tool/ToolException.cs"
            );
            testFiles = ("test/DemaConsulting.CanvasNet.Tool.Tests/ProgramTests.cs");
            designFiles = ("docs/design/canvas-net-tool/program.md");
            verificationFiles = ("docs/verification/canvas-net-tool/program.md");
            requirementFiles = ("docs/reqstream/canvas-net-tool/program.yaml");
        }

        // The tool bundles these libraries as private assets of its project references, but no unit of the tool calls them directly; Program, the entry point of the assembly, carries the references
        dependency usesSvg from Program to CanvasNetSvg::CanvasNetSvgSystem;
        dependency usesPdf from Program to CanvasNetPdf::CanvasNetPdfSystem;
        dependency usesPptx from Program to CanvasNetPptx::CanvasNetPptxSystem;
        dependency usesVsdx from Program to CanvasNetVsdx::CanvasNetVsdxSystem;
        dependency usesRender3D from Program to CanvasNetRender3D::CanvasNetRender3DSystem;
        dependency usesVegaLite from Program to CanvasNetVegaLite::CanvasNetVegaLiteSystem;
        dependency usesMathMl from Program to CanvasNetMathMl::CanvasNetMathMlSystem;
        dependency usesFonts from Program to CanvasNet_FontsSubsystem::Fonts;
        dependency usesRendering from Program to CanvasNet_RenderingSubsystem::Rendering;
    }
}
