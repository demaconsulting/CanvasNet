using DemaConsulting.CanvasNet.Viewer.Imaging;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Viewer.Tests;

/// <summary>
///     Unit tests that the macro-enabled Visio extension <c>.vsdm</c> is an alias of <c>.vsdx</c>: it is listed, detected,
///     drawn from a file, from memory and as a picture linked by an SVG drawing, exactly like a <c>.vsdx</c> file.
/// </summary>
public class CanvasNetViewerVsdmTests
{
    /// <summary>
    ///     Test that the alias is listed among the extensions the viewer draws and in the extension table of the loader.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_Extensions_ListVsdmBesideVsdx()
    {
        // Assert
        Assert.Contains(".vsdm", CanvasNetViewer.Extensions);
        Assert.Contains(".vsdx", CanvasNetViewer.Extensions);
        Assert.Equal(SourceKind.Vsdx, SourceLoader.ExtensionKinds[".vsdm"]);
        Assert.Equal(SourceKind.Vsdx, SourceLoader.ExtensionKinds[".VSDM"]);
    }

    /// <summary>
    ///     Test that a file named <c>.vsdm</c> is detected as a Visio drawing and rendered as one, with the same size as the
    ///     same bytes named <c>.vsdx</c>.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_Render_VsdmFile_IsRenderedAsVisio()
    {
        // Arrange
        using var folder = new ViewerTestFolder();
        var bytes = FixtureFactory.CreateVsdx();
        var vsdm = folder.WriteBytes("plan.vsdm", bytes);
        var vsdx = folder.WriteBytes("plan.vsdx", bytes);

        // Act
        var kind = SourceLoader.Detect(vsdm);
        using var fromVsdm = CanvasNetViewer.Render(vsdm);
        using var fromVsdx = CanvasNetViewer.Render(vsdx);

        // Assert
        Assert.Equal(SourceKind.Vsdx, kind);
        Assert.Equal("vsdx", fromVsdm.Format);
        Assert.Equal((fromVsdx.Surface.Width, fromVsdx.Surface.Height), (fromVsdm.Surface.Width, fromVsdm.Surface.Height));
    }

    /// <summary>
    ///     Test that bytes named <c>.vsdm</c> render from memory as pixels of the format <c>vsdx</c>.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_VsdmName_IsPixelsOfVisio()
    {
        // Arrange
        var bytes = FixtureFactory.CreateVsdx();

        // Act
        using var asVsdm = CanvasNetViewer.RenderPicture(PictureFixtures.Stream(bytes), ContentLocation.Parse("docs/plan.vsdm"));
        using var asVsdx = CanvasNetViewer.RenderPicture(PictureFixtures.Stream(bytes), ContentLocation.Parse("docs/plan.vsdx"));

        // Assert
        Assert.Equal(ViewerPictureKind.Pixels, asVsdm.Kind);
        Assert.Equal("vsdx", asVsdm.Format);
        Assert.Equal((asVsdx.Width, asVsdx.Height), (asVsdm.Width, asVsdm.Height));
    }

    /// <summary>
    ///     Test that an SVG composition that links a <c>.vsdm</c> file embeds the page as a PNG picture.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_SvgLinkingVsdm_EmbedsThePage()
    {
        // Arrange
        var resources = new MemoryResources().Add("docs/plan.vsdm", FixtureFactory.CreateVsdx());
        var svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" width=\"80\" height=\"60\">"
                  + "<image width=\"80\" height=\"60\" href=\"plan.vsdm#page=1\"/></svg>";

        // Act
        using var picture = CanvasNetViewer.RenderPicture(
            PictureFixtures.Stream(PictureFixtures.Bytes(svg)),
            ContentLocation.Parse("docs/figure.svg"),
            new ViewerRenderOptions { Resources = resources });

        // Assert
        Assert.Equal(ViewerPictureKind.Vector, picture.Kind);
        Assert.Empty(picture.Diagnostics);
        Assert.Contains("data:image/png;base64,", picture.Svg, StringComparison.Ordinal);
        Assert.DoesNotContain("plan.vsdm", picture.Svg, StringComparison.Ordinal);
    }
}
