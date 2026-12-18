using System.Globalization;
using System.Text;
using System.Xml.Linq;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Svg;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Viewer.Tests.Imaging;

/// <summary>
///     Unit tests for the SVG sheet of the MontageBuilder unit: the same layout as the sheet of pixels, vector cells for the
///     inputs that can be written as SVG, PNG cells for the others, labels as text, unique ids, and limits.
/// </summary>
public class MontageBuilderSvgTests
{
    /// <summary>The SVG namespace.</summary>
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";

    /// <summary>
    ///     Writes a gradient PNG and probes it.
    /// </summary>
    /// <param name="directory">The directory.</param>
    /// <param name="name">The file name.</param>
    /// <returns>The facts about the file.</returns>
    private static SourceInfo CreatePng(TempDirectory directory, string name)
    {
        var path = directory.Combine(name);
        using var surface = FixtureFactory.CreateGradient();
        PngCodec.Save(surface, path);
        return SourceLoader.Probe(path);
    }

    /// <summary>
    ///     Copies a fixture into a directory and probes it.
    /// </summary>
    /// <param name="directory">The directory.</param>
    /// <param name="fixture">The fixture, below the fixtures folder.</param>
    /// <param name="name">The file name in the directory; the name of the fixture when <see langword="null"/>.</param>
    /// <returns>The facts about the file.</returns>
    private static SourceInfo CopyFixture(TempDirectory directory, string fixture, string? name = null)
    {
        var path = directory.Combine(name ?? Path.GetFileName(fixture));
        File.Copy(FixtureFactory.FixturePath(fixture), path);
        return SourceLoader.Probe(path);
    }

    /// <summary>
    ///     Creates a request with small cells.
    /// </summary>
    /// <param name="output">The output path.</param>
    /// <param name="labels"><see langword="true"/> to label the cells.</param>
    /// <param name="columns">The number of columns, or 0 for as square as possible.</param>
    /// <param name="cell">The width and height of a cell.</param>
    /// <returns>The request.</returns>
    private static MontageRequest CreateRequest(string output, bool labels = false, int columns = 0, int cell = 96)
    {
        var sheet = new SheetOptions { Columns = columns, CellWidth = cell, CellHeight = cell, Spacing = 6, Padding = 5, Labels = labels };
        return new MontageRequest(output) { Sheet = sheet };
    }

    /// <summary>
    ///     Parses an SVG sheet.
    /// </summary>
    /// <param name="path">The path of the sheet.</param>
    /// <returns>The document.</returns>
    private static XDocument Parse(string path) => XDocument.Parse(File.ReadAllText(path));

    /// <summary>
    ///     Gets the rectangles of the clip paths of the spliced pictures and the <c>image</c> elements, by cell: the image
    ///     area of every cell of the sheet, in order of appearance.
    /// </summary>
    /// <param name="document">The sheet.</param>
    /// <returns>The x, y, width, and height of each.</returns>
    private static List<(double X, double Y, double Width, double Height)> CellRectangles(XDocument document)
    {
        var list = new List<(double, double, double, double)>();
        foreach (var node in document.Root!.Elements().Where(e => e.Name != Svg + "rect" && e.Name != Svg + "text"))
        {
            var rect = node.Name == Svg + "image" ? node : node.Element(Svg + "clipPath")!.Element(Svg + "rect")!;
            double Number(string name) => double.Parse(rect.Attribute(name)!.Value, CultureInfo.InvariantCulture);
            list.Add((Number("x"), Number("y"), Number("width"), Number("height")));
        }

        return list;
    }

