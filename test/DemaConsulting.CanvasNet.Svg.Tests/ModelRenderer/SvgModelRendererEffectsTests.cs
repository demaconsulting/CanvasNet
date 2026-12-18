using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.ModelRenderer;
using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.Svg.Tests.ModelRenderer;

/// <summary>
///     Unit tests for the effects and resource areas of the SvgModelRenderer unit: patterns, clip paths, masks, markers,
///     images, and the nested <c>svg</c>, with the budgets and the faults that go with them.
/// </summary>
public class SvgModelRendererEffectsTests
{
    /// <summary>The SVG namespace declaration of an inline document.</summary>
    private const string Ns = "xmlns='http://www.w3.org/2000/svg'";

    /// <summary>A 4 by 4 PNG: red, green, blue, and yellow quadrants, the last pixel transparent.</summary>
    private const string Png4 = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAYAAACp8Z5+AAAAHUlEQVR42mP4z8DwH4SRIJoAlA8EDGCMIgDkMAAAXh4g4JEMckAAAAAASUVORK5CYII=";

    /// <summary>The red used in assertions.</summary>
    private static readonly Rgba32 Red = new(255, 0, 0, 255);

    /// <summary>The green used in assertions.</summary>
    private static readonly Rgba32 Green = new(0, 255, 0, 255);

    /// <summary>The blue used in assertions.</summary>
    private static readonly Rgba32 Blue = new(0, 0, 255, 255);

    /// <summary>The fully transparent pixel.</summary>
    private static readonly Rgba32 Clear = new(0, 0, 0, 0);

    /// <summary>Wraps a body in the standard 100 by 100 root.</summary>
    /// <param name="body">The markup inside the root.</param>
    /// <returns>The document text.</returns>
    private static string Std(string body) => $"<svg {Ns} viewBox='0 0 100 100'>{body}</svg>";

    /// <summary>Renders a document through the reader and the model renderer.</summary>
    /// <param name="svg">The document text.</param>
    /// <param name="options">The load options, or <see langword="null"/>.</param>
    /// <param name="diagnostics">The work counters, or <see langword="null"/>.</param>
    /// <param name="width">The raster width.</param>
    /// <param name="height">The raster height.</param>
    /// <returns>The surface.</returns>
    private static Surface RenderModel(string svg, SvgLoadOptions? options = null, SvgRenderSupport.RenderDiagnostics? diagnostics = null, int width = 100, int height = 100) =>
        ModelRendererTestSupport.Render(svg, options, diagnostics, width, height);

    /// <summary>Proves that the renderer rejects a document with an <see cref="InvalidDataException"/>, and returns the message.</summary>
    /// <param name="svg">The document text.</param>
    /// <returns>The message of the rejection.</returns>
    private static string AssertRejected(string svg) =>
        Assert.Throws<InvalidDataException>(() => RenderModel(svg)).Message;

    /// <summary>Proves the four work counters of a render.</summary>
    /// <param name="diagnostics">The counters of the render.</param>
    /// <param name="work">The expected work charged.</param>
    /// <param name="rejections">The expected budget rejections.</param>
    /// <param name="surfaces">The expected effect surfaces allocated.</param>
    /// <param name="pixels">The expected effect pixels allocated.</param>
    private static void AssertCounters(SvgRenderSupport.RenderDiagnostics diagnostics, long work, int rejections, int surfaces, long pixels)
    {
        Assert.Equal(work, diagnostics.WorkCharged);
        Assert.Equal(rejections, diagnostics.BudgetRejections);
        Assert.Equal(surfaces, diagnostics.EffectSurfacesAllocated);
        Assert.Equal(pixels, diagnostics.EffectPixelsAllocated);
    }

    /// <summary>Proves that a clip path clips to the union of its shapes, in user space and in bounding box units.</summary>
    [Fact]
    public void SvgModelRenderer_Render_ClipPath_ClipsToTheUnionOfItsShapes()
    {
        // Arrange: a full-size red rect clipped to a circle, and a blue one clipped by a fraction of its own box
        var svg = Std(
            "<defs><clipPath id='c'><circle cx='25' cy='25' r='20'/></clipPath>"
            + "<clipPath id='b' clipPathUnits='objectBoundingBox'><rect x='0.5' width='0.5' height='1'/></clipPath></defs>"
            + "<rect width='50' height='50' fill='red' clip-path='url(#c)'/>"
            + "<rect x='50' y='50' width='40' height='40' fill='blue' clip-path='url(#b)'/>");

        // Act
        using var surface = RenderModel(svg);

        // Assert: inside the circle and outside it, then the right half of the box only
        Assert.Equal(Red, surface[25, 25]);
        Assert.Equal(Clear, surface[2, 2]);
        Assert.Equal(Clear, surface[55, 70]);
        Assert.Equal(Blue, surface[85, 70]);
    }

