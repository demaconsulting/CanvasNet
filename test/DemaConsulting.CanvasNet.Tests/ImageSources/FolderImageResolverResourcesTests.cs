using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Files;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Tests.Files;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Tests.ImageSources;

/// <summary>
///     Unit tests for the resolver mode of <see cref="FolderImageResolver"/> (the constructor over an
///     <see cref="IResourceResolver"/>): links resolved from memory relative to the file that contains them, the request
///     a source receives (resolver and referrer, no directory, no policy), cycles by identity, the image limit, the codes
///     of the notes for a miss and a refusal, remote links that never reach the resolver, and the render of the
///     top-level file by location and by stream.
/// </summary>
public class FolderImageResolverResourcesTests
{
    /// <summary>The extension the stubs claim.</summary>
    private const string Ext = ".stub";

    /// <summary>
    ///     Validates that a link is read from memory relative to the referrer, drawn, listed under its logical name, and
    ///     that the source receives the resolver and the location of its file but no directory and the default policy.
    /// </summary>
    [Fact]
    public void FolderImageResolver_Resolve_FromMemory_DrawsAndHandsTheSourceTheResolver()
    {
        // Arrange
        var memory = new MemoryResources().Add("docs/a.stub", "bytes");
        var stub = new StubImageSource("stub", [Ext]);
        var resolver = new FolderImageResolver(memory, ContentLocation.Parse("docs/main.svg"), [stub]);

        // Act
        using var surface = resolver.Resolve("a.stub", 8, 8);

        // Assert
        Assert.NotNull(surface);
        var request = Assert.Single(stub.Requests);
        Assert.Equal("docs/a.stub", request.FileName);
        Assert.Equal("bytes", System.Text.Encoding.UTF8.GetString(request.Content.Span));
        Assert.Null(request.Directory);
        Assert.Same(memory, request.Resources);
        Assert.Equal(ContentLocation.Parse("docs/a.stub"), request.Referrer);
        Assert.Same(FileAccessPolicy.AllowAll, request.FileAccess);
        Assert.Equal("docs/a.stub", Assert.Single(resolver.Requested).Name);
        Assert.Empty(resolver.Diagnostics);
    }

