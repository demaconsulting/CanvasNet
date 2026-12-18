using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.Tests.ModelRenderer;

namespace DemaConsulting.CanvasNet.Svg.Tests;

/// <summary>
///     Spec-conformance tests of group opacity, of the markers as part of the painting of an element, and of the percentages
///     inside a symbol: each test renders a small document through the public API and checks pixels that follow from CSS
///     Color 4 and SVG 2 (Rendering Model: a container, and an element that paints more than once, is composited as one group
///     with its opacity; Painting 11.6: markers are painted with the element, before its effects; Coordinate Systems 8.3:
///     percentages resolve against the viewBox), and from what Chromium does, never from what the retired element renderer
///     did. Each color was also checked against headless Chromium.
/// </summary>
/// <remarks>
///     The sixth part of <see cref="SvgSpecConformanceTests"/>, which holds the helpers and the colors.
/// </remarks>
public partial class SvgSpecConformanceTests
{
    /// <summary>Two squares of different colors whose overlap shows which of them is in front.</summary>
    private const string OverlappingRects = "<rect width='60' height='40' fill='red'/><rect x='40' width='60' height='40' fill='blue'/>";

    /// <summary>Proves a pixel is a color at an alpha, within the rounding of the composite.</summary>
    /// <param name="pixel">The pixel.</param>
    /// <param name="red">The red channel.</param>
    /// <param name="green">The green channel.</param>
    /// <param name="blue">The blue channel.</param>
    /// <param name="alpha">The expected alpha.</param>
    private static void AssertColorAt(Rgba32 pixel, int red, int green, int blue, int alpha)
    {
        Assert.InRange(pixel.R, red - 2, red + 2);
        Assert.InRange(pixel.G, green - 2, green + 2);
        Assert.InRange(pixel.B, blue - 2, blue + 2);
        Assert.InRange(pixel.A, alpha - 2, alpha + 2);
    }

    /// <summary>
    ///     Proves one surface is the other at half the alpha: the group of an element with an opacity of one half is the
    ///     opaque group, composited once, so every pixel has half its alpha and, where it was opaque, its color.
    /// </summary>
    /// <param name="half">The surface of the element with an opacity of 0.5.</param>
    /// <param name="opaque">The surface of the same element without opacity.</param>
    private static void AssertIsHalfOfTheOpaqueGroup(Surface half, Surface opaque)
    {
        var painted = 0;
        for (var y = 0; y < opaque.Height; y++)
        {
            for (var x = 0; x < opaque.Width; x++)
            {
                var full = opaque[x, y];
                var halved = half[x, y];
                Assert.InRange(halved.A, (full.A / 2) - 2, (full.A / 2) + 2);
                if (full.A == 255)
                {
                    painted++;
                    Assert.InRange(halved.R, full.R - 3, full.R + 3);
                    Assert.InRange(halved.G, full.G - 3, full.G + 3);
                    Assert.InRange(halved.B, full.B - 3, full.B + 3);
                }
            }
        }

        Assert.True(painted > 0, "The element paints nothing.");
    }

    /// <summary>
    ///     Proves the children of a container with an opacity are composited as one group: the front child is not seen
    ///     through, and the red behind it does not show in the overlap (CSS Color 4; SVG 2, Rendering Model), for each
    ///     kind of container.
    /// </summary>
    /// <param name="body">The markup inside the root, with the container at half opacity.</param>
    [Theory]
    [InlineData("<g opacity='0.5'>" + OverlappingRects + "</g>")]
    [InlineData("<a opacity='0.5'>" + OverlappingRects + "</a>")]
    [InlineData("<switch opacity='0.5'><g>" + OverlappingRects + "</g></switch>")]
    [InlineData("<defs><g id='g'>" + OverlappingRects + "</g></defs><use href='#g' opacity='0.5'/>")]
    [InlineData("<defs><g id='g' opacity='0.5'>" + OverlappingRects + "</g></defs><use href='#g'/>")]
    [InlineData("<svg width='100' height='40' opacity='0.5'>" + OverlappingRects + "</svg>")]
    [InlineData("<defs><symbol id='s' viewBox='0 0 100 40'>" + OverlappingRects + "</symbol></defs><use href='#s' width='100' height='40' opacity='0.5'/>")]
    [InlineData("<g opacity='0.5'><g>" + OverlappingRects + "</g></g>")]
    [InlineData("<g opacity='0.5' style='display:block'><g style='display:contents'>" + OverlappingRects + "</g></g>")]
    public void Conformance_GroupOpacity_CompositesTheChildrenAsOneGroup(string body)
    {
        // Arrange / Act
        using var surface = Render(body);

        // Assert: red alone, then the blue in front of it where they overlap, each at half alpha
        AssertColorAt(surface[20, 20], 255, 0, 0, 128);
        AssertColorAt(surface[50, 20], 0, 0, 255, 128);
        AssertColorAt(surface[80, 20], 0, 0, 255, 128);
        Assert.Equal(Clear, surface[50, 60]);
    }

