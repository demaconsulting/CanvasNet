namespace DemaConsulting.CanvasNet.Svg.Model;

/// <summary>One load-time finding: content the model dropped or a value it could not use.</summary>
/// <remarks>
///     Codes use the <c>svg-</c> prefix and are stable: <c>svg-unknown-element</c>,
///     <c>svg-unsupported-element</c> (a known element the model does not represent: <c>foreignObject</c>, metadata,
///     script, animation), <c>svg-foreign-namespace</c>, <c>svg-invalid-value</c>, <c>svg-unsupported-href</c>, and
///     <c>svg-deferred-error</c> (a strict geometry fault kept on the node).
/// </remarks>
/// <param name="Code">The stable code.</param>
/// <param name="Message">A human-readable description.</param>
/// <param name="Element">The local name of the element concerned, or <see langword="null"/>.</param>
/// <param name="Line">The 1-based source line, or 0 when unknown.</param>
internal sealed record SvgDiagnostic(string Code, string Message, string? Element, int Line);

/// <summary>Attributes of the document that the model does not carry, counted together.</summary>
/// <remarks>
///     An attribute of another namespace is counted with the others of its namespace, any other attribute the model did not use with
///     the others on elements of the same name. The declarations <c>xmlns</c> and <c>xmlns:*</c> are not counted. Elements the
///     model dropped are reported by their own finding and their attributes are not counted again.
/// </remarks>
/// <param name="Namespace">The namespace of the attributes, or <see langword="null"/> for attributes without one.</param>
/// <param name="Element">The local name of the element they are on when they have no namespace; <see langword="null"/> for a namespace, and for the overflow group.</param>
/// <param name="Count">The number of attributes.</param>
/// <param name="Names">Some of the attribute names, separated by commas and ending with <c>...</c> when there are more.</param>
/// <param name="Line">The 1-based source line of the first.</param>
internal sealed record SvgDroppedAttributes(string? Namespace, string? Element, int Count, string Names, int Line)
{
    /// <summary>The code of the note that reports the group when a flatten rewrites the drawing.</summary>
    public const string NoteCode = "svg-dropped-attributes";
}

/// <summary>The findings of one load.</summary>
/// <param name="Items">The findings in document order, at most <see cref="MaxItems"/>.</param>
/// <param name="Truncated"><see langword="true"/> when further findings were discarded after the cap.</param>
/// <param name="HasInvalidValue">
///     <see langword="true"/> when the load dropped at least one invalid value, or accepted a keyword (spelled in capitals or
///     with white space around it) that the former element renderer would drop, whether or not its finding fit under
///     the cap, so a consumer that must be conservative about such values does not depend on <paramref name="Items"/>.
/// </param>
internal sealed record SvgDiagnostics(EquatableArray<SvgDiagnostic> Items, bool Truncated, bool HasInvalidValue = false)
{
    /// <summary>The most findings a load keeps, so a hostile document cannot grow the report without bound.</summary>
    public const int MaxItems = 1_000;

    /// <summary>Gets the report with no findings.</summary>
    public static SvgDiagnostics None { get; } = new(default, false);
}

/// <summary>
///     A loaded SVG document: the typed root, the load findings, and an index from id to node.
/// </summary>
/// <remarks>
///     The document is immutable once built. Equality compares <see cref="Root"/> only (the diagnostics
///     describe how the document was read, not what it is), so a load, write, load round trip yields an equal
///     document. The id index is built once at construction; the first node with an id wins, as the renderer
///     resolves ids today. Thread-safe for concurrent reads.
/// </remarks>
internal sealed class SvgDocument : IEquatable<SvgDocument>
{
    /// <summary>The first node of each id.</summary>
    private readonly Dictionary<string, SvgNode> _index = new(StringComparer.Ordinal);

    /// <summary>The parent of each node, built on first use.</summary>
    private Dictionary<SvgNode, SvgNode>? _parents;

    /// <summary>Initializes a new instance and indexes <paramref name="root"/>'s ids.</summary>
    /// <param name="root">The root element; must not be null.</param>
    /// <param name="diagnostics">The load findings, or <see langword="null"/> for none.</param>
    /// <param name="droppedAttributes">The attributes of the load that the model does not carry, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is null.</exception>
    public SvgDocument(SvgRoot root, SvgDiagnostics? diagnostics = null, IReadOnlyList<SvgDroppedAttributes>? droppedAttributes = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        Root = root;
        Diagnostics = diagnostics ?? SvgDiagnostics.None;
        DroppedAttributes = droppedAttributes ?? [];

        // Walk with an explicit stack so a programmatically built deep tree cannot overflow the call stack
        var stack = new Stack<SvgNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (node.Id is { Length: > 0 } id)
            {
                _index.TryAdd(id, node);
            }

            // Push the children in reverse so the earlier sibling is indexed first and wins a duplicate id
            var children = node.GetChildren().ToArray();
            for (var i = children.Length - 1; i >= 0; i--)
            {
                stack.Push(children[i]);
            }
        }
    }

    /// <summary>Gets the root <c>svg</c> element.</summary>
    public SvgRoot Root { get; }

    /// <summary>Gets the findings of the load that produced this document.</summary>
    public SvgDiagnostics Diagnostics { get; }

    /// <summary>Gets the attributes of the load that the model does not carry, grouped; they are not part of what the document is.</summary>
    public IReadOnlyList<SvgDroppedAttributes> DroppedAttributes { get; }

    /// <summary>Finds the first node with <paramref name="id"/>.</summary>
    /// <param name="id">The id, without <c>#</c>.</param>
    /// <returns>The node, or <see langword="null"/> when no node has the id.</returns>
    public SvgNode? Find(string id) => _index.GetValueOrDefault(id);

    /// <summary>Resolves a typed reference tolerantly.</summary>
    /// <typeparam name="T">The expected node type.</typeparam>
    /// <param name="reference">The reference.</param>
    /// <returns>The node, or <see langword="null"/> when it is dangling or not a <typeparamref name="T"/>.</returns>
    public T? Resolve<T>(SvgRef<T> reference)
        where T : SvgNode => Find(reference.Id) as T;

    /// <summary>Finds the DOM parent of a node of this document.</summary>
    /// <remarks>
    ///     The parent index is built on the first call and shared afterwards; it is how a property that inherits from the
    ///     document tree (<c>overflow: inherit</c> on a marker, the <c>color</c> that a paint server's
    ///     <c>currentColor</c> stop takes) is resolved when the content is reached through a reference rather than by
    ///     walking down from the root. Nodes are matched by reference.
    /// </remarks>
    /// <param name="node">A node of this document.</param>
    /// <returns>The parent, or <see langword="null"/> for the root or a node that is not in this document.</returns>
    public SvgNode? ParentOf(SvgNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var parents = _parents;
        if (parents is null)
        {
            parents = BuildParentIndex();
            parents = Interlocked.CompareExchange(ref _parents, parents, null) ?? parents;
        }

        return parents.GetValueOrDefault(node);
    }

    /// <summary>Builds the index from each node to its parent.</summary>
    /// <returns>The index; the first parent of a node that appears twice wins.</returns>
    private Dictionary<SvgNode, SvgNode> BuildParentIndex()
    {
        var parents = new Dictionary<SvgNode, SvgNode>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<SvgNode>();
        stack.Push(Root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            foreach (var child in node.GetChildren().Where(c => parents.TryAdd(c, node)))
            {
                stack.Push(child);
            }
        }

        return parents;
    }

    /// <inheritdoc/>
    public bool Equals(SvgDocument? other) => other is not null && Root.Equals(other.Root);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is SvgDocument other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => Root.GetHashCode();
}
