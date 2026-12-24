package CanvasNet_FileReferenceResolver {
    private import SoftwareItemMetadata::*;

    part def FileReferenceResolver {
        doc /* The public FileReferenceResolver (a sealed partial class) with its FileReferenceOptions (base directory, referrer path, search paths, resolver callback, file-access policy, byte and file limits), FileReference (key, real path, directory, bytes, and the public ReducedGuarantees flag: whether it was read with reduced guarantees on a network share or a file system not known to be local that the host accepted by naming the root), FileReferenceException, and FileReferenceFailureKind types: it resolves a relative, dot-dot or absolute reference next to the referring file, in the base directory and then in each search path; refuses empty, control-character, device, network (UNC and //host) and alternate-data-stream text before any access; lets the policy refuse a path as written before the open; opens the file (a confined open when a restrictive policy asks for one: a link swapped in below an allowed folder is refused at the open, as is a hard-linked file; never blocking on a named pipe), refuses anything that is not a regular file, fails closed with RealPathUnavailable when a restrictive policy needs a real path that cannot be determined, asks the policy about the real path of the open file, and reads from that same open file under MaxFileBytes and MaxFiles; the internal ParseFileUri classifies file: URIs (local, with a host, malformed; the short form file:/x is local) for its consumers. A missing file or dangling link is null; a denial, a failure and a non-regular file end the search. With a resolver callback the file system and the policy are never touched. With FileReferenceOptions.Resources (resolver mode, mutually exclusive with the other modes) every reference goes to a FileScope IResourceResolver with the logical location of the referring file, a refusal is mapped to a failure kind with the FileScope fault kept in FileReferenceException.Fault, and FileReference gains Location and Identity. The internal ResolveTopLevel reads the top-level file a host named (the document being rendered) without the path-text rules, the pre-check, the network-target check and the policy, but with the open, the regular-file check, the size limit, a MaxFiles slot and the cache; its chain origin is its own folder, and a later reference that reaches the same file gets the skipped checks. Not thread-safe per instance. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet/Files/FileReferenceResolver.cs",
                "src/DemaConsulting.CanvasNet/Files/FileReferenceResolver.Paths.cs",
                "src/DemaConsulting.CanvasNet/Files/FileReferenceResolver.Resources.cs",
                "src/DemaConsulting.CanvasNet/Files/FileReferenceOptions.cs",
                "src/DemaConsulting.CanvasNet/Files/FileReference.cs",
                "src/DemaConsulting.CanvasNet/Files/FileReferenceException.cs",
                "src/DemaConsulting.CanvasNet/Files/FileReferenceFailureKind.cs"
            );
            testFiles = (
                "test/DemaConsulting.CanvasNet.Tests/Files/FileReferenceResolverTests.cs",
                "test/DemaConsulting.CanvasNet.Tests/Files/FileReferenceResolverLinkTests.cs",
                "test/DemaConsulting.CanvasNet.Tests/Files/FileReferenceResolverRaceTests.cs",
                "test/DemaConsulting.CanvasNet.Tests/Files/FileReferenceExceptionTests.cs",
                "test/DemaConsulting.CanvasNet.Tests/Files/FileReferenceResolverResourcesTests.cs",
                "test/DemaConsulting.CanvasNet.Tests/Files/FileTestSupport.cs"
            );
            designFiles = ("docs/design/canvas-net/files/file-reference-resolver.md");
            verificationFiles = ("docs/verification/canvas-net/files/file-reference-resolver.md");
            requirementFiles = ("docs/reqstream/canvas-net/files/file-reference-resolver.yaml");
        }
    }
}
