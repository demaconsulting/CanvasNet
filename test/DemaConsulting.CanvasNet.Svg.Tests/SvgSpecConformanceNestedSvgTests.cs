using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Svg.Tests;

/// <summary>
///     Spec-conformance tests of the nested <c>svg</c> element: each test renders a small document through the public API
///     and checks pixels that follow from SVG 2 (Structure 5.1, Coordinate Systems 8, Geometry 7) and CSS Overflow, and from
///     what Chromium does where the specifications are silent (the user space of the effects of the element), never from
///     what the retired element renderer did (it skipped the element).
/// </summary>
/// <remarks>
///     The fifth part of <see cref="SvgSpecConformanceTests"/>, which holds the helpers and the colors.
/// </remarks>
public partial class SvgSpecConformanceTests
{
    /// <summary>A rectangle larger than any viewport of these tests, so that only the clip limits it.</summary>
    private const string BigRed = "<rect width='200' height='200' fill='red'/>";

    /// <summary>
    ///     Proves a nested <c>svg</c> places its content at its <c>x</c> and <c>y</c> and clips it to its <c>width</c> and
    ///     <c>height</c>, as its <c>overflow</c> is <c>hidden</c> in the user-agent style sheet (SVG 2, Structure 5.1.4).
    /// </summary>
    [Fact]
    public void Conformance_NestedSvg_EstablishesAViewportAtItsPositionAndSize()
    {
        // Arrange
        var body = $"<svg x='20' y='30' width='40' height='30'>{BigRed}</svg>";

        // Act
        using var surface = Render(body);

        // Assert: painted inside the viewport (20 to 60 by 30 to 60), nothing outside it
        Assert.Equal(Red, surface[21, 31]);
        Assert.Equal(Red, surface[58, 58]);
        Assert.Equal(Clear, surface[19, 40]);
        Assert.Equal(Clear, surface[40, 29]);
        Assert.Equal(Clear, surface[61, 40]);
        Assert.Equal(Clear, surface[40, 61]);
        Assert.Equal(Clear, surface[80, 80]);
    }

    /// <summary>
    ///     Proves a <c>width</c> or <c>height</c> that is absent or <c>auto</c> is 100% of the viewport of the parent, a
    ///     percentage is that of the parent as well, and a negative size is invalid and so <c>auto</c> (SVG 2, Structure
    ///     5.1.4 and Geometry 7.8).
    /// </summary>
    /// <param name="size">The size attributes of the nested <c>svg</c>.</param>
    /// <param name="width">The expected width of the viewport, in pixels.</param>
    /// <param name="height">The expected height of the viewport, in pixels.</param>
    [Theory]
    [InlineData("", 90, 90)]
    [InlineData("width='auto' height='auto'", 90, 90)]
    [InlineData("width='50%'", 50, 90)]
    [InlineData("width='50%' height='20%'", 50, 20)]
    [InlineData("width='-5' height='-1'", 90, 90)]
    [InlineData("width='30' height='bogus'", 30, 90)]
    public void Conformance_NestedSvg_SizeIsAutoOrAPercentageOfTheParentViewport(string size, int width, int height)
    {
        // Arrange: the viewport starts at (10, 10); the root is 100 by 100 so the viewport reaches the edge of the canvas
        var body = $"<svg x='10' y='10' {size}>{BigRed}</svg>";

        // Act
        using var surface = Render(body);

        // Assert: the last painted pixel is the last of the viewport, the next one is clipped (or off the canvas)
        Assert.Equal(Red, surface[10 + width - 1, 10]);
        Assert.Equal(Red, surface[10, 10 + height - 1]);
        Assert.Equal(Clear, surface[9, 10]);
        if (width < 90)
        {
            Assert.Equal(Clear, surface[10 + width, 10]);
        }

        if (height < 90)
        {
            Assert.Equal(Clear, surface[10, 10 + height]);
        }
    }

    /// <summary>
    ///     Proves a zero <c>width</c> or <c>height</c> disables the rendering of the element (SVG 2, Structure 5.5, and the
    ///     same for the element itself), and so does a <c>width</c> of zero on the <c>use</c> that instantiates it.
    /// </summary>
    /// <param name="body">The markup inside the root.</param>
    [Theory]
    [InlineData("<svg width='0' height='50'><rect width='200' height='200' fill='red'/></svg>")]
    [InlineData("<svg width='50' height='0'><rect width='200' height='200' fill='red'/></svg>")]
    [InlineData("<defs><svg id='s' width='40' height='40'><rect width='200' height='200' fill='red'/></svg></defs><use href='#s' width='0'/>")]
    public void Conformance_NestedSvg_AZeroSizeDisablesTheRendering(string body)
    {
        // Arrange / Act
        using var surface = Render(body);

        // Assert
        Assert.False(HasInk(surface, 0, 100));
    }

