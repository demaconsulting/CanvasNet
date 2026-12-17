using System.Globalization;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.VegaLite.Scenegraph;

/// <content>
///     Pictures: an <c>image</c> in the box the painter draws the picture in, whose <c>href</c> is a PNG <c>data:</c> URI of the picture the
///     resolver gave.
/// </content>
/// <remarks>
///     <para>
///         <b>The same picture, in the same box.</b> The builder asks the loader of the render (<see cref="SceneImageSource"/>) for the
///         picture exactly as the painter does (the size of the box in device pixels, the kind of picture the resolver says it is, the
///         limit of resolver calls and the report of a link that is not resolved), and works the box out with the painter's own rules
///         (<see cref="ScenePainter.TryPlace"/>: the aspect rule, the anchor, a picture of its natural size), so the <c>image</c> has
///         the box the raster picture has. The box is written as it is in the units of the enclosing group with the aspect ratio
///         not preserved, because the fitting is already done.
///     </para>
///     <para>
///         <b>The picture is embedded at the size the resolver gave it</b>, not stretched to the box, so a viewer scales it as it
///         scales any image, and a picture that was not smoothed is written with <c>image-rendering: pixelated</c>. Its opacity is the
///         opacity of the element. A picture that the loader gives again (an icon for every point) is encoded once, but it is
///         written in each <c>image</c> that shows it, so the file grows with the number of pictures drawn.
///     </para>
///     <para>
///         <b>Size limits.</b> An embedded picture is also bounded by what the SVG reader accepts, so the file this builder writes can be
///         read back: one picture may be at most <see cref="MaxImageCharacters"/> characters as a data URI (the longest attribute,
///         <c>SvgLimits.MaxAttributeLength</c>), and all the copies of all pictures together at most <see cref="MaxEmbeddedCharacters"/>
///         (<c>SvgLimits.MaxDocumentCharacters</c>). Each is a deterministic <see cref="VegaLiteRenderException"/> that names the limit and the
///         item; the whole document is checked against the same total when it is written (<see cref="VegaLiteSvgPicture.ToSvgText"/>).
///     </para>
///     <para>
///         <b>Limits.</b> The pixels of every embedded picture count against <see cref="VegaLiteLimits.MaxPaintedPixels"/> (the
///         pictures are the memory of the file, as painted pixels are the memory of a surface), and the failure names that limit. A
///         chart without a resolver draws no picture (and reports <c>vl-mark-image</c>, as for pixels); a picture the resolver does not
///         give is reported by the loader (<c>vl-mark-image-unresolved</c>) and not written.
///     </para>
/// </remarks>
internal sealed partial class SceneSvgBuilder
{
    /// <summary>The most characters of one picture as a data URI: the longest attribute the SVG reader accepts.</summary>
    internal const int MaxImageCharacters = SvgLimits.MaxAttributeLength;

    /// <summary>The most characters the data URIs of all the images of a document may have together: the size limit of an SVG document.</summary>
    internal const int MaxEmbeddedCharacters = SvgLimits.MaxDocumentCharacters;