    /// <summary>
    ///     Validates that a link inside a linked file is resolved relative to that file, and that an image that embeds
    ///     itself is a cycle found by identity.
    /// </summary>
    [Fact]
    public void FolderImageResolver_Resolve_FromMemory_NestedLinksAreRelativeAndCyclesStop()
    {
        // Arrange: figs/inner.stub links deep.stub (figs/deep.stub); loop.stub links itself
        var memory = new MemoryResources()
            .Add("docs/figs/inner.stub", "inner")
            .Add("docs/figs/deep.stub", "deep")
            .Add("docs/deep.stub", "wrong")
            .Add("docs/loop.stub", "loop");
        var stub = new StubImageSource(
            "stub",
            [Ext],
            render: request =>
            {
                var link = request.FileName switch
                {
                    "docs/figs/inner.stub" => "deep.stub",
                    "docs/loop.stub" => "loop.stub",
                    _ => null,
                };
                using var nested = link is null ? null : request.Resolver!.Resolve(link, 2, 2);
                return new ImageSourceResult(StubImageSource.Solid(4, 4, StubImageSource.Green));
            });
        var resolver = new FolderImageResolver(memory, ContentLocation.Parse("docs/main.svg"), [stub]);

        // Act
        using var inner = resolver.Resolve("figs/inner.stub", 4, 4);
        using var loop = resolver.Resolve("loop.stub", 4, 4);

        // Assert: the nested link found figs/deep.stub; the self link was refused as a cycle
        Assert.Contains(stub.Requests, request => request.FileName == "docs/figs/deep.stub");
        Assert.DoesNotContain(stub.Requests, request => request.FileName == "docs/deep.stub");
        var cycle = Assert.Single(resolver.Diagnostics);
        Assert.Equal(FolderImageResolver.UnresolvedCode, cycle.Code);
        Assert.Contains("cycle", cycle.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that the limit on the number of images applies in resolver mode.
    /// </summary>
    [Fact]
    public void FolderImageResolver_Resolve_FromMemory_MaxImagesIsEnforced()
    {
        // Arrange
        var memory = new MemoryResources().Add("a.stub", "a").Add("b.stub", "b");
        var stub = new StubImageSource("stub", [Ext]);
        var resolver = new FolderImageResolver(memory, ContentLocation.Root, [stub], new FolderImageResolverOptions { MaxImages = 1 });

        // Act
        using var first = resolver.Resolve("a.stub", 4, 4);
        var second = resolver.Resolve("b.stub", 4, 4);

        // Assert
        Assert.NotNull(first);
        Assert.Null(second);
        var note = Assert.Single(resolver.Diagnostics);
        Assert.Equal(FolderImageResolver.UnresolvedCode, note.Code);
        Assert.Contains("more than 1 images", note.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a missing file keeps the unresolved note, that a refusal of a confined scope keeps the denied
    ///     note, and that a remote link never reaches the resolver.
    /// </summary>
    [Fact]
    public void FolderImageResolver_Resolve_FromScope_NotesKeepTheirCodesAndRemoteNeverReachesTheResolver()
    {
        // Arrange: a confined scope with a sentinel beside its root
        using var directory = new SandboxTempDirectory();
        directory.Write("docs/ok.stub", "ok");
        directory.Write("secret/s.stub", "SECRET");
        using var scope = Scope.Contained(directory.Path, [directory.Combine("docs")], LinkMode.Block);
        var recording = scope.Recording();
        var stub = new StubImageSource("stub", [Ext]);
        var resolver = new FolderImageResolver(recording, ContentLocation.Parse("docs/main.svg"), [stub]);

        // Act
        using var ok = resolver.Resolve("ok.stub", 4, 4);
        var missing = resolver.Resolve("none.stub", 4, 4);
        var outside = resolver.Resolve("../secret/s.stub", 4, 4);
        var remote = resolver.Resolve("https://example.com/x.stub", 4, 4);

        // Assert
        Assert.NotNull(ok);
        Assert.Null(missing);
        Assert.Null(outside);
        Assert.Null(remote);
        Assert.Equal(
            [FolderImageResolver.UnresolvedCode, FolderImageResolver.AccessDeniedCode, FolderImageResolver.UnresolvedCode],
            resolver.Diagnostics.Select(note => note.Code));
        Assert.Single(stub.Requests);
        Assert.DoesNotContain(recording.Accesses, access => access.Reference.StartsWith("https:", StringComparison.Ordinal));
        Assert.DoesNotContain(recording.Accesses, access => access.Decision.IsAllowed && access.Reference.Contains("secret", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a top-level file is rendered by logical location, that its own links are resolved relative to it,
    ///     and that a stream renders with the links resolved against the referrer.
    /// </summary>
    [Fact]
    public void FolderImageResolver_Render_FromMemory_ByLocationAndByStream()
    {
        // Arrange
        var memory = new MemoryResources().Add("docs/top.stub", "top").Add("docs/near.stub", "near");
        var stub = new StubImageSource(
            "stub",
            [Ext],
            render: request =>
            {
                using var nested = request.Resolver!.Resolve("near.stub", 2, 2);
                return new ImageSourceResult(StubImageSource.Solid(4, 4, StubImageSource.Green));
            });
        var byLocation = new FolderImageResolver(memory, ContentLocation.Root, [stub]);
        var byStream = new FolderImageResolver(memory, ContentLocation.Parse("docs/x.stub"), [stub]);

        // Act
        var first = byLocation.Render("docs/top.stub");
        using var stream = new MemoryStream([1, 2, 3]);
        var second = byStream.Render(stream, "docs/x.stub");

        // Assert: both draw, and the nested link of each was read from the folder of its document
        Assert.NotNull(first.Surface);
        Assert.NotNull(second.Surface);
        Assert.Equal(["docs/top.stub", "docs/near.stub", "docs/x.stub", "docs/near.stub"], stub.Requests.Select(request => request.FileName));
        Assert.All(stub.Requests, request => Assert.Null(request.Directory));
        Assert.Equal("near.stub", Assert.Single(byLocation.Embedded).Href);
    }

    /// <summary>
    ///     Validates the argument checks of the resolver-mode constructor and that the folder-mode constructor is
    ///     unchanged (no resolver on its requests).
    /// </summary>
    [Fact]
    public void FolderImageResolver_Constructor_ResourcesNull_ThrowsAndFolderModeHasNoResources()
    {
        // Arrange
        using var folder = new ImageTestFolder();
        folder.WriteText("a.stub", "a");
        var stub = new StubImageSource("stub", [Ext]);
        var resolver = new FolderImageResolver(folder.Path, [stub]);

        // Act
        using var surface = resolver.Resolve("a.stub", 4, 4);

        // Assert
        Assert.Throws<ArgumentNullException>(() => new FolderImageResolver(null!, ContentLocation.Root, [stub]));
        var request = Assert.Single(stub.Requests);
        Assert.Null(request.Resources);
        Assert.True(request.Referrer.IsRoot);
        Assert.NotNull(request.Directory);
    }
}
