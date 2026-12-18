using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.Tests.ModelRenderer;

namespace DemaConsulting.CanvasNet.Svg.Tests;

/// <summary>
///     Spec-conformance tests of the order of the effects of an element (CSS Filter Effects 1 and CSS Masking 1: the content
///     with its overflow clip, then the filter, the clip path, the mask, and the opacity), of the effects and the opacity of
///     the root <c>svg</c>, and of the extent of the layer of a group (an image, a stroke with a miter or a square cap, and
///     what does not render): each test renders a small document through the public API and checks pixels that follow from
///     the specifications, and, where Chromium agrees, from what it draws. The filters are offsets, whose result is exact, so
///     that an order of effects shows in a pixel and not in the strength of a blur.
/// </summary>
/// <remarks>
///     The seventh part of <see cref="SvgSpecConformanceTests"/>, which holds the helpers and the colors.
/// </remarks>
public partial class SvgSpecConformanceTests
{
    /// <summary>A filter that moves the whole of the root 30 to the right, which the tests of the order of the effects use.</summary>
    private const string Offset =
        "<filter id='f' filterUnits='userSpaceOnUse' x='0' y='0' width='100' height='100'><feOffset dx='30'/></filter>";

    /// <summary>A 40 by 40 red square, at (30, 30), with the effects given by <paramref name="attributes"/>.</summary>
    /// <param name="attributes">The attributes of the square.</param>
    /// <returns>The markup.</returns>
    private static string Square(string attributes) => $"<rect x='30' y='30' width='40' height='40' fill='red' {attributes}/>";

    /// <summary>
    ///     Proves the filter is applied before the clip path (CSS Masking 1; Filter Effects 1): the clip cuts what the filter
    ///     made. The square is moved to 60 to 100 by the filter and the clip keeps x below 80, so 60 to 80 is painted; a clip
    ///     applied first would keep the whole of the square at 30 to 70 and the filter would then move all of it to 100.
    /// </summary>
    [Fact]
    public void Conformance_EffectOrder_TheFilterComesBeforeTheClipPath()
    {
        // Arrange
        var body = Offset + "<clipPath id='c'><rect width='80' height='100'/></clipPath>" + Square("filter='url(#f)' clip-path='url(#c)'");

        // Act
        using var surface = Render(body);

        // Assert: nothing where the square was, the moved square up to the clip, nothing beyond it
        Assert.Equal(Clear, surface[50, 50]);
        Assert.Equal(Red, surface[62, 50]);
        Assert.Equal(Red, surface[79, 50]);
        Assert.Equal(Clear, surface[85, 50]);
    }

    /// <summary>Proves the same for the mask: the mask cuts the result of the filter, not the content that is filtered.</summary>
    [Fact]
    public void Conformance_EffectOrder_TheFilterComesBeforeTheMask()
    {
        // Arrange: a mask that keeps x below 80
        var body = Offset +
                   "<mask id='m' maskUnits='userSpaceOnUse' x='0' y='0' width='100' height='100'><rect width='80' height='100' fill='white'/></mask>" +
                   Square("filter='url(#f)' mask='url(#m)'");

        // Act
        using var surface = Render(body);

        // Assert
        Assert.Equal(Clear, surface[50, 50]);
        Assert.Equal(Red, surface[62, 50]);
        Assert.Equal(Clear, surface[85, 50]);
    }

    /// <summary>Proves the whole order: the filter, then the clip path, then the mask, then the opacity once, at the end.</summary>
    [Fact]
    public void Conformance_EffectOrder_FilterClipMaskAndOpacityApplyInThatOrder()
    {
        // Arrange: the moved square (60 to 100) cut to x below 80 by the clip and to y below 50 by the mask, at half opacity
        var body = Offset +
                   "<clipPath id='c'><rect width='80' height='100'/></clipPath>" +
                   "<mask id='m' maskUnits='userSpaceOnUse' x='0' y='0' width='100' height='100'><rect width='100' height='50' fill='white'/></mask>" +
                   Square("filter='url(#f)' clip-path='url(#c)' mask='url(#m)' opacity='0.5'");

        // Act
        using var surface = Render(body);

        // Assert: red at half alpha inside, hard edges at the clip and the mask, and nothing where the square was
        AssertColorAt(surface[70, 40], 255, 0, 0, 128);
        AssertColorAt(surface[79, 40], 255, 0, 0, 128);
        Assert.Equal(Clear, surface[85, 40]);
        Assert.Equal(Clear, surface[70, 60]);
        Assert.Equal(Clear, surface[50, 40]);
    }

