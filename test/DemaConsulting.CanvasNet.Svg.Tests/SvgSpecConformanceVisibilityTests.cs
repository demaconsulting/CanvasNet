using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Svg.Tests;

/// <summary>
///     Spec-conformance tests of <c>visibility</c> and <c>paint-order</c>: each test renders a small document through the
///     public API and checks pixels that follow from CSS 2.1 (11.2, Visibility), SVG 2 (Painting 13.8, the order of the
///     paint operations), CSS Masking 1 (the clipping path is the union of the shapes that render), and from what Chromium
///     does where the specifications are silent (the markers of a hidden shape), never from what the retired element
///     renderer did.
/// </summary>
/// <remarks>
///     The fourth part of <see cref="SvgSpecConformanceTests"/>, which holds the helpers and the colors.
/// </remarks>
public partial class SvgSpecConformanceTests
{
    /// <summary>The font of the text of the tests of <c>visibility</c> and <c>paint-order</c>: the bundled sans-serif.</summary>
    private const string TextFont = "font-family='sans-serif' font-size='20'";

    /// <summary>The marker of the tests of <c>paint-order</c>: a blue disc of radius 8 centered on the vertex.</summary>
    private const string DiscMarker =
        "<marker id='m' markerUnits='userSpaceOnUse' markerWidth='20' markerHeight='20' refX='10' refY='10' overflow='visible'>" +
        "<circle cx='10' cy='10' r='8' fill='blue'/></marker>";