    /// <summary>Proves that a clip path draws with its rect, circle, ellipse, polygon, polyline, and path children only.</summary>
    [Fact]
    public void SvgModelRenderer_Render_ClipPath_IgnoresLinesGroupsAndUses()
    {
        // Arrange: a clip made of a line, a group, and a use clips everything; a rect after a use still counts
        var svg = Std(
            "<defs><rect id='r' width='100' height='100'/>"
            + "<clipPath id='none'><line x2='100' y2='100'/><g><rect width='100' height='100'/></g><use href='#r'/></clipPath>"
            + "<clipPath id='some'><use href='#r'/><rect width='20' height='20'/></clipPath></defs>"
            + "<rect x='50' width='50' height='50' fill='red' clip-path='url(#none)'/>"
            + "<rect width='50' height='50' fill='blue' clip-path='url(#some)'/>");

        // Act
        using var surface = RenderModel(svg);

        // Assert: the first clip removes its rect entirely; the second leaves the part under its own rect child
        Assert.Equal(Clear, surface[75, 25]);
        Assert.Equal(Blue, surface[10, 10]);
        Assert.Equal(Clear, surface[30, 30]);
    }

    /// <summary>Proves that a mask scales the alpha of its element by the luminance of its content.</summary>
    [Fact]
    public void SvgModelRenderer_Render_Mask_ScalesAlphaByLuminance()
    {
        // Arrange: a mask that is white on the left half, black on the right half, and a gray half-tone strip
        var svg = Std(
            "<defs><mask id='m' maskUnits='userSpaceOnUse' x='0' y='0' width='100' height='100'>"
            + "<rect width='50' height='100' fill='white'/><rect x='50' width='50' height='50' fill='black'/>"
            + "<rect x='50' y='50' width='50' height='50' fill='white' fill-opacity='0.5'/></mask></defs>"
            + "<rect width='100' height='100' fill='red' mask='url(#m)'/>");

        // Act
        using var surface = RenderModel(svg);

        // Assert: opaque where white, clear where black, about half transparent where half-opaque white
        Assert.Equal(Red, surface[25, 25]);
        Assert.Equal(Clear, surface[75, 25]);
        Assert.InRange(surface[75, 75].A, 126, 129);
    }

    /// <summary>Proves that a pattern repeats its tile, and that its content is inherited through an href chain.</summary>
    [Fact]
    public void SvgModelRenderer_Render_Pattern_RepeatsTheTileAndInheritsContentThroughHref()
    {
        // Arrange: a 10 by 10 tile with a red 5 by 5 square, and a pattern that only supplies the size and takes the content
        var svg = Std(
            "<defs><pattern id='base'><rect width='5' height='5' fill='red'/></pattern>"
            + "<pattern id='p' width='10' height='10' patternUnits='userSpaceOnUse' href='#base'/></defs>"
            + "<rect width='100' height='100' fill='url(#p)'/>");

        // Act
        using var surface = RenderModel(svg);

        // Assert: the square repeats every 10 units and the rest of each tile is clear
        Assert.Equal(Red, surface[2, 2]);
        Assert.Equal(Red, surface[32, 52]);
        Assert.Equal(Clear, surface[7, 2]);
        Assert.Equal(Clear, surface[2, 7]);
    }

    /// <summary>Proves that a pattern in bounding box units on a box with no height paints its fallback color.</summary>
    [Fact]
    public void SvgModelRenderer_Render_PatternOnFlatBox_PaintsTheFallbackColor()
    {
        // Arrange: a horizontal line stroked with a bounding box pattern and a fallback color
        var svg = Std(
            "<defs><pattern id='p' width='0.2' height='0.2'><rect width='1' height='1' fill='blue'/></pattern></defs>"
            + "<line x1='10' y1='50' x2='90' y2='50' stroke='url(#p) red' stroke-width='10'/>");

        // Act
        using var surface = RenderModel(svg);

        // Assert
        Assert.Equal(Red, surface[50, 50]);
    }

