using System.Diagnostics.CodeAnalysis;
using System.Text;
using DemaConsulting.CanvasNet.Files;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Tests.Files;

/// <summary>
///     Unit tests for the resolver mode of <see cref="FileReferenceResolver"/> (<see cref="FileReferenceOptions.Resources"/>):
///     lookup and misses, locations and identities, references relative to the file that was found, search folders, the
///     mapping of every refusal to a failure kind with CanvasNet's wording and the FileScope fault, the text rules, the
///     size and file limits, the cache, disposal of every opened resource, the exclusivity with the other modes,
///     cancellation, and a confined <see cref="Scope"/> that keeps a file outside its roots unread.
/// </summary>
public class FileReferenceResolverResourcesTests
{
    /// <summary>Gets the cancellation token of the running test.</summary>
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    ///     Creates a resolver over a resolver with a referring document.
    /// </summary>
    /// <param name="resources">The resolver.</param>
    /// <param name="referrer">The location of the top-level document, or <see langword="null"/> for the root.</param>
    /// <param name="maxFileBytes">The size limit, or <see langword="null"/> for the default.</param>
    /// <param name="maxFiles">The file limit, or <see langword="null"/> for none.</param>
    /// <returns>The resolver.</returns>
    private static FileReferenceResolver Create(
        IResourceResolver resources, string? referrer = null, long? maxFileBytes = null, int? maxFiles = null) =>
        new(
            new FileReferenceOptions
            {
                Resources = resources,
                Referrer = referrer is null ? ContentLocation.Root : ContentLocation.Parse(referrer),
                MaxFileBytes = maxFileBytes ?? FileReferenceOptions.DefaultMaxFileBytes,
                MaxFiles = maxFiles,
            },
            Ct);

    /// <summary>
    ///     Decodes the content of a resolved file as UTF-8.
    /// </summary>
    /// <param name="file">The file; must not be null.</param>
    /// <returns>The text.</returns>
    private static string Text(FileReference? file)
    {
        Assert.NotNull(file);
        return Encoding.UTF8.GetString(file.Content.Span);
    }

    /// <summary>
    ///     Validates that a reference to a resource that exists is delivered with its location, identity and directory,
    ///     and that a reference to one that does not is a miss.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_ResourcesMode_FoundAndMissing()
    {
        // Arrange: one file next to the top-level document
        var memory = new MemoryResources().Add("docs/a.txt", "alpha");
        var resolver = Create(memory, "docs/main.svg");

        // Act
        var found = resolver.Resolve("a.txt");
        var missing = resolver.Resolve("nothing.txt");

        // Assert
        Assert.Equal("alpha", Text(found));
        Assert.Equal(ContentLocation.Parse("docs/a.txt"), found!.Location);
        Assert.Equal("docs/a.txt", found.Key);
        Assert.Equal("docs", found.Directory);
        Assert.False(string.IsNullOrEmpty(found.Identity));
        Assert.Null(missing);
        Assert.True(resolver.HasSource);
    }

    /// <summary>
    ///     Validates that a reference of a file that was found is resolved relative to that file, not to the document.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_ResourcesMode_NestedReferenceIsRelativeToTheFoundFile()
    {
        // Arrange
        var memory = new MemoryResources()
            .Add("docs/figs/inner.svg", "inner")
            .Add("docs/figs/deep.png", "deep")
            .Add("docs/deep.png", "wrong");
        var resolver = Create(memory, "docs/main.svg");

        // Act
        var inner = resolver.Resolve("figs/inner.svg");
        var deep = resolver.Resolve("deep.png", inner);

        // Assert
        Assert.Equal("deep", Text(deep));
        Assert.Equal("docs/figs/deep.png", deep!.Key);
    }

    /// <summary>
    ///     Validates that a search folder of the resolver is consulted after the referring folder, and that the file that
    ///     is reached again is the same instance.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_ResourcesMode_SearchFolderAndCache()
    {
        // Arrange
        var memory = new MemoryResources().Add("lib/shared.scad", "shared");
        var searched = memory.WithSearchFolders([ContentLocation.Parse("lib")]);
        var resolver = Create(searched, "docs/main.scad");

        // Act
        var first = resolver.Resolve("shared.scad");
        var second = resolver.Resolve("shared.scad");

        // Assert: found in the search folder, read once, delivered as one instance
        Assert.Equal("shared", Text(first));
        Assert.Equal("lib/shared.scad", first!.Key);
        Assert.Same(first, second);
    }

