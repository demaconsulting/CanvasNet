package CanvasNetTool_PictureCache {
    private import SoftwareItemMetadata::*;
    private import CanvasNetTool_FilterPaths::*;
    private import CanvasNetTool_FilterSettings::*;

    part def PictureCache {
        doc /* The picture cache of the Pandoc filter: a stateless, thread-safe unit that computes the content-addressed key of a picture as the lowercase hexadecimal SHA-1 of the fields canvasnet.lua 17 (the key version), the kind, the tool identity, the file-access key, the sorted options, and the folder of a flattened drawing, followed by the parts of its dependencies, all separated by line feed, NUL, line feed, exactly as the Lua filter of version 16 composed it. It names the files of the cache folder as the Lua filter did (stem-key.png pictures, stem-key.svg flattened copies, key.unsupported and key.plain markers, key.warnings files that keep the warnings of a flattened copy, and SHA-1 named .mmd sources of Mermaid code blocks, .puml sources of PlantUML code blocks, .mml sources of MathML code blocks, .vl.json sources of Vega-Lite code blocks, and .scad sources of OpenSCAD code blocks), draws into key.digits.partial files, and commits them by a rename without overwriting: when another build wrote the same file first, the temporary file is removed and the identical copy kept, and when no file is there the commit fails with pandoc-filter-error. Text files are written atomically as UTF-8 and an existing one is kept (FileScope writes a text file in one step: no temporary file, a failure leaves nothing behind, and a missing folder is created). */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.CanvasNet.Tool/PandocFilter/PictureCache.cs");
            testFiles = ("test/DemaConsulting.CanvasNet.Tool.Tests/PandocFilter/PictureCacheTests.cs");
            designFiles = ("docs/design/canvas-net-tool/pandoc-filter/picture-cache.md");
            verificationFiles = ("docs/verification/canvas-net-tool/pandoc-filter/picture-cache.md");
            requirementFiles = ("docs/reqstream/canvas-net-tool/pandoc-filter/picture-cache.yaml");
        }

        // The cache shares the path rules of the filter and reuses the environment of the settings
        dependency cacheUsesPaths from PictureCache to FilterPaths;
        dependency cacheUsesSettings from PictureCache to FilterSettings;

        // Writes the text files atomically and deletes partial files; the rename of a picture without overwrite stays its own code
        dependency cacheUsesFileScope from PictureCache to OtsDependencies::FileScope;
    }
}
