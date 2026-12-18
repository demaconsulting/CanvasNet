namespace DemaConsulting.CanvasNet.Svg.Tests;

/// <summary>
///     Spec-conformance tests of the <c>symbol</c> viewport and of the attributes a gradient or a pattern takes through
///     <c>href</c>: each test renders a small document through the public API and checks pixels that follow from SVG 2
///     (Structure 5.5, Paint Servers 14.1.1 to 14.3), never from what the retired element renderer did.
/// </summary>
/// <remarks>
///     The second half of <see cref="SvgSpecConformanceTests"/>, which holds the helpers and the colors.
/// </remarks>
public partial class SvgSpecConformanceTests
{
    /// <summary>A gradient with a hard edge in the middle: red before it, blue after.</summary>
    private const string HardStops = "<stop offset='.5' stop-color='red'/><stop offset='.5' stop-color='blue'/>";

    /// <summary>
    ///     Proves a <c>symbol</c> is never drawn where it is written (SVG 2, Structure 5.5), whatever its position in the
    ///     document, and that a <c>use</c> of it is what draws it.
    /// </summary>
    [Fact]
    public void Conformance_Symbol_IsNeverDrawnInPlace()
    {
        // Arrange: a symbol at the top level, one in a group, and one that a use references
        const string Body = "<symbol id='a'><rect width='20' height='20' fill='red'/></symbol>" +
                            "<g><symbol><rect x='30' width='20' height='20' fill='red'/></symbol></g>" +
                            "<symbol id='b'><rect x='60' width='20' height='20' fill='blue'/></symbol><use href='#b'/>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Clear, surface[10, 10]);
        Assert.Equal(Clear, surface[40, 10]);
        Assert.Equal(Blue, surface[70, 10]);
    }

    /// <summary>
    ///     Proves a <c>use</c> of a <c>symbol</c> fits the <c>viewBox</c> of the symbol into the viewport of the <c>use</c>
    ///     (its <c>x</c>, <c>y</c>, <c>width</c>, and <c>height</c>), and that the <c>width</c> and <c>height</c> of the
    ///     <c>use</c> override those of the symbol (SVG 2, Structure 5.5).
    /// </summary>
    [Fact]
    public void Conformance_Symbol_UseSizeOverridesTheSymbolsAndTheViewBoxFitsIt()
    {
        // Arrange: the symbol is 20 by 20 with a 10 by 10 box, so one unit is 2 pixels; a use of 40 by 40 makes it 4
        const string Body = "<symbol id='s' width='20' height='20' viewBox='0 0 10 10'><rect width='10' height='10' fill='blue'/></symbol>" +
                            "<use href='#s' x='10' y='10' width='40' height='40'/><use href='#s' x='60' y='60'/>";

        // Act
        using var surface = Render(Body);

        // Assert: the use that sets a size fills 40 by 40 from (10,10), the other 20 by 20 from (60,60)
        Assert.Equal(Blue, surface[45, 45]);
        Assert.Equal(Clear, surface[55, 55]);
        Assert.Equal(Clear, surface[5, 5]);
        Assert.Equal(Blue, surface[70, 70]);
        Assert.Equal(Clear, surface[85, 85]);
    }

    /// <summary>
    ///     Proves the <c>x</c> and <c>y</c> of a <c>symbol</c> place the viewport of an instance, in addition to those of
    ///     the <c>use</c> (SVG 2, Structure 5.5).
    /// </summary>
    [Fact]
    public void Conformance_Symbol_XAndYPlaceTheViewport()
    {
        // Arrange: the viewport is 20 by 20 at (20 + 10, 30 + 10), and the unit box fills it
        const string Body = "<symbol id='s' x='20' y='30' width='20' height='20' viewBox='0 0 1 1'><rect width='1' height='1' fill='lime'/></symbol>" +
                            "<use href='#s' x='10' y='10'/>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Lime, surface[40, 50]);
        Assert.Equal(Lime, surface[31, 41]);
        Assert.Equal(Clear, surface[25, 45]);
        Assert.Equal(Clear, surface[55, 45]);
    }

