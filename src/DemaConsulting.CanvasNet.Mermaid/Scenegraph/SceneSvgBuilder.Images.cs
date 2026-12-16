using System.Globalization;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.Mermaid.Scenegraph;

/// <content>
///     Pictures: an <c>image</c> in the box of the picture whose <c>href</c> is a PNG <c>data:</c> URI of the picture at the
///     device size of the box.
/// </content>
/// <remarks>
///     <b>Pictures.</b> The loader of the scene is asked for the picture at the same whole-pixel size as the painter asks (the
///     device box, snapped outward), a picture that comes back at another size is stretched to it, and the picture is
///     embedded as PNG, so the SVG does not depend on a file next to it. The box of the <c>image</c> is that snapped box
///     (in the units of the enclosing group), with the aspect ratio not preserved as in Mermaid's own <c>image</c>, so the
///     picture lands on the pixels the raster output paints; at another size the picture is at most a device pixel larger
///     than the box of its node on each side. The pixels of the pictures count against
///     <see cref="MermaidLimits.MaxPaintedPixels"/> (the pictures are the memory of the file, as painted pixels are the
///     memory of a surface), and a picture that cannot be loaded is reported, because the file would otherwise lose it
///     without a word.
/// </remarks>
internal sealed partial class SceneSvgBuilder
{
    /// <summary>
    ///     Adds the <c>image</c> of a picture item, when the painter would draw it.
    /// </summary>
    /// <param name="nodes">The nodes of the enclosing group.</param>
    /// <param name="item">The picture item.</param>
    /// <param name="placement">The placement.</param>
    /// <exception cref="MermaidRenderException">Thrown when the pictures would pass the limit of pixels.</exception>
    private void AddImage(List<SvgNode> nodes, SceneImage item, ScenePlacement placement)
    {
        if (!(item.Opacity > 0))
        {
            return;
        }

        // The device box, snapped outward to whole pixels as the painter does
        var left = (item.Box.X * placement.Scale) + placement.OffsetX;
        var top = (item.Box.Y * placement.Scale) + placement.OffsetY;
        var right = left + (item.Box.Width * placement.Scale);
        var bottom = top + (item.Box.Height * placement.Scale);
        if (!ScenePainter.IsBounded(left, top, right, bottom))
        {
            return;
        }

        var x0 = (int)Math.Floor(left);
        var y0 = (int)Math.Floor(top);
        var width = (int)Math.Ceiling(right) - x0;
        var height = (int)Math.Ceiling(bottom) - y0;
        if (width < 1 || height < 1)
        {
            return;
        }

        if (width > Surface.MaxDimension || height > Surface.MaxDimension)
        {
            ReportUnresolved(item, "its box is larger than the largest picture");
            return;
        }

        if (_images is null)
        {
            ReportUnresolved(item, "the diagram has no picture loader");
            return;
        }

        // The pixels are charged before the picture is loaded, as the painter charges them before it draws
        var pixels = (long)width * height;
        if (_embedded + pixels > _maxEmbeddedPixels)
        {
            throw new MermaidRenderException(
                MermaidDiagnosticCodes.LimitExceeded,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"embedding the pictures of the diagram would embed more than the limit of {_maxEmbeddedPixels} pixels (MermaidLimits.MaxPaintedPixels)"),
                item.Location,
                "render at a smaller scale or size, or raise MermaidLimits.MaxPaintedPixels");
        }

        _embedded += pixels;
        using var picture = _images.Load(item.Href, width, height);
        if (picture is null)
        {
            ReportUnresolved(item, "the picture could not be loaded");
            return;
        }

        var href = EncodePng(picture, width, height);
        var style = new SvgStyle();
        if (item.Opacity < 1)
        {
            style.Opacity = SvgValue<float>.Of((float)item.Opacity);
        }

        // The picture fills the box the painter fills: the device box snapped outward to whole pixels, in the units of the
        // enclosing group, so the picture is drawn at the pixels of the raster output
        nodes.Add(new SvgImage
        {
            X = SvgLength.User((float)((x0 - placement.OffsetX) / placement.Scale)),
            Y = SvgLength.User((float)((y0 - placement.OffsetY) / placement.Scale)),
            Width = SvgLength.User((float)(width / placement.Scale)),
            Height = SvgLength.User((float)(height / placement.Scale)),
            AspectRatio = new SvgAspectRatio(SvgAlign.None, false),
            Href = SvgHref.Parse(href),
            Style = _pool.Intern(style),
            Class = RoleClass(item.Role),
        });
    }

    /// <summary>
    ///     Encodes a picture as a PNG <c>data:</c> URI at the size of its box.
    /// </summary>
    /// <param name="picture">The picture as the loader returned it.</param>
    /// <param name="width">The width of the box in pixels.</param>
    /// <param name="height">The height of the box in pixels.</param>
    /// <returns>The URI.</returns>
    private static string EncodePng(Surface picture, int width, int height)
    {
        // A raster comes back at its own size and is stretched to the box, as the painter stretches it
        using var stretched = picture.Width == width && picture.Height == height ? null : picture.Resize(width, height);
        using var stream = new MemoryStream();
        PngCodec.Save(stretched ?? picture, stream);
        return "data:image/png;base64," + Convert.ToBase64String(stream.GetBuffer(), 0, (int)stream.Length);
    }

    /// <summary>
    ///     Reports a picture that is not written.
    /// </summary>
    /// <param name="item">The picture item.</param>
    /// <param name="reason">Why the picture is not written.</param>
    private void ReportUnresolved(SceneImage item, string reason) =>
        _sink.Warn(
            MermaidDiagnosticCodes.ImageUnresolved,
            $"the SVG export does not write a picture: {reason}",
            item.Location,
            "check the link of the picture and the file access of the render");
}
