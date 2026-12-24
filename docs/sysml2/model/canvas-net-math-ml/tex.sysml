package CanvasNetMathMl_MathMlTexSubsystem {
    private import SoftwareItemMetadata::*;
    public import CanvasNetMathMl_MathMlTexLexer::*;
    public import CanvasNetMathMl_MathMlTexSymbols::*;
    public import CanvasNetMathMl_MathMlTexParser::*;

    part def MathMlTex {
        doc /* The internal subsystem in the DemaConsulting.CanvasNet.MathMl.Tex namespace that turns TeX math text into the same equation tree that the MathML reader builds, with the location of every element in the TeX text. The MathMlTexLexer unit splits the text into tokens with their line and column (never throwing and never recursing) and reads raw groups; the MathMlTexSymbols unit holds the immutable tables of the commands (the Greek letters, symbols, operators, relations, arrows, functions, accents, spaces, fonts, delimiters, negations, and environments), every one drawn from the Noto Sans Math font; and the MathMlTexParser unit is the recursive-descent parser that reads fractions, radicals, scripts and primes, limits, accents, delimiters, fonts, text, and the environments into the tree, throws a located MathMlSyntaxException for malformed text, draws an unknown command or environment as an error marker with a pending unsupported report, and bounds the elements, the nesting, the tokens, the table cells, and the reports. The subsystem depends only on the equation tree of the Syntax subsystem and on the public limit, location, annotation, exception, and code types of the root namespace; it is called by MathMlDocument.ParseTex. */

        metadata info : SoftwareInfo {
            testFiles = (
                "test/DemaConsulting.CanvasNet.MathMl.Tests/MathMlTexTests.cs",
                "test/DemaConsulting.CanvasNet.MathMl.Tests/MathMlTexTests.Corpus.cs",
                "test/DemaConsulting.CanvasNet.MathMl.Tests/MathMlTexHardeningTests.cs"
            );
            designFiles = ("docs/design/canvas-net-math-ml/tex.md");
            verificationFiles = ("docs/verification/canvas-net-math-ml/tex.md");
            requirementFiles = ("docs/reqstream/canvas-net-math-ml/tex.yaml");
        }

        part texLexer : MathMlTexLexer;
        part texSymbols : MathMlTexSymbols;
        part texParser : MathMlTexParser;
    }
}