    /// <summary>
    ///     Test that an SVG sheet has the layout of the sheet of pixels: the same cell rectangles, the same size, and the
    ///     same positions and sizes in the result.
    /// </summary>
    [Fact]
    public void MontageBuilder_Execute_SvgSheet_HasTheLayoutOfTheSheetOfPixels()
    {
        // Arrange: a diagram, an equation, a picture, and a drawing in two columns with labels
        using var directory = new TempDirectory();
        SourceInfo[] infos =
        [
            CopyFixture(directory, "mermaid/flow.mmd"),
            CopyFixture(directory, "mathml/quadratic.mml"),
            CreatePng(directory, "a.png"),
            CopyFixture(directory, "shapes.svg"),
            CreatePng(directory, "b.png")
        ];
        var raster = MontageBuilder.Execute(infos, CreateRequest(directory.Combine("sheet.png"), true, 2));

        // Act
        var vector = MontageBuilder.Execute(infos, CreateRequest(directory.Combine("sheet.svg"), true, 2));

        // Assert: the geometry, and the position and loaded size of every cell, are equal
        Assert.Equal(raster.Layout, vector.Layout);
        Assert.Equal((raster.Layout.Width, raster.Layout.Height), (vector.Written.Width, vector.Written.Height));
        Assert.Equal(OutputFormat.Svg, vector.Written.Format);
        Assert.Equal(raster.Cells.Select(c => (c.Index, c.X, c.Y, c.Label)), vector.Cells.Select(c => (c.Index, c.X, c.Y, c.Label)));

        // The sheet is the size of the layout, and each cell's rectangle in the SVG is the image area of the layout
        var document = Parse(directory.Combine("sheet.svg"));
        Assert.Equal(raster.Layout.Width.ToString(CultureInfo.InvariantCulture), document.Root!.Attribute("width")!.Value);
        Assert.Equal($"0 0 {raster.Layout.Width} {raster.Layout.Height}", document.Root.Attribute("viewBox")!.Value);
        var rectangles = CellRectangles(document);
        Assert.Equal(raster.Cells.Count, rectangles.Count);
        for (var i = 0; i < rectangles.Count; i++)
        {
            // A picture is clipped to what it shows, which is the cell unless the picture is letterboxed inside it (the drawing of
            // the fourth cell has another aspect ratio); every other cell is exactly the image area of the layout
            var (x, y, width, height) = ((double)raster.Cells[i].X, (double)raster.Cells[i].Y, (double)raster.Layout.CellWidth, (double)raster.Layout.CellHeight);
            if (i == 3)
            {
                Assert.True(rectangles[i].X >= x && rectangles[i].Y >= y, "the clip starts inside the cell");
                Assert.True(rectangles[i].X + rectangles[i].Width <= x + width + 1e-6 && rectangles[i].Y + rectangles[i].Height <= y + height + 1e-6, "the clip ends inside the cell");
            }
            else
            {
                Assert.Equal((x, y, width, height), rectangles[i]);
            }
        }
    }

    /// <summary>
    ///     Test that the inputs that can be written as SVG stay vector: no PNG picture, their text is <c>text</c>, and each
    ///     cell reports the mode <c>vector</c>.
    /// </summary>
    [Fact]
    public void MontageBuilder_Execute_SvgSheet_VectorInputs_StayVector()
    {
        // Arrange: one of each kind that has an SVG producer
        using var directory = new TempDirectory();
        SourceInfo[] infos =
        [
            CopyFixture(directory, "mermaid/flow.mmd"),
            CopyFixture(directory, "plantuml/sequence.puml"),
            CopyFixture(directory, "mathml/quadratic.mml"),
            CopyFixture(directory, "baskets.vl.json"),
            CopyFixture(directory, "shapes.svg")
        ];

        // Act
        var result = MontageBuilder.Execute(infos, CreateRequest(directory.Combine("sheet.svg"), true, 3, 160));

        // Assert: every cell is vector, and the sheet holds no picture at all
        Assert.All(result.Cells, cell => Assert.Equal(SvgFlattener.VectorMode, cell.Mode));
        var text = File.ReadAllText(directory.Combine("sheet.svg"));
        Assert.DoesNotContain("data:image", text, StringComparison.Ordinal);
        var document = XDocument.Parse(text);
        Assert.Empty(document.Descendants(Svg + "image"));
        Assert.True(document.Descendants(Svg + "text").Count() > infos.Length, "the diagrams and the labels are text");
        Assert.Equal(["flow.mmd", "sequence.puml", "quadratic.mml", "baskets.vl.json", "shapes.svg"], result.Cells.Select(c => c.Label));
    }

