using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.MathMl;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Viewer.Tests;

/// <summary>
///     Unit tests that a TeX math file (<c>.tex</c>) is drawn by every route of <see cref="CanvasNetViewer"/> that takes a
///     file by name: <c>Render</c> by path, by stream and name and by stream and location, <c>RenderPicture</c> and
///     <c>RenderSvg</c> in memory, and that <c>.tex</c> is still not an extension a document can link.
/// </summary>
public class CanvasNetViewerTexTests
{
    /// <summary>The text of an equation, without delimiters (a block equation).</summary>
    private const string Tex = "x = \\frac{-b \\pm \\sqrt{b^2 - 4ac}}{2a}";

    /// <summary>
    ///     Counts the pixels of a surface that are dark ink.
    /// </summary>
    /// <param name="surface">The surface.</param>
    /// <returns>The number of opaque pixels whose channels are all below 80.</returns>
    private static int CountInk(Surface surface) =>
        Enumerable.Range(0, surface.Height).Sum(y => Enumerable.Range(0, surface.Width).Count(x =>
            surface[x, y].A == 255 && surface[x, y].R < 80 && surface[x, y].G < 80 && surface[x, y].B < 80));

    /// <summary>
    ///     Test that <c>Render</c> of a stream draws a <c>.tex</c> file as the equation, by location and by name, and at the
    ///     size that the library measures for the same text.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_Render_TexStream_DrawsTheEquation()
    {
        // Arrange
        var measured = MathMlDocument.ParseTex(Tex, MathMlDisplay.Block).Measure(cancellationToken: TestContext.Current.CancellationToken);
        using var byLocationStream = PictureFixtures.Stream(PictureFixtures.Bytes(Tex));
        using var byNameStream = PictureFixtures.Stream(PictureFixtures.Bytes(Tex));

        // Act
        using var byLocation = CanvasNetViewer.Render(byLocationStream, ContentLocation.Parse("docs/eq.tex"));
        using var byName = CanvasNetViewer.Render(byNameStream, "EQ.TEX");

        // Assert
        foreach (var image in new[] { byLocation, byName })
        {
            Assert.Equal("mathml", image.Format);
            Assert.Equal((measured.Width, measured.Height), (image.Surface.Width, image.Surface.Height));
            Assert.True(CountInk(image.Surface) > 50, "The equation is blank.");
            Assert.Empty(image.Diagnostics);
        }
    }

    /// <summary>
    ///     Test that <c>Render</c> of a path draws a <c>.tex</c> file.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_Render_TexPath_DrawsTheEquation()
    {
        // Arrange
        using var directory = new TempDirectory();
        var path = FixtureFactory.WriteText(directory.Path, "eq.tex", Tex);

        // Act
        using var image = CanvasNetViewer.Render(path);

        // Assert
        Assert.Equal("mathml", image.Format);
        Assert.True(CountInk(image.Surface) > 50, "The equation is blank.");
    }

    /// <summary>
    ///     Test that <c>RenderPicture</c> of a <c>.tex</c> file is a vector picture whose text stays text and whose size is
    ///     that of the pixels of <c>Render</c>, by location and by name, and that the delimiters set the display mode.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_TexStream_IsAVectorPictureOfTheRenderSize()
    {
        // Arrange
        using var renderStream = PictureFixtures.Stream(PictureFixtures.Bytes(Tex));
        using var byLocationStream = PictureFixtures.Stream(PictureFixtures.Bytes(Tex));
        using var byNameStream = PictureFixtures.Stream(PictureFixtures.Bytes(Tex));
        using var inlineStream = PictureFixtures.Stream(PictureFixtures.Bytes("$" + Tex + "$"));
        using var image = CanvasNetViewer.Render(renderStream, "eq.tex");

        // Act
        using var byLocation = CanvasNetViewer.RenderPicture(byLocationStream, ContentLocation.Parse("docs/eq.tex"));
        using var byName = CanvasNetViewer.RenderPicture(byNameStream, "eq.tex");
        using var inlineEquation = CanvasNetViewer.RenderPicture(inlineStream, "eq.tex");

        // Assert
        foreach (var picture in new[] { byLocation, byName })
        {
            Assert.Equal(ViewerPictureKind.Vector, picture.Kind);
            Assert.Equal("mathml", picture.Format);
            Assert.Equal((image.Surface.Width, image.Surface.Height), (picture.Width, picture.Height));
            Assert.Contains("<svg", picture.Svg, StringComparison.Ordinal);
            Assert.Contains("<text", picture.Svg, StringComparison.Ordinal);
        }

        Assert.NotEqual(byName.Height, inlineEquation.Height);
    }

