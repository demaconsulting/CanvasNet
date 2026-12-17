using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.ModelRenderer;
using DemaConsulting.CanvasNet.Svg.Serialization;
using DemaConsulting.CanvasNet.Svg.Tests.Serialization;

namespace DemaConsulting.CanvasNet.Svg.Tests.ModelRenderer;

/// <summary>
///     Unit tests for the SvgModelRenderer unit: the pixels of each ported feature area, the render budgets and the
///     faults, the arrowhead hints, and the agreement of each with the element renderer.
/// </summary>
public class SvgModelRendererTests
{
    /// <summary>The SVG namespace declaration of an inline document.</summary>
    private const string Ns = "xmlns=\"http://www.w3.org/2000/svg\"";

    /// <summary>The red used in assertions.</summary>
    private static readonly Rgba32 Red = new(255, 0, 0, 255);

    /// <summary>The blue used in assertions.</summary>
    private static readonly Rgba32 Blue = new(0, 0, 255, 255);

    /// <summary>The fully transparent pixel.</summary>
    private static readonly Rgba32 Clear = new(0, 0, 0, 0);

    /// <summary>Renders a document through the reader and the model renderer.</summary>
    /// <param name="svg">The document text.</param>
    /// <param name="width">The raster width.</param>
    /// <param name="height">The raster height.</param>
    /// <returns>The surface.</returns>
    private static Surface RenderModel(string svg, int width = 100, int height = 100) =>
        SvgModelRenderer.Render(SvgReader.Read(svg), width, height);