    /// <summary>
    ///     Proves the <c>overflow</c> of the element decides the clip: <c>hidden</c> and <c>scroll</c> clip, <c>visible</c>
    ///     and <c>auto</c> do not, <c>inherit</c> takes the computed value of the parent, <c>initial</c> is <c>visible</c>,
    ///     and an invalid value leaves the user-agent <c>hidden</c> (CSS Overflow 3; SVG 2, the user-agent style sheet).
    /// </summary>
    /// <param name="value">The <c>overflow</c> declaration, in <c>style</c>, with the group it sits in.</param>
    /// <param name="clipped">Whether the content is clipped to the viewport.</param>
    [Theory]
    [InlineData("overflow='hidden'", true)]
    [InlineData("overflow='scroll'", true)]
    [InlineData("overflow='bogus'", true)]
    [InlineData("overflow='visible'", false)]
    [InlineData("overflow='auto'", false)]
    [InlineData("style='overflow:visible'", false)]
    [InlineData("overflow='initial'", false)]
    [InlineData("overflow='inherit'", false)]
    public void Conformance_NestedSvg_OverflowDecidesTheClip(string value, bool clipped)
    {
        // Arrange: a viewport of 20 to 50 whose content reaches beyond it; the parent of the element is the root, which
        // sets no overflow and so computes to visible (the user-agent style sheet hides the overflow of an inner svg only)
        var body = $"<svg x='20' y='20' width='30' height='30' {value}><rect width='100' height='100' fill='red'/></svg>";

        // Act
        using var surface = Render(body);

        // Assert
        Assert.Equal(Red, surface[30, 30]);
        Assert.Equal(clipped ? Clear : Red, surface[70, 70]);
    }

    /// <summary>Proves <c>overflow: inherit</c> takes the value of the parent, here a group that says <c>visible</c>.</summary>
    [Fact]
    public void Conformance_NestedSvg_OverflowInheritTakesTheParentsValue()
    {
        // Arrange
        var body = $"<g overflow='visible'><svg x='20' y='20' width='30' height='30' overflow='inherit'>{BigRed}</svg></g>";

        // Act
        using var surface = Render(body);

        // Assert
        Assert.Equal(Red, surface[70, 70]);
    }

    /// <summary>
    ///     Proves the <c>viewBox</c> is mapped onto the viewport by <c>preserveAspectRatio</c> (SVG 2, Coordinate Systems 8.2):
    ///     <c>meet</c> fits and centers it, <c>slice</c> covers the viewport and the overflow is clipped, <c>none</c> stretches
    ///     it, and an alignment moves it to the edge.
    /// </summary>
    /// <param name="aspect">The <c>preserveAspectRatio</c>.</param>
    /// <param name="left">The expected left edge of the painted square, in pixels.</param>
    /// <param name="right">The expected right edge of the painted square (exclusive).</param>
    /// <param name="top">The expected top edge of the painted square.</param>
    /// <param name="bottom">The expected bottom edge of the painted square (exclusive).</param>
    [Theory]
    [InlineData("", 30, 70, 10, 50)]
    [InlineData("xMidYMid meet", 30, 70, 10, 50)]
    [InlineData("xMinYMid meet", 10, 50, 10, 50)]
    [InlineData("xMaxYMax meet", 50, 90, 10, 50)]
    [InlineData("none", 10, 90, 10, 50)]
    [InlineData("xMidYMid slice", 10, 90, 10, 50)]
    public void Conformance_NestedSvg_ViewBoxIsMappedByPreserveAspectRatio(string aspect, int left, int right, int top, int bottom)
    {
        // Arrange: a viewport of 80 by 40 at (10, 10) over a viewBox of 10 by 10, so meet scales by 4 and slice by 8
        var body = $"<svg x='10' y='10' width='80' height='40' viewBox='0 0 10 10' preserveAspectRatio='{aspect}'>" +
                   "<rect width='10' height='10' fill='red'/></svg>";

        // Act
        using var surface = Render(body);

        // Assert: the painted square and the empty letterbox (the slice is clipped to the viewport on both sides)
        Assert.Equal(Red, surface[left, top]);
        Assert.Equal(Red, surface[right - 1, bottom - 1]);
        Assert.Equal(Clear, surface[left - 1, top + 1]);
        Assert.Equal(Clear, surface[right, bottom - 2]);
        Assert.Equal(Clear, surface[50, 51]);
    }

