using System.Text;
using DemaConsulting.CanvasNet.Files;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Tests.Files;

/// <summary>
///     Unit tests that prove the check of <see cref="FileReferenceResolver"/> is free of races: the open is confined by
///     the policy and walks the path without following a link that was swapped in, the decision is made about the file
///     the open file refers to, not about whatever the name refers to later, and a referring document's
///     folder never becomes a trusted starting point. The file system is changed inside the seams around the open, so
///     every test is deterministic and asserts outcomes,
///     never time. The swaps use directory links (a junction on Windows, which needs no privilege) and moves and deletes
///     that Windows allows while a file is open with delete sharing, so the tests run on every system.
/// </summary>
public class FileReferenceResolverRaceTests
{
    /// <summary>Gets the cancellation token of the running test.</summary>
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    ///     Validates that when the opened inside file is moved away and its folder is replaced by a link to an outside
    ///     folder after the open, the file is still allowed and its original bytes are read: the handle, not the name,
    ///     decides.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_FileMovedAndFolderSwappedForOutsideLinkAfterOpen_IsAllowedWithOriginalBytes()
    {
        // Arrange: an inside file, an outside file of the same name, and a swap that runs between open and check
        if (OperatingSystem.IsWindows())
        {
            // FileScope opens a file without delete sharing, so on Windows an open file cannot be moved or deleted
            Assert.Skip("An open file cannot be moved on Windows: FileScope opens files without delete sharing.");
        }

        using var directory = new SandboxTempDirectory();
        directory.Write("root/sub/a.txt", "inside");
        directory.Write("outside/a.txt", "outside");
        Directory.CreateDirectory(directory.Combine("root/kept"));
        var root = directory.Combine("root");
        var hooks = new FileOpenHooks
        {
            AfterOpen = _ =>
            {
                File.Move(directory.Combine("root/sub/a.txt"), directory.Combine("root/kept/a.txt"));
                Directory.Delete(directory.Combine("root/sub"));
                FileTestSupport.CreateDirectoryLinkOrSkip(directory.Combine("root/sub"), directory.Combine("outside"));
            },
        };
        var resolver = new FileReferenceResolver(
            new FileReferenceOptions { BaseDirectory = root, FileAccess = FileAccessPolicy.UnderRoots(root) }, Ct, hooks);

        // Act
        var file = resolver.Resolve("sub/a.txt");

        // Assert: allowed with the bytes of the opened file, whose real path is the one it was opened through, inside the
        // root; by name it is now outside
        Assert.NotNull(file);
        Assert.Equal("inside", Encoding.UTF8.GetString(file.Content.Span));
        Assert.True(RealPath.PathsEqual(Path.Join(FileTestSupport.Canonical(root), "sub", "a.txt"), file.RealPath!), file.RealPath);
        Assert.Equal("outside", File.ReadAllText(directory.Combine("root/sub/a.txt")));
    }

    /// <summary>
    ///     Validates that a root renamed and replaced by a link to an outside folder after the pre-check and before the
    ///     open is denied under each restrictive policy: the real location of the trusted folder was captured before
    ///     (when the roots policy was created, and before the open for the no-symlinks policy) and is never resolved by
    ///     name again, so the outside file the open reached does not match it.
    /// </summary>
    /// <param name="noSymlinks">Whether to use the no-symlinks policy (otherwise the roots policy).</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FileReferenceResolver_Resolve_RootReplacedByOutsideLinkBeforeTheOpen_IsAccessDenied(bool noSymlinks)
    {
        // Arrange: the root exists when the policy and the resolver are created; just before the open it is renamed
        // away and an outside folder takes its name through a link
        using var directory = new SandboxTempDirectory();
        directory.Write("root/a.txt", "inside");
        directory.Write("outside/a.txt", "outside");
        var root = Path.GetFullPath(directory.Combine("root"));
        var policy = noSymlinks ? FileAccessPolicy.NoSymlinks : FileAccessPolicy.UnderRoots(root);
        var hooks = new FileOpenHooks
        {
            BeforeOpen = _ =>
            {
                Directory.Move(root, directory.Combine("root-old"));
                FileTestSupport.CreateDirectoryLinkOrSkip(root, directory.Combine("outside"));
            },
        };
        var resolver = new FileReferenceResolver(new FileReferenceOptions { BaseDirectory = root, FileAccess = policy }, Ct, hooks);

        // Act
        var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve("a.txt"));

