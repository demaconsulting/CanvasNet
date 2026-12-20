using DemaConsulting.CanvasNet.Files;

namespace DemaConsulting.CanvasNet.Tests.Files;

/// <summary>
///     Unit tests for <see cref="FileAccessPolicy"/> and <see cref="FileAccessDecision"/>: the built-in policies, their
///     composition, and policies made from a function. The policies are asked directly with requests built by the test
///     over real temporary folders, because roots and anchors are compared in their real location.
/// </summary>
public class FileAccessPolicyTests
{
    /// <summary>
    ///     Builds a request.
    /// </summary>
    /// <param name="baseDirectory">The base directory.</param>
    /// <param name="requestedPath">The path as written.</param>
    /// <param name="realPath">The real path.</param>
    /// <returns>The request.</returns>
    private static FileAccessRequest Request(string baseDirectory, string requestedPath, string realPath) => new()
    {
        Reference = Path.GetFileName(requestedPath),
        BaseDirectory = Path.GetFullPath(baseDirectory),
        RequestedPath = Path.GetFullPath(requestedPath),
        RealPath = realPath,
    };

    /// <summary>
    ///     Validates that the default policy allows every request, is named <c>any</c>, and needs no real path.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_AllowAll_AnyRequest_IsAllowedAndNamedAny()
    {
        // Arrange
        var policy = FileAccessPolicy.AllowAll;
        var request = Request(Path.GetTempPath(), "/anywhere/at/all.txt", "/somewhere/else.txt");

        // Act
        var decision = policy.Check(request);

        // Assert
        Assert.True(decision.IsAllowed);
        Assert.Equal("any", policy.Name);
        Assert.Equal("any", policy.ToString());
        Assert.False(policy.RequiresRealPath);
        Assert.Null(policy.PreCheck(Path.GetFullPath("/anywhere/at/all.txt")));
    }

    /// <summary>
    ///     Validates that the roots policy allows a file whose written and real paths lie inside a root, or equal it.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_UnderRoots_RealPathInsideOrEqualToARoot_IsAllowed()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        var root = Directory.CreateDirectory(directory.Combine("root")).FullName;
        var canonical = FileTestSupport.Canonical(root);
        var policy = FileAccessPolicy.UnderRoots(directory.Combine("other"), root);

        // Act
        var inside = policy.Check(Request(root, Path.Join(root, "sub", "a.txt"), Path.Join(canonical, "sub", "a.txt")));
        var equal = policy.Check(Request(root, root, canonical));

