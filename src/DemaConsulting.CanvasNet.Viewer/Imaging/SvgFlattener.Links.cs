using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     The links of <see cref="SvgFlattener"/>: which <c>image</c> elements of the typed model of the drawing link a file,
///     and how a link is classified and rebased.
/// </summary>
public static partial class SvgFlattener
{
    /// <summary>
    ///     The prefix of a replaced link.
    /// </summary>
    internal const string DataUriPrefix = "data:image/png;base64,";

    /// <summary>
    ///     The link of one <c>image</c> element of a drawing.
    /// </summary>
    /// <param name="Href">The link as the SVG renderer reads it: white space and control characters trimmed.</param>
    /// <param name="Line">The 1-based line of the element in the drawing, or 0 when unknown.</param>
    internal sealed record ImageLink(string Href, int Line);

    /// <summary>
    ///     Finds the link of every <c>image</c> element of a drawing.
    /// </summary>
    /// <param name="document">The typed model of the drawing.</param>
    /// <returns>
    ///     The links in document order: for each <c>image</c> element that has an <c>href</c> (or an <c>xlink:href</c> when
    ///     it has no <c>href</c>, as the reader takes it), its link and its line. An element the model does not keep (inside a
    ///     <c>foreignObject</c> or an unknown element) has none.
    /// </returns>
    internal static List<ImageLink> FindImageLinks(SvgDocument document)
    {
        var links = new List<ImageLink>();
        foreach (var node in InDocumentOrder(document.Root))
        {
            if (node is SvgImage { Href: { Raw.Length: > 0 } href } image)
            {
                links.Add(new ImageLink(href.Raw, document.Notes.LineOf(image)));
            }
        }

        return links;
    }

