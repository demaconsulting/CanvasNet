using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Viewer.Tests;

/// <summary>
///     Unit tests that <see cref="CanvasNetViewer.RenderPicture(Stream, ContentLocation, ViewerRenderOptions?)"/> and
///     <see cref="CanvasNetViewer.RenderSvg(Stream, ContentLocation, ViewerRenderOptions?)"/> flatten an SVG composition in
///     memory: every picture it links is read through the resolver relative to the file that holds the link, a picture of a
///     kind that can be written as SVG is spliced as vector graphics, every other picture is embedded as a PNG picture, a
///     link the resolver refuses is not read and is reported, and the result is deterministic.
/// </summary>
public class CanvasNetViewerPictureCompositionTests
{
    /// <summary>The prefix of an embedded PNG picture.</summary>
    private const string PngData = "data:image/png;base64,";

    /// <summary>The root element of a composition with the link namespace declared.</summary>
    private const string Open = "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" width=\"400\" height=\"300\">";

    /// <summary>
    ///     Makes the resources that hold a file of every linkable kind beside a composition in <c>docs/figures</c>.
    /// </summary>
    /// <returns>The resources.</returns>
    private static MemoryResources EveryKind() =>
        new MemoryResources()
            .Add("docs/figures/flow.mmd", PictureFixtures.Mermaid)
            .Add("docs/figures/seq.puml", PictureFixtures.PlantUml)
            .Add("docs/figures/eq.mml", PictureFixtures.MathMl)
            .Add("docs/figures/chart.vl.json", FixtureFactory.TwoBarChart)
            .Add("docs/figures/report.pdf", FixtureFactory.CreatePdf())
            .Add("docs/figures/deck.pptx", FixtureFactory.CreatePptx())
            .Add("docs/figures/plan.vsdx", FixtureFactory.CreateVsdx())
            .Add("docs/figures/part.scad", "cube(10);\n")
            .Add("docs/figures/img/photo.png", PictureFixtures.Png());

    /// <summary>
    ///     Writes a composition that places one picture for each link.
    /// </summary>
    /// <param name="links">The links, each placed in its own box.</param>
    /// <returns>The text of the drawing.</returns>
    private static string Composition(params string[] links) =>
        Open + string.Concat(links.Select((link, index) =>
            $"<image x=\"{index * 50}\" y=\"{index * 10}\" width=\"48\" height=\"48\" href=\"{link}\"/>")) + "</svg>";

    /// <summary>
    ///     Renders a composition from memory.
    /// </summary>
    /// <param name="svg">The text of the drawing.</param>
    /// <param name="resources">The resolver of the links.</param>
    /// <param name="location">The location of the drawing.</param>
    /// <param name="options">The options, or <see langword="null"/> for the resolver only.</param>
    /// <returns>The picture.</returns>
    private static ViewerPicture Render(string svg, IResourceResolver resources, string location = "docs/figures/figure.svg", ViewerRenderOptions? options = null) =>
        CanvasNetViewer.RenderPicture(
            PictureFixtures.Stream(PictureFixtures.Bytes(svg)),
            ContentLocation.Parse(location),
            (options ?? new ViewerRenderOptions()) with { Resources = resources });

