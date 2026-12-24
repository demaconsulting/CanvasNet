using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Viewer.Tests;

/// <summary>
///     Unit tests of how a render in memory treats directory links (symbolic links and, on Windows, junctions) under a
///     <see cref="Scope"/>: with <see cref="LinkMode.Within"/> a link is followed only when its target is under a root, with
///     <see cref="LinkMode.Block"/> every link is refused, whatever the target. The tests skip where the machine permits
///     neither a symbolic link nor a junction.
/// </summary>
public class CanvasNetViewerPictureLinkTests
{
    /// <summary>
    ///     A format that reads a file, with the source that names it.
    /// </summary>
    /// <param name="Name">The location of the source, in the folder <c>docs</c>.</param>
    /// <param name="Source">Writes the source for the reference of the file it names.</param>
    /// <param name="File">The name and the bytes of the file the source reads, placed in the target folder of the link.</param>
    private sealed record Referencing(string Name, Func<string, string> Source, (string Name, byte[] Bytes) File);

    /// <summary>
    ///     Gets the formats whose files are read through the resolver.
    /// </summary>
    /// <returns>The formats.</returns>
    private static Referencing[] Formats() =>
    [
        new(
            "docs/drawing.svg",
            reference => $"<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" width=\"16\" height=\"8\"><image width=\"16\" height=\"8\" href=\"{reference}\"/></svg>",
            ("file.png", PictureFixtures.Png())),
        new("docs/part.scad", reference => $"include <{reference}>\ncube(1);\n", ("file.scad", PictureFixtures.Bytes("a = 1;\n"))),
        new(
            "docs/chart.vl.json",
            reference => PictureFixtures.ChartWithData.Replace("data.csv", reference, StringComparison.Ordinal),
            ("file.csv", PictureFixtures.Bytes("k,v\na,3\nb,5\n"))),
    ];

    /// <summary>
    ///     Renders a source and reports whether its reference was refused by a note or a coded failure.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <param name="reference">The reference the source names.</param>
    /// <param name="resources">The resolver.</param>
    /// <returns><see langword="true"/> when the reference was refused, <see langword="false"/> when it was read.</returns>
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
    ///     Test that a link to a folder under the root is followed with <see cref="LinkMode.Within"/> and refused with
    ///     <see cref="LinkMode.Block"/>, and that a link to a folder outside the roots is refused in both modes and its
    ///     file is never read.
    /// </summary>
    /// <param name="mode">The link mode of the scope.</param>
    [Theory]
    [InlineData(LinkMode.Within)]
    [InlineData(LinkMode.Block)]
    public void CanvasNetViewer_RenderPicture_DirectoryLinks_FollowedWithinAndRefusedWhenBlocked(LinkMode mode)
    {
        // Arrange: docs holds the real folder and two links to folders, one under the root and one outside it
        using var folder = new ViewerTestFolder();
        foreach (var format in Formats())
        {
            folder.WriteBytes("docs/real/" + format.File.Name, format.File.Bytes);
            folder.WriteBytes("secret/" + format.File.Name, format.File.Bytes);
        }

        folder.CreateDirectoryLinkOrSkip("docs/inside", "docs/real");
        folder.CreateDirectoryLinkOrSkip("docs/escape", "secret");
        using var scope = Scope.Contained(folder.Path, [folder.Combine("docs")], mode);
        foreach (var format in Formats())
        {
            var recording = scope.Recording();

            // Act
            var plain = IsRefused(format, "real/" + format.File.Name, recording);
            var viaInsideLink = IsRefused(format, "inside/" + format.File.Name, recording);
            var viaEscapingLink = IsRefused(format, "escape/" + format.File.Name, recording);

            // Assert
            Assert.False(plain, $"{format.Name}: a file under the root is read");
            Assert.Equal(mode == LinkMode.Block, viaInsideLink);
            Assert.True(viaEscapingLink, $"{format.Name}: a link out of the roots is refused in either mode");
            Assert.DoesNotContain(
                recording.Accesses,
                access => access.Decision.IsAllowed && access.Reference.StartsWith("escape/", StringComparison.Ordinal));
        }
    }

    /// <summary>
    ///     Test that a composition that shows a picture through a directory link under the root embeds it with
    ///     <see cref="LinkMode.Within"/> and, with <see cref="LinkMode.Block"/>, leaves the link as written with the
    ///     access-denied note of the file route.
    /// </summary>
    /// <param name="mode">The link mode of the scope.</param>
    [Theory]
    [InlineData(LinkMode.Within)]
    [InlineData(LinkMode.Block)]
    public void CanvasNetViewer_RenderPicture_SvgThroughDirectoryLink_IsEmbeddedOnlyWhenLinksAreFollowed(LinkMode mode)
    {
        // Arrange
        using var folder = new ViewerTestFolder();
        folder.WriteBytes("docs/real/photo.png", PictureFixtures.Png());
        folder.CreateDirectoryLinkOrSkip("docs/inside", "docs/real");
        using var scope = Scope.Contained(folder.Path, [folder.Combine("docs")], mode);
        var svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" width=\"32\" height=\"16\">"
                  + "<image width=\"32\" height=\"16\" href=\"inside/photo.png\"/></svg>";

        // Act
        using var picture = CanvasNetViewer.RenderPicture(
            PictureFixtures.Stream(PictureFixtures.Bytes(svg)),
            ContentLocation.Parse("docs/figure.svg"),
            new ViewerRenderOptions { Resources = scope });

        // Assert
        Assert.Equal(ViewerPictureKind.Vector, picture.Kind);
        if (mode == LinkMode.Within)
        {
            Assert.Empty(picture.Diagnostics);
            Assert.DoesNotContain("inside/photo.png", picture.Svg, StringComparison.Ordinal);
            Assert.Contains("data:image/png", picture.Svg, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains(picture.Diagnostics, note => note.Code == FolderImageResolver.AccessDeniedCode);
            Assert.Contains("inside/photo.png", picture.Svg, StringComparison.Ordinal);
        }
    }
}