    /// <summary>Proves the origin of the <c>viewBox</c> moves the content, so that the part it frames fills the viewport.</summary>
    [Fact]
    public void Conformance_NestedSvg_ViewBoxOriginShiftsTheContent()
    {
        // Arrange: a viewBox of 20 by 20 at (10, 10) in a 40 by 40 viewport at (50, 50): scale 2, the square at user
        // (10, 10) to (20, 20) fills the top left quarter of the viewport
        const string Body =
            "<svg x='50' y='50' width='40' height='40' viewBox='10 10 20 20'><rect x='10' y='10' width='10' height='10' fill='red'/></svg>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Red, surface[51, 51]);
        Assert.Equal(Red, surface[69, 69]);
        Assert.Equal(Clear, surface[71, 71]);
        Assert.Equal(Clear, surface[49, 49]);
    }

    /// <summary>
    ///     Proves percentages inside the element resolve against the viewport it establishes (SVG 2, Coordinate Systems 8.3):
    ///     the size of the <c>viewBox</c> when there is one, otherwise the <c>width</c> and <c>height</c>.
    /// </summary>
    [Fact]
    public void Conformance_NestedSvg_PercentagesResolveAgainstTheNewViewport()
    {
        // Arrange: 50% of a viewBox of 100 is 50 user units, 25 pixels in a viewport of 50; 50% of a viewport of 50 is 25
        const string Body =
            "<svg width='50' height='50' viewBox='0 0 100 100'><rect width='50%' height='50%' fill='red'/></svg>" +
            "<svg x='50' y='50' width='50' height='50'><rect width='50%' height='50%' fill='blue'/></svg>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Red, surface[20, 20]);
        Assert.Equal(Clear, surface[30, 30]);
        Assert.Equal(Blue, surface[60, 60]);
        Assert.Equal(Clear, surface[80, 80]);
    }

    /// <summary>Proves the properties of the element are inherited by its content, and a nested <c>svg</c> inside a hidden group is hidden.</summary>
    [Fact]
    public void Conformance_NestedSvg_ContentInheritsTheProperties()
    {
        // Arrange: a fill and a visibility set on the element, and a fill on the group that contains the other
        const string Body =
            "<svg width='30' height='30' fill='red'><rect width='20' height='20'/></svg>" +
            "<g visibility='hidden'><svg x='50' width='30' height='30'><rect width='20' height='20' fill='blue'/>" +
            "<rect x='20' width='10' height='10' fill='lime' visibility='visible'/></svg></g>";

        // Act
        using var surface = Render(Body);

        // Assert: the red from the element, a hidden rectangle, and the one that says visible
        Assert.Equal(Red, surface[10, 10]);
        Assert.Equal(Clear, surface[60, 10]);
        Assert.Equal(Lime, surface[75, 5]);
    }

    /// <summary>
    ///     Proves the <c>transform</c> of a nested <c>svg</c> applies (SVG 2, Structure 5.1.4: "we will allow transform on
    ///     svg in SVG 2"), before its position: a translation moves the viewport, and a scale scales its position and size.
    /// </summary>
    [Fact]
    public void Conformance_NestedSvg_TransformAppliesBeforeThePosition()
    {
        // Arrange: a viewport of 20 by 20, moved by 30; and a viewport of 10 by 10 at (10, 10) scaled by 2
        const string Body =
            "<svg width='20' height='20' transform='translate(30 30)'><rect width='100' height='100' fill='red'/></svg>" +
            "<svg x='10' y='10' width='10' height='10' transform='translate(40 0) scale(2)'><rect width='100' height='100' fill='blue'/></svg>";

        // Act
        using var surface = Render(Body);

        // Assert: red at 30 to 50; blue at 60 to 80 across and 20 to 40 down
        Assert.Equal(Red, surface[40, 40]);
        Assert.Equal(Clear, surface[10, 10]);
        Assert.Equal(Clear, surface[55, 55]);
        Assert.Equal(Blue, surface[70, 30]);
        Assert.Equal(Clear, surface[85, 30]);
        Assert.Equal(Clear, surface[70, 45]);
    }

    /// <summary>
    ///     Proves a nested <c>svg</c> in a nested <c>svg</c> is clipped to both viewports, and its position and percentages
    ///     are those of the outer one.
    /// </summary>
    [Fact]
    public void Conformance_NestedSvg_NestingClipsToBothViewports()
    {
        // Arrange: the outer viewport is 10 to 70, the inner one 20 to 80 (10 inside the outer)
        var body = "<svg x='10' y='10' width='60' height='60'>" +
                   $"<svg x='10' y='10' width='60' height='60'>{BigRed}</svg></svg>";

        // Act
        using var surface = Render(body);

        // Assert: only where both contain the pixel, that is 20 to 70
        Assert.Equal(Red, surface[50, 50]);
        Assert.Equal(Red, surface[69, 69]);
        Assert.Equal(Clear, surface[71, 71]);
        Assert.Equal(Clear, surface[15, 15]);
    }

