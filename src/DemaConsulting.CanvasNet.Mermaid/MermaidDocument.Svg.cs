using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Mermaid.Scenegraph;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.Mermaid;

/// <summary>
///     A diagram drawn as SVG: the typed document and the size of its picture in pixels.
/// </summary>
/// <param name="Document">The typed SVG document, drawn at device pixels of the picture.</param>
/// <param name="Width">The width of the picture in pixels, the size <see cref="MermaidDocument.Render(MermaidRenderOptions?, CancellationToken)"/> gives the surface.</param>
/// <param name="Height">The height of the picture in pixels.</param>
internal sealed record MermaidSvgPicture(SvgDocument Document, int Width, int Height)
{
    /// <summary>
    ///     Writes the document as SVG text.
    /// </summary>
    /// <returns>The SVG text (UTF-8 content, no XML declaration), the same for the same diagram and options.</returns>
    public string ToSvgText() => SvgWriter.WriteToString(Document);
}

/// <content>
///     The SVG export of the document: the same pipeline as <see cref="Render(MermaidRenderOptions?, CancellationToken)"/>,
///     with the scene written to the typed SVG model instead of onto a surface.
/// </content>
/// <remarks>
///     The pipeline is the one of the raster output (the reports, the limits of the layout, the size, the placement), and
///     only the last step differs, so a call fails, warns, and sizes the picture exactly as the render of the same options
///     does; the painted-pixel limit counts the pixels of the embedded pictures, because nothing else is painted, and the
///     positions of the features are not reported, because they are positions in the pixels of a surface. Without a
///     background the picture is transparent, as Mermaid's own SVG is. The export is internal: the typed model is not
///     public yet, so the viewer (the <c>.svg</c> output of the tool) reaches it through <c>InternalsVisibleTo</c>.
/// </remarks>
public sealed partial class MermaidDocument
{
    /// <summary>
    ///     Draws the diagram as SVG at its natural size multiplied by <see cref="MermaidRenderOptions.Scale"/>, the size of
    ///     the surface <see cref="Render(MermaidRenderOptions?, CancellationToken)"/> returns for the same options.
    /// </summary>
    /// <param name="options">Optional render options; <see langword="null"/> uses the defaults. A background with zero alpha leaves the picture transparent.</param>
    /// <param name="cancellationToken">A token that stops the work.</param>
    /// <returns>The SVG document and the size of its picture.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the scaled size is outside 1 to <see cref="Surface.MaxDimension"/> on a side.</exception>
    /// <exception cref="OperationCanceledException">Thrown when the token is canceled before or during the work.</exception>
    /// <exception cref="MermaidRenderException">Thrown, located, when a limit is exceeded or the layout fails.</exception>
    /// <exception cref="MermaidUnsupportedFeatureException">Thrown when <see cref="MermaidRenderOptions.ThrowOnUnsupportedFeature"/> is set and the diagram uses an unsupported feature (or its type is not drawn).</exception>
    internal MermaidSvgPicture RenderSvg(MermaidRenderOptions? options = null, CancellationToken cancellationToken = default)
    {
        var effective = options ?? new MermaidRenderOptions();
        cancellationToken.ThrowIfCancellationRequested();
        return Run(effective, cancellationToken, (scene, context) =>
        {
            var size = ScaledSize(scene, effective.Scale);
            return BuildSvg(scene, size.Width, size.Height, ScenePlacement.Uniform(scene.ViewBox, effective.Scale), context);
        });
    }

    /// <summary>
    ///     Draws the diagram as SVG of an exact size: the natural diagram is scaled uniformly to fit and centered, as
    ///     <see cref="Render(int, int, MermaidRenderOptions?, CancellationToken)"/> does.
    /// </summary>
    /// <param name="width">The width in pixels, from 1 to <see cref="Surface.MaxDimension"/>.</param>
    /// <param name="height">The height in pixels, from 1 to <see cref="Surface.MaxDimension"/>.</param>
    /// <param name="options">Optional render options; <see langword="null"/> uses the defaults.</param>
    /// <param name="cancellationToken">A token that stops the work.</param>
    /// <returns>The SVG document and the size of its picture, <paramref name="width"/> by <paramref name="height"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the size is outside 1 to <see cref="Surface.MaxDimension"/>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when the token is canceled before or during the work.</exception>
    /// <exception cref="MermaidRenderException">Thrown, located, when a limit is exceeded or the layout fails.</exception>
    /// <exception cref="MermaidUnsupportedFeatureException">Thrown when <see cref="MermaidRenderOptions.ThrowOnUnsupportedFeature"/> is set and the diagram uses an unsupported feature (or its type is not drawn).</exception>
    internal MermaidSvgPicture RenderSvg(int width, int height, MermaidRenderOptions? options = null, CancellationToken cancellationToken = default)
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

        var effective = options ?? new MermaidRenderOptions();
        cancellationToken.ThrowIfCancellationRequested();
        return Run(effective, cancellationToken, (scene, context) =>
            BuildSvg(scene, width, height, ScenePlacement.Fit(scene.ViewBox, width, height), context));
    }

    /// <summary>
    ///     Builds the SVG of a scene at a placement, over the background of the call.
    /// </summary>
    /// <param name="scene">The scene.</param>
    /// <param name="width">The picture width.</param>
    /// <param name="height">The picture height.</param>
    /// <param name="placement">The placement.</param>
    /// <param name="context">The context of the call.</param>
    /// <returns>The picture.</returns>
    private MermaidSvgPicture BuildSvg(Scene scene, int width, int height, ScenePlacement placement, DiagramRenderContext context)
    {
        // The accessibility title is the text alternative of the picture, else the title of the diagram
        var title = string.IsNullOrWhiteSpace(AccTitle) ? Title : AccTitle;
        var document = SceneSvgBuilder.Build(
            scene,
            placement,
            width,
            height,
            context.Options.Background,
            title,
            context.Fonts,
            context.Options.Limits.MaxPaintedPixels,
            context.Sink,
            context.CancellationToken);
        return new MermaidSvgPicture(document, width, height);
    }
}
