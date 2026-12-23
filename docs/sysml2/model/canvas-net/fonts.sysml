package CanvasNet_FontsSubsystem {
    private import SoftwareItemMetadata::*;
    public import CanvasNet_TrueTypeFont::*;
    public import CanvasNet_FontFaceCache::*;
    public import CanvasNet_FontChain::*;

    part def Fonts {
        doc /* TrueType and CFF/OpenType font-loading subsystem exposing the TrueTypeFont unit (loads glyph-based (glyf) SFNT fonts and CFF/OpenType (OTTO-flavored) fonts, including standalone classic PostScript Type 1/Type 1C font-program loading, selecting an individual face out of a TrueType Collection (ttcf) container, loading the parsed font of a DemaConsulting.Fonts FontFace, maps Unicode codepoints to glyph indices, extracts glyph outlines as Geometry.Path geometry, reports horizontal metrics and basic format-0 kerning, and derives bold/italic/fixed-pitch style), the FontFaceCache unit (the bounded, thread-safe, least-recently-used cache that turns a FontFace into the parsed font), and the FontChain unit (the standard fallback chain of the DemaConsulting.Fonts packages, the default Liberation fonts, the resolver over the chain, and the per-character glyph fallback for a character that a chosen font has no glyph for, with the list of characters that stay missing). The subsystem embeds no font: the font data and the selection policy come from the DemaConsulting.Fonts Shared Package. Fonts depends on Geometry and, for the font faces, on DemaConsulting.Fonts; callers combine its output with Drawing and Canvas if they want rendered pixels. */

        metadata info : SoftwareInfo {
            testFiles = (
                "test/DemaConsulting.CanvasNet.Tests/CanvasNetTests.cs",
                "test/DemaConsulting.CanvasNet.Tests/TestSupport/SyntheticFontBuilder.cs",
                "test/DemaConsulting.CanvasNet.Tests/TestSupport/SyntheticCidKeyedCff.cs",
                "test/DemaConsulting.CanvasNet.Tests/Fonts/TrueTypeFontRealFontIntegrationTests.cs"
            );
            designFiles = ("docs/design/canvas-net/fonts.md");
            verificationFiles = ("docs/verification/canvas-net/fonts.md");
            requirementFiles = ("docs/reqstream/canvas-net/fonts.yaml");
        }

        part trueTypeFont : TrueTypeFont;
        part fontFaceCache : FontFaceCache;
        part fontChain : FontChain;
    }
}
