package CanvasNet_RealPath {
    private import SoftwareItemMetadata::*;

    part def RealPath {
        doc /* The internal RealPath unit (RealPath, FileOpenHooks): the file facts of the Files subsystem, obtained through the OTS DemaConsulting.FileScope (no operating-system call of its own). RealPath.Open opens a referenced file for reading through a FileScope scope: a trusted scope (links followed, no roots) or a contained scope (the roots and the within or block link mode a FileAccessPolicy asks for, ContainmentPlan), whose handle-based walk of the path never follows a link that is swapped in, and which refuses a hard-linked file, a file system it cannot confine and a root that does not exist (fail closed) unless the plan carries the host's consent for named roots (ContainmentPlan.AcceptReducedGuarantees), in which case a scope that FileScope refused for a network share or a file system not known to be local is created again with the guarantees accepted and the opened file reports ReducedGuarantees; it reports the opened file with its real path in the on-disk letter case (ScopedFile.FinalPath), or why no file was delivered (a miss, not a regular file, a refusal with a reason that names no host path, a path form the scope never opens, an open the system refused). RealPath.TryGetFolderLocation gives the real location of an existing folder, RealPath.ExactSpelling the on-disk spelling of a written path (FsPath.GetOnDiskCase), and RealPath.TryGetRealPathForDiagnostics the real path of a refused path by name, for the diagnostics only. The managed path rules that FileScope does not offer stay here (RealPath.Paths.cs): the exact (letter-case) comparison of real paths and the platform comparison of written paths, the deepest shared folder of two paths, the Windows reserved device names and device namespaces, and the Windows network-location test. FileOpenHooks are the test seams around the open. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet/Files/RealPath.cs",
                "src/DemaConsulting.CanvasNet/Files/RealPath.Paths.cs",
                "src/DemaConsulting.CanvasNet/Files/FileOpenHooks.cs"
            );
            testFiles = ("test/DemaConsulting.CanvasNet.Tests/Files/RealPathTests.cs");
            designFiles = ("docs/design/canvas-net/files/real-path.md");
            verificationFiles = ("docs/verification/canvas-net/files/real-path.md");
            requirementFiles = ("docs/reqstream/canvas-net/files/real-path.yaml");
        }
    }

    // Opens every referenced file, reports its real path, and confines the open to the allowed folders
    dependency RealPath to OtsDependencies::FileScope;
}
