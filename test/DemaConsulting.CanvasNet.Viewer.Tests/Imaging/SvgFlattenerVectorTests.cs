using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Viewer.Tests.Imaging;

/// <summary>
///     Unit tests for the vector composition of the SvgFlattener unit: where an <c>image</c> element is in the text, how its
///     placement is read, and how the pictures that can be written as SVG (and the SVG files) are spliced into the copy.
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
    ///     Gets every id of a drawing and every id it refers to, parsing the copy as XML.
    /// </summary>
    /// <param name="text">The text of the copy.</param>
    /// <returns>The ids and the references.</returns>
    private static (List<string> Ids, List<string> References) IdsAndReferences(string text)
    {
        var document = XDocument.Parse(text);
        var ids = document.Descendants().Select(e => e.Attribute("id")?.Value).OfType<string>().ToList();
        var references = document.Descendants().SelectMany(e => e.Attributes()).SelectMany(
                a => a.Name.LocalName == "href" && a.Value.StartsWith('#')
                    ? [a.Value[1..]]
                    : Regex.Matches(a.Value, "url\\(\\s*['\"]?#([^)'\"\\s]+)", RegexOptions.None, TimeSpan.FromSeconds(5)).Select(m => m.Groups[1].Value))
            .ToList();
        return (ids, references);
    }

    /// <summary>
    ///     Test that the elements of the links are found in the text: an empty element, one with an end tag and a child, a
    ///     prefixed one, and one with a <c>&gt;</c> in a value, each from its <c>&lt;</c> to the end of its end tag.
    /// </summary>
    [Fact]
    public void SvgFlattener_FindImageLinks_Elements_AreLocatedFromTagToEnd()
    {
        // Arrange
        const string text = "<svg xmlns='http://www.w3.org/2000/svg' xmlns:s='http://www.w3.org/2000/svg'>\n"
                            + "<image href='a.mmd' width='1' height='1'/>"
                            + "<image href='b.mmd' data-x='a>b' width='1' height='1'><title>T</title></image>"
                            + "<s:image href='c.mmd' width='1' height='1'/>"
                            + "<image width='1'/>"
                            + "</svg>";

        // Act
        var links = SvgFlattener.FindImageLinks(Encoding.UTF8.GetBytes(text), text);

        // Assert
        Assert.Equal(3, links.Count);
        Assert.Equal(
            ["<image href='a.mmd' width='1' height='1'/>", "<image href='b.mmd' data-x='a>b' width='1' height='1'><title>T</title></image>", "<s:image href='c.mmd' width='1' height='1'/>"],
            links.Select(l => text[l.Element!.Start..l.Element.End]));
        Assert.Equal([false, false, true], links.Select(l => l.Element!.Prefixed));
        Assert.All(links, l => Assert.True(l.Element!.InSvgNamespace));
    }

    /// <summary>
    ///     Test that the placement of an element is read from its start tag: the box in absolute units, the aspect
    ///     ratio, and the group that replaces it with the attributes that are carried over, as written.
    /// </summary>
    [Fact]
    public void SvgFlattener_ReadPlacement_Element_BoxAspectAndCarriedAttributes()
    {
        // Arrange: an element with the attributes that place the picture and the ones that are carried over
        const string tag = "<image id='a' class='c d' opacity=\"0.5\" transform='rotate(5)'\n   clip-path='url(#x)' mask='url(#m)' style='opacity:.3' xlink:href='f.mmd' href='f.mmd' "
                           + "x='1in' y='-2' width='10mm' height='5' preserveAspectRatio='xMinYMin slice' image-rendering='pixelated' crossorigin='anonymous' xmlns:foo='urn:x' foo:bar='1'/>";
        var element = new SvgFlattener.ImageElement(0, tag.Length, true, false);

        // Act
        var placement = SvgFlattener.ReadPlacement(tag, element);

        // Assert
        Assert.NotNull(placement);
        Assert.Equal(96, placement.Box.X, 6);
        Assert.Equal(-2, placement.Box.Y, 6);
        Assert.Equal(96 * 10 / 25.4, placement.Box.Width, 6);
        Assert.Equal(5, placement.Box.Height, 6);
        Assert.Equal("xMinYMin slice", placement.Aspect);
        Assert.Equal("g", placement.Host.GroupName);
        Assert.False(placement.Host.DeclareDefaultNamespace);
        Assert.Equal(
            " id='a' class='c d' opacity=\"0.5\" transform='rotate(5)' clip-path='url(#x)' mask='url(#m)' style='opacity:.3' xmlns:foo='urn:x' foo:bar='1'",
            placement.Host.Attributes);
    }

    /// <summary>
    ///     Test that an element that does not give its box as absolute numbers has no placement, so its picture is kept as
    ///     pixels, and that the prefix and namespace of the element decide the group.
    /// </summary>
    [Theory]
    [InlineData("<image href='a' width='50%' height='5'/>")]
    [InlineData("<image href='a' width='5' height='2em'/>")]
    [InlineData("<image href='a' height='5'/>")]
    [InlineData("<image href='a' width='5' height='0'/>")]
    [InlineData("<image href='a' x='auto' width='5' height='5'/>")]
    [InlineData("<image href='a' width='5' height='5'")]
    [InlineData("<image href='a' width=5 height='5'/>")]
    [InlineData("<image href='a' width='5 height='5'/>")]
    [InlineData("<image href width='5' height='5'/>")]
    public void SvgFlattener_ReadPlacement_BoxNotAbsoluteNumbers_HasNoPlacement(string tag)
    {
        // Arrange / Act
        var placement = SvgFlattener.ReadPlacement(tag, new SvgFlattener.ImageElement(0, tag.Length, true, false));

        // Assert
        Assert.Null(placement);
    }

    /// <summary>
    ///     Test the group of a prefixed element: the prefix is kept and the SVG namespace is declared as the default one.
    /// </summary>
    [Fact]
    public void SvgFlattener_ReadPlacement_PrefixedElement_GroupKeepsPrefixAndDeclaresNamespace()
    {
        // Arrange
        const string tag = "<svg:image href='a' width='5' height='5'/>";

        // Act
        var placement = SvgFlattener.ReadPlacement(tag, new SvgFlattener.ImageElement(0, tag.Length, true, true));

        // Assert
        Assert.NotNull(placement);
        Assert.Equal("svg:g", placement.Host.GroupName);
        Assert.True(placement.Host.DeclareDefaultNamespace);
        Assert.Equal((0, 0), (placement.Box.X, placement.Box.Y));
    }

    /// <summary>
    ///     Test that the attributes of the <c>image</c> element (opacity, transform, class, clip path, mask, id) are carried
    ///     to the group that replaces it, and the copy is well-formed XML.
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
        var document = XDocument.Load(output);
        XNamespace svg = "http://www.w3.org/2000/svg";
        var group = document.Descendants(svg + "g").Single(g => g.Attribute("id")?.Value == "pic");
        Assert.Equal(("figure", "0.5", "translate(4 6)", "url(#cut)"), (
            group.Attribute("class")!.Value,
            group.Attribute("opacity")!.Value,
            group.Attribute("transform")!.Value,
            group.Attribute("clip-path")!.Value));
        Assert.Null(group.Attribute("href"));
        Assert.Null(group.Attribute("width"));
        Assert.NotEmpty(group.Descendants(svg + "text"));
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
        var (ids, references) = IdsAndReferences(File.ReadAllText(output));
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
        var copy = File.ReadAllText(output);
        Assert.Single(PngUri.Matches(copy));
        Assert.Contains("<text", copy, StringComparison.Ordinal);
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
        var (ids, references) = IdsAndReferences(copy);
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

        // Assert: the group of the picture sets the initial fill, stroke and font size again, as inline style
        var document = XDocument.Load(output);
        XNamespace svg = "http://www.w3.org/2000/svg";
        var content = document.Descendants(svg + "g").First(g => g.Attribute("transform") is not null && g.Attribute("style") is not null);
        var declarations = content.Attribute("style")!.Value.Split(';');
        Assert.Contains("fill:#000", declarations);
        Assert.Contains("stroke:none", declarations);
        Assert.Contains("font-size:initial", declarations);
        Assert.Null(content.Attribute("fill"));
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
        var (ids, references) = IdsAndReferences(File.ReadAllText(output));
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
        // Arrange: a file that links a network picture, a file beside it, and a style that imports a sheet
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
    ///     Test that the default namespace declaration of a prefixed <c>image</c> element is not carried to the group that
    ///     replaces it: the unprefixed elements of the spliced picture stay in the SVG namespace, not in the one the
    ///     element declared (<c>urn:host</c>).
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_PrefixedImageWithOtherDefaultNamespace_KeepsThePictureInTheSvgNamespace()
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

        // Assert: spliced as vector, and no element of the copy is in the host namespace
        Assert.Equal(SvgFlattener.VectorMode, Assert.Single(result.Replaced).Mode);
        var document = XDocument.Load(output);
        XNamespace svg = "http://www.w3.org/2000/svg";
        Assert.DoesNotContain(document.Descendants(), e => e.Name.NamespaceName == "urn:host");
        Assert.NotEmpty(document.Descendants(svg + "text"));
    }
}