    /// <summary>
    ///     Enumerates a node and its descendants in document order, without recursion.
    /// </summary>
    /// <param name="root">The first node.</param>
    /// <returns>The nodes, each before its children.</returns>
    private static IEnumerable<SvgNode> InDocumentOrder(SvgNode root)
    {
        var pending = new Stack<SvgNode>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            yield return node;
            foreach (var child in node.GetChildren().Reverse())
            {
                pending.Push(child);
            }
        }
    }

    /// <summary>
    ///     How the <c>image</c> elements of a drawing use one link.
    /// </summary>
    /// <param name="Placeable">Whether every element that uses the link gives its box as absolute numbers, so a splice can place its picture.</param>
    /// <param name="Uses">The number of elements that use the link.</param>
    /// <param name="Depth">The depth of the deepest of them, the root being 1.</param>
    private sealed record ImageUse(bool Placeable, int Uses, int Depth);

    /// <summary>
    ///     Makes the test that tells whether the picture of a link that can be kept as vector is also drawn as pixels,
    ///     because a splice of it into the copy cannot be done: an element that uses the link places it where a splice
    ///     cannot read, or the copy would be deeper, or have more elements, than the SVG reader accepts.
    /// </summary>
    /// <param name="document">The typed model of the drawing.</param>
    /// <returns>The test, which takes the link and the size of its picture; the drawing is read once, when it is first asked.</returns>
    private static Func<string, SvgPictureSplicer.SpliceSize, bool> NeedsPixels(SvgDocument document)
    {
        Dictionary<string, ImageUse>? uses = null;
        var elements = 0;
        return (href, size) =>
        {
            if (uses is null)
            {
                uses = ImageUses(document);
                elements = SvgPictureSplicer.Measure(document).Elements;
            }

            return !uses.TryGetValue(href, out var use)
                   || !use.Placeable
                   || use.Depth + 1 + size.Depth > SvgLimits.MaxDepth
                   || elements + ((long)use.Uses * (size.Elements + 3)) > SvgLimits.MaxElements;
        };
    }

    /// <summary>
    ///     Finds how each link of a drawing is used by its <c>image</c> elements.
    /// </summary>
    /// <param name="document">The typed model of the drawing.</param>
    /// <returns>The use of each link, by the link as the renderer reads it.</returns>
    private static Dictionary<string, ImageUse> ImageUses(SvgDocument document)
    {
        var result = new Dictionary<string, ImageUse>(StringComparer.Ordinal);
        var pending = new Stack<(SvgNode Node, int Depth)>();
        pending.Push((document.Root, 1));
        while (pending.Count > 0)
        {
            var (node, depth) = pending.Pop();
            if (node is SvgImage { Href: { Raw.Length: > 0 } href } image)
            {
                var placeable = SvgPictureSplicer.TryReadBox(image, out _);
                result[href.Raw] = result.TryGetValue(href.Raw, out var seen)
                    ? new ImageUse(seen.Placeable && placeable, seen.Uses + 1, Math.Max(seen.Depth, depth))
                    : new ImageUse(placeable, 1, depth);
            }

            foreach (var child in node.GetChildren())
            {
                pending.Push((child, depth + 1));
            }
        }

        return result;
    }
    /// <summary>
    ///     Tells whether a drawing has an element with a position binding (an attribute in the CanvasNet namespace).
    /// </summary>
    /// <param name="document">The typed model of the drawing.</param>
    /// <returns><see langword="true"/> when at least one element has one.</returns>
    private static bool HasBindings(SvgDocument document)
    {
        return document.Notes.Nodes.Any(node => document.Notes.BindingOf(node) is not null);
    }

    /// <summary>
    ///     Gets the full path of the folder of a file.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>The full path of its folder.</returns>
    private static string FolderOf(string path)
    {
        var full = Path.GetFullPath(path);
        return Path.GetDirectoryName(full) ?? Path.GetPathRoot(full) ?? full;
    }

    /// <summary>
    ///     Rewrites a relative link so that it finds the same file from another folder.
    /// </summary>
    /// <param name="href">The link as the SVG library reads it.</param>
    /// <param name="inputFolder">The folder the link is relative to now.</param>
    /// <param name="outputFolder">The folder it must be relative to.</param>
    /// <returns>
    ///     The new link, or <see langword="null"/> for a link that is not a relative path: one
    ///     with a URI scheme (<c>data:</c>, <c>http:</c>, <c>file:</c>), a same-document <c>#</c> link, an empty link, a
    ///     rooted path, a Windows drive or UNC path on every platform (<see cref="IsWindowsRootedPath"/>), a path with a
    ///     null character, and a path the file system cannot resolve (too long). The query and the fragment are kept as
    ///     written; the path is percent-encoded per segment, and is a <c>file:</c> URI when no relative path exists
    ///     (another drive).
    /// </returns>
    internal static string? RebaseLink(string href, string inputFolder, string outputFolder)
    {
        if (href.Length == 0 || href[0] == '#' || HasScheme(href))
        {
            return null;
        }

        // The path ends at the first '?' or '#' (as the resolver reads it); it is decoded before it is resolved
        var cut = href.AsSpan().IndexOfAny('?', '#');
        var path = cut < 0 ? href : href[..cut];
        var suffix = cut < 0 ? string.Empty : href[cut..];
        var decoded = path.Contains('%', StringComparison.Ordinal) ? Uri.UnescapeDataString(path) : path;
        if (decoded.Length == 0 || decoded.Contains('\0', StringComparison.Ordinal) || Path.IsPathRooted(decoded) || IsWindowsRootedPath(decoded))
        {
            return null;
        }

        // A path the file system cannot name (too long, for example) names no file, so it is left as written too
        try
        {
            var full = Path.GetFullPath(Path.Join(inputFolder, decoded));
            var relative = Path.GetRelativePath(outputFolder, full);
            var moved = Path.IsPathRooted(relative)
                ? new Uri(full).AbsoluteUri
                : string.Join('/', relative.Replace(Path.DirectorySeparatorChar, '/').Split('/').Select(Uri.EscapeDataString));
            return moved + suffix;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or UriFormatException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Tells whether a path is a Windows drive or UNC path, whatever the platform the tool runs on.
    /// </summary>
    /// <remarks>
    ///     <see cref="Path.IsPathRooted(string)"/> answers for the current platform only: on Linux and macOS
    ///     <c>C:\x.png</c>, <c>C:/x.png</c>, and <c>\\server\share\x.png</c> are relative file names, so a copy written
    ///     to another folder would rebase them into a link to a file that was never meant. Such a link is not a portable
    ///     URL reference, so it is classified the same way everywhere and left as written.
    /// </remarks>
    /// <param name="path">The decoded path of a link (without its query or fragment).</param>
    /// <returns>
    ///     <see langword="true"/> for an ASCII letter and a colon at the start (a drive: <c>C:\x.png</c>, <c>C:/x.png</c>,
    ///     or the drive-relative <c>C:x.png</c>) and for a path that starts with a backslash (a UNC path
    ///     <c>\\server\share\x.png</c>, or the root of the current drive <c>\x.png</c>); otherwise <see langword="false"/>.
    /// </returns>
    internal static bool IsWindowsRootedPath(string path) =>
        (path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':') || path.StartsWith('\\');

    /// <summary>
    ///     Tells whether a link names a local file, which a self-contained copy embeds.
    /// </summary>
    /// <param name="href">The link as the SVG library reads it (entities decoded, trimmed).</param>
    /// <returns>
    ///     <see langword="true"/> for a relative or absolute path and a <c>file:</c> URI without a host; <see langword="false"/>
    ///     for an empty link, a same-document <c>#</c> link, a link with another URI scheme (<c>data:</c>, <c>http:</c>),
    ///     a <c>file:</c> URI with a host, a link that is only a query or a fragment, and a network path (<c>//server/x</c>,
    ///     <c>\\server\x</c>), as written or percent-decoded.
    /// </returns>
    /// <remarks>
    ///     The path is the one the resolver reads (<see cref="FolderImageResolver.ToReferencePath(string)"/>), so a link is
    ///     local for flatten exactly when render would look for a file. The Pandoc filter applies the same rule when it
    ///     decides whether a drawing needs a self-contained copy.
    /// </remarks>
    internal static bool IsLocalLink(string href)
    {
        if (href.Length == 0 || href[0] == '#')
        {
            return false;
        }

        if (HasScheme(href) && !href.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var (path, _) = FolderImageResolver.ToReferencePath(href);
        return path is not null && !(path.Length >= 2 && path[0] is '/' or '\\' && path[1] is '/' or '\\');
    }

    /// <summary>
    ///     Tells whether a link starts with a URI scheme, as the resolver decides it.
    /// </summary>
    /// <param name="href">The link.</param>
    /// <returns>
    ///     <see langword="true"/> for an ASCII letter followed by letters, digits, <c>+</c>, <c>-</c>, or <c>.</c> and a
    ///     colon at index 2 or later (a single letter and a colon is a drive letter, not a scheme).
    /// </returns>
    private static bool HasScheme(string href)
    {
        var colon = href.IndexOf(':', StringComparison.Ordinal);
        if (colon < 2 || !char.IsAsciiLetter(href[0]))
        {
            return false;
        }

        for (var i = 1; i < colon; i++)
        {
            if (!char.IsAsciiLetterOrDigit(href[i]) && href[i] is not ('+' or '-' or '.'))
            {
                return false;
            }
        }

        return true;
    }
}
