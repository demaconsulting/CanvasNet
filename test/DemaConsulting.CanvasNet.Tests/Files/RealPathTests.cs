using DemaConsulting.CanvasNet.Files;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Tests.Files;

/// <summary>
///     Unit tests for the real-path unit (<see cref="RealPath"/>): the open of a file through a FileScope scope with a
///     link policy and the reasons it refuses, the real location of a folder, the on-disk spelling of a path, and the
///     path comparison and text rules. Each operating-system scenario runs on its own system and skips on the others;
///     the CI matrix runs Windows, Linux and macOS.
/// </summary>
public class RealPathTests
{
    /// <summary>
    ///     Validates that a trusted open of a plain file reports its final path in the letter case stored on disk, even
    ///     when the open path is written in another letter case on a case-insensitive folder.
    /// </summary>
    [Fact]
    public void RealPath_Open_PlainFile_ReportsItsFinalPathAndAnOpenStream()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        var path = Path.GetFullPath(directory.Write("Folder/File.txt", "content"));

        // Act
        var attempt = RealPath.Open(path, null);
        using var file = attempt.File;

        // Assert
        Assert.Equal(OpenFailure.None, attempt.Failure);
        Assert.NotNull(file);
        Assert.True(RealPath.PathsEqual(Path.Join(FileTestSupport.Canonical(directory.Path), "Folder", "File.txt"), file.FinalPath));
        Assert.Equal(7, file.Length);
        using var reader = new StreamReader(file.Stream);
        Assert.Equal("content", reader.ReadToEnd());
    }

    /// <summary>
    ///     Validates that a trusted open follows a directory link and reports the real path of the target.
    /// </summary>
    [Fact]
    public void RealPath_Open_FileThroughADirectoryLink_ReportsTheTarget()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("target/a.txt", "a");
        FileTestSupport.CreateDirectoryLinkOrSkip(directory.Combine("link"), directory.Combine("target"));

        // Act
        var attempt = RealPath.Open(Path.GetFullPath(directory.Combine("link/a.txt")), null);
        using var file = attempt.File;

        // Assert
        Assert.Equal(OpenFailure.None, attempt.Failure);
        Assert.NotNull(file);
        Assert.EndsWith(Path.Join("target", "a.txt"), file.FinalPath, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Validates that a missing file, a missing folder and a file used as a folder are a miss, and that a directory
    ///     is a refusal of the type, not of the name.
    /// </summary>
    [Fact]
    public void RealPath_Open_MissingAndNonRegularEntries_AreToldApart()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("file.txt", "x");
        Directory.CreateDirectory(directory.Combine("folder"));

        // Act
        var missingFile = RealPath.Open(Path.GetFullPath(directory.Combine("missing.txt")), null);
        var missingFolder = RealPath.Open(Path.GetFullPath(directory.Combine("nope/missing.txt")), null);
        var fileAsFolder = RealPath.Open(Path.GetFullPath(directory.Combine("file.txt/inner.txt")), null);
        var folder = RealPath.Open(Path.GetFullPath(directory.Combine("folder")), null);

        // Assert
        Assert.Equal(OpenFailure.Missing, missingFile.Failure);
        Assert.Equal(OpenFailure.Missing, missingFolder.Failure);
        Assert.Contains(fileAsFolder.Failure, new[] { OpenFailure.Missing, OpenFailure.InvalidPath });
        Assert.Equal(OpenFailure.NotRegularFile, folder.Failure);
    }

    /// <summary>
    ///     Validates on Linux and macOS that a named pipe without a writer is refused as not a regular file at once
    ///     instead of blocking the open, and that a device is not a regular file either.
    /// </summary>
    [Fact]
    public void RealPath_Open_FifoAndDevice_AreNotRegularFilesAndNeverBlock()
    {
        // Arrange
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip(FileTestSupport.UnixOnly);
        }

        using var directory = new SandboxTempDirectory();
        var fifo = Path.GetFullPath(directory.Combine("pipe"));
        var failure = FileTestSupport.CreateFifo(fifo);
        if (failure.Length > 0)
        {
            Assert.Skip(failure);
        }

        // Act
        var pipe = RealPath.Open(fifo, null);
        var device = RealPath.Open("/dev/null", null);

        // Assert
        Assert.Equal(OpenFailure.NotRegularFile, pipe.Failure);
        Assert.Equal(OpenFailure.NotRegularFile, device.Failure);
    }

    /// <summary>
    ///     Validates the within mode: a file below a root is opened, a link that stays inside the root is followed, and
    ///     a link that leaves it, a path outside the roots, and a dot-dot escape are refused with the outside-roots
    ///     reason.
    /// </summary>
    [Fact]
    public void RealPath_Open_WithinMode_FollowsLinksThatStayInsideAndRefusesTheRest()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("root/real/a.txt", "inside");
        directory.Write("outside/o.txt", "outside");
        FileTestSupport.CreateDirectoryLinkOrSkip(directory.Combine("root/in"), directory.Combine("root/real"));
        FileTestSupport.CreateDirectoryLinkOrSkip(directory.Combine("root/out"), directory.Combine("outside"));
        var plan = new ContainmentPlan([Path.GetFullPath(directory.Combine("root"))], LinkMode.Within);

        // Act
        var inside = RealPath.Open(Path.GetFullPath(directory.Combine("root/in/a.txt")), plan);
        using var insideFile = inside.File;
        var leaving = RealPath.Open(Path.GetFullPath(directory.Combine("root/out/o.txt")), plan);
        var outside = RealPath.Open(Path.GetFullPath(directory.Combine("outside/o.txt")), plan);
        var escape = RealPath.Open(Path.GetFullPath(directory.Combine("root/../outside/o.txt")), plan);

        // Assert
        Assert.Equal(OpenFailure.None, inside.Failure);
        Assert.Equal(OpenFailure.Refused, leaving.Failure);
        Assert.Equal(OpenFailure.Refused, outside.Failure);
        Assert.Equal(OpenFailure.Refused, escape.Failure);
        Assert.Contains("outside the allowed roots", leaving.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain(directory.Path, leaving.Reason, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates the block mode: every link below the root is refused, whatever its target, with the link reason,
    ///     while the root itself may be a link and a plain file below it is opened.
    /// </summary>
    [Fact]
    public void RealPath_Open_BlockMode_RefusesEveryLinkBelowTheRootButTrustsTheRoot()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("root/real/a.txt", "inside");
        directory.Write("root/plain.txt", "plain");
        FileTestSupport.CreateDirectoryLinkOrSkip(directory.Combine("root/in"), directory.Combine("root/real"));
        FileTestSupport.CreateDirectoryLinkOrSkip(directory.Combine("linked-root"), directory.Combine("root"));
        var plan = new ContainmentPlan([Path.GetFullPath(directory.Combine("root"))], LinkMode.Block);
        var linkedRoot = new ContainmentPlan([Path.GetFullPath(directory.Combine("linked-root"))], LinkMode.Block);

        // Act
        var plain = RealPath.Open(Path.GetFullPath(directory.Combine("root/plain.txt")), plan);
        using var plainFile = plain.File;
        var linked = RealPath.Open(Path.GetFullPath(directory.Combine("root/in/a.txt")), plan);
        var throughLinkedRoot = RealPath.Open(Path.GetFullPath(directory.Combine("linked-root/plain.txt")), linkedRoot);
        using var rootFile = throughLinkedRoot.File;

        // Assert
        Assert.Equal(OpenFailure.None, plain.Failure);
        Assert.Equal(OpenFailure.Refused, linked.Failure);
        Assert.Contains("symbolic link or junction", linked.Reason, StringComparison.Ordinal);
        Assert.Equal(OpenFailure.None, throughLinkedRoot.Failure);
    }

    /// <summary>
    ///     Validates that a contained open tells what an entry is before it reports a refusal: a link that leads nowhere
    ///     is a missing file and a directory is not a regular file in both link modes, while an existing file outside the
    ///     roots stays a refusal.
    /// </summary>
    /// <param name="block">Whether to confine with the block mode (otherwise the within mode).</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RealPath_Open_ContainedRefusals_KeepTheMissingAndNotAFileClassification(bool block)
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("outside/o.txt", "outside");
        Directory.CreateDirectory(directory.Combine("root"));
        Directory.CreateDirectory(directory.Combine("outside/folder"));
        if (!SandboxLinkSupport.TryCreateFileLink(
                Path.GetFullPath(directory.Combine("root/dangling.txt")), Path.GetFullPath(directory.Combine("outside/nowhere.txt")), out var reason))
        {
            Assert.Skip("File symbolic links cannot be created in this environment: " + reason);
        }

        var plan = new ContainmentPlan([Path.GetFullPath(directory.Combine("root"))], block ? LinkMode.Block : LinkMode.Within);

        // Act
        var dangling = RealPath.Open(Path.GetFullPath(directory.Combine("root/dangling.txt")), plan);
        var folder = RealPath.Open(Path.GetFullPath(directory.Combine("outside/folder")), plan);
        var outsideFile = RealPath.Open(Path.GetFullPath(directory.Combine("outside/o.txt")), plan);

        // Assert
        Assert.Equal(OpenFailure.Missing, dangling.Failure);
        Assert.Equal(OpenFailure.NotRegularFile, folder.Failure);
        Assert.Equal(OpenFailure.Refused, outsideFile.Failure);
    }

    /// <summary>
    ///     Validates that a contained open refuses a hard-linked file (a hard link inside a root can name a file outside
    ///     every root), while a trusted open reads it.
    /// </summary>
    [Fact]
    public void RealPath_Open_HardLinkedFile_IsRefusedWhenContainedAndReadWhenTrusted()
    {
        // Arrange
        using var scratch = ScratchDirectory.Create("canvasnet-");
        scratch.RequireLink(LinkKind.HardLink);
        scratch.WriteText("outside/o.txt", "outside");
        scratch.CreateFolder("root");
        Assert.True(scratch.TryCreateLink(LinkKind.HardLink, "root/hard.txt", "outside/o.txt", out var hard, out var reason), reason);
        var plan = new ContainmentPlan([scratch.PathOf("root")], LinkMode.Within);

        // Act
        var contained = RealPath.Open(hard, plan);
        var trusted = RealPath.Open(hard, null);
        using var trustedFile = trusted.File;

        // Assert
        Assert.Equal(OpenFailure.Refused, contained.Failure);
        Assert.Contains("hard link", contained.Reason, StringComparison.Ordinal);
        Assert.Equal(OpenFailure.None, trusted.Failure);
    }

    /// <summary>
    ///     Validates that a contained open fails closed when a root does not exist: the policy cannot be applied, so the
    ///     file is refused rather than opened unconfined.
    /// </summary>
    [Fact]
    public void RealPath_Open_MissingRoot_IsRefusedAndNeverOpenedUnconfined()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("a.txt", "a");
        var plan = new ContainmentPlan([Path.GetFullPath(directory.Combine("missing-root"))], LinkMode.Within);

        // Act
        var attempt = RealPath.Open(Path.GetFullPath(directory.Combine("a.txt")), plan);

        // Assert
        Assert.Equal(OpenFailure.Refused, attempt.Failure);
        Assert.Null(attempt.File);
    }

    /// <summary>
    ///     Validates that a plan whose root cannot be confined (here a root that does not exist; on macOS also a root on a
    ///     file system FileScope does not know to be local, such as <c>/dev</c>) still tells a directory from a file and a
    ///     missing entry from an existing one, while an existing file stays refused.
    /// </summary>
    [Fact]
    public void RealPath_Open_RootThatCannotBeConfined_StillClassifiesDirectoriesAndMissingEntries()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("a.txt", "a");
        Directory.CreateDirectory(directory.Combine("folder"));
        var plan = new ContainmentPlan([Path.GetFullPath(directory.Combine("missing-root"))], LinkMode.Within);

        // Act
        var folder = RealPath.Open(Path.GetFullPath(directory.Combine("folder")), plan);
        var missing = RealPath.Open(Path.GetFullPath(directory.Combine("missing.txt")), plan);
        var file = RealPath.Open(Path.GetFullPath(directory.Combine("a.txt")), plan);

        // Assert
        Assert.Equal(OpenFailure.NotRegularFile, folder.Failure);
        Assert.Equal(OpenFailure.Missing, missing.Failure);
        Assert.Equal(OpenFailure.Refused, file.Failure);
    }

    /// <summary>
    ///     Validates that the real location of a linked folder is its target, and that a missing folder and a file have
    ///     none.
    /// </summary>
    [Fact]
    public void RealPath_TryGetFolderLocation_LinkedDirectory_ReturnsTheTarget()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        Directory.CreateDirectory(directory.Combine("target"));
        FileTestSupport.CreateDirectoryLinkOrSkip(directory.Combine("link"), directory.Combine("target"));
        directory.Write("file.txt", "x");

        // Act
        var viaLink = RealPath.TryGetFolderLocation(Path.GetFullPath(directory.Combine("link")));
        var direct = RealPath.TryGetFolderLocation(Path.GetFullPath(directory.Combine("target")));
        var missing = RealPath.TryGetFolderLocation(Path.GetFullPath(directory.Combine("missing")));
        var file = RealPath.TryGetFolderLocation(Path.GetFullPath(directory.Combine("file.txt")));

        // Assert
        Assert.NotNull(viaLink);
        Assert.True(RealPath.PathsEqual(direct!, viaLink));
        Assert.EndsWith("target", viaLink, StringComparison.OrdinalIgnoreCase);
        Assert.Null(missing);
        Assert.Null(file);
    }

    /// <summary>
    ///     Validates on Linux and macOS that a folder the process may search but not read (execute-only) has no real
    ///     location through FileScope, which reads the folder to resolve it, and that a confinement to such a folder
    ///     therefore fails closed (the file is refused, never opened unconfined), while a file inside it is still read
    ///     by a trusted open. Skips when permissions are not enforced (root).
    /// </summary>
    [Fact]
    public void RealPath_ExecuteOnlyFolder_HasNoLocationAndAContainedOpenFailsClosed()
    {
        // Arrange
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip(FileTestSupport.UnixOnly);
        }

        using var directory = new SandboxTempDirectory();
        var file = Path.GetFullPath(directory.Write("search-only/a.txt", "a"));
        var folder = Path.GetDirectoryName(file)!;
        try
        {
            if (!FileTestSupport.TryMakeExecuteOnly(folder))
            {
                Assert.Skip(FileTestSupport.PermissionsNotEnforced);
            }

            // Act
            var location = RealPath.TryGetFolderLocation(folder);
            var contained = RealPath.Open(file, new ContainmentPlan([folder], LinkMode.Within));
            var trusted = RealPath.Open(file, null);
            using var trustedFile = trusted.File;

            // Assert
            Assert.Null(location);
            Assert.Equal(OpenFailure.Refused, contained.Failure);
            Assert.Equal(OpenFailure.None, trusted.Failure);
        }
        finally
        {
            FileTestSupport.RestoreOwnerAccess(folder);
        }
    }

    /// <summary>
    ///     Validates in a folder that ignores letter case that a folder written in another letter case has the stored
    ///     case as its real location and a path written in another case is given in the stored case. Skips where the
    ///     temporary folder compares letter case.
    /// </summary>
    [Fact]
    public void RealPath_ExactSpelling_FolderAndFileInAnotherCase_GiveTheStoredCase()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        FileTestSupport.RequireCaseInsensitive(directory.Path);
        var stored = Path.GetFullPath(directory.Write("Folder/File.txt", "x"));
        var written = Path.Join(Path.GetDirectoryName(Path.GetDirectoryName(stored)), "FOLDER", "file.TXT");

        // Act
        var spelling = RealPath.ExactSpelling(written);
        var location = RealPath.TryGetFolderLocation(Path.Join(Path.GetDirectoryName(Path.GetDirectoryName(stored)), "FOLDER"));

        // Assert
        Assert.Equal(stored, spelling);
        Assert.NotNull(location);
        Assert.True(RealPath.PathsEqual(FileTestSupport.Canonical(Path.GetDirectoryName(stored)!), location), location);
    }

    /// <summary>
    ///     Validates on Windows that a path written with short (8.3) names is given in its long spelling: the framework
    ///     expands the short names that exist when it makes a path full, and FileScope itself refuses a short name in a
    ///     contained scope. Skips where the volume does not create short names.
    /// </summary>
    [Fact]
    public void RealPath_ExactSpelling_ShortNameSpelling_IsExpanded()
    {
        // Arrange
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip(FileTestSupport.WindowsOnly);
        }

        using var directory = new SandboxTempDirectory();
        var file = Path.GetFullPath(directory.Write("a-long-folder-name/a-long-file-name.txt", "a"));
        var shortFile = FileTestSupport.TryGetShortPath(file);
        if (shortFile is null || !shortFile.Contains('~', StringComparison.Ordinal))
        {
            Assert.Skip("The volume does not create short (8.3) names.");
        }

        // Act
        var spelling = RealPath.ExactSpelling(shortFile);

        // Assert
        Assert.Equal(file, spelling);
    }

    /// <summary>
    ///     Validates that a path with a missing component is kept as written, and that a path that matches several
    ///     entries ignoring case, none of them spelled exactly, is kept as written too (it can then only fail to match).
    /// </summary>
    [Fact]
    public void RealPath_ExactSpelling_MissingTailAndAmbiguousName_AreKeptAsWritten()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("Folder/File.txt", "x");
        var missing = Path.GetFullPath(directory.Combine("Folder/missing.txt"));

        // Act
        var spelling = RealPath.ExactSpelling(missing);

        // Assert
        Assert.Equal(missing, spelling);
    }

    /// <summary>
    ///     Validates on Linux, where folders compare letter case, that when both case variants exist the exact name wins
    ///     and a name that matches only two other variants is kept as written.
    /// </summary>
    [Fact]
    public void RealPath_ExactSpelling_BothCaseVariantsExist_KeepsTheNameAsWritten()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        FileTestSupport.RequireCaseSensitive(directory.Path);
        directory.Write("a.txt", "lower");
        directory.Write("A.TXT", "upper");
        var exact = Path.GetFullPath(directory.Combine("a.txt"));
        var ambiguous = Path.GetFullPath(directory.Combine("A.txt"));

        // Act
        var exactSpelling = RealPath.ExactSpelling(exact);
        var ambiguousSpelling = RealPath.ExactSpelling(ambiguous);

        // Assert
        Assert.Equal(exact, exactSpelling);
        Assert.Equal(ambiguous, ambiguousSpelling);
    }

    /// <summary>
    ///     Validates on Windows that real paths on a volume without a drive letter are compared exactly, like any other
    ///     real path: a file below <c>\\?\Volume{GUID}\Docs</c> is under it and under the volume root, and not under
    ///     <c>\\?\Volume{GUID}\docs</c> or another volume.
    /// </summary>
    [Fact]
    public void RealPath_IsUnder_VolumeGuidPaths_ComparedExactly()
    {
        // Arrange
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip(FileTestSupport.WindowsOnly);
        }

        const string Volume = @"\\?\Volume{67589fd6-ee90-4e7d-9ad7-a17168a66d75}\";
        const string Other = @"\\?\Volume{0f1e2d3c-4b5a-6978-8796-a5b4c3d2e1f0}\";
        var file = Volume + @"Docs\a.txt";

        // Act / Assert
        Assert.True(RealPath.IsUnder(file, Volume + "Docs"));
        Assert.True(RealPath.IsUnder(file, Volume));
        Assert.False(RealPath.IsUnder(file, Volume + "docs"));
        Assert.False(RealPath.IsUnder(file, Other + "Docs"));
    }

    /// <summary>
    ///     Validates on Windows that a UNC path is a network location, while a local path and the device namespaces are
    ///     not. A mapped network drive cannot be created on CI and is not covered here.
    /// </summary>
    [Fact]
    public void RealPath_IsNetworkLocation_UncAndLocalPaths_AreClassified()
    {
        // Arrange
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip(FileTestSupport.WindowsOnly);
        }

        using var directory = new SandboxTempDirectory();
        var local = Path.GetFullPath(directory.Write("a.txt", "a"));

        // Act / Assert
        Assert.True(RealPath.IsNetworkLocation(@"\\server\share\x"));
        Assert.False(RealPath.IsNetworkLocation(local));
        Assert.False(RealPath.IsNetworkLocation(@"\\?\C:\x"));
        Assert.True(RealPath.IsNetworkLocation(@"\\?\UNC\server\share\x"));
        Assert.False(RealPath.IsNetworkLocation(@"\\?\GLOBALROOT\Device\HarddiskVolume1\x"));
        Assert.False(RealPath.IsNetworkLocation(@"\\.\NUL"));
    }

    /// <summary>
    ///     Validates the comparison rules: a folder contains itself and what lies below its separator but not a sibling
    ///     that shares its name as a prefix, trailing separators do not matter, and the deepest shared folder is found by
    ///     whole components.
    /// </summary>
    [Fact]
    public void RealPath_IsUnder_BoundaryIsTheSeparator()
    {
        // Arrange
        var root = Path.GetFullPath(Path.Join(Path.GetTempPath(), "real-path-root"));
        var separator = Path.DirectorySeparatorChar;
        var systemRoot = Path.GetPathRoot(root)!;

        // Act / Assert
        Assert.True(RealPath.IsUnder(root, root));
        Assert.True(RealPath.IsUnder(root + separator + "a.txt", root));
        Assert.True(RealPath.IsUnder(root + separator + "a.txt", root + separator));
        Assert.False(RealPath.IsUnder(root + "-sibling" + separator + "a.txt", root));
        Assert.True(RealPath.IsUnder(root, systemRoot));
        Assert.True(RealPath.PathsEqual(root + separator, root));
        Assert.Equal(root, RealPath.CommonAncestor(root + separator + "a" + separator + "x.txt", root + separator + "b"));
        Assert.Equal(Path.GetDirectoryName(root), RealPath.CommonAncestor(root + separator + "a.txt", root + "-sibling" + separator + "b"));
    }

    /// <summary>
    ///     Validates the classification of extended-length and device-namespace paths (pure text, so it runs on every
    ///     system): only <c>\\?\</c> followed by a drive or a volume GUID is an ordinary extended-length path; every
    ///     device-namespace spelling is recognized as one.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <param name="ordinary">Whether it is an ordinary extended-length path.</param>
    /// <param name="deviceNamespace">Whether it is in a device namespace.</param>
    [Theory]
    [InlineData(@"\\?\C:\docs", true, true)]
    [InlineData(@"\\?\c:\", true, true)]
    [InlineData(@"\\?\Z:", true, true)]
    [InlineData(@"\\?\Volume{67589fd6-ee90-4e7d-9ad7-a17168a66d75}\docs", true, true)]
    [InlineData(@"\\?\volume{67589FD6-EE90-4E7D-9AD7-A17168A66D75}", true, true)]
    [InlineData(@"\\?\GLOBALROOT\Device\HarddiskVolume1\docs", false, true)]
    [InlineData(@"\\?\UNC\server\share", false, true)]
    [InlineData(@"\\?\pipe\x", false, true)]
    [InlineData(@"\\?\Volume{not-a-guid}\docs", false, true)]
    [InlineData(@"\\?\Volume{67589fd6-ee90-4e7d-9ad7-a17168a66d75}x", false, true)]
    [InlineData(@"\\?\C:docs", false, true)]
    [InlineData(@"\\.\C:\docs", false, true)]
    [InlineData(@"\??\C:\docs", false, true)]
    [InlineData("//?/C:/docs", false, true)]
    [InlineData(@"C:\docs", false, false)]
    [InlineData(@"\\server\share", false, false)]
    [InlineData("/home/docs", false, false)]
    public void RealPath_IsOrdinaryExtendedPath_AcceptsOnlyDriveAndVolumeRoots(string path, bool ordinary, bool deviceNamespace)
    {
        // Act
        var isOrdinary = RealPath.IsOrdinaryExtendedPath(path);
        var isDevice = RealPath.IsWindowsDeviceNamespace(path);

        // Assert
        Assert.Equal(ordinary, isOrdinary);
        Assert.Equal(deviceNamespace, isDevice);
    }

    /// <summary>
    ///     Validates that the reserved Windows device names are recognized in every spelling Windows accepts, in a single
    ///     component and anywhere in a path, and that names that merely resemble them are not. The check is pure text, so
    ///     it runs on every system.
    /// </summary>
    /// <param name="component">The path component.</param>
    /// <param name="reserved">Whether it is a reserved device name.</param>
    [Theory]
    [InlineData("CON", true)]
    [InlineData("prn", true)]
    [InlineData("Aux", true)]
    [InlineData("NUL", true)]
    [InlineData("NUL.txt", true)]
    [InlineData("NUL ", true)]
    [InlineData("NUL...", true)]
    [InlineData("NUL .txt", true)]
    [InlineData("NUL:", true)]
    [InlineData("NUL:stream", true)]
    [InlineData("COM0", true)]
    [InlineData("com9", true)]
    [InlineData("LPT1.log", true)]
    [InlineData("COM\u00B9", true)]
    [InlineData("LPT\u00B2", true)]
    [InlineData("lpt\u00B3", true)]
    [InlineData("CONIN$", true)]
    [InlineData("conout$.x", true)]
    [InlineData("NULL", false)]
    [InlineData("CONSOLE", false)]
    [InlineData("COM10", false)]
    [InlineData("COM", false)]
    [InlineData("LPT", false)]
    [InlineData("a.NUL", false)]
    [InlineData(" NUL", false)]
    [InlineData("nul_x", false)]
    [InlineData("CONIN", false)]
    public void RealPath_IsWindowsDeviceName_RecognizesEveryReservedSpelling(string component, bool reserved)
    {
        // Act
        var single = RealPath.IsWindowsDeviceName(component);
        var inPath = RealPath.HasWindowsDeviceName("C:/docs/" + component + "/a.txt");

        // Assert
        Assert.Equal(reserved, single);
        Assert.Equal(reserved, inPath);
    }

    /// <summary>
    ///     Validates that real paths are compared letter for letter on every platform (pure text): a folder that differs
    ///     from the root only in letter case is outside it, while the root itself, a path below it and trailing
    ///     separators behave as before, and a sibling that shares the root's name as a prefix is outside. The written-path
    ///     test keeps the platform rule.
    /// </summary>
    [Fact]
    public void RealPath_IsUnder_ComparesLetterCaseExactly()
    {
        // Arrange: a root and its letter-case variant spelled for this platform
        var windows = OperatingSystem.IsWindows();
        var separator = Path.DirectorySeparatorChar;
        var root = windows ? @"C:\work\allowed" : "/work/allowed";
        var variant = windows ? @"C:\work\ALLOWED" : "/work/ALLOWED";
        var platformIgnoresCase = windows || OperatingSystem.IsMacOS();

        // Act
        var variantInside = RealPath.IsUnder(variant + separator + "x", root);
        var inside = RealPath.IsUnder(root + separator + "x", root);
        var itself = RealPath.IsUnder(root, root);
        var rootWithSeparator = RealPath.IsUnder(root + separator + "x", root + separator);
        var pathWithSeparator = RealPath.IsUnder(root + separator, root);
        var sibling = RealPath.IsUnder(root + "2" + separator + "x", root);
        var equal = RealPath.PathsEqual(variant, root);
        var writtenVariantInside = RealPath.IsUnderAsWritten(variant + separator + "x", root);

        // Assert
        Assert.False(variantInside);
        Assert.True(inside);
        Assert.True(itself);
        Assert.True(rootWithSeparator);
        Assert.True(pathWithSeparator);
        Assert.False(sibling);
        Assert.False(equal);
        Assert.Equal(platformIgnoresCase, writtenVariantInside);
    }

    /// <summary>
    ///     Validates that the deepest shared folder is found by components compared letter for letter (pure text), so a
    ///     folder that differs only in letter case is not shared, while on Windows a drive letter in either case is the
    ///     same root.
    /// </summary>
    [Fact]
    public void RealPath_CommonAncestor_ComparesComponentsExactly()
    {
        // Arrange
        var windows = OperatingSystem.IsWindows();
        var separator = Path.DirectorySeparatorChar;
        var parent = windows ? @"C:\work" : "/work";

        // Act
        var shared = RealPath.CommonAncestor(parent + separator + "ALLOWED" + separator + "x", parent + separator + "allowed");
        var same = RealPath.CommonAncestor(parent + separator + "allowed" + separator + "x", parent + separator + "allowed");

        // Assert
        Assert.Equal(parent, shared);
        Assert.Equal(parent + separator + "allowed", same);
        if (windows)
        {
            Assert.Equal(@"c:\work\allowed", RealPath.CommonAncestor(@"c:\work\allowed\x", @"C:\work\allowed"));
        }
    }
}
