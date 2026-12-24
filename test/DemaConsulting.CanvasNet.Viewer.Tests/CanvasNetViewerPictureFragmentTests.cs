using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Viewer.Imaging;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Viewer.Tests;

/// <summary>
///     Unit tests for the fragment and the attributes of a render in memory
///     (<see cref="ViewerRenderOptions.Fragment"/>, <see cref="ViewerRenderOptions.Attributes"/>,
///     <see cref="ViewerRenderOptions.Scale"/> and the typed options): the <c>#page=2</c> form, the Pandoc <c>{page=2}</c>
///     form and the attribute list give the same picture, the precedence is typed, then attributes, then fragment, and
///     the notes and errors of a link apply.
/// </summary>
public class CanvasNetViewerPictureFragmentTests
{
    /// <summary>
    ///     Renders bytes as a picture.
    /// </summary>
    /// <param name="name">The name of the file.</param>
    /// <param name="bytes">The bytes.</param>
    /// <param name="options">The options.</param>
    /// <returns>The picture.</returns>
    private static ViewerPicture Picture(string name, byte[] bytes, ViewerRenderOptions? options = null) =>
        CanvasNetViewer.RenderPicture(PictureFixtures.Stream(bytes), ContentLocation.Parse(name), options);

    /// <summary>
    ///     Creates one attribute.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="value">The value.</param>
    /// <returns>The pair.</returns>
    private static KeyValuePair<string, string> Attribute(string name, string value) => new(name, value);

    /// <summary>
    ///     Test that the page of a PDF is chosen the same way by a <c>#</c> fragment, the Pandoc brace form and the
    ///     attribute list, that each gives the second page (not the first), and that a slide is chosen by <c>slide</c>.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_PageByFragmentBraceFormAndAttributes_IsTheSame()
    {
        // Arrange
        var pdf = FixtureFactory.CreatePdf();

        // Act
        using var first = Picture("docs/r.pdf", pdf);
        using var hash = Picture("docs/r.pdf", pdf, new ViewerRenderOptions { Fragment = "page=2" });
        using var hashWithMark = Picture("docs/r.pdf", pdf, new ViewerRenderOptions { Fragment = "#page=2" });
        using var brace = Picture("docs/r.pdf", pdf, new ViewerRenderOptions { Fragment = "{page=2}" });
        using var attributes = Picture("docs/r.pdf", pdf, new ViewerRenderOptions { Attributes = [Attribute("page", "2")] });
        using var typed = Picture("docs/r.pdf", pdf, new ViewerRenderOptions { Page = 2 });
        using var slide = Picture("docs/d.pptx", FixtureFactory.CreatePptx(), new ViewerRenderOptions { Fragment = "slide=2" });

        // Assert
        Assert.Equal((1, 2), (first.Page, first.PageCount));
        var expected = PictureFixtures.PixelBytes(typed.Surface!);
        foreach (var other in new[] { hash, hashWithMark, brace, attributes })
        {
            Assert.Equal(2, other.Page);
            Assert.Equal(expected, PictureFixtures.PixelBytes(other.Surface!));
        }

        Assert.NotEqual(PictureFixtures.PixelBytes(first.Surface!), expected);
        Assert.Equal(2, slide.Page);
    }

    /// <summary>
    ///     Test the precedence: the typed option is the lowest, an attribute replaces it, and the fragment replaces both.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_Precedence_TypedThenAttributesThenFragment()
    {
        // Arrange
        var pdf = FixtureFactory.CreatePdf();

        // Act
        using var attributeOverTyped = Picture("r.pdf", pdf, new ViewerRenderOptions { Page = 1, Attributes = [Attribute("page", "2")] });
        using var fragmentOverAttribute = Picture("r.pdf", pdf, new ViewerRenderOptions { Attributes = [Attribute("page", "1")], Fragment = "page=2" });
        using var braceOverAttribute = Picture("r.pdf", pdf, new ViewerRenderOptions { Attributes = [Attribute("page", "1")], Fragment = "{page=2}" });
        using var typedOnly = Picture("r.pdf", pdf, new ViewerRenderOptions { Page = 2 });

        // Assert
        Assert.Equal([2, 2, 2, 2], new[] { attributeOverTyped.Page, fragmentOverAttribute.Page, braceOverAttribute.Page, typedOnly.Page });
        Assert.DoesNotContain(fragmentOverAttribute.Diagnostics, note => note.Code == FolderImageResolver.FragmentDuplicateParameterCode);
    }