    /// <summary>Proves that an end marker with an automatic orientation follows the line and that its size scales with the stroke.</summary>
    [Fact]
    public void SvgModelRenderer_Render_MarkerEnd_IsPlacedAndOrientedAtTheVertex()
    {
        // Arrange: a 4 by 2 bar anchored at its origin, on a horizontal and a vertical line, oriented automatically
        var svg = Std(
            "<defs><marker id='m' markerUnits='userSpaceOnUse' markerWidth='4' markerHeight='2' refX='0' refY='1' orient='auto' overflow='visible'>"
            + "<rect width='4' height='2' fill='red'/></marker></defs>"
            + "<line x1='10' y1='20' x2='50' y2='20' stroke='none' marker-end='url(#m)'/>"
            + "<line x1='80' y1='10' x2='80' y2='50' stroke='none' marker-end='url(#m)'/>");

        // Act
        using var surface = RenderModel(svg);

        // Assert: the bar extends along +x from the end of the first line and along +y from the end of the second
        Assert.Equal(Red, surface[52, 20]);
        Assert.Equal(Clear, surface[48, 20]);
        Assert.Equal(Red, surface[80, 52]);
        Assert.Equal(Clear, surface[84, 50]);
    }

    /// <summary>Proves that a marker clips its content to its viewport unless its overflow is visible.</summary>
    [Fact]
    public void SvgModelRenderer_Render_MarkerOverflow_ClipsUnlessVisible()
    {
        // Arrange: a 4 by 4 marker with a 12 by 12 square, once with the default overflow and once visible
        var hidden = Std(
            "<defs><marker id='m' markerUnits='userSpaceOnUse' markerWidth='4' markerHeight='4' refX='2' refY='2'><rect x='-4' y='-4' width='12' height='12' fill='red'/></marker></defs>"
            + "<line x1='20' y1='50' x2='80' y2='50' stroke='none' marker-end='url(#m)'/>");
        var visible = hidden.Replace("refY='2'>", "refY='2' overflow='visible'>", StringComparison.Ordinal);

        // Act
        using var clipped = RenderModel(hidden);
        using var unclipped = RenderModel(visible);

        // Assert: the square reaches 4 units beyond the viewport only when it is not clipped
        Assert.Equal(Red, clipped[81, 50]);
        Assert.Equal(Clear, clipped[85, 50]);
        Assert.Equal(Red, unclipped[85, 50]);
    }

    /// <summary>Proves that a marker without a preserveAspectRatio fits by a plain scale and one with it honors the requested fit.</summary>
    [Fact]
    public void SvgModelRenderer_Render_MarkerAspectRatio_ExplicitValueChangesTheFit()
    {
        // Arrange: a marker whose view box is wider than its box, once without the attribute and once asking to slice
        const string Marker = "<marker id='m' viewBox='0 0 10 5' markerUnits='userSpaceOnUse' refX='0' refY='0' markerWidth='20' markerHeight='20' overflow='visible'{0}>"
                              + "<rect width='10' height='5' fill='red'/></marker>";
        var omitted = Std("<defs>" + string.Format(System.Globalization.CultureInfo.InvariantCulture, Marker, string.Empty) + "</defs><line x1='10' y1='50' x2='80' y2='50' stroke='none' marker-end='url(#m)'/>");
        var sliced = omitted.Replace("overflow='visible'>", "overflow='visible' preserveAspectRatio='xMinYMin slice'>", StringComparison.Ordinal);

        // Act
        using var modelOmitted = RenderModel(omitted);
        using var modelSliced = RenderModel(sliced);

        // Assert: the scale is that of meet without the attribute and of slice with it, so the sliced marker is twice as large
        Assert.Equal(Red, modelOmitted[95, 55]);
        Assert.Equal(Clear, modelOmitted[95, 65]);
        Assert.Equal(Red, modelSliced[95, 65]);
    }

