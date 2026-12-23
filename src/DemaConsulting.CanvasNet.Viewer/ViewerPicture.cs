using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.ImageSources;

namespace DemaConsulting.CanvasNet.Viewer;

/// <summary>
///     What a picture rendered by <see cref="CanvasNetViewer.RenderPicture(Stream, DemaConsulting.FileScope.ContentLocation, ViewerRenderOptions?)"/>
///     is made of.
/// </summary>
public enum ViewerPictureKind
{
    /// <summary>
    ///     SVG text (<see cref="ViewerPicture.Svg"/>): the source is vector (Mermaid, PlantUML, Vega-Lite, MathML, or an SVG
    ///     drawing flattened in memory) and is returned without being rasterized, with its text kept as text.
    /// </summary>
    Vector,

    /// <summary>
    ///     Pixels (<see cref="ViewerPicture.Surface"/>): the source is pixels by nature (a PDF page, a slide, a Visio page,
    ///     a shaded OpenSCAD model, a raster file).
    /// </summary>
    Pixels,
}

/// <summary>
///     A source rendered from memory: SVG text for a vector source, a pixel surface for every other, with its notes.
/// </summary>
/// <remarks>
///     <para>
///         <b>Kind is authoritative.</b> A host asks <see cref="Kind"/> and reads <see cref="Svg"/> or
///         <see cref="Surface"/>: the other one is <see langword="null"/>. The kind follows the source, not the options:
///         the same file gives the same kind every time. <see cref="Width"/> and <see cref="Height"/> are the natural size
///         of the picture (times the scale or at the requested size) and equal what
///         <see cref="CanvasNetViewer.Render(Stream, DemaConsulting.FileScope.ContentLocation, ViewerRenderOptions?)"/>
///         gives for the same options, so a host keeps one layout for both routes (with both a width and a height, a vector
///         picture is the size that fits the box, where a render pads to the box).
///     </para>
///     <para>
///         The SVG text is deterministic: the same source and options give the same text, whatever the machine, the
///         current directory or the time. A vector picture is transparent unless <see cref="ViewerRenderOptions.Background"/>
///         is set. The instance owns the surface of a pixel picture: dispose it. It is safe to read from any thread, but
///         the surface is not.
///     </para>
/// </remarks>
public sealed class ViewerPicture : IDisposable
{
    /// <summary>The image of a pixel picture, which owns its surface, or <see langword="null"/>.</summary>
    private readonly ViewerImage? _image;

    /// <summary>
    ///     Initializes a vector picture.
    /// </summary>
    /// <param name="format">The format name.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="svg">The SVG text.</param>
    /// <param name="diagnostics">The notes.</param>
    /// <param name="echo">The lines the files printed.</param>
    internal ViewerPicture(
        string format,
        int width,
        int height,
        string svg,
        IReadOnlyList<ImageSourceDiagnostic> diagnostics,
        IReadOnlyList<string> echo)
    {
        Kind = ViewerPictureKind.Vector;
        Format = format;
        Width = width;
        Height = height;
        Svg = svg;
        Diagnostics = diagnostics;
        Echo = echo;
        Page = 1;
        PageCount = 1;
    }

    /// <summary>
    ///     Initializes a pixel picture that takes over a rendered image.
    /// </summary>
    /// <param name="image">The image; this picture disposes it.</param>
    internal ViewerPicture(ViewerImage image)
    {
        _image = image;
        Kind = ViewerPictureKind.Pixels;
        Format = image.Format;
        Width = image.Surface.Width;
        Height = image.Surface.Height;
        Diagnostics = image.Diagnostics;
        Echo = image.Echo;
        Page = image.Page;
        PageCount = image.PageCount;
    }

    /// <summary>
    ///     Gets what the picture is made of.
    /// </summary>
    public ViewerPictureKind Kind { get; }

    /// <summary>
    ///     Gets the format name of the source: <c>mermaid</c>, <c>plantuml</c>, <c>vega-lite</c>, <c>mathml</c>,
    ///     <c>svg</c>, <c>pdf</c>, <c>pptx</c>, <c>vsdx</c>, <c>scad</c>, <c>png</c>, and so on.
    /// </summary>
    public string Format { get; }

    /// <summary>
    ///     Gets the width of the picture in pixels.
    /// </summary>
    public int Width { get; }

    /// <summary>
    ///     Gets the height of the picture in pixels.
    /// </summary>
    public int Height { get; }

    /// <summary>
    ///     Gets the SVG text of a vector picture (UTF-8 content, no XML declaration), or <see langword="null"/> for pixels.
    /// </summary>
    public string? Svg { get; }

    /// <summary>
    ///     Gets the pixels of a pixel picture, or <see langword="null"/> for a vector picture. The picture owns the surface
    ///     and disposes it.
    /// </summary>
    public Surface? Surface => _image?.Surface;

    /// <summary>
    ///     Gets the notes of the render, in order: those of the fragment, of the source, and of the files it links.
    /// </summary>
    public IReadOnlyList<ImageSourceDiagnostic> Diagnostics { get; }

    /// <summary>
    ///     Gets the lines the rendered files printed (the <c>echo</c> output of models).
    /// </summary>
    public IReadOnlyList<string> Echo { get; }

    /// <summary>
    ///     Gets the 1-based page that was drawn (1 for a source without pages).
    /// </summary>
    public int Page { get; }

    /// <summary>
    ///     Gets the number of pages the source has (1 for a source without pages).
    /// </summary>
    public int PageCount { get; }

    /// <summary>
    ///     Disposes the surface of a pixel picture.
    /// </summary>
    public void Dispose() => _image?.Dispose();
}

/// <summary>
///     A source rendered from memory as SVG text, from
///     <see cref="CanvasNetViewer.RenderSvg(Stream, DemaConsulting.FileScope.ContentLocation, ViewerRenderOptions?)"/>.
/// </summary>
/// <param name="Text">The SVG text (UTF-8 content, no XML declaration), deterministic, with its text kept as text.</param>
/// <param name="Width">The width of the picture in pixels.</param>
/// <param name="Height">The height of the picture in pixels.</param>
/// <param name="Format">The format name of the source: <c>mermaid</c>, <c>plantuml</c>, <c>vega-lite</c>, <c>mathml</c>, or <c>svg</c>.</param>
/// <param name="Diagnostics">The notes of the render, in order.</param>
public sealed record ViewerSvg(string Text, int Width, int Height, string Format, IReadOnlyList<ImageSourceDiagnostic> Diagnostics);
