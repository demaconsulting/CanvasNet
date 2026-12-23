using DemaConsulting.CanvasNet.Files;
using DemaConsulting.CanvasNet.Scad.Evaluation;
using DemaConsulting.FileScope;
using static DemaConsulting.CanvasNet.Scad.Tests.Evaluation.ScadResolverTestSupport;

namespace DemaConsulting.CanvasNet.Scad.Tests.Evaluation;

/// <summary>
///     Unit tests for the resolver mode of <see cref="ScadFileResolver"/> (<see cref="ScadOpenOptions.Resources"/>):
///     <c>include</c> and <c>use</c> read from memory relative to the file that contains them, a reference above the
///     root or outside a confined scope is refused with the FileScope fault, nothing outside the roots is opened, and
///     the resolver mode cannot be combined with another way to find files.
/// </summary>
public class ScadFileResolverResourcesTests
{
    /// <summary>
    ///     Creates the options of a document at a logical location over a resolver.
    /// </summary>
    /// <param name="resources">The resolver.</param>
    /// <param name="referrer">The location of the document.</param>
    /// <returns>The options.</returns>
    private static ScadOpenOptions Options(IResourceResolver resources, string referrer) =>
        new() { Resources = resources, Referrer = ContentLocation.Parse(referrer), SourceName = referrer };

    /// <summary>
    ///     Validates that nested includes and a used library are read from memory, each relative to the file that
    ///     contains the directive, and are named by their logical locations.
    /// </summary>
    [Fact]
    public void ScadFileResolver_Load_ResourcesMode_IncludeAndUseAreRelativeToTheContainingFile()
    {
        // Arrange
        var memory = new MemoryResources()
            .Add("models/defs.scad", "d = 1;\ninclude <sub/inner.scad>\n")
            .Add("models/sub/inner.scad", "i = 2;\ninclude <../back.scad>\n")
            .Add("models/back.scad", "b = 3;\n")
            .Add("models/lib/shapes.scad", "module box() { cube(1); }\n");
        var recording = memory.Recording();

        // Act
        var unit = Load("before = 0;\ninclude <defs.scad>\nuse <lib/shapes.scad>\n", Options(recording, "models/main.scad"));

        // Assert: the statements come from the files, in place, and the library is registered
        Assert.Equal(
            ["before@models/main.scad:1", "d@models/defs.scad:1", "i@models/sub/inner.scad:1", "b@models/back.scad:1"],
            Assignments(unit));
        Assert.Single(unit.Uses);
        Assert.Equal(
            ["defs.scad", "sub/inner.scad", "../back.scad", "lib/shapes.scad"],
            recording.Accesses.Select(access => access.Reference));
    }

    /// <summary>
    ///     Validates that a reference above the root of the resolver is refused as a located evaluation error whose inner
    ///     exception carries the FileScope fault, and that the main document that includes itself is a cycle.
    /// </summary>
    [Fact]
    public void ScadFileResolver_Load_ResourcesMode_AboveTheRootIsRefusedAndSelfIncludeIsACycle()
    {
        // Arrange
        var memory = new MemoryResources().Add("main.scad", "include <main.scad>\n");

        // Act
        var above = Assert.Throws<ScadEvaluationException>(() => Load("include <../x.scad>\n", Options(memory, "main.scad")));
        var cycle = Assert.Throws<ScadEvaluationException>(() => Load("include <main.scad>\n", Options(memory, "main.scad")));

        // Assert
        var inner = Assert.IsType<FileReferenceException>(above.InnerException);
        Assert.Equal(PathFault.Escapes, inner.Fault);
        Assert.Equal(FileReferenceFailureKind.AccessDenied, inner.Kind);
        Assert.NotNull(cycle);
    }

    /// <summary>
    ///     Validates a confined scope in both link modes: an include inside the roots is read, one outside is refused,
    ///     and the sentinel file outside the roots is never opened.
    /// </summary>
    /// <param name="mode">The link mode of the scope.</param>
    [Theory]
    [InlineData(LinkMode.Within)]
    [InlineData(LinkMode.Block)]
    public void ScadFileResolver_Load_ResourcesMode_ConfinedScopeKeepsOutsideFilesUnread(LinkMode mode)
    {
        // Arrange
        var directory = Directory.CreateTempSubdirectory("scad-resources-");
        try
        {
            Directory.CreateDirectory(Path.Join(directory.FullName, "docs"));
            Directory.CreateDirectory(Path.Join(directory.FullName, "secret"));
            File.WriteAllText(Path.Join(directory.FullName, "docs", "ok.scad"), "ok = 1;\n");
            File.WriteAllText(Path.Join(directory.FullName, "secret", "s.scad"), "secret = 1;\n");
            using var scope = Scope.Contained(directory.FullName, [Path.Join(directory.FullName, "docs")], mode);
            var recording = scope.Recording();

            // Act
            var unit = Load("include <ok.scad>\n", Options(recording, "docs/main.scad"));
            var outside = Assert.Throws<ScadEvaluationException>(() => Load("include <../secret/s.scad>\n", Options(recording, "docs/main.scad")));
            var rooted = Assert.Throws<ScadEvaluationException>(
                () => Load($"include <{Path.Join(directory.FullName, "secret", "s.scad").Replace('\\', '/')}>\n", Options(recording, "docs/main.scad")));

            // Assert
            Assert.Equal(["ok@docs/ok.scad:1"], Assignments(unit));
            Assert.IsType<FileReferenceException>(outside.InnerException);
            Assert.IsType<FileReferenceException>(rooted.InnerException);
            Assert.DoesNotContain(
                recording.Accesses,
                access => access.Decision.IsAllowed && access.Location?.Path.Contains("secret", StringComparison.Ordinal) == true);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>
    ///     Validates that the resolver mode cannot be combined with another way to find files.
    /// </summary>
    [Fact]
    public void ScadFileResolver_Load_ResourcesWithAnotherMode_ThrowsArgumentException()
    {
        // Arrange
        var memory = new MemoryResources().Add("a.scad", "a = 1;\n");

        // Act / Assert
        Assert.Throws<ArgumentException>(() => Load("include <a.scad>\n", new ScadOpenOptions { Resources = memory, FileResolver = _ => null }));
        Assert.Throws<ArgumentException>(() => Load("include <a.scad>\n", new ScadOpenOptions { Resources = memory, BaseDirectory = "." }));
        Assert.Throws<ArgumentException>(() => Load("include <a.scad>\n", new ScadOpenOptions { Resources = memory, LibraryPaths = ["lib"] }));
        Assert.Throws<ArgumentException>(
            () => Load("include <a.scad>\n", new ScadOpenOptions { Resources = memory, FileAccess = FileAccessPolicy.NoSymlinks }));
    }
}