    /// <summary>Proves that a raster data URI is decoded and fitted into the placement, and that nothing external is loaded without a resolver.</summary>
    [Fact]
    public void SvgModelRenderer_Render_Image_DrawsDataUrisAndNothingElse()
    {
        // Arrange: the PNG at 40 by 40, a file reference, a fragment, and a data URI of the wrong kind
        var svg = Std(
            $"<image href='{Png4}' x='10' y='10' width='40' height='40'/>"
            + "<image href='pic.png' x='60' y='10' width='30' height='30'/><image href='#r' x='60' y='50' width='30' height='30'/>"
            + "<image href='data:image/svg+xml;base64,PHN2Zy8+' x='10' y='60' width='30' height='30'/><rect id='r' width='1' height='1' fill='none'/>");

        // Act
        using var surface = RenderModel(svg);

        // Assert: the four quadrants of the picture, and nothing from the references that are not decoded
        Assert.Equal(Red, surface[15, 15]);
        Assert.Equal(Green, surface[45, 15]);
        Assert.Equal(Blue, surface[15, 45]);
        Assert.Equal(Clear, surface[75, 25]);
        Assert.Equal(Clear, surface[75, 65]);
        Assert.Equal(Clear, surface[20, 70]);
    }

    /// <summary>Proves that the resolver is asked for the device size of the placement, and not for a reference that is not painted.</summary>
    [Fact]
    public void SvgModelRenderer_Render_ImageResolver_IsAskedForTheDeviceSize()
    {
        // Arrange: a placement scaled by 2, an unpainted one (no width), and a data URI, which never reaches the resolver
        var svg = Std(
            "<g transform='scale(2)'><image href='exact.png' width='20' height='10'/></g>"
            + $"<image href='exact.png' width='0' height='10'/><image href='{Png4}' width='10' height='10'/>");
        var modelResolver = new GoldenImageResolver();

        // Act
        using var model = RenderModel(svg, new SvgLoadOptions { ImageResolver = modelResolver });

        // Assert: one request at 40 by 20 pixels, and the picture it returned drawn one to one (its first band is red)
        Assert.Equal(["exact.png@40x20"], modelResolver.Requests);
        Assert.Equal(new Rgba32(220, 40, 40, 255), model[20, 2]);
    }

    /// <summary>Proves that a nested svg is drawn in its viewport and that an element inside it can also be used.</summary>
    [Fact]
    public void SvgModelRenderer_Render_NestedSvg_IsDrawnAndItsContentCanBeUsed()
    {
        // Arrange: a nested svg with a red rect, a use of that rect elsewhere, and a plain blue rect
        var svg = Std(
            "<svg x='0' y='0' width='50' height='50'><rect id='r' width='50' height='50' fill='red'/></svg>"
            + "<use href='#r' x='50' y='50'/><rect x='50' width='20' height='20' fill='blue'/>");

        // Act
        using var model = RenderModel(svg);

        // Assert: the nested content is drawn in place and through the use
        Assert.Equal(Red, model[25, 25]);
        Assert.Equal(Red, model[75, 75]);
        Assert.Equal(Blue, model[60, 10]);
        Assert.Equal(Clear, model[75, 25]);
    }

    /// <summary>Proves that a group with an opacity charges its layer to the effects budget, before it is allocated, as an effect does.</summary>
    [Fact]
    public void SvgModelRenderer_Render_OpacityGroup_ChargesItsLayerBeforeAllocating()
    {
        // Arrange: two overlapping rectangles in a half-transparent group, whose painted box is 100 by 40
        var svg = Std("<g opacity='0.5'><rect width='60' height='40' fill='red'/><rect x='40' width='60' height='40' fill='blue'/></g>");
        var diagnostics = new SvgRenderSupport.RenderDiagnostics();

        // Act
        using var model = RenderModel(svg, diagnostics: diagnostics);

        // Assert: one layer of the box, charged and allocated once
        AssertCounters(diagnostics, 4000, 0, 1, 4000);
        Assert.Equal(new Rgba32(0, 0, 255, 128), model[50, 20]);
    }

