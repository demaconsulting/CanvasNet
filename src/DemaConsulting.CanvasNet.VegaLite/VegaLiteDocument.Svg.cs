using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;
using DemaConsulting.CanvasNet.VegaLite.Scenegraph;

namespace DemaConsulting.CanvasNet.VegaLite;

/// <summary>
///     A chart drawn as SVG: the typed document and the size of its picture in pixels.
/// </summary>
/// <param name="Document">The typed SVG document, drawn at device pixels of the picture.</param>
/// <param name="Width">The width of the picture in pixels, the size <see cref="VegaLiteDocument.Render(VegaLiteRenderOptions?, CancellationToken)"/> gives the surface.</param>
/// <param name="Height">The height of the picture in pixels.</param>
internal sealed record VegaLiteSvgPicture(SvgDocument Document, int Width, int Height)
{
    /// <summary>
    ///     Writes the document as SVG text.
    /// </summary>
    /// <returns>The SVG text (UTF-8 content, no XML declaration), the same for the same chart and options.</returns>
    /// <exception cref="VegaLiteRenderException">Thrown when the text is longer than <see cref="SvgLimits.MaxDocumentCharacters"/> characters, the size the SVG reader of this library accepts.</exception>
    public string ToSvgText()
    {
        var text = SvgWriter.WriteToString(Document);
        if (text.Length > SvgLimits.MaxDocumentCharacters)
        {
            throw new VegaLiteRenderException(
                string.Create(
                    System.Globalization.CultureInfo.InvariantCulture,
                    $"The SVG of the chart is {text.Length} characters, more than the {SvgLimits.MaxDocumentCharacters} of the size limit of an SVG document (SvgLimits.MaxDocumentCharacters); draw a smaller chart or fewer pictures."));
        }

        return text;
    }
}

/// <content>
///     The SVG export of the document: the same pipeline as <see cref="Render(VegaLiteRenderOptions?, CancellationToken)"/>, with the scene
///     written to the typed SVG model instead of onto a surface.
/// </content>
/// <remarks>
///     The pipeline is the one of the raster output (the reports, the limits of the data and the scene, the size, the placement, the
///     missing-glyph report), and only the last step differs, so a call fails, warns, and sizes the picture exactly as the render of the same
///     options does. The painted-pixel limit counts the pixels of the embedded pictures, because nothing else is painted, and the positions
///     of the features are not reported, because they are positions in the pixels of a surface (<see cref="VegaLiteRenderOptions.PositionHandler"/>
///     is not called). The background is the one of the chart (<see cref="VegaLiteRenderOptions.Background"/>, else the background of the
///     chart, white by default), written as a rectangle under the chart. The export is internal: the typed model is not public yet, so the
///     viewer (the <c>.svg</c> output of the tool) reaches it through <c>InternalsVisibleTo</c>.
/// </remarks>
public sealed partial class VegaLiteDocument
{
    /// <summary>
    ///     Draws the chart as SVG at its natural size multiplied by <see cref="VegaLiteRenderOptions.Scale"/>, the size of the surface
    ///     <see cref="Render(VegaLiteRenderOptions?, CancellationToken)"/> returns for the same options.
    /// </summary>
    /// <param name="options">Optional render options; <see langword="null"/> uses the defaults.</param>
    /// <param name="cancellationToken">A token that stops the work.</param>
    /// <returns>The SVG document and the size of its picture.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the scaled size is outside 1 to <see cref="Surface.MaxDimension"/> on a side.</exception>
    /// <exception cref="ArgumentException">Thrown when <see cref="VegaLiteRenderOptions.Parameters"/> names a parameter that the document does not declare.</exception>
    /// <exception cref="OperationCanceledException">Thrown when the token is canceled before or during the work.</exception>
    /// <exception cref="VegaLiteRenderException">Thrown, with the location of the construct, when data is missing or invalid or a limit is exceeded.</exception>
    /// <exception cref="VegaLiteSpecException">Thrown, with the location of the construct, when an axis, scale or format property has an invalid value.</exception>
    /// <exception cref="VegaLiteUnsupportedFeatureException">Thrown when <see cref="VegaLiteRenderOptions.ThrowOnUnsupportedFeature"/> is set and the specification uses an unsupported feature.</exception>
    internal VegaLiteSvgPicture RenderSvg(VegaLiteRenderOptions? options = null, CancellationToken cancellationToken = default)
    {
        var effective = options ?? new VegaLiteRenderOptions();
        var plan = PrepareChartOrReport(effective, cancellationToken);
        var size = ValidateScaledSize(plan.Size, effective);
        ValidateParameters(effective);
        cancellationToken.ThrowIfCancellationRequested();
        var placement = ScenePlacement.Uniform(effective.Scale);
        return Run(effective, cancellationToken, plan, placement, (p, sink) =>
            BuildSvg(p, size.Width, size.Height, placement, effective, sink, cancellationToken));
    }