    /// <summary>
    ///     Adds the <c>image</c> of a picture item, when the painter would draw it.
    /// </summary>
    /// <param name="nodes">The nodes of the enclosing group.</param>
    /// <param name="item">The picture item.</param>
    /// <param name="location">The location of the enclosing group.</param>
    /// <exception cref="VegaLiteRenderException">Thrown when the pictures would pass the limit of pixels, the chart draws more pictures than <see cref="VegaLiteLimits.MaxImages"/>, a picture passes <see cref="MaxImageCharacters"/>, or the pictures pass <see cref="MaxEmbeddedCharacters"/>.</exception>
    private void AddImage(List<SvgNode> nodes, SceneImage item, VegaLiteLocation location)
    {
        if (_images is null || !_images.HasResolver || item.Opacity <= 0 || item.Url.Length == 0 || !ScenePainter.IsBoundedAt(_scale, item.X, item.Y))
        {
            return;
        }

        var given = (Width: item.Width, Height: item.Height);
        if (!ScenePainter.IsValidLength(given.Width) || !ScenePainter.IsValidLength(given.Height) || given.Width == 0 || given.Height == 0)
        {
            return;
        }

        // The size of the box that is known, in device pixels, which is what the resolver is asked for
        var requestWidth = given.Width ?? given.Height ?? ScenePainter.NaturalDevicePixels;
        var requestHeight = given.Height ?? given.Width ?? ScenePainter.NaturalDevicePixels;
        var pixelWidth = ScenePainter.ToDevicePixels(requestWidth * _scale);
        var pixelHeight = ScenePainter.ToDevicePixels(requestHeight * _scale);
        var surface = _images.Get(item.Url, pixelWidth, pixelHeight, item.Source, out var naturalSize);
        if (surface is null || !ScenePainter.TryPlace(item, given, surface, (pixelWidth, pixelHeight), _scale, naturalSize, out var box) || !Writable(box.X, box.Y, box.Width, box.Height))
        {
            return;
        }

        // The pixels are charged before the picture is encoded, as the painter charges them before it draws
        var pixels = (long)surface.Width * surface.Height;
        if (_embedded + pixels > _maxEmbeddedPixels)
        {
            throw new VegaLiteRenderException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The chart embeds more than the limit of {_maxEmbeddedPixels} pixels of pictures (VegaLiteLimits.MaxPaintedPixels): the '{item.Role}' item was not written; reduce the pictures or raise the limit."),
                item.Source.IsKnown ? item.Source : location);
        }

        _embedded += pixels;
        if (!_encoded.TryGetValue(surface, out var href))
        {
            href = EncodePng(surface);
            if (href.Length > MaxImageCharacters)
            {
                throw new VegaLiteRenderException(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"The picture of the '{item.Role}' item is {href.Length} characters as an embedded PNG, more than the {MaxImageCharacters} of one SVG attribute (the limit of the SVG format, SvgLimits.MaxAttributeLength): it was not written; use a smaller or simpler picture."),
                    item.Source.IsKnown ? item.Source : location);
            }

            _encoded.Add(surface, href);
        }

        // A picture that is shown again is written again (each image carries its own data), so every copy is charged
        _embeddedCharacters += href.Length;
        if (_embeddedCharacters > MaxEmbeddedCharacters)
        {
            throw new VegaLiteRenderException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The embedded pictures of the chart pass {MaxEmbeddedCharacters} characters (the size limit of an SVG document, SvgLimits.MaxDocumentCharacters): the '{item.Role}' item was not written; draw fewer or smaller pictures."),
                item.Source.IsKnown ? item.Source : location);
        }

        var style = new SvgStyle();
        if (item.Opacity < 1)
        {
            style.Opacity = SvgValue<float>.Of((float)Math.Clamp(item.Opacity, 0, 1));
        }

        if (!item.Smooth)
        {
            style.ImageRendering = SvgValue<SvgImageRendering>.Of(SvgImageRendering.Pixelated);
        }

        nodes.Add(new SvgImage
        {
            X = SvgLength.User((float)box.X),
            Y = SvgLength.User((float)box.Y),
            Width = SvgLength.User((float)box.Width),
            Height = SvgLength.User((float)box.Height),
            AspectRatio = new SvgAspectRatio(SvgAlign.None, false),
            Href = SvgHref.Parse(href),
            Style = _pool.Intern(style),
            Class = RoleClass(item.Role),
        });
    }

    /// <summary>
    ///     Encodes a picture as a PNG <c>data:</c> URI at its own size.
    /// </summary>
    /// <param name="picture">The picture as the loader returned it.</param>
    /// <returns>The URI.</returns>
    private static string EncodePng(Surface picture)
    {
        using var stream = new MemoryStream();
        PngCodec.Save(picture, stream);
        return "data:image/png;base64," + Convert.ToBase64String(stream.GetBuffer(), 0, (int)stream.Length);
    }
}
