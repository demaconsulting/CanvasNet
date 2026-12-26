using System.Xml.Linq;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg;
using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.PlantUml.Tests;

/// <summary>
///     System-level tests of the SVG export of a document: the same pipeline as the render (the size, the reports, the
///     strict policy, the limits of the layout), the nodes of a diagram of each kind of statement, the background, the
///     title, and the exact-size overload.
/// </summary>
public class PlantUmlSvgExportTests
{
    /// <summary>A small sequence diagram with a title.</summary>
    private const string Sequence = "@startuml\ntitle Login flow\nBrowser -> Server : GET /index\nServer --> Browser : 200 OK\n@enduml\n";

    /// <summary>
    ///     Gets the nodes inside the scene group of a picture: the nodes of the items.
    /// </summary>
    /// <param name="picture">The picture.</param>
    /// <returns>The nodes.</returns>
    private static List<SvgNode> Items(PlantUmlSvgPicture picture) =>
        [.. picture.Document.Root.Children.OfType<SvgGroup>().Single().Children];

    /// <summary>
    ///     Validates that the export has the size of the surface the render gives for the same options, at the natural scale
    ///     and at a scale, and that the diagram's paths and text are in it with the title as the document title.
    /// </summary>
    [Fact]
    public void CanvasNetPlantUml_SvgExport_Sequence_HasTheRasterSizeAndItsShapesAndText()
    {
        // Arrange
        var document = PlantUmlDocument.Parse(Sequence);
        var scaled = new PlantUmlRenderOptions { Scale = 2 };

        // Act
        var picture = document.RenderSvg(null, TestContext.Current.CancellationToken);
        var twice = document.RenderSvg(scaled, TestContext.Current.CancellationToken);
        using var raster = document.Render(null, TestContext.Current.CancellationToken);
        using var rasterTwice = document.Render(scaled, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((raster.Width, raster.Height), (picture.Width, picture.Height));
        Assert.Equal((rasterTwice.Width, rasterTwice.Height), (twice.Width, twice.Height));
        Assert.Equal(new SvgViewBox(0, 0, twice.Width, twice.Height), twice.Document.Root.ViewBox);
        Assert.Equal("Login flow", picture.Document.Root.Title);
        Assert.Contains(Items(picture).OfType<SvgPath>(), path => path.Class.Contains("plantuml-lifeline"));
        Assert.Contains(Items(picture).OfType<SvgPath>(), path => path.Class.Contains("plantuml-message"));
        var texts = Items(picture).OfType<SvgText>().Select(t => string.Concat(t.Content.OfType<SvgTextRun>().Select(r => r.Raw))).ToList();
        Assert.Contains("GET /index", texts);
        Assert.Contains("200 OK", texts);
        Assert.Equal(2.0f, twice.Document.Root.Children.OfType<SvgGroup>().Single().Transform!.Value.M11);
    }

    /// <summary>
    ///     Validates that a diagram in Montserrat (<c>skinparam defaultFontName</c>) is drawn with the Montserrat faces and
    ///     written as such: the SVG names Montserrat first with the weight of the face (400, and 700 for bold text), PlantUML
    ///     having no other weight syntax, the picture drawn from the SVG agrees with the raster picture, and the diagram
    ///     differs from the same diagram in the default font.
    /// </summary>
    [Fact]
    public void CanvasNetPlantUml_SvgExport_MontserratFontName_IsDrawnAndWrittenInMontserrat()
    {
        // Arrange
        const string Source = "@startuml\nskinparam defaultFontName Montserrat\nBrowser -> Server : GET /index\nServer --> Browser : **200 OK**\n@enduml\n";
        var token = TestContext.Current.CancellationToken;
        var document = PlantUmlDocument.Parse(Source);
        var plain = PlantUmlDocument.Parse(Source.Replace("skinparam defaultFontName Montserrat\n", string.Empty, StringComparison.Ordinal));

        // Act
        var picture = document.RenderSvg(null, token);
        using var raster = document.Render(null, token);
        using var other = plain.Render(null, token);
        var texts = Items(picture).OfType<SvgText>().ToList();
        using var stream = new MemoryStream(new System.Text.UTF8Encoding(false).GetBytes(picture.ToSvgText()));
        using var fromSvg = SvgCodec.Load(stream, picture.Width, picture.Height, null, new SvgLoadOptions { UseSystemFonts = false });

        // Assert: Montserrat first, in the weights of its Regular and Bold faces
        Assert.NotEmpty(texts);
        Assert.All(texts, t => Assert.Equal("Montserrat", t.Style.FontFamily.Value![0]));
        var weights = texts.Select(t => t.Style.FontWeight.Value.Value).Distinct().Order().ToList();
        Assert.Equal([400f, 700f], weights);

        // Assert: the picture drawn from the SVG is the raster picture, to the rounding of the SVG renderer, and not the default font
        var differing = 0;
        var changed = 0;
        for (var y = 0; y < raster.Height; y++)
        {
            for (var x = 0; x < raster.Width; x++)
            {
                differing += Math.Abs(raster[x, y].R - fromSvg[x, y].R) > 128 ? 1 : 0;
                changed += x < other.Width && y < other.Height && raster[x, y] != other[x, y] ? 1 : 0;
            }
        }

        Assert.Equal((raster.Width, raster.Height), (fromSvg.Width, fromSvg.Height));
        Assert.True(differing <= raster.Width * (double)raster.Height * 0.05, $"{differing} pixels differ");
        Assert.True(changed > 0 || other.Width != raster.Width);
    }

    /// <summary>
    ///     Validates the background: the diagram's own (white by default) is the first rectangle, a background of the options
    ///     replaces it, and a background with no alpha leaves the picture without one.
    /// </summary>
    [Fact]
    public void CanvasNetPlantUml_SvgExport_Background_IsTheDiagramsOwnUnlessTheOptionsReplaceIt()
    {
        // Arrange
        var document = PlantUmlDocument.Parse("@startuml\nskinparam backgroundColor #EEEEFF\nA -> B\n@enduml\n");

        // Act
        var own = document.RenderSvg(null, TestContext.Current.CancellationToken);
        var replaced = document.RenderSvg(new PlantUmlRenderOptions { Background = new Rgba32(1, 2, 3, 255) }, TestContext.Current.CancellationToken);
        var transparent = document.RenderSvg(new PlantUmlRenderOptions { Background = new Rgba32(0, 0, 0, 0) }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(new SvgPaintColor(new Rgba32(0xEE, 0xEE, 0xFF, 255)), Assert.IsType<SvgRect>(own.Document.Root.Children[0]).Style.Fill.Value);
        Assert.Equal(new SvgPaintColor(new Rgba32(1, 2, 3, 255)), Assert.IsType<SvgRect>(replaced.Document.Root.Children[0]).Style.Fill.Value);
        Assert.IsType<SvgGroup>(Assert.Single(transparent.Document.Root.Children));
    }

    /// <summary>
    ///     Validates that the exact-size overload gives a picture and a view box of the requested size with the diagram
    ///     fitted and centered by the placement, and refuses a size outside the limits before any work.
    /// </summary>
    [Fact]
    public void CanvasNetPlantUml_SvgExport_ExactSize_FitsTheBox()
    {
        // Arrange
        var document = PlantUmlDocument.Parse(Sequence);

        // Act
        var picture = document.RenderSvg(300, 200, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((300, 200), (picture.Width, picture.Height));
        Assert.Equal(new SvgViewBox(0, 0, 300, 200), picture.Document.Root.ViewBox);
        Assert.NotNull(picture.Document.Root.Children.OfType<SvgGroup>().Single().Transform);
        Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderSvg(0, 10, null, TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderSvg(10, Surface.MaxDimension + 1, null, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Validates that the export reports what the render reports, in the same way: the unsupported feature of a type that
    ///     is not drawn is delivered to the handler and gives an empty picture, and the strict policy throws it.
    /// </summary>
    [Fact]
    public void CanvasNetPlantUml_SvgExport_Reports_AreThoseOfTheRender()
    {
        // Arrange
        var document = PlantUmlDocument.Parse(PlantUmlTestHelpers.UnsupportedText);
        var (options, _, unsupported) = PlantUmlTestHelpers.Collecting();
        var (strict, _, _) = PlantUmlTestHelpers.Collecting(strict: true);

        // Act
        var picture = document.RenderSvg(options, TestContext.Current.CancellationToken);
        var failure = Assert.Throws<PlantUmlUnsupportedFeatureException>(() => document.RenderSvg(strict, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal((PlantUmlDocument.UnsupportedDiagramSize, PlantUmlDocument.UnsupportedDiagramSize), (picture.Width, picture.Height));
        Assert.Empty(Items(picture));
        Assert.Equal(PlantUmlDiagnosticCodes.DiagramUnsupported, Assert.Single(unsupported).Feature);
        Assert.Equal(PlantUmlDiagnosticCodes.DiagramUnsupported, failure.Feature);
    }

    /// <summary>
    ///     Validates that the limits of the layout apply to the export as to the render, that the painted-pixel limit does
    ///     not (nothing is painted), and that a canceled token stops the export.
    /// </summary>
    [Fact]
    public void CanvasNetPlantUml_SvgExport_Limits_AreThoseOfTheLayoutNotThePainting()
    {
        // Arrange
        var document = PlantUmlDocument.Parse(Sequence);
        var tiny = new PlantUmlRenderOptions { Limits = new PlantUmlLimits { MaxPaintedPixels = 1 } };
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        // Act
        var rasterFailure = Assert.Throws<PlantUmlRenderException>(() => document.Render(tiny, TestContext.Current.CancellationToken));
        var picture = document.RenderSvg(tiny, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(PlantUmlDiagnosticCodes.LimitExceeded, rasterFailure.Code);
        Assert.NotEmpty(Items(picture));
        Assert.Throws<OperationCanceledException>(() => document.RenderSvg(null, canceled.Token));
    }

    /// <summary>
    ///     Validates that the written SVG of a diagram is well-formed XML in the SVG namespace, reads back as an equal
    ///     document without findings, and is the same text every time.
    /// </summary>
    [Fact]
    public void CanvasNetPlantUml_SvgExport_WrittenSvg_IsWellFormedAndDeterministic()
    {
        // Arrange
        var document = PlantUmlDocument.Parse(Sequence);

        // Act
        var first = document.RenderSvg(null, TestContext.Current.CancellationToken);
        var text = first.ToSvgText();
        var reread = SvgDocument.Parse(text);

        // Assert
        Assert.Equal("{http://www.w3.org/2000/svg}svg", XDocument.Parse(text).Root!.Name.ToString());
        Assert.Equal(first.Document, reread);
        Assert.Empty(reread.Diagnostics.Items);
        Assert.Equal(text, document.RenderSvg(null, TestContext.Current.CancellationToken).ToSvgText());
    }

    /// <summary>
    ///     Validates that every diagram of the documentation gallery (every diagram type this version draws) exports with
    ///     the strict policy, without a report, with paths and text, the same reports as its render.
    /// </summary>
    /// <param name="name">The file name of the diagram.</param>
    [Theory]
    [MemberData(nameof(PlantUmlGalleryTests.Diagrams), MemberType = typeof(PlantUmlGalleryTests))]
    public void CanvasNetPlantUml_SvgExport_Gallery_ExportsEveryDrawnTypeStrict(string name)
    {
        // Arrange
        var diagram = PlantUmlDocument.Open(Path.Join(AppContext.BaseDirectory, "Gallery", name));
        var (options, warnings, unsupported) = PlantUmlTestHelpers.Collecting(strict: true);

        // Act
        var picture = diagram.RenderSvg(options, TestContext.Current.CancellationToken);
        var size = diagram.Measure(options, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(warnings);
        Assert.Empty(unsupported);
        Assert.Equal((size.Width, size.Height), (picture.Width, picture.Height));
        Assert.NotEmpty(Items(picture).OfType<SvgPath>());
        Assert.NotEmpty(Items(picture).OfType<SvgText>());
    }
}