    /// <summary>
    ///     Draws the chart as SVG of an exact size: the natural chart is scaled uniformly to fit and centered, as
    ///     <see cref="Render(int, int, VegaLiteRenderOptions?, CancellationToken)"/> does.
    /// </summary>
    /// <param name="width">The width in pixels, from 1 to <see cref="Surface.MaxDimension"/>.</param>
    /// <param name="height">The height in pixels, from 1 to <see cref="Surface.MaxDimension"/>.</param>
    /// <param name="options">Optional render options; <see langword="null"/> uses the defaults.</param>
    /// <param name="cancellationToken">A token that stops the work.</param>
    /// <returns>The SVG document and the size of its picture, <paramref name="width"/> by <paramref name="height"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the size is outside 1 to <see cref="Surface.MaxDimension"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when <see cref="VegaLiteRenderOptions.Parameters"/> names a parameter that the document does not declare.</exception>
    /// <exception cref="OperationCanceledException">Thrown when the token is canceled before or during the work.</exception>
    /// <exception cref="VegaLiteRenderException">Thrown, with the location of the construct, when data is missing or invalid or a limit is exceeded.</exception>
    /// <exception cref="VegaLiteSpecException">Thrown, with the location of the construct, when an axis, scale or format property has an invalid value.</exception>
    /// <exception cref="VegaLiteUnsupportedFeatureException">Thrown when <see cref="VegaLiteRenderOptions.ThrowOnUnsupportedFeature"/> is set and the specification uses an unsupported feature.</exception>
    internal VegaLiteSvgPicture RenderSvg(int width, int height, VegaLiteRenderOptions? options = null, CancellationToken cancellationToken = default)
    {
        // Validate the cheap arguments before any work, as the raster overload does
        if (width < 1 || width > Surface.MaxDimension)
        {
            throw new ArgumentOutOfRangeException(nameof(width), width, $"The width must be between 1 and {Surface.MaxDimension}.");
        }

        if (height < 1 || height > Surface.MaxDimension)
        {
            throw new ArgumentOutOfRangeException(nameof(height), height, $"The height must be between 1 and {Surface.MaxDimension}.");
        }

        var effective = options ?? new VegaLiteRenderOptions();
        ValidateParameters(effective);
        cancellationToken.ThrowIfCancellationRequested();
        var plan = PrepareChartOrReport(effective, cancellationToken);
        var placement = ScenePlacement.Fit(plan.Size.Width, plan.Size.Height, width, height);
        return Run(effective, cancellationToken, plan, placement, (p, sink) =>
            BuildSvg(p, width, height, placement, effective, sink, cancellationToken));
    }

    /// <summary>
    ///     Builds the SVG of a plan at a placement.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="width">The picture width.</param>
    /// <param name="height">The picture height.</param>
    /// <param name="placement">The placement.</param>
    /// <param name="options">The effective options (the image resolver and the limits).</param>
    /// <param name="sink">The sink that records what the build finds: a picture the resolver did not resolve, a character SVG cannot carry.</param>
    /// <param name="cancellationToken">The token that stops the work.</param>
    /// <returns>The picture.</returns>
    /// <exception cref="VegaLiteRenderException">Thrown, located at the mark, when the chart draws more pictures than <see cref="VegaLiteLimits.MaxImages"/> or embeds more pixels than <see cref="VegaLiteLimits.MaxPaintedPixels"/>.</exception>
    private VegaLiteSvgPicture BuildSvg(ChartPlan plan, int width, int height, ScenePlacement placement, VegaLiteRenderOptions options, VegaLiteReportSink sink, CancellationToken cancellationToken)
    {
        // The pictures of the image mark are loaded while the document is built, as while a scene is painted, and every surface the resolver returned is released when the build ends
        using var images = new SceneImageSource(options.ImageResolver, options.Limits.MaxImages, (message, location, key) => sink.Warn(message, location, key));
        ReportStage("paint", finished: false);
        var document = SceneSvgBuilder.Build(plan.Scene, placement, width, height, Title, plan.Measurer, images, options.Limits.MaxPaintedPixels, sink, cancellationToken);
        ReportStage("paint", finished: true);
        return new VegaLiteSvgPicture(document, width, height);
    }
}
