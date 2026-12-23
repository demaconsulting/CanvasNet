package CanvasNetVegaLite_TextMeasurer {
    private import SoftwareItemMetadata::*;

    part def TextMeasurer {
        doc /* The internal TextMeasurer (a sealed, thread-safe class) with the TextFont, TextExtent, and FontMetrics types: it resolves a CSS family list, weight, and style to a face through the font resolver of DemaConsulting.Fonts (the first family that resolves wins; sans-serif, system-ui, and the common sans families resolve to the Liberation Sans of the Shared Package, serif families to Liberation Serif, and monospace families to Liberation Mono without consulting the installed fonts; any other family is looked up by name in the additional directories, scanned lazily by the resolver, and then, only when UseSystemFonts is set, in the installed fonts; Liberation Sans is the last resort; a weight of 600 or more selects bold, italic or oblique the italic face), and measures advance widths with kerning through the core TextRenderer (a character the face lacks is measured with its glyph from the standard fallback chain), and finds, with FindMissingGlyphs, the characters of a SceneText that no font covers (through the core font chain), for the vl-text-missing-glyph warning. It also provides Vega's text rules: line height (font size plus 2), baseline offsets, trimming and binary-search truncation with an ellipsis, the extent of a block of lines, and the bounds of a SceneText (the 80 percent offset, alignment, and rotation about the position). Unusable font files are skipped, never thrown. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet.VegaLite/Guides/TextMeasurer.cs",
                "src/DemaConsulting.CanvasNet.VegaLite/Guides/NamespaceDoc.cs"
            );
            testFiles = ("test/DemaConsulting.CanvasNet.VegaLite.Tests/Guides/TextMeasurerTests.cs");
            designFiles = ("docs/design/canvas-net-vega-lite/guides/text-measurer.md");
            verificationFiles = ("docs/verification/canvas-net-vega-lite/guides/text-measurer.md");
            requirementFiles = ("docs/reqstream/canvas-net-vega-lite/guides/text-measurer.yaml");
        }
    }
}