    /// <summary>
    ///     Proves <c>preserveAspectRatio</c> of a <c>symbol</c> aligns its <c>viewBox</c> in the viewport of an instance: the
    ///     default centers it, and <c>xMinYMin</c> puts it at the top left.
    /// </summary>
    [Fact]
    public void Conformance_Symbol_PreserveAspectRatioAlignsTheViewBox()
    {
        // Arrange: a 10 by 5 box in a 20 by 20 viewport scales by 2 and is 20 by 10 pixels
        const string Body = "<symbol id='c' width='20' height='20' viewBox='0 0 10 5'><rect width='10' height='5' fill='lime'/></symbol>" +
                            "<symbol id='t' width='20' height='20' viewBox='0 0 10 5' preserveAspectRatio='xMinYMin meet'><rect width='10' height='5' fill='lime'/></symbol>" +
                            "<use href='#c'/><use href='#t' x='50'/>";

        // Act
        using var surface = Render(Body);

        // Assert: centered, the box is at y 5 to 15; at the top, at y 0 to 10
        Assert.Equal(Clear, surface[10, 2]);
        Assert.Equal(Lime, surface[10, 10]);
        Assert.Equal(Clear, surface[10, 17]);
        Assert.Equal(Lime, surface[60, 2]);
        Assert.Equal(Clear, surface[60, 12]);
    }

    /// <summary>
    ///     Proves an instance of a <c>symbol</c> is clipped to its viewport, as the user-agent style sheet makes
    ///     <c>overflow</c> <c>hidden</c> for it, unless <c>overflow</c> is <c>visible</c> or <c>auto</c> (SVG 2, Structure 5.5).
    /// </summary>
    [Fact]
    public void Conformance_Symbol_OverflowClipsTheInstanceToItsViewport()
    {
        // Arrange: the content is 40 by 20 in a 20 by 20 viewport
        const string Body = "<symbol id='h' width='20' height='20'><rect width='40' height='20' fill='red'/></symbol>" +
                            "<symbol id='v' width='20' height='20' overflow='visible'><rect width='40' height='20' fill='red'/></symbol>" +
                            "<symbol id='a' width='20' height='20' style='overflow:auto'><rect width='40' height='20' fill='red'/></symbol>" +
                            "<use href='#h'/><use href='#v' y='30'/><use href='#a' y='60'/>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Red, surface[10, 10]);
        Assert.Equal(Clear, surface[30, 10]);
        Assert.Equal(Red, surface[30, 40]);
        Assert.Equal(Red, surface[30, 70]);
    }

    /// <summary>Proves a <c>use</c> of a <c>symbol</c> whose viewport has no size draws nothing.</summary>
    [Fact]
    public void Conformance_Symbol_ZeroSizeDrawsNothing()
    {
        // Arrange
        const string Body = "<symbol id='s'><rect width='20' height='20' fill='red'/></symbol><use href='#s' width='0'/>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Clear, surface[10, 10]);
    }

    /// <summary>
    ///     Proves a gradient takes the coordinates, units, transform, and spread method it does not specify from its template
    ///     (SVG 2, Paint Servers 14.2).
    /// </summary>
    [Fact]
    public void Conformance_GradientAttributes_AreInheritedThroughHref()
    {
        // Arrange: the template is in user space, 50 wide, repeating, and the other has a transform that moves it
        var body =
            $"<defs><linearGradient id='t' gradientUnits='userSpaceOnUse' x1='0' y1='0' x2='50' y2='0' spreadMethod='repeat'>{HardStops}</linearGradient>" +
            "<linearGradient id='r' href='#t'/>" +
            $"<linearGradient id='tt' gradientUnits='userSpaceOnUse' x1='0' x2='50' gradientTransform='translate(50 0)'>{HardStops}</linearGradient>" +
            "<linearGradient id='rt' href='#tt'/></defs>" +
            "<rect width='100' height='20' fill='url(#r)'/><rect y='30' width='100' height='20' fill='url(#rt)'/>";

        // Act
        using var surface = Render(body);

        // Assert: red then blue, repeating every 50; and red then blue about 75
        Assert.Equal(Red, surface[10, 10]);
        Assert.Equal(Blue, surface[35, 10]);
        Assert.Equal(Red, surface[60, 10]);
        Assert.Equal(Blue, surface[85, 10]);
        Assert.Equal(Red, surface[60, 40]);
        Assert.Equal(Blue, surface[90, 40]);
    }

