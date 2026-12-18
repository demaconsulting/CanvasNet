namespace DemaConsulting.CanvasNet.Svg.Tests;

/// <summary>
///     Spec-conformance tests of the root <c>display</c>, the grammar of <c>display</c>, <c>display: contents</c>, and the
///     templates of a <c>pattern</c>: each test renders a small document through the public API and checks pixels that
///     follow from SVG 2 (Rendering Model 3.2.3, Paint Servers 14.1.1) and CSS Display 3, never from what the retired
///     element renderer did.
/// </summary>
/// <remarks>
///     The third part of <see cref="SvgSpecConformanceTests"/>, which holds the helpers and the colors.
/// </remarks>
public partial class SvgSpecConformanceTests
{
    /// <summary>Proves <c>display: none</c> on the root element, as an attribute or in <c>style</c>, renders nothing.</summary>
    /// <param name="rootAttributes">The attributes of the root element.</param>
    [Theory]
    [InlineData(" display='none'")]
    [InlineData(" style='display:none'")]
    [InlineData(" display='NONE'")]
    [InlineData(" display='contents'")]
    [InlineData(" style='display: contents'")]
    public void Conformance_Display_NoneOrContentsOnTheRoot_RendersNothing(string rootAttributes)
    {
        // Arrange: a shape and a use of it, which would paint
        const string Body = "<defs><rect id='r' width='20' height='20' fill='red'/></defs><rect width='20' height='20' fill='red'/><use href='#r' x='40'/>";

        // Act
        using var surface = Render(Body, rootAttributes);

        // Assert: nothing is drawn anywhere
        Assert.Equal(Clear, surface[10, 10]);
        Assert.Equal(Clear, surface[50, 10]);
    }

    /// <summary>Proves every other <c>display</c> value on the root leaves the document rendered.</summary>
    /// <param name="rootAttributes">The attributes of the root element.</param>
    [Theory]
    [InlineData(" display='block'")]
    [InlineData(" style='display:none;display:inline'")]
    [InlineData(" display='bogus'")]
    public void Conformance_Display_OtherValuesOnTheRoot_RenderTheDocument(string rootAttributes)
    {
        // Arrange
        const string Body = "<rect width='20' height='20' fill='red'/>";

        // Act
        using var surface = Render(Body, rootAttributes);

        // Assert
        Assert.Equal(Red, surface[10, 10]);
    }

    /// <summary>
    ///     Proves a <c>pattern</c> takes its content only from a <c>pattern</c> named by <c>href</c> (SVG 2, Paint Servers
    ///     14.1.1): the children of a <c>g</c> that it names are no template, so it paints nothing, while a pattern template
    ///     is followed.
    /// </summary>
    [Fact]
    public void Conformance_PatternContent_ATemplateThatIsNotAPatternIsNoTemplate()
    {
        // Arrange: the first pattern names a group with a square, the second a pattern with the same square
        const string Body =
            "<defs><g id='g'><rect width='10' height='10' fill='blue'/></g>" +
            "<pattern id='t' width='20' height='20' patternUnits='userSpaceOnUse'><rect width='10' height='10' fill='blue'/></pattern>" +
            "<pattern id='fromGroup' href='#g' width='20' height='20' patternUnits='userSpaceOnUse'/>" +
            "<pattern id='fromPattern' href='#t' width='20' height='20' patternUnits='userSpaceOnUse'/></defs>" +
            "<rect width='40' height='20' fill='url(#fromGroup)'/><rect y='40' width='40' height='20' fill='url(#fromPattern)'/>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Clear, surface[5, 5]);
        Assert.Equal(Blue, surface[5, 45]);
    }

