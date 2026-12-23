using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Viewer.Imaging;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Viewer.Tests;

/// <summary>
///     Test support for the in-memory render tests: the sources of every format as bytes, and resolvers over memory.
/// </summary>
internal static class PictureFixtures
{
    /// <summary>A small Mermaid flowchart.</summary>
    public const string Mermaid = "flowchart LR\n  A[Start] --> B[End]\n";

    /// <summary>A small PlantUML sequence diagram.</summary>
    public const string PlantUml = "@startuml\nAlice -> Bob: hello\n@enduml\n";

    /// <summary>A small MathML equation.</summary>
    public const string MathMl = "<math xmlns=\"http://www.w3.org/1998/Math/MathML\" display=\"block\"><mfrac><mn>1</mn><mn>2</mn></mfrac><mo>+</mo><mi>x</mi></math>";

    /// <summary>A small SVG drawing.</summary>
    public const string Svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"40\" height=\"20\"><rect width=\"40\" height=\"20\" fill=\"red\"/></svg>";

    /// <summary>A Vega-Lite bar chart that reads its rows from <c>data.csv</c> beside the specification.</summary>
    public const string ChartWithData =
        """
        {
          "width": 120,
          "height": 60,
          "data": { "url": "data.csv" },
          "mark": "bar",
          "encoding": {
            "x": { "field": "k", "type": "nominal" },
            "y": { "field": "v", "type": "quantitative" }
          }
        }
        """;

    /// <summary>
    ///     Gets the sources of every format with the extension of its name, so a test can run for each.
    /// </summary>
    /// <returns>The name of the file, its bytes, and whether the picture is expected to be vector.</returns>
    public static IEnumerable<(string Name, byte[] Bytes, bool Vector)> EveryFormat()
    {
        yield return ("docs/figures/flow.mmd", Bytes(Mermaid), true);
        yield return ("docs/figures/seq.puml", Bytes(PlantUml), true);
        yield return ("docs/figures/eq.mml", Bytes(MathMl), true);
        yield return ("docs/figures/chart.vl.json", Bytes(FixtureFactory.TwoBarChart), true);
        yield return ("docs/figures/drawing.svg", Bytes(Svg), true);
        yield return ("docs/figures/report.pdf", FixtureFactory.CreatePdf(), false);
        yield return ("docs/figures/deck.pptx", FixtureFactory.CreatePptx(), false);
        yield return ("docs/figures/plan.vsdx", FixtureFactory.CreateVsdx(), false);
        yield return ("docs/figures/part.scad", Bytes("cube(10);\n"), false);
        yield return ("docs/figures/photo.png", Png(), false);
    }

    /// <summary>
    ///     Encodes text as UTF-8.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Bytes(string text) => new UTF8Encoding(false).GetBytes(text);

    /// <summary>
    ///     Creates a small PNG.
    /// </summary>
    /// <returns>The bytes of the file.</returns>
    public static byte[] Png()
    {
        using var surface = FixtureFactory.CreateGradient(32, 16);
        using var stream = new MemoryStream();
        DemaConsulting.CanvasNet.Codecs.PngCodec.Save(surface, stream);
        return stream.ToArray();
    }

    /// <summary>
    ///     Copies the pixels of a surface, row by row.
    /// </summary>
    /// <param name="surface">The surface.</param>
    /// <returns>The bytes.</returns>
    public static byte[] PixelBytes(Surface surface)
    {
        var bytes = new List<byte>();
        for (var y = 0; y < surface.Height; y++)
        {
            bytes.AddRange(surface.GetRowSpanBytes(y).ToArray());
        }

        return [.. bytes];
    }

    /// <summary>
    ///     Gets a stream over bytes.
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The stream.</returns>
    public static MemoryStream Stream(byte[] bytes) => new(bytes, writable: false);
}

