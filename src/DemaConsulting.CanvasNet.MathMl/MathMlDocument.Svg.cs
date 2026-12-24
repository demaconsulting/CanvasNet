using DemaConsulting.CanvasNet.MathMl.Layout;
using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.MathMl;

/// <content>
///     The SVG export of the document: the same layout as <see cref="Render(MathMlRenderOptions?, CancellationToken)"/>,
///     written to the typed SVG model instead of onto a surface.
/// </content>
/// <remarks>
///     The pipeline is the one of the raster output (the reports, the limits, the picture frame, the placement), and only
///     the last step differs, so a call fails, warns, and sizes the picture exactly as the render of the same options
///     does. The export is public: the picture (<see cref="MathMlSvgPicture"/>) holds the public <see cref="SvgDocument"/>,
///     the size of the picture and the row of its baseline, so a host can place the vector equation in a line of text.
/// </remarks>
public sealed partial class MathMlDocument
{
    /// <summary>
    ///     Draws the equation as SVG at its natural size multiplied by <see cref="MathMlRenderOptions.Scale"/>, the size
    ///     of the surface <see cref="Render(MathMlRenderOptions?, CancellationToken)"/> returns for the same options.
    /// </summary>
    /// <param name="options">Optional render options; <see langword="null"/> uses the defaults. The background is a rectangle of the picture, and none (the default) leaves it transparent.</param>
    /// <param name="cancellationToken">A token that stops the work.</param>
    /// <returns>The SVG document and the size of its picture.</returns>
    /// <exception cref="OperationCanceledException">Thrown when the token is canceled before or during the work.</exception>
    /// <exception cref="MathMlRenderException">Thrown, located, when a limit is exceeded or the layout fails.</exception>
    /// <exception cref="MathMlUnsupportedFeatureException">Thrown when <see cref="MathMlRenderOptions.ThrowOnUnsupportedFeature"/> is set and the equation uses an unsupported feature.</exception>
    public MathMlSvgPicture RenderSvg(MathMlRenderOptions? options = null, CancellationToken cancellationToken = default)
    {
        var effective = options ?? new MathMlRenderOptions();
        cancellationToken.ThrowIfCancellationRequested();
        return Run(effective, cancellationToken, box =>
        {
            var frame = Frame(box, effective.Scale);
            var placement = new MathPlacement(effective.Scale, frame.OriginX, frame.OriginY);
            return BuildSvg(box, frame.Width, frame.Height, frame.Baseline, placement, effective, cancellationToken);
        });
    }

    /// <summary>
    ///     Draws the equation as SVG of an exact size: the natural picture is scaled uniformly to fit and centered, as
    ///     <see cref="Render(int, int, MathMlRenderOptions?, CancellationToken)"/> does.
    /// </summary>
    /// <param name="width">The width in pixels, from 1 to <see cref="Canvas.Surface.MaxDimension"/>.</param>
    /// <param name="height">The height in pixels, from 1 to <see cref="Canvas.Surface.MaxDimension"/>.</param>
    /// <param name="options">Optional render options; <see langword="null"/> uses the defaults.</param>
    /// <param name="cancellationToken">A token that stops the work.</param>
    /// <returns>The SVG document and the size of its picture, <paramref name="width"/> by <paramref name="height"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the size is outside 1 to <see cref="Canvas.Surface.MaxDimension"/>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when the token is canceled before or during the work.</exception>
    /// <exception cref="MathMlRenderException">Thrown, located, when a limit is exceeded or the layout fails.</exception>
    /// <exception cref="MathMlUnsupportedFeatureException">Thrown when <see cref="MathMlRenderOptions.ThrowOnUnsupportedFeature"/> is set and the equation uses an unsupported feature.</exception>
    public MathMlSvgPicture RenderSvg(int width, int height, MathMlRenderOptions? options = null, CancellationToken cancellationToken = default)
    {
        // Validate the cheap arguments before any work, as the raster overload does
        if (width < 1 || width > Canvas.Surface.MaxDimension)
        {
            throw new ArgumentOutOfRangeException(nameof(width), width, $"The width must be between 1 and {Canvas.Surface.MaxDimension}.");
        }

        if (height < 1 || height > Canvas.Surface.MaxDimension)
        {
            throw new ArgumentOutOfRangeException(nameof(height), height, $"The height must be between 1 and {Canvas.Surface.MaxDimension}.");
        }

        var effective = options ?? new MathMlRenderOptions();
        cancellationToken.ThrowIfCancellationRequested();
        return Run(effective, cancellationToken, box =>
        {
            var placement = Fit(box, width, height);
            return BuildSvg(box, width, height, (int)Math.Clamp(Math.Round(placement.OriginY), 0, height), placement, effective, cancellationToken);
        });
    }

    /// <summary>
    ///     Builds the SVG of a laid-out box at a placement.
    /// </summary>
    /// <param name="box">The box of the <c>math</c> element.</param>
    /// <param name="width">The picture width.</param>
    /// <param name="height">The picture height.</param>
    /// <param name="baseline">The row of the baseline of the picture.</param>
    /// <param name="placement">The placement.</param>
    /// <param name="options">The options of the call.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The picture.</returns>
    private MathMlSvgPicture BuildSvg(MathBox box, int width, int height, int baseline, MathPlacement placement, MathMlRenderOptions options, CancellationToken cancellationToken)
    {
        var document = MathMlSvgBuilder.Build(box, placement, width, height, options.Background, options.Limits.MaxPaintedGlyphs, AltText, cancellationToken);
        return new MathMlSvgPicture(document, width, height, baseline);
    }
}