    /// <summary>
    ///     Proves any valid <c>display</c> value other than <c>none</c> and <c>contents</c>, in the grammar of CSS Display 3
    ///     (one keyword, the two-value syntax in either order, the list item forms, the internal and the legacy keywords), is
    ///     valid and so overrides a <c>none</c> below it in the cascade.
    /// </summary>
    /// <param name="value">The value of the declaration in <c>style</c>.</param>
    [Theory]
    [InlineData("inline")]
    [InlineData("block")]
    [InlineData("run-in")]
    [InlineData("flow")]
    [InlineData("flow-root")]
    [InlineData("table")]
    [InlineData("flex")]
    [InlineData("grid")]
    [InlineData("ruby")]
    [InlineData("list-item")]
    [InlineData("table-row-group")]
    [InlineData("table-header-group")]
    [InlineData("table-footer-group")]
    [InlineData("table-row")]
    [InlineData("table-cell")]
    [InlineData("table-column-group")]
    [InlineData("table-column")]
    [InlineData("table-caption")]
    [InlineData("ruby-base")]
    [InlineData("ruby-text")]
    [InlineData("ruby-base-container")]
    [InlineData("ruby-text-container")]
    [InlineData("inline-block")]
    [InlineData("inline-table")]
    [InlineData("inline-flex")]
    [InlineData("inline-grid")]
    [InlineData("block flow")]
    [InlineData("flow block")]
    [InlineData("inline flow-root")]
    [InlineData("block flex")]
    [InlineData("inline grid")]
    [InlineData("run-in table")]
    [InlineData("block ruby")]
    [InlineData("list-item block")]
    [InlineData("flow list-item")]
    [InlineData("block flow list-item")]
    [InlineData("inline list-item flow-root")]
    [InlineData("  BLOCK   FLOW  ")]
    [InlineData("TABLE-ROW-GROUP")]
    public void Conformance_Display_AnyValidValueOtherThanNoneIsValid(string value)
    {
        // Arrange: an attribute says none, the style says the value under test
        var body = $"<rect width='20' height='20' fill='red' display='none' style='display: {value}'/>";

        // Act
        using var surface = Render(body);

        // Assert: the valid declaration wins, the element is drawn
        Assert.Equal(Red, surface[10, 10]);
    }

    /// <summary>
    ///     Proves a <c>display</c> value the grammar of CSS Display 3 does not allow is invalid and dropped, so the declaration
    ///     below it stays in force: here the <c>none</c> of the attribute.
    /// </summary>
    /// <param name="value">The value of the declaration in <c>style</c>.</param>
    [Theory]
    [InlineData("bogus")]
    [InlineData("block block")]
    [InlineData("inline block")]
    [InlineData("table flex")]
    [InlineData("none block")]
    [InlineData("block none")]
    [InlineData("contents block")]
    [InlineData("table-row block")]
    [InlineData("flow flow-root")]
    [InlineData("list-item list-item")]
    [InlineData("block inline list-item")]
    [InlineData("block flow flex")]
    [InlineData("block flow list-item inline")]
    [InlineData("")]
    [InlineData("-webkit-box")]
    [InlineData("inline,block")]
    public void Conformance_Display_AnInvalidValueIsDroppedAndTheLowerOneStays(string value)
    {
        // Arrange
        var body = $"<rect width='20' height='20' fill='red' display='none' style='display: {value}'/>";

        // Act
        using var surface = Render(body);

        // Assert: the attribute stays in force
        Assert.Equal(Clear, surface[10, 10]);
    }

    /// <summary>
    ///     Proves the cascade case of a rule that hides and a later declaration that shows with a value the old list did not
    ///     know: <c>display: none; display: table-row-group</c>.
    /// </summary>
    [Fact]
    public void Conformance_Display_NoneThenAValidValueInOneBlock_ShowsTheElement()
    {
        // Arrange: in the style attribute, in a style sheet, and as a two-value syntax
        const string Body =
            "<style>.s { display: none; display: ruby-text-container } .t { display: none; display: inline flow-root }</style>" +
            "<rect width='20' height='20' fill='red' style='display: none; display: table-row-group'/>" +
            "<rect x='30' width='20' height='20' fill='lime' class='s'/><rect x='60' width='20' height='20' fill='blue' class='t'/>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Red, surface[10, 10]);
        Assert.Equal(Lime, surface[40, 10]);
        Assert.Equal(Blue, surface[70, 10]);
    }