        // Assert
        Assert.True(inside.IsAllowed);
        Assert.True(equal.IsAllowed);
        Assert.Equal("roots", policy.Name);
        Assert.True(policy.RequiresRealPath);
    }

    /// <summary>
    ///     Validates that a sibling folder whose name starts with the root's name is outside the root.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_UnderRoots_SiblingWithSharedPrefix_IsDenied()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        var root = Directory.CreateDirectory(directory.Combine("root")).FullName;
        var sibling = Directory.CreateDirectory(directory.Combine("root-sibling")).FullName;
        var policy = FileAccessPolicy.UnderRoots(root);
        var written = Path.Join(sibling, "a.txt");

        // Act
        var early = policy.PreCheck(written);
        var decision = policy.Check(Request(root, written, Path.Join(FileTestSupport.Canonical(sibling), "a.txt")));

        // Assert
        Assert.False(early!.IsAllowed);
        Assert.False(decision.IsAllowed);
    }

    /// <summary>
    ///     Validates that a root that did not exist when the policy was created denies a request inside it before any
    ///     open even when another root exists, alone and combined with the no-symlinks policy, while a file in the
    ///     existing root is not denied by the pre-check.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_UnderRoots_OneExistingAndOneMissingRoot_DeniesTheMissingRootBeforeTheOpen()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        var live = Directory.CreateDirectory(directory.Combine("live")).FullName;
        var dead = Path.GetFullPath(directory.Combine("dead"));
        var roots = FileAccessPolicy.UnderRoots(live, dead);
        var combined = FileAccessPolicy.Combine(roots, FileAccessPolicy.NoSymlinks);
        Directory.CreateDirectory(dead);

        // Act
        var inDead = roots.PreCheck(Path.Join(dead, "a.txt"));
        var combinedInDead = combined.PreCheck(Path.Join(dead, "a.txt"));
        var inLive = roots.PreCheck(Path.Join(live, "a.txt"));
        var combinedInLive = combined.PreCheck(Path.Join(live, "a.txt"));

        // Assert
        Assert.NotNull(inDead);
        Assert.False(inDead.IsAllowed);
        Assert.Contains("did not exist", inDead.Reason, StringComparison.Ordinal);
        Assert.NotNull(combinedInDead);
        Assert.False(combinedInDead.IsAllowed);
        Assert.Null(inLive);
        Assert.Null(combinedInLive);
    }

    /// <summary>
    ///     Validates that a root that did not exist when the policy was created allows nothing, even once it exists: its
    ///     real location was not captured, and the policy never resolves it by name later (fail closed).
    /// </summary>
    [Fact]
    public void FileAccessPolicy_UnderRoots_RootCreatedAfterThePolicy_AllowsNothing()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        var root = Path.GetFullPath(directory.Combine("later"));
        var policy = FileAccessPolicy.UnderRoots(root);
        Directory.CreateDirectory(root);
        var file = Path.Join(root, "a.txt");

        // Act
        var early = policy.PreCheck(file);
        var decision = policy.Check(Request(root, file, Path.Join(FileTestSupport.Canonical(root), "a.txt")));

        // Assert: the written path is inside the dead root, so the pre-check already denies it (nothing is opened to find
        // out), and so does the check after the open
        Assert.NotNull(early);
        Assert.False(early.IsAllowed);
        Assert.Equal("the allowed root it is in did not exist when the policy was created, so it allows nothing", early.Reason);
        Assert.False(decision.IsAllowed);
        Assert.Equal("the allowed root it is in did not exist when the policy was created, so it allows nothing", decision.Reason);
        Assert.NotNull(decision.Hint);
    }

    /// <summary>
    ///     Validates that a file written inside a root whose real path lies outside every root is denied with a reason
    ///     and a hint.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_UnderRoots_RealPathOutsideEveryRoot_IsDeniedWithReasonAndHint()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        var root = Directory.CreateDirectory(directory.Combine("root")).FullName;
        var outside = Directory.CreateDirectory(directory.Combine("outside")).FullName;
        var policy = FileAccessPolicy.UnderRoots(root);

        // Act
        var decision = policy.Check(Request(root, Path.Join(root, "link", "a.txt"), Path.Join(FileTestSupport.Canonical(outside), "a.txt")));

        // Assert
        Assert.False(decision.IsAllowed);
        Assert.Equal("its real path is outside the allowed roots", decision.Reason);
        Assert.NotNull(decision.Hint);
    }

    /// <summary>
    ///     Validates that a path as written outside every root is denied before the open, and also after it even when
    ///     its real path lies inside a root (an outside link that points in is refused).
    /// </summary>
    [Fact]
    public void FileAccessPolicy_UnderRoots_WrittenPathOutsideEveryRoot_IsDeniedByThePreCheck()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        var root = Directory.CreateDirectory(directory.Combine("root")).FullName;
        var outside = Directory.CreateDirectory(directory.Combine("outside")).FullName;
        var policy = FileAccessPolicy.UnderRoots(root);
        var written = Path.Join(outside, "link-in", "a.txt");

        // Act
        var early = policy.PreCheck(written);
        var insideEarly = policy.PreCheck(Path.Join(root, "a.txt"));
        var late = policy.Check(Request(outside, written, Path.Join(FileTestSupport.Canonical(root), "a.txt")));

        // Assert
        Assert.False(early!.IsAllowed);
        Assert.Equal("the path as written is outside the allowed roots", early.Reason);
        Assert.Null(insideEarly);
        Assert.False(late.IsAllowed);
    }

    /// <summary>
    ///     Validates that the roots policy rejects missing, empty and invalid roots when it is created, and on Windows a
    ///     root in a device namespace other than an ordinary extended-length drive path.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_UnderRoots_InvalidRoots_Throw()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => FileAccessPolicy.UnderRoots((string[])null!));
        Assert.Throws<ArgumentNullException>(() => FileAccessPolicy.UnderRoots((IEnumerable<string>)null!));
        Assert.Throws<ArgumentNullException>(() => FileAccessPolicy.UnderRoots((string)null!));
        Assert.Throws<ArgumentException>(() => FileAccessPolicy.UnderRoots());
        Assert.Throws<ArgumentException>(() => FileAccessPolicy.UnderRoots(string.Empty));
        Assert.Throws<ArgumentException>(() => FileAccessPolicy.UnderRoots("   "));
        Assert.Throws<ArgumentException>(() => FileAccessPolicy.UnderRoots("bad\0root"));
        if (OperatingSystem.IsWindows())
        {
            Assert.Throws<ArgumentException>(() => FileAccessPolicy.UnderRoots(@"\\?\GLOBALROOT\Device\HarddiskVolume1\docs"));
            Assert.Throws<ArgumentException>(() => FileAccessPolicy.UnderRoots(@"\\.\C:\docs"));
            Assert.Equal("roots", FileAccessPolicy.UnderRoots(@"\\?\" + Path.GetTempPath()).Name);
        }
    }

    /// <summary>
    ///     Validates that a real path that differs from a root only in letter case is outside it on every platform (the
    ///     real path is compared exactly), while the path as written keeps the platform rule: it passes the pre-check on
    ///     Windows and macOS and fails it on Linux.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_UnderRoots_RealPathDifferingFromARootInLetterCase_IsDenied()
    {
        // Arrange: the written and real paths spell the root in upper case
        using var directory = new SandboxTempDirectory();
        var root = Directory.CreateDirectory(directory.Combine("root")).FullName;
        var policy = FileAccessPolicy.UnderRoots(root);
        var upper = Path.Join(root.ToUpperInvariant(), "A.TXT");
        var writtenPasses = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();

        // Act
        var early = policy.PreCheck(Path.GetFullPath(upper));
        var decision = policy.Check(Request(root, upper, Path.Join(FileTestSupport.Canonical(root).ToUpperInvariant(), "A.TXT")));

        // Assert
        Assert.False(decision.IsAllowed);
        Assert.Equal(writtenPasses, early is null);
        Assert.Equal(
            writtenPasses ? "its real path is outside the allowed roots" : "the path as written is outside the allowed roots",
            decision.Reason);
    }

    /// <summary>
    ///     Validates in a folder that ignores letter case that a root written in another letter case still allows the
    ///     files inside it: its real location is captured in the case stored on disk. Skips where the temporary folder
    ///     compares letter case.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_UnderRoots_RootWrittenInAnotherLetterCase_AllowsFilesInside()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        FileTestSupport.RequireCaseInsensitive(directory.Path);
        var root = Directory.CreateDirectory(directory.Combine("root")).FullName;
        var policy = FileAccessPolicy.UnderRoots(root.ToUpperInvariant());

        // Act
        var decision = policy.Check(Request(root, Path.Join(root, "a.txt"), Path.Join(FileTestSupport.Canonical(root), "a.txt")));

        // Assert
        Assert.True(decision.IsAllowed);
    }

    /// <summary>
    ///     Validates that the no-symlinks policy allows a file whose real path is the written path below the folder the
    ///     reference starts from.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_NoSymlinks_RealPathMatchesTheWrittenPath_IsAllowed()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        var baseDirectory = Directory.CreateDirectory(directory.Combine("base")).FullName;
        var policy = FileAccessPolicy.NoSymlinks;

        // Act
        var decision = policy.Check(Request(
            baseDirectory, Path.Join(baseDirectory, "sub", "a.txt"), Path.Join(FileTestSupport.Canonical(baseDirectory), "sub", "a.txt")));

        // Assert
        Assert.True(decision.IsAllowed);
        Assert.Equal("no-symlinks", policy.Name);
        Assert.True(policy.RequiresRealPath);
    }

    /// <summary>
    ///     Validates that the no-symlinks policy denies a file whose real path differs from the written path below the
    ///     folder the reference starts from.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_NoSymlinks_RealPathDiffersBelowTheAnchor_IsDenied()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        var baseDirectory = Directory.CreateDirectory(directory.Combine("base")).FullName;

        // Act
        var decision = FileAccessPolicy.NoSymlinks.Check(Request(
            baseDirectory, Path.Join(baseDirectory, "link", "a.txt"), Path.Join(FileTestSupport.Canonical(baseDirectory), "target", "a.txt")));

        // Assert
        Assert.False(decision.IsAllowed);
        Assert.Contains("symbolic link or junction", decision.Reason, StringComparison.Ordinal);
        Assert.NotNull(decision.Hint);
    }

    /// <summary>
    ///     Validates that a link at or above the folder a reference starts from is trusted by the no-symlinks policy.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_NoSymlinks_LinkAboveTheAnchor_IsTrusted()
    {
        // Arrange: the base directory is a link to a real folder
        using var directory = new SandboxTempDirectory();
        var real = Directory.CreateDirectory(directory.Combine("real-base")).FullName;
        var linked = directory.Combine("linked-base");
        FileTestSupport.CreateDirectoryLinkOrSkip(linked, real);

        // Act
        var decision = FileAccessPolicy.NoSymlinks.Check(Request(
            linked, Path.Join(linked, "a.txt"), Path.Join(FileTestSupport.Canonical(real), "a.txt")));

        // Assert
        Assert.True(decision.IsAllowed);
    }

    /// <summary>
    ///     Validates on Windows that a path written with short (8.3) names is compared in its long spelling, so it is not
    ///     mistaken for a link. Skips where the volume does not create short names.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_NoSymlinks_ShortNameSpelling_IsAllowed()
    {
        // Arrange
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip(FileTestSupport.WindowsOnly);
        }

        using var directory = new SandboxTempDirectory();
        var baseDirectory = Directory.CreateDirectory(directory.Combine("base")).FullName;
        var longFolder = Directory.CreateDirectory(Path.Join(baseDirectory, "a-long-folder-name")).FullName;
        File.WriteAllText(Path.Join(longFolder, "a.txt"), "a");
        var shortFolder = FileTestSupport.TryGetShortPath(longFolder);
        if (shortFolder is null || !shortFolder.Contains('~', StringComparison.Ordinal))
        {
            Assert.Skip("The volume does not create short (8.3) names.");
        }

        // Act
        var decision = FileAccessPolicy.NoSymlinks.Check(Request(
            baseDirectory, Path.Join(shortFolder, "a.txt"), Path.Join(FileTestSupport.Canonical(longFolder), "a.txt")));

        // Assert
        Assert.True(decision.IsAllowed);
    }

    /// <summary>
    ///     Validates that the no-symlinks policy denies a file whose real path differs from the written path below the
    ///     anchor only in letter case: on a folder that compares letter case that is another folder.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_NoSymlinks_RealPathDifferingInLetterCaseBelowTheAnchor_IsDenied()
    {
        // Arrange: the written folder exists as written; the reported real path spells it in upper case
        using var directory = new SandboxTempDirectory();
        var baseDirectory = Directory.CreateDirectory(directory.Combine("base")).FullName;
        Directory.CreateDirectory(Path.Join(baseDirectory, "sub"));

        // Act
        var decision = FileAccessPolicy.NoSymlinks.Check(Request(
            baseDirectory, Path.Join(baseDirectory, "sub", "a.txt"), Path.Join(FileTestSupport.Canonical(baseDirectory), "SUB", "a.txt")));

        // Assert
        Assert.False(decision.IsAllowed);
        Assert.Contains("symbolic link or junction", decision.Reason, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates in a folder that ignores letter case that a path written in another letter case than the one stored
    ///     on disk is compared in its on-disk spelling, so it is not mistaken for a link. Skips where the temporary folder
    ///     compares letter case (there the written path names no file, so the case variant is kept as written).
    /// </summary>
    [Fact]
    public void FileAccessPolicy_NoSymlinks_WrittenPathInAnotherLetterCase_IsAllowed()
    {
        // Arrange: stored as sub/a.txt, written as SUB/A.TXT
        using var directory = new SandboxTempDirectory();
        FileTestSupport.RequireCaseInsensitive(directory.Path);
        var baseDirectory = Directory.CreateDirectory(directory.Combine("base")).FullName;
        directory.Write("base/sub/a.txt", "a");

        // Act
        var decision = FileAccessPolicy.NoSymlinks.Check(Request(
            baseDirectory, Path.Join(baseDirectory, "SUB", "A.TXT"), Path.Join(FileTestSupport.Canonical(baseDirectory), "sub", "a.txt")));

        // Assert
        Assert.True(decision.IsAllowed);
    }

    /// <summary>
    ///     Validates in a folder that compares letter case that a link named like its target in another letter case
    ///     (<c>Docs</c> pointing to <c>docs</c>) is denied. Skips where the temporary folder ignores letter case.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_NoSymlinks_LinkNamedLikeItsTargetInAnotherCase_IsDenied()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        FileTestSupport.RequireCaseSensitive(directory.Path);
        var baseDirectory = Directory.CreateDirectory(directory.Combine("base")).FullName;
        directory.Write("base/docs/a.txt", "a");
        FileTestSupport.CreateDirectoryLinkOrSkip(Path.Join(baseDirectory, "Docs"), Path.Join(baseDirectory, "docs"));

        // Act
        var decision = FileAccessPolicy.NoSymlinks.Check(Request(
            baseDirectory, Path.Join(baseDirectory, "Docs", "a.txt"), Path.Join(FileTestSupport.Canonical(baseDirectory), "docs", "a.txt")));

        // Assert
        Assert.False(decision.IsAllowed);
    }

    /// <summary>
    ///     Validates in a folder that compares letter case that a folder named like the base directory in another letter
    ///     case is not trusted as the anchor: <c>ALLOWED</c> is a link to another folder next to the base directory
    ///     <c>allowed</c>, and a file reached through it is denied. Skips where the temporary folder ignores letter case.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_NoSymlinks_AnchorInAnotherLetterCaseThanTheBase_IsNotTrusted()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        FileTestSupport.RequireCaseSensitive(directory.Path);
        var baseDirectory = Directory.CreateDirectory(directory.Combine("allowed")).FullName;
        directory.Write("elsewhere/a.txt", "a");
        var variant = Path.GetFullPath(directory.Combine("ALLOWED"));
        FileTestSupport.CreateDirectoryLinkOrSkip(variant, directory.Combine("elsewhere"));

        // Act
        var decision = FileAccessPolicy.NoSymlinks.Check(Request(
            baseDirectory, Path.Join(variant, "a.txt"), Path.Join(FileTestSupport.Canonical(directory.Combine("elsewhere")), "a.txt")));

        // Assert
        Assert.False(decision.IsAllowed);
    }

    /// <summary>
    ///     Validates on Windows that the link match accepts a trusted folder and a real path on a volume without a drive
    ///     letter (both in the <c>\\?\Volume{GUID}\</c> form): the real path that is the anchor followed by the path
    ///     as written matches, and one in another folder of that volume does not.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_MatchesWithoutLinks_VolumeGuidAnchorAndRealPath_Match()
    {
        // Arrange
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip(FileTestSupport.WindowsOnly);
        }

        const string Volume = @"\\?\Volume{67589fd6-ee90-4e7d-9ad7-a17168a66d75}\";
        const string Anchor = @"D:\mounted\base";
        const string Requested = @"D:\mounted\base\sub\a.txt";

        // Act
        var same = FileAccessPolicy.MatchesWithoutLinks(Anchor, Volume + "base", Requested, Requested, Volume + @"base\sub\a.txt");
        var elsewhere = FileAccessPolicy.MatchesWithoutLinks(Anchor, Volume + "base", Requested, Requested, Volume + @"other\a.txt");

        // Assert
        Assert.True(same);
        Assert.False(elsewhere);
    }

    /// <summary>
    ///     Validates that a combination asks its parts in order, the first denial wins, names are joined with <c>+</c>,
    ///     nested combinations are flattened, a single policy is returned as it is, and the lexical pre-check and the
    ///     need for a real path come from the parts.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_Combine_FirstDenialWinsAndNamesAreJoined()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        var root = Directory.CreateDirectory(directory.Combine("root")).FullName;
        var first = FileAccessPolicy.FromDelegate("first", _ => FileAccessDecision.Deny("first reason"));
        var second = FileAccessPolicy.FromDelegate("second", _ => FileAccessDecision.Deny("second reason"));
        var third = FileAccessPolicy.FromDelegate("third", _ => FileAccessDecision.Allow);
        var request = Request(root, Path.Join(root, "a.txt"), Path.Join(FileTestSupport.Canonical(root), "a.txt"));

        // Act
        var combined = FileAccessPolicy.Combine(FileAccessPolicy.Combine(third, first), second);
        var standard = FileAccessPolicy.Combine(FileAccessPolicy.UnderRoots(root), FileAccessPolicy.NoSymlinks);
        var decision = combined.Check(request);

        // Assert
        Assert.Equal("third+first+second", combined.Name);
        Assert.Equal("first reason", decision.Reason);
        Assert.Equal("roots+no-symlinks", standard.Name);
        Assert.True(standard.Check(request).IsAllowed);
        Assert.False(standard.PreCheck(Path.Join(directory.Path, "outside.txt"))!.IsAllowed);
        Assert.Same(third, FileAccessPolicy.Combine(third));
        Assert.False(FileAccessPolicy.Combine(FileAccessPolicy.AllowAll, FileAccessPolicy.AllowAll).RequiresRealPath);
        Assert.True(FileAccessPolicy.Combine(FileAccessPolicy.AllowAll, FileAccessPolicy.NoSymlinks).RequiresRealPath);
    }

    /// <summary>
    ///     Validates that a combination rejects a missing, empty or null-holding list.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_Combine_InvalidArguments_Throw()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => FileAccessPolicy.Combine(null!));
        Assert.Throws<ArgumentException>(() => FileAccessPolicy.Combine());
        Assert.Throws<ArgumentNullException>(() => FileAccessPolicy.Combine(FileAccessPolicy.AllowAll, null!));
    }

    /// <summary>
    ///     Validates that a policy made from a function uses its name and function, and rejects a missing name or
    ///     function.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_FromDelegate_UsesNameAndCheckAndRejectsInvalidArguments()
    {
        // Arrange
        var asked = new List<FileAccessRequest>();
        var policy = FileAccessPolicy.FromDelegate("custom", request =>
        {
            asked.Add(request);
            return FileAccessDecision.Deny("custom reason");
        });
        var request = Request(Path.GetTempPath(), Path.Join(Path.GetTempPath(), "a.txt"), "/x/a.txt");

        // Act
        var decision = policy.Check(request);

        // Assert
        Assert.Equal("custom", policy.Name);
        Assert.Equal("custom reason", decision.Reason);
        Assert.Same(request, Assert.Single(asked));
        Assert.True(policy.RequiresRealPath);
        Assert.Throws<ArgumentNullException>(() => FileAccessPolicy.FromDelegate(null!, _ => FileAccessDecision.Allow));
        Assert.Throws<ArgumentException>(() => FileAccessPolicy.FromDelegate(" ", _ => FileAccessDecision.Allow));
        Assert.Throws<ArgumentNullException>(() => FileAccessPolicy.FromDelegate("x", null!));
    }

    /// <summary>
    ///     Validates that a decision keeps its reason and hint, that the allow decision is one instance, and that a denial
    ///     needs a reason.
    /// </summary>
    [Fact]
    public void FileAccessDecision_Deny_KeepsReasonAndHintAndRejectsAnEmptyReason()
    {
        // Act
        var denied = FileAccessDecision.Deny("a reason", "a hint");
        var withoutHint = FileAccessDecision.Deny("a reason", " ");

        // Assert
        Assert.False(denied.IsAllowed);
        Assert.Equal("a reason", denied.Reason);
        Assert.Equal("a hint", denied.Hint);
        Assert.Null(withoutHint.Hint);
        Assert.True(FileAccessDecision.Allow.IsAllowed);
        Assert.Null(FileAccessDecision.Allow.Reason);
        Assert.Same(FileAccessDecision.Allow, FileAccessDecision.Allow);
        Assert.Throws<ArgumentNullException>(() => FileAccessDecision.Deny(null!));
        Assert.Throws<ArgumentException>(() => FileAccessDecision.Deny(string.Empty));
    }

    /// <summary>
    ///     Validates that a no-symlinks policy anchored at an outer origin judges a nested request from that origin: a
    ///     directory link between the outer origin and the nested folder is denied although the nested request names the
    ///     linked folder as its base, and the unanchored policy trusts it.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_AnchoredAt_NoSymlinks_JudgesFromTheOuterOrigin()
    {
        // Arrange: outer/lib is a link to a real folder; the nested request starts at outer/lib
        using var directory = new SandboxTempDirectory();
        var outer = Directory.CreateDirectory(directory.Combine("outer")).FullName;
        var real = Directory.CreateDirectory(directory.Combine("real")).FullName;
        var lib = Path.Join(outer, "lib");
        FileTestSupport.CreateDirectoryLinkOrSkip(lib, real);
        var request = Request(lib, Path.Join(lib, "a.txt"), Path.Join(FileTestSupport.Canonical(real), "a.txt"));
        var anchored = FileAccessPolicy.NoSymlinks.AnchoredAt(outer);

        // Act
        var nested = FileAccessPolicy.NoSymlinks.Check(request);
        var fromOuter = anchored.Check(request);

        // Assert: the anchored policy keeps the name and the needs of the inner one
        Assert.True(nested.IsAllowed);
        Assert.False(fromOuter.IsAllowed);
        Assert.Contains("symbolic link or junction", fromOuter.Reason, StringComparison.Ordinal);
        Assert.Equal("no-symlinks", anchored.Name);
        Assert.True(anchored.RequiresRealPath);
    }

    /// <summary>
    ///     Validates that anchoring the allow-all policy, or a policy that is already anchored, returns the same instance,
    ///     so the outermost origin wins, and that the pre-check of an anchored policy is the pre-check of the inner one.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_AnchoredAt_AllowAllAndAnchored_ReturnTheSameInstance()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        var outer = Directory.CreateDirectory(directory.Combine("outer")).FullName;
        var inner = Directory.CreateDirectory(directory.Combine("inner")).FullName;
        var anchored = FileAccessPolicy.UnderRoots(outer).AnchoredAt(outer);

        // Act
        var allowAll = FileAccessPolicy.AllowAll.AnchoredAt(outer);
        var again = anchored.AnchoredAt(inner);

        // Assert
        Assert.Same(FileAccessPolicy.AllowAll, allowAll);
        Assert.Same(anchored, again);
        Assert.Equal("roots", anchored.Name);
        Assert.Null(anchored.PreCheck(Path.Join(outer, "a.txt")));
        Assert.NotNull(anchored.PreCheck(Path.Join(inner, "a.txt")));
        Assert.Throws<ArgumentNullException>(() => FileAccessPolicy.NoSymlinks.AnchoredAt(null!));
    }

    /// <summary>
    ///     Validates that a no-symlinks policy anchored at an outer origin names the anchor of that origin as the folder
    ///     to capture before the open, whatever base directory the nested resolver passes, so the nested resolver
    ///     captures exactly the folder the anchored check compares against.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_AnchoredAt_AnchorsOf_NamesTheAnchorOfTheOuterOrigin()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        var outer = Directory.CreateDirectory(directory.Combine("outer")).FullName;
        var nested = Directory.CreateDirectory(directory.Combine("outer/site/models")).FullName;
        var requested = Path.Join(nested, "lib.scad");
        var anchored = FileAccessPolicy.Combine(FileAccessPolicy.UnderRoots(outer), FileAccessPolicy.NoSymlinks).AnchoredAt(outer);

        // Act
        var plain = FileAccessPolicy.NoSymlinks.AnchorsOf(requested, nested).ToList();
        var fromOuter = anchored.AnchorsOf(requested, nested).ToList();

        // Assert
        Assert.True(RealPath.PathsEqual(nested, Assert.Single(plain)));
        Assert.True(RealPath.PathsEqual(outer, Assert.Single(fromOuter)));
    }
}
