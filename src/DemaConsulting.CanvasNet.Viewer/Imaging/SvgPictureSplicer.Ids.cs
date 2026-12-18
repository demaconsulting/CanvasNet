using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     The unique ids of <see cref="SvgPictureSplicer"/>: every id of a picture gets a prefix, and every reference to an id
///     of the picture gets the same one.
/// </summary>
internal static partial class SvgPictureSplicer
{
    /// <summary>
    ///     Rewrites the nodes of a picture so that every id and every reference to one starts with a prefix.
    /// </summary>
    /// <remarks>
    ///     The model refers to nodes by id only (never by pointer), so the references are a closed list: the paint, clip path,
    ///     mask, filter, and marker properties of a style, the <c>href</c> of a <c>use</c>, a <c>textPath</c>, a gradient, a
    ///     pattern, an <c>image</c>, and an <c>feImage</c>, and the <c>#id</c> of a position binding. The names a filter
    ///     primitive gives its results are local to the filter and are left alone. Styles are interned, so a style that
    ///     refers to nothing is shared with the picture and one that does is rewritten once for every node that shares it.
    ///     Not thread-safe: one per splice.
    /// </remarks>
    private sealed class IdMapper
    {
        /// <summary>
        ///     The prefix.
        /// </summary>
        private readonly string _prefix;

        /// <summary>
        ///     Receives every id of the content, prefixed.
        /// </summary>
        private readonly HashSet<string> _ids;

        /// <summary>
        ///     The rewritten styles by the style they came from (by reference).
        /// </summary>
        private readonly Dictionary<SvgStyle, SvgStyle> _styles = new(ReferenceEqualityComparer.Instance);

        /// <summary>
        ///     The pool the rewritten styles are interned in.
        /// </summary>
        private readonly SvgStylePool _pool = new();

        /// <summary>
        ///     Initializes a new instance of the <see cref="IdMapper"/> class.
        /// </summary>
        /// <param name="prefix">The prefix.</param>
        /// <param name="ids">Receives every id of the content, prefixed.</param>
        public IdMapper(string prefix, HashSet<string> ids)
        {
            _prefix = prefix;
            _ids = ids;
        }

        /// <summary>
        ///     Rewrites the class names of a node.
        /// </summary>
        /// <param name="classes">The class names.</param>
        /// <returns>The names with the prefix.</returns>
        public EquatableArray<string> Classes(EquatableArray<string> classes)
        {
            return classes.IsEmpty ? classes : new EquatableArray<string>([.. classes.Select(name => _prefix + name)]);
        }

        /// <summary>
        ///     Rewrites a node and everything below it.
        /// </summary>
        /// <param name="node">The node.</param>
        /// <returns>The node with its ids, classes, and references prefixed.</returns>
        public SvgNode Rewrite(SvgNode node)
        {
            if (node is SvgTextRun or SvgOpaqueElement)
            {
                return node;
            }

            string? id = null;
            if (node.Id is { Length: > 0 } own)
            {
                id = _prefix + own;
                _ids.Add(id);
            }

            var result = node with { Id = id, Class = Classes(node.Class), Extras = RewriteExtras(node.Extras) };
            if (result is SvgElement element)
            {
                result = element with { Style = RewriteStyle(element.Style) };
            }

            return RewriteKind(result);
        }

        /// <summary>
        ///     Rewrites what only some kinds of node have: their own references, and their children.
        /// </summary>
        /// <param name="node">The node, whose id, classes, and style are done.</param>
        /// <returns>The node with its references and children done.</returns>
        private SvgNode RewriteKind(SvgNode node)
        {
            return node switch
            {
                SvgUse use => use with { Href = use.Href is { } target ? new SvgRef<SvgNode>(_prefix + target.Id) : null },
                SvgImage image => image with { Href = RewriteHref(image.Href) },
                SvgFeImage feImage => feImage with { Href = RewriteHref(feImage.Href) },
                SvgTextPath path => path with
                {
                    Href = path.Href is { } target ? new SvgRef<SvgPath>(_prefix + target.Id) : null,
                    Content = Many(path.Content)
                },
                SvgText text => text with { Content = Many(text.Content) },
                SvgTspan span => span with { Content = Many(span.Content) },
                SvgGradient gradient => gradient with
                {
                    Template = gradient.Template is { } template ? new SvgRef<SvgGradient>(_prefix + template.Id) : null,
                    Stops = new EquatableArray<SvgStop>([.. gradient.Stops.Select(stop => (SvgStop)Rewrite(stop))])
                },
                SvgPattern pattern => pattern with
                {
                    Template = pattern.Template is { } template ? new SvgRef<SvgPattern>(_prefix + template.Id) : null,
                    Children = Many(pattern.Children)
                },
                SvgFilter filter => filter with
                {
                    Primitives = new EquatableArray<SvgFilterPrimitive>([.. filter.Primitives.Select(primitive => (SvgFilterPrimitive)Rewrite(primitive))])
                },
                SvgContainer container => container with { Children = Many(container.Children) },
                _ => node
            };
        }

