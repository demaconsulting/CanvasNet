using System.Text.RegularExpressions;
using System.Xml;
using DemaConsulting.CanvasNet.Packaging;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     The checks of <see cref="SvgPictureSplicer"/> that keep a spliced picture inside the drawing: it refers to nothing
///     outside the document, and its root transform and a deferred <c>preserveAspectRatio</c> are read as SVG reads them.
/// </summary>
internal static partial class SvgPictureSplicer
{
    /// <summary>
    ///     A <c>url(...)</c> in a value whose target is not a fragment of the document.
    /// </summary>
    private static readonly Regex ExternalUrl = new(
        "url\\(\\s*['\"]?\\s*(?!#)[^)\\s'\"]",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    /// <summary>
    ///     A <c>data:</c> URI of a raster picture: the only resource a link of a spliced picture may name besides a fragment.
    /// </summary>
    private static readonly Regex RasterDataUri = new(
        "^data:image/(png|jpeg|gif|webp)[;,]",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    /// <summary>
    ///     A <c>transform</c> list: functions of the transform kinds with numbers only.
    /// </summary>
    private static readonly Regex TransformList = new(
        "^\\s*(?:(?:matrix|translate|scale|rotate|skewX|skewY)\\s*\\(\\s*[-+0-9.eE]+(?:\\s*,?\\s*[-+0-9.eE]+)*\\s*\\)\\s*,?\\s*)+$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    /// <summary>
    ///     Checks that a picture refers to nothing outside its own document, so that a reader of the drawing that holds it
    ///     loads nothing it was not shown: no <c>foreignObject</c>, no link to another file or to the network (an
    ///     <c>image</c>, <c>use</c>, <c>feImage</c>, and the like), and no <c>url()</c> that is not a fragment. A link of an
    ///     <c>a</c> element only navigates, and a <c>data:</c> URI of a raster picture is part of the document.
    /// </summary>
    /// <param name="svg">The SVG text of the picture.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="svg"/> is <see langword="null"/>.</exception>
    /// <exception cref="SpliceException">Thrown, naming the reference, when the picture refers to something outside its document, or when it is not well-formed.</exception>
    public static void CheckSelfContained(string svg)
    {
        ArgumentNullException.ThrowIfNull(svg);
        using var stream = new MemoryStream(new System.Text.UTF8Encoding(false).GetBytes(svg), false);
        using var reader = SafeXml.CreateReader(stream, MaxCharacters);
        try
        {
            var more = reader.Read();
            while (more)
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    more = reader.Read();
                    continue;
                }

                // A style sheet or a script is not carried, so what it refers to does not matter; Skip leaves the reader on the
                // node after the element, which is handled without another read
                var local = reader.NamespaceURI == SvgNamespace ? reader.LocalName : string.Empty;
                if (local is "style" or "script")
                {
                    reader.Skip();
                    more = !reader.EOF;
                    continue;
                }

                if (local == "foreignObject")
                {
                    throw new SpliceException("it holds a foreignObject element, which can load what the picture does not hold");
                }

                for (var attribute = reader.MoveToFirstAttribute(); attribute; attribute = reader.MoveToNextAttribute())
                {
                    if (reader.NamespaceURI != XmlnsNamespace && reader.Name != "xmlns")
                    {
                        RejectExternalValue(reader.LocalName, reader.NamespaceURI, reader.Value, local);
                    }
                }

                reader.MoveToElement();
                more = reader.Read();
            }
        }
        catch (XmlException ex)
        {
            throw new SpliceException($"the picture is not well-formed SVG: {ex.Message}");
        }
    }

    /// <summary>
    ///     Rejects an attribute value that refers outside the document.
    /// </summary>
    /// <param name="name">The local name of the attribute.</param>
    /// <param name="ns">The namespace of the attribute.</param>
    /// <param name="value">The value.</param>
    /// <param name="element">The local name of the element in the SVG namespace, or empty for an element of another namespace.</param>
    /// <exception cref="SpliceException">Thrown when the value is a link to a resource that is not part of the document, or a <c>url()</c> that is not a fragment.</exception>
    private static void RejectExternalValue(string name, string ns, string value, string element)
    {
        if (name == "href" && (ns.Length == 0 || ns == "http://www.w3.org/1999/xlink"))
        {
            var link = value.Trim();
            if (element != "a" && !link.StartsWith('#') && !RasterDataUri.IsMatch(link))
            {
                throw new SpliceException($"it refers to '{Shorten(link)}', which is not part of the document");
            }
        }
        else if (value.Contains("url(", StringComparison.OrdinalIgnoreCase) && ExternalUrl.IsMatch(value))
        {
            throw new SpliceException($"the {name} attribute refers to a resource that is not part of the document: '{Shorten(value)}'");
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

    /// <summary>
    ///     Checks the <c>transform</c> of the root of a picture.
    /// </summary>
    /// <param name="transform">The value.</param>
    /// <returns>The value, trimmed, or <see langword="null"/> for an empty one.</returns>
    /// <exception cref="SpliceException">Thrown when the value is not a list of transform functions with numbers.</exception>
    private static string? CheckTransform(string transform)
    {
        if (string.IsNullOrWhiteSpace(transform))
        {
            return null;
        }

        if (!TransformList.IsMatch(transform))
        {
            throw new SpliceException($"the transform '{Shorten(transform)}' of the picture is not a list of transform functions");
        }

        return transform.Trim();
    }

    /// <summary>
    ///     Resolves the <c>defer</c> keyword of the <c>preserveAspectRatio</c> of an <c>image</c> element that refers to an
    ///     SVG picture: the aspect of the picture's own root applies when it has one; otherwise the value after the keyword.
    /// </summary>
    /// <param name="imageAspect">The value of the <c>image</c> element, or <see langword="null"/>.</param>
    /// <param name="rootAspect">The value of the root of the picture, or <see langword="null"/>.</param>
    /// <returns>The value to fit the picture into the box with.</returns>
    private static string? ResolveDefer(string? imageAspect, string? rootAspect)
    {
        var tokens = (imageAspect ?? string.Empty).Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0 || tokens[0] != "defer")
        {
            return imageAspect;
        }

        return string.IsNullOrWhiteSpace(rootAspect) ? string.Join(' ', tokens.Skip(1)) : rootAspect;
    }
}
