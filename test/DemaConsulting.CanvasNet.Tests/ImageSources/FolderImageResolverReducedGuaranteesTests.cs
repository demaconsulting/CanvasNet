using DemaConsulting.CanvasNet.Files;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Tests.ImageSources;

/// <summary>
///     Unit tests of the warning <see cref="FolderImageResolver.ReducedGuaranteesCode"/>: a picture read from a network
///     share (or a file system not known to be local) that a roots policy accepted is drawn and reported, and a picture
///     read from a local folder is not. CI has no network share, so the scope factory and the reported guarantees are
///     set through the internal seam of the open (<see cref="FileOpenHooks"/>).
/// </summary>
public class FolderImageResolverReducedGuaranteesTests
{
    /// <summary>The extension the stub claims.</summary>
    private const string Ext = ".stub";

    /// <summary>
    ///     Test that a picture read with reduced guarantees is drawn and is the one warning whose message names the link
    ///     as written and no host directory, and whose detail holds the paths.
    /// </summary>
    [Fact]
    public void FolderImageResolver_Resolve_ReadWithReducedGuarantees_IsDrawnWithOneWarning()
    {
        // Arrange: a root the strict scope refuses as a share, accepted by naming it
        using var folder = new ImageTestFolder();
        var site = Directory.CreateDirectory(folder.Combine("share", "docs")).FullName;
        folder.WriteText("share/docs/logo.stub", "x");
        var stub = new StubImageSource("stub", [Ext]);
        var hooks = new FileOpenHooks { CreateScope = NetworkShare, ReducedGuaranteesOf = _ => true };
        using var seam = FileOpenHooks.Scoped(hooks);
        var resolver = new FolderImageResolver(
            site, [stub], new FolderImageResolverOptions { FileAccess = FileAccessPolicy.UnderRoots(site) });

        // Act
        var surface = resolver.Resolve("logo.stub", 10, 10);

        // Assert
        Assert.NotNull(surface);
        Assert.Single(stub.Requests);
        var note = Assert.Single(resolver.Diagnostics);
        Assert.Equal((ImageDiagnosticSeverity.Warning, FolderImageResolver.ReducedGuaranteesCode), (note.Severity, note.Code));
        Assert.Equal("image-reduced-guarantees", note.Code);
        Assert.Equal("image 'logo.stub' was read with reduced guarantees (network or unknown file system)", note.Message);
        Assert.DoesNotContain(folder.Path, note.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("requested=" + Path.Join(site, "logo.stub"), note.Detail, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that a picture read from a local folder under the same policy is drawn with no warning.
    /// </summary>
    [Fact]
    public void FolderImageResolver_Resolve_ReadFromALocalRoot_HasNoReducedGuaranteesWarning()
    {
        // Arrange
        using var folder = new ImageTestFolder();
        var site = Directory.CreateDirectory(folder.Combine("docs")).FullName;
        folder.WriteText("docs/logo.stub", "x");
        var stub = new StubImageSource("stub", [Ext]);
        var resolver = new FolderImageResolver(
            site, [stub], new FolderImageResolverOptions { FileAccess = FileAccessPolicy.UnderRoots(site) });

        // Act
        var surface = resolver.Resolve("logo.stub", 10, 10);

        // Assert
        Assert.NotNull(surface);
        Assert.Empty(resolver.Diagnostics);
    }

    /// <summary>
    ///     Simulates a root on a network share: the strict scope is refused as FileScope refuses it, and the scope with
    ///     the guarantees accepted is the real one.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="accept">Whether the guarantees are accepted.</param>
    /// <returns>The scope.</returns>
    private static Scope NetworkShare(ContainmentPlan plan, bool accept) =>
        accept
            ? Scope.Create(new ScopeOptions
            {
                BaseDirectory = Path.GetPathRoot(plan.Roots[0])!,
                Roots = plan.Roots,
                LinkMode = plan.LinkMode,
                AcceptReducedGuarantees = true,
            })
            : throw new PathAccessException(PathFault.NetworkRefused, plan.Roots[0], "The root is on a network share.");
}
