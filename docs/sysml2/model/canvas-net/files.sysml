package CanvasNet_FilesSubsystem {
    private import SoftwareItemMetadata::*;
    public import CanvasNet_FileReferenceResolver::*;
    public import CanvasNet_FileAccessPolicy::*;
    public import CanvasNet_RealPath::*;

    part def Files {
        doc /* File-access subsystem for the files that documents reference. FileReferenceResolver (public) opens a referenced file, asks a FileAccessPolicy (public: AllowAll by default, UnderRoots, NoSymlinks, Combine, FromDelegate) about the real path of the open handle, and only then reads it from the same handle, so the decision cannot be raced; it refuses network, device and alternate-data-stream paths, control characters, and non-regular files under every policy and keeps the byte and file limits. RealPath (internal) opens every referenced file through the OTS DemaConsulting.FileScope (a trusted scope, or a scope confined to the folders and link mode a policy asks for, which walks the path without following a link and refuses a hard-linked file and a file system it cannot confine) and reports the real path of the open file, the real location of a folder and the on-disk spelling of a path; it keeps the managed path rules and contains no operating-system call. Files depends on no other CanvasNet subsystem; FileReferenceResolver is used by ImageSources and by the CanvasNetVegaLite and CanvasNetScad systems, each under the policy its caller chose. */

        metadata info : SoftwareInfo {
            testFiles = ("test/DemaConsulting.CanvasNet.Tests/Files/FilesTests.cs");
            designFiles = ("docs/design/canvas-net/files.md");
            verificationFiles = ("docs/verification/canvas-net/files.md");
            requirementFiles = ("docs/reqstream/canvas-net/files.yaml");
        }

        part fileReferenceResolver : FileReferenceResolver;
        part fileAccessPolicy : FileAccessPolicy;
        part realPath : RealPath;
    }
}