    /// <summary>
    ///     Test that the inputs that cannot be written as SVG are PNG pictures of the cell, with the pixels the sheet of
    ///     pixels has there, and the mode <c>raster</c>.
    /// </summary>
    [Theory]
    [InlineData(FitMode.Contain)]
    [InlineData(FitMode.Stretch)]
    public void MontageBuilder_Execute_SvgSheet_RasterInputs_ArePngPicturesOfTheCell(FitMode fit)
    {
        // Arrange: a picture whose aspect ratio is not the cell's, a PDF page, and a model, in a sheet with a background
        using var directory = new TempDirectory();
        var pdf = SourceLoader.Probe(FixtureFactory.WriteSource(directory.Path, "pdf"));
        SourceInfo[] infos = [CreatePng(directory, "a.png"), pdf, CopyFixture(directory, "cube.scad")];
        var sheetOptions = new SheetOptions
        {
            Columns = 3,
            CellWidth = 80,
            CellHeight = 60,
            Spacing = 4,
            Padding = 4,
            Fit = fit,
            Background = new Rgba32(0x20, 0x40, 0x60, 255)
        };
        var raster = MontageBuilder.Execute(infos, new MontageRequest(directory.Combine("sheet.png")) { Sheet = sheetOptions });

        // Act
        var vector = MontageBuilder.Execute(infos, new MontageRequest(directory.Combine("sheet.svg")) { Sheet = sheetOptions });

        // Assert: every cell is a PNG picture at its cell, whose pixels are those of the sheet of pixels
        Assert.All(vector.Cells, cell => Assert.Equal(SvgFlattener.RasterMode, cell.Mode));
        var images = Parse(directory.Combine("sheet.svg")).Root!.Elements(Svg + "image").ToList();
        Assert.Equal(3, images.Count);
        using var sheet = PngCodec.Load(directory.Combine("sheet.png"));
        for (var i = 0; i < images.Count; i++)
        {
            var href = images[i].Attribute("{http://www.w3.org/1999/xlink}href")?.Value ?? images[i].Attribute("href")!.Value;
            Assert.StartsWith("data:image/png;base64,", href, StringComparison.Ordinal);
            using var picture = PngCodec.Load(new MemoryStream(Convert.FromBase64String(href["data:image/png;base64,".Length..])));
            Assert.Equal((80, 60), (picture.Width, picture.Height));
            var (x, y) = (raster.Cells[i].X, raster.Cells[i].Y);
            Assert.Equal((x, y), (int.Parse(images[i].Attribute("x")!.Value, CultureInfo.InvariantCulture), int.Parse(images[i].Attribute("y")!.Value, CultureInfo.InvariantCulture)));
            for (var py = 0; py < 60; py++)
            {
                for (var px = 0; px < 80; px++)
                {
                    Assert.Equal(sheet[x + px, y + py], picture[px, py]);
                }
            }
        }
    }

    /// <summary>
    ///     Test that a sheet of pixels reports every cell as raster, so the result is the same shape for both.
    /// </summary>
    [Fact]
    public void MontageBuilder_Execute_PixelSheet_ReportsEveryCellAsRaster()
    {
        // Arrange
        using var directory = new TempDirectory();
        SourceInfo[] infos = [CopyFixture(directory, "mermaid/flow.mmd"), CreatePng(directory, "a.png")];

        // Act
        var result = MontageBuilder.Execute(infos, CreateRequest(directory.Combine("sheet.png")));

        // Assert
        Assert.All(result.Cells, cell => Assert.Equal(SvgFlattener.RasterMode, cell.Mode));
    }

    /// <summary>
    ///     Test that <c>--format svg</c> (the format of the write options) writes an SVG whatever the extension says.
    /// </summary>
    [Fact]
    public void MontageBuilder_Execute_FormatSvg_WritesSvgWhateverTheExtension()
    {
        // Arrange
        using var directory = new TempDirectory();
        SourceInfo[] infos = [CopyFixture(directory, "mathml/quadratic.mml")];
        var request = CreateRequest(directory.Combine("sheet.out")) with { Write = WriteOptions.Default with { Format = OutputFormat.Svg } };

        // Act
        var result = MontageBuilder.Execute(infos, request);

        // Assert
        Assert.Equal(OutputFormat.Svg, result.Written.Format);
        Assert.Equal(Svg + "svg", Parse(directory.Combine("sheet.out")).Root!.Name);
    }

