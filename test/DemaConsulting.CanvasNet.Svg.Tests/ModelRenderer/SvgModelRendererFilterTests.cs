using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.Svg.Tests.ModelRenderer;

/// <summary>
///     Unit tests for the filter and position-binding parts of the SvgModelRenderer unit: the region, the chain, the work
///     the filters charge, the faults they throw, and the bindings that rewrite an element before it is painted.
/// </summary>
public class SvgModelRendererFilterTests
{
    /// <summary>The SVG namespace declaration of an inline document.</summary>
    private const string Ns = "xmlns='http://www.w3.org/2000/svg'";

    /// <summary>Wraps a body in the standard 100 by 100 root.</summary>
    /// <param name="body">The markup inside the root.</param>
    /// <returns>The document text.</returns>
    private static string Std(string body) => $"<svg {Ns} xmlns:cn='https://demaconsulting.com/canvasnet' viewBox='0 0 100 100'>{body}</svg>";

    /// <summary>Renders a document through both paths with the same options and returns the surfaces and the work counters.</summary>
    /// <param name="svg">The document text.</param>
    /// <param name="legacyBindings">Receives the bindings the element path reported.</param>
    /// <param name="modelBindings">Receives the bindings the model path reported.</param>
    /// <returns>The surfaces and the counters of both paths.</returns>
    private static (Surface Legacy, SvgCodec.RenderDiagnostics LegacyWork, Surface Model, SvgCodec.RenderDiagnostics ModelWork) RenderBoth(
        string svg,
        List<SvgPositionBinding>? legacyBindings = null,
        List<SvgPositionBinding>? modelBindings = null)
    {
        var legacyWork = new SvgCodec.RenderDiagnostics();
        var modelWork = new SvgCodec.RenderDiagnostics();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg));
        var legacy = SvgCodec.LoadWithElementWalkerForParityTests(
            stream,
            128,
            128,
            new SvgLoadOptions { UseSystemFonts = false, ImageResolver = new ParityImageResolver(), BindingHandler = legacyBindings is null ? null : legacyBindings.Add },
            legacyWork);
        var model = ModelRendererTestSupport.Render(
            svg,
            new SvgLoadOptions { UseSystemFonts = false, ImageResolver = new ParityImageResolver(), BindingHandler = modelBindings is null ? null : modelBindings.Add },
            modelWork,
            128,
            128);
        return (legacy, legacyWork, model, modelWork);
    }

    /// <summary>Proves that a flood in the default region fills 120 percent of the box and the surfaces and work match.</summary>
    [Fact]
    public void SvgModelRenderer_Render_FilterFlood_FillsTheRegionAndChargesTheSameWork()
    {
        // Arrange: the default region of a 40 by 40 box at 30,30 is 26,26 to 74,74
        var svg = Std("<defs><filter id='f'><feFlood flood-color='#00ff00'/></filter></defs><rect x='30' y='30' width='40' height='40' filter='url(#f)'/>");

        // Act
        var (legacy, legacyWork, model, modelWork) = RenderBoth(svg);

        // Assert
        using (legacy)
        using (model)
        {
            Assert.Equal(new Rgba32(0, 255, 0, 255), model[40 * 128 / 100, 40 * 128 / 100]);
            Assert.Equal(new Rgba32(0, 0, 0, 0), model[10, 10]);
            Assert.True(ModelRendererTestSupport.SamePixels(legacy, model));
            Assert.Equal(legacyWork.WorkCharged, modelWork.WorkCharged);
            Assert.Equal(legacyWork.EffectSurfacesAllocated, modelWork.EffectSurfacesAllocated);
            Assert.Equal(legacyWork.EffectPixelsAllocated, modelWork.EffectPixelsAllocated);
            Assert.True(modelWork.WorkCharged > 0);
        }
    }

    /// <summary>Proves that a filter chain with named results, a source alpha input, and a subregion is the element renderer's.</summary>
    [Fact]
    public void SvgModelRenderer_Render_FilterChain_NamedResultsAndSubregions_MatchTheElementRenderer()
    {
        // Arrange
        var svg = Std("<defs><filter id='f'><feGaussianBlur in='SourceAlpha' stdDeviation='2' result='b'/><feOffset in='b' dx='4' dy='4' x='10' width='60' result='o'/><feMerge><feMergeNode in='o'/><feMergeNode in='SourceGraphic'/></feMerge></filter></defs><g filter='url(#f)'><circle cx='40' cy='40' r='15' fill='red'/></g>");

        // Act
        var (legacy, legacyWork, model, modelWork) = RenderBoth(svg);

        // Assert
        using (legacy)
        using (model)
        {
            Assert.True(ModelRendererTestSupport.SamePixels(legacy, model));
            Assert.Equal(legacyWork.WorkCharged, modelWork.WorkCharged);
            Assert.Equal(legacyWork.EffectSurfacesAllocated, modelWork.EffectSurfacesAllocated);
        }
    }

    /// <summary>Proves that a filter that does not fit the work budget is not applied and the shape is painted unfiltered.</summary>
    [Fact]
    public void SvgModelRenderer_Render_FilterOverTheWorkBudget_IsNotApplied()
    {
        // Arrange: a big raster and many primitives exceed the work units of one filter
        var primitives = string.Concat(Enumerable.Repeat("<feOffset dx='1'/>", 150));
        var svg = Std($"<defs><filter id='f'>{primitives}</filter></defs><rect width='100' height='100' fill='red' filter='url(#f)'/>");

        // Act
        var legacyWork = new SvgCodec.RenderDiagnostics();
        var modelWork = new SvgCodec.RenderDiagnostics();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg));
        using var legacy = SvgCodec.LoadWithElementWalkerForParityTests(stream, 3000, 3000, new SvgLoadOptions(), legacyWork);
        using var model = ModelRendererTestSupport.Render(svg, null, modelWork, 3000, 3000);

        // Assert: both painted the plain rectangle and counted the same rejections
        Assert.Equal(new Rgba32(255, 0, 0, 255), model[1500, 1500]);
        Assert.Equal(legacyWork.BudgetRejections, modelWork.BudgetRejections);
        Assert.Equal(legacyWork.WorkCharged, modelWork.WorkCharged);
        Assert.True(ModelRendererTestSupport.SamePixels(legacy, model));
    }

    /// <summary>Proves that a convolution order and a turbulence octave count out of range are faults in both paths, with the same message.</summary>
    [Theory]
    [InlineData("<feConvolveMatrix order='0' kernelMatrix='1'/>")]
    [InlineData("<feConvolveMatrix order='5000' kernelMatrix='1'/>")]
    [InlineData("<feTurbulence baseFrequency='0.1' numOctaves='9999'/>")]
    [InlineData("<feMorphology radius='1000000'/>")]
    public void SvgModelRenderer_Render_FilterPrimitiveOutOfRange_IsRejectedLikeTheElementRenderer(string primitive)
    {
        // Arrange
        var svg = Std($"<defs><filter id='f'>{primitive}</filter></defs><rect width='40' height='40' filter='url(#f)'/>");
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg));

        // Act
        var legacy = Assert.Throws<InvalidDataException>(() => SvgCodec.LoadWithElementWalkerForParityTests(stream, 64, 64, null, null));
        var model = Assert.Throws<InvalidDataException>(() => ModelRendererTestSupport.Render(svg, null, null, 64, 64));

        // Assert
        Assert.Equal(legacy.Message, model.Message);
    }

    /// <summary>Proves that a binding writes the position of the matched point into the element and reports it as the element renderer does.</summary>
    [Fact]
    public void SvgModelRenderer_Render_PositionBinding_PositionsTheElementAndReportsIt()
    {
        // Arrange: a circle bound to the node a of an image
        var svg = Std("<image id='img' href='exact.png' x='10' y='20' width='40' height='20'/><circle cn:center='#img node:a' cx='1' cy='1' r='5' fill='red'/>");
        var legacyBindings = new List<SvgPositionBinding>();
        var modelBindings = new List<SvgPositionBinding>();

        // Act
        var (legacy, _, model, _) = RenderBoth(svg, legacyBindings, modelBindings);

        // Assert: node a sits at a quarter of the width and half the height of the picture: 20,30 in user space
        using (legacy)
        using (model)
        {
            var binding = Assert.Single(modelBindings);
            Assert.True(binding.IsResolved);
            Assert.Equal((20d, 30d), (binding.X!.Value, binding.Y!.Value));
            Assert.Equal(legacyBindings, modelBindings);
            Assert.Equal(new Rgba32(255, 0, 0, 255), model[20 * 128 / 100, 30 * 128 / 100]);
            Assert.True(ModelRendererTestSupport.SamePixels(legacy, model));
        }
    }

    /// <summary>Proves that a binding that cannot be resolved keeps the written numbers and says why.</summary>
    [Fact]
    public void SvgModelRenderer_Render_UnresolvedPositionBinding_KeepsTheNumbersAndReportsTheCode()
    {
        // Arrange: a selector that matches no position
        var svg = Std("<image id='img' href='exact.png' x='10' y='20' width='40' height='20'/><circle cn:center='#img node:zzz' cx='60' cy='60' r='5' fill='red'/>");
        var legacyBindings = new List<SvgPositionBinding>();
        var modelBindings = new List<SvgPositionBinding>();

        // Act
        var (legacy, _, model, _) = RenderBoth(svg, legacyBindings, modelBindings);

        // Assert
        using (legacy)
        using (model)
        {
            var binding = Assert.Single(modelBindings);
            Assert.Equal(SvgPositionBinding.UnmatchedCode, binding.Code);
            Assert.Equal(legacyBindings, modelBindings);
            Assert.Equal(new Rgba32(255, 0, 0, 255), model[60 * 128 / 100, 60 * 128 / 100]);
        }
    }
}
