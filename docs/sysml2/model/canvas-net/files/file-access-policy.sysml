package CanvasNet_FileAccessPolicy {
    private import SoftwareItemMetadata::*;

    part def FileAccessPolicy {
        doc /* The public FileAccessPolicy hook (an abstract class with a Name and Check) with its FileAccessRequest (reference, referrer, base directory, requested path, real path of the open file) and FileAccessDecision (allowed, or denied with a reason and hint) types and the built-in policies: AllowAll ("any", the default, needs no real path), UnderRoots ("roots": the written path and the real path must each lie inside a root, with a lexical pre-check before the open and an open confined to the roots that follows a link only while it stays inside one, and whose named roots are the consent to read a network share with reduced guarantees), NoSymlinks ("no-symlinks": the real path must equal the written path below the deepest folder shared with the base directory, which is trusted, with an open that refuses every link below that folder), Combine (all parts must allow, the first denial wins, names joined with +, the confinements of the parts merged) and FromDelegate (a named function). Policies are immutable and thread-safe. ToResolver(baseDirectory) turns a policy into a FileScope resolver (PolicyResourceResolver, which owns the scope it creates): a trusted scope, a contained scope over the roots, a scope that blocks links, or a check asked after the open. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet/Files/FileAccessPolicy.cs",
                "src/DemaConsulting.CanvasNet/Files/FileAccessPolicy.BuiltIns.cs",
                "src/DemaConsulting.CanvasNet/Files/FileAccessPolicy.Resolver.cs",
                "src/DemaConsulting.CanvasNet/Files/PolicyResourceResolver.cs",
                "src/DemaConsulting.CanvasNet/Files/FileAccessRequest.cs",
                "src/DemaConsulting.CanvasNet/Files/FileAccessDecision.cs"
            );
            testFiles = (
                "test/DemaConsulting.CanvasNet.Tests/Files/FileAccessPolicyTests.cs",
                "test/DemaConsulting.CanvasNet.Tests/Files/FileAccessPolicyResolverTests.cs"
            );
            designFiles = ("docs/design/canvas-net/files/file-access-policy.md");
            verificationFiles = ("docs/verification/canvas-net/files/file-access-policy.md");
            requirementFiles = ("docs/reqstream/canvas-net/files/file-access-policy.yaml");
        }
    }

    // Describes the confinement of an open with FileScope's link modes (Within for the roots policy, Block for no-symlinks)
    dependency FileAccessPolicy to OtsDependencies::FileScope;
}