        /// <summary>
        ///     Rewrites a list of nodes.
        /// </summary>
        /// <param name="nodes">The nodes.</param>
        /// <returns>The rewritten nodes; the list itself when it is empty.</returns>
        private EquatableArray<SvgNode> Many(EquatableArray<SvgNode> nodes)
        {
            return nodes.IsEmpty ? nodes : new EquatableArray<SvgNode>([.. nodes.Where(node => node is not SvgOpaqueElement).Select(Rewrite)]);
        }

        /// <summary>
        ///     Rewrites the link of an <c>image</c> or an <c>feImage</c>: a link to a fragment of the picture is prefixed.
        /// </summary>
        /// <param name="href">The link, or <see langword="null"/>.</param>
        /// <returns>The link, prefixed when it names an element of the same document.</returns>
        private SvgHref? RewriteHref(SvgHref? href)
        {
            return href is { Kind: SvgHrefKind.Fragment } fragment ? SvgHref.Parse("#" + _prefix + fragment.Raw[1..]) : href;
        }

        /// <summary>
        ///     Rewrites the position bindings of a node: the <c>#id</c> that names its image is prefixed.
        /// </summary>
        /// <param name="extras">The extras of the node, or <see langword="null"/>.</param>
        /// <returns>The extras with the bindings rewritten (and no record of where they were read from).</returns>
        private SvgExtras? RewriteExtras(SvgExtras? extras)
        {
            if (extras?.Binding is not { } binding)
            {
                return extras;
            }

            return extras with
            {
                Binding = new SvgPositionBindings(Binding(binding.X1Y1), Binding(binding.X2Y2), Binding(binding.Center), Binding(binding.Xy))
            };
        }

        /// <summary>
        ///     Rewrites the value of a position binding, <c>#imageId selector</c>.
        /// </summary>
        /// <param name="value">The value, or <see langword="null"/>.</param>
        /// <returns>The value with the id prefixed.</returns>
        private string? Binding(string? value)
        {
            return value is not null && value.TrimStart() is { Length: > 0 } text && text[0] == '#' ? "#" + _prefix + text[1..] : value;
        }

        /// <summary>
        ///     Rewrites the references of a style.
        /// </summary>
        /// <param name="style">The style.</param>
        /// <returns>The style itself when it refers to nothing; otherwise an interned style with the references prefixed.</returns>
        private SvgStyle RewriteStyle(SvgStyle style)
        {
            if (!HasReferences(style))
            {
                return style;
            }

            if (_styles.TryGetValue(style, out var done))
            {
                return done;
            }

            var copy = style.Duplicate();
            copy.Fill = Paint(style.Fill);
            copy.Stroke = Paint(style.Stroke);
            copy.ClipPath = Reference(style.ClipPath);
            copy.Mask = Reference(style.Mask);
            copy.Filter = Reference(style.Filter);
            copy.MarkerStart = Reference(style.MarkerStart);
            copy.MarkerMid = Reference(style.MarkerMid);
            copy.MarkerEnd = Reference(style.MarkerEnd);
            var rewritten = _pool.Intern(copy);
            _styles[style] = rewritten;
            return rewritten;
        }

        /// <summary>
        ///     Tells whether a style has a property that refers to an element of the document.
        /// </summary>
        /// <param name="style">The style.</param>
        /// <returns><see langword="true"/> for a paint server, clip path, mask, filter, or marker.</returns>
        private static bool HasReferences(SvgStyle style)
        {
            return style.Fill is { Kind: SvgValueKind.Value, Value: SvgPaintReference }
                   || style.Stroke is { Kind: SvgValueKind.Value, Value: SvgPaintReference }
                   || style.ClipPath.Kind == SvgValueKind.Value
                   || style.Mask.Kind == SvgValueKind.Value
                   || style.Filter.Kind == SvgValueKind.Value
                   || style.MarkerStart.Kind == SvgValueKind.Value
                   || style.MarkerMid.Kind == SvgValueKind.Value
                   || style.MarkerEnd.Kind == SvgValueKind.Value;
        }

        /// <summary>
        ///     Rewrites a <c>fill</c> or <c>stroke</c> that refers to a paint server of the document.
        /// </summary>
        /// <param name="value">The value.</param>
        /// <returns>The value with the id prefixed; any other paint (and a reference to another document) as it is.</returns>
        private SvgValue<SvgPaint> Paint(SvgValue<SvgPaint> value)
        {
            return value is { Kind: SvgValueKind.Value, Value: SvgPaintReference { ExternalUrl: null } reference }
                ? SvgValue<SvgPaint>.Of(reference with { Server = new SvgRef<SvgPaintServer>(_prefix + reference.Server.Id) })
                : value;
        }

        /// <summary>
        ///     Rewrites a property that refers to an element of the document.
        /// </summary>
        /// <typeparam name="T">The kind of element referenced.</typeparam>
        /// <param name="value">The value.</param>
        /// <returns>The value with the id prefixed; a keyword as it is.</returns>
        private SvgValue<SvgRef<T>> Reference<T>(SvgValue<SvgRef<T>> value)
            where T : SvgNode
        {
            return value.Kind == SvgValueKind.Value
                ? SvgValue<SvgRef<T>>.Of(new SvgRef<T>(_prefix + value.Value.Id))
                : value;
        }
    }
}
