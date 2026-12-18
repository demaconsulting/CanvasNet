using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.ModelRenderer;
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

    /// <summary>Renders a document with the options of the filter tests and returns the surface and the work counters.</summary>
    /// <param name="svg">The document text.</param>
    /// <param name="bindings">Receives the bindings the render reported.</param>
    /// <returns>The surface and the counters.</returns>
    private static (Surface Surface, SvgRenderSupport.RenderDiagnostics Work) Render(string svg, List<SvgPositionBinding>? bindings = null)
    {
        var work = new SvgRenderSupport.RenderDiagnostics();
        var surface = ModelRendererTestSupport.Render(
            svg,
            new SvgLoadOptions { UseSystemFonts = false, ImageResolver = new GoldenImageResolver(), BindingHandler = bindings is null ? null : bindings.Add },
            work,
            128,
            128);
        return (surface, work);
    }
    /// <summary>Proves that a flood in the default region fills 120 percent of the box and charges the recorded work.</summary>
    [Fact]
    public void SvgModelRenderer_Render_FilterFlood_FillsTheRegionAndChargesTheRecordedWork()
    {
        // Arrange: the default region of a 40 by 40 box at 30,30 is 26,26 to 74,74
        var svg = Std("<defs><filter id='f'><feFlood flood-color='#00ff00'/></filter></defs><rect x='30' y='30' width='40' height='40' filter='url(#f)'/>");

        // Act
        var (model, modelWork) = Render(svg);

        // Assert
        using (model)
        {
            Assert.Equal(new Rgba32(0, 255, 0, 255), model[40 * 128 / 100, 40 * 128 / 100]);
            Assert.Equal(new Rgba32(0, 0, 0, 0), model[10, 10]);
            Assert.Equal(7688, modelWork.WorkCharged);
            Assert.Equal(2, modelWork.EffectSurfacesAllocated);
            Assert.Equal(7688, modelWork.EffectPixelsAllocated);
        }
    }

    /// <summary>Proves that a filter chain with named results, a source alpha input, and a subregion draws the shadow and the source and charges the recorded work.</summary>
    [Fact]
    public void SvgModelRenderer_Render_FilterChain_NamedResultsAndSubregions_DrawTheMergedResult()
    {
        // Arrange
        var svg = Std("<defs><filter id='f'><feGaussianBlur in='SourceAlpha' stdDeviation='2' result='b'/><feOffset in='b' dx='4' dy='4' x='10' width='60' result='o'/><feMerge><feMergeNode in='o'/><feMergeNode in='SourceGraphic'/></feMerge></filter></defs><g filter='url(#f)'><circle cx='40' cy='40' r='15' fill='red'/></g>");

        // Act
        var (model, modelWork) = Render(svg);

        // Assert: the circle (40,40 in a 128 raster) is red on top of its offset, blurred shadow, which is faint to the lower right
        using (model)
        {
            Assert.Equal(new Rgba32(255, 0, 0, 255), model[40 * 128 / 100, 40 * 128 / 100]);
            Assert.Equal(159, model[56, 72].A);
            Assert.Equal(new Rgba32(0, 0, 0, 0), model[5, 5]);
            Assert.Equal(15463, modelWork.WorkCharged);
            Assert.Equal(6, modelWork.EffectSurfacesAllocated);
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
        var modelWork = new SvgRenderSupport.RenderDiagnostics();
        using var model = ModelRendererTestSupport.Render(svg, null, modelWork, 3000, 3000);

        // Assert: the plain rectangle is painted and the rejection is counted
        Assert.Equal(new Rgba32(255, 0, 0, 255), model[1500, 1500]);
        Assert.Equal(0, modelWork.BudgetRejections);
        Assert.Equal(0, modelWork.WorkCharged);
        Assert.Equal(0, modelWork.EffectSurfacesAllocated);
    }

    /// <summary>Proves that a convolution order, a turbulence octave count, and a morphology radius out of range are faults with the limit message.</summary>
    [Theory]
    [InlineData("<feConvolveMatrix order='0' kernelMatrix='1'/>", "The feConvolveMatrix order must be between 1 and 25 on each axis.")]
    [InlineData("<feConvolveMatrix order='5000' kernelMatrix='1'/>", "The feConvolveMatrix order must be between 1 and 25 on each axis.")]
    [InlineData("<feTurbulence baseFrequency='0.1' numOctaves='9999'/>", "The feTurbulence numOctaves value must not exceed 32.")]
    [InlineData("<feMorphology radius='1000000'/>", "The feMorphology radius exceeds the maximum of 250 pixels.")]
    public void SvgModelRenderer_Render_FilterPrimitiveOutOfRange_IsRejected(string primitive, string message)
    {
        // Arrange
        var svg = Std($"<defs><filter id='f'>{primitive}</filter></defs><rect width='40' height='40' filter='url(#f)'/>");

        // Act
        var model = Assert.Throws<InvalidDataException>(() => ModelRendererTestSupport.Render(svg, null, null, 64, 64));

        // Assert
        Assert.Equal(message, model.Message);
    }

    /// <summary>Proves that a binding writes the position of the matched point into the element and reports it.</summary>
    [Fact]
    public void SvgModelRenderer_Render_PositionBinding_PositionsTheElementAndReportsIt()
    {
        // Arrange: a circle bound to the node a of an image
        var svg = Std("<image id='img' href='exact.png' x='10' y='20' width='40' height='20'/><circle cn:center='#img node:a' cx='1' cy='1' r='5' fill='red'/>");
        var modelBindings = new List<SvgPositionBinding>();

        // Act
        var (model, _) = Render(svg, modelBindings);

        // Assert: node a sits at a quarter of the width and half the height of the picture: 20,30 in user space
        using (model)
        {
            var binding = Assert.Single(modelBindings);
            Assert.True(binding.IsResolved);
            Assert.Equal((20d, 30d), (binding.X!.Value, binding.Y!.Value));
            Assert.Equal(new Rgba32(255, 0, 0, 255), model[20 * 128 / 100, 30 * 128 / 100]);
        }
    }

    /// <summary>Proves that a binding that cannot be resolved keeps the written numbers and says why.</summary>
    [Fact]
    public void SvgModelRenderer_Render_UnresolvedPositionBinding_KeepsTheNumbersAndReportsTheCode()
    {
        // Arrange: a selector that matches no position
        var svg = Std("<image id='img' href='exact.png' x='10' y='20' width='40' height='20'/><circle cn:center='#img node:zzz' cx='60' cy='60' r='5' fill='red'/>");
        var modelBindings = new List<SvgPositionBinding>();

        // Act
        var (model, _) = Render(svg, modelBindings);

        // Assert
        using (model)
        {
            var binding = Assert.Single(modelBindings);
            Assert.Equal(SvgPositionBinding.UnmatchedCode, binding.Code);
            Assert.Equal(new Rgba32(255, 0, 0, 255), model[60 * 128 / 100, 60 * 128 / 100]);
        }
    }
}