    /// <summary>
    ///     Proves the nearest gradient along an <c>href</c> chain that specifies an attribute supplies it, and a gradient's
    ///     own value wins over every template.
    /// </summary>
    [Fact]
    public void Conformance_GradientAttributes_TheNearestTemplateWinsAlongAChain()
    {
        // Arrange: x2 is 100 in the last template and 50 in the middle one; the referencing gradient names neither, and the
        // other sets its own 20
        var body =
            $"<defs><linearGradient id='t' gradientUnits='userSpaceOnUse' x1='0' y1='0' x2='100' y2='0'>{HardStops}</linearGradient>" +
            "<linearGradient id='m' href='#t' x2='50'/><linearGradient id='r' href='#m'/><linearGradient id='own' href='#m' x2='20'/></defs>" +
            "<rect width='100' height='20' fill='url(#r)'/><rect y='30' width='100' height='20' fill='url(#own)'/>";

        // Act
        using var surface = Render(body);

        // Assert: the edge is at 25 for x2 = 50, and at 10 for x2 = 20
        Assert.Equal(Red, surface[20, 10]);
        Assert.Equal(Blue, surface[30, 10]);
        Assert.Equal(Red, surface[5, 40]);
        Assert.Equal(Blue, surface[15, 40]);
    }

    /// <summary>
    ///     Proves a <c>radialGradient</c> and a <c>linearGradient</c> share the units, transform, and spread method through
    ///     <c>href</c> and nothing else.
    /// </summary>
    [Fact]
    public void Conformance_GradientAttributes_CrossKindsShareOnlyTheCommonOnes()
    {
        // Arrange: the radial one takes the units of its linear template, so its radius of 40 is in pixels (in box units it
        // would be 4000 pixels), and the coordinates of the template do not reach it; the linear one takes the units of its
        // radial template, so its vector of 40 is in pixels as well
        var radial =
            $"<defs><linearGradient id='t' gradientUnits='userSpaceOnUse' x1='0' x2='10'>{HardStops}</linearGradient>" +
            "<radialGradient id='r' href='#t' cx='50' cy='50' r='40'/></defs><rect width='100' height='100' fill='url(#r)'/>";
        var linear =
            $"<defs><radialGradient id='t' gradientUnits='userSpaceOnUse' cx='0' cy='0' r='100'>{HardStops}</radialGradient>" +
            "<linearGradient id='l' href='#t' x1='0' y1='0' x2='40' y2='0'/></defs><rect width='100' height='100' fill='url(#l)'/>";

        // Act
        using var fromLinear = Render(radial);
        using var fromRadial = Render(linear);

        // Assert: the edge is at a distance of 20 from the center, and at 20 along the vector
        Assert.Equal(Red, fromLinear[50, 55]);
        Assert.Equal(Blue, fromLinear[50, 80]);
        Assert.Equal(Red, fromRadial[10, 50]);
        Assert.Equal(Blue, fromRadial[30, 50]);
    }

