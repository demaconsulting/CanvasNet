using System.Globalization;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Svg;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     The composition of <see cref="SvgFlattener"/>: the typed model of the drawing is edited, never its text. Each
///     <c>image</c> element the recorder drew becomes the vector graphics of its picture (a model subtree, spliced as it is)
///     or a PNG picture; each local file a self-contained copy embeds, and each relative link that is left, becomes a new
///     link; and each position binding that was resolved is baked into the coordinates of its element.
/// </summary>
public static partial class SvgFlattener
{
    /// <summary>
    ///     The model of the copy and what changed.
    /// </summary>
    /// <param name="Document">The model of the copy; the drawing's own model when nothing changed.</param>
    /// <param name="Replaced">The links replaced by pictures, in order of first appearance.</param>
    /// <param name="Rebased">The links rewritten for the folder of the copy, in order of first appearance.</param>
    /// <param name="Inlined">The links whose files were embedded, in order of first appearance.</param>
    /// <param name="Notes">The notes of the pictures that could not be spliced as vector.</param>
    private sealed record Composed(SvgDocument Document, List<FlattenedImage> Replaced, List<RebasedLink> Rebased, List<InlinedImage> Inlined, List<ImageDiagnostic> Notes);

    /// <summary>
    ///     Builds the model of the copy: each link the recorder drew becomes its picture, each link whose file a
    ///     self-contained copy embeds becomes its data URI, and, when the copy is written to another folder, each relative
    ///     link that is left is rebased; the resolved position bindings are baked in the same pass; all else is kept.
    /// </summary>
    /// <param name="host">The model of the drawing.</param>
    /// <param name="inputPath">The path of the drawing, or <see langword="null"/> when it is flattened in memory (it has no folder, so no link is rebased).</param>
    /// <param name="request">The request.</param>
    /// <param name="recorder">The recorder, with the pictures it drew.</param>
    /// <param name="embedded">The files embedded by link (<see cref="Inliner.EmbedTopLevel"/>), or <see langword="null"/> when the copy is not self-contained.</param>
    /// <param name="bindings">The outcome of every position binding of the drawing.</param>
    /// <param name="baseBytes">The size in bytes of the file of the drawing, which the size of the copy is counted from.</param>
    /// <returns>The model and what changed.</returns>
    /// <exception cref="ViewerException">Thrown with code <c>size-limit</c> as soon as the copy would exceed the limit.</exception>
    /// <remarks>A picture that was drawn wins over an embedded file, which wins over a rebased link.</remarks>
    private static Composed Compose(
        SvgDocument host,
        string? inputPath,
        FlattenRequest request,
        Recorder recorder,
        IReadOnlyDictionary<string, EmbeddedLink>? embedded,
        IReadOnlyList<SvgPositionBinding> bindings,
        long baseBytes)
    {
        return new Composer(host, inputPath, request, recorder, embedded, bindings, baseBytes).Build();
    }

    /// <summary>
    ///     Maps the children of a node that can hold an <c>image</c> element.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="map">Maps a child; it returns the child itself to leave it as it is.</param>
    /// <param name="notes">The side information of the copy; a node that is copied keeps its notes.</param>
    /// <returns>The node itself when no child changed; otherwise a copy with the mapped children.</returns>
    private static SvgNode MapChildren(SvgNode node, Func<SvgNode, SvgNode> map, SvgNotes notes)
    {
        switch (node)
        {
            case SvgContainer container:
                return MapAll(container.Children, map) is { } containerChildren ? notes.Carry(node, container with { Children = containerChildren }) : node;
            case SvgPattern pattern:
                return MapAll(pattern.Children, map) is { } patternChildren ? notes.Carry(node, pattern with { Children = patternChildren }) : node;
            default:
                return node;
        }
    }

    /// <summary>
    ///     Maps every node of a list.
    /// </summary>
    /// <param name="nodes">The nodes.</param>
    /// <param name="map">Maps a node; it returns the node itself to leave it as it is.</param>
    /// <returns>The mapped list, or <see langword="null"/> when no node changed.</returns>
    private static IReadOnlyList<SvgNode>? MapAll(IReadOnlyList<SvgNode> nodes, Func<SvgNode, SvgNode> map)
    {
        SvgNode[]? result = null;
        for (var i = 0; i < nodes.Count; i++)
        {
            var mapped = map(nodes[i]);
            if (result is null && !ReferenceEquals(mapped, nodes[i]))
            {
                result = new SvgNode[nodes.Count];
                for (var j = 0; j < i; j++)
                {
                    result[j] = nodes[j];
                }
            }

            if (result is not null)
            {
                result[i] = mapped;
            }
        }

        return result;
    }

