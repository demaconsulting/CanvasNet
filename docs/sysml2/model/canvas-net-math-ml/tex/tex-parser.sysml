package CanvasNetMathMl_MathMlTexParser {
    private import SoftwareItemMetadata::*;

    part def MathMlTexParser {
        doc /* The internal parser of the MathML Tex subsystem (TexParser.cs, TexParser.Commands.cs, and TexParser.Environments.cs): the recursive-descent parser that reads TeX math text into the equation tree of the Syntax subsystem and returns the same read result as the MathML reader. It reads rows of atoms with their scripts and primes, arguments, fractions (including the infix forms), radicals with an optional index, the large operators and named functions with their limits, accents and braces, delimiters with their sizes, the font commands and switches, text with math between dollar signs, the spaces, the style commands, and the environments (matrices, cases, aligned equations, arrays, and substack) as tables; writes the display mode and the application/x-tex annotation; throws a located MathMlSyntaxException with the TeX code for malformed text; draws an unknown command or environment as an error marker with a pending unsupported report; and charges the elements, the nesting of groups and of the tree, the tokens, the table cells, and the reports to the limits and the remaining stack. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet.MathMl/Tex/TexParser.cs",
                "src/DemaConsulting.CanvasNet.MathMl/Tex/TexParser.Commands.cs",
                "src/DemaConsulting.CanvasNet.MathMl/Tex/TexParser.Environments.cs"
            );
            testFiles = ("test/DemaConsulting.CanvasNet.MathMl.Tests/Tex/TexParserTests.cs");
            designFiles = ("docs/design/canvas-net-math-ml/tex/tex-parser.md");
            verificationFiles = ("docs/verification/canvas-net-math-ml/tex/tex-parser.md");
            requirementFiles = ("docs/reqstream/canvas-net-math-ml/tex/tex-parser.yaml");
        }
    }
}
