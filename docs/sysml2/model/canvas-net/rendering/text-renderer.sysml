package CanvasNet_TextRenderer {
    private import SoftwareItemMetadata::*;

    part def TextRenderer {
        doc /* Static text measurement and rendering unit exposing MeasureText, CreateTextPath (text as one combined outline path), TruncateToWidth (fit a run to a width with an ellipsis, cutting at whole characters), and the DrawText extension on DrawingContext. Sums per-glyph advances and kerning; a character the chosen font lacks is taken per character from the standard font chain of FontChain (Liberation, Noto Sans, Noto Sans Math, Noto Sans Symbols, Noto Emoji, Montserrat; scaled by that font's own em size, kerned only against a neighbor of the same font) identically in measuring, drawing, path creation, and truncation; composes the DrawingContext current transform with per-glyph pen and unit-flip transforms; supports Left/Center/Right alignment. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet/Rendering/TextRenderer.cs",
                "src/DemaConsulting.CanvasNet/Rendering/TextAlign.cs",
                "src/DemaConsulting.CanvasNet/Rendering/TextMetrics.cs"
            );
            testFiles = ("test/DemaConsulting.CanvasNet.Tests/Rendering/TextRendererTests.cs");
            designFiles = ("docs/design/canvas-net/rendering/text-renderer.md");
            verificationFiles = ("docs/verification/canvas-net/rendering/text-renderer.md");
            requirementFiles = ("docs/reqstream/canvas-net/rendering/text-renderer.yaml");
        }
    }
}
