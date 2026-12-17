using System.Text;
using System.Xml;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Packaging;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     The link scanner and the rewrite of <see cref="SvgFlattener"/>: where the link attributes of the <c>image</c>
///     elements are in the text, and the copy with only their values changed.
/// </summary>
public static partial class SvgFlattener
{
    /// <summary>
    ///     The namespace of the legacy <c>xlink:href</c> attribute.
    /// </summary>
    private const string XlinkNamespace = "http://www.w3.org/1999/xlink";

    /// <summary>
    ///     The namespace of SVG.
    /// </summary>
    private const string SvgNamespace = "http://www.w3.org/2000/svg";

    /// <summary>
    ///     The prefix of a replaced link.
    /// </summary>
    internal const string DataUriPrefix = "data:image/png;base64,";

    /// <summary>
    ///     The link of one <c>image</c> element: the attribute the SVG library reads, and where its value is in the text.
    /// </summary>
    /// <param name="Start">The index in the text of the first character of the value, after the opening quote.</param>
    /// <param name="Length">The length of the value as written, without the quotes.</param>
    /// <param name="Quote">The quote character that delimits the value.</param>
    /// <param name="Href">The value as the SVG library reads it: entities decoded, white space trimmed.</param>
    /// <param name="Line">The 1-based line of the attribute.</param>
    /// <param name="Column">The 1-based column of the attribute name.</param>
    internal sealed record ImageLink(int Start, int Length, char Quote, string Href, int Line, int Column)
    {
        /// <summary>
        ///     Gets where the whole <c>image</c> element is in the text, for a picture that is spliced in place of it;
        ///     <see langword="null"/> for a link that was not found by <see cref="FindImageLinks"/> (a test double).
        /// </summary>
        public ImageElement? Element { get; init; }
    }

    /// <summary>
    ///     Where an <c>image</c> element is in the text.
    /// </summary>
    /// <param name="Start">The index of the <c>&lt;</c> of its start tag.</param>
    /// <param name="End">The index after the <c>&gt;</c> of its end (the end tag, or the <c>/&gt;</c> of an empty element).</param>
    /// <param name="InSvgNamespace">Whether the element is in the SVG namespace, so the group that replaces it is too.</param>
    /// <param name="Prefixed">Whether the element name has a prefix.</param>
    internal sealed record ImageElement(int Start, int End, bool InSvgNamespace, bool Prefixed);

    /// <summary>
    ///     The rewritten text and what changed.
    /// </summary>
    /// <param name="Text">The text of the copy.</param>
    /// <param name="Replaced">The links replaced by pictures, in order of first appearance.</param>
    /// <param name="Rebased">The links rewritten for the folder of the copy, in order of first appearance.</param>
    /// <param name="Inlined">The links whose files were embedded, in order of first appearance.</param>
    /// <param name="Notes">The notes of the pictures that could not be spliced as vector.</param>
    private sealed record Rewritten(string Text, List<FlattenedImage> Replaced, List<RebasedLink> Rebased, List<InlinedImage> Inlined, List<ImageDiagnostic> Notes);

