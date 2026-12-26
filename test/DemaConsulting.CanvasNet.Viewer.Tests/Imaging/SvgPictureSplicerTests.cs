using System.Numerics;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Viewer.Tests.Imaging;

/// <summary>
///     Unit tests for the SvgPictureSplicer unit: how the typed model of a picture is placed into the box of an
///     <c>image</c> element (the transform, the clip, the <c>preserveAspectRatio</c>), how its ids are made unique, what the
///     group that replaces the element carries over, and what keeps a picture from being spliced.
/// </summary>
public class SvgPictureSplicerTests
{
    /// <summary>The namespace of SVG.</summary>
    private const string Svg = "http://www.w3.org/2000/svg";

    /// <summary>The namespace of the legacy link attribute.</summary>
    private const string Xlink = "http://www.w3.org/1999/xlink";

    /// <summary>
    ///     Reads the SVG of a picture into the typed model.
    /// </summary>
    /// <param name="rootAttributes">The attributes of the root besides the namespaces.</param>
    /// <param name="content">The markup inside the root.</param>
    /// <returns>The model.</returns>
    private static SvgDocument Picture(string rootAttributes, string content = "<rect width='10' height='10'/>")
    {
        return SvgReader.Read($"<svg xmlns='{Svg}' xmlns:xlink='{Xlink}' {rootAttributes}>{content}</svg>");
    }

    /// <summary>
    ///     Reads an <c>image</c> element that is replaced.
    /// </summary>
    /// <param name="attributes">The attributes of the element besides its link.</param>
    /// <returns>The element.</returns>
    private static SvgImage Host(string attributes = "")
    {
        return (SvgImage)SvgReader.Read($"<svg xmlns='{Svg}' xmlns:xlink='{Xlink}'><image href='p.mmd' {attributes}/></svg>").Root.Children.Single();
    }

    /// <summary>
    ///     Splices a picture into a box.
    /// </summary>
    /// <param name="picture">The picture.</param>
    /// <param name="box">The box.</param>
    /// <param name="hostAttributes">The attributes of the <c>image</c> element.</param>
    /// <param name="prefix">The id prefix.</param>
    /// <returns>The group that replaces the element.</returns>
    private static SvgGroup Splice(SvgDocument picture, SpliceBox box, string hostAttributes = "", string prefix = "p-")
    {
        return SvgPictureSplicer.Splice(picture, Host(hostAttributes), box, prefix, new SvgNotes());
    }

    /// <summary>
    ///     Gets the clip path of a spliced group.
    /// </summary>
    /// <param name="outer">The group.</param>
    /// <returns>The clip path.</returns>
    private static SvgClipPath ClipOf(SvgGroup outer) => (SvgClipPath)outer.Children[0];

    /// <summary>
    ///     Gets the group that clips to the clip path of a spliced group.
    /// </summary>
    /// <param name="outer">The group.</param>
    /// <returns>The clipping group.</returns>
    private static SvgGroup ClippedOf(SvgGroup outer) => (SvgGroup)outer.Children[1];

    /// <summary>
    ///     Gets the group that holds the content of a spliced picture.
    /// </summary>
    /// <param name="outer">The group.</param>
    /// <returns>The group of the content.</returns>
    private static SvgGroup InnerOf(SvgGroup outer) => (SvgGroup)ClippedOf(outer).Children.Single();

    /// <summary>
    ///     Enumerates a node and everything below it.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The nodes, each before its children.</returns>
    private static IEnumerable<SvgNode> All(SvgNode node)
    {
        yield return node;
        foreach (var child in node.GetChildren().SelectMany(All))
        {
            yield return child;
        }
    }

    /// <summary>
    ///     Reads the placement a splice built: the translate and scale of the group that holds the content, and the clip
    ///     rectangle.
    /// </summary>
    /// <param name="outer">The group.</param>
    /// <returns>Eight numbers: the translation, the scales, and the clip rectangle.</returns>
    private static double[] Placement(SvgGroup outer)
    {
        var matrix = InnerOf(outer).Transform ?? Matrix3x2.Identity;
        var rect = (SvgRect)ClipOf(outer).Children.Single();
        return [matrix.M31, matrix.M32, matrix.M11, matrix.M22, rect.X.Value, rect.Y.Value, rect.Width.Value, rect.Height.Value];
    }

