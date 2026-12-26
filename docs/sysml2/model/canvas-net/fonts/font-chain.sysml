package CanvasNet_FontChain {
    private import SoftwareItemMetadata::*;

    part def FontChain {
        doc /* Internal static unit: the one place where CanvasNet meets the font selection of DemaConsulting.Fonts. Standard is the fallback chain of the six font packages the library references (the twelve Liberation faces, the four Noto Sans faces, Noto Sans Math, Noto Sans Symbols and Symbols 2, Noto Emoji, and the six Montserrat faces, which follow the standard stages: 26 faces), machine independent unless a caller turns system fonts on. Load and LoadResolved give the parsed font of a face or of a resolver result through the FontFaceCache (an unreadable resolver result falling back to the default face of the same weight and style), LoadDefault the always-available Liberation Sans, Serif, or Mono of a design and style, and CreateResolver the DemaConsulting.Fonts FontResolver over the standard chain. Resolve returns the primary font and its glyph when it maps the code point, else (when the code point needs a glyph) the first candidate font of the chain that covers it (the candidates of the primary's own face when it came from the cache, else those of a sans design with the font's own fixed-pitch, bold, and italic flags), else the primary font and glyph 0; FindMissing lists the distinct code points that stay missing so a caller can report them. White space and invisible characters never fall back. Deterministic, thread-safe. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.CanvasNet/Fonts/FontChain.cs");
            testFiles = ("test/DemaConsulting.CanvasNet.Tests/Fonts/FontChainTests.cs", "test/DemaConsulting.CanvasNet.Tests/Fonts/FontChainInstalledTests.cs");
            designFiles = ("docs/design/canvas-net/fonts/font-chain.md");
            verificationFiles = ("docs/verification/canvas-net/fonts/font-chain.md");
            requirementFiles = ("docs/reqstream/canvas-net/fonts/font-chain.yaml");
        }
    }

    // Takes the standard chain, the font selection, the glyph classification, and the installed-font match from the Fonts Shared Package
    dependency FontChain to SharedPackages::Fonts;
}