    /// <summary>
    ///     Proves that the layers of opacity groups are bounded by the effects budget: once it is spent a group is painted
    ///     directly with its opacity folded into its paints, and the counters record where that happened.
    /// </summary>
    [Fact]
    public void SvgModelRenderer_Render_ManyOpacityGroupsOnALargeRaster_DeclineTheEffectsBudgetAndStillPaint()
    {
        // Arrange: 90 groups that each cover an 800 by 800 raster (640,000 units a layer, 78 of which fit in 50,000,000)
        var groups = string.Concat(Enumerable.Repeat(
            "<g opacity='0.5'><rect width='100' height='100' fill='red'/><rect width='100' height='100' fill='blue'/></g>", 90));
        var diagnostics = new SvgRenderSupport.RenderDiagnostics();

        // Act
        using var model = RenderModel(Std(groups), diagnostics: diagnostics, width: 800, height: 800);

        // Assert: 78 layers were charged and allocated, 12 were declined, and the declined groups still painted
        AssertCounters(diagnostics, 49_920_000, 12, 78, 49_920_000);
        Assert.NotEqual(Clear, model[400, 400]);
    }

    /// <summary>Proves that nested svg elements nested deeply are all drawn, each in the viewport of its parent, and each is counted by the element budget.</summary>
    [Fact]
    public void SvgModelRenderer_Render_NestedSvgNestedFiftyDeep_IsDrawn()
    {
        // Arrange: fifty svg elements around a rect, each of the size of its parent
        var svg = Std(
            string.Concat(Enumerable.Repeat("<svg x='1' y='1' width='99' height='99'>", 50))
            + "<rect width='10' height='10' fill='red'/>"
            + string.Concat(Enumerable.Repeat("</svg>", 50)));

        // Act
        using var model = RenderModel(svg);

        // Assert: each svg moves its content by 1, so the rect is at 50 to 60 and inside every viewport
        Assert.Equal(Red, model[55, 55]);
        Assert.Equal(Clear, model[45, 45]);
    }

    /// <summary>
    ///     Proves that the elements a <c>use</c> fans out through nested svg elements are counted by the element budget:
    ///     twenty levels of two uses each are a million elements, which is rejected, not drawn.
    /// </summary>
    [Fact]
    public void SvgModelRenderer_Render_NestedSvgFanOutThroughUse_ExceedsTheElementBudget()
    {
        // Arrange: each level is an svg with two uses of the level below it
        var levels = new System.Text.StringBuilder("<svg id='s0' width='1' height='1'><rect width='1' height='1'/></svg>");
        for (var level = 1; level <= 20; level++)
        {
            levels.Append($"<svg id='s{level}' width='1' height='1'><use href='#s{level - 1}'/><use href='#s{level - 1}'/></svg>");
        }

        var svg = Std($"<defs>{levels}</defs><use href='#s20'/>");

        // Act
        var message = AssertRejected(svg);

        // Assert
        Assert.Contains("too many total rendered elements", message, StringComparison.Ordinal);
    }

    /// <summary>Proves that a group effect is measured by a bounds pre-pass whose geometry work is charged cumulatively.</summary>
    [Fact]
    public void SvgModelRenderer_Render_NestedClippedGroupsAroundLongPath_ExceedsPrePassGeometryBudget()
    {
        // Arrange: 90 nested clipped groups around a path of 25,000 characters, each level re-measuring it
        var path = "M0 0" + string.Concat(Enumerable.Repeat(" L1 1", 5000));
        var svg = Std(
            "<defs><clipPath id='c'><rect width='100' height='100'/></clipPath></defs>"
            + string.Concat(Enumerable.Repeat("<g clip-path='url(#c)'>", 90))
            + $"<path d='{path}' fill='none' stroke='black'/>"
            + string.Concat(Enumerable.Repeat("</g>", 90)));

        // Act
        var message = AssertRejected(svg);

        // Assert
        Assert.Contains("bounds pre-pass geometry-parsing work", message, StringComparison.Ordinal);
    }

    /// <summary>Proves that blank path data is charged to the bounds pre-pass by its length.</summary>
    [Fact]
    public void SvgModelRenderer_Render_NestedClippedGroupsAroundBlankPathData_ChargeItsLengthToThePrePass()
    {
        // Arrange: 90 nested clipped groups around a path whose d holds 25,000 blanks, which draws nothing but is charged
        // by its length at each level of the bounds pre-pass
        var svg = Std(
            "<defs><clipPath id='c'><rect width='100' height='100'/></clipPath></defs>"
            + string.Concat(Enumerable.Repeat("<g clip-path='url(#c)'>", 90))
            + $"<path d='{new string(' ', 25_000)}' fill='none' stroke='black'/>"
            + string.Concat(Enumerable.Repeat("</g>", 90)));

        // Act
        var message = AssertRejected(svg);

        // Assert: a limit message, not a silent success
        Assert.Contains("bounds pre-pass geometry-parsing work", message, StringComparison.Ordinal);
    }

