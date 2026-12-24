using System.Text;
using DemaConsulting.CanvasNet.Files;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Tests.Files;

/// <summary>
///     Unit tests for <see cref="FileAccessPolicy.ToResolver(string)"/> and <see cref="PolicyResourceResolver"/>: each
///     built-in policy becomes the scope it maps to, a custom policy is asked after the open with the real path, a
///     failing policy denies, and the allowed and denied sets agree with the file mode of
///     <see cref="FileReferenceResolver"/> over one temporary tree.
/// </summary>
public class FileAccessPolicyResolverTests
{
    /// <summary>Gets the cancellation token of the running test.</summary>
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    ///     Builds a tree: <c>base/docs/a.txt</c>, <c>base/docs/real/r.txt</c>, <c>base/other/o.txt</c> and
    ///     <c>outside/x.txt</c> beside the base directory.
    /// </summary>
    /// <param name="directory">The temporary directory.</param>
    private static void BuildTree(SandboxTempDirectory directory)
    {
        directory.Write("base/docs/a.txt", "a");
        directory.Write("base/docs/real/r.txt", "r");
        directory.Write("base/other/o.txt", "o");
        directory.Write("outside/x.txt", "x");
    }

    /// <summary>
    ///     Reads a reference through a resolver built from a policy.
    /// </summary>
    /// <param name="resources">The resolver.</param>
    /// <param name="reference">The reference.</param>
    /// <returns>The text, or the failure kind when the reference was refused, or <see langword="null"/> for a miss.</returns>
    private static string? ReadThroughResolver(IResourceResolver resources, string reference)
    {
        var resolver = new FileReferenceResolver(new FileReferenceOptions { Resources = resources }, Ct);
        try
        {
            var file = resolver.Resolve(reference);
            return file is null ? null : Encoding.UTF8.GetString(file.Content.Span);
        }
        catch (FileReferenceException ex)
        {
            return ex.Kind.ToString();
        }
    }

    /// <summary>
    ///     Reads a reference through the file mode of the resolver under a policy.
    /// </summary>
    /// <param name="policy">The policy.</param>
    /// <param name="baseDirectory">The base directory.</param>
    /// <param name="reference">The reference.</param>
    /// <returns>The text, or the failure kind when the reference was refused, or <see langword="null"/> for a miss.</returns>
    private static string? ReadThroughFileMode(FileAccessPolicy policy, string baseDirectory, string reference)
    {
        var resolver = new FileReferenceResolver(new FileReferenceOptions { BaseDirectory = baseDirectory, FileAccess = policy }, Ct);
        try
        {
            var file = resolver.Resolve(reference);
            return file is null ? null : Encoding.UTF8.GetString(file.Content.Span);
        }
        catch (FileReferenceException ex)
        {
            return ex.Kind.ToString();
        }
    }

    /// <summary>
    ///     Validates that the default policy becomes a trusted scope: a file inside the base directory and one reached by
    ///     <c>..</c> are both read, and a miss is a miss.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_ToResolver_AllowAll_ReadsInsideAndOutsideTheBase()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        BuildTree(directory);
        using var resolver = FileAccessPolicy.AllowAll.ToResolver(directory.Combine("base"));