    /// <summary>
    ///     Validates that every kind of refusal is reported with the mapped failure kind, CanvasNet's wording, and the
    ///     FileScope fault, and that a remote reference never reaches the inner resolver as a read.
    /// </summary>
    [Theory]
    [InlineData("https://example.com/x.png", FileReferenceFailureKind.NetworkPath, PathFault.RemoteRefused, "remote locations are not permitted")]
    [InlineData("//server/share/x.png", FileReferenceFailureKind.NetworkPath, PathFault.NetworkRefused, "network paths are not permitted")]
    [InlineData("\\\\.\\pipe\\x", FileReferenceFailureKind.InvalidPath, PathFault.DeviceNamespace, "device paths are not permitted")]
    [InlineData("a.txt:stream", FileReferenceFailureKind.InvalidPath, PathFault.AlternateStream, "the path contains a colon")]
    [InlineData("../outside.txt", FileReferenceFailureKind.AccessDenied, PathFault.Escapes, null)]
    public void FileReferenceResolver_Resolve_ResourcesMode_RefusalIsMapped(
        string reference, FileReferenceFailureKind kind, PathFault fault, string? reason)
    {
        // Arrange
        var recording = new MemoryResources().Add("a.txt", "x").Recording();
        var resolver = Create(recording);

        // Act
        var thrown = Assert.Throws<FileReferenceException>(() => resolver.Resolve(reference));

        // Assert: the kind, the fault, and CanvasNet's own reason for the path-text kinds
        Assert.Equal(kind, thrown.Kind);
        Assert.Equal(fault, thrown.Fault);
        if (reason is not null)
        {
            Assert.Equal(reason, thrown.Reason);
        }

        Assert.DoesNotContain(recording.Accesses, access => access.Decision.IsAllowed);
    }

    /// <summary>
    ///     Validates that an empty reference and a reference with a control character (the C1 range included) are
    ///     refused with CanvasNet's wording before the resolver is asked.
    /// </summary>
    [Theory]
    [InlineData("", FileReferenceFailureKind.EmptyPath)]
    [InlineData("   ", FileReferenceFailureKind.EmptyPath)]
    [InlineData("a\u0000b.txt", FileReferenceFailureKind.ControlCharacter)]
    [InlineData("a\u0085b.txt", FileReferenceFailureKind.ControlCharacter)]
    public void FileReferenceResolver_Resolve_ResourcesMode_TextRulesApplyBeforeTheResolver(
        string reference, FileReferenceFailureKind kind)
    {
        // Arrange
        var recording = new MemoryResources().Recording();
        var resolver = Create(recording);

        // Act
        var thrown = Assert.Throws<FileReferenceException>(() => resolver.Resolve(reference));

        // Assert
        Assert.Equal(kind, thrown.Kind);
        Assert.Null(thrown.Fault);
        Assert.Empty(recording.Accesses);
    }

    /// <summary>
    ///     Validates that a failure of the resolver itself (an exception) is a failure to read, never a miss, and that a
    ///     cancellation passes through unwrapped.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_ResourcesMode_ThrowingResolverIsCannotRead()
    {
        // Arrange
        var resolver = Create(new TestResources((_, _) => throw new InvalidOperationException("boom")));
        using var source = new CancellationTokenSource();
        var canceled = new FileReferenceResolver(
            new FileReferenceOptions { Resources = new MemoryResources().Add("a.txt", "x") }, new CancellationToken(true));

        // Act
        var thrown = Assert.Throws<FileReferenceException>(() => resolver.Resolve("a.txt"));

        // Assert
        Assert.Equal(FileReferenceFailureKind.CannotRead, thrown.Kind);
        Assert.IsType<InvalidOperationException>(thrown.InnerException);
        Assert.Throws<OperationCanceledException>(() => canceled.Resolve("a.txt"));
    }

