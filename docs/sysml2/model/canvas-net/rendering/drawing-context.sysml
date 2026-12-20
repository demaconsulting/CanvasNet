package CanvasNet_RenderingDrawingContext {
    private import SoftwareItemMetadata::*;

    part def RenderingDrawingContext {
        doc /* Transform-aware surface wrapper owning a Matrix3x2 current transform and a Stack<Matrix3x2>, exposing Save/Restore, Translate/RotateDegrees, and FillPath/StrokePath that bake the current transform. Produces byte-identical output to direct PathFiller/PathStroker calls at the identity transform. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet/Rendering/DrawingContext.cs",
                "src/DemaConsulting.CanvasNet/Rendering/NamespaceDoc.cs"
            );
            testFiles = ("test/DemaConsulting.CanvasNet.Tests/Rendering/DrawingContextTests.cs");
            designFiles = ("docs/design/canvas-net/rendering/drawing-context.md");
            verificationFiles = ("docs/verification/canvas-net/rendering/drawing-context.md");
            requirementFiles = ("docs/reqstream/canvas-net/rendering/drawing-context.yaml");
        }
    }
}
