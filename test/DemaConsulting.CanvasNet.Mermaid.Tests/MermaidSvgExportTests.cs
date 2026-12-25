using System.Xml.Linq;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.Mermaid.Tests;

/// <summary>
///     System-level tests of the SVG export of a document: the same pipeline as the render (the size, the reports, the
///     strict policy, the limits of the layout), the nodes of a diagram of each drawn type, the background, the title, the
///     pictures of nodes, and the exact-size overload.
/// </summary>
public class MermaidSvgExportTests
{
    /// <summary>A small flowchart with a title and a link text.</summary>
    private const string Flowchart = "---\ntitle: Order flow\n---\nflowchart LR\n  A[Start] -->|go| B{Ok?}\n  B --> C[Ship]\n";

    /// <summary>The diagram types this version draws, with a small diagram of each.</summary>
    private static readonly (string Type, string Text)[] DrawnTypes =
    [
        ("flowchart", "flowchart TD\n  A --> B\n"),
        ("sequence", "sequenceDiagram\n  Alice->>Bob: Hello\n  Bob-->>Alice: Hi\n"),
        ("class", "classDiagram\n  class Animal {\n    +name\n  }\n  Animal <|-- Dog\n"),
        ("state", "stateDiagram-v2\n  [*] --> Idle\n  Idle --> Busy\n"),
        ("er", "erDiagram\n  CUSTOMER ||--o{ ORDER : places\n"),
        ("pie", "pie title Pets\n  \"Dogs\" : 3\n  \"Cats\" : 2\n"),
        ("gantt", "gantt\n  dateFormat YYYY-MM-DD\n  section A\n  Task :a1, 2024-01-01, 3d\n"),
        ("mindmap", "mindmap\n  root((Root))\n    Child\n"),
        ("packet", "packet-beta\n  0-15: \"Source\"\n  16-31: \"Destination\"\n"),
        ("gitGraph", "gitGraph\n  commit\n  branch dev\n  commit\n  checkout main\n  merge dev\n"),
    ];

    /// <summary>
    ///     A resolver that hands out a solid picture of the requested size for every link and records the links it was asked for.
    /// </summary>
    private sealed class SolidResolver : IImageResolver
    {
        /// <summary>Gets the links that were asked for.</summary>
        public List<string> Links { get; } = [];

        /// <inheritdoc />
        public Surface? Resolve(string href, int pixelWidth, int pixelHeight)
        {
            Links.Add(href);
            var surface = new Surface(pixelWidth, pixelHeight);
            surface.Clear(new Rgba32(0x2a, 0x9d, 0x8f, 255));
            return surface;
        }
    }

    /// <summary>
    ///     Gets the diagrams of every drawn type, for the theory.
    /// </summary>
    /// <returns>The type and the text of each diagram.</returns>
    public static TheoryData<string, string> Types()
    {
        var data = new TheoryData<string, string>();
        foreach (var (type, text) in DrawnTypes)
        {
            data.Add(type, text);
        }

        return data;
    }

    /// <summary>
    ///     Gets the nodes inside the scene group of a picture: the nodes of the items.
    /// </summary>
    /// <param name="picture">The picture.</param>
    /// <returns>The nodes.</returns>
    private static List<SvgNode> Items(MermaidSvgPicture picture) =>
        [.. picture.Document.Root.Children.OfType<SvgGroup>().Single().Children];

    /// <summary>
    ///     Enumerates every node below some nodes, depth first.
    /// </summary>
    /// <param name="nodes">The nodes.</param>
    /// <returns>The nodes and all their descendants.</returns>
    private static IEnumerable<SvgNode> Descendants(IEnumerable<SvgNode> nodes) =>
        nodes.SelectMany(node => node.DescendantsAndSelf());