    /// <summary>
    ///     Proves the overflow clip of a nested <c>svg</c> is part of the content that the filter of the element is applied to
    ///     (CSS Overflow 3: it clips the content of the element; Filter Effects 1: the filter applies to the element with its
    ///     content): the viewport of 30 to 70 is cut first and the filter then moves what is left by 20, so 50 to 90 is
    ///     painted and nothing beyond 90, although the rectangle reaches far past the viewport. Chromium does not clip the
    ///     content of an inner <c>svg</c> that has a filter, which the specifications do not allow.
    /// </summary>
    [Fact]
    public void Conformance_EffectOrder_TheOverflowClipOfANestedSvgComesBeforeItsFilter()
    {
        // Arrange: a region that has room for the moved content
        const string Body =
            "<filter id='f' filterUnits='userSpaceOnUse' x='-50' y='-50' width='300' height='300'><feOffset dx='20'/></filter>" +
            "<svg x='30' y='30' width='40' height='40' filter='url(#f)'><rect width='100' height='100' fill='red'/></svg>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Clear, surface[40, 50]);
        Assert.Equal(Red, surface[55, 50]);
        Assert.Equal(Red, surface[80, 50]);
        Assert.Equal(Clear, surface[95, 50]);
    }

    /// <summary>
    ///     Proves the opacity of the root <c>svg</c> composites its children as one group (CSS Color 4; SVG 2, Rendering Model):
    ///     the front child is not seen through, the back one is not seen behind it, and an opacity of 1 and of 0 are exact.
    /// </summary>
    [Fact]
    public void Conformance_RootEffects_OpacityOfTheRootCompositesTheChildrenAsOneGroup()
    {
        // Arrange / Act
        using var half = Render(OverlappingRects, " opacity='0.5'");
        using var one = Render(OverlappingRects, " opacity='1'");
        using var zero = Render(OverlappingRects, " opacity='0'");
        using var single = Render("<rect width='60' height='40' fill='red'/>", " opacity='0.5'");

        // Assert
        AssertColorAt(half[20, 20], 255, 0, 0, 128);
        AssertColorAt(half[50, 20], 0, 0, 255, 128);
        AssertColorAt(half[80, 20], 0, 0, 255, 128);
        Assert.Equal(Blue, one[50, 20]);
        Assert.False(HasInk(zero, 0, 100));
        AssertColorAt(single[20, 20], 255, 0, 0, 128);
    }

    /// <summary>Proves the <c>style</c> and the style sheet reach the root as well: the opacity is a group in each.</summary>
    [Fact]
    public void Conformance_RootEffects_OpacityFromStyleAndStyleSheetIsAGroupToo()
    {
        // Arrange / Act
        using var style = Render(OverlappingRects, " style='opacity:0.5'");
        using var sheet = Render("<style>svg { opacity: 0.5 }</style>" + OverlappingRects);

        // Assert: the same group, and the overlap hides the red behind it
        AssertColorAt(style[50, 20], 0, 0, 255, 128);
        AssertColorAt(sheet[50, 20], 0, 0, 255, 128);
    }

