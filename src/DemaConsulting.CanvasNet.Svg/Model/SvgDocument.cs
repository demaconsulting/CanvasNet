using System.Numerics;
using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.ModelRenderer;
using DemaConsulting.CanvasNet.Svg.Serialization;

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
public sealed record SvgDiagnostic(string Code, string Message, string? Element, int Line);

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
public sealed record SvgDroppedAttributes(string? Namespace, string? Element, int Count, string Names, int Line)
{
    /// <summary>The code of the note that reports the group when a flatten rewrites the drawing.</summary>
    public const string NoteCode = "svg-dropped-attributes";
}

/// <summary>The findings of one load.</summary>
public sealed record SvgDiagnostics
{
    /// <summary>The most findings a load keeps, so a hostile document cannot grow the report without bound.</summary>
    public const int MaxItems = 1_000;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="items">The findings in document order, at most <see cref="MaxItems"/>.</param>
    /// <param name="truncated"><see langword="true"/> when further findings were discarded after the cap.</param>
    /// <param name="droppedAttributes">The attributes of the load that the model does not carry, grouped.</param>
    public SvgDiagnostics(IEnumerable<SvgDiagnostic>? items, bool truncated, IEnumerable<SvgDroppedAttributes>? droppedAttributes = null)
    {
        Items = SvgList<SvgDiagnostic>.From(items);
        Truncated = truncated;
        DroppedAttributes = SvgList<SvgDroppedAttributes>.From(droppedAttributes);
    }

    /// <summary>Gets the report with no findings.</summary>
    public static SvgDiagnostics None { get; } = new(null, false);

    /// <summary>Gets the findings in document order, at most <see cref="MaxItems"/>.</summary>
    public IReadOnlyList<SvgDiagnostic> Items { get; }

    /// <summary>Gets a value indicating whether further findings were discarded after the cap.</summary>
    public bool Truncated { get; }

    /// <summary>Gets the attributes of the load that the model does not carry, grouped.</summary>
    public IReadOnlyList<SvgDroppedAttributes> DroppedAttributes { get; }
}

/// <summary>What a load knows about a node that SVG does not define: a deferred error, the source line, and a CanvasNet extension.</summary>
/// <param name="Fault">
///     The deferred load error of the node, or <see langword="null"/>. A malformed geometry attribute does not fail the
///     load: an unreferenced <c>defs</c> child never fails a render, so the renderer throws
///     <see cref="InvalidDataException"/> with this text only when it reaches the node.
/// </param>
/// <param name="Line">The 1-based line of the element in the text it was read from, or 0 when unknown.</param>
/// <param name="Binding">The position-binding attributes of the element, or <see langword="null"/>.</param>
internal sealed record SvgNodeNotes(string? Fault = null, int Line = 0, SvgPositionBindings? Binding = null)
{
    /// <summary>Gets a value indicating whether the notes hold nothing.</summary>
    public bool IsEmpty => Fault is null && Line == 0 && Binding is null;
}

/// <summary>
///     The side information of a document: what a load or a producer knows about nodes that SVG does not define, kept by
///     node identity so that the nodes themselves hold only SVG.
/// </summary>
/// <remarks>
///     A rewrite that replaces a node (<c>with</c>) must <see cref="Set"/> the notes of the new node. The table is
///     built before the document is shared and is read-only afterwards, so it is safe for concurrent reads.
/// </remarks>
internal sealed class SvgNotes
{
    /// <summary>The notes by node, compared by reference.</summary>
    private readonly Dictionary<SvgNode, SvgNodeNotes> _notes = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gets the table that holds nothing.</summary>
    public static SvgNotes None { get; } = new();

    /// <summary>Gets the number of nodes that have notes.</summary>
    public int Count => _notes.Count;

    /// <summary>Gets the nodes that have notes.</summary>
    public IEnumerable<SvgNode> Nodes => _notes.Keys;

    /// <summary>Gets the notes of a node.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The notes, or <see langword="null"/> when the node has none.</returns>
    public SvgNodeNotes? Of(SvgNode node) => _notes.GetValueOrDefault(node);

