package CanvasNetTool_ArgumentReader {
    private import SoftwareItemMetadata::*;

    part def ArgumentReader {
        doc /* Command-line grammar for one command. Driven by the command's OptionSpec table, it reads the options and positional arguments of the command's argument list: an option is written --name value, --name=value, -a value, or with a one-letter alias and its value attached (-aValue, -Dname=value); a value may start with a dash but an option name of the command or a global option in the place of a value is a missing value; options may be repeated and every occurrence is kept, in command-line order, under its canonical name; a value option may be repeated only when its OptionSpec declares it Repeatable, and giving any other value option twice (also by its alias) is a usage-error; a lone dash, a negative number, and every token after a bare -- are positional. An unknown option, a missing value, or a value given to a flag is a usage-error ToolException, with a suggestion of the closest declared option for an unknown one. It also provides the value grammars that commands share: integers, finite numbers, page numbers, and resolutions within a range; image sizes written WxH; rectangles written x,y,w,h or WxH+X+Y in pixels or percent; colors written #RGB, #RGBA, #RRGGBB, or #RRGGBBAA (CSS order, alpha last), as any of the 148 CSS color names (from the core CssColor), or as transparent; angles in degrees, flip axes, border widths, and name=value definitions with number, boolean, and string values. Numbers always use the invariant culture. The supporting value types Dimension, GeometrySpec, PadSpec, FlipAxis, and ParsedOption are documented with this unit. ParseParams reads name=value chart parameters of --param (true, false, null, numbers, text, JSON arrays and objects) with the grammar the fragment of an SVG link shares, and ParseDefines reads the values of -D with the grammar of ImageParameterValues (a value that starts with an opening bracket is a vector, a JSON array). */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet.Tool/ArgumentReader.cs",
                "src/DemaConsulting.CanvasNet.Tool/ArgumentReader.Values.cs"
            );
            testFiles = (
                "test/DemaConsulting.CanvasNet.Tool.Tests/ArgumentReaderTests.cs",
                "test/DemaConsulting.CanvasNet.Tool.Tests/ArgumentReaderParamsTests.cs"
            );
            designFiles = ("docs/design/canvas-net-tool/argument-reader.md");
            verificationFiles = ("docs/verification/canvas-net-tool/argument-reader.md");
            requirementFiles = ("docs/reqstream/canvas-net-tool/argument-reader.yaml");
        }
    }
}