        // Assert: the open reached the outside file, and the check refused it
        Assert.Equal(FileReferenceFailureKind.AccessDenied, ex.Kind);
        Assert.Equal(noSymlinks ? "no-symlinks" : "roots", ex.PolicyName);
        Assert.True(RealPath.PathsEqual(Path.Join(FileTestSupport.Canonical(directory.Combine("outside")), "a.txt"), ex.RealPath!));
    }

    /// <summary>
    ///     Validates that the no-symlinks policy fails closed when the real location of the folder a reference starts
    ///     from could not be captured before the open.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_AnchorLocationNotCaptured_IsAccessDeniedUnderNoSymlinks()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("root/a.txt", "inside");
        var resolver = new FileReferenceResolver(
            new FileReferenceOptions { BaseDirectory = directory.Combine("root"), FileAccess = FileAccessPolicy.NoSymlinks },
            Ct,
            new FileOpenHooks { DirectoryLocationOf = _ => null });

        // Act
        var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve("a.txt"));

        // Assert
        Assert.Equal(FileReferenceFailureKind.AccessDenied, ex.Kind);
        Assert.Equal("the real path of the folder the reference starts from cannot be determined", ex.Reason);
    }

    /// <summary>
    ///     Validates under the roots policy that a link to an outside folder is refused by the open itself, before any
    ///     byte is read: the scope walks the path from the root without following a link that leaves it, so the file
    ///     behind the link is never opened and the hook that would have swapped the tree after the open never runs.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_OutsideLinkUnderUnderRoots_IsRefusedByTheOpenItself()
    {
        // Arrange: the tree exists before the policy is created, so the policy captures the root's real location
        using var directory = new SandboxTempDirectory();
        var root = directory.Combine("root");
        var afterOpen = 0;
        var hooks = SwapLinkForBenignFolder(directory, () => afterOpen++);
        var resolver = new FileReferenceResolver(
            new FileReferenceOptions { BaseDirectory = root, FileAccess = FileAccessPolicy.UnderRoots(root) },
            Ct,
            hooks);

        // Act
        var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve("sub/a.txt"));

        // Assert: refused on the opened path, before the open completed
        Assert.Equal(FileReferenceFailureKind.AccessDenied, ex.Kind);
        Assert.Equal("its real path is outside the allowed roots", ex.Reason);
        Assert.Equal("roots", ex.PolicyName);
        Assert.Equal(0, afterOpen);
    }

    /// <summary>
    ///     Validates the same link under the no-symlinks policy: the open refuses every link below the folder the
    ///     reference starts from, with the link reason, before the file is opened.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_OutsideLinkUnderNoSymlinks_IsRefusedByTheOpenItself()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        var afterOpen = 0;
        var resolver = new FileReferenceResolver(
            new FileReferenceOptions { BaseDirectory = directory.Combine("root"), FileAccess = FileAccessPolicy.NoSymlinks },
            Ct,
            SwapLinkForBenignFolder(directory, () => afterOpen++));

        // Act
        var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve("sub/a.txt"));

        // Assert
        Assert.Equal(FileReferenceFailureKind.AccessDenied, ex.Kind);
        Assert.Equal("no-symlinks", ex.PolicyName);
        Assert.Contains("symbolic link or junction", ex.Reason, StringComparison.Ordinal);
        Assert.Equal(0, afterOpen);
    }

    /// <summary>
    ///     Validates under a policy made from a function (which cannot confine the open, so the file is opened by a
    ///     scope that follows links) that when a link to an outside folder is replaced by a real inside folder after the
    ///     open, the file is still denied: the decision is about the opened file, whose real path is outside.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_OutsideLinkReplacedByInsideFolderAfterOpen_IsDeniedByAFunctionPolicy()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        var outside = Path.Join(Path.GetFullPath(directory.Path), "outside");
        var policy = FileAccessPolicy.FromDelegate(
            "not-outside",
            request => request.RealPath.Contains(outside, StringComparison.OrdinalIgnoreCase)
                ? FileAccessDecision.Deny("outside")
                : FileAccessDecision.Allow);
        var resolver = new FileReferenceResolver(
            new FileReferenceOptions { BaseDirectory = directory.Combine("root"), FileAccess = policy },
            Ct,
            SwapLinkForBenignFolder(directory));

        // Act
        var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve("sub/a.txt"));

        // Assert: denied on the real path of the opened file, which is the outside file, though the name now reaches a
        // benign one
        Assert.Equal(FileReferenceFailureKind.AccessDenied, ex.Kind);
        Assert.Equal("not-outside", ex.PolicyName);
        Assert.True(RealPath.PathsEqual(Path.Join(FileTestSupport.Canonical(directory.Combine("outside")), "a.txt"), ex.RealPath!));
        Assert.Equal("benign", File.ReadAllText(directory.Combine("root/sub/a.txt")));
    }

    /// <summary>
    ///     Validates that a folder replaced by a link to an outside folder after the lexical pre-check and just before
    ///     the open (the swap a name-based check would miss) is refused under each restrictive policy, because the scope
    ///     meets the link while it walks the path from the root.
    /// </summary>
    /// <param name="noSymlinks">Whether to use the no-symlinks policy (otherwise the roots policy).</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FileReferenceResolver_Resolve_FolderSwappedForOutsideLinkBeforeTheOpen_IsRefused(bool noSymlinks)
    {
        // Arrange: root/sub is a real folder when the pre-check runs; just before the open it is replaced by a link
        using var directory = new SandboxTempDirectory();
        directory.Write("root/sub/a.txt", "inside");
        directory.Write("outside/a.txt", "outside");
        var root = Path.GetFullPath(directory.Combine("root"));
        var policy = noSymlinks ? FileAccessPolicy.NoSymlinks : FileAccessPolicy.UnderRoots(root);
        var hooks = new FileOpenHooks
        {
            BeforeOpen = _ =>
            {
                Directory.Move(directory.Combine("root/sub"), directory.Combine("root/sub-old"));
                FileTestSupport.CreateDirectoryLinkOrSkip(directory.Combine("root/sub"), directory.Combine("outside"));
            },
        };
        var resolver = new FileReferenceResolver(new FileReferenceOptions { BaseDirectory = root, FileAccess = policy }, Ct, hooks);

        // Act
        var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve("sub/a.txt"));

        // Assert: the outside file was never opened (its real path is only resolved for the diagnostics), and the message
        // names no host directory
        Assert.Equal(FileReferenceFailureKind.AccessDenied, ex.Kind);
        Assert.Equal(noSymlinks ? "no-symlinks" : "roots", ex.PolicyName);
        Assert.True(RealPath.PathsEqual(Path.Join(FileTestSupport.Canonical(directory.Combine("outside")), "a.txt"), ex.RealPath!));
        Assert.DoesNotContain(directory.Path, ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Validates under the roots policy that a hard link inside the root to a file outside every root is refused
    ///     (the open reads it as the file it names), while the same hard link is read under the default policy.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_HardLinkInsideTheRootToAnOutsideFile_IsRefusedUnderRoots()
    {
        // Arrange
        using var scratch = ScratchDirectory.Create("canvasnet-");
        scratch.RequireLink(LinkKind.HardLink);
        scratch.WriteText("outside/secret.txt", "secret");
        scratch.CreateFolder("root");
        Assert.True(scratch.TryCreateLink(LinkKind.HardLink, "root/hard.txt", "outside/secret.txt", out _, out var reason), reason);
        var root = scratch.PathOf("root");
        var confined = new FileReferenceResolver(
            new FileReferenceOptions { BaseDirectory = root, FileAccess = FileAccessPolicy.UnderRoots(root) }, Ct);
        var open = new FileReferenceResolver(new FileReferenceOptions { BaseDirectory = root }, Ct);

        // Act
        var ex = Assert.Throws<FileReferenceException>(() => confined.Resolve("hard.txt"));
        var read = open.Resolve("hard.txt");

        // Assert
        Assert.Equal(FileReferenceFailureKind.AccessDenied, ex.Kind);
        Assert.Contains("hard link", ex.Reason, StringComparison.Ordinal);
        Assert.Equal("secret", Encoding.UTF8.GetString(read!.Content.Span));
    }

    /// <summary>
    ///     Validates that a hard-linked file first read as the top-level file is refused when a reference reaches it
    ///     again under a confining policy (the cached transition is checked by a confined open, which sees the hard
    ///     link), while the top-level read itself still works.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_HardLinkedTopLevelFileReferencedAgain_IsRefusedUnderRoots()
    {
        // Arrange
        using var scratch = ScratchDirectory.Create("canvasnet-");
        scratch.RequireLink(LinkKind.HardLink);
        scratch.WriteText("root/real.txt", "real");
        Assert.True(scratch.TryCreateLink(LinkKind.HardLink, "root/hard.txt", "root/real.txt", out _, out var reason), reason);
        var root = scratch.PathOf("root");
        var resolver = new FileReferenceResolver(
            new FileReferenceOptions { BaseDirectory = root, FileAccess = FileAccessPolicy.UnderRoots(root) }, Ct);

        // Act
        var top = resolver.ResolveTopLevel("hard.txt");
        var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve("hard.txt"));

        // Assert
        Assert.Equal("real", Encoding.UTF8.GetString(top!.Content.Span));
        Assert.Equal(FileReferenceFailureKind.AccessDenied, ex.Kind);
        Assert.Contains("hard link", ex.Reason, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates on a plain tree without links that the decision uses the real path reported for the handle: an
    ///     injected outside real path is denied by both restrictive policies.
    /// </summary>
    /// <param name="noSymlinks">Whether to use the no-symlinks policy (otherwise the roots policy).</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FileReferenceResolver_Resolve_InjectedOutsideRealPath_IsAccessDenied(bool noSymlinks)
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("root/a.txt", "inside");
        var root = directory.Combine("root");
        var outside = Path.GetFullPath(directory.Combine("outside/a.txt"));
        var policy = noSymlinks ? FileAccessPolicy.NoSymlinks : FileAccessPolicy.UnderRoots(root);
        var resolver = new FileReferenceResolver(
            new FileReferenceOptions { BaseDirectory = root, FileAccess = policy },
            Ct,
            new FileOpenHooks { RealPathOf = _ => outside });

        // Act
        var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve("a.txt"));

        // Assert
        Assert.Equal(FileReferenceFailureKind.AccessDenied, ex.Kind);
        Assert.Equal(outside, ex.RealPath);
    }

    /// <summary>
    ///     Validates that the real path reported for the handle is the one the policy sees and the one the result carries.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_InjectedRealPath_IsTheOneInTheRequestAndTheResult()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("a.txt", "a");
        var reported = Path.GetFullPath(directory.Combine("elsewhere/a.txt"));
        var policy = RecordingPolicy.AllowingAll();
        var resolver = new FileReferenceResolver(
            new FileReferenceOptions { BaseDirectory = directory.Path, FileAccess = policy },
            Ct,
            new FileOpenHooks { RealPathOf = _ => reported });

        // Act
        var file = resolver.Resolve("a.txt");

        // Assert
        Assert.Equal(reported, Assert.Single(policy.Requests).RealPath);
        Assert.Equal(reported, file!.RealPath);
    }

    /// <summary>
    ///     Validates under the no-symlinks policy that a referring document's folder swapped for a link to an outside
    ///     folder after the document was read does not become a trusted starting point: the nested reference is denied,
    ///     because the check is anchored at the host-chosen base directory the chain started from.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_ReferrerFolderSwappedForLinkAfterItWasRead_IsAccessDeniedUnderNoSymlinks()
    {
        // Arrange: the document is read from base/sub; just before the referenced open, base/sub becomes a link outside
        using var directory = new SandboxTempDirectory();
        directory.Write("base/sub/doc.txt", "doc");
        directory.Write("outside/secret.txt", "secret");
        var hooks = new FileOpenHooks
        {
            BeforeOpen = key =>
            {
                if (key.EndsWith("secret.txt", StringComparison.Ordinal))
                {
                    File.Delete(directory.Combine("base/sub/doc.txt"));
                    Directory.Delete(directory.Combine("base/sub"));
                    FileTestSupport.CreateDirectoryLinkOrSkip(directory.Combine("base/sub"), directory.Combine("outside"));
                }
            },
        };
        var resolver = new FileReferenceResolver(
            new FileReferenceOptions { BaseDirectory = directory.Combine("base"), FileAccess = FileAccessPolicy.NoSymlinks },
            Ct,
            hooks);
        var doc = resolver.Resolve("sub/doc.txt");

        // Act
        FileReference? secret = null;
        var ex = Assert.Throws<FileReferenceException>(() => secret = resolver.Resolve("secret.txt", doc));

        // Assert: denied by the policy, and nothing was returned
        Assert.NotNull(doc);
        Assert.Equal(FileReferenceFailureKind.AccessDenied, ex.Kind);
        Assert.Equal("no-symlinks", ex.PolicyName);
        Assert.Null(secret);
    }

    /// <summary>
    ///     Validates in a folder that compares letter case that a link named like a file in another letter case
    ///     (<c>Target.txt</c> to <c>target.txt</c>), created after the on-disk spelling was captured and before the open,
    ///     is denied under the no-symlinks policy: the written name named no entry when the spelling was captured, so it
    ///     was kept as written, and the file the open reached through the link does not match it. Skips where the
    ///     temporary folder ignores letter case.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_CaseVariantLinkCreatedBeforeTheOpen_IsDeniedUnderNoSymlinks()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        FileTestSupport.RequireCaseSensitive(directory.Path);
        directory.Write("root/target.txt", "target");
        var root = Path.GetFullPath(directory.Combine("root"));
        var hooks = new FileOpenHooks
        {
            BeforeOpen = _ => File.CreateSymbolicLink(Path.Join(root, "Target.txt"), "target.txt"),
        };
        var resolver = new FileReferenceResolver(
            new FileReferenceOptions { BaseDirectory = root, FileAccess = FileAccessPolicy.NoSymlinks }, Ct, hooks);

        // Act
        var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve("Target.txt"));

        // Assert
        Assert.Equal(FileReferenceFailureKind.AccessDenied, ex.Kind);
        Assert.Equal("no-symlinks", ex.PolicyName);
    }

    /// <summary>
    ///     Builds the outside-to-inside swap: <c>root/sub</c> is a link to <c>outside</c> (which holds <c>a.txt</c>), and
    ///     after the open the link is removed and replaced by a real folder with a benign <c>a.txt</c>.
    /// </summary>
    /// <param name="directory">The temporary directory.</param>
    /// <param name="onSwap">An action run when the swap is performed (after the open), or <see langword="null"/>.</param>
    /// <returns>The seams that perform the swap.</returns>
    private static FileOpenHooks SwapLinkForBenignFolder(SandboxTempDirectory directory, Action? onSwap = null)
    {
        directory.Write("outside/a.txt", "outside");
        Directory.CreateDirectory(directory.Combine("root"));
        FileTestSupport.CreateDirectoryLinkOrSkip(directory.Combine("root/sub"), directory.Combine("outside"));
        return new FileOpenHooks
        {
            AfterOpen = _ =>
            {
                onSwap?.Invoke();
                FileTestSupport.RemoveDirectoryLink(directory.Combine("root/sub"));
                directory.Write("root/sub/a.txt", "benign");
            },
        };
    }
}