    /// <summary>
    ///     Gives the <c>image</c> elements of a model new links, counting the size of the result as it grows.
    /// </summary>
    /// <param name="document">The model.</param>
    /// <param name="uris">The new link of each link that changes, by the link as written.</param>
    /// <param name="baseBytes">The size in bytes of the file the model was read from.</param>
    /// <param name="maxBytes">The output limit.</param>
    /// <returns>The model itself when no link changes; otherwise a copy that shares everything else with it.</returns>
    /// <exception cref="ViewerException">Thrown with code <c>size-limit</c> as soon as the result would exceed <paramref name="maxBytes"/>.</exception>
    /// <remarks>
    ///     Used for the copy of every SVG file a self-contained copy embeds. The size is counted in UTF-8 bytes, as the copy
    ///     is encoded, so a link with other than ASCII characters is counted right.
    /// </remarks>
    private static SvgDocument ReplaceLinks(SvgDocument document, IReadOnlyDictionary<string, string> uris, long baseBytes, long maxBytes)
    {
        if (uris.Count == 0)
        {
            return document;
        }

        var size = baseBytes;
        var notes = document.Notes.Clone();
        SvgNode Replace(SvgNode node)
        {
            if (node is SvgImage { Href: { Raw.Length: > 0 } href } image && uris.TryGetValue(href.Raw, out var uri))
            {
                size += StrictUtf8.GetByteCount(uri) - StrictUtf8.GetByteCount(href.Raw);
                CheckSize(size, maxBytes);
                return notes.Carry(image, image with { Href = SvgHref.Parse(uri) });
            }

            return MapChildren(node, Replace, notes);
        }

        var root = (SvgRoot)Replace(document.Root);
        return ReferenceEquals(root, document.Root) ? document : new SvgDocument(root, document.Diagnostics, notes);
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
            var bytes = vector && capture.Vector is { } picture ? picture.Bytes : capture.PngBytes;
            replaced.Add(new FlattenedImage(href, capture.Format, capture.Width, capture.Height, 1, bytes) { Mode = mode });
        }
        else
        {
            var entry = replaced[index];
            replaced[index] = entry with { Elements = entry.Elements + 1, Mode = entry.Mode == mode ? mode : MixedMode };
        }
    }

    /// <summary>
    ///     The edit of the model of one drawing.
    /// </summary>
    /// <remarks>
    ///     The model is immutable, so the edit is a rebuild: a node is copied only when it, or something below it, changed,
    ///     and everything else is shared with the model of the drawing. The size of the copy is counted as it grows (the
    ///     links that change, and each picture that is spliced), so a picture linked many times reaches the output limit
    ///     before it can use the memory; the written copy is checked again exactly. Not thread-safe: one per flatten.
    /// </remarks>
    private sealed class Composer
    {
        /// <summary>
        ///     The model of the drawing.
        /// </summary>
        private readonly SvgDocument _host;

        /// <summary>
        ///     The recorder, with the pictures it drew.
        /// </summary>
        private readonly Recorder _recorder;

        /// <summary>
        ///     The files embedded by link, or <see langword="null"/> when the copy is not self-contained.
        /// </summary>
        private readonly IReadOnlyDictionary<string, EmbeddedLink>? _embedded;

        /// <summary>
        ///     The full path of the folder of the drawing.
        /// </summary>
        private readonly string _inputFolder;

        /// <summary>
        ///     The full path of the folder of the copy.
        /// </summary>
        private readonly string _outputFolder;

        /// <summary>
        ///     Whether the relative links that are left must be rewritten: the copy is in another folder.
        /// </summary>
        private readonly bool _rebase;

        /// <summary>
        ///     The output limit.
        /// </summary>
        private readonly long _maxBytes;

        /// <summary>
        ///     The resolved position bindings by the index of their element.
        /// </summary>
        private readonly Dictionary<int, List<SvgPositionBinding>> _baked = [];

        /// <summary>
        ///     The index of each node of the drawing in document order, the root being 0: how a resolved binding names its element.
        /// </summary>
        private readonly Dictionary<SvgNode, int> _indexes = new(ReferenceEqualityComparer.Instance);

        /// <summary>
        ///     The side information of the copy: that of the drawing, with the nodes that are copied or spliced.
        /// </summary>
        private readonly SvgNotes _docNotes;

        /// <summary>
        ///     The size of each spliced picture by link.
        /// </summary>
        private readonly Dictionary<string, SvgPictureSplicer.SpliceSize> _sizes = new(StringComparer.Ordinal);

        /// <summary>
        ///     The links replaced by pictures.
        /// </summary>
        private readonly List<FlattenedImage> _replaced = [];

        /// <summary>
        ///     The relative links that were rewritten.
        /// </summary>
        private readonly List<RebasedLink> _rebased = [];

        /// <summary>
        ///     The links whose files were embedded.
        /// </summary>
        private readonly List<InlinedImage> _inlined = [];

        /// <summary>
        ///     The notes of the pictures that could not be spliced as vector.
        /// </summary>
        private readonly List<ImageDiagnostic> _notes = [];

        /// <summary>
        ///     The ids of the drawing, found once when the first picture is spliced.
        /// </summary>
        private string[]? _hostIds;

        /// <summary>
        ///     The size in bytes the copy has so far.
        /// </summary>
        private long _bytes;

        /// <summary>
        ///     The number of elements the copy has so far.
        /// </summary>
        private int _elements;

        /// <summary>
        ///     The number of the last id prefix used.
        /// </summary>
        private int _idCounter;

        /// <summary>
        ///     Initializes a new instance of the <see cref="Composer"/> class.
        /// </summary>
        /// <param name="host">The model of the drawing.</param>
        /// <param name="inputPath">The path of the drawing, or <see langword="null"/> in memory.</param>
        /// <param name="request">The request.</param>
        /// <param name="recorder">The recorder, with the pictures it drew.</param>
        /// <param name="embedded">The files embedded by link, or <see langword="null"/>.</param>
        /// <param name="bindings">The outcome of every position binding of the drawing.</param>
        /// <param name="baseBytes">The size in bytes of the file of the drawing.</param>
        public Composer(
            SvgDocument host,
            string? inputPath,
            FlattenRequest request,
            Recorder recorder,
            IReadOnlyDictionary<string, EmbeddedLink>? embedded,
            IReadOnlyList<SvgPositionBinding> bindings,
            long baseBytes)
        {
            _host = host;
            _recorder = recorder;
            _embedded = embedded;
            _inputFolder = inputPath is null ? string.Empty : FolderOf(inputPath);
            _outputFolder = inputPath is null ? string.Empty : FolderOf(request.Output);
            _rebase = inputPath is not null && Path.GetRelativePath(_outputFolder, _inputFolder) != ".";
            _maxBytes = request.MaxOutputBytes;
            _bytes = baseBytes;
            _docNotes = host.Notes.Clone();
            if (bindings.Any(b => b.IsResolved))
            {
                var index = 0;
                foreach (var node in InDocumentOrder(host.Root))
                {
                    _indexes[node] = index++;
                }
            }

            foreach (var binding in bindings.Where(b => b.IsResolved))
            {
                if (!_baked.TryGetValue(binding.ElementIndex, out var list))
                {
                    list = [];
                    _baked[binding.ElementIndex] = list;
                }

                list.Add(binding);
            }
        }

        /// <summary>
        ///     Builds the model of the copy.
        /// </summary>
        /// <returns>The model and what changed.</returns>
        /// <exception cref="ViewerException">Thrown with code <c>size-limit</c> as soon as the copy would exceed the limit.</exception>
        public Composed Build()
        {
            _elements = SvgPictureSplicer.Measure(_host).Elements;
            var root = (SvgRoot)Edit(_host.Root, 1);
            var document = ReferenceEquals(root, _host.Root) ? _host : new SvgDocument(root, _host.Diagnostics, _docNotes);
            return new Composed(document, _replaced, _rebased, _inlined, _notes);
        }

        /// <summary>
        ///     Edits a node and everything below it.
        /// </summary>
        /// <param name="node">The node.</param>
        /// <param name="depth">The depth of the node, the root being 1.</param>
        /// <returns>The node itself when nothing in it changed.</returns>
        private SvgNode Edit(SvgNode node, int depth)
        {
            var current = Bake(node);
            return current is SvgImage image ? EditImage(image, depth) : MapChildren(current, child => Edit(child, depth + 1), _docNotes);
        }

        /// <summary>
        ///     Counts a change of the size of the copy against the limit.
        /// </summary>
        /// <param name="delta">The bytes the copy gains (or loses).</param>
        /// <exception cref="ViewerException">Thrown with code <c>size-limit</c> when the copy would exceed the limit.</exception>
        private void Charge(long delta)
        {
            _bytes += delta;
            CheckSize(_bytes, _maxBytes);
        }

        /// <summary>
        ///     Counts the change a new link makes to the size of the copy.
        /// </summary>
        /// <param name="image">The element that gets the link.</param>
        /// <param name="newHref">The new link.</param>
        private void ChargeLink(SvgImage image, string newHref)
        {
            Charge(StrictUtf8.GetByteCount(newHref) - StrictUtf8.GetByteCount(image.Href?.Raw ?? string.Empty));
        }

        /// <summary>
        ///     Replaces the link or the whole element of an <c>image</c>: a picture that was drawn wins (as SVG in place of the
        ///     whole element when it was kept as vector and the element can be placed, else as a PNG picture), an embedded file
        ///     comes next, and a relative link that is left finds its file from the copy.
        /// </summary>
        /// <param name="image">The element.</param>
        /// <param name="depth">The depth of the element.</param>
        /// <returns>The element, or what replaces it.</returns>
        private SvgNode EditImage(SvgImage image, int depth)
        {
            if (image.Href is not { Raw.Length: > 0 } link)
            {
                return image;
            }

            var href = link.Raw;
            if (_recorder.Captures.TryGetValue(href, out var capture))
            {
                return EditPicture(image, href, capture, depth);
            }

            if (_embedded is not null && _embedded.TryGetValue(href, out var file))
            {
                ChargeLink(image, file.DataUri);
                CountInlined(_inlined, file, href);
                return _docNotes.Carry(image, image with { Href = SvgHref.Parse(file.DataUri) });
            }

            if (_rebase && RebaseLink(href, _inputFolder, _outputFolder) is { } moved)
            {
                ChargeLink(image, moved);
                if (!_rebased.Exists(r => r.Href == href))
                {
                    _rebased.Add(new RebasedLink(href, moved));
                }

                return _docNotes.Carry(image, image with { Href = SvgHref.Parse(moved) });
            }

            return image;
        }

        /// <summary>
        ///     Replaces an <c>image</c> whose picture was drawn.
        /// </summary>
        /// <param name="image">The element.</param>
        /// <param name="href">The link of the element.</param>
        /// <param name="capture">The picture.</param>
        /// <param name="depth">The depth of the element.</param>
        /// <returns>The group that holds the vector picture, or the element with the PNG picture as its link; the element as it is when neither is possible.</returns>
        private SvgNode EditPicture(SvgImage image, string href, Capture capture, int depth)
        {
            string? failure = null;
            if (capture.Vector is { } picture && TrySplice(image, href, picture, depth, out var group, out failure))
            {
                Count(_replaced, capture, href, vector: true);
                return group!;
            }

            if (capture.DataUri.Length > 0)
            {
                ChargeLink(image, capture.DataUri);
                Count(_replaced, capture, href, vector: false);
                if (capture.Vector is not null)
                {
                    _notes.Add(FallbackNote(href, failure ?? "the element cannot be replaced", "it was embedded as a PNG picture"));
                }

                return _docNotes.Carry(image, image with { Href = SvgHref.Parse(capture.DataUri) });
            }

            _notes.Add(FallbackNote(href, failure ?? "the element cannot be replaced", "it was left as a link"));
            return image;
        }

        /// <summary>
        ///     Splices the vector picture of a link into the place of an <c>image</c> element.
        /// </summary>
        /// <param name="image">The element.</param>
        /// <param name="href">The link of the element.</param>
        /// <param name="picture">The picture.</param>
        /// <param name="depth">The depth of the element.</param>
        /// <param name="group">The group that replaces the element, when it is spliced.</param>
        /// <param name="failure">Why the element cannot be replaced, when it cannot.</param>
        /// <returns><see langword="true"/> when the picture was spliced.</returns>
        /// <exception cref="ViewerException">Thrown with code <c>size-limit</c> as soon as the copy would exceed the limit.</exception>
        private bool TrySplice(SvgImage image, string href, VectorPicture picture, int depth, out SvgGroup? group, out string? failure)
        {
            group = null;
            failure = null;
            if (!SvgPictureSplicer.TryReadBox(image, out var box))
            {
                failure = "the element does not give its x, y, width, and height as absolute numbers";
                return false;
            }

            try
            {
                // The copy must stay a drawing the SVG reader accepts: its depth and number of elements are limited
                if (!_sizes.TryGetValue(href, out var size))
                {
                    size = SvgPictureSplicer.Measure(picture.Document);
                    _sizes[href] = size;
                }

                if (depth + 1 + size.Depth > SvgLimits.MaxDepth)
                {
                    throw new SpliceException($"it would nest the drawing more than {SvgLimits.MaxDepth} levels deep");
                }

                if (_elements + size.Elements + 3 > SvgLimits.MaxElements)
                {
                    throw new SpliceException($"it would give the drawing more than {SvgLimits.MaxElements} elements");
                }

                // The size is counted before the picture is copied
                Charge(picture.Bytes);
                group = SvgPictureSplicer.Splice(picture.Document, image, box, NextIdPrefix(), _docNotes);
                _elements += size.Elements + 3;
                return true;
            }
            catch (SpliceException ex)
            {
                failure = ex.Message;
                return false;
            }
        }

        /// <summary>
        ///     Chooses the id prefix of the next spliced picture: one that no id of the drawing starts with.
        /// </summary>
        /// <returns>A prefix such as <c>cnv1-</c> that no id of the drawing starts with, so no id of the drawing can collide with an id of the picture.</returns>
        private string NextIdPrefix()
        {
            var ids = _hostIds ??= [.. InDocumentOrder(_host.Root).Select(node => node.Id).Where(id => !string.IsNullOrEmpty(id)).Select(id => id!)];
            while (true)
            {
                _idCounter++;
                var prefix = string.Create(CultureInfo.InvariantCulture, $"cnv{_idCounter}-");
                if (!Array.Exists(ids, id => id.StartsWith(prefix, StringComparison.Ordinal)))
                {
                    return prefix;
                }
            }
        }

        /// <summary>
        ///     Bakes the resolved position bindings of an element into its coordinates, and removes their attributes.
        /// </summary>
        /// <param name="node">The element.</param>
        /// <returns>The element itself when it has no resolved binding.</returns>
        private SvgNode Bake(SvgNode node)
        {
            if (_host.Notes.Of(node) is not { Binding: { } binding } notes || !_indexes.TryGetValue(node, out var index)
                || !_baked.TryGetValue(index, out var reports))
            {
                return node;
            }

            // The coordinates take the numbers the binding resolved to, as the renderer writes them before it paints
            var current = node;
            SvgPositionBindings? rest = binding;
            foreach (var report in reports)
            {
                current = Place(current, report);
                rest = rest?.Without(report.Attribute);
            }

            _docNotes.Set(current, notes with { Binding = rest });
            return current;
        }

        /// <summary>
        ///     Writes the numbers a binding resolved to into the coordinates of its element.
        /// </summary>
        /// <param name="node">The element.</param>
        /// <param name="report">The resolved binding.</param>
        /// <returns>The element with the new coordinates.</returns>
        private static SvgNode Place(SvgNode node, SvgPositionBinding report)
        {
            var x = Coordinate(report.X!.Value);
            var y = Coordinate(report.Y!.Value);
            return node switch
            {
                SvgLine line when report.Attribute == "x1y1" => line with { X1 = x, Y1 = y },
                SvgLine line => line with { X2 = x, Y2 = y },
                SvgCircle circle => circle with { Cx = x, Cy = y },
                SvgEllipse ellipse => ellipse with { Cx = x, Cy = y },
                SvgText text => text with { Position = text.Position with { X = [x], Y = [y] } },
                _ => node
            };
        }

        /// <summary>
        ///     Makes a coordinate in user units, rounded to three decimals as the binding wrote it.
        /// </summary>
        /// <param name="value">The coordinate.</param>
        /// <returns>The length.</returns>
        private static SvgLength Coordinate(double value) =>
            new(float.Parse(value.ToString("0.###", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));
    }
}