    /// <summary>
    ///     Test that a label is a <c>text</c> element at the position, size, and color of the label of the sheet of pixels,
    ///     in the font chain of the producers, with its characters escaped, and that its cell has the label as a title.
    /// </summary>
    [Theory]
    [InlineData(255, "#000000")]
    [InlineData(0, "#ffffff")]
    public void MontageBuilder_Execute_SvgSheet_Labels_AreEscapedTextAtTheLabelPosition(int backgroundLevel, string color)
    {
        // Arrange: a file whose name has characters XML escapes
        using var directory = new TempDirectory();
        var info = CreatePng(directory, "a&b'c.png");
        var background = new Rgba32((byte)backgroundLevel, (byte)backgroundLevel, (byte)backgroundLevel, 255);
        var request = CreateRequest(directory.Combine("sheet.svg"), true, 1, 120) with
        {
            Sheet = CreateRequest(directory.Combine("sheet.svg"), true, 1, 120).Sheet with { Background = background }
        };

        // Act
        var result = MontageBuilder.Execute([info], request);

        // Assert: the text is escaped in the file and read back as the file name
        var text = File.ReadAllText(directory.Combine("sheet.svg"));
        Assert.Contains("a&amp;b", text, StringComparison.Ordinal);
        var document = XDocument.Parse(text);
        var label = Assert.Single(document.Root!.Elements(Svg + "text"));
        Assert.Equal("a&b'c.png", label.Value);

        // It is where the label of the sheet of pixels is: centered under the cell, on the baseline of the strip
        var placement = ContactSheet.PlaceLabel("a&b'c.png", result.Cells[0].X, result.Cells[0].Y + result.Layout.CellHeight, result.Layout.CellWidth, background);
        Assert.Equal(placement.X, double.Parse(label.Attribute("x")!.Value, CultureInfo.InvariantCulture), 3);
        Assert.Equal(placement.Baseline, double.Parse(label.Attribute("y")!.Value, CultureInfo.InvariantCulture), 3);
        Assert.Equal("middle", label.Attribute("text-anchor")!.Value);
        Assert.Equal(ContactSheet.LabelFontSize.ToString(CultureInfo.InvariantCulture), label.Attribute("font-size")!.Value);
        Assert.Equal(color, label.Attribute("fill")!.Value);
        Assert.StartsWith("'Liberation Sans', Arial, Helvetica", label.Attribute("font-family")!.Value, StringComparison.Ordinal);
        Assert.EndsWith("sans-serif", label.Attribute("font-family")!.Value, StringComparison.Ordinal);

        // The cell has the full name as its title
        Assert.Equal("a&b'c.png", Assert.Single(document.Root.Elements(Svg + "image")).Element(Svg + "title")!.Value);
    }

    /// <summary>
    ///     Test that a label too wide for its cell is cut as it is on pixels, and that a sheet without labels has no text of its own.
    /// </summary>
    [Fact]
    public void MontageBuilder_Execute_SvgSheet_Labels_AreCutToTheCellAndAbsentWithoutLabels()
    {
        // Arrange
        using var directory = new TempDirectory();
        var info = CreatePng(directory, "a-very-long-file-name-that-does-not-fit.png");

        // Act
        MontageBuilder.Execute([info], CreateRequest(directory.Combine("labeled.svg"), true, 1, 64));
        MontageBuilder.Execute([info], CreateRequest(directory.Combine("plain.svg"), false, 1, 64));

        // Assert
        var label = Assert.Single(Parse(directory.Combine("labeled.svg")).Root!.Elements(Svg + "text"));
        Assert.EndsWith("...", label.Value, StringComparison.Ordinal);
        Assert.True(label.Value.Length < "a-very-long-file-name-that-does-not-fit.png".Length);
        Assert.Empty(Parse(directory.Combine("plain.svg")).Descendants(Svg + "text"));
    }