    /// <summary>Renders a document through the element renderer.</summary>
    /// <param name="svg">The document text.</param>
    /// <param name="width">The raster width.</param>
    /// <param name="height">The raster height.</param>
    /// <returns>The surface.</returns>
    private static Surface RenderLegacy(string svg, int width = 100, int height = 100)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg));
        return SvgCodec.LoadWithElementWalkerForParityTests(stream, width, height, null, null);
    }

    /// <summary>Wraps a body in the standard 100 by 100 root.</summary>
    /// <param name="body">The markup inside the root.</param>
    /// <returns>The document text.</returns>
    private static string Std(string body) => $"<svg {Ns} viewBox=\"0 0 100 100\">{body}</svg>";

    /// <summary>Proves that two paths reject a document with an <see cref="InvalidDataException"/> of the same message.</summary>
    /// <param name="svg">The document text.</param>
    /// <returns>The shared message.</returns>
    private static string AssertBothThrowTheSame(string svg)
    {
        var legacy = Assert.Throws<InvalidDataException>(() => RenderLegacy(svg));
        var model = Assert.Throws<InvalidDataException>(() => RenderModel(svg));
        Assert.Equal(legacy.Message, model.Message);
        return model.Message;
    }

    /// <summary>Proves that shapes, fills, and strokes paint the expected colors and leave the rest transparent.</summary>
    [Fact]
    public void SvgModelRenderer_Render_ShapesDocument_PaintsExpectedColors()
    {
        // Arrange: a filled rect, a stroked-only circle, and a polygon, in the standard viewport
        var svg = Std(
            "<rect x=\"5\" y=\"5\" width=\"30\" height=\"30\" fill=\"red\"/>"
            + "<circle cx=\"70\" cy=\"20\" r=\"12\" fill=\"none\" stroke=\"blue\" stroke-width=\"6\"/>"
            + "<polygon points=\"10,60 40,60 25,90\" fill=\"#00ff00\"/>");

        // Act
        using var surface = RenderModel(svg);

        // Assert: the rect interior, the circle's stroke but not its hollow center, the polygon, and untouched space
        Assert.Equal(Red, surface[20, 20]);
        Assert.Equal(Blue, surface[70, 8]);
        Assert.Equal(Clear, surface[70, 20]);
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[25, 65]);
        Assert.Equal(Clear, surface[95, 95]);
    }

    /// <summary>Proves that the viewBox is fitted per preserveAspectRatio: meet letterboxes and slice crops.</summary>
    [Fact]
    public void SvgModelRenderer_Render_ViewBoxAspectRatio_MeetLetterboxesAndSliceCrops()
    {
        // Arrange: a square viewBox filled with red, rendered into a 40 by 20 raster
        var meet = $"<svg {Ns} viewBox=\"0 0 10 10\"><rect width=\"10\" height=\"10\" fill=\"red\"/></svg>";
        var slice = $"<svg {Ns} viewBox=\"0 0 10 10\" preserveAspectRatio=\"xMidYMid slice\"><rect width=\"10\" height=\"10\" fill=\"red\"/></svg>";

        // Act
        using var met = RenderModel(meet, 40, 20);
        using var sliced = RenderModel(slice, 40, 20);

        // Assert: meet centers a 20 by 20 square with transparent bars; slice fills the whole raster
        Assert.Equal(Clear, met[5, 10]);
        Assert.Equal(Red, met[20, 10]);
        Assert.Equal(Red, sliced[5, 10]);
        Assert.Equal(Red, sliced[35, 10]);
    }

    /// <summary>Proves that a use of a symbol establishes a viewport fitted to the symbol's viewBox.</summary>
    [Fact]
    public void SvgModelRenderer_Render_UseOfSymbol_FitsTheSymbolViewBox()
    {
        // Arrange: a 10 by 10 symbol drawn at 40 by 40 at (10,10)
        var svg = Std(
            "<defs><symbol id=\"s\" viewBox=\"0 0 10 10\"><rect width=\"10\" height=\"10\" fill=\"red\"/></symbol></defs>"
            + "<use href=\"#s\" x=\"10\" y=\"10\" width=\"40\" height=\"40\"/>");

        // Act
        using var surface = RenderModel(svg);

        // Assert: the symbol fills exactly the 40 by 40 box and nothing outside it
        Assert.Equal(Red, surface[12, 12]);
        Assert.Equal(Red, surface[48, 48]);
        Assert.Equal(Clear, surface[52, 52]);
        Assert.Equal(Clear, surface[5, 5]);
    }

    /// <summary>Proves that a linear gradient interpolates across the box and a missing reference paints its fallback.</summary>
    [Fact]
    public void SvgModelRenderer_Render_Gradients_InterpolateAndFallBack()
    {
        // Arrange: a red to blue gradient on a rect, and a reference to nothing with a green fallback
        var svg = Std(
            "<defs><linearGradient id=\"g\"><stop offset=\"0\" stop-color=\"red\"/><stop offset=\"1\" stop-color=\"blue\"/></linearGradient></defs>"
            + "<rect width=\"100\" height=\"50\" fill=\"url(#g)\"/>"
            + "<rect y=\"60\" width=\"100\" height=\"40\" fill=\"url(#missing) rgb(0,128,0)\"/>");

        // Act
        using var surface = RenderModel(svg);

        // Assert: red at the left edge, blue at the right, a mix between, and the fallback below
        Assert.True(surface[1, 25].R > 240 && surface[1, 25].B < 15);
        Assert.True(surface[98, 25].B > 240 && surface[98, 25].R < 15);
        Assert.InRange(surface[50, 25].R, 100, 160);
        Assert.Equal(new Rgba32(0, 128, 0, 255), surface[50, 80]);
    }

    /// <summary>Proves that opacity multiplies down the tree and folds into the paint.</summary>
    [Fact]
    public void SvgModelRenderer_Render_NestedOpacity_MultipliesIntoTheAlpha()
    {
        // Arrange: red at half group opacity and half fill opacity is a quarter opaque
        var svg = Std("<g opacity=\"0.5\"><rect width=\"100\" height=\"100\" fill=\"red\" fill-opacity=\"0.5\"/></g>");

        // Act
        using var surface = RenderModel(svg);

        // Assert: 255 * 0.25, rounded as the element renderer rounds it
        Assert.Equal(new Rgba32(255, 0, 0, 64), surface[50, 50]);
    }

    /// <summary>
    ///     Proves that the CSS-wide keywords <c>inherit</c> and <c>unset</c> (and the opacity under a translucent parent)
    ///     render the same through the model renderer and the element renderer: paint and stroke take the parent's value,
    ///     and the opacity, which is not inherited, takes the initial 1 for <c>unset</c> and the parent's own for
    ///     <c>inherit</c>.
    /// </summary>
    /// <param name="body">The markup inside the root.</param>
    [Theory]
    [InlineData("<g fill=\"blue\" stroke=\"red\" stroke-width=\"8\"><rect x=\"20\" y=\"20\" width=\"60\" height=\"60\" fill=\"inherit\" stroke=\"unset\" stroke-width=\"inherit\"/></g>")]
    [InlineData("<g opacity=\"0.5\"><rect width=\"100\" height=\"100\" opacity=\"unset\"/></g>")]
    [InlineData("<g opacity=\"0.5\"><rect width=\"100\" height=\"100\" opacity=\"inherit\"/></g>")]
    [InlineData("<g opacity=\"0.5\"><g><rect width=\"100\" height=\"100\" style=\"opacity:inherit\"/></g></g>")]
    [InlineData("<g opacity=\"0.5\"><g opacity=\"0.8\"><rect width=\"100\" height=\"100\" opacity=\"inherit\"/></g></g>")]
    public void SvgModelRenderer_Render_InheritAndUnset_MatchTheElementRenderer(string body)
    {
        // Arrange
        var svg = Std(body);

        // Act
        using var model = RenderModel(svg);
        using var legacy = RenderLegacy(svg);

        // Assert: the same pixels
        for (var y = 0; y < 100; y++)
        {
            for (var x = 0; x < 100; x++)
            {
                Assert.Equal(legacy[x, y], model[x, y]);
            }
        }
    }

    /// <summary>Proves that the use depth budget fails a long reference chain with the element renderer's message.</summary>
    [Fact]
    public void SvgModelRenderer_Render_UseChainTooDeep_ThrowsLikeTheElementRenderer()
    {
        // Arrange: a chain of 34 uses, each referencing the one before
        var body = new StringBuilder("<rect id=\"u0\" width=\"1\" height=\"1\"/>");
        for (var i = 1; i <= 34; i++)
        {
            body.Append(System.Globalization.CultureInfo.InvariantCulture, $"<use id=\"u{i}\" href=\"#u{i - 1}\"/>");
        }

        // Act / Assert: both paths fail with the use-depth message
        var message = AssertBothThrowTheSame(Std(body.ToString()));
        Assert.Contains("<use>", message, StringComparison.Ordinal);
    }

    /// <summary>Proves that exponential use fan-out is stopped by the total element budget in both paths.</summary>
    [Fact]
    public void SvgModelRenderer_Render_UseFanOut_ExceedsTotalElementBudgetLikeTheElementRenderer()
    {
        // Arrange: each level draws the previous one twice, so 17 levels render more than 100,000 elements
        var body = new StringBuilder("<g id=\"g0\"><rect width=\"1\" height=\"1\"/></g>");
        for (var i = 1; i <= 17; i++)
        {
            body.Append(System.Globalization.CultureInfo.InvariantCulture, $"<g id=\"g{i}\"><use href=\"#g{i - 1}\"/><use href=\"#g{i - 1}\"/></g>");
        }

        // Act / Assert
        var message = AssertBothThrowTheSame(Std(body.ToString()));
        Assert.Contains("too many total rendered elements", message, StringComparison.Ordinal);
    }

    /// <summary>Proves that nesting reached through use references is stopped by the element depth budget in both paths.</summary>
    [Fact]
    public void SvgModelRenderer_Render_NestingThroughUse_ExceedsElementDepthLikeTheElementRenderer()
    {
        // Arrange: a 90-deep group chain, referenced through eight levels of group-and-use wrappers
        var deep = string.Concat(Enumerable.Repeat("<g>", 90)) + "<rect width=\"1\" height=\"1\"/>" + string.Concat(Enumerable.Repeat("</g>", 90));
        var wrappers = new StringBuilder("<g id=\"b1\"><use href=\"#a\"/></g>");
        for (var i = 2; i <= 8; i++)
        {
            wrappers.Append(System.Globalization.CultureInfo.InvariantCulture, $"<g id=\"b{i}\"><use href=\"#b{i - 1}\"/></g>");
        }

        var svg = Std($"<defs><g id=\"a\">{deep}</g>{wrappers}</defs><use href=\"#b8\"/>");

        // Act / Assert
        var message = AssertBothThrowTheSame(svg);
        Assert.Contains("nesting exceeds", message, StringComparison.Ordinal);
    }

    /// <summary>Proves that path data drawn repeatedly is charged against the geometry budget on every visit.</summary>
    [Fact]
    public void SvgModelRenderer_Render_PathUsedRepeatedly_ExceedsGeometryBudgetLikeTheElementRenderer()
    {
        // Arrange: 150,000 commands, within the reader's budget once but over the render budget when drawn twice
        var commands = new StringBuilder("M0 0");
        for (var i = 0; i < 150_000; i++)
        {
            commands.Append(" L1 1");
        }

        var svg = Std($"<defs><path id=\"p\" d=\"{commands}\"/></defs><use href=\"#p\"/><use href=\"#p\"/>");

        // Act / Assert
        var message = AssertBothThrowTheSame(svg);
        Assert.Contains("geometry-parsing work", message, StringComparison.Ordinal);
    }

    /// <summary>Proves that a point list drawn repeatedly is charged against the geometry budget on every visit.</summary>
    [Fact]
    public void SvgModelRenderer_Render_PolylineUsedRepeatedly_ExceedsGeometryBudgetLikeTheElementRenderer()
    {
        // Arrange: 110,000 points drawn twice (the reader's budget of 1,000,000 admits them once)
        var points = string.Join(' ', Enumerable.Repeat("1,1", 110_000));
        var svg = Std($"<defs><polyline id=\"p\" points=\"{points}\"/></defs><use href=\"#p\"/><use href=\"#p\"/>");

        // Act / Assert
        var message = AssertBothThrowTheSame(svg);
        Assert.Contains("geometry-parsing work", message, StringComparison.Ordinal);
    }

    /// <summary>Proves that the geometry of a document just inside the budget renders in both paths.</summary>
    [Fact]
    public void SvgModelRenderer_Render_PathJustInsideGeometryBudget_Renders()
    {
        // Arrange: 100,000 commands drawn twice is exactly 200,000 units, the budget itself
        var commands = new StringBuilder("M0 0");
        for (var i = 1; i < 100_000; i++)
        {
            commands.Append(" L1 1");
        }

        var svg = Std($"<defs><path id=\"p\" d=\"{commands}\"/></defs><use href=\"#p\"/><use href=\"#p\"/>");

        // Act / Assert: neither path throws
        using var legacy = RenderLegacy(svg);
        using var model = RenderModel(svg);
        Assert.Equal(legacy.Width, model.Width);
    }

    /// <summary>Proves that a deferred fault is thrown when the walk reaches the node and not before.</summary>
    [Fact]
    public void SvgModelRenderer_Render_DeferredFault_IsThrownOnlyWhereReached()
    {
        // Arrange: a bad rect in defs, once unreferenced and once drawn through a use
        var unreferenced = Std("<defs><rect id=\"bad\" x=\"oops\" width=\"5\" height=\"5\"/></defs><rect width=\"10\" height=\"10\" fill=\"red\"/>");
        var referenced = Std("<defs><rect id=\"bad\" x=\"oops\" width=\"5\" height=\"5\"/></defs><use href=\"#bad\"/>");

        // Act
        using var fine = RenderModel(unreferenced);
        var thrown = Assert.Throws<InvalidDataException>(() => RenderModel(referenced));

        // Assert: the unreferenced fault is ignored and the reached one names the attribute
        Assert.Equal(Red, fine[5, 5]);
        Assert.Contains("x", thrown.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves that a malformed root viewBox is rejected by both paths.</summary>
    [Fact]
    public void SvgModelRenderer_Render_MalformedRootViewBox_IsRejectedLikeTheElementRenderer()
    {
        // Arrange / Act / Assert: both fail, each in its own words
        var svg = $"<svg {Ns} viewBox=\"0 0 100\"><rect width=\"1\" height=\"1\"/></svg>";
        Assert.Throws<InvalidDataException>(() => RenderLegacy(svg));
        Assert.Throws<InvalidDataException>(() => RenderModel(svg));
    }

    /// <summary>
    ///     Documents the one deliberate difference of fault timing: a deferred fault is thrown when its node is reached,
    ///     even for an attribute the element renderer would not have read (the radius of an empty rectangle).
    /// </summary>
    [Fact]
    public void SvgModelRenderer_Render_MalformedRadiusOnEmptyRect_ThrowsWhereTheElementRendererDoesNot()
    {
        // Arrange: the radius is malformed but the rectangle has no width, so the element renderer never reads it
        var svg = Std("<rect width=\"0\" height=\"10\" rx=\"bogus\"/>");

        // Act
        using var legacy = RenderLegacy(svg);

        // Assert: the element renderer draws nothing and the model renderer reports the stored fault
        Assert.Equal(Clear, legacy[5, 5]);
        Assert.Throws<InvalidDataException>(() => RenderModel(svg));
    }

    /// <summary>Proves that content the renderer does not draw yet is skipped without failing the render.</summary>
    [Fact]
    public void SvgModelRenderer_Render_UnresolvedImageAndNestedSvg_AreSkippedWithoutFailing()
    {
        // Arrange: an image with an external reference and no resolver, and a nested svg, which the element renderer
        // skips, beside a rect
        var svg = Std(
            "<image width=\"10\" height=\"10\" href=\"x.png\"/>"
            + "<svg width=\"20\" height=\"20\"><rect width=\"20\" height=\"20\"/></svg><rect width=\"10\" height=\"10\" fill=\"red\"/>");

        // Act
        using var surface = RenderModel(svg);

        // Assert: only the rect is drawn
        Assert.Equal(Red, surface[5, 5]);
        Assert.Equal(Clear, surface[15, 15]);
        Assert.Equal(Clear, surface[50, 45]);
    }

    /// <summary>Proves that a switch draws its first acceptable child and skips a foreignObject.</summary>
    [Fact]
    public void SvgModelRenderer_Render_Switch_DrawsTheFirstAcceptableChild()
    {
        // Arrange: a foreignObject and a child that needs an extension, then the child to draw
        var svg = Std(
            "<switch><foreignObject width=\"1\" height=\"1\"/><rect requiredExtensions=\"x\" width=\"100\" height=\"100\" fill=\"blue\"/>"
            + "<rect width=\"100\" height=\"100\" fill=\"red\"/></switch>");

        // Act
        using var surface = RenderModel(svg);

        // Assert
        Assert.Equal(Red, surface[50, 50]);
    }

    /// <summary>
    ///     Proves that a <c>switch</c> skips <c>title</c>, <c>desc</c>, and <c>metadata</c> and an unknown element that
    ///     requires an extension, as the element renderer does, and that the choice is the same in both paths.
    /// </summary>
    [Fact]
    public void SvgModelRenderer_Render_SwitchSkipsDescriptiveAndConditionalUnknownChildren_LikeTheElementRenderer()
    {
        // Arrange: each document has a leading child that must be passed over, then the red rectangle
        string[] documents =
        [
            "<switch><title/><rect width=\"100\" height=\"100\" fill=\"red\"/></switch>",
            "<switch><title/><desc/><metadata/><rect width=\"100\" height=\"100\" fill=\"red\"/></switch>",
            "<switch><mystery requiredExtensions=\"x\"/><rect width=\"100\" height=\"100\" fill=\"red\"/></switch>",
            "<switch><mystery requiredFeatures=\"#Extensibility\"/><rect width=\"100\" height=\"100\" fill=\"red\"/></switch>"
        ];

        foreach (var body in documents)
        {
            // Act
            using var legacy = RenderLegacy(Std(body));
            using var model = RenderModel(Std(body));

            // Assert: both draw the rectangle
            Assert.Equal(Red, legacy[50, 50]);
            Assert.Equal(Red, model[50, 50]);
        }
    }

    /// <summary>Proves that a hand-drawn arrowhead is reported through the hint handler as the element renderer reports it.</summary>
    [Fact]
    public void SvgModelRenderer_Render_HandDrawnArrowhead_ReportsTheSameHint()
    {
        // Arrange: a stroked connector with a triangle at its end, drawn directly, and the same pair drawn through a use
        var shape = "<line x1=\"10\" y1=\"50\" x2=\"70\" y2=\"50\" stroke=\"black\" stroke-width=\"2\"/><polygon id=\"head\" points=\"70,44 86,50 70,56\" fill=\"black\"/>";
        var direct = Std(shape);
        var viaUse = Std($"<defs><g id=\"a\">{shape}</g></defs><use href=\"#a\"/>");
        var legacyHints = new List<SvgHint>();
        var modelHints = new List<SvgHint>();
        var options = new Func<List<SvgHint>, SvgLoadOptions>(sink => new SvgLoadOptions { UseSystemFonts = false, HintHandler = sink.Add });

        // Act
        using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(direct)))
        {
            using var legacy = SvgCodec.LoadWithElementWalkerForParityTests(stream, 100, 100, options(legacyHints), null);
        }

        using var model = SvgModelRenderer.Render(SvgReader.Read(direct), 100, 100, options(modelHints));
        var throughUse = new List<SvgHint>();
        using var unused = SvgModelRenderer.Render(SvgReader.Read(viaUse), 100, 100, options(throughUse));

        // Assert: one hint, identical in both paths, naming the head; none for shapes reached through a use
        var hint = Assert.Single(modelHints);
        Assert.Equal(SvgHint.ArrowheadShapeCode, hint.Code);
        Assert.Contains("id=\"head\"", hint.Message, StringComparison.Ordinal);
        Assert.Equal(legacyHints, modelHints);
        Assert.Empty(throughUse);
    }

    /// <summary>Proves that a ported document charges no effect work, so the diagnostics match the element renderer's.</summary>
    [Fact]
    public void SvgModelRenderer_Render_PortedDocument_ChargesNoEffectWork()
    {
        // Arrange
        var svg = Std("<rect width=\"50\" height=\"50\" fill=\"red\" stroke=\"blue\" stroke-width=\"4\"/>");
        var legacy = new SvgCodec.RenderDiagnostics();
        var model = new SvgCodec.RenderDiagnostics();

        // Act
        using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg)))
        {
            using var legacySurface = SvgCodec.LoadWithElementWalkerForParityTests(stream, 100, 100, null, legacy);
        }

        using var modelSurface = SvgModelRenderer.Render(SvgReader.Read(svg), 100, 100, diagnostics: model);

        // Assert: no offscreen surface, no filter work, and no rejected charge in either path
        Assert.Equal(0, legacy.EffectSurfacesAllocated);
        Assert.Equal(legacy.EffectSurfacesAllocated, model.EffectSurfacesAllocated);
        Assert.Equal(legacy.WorkCharged, model.WorkCharged);
        Assert.Equal(legacy.BudgetRejections, model.BudgetRejections);
    }

    /// <summary>Proves that unusable arguments are rejected with argument exceptions.</summary>
    [Fact]
    public void SvgModelRenderer_Render_UnusableArguments_Throw()
    {
        // Arrange
        var document = SvgReader.Read(Std(string.Empty));

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => SvgModelRenderer.Render(null!, 10, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => SvgModelRenderer.Render(document, 0, 10));
    }

    /// <summary>Proves that the path data keeps the command count the geometry budget charges.</summary>
    [Fact]
    public void SvgModelRenderer_PathData_WorkCountsTheExecutedCommands()
    {
        // Arrange / Act: a move, an implicit line, an explicit line, and a close are four commands
        var document = SvgReader.Read(Std("<path d=\"M0 0 10 10 L20 20 Z\"/>"));
        var path = SvgModelTestSupport.First<SvgPath>(document.Root)!;

        // Assert
        Assert.Equal(4, path.D.Work);
        Assert.Equal(0, SvgPathData.Empty.Work);
    }

    /// <summary>
    ///     Proves that a symbol met in place draws nothing (SVG 2, Structure 5.5: it is drawn only through a <c>use</c>),
    ///     where the element renderer drew it as a group.
    /// </summary>
    [Fact]
    public void SvgModelRenderer_Render_SymbolInPlace_IsNotDrawn()
    {
        // Arrange
        var svg = Std("<symbol><rect width=\"30\" height=\"30\" fill=\"red\"/></symbol>");

        // Act
        using var legacy = RenderLegacy(svg);
        using var model = RenderModel(svg);

        // Assert: the element renderer drew it, the model renderer follows the specification
        Assert.Equal(Red, legacy[10, 10]);
        Assert.Equal(Clear, model[10, 10]);
    }

    /// <summary>Proves that the composed transform of nested groups positions the shape in pixel space.</summary>
    [Fact]
    public void SvgModelRenderer_Render_NestedTransforms_PositionTheShape()
    {
        // Arrange: translate then scale, so a 10 by 10 rect lands at (30,30) with size 20 by 20
        var svg = Std("<g transform=\"translate(20 20)\"><g transform=\"translate(10 10) scale(2)\"><rect width=\"10\" height=\"10\" fill=\"blue\"/></g></g>");

        // Act
        using var surface = RenderModel(svg);

        // Assert
        Assert.Equal(Blue, surface[40, 40]);
        Assert.Equal(Clear, surface[25, 25]);
        Assert.Equal(Clear, surface[55, 55]);
    }

    /// <summary>
    ///     Proves that a unit-bearing length near the magnitude limit is accepted or rejected exactly as the element
    ///     renderer does: the model keeps the literal's double precision, so a value a float would round over the limit
    ///     is still accepted, and a value just over the limit is rejected with the same limit message.
    /// </summary>
    [Fact]
    public void SvgModelRenderer_Render_UnitLengthAtTheMagnitudeLimit_MatchesElementRenderer()
    {
        // Arrange: 10416.6666in is 999,999.9936 px (accepted); as a float it rounds to 10416.667in, over the limit
        string[] accepted = ["10416.6666in", "10416.66666666in", "10416in", "999999.99px", "1e6px", "264583.3333mm"];
        string[] rejected = ["10416.6667in", "10417in", "1000000.01px", "264583.3334mm"];

        // Act / Assert: every accepted value renders identically, every rejected value is rejected for the same reason
        foreach (var length in accepted)
        {
            var result = SvgParityHarness.Compare(length, Std($"<rect width=\"{length}\" height=\"10\" fill=\"red\"/>"));
            Assert.True(result.Status == ParityStatus.Identical, $"{length}: {result.Status}: {result.Detail}");
        }

        foreach (var length in rejected)
        {
            var result = SvgParityHarness.Compare(length, Std($"<rect width=\"{length}\" height=\"10\" fill=\"red\"/>"));
            Assert.True(result.Status == ParityStatus.BothRejected, $"{length}: {result.Status}: {result.Detail}");
            Assert.Contains("exceeds the maximum supported magnitude", result.Detail, StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     Proves that the harness compares deterministic limit rejections: the same limit message on both paths agrees,
    ///     a different limit message or a limit against a free-form fault is a mismatch, and two free-form faults agree.
    /// </summary>
    [Fact]
    public void SvgParityHarness_Judge_BothRejected_ComparesTheLimitMessages()
    {
        // Arrange
        const string magnitude = "The 'width' value '2000000' is not a valid length: the value exceeds the maximum supported magnitude.";
        const string cycle = "The gradient's href chain contains a cycle.";
        const string freeFormLegacy = "Malformed transform attribute: unterminated function call.";
        const string freeFormModel = "Malformed transform attribute on <rect>: 'translate(10'.";
        var none = new List<SvgHint>();
        var diagnostics = new SvgCodec.RenderDiagnostics();

        // Act
        ParityResult Judge(string legacy, string model) =>
            SvgParityHarness.Judge("doc", null, legacy, null, model, none, none, diagnostics, diagnostics);

        // Assert
        Assert.Equal(ParityStatus.BothRejected, Judge(magnitude, magnitude).Status);
        Assert.Equal(ParityStatus.BothRejected, Judge(freeFormLegacy, freeFormModel).Status);
        Assert.Equal(ParityStatus.Mismatch, Judge(magnitude, cycle).Status);
        Assert.Equal(ParityStatus.Mismatch, Judge(magnitude, freeFormModel).Status);
        Assert.Equal(ParityStatus.Mismatch, Judge(freeFormLegacy, cycle).Status);
    }
}