    /// <summary>
    ///     Validates the size limit for a resource that reports its length (refused without reading) and for a stream
    ///     that never ends (refused one chunk past the limit).
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_ResourcesMode_MaxFileBytesWithKnownAndUnknownLength()
    {
        // Arrange
        var memory = new MemoryResources().Add("big.bin", new byte[100]);
        var endless = new TestResources((_, _) => new Resource(new SandboxEndlessStream(), ContentLocation.Parse("endless.bin"), "endless"));
        var known = Create(memory, maxFileBytes: 10);
        var unknown = Create(endless, maxFileBytes: 10);

        // Act
        var knownLength = Assert.Throws<FileReferenceException>(() => known.Resolve("big.bin"));
        var unknownLength = Assert.Throws<FileReferenceException>(() => unknown.Resolve("endless.bin"));

        // Assert
        Assert.Equal(FileReferenceFailureKind.TooLarge, knownLength.Kind);
        Assert.Equal(FileReferenceFailureKind.TooLarge, unknownLength.Kind);
    }

    /// <summary>
    ///     Validates that a file beyond the file limit is refused before the resolver is asked, that a file that was
    ///     counted is still delivered, and that a miss does not count.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_ResourcesMode_MaxFilesRefusesBeforeTheOpen()
    {
        // Arrange
        var recording = new MemoryResources().Add("a.txt", "a").Add("b.txt", "b").Recording();
        var resolver = Create(recording, maxFiles: 1);

        // Act
        Assert.Null(resolver.Resolve("missing.txt"));
        var first = resolver.Resolve("a.txt");
        var again = resolver.Resolve("a.txt");
        var accessesBefore = recording.Accesses.Count;
        var refused = Assert.Throws<FileReferenceException>(() => resolver.Resolve("b.txt"));

        // Assert
        Assert.Same(first, again);
        Assert.Equal(FileReferenceFailureKind.TooManyFiles, refused.Kind);
        Assert.Equal(accessesBefore, recording.Accesses.Count);
    }

    /// <summary>
    ///     Validates that every opened resource is disposed: after a successful read, after a refusal by the size limit
    ///     and after a refusal by the file limit of a rooted reference (found only after the open).
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_ResourcesMode_DisposesEveryOpenedResource()
    {
        // Arrange
        var streams = new List<SandboxTrackedStream>();
        var tracked = new TestResources(
            (reference, _) =>
            {
                var stream = new SandboxTrackedStream(new byte[20]);
                streams.Add(stream);
                return new Resource(stream, ContentLocation.Parse(reference.TrimStart('/')), reference);
            });
        var resolver = Create(tracked, maxFileBytes: 10, maxFiles: 1);

        // Act: too large (counts), then a rooted reference beyond the file limit (refused after the open)
        Assert.Throws<FileReferenceException>(() => resolver.Resolve("big.bin"));
        Assert.Throws<FileReferenceException>(() => resolver.Resolve("/other.bin"));

        // Assert
        Assert.Equal(2, streams.Count);
        Assert.All(streams, stream => Assert.True(stream.IsDisposed));
    }

    /// <summary>
    ///     Validates that the resolver mode cannot be combined with another way to find files.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Constructor_ResourcesWithAnotherMode_Throws()
    {
        // Arrange
        var memory = new MemoryResources();

        // Act / Assert: each other mode is refused, and the default policy is accepted
        Assert.Throws<ArgumentException>(() => new FileReferenceResolver(new FileReferenceOptions { Resources = memory, BaseDirectory = "." }));
        Assert.Throws<ArgumentException>(() => new FileReferenceResolver(new FileReferenceOptions { Resources = memory, SearchPaths = ["x"] }));
        Assert.Throws<ArgumentException>(() => new FileReferenceResolver(new FileReferenceOptions { Resources = memory, FileResolver = _ => null }));
        Assert.Throws<ArgumentException>(() => new FileReferenceResolver(new FileReferenceOptions { Resources = memory, FileAccess = FileAccessPolicy.NoSymlinks }));
        _ = new FileReferenceResolver(new FileReferenceOptions { Resources = memory });
    }

    /// <summary>
    ///     Validates that a file resolved in another mode cannot be used as the referring file.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_ResourcesMode_RelativeToFromAnotherModeThrows()
    {
        // Arrange: a callback-mode file and a resolver-mode resolver
        var callback = new FileReferenceResolver(new FileReferenceOptions { FileResolver = _ => new MemoryStream([1]) }, Ct);
        var foreign = callback.Resolve("x.txt");
        var resolver = Create(new MemoryResources().Add("a.txt", "a"));

        // Act / Assert
        Assert.NotNull(foreign);
        Assert.Throws<ArgumentException>(() => resolver.Resolve("a.txt", foreign));
    }