    /// <summary>Gets the deferred error of a node.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The error text, or <see langword="null"/> when the node has none.</returns>
    public string? FaultOf(SvgNode node) => Of(node)?.Fault;

    /// <summary>Gets the position bindings of a node.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The bindings, or <see langword="null"/> when the node has none.</returns>
    public SvgPositionBindings? BindingOf(SvgNode node) => Of(node)?.Binding;

    /// <summary>Gets the source line of a node.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The 1-based line, or 0 when unknown.</returns>
    public int LineOf(SvgNode node) => Of(node)?.Line ?? 0;

    /// <summary>Creates an independent table with the same notes, for a rewrite that replaces nodes.</summary>
    /// <returns>The copy.</returns>
    public SvgNotes Clone()
    {
        var copy = new SvgNotes();
        foreach (var (node, notes) in _notes)
        {
            copy._notes[node] = notes;
        }

        return copy;
    }

    /// <summary>Gives a replacement node the notes of the node it replaces.</summary>
    /// <typeparam name="T">The node type.</typeparam>
    /// <param name="original">The node that is replaced.</param>
    /// <param name="replacement">The node that replaces it.</param>
    /// <returns><paramref name="replacement"/>.</returns>
    public T Carry<T>(SvgNode original, T replacement)
        where T : SvgNode
    {
        if (!ReferenceEquals(original, replacement))
        {
            Set(replacement, Of(original));
        }

        return replacement;
    }

    /// <summary>Sets the notes of a node, replacing any; empty notes remove the entry.</summary>
    /// <param name="node">The node.</param>
    /// <param name="notes">The notes, or <see langword="null"/> for none.</param>
    public void Set(SvgNode node, SvgNodeNotes? notes)
    {
        if (notes is null || notes.IsEmpty)
        {
            _notes.Remove(node);
        }
        else
        {
            _notes[node] = notes;
        }
    }
}

/// <summary>
///     A loaded SVG document: the typed root, the load findings, and an index from id to node.
/// </summary>
/// <remarks>
///     <para>
///         The document is immutable once built. Equality compares <see cref="Root"/> only (the diagnostics
///         describe how the document was read, not what it is), so a load, write, load round trip yields an equal
///         document. The id index is built once at construction; the first node with an id wins, as a browser
///         resolves ids. Thread-safe for concurrent reads.
///     </para>
///     <para>
///         Build a document with <see cref="SvgFactory"/> or from the node records themselves, read one with
///         <see cref="Parse(string, SvgReadOptions?)"/> or <see cref="Load(Stream, SvgReadOptions?)"/>, write it with <see cref="ToSvgString"/> or
///         <see cref="Save(Stream, SvgWriterOptions?)"/>, and draw it with <see cref="Render"/> or <see cref="RenderOnto"/>.
///         Every number of the model is a <see cref="float"/>, the type of the canvas pipeline (<see cref="Vector2"/>,
///         <see cref="Matrix3x2"/>, <see cref="Geometry.Path"/>); the renderer converts units, compares limits, and converts arcs in
///         <see cref="double"/> and narrows once.
///     </para>
/// </remarks>
public sealed class SvgDocument : IEquatable<SvgDocument>
{
    /// <summary>
    ///     The default and ceiling of the most characters of a document that are not embedded image data: a read fails with an
    ///     <see cref="InvalidDataException"/> beyond it (see <see cref="SvgReadOptions"/> to tighten it). A producer that writes a
    ///     document to be read back keeps within it.
    /// </summary>
    public const int MaxDocumentCharacters = SvgReadOptions.DefaultMaxDocumentCharacters;

    /// <summary>The default and ceiling of the longest attribute value, in characters, that a read accepts (see <see cref="SvgReadOptions"/>).</summary>
    public const int MaxAttributeLength = SvgReadOptions.DefaultMaxAttributeLength;
    /// <summary>The first node of each id.</summary>
    private readonly Dictionary<string, SvgNode> _index = new(StringComparer.Ordinal);

    /// <summary>The parent of each node, built on first use.</summary>
    private Dictionary<SvgNode, SvgNode>? _parents;