    /// <summary>Proves the opacities of nested groups multiply, each group composited on its own.</summary>
    [Fact]
    public void Conformance_GroupOpacity_NestedGroupsMultiplyAndStillHideWhatIsBehind()
    {
        // Arrange / Act
        using var surface = Render("<g opacity='0.5'><g opacity='0.5'>" + OverlappingRects + "</g></g>");

        // Assert: a quarter of the alpha
        AssertColorAt(surface[20, 20], 255, 0, 0, 64);
        AssertColorAt(surface[50, 20], 0, 0, 255, 64);
    }

    /// <summary>
    ///     Proves a child that has an opacity of its own is a group of its own inside the group: the inner group is
    ///     composited at its opacity and then with the others at the opacity of the outer one.
    /// </summary>
    [Fact]
    public void Conformance_GroupOpacity_AChildGroupIsCompositedBeforeItsParent()
    {
        // Arrange: the blue square is half transparent over the red one, in a group that is half transparent
        const string Body =
            "<g opacity='0.5'><rect width='60' height='40' fill='red'/><g opacity='0.5'><rect x='40' width='60' height='40' fill='blue'/></g></g>";

        // Act
        using var surface = Render(Body);

        // Assert: blue at half over the opaque red is (127, 0, 127) in the group, and the group halves its alpha
        AssertColorAt(surface[20, 20], 255, 0, 0, 128);
        AssertColorAt(surface[50, 20], 127, 0, 127, 128);
        AssertColorAt(surface[80, 20], 0, 0, 255, 64);
    }

    /// <summary>
    ///     Proves a container with a single child that renders is identical to the child with the opacity: the opacity
    ///     goes to the child, which makes a layer only when it needs one.
    /// </summary>
    [Fact]
    public void Conformance_GroupOpacity_ASingleChildIsTheChildWithTheOpacity()
    {
        // Arrange / Act
        using var group = Render("<defs><rect id='d' width='5' height='5'/></defs><g opacity='0.5'><rect width='60' height='40' fill='red'/></g>");
        using var shape = Render("<rect width='60' height='40' fill='red' opacity='0.5'/>");
        using var nested = Render("<g opacity='0.5'><g><rect width='60' height='40' fill='red'/></g></g>");

        // Assert
        Assert.True(ModelRendererTestSupport.SamePixels(group, shape));
        Assert.True(ModelRendererTestSupport.SamePixels(nested, shape));
        AssertColorAt(shape[20, 20], 255, 0, 0, 128);
    }

    /// <summary>Proves an opacity of 1 and of 0 are exact: the first changes nothing, the second paints nothing.</summary>
    [Fact]
    public void Conformance_GroupOpacity_OneAndZeroAreExact()
    {
        // Arrange / Act
        using var one = Render("<g opacity='1'>" + OverlappingRects + "</g>");
        using var plain = Render("<g>" + OverlappingRects + "</g>");
        using var zero = Render("<g opacity='0'>" + OverlappingRects + "</g>");

        // Assert
        Assert.True(ModelRendererTestSupport.SamePixels(one, plain));
        Assert.Equal(Blue, one[50, 20]);
        Assert.False(HasInk(zero, 0, 100));
    }