    /// <summary>
    ///     Validates a confined scope: a file inside the roots is read, a file outside is refused whatever the way it is
    ///     named, and the file outside is never opened.
    /// </summary>
    [Theory]
    [InlineData(LinkMode.Within)]
    [InlineData(LinkMode.Block)]
    public void FileReferenceResolver_Resolve_ResourcesMode_ConfinedScopeKeepsOutsideFilesUnread(LinkMode mode)
    {
        // Arrange: docs is the root, secret sits beside it
        using var directory = new SandboxTempDirectory();
        directory.Write("docs/figures/a.txt", "inside");
        directory.Write("secret/s.txt", "SECRET");
        using var scope = Scope.Contained(directory.Path, [directory.Combine("docs")], mode);
        var recording = scope.Recording();
        var resolver = Create(recording, "docs/main.txt");

        // Act
        var inside = resolver.Resolve("figures/a.txt");
        var parent = Assert.Throws<FileReferenceException>(() => resolver.Resolve("../secret/s.txt"));
        var rooted = Assert.Throws<FileReferenceException>(() => resolver.Resolve(directory.Combine("secret/s.txt")));

        // Assert
        Assert.Equal("inside", Text(inside));
        Assert.Equal(FileReferenceFailureKind.AccessDenied, parent.Kind);
        Assert.Equal(FileReferenceFailureKind.AccessDenied, rooted.Kind);
        Assert.NotNull(parent.Fault);
        Assert.NotNull(rooted.Fault);
        Assert.DoesNotContain(recording.Accesses, access => access.Decision.IsAllowed && access.Location?.Path.Contains("secret", StringComparison.Ordinal) == true);
    }

    /// <summary>
    ///     Validates that a directory link that leaves the roots is refused in both link modes whenever it is followed
    ///     out of the roots, and that <see cref="LinkMode.Block"/> also refuses one that stays inside.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_ResourcesMode_LinkOutOfTheRootsIsRefused()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("docs/real/x.txt", "real");
        directory.Write("secret/x.txt", "SECRET");
        FileTestSupport.CreateDirectoryLinkOrSkip(directory.Combine("docs/escape"), directory.Combine("secret"));
        FileTestSupport.CreateDirectoryLinkOrSkip(directory.Combine("docs/alias"), directory.Combine("docs/real"));
        using var within = Scope.Contained(directory.Path, [directory.Combine("docs")], LinkMode.Within);
        using var block = Scope.Contained(directory.Path, [directory.Combine("docs")], LinkMode.Block);

        // Act
        var escapeWithin = Assert.Throws<FileReferenceException>(() => Create(within, "docs/main.txt").Resolve("escape/x.txt"));
        var escapeBlock = Assert.Throws<FileReferenceException>(() => Create(block, "docs/main.txt").Resolve("escape/x.txt"));
        var aliasWithin = Create(within, "docs/main.txt").Resolve("alias/x.txt");
        var aliasBlock = Assert.Throws<FileReferenceException>(() => Create(block, "docs/main.txt").Resolve("alias/x.txt"));

        // Assert
        Assert.Equal(FileReferenceFailureKind.AccessDenied, escapeWithin.Kind);
        Assert.Equal(FileReferenceFailureKind.AccessDenied, escapeBlock.Kind);
        Assert.Equal("real", Text(aliasWithin));
        Assert.Equal(FileReferenceFailureKind.AccessDenied, aliasBlock.Kind);
    }

    /// <summary>
    ///     A resolver that answers with a function, so a test controls the streams it hands out.
    /// </summary>
    private sealed class TestResources : IResourceResolver
    {
        /// <summary>The function that opens a reference.</summary>
        private readonly Func<string, ContentLocation, Resource> _open;

        /// <summary>
        ///     Initializes a new instance of the <see cref="TestResources"/> class.
        /// </summary>
        /// <param name="open">The function that opens a reference; it may throw.</param>
        public TestResources(Func<string, ContentLocation, Resource> open) => _open = open;

        /// <inheritdoc />
        public bool TryOpen(string reference, ContentLocation referrer, [NotNullWhen(true)] out Resource? resource, out PathDecision decision)
        {
            resource = _open(reference, referrer);
            decision = new PathDecision(true, PathFault.None, reference, string.Empty, null);
            return true;
        }
    }
}
