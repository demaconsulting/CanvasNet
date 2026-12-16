package CanvasNetTool_PictureAttributes {
    private import SoftwareItemMetadata::*;
    private import CanvasNetTool_FilterPaths::*;

    part def PictureAttributes {
        doc /* Reads the attributes of a picture or a code block (Mermaid, PlantUML, MathML, Vega-Lite, or OpenSCAD marked draw) for the Pandoc filter, as a literal port of the Lua filter (version 16). It classifies a picture by the end of its name (Vega-Lite .vl.json and .vl, OpenSCAD .scad, Visio .vsdx, PowerPoint .pptx, PDF .pdf, Mermaid .mmd and .mermaid, PlantUML .puml, .plantuml, and .pu, MathML .mml, or a local .svg drawing) and leaves URLs and other names alone, gives a code block the kind of its exact class (mermaid, plantuml, mathml, vega-lite or its alias vegalite as a chart, and openscad as a model only together with the class draw, so a plain openscad block stays code) through the supporting record BlockClass, and lists those picture suffixes and code-block classes (PictureSuffixes, BlockClasses, DrawBlockClasses), from which the shim's fast path is written. It checks the drawing attributes (size, scale, background, page, dpi, view, azimuth, elevation, projection, theme, define-NAME, and param-NAME) for their grammar, range, and kind, refusing a bad one with pandoc-filter-error and the message of the Lua filter, adds the defaults (a model at 1600x1200 on white with a budget of 2000000 triangles, page 1 of a paged document, an equation at scale 2), tells the engine when an equation the author did not size, by attribute or style, is shown at its natural size (NaturalSizeNeeded) and gives it the width in em of the 16 pixel font it is measured at, with no height, and in running text a style that sets it inline on the baseline before the author's own declarations (WithNaturalSize), and writes the normalized options sorted by their bytes in the supporting record PictureOptions together with the attributes that stay on the picture in their original order. For an SVG drawing it reads only scale. It names code blocks for messages by the class the author wrote, splits off their caption, and writes numbers as C's %.15g. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.CanvasNet.Tool/PandocFilter/PictureAttributes.cs");
            testFiles = ("test/DemaConsulting.CanvasNet.Tool.Tests/PandocFilter/PictureAttributesTests.cs");
            designFiles = ("docs/design/canvas-net-tool/pandoc-filter/picture-attributes.md");
            verificationFiles = ("docs/verification/canvas-net-tool/pandoc-filter/picture-attributes.md");
            requirementFiles = ("docs/reqstream/canvas-net-tool/pandoc-filter/picture-attributes.yaml");
        }

        // The attributes share the path rules of the filter
        dependency attributesUsesPaths from PictureAttributes to FilterPaths;
    }
}
