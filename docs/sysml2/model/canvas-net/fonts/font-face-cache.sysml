package CanvasNet_FontFaceCache {
    private import SoftwareItemMetadata::*;

    part def FontFaceCache {
        doc /* Internal sealed unit: the bridge from a DemaConsulting.Fonts FontFace to the parsed TrueTypeFont that every text path draws with, and the cache behind the public TrueTypeFont.Load(FontFace). A thread-safe cache of at most Capacity faces (48 for the process-wide Shared instance, which holds the 26 faces of the standard chain) that evicts the least recently used face first, shares one parsed font between equal faces (FontFace is a value-equal key), parses a face once per request burst outside its lock (a Lazy with ExecutionAndPublication, the other threads waiting for that parse), never keeps a face whose parse threw, and remembers the face of each font it parsed in a ConditionalWeakTable (TryGetFace) so that the font is not kept alive. A font that a caller still holds stays valid after its face is evicted. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.CanvasNet/Fonts/FontFaceCache.cs");
            testFiles = ("test/DemaConsulting.CanvasNet.Tests/Fonts/FontFaceCacheTests.cs");
            designFiles = ("docs/design/canvas-net/fonts/font-face-cache.md");
            verificationFiles = ("docs/verification/canvas-net/fonts/font-face-cache.md");
            requirementFiles = ("docs/reqstream/canvas-net/fonts/font-face-cache.yaml");
        }
    }

    // Reads the identity and the data of each face (FontFace equality, Open, FaceIndex) from the Fonts Shared Package
    dependency FontFaceCache to SharedPackages::Fonts;
}
