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
    }
}