    /// <summary>
    ///     Proves a shape with a fill and a stroke is one group (SVG 2, Rendering Model): its opacity applies to the two
    ///     together, so the inner half of the stroke hides the fill instead of letting it show through.
    /// </summary>
    [Fact]
    public void Conformance_ShapeOpacity_FillAndStrokeAreCompositedAsOneGroup()
    {
        // Arrange: a stroke of 20 over the edge of the square, so the inner 10 of it lie over the fill
        const string Shape = "<rect x='30' y='30' width='40' height='40' fill='red' stroke='blue' stroke-width='20'";

        // Act
        using var half = Render(Shape + " opacity='0.5'/>");
        using var opaque = Render(Shape + "/>");

        // Assert: the overlap is the blue alone, at half alpha, and the whole is the opaque shape at half alpha
        AssertColorAt(half[35, 50], 0, 0, 255, 128);
        AssertColorAt(half[25, 50], 0, 0, 255, 128);
        AssertColorAt(half[50, 50], 255, 0, 0, 128);
        AssertIsHalfOfTheOpaqueGroup(half, opaque);
    }

    /// <summary>Proves the same for the fill and the stroke of text, and for the runs of a text.</summary>
    [Fact]
    public void Conformance_ShapeOpacity_TextFillAndStrokeAreCompositedAsOneGroup()
    {
        // Arrange
        string Text(string attributes) =>
            $"<text x='30' y='85' font-family='sans-serif' font-size='100' fill='red' stroke='blue' stroke-width='8' {attributes}>I</text>";

        // Act
        using var half = Render(Text("opacity='0.5'"));
        using var opaque = Render(Text(string.Empty));

        // Assert
        AssertIsHalfOfTheOpaqueGroup(half, opaque);
    }

    /// <summary>Proves a shape that paints once is the paint at the opacity, with the stroke or the fill alone.</summary>
    [Fact]
    public void Conformance_ShapeOpacity_APaintAloneIsTheSameAtTheOpacity()
    {
        // Arrange / Act
        using var fillOnly = Render("<rect x='30' y='30' width='40' height='40' fill='red' opacity='0.5'/>");
        using var strokeOnly = Render("<rect x='30' y='30' width='40' height='40' fill='none' stroke='blue' stroke-width='10' opacity='0.5'/>");
        using var line = Render("<line x1='10' y1='50' x2='90' y2='50' stroke='blue' stroke-width='10' opacity='0.5'/>");

        // Assert
        AssertColorAt(fillOnly[50, 50], 255, 0, 0, 128);
        AssertColorAt(strokeOnly[30, 50], 0, 0, 255, 128);
        AssertColorAt(line[50, 50], 0, 0, 255, 128);
    }

    /// <summary>
    ///     Proves the markers of a shape are part of its painting (SVG 2, Painting 11.6): its opacity applies to the stroke and
    ///     the markers as one group, so a marker over the stroke hides it instead of blending with it.
    /// </summary>
    [Fact]
    public void Conformance_Markers_AreInsideTheOpacityOfTheShape()
    {
        // Arrange: a disc marker on the start of a wide stroke
        var path = DiscMarker + "<path d='M20 50 H80' stroke='black' stroke-width='10' marker-start='url(#m)'";

        // Act
        using var half = Render(path + " opacity='0.5'/>");
        using var opaque = Render(path + "/>");

        // Assert: where the disc covers the stroke only the disc shows, at half alpha, and the whole is the opaque group halved
        AssertColorAt(half[24, 50], 0, 0, 255, 128);
        AssertColorAt(half[40, 50], 0, 0, 0, 128);
        AssertColorAt(half[14, 50], 0, 0, 255, 128);
        AssertIsHalfOfTheOpaqueGroup(half, opaque);
    }

    /// <summary>Proves a <c>clip-path</c> and a <c>mask</c> on a shape clip its markers too.</summary>
    /// <param name="effect">The element that defines the effect (a clip path or a mask).</param>
    /// <param name="attribute">The attribute of the shape that names it.</param>
    [Theory]
    [InlineData("<clipPath id='e'><rect x='30' width='70' height='100'/></clipPath>", "clip-path='url(#e)'")]
    [InlineData("<mask id='e' maskUnits='userSpaceOnUse' x='0' y='0' width='100' height='100'><rect x='30' width='70' height='100' fill='white'/></mask>", "mask='url(#e)'")]
    public void Conformance_Markers_AreClippedAndMaskedWithTheShape(string effect, string attribute)
    {
        // Arrange: the disc of the marker reaches from 12 to 28, left of the clip, and a copy of the path without the effect
        var body = effect + DiscMarker +
                   $"<path d='M20 50 H80' stroke='black' stroke-width='4' marker-start='url(#m)' {attribute}/>" +
                   "<path d='M20 50 H80' stroke='black' stroke-width='4' marker-start='url(#m)' transform='translate(0 30)'/>";

        // Act
        using var surface = Render(body);

        // Assert: the disc and the stroke left of the effect are gone with it, the stroke inside stays, the copy is whole
        Assert.Equal(Clear, surface[20, 50]);
        Assert.Equal(Black, surface[40, 50]);
        Assert.Equal(Blue, surface[20, 80]);
        Assert.Equal(Black, surface[40, 80]);
    }

