using System.Text.RegularExpressions;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     The checks of <see cref="SvgPictureSplicer"/> that keep a spliced picture inside the drawing: it refers to nothing
///     outside the document, and it is small enough for the drawing that holds it to be read back.
/// </summary>
internal static partial class SvgPictureSplicer
{
    /// <summary>
    ///     A <c>data:</c> URI of a raster picture: the only resource a link of a spliced picture may name besides a fragment.
    /// </summary>
    private static readonly Regex RasterDataUri = new(
        "^data:image/(png|jpeg|gif|webp)[;,]",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    /// <summary>
    ///     How many nodes a picture has, how deep its tree is, and how many characters of embedded image data it holds.
    /// </summary>
    /// <param name="Elements">The number of elements the picture writes as (the root, a <c>title</c>, and a <c>desc</c> included).</param>
    /// <param name="Depth">The depth of the tree, the root being 1.</param>
    /// <param name="DataCharacters">The characters of the <c>href</c> values of its <c>image</c> and <c>feImage</c> elements that are <c>data:</c> URIs, as written, which the SVG reader charges to its image-data budget (see <see cref="SvgReadBudget"/>).</param>
    internal readonly record struct SpliceSize(int Elements, int Depth, long DataCharacters = 0);

    /// <summary>
    ///     Checks that a picture refers to nothing outside its own document, so that a reader of the drawing that holds it
    ///     loads nothing it was not shown: no link to another file or to the network (an <c>image</c> or an <c>feImage</c>),
    ///     and no paint whose <c>url()</c> names another document. A <c>data:</c> URI of a raster picture is part of the
    ///     document.
    /// </summary>
    /// <param name="picture">The typed model of the picture.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="picture"/> is <see langword="null"/>.</exception>
    /// <exception cref="SpliceException">Thrown, naming the reference, when the picture refers to something outside its document.</exception>
    /// <remarks>
    ///     What the model does not represent is not in the picture: a <c>foreignObject</c>, a script, and a link of a
    ///     <c>use</c> or of a <c>clip-path</c> to another file were dropped, with a finding, when the picture was read.
    /// </remarks>
    public static void CheckSelfContained(SvgDocument picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        var pending = new Stack<SvgNode>();
        pending.Push(picture.Root);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            var link = node switch
            {
                SvgImage image => image.Href,
                SvgFeImage feImage => feImage.Href,
                _ => null
            };
            if (link is { } reference)
            {
                RejectExternalLink(reference);
            }

            if (node is SvgElement element)
            {
                RejectExternalPaint("fill", element.Style.Fill);
                RejectExternalPaint("stroke", element.Style.Stroke);
            }

            foreach (var child in node.GetChildren())
            {
                pending.Push(child);
            }
        }
    }

    /// <summary>
    ///     Counts the elements of a picture and measures its depth, so the drawing that holds it can be kept within the limits
    ///     of the SVG reader (<see cref="SvgLimits.MaxElements"/> and <see cref="SvgLimits.MaxDepth"/>).
    /// </summary>
    /// <param name="picture">The typed model of the picture.</param>
    /// <returns>The size of the picture.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="picture"/> is <see langword="null"/>.</exception>
    public static SpliceSize Measure(SvgDocument picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        var elements = 0;
        var depth = 0;
        long data = 0;
        var pending = new Stack<(SvgNode Node, int Depth)>();
        pending.Push((picture.Root, 1));
        while (pending.Count > 0)
        {
            var (node, level) = pending.Pop();
            if (node is SvgTextRun)
            {
                continue;
            }

            elements += 1 + ((node as SvgElement)?.Title is null ? 0 : 1) + ((node as SvgElement)?.Description is null ? 0 : 1);
            depth = Math.Max(depth, level);
            data += SvgReadBudget.ImageDataCharacters(node);
            foreach (var child in node.GetChildren())
            {
                pending.Push((child, level + 1));
            }
        }

        return new SpliceSize(elements, depth, data);
    }

    /// <summary>
    ///     Rejects a link that names something other than a fragment of the document or a raster picture it carries.
    /// </summary>
    /// <param name="link">The link of an <c>image</c> or <c>feImage</c>.</param>
    /// <exception cref="SpliceException">Thrown when the link names a resource that is not part of the document.</exception>
    private static void RejectExternalLink(SvgHref link)
    {
        if (link.Kind != SvgHrefKind.Fragment && !RasterDataUri.IsMatch(link.Raw))
        {
            throw new SpliceException($"it refers to '{Shorten(link.Raw)}', which is not part of the document");
        }
    }

    /// <summary>
    ///     Rejects a paint whose <c>url()</c> names another document.
    /// </summary>
    /// <param name="property">The name of the property, for the message.</param>
    /// <param name="paint">The value of the property.</param>
    /// <exception cref="SpliceException">Thrown when the paint refers to a resource that is not part of the document.</exception>
    private static void RejectExternalPaint(string property, SvgValue<SvgPaint> paint)
    {
        if (paint is { Kind: SvgValueKind.Value, Value: SvgPaintReference { ExternalUrl: { } url } })
        {
            throw new SpliceException($"the {property} attribute refers to a resource that is not part of the document: '{Shorten(url)}'");
        }
    }

    /// <summary>
    ///     Shortens a value for a message.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The value, or its first 60 characters and an ellipsis.</returns>
    private static string Shorten(string value)
    {
        return value.Length <= 60 ? value : value[..60] + "...";
    }
}
