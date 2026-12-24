using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Viewer.Tests;

/// <summary>
///     Unit tests of the refusals of a drawing over a confined <see cref="Scope"/>, end to end, on the two routes that read
///     the pictures of a drawing from memory. A reference that the resolver refuses (above the roots, a rooted path outside
///     them) is the warning <c>image-access-denied</c>, and the error <c>file-access-denied</c> in strict mode, on both
///     routes. A reference that is not a local file (a remote URL, a network path, a <c>file:</c> URI with a host) is never
///     loaded and is not a decision of the policy: the resolver route (<c>Render</c>, and the pictures inside a diagram or a
///     chart) reports the warning <c>svg-image-unresolved</c> (the error <c>unsupported-feature</c> in strict mode), and the
///     flatten of <c>RenderPicture</c> leaves the link as written without a note, as the flatten of a file does. A
///     reference to a file inside the roots, by its rooted path or as a <c>file:</c> path, is read. The layers of an overlay
///     of <see cref="MemoryResources"/> and a scope keep their own refusals.
/// </summary>
public class CanvasNetViewerPictureRefusalTests
{
    /// <summary>The root element of a composition with the link namespace declared.</summary>
    private const string Open = "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" width=\"100\" height=\"50\">";

    /// <summary>The prefix of an embedded picture, which a refused link never has.</summary>
    private const string PngData = "data:image/png";

    /// <summary>
    ///     Writes a composition of one picture.
    /// </summary>
    /// <param name="link">The link.</param>
    /// <returns>The text of the drawing.</returns>
    private static string Composition(string link) => $"{Open}<image x=\"0\" y=\"0\" width=\"48\" height=\"48\" href=\"{link}\"/></svg>";

    /// <summary>
    ///     Gets the options of a render over a resolver.
    /// </summary>
    /// <param name="resources">The resolver of the links.</param>
    /// <param name="strict">Whether a link that cannot be drawn is an error.</param>
    /// <returns>The options.</returns>
    private static ViewerRenderOptions Options(IResourceResolver resources, bool strict) => new() { Resources = resources, ThrowOnUnsupportedFeature = strict };

    /// <summary>
    ///     Renders a drawing as a flattened picture.
    /// </summary>
    /// <param name="svg">The text of the drawing.</param>
    /// <param name="resources">The resolver of the links.</param>
    /// <param name="strict">Whether a link that cannot be drawn is an error.</param>
    /// <returns>The picture.</returns>
    private static ViewerPicture Render(string svg, IResourceResolver resources, bool strict = false) =>
        CanvasNetViewer.RenderPicture(PictureFixtures.Stream(PictureFixtures.Bytes(svg)), ContentLocation.Parse("docs/figure.svg"), Options(resources, strict));

    /// <summary>
    ///     Renders a drawing as pixels, which draws its pictures through the resolver route.
    /// </summary>
    /// <param name="svg">The text of the drawing.</param>
    /// <param name="resources">The resolver of the links.</param>
    /// <param name="strict">Whether a link that cannot be drawn is an error.</param>
    /// <returns>The image.</returns>
    private static ViewerImage RenderPixels(string svg, IResourceResolver resources, bool strict = false) =>
        CanvasNetViewer.Render(PictureFixtures.Stream(PictureFixtures.Bytes(svg)), ContentLocation.Parse("docs/figure.svg"), Options(resources, strict));

    /// <summary>
    ///     Tells whether the recording shows an allowed access to a file outside the roots or to a remote or network location.
    /// </summary>
    /// <param name="recording">The recording resolver.</param>
    /// <returns><see langword="true"/> when such an access was allowed.</returns>
    private static bool AllowedAnOutsideAccess(RecordingResources recording) =>
        recording.Accesses.Any(
            access => access.Decision.IsAllowed
                      && (access.Location?.Path.Contains("secret", StringComparison.Ordinal) == true
                          || access.Reference.StartsWith("https:", StringComparison.Ordinal)
                          || access.Reference.StartsWith("//", StringComparison.Ordinal)
                          || access.Reference.StartsWith("\\\\", StringComparison.Ordinal)
                          || access.Reference.StartsWith("file://", StringComparison.Ordinal)));

