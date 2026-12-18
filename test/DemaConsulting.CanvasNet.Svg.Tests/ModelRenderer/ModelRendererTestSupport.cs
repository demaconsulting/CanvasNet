using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.ModelRenderer;
using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.Svg.Tests.ModelRenderer;

/// <summary>Helpers shared by the tests of the model renderer.</summary>
internal static class ModelRendererTestSupport
{
    /// <summary>Renders a document through the reader and the model renderer.</summary>
    /// <param name="svg">The document text.</param>
    /// <param name="options">The load options, or <see langword="null"/>.</param>
    /// <param name="diagnostics">The work counters, or <see langword="null"/>.</param>
    /// <param name="width">The raster width.</param>
    /// <param name="height">The raster height.</param>
    /// <returns>The surface.</returns>
    public static Surface Render(string svg, SvgLoadOptions? options, SvgRenderSupport.RenderDiagnostics? diagnostics, int width, int height) =>
        SvgModelRenderer.Render(SvgReader.Read(svg), width, height, options, diagnostics);

    /// <summary>Tells whether two surfaces have the same size and exactly the same pixels.</summary>
    /// <param name="a">The first surface.</param>
    /// <param name="b">The second surface.</param>
    /// <returns><see langword="true"/> when every pixel is equal.</returns>
    public static bool SamePixels(Surface a, Surface b)
    {
        if (a.Width != b.Width || a.Height != b.Height)
        {
            return false;
        }

        for (var y = 0; y < a.Height; y++)
        {
            if (!a.GetRowSpan(y).SequenceEqual(b.GetRowSpan(y)))
            {
                return false;
            }
        }

        return true;
    }
}