    /// <summary>Proves the <c>clip-path</c>, the <c>mask</c>, and the <c>filter</c> of the root apply to its content.</summary>
    [Fact]
    public void Conformance_RootEffects_ClipPathMaskAndFilterOfTheRootApply()
    {
        // Arrange: a red page cut to the left half by a clip path, by a mask, and a square moved by a filter
        const string Page = "<rect width='100' height='100' fill='red'/>";
        using var clipped = Render("<clipPath id='c'><rect width='50' height='100'/></clipPath>" + Page, " clip-path='url(#c)'");
        using var masked = Render(
            "<mask id='m' maskUnits='userSpaceOnUse' x='0' y='0' width='100' height='100'><rect width='50' height='100' fill='white'/></mask>" + Page,
            " mask='url(#m)'");
        using var moved = Render(Offset + Square(string.Empty), " filter='url(#f)'");

        // Assert
        Assert.Equal(Red, clipped[25, 50]);
        Assert.Equal(Clear, clipped[75, 50]);
        Assert.Equal(Red, masked[25, 50]);
        Assert.Equal(Clear, masked[75, 50]);
        Assert.Equal(Clear, moved[40, 50]);
        Assert.Equal(Red, moved[80, 50]);
    }

    /// <summary>
    ///     Proves the layer of an opacity group covers an <c>image</c>: the picture, far from the other child, is composited
    ///     with the group at half alpha and is not cut off by a layer that was sized from the other child alone.
    /// </summary>
    [Fact]
    public void Conformance_GroupOpacity_TheLayerCoversAnImage()
    {
        // Arrange: a square at the top left, and a picture of four quadrants at the top right, in a half-transparent group
        var body = $"<g opacity='0.5'><image href='{PngData}' x='50' y='0' width='40' height='40' preserveAspectRatio='none'/>" +
                   "<rect width='20' height='20' fill='lime'/></g>";

        // Act
        using var surface = Render(body);

        // Assert: the picture is there in each of its quadrants, and so is the square
        AssertColorAt(surface[10, 10], 0, 255, 0, 128);
        Assert.InRange(surface[55, 5].A, 126, 130);
        Assert.InRange(surface[85, 5].A, 126, 130);
        Assert.InRange(surface[55, 35].A, 126, 130);
    }

    /// <summary>Proves a group whose only other children cannot paint (a definition, a hidden element, a dangling use) is not a layer.</summary>
    [Fact]
    public void Conformance_GroupOpacity_ChildrenThatCannotPaintMakeNoLayer()
    {
        // Arrange / Act: nothing but one rect can paint in the group, whose opacity then folds into it
        using var group = Render(
            "<g opacity='0.5'><defs><rect id='d' width='5' height='5'/></defs><rect display='none' width='99' height='99'/>" +
            "<rect visibility='hidden' width='99' height='99'/><use href='#missing'/><g/><rect width='60' height='40' fill='red'/></g>");
        using var shape = Render("<rect width='60' height='40' fill='red' opacity='0.5'/>");

        // Assert: the very pixels of the rect at the opacity
        Assert.True(ModelRendererTestSupport.SamePixels(group, shape));
    }

    /// <summary>
    ///     Proves the layer of a group is not cut where a stroke reaches beyond its outline: the tip of a miter join, and the
    ///     corner of a square cap, are inside the layer.
    /// </summary>
    [Fact]
    public void Conformance_GroupOpacity_TheLayerCoversAMiterTipAndASquareCap()
    {
        // Arrange: a sharp corner at (50, 20) whose miter tip reaches to y of 11.7, and a diagonal line with square caps
        const string Body =
            "<g opacity='0.5'><polyline points='20,60 50,20 80,60' fill='none' stroke='blue' stroke-width='10' stroke-miterlimit='10'/>" +
            "<line x1='10' y1='90' x2='30' y2='70' stroke='red' stroke-width='10' stroke-linecap='square'/></g>";

        // Act
        using var surface = Render(Body);

        // Assert: the tip (Chromium paints it too), and the corner of the square cap past the end of the line: the cap reaches
        // 5 beyond the end (10, 90) and 5 to each side, so (10, 95) is inside it, below the box of the outline and its half width
        AssertColorAt(surface[50, 14], 0, 0, 255, 128);
        AssertColorAt(surface[10, 95], 255, 0, 0, 128);
    }
}