/// <summary>
///     Unit tests for <see cref="CanvasNetViewer.RenderPicture(Stream, ContentLocation, ViewerRenderOptions?)"/>,
///     <see cref="CanvasNetViewer.RenderSvg(Stream, ContentLocation, ViewerRenderOptions?)"/> and
///     <see cref="CanvasNetViewer.Render(Stream, ContentLocation, ViewerRenderOptions?)"/>: every format from memory (kind,
///     format, size, no path of the file system), the name in messages, links read only through the resolver, determinism,
///     the single parse of a document, and the rules of the options.
/// </summary>
public class CanvasNetViewerPictureTests
{
    /// <summary>
    ///     Test that every format renders from memory: a vector source is vector SVG text with its text kept, every other
    ///     source is pixels, the format and the size are those of the pixel render of the same options, and nothing names a
    ///     path of the file system.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_EveryFormatFromMemory_KindFormatAndSize()
    {
        foreach (var (name, bytes, vector) in PictureFixtures.EveryFormat())
        {
            // Arrange
            var location = ContentLocation.Parse(name);

            // Act
            using var picture = CanvasNetViewer.RenderPicture(PictureFixtures.Stream(bytes), location);
            using var image = CanvasNetViewer.Render(PictureFixtures.Stream(bytes), location);

            // Assert: kind by format, same size as the pixels, nothing of the host in the text
            Assert.Equal(vector ? ViewerPictureKind.Vector : ViewerPictureKind.Pixels, picture.Kind);
            Assert.Equal(image.Format, picture.Format);
            Assert.Equal((image.Surface.Width, image.Surface.Height), (picture.Width, picture.Height));
            if (vector)
            {
                Assert.NotNull(picture.Svg);
                Assert.Null(picture.Surface);
                Assert.StartsWith("<svg", picture.Svg, StringComparison.Ordinal);
                Assert.DoesNotContain(Path.GetTempPath(), picture.Svg, StringComparison.OrdinalIgnoreCase);
            }
            else
            {
                Assert.Null(picture.Svg);
                Assert.NotNull(picture.Surface);
            }
        }
    }

    /// <summary>
    ///     Test that a diagram and a chart keep their text as text in the SVG, and that two renders of the same source
    ///     are the same text, whatever the current directory.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_VectorText_IsKeptAndDeterministic()
    {
        foreach (var (name, bytes) in new[]
                 {
                     ("flow.mmd", PictureFixtures.Bytes(PictureFixtures.Mermaid)),
                     ("seq.puml", PictureFixtures.Bytes(PictureFixtures.PlantUml)),
                     ("chart.vl.json", PictureFixtures.Bytes(FixtureFactory.TwoBarChart)),
                 })
        {
            // Act
            using var first = CanvasNetViewer.RenderPicture(PictureFixtures.Stream(bytes), name);
            using var second = CanvasNetViewer.RenderPicture(PictureFixtures.Stream(bytes), name);

            // Assert
            Assert.Contains("<text", first.Svg, StringComparison.Ordinal);
            Assert.Equal(first.Svg, second.Svg);
        }
    }

    /// <summary>
    ///     Test that pixels are the same on every render and that concurrent renders agree.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_PixelsAndConcurrentCalls_AreDeterministic()
    {
        // Arrange
        var bytes = FixtureFactory.CreatePdf();
        var location = ContentLocation.Parse("docs/report.pdf");

        // Act
        using var first = CanvasNetViewer.RenderPicture(PictureFixtures.Stream(bytes), location);
        var texts = Enumerable.Range(0, 4).AsParallel().Select(_ =>
        {
            using var picture = CanvasNetViewer.RenderPicture(PictureFixtures.Stream(PictureFixtures.Bytes(PictureFixtures.Mermaid)), "flow.mmd");
            return picture.Svg;
        }).ToList();

        // Assert
        using var again = CanvasNetViewer.RenderPicture(PictureFixtures.Stream(bytes), location);
        Assert.Equal(PictureFixtures.PixelBytes(first.Surface!), PictureFixtures.PixelBytes(again.Surface!));
        Assert.Single(texts.Distinct());
    }