    /// <summary>Proves a cycle of <c>href</c> between gradients ends where it closes and the attributes found on the way apply.</summary>
    [Fact]
    public void Conformance_GradientAttributes_ACycleIsCutShort()
    {
        // Arrange: a and b name each other; only b says the vector is vertical
        var body =
            $"<defs><linearGradient id='a' href='#b'>{HardStops}</linearGradient><linearGradient id='b' href='#a' x2='0' y2='1'/></defs>" +
            "<rect width='100' height='100' fill='url(#a)'/>";

        // Act
        using var surface = Render(body);

        // Assert: top red, bottom blue, whatever the column
        Assert.Equal(Red, surface[10, 10]);
        Assert.Equal(Red, surface[90, 10]);
        Assert.Equal(Blue, surface[10, 90]);
    }

    /// <summary>
    ///     Proves a pattern takes the tile, the units, the transform, the <c>viewBox</c>, and the aspect ratio it does not
    ///     specify from its template, along a chain (SVG 2, Paint Servers 14.3).
    /// </summary>
    [Fact]
    public void Conformance_PatternAttributes_AreInheritedThroughHref()
    {
        // Arrange: the template sets the tile (20 by 20, in user space) and has a 10 by 10 blue square; the second one adds a
        // transform, through one more link; the third a viewBox that doubles a 5 by 5 square
        const string Body =
            "<defs><pattern id='t' width='20' height='20' patternUnits='userSpaceOnUse'><rect width='10' height='10' fill='blue'/></pattern>" +
            "<pattern id='a' href='#t'/>" +
            "<pattern id='m' href='#t' patternTransform='translate(10 0)'/><pattern id='b' href='#m'/>" +
            "<pattern id='v' width='20' height='20' patternUnits='userSpaceOnUse' viewBox='0 0 10 10'><rect width='5' height='5' fill='lime'/></pattern>" +
            "<pattern id='c' href='#v'/></defs>" +
            "<rect width='40' height='20' fill='url(#a)'/>" +
            "<rect y='25' width='40' height='20' fill='url(#b)'/>" +
            "<rect y='50' width='40' height='20' fill='url(#c)'/>";

        // Act
        using var surface = Render(Body);

        // Assert: the tile repeats every 20 and the squares are at the top of each tile; the transform moves the square by 10; the
        // box doubles the square to 10 pixels
        Assert.Equal(Blue, surface[5, 5]);
        Assert.Equal(Clear, surface[15, 5]);
        Assert.Equal(Blue, surface[25, 5]);
        Assert.Equal(Clear, surface[5, 27]);
        Assert.Equal(Blue, surface[15, 27]);
        Assert.Equal(Lime, surface[8, 63]);
        Assert.Equal(Clear, surface[12, 63]);
    }

    /// <summary>
    ///     Proves the units a pattern takes from its template apply to the attributes it specifies itself: a width of 30
    ///     is pixels when the template says <c>userSpaceOnUse</c>, and a fraction of the box when nothing does.
    /// </summary>
    [Fact]
    public void Conformance_PatternAttributes_InheritedUnitsApplyToTheOwnTile()
    {
        // Arrange
        const string Body =
            "<defs><pattern id='t' patternUnits='userSpaceOnUse' width='20' height='20'><rect width='10' height='10' fill='blue'/></pattern>" +
            "<pattern id='r' href='#t' width='30'/></defs>" +
            "<rect width='100' height='20' fill='url(#r)'/>";

        // Act
        using var surface = Render(Body);

        // Assert: the tile is 30 wide, so the square is at 0 to 10 and 30 to 40
        Assert.Equal(Blue, surface[5, 5]);
        Assert.Equal(Clear, surface[25, 5]);
        Assert.Equal(Blue, surface[35, 5]);
    }

    /// <summary>Proves a cycle of <c>href</c> between patterns ends where it closes and the attributes found on the way apply.</summary>
    [Fact]
    public void Conformance_PatternAttributes_ACycleIsCutShort()
    {
        // Arrange: p has the content and names q, which has the tile and names p
        const string Body =
            "<defs><pattern id='p' href='#q'><rect width='10' height='10' fill='blue'/></pattern>" +
            "<pattern id='q' href='#p' width='20' height='20' patternUnits='userSpaceOnUse'/></defs>" +
            "<rect width='40' height='20' fill='url(#p)'/>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Blue, surface[5, 5]);
        Assert.Equal(Clear, surface[15, 5]);
        Assert.Equal(Blue, surface[25, 5]);
    }

