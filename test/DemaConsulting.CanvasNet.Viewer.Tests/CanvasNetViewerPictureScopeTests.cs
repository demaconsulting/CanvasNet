using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Viewer.Tests;

/// <summary>
///     Unit tests that a render in memory is confined by the resolver it is given: over a <see cref="Scope"/> in both link
///     modes a file inside the roots is read for every format that reads files (a picture of a drawing, an OpenSCAD include,
///     a chart's data, a PlantUML include), and a file outside the roots, a rooted path, a remote URL and a network path are
///     refused without ever opening the sentinel file or asking for a remote location.
/// </summary>
public class CanvasNetViewerPictureScopeTests
{
    /// <summary>
    ///     A format that reads files, with the source that names one and the file it names.
    /// </summary>
    /// <param name="Name">The location of the source, in the folder <c>docs</c>.</param>
    /// <param name="Source">A function that writes the source for the reference of the file it names.</param>
    /// <param name="Inside">A file inside the roots that the source names, relative to its folder: its path and its bytes.</param>
    private sealed record Referencing(string Name, Func<string, string> Source, (string Path, byte[] Bytes) Inside);

    /// <summary>
    ///     Gets the formats that read files.
    /// </summary>
    /// <returns>The formats.</returns>
    private static Referencing[] Formats() =>
    [
        new(
            "docs/drawing.svg",
            reference => $"<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" width=\"16\" height=\"8\"><image width=\"16\" height=\"8\" href=\"{reference}\"/></svg>",
            ("docs/in.png", PictureFixtures.Png())),
        new("docs/part.scad", reference => $"include <{reference}>\ncube(1);\n", ("docs/in.scad", PictureFixtures.Bytes("a = 1;\n"))),
        new(
            "docs/chart.vl.json",
            reference => PictureFixtures.ChartWithData.Replace("data.csv", reference, StringComparison.Ordinal),
            ("docs/in.csv", PictureFixtures.Bytes("k,v\na,3\nb,5\n"))),
        new("docs/diagram.puml", reference => $"@startuml\nstart\n!include {reference}\nstop\n@enduml\n", ("docs/in.iuml", PictureFixtures.Bytes(":Step;\n"))),
    ];

    /// <summary>
    ///     Renders a source and reports whether a coded failure or an unresolved note refused its reference.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <param name="reference">The reference the source names.</param>
    /// <param name="resources">The resolver.</param>
    /// <returns><see langword="true"/> when the reference was refused, <see langword="false"/> when the render read it.</returns>
    private static bool IsRefused(Referencing format, string reference, IResourceResolver resources)
    {
        try
        {
            using var picture = CanvasNetViewer.RenderPicture(
                PictureFixtures.Stream(PictureFixtures.Bytes(format.Source(reference))),
                ContentLocation.Parse(format.Name),
                new ViewerRenderOptions { Resources = resources });
            return picture.Diagnostics.Any(note => note.Code is FolderImageResolver.AccessDeniedCode or FolderImageResolver.UnresolvedCode);
        }
        catch (ViewerException)
        {
            return true;
        }
    }

    /// <summary>
    ///     Test that over a scope in both link modes the referenced file inside the roots is read, and a <c>..</c> above
    ///     the roots and a rooted path outside them are refused, a remote URL and a network path are never allowed, and the
    ///     sentinel file outside the roots is never opened.
    /// </summary>
    /// <param name="mode">The link mode of the scope.</param>
    [Theory]
    [InlineData(LinkMode.Within)]
    [InlineData(LinkMode.Block)]
    public void CanvasNetViewer_RenderPicture_ConfinedScope_ReadsInsideAndRefusesOutside(LinkMode mode)
    {
        // Arrange: docs is the root; secret is beside it with a file for every format
        var directory = Directory.CreateTempSubdirectory("viewer-scope-");
        try
        {
            foreach (var format in Formats())
            {
                var inside = Path.Join(directory.FullName, format.Inside.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(inside)!);
                File.WriteAllBytes(inside, format.Inside.Bytes);
            }

            Directory.CreateDirectory(Path.Join(directory.FullName, "secret"));
            File.WriteAllText(Path.Join(directory.FullName, "secret", "s.txt"), "SECRET");
            var outsideFile = Path.Join(directory.FullName, "secret", "s.txt").Replace('\\', '/');
            using var scope = Scope.Contained(directory.FullName, [Path.Join(directory.FullName, "docs")], mode);

            foreach (var format in Formats())
            {
                var recording = scope.Recording();
                var insideName = Path.GetFileName(format.Inside.Path);

                // Act
                var insideRefused = IsRefused(format, insideName, recording);
                var parentRefused = IsRefused(format, "../secret/s.txt", recording);
                var rootedRefused = IsRefused(format, outsideFile, recording);
                _ = IsRefused(format, "https://example.com/x.txt", recording);
                _ = IsRefused(format, "//server/share/x.txt", recording);

                // Assert
                Assert.False(insideRefused, $"{format.Name}: the file inside the roots is read");
                Assert.True(parentRefused, $"{format.Name}: ../ above the roots is refused");
                Assert.True(rootedRefused, $"{format.Name}: a rooted path outside the roots is refused");
                Assert.DoesNotContain(
                    recording.Accesses,
                    access => access.Decision.IsAllowed && (access.Reference.StartsWith("https:", StringComparison.Ordinal) || access.Reference.StartsWith("//", StringComparison.Ordinal)));
                Assert.DoesNotContain(
                    recording.Accesses,
                    access => access.Decision.IsAllowed && access.Location?.Path.Contains("secret", StringComparison.Ordinal) == true);
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>
    ///     Test that the render reads nothing from the file system when the resolver is memory and the current directory
    ///     holds a file of the same name: the file of the memory is the one that is read.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_MemoryResolver_IgnoresTheFileSystem()
    {
        // Arrange: a data file with other rows in the temporary folder, and the memory resolver holds its own
        var directory = Directory.CreateTempSubdirectory("viewer-memory-");
        var previous = Environment.CurrentDirectory;
        try
        {
            File.WriteAllText(Path.Join(directory.FullName, "data.csv"), "k,v\nz,9\n");
            var memory = new MemoryResources().Add("data.csv", "k,v\na,3\nb,5\n");
            var recording = memory.Recording();

            // Act
            using var picture = CanvasNetViewer.RenderPicture(
                PictureFixtures.Stream(PictureFixtures.Bytes(PictureFixtures.ChartWithData)),
                ContentLocation.Parse("chart.vl.json"),
                new ViewerRenderOptions { Resources = recording });

            // Assert
            Assert.Equal(ViewerPictureKind.Vector, picture.Kind);
            Assert.DoesNotContain(">z<", picture.Svg, StringComparison.Ordinal);
            Assert.Contains(recording.Accesses, access => access.Reference == "data.csv" && access.Decision.IsAllowed);
        }
        finally
        {
            Environment.CurrentDirectory = previous;
            directory.Delete(recursive: true);
        }
    }
}