    /// <summary>
    ///     Test that the ids of the sheet are unique when the same diagram is in two cells, and that the references to them
    ///     are rewritten with them.
    /// </summary>
    [Fact]
    public void MontageBuilder_Execute_SvgSheet_TwoCopiesOfOneDiagram_HaveUniqueIds()
    {
        // Arrange: the same diagram twice, and a chart (which has clip paths and gradients) twice
        using var directory = new TempDirectory();
        var flow = CopyFixture(directory, "mermaid/flow.mmd");
        var chart = CopyFixture(directory, "baskets.vl.json");
        SourceInfo[] infos = [flow, flow, chart, chart];

        // Act
        MontageBuilder.Execute(infos, CreateRequest(directory.Combine("sheet.svg"), true, 2, 200));

        // Assert: no id is used twice, and every reference of a paint, clip path, or link finds an id of the sheet
        var text = File.ReadAllText(directory.Combine("sheet.svg"));
        var document = XDocument.Parse(text);
        var ids = document.Descendants().Select(e => e.Attribute("id")?.Value).Where(id => id is not null).Select(id => id!).ToList();
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
        Assert.Contains(ids, id => id.StartsWith("cell1-", StringComparison.Ordinal));
        Assert.Contains(ids, id => id.StartsWith("cell2-", StringComparison.Ordinal));
        Assert.Contains(ids, id => id.StartsWith("cell4-", StringComparison.Ordinal));
        var known = new HashSet<string>(ids, StringComparer.Ordinal);
        foreach (var match in System.Text.RegularExpressions.Regex.Matches(text, "url\\(#([^)]+)\\)").Select(m => m.Groups[1].Value))
        {
            Assert.Contains(match, known);
        }
    }

