using System.Text;
using DemaConsulting.CanvasNet.Files;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Tests.Files;

/// <summary>
///     Unit tests of the network shares that a roots policy accepts: an allowed root on a network share or a file system
///     FileScope does not know to be local counts as the host's consent to read with reduced guarantees, a root that is
///     local keeps every guarantee, and the no-symlinks policy alone still fails closed on a share. CI has no network
///     share, so the scope factory of <see cref="FileOpenHooks"/> makes FileScope refuse the strict scope exactly as it
///     does for a share (the fault <c>NetworkRefused</c>) and the reported guarantees are set by a seam; everything
///     else is the real scope, so the tests are deterministic and need no privilege.
/// </summary>
public class FileReferenceResolverNetworkTests
{
    /// <summary>Gets the cancellation token of the running test.</summary>
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    ///     Validates that an allowed root FileScope refuses as a network share is read with the guarantees accepted: the
    ///     strict scope is tried first and refused, the scope is created again with the guarantees accepted, the file is
    ///     read inside the root, and the file reports the reduced guarantees.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_NetworkRootUnderRoots_IsReadWithReducedGuarantees()
    {
        // Arrange: a root that the strict scope refuses as a share
        using var directory = new SandboxTempDirectory();
        directory.Write("share/docs/logo.txt", "logo");
        var root = Path.GetFullPath(directory.Combine("share/docs"));
        var attempts = new List<bool>();
        var hooks = new FileOpenHooks { CreateScope = (plan, accept) => NetworkShare(plan, accept, attempts), ReducedGuaranteesOf = _ => true };
        var resolver = new FileReferenceResolver(
            new FileReferenceOptions { BaseDirectory = root, FileAccess = FileAccessPolicy.UnderRoots(root) }, Ct, hooks);

        // Act
        var file = resolver.Resolve("logo.txt");

        // Assert
        Assert.NotNull(file);
        Assert.Equal("logo", Encoding.UTF8.GetString(file.Content.Span));
        Assert.True(file.ReducedGuarantees);
        Assert.Equal([false, true], attempts);
    }

    /// <summary>
    ///     Validates that the containment of the allowed roots still applies on a share that is accepted: a file outside
    ///     the roots is denied before anything is opened.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_NetworkRootUnderRoots_StillDeniesAFileOutsideTheRoots()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("share/docs/logo.txt", "logo");
        directory.Write("share/other/secret.txt", "secret");
        var root = Path.GetFullPath(directory.Combine("share/docs"));
        var attempts = new List<bool>();
        var hooks = new FileOpenHooks { CreateScope = (plan, accept) => NetworkShare(plan, accept, attempts), ReducedGuaranteesOf = _ => true };
        var resolver = new FileReferenceResolver(
            new FileReferenceOptions { BaseDirectory = root, FileAccess = FileAccessPolicy.UnderRoots(root) }, Ct, hooks);