    /// <summary>Initializes a new instance and indexes <paramref name="root"/>'s ids.</summary>
    /// <param name="root">The root element; must not be null.</param>
    /// <param name="diagnostics">The load findings, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is null.</exception>
    public SvgDocument(SvgRoot root, SvgDiagnostics? diagnostics = null)
        : this(root, diagnostics, null)
    {
    }

    /// <summary>Initializes a new instance with side information.</summary>
    /// <param name="root">The root element; must not be null.</param>
    /// <param name="diagnostics">The load findings, or <see langword="null"/> for none.</param>
    /// <param name="notes">The side information of the nodes, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is null.</exception>
    internal SvgDocument(SvgRoot root, SvgDiagnostics? diagnostics, SvgNotes? notes)
    {
        ArgumentNullException.ThrowIfNull(root);
        Root = root;
        Diagnostics = diagnostics ?? SvgDiagnostics.None;
        Notes = notes ?? SvgNotes.None;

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

    /// <summary>Gets the findings of the load that produced this document, with the attributes it did not carry.</summary>
    public SvgDiagnostics Diagnostics { get; }

    /// <summary>Gets the side information of the nodes: deferred errors, source lines, and CanvasNet extensions.</summary>
    internal SvgNotes Notes { get; }

    /// <summary>Reads a document from SVG text.</summary>
    /// <remarks>
    ///     The read is hardened and budgeted: it never resolves a DTD or an external resource, and performs no I/O. The budgets
    ///     default to the safe ceilings of <see cref="SvgReadOptions"/>; a host loading an untrusted document passes tighter ones.
    ///     Content the model does not carry is reported on <see cref="Diagnostics"/>, not as an error.
    /// </remarks>
    /// <param name="svg">The document text.</param>
    /// <param name="options">The read budgets, or <see langword="null"/> for the defaults.</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="svg"/> is null.</exception>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the text is not well-formed XML, declares a DTD, has a root other than <c>svg</c>, or exceeds a read budget.
    /// </exception>
    public static SvgDocument Parse(string svg, SvgReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(svg);
        return SvgReader.Read(svg, SvgReadLimits.From(options));
    }

    /// <summary>Reads a document from a stream.</summary>
    /// <remarks>The budgets are those of <see cref="Parse(string, SvgReadOptions?)"/>; the stream is left open.</remarks>
    /// <param name="stream">The readable stream.</param>
    /// <param name="options">The read budgets, or <see langword="null"/> for the defaults.</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="stream"/> is not readable.</exception>
    /// <exception cref="InvalidDataException">See <see cref="Parse(string, SvgReadOptions?)"/>.</exception>
    public static SvgDocument Load(Stream stream, SvgReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return SvgReader.Read(stream, SvgReadLimits.From(options));
    }

    /// <summary>Reads a document from a file.</summary>
    /// <remarks>The budgets are those of <see cref="Parse(string, SvgReadOptions?)"/>; links of the document are never followed.</remarks>
    /// <param name="path">The path of the SVG file; must not be null, empty, or white space.</param>
    /// <param name="options">The read budgets, or <see langword="null"/> for the defaults.</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is empty or white space.</exception>
    /// <exception cref="InvalidDataException">See <see cref="Parse(string, SvgReadOptions?)"/>.</exception>
    public static SvgDocument Load(string path, SvgReadOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read);
        return SvgReader.Read(stream, SvgReadLimits.From(options));
    }

    /// <summary>Writes the document as SVG text.</summary>
    /// <remarks>
    ///     The output is deterministic and semantically equal to the document, not textually equal to any source it was read
    ///     from; the resolved style is written as presentation attributes.
    /// </remarks>
    /// <param name="options">The options, or <see langword="null"/> for compact output with <c>xlink:href</c>.</param>
    /// <returns>The SVG text, without an XML declaration.</returns>
    /// <exception cref="InvalidOperationException">Thrown when a number in the document is not finite.</exception>
    /// <exception cref="ArgumentException">Thrown when a string holds a character that XML cannot represent.</exception>
    public string ToSvgString(SvgWriterOptions? options = null) => SvgWriter.WriteToString(this, options);