    /// <summary>
    ///     Proves that without a <c>viewBox</c> the content of a pattern has its origin at the tile's <c>(x, y)</c>, so the
    ///     two attributes move the tile and its content together (SVG 2, Paint Servers 14.3.2), including the example of
    ///     the specification: a square at (5, 5) in a tile at (10, 10) is 5 units right and down from the tile's origin.
    /// </summary>
    [Fact]
    public void Conformance_PatternContentOrigin_IsTheTileOriginWithoutAViewBox()
    {
        // Arrange: the tile is 20 by 20 at (10, 5) with a 10 by 10 square at its origin; the example of the specification
        const string Moved =
            "<defs><pattern id='p' x='10' y='5' width='20' height='20' patternUnits='userSpaceOnUse'>" +
            "<rect width='10' height='10' fill='blue'/></pattern></defs><rect width='100' height='100' fill='url(#p)'/>";
        const string Example =
            "<defs><pattern id='p' x='10' y='10' width='20' height='20' patternUnits='userSpaceOnUse'>" +
            "<rect x='5' y='5' width='10' height='10' fill='blue'/></pattern></defs><rect width='100' height='100' fill='url(#p)'/>";

        // Act
        using var moved = Render(Moved);
        using var example = Render(Example);

        // Assert: squares at x 10 to 20 and 30 to 40, y 5 to 15 and 25 to 35
        Assert.Equal(Blue, moved[15, 10]);
        Assert.Equal(Blue, moved[35, 30]);
        Assert.Equal(Clear, moved[5, 10]);
        Assert.Equal(Clear, moved[25, 10]);
        Assert.Equal(Clear, moved[15, 20]);

        // Assert: the square of the example is 5 right and 5 down from (10, 10), and so at 15 to 25
        Assert.Equal(Blue, example[20, 20]);
        Assert.Equal(Clear, example[12, 12]);
        Assert.Equal(Clear, example[28, 28]);
    }

    /// <summary>
    ///     Proves that with a <c>viewBox</c> the box is fitted into the tile wherever the tile is (SVG 2, Paint Servers
    ///     14.3.2), so <c>x</c> and <c>y</c> move the tile and the fitted content with it.
    /// </summary>
    [Fact]
    public void Conformance_PatternContentOrigin_WithAViewBoxTheBoxIsFittedIntoTheMovedTile()
    {
        // Arrange: a 10 by 10 box is fitted into a 20 by 20 tile at (10, 10), so a square of 5 is 10 pixels at (10, 10)
        const string Body =
            "<defs><pattern id='p' x='10' y='10' width='20' height='20' patternUnits='userSpaceOnUse' viewBox='0 0 10 10'>" +
            "<rect width='5' height='5' fill='blue'/></pattern></defs><rect width='100' height='100' fill='url(#p)'/>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Blue, surface[15, 15]);
        Assert.Equal(Clear, surface[5, 5]);
        Assert.Equal(Clear, surface[22, 15]);
        Assert.Equal(Blue, surface[35, 35]);
    }