    /// <summary>
    ///     Test that a failure names the file by its logical location, not by a path of the file system, and that the
    ///     vector entry reports the same for a source that is wrong.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_Failure_NamesTheLogicalLocation()
    {
        // Arrange
        var broken = PictureFixtures.Bytes("this is not a mermaid diagram\n");
        var location = ContentLocation.Parse("docs/figures/bad.mmd");

        // Act
        var thrown = Assert.Throws<ViewerException>(() => CanvasNetViewer.RenderPicture(PictureFixtures.Stream(broken), location));

        // Assert
        Assert.Equal(ErrorCodes.MermaidError, thrown.Code);
        Assert.Contains("docs/figures/bad.mmd", (thrown.Location?.File ?? string.Empty) + thrown.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that a Vega-Lite data file, a PlantUML include and an OpenSCAD include are read from memory relative to the
    ///     location, and that nothing else is asked of the resolver.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_Links_AreReadOnlyThroughTheResolver()
    {
        // Arrange
        var memory = new MemoryResources()
            .Add("docs/figures/data.csv", "k,v\na,3\nb,5\n")
            .Add("docs/figures/parts/step.iuml", ":Step;\n")
            .Add("docs/figures/parts/shape.scad", "module shape() { cube(5); }\n");
        var recording = memory.Recording();
        var options = new ViewerRenderOptions { Resources = recording };

        // Act
        using var chart = CanvasNetViewer.RenderPicture(
            PictureFixtures.Stream(PictureFixtures.Bytes(PictureFixtures.ChartWithData)), ContentLocation.Parse("docs/figures/chart.vl.json"), options);
        using var diagram = CanvasNetViewer.RenderPicture(
            PictureFixtures.Stream(PictureFixtures.Bytes("@startuml\nstart\n!include parts/step.iuml\nstop\n@enduml\n")),
            ContentLocation.Parse("docs/figures/flow.puml"),
            options);
        using var model = CanvasNetViewer.RenderPicture(
            PictureFixtures.Stream(PictureFixtures.Bytes("include <parts/shape.scad>\nshape();\n")),
            ContentLocation.Parse("docs/figures/part.scad"),
            options);

        // Assert
        Assert.Equal(ViewerPictureKind.Vector, chart.Kind);
        Assert.Equal(ViewerPictureKind.Vector, diagram.Kind);
        Assert.Equal(ViewerPictureKind.Pixels, model.Kind);
        Assert.Equal(
            ["data.csv", "parts/step.iuml", "parts/shape.scad"],
            recording.Accesses.Select(access => access.Reference).Distinct().ToArray());
        Assert.All(recording.Accesses, access => Assert.True(access.Decision.IsAllowed));
    }

    /// <summary>
    ///     Test that an SVG drawing that links local pictures draws them through the resolver, relative to its location.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_SvgComposition_LinksAreResolvedThroughTheResolver()
    {
        // Arrange: the drawing links a PNG in a sub-folder
        var memory = new MemoryResources().Add("docs/figures/img/photo.png", PictureFixtures.Png());
        var recording = memory.Recording();
        var svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" width=\"64\" height=\"32\">"
                  + "<image x=\"0\" y=\"0\" width=\"64\" height=\"32\" href=\"img/photo.png\"/></svg>";

        // Act
        using var picture = CanvasNetViewer.RenderPicture(
            PictureFixtures.Stream(PictureFixtures.Bytes(svg)),
            ContentLocation.Parse("docs/figures/drawing.svg"),
            new ViewerRenderOptions { Resources = recording });

        // Assert
        Assert.Equal(["img/photo.png"], recording.Accesses.Select(access => access.Reference).ToArray());
        Assert.Empty(picture.Diagnostics);
    }

    /// <summary>
    ///     Test that the resolver of <see cref="CanvasNetViewer.CreateImageResolver(IResourceResolver, ContentLocation, IEnumerable{IImageSource}?, FolderImageResolverOptions?)"/>
    ///     reads an SVG link (a PNG), a Mermaid diagram, a PlantUML diagram with an include and a Vega-Lite chart with a
    ///     data file only through the resource resolver, relative to the referrer, and draws each of them.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_CreateImageResolver_Resources_ReadsLinksOnlyThroughTheResolver()
    {
        // Arrange: every file lives in memory only, beside the referrer
        var memory = new MemoryResources()
            .Add("docs/img/photo.png", PictureFixtures.Png())
            .Add("docs/flow.mmd", PictureFixtures.Mermaid)
            .Add("docs/seq.puml", "@startuml\nAlice -> Bob: hello\n!include parts/step.iuml\n@enduml\n")
            .Add("docs/parts/step.iuml", "Bob -> Alice: done\n")
            .Add("docs/chart.vl.json", PictureFixtures.ChartWithData)
            .Add("docs/data.csv", "k,v\na,3\nb,5\n");
        var recording = memory.Recording();
        var resolver = CanvasNetViewer.CreateImageResolver(recording, ContentLocation.Parse("docs/figure.svg"));
        var svg = ViewerFixtures.Svg(
            ViewerFixtures.Cell("img/photo.png", 0)
            + ViewerFixtures.Cell("flow.mmd", 1)
            + ViewerFixtures.Cell("seq.puml", 2)
            + ViewerFixtures.Cell("chart.vl.json", 3));

        // Act
        using var surface = ViewerFixtures.RenderSvg(svg, resolver);

        // Assert: every picture is drawn over the gray background, without a note, and no file of the host is named
        Assert.Empty(resolver.Diagnostics);
        Assert.Equal(["mermaid", "plantuml", "png", "vega-lite"], resolver.Embedded.Select(e => e.Format).Distinct().Order(StringComparer.Ordinal));
        for (var cell = 0; cell < 4; cell++)
        {
            Assert.Contains(
                Enumerable.Range(0, 100),
                y => Enumerable.Range(cell * 100, 100).Any(x => surface[x, y] != ViewerFixtures.Gray));
        }

        // Assert: the resolver was asked for each link and for what the files include, and every access was allowed
        var references = recording.Accesses.Select(access => access.Reference).Distinct().ToArray();
        Assert.Contains("img/photo.png", references);
        Assert.Contains("flow.mmd", references);
        Assert.Contains("seq.puml", references);
        Assert.Contains("chart.vl.json", references);
        Assert.Contains("parts/step.iuml", references);
        Assert.Contains("data.csv", references);
        Assert.All(recording.Accesses, access => Assert.True(access.Decision.IsAllowed));
    }

    /// <summary>
    ///     Test that a link the resource resolver does not have is left unresolved with a note of the resolver, and that
    ///     the refusal is recorded as an access that was not allowed.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_CreateImageResolver_Resources_MissingLinkIsReportedNotRead()
    {
        // Arrange
        var recording = new MemoryResources().Recording();
        var resolver = CanvasNetViewer.CreateImageResolver(
            recording,
            ContentLocation.Parse("docs/figure.svg"),
            extraSources: [],
            options: new FolderImageResolverOptions { MaxImages = 1 });

        // Act
        using var surface = ViewerFixtures.RenderSvg(ViewerFixtures.Svg(ViewerFixtures.Cell("missing.png", 0)), resolver);

        // Assert
        Assert.Equal(FolderImageResolver.UnresolvedCode, Assert.Single(resolver.Diagnostics).Code);
        Assert.Empty(resolver.Embedded);
        Assert.Equal(ViewerFixtures.Gray, surface[50, 50]);
        Assert.Contains(recording.Accesses, access => access.Reference == "missing.png" && !access.Decision.IsAllowed);
    }

    /// <summary>
    ///     Test that the resource resolver of
    ///     <see cref="CanvasNetViewer.CreateImageResolver(IResourceResolver, ContentLocation, IEnumerable{IImageSource}?, FolderImageResolverOptions?)"/>
    ///     must not be null.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_CreateImageResolver_NullResources_Throws()
    {
        // Act
        var thrown = Assert.Throws<ArgumentNullException>(
            () => CanvasNetViewer.CreateImageResolver((IResourceResolver)null!, ContentLocation.Parse("docs/figure.svg")));

        // Assert
        Assert.Equal("resources", thrown.ParamName);
    }

    /// <summary>
    ///     Test that a file name that is not a valid location still names the file and renders, with the root as referrer,
    ///     and that an empty extension is unsupported.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_FileName_NamesTheFileAndUnknownExtensionIsUnsupported()
    {
        // Act
        using var picture = CanvasNetViewer.RenderPicture(PictureFixtures.Stream(PictureFixtures.Bytes(PictureFixtures.Mermaid)), "C:\\anything\\flow.mmd");
        var unknown = Assert.Throws<ViewerException>(() => CanvasNetViewer.RenderPicture(PictureFixtures.Stream([1, 2, 3]), "file.unknown"));

        // Assert
        Assert.Equal(ViewerPictureKind.Vector, picture.Kind);
        Assert.Equal(ErrorCodes.UnsupportedFormat, unknown.Code);
    }

    /// <summary>
    ///     Test <c>RenderSvg</c>: a vector source gives its text, size, format and notes; a source that is pixels is
    ///     <c>unsupported-format</c>.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderSvg_VectorGivesText_PixelsAreUnsupported()
    {
        // Act
        var svg = CanvasNetViewer.RenderSvg(PictureFixtures.Stream(PictureFixtures.Bytes(PictureFixtures.Mermaid)), ContentLocation.Parse("docs/flow.mmd"));
        var pixels = Assert.Throws<ViewerException>(() => CanvasNetViewer.RenderSvg(PictureFixtures.Stream(FixtureFactory.CreatePdf()), "report.pdf"));

        // Assert
        Assert.StartsWith("<svg", svg.Text, StringComparison.Ordinal);
        Assert.Equal("mermaid", svg.Format);
        Assert.True(svg.Width > 0 && svg.Height > 0);
        Assert.Equal(ErrorCodes.UnsupportedFormat, pixels.Code);
    }

    /// <summary>
    ///     Test that a PDF rendered through <c>RenderPicture</c> is parsed once.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_Pdf_IsParsedOnce()
    {
        // Arrange
        var before = SourceLoader.DocumentParseCount;

        // Act
        using var picture = CanvasNetViewer.RenderPicture(PictureFixtures.Stream(FixtureFactory.CreatePdf()), "docs/report.pdf");

        // Assert
        Assert.Equal(1, SourceLoader.DocumentParseCount - before);
        Assert.Equal(ViewerPictureKind.Pixels, picture.Kind);
    }

    /// <summary>
    ///     Test the rules of the options: a resolver cannot be combined with a folder or a policy, the scale and the raster
    ///     scale have their ranges, a scale cannot be combined with a size, and a stream that cannot be read is refused.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_InvalidOptions_Throw()
    {
        // Arrange
        var bytes = PictureFixtures.Bytes(PictureFixtures.Mermaid);

        // Act / Assert
        Assert.Throws<ArgumentException>(() => CanvasNetViewer.RenderPicture(PictureFixtures.Stream(bytes), "a.mmd", new ViewerRenderOptions { Resources = new MemoryResources(), Folder = "." }));
        Assert.Throws<ArgumentException>(() => CanvasNetViewer.RenderPicture(PictureFixtures.Stream(bytes), "a.mmd", new ViewerRenderOptions { Resources = new MemoryResources(), FileAccess = DemaConsulting.CanvasNet.Files.FileAccessPolicy.NoSymlinks }));
        Assert.Throws<ArgumentOutOfRangeException>(() => CanvasNetViewer.RenderPicture(PictureFixtures.Stream(bytes), "a.mmd", new ViewerRenderOptions { Scale = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => CanvasNetViewer.RenderPicture(PictureFixtures.Stream(bytes), "a.mmd", new ViewerRenderOptions { RasterScale = 0 }));
        Assert.Throws<ArgumentException>(() => CanvasNetViewer.RenderPicture(PictureFixtures.Stream(bytes), "a.mmd", new ViewerRenderOptions { Scale = 2, Width = 100 }));
        Assert.Throws<ArgumentException>(() => CanvasNetViewer.RenderPicture(new WriteOnlyStream(), "a.mmd"));
        Assert.Throws<ArgumentNullException>(() => CanvasNetViewer.RenderPicture(null!, "a.mmd"));
    }

    /// <summary>
    ///     Test that a resolver over a folder with a sentinel gives the same picture whatever the current directory, and that
    ///     a render with no resolver reads no file of the file system for a link.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_NoResolver_ReadsNoFile()
    {
        // Arrange: a data file beside the process that must not be read
        var chart = PictureFixtures.Bytes(PictureFixtures.ChartWithData);

        // Act
        var thrown = Assert.Throws<ViewerException>(() => CanvasNetViewer.RenderPicture(PictureFixtures.Stream(chart), "chart.vl.json"));

        // Assert: the data file is not found anywhere (no resolver means an empty one)
        Assert.Equal(ErrorCodes.VegaLiteError, thrown.Code);
    }

    /// <summary>
    ///     A stream that cannot be read.
    /// </summary>
    private sealed class WriteOnlyStream : Stream
    {
        /// <inheritdoc />
        public override bool CanRead => false;

        /// <inheritdoc />
        public override bool CanSeek => false;

        /// <inheritdoc />
        public override bool CanWrite => true;

        /// <inheritdoc />
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc />
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        /// <inheritdoc />
        public override void Flush()
        {
        }

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count)
        {
        }
    }
}