    /// <summary>
    ///     Test that a Mermaid theme and a MathML display mode come out the same from the typed option, the attribute and the
    ///     fragment (also percent-encoded), and differ from the default.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_ThemeAndDisplay_ByEveryRoute()
    {
        // Arrange
        var mermaid = PictureFixtures.Bytes(PictureFixtures.Mermaid);
        var equation = PictureFixtures.Bytes(PictureFixtures.MathMl);

        // Act
        using var plain = Picture("a.mmd", mermaid);
        using var typed = Picture("a.mmd", mermaid, new ViewerRenderOptions { Mermaid = new DiagramOptions { Theme = "dark" } });
        using var fragment = Picture("a.mmd", mermaid, new ViewerRenderOptions { Fragment = "theme=dark" });
        using var encoded = Picture("a.mmd", mermaid, new ViewerRenderOptions { Fragment = "theme=%64ark" });
        using var attribute = Picture("a.mmd", mermaid, new ViewerRenderOptions { Attributes = [Attribute("THEME", "dark")] });
        using var block = Picture("e.mml", equation);
        using var inlineTyped = Picture("e.mml", equation, new ViewerRenderOptions { MathMl = new EquationOptions { Display = DemaConsulting.CanvasNet.MathMl.MathMlDisplay.Inline } });
        using var inlineFragment = Picture("e.mml", equation, new ViewerRenderOptions { Fragment = "{display=inline}" });

        // Assert
        Assert.NotEqual(plain.Svg, typed.Svg);
        Assert.All(new[] { fragment, encoded, attribute }, picture => Assert.Equal(typed.Svg, picture.Svg));
        Assert.NotEqual(block.Svg, inlineTyped.Svg);
        Assert.Equal(inlineTyped.Svg, inlineFragment.Svg);
    }

    /// <summary>
    ///     Test that a model variable and a view come out the same from <c>def.</c>, <c>define-</c> and the typed options,
    ///     and that the view of a fragment replaces the default.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_ModelVariableAndView_ByEveryRoute()
    {
        // Arrange
        var model = PictureFixtures.Bytes("width = 5;\ncube([width, 5, 5]);\n");

        // Act
        using var plain = Picture("m.scad", model);
        using var hash = Picture("m.scad", model, new ViewerRenderOptions { Fragment = "def.width=20" });
        using var brace = Picture("m.scad", model, new ViewerRenderOptions { Fragment = "{define-width=20}" });
        using var attribute = Picture("m.scad", model, new ViewerRenderOptions { Attributes = [Attribute("define-width", "20")] });
        using var front = Picture("m.scad", model, new ViewerRenderOptions { Fragment = "view=front" });
        using var frontAttribute = Picture("m.scad", model, new ViewerRenderOptions { Attributes = [Attribute("view", "front")] });

        // Assert
        Assert.NotEqual(PictureFixtures.PixelBytes(plain.Surface!), PictureFixtures.PixelBytes(hash.Surface!));
        Assert.Equal(PictureFixtures.PixelBytes(hash.Surface!), PictureFixtures.PixelBytes(brace.Surface!));
        Assert.Equal(PictureFixtures.PixelBytes(hash.Surface!), PictureFixtures.PixelBytes(attribute.Surface!));
        Assert.Equal(PictureFixtures.PixelBytes(front.Surface!), PictureFixtures.PixelBytes(frontAttribute.Surface!));
        Assert.NotEqual(PictureFixtures.PixelBytes(plain.Surface!), PictureFixtures.PixelBytes(front.Surface!));
    }

