package CanvasNetMathMl_MathMlTexLexer {
    private import SoftwareItemMetadata::*;

    part def MathMlTexLexer {
        doc /* The internal lexer of the MathML Tex subsystem (TexLexer.cs): the TexLexer class that splits TeX math text into tokens one at a time (control words of letters and control symbols of one character, groups, scripts, primes, the cell and row separators, the tilde, the dollar sign, numbers with one decimal part, letters and other characters with a surrogate pair kept whole, and invalid tokens for characters that cannot be part of an equation), skips white space and comments, gives every token its index and its line and column in UTF-16 code units, looks ahead without consuming, reads raw groups and optional bracket arguments, and can read a range of a text from a given position. It never throws and never recurses. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.CanvasNet.MathMl/Tex/TexLexer.cs");
            testFiles = ("test/DemaConsulting.CanvasNet.MathMl.Tests/Tex/TexLexerTests.cs");
            designFiles = ("docs/design/canvas-net-math-ml/tex/tex-lexer.md");
            verificationFiles = ("docs/verification/canvas-net-math-ml/tex/tex-lexer.md");
            requirementFiles = ("docs/reqstream/canvas-net-math-ml/tex/tex-lexer.yaml");
        }
    }
}
