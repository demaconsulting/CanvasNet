using System.Text.RegularExpressions;
using DemaConsulting.CanvasNet.Svg;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Viewer.Tests.Imaging;

/// <summary>
///     Unit tests for the vector composition of the SvgFlattener unit: how the pictures that can be written as SVG (and the
///     SVG files) are spliced into the typed model of the copy, which the SVG writer then writes.
/// </summary>
public class SvgFlattenerVectorTests
{
    /// <summary>The pattern of a PNG data URI in the copy.</summary>
    private static readonly Regex PngUri = new("data:image/png;base64,[A-Za-z0-9+/=]+", RegexOptions.None, TimeSpan.FromSeconds(5));

    /// <summary>
    ///     Writes an SVG drawing of 200 by 100 units with the given markup.
    /// </summary>
    /// <param name="directory">The folder.</param>
    /// <param name="name">The file name.</param>
    /// <param name="body">The markup inside the root element.</param>
    /// <param name="rootAttributes">More attributes of the root.</param>
    /// <returns>The path of the file.</returns>
    private static string WriteSvg(TempDirectory directory, string name, string body, string rootAttributes = "")
    {
        return FixtureFactory.WriteText(
            directory.Path,
            name,
            "<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink' viewBox='0 0 200 100' width='200' height='100' "
            + $"{rootAttributes}>{body}</svg>");
    }

    /// <summary>
    ///     Copies the Mermaid diagram of the fixtures into a folder.
    /// </summary>
    /// <param name="directory">The folder.</param>
    /// <param name="name">The file name of the copy.</param>
    private static void CopyDiagram(TempDirectory directory, string name = "flow.mmd")
    {
        File.Copy(FixtureFactory.FixturePath("mermaid/flow.mmd"), directory.Combine(name));
    }

    /// <summary>
    ///     Flattens a drawing next to it.
    /// </summary>
    /// <param name="input">The path of the drawing.</param>
    /// <param name="output">The path of the copy.</param>
    /// <param name="selfContained">Whether the copy is self-contained.</param>
    /// <param name="strict">Whether the strict policy applies.</param>
    /// <param name="maxBytes">The output limit, or <see langword="null"/> for the default.</param>
    /// <returns>The result.</returns>
    private static FlattenResult Flatten(string input, string output, bool selfContained = false, bool strict = false, long? maxBytes = null)
    {
        return SvgFlattener.Execute(
            SourceLoader.Probe(input),
            new FlattenRequest(output)
            {
                SelfContained = selfContained,
                Strict = strict,
                MaxOutputBytes = maxBytes ?? FlattenRequest.DefaultMaxOutputBytes
            });
    }

    /// <summary>
    ///     Reads a copy back into the typed model, as any reader of the copy does.
    /// </summary>
    /// <param name="path">The path of the copy.</param>
    /// <returns>The model.</returns>
    private static SvgDocument ReadCopy(string path)
    {
        return SvgReader.Read(File.ReadAllText(path));
    }

    /// <summary>
    ///     Enumerates a node and everything below it, each node before its children.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The nodes.</returns>
    private static IEnumerable<SvgNode> All(SvgNode node)
    {
        yield return node;
        foreach (var child in node.GetChildren().SelectMany(All))
        {
            yield return child;
        }
    }

    /// <summary>
    ///     Gets every id of a drawing and every id it refers to.
    /// </summary>
    /// <param name="document">The model of the copy.</param>
    /// <returns>The ids and the references.</returns>
    private static (List<string> Ids, List<string> References) IdsAndReferences(SvgDocument document)
    {
        var nodes = All(document.Root).ToList();
        var ids = nodes.Select(n => n.Id).OfType<string>().ToList();
        var references = new List<string>();
        foreach (var node in nodes)
        {
            if (node is SvgElement element)
            {
                references.AddRange(new[] { element.Style.Fill, element.Style.Stroke }
                    .Select(paint => paint is { Kind: SvgValueKind.Value, Value: SvgPaintReference reference } ? reference.Server.Id : null).OfType<string>());
                if (element.Style.ClipPath.Kind == SvgValueKind.Value)
                {
                    references.Add(element.Style.ClipPath.Value.Id);
                }

                if (element.Style.Mask.Kind == SvgValueKind.Value)
                {
                    references.Add(element.Style.Mask.Value.Id);
                }
                if (element.Style.MarkerEnd.Kind == SvgValueKind.Value)
                {
                    references.Add(element.Style.MarkerEnd.Value.Id);
                }
            }

            if (node is SvgUse { Href: { } use })
            {
                references.Add(use.Id);
            }
        }

        return (ids, references);
    }