    /// <summary>
    ///     Test that a reference the resolver refuses is <c>image-access-denied</c> on both routes, in both link modes and both
    ///     strict modes: the lenient render notes it and keeps the link as written, the strict render fails with
    ///     <c>file-access-denied</c>, and no file outside the roots is ever allowed.
    /// </summary>
    /// <param name="mode">The link mode of the scope.</param>
    /// <param name="strict">Whether the render is strict.</param>
    [Theory]
    [InlineData(LinkMode.Within, false)]
    [InlineData(LinkMode.Within, true)]
    [InlineData(LinkMode.Block, false)]
    [InlineData(LinkMode.Block, true)]
    public void CanvasNetViewer_Render_ReferencesTheResolverRefuses_AreAccessDeniedOnBothRoutes(LinkMode mode, bool strict)
    {
        // Arrange: docs is the root, secret is beside it
        using var folder = new ViewerTestFolder();
        folder.WriteBytes("secret/outside.png", PictureFixtures.Png());
        folder.WriteText("docs/keep.txt", "the root exists");
        var outside = folder.Combine("secret/outside.png").Replace('\\', '/');
        using var scope = Scope.Contained(folder.Path, [folder.Combine("docs")], mode);
        string[] links = ["../secret/outside.png", outside, "file:///" + outside.TrimStart('/')];

        foreach (var link in links)
        {
            var flatten = scope.Recording();
            var pixels = scope.Recording();

            // Act / Assert
            if (strict)
            {
                Assert.Equal(ErrorCodes.FileAccessDenied, Assert.Throws<ViewerException>(() => Render(Composition(link), flatten, strict: true)).Code);
                Assert.Equal(ErrorCodes.FileAccessDenied, Assert.Throws<ViewerException>(() => RenderPixels(Composition(link), pixels, strict: true)).Code);
            }
            else
            {
                using var picture = Render(Composition(link), flatten);
                using var image = RenderPixels(Composition(link), pixels);
                Assert.Equal(ViewerPictureKind.Vector, picture.Kind);
                Assert.Contains(link, picture.Svg, StringComparison.Ordinal);
                Assert.DoesNotContain(PngData, picture.Svg, StringComparison.Ordinal);
                Assert.Single(picture.Diagnostics, note => note.Code == FolderImageResolver.AccessDeniedCode);
                Assert.Single(image.Diagnostics, note => note.Code == FolderImageResolver.AccessDeniedCode);
            }

            Assert.False(AllowedAnOutsideAccess(flatten), $"the flatten allowed an access for {link}");
            Assert.False(AllowedAnOutsideAccess(pixels), $"the render allowed an access for {link}");
        }
    }

    /// <summary>
    ///     Test that a reference that is not a local file (a remote URL, a network path with either slash, a <c>file:</c> URI
    ///     with a host) is never loaded and has the warning <c>svg-image-unresolved</c> on the resolver route (the error
    ///     <c>unsupported-feature</c> in strict mode), while the flatten leaves the link as written without a note or an
    ///     error, as the flatten of a file does; no location is ever asked for.
    /// </summary>
    /// <param name="mode">The link mode of the scope.</param>
    /// <param name="strict">Whether the render is strict.</param>
    [Theory]
    [InlineData(LinkMode.Within, false)]
    [InlineData(LinkMode.Within, true)]
    [InlineData(LinkMode.Block, false)]
    [InlineData(LinkMode.Block, true)]
    public void CanvasNetViewer_Render_ReferencesThatAreNotLocalFiles_AreUnresolvedAndNeverLoaded(LinkMode mode, bool strict)
    {
        // Arrange
        using var folder = new ViewerTestFolder();
        folder.WriteText("docs/keep.txt", "the root exists");
        using var scope = Scope.Contained(folder.Path, [folder.Combine("docs")], mode);
        string[] links = ["https://example.com/x.png", "//server/share/x.png", "\\\\server\\share\\x.png", "file://host/share/x.png"];

        foreach (var link in links)
        {
            var flatten = scope.Recording();
            var pixels = scope.Recording();

            // Act: the flatten leaves the link as written, in both strict modes
            using var picture = Render(Composition(link), flatten, strict);

            // Assert
            Assert.Equal(ViewerPictureKind.Vector, picture.Kind);
            Assert.Contains(link.Replace('\\', '/'), picture.Svg!.Replace('\\', '/'), StringComparison.Ordinal);
            Assert.Empty(picture.Diagnostics);
            if (strict)
            {
                Assert.Equal(ErrorCodes.UnsupportedFeature, Assert.Throws<ViewerException>(() => RenderPixels(Composition(link), pixels, strict: true)).Code);
            }
            else
            {
                using var image = RenderPixels(Composition(link), pixels);
                Assert.Single(image.Diagnostics, note => note.Code == FolderImageResolver.UnresolvedCode);
                Assert.DoesNotContain(image.Diagnostics, note => note.Code == FolderImageResolver.AccessDeniedCode);
            }

            Assert.False(AllowedAnOutsideAccess(flatten), $"the flatten allowed an access for {link}");
            Assert.False(AllowedAnOutsideAccess(pixels), $"the render allowed an access for {link}");
        }
    }