    /// <summary>
    ///     Validates that the export has the size of the surface the render gives for the same options, at the natural scale
    ///     and at a scale, that the diagram's paths and text are in it, and that the title is the document title (the title
    ///     of the text, or the accessibility title when the text has one).
    /// </summary>
    [Fact]
    public void CanvasNetMermaid_SvgExport_Flowchart_HasTheRasterSizeAndItsShapesAndText()
    {
        // Arrange
        var document = MermaidDocument.Parse(Flowchart);
        var accessible = MermaidDocument.Parse("flowchart LR\n  accTitle: The steps\n  A --> B\n");
        var scaled = new MermaidRenderOptions { Scale = 2 };

        // Act
        var picture = document.RenderSvg(null, TestContext.Current.CancellationToken);
        var twice = document.RenderSvg(scaled, TestContext.Current.CancellationToken);
        using var raster = document.Render(null, TestContext.Current.CancellationToken);
        using var rasterTwice = document.Render(scaled, TestContext.Current.CancellationToken);
        var described = accessible.RenderSvg(null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((raster.Width, raster.Height), (picture.Width, picture.Height));
        Assert.Equal((rasterTwice.Width, rasterTwice.Height), (twice.Width, twice.Height));
        Assert.Equal(new SvgViewBox(0, 0, twice.Width, twice.Height), twice.Document.Root.ViewBox);
        Assert.Equal("Order flow", picture.Document.Root.Title);
        Assert.Equal("The steps", described.Document.Root.Title);
        var everything = Descendants(Items(picture)).ToList();
        Assert.Contains(everything.OfType<SvgPath>(), path => path.Class.Contains("mermaid-node") || path.Class.Contains("mermaid-edge"));
        var texts = everything.OfType<SvgText>().Select(t => string.Concat(t.Content.OfType<SvgTextRun>().Select(r => r.Raw))).ToList();
        Assert.Contains("Start", texts);
        Assert.Contains("Ship", texts);
        Assert.Equal(2.0f, twice.Document.Root.Children.OfType<SvgGroup>().Single().Transform!.Value.M11);
    }

    /// <summary>
    ///     Validates that the weight of a node style (<c>style A font-weight:300</c>) selects the face of the weight when the
    ///     family has it: a flowchart in Montserrat draws the Light and ExtraBold faces at 300 and 800 (the pixels of 100 and of
    ///     900, which have no face of their own, are the same, and differ from the Regular face), the SVG says the weight of the
    ///     face that was drawn and names Montserrat first, and the picture drawn from the SVG agrees with the raster picture.
    /// </summary>
    [Fact]
    public void CanvasNetMermaid_SvgExport_NodeFontWeight_SelectsTheFaceOfTheWeight()
    {
        // Arrange
        static string Source(int weight) =>
            $"---\nconfig:\n  fontFamily: Montserrat\n  fontSize: 20\n---\nflowchart LR\n  A[Weights Hamburg]\n  style A font-weight:{weight}\n";
        var token = TestContext.Current.CancellationToken;
        var options = new MermaidRenderOptions { Scale = 1 };
        Surface Draw(int weight) => MermaidDocument.Parse(Source(weight)).Render(options, token);
        List<float> Weights(int weight) =>
            [.. Descendants(Items(MermaidDocument.Parse(Source(weight)).RenderSvg(options, token))).OfType<SvgText>().Select(t => t.Style.FontWeight.Value.Value).Distinct()];
        static bool Same(Surface a, Surface b)
        {
            if (a.Width != b.Width || a.Height != b.Height)
            {
                return false;
            }

            for (var y = 0; y < a.Height; y++)
            {
                for (var x = 0; x < a.Width; x++)
                {
                    if (a[x, y] != b[x, y])
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        // Act
        using var light = Draw(300);
        using var lightest = Draw(100);
        using var regular = Draw(400);
        using var bold = Draw(700);
        using var extraBold = Draw(800);
        using var heaviest = Draw(900);

        // Assert: the pixels are those of the faces (the same where a weight takes the same face, different otherwise)
        Assert.True(Same(light, lightest));
        Assert.True(Same(extraBold, heaviest));
        Assert.False(Same(light, regular));
        Assert.False(Same(extraBold, regular));
        Assert.False(Same(bold, regular));
        Assert.False(Same(bold, extraBold));

        // Assert: the SVG says the weight of the face that was drawn
        Assert.Equal([300f], Weights(300));
        Assert.Equal([300f], Weights(100));
        Assert.Equal([800f], Weights(800));
        Assert.Equal([800f], Weights(900));
        Assert.Equal([400f], Weights(400));
        Assert.Equal([700f], Weights(700));

        // Assert: the SVG names Montserrat, so the picture drawn from it is the Light face too
        var picture = MermaidDocument.Parse(Source(300)).RenderSvg(options, token);
        Assert.All(Descendants(Items(picture)).OfType<SvgText>(), t => Assert.Equal("Montserrat", t.Style.FontFamily.Value![0]));
        using var stream = new MemoryStream(new System.Text.UTF8Encoding(false).GetBytes(picture.ToSvgText()));
        using var fromSvg = MermaidSvgParityTests.LoadSvg(stream, picture.Width, picture.Height);
        var (max, differing, total) = MermaidSvgParityTests.Compare(light, fromSvg, MermaidSvgParityTests.ChannelTolerance);
        Assert.True(max <= MermaidSvgParityTests.ProductionChannelBound, $"The largest channel difference is {max}");
        Assert.True((double)differing / total <= MermaidSvgParityTests.ProductionMaxDifferingFraction, $"{differing} of {total} pixels differ");
    }

    /// <summary>
    ///     Validates that a diagram of every type this version draws is exported, with paths and text, at the size of its
    ///     render, so no diagram type is left without an SVG form.
    /// </summary>
    /// <param name="type">The diagram type.</param>
    /// <param name="text">The diagram.</param>
    [Theory]
    [MemberData(nameof(Types))]
    public void CanvasNetMermaid_SvgExport_EveryDrawnType_IsExported(string type, string text)
    {
        // Arrange
        var document = MermaidDocument.Parse(text);

        // Act
        var picture = document.RenderSvg(null, TestContext.Current.CancellationToken);
        var size = document.Measure(null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(type, document.DiagramType);
        Assert.Equal((size.Width, size.Height), (picture.Width, picture.Height));
        var everything = Descendants(Items(picture)).ToList();
        Assert.NotEmpty(everything.OfType<SvgPath>());
        Assert.True(everything.OfType<SvgText>().Any() || everything.OfType<SvgTspan>().Any(), $"{type} has no text");
    }

    /// <summary>
    ///     Validates the background: none by default (Mermaid's own SVG is transparent), a background of the options is the
    ///     first rectangle, and a background with no alpha leaves the picture without one.
    /// </summary>
    [Fact]
    public void CanvasNetMermaid_SvgExport_Background_IsTransparentUnlessTheOptionsGiveOne()
    {
        // Arrange
        var document = MermaidDocument.Parse(Flowchart);

        // Act
        var own = document.RenderSvg(null, TestContext.Current.CancellationToken);
        var colored = document.RenderSvg(new MermaidRenderOptions { Background = new Rgba32(1, 2, 3, 255) }, TestContext.Current.CancellationToken);
        var transparent = document.RenderSvg(new MermaidRenderOptions { Background = new Rgba32(0, 0, 0, 0) }, TestContext.Current.CancellationToken);

        // Assert
        Assert.IsType<SvgGroup>(Assert.Single(own.Document.Root.Children));
        Assert.Equal(new SvgPaintColor(new Rgba32(1, 2, 3, 255)), Assert.IsType<SvgRect>(colored.Document.Root.Children[0]).Style.Fill.Value);
        Assert.IsType<SvgGroup>(Assert.Single(transparent.Document.Root.Children));
    }

    /// <summary>
    ///     Validates that the theme of the options reaches the export as it reaches the render: the dark theme draws other
    ///     colors and the SVG shows them.
    /// </summary>
    [Fact]
    public void CanvasNetMermaid_SvgExport_Theme_ChangesTheColors()
    {
        // Arrange
        var document = MermaidDocument.Parse(Flowchart);

        // Act
        var plain = document.RenderSvg(null, TestContext.Current.CancellationToken).ToSvgText();
        var dark = document.RenderSvg(new MermaidRenderOptions { Theme = "dark" }, TestContext.Current.CancellationToken).ToSvgText();

        // Assert
        Assert.NotEqual(plain, dark);
    }

    /// <summary>
    ///     Validates that the exact-size overload gives a picture and a view box of the requested size with the diagram
    ///     fitted and centered by the placement, and refuses a size outside the limits before any work.
    /// </summary>
    [Fact]
    public void CanvasNetMermaid_SvgExport_ExactSize_FitsTheBox()
    {
        // Arrange
        var document = MermaidDocument.Parse(Flowchart);

        // Act
        var picture = document.RenderSvg(300, 200, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((300, 200), (picture.Width, picture.Height));
        Assert.Equal(new SvgViewBox(0, 0, 300, 200), picture.Document.Root.ViewBox);
        Assert.NotNull(picture.Document.Root.Children.OfType<SvgGroup>().Single().Transform);
        Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderSvg(0, 10, null, TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderSvg(10, Surface.MaxDimension + 1, null, TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderSvg(new MermaidRenderOptions { Scale = 1e6 }, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Validates that the export reports what the render reports, in the same way: the unsupported feature of a type that
    ///     is not drawn is delivered to the handler and gives an empty picture, and the strict policy throws it.
    /// </summary>
    [Fact]
    public void CanvasNetMermaid_SvgExport_Reports_AreThoseOfTheRender()
    {
        // Arrange
        var document = MermaidDocument.Parse(MermaidTestHelpers.UnsupportedText);
        var (options, _, unsupported) = MermaidTestHelpers.Collecting();
        var (strict, _, _) = MermaidTestHelpers.Collecting(strict: true);

        // Act
        var picture = document.RenderSvg(options, TestContext.Current.CancellationToken);
        var failure = Assert.Throws<MermaidUnsupportedFeatureException>(() => document.RenderSvg(strict, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal((MermaidDocument.UnsupportedDiagramSize, MermaidDocument.UnsupportedDiagramSize), (picture.Width, picture.Height));
        Assert.Empty(Items(picture));
        Assert.Equal(MermaidDiagnosticCodes.DiagramUnsupported, Assert.Single(unsupported).Feature);
        Assert.Equal(MermaidDiagnosticCodes.DiagramUnsupported, failure.Feature);
    }

    /// <summary>
    ///     Validates that the limits of the layout apply to the export as to the render, that the painted-pixel limit does
    ///     not stop a diagram without pictures (nothing is painted), and that a canceled token stops the export.
    /// </summary>
    [Fact]
    public void CanvasNetMermaid_SvgExport_Limits_AreThoseOfTheLayoutNotThePainting()
    {
        // Arrange
        var document = MermaidDocument.Parse(Flowchart);
        var tiny = new MermaidRenderOptions { Limits = new MermaidLimits { MaxPaintedPixels = 1 } };
        var layout = new MermaidRenderOptions { Limits = new MermaidLimits { MaxLayoutWork = 20 } };
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        // Act
        var rasterFailure = Assert.Throws<MermaidRenderException>(() => document.Render(tiny, TestContext.Current.CancellationToken));
        var picture = document.RenderSvg(tiny, TestContext.Current.CancellationToken);
        var layoutFailure = Assert.Throws<MermaidRenderException>(() => document.RenderSvg(layout, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(MermaidDiagnosticCodes.LimitExceeded, rasterFailure.Code);
        Assert.NotEmpty(Items(picture));
        Assert.Equal(MermaidDiagnosticCodes.LimitExceeded, layoutFailure.Code);
        Assert.Throws<OperationCanceledException>(() => document.RenderSvg(null, canceled.Token));
    }

    /// <summary>
    ///     Validates that the written SVG of a diagram is well-formed XML in the SVG namespace, reads back as an equal
    ///     document without findings, and is the same text every time.
    /// </summary>
    [Fact]
    public void CanvasNetMermaid_SvgExport_WrittenSvg_IsWellFormedAndDeterministic()
    {
        // Arrange
        var document = MermaidDocument.Parse(Flowchart);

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
    ///     Validates that the pictures of a diagram's nodes are embedded as PNG images through the resolver of the options
    ///     (the same links as the render asks for), and that a diagram whose pictures pass the limit of pixels fails with the
    ///     limit error, as the render does.
    /// </summary>
    [Fact]
    public void CanvasNetMermaid_SvgExport_NodePictures_AreEmbedded()
    {
        // Arrange
        var document = MermaidDocument.Open(Path.Join(AppContext.BaseDirectory, "Gallery", "mermaid-pictures.mmd"));
        var resolver = new SolidResolver();
        var options = new MermaidRenderOptions { ImageResolver = resolver };
        var tiny = new MermaidRenderOptions { ImageResolver = new SolidResolver(), Limits = new MermaidLimits { MaxPaintedPixels = 100 } };

        // Act
        var picture = document.RenderSvg(options, TestContext.Current.CancellationToken);
        var failure = Assert.Throws<MermaidRenderException>(() => document.RenderSvg(tiny, TestContext.Current.CancellationToken));

        // Assert
        var images = Descendants(Items(picture)).OfType<SvgImage>().ToList();
        Assert.NotEmpty(images);
        Assert.All(images, image => Assert.StartsWith("data:image/png;base64,", image.Href!.Value.Raw, StringComparison.Ordinal));
        Assert.Contains("bracket.scad", resolver.Links);
        Assert.Equal(MermaidDiagnosticCodes.LimitExceeded, failure.Code);
    }

    /// <summary>
    ///     Validates that a node picture that the resolver cannot give is reported as a warning of the call (the layout's
    ///     report, and the export's for the picture it cannot write) and does not fail the export.
    /// </summary>
    [Fact]
    public void CanvasNetMermaid_SvgExport_UnresolvedPicture_IsReported()
    {
        // Arrange
        var document = MermaidDocument.Open(Path.Join(AppContext.BaseDirectory, "Gallery", "mermaid-pictures.mmd"));
        var (options, warnings, _) = MermaidTestHelpers.Collecting();

        // Act
        var picture = document.RenderSvg(options, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(warnings, warning => warning.Code == MermaidDiagnosticCodes.ImageUnresolved);
        Assert.Empty(Descendants(Items(picture)).OfType<SvgImage>());
    }

    /// <summary>
    ///     Validates that every diagram of the documentation gallery (every diagram type this version draws) exports with
    ///     the strict policy, without a warning, with paths and text, at the size of its render.
    /// </summary>
    /// <param name="name">The file name of the diagram.</param>
    [Theory]
    [MemberData(nameof(MermaidGalleryTests.Diagrams), MemberType = typeof(MermaidGalleryTests))]
    public void CanvasNetMermaid_SvgExport_Gallery_ExportsEveryDrawnTypeStrict(string name)
    {
        // Arrange
        var diagram = MermaidDocument.Open(Path.Join(AppContext.BaseDirectory, "Gallery", name));
        var warnings = new List<MermaidDiagnostic>();
        var unsupported = new List<MermaidUnsupportedFeature>();
        var options = new MermaidRenderOptions
        {
            WarningHandler = warnings.Add,
            UnsupportedFeatureHandler = unsupported.Add,
            ThrowOnUnsupportedFeature = true,
            ImageResolver = new SolidResolver(),
        };

        // Act
        var picture = diagram.RenderSvg(options, TestContext.Current.CancellationToken);
        var size = diagram.Measure(options, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(warnings);
        Assert.Empty(unsupported);
        Assert.Equal((size.Width, size.Height), (picture.Width, picture.Height));
        var everything = Descendants(Items(picture)).ToList();
        Assert.NotEmpty(everything.OfType<SvgPath>());
        Assert.NotEmpty(everything.OfType<SvgText>());
    }
}
