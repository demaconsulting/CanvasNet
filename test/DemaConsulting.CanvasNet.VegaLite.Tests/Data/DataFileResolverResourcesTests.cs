using DemaConsulting.CanvasNet.Files;
using DemaConsulting.CanvasNet.VegaLite.Data;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.VegaLite.Tests.Data;

/// <summary>
///     Unit tests for the resolver mode of <see cref="DataFileResolver"/> (<see cref="VegaLiteOpenOptions.Resources"/>):
///     a data file is read from memory relative to the folder of the specification, a reference above the root, a remote
///     URL and a file outside a confined scope are refused with the FileScope fault and nothing outside the roots is
///     opened, and the resolver mode cannot be combined with another way to find files.
/// </summary>
public class DataFileResolverResourcesTests
{
    /// <summary>The location the tests pass for the data path.</summary>
    private static readonly VegaLiteLocation Where = new("charts/spec.vl.json", "/data/url", 3, 9);

    /// <summary>Gets the cancellation token of the running test.</summary>
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    ///     Creates the resolver of a specification at a logical location over a resolver.
    /// </summary>
    /// <param name="resources">The resolver.</param>
    /// <param name="referrer">The location of the specification.</param>
    /// <returns>The data resolver.</returns>
    private static DataFileResolver Create(IResourceResolver resources, string referrer = "charts/spec.vl.json") =>
        new(new VegaLiteOpenOptions { Resources = resources, Referrer = ContentLocation.Parse(referrer) }, VegaLiteLimits.Default, Ct);

    /// <summary>
    ///     Validates that a data file is read from memory relative to the folder of the specification (and one in a
    ///     sub-folder and one found by <c>..</c> likewise), cached once, and a missing file is a located error.
    /// </summary>
    [Fact]
    public void DataFileResolver_Load_ResourcesMode_ReadsRelativeToTheSpecification()
    {
        // Arrange
        var memory = new MemoryResources()
            .Add("charts/data.csv", "a,b\n1,2\n")
            .Add("charts/sub/more.csv", "c\n3\n")
            .Add("shared/common.csv", "d\n4\n");
        var recording = memory.Recording();
        var resolver = Create(recording);

        // Act
        var data = resolver.Load("data.csv", Where);
        var again = resolver.Load("data.csv", Where);
        var sub = resolver.Load("sub/more.csv", Where);
        var shared = resolver.Load("../shared/common.csv", Where);
        var missing = Assert.Throws<VegaLiteRenderException>(() => resolver.Load("none.csv", Where));

        // Assert
        Assert.True(resolver.HasFileSource);
        Assert.Equal("a,b\n1,2\n", data.Text);
        Assert.Same(data, again);
        Assert.Equal("c\n3\n", sub.Text);
        Assert.Equal("d\n4\n", shared.Text);
        Assert.Contains("'none.csv' was not found", missing.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a reference above the root and a remote URL are refused as located errors whose inner exception
    ///     carries the FileScope fault, and that neither is read.
    /// </summary>
    [Fact]
    public void DataFileResolver_Load_ResourcesMode_AboveTheRootAndRemoteAreRefused()
    {
        // Arrange
        var recording = new MemoryResources().Add("charts/data.csv", "x\n").Recording();
        var resolver = Create(recording);

        // Act
        var above = Assert.Throws<VegaLiteRenderException>(() => resolver.Load("../../x.csv", Where));
        var remote = Assert.Throws<VegaLiteRenderException>(() => resolver.Load("https://example.com/data.csv", Where));

        // Assert
        Assert.Equal(PathFault.Escapes, Assert.IsType<FileReferenceException>(above.InnerException).Fault);
        Assert.Equal(PathFault.RemoteRefused, Assert.IsType<FileReferenceException>(remote.InnerException).Fault);
        Assert.DoesNotContain(recording.Accesses, access => access.Decision.IsAllowed);
    }

    /// <summary>
    ///     Validates a confined scope in both link modes: a data file inside the roots is read, one outside is refused,
    ///     and the sentinel file outside the roots is never opened.
    /// </summary>
    /// <param name="mode">The link mode of the scope.</param>
    [Theory]
    [InlineData(LinkMode.Within)]
    [InlineData(LinkMode.Block)]
    public void DataFileResolver_Load_ResourcesMode_ConfinedScopeKeepsOutsideFilesUnread(LinkMode mode)
    {
        // Arrange
        using var directory = new DataTempDirectory();
        directory.Write("docs/ok.csv", "ok");
        directory.Write("secret/s.csv", "SECRET");
        using var scope = Scope.Contained(directory.Path, [directory.Combine("docs")], mode);
        var recording = scope.Recording();
        var resolver = Create(recording, "docs/spec.vl.json");

        // Act
        var ok = resolver.Load("ok.csv", Where);
        var outside = Assert.Throws<VegaLiteRenderException>(() => resolver.Load("../secret/s.csv", Where));
        var rooted = Assert.Throws<VegaLiteRenderException>(() => resolver.Load(directory.Combine("secret/s.csv"), Where));

        // Assert
        Assert.Equal("ok", ok.Text);
        Assert.Contains("denied", outside.Message, StringComparison.Ordinal);
        Assert.Contains("denied", rooted.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(
            recording.Accesses,
            access => access.Decision.IsAllowed && access.Location?.Path.Contains("secret", StringComparison.Ordinal) == true);
    }

    /// <summary>
    ///     Validates that the resolver mode cannot be combined with another way to find files.
    /// </summary>
    [Fact]
    public void DataFileResolver_Constructor_ResourcesWithAnotherMode_ThrowsArgumentException()
    {
        // Arrange
        var memory = new MemoryResources();

        // Act / Assert
        Assert.Throws<ArgumentException>(() => new DataFileResolver(new VegaLiteOpenOptions { Resources = memory, FileResolver = _ => null }, VegaLiteLimits.Default, Ct));
        Assert.Throws<ArgumentException>(() => new DataFileResolver(new VegaLiteOpenOptions { Resources = memory, BaseDirectory = "." }, VegaLiteLimits.Default, Ct));
        Assert.Throws<ArgumentException>(() => new DataFileResolver(new VegaLiteOpenOptions { Resources = memory, DataPaths = ["d"] }, VegaLiteLimits.Default, Ct));
        Assert.Throws<ArgumentException>(
            () => new DataFileResolver(new VegaLiteOpenOptions { Resources = memory, FileAccess = FileAccessPolicy.NoSymlinks }, VegaLiteLimits.Default, Ct));
    }
}