    /// <summary>
    ///     Test that a file inside the roots is read when it is named by its rooted path or as a <c>file:</c> path, as well
    ///     as by a relative link, on both routes, without a note.
    /// </summary>
    /// <param name="mode">The link mode of the scope.</param>
    [Theory]
    [InlineData(LinkMode.Within)]
    [InlineData(LinkMode.Block)]
    public void CanvasNetViewer_Render_ARootedOrFilePathInsideTheRoots_IsRead(LinkMode mode)
    {
        // Arrange
        using var folder = new ViewerTestFolder();
        folder.WriteBytes("docs/inside.png", PictureFixtures.Png());
        var inside = folder.Combine("docs/inside.png").Replace('\\', '/');
        using var scope = Scope.Contained(folder.Path, [folder.Combine("docs")], mode);

        foreach (var link in new[] { "inside.png", inside, "file:///" + inside.TrimStart('/') })
        {
            // Act
            using var picture = Render(Composition(link), scope);
            using var image = RenderPixels(Composition(link), scope);

            // Assert
            Assert.Empty(picture.Diagnostics);
            Assert.Contains(PngData, picture.Svg, StringComparison.Ordinal);
            Assert.Empty(image.Diagnostics);
        }
    }

    /// <summary>
    ///     Test that the layers of an overlay keep their own refusals: with <see cref="MemoryResources"/> on top a file of the
    ///     memory and a file inside the roots are embedded, and a link above the roots and a rooted path outside them (which
    ///     the memory declares are not its to judge) are refused by the scope below.
    /// </summary>
    /// <param name="mode">The link mode of the scope.</param>
    [Theory]
    [InlineData(LinkMode.Within)]
    [InlineData(LinkMode.Block)]
    public void CanvasNetViewer_RenderPicture_MemoryOverAScope_ServesItsFilesAndTheScopeRefusesTheRest(LinkMode mode)
    {
        // Arrange
        using var folder = new ViewerTestFolder();
        folder.WriteBytes("docs/inside.png", PictureFixtures.Png());
        folder.WriteBytes("secret/outside.png", PictureFixtures.Png());
        var outside = folder.Combine("secret/outside.png").Replace('\\', '/');
        using var scope = Scope.Contained(folder.Path, [folder.Combine("docs")], mode);
        var memory = new MemoryResources().Add("docs/memory.png", PictureFixtures.Png());
        var layered = memory.Overlay(scope).Recording();
        var svg = Open
                  + "<image x=\"0\" y=\"0\" width=\"20\" height=\"20\" href=\"memory.png\"/>"
                  + "<image x=\"20\" y=\"0\" width=\"20\" height=\"20\" href=\"inside.png\"/>"
                  + "<image x=\"40\" y=\"0\" width=\"20\" height=\"20\" href=\"../secret/outside.png\"/>"
                  + $"<image x=\"60\" y=\"0\" width=\"20\" height=\"20\" href=\"{outside}\"/></svg>";

        // Act
        using var picture = Render(svg, layered);

        // Assert: two pictures are embedded, the two refusals are the scope's, and nothing outside the roots was allowed
        Assert.Equal(2, picture.Svg!.Split(PngData).Length - 1);
        Assert.Equal(2, picture.Diagnostics.Count(note => note.Code == FolderImageResolver.AccessDeniedCode));
        Assert.False(AllowedAnOutsideAccess(layered));
    }

    /// <summary>
    ///     Test that a refusal of a scope on top of an overlay is final: <c>Escapes</c> from a scope is a refusal and not a
    ///     declaration that the layer below may judge, so a file of the memory below is not reached through it, while a file
    ///     that the scope does not have is served by the memory below.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_ScopeOverMemory_ItsRefusalsAreFinal()
    {
        // Arrange: x.png is above the roots of the scope for a drawing in docs, and the memory holds it at the root
        using var folder = new ViewerTestFolder();
        folder.WriteBytes("docs/inside.png", PictureFixtures.Png());
        using var scope = Scope.Contained(folder.Path, [folder.Combine("docs")], LinkMode.Within);
        var memory = new MemoryResources().Add("x.png", PictureFixtures.Png()).Add("docs/only-memory.png", PictureFixtures.Png());
        var layered = scope.Overlay(memory).Recording();

        // Act
        using var above = Render(Composition("../x.png"), layered);
        using var below = Render(Composition("only-memory.png"), layered);
        using var inside = Render(Composition("inside.png"), layered);

        // Assert: the refusal of the scope stands, the miss of the scope falls to the memory, the file inside is the scope's
        Assert.Contains(above.Diagnostics, note => note.Code == FolderImageResolver.AccessDeniedCode);
        Assert.DoesNotContain(PngData, above.Svg, StringComparison.Ordinal);
        Assert.Empty(below.Diagnostics);
        Assert.Contains(PngData, below.Svg, StringComparison.Ordinal);
        Assert.Empty(inside.Diagnostics);
    }
}