    /// <summary>
    ///     Test that <c>RenderSvg</c> writes a <c>.tex</c> file as SVG text, by location and by name.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderSvg_TexStream_WritesTheEquationAsSvg()
    {
        // Arrange
        using var byLocationStream = PictureFixtures.Stream(PictureFixtures.Bytes(Tex));
        using var byNameStream = PictureFixtures.Stream(PictureFixtures.Bytes(Tex));

        // Act
        var byLocation = CanvasNetViewer.RenderSvg(byLocationStream, ContentLocation.Parse("docs/eq.tex"));
        var byName = CanvasNetViewer.RenderSvg(byNameStream, "eq.tex");

        // Assert
        Assert.Equal(byLocation.Text, byName.Text);
        Assert.Contains("<svg", byName.Text, StringComparison.Ordinal);
        Assert.Contains("<text", byName.Text, StringComparison.Ordinal);
        Assert.Equal("mathml", byName.Format);
    }

    /// <summary>
    ///     Test that a TeX file that is not valid UTF-8 and a TeX file with a syntax error are the same <c>mathml-error</c>
    ///     on the three routes that take a stream, and not an unsupported format.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_TexStream_MalformedText_IsAMathMlErrorOnEveryRoute()
    {
        // Arrange
        byte[] invalid = [.. "x = "u8, 0xC3, 0x28];
        var broken = PictureFixtures.Bytes("x + \\frac{a}{b");

        // Act
        var errors = new[]
        {
            Assert.Throws<ViewerException>(() => { using var s = PictureFixtures.Stream(invalid); CanvasNetViewer.Render(s, "bad.tex").Dispose(); }),
            Assert.Throws<ViewerException>(() => { using var s = PictureFixtures.Stream(invalid); CanvasNetViewer.RenderPicture(s, "bad.tex").Dispose(); }),
            Assert.Throws<ViewerException>(() => { using var s = PictureFixtures.Stream(invalid); CanvasNetViewer.RenderSvg(s, "bad.tex"); }),
            Assert.Throws<ViewerException>(() => { using var s = PictureFixtures.Stream(broken); CanvasNetViewer.Render(s, "bad.tex").Dispose(); }),
            Assert.Throws<ViewerException>(() => { using var s = PictureFixtures.Stream(broken); CanvasNetViewer.RenderSvg(s, "bad.tex"); }),
        };

        // Assert
        Assert.All(errors, error => Assert.Equal(ErrorCodes.MathMlError, error.Code));
        Assert.Equal(MathMlDiagnosticCodes.SyntaxError, errors[0].DetailCode);
        Assert.Equal(MathMlDiagnosticCodes.TexSyntaxError, errors[3].DetailCode);
    }

    /// <summary>
    ///     Test that <c>.tex</c> is not a linkable image extension: it is not one of <see cref="CanvasNetViewer.Extensions"/>,
    ///     not claimed by the resolver of an embedding render, and a link to a <c>.tex</c> file in an SVG drawing is left as written.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_TexExtension_IsNotLinkable()
    {
        // Arrange
        using var directory = new TempDirectory();
        FixtureFactory.WriteText(directory.Path, "eq.tex", Tex);
        var resolver = CanvasNetViewer.CreateImageResolver(directory.Path);
        const string drawing = "<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink' width='40' height='20'>"
            + "<image href='eq.tex' width='40' height='20'/></svg>";
        using var stream = PictureFixtures.Stream(PictureFixtures.Bytes(drawing));
        var resources = new MemoryResources().Add("eq.tex", Tex);

        // Act
        using var picture = CanvasNetViewer.RenderPicture(stream, ContentLocation.Parse("d.svg"), new ViewerRenderOptions { Resources = resources });

        // Assert
        Assert.DoesNotContain(".tex", CanvasNetViewer.Extensions);
        Assert.DoesNotContain(".tex", resolver.Extensions);
        Assert.Contains("eq.tex", picture.Svg, StringComparison.Ordinal);
        Assert.DoesNotContain("<text", picture.Svg, StringComparison.Ordinal);
    }
}
