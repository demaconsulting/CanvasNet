using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Viewer.Tests.Imaging;

/// <summary>
///     Unit tests for the SvgPictureSplicer unit: how the SVG of a picture is placed into the box of an <c>image</c> element
///     (the transform, the clip, the <c>preserveAspectRatio</c>), how its ids are made unique, and what the group that
///     replaces the element carries over.
/// </summary>
public class SvgPictureSplicerTests
{
    /// <summary>The namespace of SVG.</summary>
    private const string Svg = "http://www.w3.org/2000/svg";

    /// <summary>The namespace of the legacy link attribute.</summary>
    private const string Xlink = "http://www.w3.org/1999/xlink";

    /// <summary>The pattern of the translate and scale of a transform the splice writes.</summary>
    private static readonly Regex TransformPattern = new(
        "^(?:translate\\((?<tx>[-0-9.]+) (?<ty>[-0-9.]+)\\))? ?(?:scale\\((?<sx>[-0-9.]+)(?: (?<sy>[-0-9.]+))?\\))?$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(5));

    /// <summary>The group of an <c>image</c> element in the SVG namespace with nothing carried over.</summary>
    private static readonly SpliceHost Plain = new("g", string.Empty, false);

    /// <summary>
    ///     Builds the SVG of a picture.
    /// </summary>
    /// <param name="rootAttributes">The attributes of the root besides the namespaces.</param>
    /// <param name="content">The markup inside the root.</param>
    /// <returns>The SVG text.</returns>
    private static string Picture(string rootAttributes, string content = "<rect width='10' height='10'/>")
    {
        return $"<svg xmlns='{Svg}' xmlns:xlink='{Xlink}' {rootAttributes}>{content}</svg>";
    }

    /// <summary>
    ///     Parses the group a splice wrote.
    /// </summary>
    /// <param name="xml">The text of the group.</param>
    /// <returns>The group, below a root that declares the prefixes a host would.</returns>
    private static XElement Parse(string xml)
    {
        return XElement.Parse($"<root xmlns='{Svg}' xmlns:xlink='{Xlink}' xmlns:svg='{Svg}'>{xml}</root>").Elements().Single();
    }

    /// <summary>
    ///     Reads the inline style of an element.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <returns>The declarations by property.</returns>
    private static Dictionary<string, string> Style(XElement element)
    {
        return (element.Attribute("style")?.Value ?? string.Empty)
            .Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(d => d.Split(':', 2))
            .ToDictionary(p => p[0], p => p[1], StringComparer.Ordinal);
    }

    /// <summary>
    ///     Reads the placement a splice wrote: the translate and scale of the group that holds the content, and the clip
    ///     rectangle.
    /// </summary>
    /// <param name="xml">The text of the group.</param>
    /// <returns>The translation, the scales, and the clip rectangle.</returns>
    private static (double Tx, double Ty, double Sx, double Sy, double[] Clip) Placement(string xml)
    {
        var group = Parse(xml);
        var transform = group.Descendants().Single(e => e.Attribute("transform") is not null).Attribute("transform")!.Value;
        var match = TransformPattern.Match(transform);
        Assert.True(match.Success, transform);
        double Number(string name, double fallback) => match.Groups[name].Success ? double.Parse(match.Groups[name].Value, CultureInfo.InvariantCulture) : fallback;
        var sx = Number("sx", 1);
        var rect = group.Descendants().Single(e => e.Name.LocalName == "clipPath").Elements().Single();
        double[] clip = [.. new[] { "x", "y", "width", "height" }.Select(a => double.Parse(rect.Attribute(a)!.Value, CultureInfo.InvariantCulture))];
        return (Number("tx", 0), Number("ty", 0), sx, Number("sy", sx), clip);
    }

    /// <summary>
    ///     Asserts the placement a splice wrote.
    /// </summary>
    /// <param name="xml">The text of the group.</param>
    /// <param name="expected">The expected translation, scales, and clip rectangle: eight numbers.</param>
    private static void AssertPlacement(string xml, params double[] expected)
    {
        var (tx, ty, sx, sy, clip) = Placement(xml);
        double[] actual = [tx, ty, sx, sy, .. clip];
        Assert.Equal(expected, actual);
    }

    /// <summary>
    ///     Test that a picture is placed in a box by the <c>preserveAspectRatio</c> of the <c>image</c> element: the
    ///     translation, the scale, and the clip rectangle follow the alignment, <c>meet</c> or <c>slice</c>, and <c>none</c>,
    ///     and an unknown value is the default.
    /// </summary>
    /// <param name="aspect">The <c>preserveAspectRatio</c> value, or <see langword="null"/> for none.</param>
    /// <param name="expected">The translation, the scales, and the clip rectangle of the 100 by 50 picture in the box 10,20,200,200.</param>
    [Theory]
    [MemberData(nameof(AspectCases))]
    public void SvgPictureSplicer_Splice_PreserveAspectRatio_PlacesThePictureInTheBox(string? aspect, double[] expected)
    {
        // Arrange: a picture of 100 by 50 and a square box of 200 at 10,20
        var picture = Picture("viewBox='0 0 100 50' width='100' height='50'");

        // Act
        var xml = SvgPictureSplicer.Splice(picture, new SpliceBox(10, 20, 200, 200), aspect, "p-", Plain);

        // Assert
        AssertPlacement(xml, expected);
    }

    /// <summary>
    ///     Gets the cases of the <c>preserveAspectRatio</c> theory.
    /// </summary>
    /// <returns>The value and the expected numbers: translation, scales, and the clip rectangle.</returns>
    public static TheoryData<string?, double[]> AspectCases() => new()
    {
        { null, [10, 70, 2, 2, 10, 70, 200, 100] },
        { "xMidYMid meet", [10, 70, 2, 2, 10, 70, 200, 100] },
        { "defer xMidYMid meet", [10, 70, 2, 2, 10, 70, 200, 100] },
        { "xMinYMin meet", [10, 20, 2, 2, 10, 20, 200, 100] },
        { "xMaxYMax meet", [10, 120, 2, 2, 10, 120, 200, 100] },
        { "xMinYMax", [10, 120, 2, 2, 10, 120, 200, 100] },
        { "xMidYMid slice", [-90, 20, 4, 4, 10, 20, 200, 200] },
        { "xMinYMin slice", [10, 20, 4, 4, 10, 20, 200, 200] },
        { "xMaxYMax slice", [-190, 20, 4, 4, 10, 20, 200, 200] },
        { "none", [10, 20, 2, 4, 10, 20, 200, 200] },
        { "nonsense", [10, 70, 2, 2, 10, 70, 200, 100] }
    };

    /// <summary>
    ///     Test that a tall picture is centered across a wide box, and that the picture is clipped to its own area.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_TallPictureInWideBox_IsCenteredAndClippedToItself()
    {
        // Arrange: a picture of 50 by 100 in a box of 200 by 100
        var picture = Picture("viewBox='0 0 50 100'");

        // Act
        var xml = SvgPictureSplicer.Splice(picture, new SpliceBox(0, 0, 200, 100), null, "p-", Plain);

        // Assert: shown at its own size, 75 from the left, and clipped to what it covers
        AssertPlacement(xml, 75, 0, 1, 1, 75, 0, 50, 100);
    }

    /// <summary>
    ///     Test that the origin of the <c>viewBox</c> is moved to the origin of the box.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_ViewBoxOrigin_IsTranslatedAway()
    {
        // Arrange: a viewBox that starts at 10,20, shown at its own size
        var picture = Picture("viewBox='10 20 100 50'");

        // Act
        var xml = SvgPictureSplicer.Splice(picture, new SpliceBox(0, 0, 100, 50), null, "p-", Plain);

        // Assert
        Assert.Equal("translate(-10 -20)", Parse(xml).Descendants().Single(e => e.Attribute("transform") is not null).Attribute("transform")!.Value);
    }

    /// <summary>
    ///     Test that the root <c>width</c> and <c>height</c> and the root <c>preserveAspectRatio</c> are applied before the
    ///     box of the <c>image</c> element: the content is fitted into the viewport of the picture first.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_RootViewportWithOtherAspect_FitsTheViewBoxFirst()
    {
        // Arrange: a square viewBox in a viewport of 200 by 100, shown in a box of the viewport's size
        var picture = Picture("viewBox='0 0 50 50' width='200' height='100'");

        // Act
        var xml = SvgPictureSplicer.Splice(picture, new SpliceBox(0, 0, 200, 100), null, "p-", Plain);

        // Assert: the square is twice its size, in the middle of the viewport, and nothing outside it is visible
        AssertPlacement(xml, 50, 0, 2, 2, 50, 0, 100, 100);
    }

    /// <summary>
    ///     Test that a picture without a <c>viewBox</c> takes its size from its <c>width</c> and <c>height</c>, with the
    ///     absolute units of CSS, and that a missing side follows the aspect ratio of the <c>viewBox</c>.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_WidthAndHeightWithUnits_AreUserUnits()
    {
        // Arrange: 2 by 1 inches are 192 by 96 units; with a viewBox of 100 by 50 and only a width, the height is 50
        var inches = Picture("width='2in' height='1in'");
        var onlyWidth = Picture("viewBox='0 0 100 50' width='100'");

        // Act
        var half = SvgPictureSplicer.Splice(inches, new SpliceBox(0, 0, 96, 48), null, "p-", Plain);
        var same = SvgPictureSplicer.Splice(onlyWidth, new SpliceBox(0, 0, 100, 50), null, "p-", Plain);

        // Assert
        Assert.Equal("scale(0.5)", Parse(half).Descendants().Single(e => e.Attribute("transform") is not null).Attribute("transform")!.Value);
        Assert.Equal("translate(0 0)", Parse(same).Descendants().Single(e => e.Attribute("transform") is not null).Attribute("transform")!.Value);
    }

    /// <summary>
    ///     Test that a picture that cannot be placed is refused with the reason: not SVG, no size, a size that needs a
    ///     context, a viewBox that is not usable, and a box with no area.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_PictureThatCannotBePlaced_ThrowsSpliceException()
    {
        // Arrange / Act / Assert
        var box = new SpliceBox(0, 0, 10, 10);
        Assert.Contains("not svg", Assert.Throws<SpliceException>(() => SvgPictureSplicer.Splice("<html/>", box, null, "p-", Plain)).Message, StringComparison.Ordinal);
        Assert.Contains("neither a viewBox", Assert.Throws<SpliceException>(() => SvgPictureSplicer.Splice(Picture(string.Empty), box, null, "p-", Plain)).Message, StringComparison.Ordinal);
        Assert.Contains("'50%'", Assert.Throws<SpliceException>(() => SvgPictureSplicer.Splice(Picture("width='50%' height='10'"), box, null, "p-", Plain)).Message, StringComparison.Ordinal);
        Assert.Contains("'0 0 -1 5'", Assert.Throws<SpliceException>(() => SvgPictureSplicer.Splice(Picture("viewBox='0 0 -1 5'"), box, null, "p-", Plain)).Message, StringComparison.Ordinal);
        Assert.Contains("well-formed", Assert.Throws<SpliceException>(() => SvgPictureSplicer.Splice("<svg", box, null, "p-", Plain)).Message, StringComparison.Ordinal);
        Assert.Contains("no usable size", Assert.Throws<SpliceException>(() => SvgPictureSplicer.Splice(Picture("viewBox='0 0 1 1'"), new SpliceBox(0, 0, 0, 5), null, "p-", Plain)).Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>(() => SvgPictureSplicer.Splice(null!, box, null, "p-", Plain));
        Assert.Throws<ArgumentException>(() => SvgPictureSplicer.Splice(Picture("viewBox='0 0 1 1'"), box, null, string.Empty, Plain));
    }

    /// <summary>
    ///     Test that a picture is checked for a usable root without reading the rest of it.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Validate_UsableAndUnusablePictures()
    {
        // Arrange / Act / Assert: a usable root passes even when the rest is not read
        SvgPictureSplicer.Validate(Picture("viewBox='0 0 10 10'", "<rect/>"));
        Assert.Throws<SpliceException>(() => SvgPictureSplicer.Validate(Picture("width='1em' height='1em'")));
        Assert.Throws<SpliceException>(() => SvgPictureSplicer.Validate("<svg"));
        Assert.Throws<SpliceException>(() => SvgPictureSplicer.Validate("<g/>"));
    }

    /// <summary>
    ///     Test that the content is clipped by a <c>clipPath</c> of the placement that the group of the content references.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_Content_IsClippedByAClipPath()
    {
        // Arrange / Act
        var xml = SvgPictureSplicer.Splice(Picture("viewBox='0 0 10 10'"), new SpliceBox(5, 6, 20, 20), null, "p1-", Plain);

        // Assert: the clip path has the id of the prefix, and a group clips to it
        var group = Parse(xml);
        var clip = group.Elements().Single(e => e.Name.LocalName == "clipPath");
        Assert.Equal("p1-clip", clip.Attribute("id")!.Value);
        Assert.Equal("url(#p1-clip)", Style(group.Elements().Single(e => e.Name.LocalName == "g"))["clip-path"]);
    }

    /// <summary>
    ///     Test that the ids of a picture are prefixed and every reference to one is rewritten the same way: gradients,
    ///     markers, clip paths, masks, filters, patterns, <c>use</c> links, and the lists of ids of the ARIA attributes.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_IdsAndReferences_ArePrefixedConsistently()
    {
        // Arrange: a picture that defines and references one of each kind of resource
        var picture = Picture(
            "viewBox='0 0 100 100' aria-labelledby='t d' id='root'",
            "<title id='t'>T</title><desc id='d'>D</desc>"
            + "<defs><linearGradient id='g'><stop offset='0' stop-color='red'/></linearGradient>"
            + "<marker id='m' markerWidth='4' markerHeight='4'><path d='M0 0 L4 2 L0 4 Z'/></marker>"
            + "<clipPath id='c'><rect width='5' height='5'/></clipPath><mask id='k'><rect width='5' height='5' fill='#fff'/></mask>"
            + "<filter id='f'><feGaussianBlur stdDeviation='1' result='blur'/></filter>"
            + "<pattern id='pat' width='4' height='4' patternUnits='userSpaceOnUse'><rect width='2' height='2'/></pattern>"
            + "<g id='shape'><rect width='9' height='9'/></g></defs>"
            + "<rect width='9' height='9' fill='url(#g)' stroke=\"url('#pat')\" clip-path='url(#c)' mask='url( #k )' filter='url(#f)'/>"
            + "<path d='M0 0 L9 9' marker-end='url(#m)'/><use xlink:href='#shape'/><use href='#shape' x='1'/><a href='https://example.com/#g'/>");

        // Act
        var xml = SvgPictureSplicer.Splice(picture, new SpliceBox(0, 0, 100, 100), null, "cnv7-", Plain);

        // Assert: every id has the prefix, and every reference inside the picture finds an id
        var group = Parse(xml);
        var ids = group.DescendantsAndSelf().Select(e => e.Attribute("id")?.Value).Where(v => v is not null).ToList();
        Assert.All(ids, id => Assert.StartsWith("cnv7-", id, StringComparison.Ordinal));
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.Contains("cnv7-root", ids);
        var references = group.DescendantsAndSelf().SelectMany(e => e.Attributes()).SelectMany(ReferencesIn).ToList();
        Assert.True(references.Count >= 10, $"{references.Count} references");
        Assert.All(references, reference => Assert.Contains(reference, ids));
        Assert.Contains("cnv7-t cnv7-d", xml, StringComparison.Ordinal);
        Assert.Contains("https://example.com/#g", xml, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Gets the ids an attribute refers to inside the document: <c>url(#id)</c> in any value, a <c>#id</c> link, and a
    ///     list of ids of an ARIA attribute.
    /// </summary>
    /// <param name="attribute">The attribute.</param>
    /// <returns>The ids.</returns>
    private static IEnumerable<string> ReferencesIn(XAttribute attribute)
    {
        var name = attribute.Name.LocalName;
        if (name.StartsWith("aria-", StringComparison.Ordinal))
        {
            return attribute.Value.Split(' ');
        }

        if (name == "href" && attribute.Value.StartsWith('#'))
        {
            return [attribute.Value[1..]];
        }

        return Regex.Matches(attribute.Value, "url\\(\\s*['\"]?#([^)'\"\\s]+)", RegexOptions.None, TimeSpan.FromSeconds(5)).Select(m => m.Groups[1].Value);
    }

    /// <summary>
    ///     Test that two copies of the same picture, with different prefixes, share no id, and that the ids of a picture
    ///     cannot collide with the ids of the drawing it is spliced into when the prefix occurs nowhere in the drawing.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_TwoCopiesAndHostIds_ShareNoId()
    {
        // Arrange: a picture whose ids are also the ids of the drawing around it
        var picture = Picture("viewBox='0 0 10 10'", "<defs><linearGradient id='g'/></defs><rect width='5' height='5' fill='url(#g)'/>");
        var box = new SpliceBox(0, 0, 10, 10);

        // Act
        var first = Parse(SvgPictureSplicer.Splice(picture, box, null, "cnv1-", Plain));
        var second = Parse(SvgPictureSplicer.Splice(picture, box, null, "cnv2-", Plain));

        // Assert: the ids of the two copies are disjoint and none is the plain id the drawing may use
        var one = first.DescendantsAndSelf().Select(e => e.Attribute("id")?.Value).Where(v => v is not null).ToHashSet();
        var two = second.DescendantsAndSelf().Select(e => e.Attribute("id")?.Value).Where(v => v is not null).ToHashSet();
        Assert.Empty(one.Intersect(two));
        Assert.DoesNotContain("g", one);
        Assert.DoesNotContain("clip", one);
        Assert.Contains("cnv1-g", one);
        Assert.Contains("cnv2-g", two);
    }

    /// <summary>
    ///     Test the rewrite of one attribute value: the cases a picture can hold, and the values it leaves alone.
    /// </summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="value">The value.</param>
    /// <param name="expected">The rewritten value.</param>
    [Theory]
    [InlineData("id", "a", "p-a")]
    [InlineData("xml:id", "a", "p-a")]
    [InlineData("fill", "URL(#a)", "url(#p-a)")]
    [InlineData("fill", "Url('#a') red", "url('#p-a') red")]
    [InlineData("href", "#a", "#p-a")]
    [InlineData("xlink:href", "#a", "#p-a")]
    [InlineData("href", "other.svg#a", "other.svg#a")]
    [InlineData("href", "data:image/png;base64,AAAA", "data:image/png;base64,AAAA")]
    [InlineData("fill", "url(#a) red", "url(#p-a) red")]
    [InlineData("fill", "url('#a')", "url('#p-a')")]
    [InlineData("fill", "url(\"#a\")", "url(\"#p-a\")")]
    [InlineData("clip-path", "url( #a )", "url(#p-a)")]
    [InlineData("filter", "url(https://example.com/x.svg#a)", "url(https://example.com/x.svg#a)")]
    [InlineData("aria-describedby", "a  b", "p-a p-b")]
    [InlineData("class", "a b", "a b")]
    [InlineData("fill", "red", "red")]
    public void SvgPictureSplicer_Rewrite_Attribute_PrefixesIdsAndReferences(string name, string value, string expected)
    {
        // Arrange / Act
        var rewritten = SvgPictureSplicer.Rewrite(name, value, "p-");

        // Assert
        Assert.Equal(expected, rewritten);
    }

    /// <summary>
    ///     Test that the group sets the inherited properties to their initial values, so that what surrounds the
    ///     <c>image</c> element does not change the picture, and that the root attributes of the picture override them and
    ///     add to them.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_InheritedProperties_AreResetAndRootAttributesApply()
    {
        // Arrange: a picture whose root sets a fill and an opacity, and has a style sheet and a script that are not carried
        var picture = Picture(
            "viewBox='0 0 10 10' fill='red' opacity='0.5' version='1.1'",
            "<style>rect { fill: blue }</style><script>alert(1)</script><rect width='5' height='5'/>");

        // Act
        var xml = SvgPictureSplicer.Splice(picture, new SpliceBox(0, 0, 10, 10), null, "p-", Plain);

        // Assert: the properties are inline style, which a style sheet of the drawing does not override
        var content = Parse(xml).Descendants().Single(e => e.Attribute("transform") is not null);
        var style = Style(content);
        Assert.Equal("red", style["fill"]);
        Assert.Equal("0.5", style["opacity"]);
        Assert.Equal("none", style["stroke"]);
        Assert.Equal("nonzero", style["fill-rule"]);
        Assert.Equal("initial", style["font-family"]);
        Assert.Equal("visible", content.Attribute("visibility")!.Value);
        Assert.Null(content.Attribute("fill"));
        Assert.Null(content.Attribute("version"));
        Assert.Equal(["rect"], content.Elements().Select(e => e.Name.LocalName));
        Assert.DoesNotContain("alert", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("blue", xml, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that the presentation attributes of the elements of a picture become inline style, merged with a
    ///     <c>style</c> attribute (which wins), and that the classes are renamed with the prefix.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_PresentationAttributes_BecomeInlineStyleAndClassesAreRenamed()
    {
        // Arrange
        var picture = Picture(
            "viewBox='0 0 10 10'",
            "<g class='a b' stroke='red'><text class='node' font-size='12' font-family=\"'Liberation Sans', Arial\" fill='blue' style='fill:green;stroke-width:2'>x</text>"
            + "<rect width='5' height='5' fill='url(#g)' stroke-opacity='.5'/></g>");

        // Act
        var xml = SvgPictureSplicer.Splice(picture, new SpliceBox(0, 0, 10, 10), null, "p-", Plain);

        // Assert
        var content = Parse(xml).Descendants().Single(e => e.Attribute("transform") is not null);
        var group = content.Elements().Single();
        Assert.Equal("p-a p-b", group.Attribute("class")!.Value);
        Assert.Equal("red", Style(group)["stroke"]);
        Assert.Null(group.Attribute("stroke"));
        var text = group.Elements().First();
        Assert.Equal("p-node", text.Attribute("class")!.Value);
        var style = Style(text);
        Assert.Equal(("green", "2", "12px", "'Liberation Sans', Arial"), (style["fill"], style["stroke-width"], style["font-size"], style["font-family"]));
        Assert.Null(text.Attribute("fill"));
        Assert.Null(text.Attribute("font-size"));
        Assert.Equal("url(#p-g)", Style(group.Elements().Last())["fill"]);
    }

    /// <summary>
    ///     Test that a property a style sheet of the drawing sets is stated on every element that does not set it: an
    ///     inherited property as <c>inherit</c>, and a property that is not inherited as its initial value.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_HostProperties_AreStatedOnTheElements()
    {
        // Arrange: a drawing that sets fill, font-family, opacity and stroke-width
        var picture = Picture(
            "viewBox='0 0 10 10' fill='teal'",
            "<g stroke-width='3'><text>x</text><path d='M0 0' stroke-width='1em'/><rect width='1' height='1' fill='red' opacity='.5'/></g>");
        var host = SvgPictureSplicer.FindHostProperties("<svg><style>text{fill:red;font:12px serif} g,path{opacity:.3;stroke-width:9}</style></svg>");

        // Act
        var xml = SvgPictureSplicer.Splice(picture, new SpliceBox(0, 0, 10, 10), null, "p-", Plain, host);

        // Assert
        var content = Parse(xml).Descendants().Single(e => e.Attribute("transform") is not null);
        var group = content.Elements().Single();
        Assert.Equal(("1", "3"), (Style(group)["opacity"], Style(group)["stroke-width"]));
        var text = group.Elements().First();
        var style = Style(text);
        Assert.Equal(("inherit", "inherit", "inherit", "1", "inherit"), (style["fill"], style["font-family"], style["font-size"], style["opacity"], style["stroke-width"]));
        Assert.Equal("1em", Style(group.Elements().ElementAt(1))["stroke-width"]);
        Assert.Equal(("red", ".5"), (Style(group.Elements().Last())["fill"], Style(group.Elements().Last())["opacity"]));
        Assert.Equal("teal", Style(content)["fill"]);
        Assert.Equal("1", Style(content)["opacity"]);
    }

    /// <summary>
    ///     Test that the properties a style sheet sets are found, with the <c>font</c> shorthand as its parts, and that a
    ///     drawing without a style sheet has none.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_FindHostProperties_FindsThePropertiesOfTheStyleSheets()
    {
        // Act
        var found = SvgPictureSplicer.FindHostProperties(
            "<svg><style type='text/css'><![CDATA[ /* c */ .a{fill:red; Stroke-Width: 2} @media print { text { font: 10px x } } x{margin:1}]]></style><style>y{opacity:1}</style></svg>");

        // Assert
        Assert.Equal(
            ["fill", "font-family", "font-size", "font-style", "font-weight", "line-height", "opacity", "stroke-width"],
            found.Order(StringComparer.Ordinal));
        Assert.Empty(SvgPictureSplicer.FindHostProperties("<svg><g fill='red'/></svg>"));
    }

    /// <summary>
    ///     Test that character data and the attribute values of a picture are escaped, and that comments are dropped.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_TextAndAttributes_AreEscapedAndCommentsDropped()
    {
        // Arrange
        var picture = Picture(
            "viewBox='0 0 10 10'",
            "<!-- gone --><text x='1' y='2' data-note='a &amp; &quot;b&quot; &lt;c&gt;'>x &lt; y &amp; z &gt; w<![CDATA[ <raw> ]]></text>");

        // Act
        var xml = SvgPictureSplicer.Splice(picture, new SpliceBox(0, 0, 10, 10), null, "p-", Plain);

        // Assert: the result is well-formed with the same text and value, and has no comment
        var text = Parse(xml).Descendants().Single(e => e.Name.LocalName == "text");
        Assert.Equal("x < y & z > w <raw> ", text.Value);
        Assert.Equal("a & \"b\" <c>", text.Attribute("data-note")!.Value);
        Assert.DoesNotContain("gone", xml, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that a group written for an element with a prefix declares the SVG namespace as the default one, so the
    ///     elements of the picture are SVG too, and that a namespace prefix of the picture is declared only when it is used.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_PrefixedHost_DeclaresTheDefaultNamespace()
    {
        // Arrange: an element written svg:image, and a picture that uses xlink and one that does not
        var host = new SpliceHost("svg:g", " opacity=\"0.5\"", true);
        var usesXlink = Picture("viewBox='0 0 10 10'", "<use xlink:href='#a'/>");
        var plain = Picture("viewBox='0 0 10 10'");

        // Act
        var withLink = SvgPictureSplicer.Splice(usesXlink, new SpliceBox(0, 0, 10, 10), null, "p-", host);
        var without = SvgPictureSplicer.Splice(plain, new SpliceBox(0, 0, 10, 10), null, "p-", host);

        // Assert
        Assert.StartsWith("<svg:g xmlns=\"" + Svg + "\" xmlns:xlink=\"" + Xlink + "\" opacity=\"0.5\">", withLink, StringComparison.Ordinal);
        Assert.StartsWith("<svg:g xmlns=\"" + Svg + "\" opacity=\"0.5\">", without, StringComparison.Ordinal);
        Assert.EndsWith("</svg:g>", without, StringComparison.Ordinal);
        Assert.Equal(Svg, Parse(without).Name.NamespaceName);
        Assert.Equal(Svg, Parse(without).Descendants().First(e => e.Name.LocalName == "clipPath").Name.NamespaceName);
    }

    /// <summary>
    ///     Test the absolute lengths the splice reads, and the ones it refuses.
    /// </summary>
    /// <param name="text">The length.</param>
    /// <param name="expected">The length in user units, or <see langword="null"/> when it cannot be read.</param>
    [Theory]
    [InlineData("10", 10.0)]
    [InlineData("10px", 10.0)]
    [InlineData(" 1.5e1 ", 15.0)]
    [InlineData(".5", 0.5)]
    [InlineData("12pt", 16.0)]
    [InlineData("1pc", 16.0)]
    [InlineData("1in", 96.0)]
    [InlineData("25.4mm", 96.0)]
    [InlineData("2.54cm", 96.0)]
    [InlineData("101.6Q", 96.0)]
    [InlineData("50%", null)]
    [InlineData("2em", null)]
    [InlineData("auto", null)]
    [InlineData("", null)]
    [InlineData("1e999", null)]
    public void SvgPictureSplicer_TryParseLength_ReadsAbsoluteLengthsOnly(string text, double? expected)
    {
        // Arrange / Act
        var ok = SvgPictureSplicer.TryParseLength(text, out var pixels);

        // Assert
        Assert.Equal(expected is not null, ok);
        if (expected is { } value)
        {
            Assert.Equal(value, pixels, 6);
        }
    }

    /// <summary>
    ///     Test the reading of a <c>preserveAspectRatio</c> value.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="align">The expected alignment.</param>
    /// <param name="slice">Whether the picture is sliced.</param>
    [Theory]
    [InlineData(null, "xMidYMid", false)]
    [InlineData("", "xMidYMid", false)]
    [InlineData("xMinYMax slice", "xMinYMax", true)]
    [InlineData("none meet", "none", false)]
    [InlineData("defer xMaxYMin", "xMaxYMin", false)]
    [InlineData("xMinYMin sliced", "xMidYMid", false)]
    [InlineData("a b c", "xMidYMid", false)]
    public void SvgPictureSplicer_ParseAspect_ReadsAlignmentAndSlice(string? value, string align, bool slice)
    {
        // Arrange / Act
        var (actualAlign, actualSlice) = SvgPictureSplicer.ParseAspect(value);

        // Assert
        Assert.Equal((align, slice), (actualAlign, actualSlice));
    }

    /// <summary>
    ///     Test that the clip path the splice adds has an id the picture does not use: a picture that has an element with the
    ///     id <c>clip</c> (or <c>clip1</c>) keeps it, every id is unique, and the clip group references its own clip path.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_PictureWithClipId_DoesNotCollideWithTheClipPath()
    {
        // Arrange
        var picture = Picture(
            "viewBox='0 0 10 10'",
            "<clipPath id='clip'><rect width='5' height='5'/></clipPath><clipPath id='clip1'><rect width='4' height='4'/></clipPath>"
            + "<rect width='9' height='9' clip-path='url(#clip)'/>");

        // Act
        var xml = SvgPictureSplicer.Splice(picture, new SpliceBox(0, 0, 10, 10), null, "p-", Plain);

        // Assert
        var group = Parse(xml);
        var ids = group.DescendantsAndSelf().Select(e => e.Attribute("id")?.Value).OfType<string>().ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.Contains("p-clip", ids);
        Assert.Contains("p-clip1", ids);
        var own = group.Elements().Single(e => e.Name.LocalName == "clipPath").Attribute("id")!.Value;
        Assert.Equal("p-clip2", own);
        Assert.Equal($"url(#{own})", Style(group.Elements().Single(e => e.Name.LocalName == "g"))["clip-path"]);
        Assert.Equal("url(#p-clip)", Style(group.Descendants().Single(e => e.Name.LocalName == "rect" && e.Attribute("width")!.Value == "9"))["clip-path"]);
    }

    /// <summary>
    ///     Test that an <c>xml:id</c> is prefixed like an <c>id</c>, and the references to it follow.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_XmlId_IsPrefixedAndReferencesFollow()
    {
        // Arrange
        var picture = Picture("viewBox='0 0 10 10'", "<defs><g xml:id='shape'><rect width='1' height='1'/></g></defs><use href='#shape'/>");

        // Act
        var xml = SvgPictureSplicer.Splice(picture, new SpliceBox(0, 0, 10, 10), null, "p-", Plain);

        // Assert
        var group = Parse(xml);
        XNamespace xmlNs = "http://www.w3.org/XML/1998/namespace";
        Assert.Equal("p-shape", group.Descendants().Single(e => e.Attribute(xmlNs + "id") is not null).Attribute(xmlNs + "id")!.Value);
        Assert.Equal("#p-shape", group.Descendants().Single(e => e.Name.LocalName == "use").Attribute("href")!.Value);
    }

    /// <summary>
    ///     Test that a namespace prefix used only by an attribute of the root the group carries (<c>inkscape:label</c>) is
    ///     declared, so the result is well-formed.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_PrefixUsedByARootAttribute_IsDeclared()
    {
        // Arrange: the content does not use the prefix
        var picture = Picture("viewBox='0 0 10 10' xmlns:inkscape='http://www.inkscape.org/namespaces/inkscape' inkscape:label='Layer'");

        // Act
        var xml = SvgPictureSplicer.Splice(picture, new SpliceBox(0, 0, 10, 10), null, "p-", Plain);

        // Assert: Parse fails on an undeclared prefix, since its root declares only SVG and XLink
        var group = Parse(xml);
        XNamespace inkscape = "http://www.inkscape.org/namespaces/inkscape";
        Assert.Equal("Layer", group.Descendants().Single(e => e.Attribute(inkscape + "label") is not null).Attribute(inkscape + "label")!.Value);
    }

    /// <summary>
    ///     Test that the <c>transform</c> of the root of a picture is composed into the transform of its content: the
    ///     placement, then the root transform, then the viewBox into the viewport, with the box as the clip.
    /// </summary>
    /// <param name="transform">The <c>transform</c> of the root.</param>
    /// <param name="expected">The transform of the content.</param>
    [Theory]
    [InlineData("translate(10 0)", "translate(10 70) scale(2) translate(10 0) translate(0 0)")]
    [InlineData("rotate(90)", "translate(10 70) scale(2) rotate(90) translate(0 0)")]
    [InlineData("skewX(30) scale(0.5, 2)", "translate(10 70) scale(2) skewX(30) scale(0.5, 2) translate(0 0)")]
    [InlineData("matrix(1 0 0 1 5 6)", "translate(10 70) scale(2) matrix(1 0 0 1 5 6) translate(0 0)")]
    public void SvgPictureSplicer_Splice_RootTransform_IsComposedIntoTheContentTransform(string transform, string expected)
    {
        // Arrange: a 100 by 50 picture in a square box of 200 at 10,20, the default aspect centering it (translate 10 70, scale 2)
        var picture = Picture($"viewBox='0 0 100 50' width='100' height='50' transform='{transform}'");

        // Act
        var xml = SvgPictureSplicer.Splice(picture, new SpliceBox(10, 20, 200, 200), null, "p-", Plain);

        // Assert: the root transform is not dropped, and the content is clipped to the box (the root transform moves the viewport)
        var group = Parse(xml);
        Assert.Equal(expected, group.Descendants().Single(e => e.Attribute("transform") is not null).Attribute("transform")!.Value);
        var rect = group.Descendants().Single(e => e.Name.LocalName == "clipPath").Elements().Single();
        Assert.Equal(["10", "20", "200", "200"], new[] { "x", "y", "width", "height" }.Select(a => rect.Attribute(a)!.Value));
    }

    /// <summary>
    ///     Test that a root transform that is not a list of transform functions is refused.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_InvalidRootTransform_ThrowsSpliceException()
    {
        // Arrange
        var picture = Picture("viewBox='0 0 10 10' transform='translate(a b)'");

        // Act / Assert
        var ex = Assert.Throws<SpliceException>(() => SvgPictureSplicer.Splice(picture, new SpliceBox(0, 0, 10, 10), null, "p-", Plain));
        Assert.Contains("transform", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that <c>defer</c> on the <c>preserveAspectRatio</c> of the <c>image</c> element yields to the aspect of the
    ///     root of the picture when it has one, and to the value after the keyword when it has none.
    /// </summary>
    /// <param name="imageAspect">The value of the <c>image</c> element.</param>
    /// <param name="rootAspect">The attribute text of the root, or empty.</param>
    /// <param name="expected">The translation, the scales, and the clip rectangle of the 100 by 50 picture in the box 10,20,200,200.</param>
    [Theory]
    [InlineData("defer xMaxYMax slice", "preserveAspectRatio='xMinYMin meet'", new double[] { 10, 20, 2, 2, 10, 20, 200, 100 })]
    [InlineData("defer xMaxYMax slice", "", new double[] { -190, 20, 4, 4, 10, 20, 200, 200 })]
    [InlineData("defer", "preserveAspectRatio='xMaxYMax meet'", new double[] { 10, 120, 2, 2, 10, 120, 200, 100 })]
    [InlineData("xMaxYMax slice", "preserveAspectRatio='xMinYMin meet'", new double[] { -190, 20, 4, 4, 10, 20, 200, 200 })]
    public void SvgPictureSplicer_Splice_DeferredAspect_UsesTheRootAspectOfThePicture(string imageAspect, string rootAspect, double[] expected)
    {
        // Arrange
        var picture = Picture($"viewBox='0 0 100 50' width='100' height='50' {rootAspect}");

        // Act
        var xml = SvgPictureSplicer.Splice(picture, new SpliceBox(10, 20, 200, 200), imageAspect, "p-", Plain);

        // Assert
        AssertPlacement(xml, expected);
    }

    /// <summary>
    ///     Test that a picture that refers to a resource outside its document is refused with the reference named, and that
    ///     the references that stay inside it (fragments, raster data URIs, links of an <c>a</c> element) are kept.
    /// </summary>
    /// <param name="content">The markup inside the root.</param>
    [Theory]
    [InlineData("<image href='https://example.com/a.png' width='5' height='5'/>")]
    [InlineData("<image xlink:href='photo.png' width='5' height='5'/>")]
    [InlineData("<image href='data:image/svg+xml;base64,PHN2Zy8+' width='5' height='5'/>")]
    [InlineData("<use href='other.svg#shape'/>")]
    [InlineData("<defs><filter id='f'><feImage href='http://example.com/x.png'/></filter></defs><rect width='5' height='5'/>")]
    [InlineData("<rect width='5' height='5' style='fill:url(http://example.com/a.svg#g)'/>")]
    [InlineData("<rect width='5' height='5' filter=\"url('f.svg#blur')\"/>")]
    [InlineData("<rect width='5' height='5' fill='url(  file:///c:/x.svg#g)'/>")]
    [InlineData("<foreignObject width='5' height='5'><div xmlns='http://www.w3.org/1999/xhtml'><img src='x.png'/></div></foreignObject>")]
    public void SvgPictureSplicer_Splice_ExternalReference_ThrowsSpliceException(string content)
    {
        // Arrange
        var picture = Picture("viewBox='0 0 10 10'", content);

        // Act / Assert: the splice and the check both refuse it
        Assert.Throws<SpliceException>(() => SvgPictureSplicer.Splice(picture, new SpliceBox(0, 0, 10, 10), null, "p-", Plain));
        Assert.Throws<SpliceException>(() => SvgPictureSplicer.CheckSelfContained(picture));
    }

    /// <summary>
    ///     Test that the references inside the document are kept, a style sheet that imports a resource is dropped, and a
    ///     <c>style</c> attribute that stays inside the document is fine.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_InternalReferences_AreKept()
    {
        // Arrange
        var picture = Picture(
            "viewBox='0 0 10 10'",
            "<style>@import url(http://example.com/x.css); @font-face{font-family:F;src:url(http://example.com/f.woff)}</style>"
            + "<defs><linearGradient id='g'><stop offset='0' stop-color='red'/></linearGradient></defs>"
            + "<a href='https://example.com/page'><rect width='5' height='5' style='fill:url(#g)'/></a>"
            + "<image href='data:image/png;base64,AAAA' width='1' height='1'/><use xlink:href='#g'/>");

        // Act
        SvgPictureSplicer.CheckSelfContained(picture);
        var xml = SvgPictureSplicer.Splice(picture, new SpliceBox(0, 0, 10, 10), null, "p-", Plain);

        // Assert: the sheet is gone (with what it named), the links and the fragment references remain
        Assert.DoesNotContain("@import", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("woff", xml, StringComparison.Ordinal);
        Assert.Contains("https://example.com/page", xml, StringComparison.Ordinal);
        Assert.Contains("fill:url(#p-g)", xml, StringComparison.Ordinal);
        Assert.Contains("href=\"#p-g\"", xml, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that the presentation of every kind of element of a picture is protected from the style sheets of the
    ///     drawing: the stops of a gradient, the content of a marker, a pattern, and a clip path, filter primitives, text
    ///     properties, and the properties no cascade of the SVG library covers; and that what a <c>use</c> element
    ///     instantiates inherits from the <c>use</c>.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_HostPropertiesOfEveryElement_AreStated()
    {
        // Arrange: a picture with resources, text, and a symbol and a use, and a drawing whose style rules set what they hold
        var picture = Picture(
            "viewBox='0 0 10 10' fill='teal'",
            "<defs><linearGradient id='g'><stop offset='0'/></linearGradient>"
            + "<marker id='m' markerWidth='4' markerHeight='4'><path d='M0 0 L4 2 L0 4 Z'/></marker>"
            + "<pattern id='p' width='4' height='4' patternUnits='userSpaceOnUse'><rect width='2' height='2'/></pattern>"
            + "<clipPath id='c'><rect width='5' height='5'/></clipPath>"
            + "<filter id='f'><feFlood flood-color='blue'/></filter>"
            + "<symbol id='s'><rect width='1' height='1'/></symbol><g id='shape'><rect width='1' height='1'/></g></defs>"
            + "<text x='1' y='2' dominant-baseline='middle'>x</text><use href='#shape' fill='green'/><rect width='9' height='9' visibility='hidden'/>");
        var host = SvgPictureSplicer.FindHostProperties(
            "<svg><style>stop{stop-color:red;stop-opacity:.3} marker,pattern,clipPath,defs{fill:red;stroke:blue} "
            + "text{visibility:hidden;paint-order:stroke;color:red;text-decoration:underline;dominant-baseline:hanging} "
            + "feFlood{flood-color:red;flood-opacity:.2} *{mix-blend-mode:multiply;display:none} symbol{overflow:visible} "
            + "marker{marker:url(#x)}</style></svg>");

        // Act
        var xml = SvgPictureSplicer.Splice(picture, new SpliceBox(0, 0, 10, 10), null, "p-", Plain, host);

        // Assert
        var group = Parse(xml);
        XElement Find(string name) => group.Descendants().First(e => e.Name.LocalName == name);
        var content = group.Descendants().Single(e => e.Attribute("transform") is not null);
        var contentStyle = Style(content);
        Assert.Equal(("visible", "black", "normal"), (contentStyle["visibility"], contentStyle["color"], contentStyle["paint-order"]));
        Assert.Equal(("black", "1"), (Style(Find("stop"))["stop-color"], Style(Find("stop"))["stop-opacity"]));
        Assert.Equal(("1", "blue"), (Style(Find("feFlood"))["flood-opacity"], Style(Find("feFlood"))["flood-color"]));
        Assert.Equal("blue", Find("feFlood").Attribute("flood-color")!.Value);
        Assert.Equal("hidden", Style(Find("symbol"))["overflow"]);
        Assert.Equal("hidden", Style(Find("marker"))["overflow"]);

        // The content of a marker, a pattern, and a clip path inherits from them, as it does without a rule of the drawing
        Assert.Equal("inherit", Style(Find("marker").Elements().First())["fill"]);
        Assert.Equal("inherit", Style(Find("pattern").Elements().First())["fill"]);
        Assert.Equal("inherit", Style(group.Descendants().Single(e => e.Attribute("id")?.Value == "p-c").Elements().First())["fill"]);
        Assert.Equal("inherit", Style(Find("marker"))["marker-start"]);
        Assert.Equal("inherit", Style(Find("defs"))["fill"]);
        Assert.Equal("inherit", Style(Find("text"))["visibility"]);
        Assert.Equal(("normal", "none", "inline"), (Style(Find("text"))["mix-blend-mode"], Style(Find("text"))["text-decoration"], Style(Find("text"))["display"]));
        Assert.Equal("middle", Style(Find("text"))["dominant-baseline"]);
        Assert.Equal("hidden", Style(group.Descendants().First(e => e.Name.LocalName == "rect" && e.Attribute("visibility") is not null))["visibility"]);

        // What a use element instantiates inherits from the use, which it does with the keyword
        var shape = group.Descendants().Single(e => e.Attribute("id")?.Value == "p-shape").Elements().Single();
        Assert.Equal(("inherit", "inherit"), (Style(shape)["fill"], Style(shape)["visibility"]));
    }
}