    /// <summary>
    ///     Asserts the placement a splice built.
    /// </summary>
    /// <param name="outer">The group.</param>
    /// <param name="expected">The expected translation, scales, and clip rectangle: eight numbers.</param>
    private static void AssertPlacement(SvgGroup outer, params double[] expected)
    {
        var actual = Placement(outer);
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], 3);
        }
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
        var group = Splice(picture, new SpliceBox(10, 20, 200, 200), aspect is null ? string.Empty : $"preserveAspectRatio='{aspect}'");

        // Assert
        AssertPlacement(group, expected);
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
        var group = Splice(picture, new SpliceBox(0, 0, 200, 100));

        // Assert: shown at its own size, 75 from the left, and clipped to what it covers
        AssertPlacement(group, 75, 0, 1, 1, 75, 0, 50, 100);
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
        var group = Splice(picture, new SpliceBox(0, 0, 100, 50));

        // Assert
        AssertPlacement(group, -10, -20, 1, 1, 0, 0, 100, 50);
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
        var group = Splice(picture, new SpliceBox(0, 0, 200, 100));

        // Assert: the square is twice its size, in the middle of the viewport, and nothing outside it is visible
        AssertPlacement(group, 50, 0, 2, 2, 50, 0, 100, 100);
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
        var half = Splice(inches, new SpliceBox(0, 0, 96, 48));
        var same = Splice(onlyWidth, new SpliceBox(0, 0, 100, 50));

        // Assert: half the size, and no transform at all for the same size
        AssertPlacement(half, 0, 0, 0.5, 0.5, 0, 0, 96, 48);
        Assert.Null(InnerOf(same).Transform);
    }

    /// <summary>
    ///     Test that a picture that cannot be placed is refused with the reason: no size, a size that needs a context, and a
    ///     box with no area.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_PictureThatCannotBePlaced_ThrowsSpliceException()
    {
        // Arrange / Act / Assert
        var box = new SpliceBox(0, 0, 10, 10);
        Assert.Contains("neither a viewBox", Assert.Throws<SpliceException>(() => Splice(Picture(string.Empty), box)).Message, StringComparison.Ordinal);
        Assert.Contains("'50%'", Assert.Throws<SpliceException>(() => Splice(Picture("width='50%' height='10'"), box)).Message, StringComparison.Ordinal);
        Assert.Contains("'2em'", Assert.Throws<SpliceException>(() => Splice(Picture("height='2em' width='3'"), box)).Message, StringComparison.Ordinal);
        Assert.Contains("no usable size", Assert.Throws<SpliceException>(() => Splice(Picture("viewBox='0 0 1 1'"), new SpliceBox(0, 0, 0, 5))).Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>(() => SvgPictureSplicer.Splice(null!, Host(), box, "p-", new SvgNotes()));
        Assert.Throws<ArgumentNullException>(() => SvgPictureSplicer.Splice(Picture("viewBox='0 0 1 1'"), null!, box, "p-", new SvgNotes()));
        Assert.Throws<ArgumentException>(() => Splice(Picture("viewBox='0 0 1 1'"), box, prefix: string.Empty));
    }

    /// <summary>
    ///     Test that a picture is checked for a usable size and for references outside the document without being placed.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Validate_UsableAndUnusablePictures()
    {
        // Arrange / Act / Assert
        SvgPictureSplicer.Validate(Picture("viewBox='0 0 10 10'", "<rect/>"));
        Assert.Throws<SpliceException>(() => SvgPictureSplicer.Validate(Picture("width='1em' height='1em'")));
        Assert.Throws<SpliceException>(() => SvgPictureSplicer.Validate(Picture("viewBox='0 0 10 10'", "<image href='photo.png' width='1' height='1'/>")));
        Assert.Throws<ArgumentNullException>(() => SvgPictureSplicer.Validate(null!));
    }

    /// <summary>
    ///     Test that the content is clipped by a <c>clipPath</c> of the placement that the group of the content references.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_Content_IsClippedByAClipPath()
    {
        // Arrange / Act
        var group = Splice(Picture("viewBox='0 0 10 10'"), new SpliceBox(5, 6, 20, 20), prefix: "p1-");

        // Assert: the clip path has the id of the prefix, and a group clips to it
        Assert.Equal("p1-clip", ClipOf(group).Id);
        Assert.Equal(new SvgRef<SvgClipPath>("p1-clip"), ClippedOf(group).Style.ClipPath.Value);
        Assert.Equal(SvgValueKind.Value, ClippedOf(group).Style.ClipPath.Kind);
    }

    /// <summary>
    ///     Gets the ids the references of a node name.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The ids of its style properties, links, and templates that refer to an element of the document.</returns>
    private static IEnumerable<string> References(SvgNode node)
    {
        if (node is SvgElement element)
        {
            var style = element.Style;
            foreach (var paint in new[] { style.Fill, style.Stroke })
            {
                if (paint is { Kind: SvgValueKind.Value, Value: SvgPaintReference reference })
                {
                    yield return reference.Server.Id;
                }
            }

            if (style.ClipPath.Kind == SvgValueKind.Value)
            {
                yield return style.ClipPath.Value.Id;
            }

            if (style.Mask.Kind == SvgValueKind.Value)
            {
                yield return style.Mask.Value.Id;
            }

            if (style.Filter.Kind == SvgValueKind.Value)
            {
                yield return style.Filter.Value.Id;
            }

            if (style.MarkerEnd.Kind == SvgValueKind.Value)
            {
                yield return style.MarkerEnd.Value.Id;
            }
        }

        switch (node)
        {
            case SvgUse { Href: { } use }:
                yield return use.Id;
                break;
            case SvgGradient { Template: { } template }:
                yield return template.Id;
                break;
            case SvgPattern { Template: { } patternTemplate }:
                yield return patternTemplate.Id;
                break;
            case SvgImage { Href: { Kind: SvgHrefKind.Fragment } fragment }:
                yield return fragment.Raw[1..];
                break;
            case SvgFeImage { Href: { Kind: SvgHrefKind.Fragment } feFragment }:
                yield return feFragment.Raw[1..];
                break;
        }
    }

    /// <summary>
    ///     Test that the ids of a picture are prefixed and every reference to one is rewritten the same way: gradients,
    ///     markers, clip paths, masks, filters, patterns, templates, <c>use</c> links, and the fragment links of images.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_IdsAndReferences_ArePrefixedConsistently()
    {
        // Arrange: a picture that defines and references one of each kind of resource
        var picture = Picture(
            "viewBox='0 0 100 100' id='root'",
            "<defs><linearGradient id='g'><stop offset='0' stop-color='red'/></linearGradient>"
            + "<linearGradient id='g2' href='#g'/>"
            + "<marker id='m' markerWidth='4' markerHeight='4'><path d='M0 0 L4 2 L0 4 Z'/></marker>"
            + "<clipPath id='c'><rect width='5' height='5'/></clipPath><mask id='k'><rect width='5' height='5' fill='#fff'/></mask>"
            + "<filter id='f'><feGaussianBlur stdDeviation='1' result='blur'/><feImage href='#shape'/></filter>"
            + "<pattern id='pat' width='4' height='4' patternUnits='userSpaceOnUse'><rect width='2' height='2'/></pattern>"
            + "<pattern id='pat2' href='#pat'/>"
            + "<g id='shape'><rect width='9' height='9'/></g></defs>"
            + "<rect id='r' width='9' height='9' fill='url(#g2)' stroke=\"url('#pat2')\" clip-path='url(#c)' mask='url( #k )' filter='url(#f)'/>"
            + "<path d='M0 0 L9 9' marker-end='url(#m)'/><use xlink:href='#shape'/><use href='#shape' x='1'/>");

        // Act
        var group = Splice(picture, new SpliceBox(0, 0, 100, 100), prefix: "cnv7-");

        // Assert: every id has the prefix, and every reference inside the picture finds an id
        var nodes = All(group).ToList();
        var ids = nodes.Select(n => n.Id).Where(id => id is not null).Select(id => id!).ToList();
        Assert.All(ids, id => Assert.StartsWith("cnv7-", id, StringComparison.Ordinal));
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.Contains("cnv7-root", ids);
        Assert.Contains("cnv7-clip", ids);
        var references = nodes.SelectMany(References).ToList();
        Assert.True(references.Count >= 11, $"{references.Count} references");
        Assert.All(references, reference => Assert.Contains(reference, ids));
    }

    /// <summary>
    ///     Test that two copies of the same picture, with different prefixes, share no id, and that no id of a picture is the
    ///     plain id the drawing around it may use.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_TwoCopiesAndHostIds_ShareNoId()
    {
        // Arrange: a picture whose ids are also the ids of the drawing around it
        var picture = Picture("viewBox='0 0 10 10'", "<defs><linearGradient id='g'/></defs><rect width='5' height='5' fill='url(#g)'/>");
        var box = new SpliceBox(0, 0, 10, 10);

        // Act
        var first = Splice(picture, box, prefix: "cnv1-");
        var second = Splice(picture, box, prefix: "cnv2-");

        // Assert: the ids of the two copies are disjoint and none is the plain id the drawing may use
        var one = All(first).Select(n => n.Id).Where(id => id is not null).ToHashSet();
        var two = All(second).Select(n => n.Id).Where(id => id is not null).ToHashSet();
        Assert.Empty(one.Intersect(two));
        Assert.DoesNotContain("g", one);
        Assert.DoesNotContain("clip", one);
        Assert.Contains("cnv1-g", one);
        Assert.Contains("cnv2-g", two);
    }

    /// <summary>
    ///     Test that a picture with an id that is the id of the clip path gets another id for the clip path.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_PictureWithClipId_DoesNotCollideWithTheClipPath()
    {
        // Arrange: the picture has the ids the clip path would take
        var picture = Picture("viewBox='0 0 10 10'", "<rect id='clip' width='5' height='5'/><rect id='clip1' width='5' height='5'/>");

        // Act
        var group = Splice(picture, new SpliceBox(0, 0, 10, 10));

        // Assert: the ids are all different, and the group references the clip path
        var ids = All(group).Select(n => n.Id).Where(id => id is not null).Select(id => id!).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.Equal("p-clip2", ClipOf(group).Id);
        Assert.Equal("p-clip2", ClippedOf(group).Style.ClipPath.Value.Id);
    }

    /// <summary>
    ///     Test that the references that name another document are not rewritten (they are refused before a splice), and
    ///     that classes get the prefix.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_Classes_AreRenamedWithThePrefix()
    {
        // Arrange
        var picture = Picture("viewBox='0 0 10 10' class='top x'", "<g class='a b'><rect class='a' width='1' height='1'/></g>");

        // Act
        var group = Splice(picture, new SpliceBox(0, 0, 10, 10));

        // Assert
        Assert.Equal(["p-top", "p-x"], InnerOf(group).Class);
        var inner = (SvgGroup)InnerOf(group).Children.Single();
        Assert.Equal(["p-a", "p-b"], inner.Class);
        Assert.Equal(["p-a"], inner.Children.Single().Class);
    }

    /// <summary>
    ///     Test that a link to a fragment and a position binding of a picture follow the prefix.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_BindingsAndImageFragments_FollowThePrefix()
    {
        // Arrange
        var picture = SvgReader.Read(
            $"<svg xmlns='{Svg}' xmlns:cn='https://demaconsulting.com/canvasnet' viewBox='0 0 10 10'>"
            + "<image id='pic' href='#other' width='5' height='5'/><line cn:x2y2='#pic node:A' x2='1' y2='1'/></svg>");

        // Act
        var notes = new SvgNotes();
        var group = SvgPictureSplicer.Splice(picture, Host(), new SpliceBox(0, 0, 10, 10), "p-", notes);

        // Assert
        var content = InnerOf(group).Children;
        var image = Assert.IsType<SvgImage>(content[0]);
        Assert.Equal("#p-other", image.Href!.Value.Raw);
        Assert.Equal("#p-pic node:A", notes.BindingOf(content[1])!.X2Y2);
    }

    /// <summary>
    ///     Test the rewrite of the length of an <c>image</c> box: the absolute units of CSS are user units, and a
    ///     percentage, a font-relative unit, and an expression are not.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <param name="unit">The name of the unit.</param>
    /// <param name="expected">The length in user units, or <see langword="null"/> when it has none.</param>
    [Theory]
    [InlineData(10.0, "None", 10.0)]
    [InlineData(10.0, "Px", 10.0)]
    [InlineData(12.0, "Pt", 16.0)]
    [InlineData(1.0, "Pc", 16.0)]
    [InlineData(1.0, "In", 96.0)]
    [InlineData(25.4, "Mm", 96.0)]
    [InlineData(2.54, "Cm", 96.0)]
    [InlineData(101.6, "Q", 96.0)]
    [InlineData(50.0, "Percent", null)]
    [InlineData(2.0, "Em", null)]
    [InlineData(2.0, "Vw", null)]
    public void SvgPictureSplicer_TryResolve_ReadsAbsoluteLengthsOnly(double value, string unit, double? expected)
    {
        // Arrange
        var length = new SvgLength((float)value, Enum.Parse<SvgUnit>(unit));

        // Act
        var resolved = SvgPictureSplicer.TryResolve(length, out var pixels);

        // Assert
        Assert.Equal(expected is not null, resolved);
        if (expected is { } number)
        {
            Assert.Equal(number, pixels, 3);
        }
    }

    /// <summary>
    ///     Test that an expression is not a length the box can be read from, and that a box needs a positive size.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_TryReadBox_RequiresAbsolutePositiveSize()
    {
        // Arrange / Act / Assert
        Assert.True(SvgPictureSplicer.TryReadBox(Host("x='3mm' y='2' width='60mm' height='40'"), out var box));
        Assert.Equal(new SpliceBox(3 * 96 / 25.4, 2, 60 * 96 / 25.4, 40).Width, box.Width, 3);
        Assert.Equal(2, box.Y);
        Assert.False(SvgPictureSplicer.TryReadBox(Host("width='50%' height='10'"), out _));
        Assert.False(SvgPictureSplicer.TryReadBox(Host("width='10' height='calc(1px + 2px)'"), out _));
        Assert.False(SvgPictureSplicer.TryReadBox(Host("width='10'"), out _));
        Assert.False(SvgPictureSplicer.TryReadBox(Host("width='0' height='10'"), out _));
        Assert.False(SvgPictureSplicer.TryReadBox(Host("x='1em' width='10' height='10'"), out _));
    }

    /// <summary>
    ///     Test that every inherited property of the group of the content has the value it has in a separate document, and
    ///     that the values of the root of the picture come after them (<c>inherit</c> being the initial value too).
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_InheritedProperties_AreResetAndRootValuesApply()
    {
        // Arrange: a root that sets some inherited properties, inherits one, and sets a property that does not inherit
        var picture = Picture("viewBox='0 0 10 10' fill='red' stroke-width='3' font-size='20' opacity='inherit' stroke='inherit' display='none'");

        // Act
        var style = InnerOf(Splice(picture, new SpliceBox(0, 0, 10, 10))).Style;

        // Assert: the root's own values, and the initial values for the rest
        Assert.Equal(SvgValue<SvgPaint>.Of(new SvgPaintColor(new DemaConsulting.CanvasNet.Canvas.Rgba32(255, 0, 0, 255))).Value, style.Fill.Value);
        Assert.Equal(3f, style.StrokeWidth.Value.Value);
        Assert.Equal(20f, style.FontSize.Value.Length.Value);
        Assert.Equal(SvgPaintNone.Instance, style.Stroke.Value);
        Assert.Equal(SvgValueKind.Initial, style.Opacity.Kind);
        Assert.Equal(SvgDisplay.None, style.Display.Value);
        Assert.Equal(1f, style.FillOpacity.Value);
        Assert.Equal(SvgLineCap.Butt, style.StrokeLineCap.Value);
        Assert.Equal(SvgTextAnchor.Start, style.TextAnchor.Value);
        Assert.Equal(SvgValueKind.Initial, style.FontFamily.Kind);
        Assert.Equal(SvgValueKind.Initial, style.MarkerEnd.Kind);
        Assert.Equal("ltr", style.Direction.Value);
    }

    /// <summary>
    ///     Test that <c>visibility</c> and <c>paint-order</c>, which inherit, have the value of a separate document in the
    ///     group of the content (visible, normal), the values of the root of the picture come after them, and <c>inherit</c>
    ///     is the initial value too.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_VisibilityAndPaintOrder_ArePinnedLikeOtherInheritedProperties()
    {
        // Act
        var unset = InnerOf(Splice(Picture("viewBox='0 0 10 10'"), new SpliceBox(0, 0, 10, 10))).Style;
        var set = InnerOf(Splice(Picture("viewBox='0 0 10 10' visibility='hidden' paint-order='stroke'"), new SpliceBox(0, 0, 10, 10))).Style;
        var inherited = InnerOf(Splice(Picture("viewBox='0 0 10 10' visibility='inherit' paint-order='inherit'"), new SpliceBox(0, 0, 10, 10))).Style;

        // Assert
        Assert.Equal((SvgVisibility.Visible, SvgPaintOrder.Normal), (unset.Visibility.Value, unset.PaintOrder.Value));
        Assert.Equal((SvgVisibility.Hidden, SvgPaintOrder.StrokeFillMarkers), (set.Visibility.Value, set.PaintOrder.Value));
        Assert.Equal((SvgVisibility.Visible, SvgPaintOrder.Normal), (inherited.Visibility.Value, inherited.PaintOrder.Value));
    }

    /// <summary>
    ///     Test that a relative <c>font-weight</c> of the root of the picture is relative to the initial weight of a separate
    ///     document (400), not to the weight of the drawing around the picture: <c>bolder</c> is 700 and <c>lighter</c> is
    ///     100 by the CSS table, and an absolute weight, <c>inherit</c>, and none are pinned as before.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_RelativeRootFontWeight_IsPinnedAgainstTheInitialWeight()
    {
        // Act
        var bolder = InnerOf(Splice(Picture("viewBox='0 0 10 10' font-weight='bolder'"), new SpliceBox(0, 0, 10, 10))).Style;
        var lighter = InnerOf(Splice(Picture("viewBox='0 0 10 10' font-weight='lighter'"), new SpliceBox(0, 0, 10, 10))).Style;
        var absolute = InnerOf(Splice(Picture("viewBox='0 0 10 10' font-weight='300'"), new SpliceBox(0, 0, 10, 10))).Style;
        var inherited = InnerOf(Splice(Picture("viewBox='0 0 10 10' font-weight='inherit'"), new SpliceBox(0, 0, 10, 10))).Style;
        var unset = InnerOf(Splice(Picture("viewBox='0 0 10 10'"), new SpliceBox(0, 0, 10, 10))).Style;

        // Assert: the numbers of the relative keywords against 400, the absolute weight itself, and the initial value otherwise
        Assert.Equal(new SvgFontWeight(SvgFontWeightKind.Number, 700), bolder.FontWeight.Value);
        Assert.Equal(new SvgFontWeight(SvgFontWeightKind.Number, 100), lighter.FontWeight.Value);
        Assert.Equal(new SvgFontWeight(SvgFontWeightKind.Number, 300), absolute.FontWeight.Value);
        Assert.Equal(SvgValueKind.Initial, inherited.FontWeight.Kind);
        Assert.Equal(SvgValueKind.Initial, unset.FontWeight.Kind);
    }

    /// <summary>
    ///     Test that the group that replaces the <c>image</c> carries over what is not about the picture itself, and not
    ///     what places it.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_HostAttributes_AreCarriedOver()
    {
        // Arrange: an element with an id, classes, a transform, opacity, a clip path, a title, conditions, and image rendering
        var host = (SvgImage)SvgReader.Read(
            $"<svg xmlns='{Svg}'><image id='i' class='k l' transform='rotate(3)' opacity='.5' clip-path='url(#c)' image-rendering='pixelated' "
            + "systemLanguage='en' href='p.mmd' x='1' y='2' width='3' height='4' preserveAspectRatio='none'><title>T</title></image></svg>").Root.Children.Single();

        // Act
        var group = SvgPictureSplicer.Splice(Picture("viewBox='0 0 10 10'"), host, new SpliceBox(1, 2, 3, 4), "p-", new SvgNotes());

        // Assert
        Assert.Equal("i", group.Id);
        Assert.Equal(["k", "l"], group.Class);
        Assert.Equal(host.Transform, group.Transform);
        Assert.Equal(.5f, group.Style.Opacity.Value);
        Assert.Equal("c", group.Style.ClipPath.Value.Id);
        Assert.Equal(SvgValueKind.Unspecified, group.Style.ImageRendering.Kind);
        Assert.Equal("T", group.Title);
        Assert.Equal("en", group.Conditions!.SystemLanguage);
        Assert.Equal(2, group.Children.Count);
    }

    /// <summary>
    ///     Test that a splice changes neither the model of the picture nor the element: they are immutable, and the same
    ///     picture can be spliced again.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_LeavesThePictureAndTheHostUnchanged()
    {
        // Arrange
        var picture = Picture("viewBox='0 0 10 10' id='root'", "<linearGradient id='g'/><rect fill='url(#g)' class='a' width='1' height='1'/>");
        var host = Host("opacity='.5'");
        var before = (picture.Root, host);

        // Act
        var once = SvgPictureSplicer.Splice(picture, host, new SpliceBox(0, 0, 10, 10), "p-", new SvgNotes());
        var twice = SvgPictureSplicer.Splice(picture, host, new SpliceBox(0, 0, 10, 10), "p-", new SvgNotes());

        // Assert
        Assert.Equal(before, (picture.Root, host));
        Assert.Equal(once, twice);
    }

    /// <summary>
    ///     Test that the transform of the root of a picture (SVG 2), as the reader binds it, is composed between its viewBox
    ///     and the placement.
    /// </summary>
    /// <param name="transform">The transform of the root.</param>
    [Theory]
    [InlineData("translate(10 0)")]
    [InlineData("rotate(90)")]
    [InlineData("skewX(30) scale(0.5, 2)")]
    [InlineData("matrix(1 0 0 1 5 6)")]
    public void SvgPictureSplicer_Splice_RootTransform_IsComposedIntoTheContentTransform(string transform)
    {
        // Arrange: the picture of 100 by 50 in the box 10,20,200,200 is scaled by 2 and moved to 10,70
        var picture = Picture($"viewBox='0 0 100 50' transform='{transform}'");
        var root = Assert.NotNull(picture.Root.Transform);
        var expected = root * Matrix3x2.CreateScale(2) * Matrix3x2.CreateTranslation(10, 70);

        // Act
        var group = Splice(picture, new SpliceBox(10, 20, 200, 200));

        // Assert: the content transform is the root transform inside the placement, and the picture is clipped to the box only
        var actual = InnerOf(group).Transform!.Value;
        Assert.Equal(expected.M11, actual.M11, 3);
        Assert.Equal(expected.M12, actual.M12, 3);
        Assert.Equal(expected.M21, actual.M21, 3);
        Assert.Equal(expected.M22, actual.M22, 3);
        Assert.Equal(expected.M31, actual.M31, 3);
        Assert.Equal(expected.M32, actual.M32, 3);
        var clip = (SvgRect)ClipOf(group).Children.Single();
        Assert.Equal((10f, 20f, 200f, 200f), (clip.X.Value, clip.Y.Value, clip.Width.Value, clip.Height.Value));
    }

    /// <summary>
    ///     Test that a <c>defer</c> aspect ratio of the <c>image</c> yields to the aspect ratio of the root of the picture
    ///     when the root states one, also the default <c>xMidYMid meet</c>, and that without <c>defer</c> the one of the
    ///     <c>image</c> applies.
    /// </summary>
    /// <param name="imageAspect">The <c>preserveAspectRatio</c> of the <c>image</c>.</param>
    /// <param name="rootAspect">The attribute of the root, or an empty text.</param>
    /// <param name="expected">The translation, the scales, and the clip rectangle.</param>
    [Theory]
    [InlineData("defer xMaxYMax slice", "preserveAspectRatio='xMinYMin meet'", new double[] { 10, 20, 2, 2, 10, 20, 200, 100 })]
    [InlineData("defer xMaxYMax slice", "", new double[] { -190, 20, 4, 4, 10, 20, 200, 200 })]
    [InlineData("defer xMidYMid", "preserveAspectRatio='xMaxYMax meet'", new double[] { 10, 120, 2, 2, 10, 120, 200, 100 })]
    [InlineData("defer xMaxYMax slice", "preserveAspectRatio='xMidYMid meet'", new double[] { 10, 70, 2, 2, 10, 70, 200, 100 })]
    [InlineData("xMaxYMax slice", "preserveAspectRatio='xMinYMin meet'", new double[] { -190, 20, 4, 4, 10, 20, 200, 200 })]
    public void SvgPictureSplicer_Splice_DeferredAspect_UsesTheRootAspectOfThePicture(string imageAspect, string rootAspect, double[] expected)
    {
        // Arrange: a picture of 100 by 50 in the box 10,20,200,200
        var picture = Picture($"viewBox='0 0 100 50' width='100' height='50' {rootAspect}");

        // Act
        var group = Splice(picture, new SpliceBox(10, 20, 200, 200), $"preserveAspectRatio='{imageAspect}'");

        // Assert
        AssertPlacement(group, expected);
    }

    /// <summary>
    ///     Test that a picture that refers to something outside its document is refused: a link of an <c>image</c> or an
    ///     <c>feImage</c> to a file, the network, or an SVG data URI, and a paint that names another document.
    /// </summary>
    /// <param name="content">The markup of the picture.</param>
    [Theory]
    [InlineData("<image href='https://example.com/a.png' width='5' height='5'/>")]
    [InlineData("<image xlink:href='photo.png' width='5' height='5'/>")]
    [InlineData("<image href='data:image/svg+xml;base64,PHN2Zy8+' width='5' height='5'/>")]
    [InlineData("<defs><filter id='f'><feImage href='http://example.com/x.png'/></filter></defs><rect width='5' height='5'/>")]
    [InlineData("<rect width='5' height='5' style='fill:url(http://example.com/a.svg#g)'/>")]
    [InlineData("<rect width='5' height='5' stroke='url(  file:///c:/x.svg#g)'/>")]
    public void SvgPictureSplicer_CheckSelfContained_ExternalReference_ThrowsSpliceException(string content)
    {
        // Arrange
        var picture = Picture("viewBox='0 0 10 10'", content);

        // Act
        var thrown = Assert.Throws<SpliceException>(() => SvgPictureSplicer.CheckSelfContained(picture));

        // Assert
        Assert.Contains("not part of the document", thrown.Message, StringComparison.Ordinal);
        Assert.Throws<SpliceException>(() => SvgPictureSplicer.Validate(picture));
    }

    /// <summary>
    ///     Test that what the model does not carry is not in a picture and so is not refused: a link of a <c>use</c> to
    ///     another file, a <c>foreignObject</c>, a script, and a style sheet are dropped when the picture is read.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Splice_WhatTheModelDropped_IsNotInTheGroup()
    {
        // Arrange
        var picture = Picture(
            "viewBox='0 0 10 10'",
            "<style>@import url(http://example.com/x.css);</style><script>alert(1)</script><metadata/>"
            + "<use href='other.svg#shape'/><foreignObject width='5' height='5'><div xmlns='http://www.w3.org/1999/xhtml'><img src='x.png'/></div></foreignObject>"
            + "<rect width='5' height='5'/>");

        // Act
        SvgPictureSplicer.CheckSelfContained(picture);
        var group = Splice(picture, new SpliceBox(0, 0, 10, 10));

        // Assert: the picture's findings were reported by the reader, and what is left is the use without a link and the rect
        Assert.NotEmpty(picture.Diagnostics.Items);
        Assert.Contains(All(group), node => node is SvgRect { Width.Value: 5 });
    }

    /// <summary>
    ///     Test that the references inside the document are kept: fragment links, gradients, and a raster <c>data:</c> URI.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_CheckSelfContained_InternalReferences_AreKept()
    {
        // Arrange
        var picture = Picture(
            "viewBox='0 0 10 10'",
            "<defs><linearGradient id='g'><stop offset='0' stop-color='red'/></linearGradient></defs>"
            + "<a href='https://example.com/page'><rect width='5' height='5' style='fill:url(#g)'/></a>"
            + "<image href='data:image/png;base64,AAAA' width='1' height='1'/><image href='#g' width='1' height='1'/><use xlink:href='#g'/>");

        // Act / Assert
        SvgPictureSplicer.CheckSelfContained(picture);
        SvgPictureSplicer.Validate(picture);
    }

    /// <summary>
    ///     Test that the size of a picture is counted: its elements, a title and a description among them, and its depth.
    /// </summary>
    [Fact]
    public void SvgPictureSplicer_Measure_CountsElementsAndDepth()
    {
        // Arrange: svg > g > (rect, text > tspan), with a title on the group
        var picture = Picture("viewBox='0 0 10 10'", "<g><title>T</title><rect width='1' height='1'/><text><tspan>x</tspan></text></g>");

        // Act
        var size = SvgPictureSplicer.Measure(picture);

        // Assert: svg, g, title, rect, text, tspan; the root is depth 1 and tspan depth 4
        Assert.Equal(new SvgPictureSplicer.SpliceSize(6, 4), size);
        Assert.Throws<ArgumentNullException>(() => SvgPictureSplicer.Measure(null!));
    }
}