    /// <summary>
    ///     Counts the <c>image</c> elements of a copy that hold a PNG picture.
    /// </summary>
    /// <param name="document">The model of the copy.</param>
    /// <returns>The number of images whose link is a PNG <c>data:</c> URI.</returns>
    private static int PngImages(SvgDocument document)
    {
        return All(document.Root).OfType<SvgImage>().Count(image => image.Href is { Kind: SvgHrefKind.Data } href && href.Raw.StartsWith("data:image/png", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Test that the attributes of the <c>image</c> element (opacity, transform, class, clip path, mask, id) are carried
    ///     to the group that replaces it, and the copy is the SVG writer's, readable again.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_ImageAttributes_AreCarriedToTheGroup()
    {
        // Arrange
        using var directory = new TempDirectory();
        CopyDiagram(directory);
        var input = WriteSvg(
            directory,
            "a.svg",
            "<defs><clipPath id='cut'><rect width='50' height='30'/></clipPath></defs>"
            + "<image id='pic' class='figure' opacity='0.5' transform='translate(4 6)' clip-path='url(#cut)' href='flow.mmd' x='10' y='10' width='80' height='60'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var result = Flatten(input, output);

        // Assert: the group has the attributes and the picture is inside it
        var group = All(ReadCopy(output).Root).OfType<SvgGroup>().Single(g => g.Id == "pic");
        Assert.Equal(["figure"], group.Class);
        Assert.Equal((0.5f, "cut"), (group.Style.Opacity.Value, group.Style.ClipPath.Value.Id));
        Assert.Equal(System.Numerics.Matrix3x2.CreateTranslation(4, 6), group.Transform);
        Assert.Contains(All(group), node => node is SvgText);
        Assert.DoesNotContain(All(group), node => node is SvgImage);
        Assert.Equal(SvgFlattener.VectorMode, Assert.Single(result.Replaced).Mode);
    }

    /// <summary>
    ///     Test that two copies of the same diagram, and the ids of the drawing itself, never collide: every id of the copy
    ///     is unique and every reference finds an id, also when the drawing already uses a prefix of the splice.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_TwoCopiesAndHostIds_AllIdsUniqueAndReferencesResolve()
    {
        // Arrange: a plain SVG file with a gradient, a clip path, and a marker (spliced with --self-contained), linked
        // twice, in a drawing that defines the same ids and one that looks like a prefix of the splice
        using var directory = new TempDirectory();
        FixtureFactory.WriteText(
            directory.Path,
            "badge.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 20 20'>"
            + "<defs><linearGradient id='grad'><stop offset='0' stop-color='red'/><stop offset='1' stop-color='blue'/></linearGradient>"
            + "<clipPath id='cut'><rect width='10' height='10'/></clipPath>"
            + "<marker id='arrow' markerWidth='4' markerHeight='4'><path d='M0 0 L4 2 L0 4 Z'/></marker></defs>"
            + "<rect width='20' height='20' fill='url(#grad)' clip-path='url(#cut)'/><path d='M0 0 L20 20' stroke='black' marker-end='url(#arrow)'/></svg>");
        var input = WriteSvg(
            directory,
            "board.svg",
            "<defs><linearGradient id='grad'><stop offset='0' stop-color='green'/></linearGradient><clipPath id='cut'><rect width='99' height='99'/></clipPath></defs>"
            + "<rect id='cnv1-clip' width='5' height='5' fill='url(#grad)' clip-path='url(#cut)'/>"
            + "<image href='badge.svg' x='10' y='10' width='40' height='40'/><image href='badge.svg' x='60' y='10' width='80' height='80'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var result = Flatten(input, output, selfContained: true);

        // Assert: the picture is spliced twice, with its own ids, and nothing collides
        var picture = Assert.Single(result.Replaced);
        Assert.Equal((2, SvgFlattener.VectorMode), (picture.Elements, picture.Mode));
        var (ids, references) = IdsAndReferences(ReadCopy(output));
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.Equal(1, ids.Count(id => id == "grad"));
        Assert.Equal(1, ids.Count(id => id == "cut"));
        Assert.Contains("cnv1-clip", ids);
        Assert.Equal(2, ids.Count(id => id.EndsWith("-arrow", StringComparison.Ordinal)));
        Assert.All(references, reference => Assert.Contains(reference, ids));
        Assert.Equal(2, references.Count(r => r.EndsWith("-arrow", StringComparison.Ordinal)));
    }

    /// <summary>
    ///     Test that an element that does not give its box as absolute numbers is embedded as a PNG picture with a warning,
    ///     and that a link used by one such element and one placeable element is both (mode mixed).
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_UnplaceableElement_FallsBackToPngAndWarns()
    {
        // Arrange: one element sized in percent, one in absolute units, of the same diagram
        using var directory = new TempDirectory();
        CopyDiagram(directory);
        var input = WriteSvg(directory, "a.svg", "<image href='flow.mmd' x='10' width='50%' height='40'/><image href='flow.mmd' x='10' y='50' width='80' height='40'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var result = Flatten(input, output);

        // Assert: one element is a PNG picture and the other the splice
        var picture = Assert.Single(result.Replaced);
        Assert.Equal((2, SvgFlattener.MixedMode), (picture.Elements, picture.Mode));
        var copy = ReadCopy(output);
        Assert.Equal(1, PngImages(copy));
        Assert.Contains(All(copy.Root), node => node is SvgText);
        var note = Assert.Single(result.Diagnostics);
        Assert.Equal(SvgFlattener.VectorFallbackCode, note.Code);
        Assert.Contains("absolute numbers", note.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that a link whose elements are all unplaceable is a PNG picture (mode raster).
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_OnlyUnplaceableElements_IsRaster()
    {
        // Arrange
        using var directory = new TempDirectory();
        CopyDiagram(directory);
        var input = WriteSvg(directory, "a.svg", "<image href='flow.mmd' width='50%' height='40'/>");

        // Act
        var result = Flatten(input, directory.Combine("flat.svg"));

        // Assert
        Assert.Equal(SvgFlattener.RasterMode, Assert.Single(result.Replaced).Mode);
        Assert.Single(PngUri.Matches(File.ReadAllText(directory.Combine("flat.svg"))));
    }

    /// <summary>
    ///     Test that the splice is counted against the output limit: a diagram that does not fit is refused with the code
    ///     <c>size-limit</c> and nothing is written.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_VectorOverOutputLimit_ThrowsSizeLimitAndWritesNothing()
    {
        // Arrange: a diagram of far more than 3000 bytes of SVG
        using var directory = new TempDirectory();
        CopyDiagram(directory);
        var input = WriteSvg(directory, "a.svg", "<image href='flow.mmd' width='80' height='60'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var ex = Assert.Throws<ViewerException>(() => Flatten(input, output, maxBytes: 3000));

        // Assert
        Assert.Equal(ErrorCodes.SizeLimit, ex.Code);
        Assert.False(File.Exists(output));
    }

    /// <summary>
    ///     Test that the splice is counted once for each element that links the picture, as the copy grows: two elements of a
    ///     diagram fit a limit that one element of a larger copy does not.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_ManyElementsOfOnePicture_CheckedAsTheCopyGrows()
    {
        // Arrange: measure one copy of the diagram, then allow slightly more than one and less than two
        using var directory = new TempDirectory();
        CopyDiagram(directory);
        var single = WriteSvg(directory, "one.svg", "<image href='flow.mmd' width='80' height='60'/>");
        var one = Flatten(single, directory.Combine("one-flat.svg"));
        var size = one.Bytes;
        var twice = WriteSvg(directory, "two.svg", "<image href='flow.mmd' width='80' height='60'/><image href='flow.mmd' x='100' width='80' height='60'/>");

        // Act
        var fits = Flatten(twice, directory.Combine("two-flat.svg"), maxBytes: (2 * size) + 4096);
        var ex = Assert.Throws<ViewerException>(() => Flatten(twice, directory.Combine("two-over.svg"), maxBytes: size + 1024));

        // Assert
        Assert.Equal(2, Assert.Single(fits.Replaced).Elements);
        Assert.Equal(ErrorCodes.SizeLimit, ex.Code);
    }

    /// <summary>
    ///     Test that a linked SVG file is left as a link in a default flatten (nothing needs to be replaced), and that a
    ///     self-contained flatten splices it into the copy instead of embedding it as a <c>data:</c> URI.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_PlainSvgFile_SplicedOnlyWhenSelfContained()
    {
        // Arrange
        using var directory = new TempDirectory();
        FixtureFactory.WriteText(
            directory.Path,
            "badge.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 20 20'><script>alert(1)</script><circle cx='10' cy='10' r='8' fill='teal'/></svg>");
        var input = WriteSvg(directory, "board.svg", "<image href='badge.svg' x='10' y='10' width='40' height='40'/>");

        // Act
        var plain = Flatten(input, directory.Combine("plain.svg"));
        var contained = Flatten(input, directory.Combine("contained.svg"), selfContained: true);

        // Assert: nothing to flatten by default; the self-contained copy has the circle, no script, and no data URI
        Assert.False(plain.Flattened);
        var picture = Assert.Single(contained.Replaced);
        Assert.Equal(("badge.svg", "svg", SvgFlattener.VectorMode), (picture.Href, picture.Format, picture.Mode));
        var copy = File.ReadAllText(directory.Combine("contained.svg"));
        Assert.Contains("<circle", copy, StringComparison.Ordinal);
        Assert.DoesNotContain("script", copy, StringComparison.Ordinal);
        Assert.DoesNotContain("data:", copy, StringComparison.Ordinal);
        Assert.Contains(contained.Diagnostics, d => d.Origin.SequenceEqual(["badge.svg"]) && d.Code.StartsWith("svg-", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Test that a self-contained flatten of a linked SVG file keeps the <c>font-family</c> and the <c>font-weight</c> of
    ///     its text (300 and 800 of Montserrat), written as the weight that was drawn, and that the pixels of the copy are the
    ///     pixels of the file drawn directly, so the Light and ExtraBold faces survive the flatten.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_LinkedSvgWithFontWeights_KeepsWeightsAndDrawsTheSameFaces()
    {
        // Arrange: a part with a light and an extra bold line of Montserrat, placed at its own size, and no installed fonts
        using var directory = new TempDirectory();
        const string PartBody = "<text x='5' y='30' font-size='24' font-family='Montserrat' font-weight='300'>Light</text>"
            + "<text x='5' y='70' font-size='24' font-family='Montserrat' font-weight='800'>Heavy</text>";
        var part = FixtureFactory.WriteText(
            directory.Path,
            "part.svg",
            $"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 200 100' width='200' height='100'>{PartBody}</svg>");
        var input = WriteSvg(directory, "board.svg", "<image href='part.svg' x='0' y='0' width='200' height='100'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var result = Flatten(input, output, selfContained: true);

        // Assert: spliced as vector, the weights and the family are in the copy as text of the model
        Assert.Equal(SvgFlattener.VectorMode, Assert.Single(result.Replaced).Mode);
        var texts = All(ReadCopy(output).Root).OfType<SvgText>().ToList();
        Assert.Equal(2, texts.Count);
        Assert.Equal([300f, 800f], texts.Select(t => t.Style.FontWeight.Value.Value));
        Assert.All(texts, t => Assert.Equal(["Montserrat"], t.Style.FontFamily.Value));

        // Assert: the copy draws exactly what the part draws (the same faces)
        var options = new SvgLoadOptions { UseSystemFonts = false };
        using var directStream = File.OpenRead(part);
        using var direct = SvgCodec.Load(directStream, 200, 100, null, options);
        using var copyStream = File.OpenRead(output);
        using var flat = SvgCodec.Load(copyStream, 200, 100, null, options);
        for (var y = 0; y < direct.Height; y++)
        {
            for (var x = 0; x < direct.Width; x++)
            {
                Assert.Equal(direct[x, y], flat[x, y]);
            }
        }
    }

    /// <summary>
    ///     Test that a linked SVG file that links diagrams is spliced as vector graphics with its diagrams inside it, in a
    ///     default flatten too: one SVG, no PNG picture and no link left.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_CompositeSvgFile_SplicedWithItsDiagramsAsVector()
    {
        // Arrange: a panel that places a diagram, linked twice from the drawing at different sizes
        using var directory = new TempDirectory();
        CopyDiagram(directory);
        FixtureFactory.WriteText(
            directory.Path,
            "panel.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 100 60' width='100' height='60'><rect width='100' height='60' fill='#ffd'/>"
            + "<image href='flow.mmd' x='5' y='5' width='90' height='50'/></svg>");
        var input = WriteSvg(directory, "board.svg", "<image href='panel.svg' width='100' height='60'/><image href='panel.svg' x='100' width='50' height='30'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var result = Flatten(input, output);

        // Assert
        var picture = Assert.Single(result.Replaced);
        Assert.Equal(("panel.svg", "svg", 2, SvgFlattener.VectorMode), (picture.Href, picture.Format, picture.Elements, picture.Mode));
        var copy = File.ReadAllText(output);
        Assert.DoesNotContain("data:", copy, StringComparison.Ordinal);
        Assert.DoesNotContain("flow.mmd", copy, StringComparison.Ordinal);
        Assert.Contains("<text", copy, StringComparison.Ordinal);
        var (ids, references) = IdsAndReferences(SvgReader.Read(copy));
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.All(references, reference => Assert.Contains(reference, ids));
    }

    /// <summary>
    ///     Test that a linked SVG file that links a model only CanvasNet draws as pixels keeps the model as a PNG picture at
    ///     the sharpness of the placement, inside the spliced file.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_CompositeSvgFileWithModel_KeepsTheModelAsSharpPng()
    {
        // Arrange: a panel of 100 by 100 that places a model across its width, shown twice as large
        using var directory = new TempDirectory();
        File.Copy(FixtureFactory.FixturePath("cube.scad"), directory.Combine("part.scad"));
        FixtureFactory.WriteText(
            directory.Path,
            "panel.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 100 100' width='100' height='100'><image href='part.scad' width='100' height='100'/></svg>");
        var input = WriteSvg(directory, "board.svg", "<image href='panel.svg' width='100' height='100'/>");
        var output = directory.Combine("flat.svg");

        // Act: the placement is the drawing at twice its size
        var result = SvgFlattener.Execute(SourceLoader.Probe(input), new FlattenRequest(output) { Scale = 2 });

        // Assert: one SVG with the model as a PNG picture of 200 by 200 pixels inside it
        Assert.Equal(("panel.svg", SvgFlattener.VectorMode), (Assert.Single(result.Replaced).Href, Assert.Single(result.Replaced).Mode));
        var uri = Assert.Single(PngUri.Matches(File.ReadAllText(output))).Value;
        using var stream = new MemoryStream(Convert.FromBase64String(uri[SvgFlattener.DataUriPrefix.Length..]));
        var info = DemaConsulting.CanvasNet.Codecs.PngCodec.GetInfo(stream);
        Assert.Equal((200, 200), (info.Width, info.Height));
    }

    /// <summary>
    ///     Test that a linked SVG file that cannot be spliced (its size needs a context) keeps today's embedding: the
    ///     composite is a PNG picture, with a warning.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_CompositeSvgFileThatCannotBePlaced_FallsBackToPngWithWarning()
    {
        // Arrange: a panel whose size is a percentage of nothing, so it cannot be placed in a box
        using var directory = new TempDirectory();
        CopyDiagram(directory);
        FixtureFactory.WriteText(
            directory.Path,
            "panel.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 100 60' width='80%' height='50%'><image href='flow.mmd' width='100' height='60'/></svg>");
        var input = WriteSvg(directory, "board.svg", "<image href='panel.svg' width='100' height='60'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var result = Flatten(input, output);

        // Assert: a PNG picture of the placement, and the reason
        Assert.Equal(SvgFlattener.RasterMode, Assert.Single(result.Replaced).Mode);
        Assert.Single(PngUri.Matches(File.ReadAllText(output)));
        Assert.Contains(result.Diagnostics, d => d.Code == SvgFlattener.VectorFallbackCode && d.Message.Contains("needs a context", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Test that the position of an <c>image</c> element inside a group with inherited properties is not changed by
    ///     them: a <c>fill="none"</c> around the element does not reach the spliced diagram.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_InheritedFillAroundTheImage_DoesNotReachThePicture()
    {
        // Arrange
        using var directory = new TempDirectory();
        CopyDiagram(directory);
        var input = WriteSvg(directory, "a.svg", "<g fill='none' stroke='red' font-size='3'><image href='flow.mmd' width='80' height='60'/></g>");
        var output = directory.Combine("flat.svg");

        // Act
        Flatten(input, output);

        // Assert: the group of the picture states the initial fill, stroke and font size again
        var host = All(ReadCopy(output).Root).OfType<SvgGroup>().First();
        Assert.Equal(SvgValueKind.Value, host.Style.Fill.Kind);
        Assert.IsType<SvgPaintNone>(host.Style.Fill.Value);
        var content = All(host).OfType<SvgGroup>().First(g => g.Style.FontSize.Kind == SvgValueKind.Initial);
        Assert.Equal(SvgValueKind.Value, content.Style.Fill.Kind);
        Assert.IsType<SvgPaintColor>(content.Style.Fill.Value);
        Assert.IsType<SvgPaintNone>(content.Style.Stroke.Value);
        Assert.Equal(SvgValueKind.Initial, content.Style.FontSize.Kind);
    }

    /// <summary>
    ///     Test that <c>visibility</c>, <c>paint-order</c>, a nested <c>svg</c>, and a group opacity survive a flatten in the
    ///     drawing and in a spliced SVG file (read, spliced, written), and that the spliced picture does not inherit the
    ///     <c>paint-order</c> of the drawing around the <c>image</c>, nor is it hidden by a <c>visibility</c> that the
    ///     <c>image</c> element overrides.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_VisibilityPaintOrderNestedSvgAndGroupOpacity_RoundTrip()
    {
        // Arrange: a linked file with a hidden rectangle, a path with a paint order, a nested svg, and a group with opacity;
        // a drawing that has the same kinds of content and puts the file in a hidden group with a paint order, on a visible image
        using var directory = new TempDirectory();
        FixtureFactory.WriteText(
            directory.Path,
            "badge.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 20 20'>"
            + "<rect id='h' width='5' height='5' visibility='hidden'/>"
            + "<path id='p' d='M2 2 L18 2 L10 18 Z' fill='teal' stroke='black' stroke-width='3' paint-order='markers stroke fill'/>"
            + "<svg id='n' x='2' y='12' width='6' height='6' viewBox='0 0 3 3'><rect width='3' height='3' fill='red' visibility='collapse'/><circle cx='1' cy='1' r='1' fill='blue'/></svg>"
            + "<g id='o' opacity='.5'><rect x='12' y='12' width='6' height='6' fill='green'/></g></svg>");
        var input = WriteSvg(
            directory,
            "board.svg",
            "<rect id='dh' width='20' height='20' visibility='hidden'/>"
            + "<text id='dt' x='5' y='90' font-size='10' fill='none' stroke='red' paint-order='stroke fill'>Hi</text>"
            + "<svg id='dn' x='100' y='5' width='30' height='30' viewBox='0 0 3 3'><rect width='3' height='3' fill='teal'/></svg>"
            + "<g id='dg' opacity='.4'><rect x='150' y='5' width='20' height='20' fill='blue'/></g>"
            + "<g visibility='hidden' paint-order='stroke'><image href='badge.svg' visibility='visible' x='30' y='10' width='60' height='60'/></g>");
        var output = directory.Combine("flat.svg");

        // Act
        var result = Flatten(input, output, selfContained: true);

        // Assert: the picture is spliced as vector, and nothing was dropped
        Assert.Equal(SvgFlattener.VectorMode, Assert.Single(result.Replaced).Mode);
        Assert.Empty(result.Diagnostics);
        var copy = ReadCopy(output);
        Assert.Empty(copy.Diagnostics.Items);
        Assert.Empty(copy.Diagnostics.DroppedAttributes);

        // Assert: the drawing's own content is as it was
        Assert.Equal(SvgVisibility.Hidden, ((SvgRect)copy.Find("dh")!).Style.Visibility.Value);
        Assert.Equal(SvgPaintOrder.StrokeFillMarkers, ((SvgText)copy.Find("dt")!).Style.PaintOrder.Value);
        Assert.IsType<SvgRect>(((SvgNestedSvg)copy.Find("dn")!).Children.Single());
        Assert.Equal(.4f, ((SvgGroup)copy.Find("dg")!).Style.Opacity.Value);
        var host = All(copy.Root).OfType<SvgGroup>().First(g => g.Style.Visibility.Value == SvgVisibility.Hidden && g.Style.PaintOrder.Value == SvgPaintOrder.StrokeFillMarkers);

        // Assert: the spliced picture keeps its own values, ids prefixed, and does not take the host's visibility and paint order
        var content = All(host).OfType<SvgGroup>().First(g => g.Style.FontSize.Kind == SvgValueKind.Initial);
        Assert.Equal((SvgVisibility.Visible, SvgPaintOrder.Normal), (content.Style.Visibility.Value, content.Style.PaintOrder.Value));
        var picture = All(content).ToList();
        Assert.Equal(SvgVisibility.Hidden, picture.OfType<SvgRect>().First(r => r.Id is not null && r.Id.EndsWith("-h", StringComparison.Ordinal)).Style.Visibility.Value);
        Assert.Equal(SvgPaintOrder.MarkersStrokeFill, picture.OfType<SvgPath>().Single().Style.PaintOrder.Value);
        var nested = picture.OfType<SvgNestedSvg>().Single();
        Assert.Equal(SvgVisibility.Collapse, ((SvgRect)nested.Children[0]).Style.Visibility.Value);
        Assert.IsType<SvgCircle>(nested.Children[1]);
        Assert.Equal(.5f, picture.OfType<SvgGroup>().Single(g => g.Id is not null && g.Id.EndsWith("-o", StringComparison.Ordinal)).Style.Opacity.Value);
    }
    /// <summary>
    ///     Test that the prefix of a spliced picture is chosen against the effective ids of the drawing: an id written with
    ///     character references (<c>cnv&amp;#49;-x</c> is <c>cnv1-x</c>) reserves its prefix, so no id of the picture starts
    ///     with the prefix of one the drawing owns, and every id of the copy is unique.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_EncodedHostIds_ReserveTheirPrefix()
    {
        // Arrange: a drawing whose ids are cnv1-x and cnv2-y (the first with decimal, the second with hexadecimal references)
        using var directory = new TempDirectory();
        CopyDiagram(directory);
        var input = WriteSvg(
            directory,
            "a.svg",
            "<rect id='cnv&#49;-x' width='5' height='5'/><rect id='cnv&#x32;-y' width='5' height='5'/>"
            + "<image href='flow.mmd' x='10' y='10' width='80' height='60'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var result = Flatten(input, output);

        // Assert: the picture is vector, with a prefix neither id owns
        Assert.Equal(SvgFlattener.VectorMode, Assert.Single(result.Replaced).Mode);
        var (ids, references) = IdsAndReferences(ReadCopy(output));
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.Contains("cnv1-x", ids);
        Assert.Contains("cnv2-y", ids);
        Assert.Equal(["cnv1-x", "cnv2-y"], ids.Where(id => id.StartsWith("cnv1-", StringComparison.Ordinal) || id.StartsWith("cnv2-", StringComparison.Ordinal)));
        Assert.Contains("cnv3-clip", ids);
        Assert.All(references, reference => Assert.Contains(reference, ids));
    }

    /// <summary>
    ///     Test that a linked SVG file that refers to a resource outside itself is not spliced: its drawing is embedded as
    ///     a PNG picture, with the warning, and the copy holds no reference to the resource.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_LinkedSvgWithExternalReference_IsEmbeddedAsPngWithoutTheReference()
    {
        // Arrange: a file that links a network picture, and an element of another file
        using var directory = new TempDirectory();
        FixtureFactory.WriteText(
            directory.Path,
            "ext.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink' viewBox='0 0 40 40' width='40' height='40'>"
            + "<rect width='40' height='40' fill='green'/><image href='https://example.com/p.png' width='10' height='10'/>"
            + "<use xlink:href='other.svg#a'/></svg>");
        var input = WriteSvg(directory, "a.svg", "<image href='ext.svg' x='10' y='10' width='80' height='60'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var result = Flatten(input, output, selfContained: true);

        // Assert
        var picture = Assert.Single(result.Replaced);
        Assert.Equal(SvgFlattener.RasterMode, picture.Mode);
        var note = Assert.Single(result.Diagnostics, d => d.Code == SvgFlattener.VectorFallbackCode);
        Assert.Contains("not part of the document", note.Message, StringComparison.Ordinal);
        var text = File.ReadAllText(output);
        Assert.DoesNotContain("example.com", text, StringComparison.Ordinal);
        Assert.DoesNotContain("other.svg", text, StringComparison.Ordinal);
        Assert.Single(PngUri.Matches(text));
    }

    /// <summary>
    ///     Test that an <c>image</c> element with a prefix is replaced like an unprefixed one: the SVG writer writes the
    ///     copy in the SVG namespace, whatever the prefixes and default namespaces of the drawing were.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_PrefixedImageWithOtherDefaultNamespace_IsSplicedIntoTheSvgNamespace()
    {
        // Arrange
        using var directory = new TempDirectory();
        CopyDiagram(directory);
        var input = WriteSvg(
            directory,
            "a.svg",
            "<s:image xmlns='urn:host' href='flow.mmd' x='10' y='10' width='80' height='60'/>",
            "xmlns:s='http://www.w3.org/2000/svg'");
        var output = directory.Combine("flat.svg");

        // Act
        var result = Flatten(input, output);

        // Assert: spliced as vector, and the copy reads back with the text in it
        Assert.Equal(SvgFlattener.VectorMode, Assert.Single(result.Replaced).Mode);
        Assert.DoesNotContain("urn:host", File.ReadAllText(output), StringComparison.Ordinal);
        Assert.Contains(All(ReadCopy(output).Root), node => node is SvgText);
    }

    /// <summary>
    ///     Test that the host style sheet cannot restyle a spliced picture because the copy has none: the rules are
    ///     resolved onto the elements of the drawing, the copy holds no <c>style</c> element, and the classes of the picture
    ///     are renamed.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_HostStyleSheet_IsResolvedAndNotWritten()
    {
        // Arrange: a rule for the elements and classes a diagram is made of, and one for the host's own rectangle
        using var directory = new TempDirectory();
        CopyDiagram(directory);
        var input = WriteSvg(
            directory,
            "a.svg",
            "<style>text{fill:red} path{stroke:blue} .host{fill:lime} g{opacity:.5}</style>"
            + "<rect class='host' width='20' height='20'/><image href='flow.mmd' x='10' y='10' width='80' height='60'/>");
        var output = directory.Combine("flat.svg");

        // Act
        Flatten(input, output);

        // Assert: no style element, the host rectangle holds the resolved fill, and no class of the picture is a bare one
        var text = File.ReadAllText(output);
        Assert.DoesNotContain("<style", text, StringComparison.Ordinal);
        var copy = SvgReader.Read(text);
        var rect = All(copy.Root).OfType<SvgRect>().First(r => r.Class.Contains("host"));
        Assert.Equal(SvgValueKind.Value, rect.Style.Fill.Kind);
        var classes = All(copy.Root).SelectMany(node => node.Class).ToList();
        Assert.Contains("host", classes);
        Assert.All(classes.Where(c => c != "host"), c => Assert.StartsWith("cnv1-", c, StringComparison.Ordinal));
    }
}
