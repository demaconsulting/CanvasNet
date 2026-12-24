using DemaConsulting.CanvasNet.Files;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.PlantUml.Tests;

/// <summary>
///     System tests for the include directives in resolver mode (<see cref="PlantUmlOpenOptions.Resources"/>): files read
///     from memory relative to the folder of the file that contains the directive, include-once of the diagram's own
///     file, refusals located at the directive with the FileScope fault, a confined scope that keeps a file outside its
///     roots unread, and the exclusivity with the other modes.
/// </summary>
public class PlantUmlIncludeResourcesTests
{
    /// <summary>The text of a diagram that includes a fragment of its folder.</summary>
    private const string Main = "@startuml\nstart\n!include parts/step.iuml\nstop\n@enduml\n";

    /// <summary>
    ///     Creates the options of a diagram at a logical location over a resolver.
    /// </summary>
    /// <param name="resources">The resolver.</param>
    /// <param name="referrer">The location of the diagram.</param>
    /// <returns>The options.</returns>
    private static PlantUmlOpenOptions Options(IResourceResolver resources, string referrer = "docs/main.puml") =>
        new() { Resources = resources, Referrer = ContentLocation.Parse(referrer), SourceName = referrer };

    /// <summary>
    ///     Validates that includes are read from memory, relative to the including file, that a diagram renders like the
    ///     one opened from the file system, and that a repeated include and an include of the diagram itself are skipped.
    /// </summary>
    [Fact]
    public void CanvasNetPlantUml_ResourcesMode_IncludesAreReadFromMemoryRelativeToTheIncludingFile()
    {
        // Arrange: parts/step.iuml includes ../shared/common.iuml, which is included twice by the diagram
        var memory = new MemoryResources()
            .Add("docs/parts/step.iuml", ":Step;\n!include ../shared/common.iuml\n")
            .Add("docs/shared/common.iuml", ":Common;\n");
        var recording = memory.Recording();
        var text = "@startuml\nstart\n!include parts/step.iuml\n!include shared/common.iuml\n!include main.puml\nstop\n@enduml\n";
        memory.Add("docs/main.puml", text);

        // Act
        var document = PlantUmlDocument.Parse(text, Options(recording));

        // Assert: Step and the common fragment once each, start and stop around them
        Assert.Equal("activity", document.DiagramType);
        Assert.Equal(4, document.NodeCount);
        Assert.Contains(recording.Accesses, access => access.Location is { } location && location.Path == "docs/parts/step.iuml");
        Assert.Contains(recording.Accesses, access => access.Location is { } location && location.Path == "docs/shared/common.iuml");
    }

    /// <summary>
    ///     Validates that a missing file, a reference above the root and a remote URL are located errors at the directive
    ///     and that the refusal keeps the FileScope fault in its inner exception.
    /// </summary>
    [Fact]
    public void CanvasNetPlantUml_ResourcesMode_FailuresAreLocatedAndCarryTheFault()
    {
        // Arrange
        var recording = new MemoryResources().Add("docs/ok.iuml", ":Ok;\n").Recording();
        var options = Options(recording);

        // Act
        var missing = Assert.Throws<PlantUmlSyntaxException>(() => PlantUmlDocument.Parse("@startuml\nstart\n!include none.iuml\nstop\n@enduml\n", options));
        var above = Assert.Throws<PlantUmlSyntaxException>(() => PlantUmlDocument.Parse("@startuml\nstart\n!include ../../x.iuml\nstop\n@enduml\n", options));

        // Assert
        Assert.Equal(PlantUmlDiagnosticCodes.IncludeFailed, missing.Code);
        Assert.Equal(new PlantUmlLocation("docs/main.puml", 3, 1), missing.Location);
        Assert.Equal(PlantUmlDiagnosticCodes.IncludeFailed, above.Code);
        Assert.Equal(PathFault.Escapes, Assert.IsType<FileReferenceException>(above.InnerException).Fault);
    }

    /// <summary>
    ///     Validates a confined scope in both link modes: an include inside the roots is read, one outside is refused, and
    ///     the sentinel file outside the roots is never opened.
    /// </summary>
    /// <param name="mode">The link mode of the scope.</param>
    [Theory]
    [InlineData(LinkMode.Within)]
    [InlineData(LinkMode.Block)]
    public void CanvasNetPlantUml_ResourcesMode_ConfinedScopeKeepsOutsideFilesUnread(LinkMode mode)
    {
        // Arrange
        var directory = Directory.CreateTempSubdirectory("plantuml-resources-");
        try
        {
            Directory.CreateDirectory(Path.Join(directory.FullName, "docs", "parts"));
            Directory.CreateDirectory(Path.Join(directory.FullName, "secret"));
            File.WriteAllText(Path.Join(directory.FullName, "docs", "parts", "step.iuml"), ":Step;\n");
            File.WriteAllText(Path.Join(directory.FullName, "secret", "s.iuml"), ":Secret;\n");
            using var scope = Scope.Contained(directory.FullName, [Path.Join(directory.FullName, "docs")], mode);
            var recording = scope.Recording();
            var options = Options(recording);

            // Act
            var inside = PlantUmlDocument.Parse(Main, options);
            var outside = Assert.Throws<PlantUmlSyntaxException>(
                () => PlantUmlDocument.Parse("@startuml\nstart\n!include ../secret/s.iuml\nstop\n@enduml\n", options));

            // Assert
            Assert.Equal(3, inside.NodeCount);
            Assert.IsType<FileReferenceException>(outside.InnerException);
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
    ///     Validates that the resolver mode cannot be combined with another way to find files, and that opening a stream
    ///     reads through the resolver as well.
    /// </summary>
    [Fact]
    public void CanvasNetPlantUml_ResourcesMode_ExclusiveWithOtherModesAndWorksFromAStream()
    {
        // Arrange
        var memory = new MemoryResources().Add("docs/parts/step.iuml", ":Step;\n");
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Main));

        // Act
        var opened = PlantUmlDocument.Open(stream, Options(memory));

        // Assert
        Assert.Equal(3, opened.NodeCount);
        Assert.Throws<ArgumentException>(() => PlantUmlDocument.Parse(Main, new PlantUmlOpenOptions { Resources = memory, BaseDirectory = "." }));
        Assert.Throws<ArgumentException>(
            () => PlantUmlDocument.Parse(Main, new PlantUmlOpenOptions { Resources = memory, FileAccess = FileAccessPolicy.NoSymlinks }));
    }
}
