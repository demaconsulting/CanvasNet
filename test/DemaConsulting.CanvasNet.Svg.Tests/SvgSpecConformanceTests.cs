using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;

namespace DemaConsulting.CanvasNet.Svg.Tests;

/// <summary>
///     Spec-conformance tests of the one SVG renderer: each test renders a small document through the public API and checks
///     pixels that follow from the specification (SVG 2, CSS Cascade 4, CSS Values 4, CSS Color 4, CSS Masking 1, Filter
///     Effects 1, the URL Standard) and from what Chromium and Firefox do, never from what the retired element renderer did.
/// </summary>
/// <remarks>
///     The rows of the compliance table in the verification document of the Svg package name these tests.
/// </remarks>
public partial class SvgSpecConformanceTests
{
    /// <summary>The standard 100 by 100 root that the documents of these tests use.</summary>
    private const string Root = "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 100 100'";

    /// <summary>Opaque red.</summary>
    private static readonly Rgba32 Red = new(255, 0, 0, 255);

    /// <summary>Opaque blue.</summary>
    private static readonly Rgba32 Blue = new(0, 0, 255, 255);

    /// <summary>Opaque lime.</summary>
    private static readonly Rgba32 Lime = new(0, 255, 0, 255);

    /// <summary>Opaque black.</summary>
    private static readonly Rgba32 Black = new(0, 0, 0, 255);

    /// <summary>The fully transparent pixel.</summary>
    private static readonly Rgba32 Clear = new(0, 0, 0, 0);

    /// <summary>A 4 by 4 pixel PNG as a data URI, used to check how an <c>href</c> is parsed.</summary>
    private const string PngData = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAYAAACp8Z5+AAAAHUlEQVR42mP4z8DwH4SRIJoAlA8EDGCMIgDkMAAAXh4g4JEMckAAAAAASUVORK5CYII=";

