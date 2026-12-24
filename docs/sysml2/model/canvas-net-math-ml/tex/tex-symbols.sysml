package CanvasNetMathMl_MathMlTexSymbols {
    private import SoftwareItemMetadata::*;

    part def MathMlTexSymbols {
        doc /* The internal symbol tables of the MathML Tex subsystem (TexSymbols.cs and TexSymbols.Data.cs): the immutable lookups of the commands of TeX math and the characters they stand for (the lower- and upper-case Greek letters, the ordinary symbols, binary operators, relations, arrows, dots, delimiters, large operators with limits, integrals, and the named functions with and without limits), the accents and braces with their wide and under flags, the spaces, the font commands and switches, the text commands, the delimiter sizes, the negations, and the environments with their fences, plus the enumerations of the names and of every code point that the tables can draw, each of which is a character of the Noto Sans Math font. The tables are built once and are safe for concurrent use. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet.MathMl/Tex/TexSymbols.cs",
                "src/DemaConsulting.CanvasNet.MathMl/Tex/TexSymbols.Data.cs"
            );
            testFiles = ("test/DemaConsulting.CanvasNet.MathMl.Tests/Tex/TexSymbolsTests.cs");
            designFiles = ("docs/design/canvas-net-math-ml/tex/tex-symbols.md");
            verificationFiles = ("docs/verification/canvas-net-math-ml/tex/tex-symbols.md");
            requirementFiles = ("docs/reqstream/canvas-net-math-ml/tex/tex-symbols.yaml");
        }
    }
}