    /// <summary>
    ///     Test the size attributes: <c>scale</c> multiplies the natural size of a vector and of a pixel source, <c>size</c>
    ///     sets the box, <c>background</c> changes a vector picture, and the typed options agree with the attributes.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_ScaleSizeAndBackground_ByAttributesAndTypedOptions()
    {
        // Arrange
        var mermaid = PictureFixtures.Bytes(PictureFixtures.Mermaid);
        var pdf = FixtureFactory.CreatePdf();

        // Act
        using var natural = Picture("a.mmd", mermaid);
        using var doubled = Picture("a.mmd", mermaid, new ViewerRenderOptions { Attributes = [Attribute("scale", "2")] });
        using var doubledTyped = Picture("a.mmd", mermaid, new ViewerRenderOptions { Scale = 2 });
        using var width = Picture("a.mmd", mermaid, new ViewerRenderOptions { Attributes = [Attribute("size", "400x400")] });
        using var background = Picture("a.mmd", mermaid, new ViewerRenderOptions { Attributes = [Attribute("background", "white")] });
        using var pdfNatural = Picture("r.pdf", pdf);
        using var pdfScaled = Picture("r.pdf", pdf, new ViewerRenderOptions { Attributes = [Attribute("scale", "0.5")] });
        using var pdfDpi = Picture("r.pdf", pdf, new ViewerRenderOptions { Attributes = [Attribute("dpi", "192")] });

        // Assert
        Assert.InRange(doubled.Width, (natural.Width * 2) - 1, (natural.Width * 2) + 1);
        Assert.Equal(doubledTyped.Svg, doubled.Svg);
        Assert.True(width.Width <= 400 && width.Height <= 400 && (width.Width == 400 || width.Height == 400));
        Assert.NotEqual(natural.Svg, background.Svg);
        Assert.Equal(pdfNatural.Width / 2.0, pdfScaled.Width, 1.0);
        Assert.Equal(pdfNatural.Width * 2, pdfDpi.Width);
    }

    /// <summary>
    ///     Test the errors and notes: a page the file lacks, an unusable value, a fragment over its limit, an unclosed brace,
    ///     <c>size</c> with <c>scale</c>, and an unusable attribute value are coded errors; an unknown and a repeated
    ///     parameter are warnings.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_FragmentProblems_AreCodedErrorsAndWarnings()
    {
        // Arrange
        var pdf = FixtureFactory.CreatePdf();
        var mermaid = PictureFixtures.Bytes(PictureFixtures.Mermaid);

        // Act
        var range = Assert.Throws<ViewerException>(() => Picture("r.pdf", pdf, new ViewerRenderOptions { Fragment = "page=9" }));
        var invalid = Assert.Throws<ViewerException>(() => Picture("r.pdf", pdf, new ViewerRenderOptions { Fragment = "page=abc" }));
        var theme = Assert.Throws<ViewerException>(() => Picture("a.mmd", mermaid, new ViewerRenderOptions { Fragment = "theme=nope" }));
        var tooLong = Assert.Throws<ViewerException>(() => Picture("a.mmd", mermaid, new ViewerRenderOptions { Fragment = "theme=" + new string('x', 3000) }));
        var unclosed = Assert.Throws<ViewerException>(() => Picture("r.pdf", pdf, new ViewerRenderOptions { Fragment = "{page=2" }));
        var conflict = Assert.Throws<ViewerException>(() => Picture("a.mmd", mermaid, new ViewerRenderOptions { Attributes = [Attribute("size", "10x10"), Attribute("scale", "2")] }));
        var badColor = Assert.Throws<ViewerException>(() => Picture("a.mmd", mermaid, new ViewerRenderOptions { Attributes = [Attribute("background", "not-a-color")] }));
        using var unknown = Picture("r.pdf", pdf, new ViewerRenderOptions { Fragment = "bogus=1" });
        using var duplicate = Picture("r.pdf", pdf, new ViewerRenderOptions { Fragment = "page=1&page=2" });
        using var unknownAttribute = Picture("a.mmd", mermaid, new ViewerRenderOptions { Attributes = [Attribute("bogus", "1")] });

        // Assert
        Assert.Equal(ErrorCodes.PageOutOfRange, range.Code);
        Assert.Equal(ErrorCodes.ImageFragmentInvalid, invalid.Code);
        Assert.Equal(ErrorCodes.ImageFragmentInvalid, theme.Code);
        Assert.Equal(ErrorCodes.ImageFragmentInvalid, tooLong.Code);
        Assert.Equal(ErrorCodes.ImageFragmentInvalid, unclosed.Code);
        Assert.Equal(ErrorCodes.UsageError, conflict.Code);
        Assert.Equal(ErrorCodes.UsageError, badColor.Code);
        Assert.Contains(unknown.Diagnostics, note => note.Code == FolderImageResolver.FragmentUnknownParameterCode);
        Assert.Contains(duplicate.Diagnostics, note => note.Code == FolderImageResolver.FragmentDuplicateParameterCode);
        Assert.Equal(2, duplicate.Page);
        Assert.Contains(unknownAttribute.Diagnostics, note => note.Code == FolderImageResolver.FragmentUnknownParameterCode);
    }