    /// <summary>Renders a document body inside the standard root at 100 by 100 pixels.</summary>
    /// <param name="body">The markup inside the root.</param>
    /// <param name="rootAttributes">Extra attributes of the root element, with a leading space.</param>
    /// <returns>The surface.</returns>
    private static Surface Render(string body, string rootAttributes = "")
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes($"{Root}{rootAttributes}>{body}</svg>"));
        return SvgCodec.Load(stream, 100, 100, fonts: null, new SvgLoadOptions { UseSystemFonts = false });
    }

    /// <summary>Proves <c>clip-rule</c> is inherited (CSS Masking 1): a clip path that sets it clips its children with it.</summary>
    [Fact]
    public void Conformance_ClipRule_IsInheritedFromTheClipPath()
    {
        // Arrange: a ring path (two squares wound the same way) whose own clip-rule is unset; the clipPath says evenodd
        const string Ring = "<path d='M10 10H90V90H10Z M30 30H70V70H30Z'/>";
        var evenOdd = $"<clipPath id='c' clip-rule='evenodd'>{Ring}</clipPath><rect width='100' height='100' fill='red' clip-path='url(#c)'/>";
        var nonZero = $"<clipPath id='c'>{Ring}</clipPath><rect width='100' height='100' fill='red' clip-path='url(#c)'/>";

        // Act
        using var hole = Render(evenOdd);
        using var solid = Render(nonZero);

        // Assert: evenodd leaves the inner square out; the initial nonzero fills it (both squares wind the same way)
        Assert.Equal(Red, hole[20, 20]);
        Assert.Equal(Clear, hole[50, 50]);
        Assert.Equal(Red, solid[50, 50]);
    }

    /// <summary>Proves a marker <c>orient</c> accepts an <c>&lt;angle&gt;</c> with every unit (SVG 2, 11.6.2).</summary>
    /// <param name="orient">The orientation; each is a quarter turn.</param>
    [Theory]
    [InlineData("90")]
    [InlineData("90deg")]
    [InlineData("0.25turn")]
    [InlineData("100grad")]
    [InlineData("1.5707964rad")]
    [InlineData("0.25TURN")]
    public void Conformance_MarkerOrient_AcceptsAngleUnits(string orient)
    {
        // Arrange: a 8 by 2 bar that points right from the vertex; a quarter turn points it down
        var body = $"<marker id='m' markerUnits='userSpaceOnUse' markerWidth='20' markerHeight='20' refX='0' refY='0' orient='{orient}' overflow='visible'>" +
                   "<rect x='0' y='-1' width='8' height='2' fill='blue'/></marker>" +
                   "<path d='M50 20 L50 20' stroke='none' marker-start='url(#m)'/>";

        // Act
        using var surface = Render(body);

        // Assert: the bar runs down from (50, 20), not right
        Assert.Equal(Blue, surface[50, 24]);
        Assert.Equal(Clear, surface[54, 20]);
    }

    /// <summary>Proves an image <c>href</c> is a URL parsed per the URL Standard: surrounding C0 controls and spaces and embedded tabs and newlines are removed.</summary>
    [Fact]
    public void Conformance_ImageHref_IsStrippedPerTheUrlStandard()
    {
        // Arrange
        string Image(string href) => $"<image href=\"{href}\" width='100' height='100' preserveAspectRatio='none'/>";

        // Act
        using var plain = Render(Image(PngData));
        using var padded = Render(Image("\t " + PngData + " \n"));
        using var split = Render(Image(PngData.Insert(40, "\n\t").Insert(70, "\r")));

        // Assert: the picture is drawn, and the padded and split forms are the same picture
        Assert.NotEqual(Clear, plain[50, 50]);
        Assert.Equal(plain[50, 50], padded[50, 50]);
        Assert.Equal(plain[10, 10], padded[10, 10]);
        Assert.Equal(plain[50, 50], split[50, 50]);
    }

    /// <summary>Proves <c>currentColor</c> in <c>fill</c> and <c>stroke</c> is the <c>color</c> of the painted element (CSS Color 4).</summary>
    [Fact]
    public void Conformance_CurrentColor_IsTheColorOfThePaintedElement()
    {
        // Arrange: the keyword is inherited as itself and resolves against each element's own color
        var body = "<g fill='currentColor' stroke='currentcolor' color='red'>" +
                   "<rect width='20' height='20' stroke-width='4'/>" +
                   "<rect x='40' width='20' height='20' color='blue' stroke-width='4'/></g>" +
                   "<rect y='50' width='20' height='20' fill='currentColor'/>" +
                   "<rect x='40' y='50' width='20' height='20' fill='url(#missing) currentColor'/>" +
                   "<rect x='70' y='50' width='20' height='20' style='fill: currentColor; color: lime'/>";

        // Act
        using var surface = Render(body);

        // Assert: inherited red, the element's own blue, the initial color black, the fallback, and a style declaration
        Assert.Equal(Red, surface[10, 10]);
        Assert.Equal(Blue, surface[50, 10]);
        Assert.Equal(Black, surface[10, 60]);
        Assert.Equal(Black, surface[50, 60]);
        Assert.Equal(Lime, surface[80, 60]);
    }

    /// <summary>Proves <c>currentColor</c> in the content of a <c>use</c> resolves against the <c>color</c> inherited from the <c>use</c> (SVG 2, Structure: the instance inherits from its use).</summary>
    [Fact]
    public void Conformance_CurrentColor_InAUseInstance_UsesTheColorInheritedThroughTheUse()
    {
        // Arrange
        const string Body = "<defs><rect id='r' width='20' height='20' fill='currentColor'/></defs>" +
                            "<use href='#r' color='lime'/><use href='#r' x='40' color='red'/>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Lime, surface[10, 10]);
        Assert.Equal(Red, surface[50, 10]);
    }

    /// <summary>
    ///     Proves <c>currentColor</c> in a gradient stop, a filter flood, and marker content takes the <c>color</c> of that
    ///     content's own place in the document, not the color of the element that references it (SVG 2, Paint Servers).
    /// </summary>
    [Fact]
    public void Conformance_CurrentColor_InReferencedContent_UsesTheContentsOwnAncestors()
    {
        // Arrange: each reference is made from an element whose own color is red
        const string Body = "<defs>" +
                            "<linearGradient id='g' color='lime'><stop offset='0' stop-color='currentColor'/><stop offset='1' stop-color='currentColor'/></linearGradient>" +
                            "<filter id='f' color='lime' x='0' y='0' width='1' height='1'><feFlood flood-color='currentColor'/></filter>" +
                            "<g color='lime'><marker id='m' markerUnits='userSpaceOnUse' markerWidth='20' markerHeight='20' overflow='visible'><rect width='6' height='6' stroke='none' fill='currentColor'/></marker></g>" +
                            "</defs>" +
                            "<rect width='20' height='20' fill='url(#g)' color='red'/>" +
                            "<rect x='40' width='20' height='20' filter='url(#f)' color='red'/>" +
                            "<path d='M10 60 L10 60' marker-start='url(#m)' color='red'/>";

        // Act
        using var surface = Render(Body);

        // Assert: all three are lime, none red
        Assert.Equal(Lime, surface[10, 10]);
        Assert.Equal(Lime, surface[50, 10]);
        Assert.Equal(Lime, surface[13, 63]);
    }

    /// <summary><c>color: currentColor</c> is <c>inherit</c> (CSS Color 4), and an invalid <c>color</c> is ignored.</summary>
    [Fact]
    public void Conformance_ColorProperty_CurrentColorInheritsAndInvalidIsIgnored()
    {
        // Arrange
        const string Body = "<g color='red'><rect width='20' height='20' fill='currentColor' color='currentColor'/>" +
                            "<rect x='40' width='20' height='20' fill='currentColor' color='not-a-color'/></g>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Red, surface[10, 10]);
        Assert.Equal(Red, surface[50, 10]);
    }

    /// <summary>Proves <c>display: none</c> removes an element and its descendants, however the value is written, and is not undone by a descendant.</summary>
    [Fact]
    public void Conformance_Display_NoneRemovesTheSubtree()
    {
        // Arrange
        const string Body = "<rect width='20' height='20' fill='red' display='none'/>" +
                            "<g display='NONE'><rect x='30' width='20' height='20' fill='red' display='inline'/></g>" +
                            "<rect x='60' width='20' height='20' fill='red' style='display: none'/>" +
                            "<rect y='30' width='20' height='20' fill='blue' display='inline'/>" +
                            "<rect x='30' y='30' width='20' height='20' fill='lime' display='block'/>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Clear, surface[10, 10]);
        Assert.Equal(Clear, surface[40, 10]);
        Assert.Equal(Clear, surface[70, 10]);
        Assert.Equal(Blue, surface[10, 40]);
        Assert.Equal(Lime, surface[40, 40]);
    }

    /// <summary>Proves a <c>use</c> of an element with <c>display: none</c> draws nothing, and a hidden <c>use</c> hides its instance.</summary>
    [Fact]
    public void Conformance_Display_NoneOnAReferencedElementOrItsUse_DrawsNothing()
    {
        // Arrange
        const string Body = "<defs><rect id='a' width='20' height='20' fill='red' display='none'/><rect id='b' width='20' height='20' fill='red'/></defs>" +
                            "<use href='#a'/><use href='#b' x='40' display='none'/><use href='#b' y='40'/>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Clear, surface[10, 10]);
        Assert.Equal(Clear, surface[50, 10]);
        Assert.Equal(Red, surface[10, 50]);
    }

    /// <summary>Proves a clip path child with <c>display: none</c> contributes no clip shape (SVG 2, Masking).</summary>
    [Fact]
    public void Conformance_Display_NoneOnAClipPathChild_ContributesNothing()
    {
        // Arrange
        const string Body = "<clipPath id='c'><rect width='50' height='100' display='none'/><rect x='50' width='50' height='100'/></clipPath>" +
                            "<rect width='100' height='100' fill='red' clip-path='url(#c)'/>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Clear, surface[20, 50]);
        Assert.Equal(Red, surface[80, 50]);
    }

    /// <summary><c>line-height</c> is not a presentation attribute (SVG 2, Styling): only a style sheet or the <c>style</c> attribute sets it.</summary>
    [Fact]
    public void Conformance_LineHeight_IsNotAPresentationAttribute()
    {
        // Arrange: 1lh is the line height; normal is 1.2em = 19.2px at the initial font size 16px
        static ImageInfo Info(string attributes)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes($"<svg xmlns='http://www.w3.org/2000/svg' width='1lh' height='1lh' {attributes}/>"));
            return SvgCodec.GetInfo(stream);
        }

        // Act / Assert
        Assert.Equal(19, Info("line-height='5'").Width);
        Assert.Equal(80, Info("style='line-height: 5'").Width);
    }

    /// <summary>Proves a marker's <c>overflow: inherit</c> takes the computed <c>overflow</c> of its parent (CSS Cascade 4, 7.3).</summary>
    [Fact]
    public void Conformance_MarkerOverflowInherit_TakesTheParentsComputedValue()
    {
        // Arrange: the marker viewport is 2 by 2, the content a 10 by 10 square; a plain parent computes visible, a parent
        // that sets hidden computes hidden
        static string Doc(string parentAttributes) =>
            $"<g {parentAttributes}><marker id='m' markerUnits='userSpaceOnUse' markerWidth='2' markerHeight='2' overflow='inherit'><rect width='10' height='10' fill='blue'/></marker></g>" +
            "<path d='M40 40 L40 40' marker-start='url(#m)'/>";

        // Act
        using var visible = Render(Doc(string.Empty));
        using var hidden = Render(Doc("overflow='hidden'"));

        // Assert: the square shows past the 2 by 2 viewport only when the parent computes visible
        Assert.Equal(Blue, visible[46, 46]);
        Assert.Equal(Clear, hidden[46, 46]);
        Assert.Equal(Blue, hidden[41, 41]);
    }

    /// <summary>Proves a paint that names another document never resolves, so its fallback is used (SVG 2, Painting).</summary>
    [Fact]
    public void Conformance_PaintServerInAnotherDocument_UsesTheFallbackAndOtherwiseNothing()
    {
        // Arrange
        const string Body = "<rect width='20' height='20' fill='url(other.svg#g) orange'/>" +
                            "<rect x='30' width='20' height='20' fill='url(other.svg#g)'/>" +
                            "<rect x='60' width='20' height='20' fill='url(\"other.svg#g\") lime'/>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(new Rgba32(255, 165, 0, 255), surface[10, 10]);
        Assert.Equal(Clear, surface[40, 10]);
        Assert.Equal(Lime, surface[70, 10]);
    }

    /// <summary>Proves keywords and function names match ASCII case-insensitively (CSS Values 4, Keywords).</summary>
    [Fact]
    public void Conformance_Keywords_AreAsciiCaseInsensitive()
    {
        // Arrange: evenodd leaves the inner square empty; a calc() and the unit are written in capitals
        const string Body = "<path d='M10 10H90V90H10Z M30 30H70V70H30Z' fill='red' fill-rule='EVENODD'/>" +
                            "<rect x='CALC(1PX + 1PX)' y='0' width='4' height='4' rx='AUTO' fill='blue'/>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Clear, surface[50, 50]);
        Assert.Equal(Red, surface[20, 20]);
        Assert.Equal(Blue, surface[3, 1]);
    }

    /// <summary>Proves the CSS-wide <c>initial</c> gives the property's own initial value, not the inherited one (CSS Cascade 4, 7.3).</summary>
    [Fact]
    public void Conformance_Initial_GivesTheInitialValueOfTheProperty()
    {
        // Arrange: the group asks for evenodd; the path says initial, which is nonzero, so the inner square is filled
        const string Body = "<g fill-rule='evenodd'><path d='M10 10H90V90H10Z M30 30H70V70H30Z' fill='red' fill-rule='initial'/></g>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Red, surface[50, 50]);
    }

    /// <summary>Proves marker, pattern, and mask content inherit from their own ancestors in the document, not from the referencing element (SVG 2, Markers and Paint Servers).</summary>
    [Fact]
    public void Conformance_ReferencedContent_InheritsFromItsOwnAncestors()
    {
        // Arrange: the root sets lime; the referencing shapes set red, which the content must not take. The pattern also
        // sets a fill of its own, which its children inherit
        const string Body = "<defs><marker id='m' markerUnits='userSpaceOnUse' markerWidth='20' markerHeight='20' overflow='visible'><rect width='6' height='6' stroke='none'/></marker>" +
                            "<pattern id='p' width='20' height='20' patternUnits='userSpaceOnUse' fill='blue'><rect width='20' height='20'/></pattern></defs>" +
                            "<path d='M10 60 L10 60' fill='red' marker-start='url(#m)'/>" +
                            "<rect width='20' height='20' fill='url(#p)'/>";

        // Act
        using var surface = Render(Body, " fill='lime'");

        // Assert
        Assert.Equal(Lime, surface[13, 63]);
        Assert.Equal(Blue, surface[10, 10]);
    }

    /// <summary>Proves the CSS <c>display</c> values other than <c>none</c> and an invalid value both render the element.</summary>
    [Fact]
    public void Conformance_Display_InvalidValueIsIgnored()
    {
        // Arrange
        const string Body = "<rect width='20' height='20' fill='red' display='bogus'/>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Red, surface[10, 10]);
    }

    /// <summary>
    ///     Proves <c>display: none</c> on an ancestor of the element a <c>use</c> references does not stop the use from
    ///     drawing it (SVG 2, Rendering Model 3.2.4): the instance is a shadow clone of the element alone, as a sprite sheet
    ///     in a hidden group, <c>defs</c>, or <c>symbol</c> relies on.
    /// </summary>
    [Fact]
    public void Conformance_Display_NoneOnAnAncestorOfTheTarget_StillDrawsThroughUse()
    {
        // Arrange: a hidden group, a hidden defs, and a hidden group around a symbol
        const string Body = "<g display='none'><rect id='r' width='20' height='20' fill='red'/></g>" +
                            "<defs display='none'><rect id='d' width='20' height='20' fill='lime'/></defs>" +
                            "<g style='display:none'><symbol id='s'><rect width='20' height='20' fill='blue'/></symbol></g>" +
                            "<use href='#r' x='40'/><use href='#d' y='40'/><use href='#s' x='40' y='40'/>";

        // Act
        using var surface = Render(Body);

        // Assert: nothing in place, each instance where its use puts it
        Assert.Equal(Clear, surface[10, 10]);
        Assert.Equal(Red, surface[50, 10]);
        Assert.Equal(Lime, surface[10, 50]);
        Assert.Equal(Blue, surface[50, 50]);
    }

    /// <summary>
    ///     Proves the <c>display</c> property does not apply to a <c>symbol</c> (SVG 2, Structure 5.9): a symbol that says
    ///     <c>display: none</c> still draws through a <c>use</c>, whose instance always computes to <c>inline</c>.
    /// </summary>
    [Fact]
    public void Conformance_Display_NoneOnASymbol_StillDrawsThroughUse()
    {
        // Arrange
        const string Body = "<defs><symbol id='s' display='none'><rect width='20' height='20' fill='blue'/></symbol></defs>" +
                            "<use href='#s' x='40'/>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Clear, surface[10, 10]);
        Assert.Equal(Blue, surface[50, 10]);
    }

    /// <summary>Proves a <c>use</c> inside an element with <c>display: none</c> draws nothing, as the use is not rendered.</summary>
    [Fact]
    public void Conformance_Display_NoneOnAnAncestorOfTheUse_DrawsNothing()
    {
        // Arrange
        const string Body = "<defs><rect id='r' width='20' height='20' fill='red'/></defs>" +
                            "<g display='none'><use href='#r'/></g><use href='#r' x='40'/>";

        // Act
        using var surface = Render(Body);

        // Assert
        Assert.Equal(Clear, surface[10, 10]);
        Assert.Equal(Red, surface[50, 10]);
    }

    /// <summary>
    ///     Proves <c>display: none</c> on a <c>mask</c>, <c>clipPath</c>, <c>pattern</c>, or <c>marker</c>, or on an ancestor of
    ///     one, does not alter the effect, while <c>display: none</c> on content child of it excludes that child (SVG 2,
    ///     Rendering Model 3.2.4).
    /// </summary>
    [Fact]
    public void Conformance_Display_NoneOnAnEffectElementOrAncestor_DoesNotAlterTheEffect_ButHidesItsContent()
    {
        // Arrange: each effect sits in a hidden group and is hidden itself, and has one visible and one hidden child
        const string Body =
            "<g display='none'>" +
            "<clipPath id='c' display='none'><rect width='20' height='20'/><rect x='20' width='20' height='20' display='none'/></clipPath>" +
            "<mask id='k' display='none' maskUnits='userSpaceOnUse' x='0' y='0' width='100' height='100'>" +
            "<rect y='40' width='20' height='20' fill='white'/><rect x='20' y='40' width='20' height='20' fill='white' display='none'/></mask>" +
            "<pattern id='p' display='none' patternUnits='userSpaceOnUse' width='20' height='20'>" +
            "<rect width='10' height='10' fill='blue'/><rect x='10' width='10' height='10' fill='red' display='none'/></pattern>" +
            "<marker id='m' display='none' markerUnits='userSpaceOnUse' markerWidth='20' markerHeight='20'>" +
            "<rect width='10' height='10' fill='lime'/><rect x='10' width='10' height='10' fill='red' display='none'/></marker>" +
            "</g>" +
            "<rect width='40' height='20' fill='red' clip-path='url(#c)'/>" +
            "<rect width='100' height='100' fill='red' mask='url(#k)'/>" +
            "<rect x='60' width='20' height='20' fill='url(#p)'/>" +
            "<path d='M60 60 L80 60' stroke='none' marker-start='url(#m)'/>";

        // Act
        using var surface = Render(Body);

        // Assert: the clip keeps its visible child only, the mask likewise, the pattern tiles, the marker draws
        Assert.Equal(Red, surface[10, 10]);
        Assert.Equal(Clear, surface[30, 10]);
        Assert.Equal(Red, surface[10, 50]);
        Assert.Equal(Clear, surface[30, 50]);
        Assert.Equal(Blue, surface[65, 5]);
        Assert.Equal(Clear, surface[75, 5]);
        Assert.Equal(Lime, surface[65, 65]);
        Assert.Equal(Clear, surface[75, 65]);
    }

    /// <summary>
    ///     Proves the stops a gradient takes through <c>href</c> are children of the referencing gradient, the host of the
    ///     shadow tree (SVG 2, Paint Servers 14.1.1): <c>currentColor</c> and <c>inherit</c> resolve from that gradient and
    ///     its ancestors, not from the gradient the stops are written in.
    /// </summary>
    [Fact]
    public void Conformance_GradientStopsThroughHref_InheritFromTheReferencingGradient()
    {
        // Arrange: stops that say currentColor or inherit, written in a gradient with other colors than the hosts; the
        // defs around the gradients has the color lime, which a host that names none inherits
        const string Body =
            "<defs color='lime'>" +
            "<linearGradient id='t' color='red' stop-color='red'>" +
            "<stop offset='0' stop-color='currentColor'/><stop offset='1' stop-color='currentColor'/></linearGradient>" +
            "<linearGradient id='u' color='red' stop-color='red'>" +
            "<stop offset='0' stop-color='inherit'/><stop offset='1' stop-color='inherit'/></linearGradient>" +
            "<linearGradient id='own' href='#t'/>" +
            "<linearGradient id='blue' href='#t' color='blue'/>" +
            "<linearGradient id='chain' href='#blue'/>" +
            "<linearGradient id='lime' href='#u' stop-color='lime'/>" +
            "</defs>" +
            "<rect width='20' height='20' fill='url(#own)'/>" +
            "<rect x='30' width='20' height='20' fill='url(#blue)'/>" +
            "<rect x='60' width='20' height='20' fill='url(#chain)' color='orange'/>" +
            "<rect y='30' width='20' height='20' fill='url(#t)'/>" +
            "<rect x='30' y='30' width='20' height='20' fill='url(#lime)'/>";

        // Act
        using var surface = Render(Body);

        // Assert: a host that names no color inherits the lime of its defs, and the template's red is nobody's; the host
        // that names blue gives it to the stops it takes; the chain's host is the first gradient, not the one in between;
        // the template used on its own is red; stop-color: inherit takes the host's stop-color
        Assert.Equal(Lime, surface[10, 10]);
        Assert.Equal(Blue, surface[40, 10]);
        Assert.Equal(Lime, surface[70, 10]);
        Assert.Equal(Red, surface[10, 40]);
        Assert.Equal(Lime, surface[40, 40]);
    }

    /// <summary>
    ///     Proves the children a pattern takes through <c>href</c> inherit from the referencing pattern (SVG 2, Paint Servers
    ///     14.1.1): <c>currentColor</c> and an inherited <c>fill</c> come from that pattern and its ancestors.
    /// </summary>
    [Fact]
    public void Conformance_PatternChildrenThroughHref_InheritFromTheReferencingPattern()
    {
        // Arrange: the template's children use currentColor and an inherited fill, and the template has its own colors
        const string Body =
            "<defs>" +
            "<pattern id='t' color='red' fill='red' patternUnits='userSpaceOnUse' width='20' height='20'>" +
            "<rect width='10' height='20' fill='currentColor'/><rect x='10' width='10' height='20'/></pattern>" +
            "<pattern id='host' href='#t' color='blue' fill='lime' patternUnits='userSpaceOnUse' width='20' height='20'/>" +
            "<pattern id='chain' href='#host' color='orange' patternUnits='userSpaceOnUse' width='20' height='20'/>" +
            "</defs>" +
            "<rect width='20' height='20' fill='url(#host)'/>" +
            "<rect x='30' width='20' height='20' fill='url(#t)'/>" +
            "<rect x='60' width='20' height='20' fill='url(#chain)'/>";

        // Act
        using var surface = Render(Body);

        // Assert: through href the colors are the host's (blue for currentColor, lime for the inherited fill), and the
        // template used directly keeps its own (red for both); the first pattern of a chain is the host, however long
        // the chain is, so its own color (orange) and its inherited fill (black, as it names none) are the ones used
        Assert.Equal(Blue, surface[5, 10]);
        Assert.Equal(Lime, surface[15, 10]);
        Assert.Equal(Red, surface[35, 10]);
        Assert.Equal(Red, surface[45, 10]);
        Assert.Equal(new Rgba32(255, 165, 0, 255), surface[65, 10]);
        Assert.Equal(Black, surface[75, 10]);
    }

    /// <summary>
    ///     Proves <c>revert</c> and <c>revert-layer</c> discard the presentation attribute and every other author declaration
    ///     below them (CSS Cascade 4, 7.3.2): an inherited property takes the inherited value, one that is not inherited
    ///     the initial value, and <c>display</c> the user-agent value, which renders the element.
    /// </summary>
    [Theory]
    [InlineData("revert")]
    [InlineData("REVERT")]
    [InlineData("revert-layer")]
    public void Conformance_Revert_RollsBackToTheUserAgentValue(string keyword)
    {
        // Arrange: an inherited fill and fill-rule, and the opacity and display that are not inherited, all set by attribute
        var body =
            $"<g fill='lime' fill-rule='evenodd'>" +
            $"<path d='M10 10H90V90H10Z M30 30H70V70H30Z' fill='red' fill-rule='nonzero' style='fill:{keyword};fill-rule:{keyword}'/></g>" +
            $"<rect x='0' y='92' width='8' height='8' fill='blue' opacity='0' display='none' style='opacity:{keyword};display:{keyword}'/>";

        // Act
        using var surface = Render(body);

        // Assert: the fill is the group's lime and the rule is its evenodd, so the ring has a hole; the rect is drawn opaque
        Assert.Equal(Lime, surface[20, 50]);
        Assert.Equal(Clear, surface[50, 50]);
        Assert.Equal(Blue, surface[4, 96]);
    }

    /// <summary>Proves <c>overflow: revert</c> gives a marker its user-agent <c>hidden</c>, discarding the attribute's <c>visible</c>.</summary>
    [Fact]
    public void Conformance_Revert_OverflowOfAMarker_IsTheUserAgentHidden()
    {
        // Arrange: a 10 by 10 marker whose content is 30 by 30, once with overflow visible and once reverted to the UA value
        const string Body =
            "<marker id='v' markerUnits='userSpaceOnUse' markerWidth='10' markerHeight='10' overflow='visible'><rect width='30' height='30' fill='blue'/></marker>" +
            "<marker id='r' markerUnits='userSpaceOnUse' markerWidth='10' markerHeight='10' overflow='visible' style='overflow:revert'><rect width='30' height='30' fill='blue'/></marker>" +
            "<path d='M10 10 L20 10' stroke='none' marker-start='url(#v)'/>" +
            "<path d='M10 60 L20 60' stroke='none' marker-start='url(#r)'/>";

        // Act
        using var surface = Render(Body);

        // Assert: visible lets the content out of the 10 pixel box, the reverted value clips it
        Assert.Equal(Blue, surface[25, 25]);
        Assert.Equal(Blue, surface[15, 65]);
        Assert.Equal(Clear, surface[25, 75]);
    }
}