    /// <summary>
    ///     Proves <c>display: contents</c> on a <c>g</c> strips its box (CSS Display 3, Appendix B): the children are drawn in
    ///     its place with what they inherit from it, but without its transform, opacity, clip path, mask, or filter.
    /// </summary>
    [Fact]
    public void Conformance_DisplayContents_OnAGroup_DrawsTheChildrenWithoutTheBox()
    {
        // Arrange: the group translates, fades, clips to a tiny box, and sets the fill the child inherits
        const string Body =
            "<defs><clipPath id='c'><rect width='2' height='2'/></clipPath></defs>" +
            "<g display='contents' transform='translate(50 0)' opacity='0.5' clip-path='url(#c)' fill='blue'><rect width='20' height='20'/>" +
            "<rect x='30' width='20' height='20' display='none'/></g>";

        // Act
        using var surface = Render(Body);

        // Assert: the child is at its own place, opaque, inherits the fill, and the hidden child is hidden
        Assert.Equal(Blue, surface[10, 10]);
        Assert.Equal(Clear, surface[60, 10]);
        Assert.Equal(Clear, surface[40, 10]);
    }

    /// <summary>Proves <c>display: contents</c> on an <c>a</c> and on a <c>switch</c> likewise draws their contents.</summary>
    [Fact]
    public void Conformance_DisplayContents_OnAnAnchorAndASwitch_DrawsTheContents()
    {
        // Arrange
        const string Body =
            "<a display='contents' transform='translate(50 0)'><rect width='20' height='20' fill='red'/></a>" +
            "<switch display='contents' transform='translate(50 0)'><rect y='30' width='20' height='20' fill='lime'/><rect y='60' width='20' height='20' fill='blue'/></switch>";

        // Act
        using var surface = Render(Body);

        // Assert: the transforms are ignored, and the switch chooses its first child
        Assert.Equal(Red, surface[10, 10]);
        Assert.Equal(Lime, surface[10, 40]);
        Assert.Equal(Clear, surface[10, 70]);
        Assert.Equal(Clear, surface[60, 10]);
    }

    /// <summary>
    ///     Proves <c>display: contents</c> on a <c>use</c> draws the instance in its place, without the position and the
    ///     effects of the <c>use</c>, which the shadow content inherits only styles from.
    /// </summary>
    [Fact]
    public void Conformance_DisplayContents_OnAUse_DrawsTheInstanceWithoutItsBox()
    {
        // Arrange
        const string Body =
            "<defs><rect id='r' width='20' height='20'/></defs>" +
            "<use href='#r' x='50' opacity='0.5' fill='red' display='contents'/><use href='#r' x='50' y='50' fill='lime'/>";

        // Act
        using var surface = Render(Body);

        // Assert: the first is at the origin, opaque, with the fill it inherits from the use; the second is where it says
        Assert.Equal(Red, surface[10, 10]);
        Assert.Equal(Clear, surface[60, 10]);
        Assert.Equal(Lime, surface[60, 60]);
    }

    /// <summary>
    ///     Proves <c>display: contents</c> computes to <c>none</c> for an element that is not a container that can be stripped:
    ///     a shape, and a clip path child.
    /// </summary>
    [Fact]
    public void Conformance_DisplayContents_OnAShapeOrAClipPathChild_ComputesToNone()
    {
        // Arrange
        const string Body =
            "<defs><clipPath id='c'><rect width='50' height='100' display='contents'/><rect x='50' width='50' height='100'/></clipPath></defs>" +
            "<rect width='20' height='20' fill='red' display='contents'/>" +
            "<rect y='40' width='100' height='20' fill='blue' clip-path='url(#c)'/>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Clear, surface[10, 10]);
        Assert.Equal(Clear, surface[20, 50]);
        Assert.Equal(Blue, surface[80, 50]);
    }
}