    /// <summary>
    ///     Finds the link of every <c>image</c> element and where its value is in the text.
    /// </summary>
    /// <param name="bytes">The bytes of the drawing, which the XML reader reads.</param>
    /// <param name="text">The text of the drawing without the byte order mark: the same characters the reader sees.</param>
    /// <returns>
    ///     The links in document order: for each element named <c>image</c> (in any namespace, as the SVG library
    ///     matches it), its <c>href</c>, or its <c>xlink:href</c> when it has no <c>href</c>; an element with neither has
    ///     none. Text in comments and character data is not markup and is never found.
    /// </returns>
    /// <exception cref="XmlException">Thrown when the drawing is not well-formed, declares a DTD, or is too large.</exception>
    /// <exception cref="InvalidOperationException">Thrown when a position the reader reports does not match the text (a defect).</exception>
    /// <remarks>
    ///     The reader that finds the elements is the hardened one of the SVG library (<see cref="SafeXml"/>), so the same
    ///     documents are refused. The reader reports the line and the column of each attribute name; the value is found
    ///     from there in the raw text (white space, <c>=</c>, white space, a quote), so that the copy can change exactly
    ///     the characters of the value and nothing else.
    /// </remarks>
    internal static List<ImageLink> FindImageLinks(byte[] bytes, string text)
    {
        var lineStarts = LineStarts(text);
        var links = new List<ImageLink>();
        var open = new List<(int Depth, int Index)>();
        using var stream = new MemoryStream(bytes, false);
        using var reader = SafeXml.CreateReader(stream, MaxInputCharacters);
        var position = (IXmlLineInfo)reader;
        while (reader.Read())
        {
            // The end of a non-empty image element that has a link: the text up to the next > is its end tag
            if (reader.NodeType == XmlNodeType.EndElement && open.Count > 0 && reader.Depth == open[^1].Depth && reader.LocalName == "image")
            {
                var (_, slot) = open[^1];
                open.RemoveAt(open.Count - 1);
                var closeName = lineStarts[position.LineNumber - 1] + position.LinePosition - 1;
                var close = closeName < text.Length ? text.IndexOf('>', closeName) : -1;
                if (close >= 0 && links[slot].Element is { } unfinished)
                {
                    links[slot] = links[slot] with { Element = unfinished with { End = close + 1 } };
                }

                continue;
            }

            if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "image")
            {
                continue;
            }

            // The element starts at the < before the name the reader reports, and its start tag ends at the first > outside quotes
            var depth = reader.Depth;
            var empty = reader.IsEmptyElement;
            var inSvg = reader.NamespaceURI == SvgNamespace;
            var prefixed = reader.Prefix.Length > 0;
            var nameStart = lineStarts[position.LineNumber - 1] + position.LinePosition - 1;

            // The unprefixed href wins over xlink:href, as in the SVG library
            ImageLink? plain = null;
            ImageLink? legacy = null;
            for (var more = reader.MoveToFirstAttribute(); more; more = reader.MoveToNextAttribute())
            {
                if (reader.LocalName != "href")
                {
                    continue;
                }

                if (reader.NamespaceURI.Length == 0)
                {
                    plain = Locate(text, lineStarts, reader, position);
                }
                else if (reader.NamespaceURI == XlinkNamespace)
                {
                    legacy = Locate(text, lineStarts, reader, position);
                }
            }

            reader.MoveToElement();
            if ((plain ?? legacy) is { } link)
            {
                var tagEnd = FindTagEnd(text, nameStart);
                ImageElement? element = null;
                if (nameStart >= 1 && text[nameStart - 1] == '<' && tagEnd >= 0)
                {
                    element = new ImageElement(nameStart - 1, empty ? tagEnd + 1 : -1, inSvg, prefixed);
                }

                links.Add(link with { Element = element });
                if (!empty)
                {
                    open.Add((depth, links.Count - 1));
                }
            }
        }

        // An element whose end was not found cannot be replaced as a whole
        for (var i = 0; i < links.Count; i++)
        {
            if (links[i].Element is { End: < 0 })
            {
                links[i] = links[i] with { Element = null };
            }
        }