    /// <summary>
    ///     Proves that in <c>objectBoundingBox</c> tile units the tile's origin is its <c>x</c> and <c>y</c> as fractions of
    ///     the box from the box's corner, and the content is relative to it, not to the origin of the user space.
    /// </summary>
    [Fact]
    public void Conformance_PatternContentOrigin_ObjectBoundingBoxTileUnits()
    {
        // Arrange: the box is (40, 30) to (80, 70); the tile is 20 by 20 at (40 + 10, 30) and has a 10 by 10 square at its origin
        const string Body =
            "<defs><pattern id='p' x='0.25' y='0' width='0.5' height='0.5'>" +
            "<rect width='10' height='10' fill='blue'/></pattern></defs><rect x='40' y='30' width='40' height='40' fill='url(#p)'/>";

        // Act
        using var surface = Render(Body);

        // Assert: squares at x 50 to 60 and 70 to 80, y 30 to 40 and 50 to 60
        Assert.Equal(Blue, surface[55, 35]);
        Assert.Equal(Blue, surface[75, 35]);
        Assert.Equal(Blue, surface[55, 55]);
        Assert.Equal(Clear, surface[45, 35]);
        Assert.Equal(Clear, surface[65, 35]);
        Assert.Equal(Clear, surface[55, 45]);
    }

    /// <summary>
    ///     Proves that <c>patternContentUnits="objectBoundingBox"</c> scales the content by the size of the box and puts its
    ///     origin at the tile's origin, not at the box's corner.
    /// </summary>
    [Fact]
    public void Conformance_PatternContentOrigin_ObjectBoundingBoxContentUnits()
    {
        // Arrange: the box is (40, 30) to (80, 70); the tile is 40 by 40 at (50, 40) in user space and the square is a quarter
        // of the box, 10 by 10, at the tile's origin
        const string Body =
            "<defs><pattern id='p' x='50' y='40' width='40' height='40' patternUnits='userSpaceOnUse' patternContentUnits='objectBoundingBox'>" +
            "<rect width='0.25' height='0.25' fill='blue'/></pattern></defs><rect x='40' y='30' width='40' height='40' fill='url(#p)'/>";

        // Act
        using var surface = Render(Body);

        // Assert: the square is at 50 to 60 and 40 to 50, and the tile before it (from 10) has it at 10 to 20 and 0 to 10
        Assert.Equal(Blue, surface[55, 45]);
        Assert.Equal(Clear, surface[45, 45]);
        Assert.Equal(Clear, surface[65, 45]);
        Assert.Equal(Clear, surface[55, 35]);
    }

    /// <summary>
    ///     Proves <c>patternTransform</c> applies to the pattern coordinate system, tile origin and content included: a
    ///     translation moves the tile with its <c>x</c>, and a scale scales the tile origin as well as the content.
    /// </summary>
    [Fact]
    public void Conformance_PatternContentOrigin_PatternTransformMovesTheTileOriginToo()
    {
        // Arrange: the tile is 30 wide at x 10 and the pattern is moved 10 to the right; the other tile is 20 by 20 at (5, 5)
        // in a pattern space that is twice the size, with a 5 by 5 square
        const string Moved =
            "<defs><pattern id='p' x='10' width='30' height='100' patternUnits='userSpaceOnUse' patternTransform='translate(10 0)'>" +
            "<rect width='10' height='10' fill='blue'/></pattern></defs><rect width='100' height='100' fill='url(#p)'/>";
        const string Scaled =
            "<defs><pattern id='p' x='5' y='5' width='20' height='20' patternUnits='userSpaceOnUse' patternTransform='scale(2)'>" +
            "<rect width='5' height='5' fill='blue'/></pattern></defs><rect width='100' height='100' fill='url(#p)'/>";

        // Act
        using var moved = Render(Moved);
        using var scaled = Render(Scaled);

        // Assert: squares at x 20 to 30, 50 to 60, and 80 to 90, none at 10 to 20
        Assert.Equal(Blue, moved[25, 5]);
        Assert.Equal(Blue, moved[55, 5]);
        Assert.Equal(Blue, moved[85, 5]);
        Assert.Equal(Clear, moved[15, 5]);
        Assert.Equal(Clear, moved[35, 5]);

        // Assert: the tile is at (10, 10) with a square of 10, repeating every 40
        Assert.Equal(Blue, scaled[15, 15]);
        Assert.Equal(Blue, scaled[55, 55]);
        Assert.Equal(Clear, scaled[5, 5]);
        Assert.Equal(Clear, scaled[25, 15]);
    }
}