        // Act
        var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve("../other/secret.txt"));

        // Assert
        Assert.Equal(FileReferenceFailureKind.AccessDenied, ex.Kind);
        Assert.Equal("roots", ex.PolicyName);
        Assert.Empty(attempts);
    }

    /// <summary>
    ///     Validates that the roots combined with the no-symlinks policy are accepted on a share too: the roots are the
    ///     host's choice, and the links below the folder a reference starts from are still refused.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_NetworkRootUnderRootsAndNoSymlinks_IsReadWithReducedGuarantees()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("share/docs/logo.txt", "logo");
        var root = Path.GetFullPath(directory.Combine("share/docs"));
        var attempts = new List<bool>();
        var hooks = new FileOpenHooks { CreateScope = (plan, accept) => NetworkShare(plan, accept, attempts), ReducedGuaranteesOf = _ => true };
        var policy = FileAccessPolicy.Combine(FileAccessPolicy.UnderRoots(root), FileAccessPolicy.NoSymlinks);
        var resolver = new FileReferenceResolver(new FileReferenceOptions { BaseDirectory = root, FileAccess = policy }, Ct, hooks);

        // Act
        var file = resolver.Resolve("logo.txt");

        // Assert
        Assert.NotNull(file);
        Assert.True(file.ReducedGuarantees);
        Assert.Equal([false, true], attempts);
    }

    /// <summary>
    ///     Validates that a root on a local file system keeps every guarantee: the strict scope is the only one created
    ///     and the file does not report reduced guarantees.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_LocalRootUnderRoots_StaysStrict()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("docs/logo.txt", "logo");
        var root = Path.GetFullPath(directory.Combine("docs"));
        var attempts = new List<bool>();
        var hooks = new FileOpenHooks
        {
            CreateScope = (plan, accept) =>
            {
                attempts.Add(accept);
                return Create(plan, accept);
            },
        };
        var resolver = new FileReferenceResolver(
            new FileReferenceOptions { BaseDirectory = root, FileAccess = FileAccessPolicy.UnderRoots(root) }, Ct, hooks);

        // Act
        var file = resolver.Resolve("logo.txt");

        // Assert
        Assert.NotNull(file);
        Assert.False(file.ReducedGuarantees);
        Assert.Equal([false], attempts);
    }

    /// <summary>
    ///     Validates that the no-symlinks policy alone stays fail-closed on a share: its folder is only where a reference
    ///     starts, not a root the host named, so the strict scope is never replaced by a lenient one, the file is denied,
    ///     and the hint names the two ways out.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_NetworkFolderUnderNoSymlinks_IsDeniedWithAHint()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("share/docs/logo.txt", "logo");
        var folder = Path.GetFullPath(directory.Combine("share/docs"));
        var attempts = new List<bool>();
        var hooks = new FileOpenHooks { CreateScope = (plan, accept) => NetworkShare(plan, accept, attempts), ReducedGuaranteesOf = _ => true };
        var resolver = new FileReferenceResolver(
            new FileReferenceOptions { BaseDirectory = folder, FileAccess = FileAccessPolicy.NoSymlinks }, Ct, hooks);

        // Act
        var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve("logo.txt"));

        // Assert
        Assert.Equal(FileReferenceFailureKind.AccessDenied, ex.Kind);
        Assert.Equal("no-symlinks", ex.PolicyName);
        Assert.Equal([false], attempts);
        Assert.Contains("network share", ex.Reason, StringComparison.Ordinal);
        Assert.Contains("--allow-root", ex.Hint, StringComparison.Ordinal);
        Assert.Contains("--file-access any", ex.Hint, StringComparison.Ordinal);
        Assert.DoesNotContain(directory.Path, ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Validates that the default policy is unchanged: it follows links and opens without a confining scope, so it
    ///     never asks for one and reads a file whatever the file system is.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_AllowAll_NeverCreatesAConfinedScope()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("share/docs/logo.txt", "logo");
        var root = Path.GetFullPath(directory.Combine("share/docs"));
        var attempts = new List<bool>();
        var hooks = new FileOpenHooks { CreateScope = (plan, accept) => NetworkShare(plan, accept, attempts) };
        var resolver = new FileReferenceResolver(new FileReferenceOptions { BaseDirectory = root }, Ct, hooks);

        // Act
        var file = resolver.Resolve("logo.txt");

        // Assert
        Assert.NotNull(file);
        Assert.False(file.ReducedGuarantees);
        Assert.Empty(attempts);
    }

    /// <summary>
    ///     Validates which built-in plans carry the consent: the roots policy does, the no-symlinks policy alone does not,
    ///     the combination does when its merged root lies inside an allowed root, and does not when the folder a
    ///     reference starts from is outside every allowed root.
    /// </summary>
    [Fact]
    public void FileAccessPolicy_PlanFor_CarriesTheConsentOfTheRootsOnly()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        var allowed = Directory.CreateDirectory(directory.Combine("allowed")).FullName;
        var elsewhere = Directory.CreateDirectory(directory.Combine("elsewhere")).FullName;
        var inside = Path.Join(allowed, "a.txt");
        var outside = Path.Join(elsewhere, "a.txt");
        var roots = FileAccessPolicy.UnderRoots(allowed);
        var combined = FileAccessPolicy.Combine(roots, FileAccessPolicy.NoSymlinks);

        // Act
        var rootsPlan = roots.PlanFor(inside, allowed);
        var noSymlinksPlan = FileAccessPolicy.NoSymlinks.PlanFor(inside, allowed);
        var combinedInside = combined.PlanFor(inside, allowed);
        var combinedOutside = combined.PlanFor(outside, elsewhere);

        // Assert
        Assert.True(rootsPlan!.AcceptReducedGuarantees);
        Assert.False(noSymlinksPlan!.AcceptReducedGuarantees);
        Assert.True(combinedInside!.AcceptReducedGuarantees);
        Assert.False(combinedOutside!.AcceptReducedGuarantees);
        Assert.Null(FileAccessPolicy.AllowAll.PlanFor(inside, allowed));
    }

    /// <summary>
    ///     Creates the scope of a plan through FileScope, with the guarantees accepted when asked.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="accept">Whether the guarantees are accepted.</param>
    /// <returns>The scope.</returns>
    private static Scope Create(ContainmentPlan plan, bool accept) =>
        Scope.Create(new ScopeOptions
        {
            BaseDirectory = Path.GetPathRoot(plan.Roots[0])!,
            Roots = plan.Roots,
            LinkMode = plan.LinkMode,
            AcceptReducedGuarantees = accept,
        });

    /// <summary>
    ///     Simulates a root on a network share: the strict scope is refused as FileScope refuses it, and the scope with
    ///     the guarantees accepted is the real one.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="accept">Whether the guarantees are accepted.</param>
    /// <param name="attempts">Receives the value of <paramref name="accept"/> of every call.</param>
    /// <returns>The scope.</returns>
    private static Scope NetworkShare(ContainmentPlan plan, bool accept, List<bool> attempts)
    {
        attempts.Add(accept);
        return accept
            ? Create(plan, true)
            : throw new PathAccessException(PathFault.NetworkRefused, plan.Roots[0], "The root is on a network share.");
    }
}