        // Act / Assert
        Assert.Equal("a", ReadThroughResolver(resolver, "docs/a.txt"));
        Assert.Equal("x", ReadThroughResolver(resolver, "../outside/x.txt"));
        Assert.Null(ReadThroughResolver(resolver, "docs/none.txt"));
    }

    /// <summary>
    ///     Validates that a roots policy becomes a contained scope: files under a root are read, everything else
    ///     (another folder, <c>..</c>, a rooted path) is refused, and the refusal reports a fault.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_ToResolver_UnderRoots_ConfinesToTheRoots()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        BuildTree(directory);
        using var resolver = FileAccessPolicy.UnderRoots(directory.Combine("base/docs")).ToResolver(directory.Combine("base"));

        // Act / Assert
        Assert.Equal("a", ReadThroughResolver(resolver, "docs/a.txt"));
        Assert.Equal("r", ReadThroughResolver(resolver, "docs/real/r.txt"));
        Assert.Equal(nameof(FileReferenceFailureKind.AccessDenied), ReadThroughResolver(resolver, "other/o.txt"));
        Assert.Equal(nameof(FileReferenceFailureKind.AccessDenied), ReadThroughResolver(resolver, "../outside/x.txt"));
        Assert.Equal(nameof(FileReferenceFailureKind.AccessDenied), ReadThroughResolver(resolver, directory.Combine("outside/x.txt")));
    }

    /// <summary>
    ///     Validates that the no-symlinks policy becomes a scope that blocks every link below the base directory and
    ///     still reads a plain file.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_ToResolver_NoSymlinks_RefusesALinkBelowTheBase()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        BuildTree(directory);
        FileTestSupport.CreateDirectoryLinkOrSkip(directory.Combine("base/alias"), directory.Combine("base/docs"));
        using var resolver = FileAccessPolicy.NoSymlinks.ToResolver(directory.Combine("base"));

        // Act / Assert
        Assert.Equal("a", ReadThroughResolver(resolver, "docs/a.txt"));
        Assert.Equal(nameof(FileReferenceFailureKind.AccessDenied), ReadThroughResolver(resolver, "alias/a.txt"));
    }

    /// <summary>
    ///     Validates that a combined policy keeps the roots and blocks links when any part does.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_ToResolver_Combine_RootsAndNoLinks()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        BuildTree(directory);
        FileTestSupport.CreateDirectoryLinkOrSkip(directory.Combine("base/docs/alias"), directory.Combine("base/docs/real"));
        var policy = FileAccessPolicy.Combine(FileAccessPolicy.UnderRoots(directory.Combine("base/docs")), FileAccessPolicy.NoSymlinks);
        using var resolver = policy.ToResolver(directory.Combine("base"));

        // Act / Assert
        Assert.Equal("a", ReadThroughResolver(resolver, "docs/a.txt"));
        Assert.Equal(nameof(FileReferenceFailureKind.AccessDenied), ReadThroughResolver(resolver, "docs/alias/r.txt"));
        Assert.Equal(nameof(FileReferenceFailureKind.AccessDenied), ReadThroughResolver(resolver, "other/o.txt"));
    }

    /// <summary>
    ///     Validates that two roots policies in one combination are both honored (the second is asked after the open).
    /// </summary>
    [Fact]
    public void FileAccessPolicy_ToResolver_CombineOfTwoRootSets_IsTheIntersection()
    {
        // Arrange: docs and other are roots of the first policy, docs/real of the second
        using var directory = new SandboxTempDirectory();
        BuildTree(directory);
        var policy = FileAccessPolicy.Combine(
            FileAccessPolicy.UnderRoots(directory.Combine("base/docs"), directory.Combine("base/other")),
            FileAccessPolicy.UnderRoots(directory.Combine("base/docs")));
        using var resolver = policy.ToResolver(directory.Combine("base"));

        // Act / Assert
        Assert.Equal("a", ReadThroughResolver(resolver, "docs/a.txt"));
        Assert.Equal(nameof(FileReferenceFailureKind.AccessDenied), ReadThroughResolver(resolver, "other/o.txt"));
    }

    /// <summary>
    ///     Validates that a custom policy is asked after the open, with the logical referrer, the reference as written
    ///     and the real path of the open file, and that its denial is an access denial.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_ToResolver_CustomPolicy_IsAskedAfterTheOpenWithTheRealPath()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        BuildTree(directory);
        var requests = new List<FileAccessRequest>();
        var policy = FileAccessPolicy.FromDelegate(
            "no-other",
            request =>
            {
                requests.Add(request);
                return request.RequestedPath.Contains("other", StringComparison.Ordinal)
                    ? FileAccessDecision.Deny("other is closed")
                    : FileAccessDecision.Allow;
            });
        using var resolver = policy.ToResolver(directory.Combine("base"));

        // Act
        var allowed = ReadThroughResolver(resolver, "docs/a.txt");
        var denied = ReadThroughResolver(resolver, "other/o.txt");

        // Assert
        Assert.Equal("a", allowed);
        Assert.Equal(nameof(FileReferenceFailureKind.AccessDenied), denied);
        Assert.Equal(2, requests.Count);
        Assert.Equal("docs/a.txt", requests[0].Reference);
        Assert.True(RealPath.PathsEqual(Path.Join(FileTestSupport.Canonical(directory.Combine("base/docs")), "a.txt"), requests[0].RealPath));
    }

    /// <summary>
    ///     Validates that a policy that throws, or answers nothing, denies the file.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_ToResolver_FailingPolicy_Denies()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        BuildTree(directory);
        using var throwing = FileAccessPolicy.FromDelegate("throws", _ => throw new InvalidOperationException("boom")).ToResolver(directory.Combine("base"));
        using var silent = FileAccessPolicy.FromDelegate("silent", _ => null!).ToResolver(directory.Combine("base"));

        // Act / Assert
        Assert.Equal(nameof(FileReferenceFailureKind.AccessDenied), ReadThroughResolver(throwing, "docs/a.txt"));
        Assert.Equal(nameof(FileReferenceFailureKind.AccessDenied), ReadThroughResolver(silent, "docs/a.txt"));
    }

    /// <summary>
    ///     Validates that a roots policy whose every root is missing allows nothing.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_ToResolver_RootsThatDoNotExist_AllowNothing()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        BuildTree(directory);
        using var resolver = FileAccessPolicy.UnderRoots(directory.Combine("base/missing")).ToResolver(directory.Combine("base"));

        // Act / Assert
        Assert.Equal(nameof(FileReferenceFailureKind.AccessDenied), ReadThroughResolver(resolver, "docs/a.txt"));
    }

    /// <summary>
    ///     Validates that the allowed and the denied references of the built-in policies agree with the file mode of the
    ///     resolver over one tree.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_ToResolver_BuiltIns_AgreeWithTheFileMode()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        BuildTree(directory);
        var baseDirectory = directory.Combine("base");
        FileAccessPolicy[] policies =
        [
            FileAccessPolicy.AllowAll,
            FileAccessPolicy.UnderRoots(directory.Combine("base/docs")),
            FileAccessPolicy.NoSymlinks,
            FileAccessPolicy.Combine(FileAccessPolicy.UnderRoots(directory.Combine("base/docs")), FileAccessPolicy.NoSymlinks),
        ];
        string[] references = ["docs/a.txt", "docs/real/r.txt", "other/o.txt", "docs/none.txt"];
        string[] outside = ["../outside/x.txt"];

        foreach (var policy in policies)
        {
            using var resolver = policy.ToResolver(baseDirectory);
            foreach (var reference in references)
            {
                // Act
                var legacy = ReadThroughFileMode(policy, baseDirectory, reference);
                var adapted = ReadThroughResolver(resolver, reference);

                // Assert
                Assert.True(legacy == adapted, $"{policy.Name} {reference}: file mode '{legacy}', resolver '{adapted}'");
            }

            // A reference above the base directory agrees too, except for the documented approximation: the resolver
            // anchors no-symlinks at the base directory, so it refuses where the file mode trusts the folders above
            foreach (var reference in outside)
            {
                var legacy = ReadThroughFileMode(policy, baseDirectory, reference);
                var adapted = ReadThroughResolver(resolver, reference);
                var narrowed = policy.Name == "no-symlinks" && legacy == "x" && adapted == nameof(FileReferenceFailureKind.AccessDenied);
                Assert.True(legacy == adapted || narrowed, $"{policy.Name} {reference}: file mode '{legacy}', resolver '{adapted}'");
            }
        }
    }

    /// <summary>
    ///     Validates the argument check and that the resolver can be disposed twice.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_ToResolver_NullBaseDirectory_ThrowsAndDisposeIsIdempotent()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        using var resolver = FileAccessPolicy.AllowAll.ToResolver(directory.Path);

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => FileAccessPolicy.AllowAll.ToResolver(null!));
        resolver.Dispose();
        resolver.Dispose();
    }

    /// <summary>
    ///     Validates that only roots the host named consent to reduced guarantees: no-symlinks (a folder that is only where
    ///     a reference starts) maps to a scope that fails closed on a network or unknown file system, an allowed root maps
    ///     to one that accepts them, and a combination takes the consent of its roots policy.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_ToResolver_ReducedGuarantees_AreAcceptedOnlyForNamedRoots()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        BuildTree(directory);
        var baseDirectory = Path.GetFullPath(directory.Combine("base"));
        var roots = FileAccessPolicy.UnderRoots(directory.Combine("base/docs"));

        // Act
        var noSymlinks = FileAccessPolicy.NoSymlinks.MapToScope(baseDirectory);
        var named = roots.MapToScope(baseDirectory);
        var combined = FileAccessPolicy.Combine(FileAccessPolicy.NoSymlinks, roots).MapToScope(baseDirectory);
        var allowAll = FileAccessPolicy.AllowAll.MapToScope(baseDirectory);

        // Assert
        Assert.NotNull(noSymlinks.Options);
        Assert.False(noSymlinks.Options.AcceptReducedGuarantees);
        Assert.Equal(LinkMode.Block, noSymlinks.Options.LinkMode);
        Assert.NotNull(named.Options);
        Assert.True(named.Options.AcceptReducedGuarantees);
        Assert.NotNull(combined.Options);
        Assert.True(combined.Options.AcceptReducedGuarantees);
        Assert.Equal(LinkMode.Block, combined.Options.LinkMode);
        Assert.Null(allowAll.Options);
        Assert.False(allowAll.DenyAll);
    }

    /// <summary>
    ///     Validates, on a base directory that is on a network share (the administrative share of this machine, where the
    ///     host has it), that <c>NoSymlinks.ToResolver</c> refuses what <c>NoSymlinks</c> refuses in the file mode, while a
    ///     root the host named is read in both.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_ToResolver_NoSymlinks_RefusesANetworkBaseAsTheFileModeDoes()
    {
        // Arrange: the same temporary tree through its administrative share
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows has a network path to a local folder.");
        using var directory = new SandboxTempDirectory();
        BuildTree(directory);
        var local = Path.GetFullPath(directory.Combine("base"));
        var share = $@"\\localhost\{local[0]}${local[2..]}";
        Assert.SkipUnless(File.Exists(Path.Combine(share, "docs", "a.txt")), "The administrative share is not available.");

        // Act
        var legacy = ReadThroughFileMode(FileAccessPolicy.NoSymlinks, share, "docs/a.txt");
        using var resolver = FileAccessPolicy.NoSymlinks.ToResolver(share);
        var adapted = ReadThroughResolver(resolver, "docs/a.txt");
        var named = FileAccessPolicy.UnderRoots(Path.Combine(share, "docs"));
        var namedLegacy = ReadThroughFileMode(named, share, "docs/a.txt");
        using var namedResolver = named.ToResolver(share);
        var namedAdapted = ReadThroughResolver(namedResolver, "docs/a.txt");

        // Assert: refused (not read) in both, and the named root is read in both
        Assert.NotEqual("a", legacy);
        Assert.Equal(legacy, adapted);
        Assert.Equal("a", namedLegacy);
        Assert.Equal(namedLegacy, namedAdapted);
    }
}