    /// <summary>
    ///     Test that a limit on the size of the sheet fails with <c>size-limit</c> and writes nothing, and that the limit must
    ///     be positive.
    /// </summary>
    [Fact]
    public void MontageBuilder_Execute_SvgSheet_OverTheOutputLimit_FailsWithSizeLimitAndWritesNothing()
    {
        // Arrange: a sheet of a diagram and a picture, with a limit that only a nearly empty sheet fits
        using var directory = new TempDirectory();
        SourceInfo[] infos = [CopyFixture(directory, "mermaid/flow.mmd"), CreatePng(directory, "a.png")];
        var output = directory.Combine("sheet.svg");

        // Act
        var vectorTooLarge = Assert.Throws<ViewerException>(() => MontageBuilder.Execute([infos[0]], CreateRequest(output) with { MaxOutputBytes = 500 }));
        var pictureTooLarge = Assert.Throws<ViewerException>(() => MontageBuilder.Execute([infos[1]], CreateRequest(output) with { MaxOutputBytes = 50 }));
        var textTooLarge = Assert.Throws<ViewerException>(() => MontageBuilder.Execute([infos[1]], CreateRequest(output, true) with { MaxOutputBytes = 330 }));
        var notPositive = Assert.Throws<ArgumentOutOfRangeException>(() => MontageBuilder.Execute(infos, CreateRequest(output) with { MaxOutputBytes = 0 }));

        // Assert
        Assert.All([vectorTooLarge, pictureTooLarge, textTooLarge], ex => Assert.Equal(ErrorCodes.SizeLimit, ex.Code));
        Assert.Contains("500 bytes", vectorTooLarge.Message, StringComparison.Ordinal);
        Assert.Equal("request.MaxOutputBytes", notPositive.ParamName);
        Assert.False(File.Exists(output));
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));
    }

    /// <summary>
    ///     Test that a sheet whose raster cells would give it more elements than the SVG reader accepts fails with
    ///     <c>size-limit</c> before anything is written, and that a sheet that exactly fills the limit is written and read back.
    /// </summary>
    [Fact]
    public void MontageBuilder_Execute_SvgSheet_RasterCellsOverTheElementLimit_FailSizeLimitAndWriteNothing()
    {
        // Arrange: the same tiny picture in 6 cells; the limit is lowered to 12 elements (the root, the background, and two for
        // each of 5 cells), 17 with labels
        using var directory = new TempDirectory();
        var info = CreatePng(directory, "a.png");
        var output = directory.Combine("sheet.svg");
        MontageRequest Request(bool labels) => CreateRequest(output, labels, 0, 16) with { MaxElements = labels ? 17 : 12 };

        // Act
        var fits = MontageBuilder.Execute(Enumerable.Repeat(info, 5).ToList(), Request(false));
        var count = Parse(output).Descendants().Count();
        File.Delete(output);
        var fitsLabeled = MontageBuilder.Execute(Enumerable.Repeat(info, 5).ToList(), Request(true));
        var countLabeled = Parse(output).Descendants().Count();
        File.Delete(output);
        var tooMany = Assert.Throws<ViewerException>(() => MontageBuilder.Execute(Enumerable.Repeat(info, 6).ToList(), Request(false)));
        var tooManyLabeled = Assert.Throws<ViewerException>(() => MontageBuilder.Execute(Enumerable.Repeat(info, 6).ToList(), Request(true)));

        // Assert: the limit is met exactly, and one cell more is refused with the stable code before anything is written
        Assert.Equal((5, 12, 5, 17), (fits.Cells.Count, count, fitsLabeled.Cells.Count, countLabeled));
        Assert.Equal(ErrorCodes.SizeLimit, tooMany.Code);
        Assert.Equal(ErrorCodes.SizeLimit, tooManyLabeled.Code);
        Assert.Contains("12 elements", tooMany.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));
    }

    /// <summary>
    ///     Test that a sheet with a picture of about 7.7 million characters, more than the SVG reader's document budget, is
    ///     written and read back, because embedded image data has a budget of its own (64 MiB of characters).
    /// </summary>
    [Fact]
    public void MontageBuilder_Execute_SvgSheet_PictureOverTheDocumentBudget_IsWrittenAndReadBack()
    {
        // Arrange: a picture of noise whose data URI is about 7.7 million characters
        using var directory = new TempDirectory();
        var path = directory.Combine("noise.png");
        using (var noise = new Surface(1600, 1200))
        {
            var random = new Random(7);
            for (var y = 0; y < noise.Height; y++)
            {
                for (var x = 0; x < noise.Width; x++)
                {
                    noise[x, y] = new Rgba32((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), 255);
                }
            }

            PngCodec.Save(noise, path);
        }

        var output = directory.Combine("sheet.svg");

        // Act
        var result = MontageBuilder.Execute([SourceLoader.Probe(path)], CreateRequest(output, false, 0, 1600));
        using var stream = File.OpenRead(output);
        using var drawn = SvgCodec.Load(stream, 40, 30);

        // Assert: the file is over the budget of the rest of a document, is written, and is read and drawn by the library
        Assert.True(new FileInfo(output).Length > 5_000_000);
        Assert.Equal(SvgFlattener.RasterMode, result.Cells[0].Mode);
        Assert.Equal(255, drawn[20, 15].A);
    }

    /// <summary>
    ///     Test that a sheet with more characters that are not embedded image data than the SVG reader accepts (5,000,000)
    ///     fails with <c>size-limit</c> before anything is written, although the limit of the request is 64 MiB.
    /// </summary>
    [Fact]
    public void MontageBuilder_Execute_SvgSheet_ContentOverTheDocumentBudget_FailsSizeLimitAndWritesNothing()
    {
        // Arrange: two drawings of about 3 million characters of ids each (each is readable alone)
        using var directory = new TempDirectory();
        var body = string.Concat(Enumerable.Range(0, 3).Select(i => $"<rect id='{i}{new string('a', 990_000)}' width='1' height='1'/>"));
        SourceInfo[] infos =
        [
            SourceLoader.Probe(FixtureFactory.WriteText(directory.Path, "a.svg", $"<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'>{body}</svg>")),
            SourceLoader.Probe(FixtureFactory.WriteText(directory.Path, "b.svg", $"<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'>{body}</svg>"))
        ];
        var output = directory.Combine("sheet.svg");

        // Act
        var ex = Assert.Throws<ViewerException>(() => MontageBuilder.Execute(infos, CreateRequest(output)));

        // Assert
        Assert.Equal(MontageRequest.MaxSvgBytes, new MontageRequest(output).MaxOutputBytes);
        Assert.Equal(ErrorCodes.SizeLimit, ex.Code);
        Assert.Contains("5000000 characters that are not embedded image data", ex.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
    }
    /// <summary>
    ///     Test that a picture that would nest the sheet deeper than the SVG reader accepts is a PNG picture of its cell with
    ///     the note <c>svg-montage-vector-fallback</c>, and that the sheet is still a sheet the reader accepts.
    /// </summary>
    [Fact]
    public void MontageBuilder_Execute_SvgSheet_PictureThatIsTooDeep_FallsBackToPng()
    {
        // Arrange: a drawing of 97 nested groups, which nests the sheet more than 100 levels deep once it is spliced
        using var directory = new TempDirectory();
        var deep = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='40' height='30' viewBox='0 0 40 30'>");
        deep.Insert(deep.Length, string.Concat(Enumerable.Repeat("<g>", 97)));
        deep.Append("<rect width='20' height='20' fill='#c00'/>");
        deep.Insert(deep.Length, string.Concat(Enumerable.Repeat("</g>", 97)));
        deep.Append("</svg>");
        var info = SourceLoader.Probe(FixtureFactory.WriteText(directory.Path, "deep.svg", deep.ToString()));
        SourceInfo[] infos = [info, CopyFixture(directory, "shapes.svg")];

        // Act
        var result = MontageBuilder.Execute(infos, CreateRequest(directory.Combine("sheet.svg")));

        // Assert: the deep one is a PNG picture with a note, the other stays vector
        Assert.Equal([SvgFlattener.RasterMode, SvgFlattener.VectorMode], result.Cells.Select(c => c.Mode));
        var note = Assert.Single(result.Cells[0].Diagnostics, d => d.Code == MontageBuilder.VectorFallbackCode);
        Assert.Equal("warning", note.Severity);
        Assert.Contains("deep.svg", note.Message, StringComparison.Ordinal);
        Assert.Contains("levels deep", note.Message, StringComparison.Ordinal);
        Assert.Empty(result.Cells[1].Diagnostics);
        Assert.Single(Parse(directory.Combine("sheet.svg")).Root!.Elements(Svg + "image"));
    }

    /// <summary>
    ///     Test that an SVG drawing that links a file only CanvasNet draws stays vector (its link is spliced), that one that
    ///     links a raster is self-contained in the sheet, and that one that refers to a file that is not there is a PNG
    ///     picture with a note.
    /// </summary>
    [Fact]
    public void MontageBuilder_Execute_SvgSheet_LinkingDrawing_IsSelfContainedOrFallsBack()
    {
        // Arrange: a drawing that links a diagram and a raster, and one that links a missing file
        using var directory = new TempDirectory();
        File.Copy(FixtureFactory.FixturePath("mermaid/flow.mmd"), directory.Combine("flow.mmd"));
        using (var surface = FixtureFactory.CreateGradient())
        {
            PngCodec.Save(surface, directory.Combine("pic.png"));
        }

        var linking = FixtureFactory.WriteText(
            directory.Path,
            "linking.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink' width='200' height='100' viewBox='0 0 200 100'>"
            + "<image href='flow.mmd' x='0' y='0' width='100' height='100'/><image href='pic.png' x='110' y='10' width='80' height='60'/></svg>");
        var missing = FixtureFactory.WriteText(
            directory.Path,
            "missing.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' width='50' height='50'><image href='missing.png' width='50' height='50'/></svg>");

        // Act
        var result = MontageBuilder.Execute([SourceLoader.Probe(linking), SourceLoader.Probe(missing)], CreateRequest(directory.Combine("sheet.svg"), false, 2, 128));

        // Assert: the linking drawing is vector, with the diagram spliced and the raster embedded; the other falls back
        Assert.Equal(SvgFlattener.VectorMode, result.Cells[0].Mode);
        var text = File.ReadAllText(directory.Combine("sheet.svg"));
        Assert.DoesNotContain("flow.mmd", text, StringComparison.Ordinal);
        Assert.DoesNotContain("pic.png", text, StringComparison.Ordinal);
        Assert.Equal(SvgFlattener.RasterMode, result.Cells[1].Mode);
        Assert.Contains(result.Cells[1].Diagnostics, d => d.Code == MontageBuilder.VectorFallbackCode);
    }

    /// <summary>
    ///     Test that <see cref="MontageRequest.Strict"/> makes a drawing that loses content when it is written as SVG, or whose
    ///     linked SVG file does, fail the sheet with <c>unsupported-feature</c> and write nothing, where without it the cell
    ///     stays vector and reports the loss.
    /// </summary>
    [Fact]
    public void MontageBuilder_Execute_SvgSheet_Strict_FailsOnLossInADrawingOrALinkedDrawing()
    {
        // Arrange: a drawing with an unknown element, and a drawing that links a drawing with one
        using var directory = new TempDirectory();
        var lossy = FixtureFactory.WriteText(
            directory.Path, "lossy.svg", "<svg xmlns='http://www.w3.org/2000/svg' width='40' height='30'><bogus/><rect width='10' height='10'/></svg>");
        var outer = FixtureFactory.WriteText(
            directory.Path,
            "outer.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' width='40' height='30'><image href='lossy.svg' width='40' height='30'/></svg>");
        var output = directory.Combine("sheet.svg");

        // Act
        var lenient = MontageBuilder.Execute([SourceLoader.Probe(lossy)], CreateRequest(output));
        var direct = Assert.Throws<ViewerException>(() => MontageBuilder.Execute([SourceLoader.Probe(lossy)], CreateRequest(output) with { Strict = true }));
        File.Delete(output);
        var linked = Assert.Throws<ViewerException>(() => MontageBuilder.Execute([SourceLoader.Probe(outer)], CreateRequest(output) with { Strict = true }));

        // Assert: the loss is a note without --strict, an error with it, and nothing is written by the failures
        Assert.Equal(SvgFlattener.VectorMode, lenient.Cells[0].Mode);
        Assert.Contains(lenient.Cells[0].Diagnostics, d => d.Code == "svg-unknown-element");
        Assert.Equal(ErrorCodes.UnsupportedFeature, direct.Code);
        Assert.Equal(ErrorCodes.UnsupportedFeature, linked.Code);
        Assert.False(File.Exists(output));
    }

    /// <summary>
    ///     Test that every page of a document is a cell of an SVG sheet, labeled with its page, as a PNG picture.
    /// </summary>
    [Fact]
    public void MontageBuilder_Execute_SvgSheet_DocumentPage_IsLabeledAndRaster()
    {
        // Arrange
        using var directory = new TempDirectory();
        var info = SourceLoader.Probe(FixtureFactory.WriteSource(directory.Path, "pdf"));

        // Act
        var result = MontageBuilder.Execute([info], CreateRequest(directory.Combine("sheet.svg"), true));

        // Assert
        var cell = Assert.Single(result.Cells);
        Assert.Equal(SvgFlattener.RasterMode, cell.Mode);
        Assert.EndsWith(" p1", cell.Label, StringComparison.Ordinal);
        Assert.Equal(cell.Label, Assert.Single(Parse(directory.Combine("sheet.svg")).Root!.Elements(Svg + "text")).Value);
    }

    /// <summary>
    ///     Test that the sheet of an SVG output refuses an output that is an input, as the sheet of pixels does, and does not
    ///     overwrite with no-clobber.
    /// </summary>
    [Fact]
    public void MontageBuilder_Execute_SvgSheet_OutputIsAnInputOrExists_IsRefused()
    {
        // Arrange
        using var directory = new TempDirectory();
        var drawing = CopyFixture(directory, "shapes.svg");
        var existing = directory.Combine("sheet.svg");
        File.WriteAllText(existing, "kept");

        // Act
        var same = Assert.Throws<ViewerException>(() => MontageBuilder.Execute([drawing], CreateRequest(drawing.Path)));
        var exists = Assert.Throws<ViewerException>(
            () => MontageBuilder.Execute([drawing], CreateRequest(existing) with { Write = WriteOptions.Default with { NoClobber = true } }));

        // Assert
        Assert.Equal(ErrorCodes.SameInputOutput, same.Code);
        Assert.Equal(ErrorCodes.OutputExists, exists.Code);
        Assert.Equal("kept", File.ReadAllText(existing));
    }
}