        return links;
    }

    /// <summary>
    ///     Finds the end of a start tag: the first <c>&gt;</c> after the name that is not inside a quoted value.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="from">The index of the name of the element.</param>
    /// <returns>The index of the <c>&gt;</c>, or -1 when there is none.</returns>
    private static int FindTagEnd(string text, int from)
    {
        var quote = '\0';
        for (var i = from; i < text.Length; i++)
        {
            var c = text[i];
            if (quote != '\0')
            {
                quote = c == quote ? '\0' : quote;
            }
            else if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (c == '>')
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    ///     Finds the index in the text where each line starts.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The start of line 1, line 2, and so on; a line break is <c>\r\n</c>, <c>\r</c>, or <c>\n</c>, as XML counts them.</returns>
    private static List<int> LineStarts(string text)
    {
        var starts = new List<int> { 0 };
        var index = 0;
        while (index < text.Length)
        {
            // A carriage return followed by a line feed is one line break
            var character = text[index];
            index += character == '\r' && index + 1 < text.Length && text[index + 1] == '\n' ? 2 : 1;
            if (character is '\r' or '\n')
            {
                starts.Add(index);
            }
        }

        return starts;
    }

    /// <summary>
    ///     Finds the value of the attribute the reader is on in the raw text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="lineStarts">The start of each line.</param>
    /// <param name="reader">The reader, on an attribute.</param>
    /// <param name="position">The line information of the reader.</param>
    /// <returns>The link.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the text at the reported position is not the attribute.</exception>
    private static ImageLink Locate(string text, List<int> lineStarts, XmlReader reader, IXmlLineInfo position)
    {
        // The reader counts columns in UTF-16 characters from 1, so the name starts here
        var name = reader.Name;
        var index = lineStarts[position.LineNumber - 1] + position.LinePosition - 1;
        if (index < 0 || index + name.Length > text.Length || string.CompareOrdinal(text, index, name, 0, name.Length) != 0)
        {
            throw new InvalidOperationException($"The attribute '{name}' was not found at line {position.LineNumber}, column {position.LinePosition}.");
        }

        // name S? '=' S? quote value quote
        index = SkipSpace(text, index + name.Length);
        if (index >= text.Length || text[index] != '=')
        {
            throw new InvalidOperationException($"The attribute '{name}' at line {position.LineNumber} has no '='.");
        }

        index = SkipSpace(text, index + 1);
        var quote = index < text.Length ? text[index] : '\0';
        var end = quote is '"' or '\'' ? text.IndexOf(quote, index + 1) : -1;
        if (end < 0)
        {
            throw new InvalidOperationException($"The value of the attribute '{name}' at line {position.LineNumber} is not quoted.");
        }

        return new ImageLink(index + 1, end - index - 1, quote, reader.Value.Trim(), position.LineNumber, position.LinePosition);
    }

    /// <summary>
    ///     Skips XML white space.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="index">Where to start.</param>
    /// <returns>The index of the first character that is not white space, or the length of the text.</returns>
    private static int SkipSpace(string text, int index)
    {
        while (index < text.Length && text[index] is ' ' or '\t' or '\r' or '\n')
        {
            index++;
        }

        return index;
    }

    /// <summary>
    ///     Builds the text of the copy: each link the recorder drew becomes a PNG data URI, each link whose file a
    ///     self-contained copy embeds becomes its data URI, and, when the copy is written to another folder, each relative
    ///     link that is left is rebased; the baked position bindings are applied in the same pass; all other text is kept.
    /// </summary>
    /// <param name="document">The drawing.</param>
    /// <param name="links">The links, in document order.</param>
    /// <param name="recorder">The recorder, with the pictures it drew.</param>
    /// <param name="embedded">The files embedded by link (<see cref="Inliner.EmbedTopLevel"/>), or <see langword="null"/> when the copy is not self-contained.</param>
    /// <param name="inputPath">The path of the drawing.</param>
    /// <param name="request">The request.</param>
    /// <param name="extra">More edits of the text (the baked position bindings), applied in the same pass.</param>
    /// <returns>The text and what changed.</returns>
    /// <exception cref="ViewerException">Thrown with code <c>size-limit</c> as soon as the copy would exceed the limit.</exception>
    /// <remarks>A picture that was drawn wins over an embedded file, which wins over a rebased link.</remarks>
    private static Rewritten Rewrite(
        SvgText document,
        List<ImageLink> links,
        Recorder recorder,
        IReadOnlyDictionary<string, EmbeddedLink>? embedded,
        string inputPath,
        FlattenRequest request,
        List<Splice> extra)
    {
        var inputFolder = FolderOf(inputPath);
        var outputFolder = FolderOf(request.Output);
        var rebase = Path.GetRelativePath(outputFolder, inputFolder) != ".";
        var replaced = new List<FlattenedImage>();
        var rebased = new List<RebasedLink>();
        var inlined = new List<InlinedImage>();
        var notes = new List<ImageDiagnostic>();
        var splices = new List<Splice>();
        var vectorRanges = new List<(int Start, int End)>();
        var idCounter = 0;
        foreach (var link in links)
        {
            // A picture that was drawn replaces the link (as SVG in place of the whole element when it was kept as vector and
            // the element can be read, else as a PNG picture), an embedded file comes next, and a relative link that is left
            // finds its file from the copy
            if (recorder.Captures.TryGetValue(link.Href, out var capture))
            {
                string? failure = null;
                var xml = capture.Vector is { } picture ? TrySplice(document, link, picture, extra, ref idCounter, out failure) : null;
                if (xml is not null && link.Element is { } element)
                {
                    splices.Add(new Splice(element.Start, element.End - element.Start, xml));
                    vectorRanges.Add((element.Start, element.End));
                    Count(replaced, capture, link.Href, vector: true);
                }
                else if (capture.DataUri.Length > 0)
                {
                    splices.Add(new Splice(link.Start, link.Length, capture.DataUri));
                    Count(replaced, capture, link.Href, vector: false);
                    if (capture.Vector is not null)
                    {
                        notes.Add(FallbackNote(link.Href, failure ?? "the element cannot be replaced", "it was embedded as a PNG picture"));
                    }
                }
                else
                {
                    notes.Add(FallbackNote(link.Href, failure ?? "the element cannot be replaced", "it was left as a link"));
                }
            }
            else if (embedded is not null && embedded.TryGetValue(link.Href, out var file))
            {
                splices.Add(new Splice(link.Start, link.Length, file.DataUri));
                CountInlined(inlined, file, link.Href);
            }
            else if (rebase && RebaseLink(link.Href, link.Quote, inputFolder, outputFolder) is { } moved)
            {
                splices.Add(new Splice(link.Start, link.Length, moved));
                if (!rebased.Exists(r => r.Href == link.Href))
                {
                    rebased.Add(new RebasedLink(link.Href, moved));
                }
            }
        }

        // The edits that fall inside a replaced element were applied to its group (the baked bindings of the element), or
        // belong to an element that is gone with it
        var kept = splices.Where(s => !vectorRanges.Exists(r => s.Start > r.Start && s.Start < r.End)).ToList();
        kept.AddRange(extra.Where(e => !vectorRanges.Exists(r => e.Start >= r.Start && e.Start < r.End)));
        var text = ApplySplices(document.Text, document.Bytes.Length, kept, request.MaxOutputBytes);
        return new Rewritten(text, replaced, rebased, inlined, notes);
    }

    /// <summary>
    ///     Applies edits to a text, checking the size of the result as it grows.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="baseBytes">The size in bytes of the file the text was read from (with its byte order mark).</param>
    /// <param name="splices">The edits; they never overlap. The list is sorted by position.</param>
    /// <param name="maxBytes">The output limit.</param>
    /// <returns>The edited text.</returns>
    /// <exception cref="ViewerException">Thrown with code <c>size-limit</c> as soon as the result would exceed <paramref name="maxBytes"/>.</exception>
    /// <remarks>
    ///     Used for the copy of the drawing and for the copy of every SVG file a self-contained copy embeds, so both are
    ///     checked the same way.
    /// </remarks>
    private static string ApplySplices(string text, long baseBytes, List<Splice> splices, long maxBytes)
    {
        // The edits never overlap: each changes one attribute value, or removes one attribute
        splices.Sort((a, b) => a.Start.CompareTo(b.Start));
        var builder = new StringBuilder(text.Length);
        var size = baseBytes;
        var copied = 0;
        foreach (var splice in splices)
        {
            // The size is checked as the copy grows, so a picture linked many times cannot use up the memory first; it is
            // counted in UTF-8 bytes, as the copy is encoded, so a link with other than ASCII characters is counted right
            size += StrictUtf8.GetByteCount(splice.Value) - StrictUtf8.GetByteCount(text.AsSpan(splice.Start, splice.Length));
            CheckSize(size, maxBytes);
            builder.Append(text, copied, splice.Start - copied).Append(splice.Value);
            copied = splice.Start + splice.Length;
        }

        builder.Append(text, copied, text.Length - copied);
        return builder.ToString();
    }

    /// <summary>
    ///     Adds one element to the entry of an embedded link, creating the entry the first time.
    /// </summary>
    /// <param name="inlined">The entries so far.</param>
    /// <param name="file">The embedded file of the link.</param>
    /// <param name="href">The link.</param>
    private static void CountInlined(List<InlinedImage> inlined, EmbeddedLink file, string href)
    {
        var index = inlined.FindIndex(r => r.Href == href);
        if (index < 0)
        {
            inlined.Add(new InlinedImage(href, file.Format, file.MediaType, 1, file.Bytes));
        }
        else
        {
            inlined[index] = inlined[index] with { Elements = inlined[index].Elements + 1 };
        }
    }

    /// <summary>
    ///     Adds one element to the entry of a replaced link, creating the entry the first time.
    /// </summary>
    /// <param name="replaced">The entries so far.</param>
    /// <param name="capture">The picture of the link.</param>
    /// <param name="href">The link.</param>
    /// <param name="vector">Whether the element was replaced by the SVG of the picture; otherwise by its PNG picture.</param>
    private static void Count(List<FlattenedImage> replaced, Capture capture, string href, bool vector)
    {
        var mode = vector ? VectorMode : RasterMode;
        var index = replaced.FindIndex(r => r.Href == href);
        if (index < 0)
        {
            var bytes = vector && capture.Vector is { } picture ? StrictUtf8.GetByteCount(picture.Svg) : capture.PngBytes;
            replaced.Add(new FlattenedImage(href, capture.Format, capture.Width, capture.Height, 1, bytes) { Mode = mode });
        }
        else
        {
            var entry = replaced[index];
            replaced[index] = entry with { Elements = entry.Elements + 1, Mode = entry.Mode == mode ? mode : MixedMode };
        }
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
    /// <param name="quote">The quote of the attribute, which the new value must escape.</param>
    /// <param name="inputFolder">The folder the link is relative to now.</param>
    /// <param name="outputFolder">The folder it must be relative to.</param>
    /// <returns>
    ///     The new attribute value (escaped for XML), or <see langword="null"/> for a link that is not a relative path: one
    ///     with a URI scheme (<c>data:</c>, <c>http:</c>, <c>file:</c>), a same-document <c>#</c> link, an empty link, a
    ///     rooted path, a Windows drive or UNC path on every platform (<see cref="IsWindowsRootedPath"/>), a path with a
    ///     null character, and a path the file system cannot resolve (too long). The query and the fragment are kept as
    ///     written; the path is percent-encoded per segment, and is a <c>file:</c> URI when no relative path exists
    ///     (another drive).
    /// </returns>
    internal static string? RebaseLink(string href, char quote, string inputFolder, string outputFolder)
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
            return moved + EscapeAttribute(suffix, quote);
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

    /// <summary>
    ///     Escapes text for an attribute value delimited by a quote.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <param name="quote">The quote of the attribute.</param>
    /// <returns>The text with <c>&amp;</c>, <c>&lt;</c>, and the quote written as references.</returns>
    private static string EscapeAttribute(string value, char quote)
    {
        var escaped = value.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal);
        return quote == '"'
            ? escaped.Replace("\"", "&quot;", StringComparison.Ordinal)
            : escaped.Replace("'", "&apos;", StringComparison.Ordinal);
    }
}
