namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     A picture a link produced as SVG instead of pixels: what <see cref="SvgFlattener"/> splices into a drawing.
/// </summary>
/// <param name="Svg">The SVG text of the picture (UTF-8 content, no XML declaration).</param>
/// <param name="Width">The width in pixels of the picture, the size its raster picture would have.</param>
/// <param name="Height">The height in pixels of the picture, the size its raster picture would have.</param>
/// <param name="Format">The format name of the linked file, for example <c>mermaid</c>.</param>
internal sealed record VectorPicture(string Svg, int Width, int Height, string Format);

/// <summary>
///     The hand-off through which the image source of a resolver returns the SVG of a picture it draws for a link, beside
///     the (one-pixel) surface the resolver contract asks for.
/// </summary>
/// <remarks>
///     <para>
///         <see cref="SvgFlattener"/> draws each link through the resolver of <c>canvasnet render</c>, so that the file
///         access policy, the fragment rules, the limits, and the notes are the resolver's. To keep a picture as vector it
///         <see cref="Arm"/>s the sink for the one link it asks for; the source that draws a link of a kind that can be
///         written as SVG then <see cref="TryClaim"/>s the sink, writes the SVG with the options it would draw the pixels
///         with, <see cref="Store"/>s it, and returns a surface of one pixel. The pictures that picture shows in turn (a
///         node of a diagram) are drawn after the claim, so they are drawn as pixels as always.
///     </para>
///     <para>Not thread-safe: one sink serves one flatten.</para>
/// </remarks>
internal sealed class VectorSink
{
    /// <summary>
    ///     The picture that was stored and not yet taken.
    /// </summary>
    private VectorPicture? _stored;

    /// <summary>
    ///     Gets a value indicating whether the next link that can be written as SVG is claimed.
    /// </summary>
    public bool Armed { get; private set; }

    /// <summary>
    ///     Arms the sink for the next link, and forgets a picture that was not taken.
    /// </summary>
    public void Arm()
    {
        Armed = true;
        _stored = null;
    }

    /// <summary>
    ///     Disarms the sink: no link is claimed until it is armed again.
    /// </summary>
    public void Disarm()
    {
        Armed = false;
    }

    /// <summary>
    ///     Claims the sink for the link being drawn: the first claim after <see cref="Arm"/> wins, so a picture drawn inside
    ///     it is drawn as pixels.
    /// </summary>
    /// <returns><see langword="true"/> when the sink was armed; it is disarmed now.</returns>
    public bool TryClaim()
    {
        if (!Armed)
        {
            return false;
        }

        Armed = false;
        return true;
    }

    /// <summary>
    ///     Stores the SVG of the claimed link.
    /// </summary>
    /// <param name="picture">The picture.</param>
    public void Store(VectorPicture picture)
    {
        _stored = picture;
    }

    /// <summary>
    ///     Takes the stored picture.
    /// </summary>
    /// <returns>The picture, or <see langword="null"/> when none was stored since <see cref="Arm"/>.</returns>
    public VectorPicture? Take()
    {
        var picture = _stored;
        _stored = null;
        return picture;
    }
}