    /// <summary>
    ///     Proves a nested <c>svg</c> that is only defined is not drawn in place, <c>display: none</c> removes it, and a
    ///     <c>use</c> draws it (SVG 2, Structure 5.5), with the <c>width</c> and <c>height</c> of the <c>use</c> overriding
    ///     its own and the <c>x</c> and <c>y</c> of the <c>use</c> moving it.
    /// </summary>
    [Fact]
    public void Conformance_NestedSvg_UseDrawsItWithTheSizeOfTheUse()
    {
        // Arrange: defined in defs and used three times (its own size, the size of the use, a negative size that is ignored),
        // and one with display none
        const string Body =
            "<defs><svg id='s' width='20' height='20'><rect width='200' height='200' fill='red'/></svg></defs>" +
            "<use href='#s' x='10' y='10'/><use href='#s' x='40' y='10' width='40' height='40'/><use href='#s' x='10' y='60' width='-5'/>" +
            "<svg display='none' width='100' height='100'><rect width='100' height='100' fill='blue'/></svg>";

        // Act
        using var surface = Render(Body);

        // Assert: 20 by 20 at (10, 10); 40 by 40 at (40, 10); the third keeps its own width and the height of the svg
        Assert.Equal(Red, surface[25, 25]);
        Assert.Equal(Clear, surface[35, 25]);
        Assert.Equal(Red, surface[75, 45]);
        Assert.Equal(Clear, surface[85, 45]);
        Assert.Equal(Red, surface[25, 70]);
        Assert.Equal(Clear, surface[35, 70]);
        Assert.Equal(Clear, surface[95, 95]);
    }

    /// <summary>
    ///     Proves the effects of the element apply to its viewport: <c>opacity</c> applies to the clipped content, and a
    ///     <c>clip-path</c> in user space is that of the content (Chromium; the specifications do not say), so it moves with
    ///     the position of the element, and an <c>objectBoundingBox</c> clip is relative to the box of the content.
    /// </summary>
    [Fact]
    public void Conformance_NestedSvg_EffectsApplyToTheViewport()
    {
        // Arrange: a half-transparent element, an element clipped by a path 0 to 40 in its own user space at an offset of
        // 20, and one clipped by the left half of its box
        const string Body =
            "<clipPath id='c'><rect width='40' height='100'/></clipPath><clipPath id='b' clipPathUnits='objectBoundingBox'><rect width='0.5' height='1'/></clipPath>" +
            "<svg width='50' height='20' opacity='0.5'><rect width='30' height='20' fill='red'/></svg>" +
            "<svg x='20' y='30' width='60' height='20' clip-path='url(#c)'><rect width='100' height='20' fill='blue'/></svg>" +
            "<svg x='20' y='60' width='60' height='20' clip-path='url(#b)'><rect width='60' height='20' fill='lime'/></svg>";

        // Act
        using var surface = Render(Body);

        // Assert: half of the red; the clip ends at 20 + 40; the box clip at half of the content
        Assert.InRange(surface[15, 10].A, 126, 129);
        Assert.Equal(255, surface[15, 10].R);
        Assert.Equal(Blue, surface[55, 40]);
        Assert.Equal(Clear, surface[65, 40]);
        Assert.Equal(Lime, surface[45, 70]);
        Assert.Equal(Clear, surface[55, 70]);
    }

    /// <summary>
    ///     Proves the content of a nested <c>svg</c> is scaled by the <c>viewBox</c> and not merely clipped: a stroke of the
    ///     content is as wide as the scale makes it.
    /// </summary>
    [Fact]
    public void Conformance_NestedSvg_ContentIsScaledByTheViewBox()
    {
        // Arrange: a line of width 1 in a viewBox of 10 that fills a viewport of 40: the stroke is 4 pixels wide
        const string Body =
            "<svg x='10' y='10' width='40' height='40' viewBox='0 0 10 10'><path d='M0 5 H10' stroke='red' stroke-width='1'/></svg>";

        // Act
        using var surface = Render(Body);

        // Assert: from 5 * 4 - 2 to 5 * 4 + 2 below the top of the viewport
        Assert.Equal(Red, surface[30, 10 + 18]);
        Assert.Equal(Red, surface[30, 10 + 21]);
        Assert.Equal(Clear, surface[30, 10 + 17]);
        Assert.Equal(Clear, surface[30, 10 + 22]);
    }
}
