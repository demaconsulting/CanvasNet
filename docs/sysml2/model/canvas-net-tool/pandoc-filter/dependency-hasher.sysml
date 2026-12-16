package CanvasNetTool_DependencyHasher {
    private import SoftwareItemMetadata::*;
    private import CanvasNetTool_FilterPaths::*;
    private import CanvasNetTool_PictureAttributes::*;

    part def DependencyHasher {
        doc /* Collects every file a picture of the Pandoc filter is drawn from as the parts of its cache key, so that a change to any of them draws the picture again; a literal port of the dependency walks of the Lua filter (version 16). Each part is the file's path from the picture's folder, a line feed, and the file's bytes; a missing file an SVG drawing links is the part missing and its path. It follows the include and use statements of an OpenSCAD model, the data URLs, image marks, url channels, inline rows, and nested charts of a Vega-Lite chart, the img links of a Mermaid diagram, the !include files of a PlantUML diagram (a MathML equation is hashed as its own file only, since it references no other file), and the image links of an SVG drawing found by a scanner that skips comments, CDATA, processing instructions, and a DOCTYPE and honors the XLink namespace, and it reports whether a drawing links a local file (present, missing, or denied; data, same-document, and remote links are not local), hashing every existing linked file, rasters and nested drawings included, and adding a missing part for every missing local file of any kind, so a changed or created photo draws the self-contained copy again. A chart's picture links are taken as written and percent-decoded, as the tool's image resolver opens them. A document page is its one file. Each path is taken once; in a restrictive file-access mode every referenced file is read through the policy the tool draws the picture under (a core FileReferenceResolver that judges the real path of the opened file), so a file outside the folders is never opened and a file the mode denies, such as a link leading outside the folders or any link under no-symlinks, is never read or hashed, while the default mode reads as before; and more than 64 levels or 512 files stops the build with pandoc-filter-error. It also finds the first local file the text of a Vega-Lite code block (through the chart walk's own collectors) or an OpenSCAD code block (through the OpenSCAD parser's directives) names, with its line, so the engine can refuse a block that has no folder to find it in. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet.Tool/PandocFilter/DependencyHasher.cs",
                "src/DemaConsulting.CanvasNet.Tool/PandocFilter/DependencyHasher.Blocks.cs",
                "src/DemaConsulting.CanvasNet.Tool/PandocFilter/DependencyHasher.Chart.cs",
                "src/DemaConsulting.CanvasNet.Tool/PandocFilter/DependencyHasher.Mermaid.cs",
                "src/DemaConsulting.CanvasNet.Tool/PandocFilter/DependencyHasher.PlantUml.cs",
                "src/DemaConsulting.CanvasNet.Tool/PandocFilter/DependencyHasher.Svg.cs"
            );
            testFiles = ("test/DemaConsulting.CanvasNet.Tool.Tests/PandocFilter/DependencyHasherTests.cs");
            designFiles = ("docs/design/canvas-net-tool/pandoc-filter/dependency-hasher.md");
            verificationFiles = ("docs/verification/canvas-net-tool/pandoc-filter/dependency-hasher.md");
            requirementFiles = ("docs/reqstream/canvas-net-tool/pandoc-filter/dependency-hasher.yaml");
        }

        // The hasher recognizes the kinds of linked pictures, reading the OpenSCAD files they include, and shares the path rules and attribute reader of the filter
        dependency usesScad from DependencyHasher to CanvasNetScad::CanvasNetScadSystem;
        dependency hasherUsesPaths from DependencyHasher to FilterPaths;
        dependency hasherUsesAttributes from DependencyHasher to PictureAttributes;
    }
}
