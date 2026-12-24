using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.MathMl;

/// <summary>
///     An equation drawn as SVG: the typed document, the size of its picture in pixels and the row of its baseline.
/// </summary>
/// <remarks>
///     The picture is what <see cref="MathMlDocument.RenderSvg(MathMlRenderOptions?, CancellationToken)"/> returns: the
///     vector form of the equation, drawn at device pixels of the same frame that
///     <see cref="MathMlDocument.Render(MathMlRenderOptions?, CancellationToken)"/> gives its surface, so a host can place
///     it in a line of text by its <see cref="Baseline"/> exactly as it places the raster picture. The record is immutable
///     and safe for concurrent use.
/// </remarks>
/// <param name="Document">The typed SVG document, drawn at device pixels of the picture.</param>
/// <param name="Width">The width of the picture in pixels, the size <see cref="MathMlDocument.Render(MathMlRenderOptions?, CancellationToken)"/> gives the surface.</param>
/// <param name="Height">The height of the picture in pixels.</param>
/// <param name="Baseline">The distance in pixels from the top of the picture to the alphabetic baseline of the equation; from 0 to <paramref name="Height"/>.</param>
public sealed record MathMlSvgPicture(SvgDocument Document, int Width, int Height, int Baseline)
{
    /// <summary>
    ///     Gets the number of pixel rows above the baseline (the same value as <see cref="Baseline"/>).
    /// </summary>
    public int Ascent => Baseline;

    /// <summary>
    ///     Gets the number of pixel rows below the baseline (<see cref="Height"/> minus <see cref="Baseline"/>).
    /// </summary>
    public int Descent => Height - Baseline;

    /// <summary>
    ///     Gets the size and the baseline of the picture, as <see cref="MathMlDocument.Measure(MathMlRenderOptions?, CancellationToken)"/> reports them.
    /// </summary>
    public MathMlSize Size => new(Width, Height, Baseline);

    /// <summary>
    ///     Writes the document as SVG text.
    /// </summary>
    /// <returns>The SVG text (UTF-8 content, no XML declaration), the same for the same equation and options.</returns>
    public string ToSvgText() => Document.ToSvgString();
}