    /// <summary>
    ///     Test that a composition that links a file of every kind is a vector picture: the diagrams, the chart and the
    ///     equation are spliced as vector graphics with their text kept, the document pages, the model and the photograph
    ///     are PNG pictures, and no link is left.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_SvgCompositionOfEveryKind_IsVectorWithMixedPictures()
    {
        // Arrange
        var recording = EveryKind().Recording();
        var svg = Composition(
            "flow.mmd", "seq.puml", "eq.mml", "chart.vl.json", "report.pdf#page=1", "deck.pptx", "plan.vsdx", "part.scad", "img/photo.png");

        // Act
        using var picture = Render(svg, recording);

        // Assert: vector, with the vector kinds spliced and the pixel kinds embedded
        Assert.Equal(ViewerPictureKind.Vector, picture.Kind);
        Assert.Equal("svg", picture.Format);
        Assert.Null(picture.Surface);
        Assert.Equal((400, 300), (picture.Width, picture.Height));
        Assert.Contains("<text", picture.Svg, StringComparison.Ordinal);
        Assert.Contains("cnv1-", picture.Svg, StringComparison.Ordinal);
        Assert.True(picture.Svg!.Split(PngData).Length - 1 >= 5, "a PDF page, a slide, a Visio page, a model and the photograph are PNG pictures");
        foreach (var link in new[] { "flow.mmd", "seq.puml", "eq.mml", "chart.vl.json", "report.pdf", "deck.pptx", "plan.vsdx", "part.scad", "photo.png" })
        {
            Assert.DoesNotContain(link, picture.Svg, StringComparison.Ordinal);
        }

        Assert.DoesNotContain(Path.GetTempPath(), picture.Svg, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(picture.Diagnostics);
        Assert.All(recording.Accesses, access => Assert.True(access.Decision.IsAllowed));
        Assert.Contains(recording.Accesses, access => access.Location?.Path == "docs/figures/img/photo.png");
    }

    /// <summary>
    ///     Test that <c>RenderSvg</c> of a composition gives the same text, size and format as <c>RenderPicture</c> instead of
    ///     refusing the format.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderSvg_SvgComposition_GivesTheFlattenedText()
    {
        // Arrange
        var resources = EveryKind();
        var svg = Composition("flow.mmd", "img/photo.png");

        // Act
        var result = CanvasNetViewer.RenderSvg(PictureFixtures.Stream(PictureFixtures.Bytes(svg)), ContentLocation.Parse("docs/figures/figure.svg"), new ViewerRenderOptions { Resources = resources });
        using var picture = Render(svg, resources);

        // Assert
        Assert.Equal("svg", result.Format);
        Assert.Equal(picture.Svg, result.Text);
        Assert.Equal((picture.Width, picture.Height), (result.Width, result.Height));
        Assert.DoesNotContain("flow.mmd", result.Text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that a drawing without any link is returned as the drawing itself, vector, at its own size.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_SvgWithoutLinks_IsVectorAtItsOwnSize()
    {
        // Act
        using var picture = CanvasNetViewer.RenderPicture(PictureFixtures.Stream(PictureFixtures.Bytes(PictureFixtures.Svg)), "drawing.svg");

        // Assert
        Assert.Equal(ViewerPictureKind.Vector, picture.Kind);
        Assert.Equal((40, 20), (picture.Width, picture.Height));
        Assert.Contains("<rect", picture.Svg, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that a nested drawing is spliced and resolves its own links relative to itself, not to the drawing that links
    ///     it, at any depth.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_NestedSvg_ResolvesLinksRelativeToItself()
    {
        // Arrange: outer -> inner/middle.svg -> deep/leaf.svg -> flow.mmd and its own photo, each in its own folder
        var resources = new MemoryResources()
            .Add("docs/inner/middle.svg", Composition("deep/leaf.svg", "shot.png"))
            .Add("docs/inner/shot.png", PictureFixtures.Png())
            .Add("docs/inner/deep/leaf.svg", Composition("flow.mmd"))
            .Add("docs/inner/deep/flow.mmd", PictureFixtures.Mermaid);
        var recording = resources.Recording();

        // Act
        using var picture = Render(Composition("inner/middle.svg"), recording, "docs/outer.svg");

        // Assert: every link was found where its own file is, the diagram is vector and the photograph embedded
        Assert.Equal(ViewerPictureKind.Vector, picture.Kind);
        Assert.Empty(picture.Diagnostics);
        Assert.Contains("<text", picture.Svg, StringComparison.Ordinal);
        Assert.Contains("data:image/png", picture.Svg, StringComparison.Ordinal);
        foreach (var link in new[] { "middle.svg", "leaf.svg", "flow.mmd", "shot.png" })
        {
            Assert.DoesNotContain(link, picture.Svg, StringComparison.Ordinal);
        }

        var allowed = recording.Accesses.Where(access => access.Decision.IsAllowed).Select(access => access.Location?.Path).ToHashSet();
        Assert.Contains("docs/inner/middle.svg", allowed);
        Assert.Contains("docs/inner/deep/leaf.svg", allowed);
        Assert.Contains("docs/inner/deep/flow.mmd", allowed);
        Assert.Contains("docs/inner/shot.png", allowed);
        Assert.DoesNotContain(recording.Accesses, access => access.Decision.IsAllowed && access.Location?.Path == "docs/shot.png");
    }

    /// <summary>
    ///     Test that a link to a file the resolver does not have is a warning, the link stays as written and the picture is
    ///     still vector.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_MissingLink_IsWarnedAndKept()
    {
        // Act
        using var picture = Render(Composition("missing.png", "flow.mmd"), EveryKind());

        // Assert
        Assert.Equal(ViewerPictureKind.Vector, picture.Kind);
        Assert.Contains("missing.png", picture.Svg, StringComparison.Ordinal);
        Assert.Contains(picture.Diagnostics, note => note.Code == FolderImageResolver.UnresolvedCode && note.Message.Contains("missing.png", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Test that a link to a file that only CanvasNet draws and that is missing is reported as an error under strict mode.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_MissingLinkWhenStrict_Throws()
    {
        // Act
        var thrown = Assert.Throws<ViewerException>(
            () => Render(Composition("missing.mmd"), EveryKind(), options: new ViewerRenderOptions { ThrowOnUnsupportedFeature = true }));

        // Assert
        Assert.Equal(ErrorCodes.UnsupportedFeature, thrown.Code);
        Assert.Contains("missing.mmd", thrown.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that a link to a broken file names both files and is an error with the code of the format.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_BrokenLinkedFile_NamesBothFiles()
    {
        // Arrange
        var resources = new MemoryResources().Add("docs/figures/bad.mmd", "this is not a mermaid diagram\n");

        // Act
        var thrown = Assert.Throws<ViewerException>(() => Render(Composition("bad.mmd"), resources));

        // Assert
        Assert.Equal(ErrorCodes.MermaidError, thrown.Code);
        Assert.Contains("docs/figures/figure.svg", thrown.Message, StringComparison.Ordinal);
        Assert.Contains("bad.mmd", thrown.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that over a confined scope in both link modes a link inside the roots is flattened and a link outside the
    ///     roots, a rooted path, a remote reference and a network path are not read, are reported with the wording of the
    ///     file route and stay as written, and the file outside the roots is never opened.
    /// </summary>
    /// <param name="mode">The link mode of the scope.</param>
    [Theory]
    [InlineData(LinkMode.Within)]
    [InlineData(LinkMode.Block)]
    public void CanvasNetViewer_RenderPicture_SvgCompositionOverScope_RefusesLinksOutsideTheRoots(LinkMode mode)
    {
        // Arrange: docs is the root, secret is beside it
        using var folder = new ViewerTestFolder();
        folder.WriteBytes("docs/inside.png", PictureFixtures.Png());
        folder.WriteBytes("secret/outside.png", PictureFixtures.Png());
        var outside = folder.Combine("secret/outside.png").Replace('\\', '/');
        using var scope = Scope.Contained(folder.Path, [folder.Combine("docs")], mode);
        var recording = scope.Recording();
        var svg = Composition("inside.png", "../secret/outside.png", outside, "https://example.com/x.png", "//server/share/x.png");

        // Act
        using var picture = Render(svg, recording, "docs/figure.svg");

        // Assert: the picture inside is embedded, the others are untouched, reported, and never read
        Assert.Equal(ViewerPictureKind.Vector, picture.Kind);
        Assert.DoesNotContain("inside.png", picture.Svg, StringComparison.Ordinal);
        Assert.Contains("../secret/outside.png", picture.Svg, StringComparison.Ordinal);
        Assert.Contains("https://example.com/x.png", picture.Svg, StringComparison.Ordinal);
        Assert.Contains(picture.Diagnostics, note => note.Code == FolderImageResolver.AccessDeniedCode && note.Message.Contains("../secret/outside.png", StringComparison.Ordinal));
        Assert.Contains(picture.Diagnostics, note => note.Code == FolderImageResolver.AccessDeniedCode && note.Message.Contains("outside.png", StringComparison.Ordinal));
        Assert.DoesNotContain(
            recording.Accesses,
            access => access.Decision.IsAllowed && (access.Location?.Path.Contains("secret", StringComparison.Ordinal) == true
                                                    || access.Reference.StartsWith("https:", StringComparison.Ordinal)
                                                    || access.Reference.StartsWith("//", StringComparison.Ordinal)));
    }

    /// <summary>
    ///     Test that two renders of a composition give the same text, whatever the current directory, and that concurrent
    ///     renders agree.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_SvgComposition_IsDeterministic()
    {
        // Arrange
        var resources = EveryKind();
        var svg = Composition("flow.mmd", "seq.puml", "eq.mml", "report.pdf", "part.scad", "img/photo.png");
        using var first = Render(svg, resources);
        var previous = Environment.CurrentDirectory;
        using var folder = new ViewerTestFolder();

        // Act
        string? elsewhere;
        try
        {
            Environment.CurrentDirectory = folder.Path;
            using var second = Render(svg, resources);
            elsewhere = second.Svg;
        }
        finally
        {
            Environment.CurrentDirectory = previous;
        }

        var concurrent = Enumerable.Range(0, 4).AsParallel().Select(_ =>
        {
            using var picture = Render(svg, resources);
            return picture.Svg;
        }).ToList();

        // Assert
        Assert.Equal(first.Svg, elsewhere);
        Assert.All(concurrent, text => Assert.Equal(first.Svg, text));
    }

    /// <summary>
    ///     Test that the raster scale sets how sharp the pictures that stay pixels are drawn inside the vector result.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_RasterScale_MakesPixelPicturesLarger()
    {
        // Arrange
        var resources = EveryKind();
        var svg = Composition("report.pdf");

        // Act
        using var plain = Render(svg, resources);
        using var sharp = Render(svg, resources, options: new ViewerRenderOptions { RasterScale = 3 });

        // Assert
        Assert.True(sharp.Svg!.Length > plain.Svg!.Length, "the picture of a PDF page is larger at a larger raster scale");
    }

    /// <summary>
    ///     Test that the resource limits of the options apply to the diagrams a composition links, so a host can bound an
    ///     untrusted drawing.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_SvgCompositionWithLowerMermaidLimits_ThrowsBudgetExceeded()
    {
        // Arrange: the diagram has two nodes, more than the limit allows
        var options = new ViewerRenderOptions { MermaidLimits = new DemaConsulting.CanvasNet.Mermaid.MermaidLimits { MaxNodes = 1 } };

        // Act
        var thrown = Assert.Throws<ViewerException>(() => Render(Composition("flow.mmd"), EveryKind(), options: options));

        // Assert
        Assert.Equal(ErrorCodes.BudgetExceeded, thrown.Code);
    }

    /// <summary>
    ///     Test that a composition names its own file in the notes by its logical location and that a fragment it does not
    ///     use is reported.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_SvgCompositionFragment_UnknownParameterIsReported()
    {
        // Act
        using var picture = Render(Composition("flow.mmd"), EveryKind(), options: new ViewerRenderOptions { Fragment = "nonsense=1" });

        // Assert
        Assert.Contains(picture.Diagnostics, note => note.Code == FolderImageResolver.FragmentUnknownParameterCode);
        Assert.Equal(ViewerPictureKind.Vector, picture.Kind);
    }
}