    /// <summary>Proves that a pattern charges every surface it allocates to the shared budget before allocating.</summary>
    [Fact]
    public void SvgModelRenderer_Render_ManyMagnifiedPatternStrokes_ChargeEveryAllocatedSurfaceBeforeAllocating()
    {
        // Arrange: fourteen strokes of a magnified line painted with a pattern, each needing a tile and two region buffers
        var svg = Std(
            "<defs><pattern id='p' width='50' height='50' patternUnits='userSpaceOnUse'><rect width='25' height='25'/></pattern>"
            + "<line id='r' x2='100' y2='100' stroke='url(#p)' stroke-width='4'/></defs>"
            + string.Concat(Enumerable.Repeat("<use href='#r' transform='scale(20)'/>", 14)));
        var modelDiagnostics = new SvgRenderSupport.RenderDiagnostics();

        // Act
        using var model = RenderModel(svg, null, modelDiagnostics);

        // Assert: later applications are declined without allocating; every pixel allocated was charged first, and the
        // charges never exceed the 50,000,000 unit budget; the counters are the recorded ones
        Assert.True(modelDiagnostics.BudgetRejections > 0);
        AssertCounters(modelDiagnostics, 47_353_640, 9, 15, 47_353_640);
        Assert.Equal(modelDiagnostics.WorkCharged, modelDiagnostics.EffectPixelsAllocated);
        Assert.Equal(0, modelDiagnostics.EffectSurfacesAllocated % 3);
        Assert.InRange(modelDiagnostics.WorkCharged, 1, 50_000_000);
    }

    /// <summary>Proves that a chain of masks deeper than the element depth limit is rejected.</summary>
    [Fact]
    public void SvgModelRenderer_Render_MaskChainAndMarkerCycle_ExceedTheirDepthLimits()
    {
        // Arrange: 110 masks that use each other, and a marker whose content references the marker itself
        var masks = string.Concat(Enumerable.Range(0, 110).Select(i =>
            $"<mask id='m{i}'><rect width='100' height='100' fill='white'{(i < 109 ? $" mask='url(#m{i + 1})'" : string.Empty)}/></mask>"));
        var chain = Std($"<defs>{masks}</defs><rect width='100' height='100' mask='url(#m0)'/>");
        var cycle = Std("<defs><marker id='m' markerWidth='6' markerHeight='6'><path d='M0 0 L5 5' stroke='black' marker-end='url(#m)'/></marker></defs><path d='M10 10 L50 50' stroke='black' marker-end='url(#m)'/>");

        // Act / Assert: each document is rejected with the limit message
        Assert.Equal("SVG element nesting exceeds the supported depth.", AssertRejected(chain));
        Assert.Equal("Exceeded the maximum <marker> reference nesting depth.", AssertRejected(cycle));
    }

    /// <summary>Proves that the shared effects budget declines tolerantly and the work counters are the recorded ones.</summary>
    [Fact]
    public void SvgModelRenderer_Render_ManyClippedMagnifiedUses_DeclineTheEffectsBudget()
    {
        // Arrange: eight clipped uses of a line magnified by 20, each needing an offscreen region of about 6.5 million pixels,
        // which exceed the cumulative 50,000,000 units after the third
        var svg = Std(
            "<defs><clipPath id='c'><rect width='100' height='100'/></clipPath><line id='r' x2='100' y2='100' stroke='red'/></defs>"
            + string.Concat(Enumerable.Repeat("<use href='#r' clip-path='url(#c)' transform='scale(20)'/>", 8)));
        var modelDiagnostics = new SvgRenderSupport.RenderDiagnostics();

        // Act
        using var model = RenderModel(svg, null, modelDiagnostics);

        // Assert: some charges were declined, and the counters are the recorded ones
        Assert.True(modelDiagnostics.BudgetRejections > 0);
        AssertCounters(modelDiagnostics, 48_964_800, 2, 12, 48_964_800);
    }