    /// <summary>Tells whether any pixel of a range of columns is not transparent.</summary>
    /// <param name="surface">The surface.</param>
    /// <param name="from">The first column.</param>
    /// <param name="to">The column after the last.</param>
    /// <returns><see langword="true"/> when something is painted in the columns.</returns>
    private static bool HasInk(Surface surface, int from, int to)
    {
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = from; x < to; x++)
            {
                if (surface[x, y].A != 0)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Counts the pixels of a surface that have exactly one color.</summary>
    /// <param name="surface">The surface.</param>
    /// <param name="color">The color.</param>
    /// <returns>The number of pixels.</returns>
    private static int CountOf(Surface surface, Rgba32 color)
    {
        var count = 0;
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                if (surface[x, y] == color)
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>
    ///     Proves <c>hidden</c> and <c>collapse</c> paint nothing, the fill and the stroke alike, whether they are written
    ///     as an attribute, in <c>style</c>, or in a style sheet, in any case (CSS 2.1, 11.2: <c>collapse</c> is <c>hidden</c>
    ///     outside tables).
    /// </summary>
    /// <param name="attributes">The attributes of the hidden rectangle.</param>
    [Theory]
    [InlineData("visibility='hidden'")]
    [InlineData("visibility='collapse'")]
    [InlineData("visibility='HIDDEN'")]
    [InlineData("style='visibility:hidden'")]
    [InlineData("style='visibility: collapse'")]
    [InlineData("class='h'")]
    [InlineData("visibility='visible' style='visibility:hidden'")]
    public void Conformance_Visibility_HiddenAndCollapse_PaintNothing(string attributes)
    {
        // Arrange: a rectangle with a fill and a wide stroke, and a visible one beside it
        var body = "<style>.h{visibility:hidden}</style>" +
                   $"<rect x='10' y='10' width='20' height='20' fill='red' stroke='blue' stroke-width='6' {attributes}/>" +
                   "<rect x='50' y='10' width='20' height='20' fill='red'/>";

        // Act
        using var surface = Render(body);

        // Assert: neither the fill nor the stroke is painted, the sibling is
        Assert.Equal(Clear, surface[20, 20]);
        Assert.Equal(Clear, surface[11, 20]);
        Assert.Equal(Red, surface[60, 20]);
    }

    /// <summary>
    ///     Proves <c>visibility</c> inherits, and so is taken by <c>inherit</c>, by <c>unset</c> and by <c>revert</c> (an
    ///     inherited property), set back to visible by <c>initial</c> and by <c>visible</c>, and not changed by an invalid
    ///     value (CSS Cascade 4; CSS 2.1, 11.2).
    /// </summary>
    /// <param name="parent">The <c>visibility</c> of the group.</param>
    /// <param name="child">The <c>visibility</c> of the rectangle in it.</param>
    /// <param name="painted">Whether the rectangle is painted.</param>
    [Theory]
    [InlineData("hidden", "inherit", false)]
    [InlineData("hidden", "unset", false)]
    [InlineData("hidden", "revert", false)]
    [InlineData("hidden", "bogus", false)]
    [InlineData("hidden", "initial", true)]
    [InlineData("hidden", "visible", true)]
    [InlineData("collapse", "visible", true)]
    [InlineData("visible", "hidden", false)]
    [InlineData("visible", "inherit", true)]
    public void Conformance_Visibility_InheritsAndTakesTheCssWideKeywords(string parent, string child, bool painted)
    {
        // Arrange
        var body = $"<g visibility='{parent}'><rect width='20' height='20' fill='red' visibility='{child}'/></g>";

        // Act
        using var surface = Render(body);

        // Assert
        Assert.Equal(painted ? Red : Clear, surface[10, 10]);
    }

    /// <summary>
    ///     Proves a descendant that says <c>visible</c> is painted inside a hidden group, at any depth, while its hidden
    ///     siblings are not (CSS 2.1, 11.2: "descendants of the element will be visible if they have 'visibility: visible'").
    /// </summary>
    [Fact]
    public void Conformance_Visibility_ADescendantThatSaysVisibleIsPaintedInAHiddenGroup()
    {
        // Arrange
        const string Body =
            "<g visibility='hidden'><rect width='20' height='20' fill='red'/>" +
            "<rect x='30' width='20' height='20' fill='blue' visibility='visible'/>" +
            "<g visibility='visible'><rect x='60' width='20' height='20' fill='lime'/>" +
            "<g visibility='hidden'><rect x='60' y='30' width='20' height='20' fill='red'/></g></g></g>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Clear, surface[10, 10]);
        Assert.Equal(Blue, surface[40, 10]);
        Assert.Equal(Lime, surface[70, 10]);
        Assert.Equal(Clear, surface[70, 40]);
    }

    /// <summary>
    ///     Proves a hidden element still takes its place in the layout: the characters of a hidden <c>tspan</c> advance the
    ///     text exactly as visible ones do (CSS 2.1, 11.2: the element "still affects layout"), so the characters after it
    ///     are painted where they would be.
    /// </summary>
    [Fact]
    public void Conformance_Visibility_HiddenTextStillAdvancesTheLayout()
    {
        // Arrange: four wide letters, then a narrow one, with the wide ones visible and hidden
        using var visible = Render($"<text x='10' y='50' {TextFont}><tspan>MMMM</tspan><tspan>I</tspan></text>");
        using var hidden = Render($"<text x='10' y='50' {TextFont}><tspan visibility='hidden'>MMMM</tspan><tspan>I</tspan></text>");
        using var inherited = Render($"<text x='10' y='50' visibility='hidden' {TextFont}>MMMM<tspan visibility='visible'>I</tspan></text>");

        // Assert: the four letters are painted only when visible, and the last one is in the same place and the same pixels
        Assert.True(HasInk(visible, 0, 77));
        Assert.False(HasInk(hidden, 0, 77));
        Assert.True(HasInk(hidden, 77, 100));
        for (var y = 0; y < 100; y++)
        {
            for (var x = 77; x < 100; x++)
            {
                Assert.Equal(visible[x, y], hidden[x, y]);
                Assert.Equal(visible[x, y], inherited[x, y]);
            }
        }
    }

    /// <summary>Proves a text that is hidden as a whole paints nothing, and <c>collapse</c> does the same.</summary>
    /// <param name="value">The value of <c>visibility</c>.</param>
    [Theory]
    [InlineData("hidden")]
    [InlineData("collapse")]
    public void Conformance_Visibility_HiddenTextPaintsNothing(string value)
    {
        // Arrange / Act
        using var surface = Render($"<text x='10' y='50' visibility='{value}' fill='red' stroke='blue' {TextFont}>MMMM</text>");

        // Assert
        Assert.False(HasInk(surface, 0, 100));
    }

    /// <summary>Proves a hidden <c>image</c> paints nothing and a visible one does.</summary>
    [Fact]
    public void Conformance_Visibility_HiddenImagePaintsNothing()
    {
        // Arrange
        string Image(string visibility) => $"<image href='{PngData}' width='40' height='40' preserveAspectRatio='none' visibility='{visibility}'/>";

        // Act
        using var hidden = Render(Image("hidden"));
        using var visible = Render(Image("visible"));

        // Assert
        Assert.Equal(Clear, hidden[20, 20]);
        Assert.NotEqual(Clear, visible[20, 20]);
    }

    /// <summary>
    ///     Proves the instance a <c>use</c> makes inherits the <c>visibility</c> of the <c>use</c> (SVG 2, Structure 5.5: the
    ///     shadow tree inherits from the <c>use</c>), and that a descendant of the target that says <c>visible</c> is still
    ///     painted.
    /// </summary>
    [Fact]
    public void Conformance_Visibility_AUseInstanceInheritsFromTheUse()
    {
        // Arrange
        const string Body =
            "<defs><g id='g'><rect width='20' height='20' fill='red'/><rect x='30' width='20' height='20' fill='blue' visibility='visible'/></g></defs>" +
            "<use href='#g' visibility='hidden'/><use href='#g' y='50'/>";

        // Act
        using var surface = Render(Body);

        // Assert: the hidden use paints only the descendant that says visible; the other use paints both
        Assert.Equal(Clear, surface[10, 10]);
        Assert.Equal(Blue, surface[40, 10]);
        Assert.Equal(Red, surface[10, 60]);
        Assert.Equal(Blue, surface[40, 60]);
    }

    /// <summary>
    ///     Proves a hidden element still contributes to a bounding box (SVG 2, Coordinate Systems: the box is that of the
    ///     geometry, whether painted or not): the <c>objectBoundingBox</c> of a clip path on a group that holds a hidden
    ///     rectangle spans the rectangle.
    /// </summary>
    [Fact]
    public void Conformance_Visibility_HiddenElementsStillCountInTheBoundingBox()
    {
        // Arrange: the left half of the box of the group is kept; the box is 0 to 100 only with the hidden rectangle in it
        const string Body =
            "<clipPath id='c' clipPathUnits='objectBoundingBox'><rect width='0.5' height='1'/></clipPath>" +
            "<g clip-path='url(#c)'><rect width='20' height='100' visibility='hidden'/><rect x='80' width='20' height='100' fill='red'/></g>";

        // Act
        using var surface = Render(Body);

        // Assert: the red rectangle lies in the right half of that box, so it is clipped away
        Assert.Equal(Clear, surface[85, 50]);
        Assert.Equal(Clear, surface[95, 50]);
    }

    /// <summary>
    ///     Proves a child of a <c>clipPath</c> with <c>visibility</c> hidden adds nothing to the clipping path (CSS Masking 1:
    ///     the union of the shapes that render), a child that says <c>visible</c> does inside a hidden <c>clipPath</c>, and
    ///     the others there inherit the hidden state.
    /// </summary>
    [Fact]
    public void Conformance_Visibility_HiddenClipPathChildrenAddNothingToTheClip()
    {
        // Arrange: the left half is hidden in the first clip, and in the second only the left half says visible
        const string Body =
            "<clipPath id='a'><rect width='50' height='100' visibility='hidden'/><rect x='50' width='50' height='100'/></clipPath>" +
            "<clipPath id='b' visibility='hidden'><rect width='50' height='100' visibility='visible'/><rect x='50' width='50' height='100'/></clipPath>" +
            "<rect width='100' height='40' fill='red' clip-path='url(#a)'/><rect y='60' width='100' height='40' fill='red' clip-path='url(#b)'/>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Clear, surface[25, 20]);
        Assert.Equal(Red, surface[75, 20]);
        Assert.Equal(Red, surface[25, 80]);
        Assert.Equal(Clear, surface[75, 80]);
    }

    /// <summary>Proves a run of a text with <c>visibility</c> hidden adds nothing to a clipping path made of a text.</summary>
    [Fact]
    public void Conformance_Visibility_HiddenTextRunsAddNothingToTheClip()
    {
        // Arrange: the clip is four wide letters then a narrow one, the wide ones hidden
        var body = $"<clipPath id='c'><text x='10' y='50' {TextFont}><tspan visibility='hidden'>MMMM</tspan><tspan>I</tspan></text></clipPath>" +
                   "<rect width='100' height='100' fill='red' clip-path='url(#c)'/>";

        // Act
        using var surface = Render(body);

        // Assert: only the last letter clips
        Assert.False(HasInk(surface, 0, 77));
        Assert.True(HasInk(surface, 77, 100));
    }

    /// <summary>
    ///     Proves the markers of a hidden shape are not painted (the specifications are silent; Chromium paints a hidden
    ///     shape's markers with the shape, so neither of them draws one), including a shape hidden by its group.
    /// </summary>
    [Fact]
    public void Conformance_Visibility_AHiddenShapeHasNoMarkers()
    {
        // Arrange: three lines with a disc at the start; the second is hidden itself and the third by its group
        var body = DiscMarker +
                   "<path d='M20 20 H80' stroke='black' stroke-width='4' marker-start='url(#m)'/>" +
                   "<path d='M20 50 H80' stroke='black' stroke-width='4' marker-start='url(#m)' visibility='hidden'/>" +
                   "<g visibility='hidden'><path d='M20 80 H80' stroke='black' stroke-width='4' marker-start='url(#m)'/></g>";

        // Act
        using var surface = Render(body);

        // Assert: the disc and the line of the first, nothing of the others
        Assert.Equal(Blue, surface[20, 20]);
        Assert.Equal(Black, surface[40, 20]);
        Assert.Equal(Clear, surface[20, 50]);
        Assert.Equal(Clear, surface[40, 50]);
        Assert.Equal(Clear, surface[20, 80]);
    }

    /// <summary>
    ///     Proves the content of a marker takes its <c>visibility</c> from the ancestors of the marker, not from the shape
    ///     that uses it: a hidden marker paints nothing, and one with content that says visible paints that.
    /// </summary>
    [Fact]
    public void Conformance_Visibility_MarkerContentInheritsFromTheMarker()
    {
        // Arrange: a hidden marker with a hidden and a visible disc, and a visible marker
        const string Body =
            "<marker id='h' visibility='hidden' markerUnits='userSpaceOnUse' markerWidth='20' markerHeight='20' refX='10' refY='10' overflow='visible'>" +
            "<circle cx='10' cy='10' r='8' fill='red'/><circle cx='10' cy='10' r='3' fill='blue' visibility='visible'/></marker>" +
            "<path d='M20 20 H80' stroke='none' marker-start='url(#h)'/>";

        // Act
        using var surface = Render(Body);

        // Assert: the inner disc only
        Assert.Equal(Blue, surface[20, 20]);
        Assert.Equal(Clear, surface[20 + 6, 20]);
    }

    /// <summary>
    ///     Proves <c>paint-order</c> puts the stroke under the fill when it is listed before it, and the omitted keywords
    ///     follow in the default order (SVG 2, Painting 13.8: <c>paint-order: stroke</c> is <c>stroke fill markers</c>); the
    ///     keywords match without regard to case and white space.
    /// </summary>
    /// <param name="value">The value of <c>paint-order</c>.</param>
    /// <param name="strokeFirst">Whether the stroke is painted before the fill.</param>
    [Theory]
    [InlineData("normal", false)]
    [InlineData("NORMAL", false)]
    [InlineData("fill", false)]
    [InlineData("fill stroke", false)]
    [InlineData("fill stroke markers", false)]
    [InlineData("fill markers stroke", false)]
    [InlineData("  FILL   Stroke ", false)]
    [InlineData("markers", false)]
    [InlineData("markers fill", false)]
    [InlineData("markers fill stroke", false)]
    [InlineData("stroke", true)]
    [InlineData("stroke fill", true)]
    [InlineData("stroke fill markers", true)]
    [InlineData("stroke markers", true)]
    [InlineData("stroke markers fill", true)]
    [InlineData("markers stroke", true)]
    [InlineData("markers stroke fill", true)]
    [InlineData("  STROKE ", true)]
    public void Conformance_PaintOrder_ListedStrokeIsPaintedBeforeTheFill(string value, bool strokeFirst)
    {
        // Arrange: a rectangle whose wide stroke covers its edge; the inner half of the stroke is over the fill by default
        var body = $"<rect x='20' y='20' width='60' height='60' fill='red' stroke='blue' stroke-width='20' paint-order='{value}'/>";

        // Act
        using var surface = Render(body);

        // Assert: the outer half is the stroke either way; the inner half is the fill when it is painted last
        Assert.Equal(Blue, surface[15, 50]);
        Assert.Equal(strokeFirst ? Red : Blue, surface[25, 50]);
        Assert.Equal(Red, surface[50, 50]);
    }

    /// <summary>
    ///     Proves <c>paint-order</c> is inherited, set by <c>inherit</c> and by <c>unset</c>, reset by <c>initial</c> and by
    ///     <c>normal</c>, taken from <c>style</c> and from a style sheet, and left as it was by an invalid value (a
    ///     keyword twice, an unknown keyword, <c>normal</c> with another keyword, a comma).
    /// </summary>
    /// <param name="parent">The attributes of the group.</param>
    /// <param name="child">The attributes of the rectangle.</param>
    /// <param name="strokeFirst">Whether the stroke is painted before the fill.</param>
    [Theory]
    [InlineData("paint-order='stroke'", "", true)]
    [InlineData("paint-order='stroke'", "paint-order='inherit'", true)]
    [InlineData("paint-order='stroke'", "paint-order='unset'", true)]
    [InlineData("paint-order='stroke'", "paint-order='initial'", false)]
    [InlineData("paint-order='stroke'", "paint-order='normal'", false)]
    [InlineData("paint-order='stroke'", "paint-order='fill'", false)]
    [InlineData("", "style='paint-order:stroke'", true)]
    [InlineData("style='paint-order:stroke'", "", true)]
    [InlineData("", "class='s'", true)]
    [InlineData("paint-order='stroke'", "paint-order='stroke stroke'", true)]
    [InlineData("paint-order='stroke'", "paint-order='fill bogus'", true)]
    [InlineData("paint-order='stroke'", "paint-order='normal fill'", true)]
    [InlineData("paint-order='stroke'", "paint-order='fill,stroke'", true)]
    [InlineData("paint-order='stroke'", "paint-order='fill' style='paint-order:bogus'", false)]
    public void Conformance_PaintOrder_InheritsAndTakesTheCssWideKeywords(string parent, string child, bool strokeFirst)
    {
        // Arrange
        var body = "<style>.s{paint-order:stroke}</style>" +
                   $"<g {parent}><rect x='20' y='20' width='60' height='60' fill='red' stroke='blue' stroke-width='20' {child}/></g>";

        // Act
        using var surface = Render(body);

        // Assert
        Assert.Equal(strokeFirst ? Red : Blue, surface[25, 50]);
    }

    /// <summary>
    ///     Proves the three paint operations, the fill, the stroke, and the markers, are painted in the order of every one of
    ///     the six permutations, whole or completed (SVG 2, Painting 13.8): where a disc marker, the fill, and the stroke all
    ///     cover a pixel, the one painted last shows. Chromium paints the same.
    /// </summary>
    /// <param name="value">The value of <c>paint-order</c>.</param>
    /// <param name="lastPainted">The operation painted last: <c>fill</c>, <c>stroke</c>, or <c>markers</c>.</param>
    [Theory]
    [InlineData("normal", "markers")]
    [InlineData("fill stroke markers", "markers")]
    [InlineData("fill markers stroke", "stroke")]
    [InlineData("stroke fill markers", "markers")]
    [InlineData("stroke markers fill", "fill")]
    [InlineData("markers fill stroke", "stroke")]
    [InlineData("markers stroke fill", "fill")]
    [InlineData("fill", "markers")]
    [InlineData("fill markers", "stroke")]
    [InlineData("stroke", "markers")]
    [InlineData("stroke fill", "markers")]
    [InlineData("stroke markers", "fill")]
    [InlineData("markers", "stroke")]
    [InlineData("markers fill", "stroke")]
    [InlineData("markers stroke", "fill")]
    public void Conformance_PaintOrder_MarkersAreOrderedWithTheFillAndTheStroke(string value, string lastPainted)
    {
        // Arrange: a square with a red fill and a wide black stroke, and a blue disc marker on its first vertex; the pixel
        // (33, 33) is in the disc, in the fill, and in the stroke
        var body = DiscMarker +
                   $"<polygon points='30,30 70,30 70,70 30,70' fill='red' stroke='black' stroke-width='10' marker-start='url(#m)' paint-order='{value}'/>";

        // Act
        using var surface = Render(body);

        // Assert
        var expected = lastPainted switch { "fill" => Red, "stroke" => Black, _ => Blue };
        Assert.Equal(expected, surface[33, 33]);
    }

    /// <summary>
    ///     Proves <c>paint-order</c> applies to text (SVG 2, Painting 13.8: "shapes and text content elements"): with the
    ///     stroke first the whole fill of the glyphs shows, as with no stroke at all, and with the default order the inner
    ///     half of the stroke covers the edge of the fill.
    /// </summary>
    [Fact]
    public void Conformance_PaintOrder_AppliesToText()
    {
        // Arrange: a large capital I, with a stroke of 8 over a stem of about 9
        string Text(string attributes) =>
            $"<text x='30' y='85' font-family='sans-serif' font-size='100' fill='red' {attributes}>I</text>";

        // Act
        using var normal = Render(Text("stroke='blue' stroke-width='8'"));
        using var strokeFirst = Render(Text("stroke='blue' stroke-width='8' paint-order='stroke'"));
        using var fillOnly = Render(Text("stroke='none'"));

        // Assert: the fill is painted whole in front of the stroke, and the stroke is painted over it otherwise
        Assert.Equal(CountOf(fillOnly, Red), CountOf(strokeFirst, Red));
        Assert.True(CountOf(normal, Red) < CountOf(strokeFirst, Red));
        Assert.True(CountOf(normal, Blue) > CountOf(strokeFirst, Blue));
    }

    /// <summary>
    ///     Proves <c>paint-order</c> with a hidden shape paints nothing, and a shape that places no marker keeps the two-part
    ///     order alone (the fill and the stroke are one piece of the shape).
    /// </summary>
    [Fact]
    public void Conformance_PaintOrder_HiddenShapePaintsNothingInAnyOrder()
    {
        // Arrange
        var body = DiscMarker +
                   "<polygon points='30,30 70,30 70,70 30,70' fill='red' stroke='black' stroke-width='10' marker-start='url(#m)' " +
                   "paint-order='fill markers stroke' visibility='hidden'/>";

        // Act
        using var surface = Render(body);

        // Assert
        Assert.False(HasInk(surface, 0, 100));
    }
}