    /// <summary>Proves a <c>filter</c> on a shape filters its markers too: an offset moves the disc with the line.</summary>
    [Fact]
    public void Conformance_Markers_AreFilteredWithTheShape()
    {
        // Arrange: a filter that moves everything 30 to the right
        var body = "<filter id='f' filterUnits='userSpaceOnUse' x='0' y='0' width='100' height='100'><feOffset dx='30'/></filter>" +
                   DiscMarker +
                   "<path d='M20 50 H50' stroke='black' stroke-width='4' marker-start='url(#m)' filter='url(#f)'/>";

        // Act
        using var surface = Render(body);

        // Assert: the disc is centered on 50 now, and the line ends at 80
        Assert.Equal(Clear, surface[20, 50]);
        Assert.Equal(Blue, surface[50, 50]);
        Assert.Equal(Black, surface[65, 50]);
        Assert.Equal(Clear, surface[85, 50]);
    }

    /// <summary>
    ///     Proves <c>paint-order</c> still orders the markers inside the one group of an element that has an opacity or a clip,
    ///     in each of the three places they can take.
    /// </summary>
    /// <param name="value">The value of <c>paint-order</c>.</param>
    /// <param name="lastPainted">The operation painted last.</param>
    [Theory]
    [InlineData("normal", "markers")]
    [InlineData("fill markers stroke", "stroke")]
    [InlineData("stroke markers fill", "fill")]
    [InlineData("markers", "stroke")]
    public void Conformance_Markers_KeepTheirPaintOrderInsideTheEffects(string value, string lastPainted)
    {
        // Arrange: the square of the test of paint-order, with a clip that keeps all of it
        var body = DiscMarker + "<clipPath id='c'><rect width='100' height='100'/></clipPath>" +
                   $"<polygon points='30,30 70,30 70,70 30,70' fill='red' stroke='black' stroke-width='10' marker-start='url(#m)' paint-order='{value}' clip-path='url(#c)'/>";

        // Act
        using var surface = Render(body);

        // Assert
        var expected = lastPainted switch { "fill" => Red, "stroke" => Black, _ => Blue };
        Assert.Equal(expected, surface[33, 33]);
    }

    /// <summary>
    ///     Proves percentages inside the content of a symbol resolve against the size of its <c>viewBox</c> (SVG 2,
    ///     Coordinate Systems 8.3), not against the size of the viewport the <c>use</c> gives it: the viewport is 100, the
    ///     <c>viewBox</c> 200, so 50% is 100 units, and 50 pixels.
    /// </summary>
    [Fact]
    public void Conformance_Symbol_PercentagesResolveAgainstTheViewBox()
    {
        // Arrange: a 50% square, and a circle whose radius is 10% of the diagonal of the viewBox (20 units, 10 pixels)
        const string Body =
            "<defs><symbol id='s' viewBox='0 0 200 200'><rect width='50%' height='50%' fill='red'/>" +
            "<circle cx='100' cy='150' r='10%' fill='blue'/></symbol></defs><use href='#s' width='100' height='100'/>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Red, surface[40, 40]);
        Assert.Equal(Clear, surface[60, 40]);
        Assert.Equal(Clear, surface[40, 60]);
        Assert.Equal(Blue, surface[50, 75]);
        Assert.Equal(Clear, surface[50, 90]);
        Assert.Equal(Clear, surface[50, 60]);
    }

    /// <summary>Proves a symbol without a <c>viewBox</c> resolves percentages against the viewport it is given.</summary>
    [Fact]
    public void Conformance_Symbol_PercentagesWithoutAViewBoxResolveAgainstTheViewport()
    {
        // Arrange: a viewport of 50 by 50, so 50% is 25
        const string Body = "<defs><symbol id='s'><rect width='50%' height='50%' fill='red'/></symbol></defs><use href='#s' width='50' height='50'/>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Red, surface[20, 20]);
        Assert.Equal(Clear, surface[30, 30]);
    }
}