    /// <summary>Proves that a deferred fault is thrown for a clip shape that draws and for the content of a mask, but not for a clip child that is ignored.</summary>
    [Fact]
    public void SvgModelRenderer_Render_FaultsInEffectContent_AreThrownOnlyWhereTheContentIsUsed()
    {
        // Arrange
        var ignoredChild = Std("<defs><clipPath id='c'><line x1='oops' x2='1'/><rect width='50' height='50'/></clipPath></defs><rect width='100' height='100' fill='red' clip-path='url(#c)'/>");
        var drawnChild = Std("<defs><clipPath id='c'><rect x='oops' width='1' height='1'/></clipPath></defs><rect width='100' height='100' clip-path='url(#c)'/>");
        var maskContent = Std("<defs><mask id='m'><rect x='oops' width='1' height='1'/></mask></defs><rect width='100' height='100' mask='url(#m)'/>");
        var unused = Std("<defs><clipPath id='c'><rect x='oops' width='1' height='1'/></clipPath><mask id='m'><rect x='oops' width='1' height='1'/></mask></defs><rect width='10' height='10' fill='red'/>");

        // Act
        using var surface = RenderModel(ignoredChild);
        using var unusedSurface = RenderModel(unused);

        // Assert: a line child of a clip is never read, a drawn child and mask content fault, and unused definitions never do
        Assert.Equal(Red, surface[25, 25]);
        Assert.Equal(Clear, surface[75, 75]);
        Assert.Equal(Red, unusedSurface[5, 5]);
        AssertRejected(drawnChild);
        AssertRejected(maskContent);
    }

    /// <summary>Proves that the marker, pattern, and mask content is never reported as a hand-drawn arrowhead and that a marked end is not a connector end.</summary>
    [Fact]
    public void SvgModelRenderer_Render_Hints_FollowMarkersAndExcludeEffectContent()
    {
        // Arrange: a connector with a marker at its end beside a hand-drawn head, and the same shapes inside a pattern
        const string Connector = "<line x1='10' y1='50' x2='70' y2='50' stroke='black' stroke-width='2'{0}/><polygon points='70,44 86,50 70,56' fill='black'/>";
        var marked = Std(
            "<defs><marker id='a' markerWidth='4' markerHeight='4'><circle cx='2' cy='2' r='1'/></marker></defs>"
            + string.Format(System.Globalization.CultureInfo.InvariantCulture, Connector, " marker-end='url(#a)'"));
        var unmarked = Std(string.Format(System.Globalization.CultureInfo.InvariantCulture, Connector, string.Empty));
        var inPattern = Std(
            "<defs><pattern id='p' width='100' height='100' patternUnits='userSpaceOnUse'>"
            + string.Format(System.Globalization.CultureInfo.InvariantCulture, Connector, string.Empty)
            + "</pattern></defs><rect width='100' height='100' fill='url(#p)'/>");

        // Act
        var markedHints = new List<SvgHint>();
        var unmarkedHints = new List<SvgHint>();
        var patternHints = new List<SvgHint>();
        using var markedSurface = RenderModel(marked, new SvgLoadOptions { HintHandler = markedHints.Add });
        using var unmarkedSurface = RenderModel(unmarked, new SvgLoadOptions { HintHandler = unmarkedHints.Add });
        using var patternSurface = RenderModel(inPattern, new SvgLoadOptions { HintHandler = patternHints.Add });

        // Assert: only the connector without a marker at its end reports a head
        Assert.Empty(markedHints);
        Assert.Single(unmarkedHints);
        Assert.Empty(patternHints);
    }

    /// <summary>Proves that opacity applies once to a clipped group, not to each of its children.</summary>
    [Fact]
    public void SvgModelRenderer_Render_ClippedGroupWithOpacity_AppliesTheOpacityOnce()
    {
        // Arrange: two overlapping opaque rects in a clipped group with half opacity
        var svg = Std(
            "<defs><clipPath id='c'><rect width='100' height='100'/></clipPath></defs>"
            + "<g clip-path='url(#c)' opacity='0.5'><rect width='60' height='60' fill='red'/><rect x='30' y='30' width='60' height='60' fill='red'/></g>");

        // Act
        using var surface = RenderModel(svg);

        // Assert: the overlap is as transparent as the rest, because the group is composited once
        Assert.Equal(surface[10, 10], surface[45, 45]);
        Assert.InRange(surface[10, 10].A, 126, 129);
    }
}