    /// <summary>Writes the document as UTF-8 without a byte order mark to a stream.</summary>
    /// <param name="stream">The writable stream; it is left open.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="stream"/> is null.</exception>
    /// <exception cref="InvalidOperationException">Thrown when a number in the document is not finite.</exception>
    /// <exception cref="ArgumentException">Thrown when a string holds a character that XML cannot represent.</exception>
    public void Save(Stream stream, SvgWriterOptions? options = null) => SvgWriter.Write(this, stream, options);

    /// <summary>Writes the document as UTF-8 without a byte order mark to a file, creating or overwriting it.</summary>
    /// <param name="path">The path of the file; must not be null, empty, or white space.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is empty or white space.</exception>
    /// <exception cref="InvalidOperationException">Thrown when a number in the document is not finite.</exception>
    public void Save(string path, SvgWriterOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        // Write to memory first so a document that cannot be written leaves an existing file untouched
        var text = SvgWriter.WriteToString(this, options);
        File.WriteAllText(path, text, new UTF8Encoding(false));
    }

    /// <summary>Draws the document onto a new surface of the given size.</summary>
    /// <remarks>
    ///     The root's <c>viewBox</c> (or its width and height) is fitted to the surface by its <c>preserveAspectRatio</c>.
    ///     The render budgets are those of <see cref="SvgLoadOptions"/>, exactly as <see cref="SvgCodec"/> applies them.
    /// </remarks>
    /// <param name="width">The width, in pixels, of the surface.</param>
    /// <param name="height">The height, in pixels, of the surface.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="fonts">The font faces to use by family name, or <see langword="null"/> for the default font resolution.</param>
    /// <returns>The surface; the caller disposes it.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="width"/> or <paramref name="height"/> is not a valid <see cref="Surface"/> dimension.</exception>
    /// <exception cref="InvalidDataException">Thrown when the document cannot be drawn (a deferred load fault, a limit, or a non-finite geometry).</exception>
    public Surface Render(
        int width,
        int height,
        SvgLoadOptions? options = null,
        IReadOnlyDictionary<string, IReadOnlyList<SvgFontFace>>? fonts = null)
    {
        // The size is validated first, by allocating the surface
        var surface = new Surface(width, height);
        try
        {
            RenderOntoCore(surface, options, null, fonts);
        }
        catch
        {
            surface.Dispose();
            throw;
        }

        return surface;
    }

    /// <summary>Draws the document onto an existing surface, fitted to the whole surface.</summary>
    /// <param name="surface">The surface to draw on; its existing pixels stay under the drawing.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="fonts">The font faces to use by family name, or <see langword="null"/> for the default font resolution.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="surface"/> is null.</exception>
    /// <exception cref="InvalidDataException">Thrown when the document cannot be drawn.</exception>
    public void RenderOnto(
        Surface surface,
        SvgLoadOptions? options = null,
        IReadOnlyDictionary<string, IReadOnlyList<SvgFontFace>>? fonts = null)
    {
        ArgumentNullException.ThrowIfNull(surface);
        RenderOntoCore(surface, options, null, fonts);
    }

    /// <summary>Draws the document onto a surface: the one render path of <see cref="Render"/>, <see cref="RenderOnto"/>, and <see cref="SvgCodec"/>.</summary>
    /// <param name="surface">The surface to draw on.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="diagnostics">The work-counter sink, or <see langword="null"/>.</param>
    /// <param name="fonts">The font faces by family name, or <see langword="null"/>.</param>
    internal void RenderOntoCore(
        Surface surface,
        SvgLoadOptions? options,
        SvgRenderSupport.RenderDiagnostics? diagnostics,
        IReadOnlyDictionary<string, IReadOnlyList<SvgFontFace>>? fonts) =>
        SvgModelRenderer.RenderOnto(this, surface, options, diagnostics, fonts);

    /// <summary>Enumerates the root and every node below it in document order.</summary>
    /// <remarks>See <see cref="SvgNode.DescendantsAndSelf"/>.</remarks>
    /// <returns>The nodes, parents before their children.</returns>
    public IEnumerable<SvgNode> Descendants() => Root.DescendantsAndSelf();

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