    /// <summary>
    ///     Test that the fragment is read for every format: a parameter no format uses is the unknown-parameter warning
    ///     whatever the source, vector or pixels.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_FragmentOnEveryFormat_UnknownParameterIsReported()
    {
        foreach (var (name, bytes, _) in PictureFixtures.EveryFormat())
        {
            // Act
            using var picture = Picture(name, bytes, new ViewerRenderOptions { Fragment = "bogus=1" });

            // Assert
            Assert.Contains(picture.Diagnostics, note => note.Code == FolderImageResolver.FragmentUnknownParameterCode);
        }
    }

    /// <summary>
    ///     Test the mapper directly: the names of the attributes, the canonical text of the fragment, the order, the typed
    ///     members it sets, and the percent-encoding of the values.
    /// </summary>
    [Fact]
    public void SourceLoader_ResolvePictureSettings_MapsAttributesToOneFragmentAndTypedOptions()
    {
        // Arrange
        var options = new ViewerRenderOptions
        {
            Attributes =
            [
                Attribute("Page", "2"),
                Attribute("define-name", "a b&c"),
                Attribute("param-x", "1"),
                Attribute("dpi", "150"),
                Attribute("scale", "1.5"),
            ],
            Fragment = "{view=top page=3 .class #id}",
            Width = 100,
        };

        // Act
        var mapped = SourceLoader.ResolvePictureSettings(options);

        // Assert: the brace form wins over the list, a class and an id are not attributes, the scale replaces the typed width
        Assert.Equal("page=3&def.name=a%20b%26c&param.x=1&view=top", mapped.Fragment);
        Assert.Equal(150, mapped.Options.Dpi);
        Assert.Equal(1.5, mapped.Options.Scale);
        Assert.Null(mapped.Options.Width);
        Assert.Empty(mapped.Notes);
    }

    /// <summary>
    ///     Test that a <c>#</c> fragment is passed on as written, after the attributes, and drops an attribute it sets itself.
    /// </summary>
    [Fact]
    public void SourceLoader_ResolvePictureSettings_HashFragmentWinsAndIsNotReinterpreted()
    {
        // Arrange
        var options = new ViewerRenderOptions { Attributes = [Attribute("page", "1"), Attribute("view", "front")], Fragment = "#PAGE=2&def.a=%26" };

        // Act
        var mapped = SourceLoader.ResolvePictureSettings(options);

        // Assert
        Assert.Equal("view=front&PAGE=2&def.a=%26", mapped.Fragment);
    }
}
